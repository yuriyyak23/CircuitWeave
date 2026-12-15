using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Buffers.Binary;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;

namespace CircuitWeave.CscFileIoObservation.Smoke;

internal sealed record CscProcessIdentityObservation(
    int ProcessId,
    int ParentProcessId,
    ulong ProcessKey,
    ulong ParentProcessKey,
    long CreationTimeFileTimeUtc,
    string ImagePath);

/// <summary>Normalized identity delivered by the real suspended-child host hook.</summary>
internal sealed record HostedChildIdentity(uint ProcessId, long CreationTimeFileTimeUtc);

/// <summary>Normalized process-start event; creation time is required to defeat PID reuse.</summary>
/// <summary>Normalized process start; ImageSha256 is a caller prelaunch pin, not an ETW payload field.</summary>
internal sealed record NormalizedProcessStart(
    int ProcessId, int ParentProcessId, ulong ProcessKey, ulong ParentProcessKey,
    long CreationTimeFileTimeUtc, string ImagePath, string? ImageSha256 = null);

internal sealed record NormalizedProcessStop(int ProcessId, ulong ProcessKey, int ExitCode);

internal sealed record SyntheticHostOutcome(
    string Status, int? ExitCode, bool TimedOut, bool Cancelled, bool InputHashesStable,
    bool ProfileDeleted, bool JobClosed, bool AclsRestored, bool AliasRemoved);

internal static class HostedObservationAcceptance
{
    public static bool TryAccept(
        HostedChildCorrelation correlation,
        CscFileIoResult observation,
        SyntheticHostOutcome host,
        out string refusal)
    {
        ArgumentNullException.ThrowIfNull(correlation);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(host);
        if (correlation.Refusal is not null) { refusal = correlation.Refusal; return false; }
        if (correlation.MatchedStart is null) { refusal = "CscProcessLifecycleIncomplete"; return false; }
        if (!observation.Accepted) { refusal = observation.Refusal ?? "CscFileIoObservationRefused"; return false; }
        if (host.Status != "CandidateOnly" || host.ExitCode != 0 || host.TimedOut || host.Cancelled ||
            !host.InputHashesStable ||
            !host.ProfileDeleted || !host.JobClosed || !host.AclsRestored || !host.AliasRemoved)
        { refusal = "HostedChildExecutionOrCleanupNotEstablished"; return false; }
        refusal = string.Empty;
        return true;
    }

    public static bool TryAccept(
        CscProcessLineageResult lineage,
        CscFileIoResult observation,
        SyntheticHostOutcome host,
        out string refusal)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(host);
        if (!lineage.Accepted) { refusal = lineage.Refusal ?? "CscProcessLineageRefused"; return false; }
        if (!observation.Accepted) { refusal = observation.Refusal ?? "CscFileIoObservationRefused"; return false; }
        CscProcessLineageReceipt process = lineage.Receipt!;
        CscFileIoReceipt reads = observation.Receipt!;
        if (reads.CscPid != process.CscProcessId || reads.CscProcessKey != process.CscProcessKey ||
            reads.ParentPid != process.CscParentProcessId || reads.ParentProcessKey != process.CscParentProcessKey)
        { refusal = "CscReadObservationLineageMismatch"; return false; }
        if (host.Status != "CandidateOnly" || host.ExitCode != 0 || host.TimedOut || host.Cancelled ||
            !host.InputHashesStable || !host.ProfileDeleted || !host.JobClosed ||
            !host.AclsRestored || !host.AliasRemoved)
        { refusal = "HostedChildExecutionOrCleanupNotEstablished"; return false; }
        refusal = string.Empty;
        return true;
    }
}

/// <summary>Injected, normalized event source for host-hook tests; never opens ETW.</summary>
internal sealed class FakeNormalizedEventSource
{
    public CscFileIoResult Replay(
        HostedChildCorrelation correlation,
        int parentPid,
        ulong parentKey,
        ulong childKey,
        string imagePath,
        IReadOnlyList<ExpectedCompilerInput> inputs)
    {
        HostedChildIdentity? child = correlation.HostIdentity;
        if (child is null) return new CscFileIoResult(null, "CscProcessLifecycleIncomplete");
        NormalizedProcessStart start = new(checked((int)child.ProcessId), parentPid, childKey, parentKey,
            child.CreationTimeFileTimeUtc, imagePath);
        if (!correlation.ObserveStart(start) || correlation.MatchedStart is null)
            return new CscFileIoResult(null, correlation.Refusal ?? "CscProcessLifecycleIncomplete");
        var reducer = new CscFileIoObservationReducer(new CscFileIoObservationPolicy(
            parentPid, start.ProcessId, inputs, parentKey));
        reducer.Observe(new ProcessStarted(start.ProcessId, parentPid, childKey, parentKey));
        ulong fileKey = 1;
        foreach (ExpectedCompilerInput input in inputs)
        {
            reducer.Observe(new FileNameMapped(start.ProcessId, fileKey, input.Path));
            reducer.Observe(new FileOpened(start.ProcessId, fileKey));
            reducer.Observe(new FileRead(start.ProcessId, fileKey, 0, input.Bytes));
            fileKey++;
        }
        reducer.Observe(new ProcessStopped(start.ProcessId, 0, childKey));
        return reducer.Complete();
    }
}

/// <summary>
/// Order-independent rendezvous for an armed observer and the host's suspended child.
/// A start event is not admitted until its PID and creation time match the callback.
/// </summary>
internal sealed class HostedChildCorrelation
{
    private readonly object _gate = new();
    private readonly string _expectedImagePath;
    private readonly int _expectedParentPid;
    private readonly ulong _expectedParentKey;
    private HostedChildIdentity? _host;
    private NormalizedProcessStart? _start;
    private string? _refusal;

    public HostedChildCorrelation(int expectedParentPid, ulong expectedParentKey, string expectedImagePath)
    {
        _expectedParentPid = expectedParentPid;
        _expectedParentKey = expectedParentKey;
        _expectedImagePath = expectedImagePath;
    }

    public string? Refusal { get { lock (_gate) return _refusal; } }
    public HostedChildIdentity? HostIdentity { get { lock (_gate) return _host; } }

    public bool BindHost(HostedChildIdentity identity)
    {
        lock (_gate)
        {
            if (identity.ProcessId == 0 || identity.CreationTimeFileTimeUtc <= 0 || _host is not null)
                return Fail("HostChildIdentityInvalidOrDuplicate");
            _host = identity;
            return MatchIfReady();
        }
    }

    public bool ObserveStart(NormalizedProcessStart start)
    {
        lock (_gate)
        {
            if (start.ProcessId <= 0 || start.ProcessKey == 0 || start.CreationTimeFileTimeUtc <= 0)
                return Fail("CscProcessIdentityUnavailable");
            if (start.ParentProcessId != _expectedParentPid || start.ParentProcessKey != _expectedParentKey ||
                !ImageNameEquals(start.ImagePath, _expectedImagePath))
                return Fail("CscProcessIdentityMismatch");
            if (_start is not null) return Fail("MultipleMatchingCscChildren");
            _start = start;
            return MatchIfReady();
        }
    }

    public NormalizedProcessStart? MatchedStart
    {
        get { lock (_gate) return _refusal is null && _host is not null && _start is not null ? _start : null; }
    }

    private bool MatchIfReady()
    {
        if (_host is null || _start is null) return true;
        if (_host.ProcessId != (uint)_start.ProcessId ||
            _host.CreationTimeFileTimeUtc != _start.CreationTimeFileTimeUtc)
            return Fail("CscProcessIdentityMismatch");
        return true;
    }

    private bool Fail(string code) { _refusal ??= code; return false; }

    private static bool ImageNameEquals(string observed, string expected)
    {
        try
        {
            string left = Path.GetFullPath(observed.Replace('/', '\\'));
            string right = Path.GetFullPath(expected.Replace('/', '\\'));
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        { return false; }
    }
}

internal sealed record KernelFileIoRequest(
    int ProcessId,
    ulong Irp,
    ulong FileKey,
    string Path,
    long Offset,
    long RequestedBytes,
    bool IsRead);

internal sealed record KernelFileIoCompletion(
    int ProcessId,
    ulong Irp,
    int NtStatus,
    ulong ActualBytes);

internal sealed record CompletedInputRead(string Path, ulong FileKey, long Offset, long BytesRead);

/// <summary>
/// One-capture IRP correlator. It intentionally refuses any pointer reuse, including
/// sequential reuse after a completed operation, because OpEnd has no request generation
/// number and a delayed duplicate could otherwise be joined to a later request.
/// </summary>
internal sealed class OneToOneIrpCorrelator<T> where T : class
{
    private const int MaximumTrackedIrps = 65_536;
    private readonly Dictionary<ulong, T> _pending = [];
    private readonly HashSet<ulong> _seen = [];
    private readonly HashSet<ulong> _completed = [];
    private int _trackedCount;

    public int PendingCount => _pending.Count;

    public bool TryBegin(ulong irp, T request, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(request);
        refusal = null;
        if (irp == 0)
        {
            refusal = "InvalidFileIoIrp";
            return false;
        }
        if (_seen.Contains(irp) || _pending.ContainsKey(irp) || _completed.Contains(irp))
        {
            refusal = "ReusedOrAmbiguousFileIoIrp";
            return false;
        }
        if (_trackedCount >= MaximumTrackedIrps)
        {
            refusal = "TrackedIrpLimitExceeded";
            return false;
        }
        _seen.Add(irp);
        _pending.Add(irp, request);
        _trackedCount++;
        return true;
    }

    public bool TryComplete(ulong irp, out T? request, out string? refusal)
    {
        request = null;
        refusal = null;
        if (irp == 0)
        {
            refusal = "InvalidFileIoIrp";
            return false;
        }
        if (!_pending.Remove(irp, out request))
        {
            if (_completed.Contains(irp)) refusal = "DuplicateOrStaleFileIoCompletion";
            return false;
        }
        _completed.Add(irp);
        return true;
    }
}

/// <summary>
/// Small, testable mapping boundary between TraceEvent payloads and the pure reducer.
/// It intentionally carries only exact expected paths and never serializes raw ETW events.
/// </summary>
internal static class TraceEventAdapterMapping
{
    public static bool TryReadProcessPayloadIdentity(
        ProcessTraceData data,
        ulong parentProcessKey,
        bool requireCreationTime,
        out CscProcessIdentityObservation? identity,
        out string? refusal)
    {
        identity = null;
        refusal = null;
        if (data.DataStart == IntPtr.Zero || data.PointerSize is not (4 or 8) ||
            data.EventDataLength < data.PointerSize + sizeof(int))
        {
            refusal = "UnsupportedProcessEventPayload";
            return false;
        }

        // Process_V2_TypeGroup1 begins with pointer-sized UniqueProcessKey, then the
        // payload ProcessId. TraceEvent.ProcessID is the event-header PID and can be
        // the creator's PID for process-start events, so it is not used as child ID.
        byte[] identityPrefix = new byte[data.PointerSize + sizeof(int)];
        Marshal.Copy(data.DataStart, identityPrefix, 0, identityPrefix.Length);
        if (!TryReadPayloadProcessId(data.Version, data.PointerSize, data.EventDataLength,
                identityPrefix, out int processId, out refusal)) return false;
        ulong processKey = data.UniqueProcessKey;
        if (processId <= 0 || processKey == 0 || data.ParentID <= 0)
        {
            refusal = "ProcessIdentityFieldsMissing";
            return false;
        }

        long creationTimeFileTimeUtc = 0;
        if (requireCreationTime)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                creationTimeFileTimeUtc = process.StartTime.ToUniversalTime().ToFileTimeUtc();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or
                System.ComponentModel.Win32Exception or NotSupportedException)
            {
                refusal = "ProcessCreationTimeUnavailable";
                return false;
            }
            if (creationTimeFileTimeUtc <= 0)
            {
                refusal = "ProcessCreationTimeUnavailable";
                return false;
            }
        }

        string imagePath = data.KernelImageFileName ?? string.Empty;
        if (OperatingSystem.IsWindows()) imagePath = WindowsEtwPath.Normalize(imagePath) ?? string.Empty;
        identity = new CscProcessIdentityObservation(processId, data.ParentID,
            processKey, parentProcessKey, creationTimeFileTimeUtc, imagePath);
        return true;
    }

    public static bool TryReadPayloadProcessId(
        int eventVersion,
        int pointerSize,
        int eventDataLength,
        ReadOnlySpan<byte> payloadPrefix,
        out int processId,
        out string? refusal)
    {
        processId = 0;
        refusal = null;
        if (eventVersion < 2 || pointerSize is not (4 or 8) ||
            eventDataLength < pointerSize + sizeof(int) || payloadPrefix.Length < pointerSize + sizeof(int))
        {
            refusal = "UnsupportedProcessEventPayload";
            return false;
        }
        processId = BinaryPrimitives.ReadInt32LittleEndian(payloadPrefix.Slice(pointerSize, sizeof(int)));
        if (processId <= 0)
        {
            refusal = "ProcessIdentityFieldsMissing";
            return false;
        }
        return true;
    }

    public static bool TryMapProcessStart(
        CscProcessIdentityObservation observed,
        int expectedProcessId,
        int expectedParentProcessId,
        ulong expectedParentProcessKey,
        long expectedCreationTimeFileTimeUtc,
        string expectedImagePath,
        out ProcessStarted? processStarted,
        out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(observed);
        processStarted = null;
        refusal = null;
        if (observed.ProcessId != expectedProcessId || observed.ParentProcessId != expectedParentProcessId ||
            observed.ParentProcessKey != expectedParentProcessKey || observed.ProcessKey == 0 ||
            expectedCreationTimeFileTimeUtc <= 0 ||
            observed.CreationTimeFileTimeUtc != expectedCreationTimeFileTimeUtc ||
            !ImagePathEquals(observed.ImagePath, expectedImagePath))
        {
            refusal = "CscProcessIdentityMismatch";
            return false;
        }

        processStarted = new ProcessStarted(observed.ProcessId, observed.ParentProcessId,
            observed.ProcessKey, observed.ParentProcessKey);
        return true;
    }

    public static bool TryMapProcessStop(
        CscProcessIdentityObservation observed,
        int expectedProcessId,
        ulong expectedProcessKey,
        int expectedParentProcessId,
        string expectedImagePath,
        int exitCode,
        out ProcessStopped? processStopped,
        out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(observed);
        processStopped = null;
        refusal = null;
        if (observed.ProcessId != expectedProcessId || observed.ProcessKey == 0 ||
            observed.ProcessKey != expectedProcessKey || observed.ParentProcessId != expectedParentProcessId ||
            !ImagePathEquals(observed.ImagePath, expectedImagePath))
        {
            refusal = "CscProcessStopIdentityMismatch";
            return false;
        }

        processStopped = new ProcessStopped(observed.ProcessId, exitCode, observed.ProcessKey);
        return true;
    }

    public static bool TryMapFileIoRequest(
        int processId,
        int expectedProcessId,
        ulong irp,
        ulong fileKey,
        string? normalizedPath,
        long offset,
        long requestedBytes,
        bool isRead,
        IReadOnlySet<string> allowedPaths,
        out KernelFileIoRequest? request,
        out string? refusal)
    {
        request = null;
        refusal = null;
        if (processId != expectedProcessId)
            return false;
        if (string.IsNullOrWhiteSpace(normalizedPath))
        {
            refusal = "UnmappedCscFilePath";
            return false;
        }

        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(normalizedPath));
        if (!allowedPaths.Contains(path))
            return false;
        if (irp == 0 || fileKey == 0 || offset < 0 || requestedBytes <= 0 || !isRead)
        {
            refusal = "InvalidAllowlistedFileIoRequest";
            return false;
        }

        request = new KernelFileIoRequest(processId, irp, fileKey, path, offset, requestedBytes, isRead);
        return true;
    }

    public static bool TryMapSuccessfulReadCompletion(
        KernelFileIoRequest request,
        KernelFileIoCompletion completion,
        out CompletedInputRead? completedRead,
        out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(completion);
        completedRead = null;
        refusal = null;
        if (!request.IsRead || request.Irp == 0 || completion.Irp == 0 ||
            completion.Irp != request.Irp || completion.ProcessId != request.ProcessId)
        {
            refusal = "FileIoCompletionMismatch";
            return false;
        }
        if (completion.NtStatus != 0)
        {
            refusal = "FileIoOperationFailed";
            return false;
        }
        if (completion.ActualBytes == 0 || completion.ActualBytes > (ulong)request.RequestedBytes ||
            completion.ActualBytes > long.MaxValue)
        {
            refusal = "InvalidFileIoCompletedByteCount";
            return false;
        }
        long bytesRead = (long)completion.ActualBytes;
        try
        {
            _ = checked(request.Offset + bytesRead);
        }
        catch (OverflowException)
        {
            refusal = "InvalidFileIoCompletedRange";
            return false;
        }

        completedRead = new CompletedInputRead(request.Path, request.FileKey, request.Offset, bytesRead);
        return true;
    }

    private static bool PathEquals(string observedPath, string expectedPath)
    {
        if (string.IsNullOrWhiteSpace(observedPath) || string.IsNullOrWhiteSpace(expectedPath)) return false;
        try
        {
            string observed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(observedPath));
            string expected = Path.TrimEndingDirectorySeparator(Path.GetFullPath(expectedPath));
            return StringComparer.OrdinalIgnoreCase.Equals(observed, expected);
        }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
        catch (PathTooLongException) { return false; }
    }

    private static bool ImagePathEquals(string observedPath, string expectedPath)
    {
        if (string.IsNullOrWhiteSpace(observedPath) || string.IsNullOrWhiteSpace(expectedPath)) return false;
        try
        {
            string observed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(observedPath.Replace('/', '\\')));
            string expected = Path.TrimEndingDirectorySeparator(Path.GetFullPath(expectedPath.Replace('/', '\\')));
            return StringComparer.OrdinalIgnoreCase.Equals(observed, expected);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        { return false; }
    }
}
