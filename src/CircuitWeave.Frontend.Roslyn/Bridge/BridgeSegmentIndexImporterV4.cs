// CW-INT-03 V4 output bundle reader. V2 remains the source/input closure contract.
using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>Imports an output bundle without adding compiler outputs to the V2 input closure.</summary>
public sealed record BridgeV4OutputIndexRequest(
    ReadOnlyMemory<byte> BaseV2IndexBytes,
    string ExpectedBaseV2ClosureSha256,
    string ExpectedBaseV2IndexSha256,
    string ExpectedCaptureRootSha256,
    string ExpectedCaptureIndexSha256,
    ReadOnlyMemory<byte> CscClosureProfileBytes,
    string ExpectedCscClosureProfileSha256,
    string OwnedWorkspace,
    ReadOnlyMemory<byte> OutputIndexBytes,
    string ExpectedOutputClosureSha256,
    string ExpectedOutputIndexSha256,
    ReadOnlyMemory<byte> TaskOutputWitnessBytes,
    string ExpectedTaskOutputWitnessSha256,
    string? ReportedGitHead = null);

/// <summary>
/// Output bytes verified against external pins. This result describes a candidate byte
/// bundle only; hashes do not establish that a Csc task produced or consumed those bytes.
/// </summary>
public sealed record BridgeV4OutputIndexResult(
    BridgeImportDiagnostic Diagnostic,
    BridgeV2IndexResult? BaseImport = null,
    string? OutputClosureSha256 = null,
    string? OutputIndexSha256 = null,
    string? WorkspaceCaptureSha256 = null,
    string? ReportedGitHead = null,
    string? PrimaryNodeId = null,
    string? PrimaryArgvSha256 = null,
    string? ResourceOutputStatus = null,
    string? TaskOutputWitnessSha256 = null,
    string? TaskCrosswalkSha256 = null,
    string? DirectBuildComparisonSha256 = null,
    IReadOnlyList<BridgeCapturedInput>? Outputs = null,
    string Execution = "NotEstablished",
    string Provenance = "NotEstablished",
    string TaskWitness = "NotEstablished",
    string Admission = "NotAdmitted")
{
    public BridgeImportState State => Diagnostic.State;
}

/// <summary>
/// Independently imports a V2 input closure and a separately versioned V4 output bundle.
/// PE, PDB, refout and optional resource all come from V4. V2/V3 contracts are unchanged.
/// </summary>
public static class BridgeSegmentIndexImporterV4
{
    public const string Schema = "circuitweave.bridge-compiler-output-supplement/v4";
    public const string TaskOutputWitnessSchema = "circuitweave.csc-task-output-witness/v2";
    public const int MaxIndexBytes = BridgeSegmentIndexImporterV2.MaxIndexBytes;
    public const int MaxChunkBytes = BridgeSegmentIndexImporterV2.MaxChunkBytes;
    public const int MaxChunks = BridgeSegmentIndexImporterV2.MaxChunks;
    public const int MaxRows = BridgeSegmentIndexImporterV2.MaxRows;
    public const long MaxWorkspaceBytes = BridgeSegmentIndexImporterV2.MaxWorkspaceBytes;
    public const long MaxChunkManifestBytes = BridgeSegmentIndexImporterV2.MaxChunkManifestBytes;
    private const long MaxOutputBytes = 33_554_432;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly string[] RequiredRoles = ["compiler-pe", "compiler-pdb", "compiler-refout"];
    private static readonly string[] AllowedRoles = ["compiler-pe", "compiler-pdb", "compiler-refout", "win32-resource-output"];

    /// <summary>Import a pinned V4 output bundle and bind it to the V2 primary Csc command.</summary>
    public static BridgeV4OutputIndexResult Import(
        BridgeV4OutputIndexRequest request, CancellationToken cancellationToken = default)
    {
        BridgeV2IndexResult? baseImport = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ValidHash(request.ExpectedBaseV2ClosureSha256) || !ValidHash(request.ExpectedBaseV2IndexSha256) ||
                !ValidHash(request.ExpectedCaptureRootSha256) || !ValidHash(request.ExpectedCaptureIndexSha256))
                Refuse("CWINT03_V4_BASE_PIN", "Independent Core V2 and raw capture index/closure pins are required.");
            if (!ValidHash(request.ExpectedCscClosureProfileSha256) || request.CscClosureProfileBytes.IsEmpty ||
                request.CscClosureProfileBytes.Length > CscClosureProfileV1.MaxProfileBytes)
                Refuse("CWINT03_V4_CSC_PROFILE_PIN", "Pinned Csc closure profile is required.");
            if (request.OutputIndexBytes.IsEmpty || request.OutputIndexBytes.Length > MaxIndexBytes)
                Refuse("CWINT03_V4_INDEX_SIZE", "Empty or oversized V4 output index.");
            if (!ValidHash(request.ExpectedOutputClosureSha256) || !ValidHash(request.ExpectedOutputIndexSha256))
                Refuse("CWINT03_V4_OUTPUT_PIN", "Independent V4 output index and closure pins are required.");
            if (request.TaskOutputWitnessBytes.IsEmpty || request.TaskOutputWitnessBytes.Length > MaxIndexBytes ||
                !ValidHash(request.ExpectedTaskOutputWitnessSha256))
                Refuse("CWINT03_V4_WITNESS_PIN", "An externally pinned, bounded V4 task output witness is required.");
            if (request.ReportedGitHead is not null &&
                (request.ReportedGitHead.Length != 40 || !request.ReportedGitHead.All(Uri.IsHexDigit)))
                Refuse("CWINT03_V4_GIT", "Untrusted Git HEAD label has invalid syntax.");

            baseImport = BridgeSegmentIndexImporterV2.Import(new BridgeV2IndexRequest(
                request.BaseV2IndexBytes, request.OwnedWorkspace,
                request.ExpectedBaseV2ClosureSha256, request.ExpectedBaseV2IndexSha256,
                request.ReportedGitHead), cancellationToken);
            if (baseImport.State != BridgeImportState.Candidate || baseImport.Inputs is null ||
                baseImport.ClosureSha256 is null || baseImport.IndexSha256 is null)
                return new(baseImport.Diagnostic, baseImport, ReportedGitHead: request.ReportedGitHead);

            CscClosureProfileV1.Result profileAudit = CscClosureProfileV1.Audit(
                request.OwnedWorkspace, request.CscClosureProfileBytes,
                request.ExpectedCscClosureProfileSha256, request.BaseV2IndexBytes,
                request.ExpectedBaseV2IndexSha256, request.ExpectedBaseV2ClosureSha256,
                cancellationToken);
            if (profileAudit.Status != "CandidateOnly" || profileAudit.Admission != "NotAdmitted" ||
                profileAudit.Execution != "NotEstablished" || profileAudit.Provenance != "NotEstablished")
                Refuse("CWINT03_V4_CSC_PROFILE", "Csc profile did not independently audit as a non-admitted candidate.");
            CscClosureProfileV1.Profile cscProfile = DeserializeCscProfile(request.CscClosureProfileBytes.Span);
            if (!StringComparer.OrdinalIgnoreCase.Equals(cscProfile.HbIndexSha256, request.ExpectedCaptureIndexSha256) ||
                !StringComparer.OrdinalIgnoreCase.Equals(cscProfile.HbClosureRootSha256, request.ExpectedCaptureRootSha256))
                Refuse("CWINT03_V4_CAPTURE_BINDING", "Csc profile raw capture pins differ from the explicit V4 parent pins.");
            CscClosureProfileV1.Command[] primaryCommands = cscProfile.Commands
                .Where(x => x.ProjectRole == "primary").ToArray();
            if (primaryCommands.Length != 1)
                Refuse("CWINT03_V4_PRIMARY", "Exactly one pinned primary Csc command is required.");
            CscClosureProfileV1.Command primary = primaryCommands[0];

            string actualIndexSha = BridgeSidecarImporterV1.Sha(request.OutputIndexBytes.Span);
            if (!StringComparer.Ordinal.Equals(actualIndexSha, request.ExpectedOutputIndexSha256))
                Refuse("CWINT03_V4_INDEX_SHA", "V4 output index differs from the external index pin.");
            using JsonDocument indexDoc = JsonDocument.Parse(request.OutputIndexBytes,
                new JsonDocumentOptions { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow,
                    AllowTrailingCommas = false });
            JsonElement index = indexDoc.RootElement;
            Shape(index, ["Schema", "Disposition", "BaseIndexSha256", "BaseClosureSha256", "TaskOutputWitnessSha256",
                "PrimaryNodeId", "PrimaryArgvSha256", "ResourceOutputStatus", "TaskCrosswalkSha256",
                "DirectBuildComparisonSha256", "Chunks", "ClosureSha256", "TaskExecution",
                "ResponseConsumption", "Provenance", "Admission"]);
            StringField(index, "Schema", Schema);
            StringField(index, "Disposition", "unqualified-software-output-observation");
            StringField(index, "TaskExecution", "NotEstablished");
            StringField(index, "ResponseConsumption", "NotEstablished");
            StringField(index, "Provenance", "NotEstablished");
            StringField(index, "Admission", "NotAdmitted");
            Canonical(request.OutputIndexBytes.Span, index);

            string indexedBase = Hash(index, "BaseIndexSha256");
            string indexedBaseClosure = Hash(index, "BaseClosureSha256");
            string indexedWitness = Hash(index, "TaskOutputWitnessSha256");
            string nodeId = Id(index, "PrimaryNodeId");
            string argvSha = Hash(index, "PrimaryArgvSha256");
            string resourceStatus = Id(index, "ResourceOutputStatus");
            string taskCrosswalkSha = Hash(index, "TaskCrosswalkSha256");
            string directComparisonSha = Hash(index, "DirectBuildComparisonSha256");
            if (indexedBase != request.ExpectedCaptureIndexSha256.ToUpperInvariant() ||
                indexedBaseClosure != request.ExpectedCaptureRootSha256.ToUpperInvariant() ||
                indexedWitness != request.ExpectedTaskOutputWitnessSha256)
                Refuse("CWINT03_V4_BASE_BINDING", "V4 bundle is stale or bound to different V2/witness pins.");
            if (resourceStatus is not ("NotPresent" or "CapturedTaskOutput"))
                Refuse("CWINT03_V4_RESOURCE", "Unsupported resource output status.");
            if (!StringComparer.Ordinal.Equals(nodeId, primary.NodeId) ||
                !StringComparer.OrdinalIgnoreCase.Equals(argvSha, primary.ArgvSha256))
                Refuse("CWINT03_V4_PRIMARY_BINDING", "V4 primary node/argv digest differs from audited Csc profile.");
            if (Hash(index, "ClosureSha256") != request.ExpectedOutputClosureSha256)
                Refuse("CWINT03_V4_STALE", "V4 output closure differs from the external pin.");

            string actualWitnessSha = BridgeSidecarImporterV1.Sha(request.TaskOutputWitnessBytes.Span);
            if (!StringComparer.Ordinal.Equals(actualWitnessSha, request.ExpectedTaskOutputWitnessSha256))
                Refuse("CWINT03_V4_WITNESS_SHA", "Task output witness differs from its external pin.");
            VerifyWitness(request.TaskOutputWitnessBytes.Span, indexedBase, indexedBaseClosure,
                indexedWitness, nodeId, argvSha, resourceStatus, taskCrosswalkSha,
                directComparisonSha);

            (HashSet<string> baseChunkPaths, long baseChunkBytes) = ReadBaseChunks(request.BaseV2IndexBytes.Span);
            HashSet<string> baseInputPaths = new HashSet<string>(baseImport.Inputs.Select(x => SafePath(x.RelativePath)),
                StringComparer.OrdinalIgnoreCase);
            JsonElement chunks = index.GetProperty("Chunks");
            ArrayCount(chunks, 1, MaxChunks);
            HashSet<string> declaredChunks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? priorChunk = null;
            foreach (JsonElement descriptor in chunks.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                Shape(descriptor, ["Path", "Sha256", "Bytes", "Rows"]);
                string chunkPath = SafePath(Id(descriptor, "Path"));
                if (!declaredChunks.Add(chunkPath) || baseChunkPaths.Contains(chunkPath) ||
                    baseInputPaths.Contains(chunkPath) ||
                    priorChunk is not null && StringComparer.Ordinal.Compare(priorChunk, chunkPath) >= 0)
                    Refuse("CWINT03_V4_CHUNK_ORDER", "V4 chunk paths collide or are not strictly ordered.");
                priorChunk = chunkPath;
            }

            string root = OwnedFileReader.ValidateWorkspace(request.OwnedWorkspace);
            List<BridgeCapturedInput> outputs = new List<BridgeCapturedInput>();
            HashSet<string> seenRows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> roleCounts = AllowedRoles.ToDictionary(x => x, _ => 0, StringComparer.Ordinal);
            string? priorRow = null;
            int totalRows = 0;
            long totalBytes = baseImport.Inputs.Aggregate(0L, (sum, row) => checked(sum + row.Bytes));
            long totalChunkBytes = baseChunkBytes;
            using IncrementalHash closureHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            List<(string Path, string Sha256, int Bytes)> chunkRechecks = new List<(string Path, string Sha256, int Bytes)>();
            foreach (JsonElement descriptor in chunks.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string chunkPath = SafePath(Id(descriptor, "Path"));
                int chunkLength = Int32(descriptor, "Bytes");
                int declaredRows = Int32(descriptor, "Rows");
                string chunkSha = Hash(descriptor, "Sha256");
                if (chunkLength is < 1 or > MaxChunkBytes || declaredRows is < 1 or > MaxRows)
                    Refuse("CWINT03_V4_BUDGET", "V4 chunk size or row bound is invalid.");
                totalChunkBytes = checked(totalChunkBytes + chunkLength);
                if (totalChunkBytes > MaxChunkManifestBytes)
                    Refuse("CWINT03_V4_BUDGET", "Combined V2/V4 chunk bytes exceed the manifest bound.");
                byte[] chunkBytes = ReadExactChunk(OwnedFileReader.Resolve(root, chunkPath), chunkLength,
                    cancellationToken);
                if (BridgeSidecarImporterV1.Sha(chunkBytes) != chunkSha)
                    Refuse("CWINT03_V4_CHUNK_SHA", "V4 chunk bytes differ from their pinned SHA-256.");
                closureHasher.AppendData(chunkBytes);
                chunkRechecks.Add((chunkPath, chunkSha, chunkLength));
                int pos = 0, rowsInChunk = 0;
                while (pos < chunkBytes.Length)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int end = Array.IndexOf(chunkBytes, (byte)'\n', pos);
                    if (end <= pos)
                        Refuse("CWINT03_V4_LINE", "V4 chunks require nonempty LF-terminated JSONL rows.");
                    ReadOnlyMemory<byte> line = chunkBytes.AsMemory(pos, end - pos);
                    using JsonDocument rowDoc = JsonDocument.Parse(line,
                        new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow,
                            AllowTrailingCommas = false });
                    JsonElement row = rowDoc.RootElement;
                    Shape(row, ["Path", "Role", "Sha256", "Bytes"]);
                    Canonical(line.Span, row);
                    string path = SafePath(Id(row, "Path"));
                    if (priorRow is not null && StringComparer.Ordinal.Compare(priorRow, path) >= 0)
                        Refuse("CWINT03_V4_ROW_ORDER", "V4 output rows are not globally path-sorted.");
                    if (!seenRows.Add(path) || declaredChunks.Contains(path) || baseChunkPaths.Contains(path) ||
                        baseInputPaths.Contains(path))
                        Refuse("CWINT03_V4_COLLISION", "V4 output path collides with another row, chunk or V2 input.");
                    priorRow = path;
                    string role = Id(row, "Role");
                    if (!roleCounts.TryGetValue(role, out int roleCount))
                        Refuse("CWINT03_V4_ROLE", "Unexpected V4 compiler output role.");
                    roleCounts[role] = roleCount + 1;
                    long bytes = row.GetProperty("Bytes").GetInt64();
                    if (bytes is < 1 or > MaxOutputBytes)
                        Refuse("CWINT03_V4_BUDGET", "V4 output length is outside its supported bound.");
                    totalBytes = checked(totalBytes + bytes);
                    if (totalBytes > MaxWorkspaceBytes)
                        Refuse("CWINT03_V4_BUDGET", "Combined V2/V4 output bytes exceed the workspace bound.");
                    string sha = Hash(row, "Sha256");
                    OwnedFileReader.Verify(OwnedFileReader.Resolve(root, path), sha, bytes, cancellationToken);
                    outputs.Add(new(path, role, sha, bytes));
                    rowsInChunk++;
                    totalRows++;
                    pos = end + 1;
                }
                if (rowsInChunk != declaredRows)
                    Refuse("CWINT03_V4_ROW_COUNT", "V4 chunk row count differs from its descriptor.");
                if (totalRows > MaxRows)
                    Refuse("CWINT03_V4_BUDGET", "V4 output row count exceeds supported bounds.");
            }

            if (roleCounts["compiler-pe"] != 1 || roleCounts["compiler-pdb"] != 1 ||
                roleCounts["compiler-refout"] != 1 ||
                (resourceStatus == "NotPresent" && roleCounts["win32-resource-output"] != 0) ||
                (resourceStatus == "CapturedTaskOutput" && roleCounts["win32-resource-output"] != 1))
                Refuse("CWINT03_V4_ROLE_COUNT", "V4 compiler output role cardinality does not match the contract.");
            VerifyCompilerOutputIdentity(root, outputs);
            string actualClosure = Convert.ToHexString(closureHasher.GetHashAndReset());
            if (actualClosure != request.ExpectedOutputClosureSha256)
                Refuse("CWINT03_V4_CLOSURE_SHA", "V4 output chunk closure differs from its external pin.");

            VerifyWitnessRows(request.TaskOutputWitnessBytes.Span, outputs);
            // Recheck outputs and chunks after all metadata has been processed.
            foreach (BridgeCapturedInput output in outputs)
                OwnedFileReader.Verify(OwnedFileReader.Resolve(root, output.RelativePath), output.Sha256,
                    output.Bytes, cancellationToken);
            foreach ((string path, string sha, int bytes) in chunkRechecks)
                OwnedFileReader.Verify(OwnedFileReader.Resolve(root, path), sha, bytes, cancellationToken);
            BridgeV2IndexResult baseRecheck = BridgeSegmentIndexImporterV2.Import(new BridgeV2IndexRequest(
                request.BaseV2IndexBytes, request.OwnedWorkspace,
                request.ExpectedBaseV2ClosureSha256, request.ExpectedBaseV2IndexSha256,
                request.ReportedGitHead), cancellationToken);
            if (baseRecheck.State != BridgeImportState.Candidate ||
                baseRecheck.IndexSha256 != baseImport.IndexSha256 ||
                baseRecheck.ClosureSha256 != baseImport.ClosureSha256 ||
                baseRecheck.WorkspaceCaptureSha256 != baseImport.WorkspaceCaptureSha256)
                Refuse("CWINT03_V4_BASE_DRIFT", "V2 base changed during V4 output import.");
            CscClosureProfileV1.Result profileRecheck = CscClosureProfileV1.Audit(
                request.OwnedWorkspace, request.CscClosureProfileBytes,
                request.ExpectedCscClosureProfileSha256, request.BaseV2IndexBytes,
                request.ExpectedBaseV2IndexSha256, request.ExpectedBaseV2ClosureSha256,
                cancellationToken);
            if (profileRecheck.Status != "CandidateOnly" || profileRecheck.ProfileSha256 != profileAudit.ProfileSha256)
                Refuse("CWINT03_V4_PROFILE_DRIFT", "Csc closure profile changed during V4 import.");

            string workspaceCapture = BridgeSidecarImporterV1.Sha(Utf8.GetBytes(string.Join("\n",
                outputs.Select(x => x.RelativePath + "\t" + x.Role + "\t" + x.Bytes + "\t" + x.Sha256)) + "\n"));
            return new(new(BridgeImportState.Candidate, "CWINT03_V4_OUTPUTS_UNQUALIFIED",
                    "V4 output bytes, role set and Csc command linkage were verified; execution, provenance and admission remain unestablished."),
                baseImport, actualClosure, actualIndexSha, workspaceCapture, request.ReportedGitHead,
                nodeId, argvSha, resourceStatus, actualWitnessSha, taskCrosswalkSha, directComparisonSha,
                outputs.AsReadOnly());
        }
        catch (V4Refusal ex)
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
            return new(new(BridgeImportState.Blocked, "CWINT03_V4_CANCELLED", "V4 output import cancelled."),
                baseImport, ReportedGitHead: request.ReportedGitHead);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException or DecoderFallbackException or KeyNotFoundException)
        {
            return new(new(BridgeImportState.Rejected, "CWINT03_V4_MALFORMED",
                "Malformed or unsupported V4 output contract: " + ex.Message), baseImport,
                ReportedGitHead: request.ReportedGitHead);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_V4_IO",
                "V4 output workspace bytes are missing or unreadable: " + ex.Message), baseImport,
                ReportedGitHead: request.ReportedGitHead);
        }
    }

    private static CscClosureProfileV1.Profile DeserializeCscProfile(ReadOnlySpan<byte> bytes)
    {
        return JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(bytes) ??
            throw new InvalidDataException("Pinned Csc closure profile is missing.");
    }

    private static void VerifyWitness(ReadOnlySpan<byte> bytes, string baseIndexSha,
        string baseClosureSha, string witnessSha, string primaryNodeId, string primaryArgvSha,
        string resourceStatus, string taskCrosswalkSha, string directComparisonSha)
    {
        if (BridgeSidecarImporterV1.Sha(bytes) != witnessSha)
            Refuse("CWINT03_V4_WITNESS_SHA", "Witness does not match its index pin.");
        using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions
            { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
        JsonElement witness = doc.RootElement;
        Shape(witness, ["Schema", "BaseIndexSha256", "BaseClosureSha256", "PrimaryNodeId",
            "PrimaryArgvSha256", "ResourceOutputStatus", "TaskCrosswalkSha256",
            "DirectBuildComparisonSha256", "Outputs", "Disposition", "TaskExecution",
            "ResponseConsumption", "Provenance", "Admission"]);
        StringField(witness, "Schema", TaskOutputWitnessSchema);
        StringField(witness, "Disposition", "unqualified-software-output-observation");
        StringField(witness, "TaskExecution", "NotEstablished");
        StringField(witness, "ResponseConsumption", "NotEstablished");
        StringField(witness, "Provenance", "NotEstablished");
        StringField(witness, "Admission", "NotAdmitted");
        Canonical(bytes, witness);
        if (Hash(witness, "BaseIndexSha256") != baseIndexSha ||
            Hash(witness, "BaseClosureSha256") != baseClosureSha ||
            Id(witness, "PrimaryNodeId") != primaryNodeId ||
            Hash(witness, "PrimaryArgvSha256") != primaryArgvSha ||
            Id(witness, "ResourceOutputStatus") != resourceStatus ||
            Hash(witness, "TaskCrosswalkSha256") != taskCrosswalkSha ||
            Hash(witness, "DirectBuildComparisonSha256") != directComparisonSha)
            Refuse("CWINT03_V4_WITNESS_BINDING", "Witness differs from the V2/profile/output-index pins.");
        if (witness.GetProperty("Outputs").ValueKind != JsonValueKind.Array)
            Refuse("CWINT03_V4_WITNESS_ROWS", "Witness outputs must be an array.");
    }

    private static void VerifyWitnessRows(ReadOnlySpan<byte> bytes,
        IReadOnlyList<BridgeCapturedInput> outputs)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions
            { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
        JsonElement rows = doc.RootElement.GetProperty("Outputs");
        if (rows.GetArrayLength() != outputs.Count)
            Refuse("CWINT03_V4_WITNESS_ROWS", "Witness output rows differ in cardinality.");
        int i = 0;
        foreach (JsonElement row in rows.EnumerateArray())
        {
            Shape(row, ["Role", "Path", "Sha256", "Bytes"]);
            BridgeCapturedInput output = outputs[i++];
            if (Id(row, "Role") != output.Role || SafePath(Id(row, "Path")) != output.RelativePath ||
                Hash(row, "Sha256") != output.Sha256 || row.GetProperty("Bytes").GetInt64() != output.Bytes)
                Refuse("CWINT03_V4_WITNESS_OUTPUT", "Witness output rows differ from the indexed output bytes/order.");
        }
    }

    private static void VerifyCompilerOutputIdentity(string workspaceRoot,
        IReadOnlyList<BridgeCapturedInput> outputs)
    {
        BridgeCapturedInput peOutput = outputs.Single(x => x.Role == "compiler-pe");
        BridgeCapturedInput pdbOutput = outputs.Single(x => x.Role == "compiler-pdb");
        BridgeCapturedInput refoutOutput = outputs.Single(x => x.Role == "compiler-refout");
        byte[] peBytes = ReadPinnedOutput(peOutput);
        byte[] pdbBytes = ReadPinnedOutput(pdbOutput);
        byte[] refoutBytes = ReadPinnedOutput(refoutOutput);

        try
        {
            using PEReader pe = new PEReader(new MemoryStream(peBytes, writable: false));
            using MetadataReaderProvider pdbProvider = MetadataReaderProvider.FromPortablePdbStream(
                new MemoryStream(pdbBytes, writable: false));
            MetadataReader peMetadata = pe.GetMetadataReader();
            MetadataReader pdbMetadata = pdbProvider.GetMetadataReader();
            byte[] pdbId = pdbMetadata.DebugMetadataHeader?.Id.ToArray() ?? [];
            DebugDirectoryEntry[] codeViewEntries = pe.ReadDebugDirectory()
                .Where(entry => entry.Type == DebugDirectoryEntryType.CodeView).ToArray();
            if (!peMetadata.IsAssembly || pdbId.Length != 20 || codeViewEntries.Length != 1)
                Refuse("CWINT03_V4_OUTPUT_IDENTITY", "PE/PDB output pair is not a single portable managed assembly identity.");
            DebugDirectoryEntry codeViewEntry = codeViewEntries[0];
            CodeViewDebugDirectoryData codeView = pe.ReadCodeViewDebugDirectoryData(codeViewEntry);
            if (codeView.Guid != new Guid(pdbId.AsSpan(0, 16)) || codeView.Age != 1 ||
                codeViewEntry.Stamp != BinaryPrimitives.ReadUInt32LittleEndian(pdbId.AsSpan(16)))
                Refuse("CWINT03_V4_PDB_IDENTITY", "PE CodeView identity does not match the portable PDB content id.");

            using PEReader refout = new PEReader(new MemoryStream(refoutBytes, writable: false));
            MetadataReader refoutMetadata = refout.GetMetadataReader();
            if (!refoutMetadata.IsAssembly ||
                !StringComparer.Ordinal.Equals(AssemblyIdentity(peMetadata), AssemblyIdentity(refoutMetadata)))
                Refuse("CWINT03_V4_REFOUT_IDENTITY", "PE and compiler refout assembly identities differ.");
        }
        catch (V4Refusal)
        {
            throw;
        }
        catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException or ArgumentException)
        {
            Refuse("CWINT03_V4_OUTPUT_IDENTITY", "PE, PDB or refout bytes are not a supported managed compiler output set: " + ex.Message);
        }

        byte[] ReadPinnedOutput(BridgeCapturedInput output)
        {
            byte[] bytes = File.ReadAllBytes(OwnedFileReader.Resolve(workspaceRoot, output.RelativePath));
            if (bytes.LongLength != output.Bytes || !BridgeSidecarImporterV1.Sha(bytes).Equals(
                output.Sha256, StringComparison.OrdinalIgnoreCase))
                Refuse("CWINT03_V4_OUTPUT_DRIFT", "Compiler output changed before semantic identity parsing.");
            return bytes;
        }

        static string AssemblyIdentity(MetadataReader metadata)
        {
            AssemblyDefinition definition = metadata.GetAssemblyDefinition();
            string culture = definition.Culture.IsNil ? string.Empty : metadata.GetString(definition.Culture);
            string publicKey = definition.PublicKey.IsNil ? string.Empty :
                Convert.ToHexString(metadata.GetBlobBytes(definition.PublicKey));
            return string.Join("\n", metadata.GetString(definition.Name), definition.Version.ToString(), culture,
                ((int)definition.Flags).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ((int)definition.HashAlgorithm).ToString(System.Globalization.CultureInfo.InvariantCulture), publicKey);
        }
    }

    private static (HashSet<string> Paths, long Bytes) ReadBaseChunks(ReadOnlySpan<byte> baseIndex)
    {
        using JsonDocument doc = JsonDocument.Parse(baseIndex.ToArray(), new JsonDocumentOptions
            { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        foreach (JsonElement chunk in doc.RootElement.GetProperty("Chunks").EnumerateArray())
        {
            string path = SafePath(chunk.GetProperty("Path").GetString() ?? string.Empty);
            if (!paths.Add(path)) Refuse("CWINT03_V4_BASE_CHUNK", "V2 base contains duplicate chunk paths.");
            bytes = checked(bytes + chunk.GetProperty("Bytes").GetInt64());
        }
        return (paths, bytes);
    }

    private static byte[] ReadExactChunk(string path, int bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        if (file.Length != bytes) Refuse("CWINT03_V4_TRUNCATED", "V4 chunk length differs from its descriptor.");
        byte[] data = new byte[bytes];
        int offset = 0;
        while (offset < data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = file.Read(data, offset, data.Length - offset);
            if (count == 0) Refuse("CWINT03_V4_TRUNCATED", "V4 chunk ended early.");
            offset += count;
        }
        if (file.ReadByte() != -1) Refuse("CWINT03_V4_TRUNCATED", "V4 chunk grew while being read.");
        return data;
    }

    private static void Shape(JsonElement element, IReadOnlyList<string> fields)
    {
        if (element.ValueKind != JsonValueKind.Object) Refuse("CWINT03_V4_SCHEMA", "Expected JSON object.");
        HashSet<string> expected = new HashSet<string>(fields, StringComparer.Ordinal);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!expected.Contains(property.Name) || !seen.Add(property.Name))
                Refuse("CWINT03_V4_SCHEMA", "Unknown or duplicate field " + property.Name + ".");
        if (seen.Count != expected.Count) Refuse("CWINT03_V4_SCHEMA", "Required V4 property is missing.");
    }

    private static void Canonical(ReadOnlySpan<byte> raw, JsonElement element)
    {
        if (!raw.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(element)))
            Refuse("CWINT03_V4_CANONICAL", "V4 JSON must be compact canonical UTF-8.");
    }

    private static void StringField(JsonElement obj, string field, string expected)
    {
        if (obj.GetProperty(field).GetString() != expected)
            Refuse("CWINT03_V4_SCHEMA", "Unsupported V4 schema identifier.");
    }

    private static string Id(JsonElement obj, string field)
    {
        string? value = obj.GetProperty(field).GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512 || value.Any(char.IsControl))
            Refuse("CWINT03_V4_IDENTITY", "Invalid output identity field " + field + ".");
        return value;
    }

    private static string SafePath(string value)
    {
        try { return BridgeSidecarImporterV1.SafeRelativePath(value); }
        catch (BridgeSidecarImporterV1.BridgeImportRefusal ex)
        { Refuse("CWINT03_V4_PATH", ex.Message); return string.Empty; }
    }

    private static string Hash(JsonElement obj, string field)
    {
        string? value = obj.GetProperty(field).GetString();
        if (!ValidHash(value)) Refuse("CWINT03_V4_SHA", "Bad uppercase SHA-256 " + field + ".");
        return value!;
    }

    private static bool ValidHash(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    private static int Int32(JsonElement obj, string field)
    {
        if (obj.GetProperty(field).ValueKind != JsonValueKind.Number ||
            !obj.GetProperty(field).TryGetInt32(out int value))
            Refuse("CWINT03_V4_BUDGET", "Invalid integer field " + field + ".");
        return obj.GetProperty(field).GetInt32();
    }

    private static void ArrayCount(JsonElement array, int min, int max)
    {
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() < min ||
            array.GetArrayLength() > max)
            Refuse("CWINT03_V4_BUDGET", "V4 array count exceeds supported limits.");
    }

    private static void Refuse(string code, string message) => throw new V4Refusal(code, message);
    private sealed class V4Refusal(string code, string message) : Exception(message)
    {
        public string Code { get; } = code;
    }
}
