using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.RoslynSandbox;

/// <summary>Canonical bounded transport for a frozen generator request between Core and its host.</summary>
public static class RoslynGeneratorSandboxRequestJsonV1
{
    private sealed record BlobDocument(string SandboxRelativePath, string VirtualPath, string Sha256, byte[] Bytes);
    private sealed record RequestDocument(string Schema, string RequestDigest, BlobDocument Profile,
        BlobDocument[] Sources, BlobDocument[] References, BlobDocument[] Analyzers,
        BlobDocument[] AdditionalFiles, BlobDocument[] AnalyzerConfigs, BlobDocument[] EmbeddedFiles,
        RoslynSandboxPin Roslyn, RoslynSandboxPin Runtime, RoslynSandboxPin Driver,
        RoslynSandboxLimits Limits);

    /// <summary>Versioned transport envelope schema ID.</summary>
    public const string Schema = "circuitweave.roslyn-generator-sandbox-request-document/v1";
    /// <summary>Maximum UTF-8 JSON bytes including base64 expansion of all bounded frozen inputs.</summary>
    public const int MaximumDocumentBytes = 768 * 1024 * 1024;

    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 16
    };

    /// <summary>Serializes a frozen request to deterministic UTF-8 JSON for host transport.</summary>
    public static byte[] SerializeCanonical(RoslynGeneratorSandboxRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.AnalyzerDependencies.IsDefaultOrEmpty)
            throw new InvalidOperationException("Analyzer dependency inputs require generator request document v2.");
        RequestDocument document = ToDocument(request);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document, Strict);
        if (bytes.Length is < 1 or > MaximumDocumentBytes)
            throw new InvalidDataException("Frozen generator request document exceeds its byte bound.");
        return bytes;
    }

    /// <summary>Verifies the outer SHA, canonical encoding and inner request digest before returning immutable inputs.</summary>
    public static RoslynGeneratorSandboxRequest Read(ReadOnlySpan<byte> bytes, string expectedSha256)
    {
        if (bytes.Length is < 1 or > MaximumDocumentBytes || !RoslynGeneratorSandboxRequest.ValidSha(expectedSha256) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("Frozen generator request document size or external SHA-256 is invalid.");
        RejectDuplicateProperties(bytes);
        RequestDocument document;
        try
        {
            document = JsonSerializer.Deserialize<RequestDocument>(bytes, Strict)
                ?? throw new InvalidDataException("Frozen generator request document is empty.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Frozen generator request document is malformed.", ex); }
        if (document.Schema != Schema || !RoslynGeneratorSandboxRequest.ValidSha(document.RequestDigest) ||
            document.Profile is null || document.Sources is null || document.References is null ||
            document.Analyzers is null || document.AdditionalFiles is null || document.AnalyzerConfigs is null ||
            document.EmbeddedFiles is null || document.Roslyn is null || document.Runtime is null ||
            document.Driver is null || document.Limits is null)
            throw new InvalidDataException("Frozen generator request document fields are incomplete or unsupported.");

        RoslynGeneratorSandboxRequest request;
        try
        {
            request = new(ToBlob(document.Profile), document.Sources.Select(ToBlob),
                document.References.Select(ToBlob), document.Analyzers.Select(ToBlob),
                document.AdditionalFiles.Select(ToBlob), document.Roslyn, document.Runtime,
                document.Driver, document.Limits, document.AnalyzerConfigs.Select(ToBlob),
                document.EmbeddedFiles.Select(ToBlob));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException)
        { throw new InvalidDataException("Frozen generator request document violates the bounded request contract.", ex); }
        if (!string.Equals(request.RequestDigest, document.RequestDigest, StringComparison.Ordinal) ||
            !SerializeCanonical(request).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Frozen generator request digest or canonical encoding is invalid.");
        return request;
    }

    private static RequestDocument ToDocument(RoslynGeneratorSandboxRequest request) => new(
        Schema, request.RequestDigest, ToDocument(request.Profile), request.Sources.Select(ToDocument).ToArray(),
        request.References.Select(ToDocument).ToArray(), request.Analyzers.Select(ToDocument).ToArray(),
        request.AdditionalFiles.Select(ToDocument).ToArray(), request.AnalyzerConfigs.Select(ToDocument).ToArray(),
        request.EmbeddedFiles.Select(ToDocument).ToArray(), request.Roslyn, request.Runtime,
        request.Driver, request.Limits);

    private static BlobDocument ToDocument(RoslynSandboxBlob blob) =>
        new(blob.SandboxRelativePath, blob.VirtualPath, blob.Sha256, blob.Bytes);

    private static RoslynSandboxBlob ToBlob(BlobDocument blob) => blob is null || blob.Bytes is null
        ? throw new InvalidDataException("Frozen generator request contains a null blob or byte payload.")
        : new(blob.SandboxRelativePath, blob.Bytes, blob.Sha256, blob.VirtualPath);

    private static void RejectDuplicateProperties(ReadOnlySpan<byte> bytes)
    {
        Utf8JsonReader reader = new(bytes, new JsonReaderOptions { MaxDepth = 16 });
        Stack<HashSet<string>> scopes = new();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.StartObject) scopes.Push(new(StringComparer.Ordinal));
            else if (reader.TokenType == JsonTokenType.EndObject) scopes.Pop();
            else if (reader.TokenType == JsonTokenType.PropertyName &&
                (scopes.Count == 0 || !scopes.Peek().Add(reader.GetString()!)))
                throw new InvalidDataException("Frozen generator request document contains duplicate JSON properties.");
        }
    }
}
