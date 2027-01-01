using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.ToolBridge;

/// <summary>Domain-separated, length-prefixed UTF-8 digests. No process-wide mutable state.</summary>
internal static class ToolInvocationFingerprint
{
    public static string InvocationDigest(string toolId, string executablePath, string executableDigest,
        IReadOnlyList<string> arguments, string directory,
        IReadOnlyDictionary<string, string> environment,
        TimeSpan timeout, int maxCapturedCharacters)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, "cw-toolbridge-input/v2");
        Append(hash, toolId);
        Append(hash, executablePath); // argv[0] / $ORIGIN can change multicall tool behavior
        Append(hash, executableDigest);
        Append(hash, directory);
        Append(hash, timeout.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Append(hash, maxCapturedCharacters.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Append(hash, arguments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (string argument in arguments) Append(hash, argument);
        Append(hash, environment.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (KeyValuePair<string, string> pair in environment.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            Append(hash, pair.Key);
            Append(hash, pair.Value);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    public static string TextDigest(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    public static string AuditDigest(ToolAuditRecord record)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, "cw-toolbridge-audit/v1");
        Append(hash, record.ToolId);
        Append(hash, record.ExecutableSha256);
        Append(hash, record.InputSha256);
        Append(hash, record.StdoutSha256 ?? "");
        Append(hash, record.StderrSha256 ?? "");
        Append(hash, record.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "");
        Append(hash, record.DiagnosticCode);
        Append(hash, record.OutputTruncated ? "true" : "false");
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static void Append(IncrementalHash hash, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
        hash.AppendData(length);
        hash.AppendData(bytes);
    }
}

/// <summary>Replays the successful EXT03 ToolBridge audit fingerprint from pinned inputs.</summary>
public static class ToolAuditReplay
{
    /// <summary>Checks the child executable that the fixed Sky130HD Yosys script invokes.</summary>
    public static async Task RequirePinnedSky130HdAbcAsync(string path, string sha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!CanonicalLinuxPath(path, allowRoot: false) || !IsDigest(sha256) ||
            !path.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '_' or '-'))
            throw new ArgumentException("Expected a pinned ABC executable at a canonical Linux path.");
        LinuxTrustedExecutablePolicy.RequireTrustedExecutable(path);
        await using var executable = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.Asynchronous);
        if (executable.Length is < 1 or > 134_217_728 ||
            Convert.ToHexStringLower(await SHA256.HashDataAsync(executable, token).ConfigureAwait(false)) != sha256)
            throw new ToolPinMismatchException("abc");
        LinuxTrustedExecutablePolicy.RequireTrustedExecutable(path);
    }

    /// <summary>Builds the bounded Sky130HD Yosys mapping invocation from content pins.</summary>
    public static ToolInvocation Sky130HdMappingInvocation(string workspace, string rtlSha256,
        string libertySha256, string abcExecutablePath)
    {
        if (!CanonicalLinuxPath(workspace, allowRoot: true) || !IsDigest(rtlSha256) ||
            !IsDigest(libertySha256) || !CanonicalLinuxPath(abcExecutablePath, allowRoot: false) ||
            !abcExecutablePath.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '_' or '-'))
            throw new ArgumentException("Expected canonical Linux paths, an ASCII ABC path and lowercase SHA-256 pins.");

        string script = $"read_verilog -sv rtl_{rtlSha256}.sv; synth -top cw_cpu_window -noabc; " +
            $"dfflibmap -liberty lib_{libertySha256}.lib; abc -exe {abcExecutablePath} -liberty lib_{libertySha256}.lib; " +
            "clean; write_verilog -noattr -noexpr /dev/stdout";
        // PinnedProcessToolBridge bounds each argument at 8192 characters and total at 65536.
        if (script.Length > 8192)
            throw new ArgumentException("Sky130HD mapping script exceeds the ToolBridge argument limit.");
        return new ToolInvocation("yosys", ["-Q", "-T", "-q", "-p", script], workspace,
            TimeSpan.FromSeconds(120), 8_388_608, new Dictionary<string, string>());
    }

    /// <summary>Replays the successful mapping audit using lexical pins only.</summary>
    public static string Sky130HdMappingSuccessDigest(string executable, string executableSha256,
        string workspace, string rtlSha256, string libertySha256, string abcExecutablePath,
        string stdoutSha256, string stderrSha256)
    {
        if (!CanonicalLinuxPath(executable, allowRoot: false) || !IsDigest(executableSha256) ||
            !IsDigest(stdoutSha256) || !IsDigest(stderrSha256))
            throw new ArgumentException("Expected a canonical Linux executable and lowercase SHA-256 pins.");
        ToolInvocation invocation = Sky130HdMappingInvocation(workspace, rtlSha256, libertySha256, abcExecutablePath);
        string input = ToolInvocationFingerprint.InvocationDigest(invocation.ToolId, executable,
            executableSha256, invocation.Arguments, invocation.WorkingDirectory, invocation.Environment!,
            invocation.Timeout, invocation.MaxCapturedCharacters);
        return ToolInvocationFingerprint.AuditDigest(new ToolAuditRecord(invocation.ToolId,
            executableSha256, input, stdoutSha256, stderrSha256, 0, ToolBridgeDiagnosticCodes.Success, false, 0));
    }

    /// <summary>Executable pin for the clocked firtool profile.</summary>
    public const string ClockedFirtoolExecutableSha256 =
        "bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2";

    /// <summary>Builds the exact invocation shared by clocked export and cold audit replay.</summary>
    public static ToolInvocation ClockedFirtoolInvocation(bool version, string workspace, string mlirSha256)
    {
        if (!CanonicalLinuxPath(workspace, allowRoot: true) || !IsDigest(mlirSha256))
            throw new ArgumentException("Expected a canonical Linux workspace and a lowercase MLIR SHA-256.");
        IReadOnlyList<string> arguments = version
            ? ["--version"] : ["--format=mlir", "--verilog", "cw_" + mlirSha256 + ".mlir", "-o", "-"];
        return new ToolInvocation("firtool", arguments, workspace, TimeSpan.FromSeconds(120),
            version ? 16_384 : 1_048_576, new Dictionary<string, string>());
    }

    /// <summary>Replays a successful, untruncated clocked firtool audit without filesystem access.</summary>
    public static string ClockedFirtoolSuccessDigest(bool version, string executable, string workspace,
        string mlirSha256, string stdoutSha256, string stderrSha256)
    {
        if (!CanonicalLinuxPath(executable, allowRoot: false) || !IsDigest(stdoutSha256) || !IsDigest(stderrSha256))
            throw new ArgumentException("Expected canonical Linux executable and lowercase output SHA-256 pins.");
        ToolInvocation invocation = ClockedFirtoolInvocation(version, workspace, mlirSha256);
        string input = ToolInvocationFingerprint.InvocationDigest(invocation.ToolId, executable,
            ClockedFirtoolExecutableSha256, invocation.Arguments, invocation.WorkingDirectory,
            invocation.Environment!, invocation.Timeout, invocation.MaxCapturedCharacters);
        return ToolInvocationFingerprint.AuditDigest(new ToolAuditRecord(invocation.ToolId,
            ClockedFirtoolExecutableSha256, input, stdoutSha256, stderrSha256, 0,
            ToolBridgeDiagnosticCodes.Success, false, 0));
    }

    /// <summary>
    /// Computes the same digest as ToolAuditRecord.DeterministicDigest for an
    /// untruncated successful invocation with an empty child environment.
    /// Paths are checked lexically as Linux paths, including on Windows.
    /// </summary>
    public static string SuccessDigest(ToolInvocation invocation, string executablePath,
        string binarySha256, string stdoutSha256, string stderrSha256)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        if (invocation.ToolId is not ("iverilog" or "vvp") ||
            !CanonicalLinuxPath(executablePath, allowRoot: false) ||
            !CanonicalLinuxPath(invocation.WorkingDirectory, allowRoot: true) ||
            !IsDigest(binarySha256) || !IsDigest(stdoutSha256) || !IsDigest(stderrSha256) ||
            invocation.Environment is { Count: > 0 } ||
            invocation.Timeout <= TimeSpan.Zero || invocation.Timeout > TimeSpan.FromMinutes(5) ||
            (invocation.MaxCapturedCharacters != 262_144 &&
                (invocation.ToolId != "vvp" || invocation.MaxCapturedCharacters != 2_097_152)) ||
            invocation.Arguments is null || invocation.Arguments.Count > 256)
            throw new ArgumentException("Expected a bounded EXT03 invocation and canonical Linux pins.", nameof(invocation));

        string[] arguments = invocation.Arguments.ToArray();
        if (arguments.Any(arg => arg is null || arg.Contains('\0') || arg.Length > 8192) ||
            arguments.Sum(arg => (long)arg.Length) > 65_536)
            throw new ArgumentException("Invalid ToolBridge arguments.", nameof(invocation));

        string input = ToolInvocationFingerprint.InvocationDigest(invocation.ToolId, executablePath,
            binarySha256, arguments, invocation.WorkingDirectory, new Dictionary<string, string>(),
            invocation.Timeout, invocation.MaxCapturedCharacters);
        var audit = new ToolAuditRecord(invocation.ToolId, binarySha256, input, stdoutSha256,
            stderrSha256, 0, ToolBridgeDiagnosticCodes.Success, false, 0);
        return ToolInvocationFingerprint.AuditDigest(audit);
    }

    private static bool IsDigest(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    private static bool CanonicalLinuxPath(string? path, bool allowRoot) =>
        path is { Length: > 0 and <= 4096 } && path[0] == '/' &&
        !path.Contains('\\') && !path.Any(char.IsControl) &&
        (path == "/" ? allowRoot : path[1..].Split('/').All(part => part.Length > 0 && part is not ("." or "..")));
}
