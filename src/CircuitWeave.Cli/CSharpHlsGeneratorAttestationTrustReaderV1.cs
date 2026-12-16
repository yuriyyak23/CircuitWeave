using System.Security.Cryptography;

namespace CircuitWeave.Cli;

/// <summary>Reads the externally pinned public key used to confirm generator observations.</summary>
internal static class CSharpHlsGeneratorAttestationTrustReaderV1
{
    private const int MaximumKeyBytes = 16 * 1024;
    private static readonly string[] Names =
    [
        "--generator-attestation-public-key",
        "--generator-attestation-public-key-sha256",
        "--generator-attestation-key-id"
    ];

    public static bool TryRead(IReadOnlyDictionary<string, string> options,
        out CSharpHlsGeneratorAttestationTrustV1? trust, out string? error)
    {
        trust = null;
        error = null;
        int present = Names.Count(options.ContainsKey);
        if (present == 0) return true;
        if (present != Names.Length)
        {
            error = "The generator attestation trust key, SHA-256 pin and key id must be supplied together.";
            return false;
        }

        return TryRead(options[Names[0]], options[Names[1]], options[Names[2]], out trust, out error);
    }

    internal static bool TryRead(string path, string expectedSha, string keyId,
        out CSharpHlsGeneratorAttestationTrustV1? trust, out string? error)
    {
        trust = null;
        error = null;
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path ||
            keyId.Length is < 1 or > 128 || expectedSha.Length != 64 || !expectedSha.All(Uri.IsHexDigit))
        {
            error = "Pinned generator attestation trust key path, SHA-256 or key id is invalid.";
            return false;
        }

        try
        {
            FileInfo info = new(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                info.Length is < 1 or > MaximumKeyBytes)
            {
                error = "Pinned generator attestation public key must be a bounded regular non-linked file.";
                return false;
            }
            for (DirectoryInfo? parent = info.Directory; parent is not null; parent = parent.Parent)
            {
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    error = "Pinned generator attestation public-key path has a linked parent directory.";
                    return false;
                }
            }

            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: MaximumKeyBytes, FileOptions.SequentialScan);
            long pinnedLength = stream.Length;
            if (pinnedLength is < 1 or > MaximumKeyBytes || pinnedLength != info.Length)
            {
                error = "Pinned generator attestation public key changed or exceeds its byte bound.";
                return false;
            }
            byte[] bytes = new byte[(int)pinnedLength];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(bytes), Convert.FromHexString(expectedSha)))
            {
                error = "Pinned generator attestation public key differs from its external SHA-256.";
                return false;
            }
            trust = new(keyId, bytes, expectedSha.ToLowerInvariant());
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            ArgumentException or FormatException or CryptographicException)
        {
            error = "Pinned generator attestation public key could not be read: " + exception.Message;
            return false;
        }
    }
}
