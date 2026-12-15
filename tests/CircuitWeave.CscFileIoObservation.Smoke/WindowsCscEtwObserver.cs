using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;
using Microsoft.Diagnostics.Tracing.Session;
using CircuitWeave.Frontend.Roslyn.Bridge;

namespace CircuitWeave.CscFileIoObservation.Smoke;

internal sealed record WindowsCscEtwInvocation(
    ProcessStartInfo StartInfo,
    string ResponseFilePath,
    IReadOnlyList<string> InputPaths,
    TimeSpan MaximumDuration);

internal sealed record CompilerInputIntegrity(
    string Path,
    string BeforeSha256,
    string AfterSha256,
    long BeforeBytes,
    long AfterBytes,
    long BeforeLastWriteFileTimeUtc,
    long AfterLastWriteFileTimeUtc);

internal sealed record WindowsCscEtwReceipt(
    string Schema,
    string Status,
    string InputBytesAtReadContentIdentity,
    string InputIntegrityStatus,
    ulong ParentProcessKey,
    CscFileIoReceipt Observation,
    IReadOnlyList<CompilerInputIntegrity> InputIntegrity);

internal sealed record WindowsCscEtwResult(WindowsCscEtwReceipt? Receipt, string? Refusal)
{
    public bool Accepted => Receipt is not null && Refusal is null;
}

/// <summary>
/// Explicit opt-in test adapter. It uses a real-time kernel session without an ETL file,
/// starts exactly one child under the current parent, and retains only matched input pins
/// and byte ranges. This is test evidence, not a Core producer contract or qualification.
/// </summary>
internal static class WindowsCscEtwObserver
{
    private const string ReceiptSchema = "circuitweave.csharp-hls-csc-fileio-etw-observation/v1";
    private static readonly TimeSpan MaximumSupportedDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TeardownTimeout = TimeSpan.FromSeconds(5);
    private const int KernelBufferMegabytes = 32;
    private const int MaximumAllowedInputs = 256;
    private const int MaximumArgumentCount = 4096;
    private const int MaximumCommandLineCharacters = 32_767;
    private const long MaximumInputBytes = 64L * 1024 * 1024;
    private const long MaximumTotalInputBytes = 128L * 1024 * 1024;

    public static async Task<WindowsCscEtwResult> ObserveLaunchedChildAsync(
        WindowsCscEtwInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        if (!OperatingSystem.IsWindows()) return Refuse("WindowsRequired");
        if (invocation.MaximumDuration <= TimeSpan.Zero || invocation.MaximumDuration > MaximumSupportedDuration)
            return Refuse("CaptureDurationOutOfRange");

        string? validationRefusal = ValidateInvocation(invocation, out string executablePath,
            out string responsePath, out string workingDirectory, out string[] inputPaths);
        if (validationRefusal is not null) return Refuse(validationRefusal);

        using PinnedInputSet? pinnedInputs = PinnedInputSet.TryOpen(inputPaths, out string? pinRefusal);
        if (pinnedInputs is null) return Refuse(pinRefusal ?? "InputPinUnavailable");

        Process? child = null;
        TraceEventSession? session = null;
        ETWTraceEventSource? source = null;
        Task? sourcePump = null;
        var state = new CaptureState(pinnedInputs);
        var timeout = Stopwatch.StartNew();
        int lost = 0;
        Task? stdoutDrain = null;
        Task? stderrDrain = null;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            session = new TraceEventSession(KernelTraceEventParser.KernelSessionName, null,
                TraceEventSessionOptions.Create | TraceEventSessionOptions.NoRestartOnCreate)
            {
                StopOnDispose = true,
                BufferSizeMB = KernelBufferMegabytes,
                CircularBufferMB = 0
            };
            if (session.FileName is not null)
                return Refuse("TraceFileUnexpected");

            KernelTraceEventParser.Keywords keywords =
                KernelTraceEventParser.Keywords.Process |
                KernelTraceEventParser.Keywords.DiskFileIO |
                KernelTraceEventParser.Keywords.FileIO |
                KernelTraceEventParser.Keywords.FileIOInit;
            // A false return means the session was not restarted; it does not mean the
            // provider failed. Errors throw. NoRestartOnCreate ensures an existing
            // machine-wide kernel logger is not replaced by this test adapter.
            _ = session.EnableKernelProvider(keywords, KernelTraceEventParser.Keywords.None);

            source = new ETWTraceEventSource(session.SessionName, TraceEventSourceType.Session);
            // Disable TraceEvent's built-in file-name tracking. The adapter resolves
            // names through its own bounded map and keeps only allowlisted paths.
            var parser = new KernelTraceEventParser(source, KernelTraceEventParser.ParserTrackingOptions.None);
            int parentPid = Environment.ProcessId;
            ulong parentKey = 0;
            var parentIdentityReady = new TaskCompletionSource<ulong>(TaskCreationOptions.RunContinuationsAsynchronously);
            var childIdentityReady = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var childStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            parser.ProcessDCStart += data =>
            {
                if (state.RefusalCode is not null) return;
                if (!TraceEventAdapterMapping.TryReadProcessPayloadIdentity(data, 0, true,
                        out CscProcessIdentityObservation? observed, out string? refusal))
                {
                    if (refusal is not null && data.ParentID == parentPid)
                        state.Refuse(refusal);
                    return;
                }
                if (observed!.ProcessId != parentPid) return;
                if (observed.ProcessKey == 0)
                {
                    state.Refuse("ParentProcessKeyUnavailable");
                    return;
                }
                if (parentKey != 0 && parentKey != observed.ProcessKey)
                {
                    state.Refuse("ParentProcessIdentityAmbiguous");
                    return;
                }
                parentKey = observed.ProcessKey;
                parentIdentityReady.TrySetResult(parentKey);
            };

            parser.ProcessStart += data =>
            {
                if (state.RefusalCode is not null || data.ParentID != parentPid) return;
                if (!TraceEventAdapterMapping.TryReadProcessPayloadIdentity(data, parentKey, true,
                        out CscProcessIdentityObservation? observed, out string? refusal))
                {
                    state.Refuse(refusal ?? "ChildProcessIdentityUnavailable");
                    return;
                }
                if (!WindowsEtwPath.NormalizeImageNameMatches(observed!.ImagePath, executablePath)) return;
                lock (state.Gate)
                {
                    if (state.ChildProcessId is not null)
                    {
                        state.Refuse("MultipleMatchingCscChildren");
                        return;
                    }
                    if (!TraceEventAdapterMapping.TryMapProcessStart(observed,
                            observed.ProcessId, parentPid, parentKey, observed.CreationTimeFileTimeUtc, executablePath,
                            out ProcessStarted? started, out refusal))
                    {
                        state.Refuse(refusal ?? "CscProcessIdentityMismatch");
                        return;
                    }
                    state.ChildProcessId = observed.ProcessId;
                    state.ChildProcessKey = observed.ProcessKey;
                    state.Reducer = new CscFileIoObservationReducer(new CscFileIoObservationPolicy(
                        parentPid, observed.ProcessId, pinnedInputs.ExpectedInputs, parentKey));
                    state.Reducer.Observe(started!);
                    childIdentityReady.TrySetResult(observed.ProcessId);
                }
            };

            parser.ProcessStop += data =>
            {
                if (!TraceEventAdapterMapping.TryReadProcessPayloadIdentity(data, parentKey, false,
                        out CscProcessIdentityObservation? observed, out _)) return;
                lock (state.Gate)
                {
                    if (state.ChildProcessId != observed!.ProcessId) return;
                    if (state.ChildProcessKey != observed.ProcessKey)
                    {
                        state.Refuse("CscProcessIdentityChanged");
                        return;
                    }
                    state.Reducer?.Observe(new ProcessStopped(observed.ProcessId,
                        data.ExitStatus, observed.ProcessKey));
                    childStopped.TrySetResult();
                }
            };

            parser.FileIOName += data => state.ObserveFileName(data);
            parser.FileIORead += data => state.ObserveRead(data);
            parser.FileIOOperationEnd += data => state.ObserveOperationEnd(data);

            sourcePump = Task.Run(() => source.Process(), CancellationToken.None);
            ulong capturedParentKey = await parentIdentityReady.Task.WaitAsync(
                Remaining(timeout, invocation.MaximumDuration), cancellationToken).ConfigureAwait(false);
            if (capturedParentKey == 0) return Refuse("ParentProcessKeyUnavailable");
            state.SetParentProcessKey(capturedParentKey);

            cancellationToken.ThrowIfCancellationRequested();
            var startInfo = CloneStartInfo(invocation.StartInfo, executablePath, workingDirectory);
            child = Process.Start(startInfo);
            if (child is null) return Refuse("CscProcessStartFailed");
            stdoutDrain = child.StandardOutput.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
            stderrDrain = child.StandardError.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
            int childPid = child.Id;
            int observedPid = await childIdentityReady.Task.WaitAsync(
                Remaining(timeout, invocation.MaximumDuration), cancellationToken).ConfigureAwait(false);
            if (observedPid != childPid)
            {
                state.Refuse("CscProcessIdentityMismatch");
                TryKill(child);
            }

            string? processPath = TryGetProcessImagePath(child);
            if (processPath is null || !WindowsEtwPath.PathEquals(processPath, executablePath))
            {
                state.Refuse("CscExecutablePathMismatch");
                TryKill(child);
            }

            try
            {
                await child.WaitForExitAsync(cancellationToken)
                    .WaitAsync(Remaining(timeout, invocation.MaximumDuration), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                state.Refuse("CscCaptureTimeout");
                TryKill(child);
                try { await child.WaitForExitAsync().WaitAsync(TeardownTimeout).ConfigureAwait(false); }
                catch { }
            }

            try
            {
                await childStopped.Task.WaitAsync(TeardownTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                state.Refuse("CscProcessStopEventMissing");
            }

            // Let the real-time consumer drain the bounded kernel buffers, then stop the
            // system logger. Any still-pending allowlisted IRP causes a refusal below.
            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            state.Refuse("CaptureCancelled");
            if (child is not null) TryKill(child);
        }
        catch (TimeoutException)
        {
            state.Refuse("CscCaptureTimeout");
            if (child is not null) TryKill(child);
        }
        catch (UnauthorizedAccessException)
        {
            state.Refuse("KernelSessionAccessDenied");
            if (child is not null) TryKill(child);
        }
        catch (Exception)
        {
            // Do not surface exception strings: ETW/OS exceptions can contain unrelated
            // host paths. The only persisted failure is a bounded refusal code.
            state.Refuse("EtwObserverFailure");
            if (child is not null) TryKill(child);
        }
        finally
        {
            if (child is not null)
            {
                try
                {
                    if (!child.HasExited) TryKill(child);
                    if (!child.HasExited)
                        await child.WaitForExitAsync().WaitAsync(TeardownTimeout).ConfigureAwait(false);
                }
                catch { state.Refuse("CscProcessTreeCleanupNotEstablished"); }
            }
            try { session?.Flush(); } catch { }
            try { session?.Stop(true); } catch { }
            try { lost = session?.EventsLost ?? 0; } catch { lost = int.MaxValue; }
            if (sourcePump is not null)
            {
                try { await sourcePump.WaitAsync(TeardownTimeout).ConfigureAwait(false); }
                catch
                {
                    try { source?.StopProcessing(); } catch { }
                    try { await sourcePump.WaitAsync(TeardownTimeout).ConfigureAwait(false); }
                    catch { state.Refuse("TraceEventConsumerDidNotStop"); }
                }
            }
            try { lost = Math.Max(lost, source?.EventsLost ?? 0); } catch { lost = int.MaxValue; }
            try { if (stdoutDrain is not null) await stdoutDrain.WaitAsync(TeardownTimeout).ConfigureAwait(false); } catch { }
            try { if (stderrDrain is not null) await stderrDrain.WaitAsync(TeardownTimeout).ConfigureAwait(false); } catch { }
            try { source?.Dispose(); } catch { }
            try { session?.Dispose(); } catch { }
            child?.Dispose();
        }

        if (lost != 0) state.ObserveEventLoss(lost);
        if (timeout.Elapsed > invocation.MaximumDuration) state.Refuse("CscCaptureTimeout");

        IReadOnlyList<CompilerInputIntegrity>? integrity = pinnedInputs.TryRecheck(out string? integrityRefusal);
        if (integrity is null) state.Refuse(integrityRefusal ?? "InputIntegrityRecheckFailed");
        if (state.RefusalCode is not null) return Refuse(state.RefusalCode);
        if (child is null || child.ExitCode != 0) return Refuse("CscExitNotZero");

        CscFileIoResult observation;
        lock (state.Gate)
        {
            if (state.PendingIrpCount != 0) return Refuse("PendingAllowlistedFileIoAtCaptureEnd");
            if (state.Reducer is null) return Refuse("CscProcessLifecycleIncomplete");
            observation = state.Reducer.Complete();
        }
        if (!observation.Accepted) return Refuse(observation.Refusal ?? "CscFileIoObservationRefused");

        return new WindowsCscEtwResult(new WindowsCscEtwReceipt(
            ReceiptSchema,
            "CandidateOnly",
            "NotEstablishedByEtw",
            "InputsHashedAndSizedBeforeAndAfter;ReadBytesAreNotExposedByEtw",
            state.ParentProcessKey,
            observation.Receipt!,
            integrity!), null);
    }

#pragma warning disable CA1416 // The API is guarded by OperatingSystem.IsWindows().
    /// <summary>
    /// Opt-in smoke adapter for a child created by the capability-free AppContainer host.
    /// The kernel session is armed before the supplied host launcher runs. The suspended-child
    /// callback must arrive before resume, and its PID and creation FILETIME must match the real
    /// ETW process-start event and exact staged executable path. This remains diagnostic smoke
    /// evidence only; it is not a trusted collector or a producer contract.
    /// </summary>
    public static async Task<WindowsCscEtwResult> ObserveHostedChildAsync(
        WindowsCscEtwInvocation invocation,
        Func<Action<WindowsAppContainerProcessHostV1.SuspendedChildIdentity>, CancellationToken,
            WindowsAppContainerProcessHostV1.Result> launchThroughHost,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        ArgumentNullException.ThrowIfNull(launchThroughHost);
        if (!OperatingSystem.IsWindows()) return Refuse("WindowsRequired");
        if (invocation.MaximumDuration <= TimeSpan.Zero || invocation.MaximumDuration > MaximumSupportedDuration)
            return Refuse("CaptureDurationOutOfRange");

        string? validationRefusal = ValidateInvocation(invocation, out string executablePath,
            out _, out _, out string[] inputPaths);
        if (validationRefusal is not null) return Refuse(validationRefusal);
        using PinnedInputSet? pinnedInputs = PinnedInputSet.TryOpen(inputPaths, out string? pinRefusal);
        if (pinnedInputs is null) return Refuse(pinRefusal ?? "InputPinUnavailable");

        TraceEventSession? session = null;
        ETWTraceEventSource? source = null;
        Task? sourcePump = null;
        Task<WindowsAppContainerProcessHostV1.Result>? hostTask = null;
        using var hostCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var state = new CaptureState(pinnedInputs);
        var timeout = Stopwatch.StartNew();
        int lost = 0;
        var parentIdentityReady = new TaskCompletionSource<ulong>(TaskCreationOptions.RunContinuationsAsynchronously);
        var suspendedIdentityReady = new TaskCompletionSource<WindowsAppContainerProcessHostV1.SuspendedChildIdentity>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var childIdentityReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var childStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        HostedChildCorrelation? childCorrelation = null;
        WindowsAppContainerProcessHostV1.SuspendedChildIdentity? suspendedIdentity = null;
        WindowsAppContainerProcessHostV1.Result? hostResult = null;
        int parentPid = Environment.ProcessId;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            session = new TraceEventSession(KernelTraceEventParser.KernelSessionName, null,
                TraceEventSessionOptions.Create | TraceEventSessionOptions.NoRestartOnCreate)
            {
                StopOnDispose = true,
                BufferSizeMB = KernelBufferMegabytes,
                CircularBufferMB = 0
            };
            if (session.FileName is not null) return Refuse("TraceFileUnexpected");
            KernelTraceEventParser.Keywords keywords = KernelTraceEventParser.Keywords.Process |
                KernelTraceEventParser.Keywords.DiskFileIO | KernelTraceEventParser.Keywords.FileIO |
                KernelTraceEventParser.Keywords.FileIOInit;
            _ = session.EnableKernelProvider(keywords, KernelTraceEventParser.Keywords.None);
            source = new ETWTraceEventSource(session.SessionName, TraceEventSourceType.Session);
            var parser = new KernelTraceEventParser(source, KernelTraceEventParser.ParserTrackingOptions.None);

            parser.ProcessDCStart += data =>
            {
                if (state.RefusalCode is not null) return;
                if (!TraceEventAdapterMapping.TryReadProcessPayloadIdentity(data, 0, true,
                        out CscProcessIdentityObservation? observed, out string? refusal))
                {
                    if (refusal is not null && data.ParentID == parentPid) state.Refuse(refusal);
                    return;
                }
                if (observed!.ProcessId != parentPid) return;
                if (observed.ProcessKey == 0) { state.Refuse("ParentProcessKeyUnavailable"); return; }
                state.SetParentProcessKey(observed.ProcessKey);
                parentIdentityReady.TrySetResult(observed.ProcessKey);
            };

            parser.ProcessStart += data =>
            {
                if (state.RefusalCode is not null || data.ParentID != parentPid) return;
                if (!TraceEventAdapterMapping.TryReadProcessPayloadIdentity(data, state.ParentProcessKey, true,
                        out CscProcessIdentityObservation? observed, out string? refusal))
                {
                    state.Refuse(refusal ?? "HostedChildIdentityUnavailable");
                    return;
                }
                if (!WindowsEtwPath.PathEquals(observed!.ImagePath, executablePath)) return;
                HostedChildCorrelation? correlation = childCorrelation;
                if (correlation is null)
                {
                    state.Refuse("HostedChildCorrelationNotArmed");
                    return;
                }
                if (!correlation.ObserveStart(new NormalizedProcessStart(observed.ProcessId,
                        observed.ParentProcessId, observed.ProcessKey, observed.ParentProcessKey,
                        observed.CreationTimeFileTimeUtc, observed.ImagePath)))
                {
                    state.Refuse(correlation.Refusal ?? "HostedEtwProcessIdentityMismatch");
                    return;
                }
                TryBindMatchedHostedChild(correlation);
            };

            parser.ProcessStop += data =>
            {
                if (!TraceEventAdapterMapping.TryReadProcessPayloadIdentity(data, state.ParentProcessKey, false,
                        out CscProcessIdentityObservation? observed, out _)) return;
                lock (state.Gate)
                {
                    if (state.ChildProcessId != observed!.ProcessId) return;
                    if (!TraceEventAdapterMapping.TryMapProcessStop(observed, state.ChildProcessId.Value,
                            state.ChildProcessKey, parentPid, executablePath, data.ExitStatus,
                            out ProcessStopped? stopped, out string? refusal))
                    {
                        state.Refuse(refusal ?? "CscProcessStopIdentityMismatch");
                        return;
                    }
                    state.Reducer?.Observe(stopped!);
                    childStopped.TrySetResult();
                }
            };

            parser.FileIOName += data => state.ObserveFileName(data);
            parser.FileIORead += data => state.ObserveRead(data);
            parser.FileIOOperationEnd += data => state.ObserveOperationEnd(data);
            sourcePump = Task.Run(() => source.Process(), CancellationToken.None);
            ulong capturedParentKey = await parentIdentityReady.Task.WaitAsync(
                Remaining(timeout, invocation.MaximumDuration), cancellationToken).ConfigureAwait(false);
            if (capturedParentKey == 0) return Refuse("ParentProcessKeyUnavailable");
            childCorrelation = new HostedChildCorrelation(parentPid, capturedParentKey, executablePath);

            hostTask = Task.Run(() => launchThroughHost(identity =>
            {
                if (identity.ProcessId == 0 || identity.CreationTimeFileTimeUtc <= 0 ||
                    !suspendedIdentityReady.TrySetResult(identity))
                {
                    state.Refuse("SuspendedChildIdentityInvalidOrDuplicate");
                    throw new InvalidOperationException("Suspended child identity callback was invalid or duplicated.");
                }
                suspendedIdentity = identity;
                HostedChildCorrelation? correlation = childCorrelation;
                if (correlation is null || !correlation.BindHost(new HostedChildIdentity(
                        identity.ProcessId, identity.CreationTimeFileTimeUtc)))
                {
                    state.Refuse(correlation?.Refusal ?? "HostedChildCorrelationNotArmed");
                    throw new InvalidOperationException("Suspended child identity did not bind to the armed observer.");
                }
                TryBindMatchedHostedChild(correlation);
            }, hostCancellation.Token), CancellationToken.None);
            hostResult = await hostTask.WaitAsync(Remaining(timeout, invocation.MaximumDuration),
                cancellationToken).ConfigureAwait(false);

            if (!suspendedIdentityReady.Task.IsCompletedSuccessfully || suspendedIdentity is null)
                state.Refuse("SuspendedChildIdentityMissing");
            if (hostResult.ProcessId is null || hostResult.CreationTimeFileTimeUtc is null || suspendedIdentity is null ||
                hostResult.ProcessId.Value != suspendedIdentity.ProcessId ||
                hostResult.CreationTimeFileTimeUtc.Value != suspendedIdentity.CreationTimeFileTimeUtc)
                state.Refuse("HostResultIdentityMismatch");
            if (!hostResult.IsSuccessfulIsolatedCandidate()) state.Refuse("HostOutcomeNotSuccessfulIsolatedCandidate");

            await childIdentityReady.Task.WaitAsync(Remaining(timeout, invocation.MaximumDuration),
                cancellationToken).ConfigureAwait(false);
            await childStopped.Task.WaitAsync(TeardownTimeout, cancellationToken).ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            state.Refuse("CaptureCancelled");
            hostCancellation.Cancel();
        }
        catch (TimeoutException)
        {
            state.Refuse("HostedCaptureTimeout");
            hostCancellation.Cancel();
        }
        catch (UnauthorizedAccessException)
        {
            state.Refuse("KernelSessionAccessDenied");
            hostCancellation.Cancel();
        }
        catch (Exception)
        {
            state.Refuse("HostedEtwObserverFailure");
            hostCancellation.Cancel();
        }
        finally
        {
            if (hostTask is { IsCompleted: false })
            {
                hostCancellation.Cancel();
                try { hostResult = await hostTask.WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false); }
                catch
                {
                    state.Refuse("HostedHostCleanupWaitExceeded");
                    // This delegate is intentionally the synchronous bounded AppContainer
                    // host. Do not return to the caller (which owns the sandbox lease) while
                    // its Job Object may still contain the child.
                    try { hostResult = await hostTask.ConfigureAwait(false); }
                    catch { state.Refuse("HostedHostCleanupNotEstablished"); }
                }
            }
            try { session?.Flush(); } catch { }
            try { session?.Stop(true); } catch { }
            try { lost = session?.EventsLost ?? 0; } catch { lost = int.MaxValue; }
            if (sourcePump is not null)
            {
                try { await sourcePump.WaitAsync(TeardownTimeout).ConfigureAwait(false); }
                catch
                {
                    try { source?.StopProcessing(); } catch { }
                    try { await sourcePump.WaitAsync(TeardownTimeout).ConfigureAwait(false); }
                    catch { state.Refuse("TraceEventConsumerDidNotStop"); }
                }
            }
            try { lost = Math.Max(lost, source?.EventsLost ?? 0); } catch { lost = int.MaxValue; }
            try { source?.Dispose(); } catch { }
            try { session?.Dispose(); } catch { }
        }

        if (lost != 0) state.ObserveEventLoss(lost);
        if (timeout.Elapsed > invocation.MaximumDuration) state.Refuse("HostedCaptureTimeout");
        IReadOnlyList<CompilerInputIntegrity>? integrity = pinnedInputs.TryRecheck(out string? integrityRefusal);
        if (integrity is null) state.Refuse(integrityRefusal ?? "InputIntegrityRecheckFailed");
        if (state.RefusalCode is not null) return Refuse(state.RefusalCode);
        if (hostResult is null || !hostResult.IsSuccessfulIsolatedCandidate() || hostResult.ExitCode != 0)
            return Refuse("HostOutcomeNotSuccessfulIsolatedCandidate");

        CscFileIoResult observation;
        lock (state.Gate)
        {
            if (state.PendingIrpCount != 0) return Refuse("PendingAllowlistedFileIoAtCaptureEnd");
            if (state.Reducer is null) return Refuse("HostedProcessLifecycleIncomplete");
            observation = state.Reducer.Complete();
        }
        if (!observation.Accepted) return Refuse(observation.Refusal ?? "HostedFileIoObservationRefused");
        return new WindowsCscEtwResult(new WindowsCscEtwReceipt(
            ReceiptSchema, "CandidateOnly", "NotEstablishedByEtw",
            "InputsHashedAndSizedBeforeAndAfter;ReadBytesAreNotExposedByEtw",
            state.ParentProcessKey, observation.Receipt!, integrity!), null);

        void TryBindMatchedHostedChild(HostedChildCorrelation correlation)
        {
            NormalizedProcessStart? matched = correlation.MatchedStart;
            HostedChildIdentity? hostIdentity = correlation.HostIdentity;
            if (matched is null || hostIdentity is null) return;
            lock (state.Gate)
            {
                if (state.ChildProcessId is not null)
                {
                    if (state.ChildProcessId != matched.ProcessId || state.ChildProcessKey != matched.ProcessKey)
                        state.Refuse("MultipleMatchingHostedChildren");
                    return;
                }

                var observed = new CscProcessIdentityObservation(matched.ProcessId, matched.ParentProcessId,
                    matched.ProcessKey, matched.ParentProcessKey, matched.CreationTimeFileTimeUtc,
                    matched.ImagePath);
                if (!TraceEventAdapterMapping.TryMapProcessStart(observed,
                        checked((int)hostIdentity.ProcessId), parentPid, state.ParentProcessKey,
                        hostIdentity.CreationTimeFileTimeUtc, executablePath,
                        out ProcessStarted? started, out string? refusal))
                {
                    state.Refuse(refusal ?? "HostedEtwProcessIdentityMismatch");
                    return;
                }
                state.ChildProcessId = observed.ProcessId;
                state.ChildProcessKey = observed.ProcessKey;
                state.Reducer = new CscFileIoObservationReducer(new CscFileIoObservationPolicy(
                    parentPid, observed.ProcessId, pinnedInputs.ExpectedInputs, state.ParentProcessKey));
                state.Reducer.Observe(started!);
                childIdentityReady.TrySetResult();
            }
        }
    }
#pragma warning restore CA1416

    public static string SerializeAcceptedReceipt(WindowsCscEtwResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Accepted) throw new InvalidOperationException("Refused ETW observations have no receipt.");
        return JsonSerializer.Serialize(result.Receipt, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            WriteIndented = false
        });
    }

    private static string? ValidateInvocation(
        WindowsCscEtwInvocation invocation,
        out string executablePath,
        out string responsePath,
        out string workingDirectory,
        out string[] inputPaths)
    {
        executablePath = string.Empty;
        responsePath = string.Empty;
        workingDirectory = string.Empty;
        inputPaths = [];
        try
        {
            if (invocation.StartInfo.UseShellExecute) return "ShellExecutionNotAllowed";
            if (string.IsNullOrWhiteSpace(invocation.StartInfo.FileName) ||
                !Path.IsPathFullyQualified(invocation.StartInfo.FileName)) return "CscExecutablePathRequired";
            executablePath = Path.GetFullPath(invocation.StartInfo.FileName);
            if (!File.Exists(executablePath)) return "CscExecutableMissing";
            workingDirectory = string.IsNullOrWhiteSpace(invocation.StartInfo.WorkingDirectory)
                ? Path.GetDirectoryName(executablePath)!
                : Path.GetFullPath(invocation.StartInfo.WorkingDirectory);
            if (!Directory.Exists(workingDirectory)) return "WorkingDirectoryMissing";
            responsePath = Path.GetFullPath(invocation.ResponseFilePath);
            string expectedResponsePath = responsePath;
            inputPaths = invocation.InputPaths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (inputPaths.Length == 0 || inputPaths.Length > MaximumAllowedInputs)
                return "InputCountLimitExceeded";
            if (!inputPaths.Contains(responsePath, StringComparer.OrdinalIgnoreCase))
                return "ResponseFileNotAllowlisted";
            if (invocation.StartInfo.ArgumentList.Count == 0 ||
                !invocation.StartInfo.ArgumentList.Any(arg => ArgumentReferencesResponseFile(arg, expectedResponsePath)))
                return "ResponseFileArgumentMismatch";
            if (invocation.StartInfo.ArgumentList.Count > MaximumArgumentCount ||
                invocation.StartInfo.ArgumentList.Sum(argument => (long)argument.Length + 1) > MaximumCommandLineCharacters)
                return "CscArgumentSizeLimitExceeded";
            if (invocation.StartInfo.Arguments.Length != 0) return "ArgumentStringNotAllowed";
            return null;
        }
        catch (ArgumentException) { return "InvalidInvocationPath"; }
        catch (NotSupportedException) { return "InvalidInvocationPath"; }
        catch (PathTooLongException) { return "InvalidInvocationPath"; }
    }

    private static bool ArgumentReferencesResponseFile(string argument, string expectedResponsePath)
    {
        if (argument.Length < 2 || argument[0] != '@') return false;
        string value = argument[1..].Trim('"');
        try { return WindowsEtwPath.PathEquals(Path.GetFullPath(value), expectedResponsePath); }
        catch { return false; }
    }

    private static ProcessStartInfo CloneStartInfo(ProcessStartInfo source, string executable, string workingDirectory)
    {
        var clone = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in source.ArgumentList) clone.ArgumentList.Add(argument);
        int environmentCharacters = 0;
        if (source.Environment.Count > 256)
            throw new InvalidOperationException("The child environment exceeds the test fixture bound.");
        foreach (var pair in source.Environment)
        {
            environmentCharacters = checked(environmentCharacters + pair.Key.Length + (pair.Value?.Length ?? 0));
            if (environmentCharacters > MaximumCommandLineCharacters)
                throw new InvalidOperationException("The child environment exceeds the test fixture bound.");
            // Preserve only variables required by the explicitly pinned compiler
            // invocation; callers should supply an already-minimized environment.
            clone.Environment[pair.Key] = pair.Value;
        }
        return clone;
    }

    private static string? TryGetProcessImagePath(Process process)
    {
        try { return process.MainModule?.FileName; }
        catch { return null; }
    }

    private static TimeSpan Remaining(Stopwatch stopwatch, TimeSpan maximum)
    {
        TimeSpan remaining = maximum - stopwatch.Elapsed;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch { }
    }

    private static WindowsCscEtwResult Refuse(string reason) => new(null, reason);

    private sealed class CaptureState(PinnedInputSet pinnedInputs)
    {
        private readonly OneToOneIrpCorrelator<PendingIo> _irps = new();
        private readonly Dictionary<ulong, string> _allowlistedFileNamesByKey = [];
        private readonly HashSet<ulong> _ignoredFileKeys = [];
        private readonly HashSet<string> _allowedPaths = pinnedInputs.ExpectedInputs
            .Select(input => input.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        private string? _refusal;

        public object Gate { get; } = new();
        public int? ChildProcessId { get; set; }
        public ulong ChildProcessKey { get; set; }
        public ulong ParentProcessKey { get; private set; }
        public CscFileIoObservationReducer? Reducer { get; set; }
        public int PendingIrpCount => _irps.PendingCount;
        public int FileNameKeyCount => _allowlistedFileNamesByKey.Count + _ignoredFileKeys.Count;
        public string? RefusalCode => Volatile.Read(ref _refusal);

        public void SetParentProcessKey(ulong key)
        {
            if (key == 0) { Refuse("ParentProcessKeyUnavailable"); return; }
            ParentProcessKey = key;
        }

        public void ObserveFileName(FileIONameTraceData data)
        {
            lock (Gate)
            {
                if (ChildProcessId != data.ProcessID || Reducer is null || RefusalCode is not null) return;
                if (data.FileKey == 0)
                {
                    Refuse("UnmappedCscFileKey");
                    return;
                }
                string? path = WindowsEtwPath.Normalize(data.FileName);
                if (path is null)
                {
                    Refuse("UnmappedCscFilePath");
                    return;
                }
                if (_allowlistedFileNamesByKey.TryGetValue(data.FileKey, out string? previousPath))
                {
                    if (!StringComparer.OrdinalIgnoreCase.Equals(previousPath, path))
                        Refuse("FileKeyPathChanged");
                    return;
                }
                if (_ignoredFileKeys.Contains(data.FileKey))
                {
                    if (_allowedPaths.Contains(path))
                    {
                        _ignoredFileKeys.Remove(data.FileKey);
                        _allowlistedFileNamesByKey.Add(data.FileKey, path);
                    }
                    return;
                }
                if (FileNameKeyCount >= MaximumTrackedFileKeys)
                {
                    Refuse("FileNameMappingLimitExceeded");
                    return;
                }
                if (_allowedPaths.Contains(path))
                    _allowlistedFileNamesByKey.Add(data.FileKey, path);
                else
                    _ignoredFileKeys.Add(data.FileKey);
            }
        }

        public void ObserveRead(FileIOReadWriteTraceData data)
        {
            lock (Gate)
            {
                if (ChildProcessId != data.ProcessID || Reducer is null || RefusalCode is not null) return;
                if (_ignoredFileKeys.Contains(data.FileKey)) return;
                if (!_allowlistedFileNamesByKey.TryGetValue(data.FileKey, out string? path))
                {
                    Refuse("UnmappedCscFileKey");
                    return;
                }
                if (!TraceEventAdapterMapping.TryMapFileIoRequest(data.ProcessID, ChildProcessId.Value,
                        data.IrpPtr, data.FileKey, path, data.Offset, data.IoSize, isRead: true,
                        _allowedPaths, out KernelFileIoRequest? request, out string? refusal))
                {
                    if (refusal is not null) Refuse(refusal);
                    return;
                }
                BeginTrackedIo(request!.Irp, new PendingIo(request.ProcessId,
                    request.FileKey, request.Path, request.Offset, request.RequestedBytes));
            }
        }

        public void ObserveOperationEnd(FileIOOpEndTraceData data)
        {
            lock (Gate)
            {
                if (RefusalCode is not null) return;
                if (!_irps.TryComplete(data.IrpPtr, out PendingIo? pending, out string? correlationRefusal))
                {
                    if (correlationRefusal is not null) Refuse(correlationRefusal);
                    return;
                }
                if (pending is null || data.IrpPtr == 0 || data.ProcessID != pending.ProcessId)
                {
                    Refuse("FileIoCompletionProcessMismatch");
                    return;
                }
                if (data.NtStatus != 0)
                {
                    Refuse("FileIoOperationFailed");
                    return;
                }

                var request = new KernelFileIoRequest(pending.ProcessId, data.IrpPtr, pending.FileKey,
                    pending.Path, pending.Offset, pending.RequestedBytes, IsRead: true);
                var completion = new KernelFileIoCompletion(data.ProcessID, data.IrpPtr,
                    data.NtStatus, data.ExtraInfo);
                if (!TraceEventAdapterMapping.TryMapSuccessfulReadCompletion(request, completion,
                        out CompletedInputRead? read, out string? refusal))
                {
                    Refuse(refusal ?? "FileIoReadCompletionRefused");
                    return;
                }
                CompletedInputRead observedRead = read!;
                // A successfully completed read necessarily came through a live file
                // handle. This is stronger than treating a Create request as an open:
                // the reducer's open marker is emitted only after read completion.
                Reducer?.Observe(new FileNameMapped(pending.ProcessId, pending.FileKey, observedRead.Path));
                Reducer?.Observe(new FileOpened(pending.ProcessId, pending.FileKey));
                Reducer?.Observe(new FileRead(pending.ProcessId, pending.FileKey,
                    observedRead.Offset, observedRead.BytesRead));
            }
        }

        public void ObserveEventLoss(int count)
        {
            lock (Gate)
            {
                Reducer?.Observe(new KernelEventsLost(count));
                Refuse("KernelEventsLost");
            }
        }

        public void Refuse(string reason)
        {
            Interlocked.CompareExchange(ref _refusal, reason, null);
        }

        private bool BeginTrackedIo(ulong irp, PendingIo pending)
        {
            if (_irps.TryBegin(irp, pending, out string? refusal)) return true;
            Refuse(refusal ?? "ReusedOrAmbiguousFileIoIrp");
            return false;
        }

        private const int MaximumTrackedFileKeys = 65_536;
        private sealed record PendingIo(int ProcessId, ulong FileKey, string Path,
            long Offset, long RequestedBytes);
    }

    private sealed class PinnedInputSet : IDisposable
    {
        private readonly List<PinnedFile> _files;
        public IReadOnlyList<ExpectedCompilerInput> ExpectedInputs => _files.Select(file => file.Expected).ToArray();

        private PinnedInputSet(List<PinnedFile> files) => _files = files;

        public static PinnedInputSet? TryOpen(string[] paths, out string? refusal)
        {
            refusal = null;
            if (paths.Length == 0 || paths.Length > MaximumAllowedInputs)
            {
                refusal = "InputCountLimitExceeded";
                return null;
            }
            var files = new List<PinnedFile>();
            long totalBytes = 0;
            try
            {
                foreach (string path in paths)
                {
                    WindowsEtwPath.EnsureLocalNonReparsePath(path);
                    var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                        1024 * 1024, FileOptions.SequentialScan);
                    if (stream.Length <= 0 || stream.Length > MaximumInputBytes)
                    {
                        stream.Dispose();
                        refusal = "InputFileSizeLimitExceeded";
                        foreach (PinnedFile opened in files) opened.Dispose();
                        return null;
                    }
                    totalBytes = checked(totalBytes + stream.Length);
                    if (totalBytes > MaximumTotalInputBytes)
                    {
                        stream.Dispose();
                        refusal = "TotalInputSizeLimitExceeded";
                        foreach (PinnedFile opened in files) opened.Dispose();
                        return null;
                    }
                    var pinned = new PinnedFile(path, stream);
                    if (!pinned.TrySnapshot(out string? snapshotRefusal))
                    {
                        stream.Dispose();
                        refusal = snapshotRefusal;
                        foreach (PinnedFile opened in files) opened.Dispose();
                        return null;
                    }
                    files.Add(pinned);
                }
                return new PinnedInputSet(files);
            }
            catch (UnauthorizedAccessException)
            {
                refusal = "InputFileAccessDenied";
            }
            catch (IOException)
            {
                refusal = "InputFileOpenFailed";
            }
            catch (ArgumentException)
            {
                refusal = "InputPathInvalid";
            }
            catch (NotSupportedException)
            {
                refusal = "InputPathInvalid";
            }
            foreach (PinnedFile opened in files) opened.Dispose();
            return null;
        }

        public IReadOnlyList<CompilerInputIntegrity>? TryRecheck(out string? refusal)
        {
            refusal = null;
            var result = new List<CompilerInputIntegrity>(_files.Count);
            foreach (PinnedFile file in _files)
            {
                if (!file.TrySnapshot(out string? snapshotRefusal))
                {
                    refusal = snapshotRefusal;
                    return null;
                }
                CompilerInputIntegrity integrity = file.Integrity();
                if (!StringComparer.Ordinal.Equals(integrity.BeforeSha256, integrity.AfterSha256) ||
                    integrity.BeforeBytes != integrity.AfterBytes ||
                    integrity.BeforeLastWriteFileTimeUtc != integrity.AfterLastWriteFileTimeUtc)
                {
                    refusal = "InputChangedDuringCapture";
                    return null;
                }
                result.Add(integrity);
            }
            return result;
        }

        public void Dispose()
        {
            foreach (PinnedFile file in _files) file.Dispose();
        }

        private sealed class PinnedFile(string path, FileStream stream) : IDisposable
        {
            private string? _beforeSha;
            private long _beforeBytes;
            private long _beforeMtime;
            private string? _afterSha;
            private long _afterBytes;
            private long _afterMtime;
            public ExpectedCompilerInput Expected { get; private set; } = new(path, string.Empty, 0);

            public bool TrySnapshot(out string? refusal)
            {
                refusal = null;
                try
                {
                    stream.Position = 0;
                    string sha = Convert.ToHexStringLower(SHA256.HashData(stream));
                    long bytes = stream.Length;
                    long mtime = File.GetLastWriteTimeUtc(path).ToFileTimeUtc();
                    if (Expected.Bytes == 0)
                    {
                        _beforeSha = sha;
                        _beforeBytes = bytes;
                        _beforeMtime = mtime;
                        Expected = new ExpectedCompilerInput(path, sha, bytes);
                        if (bytes <= 0)
                        {
                            refusal = "EmptyCompilerInput";
                            return false;
                        }
                    }
                    else
                    {
                        _afterSha = sha;
                        _afterBytes = bytes;
                        _afterMtime = mtime;
                    }
                    return true;
                }
                catch (UnauthorizedAccessException)
                {
                    refusal = "InputFileAccessDenied";
                    return false;
                }
                catch (IOException)
                {
                    refusal = "InputFileReadFailed";
                    return false;
                }
            }

            public CompilerInputIntegrity Integrity() => new(path,
                _beforeSha ?? string.Empty, _afterSha ?? string.Empty,
                _beforeBytes, _afterBytes, _beforeMtime, _afterMtime);

            public void Dispose() => stream.Dispose();
        }
    }
}

internal static class WindowsEtwPath
{
    private static readonly Lazy<IReadOnlyDictionary<string, DriveMapping>> Drives =
        new(BuildDriveMap, LazyThreadSafetyMode.ExecutionAndPublication);

    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string value = path.Trim();
        if (value.StartsWith("\\??\\", StringComparison.Ordinal)) value = value[4..];
        if (value.StartsWith("\\\\?\\", StringComparison.Ordinal)) value = value[4..];
        if (value.StartsWith("\\Device\\", StringComparison.OrdinalIgnoreCase))
        {
            var matches = Drives.Value
                .Where(pair => pair.Value.Device is not null &&
                    value.StartsWith(pair.Value.Device + "\\", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(pair => pair.Value.Device!.Length).ToArray();
            if (matches.Length != 1) return null;
            value = matches[0].Key[..2] + value[matches[0].Value.Device!.Length..];
        }
        if (!IsFixedDrivePath(value)) return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(value)); }
        catch { return null; }
    }

    public static void EnsureLocalNonReparsePath(string path)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string fullPath = Path.GetFullPath(path);
        if (!IsFixedDrivePath(fullPath)) throw new IOException("Only local fixed-drive paths are admitted.");
        string root = Path.GetPathRoot(fullPath) ?? throw new IOException("Input root is unavailable.");
        string current = fullPath;
        while (!StringComparer.OrdinalIgnoreCase.Equals(current, root))
        {
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse point in compiler input path.");
            string? parent = Directory.GetParent(current)?.FullName;
            if (parent is null) throw new IOException("Compiler input path ancestry is incomplete.");
            current = parent;
        }
    }

    public static bool PathEquals(string observedPath, string expectedPath)
    {
        string? observed = Normalize(observedPath);
        string? expected = Normalize(expectedPath);
        return observed is not null && expected is not null &&
            StringComparer.OrdinalIgnoreCase.Equals(observed, expected);
    }

    public static bool NormalizeImageNameMatches(string? observedPath, string expectedPath)
    {
        if (string.IsNullOrWhiteSpace(observedPath)) return false;
        string observedName = observedPath[(observedPath.LastIndexOfAny(['\\', '/']) + 1)..];
        return StringComparer.OrdinalIgnoreCase.Equals(observedName, Path.GetFileName(expectedPath));
    }

    private static bool IsLocalDrivePath(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
        (path[2] == '\\' || path[2] == '/');

    private static bool IsFixedDrivePath(string path)
    {
        if (!IsLocalDrivePath(path)) return false;
        string root = char.ToUpperInvariant(path[0]) + ":\\";
        return Drives.Value.TryGetValue(root, out DriveMapping? mapping) &&
            mapping.Type == DriveType.Fixed;
    }

    private static IReadOnlyDictionary<string, DriveMapping> BuildDriveMap()
    {
        var result = new Dictionary<string, DriveMapping>(StringComparer.OrdinalIgnoreCase);
        foreach (string driveRoot in Environment.GetLogicalDrives())
        {
            if (driveRoot.Length < 2 || driveRoot[1] != ':') continue;
            string root = driveRoot.EndsWith('\\') ? driveRoot : driveRoot + "\\";
            DriveType driveType;
            try { driveType = new DriveInfo(root).DriveType; }
            catch { driveType = DriveType.Unknown; }
            string? device = null;
            if (driveType == DriveType.Fixed)
            {
                var buffer = new StringBuilder(32_768);
                uint chars = QueryDosDevice(driveRoot[..2], buffer, buffer.Capacity);
                if (chars != 0)
                {
                    string candidate = buffer.ToString().Split('\0', StringSplitOptions.RemoveEmptyEntries)
                        .FirstOrDefault() ?? string.Empty;
                    if (candidate.StartsWith("\\Device\\", StringComparison.OrdinalIgnoreCase) &&
                        !candidate.StartsWith("\\Device\\Mup", StringComparison.OrdinalIgnoreCase) &&
                        !candidate.StartsWith("\\Device\\LanmanRedirector", StringComparison.OrdinalIgnoreCase) &&
                        !candidate.StartsWith("\\Device\\WebDavRedirector", StringComparison.OrdinalIgnoreCase))
                        device = candidate;
                }
            }
            result[root] = new DriveMapping(driveType, device);
        }
        return result;
    }

    private sealed record DriveMapping(DriveType Type, string? Device);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
        SetLastError = true, EntryPoint = "QueryDosDeviceW")]
    private static extern uint QueryDosDevice(string deviceName, StringBuilder targetPath, int maxChars);
}
