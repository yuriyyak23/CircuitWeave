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
