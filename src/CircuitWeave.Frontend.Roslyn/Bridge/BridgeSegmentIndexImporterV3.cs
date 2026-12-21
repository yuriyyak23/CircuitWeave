// CW-INT-03 V3 output supplement reader. V2 remains unchanged and is always imported first.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// A V3 output supplement is pinned to one independently imported V2 input closure.
/// It carries only the two output roles missing from V2; compiler PE/PDB must already
/// occur exactly once in the pinned V2 closure.
/// </summary>
public sealed record BridgeV3OutputIndexRequest(
    ReadOnlyMemory<byte> BaseV2IndexBytes,
    string ExpectedBaseV2ClosureSha256,
    string ExpectedBaseV2IndexSha256,
    string OwnedWorkspace,
    ReadOnlyMemory<byte> OutputIndexBytes,
    string ExpectedOutputClosureSha256,
    string ExpectedOutputIndexSha256,
    ReadOnlyMemory<byte> TaskOutputWitnessBytes,
    string ExpectedTaskOutputWitnessSha256,
    string? ReportedGitHead = null);

/// <summary>
/// Output rows verified against pinned bytes. Role labels identify indexed byte classes;
/// they do not prove the producer task emitted them or establish task-bound provenance.
/// </summary>
public sealed record BridgeV3OutputIndexResult(
    BridgeImportDiagnostic Diagnostic,
    BridgeV2IndexResult? BaseImport = null,
    string? OutputClosureSha256 = null,
    string? OutputIndexSha256 = null,
    string? WorkspaceCaptureSha256 = null,
    string? ReportedGitHead = null,
    IReadOnlyList<BridgeCapturedInput>? Outputs = null,
    string? TaskOutputWitnessSha256 = null,
    string Execution = "NotEstablished",
    string Provenance = "NotEstablished",
    string TaskWitness = "NotEstablished",
    string Admission = "NotAdmitted")
{
    public BridgeImportState State => Diagnostic.State;
}

/// <summary>
/// Independently imports the V2 source closure, then verifies a separately pinned V3
/// output supplement bound to that exact V2 index and closure. V2's schema and accepted
/// role set are unchanged. This is byte transport only; no compiler replay or producer
/// execution/provenance claim is made.
/// </summary>
public static class BridgeSegmentIndexImporterV3
{
    public const string Schema = "circuitweave.bridge-compiler-output-supplement/v3";
    public const int MaxIndexBytes = BridgeSegmentIndexImporterV2.MaxIndexBytes;
    public const int MaxChunkBytes = BridgeSegmentIndexImporterV2.MaxChunkBytes;
    public const int MaxChunks = BridgeSegmentIndexImporterV2.MaxChunks;
    public const int MaxRows = BridgeSegmentIndexImporterV2.MaxRows;
    public const long MaxWorkspaceBytes = BridgeSegmentIndexImporterV2.MaxWorkspaceBytes;
    public const long MaxChunkManifestBytes = BridgeSegmentIndexImporterV2.MaxChunkManifestBytes;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public const string TaskOutputWitnessSchema = "circuitweave.csc-task-output-witness/v1";
    private static readonly string[] SupplementRoles = ["compiler-refout", "win32-resource-output"];
    private static readonly string[] CompleteOutputRoles = ["compiler-pe", "compiler-pdb", "compiler-refout"];

    /// <summary>Import and bind a V3 output supplement to its exact V2 input closure.</summary>
    public static BridgeV3OutputIndexResult Import(
        BridgeV3OutputIndexRequest request, CancellationToken cancellationToken = default)
    {
        BridgeV2IndexResult? baseImport = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ValidHash(request.ExpectedBaseV2ClosureSha256) ||
                !ValidHash(request.ExpectedBaseV2IndexSha256))
                Refuse("CWINT03_V3_BASE_PIN", "Independent V2 closure and index pins are required.");
            if (request.OutputIndexBytes.IsEmpty || request.OutputIndexBytes.Length > MaxIndexBytes)
                Refuse("CWINT03_V3_INDEX_SIZE", "Empty or oversized V3 output index.");
            if (!ValidHash(request.ExpectedOutputClosureSha256) ||
                !ValidHash(request.ExpectedOutputIndexSha256))
                Refuse("CWINT03_V3_OUTPUT_PIN", "Independent V3 output closure and index pins are required.");
            if (request.TaskOutputWitnessBytes.IsEmpty || request.TaskOutputWitnessBytes.Length > MaxIndexBytes ||
                !ValidHash(request.ExpectedTaskOutputWitnessSha256))
                Refuse("CWINT03_V3_WITNESS_PIN", "A bounded, externally pinned structural task-output witness is required.");
            if (request.ReportedGitHead is not null &&
                (request.ReportedGitHead.Length != 40 || !request.ReportedGitHead.All(Uri.IsHexDigit)))
                Refuse("CWINT03_V3_GIT", "Untrusted Git HEAD label has invalid syntax.");

            baseImport = BridgeSegmentIndexImporterV2.Import(new BridgeV2IndexRequest(
                request.BaseV2IndexBytes, request.OwnedWorkspace,
                request.ExpectedBaseV2ClosureSha256, request.ExpectedBaseV2IndexSha256,
                request.ReportedGitHead), cancellationToken);
            if (baseImport.State != BridgeImportState.Candidate ||
                baseImport.Inputs is null || baseImport.Roots is null ||
                baseImport.ClosureSha256 is null || baseImport.IndexSha256 is null)
                return new(baseImport.Diagnostic, baseImport, ReportedGitHead: request.ReportedGitHead);
            if (!StringComparer.Ordinal.Equals(baseImport.ClosureSha256,
                    request.ExpectedBaseV2ClosureSha256) ||
                !StringComparer.Ordinal.Equals(baseImport.IndexSha256,
                    request.ExpectedBaseV2IndexSha256))
                Refuse("CWINT03_V3_BASE_STALE", "Imported V2 result differs from the V3 base pins.");

            string indexSha = BridgeSidecarImporterV1.Sha(request.OutputIndexBytes.Span);
            if (!StringComparer.Ordinal.Equals(indexSha, request.ExpectedOutputIndexSha256))
                Refuse("CWINT03_V3_INDEX_SHA", "V3 output index differs from the external index pin.");
            using JsonDocument doc = JsonDocument.Parse(request.OutputIndexBytes,
                new JsonDocumentOptions { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow,
                    AllowTrailingCommas = false });
            JsonElement index = doc.RootElement;
            Shape(index, ["Schema", "BaseIndexSha256", "BaseClosureSha256", "TaskOutputWitnessSha256", "ResourceOutputStatus", "Chunks", "ClosureSha256"]);
            StringField(index, "Schema", Schema);
            Canonical(request.OutputIndexBytes.Span, index);
            string indexedBaseSha = Hash(index, "BaseIndexSha256");
            string indexedBaseClosure = Hash(index, "BaseClosureSha256");
            string indexedWitnessSha = Hash(index, "TaskOutputWitnessSha256");
            string resourceStatus = Id(index, "ResourceOutputStatus");
            if (resourceStatus is not ("NotPresent" or "CapturedTaskOutput"))
                Refuse("CWINT03_V3_RESOURCE_STATUS", "Unsupported resource output status.");
            string actualWitnessSha = BridgeSidecarImporterV1.Sha(request.TaskOutputWitnessBytes.Span);
            if (actualWitnessSha != request.ExpectedTaskOutputWitnessSha256 || indexedWitnessSha != actualWitnessSha)
                Refuse("CWINT03_V3_WITNESS_SHA", "Task-output witness differs from its independent/index pin.");
            if (indexedBaseSha != request.ExpectedBaseV2IndexSha256 ||
                indexedBaseClosure != request.ExpectedBaseV2ClosureSha256)
                Refuse("CWINT03_V3_BASE_BINDING", "V3 supplement is bound to a different V2 index or closure.");
            string expectedClosure = Hash(index, "ClosureSha256");
            if (expectedClosure != request.ExpectedOutputClosureSha256)
                Refuse("CWINT03_V3_STALE", "Current external V3 output closure pin differs from the index.");

            // The V2 importer has already validated its strict chunk namespace. Reserve
            // it here too, so a supplemental output cannot alias a base input chunk.
            (HashSet<string> baseChunkPaths, long baseChunkBytes) =
                ReadBaseChunkPathsAndBytes(request.BaseV2IndexBytes.Span);
            HashSet<string> inputPaths = new HashSet<string>(baseImport.Inputs.Select(x => SafePath(x.RelativePath)),
                StringComparer.OrdinalIgnoreCase);
            JsonElement chunks = index.GetProperty("Chunks");
            ArrayCount(chunks, 1, MaxChunks);
            HashSet<string> allChunkPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? priorChunk = null;
            foreach (JsonElement descriptor in chunks.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                Shape(descriptor, ["Path", "Sha256", "Bytes", "Rows"]);
                string path = SafePath(Id(descriptor, "Path"));
                if (!allChunkPaths.Add(path) || baseChunkPaths.Contains(path) || inputPaths.Contains(path) ||
                    priorChunk is not null && StringComparer.Ordinal.Compare(priorChunk, path) >= 0)
                    Refuse("CWINT03_V3_CHUNK_ORDER", "V3 chunk paths collide with V2 or are not strictly sorted.");
                priorChunk = path;
            }

            string root = OwnedFileReader.ValidateWorkspace(request.OwnedWorkspace);
            List<BridgeCapturedInput> outputRows = new List<BridgeCapturedInput>();
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> roleCounts = SupplementRoles.ToDictionary(x => x, _ => 0, StringComparer.Ordinal);
            string? priorRow = null;
            int totalRows = 0;
            long totalBytes = baseImport.Inputs.Aggregate(0L, (sum, row) => checked(sum + row.Bytes));
            long chunkBudget = baseChunkBytes;
            using IncrementalHash closureHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (JsonElement descriptor in chunks.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string chunkPath = SafePath(Id(descriptor, "Path"));
                if (!seenPaths.Add(chunkPath) ||
                    priorChunk is not null && !allChunkPaths.Contains(chunkPath))
                    Refuse("CWINT03_V3_CHUNK_ORDER", "Duplicate V3 output chunk path.");
                long length = descriptor.GetProperty("Bytes").GetInt64();
                int declaredRows = descriptor.GetProperty("Rows").GetInt32();
                if (length is < 1 or > MaxChunkBytes || declaredRows is < 1 or > MaxRows)
                    Refuse("CWINT03_V3_BUDGET", "V3 chunk size or row budget exceeded.");
                chunkBudget = checked(chunkBudget + length);
                if (chunkBudget > MaxChunkManifestBytes)
                    Refuse("CWINT03_V3_BUDGET", "V3 aggregate output chunk budget exceeded.");
                byte[] chunkBytes = ReadExactChunk(OwnedFileReader.Resolve(root, chunkPath), (int)length,
                    cancellationToken);
                if (BridgeSidecarImporterV1.Sha(chunkBytes) != Hash(descriptor, "Sha256"))
                    Refuse("CWINT03_V3_CHUNK_SHA", "V3 output chunk bytes have the wrong SHA-256.");
                closureHasher.AppendData(chunkBytes);
                int pos = 0, seenInChunk = 0;
                while (pos < chunkBytes.Length)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int end = Array.IndexOf(chunkBytes, (byte)'\n', pos);
                    if (end <= pos) Refuse("CWINT03_V3_LINE", "V3 output chunk requires nonempty LF-terminated JSONL rows.");
                    ReadOnlyMemory<byte> line = chunkBytes.AsMemory(pos, end - pos);
                    using JsonDocument rowDoc = JsonDocument.Parse(line,
                        new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow,
                            AllowTrailingCommas = false });
                    JsonElement value = rowDoc.RootElement;
                    Shape(value, ["Path", "Role", "Sha256", "Bytes"]);
                    Canonical(line.Span, value);
                    string path = SafePath(Id(value, "Path"));
                    if (priorRow is not null && StringComparer.Ordinal.Compare(priorRow, path) >= 0)
                        Refuse("CWINT03_V3_ROW_ORDER", "V3 output rows are not globally path-sorted.");
                    if (!seenPaths.Add(path) || allChunkPaths.Contains(path) ||
                        baseChunkPaths.Contains(path) || inputPaths.Contains(path))
                        Refuse("CWINT03_V3_COLLISION", "V3 output file collides with a chunk or V2 input.");
                    priorRow = path;
                    string role = Id(value, "Role");
                    if (!roleCounts.TryGetValue(role, out int count))
                        Refuse("CWINT03_V3_ROLE", "V3 supplement only allows compiler-refout and win32-resource-output.");
                    roleCounts[role] = count + 1;
                    long bytes = value.GetProperty("Bytes").GetInt64();
                    if (bytes is < 1 or > 33_554_432)
                        Refuse("CWINT03_V3_BUDGET", "V3 output image size is outside the 1..32 MiB bound.");
                    totalBytes = checked(totalBytes + bytes);
                    if (totalBytes > MaxWorkspaceBytes)
                        Refuse("CWINT03_V3_BUDGET", "Combined V2 and V3 file bytes exceed the 512 MiB bound.");
                    string sha = Hash(value, "Sha256");
                    OwnedFileReader.Verify(OwnedFileReader.Resolve(root, path), sha, bytes,
                        cancellationToken);
                    outputRows.Add(new(path, role, sha, bytes));
                    if (++totalRows > MaxRows || baseImport.Inputs.Count + totalRows > MaxRows)
                        Refuse("CWINT03_V3_BUDGET", "Combined V2 and V3 row count exceeds 8192.");
                    seenInChunk++;
                    pos = end + 1;
                }
                if (seenInChunk != declaredRows)
                    Refuse("CWINT03_V3_ROW_COUNT", "V3 output chunk row count differs from its descriptor.");
            }
            if (roleCounts["compiler-refout"] != 1 ||
                (resourceStatus == "NotPresent" && roleCounts["win32-resource-output"] != 0) ||
                (resourceStatus == "CapturedTaskOutput" && roleCounts["win32-resource-output"] != 1))
                Refuse("CWINT03_V3_ROLE_COUNT", "V3 requires one refout and resource row cardinality must match ResourceOutputStatus.");

            foreach (string role in new[] { "compiler-pe", "compiler-pdb" })
                if (baseImport.Inputs.Count(x => x.Role == role) != 1)
                    Refuse("CWINT03_V3_BASE_OUTPUT", "V2 base must contain exactly one " + role + " row.");
            if (baseImport.Inputs.Any(x => x.Role is "compiler-refout" or "win32-resource-output"))
                Refuse("CWINT03_V3_BASE_ROLE", "V3-only output roles cannot be smuggled through a V2 base.");

            string actualClosure = Convert.ToHexString(closureHasher.GetHashAndReset());
            if (actualClosure != expectedClosure)
                Refuse("CWINT03_V3_CLOSURE_SHA", "V3 output chunk closure digest differs from its external pin.");

            // Recheck both immutable inputs and outputs after processing the supplement.
            // This detects persistent drift; it is not an atomic filesystem snapshot.
            foreach (BridgeCapturedInput row in outputRows)
                OwnedFileReader.Verify(OwnedFileReader.Resolve(root, row.RelativePath), row.Sha256,
                    row.Bytes, cancellationToken);
            BridgeV2IndexResult baseRecheck = BridgeSegmentIndexImporterV2.Import(new BridgeV2IndexRequest(
                request.BaseV2IndexBytes, request.OwnedWorkspace,
                request.ExpectedBaseV2ClosureSha256, request.ExpectedBaseV2IndexSha256,
                request.ReportedGitHead), cancellationToken);
            if (baseRecheck.State != BridgeImportState.Candidate ||
                baseRecheck.WorkspaceCaptureSha256 != baseImport.WorkspaceCaptureSha256 ||
                baseRecheck.IndexSha256 != baseImport.IndexSha256 ||
                baseRecheck.ClosureSha256 != baseImport.ClosureSha256)
                Refuse("CWINT03_V3_BASE_DRIFT", "V2 base changed during V3 output import.");

            List<BridgeCapturedInput> completeOutputs = new List<BridgeCapturedInput>(3 + (resourceStatus == "CapturedTaskOutput" ? 1 : 0));
            foreach (string role in CompleteOutputRoles)
            {
                BridgeCapturedInput? row = role is "compiler-pe" or "compiler-pdb"
                    ? baseImport.Inputs.SingleOrDefault(x => x.Role == role)
                    : outputRows.SingleOrDefault(x => x.Role == role);
                if (row is null) Refuse("CWINT03_V3_OUTPUT_SET", "Complete V3 compiler output set is missing " + role + ".");
                completeOutputs.Add(row);
            }
            if (resourceStatus == "CapturedTaskOutput")
                completeOutputs.Add(outputRows.Single(x => x.Role == "win32-resource-output"));
            ValidateTaskWitness(request.TaskOutputWitnessBytes.Span, actualWitnessSha,
                indexedBaseSha, indexedBaseClosure, resourceStatus, completeOutputs);
            string workspaceCapture = BridgeSidecarImporterV1.Sha(Utf8.GetBytes(string.Join("\n",
                completeOutputs.Select(x => x.Role + "\t" + x.RelativePath + "\t" + x.Bytes + "\t" + x.Sha256)) + "\n"));
            return new(new(BridgeImportState.Candidate, "CWINT03_V3_OUTPUTS_UNQUALIFIED",
                    "V3 output bytes and their V2 base pins were verified; producer execution, task binding and admission remain unestablished."),
                baseImport, actualClosure, indexSha, workspaceCapture, request.ReportedGitHead,
                completeOutputs.AsReadOnly(), actualWitnessSha);
        }
        catch (V3Refusal ex)
        {
            return new(new(BridgeImportState.Rejected, ex.Code, ex.Message), baseImport,
                ReportedGitHead: request.ReportedGitHead);
        }
        catch (BridgeSidecarImporterV1.BridgeImportRefusal ex)
        {
            return new(new(ex.State, ex.Code, ex.Message), baseImport,
                ReportedGitHead: request.ReportedGitHead);
        }
        catch (OperationCanceledException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_V3_CANCELLED", "V3 output import cancelled."),
                baseImport, ReportedGitHead: request.ReportedGitHead);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException
            or FormatException or OverflowException or DecoderFallbackException or KeyNotFoundException)
        {
            return new(new(BridgeImportState.Rejected, "CWINT03_V3_MALFORMED",
                "Malformed or unsupported V3 output contract: " + ex.Message), baseImport,
                ReportedGitHead: request.ReportedGitHead);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_V3_IO",
                "V3 output workspace bytes are missing or unreadable: " + ex.Message), baseImport,
                ReportedGitHead: request.ReportedGitHead);
        }
    }

    private static void ValidateTaskWitness(ReadOnlySpan<byte> bytes, string expectedSha,
        string baseIndexSha, string baseClosureSha, string resourceStatus,
        IReadOnlyList<BridgeCapturedInput> outputs)
    {
        if (BridgeSidecarImporterV1.Sha(bytes) != expectedSha) Refuse("CWINT03_V3_WITNESS_SHA", "Witness hash mismatch.");
        using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 12 });
        JsonElement witness = doc.RootElement;
        Shape(witness, ["Schema", "BaseIndexSha256", "BaseClosureSha256", "PrimaryNodeId", "PrimaryArgvSha256", "ResourceOutputStatus", "Outputs"]);
        StringField(witness, "Schema", TaskOutputWitnessSchema);
        Canonical(bytes, witness);
        _ = Id(witness, "PrimaryNodeId");
        _ = Hash(witness, "PrimaryArgvSha256");
        if (Hash(witness, "BaseIndexSha256") != baseIndexSha || Hash(witness, "BaseClosureSha256") != baseClosureSha ||
            Id(witness, "ResourceOutputStatus") != resourceStatus)
            Refuse("CWINT03_V3_WITNESS_BINDING", "Structural witness does not bind to the base pins/status.");
        JsonElement rows = witness.GetProperty("Outputs");
        ArrayCount(rows, outputs.Count, outputs.Count);
        int i = 0;
        foreach (JsonElement row in rows.EnumerateArray())
        {
            Shape(row, ["Role", "Path", "Bytes", "Sha256"]);
            BridgeCapturedInput output = outputs[i++];
            if (Id(row, "Role") != output.Role || SafePath(Id(row, "Path")) != output.RelativePath ||
                row.GetProperty("Bytes").GetInt64() != output.Bytes || Hash(row, "Sha256") != output.Sha256)
                Refuse("CWINT03_V3_WITNESS_OUTPUT", "Structural witness output rows differ from transported outputs.");
        }
    }

    private static (HashSet<string> Paths, long Bytes) ReadBaseChunkPathsAndBytes(ReadOnlySpan<byte> baseIndexBytes)
    {
        using JsonDocument doc = JsonDocument.Parse(baseIndexBytes.ToArray());
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        foreach (JsonElement chunk in doc.RootElement.GetProperty("Chunks").EnumerateArray())
        {
            if (!paths.Add(SafePath(chunk.GetProperty("Path").GetString()!)))
                Refuse("CWINT03_V3_BASE_CHUNK", "V2 base index has duplicate chunk paths.");
            bytes = checked(bytes + chunk.GetProperty("Bytes").GetInt64());
        }
        return (paths, bytes);
    }

    private static byte[] ReadExactChunk(string fullPath, int bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using FileStream file = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        if (file.Length != bytes) Refuse("CWINT03_V3_TRUNCATED", "V3 chunk length differs from its descriptor.");
        byte[] data = new byte[bytes];
        int offset = 0;
        while (offset < data.Length)
        {
            token.ThrowIfCancellationRequested();
            int count = file.Read(data, offset, data.Length - offset);
            if (count == 0) Refuse("CWINT03_V3_TRUNCATED", "V3 chunk ended early.");
            offset += count;
        }
        if (file.ReadByte() != -1) Refuse("CWINT03_V3_TRUNCATED", "V3 chunk grew during read.");
        return data;
    }

    private static void Shape(JsonElement element, IReadOnlyList<string> fields)
    {
        if (element.ValueKind != JsonValueKind.Object) Refuse("CWINT03_V3_SCHEMA", "Expected JSON object.");
        int index = 0;
        foreach (JsonProperty property in element.EnumerateObject())
            if (index >= fields.Count || property.Name != fields[index++])
                Refuse("CWINT03_V3_SCHEMA", "Unknown, reordered or duplicate property " + property.Name + ".");
        if (index != fields.Count) Refuse("CWINT03_V3_SCHEMA", "Required V3 property is missing.");
    }

    private static void Canonical(ReadOnlySpan<byte> raw, JsonElement element)
    {
        if (!raw.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(element)))
            Refuse("CWINT03_V3_CANONICAL", "V3 JSON must use canonical compact UTF-8.");
    }

    private static void StringField(JsonElement obj, string field, string expected)
    {
        if (obj.GetProperty(field).GetString() != expected)
            Refuse("CWINT03_V3_SCHEMA", "Unsupported V3 schema identifier.");
    }

    private static string Id(JsonElement obj, string field)
    {
        string? value = obj.GetProperty(field).GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512 || value.Any(char.IsControl))
            Refuse("CWINT03_V3_IDENTITY", "Invalid V3 identity or path " + field + ".");
        return value;
    }

    private static string SafePath(string value)
    {
        try { return BridgeSidecarImporterV1.SafeRelativePath(value); }
        catch (BridgeSidecarImporterV1.BridgeImportRefusal ex)
        { Refuse("CWINT03_V3_PATH", ex.Message); return string.Empty; }
    }

    private static string Hash(JsonElement obj, string field)
    {
        string? value = obj.GetProperty(field).GetString();
        if (!ValidHash(value)) Refuse("CWINT03_V3_SHA", "Bad uppercase SHA-256 " + field + ".");
        return value!;
    }

    private static bool ValidHash(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    private static void ArrayCount(JsonElement array, int min, int max)
    {
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() < min ||
            array.GetArrayLength() > max)
            Refuse("CWINT03_V3_BUDGET", "V3 array count exceeds supported limits.");
    }

    private static void Refuse(string code, string message) => throw new V3Refusal(code, message);
    private sealed class V3Refusal(string code, string message) : Exception(message)
    {
        public string Code { get; } = code;
    }
}
