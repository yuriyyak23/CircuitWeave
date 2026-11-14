using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.ToolBridge;

/// <summary>
/// Bounded process adapter for trusted local Linux executables, not a sandbox.
/// Path-based Process.Start cannot atomically execute the previously hashed file descriptor.
/// Thus every executable ancestor and file MUST be root-owned, non-symlink and not
/// group/other writable; privileged filesystem attackers and hostile tool code are NO-GO.
/// Working directories remain caller-trusted; tool-specific output paths need separate review.
/// </summary>
public sealed class PinnedProcessToolBridge : IHardwareToolBridge
{
    private readonly IReadOnlyDictionary<string, PinnedTool> _tools;
    // Only narrowly qualified reproducibility keys may pass to the child.
    // Arbitrary extra allowlist entries (including GLIBC_TUNABLES/GCONV_PATH)
    // can alter loader/tool behavior despite an unchanged executable digest.
    private static readonly HashSet<string> QualifiedEnvironmentNames =
        new(["LANG", "LC_ALL", "TZ", "SOURCE_DATE_EPOCH"], StringComparer.Ordinal);
    private readonly HashSet<string> _allowedEnvironment;
    private readonly string[] _protectedRoots;
    private readonly SemaphoreSlim _slots;
    private readonly TimeSpan _maximumTimeout;
    private readonly Action<ToolAuditRecord>? _auditObserver;

    public PinnedProcessToolBridge(IEnumerable<PinnedTool> tools,
        ToolBridgeSecurityOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tools);
        options ??= new ToolBridgeSecurityOptions();
        if (options.MaxConcurrentProcesses is < 1 or > 64 ||
            options.MaximumTimeout <= TimeSpan.Zero ||
            options.MaximumTimeout == Timeout.InfiniteTimeSpan ||
            options.AllowedEnvironmentKeys is null ||
            options.ProtectedArtifactRoots is null)
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidRegistration,
                "Invalid resource or environment policy.");

        _slots = new SemaphoreSlim(options.MaxConcurrentProcesses);
        _maximumTimeout = options.MaximumTimeout;
        _auditObserver = options.AuditObserver;
        _allowedEnvironment = new HashSet<string>(options.AllowedEnvironmentKeys,
            StringComparer.Ordinal);
        if (_allowedEnvironment.Any(key => !ValidEnvironmentName(key) ||
            !QualifiedEnvironmentNames.Contains(key) || ForbiddenEnvironmentName(key)))
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.EnvironmentDenied,
                "Only qualified LANG, LC_ALL, TZ and SOURCE_DATE_EPOCH child environment keys are permitted.");
        _protectedRoots = options.ProtectedArtifactRoots
            .Select(LinuxTrustedExecutablePolicy.NormalizeAbsolute)
            .ToArray();

        Dictionary<string, PinnedTool> registered = new Dictionary<string, PinnedTool>(StringComparer.Ordinal);
        foreach (PinnedTool? tool in tools)
        {
            if (tool is null || !ValidToolId(tool.Id) ||
                tool.ExecutablePath is null || tool.Sha256 is null ||
                tool.Sha256.Length != 64 || !tool.Sha256.All(Uri.IsHexDigit))
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidRegistration,
                    "Tool requires a valid ID, absolute canonical executable and SHA-256.");
            string executablePath = LinuxTrustedExecutablePolicy.NormalizeAbsolute(tool.ExecutablePath);
            if (!registered.TryAdd(tool.Id, new PinnedTool(tool.Id, executablePath,
                tool.Sha256.ToLowerInvariant())))
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.DuplicateId,
                    "Duplicate logical tool ID.");
        }
        _tools = registered;
    }

    public async Task<ToolInvocationResult> InvokeAsync(
        ToolInvocation invocation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ValidToolId(invocation.ToolId))
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                "Invocation tool ID is missing or invalid.");
        if (!_tools.TryGetValue(invocation.ToolId, out PinnedTool? tool))
            throw new UnregisteredToolException(invocation.ToolId);

        if (invocation.Timeout <= TimeSpan.Zero ||
            invocation.Timeout == Timeout.InfiniteTimeSpan ||
            invocation.Timeout > _maximumTimeout ||
            invocation.MaxCapturedCharacters is < 1 or > 8_388_608)
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                "Timeout and output bounds must be finite and within instance limits.");

        // Snapshot caller-owned mutable collections before the first await.
        if (invocation.Arguments is null || invocation.Arguments.Count > 256)
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                "Invalid argument count.");
        string[] arguments = invocation.Arguments.ToArray();
        if (arguments.Any(arg => arg is null || arg.Contains('\0') || arg.Length > 8192) ||
            arguments.Sum(arg => (long)arg.Length) > 65_536)
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                "Tool argument length or syntax is invalid.");

        string workingDirectory = LinuxTrustedExecutablePolicy.NormalizeAbsolute(invocation.WorkingDirectory);
        Dictionary<string, string> environment = new Dictionary<string, string>(StringComparer.Ordinal);
        if (invocation.Environment is not null)
        {
            if (invocation.Environment.Count > 32)
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.EnvironmentDenied,
                    "Too many environment entries.");
            foreach ((string? key, string? value) in invocation.Environment)
            {
                if (!ValidEnvironmentName(key) || ForbiddenEnvironmentName(key) ||
                    !_allowedEnvironment.Contains(key) || value is null ||
                    value.Contains('\0') || value.Length > 4096 ||
                    !QualifiedEnvironmentValue(key, value) || !environment.TryAdd(key, value))
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.EnvironmentDenied,
                        "Child environment variable is invalid or not allowlisted.");
            }
        }

        ValidateProtectedPaths(workingDirectory, arguments);
        // Total runtime includes queue wait, executable SHA-256 and process I/O.
        using CancellationTokenSource timeout = new CancellationTokenSource(invocation.Timeout);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        Stopwatch elapsed = Stopwatch.StartNew();
        try
        {
            await _slots.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested &&
            !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(ToolBridgeDiagnosticCodes.TimedOut +
                ": deadline exceeded while waiting for process slot.");
        }
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            LinuxTrustedExecutablePolicy.RequireTrustedExecutable(tool.ExecutablePath);
            LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory(workingDirectory);

            string digest;
            try
            {
                await using FileStream executable = new FileStream(tool.ExecutablePath,
                    FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
                digest = Convert.ToHexString(
                    await SHA256.HashDataAsync(executable, linked.Token).ConfigureAwait(false))
                    .ToLowerInvariant();
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException
                or UnauthorizedAccessException)
            {
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.MissingExecutable,
                    "Unable to read pinned executable.");
            }
            if (!string.Equals(digest, tool.Sha256, StringComparison.Ordinal))
                throw new ToolPinMismatchException(tool.Id);

            // Repeat policy after hash. Safety against path replacement depends on the trusted
            // root-owned path chain; this is NOT atomic execveat/fexecve.
            LinuxTrustedExecutablePolicy.RequireTrustedExecutable(tool.ExecutablePath);
            linked.Token.ThrowIfCancellationRequested();

            string inputDigest = ToolInvocationFingerprint.InvocationDigest(
                tool.Id, tool.ExecutablePath, digest, arguments, workingDirectory, environment,
                invocation.Timeout, invocation.MaxCapturedCharacters);
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = tool.ExecutablePath,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = false,
                CreateNoWindow = true
            };
            foreach (string? argument in arguments) startInfo.ArgumentList.Add(argument);
            startInfo.Environment.Clear();
            foreach ((string? key, string? value) in environment) startInfo.Environment.Add(key, value);

            using Process process = new Process { StartInfo = startInfo };
            linked.Token.ThrowIfCancellationRequested();
            try
            {
                if (!process.Start())
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.StartFailed,
                        "Pinned process could not start.");
            }
            catch (Exception error) when (error is Win32Exception or FileNotFoundException
                or UnauthorizedAccessException)
            {
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.StartFailed,
                    "Pinned process start failed.");
            }

            using CancellationTokenRegistration killRegistration = linked.Token.Register(() => TryKillTree(process));
            Task<(string Text, bool Truncated)> stdoutTask = DrainAsync(process.StandardOutput, invocation.MaxCapturedCharacters,
                linked.Token, () => TryKillTree(process));
            Task<(string Text, bool Truncated)> stderrTask = DrainAsync(process.StandardError, invocation.MaxCapturedCharacters,
                linked.Token, () => TryKillTree(process));
            try
            {
                await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
                // Descendants can retain inherited pipes even after parent exit: enforce deadline
                // on both drains too, never await them indefinitely.
                (string Text, bool Truncated)[] outputs = await Task.WhenAll(stdoutTask, stderrTask)
                    .WaitAsync(linked.Token).ConfigureAwait(false);
                bool truncated = outputs[0].Truncated || outputs[1].Truncated;
                string code = truncated ? ToolBridgeDiagnosticCodes.OutputLimit :
                    process.ExitCode == 0 ? ToolBridgeDiagnosticCodes.Success :
                    ToolBridgeDiagnosticCodes.NonzeroExit;
                ToolAuditRecord audit = new ToolAuditRecord(tool.Id, digest, inputDigest,
                    ToolInvocationFingerprint.TextDigest(outputs[0].Text),
                    ToolInvocationFingerprint.TextDigest(outputs[1].Text),
                    process.ExitCode, code, truncated, elapsed.ElapsedMilliseconds);
                _auditObserver?.Invoke(audit);
                return new ToolInvocationResult(tool.Id, digest, process.ExitCode,
                    outputs[0].Text, outputs[1].Text, elapsed.Elapsed, truncated)
                {
                    Audit = audit
                };
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                TryKillTree(process);
                await ReapAsync(process).ConfigureAwait(false);
                bool externallyCanceled = cancellationToken.IsCancellationRequested;
                string diagnostic = externallyCanceled ?
                    ToolBridgeDiagnosticCodes.Canceled : ToolBridgeDiagnosticCodes.TimedOut;
                _auditObserver?.Invoke(new ToolAuditRecord(tool.Id, digest, inputDigest,
                    null, null, process.HasExited ? process.ExitCode : null,
                    diagnostic, false, elapsed.ElapsedMilliseconds));
                if (externallyCanceled) throw;
                throw new TimeoutException(diagnostic + ": pinned process exceeded total deadline.");
            }
            finally
            {
                // Closing redirected streams also releases readers when a descendant holds a pipe.
                // The tree-kill API alone is not reliable containment of detached/orphaned children.
                if (!process.HasExited) TryKillTree(process);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested &&
            !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(ToolBridgeDiagnosticCodes.TimedOut +
                ": deadline exceeded during executable validation.");
        }
        finally
        {
            _slots.Release();
        }
    }

    private void ValidateProtectedPaths(string workingDirectory, IReadOnlyList<string> arguments)
    {
        foreach (string root in _protectedRoots)
        {
            if (LinuxTrustedExecutablePolicy.IsWithin(workingDirectory, root))
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.ProtectedArtifact,
                    "Working directory must not overlap protected artifact roots.");
            // Lexical defense for direct path/--key=path args, not a semantic policy for
            // arbitrary tool options, filenames inside files or symlink output races.
            foreach (string argument in arguments)
            {
                string candidate = argument;
                int equals = candidate.IndexOf('=');
                if (equals >= 0) candidate = candidate[(equals + 1)..];
                if (!Path.IsPathFullyQualified(candidate)) continue;
                string absolute = Path.GetFullPath(candidate);
                if (LinuxTrustedExecutablePolicy.IsWithin(absolute, root))
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.ProtectedArtifact,
                        "An explicit tool path overlaps a protected artifact root.");
            }
        }
    }

    private static bool ValidToolId(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 128 &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    private static bool ValidEnvironmentName(string? key) =>
        !string.IsNullOrEmpty(key) && key.Length <= 64 &&
        (char.IsAsciiLetter(key[0]) || key[0] == '_') &&
        key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    // Values are part of the trust boundary as well: glibc accepts TZ=:/path,
    // while arbitrary locale names can trigger extra locale-module lookups.
    private static bool QualifiedEnvironmentValue(string key, string value) =>
        key switch
        {
            "LANG" or "LC_ALL" => value is "C" or "POSIX" or "C.UTF-8" or "en_US.UTF-8",
            "TZ" => value is "UTC" or "Etc/UTC",
            "SOURCE_DATE_EPOCH" =>
                long.TryParse(value, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out long epoch) &&
                epoch >= 0 && value.All(char.IsAsciiDigit),
            _ => false
        };

    private static bool ForbiddenEnvironmentName(string key) =>
        key is "PATH" or "HOME" or "ENV" or "BASH_ENV" or "TMPDIR" or "PYTHONPATH"
            or "PYTHONHOME" or "RUBYOPT" or "PERL5OPT" or "NODE_OPTIONS" ||
        key.StartsWith("LD_", StringComparison.Ordinal) ||
        key.StartsWith("DYLD_", StringComparison.Ordinal) ||
        key.StartsWith("DOTNET_", StringComparison.Ordinal) ||
        key.StartsWith("COMPlus_", StringComparison.Ordinal);

    private static async Task<(string Text, bool Truncated)> DrainAsync(
        StreamReader reader, int limit, CancellationToken token, Action abort)
    {
        char[] buffer = new char[4096];
        StringBuilder output = new StringBuilder(Math.Min(limit, 4096));
        while (true)
        {
            int count = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (count == 0) return (output.ToString(), false);
            int remaining = limit - output.Length;
            int accepted = Math.Min(count, Math.Max(0, remaining));
            if (accepted > 0) output.Append(buffer, 0, accepted);
            if (accepted != count)
            {
                abort();
                return (output.ToString(), true);
            }
        }
    }

    private static void TryKillTree(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (Win32Exception) { }
        catch (NotSupportedException) { }
    }

    private static async Task ReapAsync(Process process)
    {
        try
        {
            await process.WaitForExitAsync(CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (TimeoutException) { }
        catch (InvalidOperationException) { }
    }
}
