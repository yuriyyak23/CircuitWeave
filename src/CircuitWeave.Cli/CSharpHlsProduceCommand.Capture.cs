using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private sealed record CaptureReceipt(string Schema, string RunId, string CaptureSha256,
        string SnapshotSha256, string RequestSha256, string? ScalarRequestSha256, string CscLogSha256,
        string CompilerSha256, string ResponseSha256, string TargetInputReceiptSha256, string ProjectSha256,
        string Configuration, string TargetFramework, string SdkVersion, string BuildRunId, string NodeKey,
        string ReceiptSha256);

    // HB authenticates the raw snapshot JSON and typed envelope. Its address
    // must never be substituted for the Core semantic snapshot digest.
    internal static (string Snapshot, string? Graph) BridgeIdentity(CSharpHlsRequestV2 request,
        JsonElement snapshot, bool includeGraph)
    {
        if (request.CaptureSha256 is not { } capture || request.Snapshot.ProjectSha256 is not { } project ||
            !Digest(capture) || !Digest(project))
            throw new InvalidDataException("A retained HB request needs capture and project pins.");
        static string Hash(object value)
        {
            using SHA256 sha = SHA256.Create();
            using CryptoStream sink = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
            JsonSerializer.Serialize(sink, value);
            sink.FlushFinalBlock();
            return Convert.ToHexStringLower(sha.Hash!);
        }
        return (Hash(new
        {
            domain = "hardwarebridge/core-hls-compilation-snapshot/v1",
            schema = request.SchemaVersion, profile = request.ProfileId, configuration = request.Configuration,
            captureSha256 = capture.ToLowerInvariant(), projectSha256 = project.ToLowerInvariant(),
            snapshot, toolchain = request.Toolchain, sourceIdentity = request.SourceIdentity
        }), includeGraph ? Hash(new { domain = "hardwarebridge/compiler-graph/v1", snapshot }) : null);
    }

    private static (string Snapshot, string? Graph, string? Scalar)? ReadBridgeIdentity(
        Dictionary<string, string> options, byte[] bytes, CSharpHlsRequestV2 request, bool transition, bool segmented, bool borrowed = false)
    {
        bool graph = borrowed || options.ContainsKey("--bridge-workspace");
        if (!graph && !options.ContainsKey("--capture-receipt")) return null;
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 17, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        JsonElement scalar = transition ? root.GetProperty("request") : root;
        (string Snapshot, string? Graph) identity = BridgeIdentity(request, segmented ? root : scalar.GetProperty("snapshot"), graph);
        return (identity.Snapshot, identity.Graph, transition ? root.GetProperty("requestSha256").GetString() : null);
    }

    // Independent wire reader. The external pin binds content, it does not authorize the compiler.
    private static StudioSupplementArtifact[] ReadCaptureReceipt(Dictionary<string, string> options,
        string requestSha256, CSharpHlsRequestV2 request, (string Snapshot, string? Graph, string? Scalar)? identity,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool supplied = options.TryGetValue("--capture-receipt", out string? path);
        if (!options.TryGetValue("--capture-receipt-sha256", out string? pin) && !supplied) return [];
        if (path is null || !Path.IsPathFullyQualified(path) || !Digest(pin))
            throw new InvalidDataException("A capture receipt requires an absolute path and SHA-256 pin.");
        FileInfo receiptFile = new FileInfo(path);
        if (receiptFile.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked capture receipt.");
        for (DirectoryInfo? parent = receiptFile.Directory; parent is not null; parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked capture receipt directory.");
        using FileStream stream = receiptFile.OpenRead();
        long length = stream.Length;
        if (length is < 1 or > 32768) throw new InvalidDataException("Invalid capture receipt size.");
        byte[] payload = new byte[(int)length];
        stream.ReadExactly(payload);
        token.ThrowIfCancellationRequested();
        string hash = Sha(payload);
        if (stream.ReadByte() != -1 || stream.Length != length || !StringComparer.OrdinalIgnoreCase.Equals(hash, pin))
            throw new InvalidDataException("Capture receipt pin mismatch.");
        CaptureReceipt r = JsonSerializer.Deserialize<CaptureReceipt>(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 2,
            AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        }) ?? throw new InvalidDataException("Empty capture receipt.");
        static bool Identity(string? value, int limit) => !string.IsNullOrWhiteSpace(value) &&
            value.Length <= limit && !value.Any(char.IsControl);
        if (r.Schema != "hardwarebridge/csc-request-binding-receipt/v1" ||
            r.RunId is not { Length: 32 } || !r.RunId.All(Uri.IsHexDigit) ||
            !Identity(r.BuildRunId, 128) || !Identity(r.NodeKey, 512) ||
            !Identity(r.Configuration, 64) || !Identity(r.TargetFramework, 128) || !Identity(r.SdkVersion, 64) ||
            !Digest(r.SnapshotSha256) || !Digest(r.RequestSha256) || !Digest(r.ReceiptSha256) ||
            r.ScalarRequestSha256 is not null && !Digest(r.ScalarRequestSha256) ||
            !Digest(r.CscLogSha256) || !Digest(r.CompilerSha256) || !Digest(r.ResponseSha256) ||
            !Digest(r.TargetInputReceiptSha256) || !Digest(r.CaptureSha256) || !Digest(r.ProjectSha256) ||
            r.RequestSha256 != requestSha256 || r.CaptureSha256 != request.CaptureSha256 ||
            r.ProjectSha256 != request.Snapshot.ProjectSha256 || r.Configuration != request.Configuration ||
            r.TargetFramework != request.Snapshot.TargetFramework || r.SdkVersion != request.Toolchain.SdkVersion ||
            r.ReceiptSha256 != Sha(JsonSerializer.SerializeToUtf8Bytes(new
            {
                r.Schema, r.RunId, r.CaptureSha256, r.SnapshotSha256, r.RequestSha256, r.ScalarRequestSha256,
                r.CscLogSha256, r.CompilerSha256, r.ResponseSha256, r.TargetInputReceiptSha256, r.ProjectSha256,
                r.Configuration, r.TargetFramework, r.SdkVersion, r.BuildRunId, r.NodeKey
            })))
            throw new InvalidDataException("Csc receipt does not match the pinned request or project.");
        if (identity is not { } bound || r.ScalarRequestSha256 != bound.Scalar || r.SnapshotSha256 != bound.Snapshot)
            throw new InvalidDataException("Csc receipt scalar request or snapshot mismatch.");
        return [new("csc-capture-binding", StudioArtifactKind.CandidateRunProvenance,
            "csc-capture-binding.json", payload, hash)];
    }
}
