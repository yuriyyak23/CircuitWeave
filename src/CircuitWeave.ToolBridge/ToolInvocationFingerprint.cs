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
