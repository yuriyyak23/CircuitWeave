using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal sealed partial class CSharpHlsCompileService
{
    private sealed record CaptureReceipt(string Schema, string RunId, string CaptureSha256,
        string SnapshotSha256, string RequestSha256, string? ScalarRequestSha256, string CscLogSha256,
        string CompilerSha256, string ResponseSha256, string TargetInputReceiptSha256, string ProjectSha256,
        string Configuration, string TargetFramework, string SdkVersion, string BuildRunId, string NodeKey,
        string ReceiptSha256);

    // Independent wire reader. The external pin binds content, it does not authorize the compiler.
    private static StudioSupplementArtifact[] ReadCaptureReceipt(Dictionary<string, string> options,
        byte[] bytes, string requestSha256, CSharpHlsRequestV2 request, bool transition, bool segmented)
    {
        bool supplied = options.TryGetValue("--capture-receipt", out var path);
        if (!options.TryGetValue("--capture-receipt-sha256", out var pin) && !supplied) return [];
        if (path is null || !Path.IsPathFullyQualified(path) || !Digest(pin))
            throw new InvalidDataException("A capture receipt requires an absolute path and SHA-256 pin.");
        var receiptFile = new FileInfo(path);
        if (receiptFile.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked capture receipt.");
        for (var parent = receiptFile.Directory; parent is not null; parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked capture receipt directory.");
        using var stream = receiptFile.OpenRead();
        if (stream.Length is < 1 or > 32768) throw new InvalidDataException("Invalid capture receipt size.");
        var payload = new byte[(int)stream.Length];
        stream.ReadExactly(payload);
        string hash = Sha(payload);
        if (stream.ReadByte() != -1 || !StringComparer.OrdinalIgnoreCase.Equals(hash, pin))
            throw new InvalidDataException("Capture receipt pin mismatch.");
        var r = JsonSerializer.Deserialize<CaptureReceipt>(payload, new JsonSerializerOptions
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
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 17 });
        var root = document.RootElement;
        if (r.ScalarRequestSha256 != (transition ? root.GetProperty("requestSha256").GetString() : null))
            throw new InvalidDataException("Csc receipt scalar request mismatch.");
        var scalar = transition ? root.GetProperty("request") : root;
        // Recreate the Bridge snapshot identity without allocating a second serialized snapshot.
        using var sha = SHA256.Create();
        using var sink = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
        JsonSerializer.Serialize(sink, new
        {
            domain = "hardwarebridge/core-hls-compilation-snapshot/v1",
            schema = request.SchemaVersion, profile = request.ProfileId, configuration = request.Configuration,
            captureSha256 = r.CaptureSha256, projectSha256 = r.ProjectSha256,
            snapshot = segmented ? root : scalar.GetProperty("snapshot"), toolchain = request.Toolchain,
            sourceIdentity = request.SourceIdentity
        });
        sink.FlushFinalBlock();
        if (Convert.ToHexStringLower(sha.Hash!) != r.SnapshotSha256)
            throw new InvalidDataException("Csc receipt snapshot mismatch.");
        return [new("csc-capture-binding", StudioArtifactKind.CandidateRunProvenance,
            "csc-capture-binding.json", payload, hash)];
    }
}
