using System.Security.Cryptography;
using System.Text.Json;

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
        out CSharpHlsGeneratorAttestationTrustV1? trust, out string? error, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        trust = null;
        error = null;
        int present = Names.Count(options.ContainsKey);
        bool hasRequests = options.ContainsKey("--generator-request-pins") ||
            options.ContainsKey("--generator-request-pins-sha256");
        if (present == 0 && !hasRequests) return true;
        if (present != Names.Length)
        {
            error = "The generator attestation trust key, SHA-256 pin and key id must be supplied together.";
            return false;
        }

        if (!TryRead(options[Names[0]], options[Names[1]], options[Names[2]], out trust, out error)) return false;
        if (!hasRequests) return true;
        if (!options.TryGetValue("--generator-request-pins", out string? path) ||
            !options.TryGetValue("--generator-request-pins-sha256", out string? sha))
        {
            trust = null;
            error = "Independent generator request inventory requires both path and SHA-256.";
            return false;
        }
        try
        {
            if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path ||
                sha.Length != 64 || !sha.All(Uri.IsHexDigit))
                throw new InvalidDataException("Invalid external generator request inventory pin.");
            FileInfo info = new(path);
            if (!info.Exists || info.Length is < 2 or > 32 * 1024 * 1024 ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Invalid generator request inventory file.");
            for (DirectoryInfo? parent = info.Directory; parent is not null; parent = parent.Parent)
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked generator request inventory path.");
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != info.Length) throw new InvalidDataException("Inventory changed.");
            byte[] bytes = new byte[checked((int)stream.Length)];
            for (int offset = 0; offset < bytes.Length; offset += 65536)
            {
                token.ThrowIfCancellationRequested();
                stream.ReadExactly(bytes.AsSpan(offset, Math.Min(65536, bytes.Length - offset)));
            }
            token.ThrowIfCancellationRequested();
            if (stream.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(bytes), Convert.FromHexString(sha)))
                throw new InvalidDataException("Generator request inventory pin mismatch.");
            using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
                { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 2 ||
                root.GetProperty("schema").GetString() != "circuitweave.csharp-hls-generator-request-pins/v1" ||
                root.GetProperty("requests").ValueKind != JsonValueKind.Array ||
                root.GetProperty("requests").GetArrayLength() > 256)
                throw new InvalidDataException("Invalid generator request inventory schema.");
            Dictionary<string, ReadOnlyMemory<byte>> requests = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement row in root.GetProperty("requests").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (row.ValueKind != JsonValueKind.Object || row.EnumerateObject().Count() != 2)
                    throw new InvalidDataException("Invalid generator request inventory row.");
                string pin = row.GetProperty("sha256").GetString()!;
                byte[] request = row.GetProperty("base64").GetBytesFromBase64();
                if (pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit) ||
                    request.Length is < 2 or > 16 * 1024 * 1024 ||
                    !CryptographicOperations.FixedTimeEquals(SHA256.HashData(request), Convert.FromHexString(pin)) ||
                    !requests.TryAdd(pin.ToLowerInvariant(), request))
                    throw new InvalidDataException("Duplicate or mismatched generator request inventory pin.");
            }
            token.ThrowIfCancellationRequested();
            trust = trust! with { PinnedSandboxRequests = requests };
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or ArgumentException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            trust = null;
            error = "Generator request inventory refused: " + ex.Message;
            return false;
        }
    }

    internal static bool TryRead(string path, string expectedSha, string keyId,
        out CSharpHlsGeneratorAttestationTrustV1? trust, out string? error)
    {
        trust = null;
        error = null;
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path ||
            string.IsNullOrWhiteSpace(keyId) || keyId.Length > 128 || keyId.Any(char.IsControl) ||
            expectedSha.Length != 64 || !expectedSha.All(Uri.IsHexDigit))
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
