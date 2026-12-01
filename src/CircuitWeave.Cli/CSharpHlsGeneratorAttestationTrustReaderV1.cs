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

        string path = options[Names[0]];
        string expectedSha = options[Names[1]];
        string keyId = options[Names[2]];
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path ||
            keyId.Length is < 1 or > 128 || expectedSha.Length != 64 || !expectedSha.All(Uri.IsHexDigit))
        {
            error = "Pinned generator attestation trust key path, SHA-256 or key id is invalid.";
            return false;
        }

        try
        {
            FileInfo info = new(path);
            if (!info.Exists || info.LinkTarget is not null || info.Length is < 1 or > MaximumKeyBytes)
            {
                error = "Pinned generator attestation public key must be a bounded regular non-linked file.";
                return false;
            }
            for (DirectoryInfo? parent = info.Directory; parent is not null; parent = parent.Parent)
            {
                if (parent.LinkTarget is not null)
                {
                    error = "Pinned generator attestation public-key path has a linked parent directory.";
                    return false;
                }
            }

            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length != info.Length || !CryptographicOperations.FixedTimeEquals(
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
