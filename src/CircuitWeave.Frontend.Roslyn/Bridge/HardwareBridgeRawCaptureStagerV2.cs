using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Core-owned transport adapter from the raw HardwareBridge Csc byte capture to the
/// staged Core V2 closure format. This is transport only: caller roots are candidate
/// selectors and the result is never admission or compiler-execution authority.
/// </summary>
public static class HardwareBridgeRawCaptureStagerV2
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int RowsPerChunk = 64;

    public sealed record Result(string Status, string Admission, string RawIndexSha256,
        string RawCaptureRootSha256, string StagedIndexSha256, string StagedClosureSha256,
        string TransportMapSha256, string CscClosureProfileSha256, string PublishedWorkspace,
        int Inputs, int Chunks, long InputBytes, string CoreImportStatus,
        string CscClosureProfileStatus);

    private sealed record StagedRow(string Path, string Role, string Sha256, long Bytes);
    private sealed record StagedChunk(string Path, string Sha256, int Bytes, int Rows);
    private sealed record TransportRow(int CoreRowOrdinal, string StagedPath, string RawLogicalPath,
        string Kind, string NodeId, string ObservedPath, string SourceRole, string Role,
        long Bytes, string Sha256);

    /// <summary>
    /// Re-verifies the raw capture, copies every captured file into a new sibling workspace,
    /// writes a deterministic Core V2 index and provenance crosswalk, and independently
    /// imports the staged package before atomically publishing it at <paramref name="outputWorkspace"/>.
    /// </summary>
    public static Result Stage(string rawWorkspace, string rawIndexRelativePath,
        string expectedRawIndexSha256, string expectedRawCaptureRootSha256,
        string outputWorkspace, IReadOnlyList<BridgeRootSelection> candidateRoots,
        CancellationToken cancellationToken = default)
    {
        if (candidateRoots is null || candidateRoots.Count is < 1 or > 32)
            throw new InvalidDataException("A caller-owned candidate root list (1..32) is required for Core V2 staging.");

        HardwareBridgeCscCaptureImporterV2.Result raw = HardwareBridgeCscCaptureImporterV2.Import(
            rawWorkspace, rawIndexRelativePath, expectedRawIndexSha256,
            expectedRawCaptureRootSha256, cancellationToken);
        if (raw.Status != "UnqualifiedByteInventory" || raw.Admission != "NotAdmitted")
            throw new InvalidDataException("Raw capture did not pass Core's unqualified byte import.");

        string inputRoot = OwnedFileReader.ValidateWorkspace(rawWorkspace);
        string relativeIndex = BridgeSidecarImporterV1.SafeRelativePath(rawIndexRelativePath);
        string indexPath = OwnedFileReader.Resolve(inputRoot, relativeIndex);
        byte[] rawIndex = ReadPinnedIndex(indexPath, expectedRawIndexSha256, cancellationToken);
        using JsonDocument rawDocument = JsonDocument.Parse(rawIndex);
        JsonElement rawRows = rawDocument.RootElement.GetProperty("entries");
        if (rawRows.GetArrayLength() != raw.Inventory.Count)
            throw new InvalidDataException("Raw capture row inventory changed after verification.");

        if (!Path.IsPathFullyQualified(outputWorkspace))
            throw new IOException("Staged output must be an absolute, currently absent path.");
        string output = Path.GetFullPath(outputWorkspace);
        if (Directory.Exists(output) || File.Exists(output))
            throw new IOException("Staged output must be an absolute, currently absent path.");
        string parent = Path.GetDirectoryName(output) ?? throw new IOException("Staged output has no parent directory.");
        _ = OwnedFileReader.ValidateWorkspace(parent);
        if (IsSameOrDescendant(inputRoot, output) || IsSameOrDescendant(output, inputRoot))
            throw new IOException("Raw input and staged output workspaces must not overlap.");
        string staging = Path.Combine(parent, ".cw-raw-stage-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(staging) || File.Exists(staging))
            throw new IOException("Cannot allocate a unique staged workspace.");
        Directory.CreateDirectory(staging);
        _ = OwnedFileReader.ValidateWorkspace(staging);

        try
        {
            List<StagedRow> stagedRows = new List<StagedRow>(raw.Inventory.Count);
            List<TransportRow> transportRows = new List<TransportRow>(raw.Inventory.Count);
            long copiedBytes = 0;
            int rowIndex = 0;
            foreach (JsonElement row in rawRows.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                HardwareBridgeCscCaptureImporterV2.Input imported = raw.Inventory[rowIndex];
                string kind = row.GetProperty("kind").GetString()!;
                string node = row.GetProperty("nodeId").GetString()!;
                string logical = row.GetProperty("logicalPath").GetString()!;
                string observed = row.GetProperty("path").GetString()!;
                long bytes = row.GetProperty("bytes").GetInt64();
                string sha = row.GetProperty("sha256").GetString()!.ToLowerInvariant();
                if (imported.Kind != kind || imported.NodeId != node || imported.LogicalPath != logical ||
                    imported.ObservedPath != observed || imported.Bytes != bytes || imported.Sha256 != sha)
                    throw new InvalidDataException("Raw capture inventory changed between verification and staging.");

                string nodeKey = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(node))).ToLowerInvariant()[..20];
                string relative = $"input/{nodeKey}/{kind}/{logical}";
                if (relative.Length > 512)
                {
                    string leaf = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(node + "\n" + kind + "\n" + logical)))
                        .ToLowerInvariant();
                    relative = $"input/{nodeKey}/{kind}/{leaf}.bin";
                }
                relative = BridgeSidecarImporterV1.SafeRelativePath(relative);
                string role = kind switch
                {
                    "csc-source" => "source",
                    "generator-source" => "generated-source",
                    _ => "metadata-only"
                };
                string destination = Path.Combine(staging, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                CopyAndVerifyRawRow(inputRoot, Path.GetDirectoryName(indexPath)!, row, destination,
                    bytes, sha, cancellationToken);
                stagedRows.Add(new(relative, role, sha.ToUpperInvariant(), bytes));
                transportRows.Add(new(-1, relative, logical, kind, node, observed,
                    imported.Role, role, bytes, sha));
                copiedBytes = checked(copiedBytes + bytes);
                rowIndex++;
            }
            if (copiedBytes != raw.InputBytes)
                throw new InvalidDataException("Staged byte total differs from the verified raw capture.");

            stagedRows.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            Dictionary<string, TransportRow> transportByPath = transportRows.ToDictionary(x => x.StagedPath, StringComparer.Ordinal);
            TransportRow[] orderedTransportRows = stagedRows.Select((row, ordinal) =>
            {
                if (!transportByPath.TryGetValue(row.Path, out TransportRow? transport))
                    throw new InvalidDataException("Staged input has no raw provenance row.");
                return transport with { CoreRowOrdinal = ordinal };
            }).ToArray();
            byte[] closureBytes;
            List<StagedChunk> chunks = WriteJsonlChunks(staging, stagedRows, out closureBytes, cancellationToken);
            string closureSha = Convert.ToHexString(SHA256.HashData(closureBytes)).ToUpperInvariant();
            var indexModel = new
            {
                Schema = BridgeSegmentIndexImporterV2.Schema,
                Roots = candidateRoots.Select(root => new
                {
                    TypeName = root.TypeName,
                    MethodName = root.MethodName,
                    MetadataToken = root.MetadataToken,
                    TypeArguments = root.TypeArguments,
                    MethodArguments = root.MethodArguments
                }).ToArray(),
                Chunks = chunks,
                ClosureSha256 = closureSha
            };
            byte[] stagedIndexBytes = JsonSerializer.SerializeToUtf8Bytes(indexModel);
            string stagedIndexPath = Path.Combine(staging, "index.json");
            WriteNew(stagedIndexPath, stagedIndexBytes);
            byte[] cscProfileBytes = BuildCscClosureProfile(rawDocument.RootElement, raw,
                stagedRows, orderedTransportRows, Hash(stagedIndexBytes), closureSha, cancellationToken);
            string cscProfileSha = Hash(cscProfileBytes);
            WriteNew(Path.Combine(staging, "csc-closure-profile.json"), cscProfileBytes);
            byte[] mapBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Schema = "circuitweave.hardwarebridge-raw-to-staged-crosswalk/v1",
                Status = "CandidateOnly",
                Admission = "NotAdmitted",
                RawIndexSha256 = raw.IndexSha256,
                RawCaptureRootSha256 = raw.CaptureRootSha256,
                StagedIndexSha256 = Hash(stagedIndexBytes),
                CscClosureProfileSha256 = cscProfileSha,
                Rows = orderedTransportRows
            });
            WriteNew(Path.Combine(staging, "transport-map.json"), mapBytes);

            BridgeV2IndexResult importedStaged = BridgeSegmentIndexImporterV2.Import(
                new(stagedIndexBytes, staging, closureSha, Hash(stagedIndexBytes).ToUpperInvariant()), cancellationToken);
            if (importedStaged.State != BridgeImportState.Candidate ||
                importedStaged.Inputs?.Count != stagedRows.Count ||
                importedStaged.Roots?.Count != candidateRoots.Count)
                throw new InvalidDataException("Core staged V2 importer rejected the newly generated transport package: " +
                    importedStaged.Diagnostic.Code + " " + importedStaged.Diagnostic.Message);
            CscClosureProfileV1.Result profileAudit = CscClosureProfileV1.Audit(staging,
                cscProfileBytes, cscProfileSha, stagedIndexBytes,
                Hash(stagedIndexBytes).ToUpperInvariant(), closureSha, cancellationToken);
            if (profileAudit.Status != "CandidateOnly" || profileAudit.Files != stagedRows.Count ||
                profileAudit.Commands != raw.Commands || profileAudit.Admission != "NotAdmitted")
                throw new InvalidDataException("Core Csc closure-profile auditor rejected the generated candidate sidecar.");
            OwnedFileReader.Verify(Path.Combine(staging, "index.json"), Hash(stagedIndexBytes).ToUpperInvariant(),
                stagedIndexBytes.Length, cancellationToken);
            OwnedFileReader.Verify(Path.Combine(staging, "transport-map.json"), Hash(mapBytes).ToUpperInvariant(),
                mapBytes.Length, cancellationToken);
            OwnedFileReader.Verify(Path.Combine(staging, "csc-closure-profile.json"),
                cscProfileSha.ToUpperInvariant(), cscProfileBytes.Length, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(output) || File.Exists(output))
                throw new IOException("Staged output appeared before atomic publication.");
            Directory.Move(staging, output);
            return new("CandidateOnly", "NotAdmitted", raw.IndexSha256, raw.CaptureRootSha256,
                Hash(stagedIndexBytes).ToUpperInvariant(), closureSha, Hash(mapBytes), cscProfileSha,
                output, stagedRows.Count, chunks.Count, copiedBytes, importedStaged.State.ToString(),
                profileAudit.Status);
        }
        catch
        {
            DeleteOwnedStaging(staging, parent);
            throw;
        }
    }

    private static byte[] BuildCscClosureProfile(JsonElement rawIndex,
        HardwareBridgeCscCaptureImporterV2.Result raw, IReadOnlyList<StagedRow> stagedRows,
        IReadOnlyList<TransportRow> transportRows, string coreIndexSha, string coreClosureSha,
        CancellationToken cancellationToken)
    {
        CscClosureProfileV1.FileEntry[] files = stagedRows.Select((row, ordinal) =>
        {
            TransportRow transport = transportRows[ordinal];
            if (transport.CoreRowOrdinal != ordinal || transport.StagedPath != row.Path ||
                transport.Role != row.Role || transport.Sha256 != row.Sha256.ToLowerInvariant() ||
                transport.Bytes != row.Bytes)
                throw new InvalidDataException("Core V2 rows and raw crosswalk disagree while building Csc profile.");
            return new CscClosureProfileV1.FileEntry(ordinal, transport.NodeId, transport.Kind,
                transport.SourceRole, transport.RawLogicalPath, transport.ObservedPath,
                transport.StagedPath, transport.Role, transport.Bytes, transport.Sha256);
        }).ToArray();
        Dictionary<(string Node, string Kind, string Path), Queue<int>> byArgvInput = new Dictionary<(string Node, string Kind, string Path), Queue<int>>();
        foreach (TransportRow row in transportRows)
        {
            if (!IsProfileArgvKind(row.Kind)) continue;
            string path = HardwareBridgeCscCaptureImporterV2.NormalizeObservedPath(row.ObservedPath);
            (string NodeId, string Kind, string path) key = (row.NodeId, row.Kind, path);
            if (!byArgvInput.TryGetValue(key, out Queue<int>? ordinals))
                byArgvInput.Add(key, ordinals = new Queue<int>());
            ordinals.Enqueue(row.CoreRowOrdinal);
        }

        JsonElement rawCommands = rawIndex.GetProperty("commands");
        List<CscClosureProfileV1.Command> commands = new List<CscClosureProfileV1.Command>(rawCommands.GetArrayLength());
        List<CscClosureProfileV1.Toolchain> toolchains = new List<CscClosureProfileV1.Toolchain>(rawCommands.GetArrayLength());
        foreach (JsonElement command in rawCommands.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string nodeId = command.GetProperty("nodeId").GetString()!;
            string workingDirectory = command.GetProperty("workingDirectory").GetString()!;
            string? generatorOutput = command.GetProperty("generatorOutputDirectory").ValueKind == JsonValueKind.Null
                ? null : command.GetProperty("generatorOutputDirectory").GetString();
            string[] argv = command.GetProperty("argv").EnumerateArray().Select(x => x.GetString()!).ToArray();
            CscClosureProfileV1.CommandToken[] tokens = new CscClosureProfileV1.CommandToken[argv.Length];
            for (int ordinal = 0; ordinal < argv.Length; ordinal++)
            {
                string token = argv[ordinal];
                if (!HardwareBridgeCscCaptureImporterV2.TryClassifyArgvInput(token,
                        out string rawKind, out string candidatePath))
                {
                    tokens[ordinal] = new(ordinal, token, "option", null);
                    continue;
                }
                string normalized = HardwareBridgeCscCaptureImporterV2.NormalizeArgumentPath(
                    candidatePath, workingDirectory);
                (string nodeId, string rawKind, string normalized) key = (nodeId, rawKind, normalized);
                if (!byArgvInput.TryGetValue(key, out Queue<int>? matches) || matches.Count == 0)
                    throw new InvalidDataException("Raw Csc argv has no one-to-one staged profile row.");
                tokens[ordinal] = new(ordinal, token, ProfileTokenKind(rawKind), matches.Dequeue());
            }
            commands.Add(new(nodeId, command.GetProperty("projectRole").GetString()!, workingDirectory,
                generatorOutput, command.GetProperty("argvSha256").GetString()!, tokens));

            TransportRow compiler = transportRows.SingleOrDefault(x => x.NodeId == nodeId && x.Kind == "csc-binary")
                ?? throw new InvalidDataException("Raw Csc toolchain lacks its compiler image row.");
            TransportRow project = transportRows.SingleOrDefault(x => x.NodeId == nodeId && x.Kind == "project")
                ?? throw new InvalidDataException("Raw Csc toolchain lacks its project row.");
            TransportRow? assets = transportRows.SingleOrDefault(x => x.NodeId == nodeId && x.Kind == "assets");
            toolchains.Add(new(nodeId, compiler.Sha256, project.Sha256, assets?.Sha256));
        }
        if (byArgvInput.Values.Any(q => q.Count != 0))
            throw new InvalidDataException("Raw Csc profile generation left captured argv rows unbound.");
        CscClosureProfileV1.GeneratedEntry[] generated = files.Where(x => x.Kind == "generator-source")
            .Select(x => new CscClosureProfileV1.GeneratedEntry(x.NodeId, x.CoreRowOrdinal,
                x.LogicalPath, x.CorePath, x.Bytes, x.Sha256)).ToArray();
        CscClosureProfileV1.Profile profile = new CscClosureProfileV1.Profile(CscClosureProfileV1.Schema,
            "candidate-only", raw.CaptureRootSha256, raw.IndexSha256, coreIndexSha.ToLowerInvariant(),
            coreClosureSha.ToLowerInvariant(), commands.ToArray(), files, generated, toolchains.ToArray(),
            new("NotEstablished", "NotEstablished", "NotAdmitted"));
        byte[] profileBytes = JsonSerializer.SerializeToUtf8Bytes(profile);
        if (profileBytes.Length > CscClosureProfileV1.MaxProfileBytes)
            throw new InvalidDataException("Generated Csc closure profile exceeds the Core profile bound.");
        return profileBytes;
    }

    private static bool IsProfileArgvKind(string kind) => kind is
        "csc-source" or "reference" or "analyzer" or "analyzer-config" or "additional-file" or
        "source-link" or "app-config" or "embedded";

    private static string ProfileTokenKind(string rawKind) => rawKind switch
    {
        "csc-source" => "source",
        "reference" => "reference",
        "analyzer" => "analyzer",
        "analyzer-config" => "analyzer-config",
        "additional-file" => "additional",
        "source-link" => "source-link",
        "app-config" => "app-config",
        "embedded" => "embedded",
        _ => throw new InvalidDataException("Unsupported raw Csc profile input kind.")
    };

    private static byte[] ReadPinnedIndex(string path, string expectedSha, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        if (stream.Length is < 1 or > HardwareBridgeCscCaptureImporterV2.MaxIndexBytes)
            throw new InvalidDataException("Raw index exceeds byte bound after verification.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || Hash(bytes) != expectedSha)
            throw new InvalidDataException("Raw index changed after its independent verification.");
        return bytes;
    }

    private static void CopyAndVerifyRawRow(string workspace, string indexDirectory, JsonElement row,
        string destination, long expectedBytes, string expectedSha, CancellationToken token)
    {
        using IncrementalHash fullHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using FileStream output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        long total = 0;
        foreach (JsonElement chunk in row.GetProperty("chunks").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string name = chunk.GetProperty("name").GetString()!;
            string relativeChunk = Path.GetRelativePath(workspace, Path.Combine(indexDirectory, name)).Replace('\\', '/');
            string fullChunk = OwnedFileReader.Resolve(workspace, relativeChunk);
            long expectedChunkBytes = chunk.GetProperty("bytes").GetInt64();
            string expectedChunkSha = chunk.GetProperty("sha256").GetString()!.ToLowerInvariant();
            using FileStream input = new FileStream(fullChunk, FileMode.Open, FileAccess.Read, FileShare.Read,
                65_536, FileOptions.SequentialScan);
            using IncrementalHash chunkHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[65_536];
            long chunkBytes = 0;
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                chunkBytes = checked(chunkBytes + count);
                total = checked(total + count);
                if (chunkBytes > expectedChunkBytes || total > expectedBytes)
                    throw new InvalidDataException("Raw file chunk grew during staged copy.");
                chunkHash.AppendData(buffer, 0, count);
                fullHash.AppendData(buffer, 0, count);
                output.Write(buffer, 0, count);
            }
            if (chunkBytes != expectedChunkBytes ||
                Convert.ToHexString(chunkHash.GetHashAndReset()).ToLowerInvariant() != expectedChunkSha)
                throw new InvalidDataException("Raw file chunk changed during staged copy.");
        }
        output.Flush(flushToDisk: true);
        if (total != expectedBytes || Convert.ToHexString(fullHash.GetHashAndReset()).ToLowerInvariant() != expectedSha)
            throw new InvalidDataException("Raw file bytes changed during staged copy.");
    }

    private static List<StagedChunk> WriteJsonlChunks(string workspace, IReadOnlyList<StagedRow> rows,
        out byte[] closureBytes, CancellationToken token)
    {
        List<StagedChunk> chunks = new List<StagedChunk>();
        using MemoryStream closure = new MemoryStream();
        for (int start = 0; start < rows.Count; start += RowsPerChunk)
        {
            token.ThrowIfCancellationRequested();
            StagedRow[] batch = rows.Skip(start).Take(RowsPerChunk).ToArray();
            using MemoryStream bytes = new MemoryStream();
            foreach (StagedRow row in batch)
            {
                byte[] line = JsonSerializer.SerializeToUtf8Bytes(row);
                bytes.Write(line);
                bytes.WriteByte((byte)'\n');
            }
            byte[] content = bytes.ToArray();
            if (content.Length > BridgeSegmentIndexImporterV2.MaxChunkBytes)
                throw new InvalidDataException("Generated staged JSONL chunk exceeds Core V2 bound.");
            string name = $"chunks/chunk-{chunks.Count:D8}.jsonl";
            string path = Path.Combine(workspace, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            WriteNew(path, content);
            string sha = Hash(content);
            chunks.Add(new(name, sha.ToUpperInvariant(), content.Length, batch.Length));
            closure.Write(content);
        }
        closureBytes = closure.ToArray();
        if (closureBytes.Length > BridgeSegmentIndexImporterV2.MaxChunkManifestBytes)
            throw new InvalidDataException("Generated staged closure exceeds Core V2 manifest bound.");
        return chunks;
    }

    private static void WriteNew(string path, byte[] bytes)
    {
        using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static bool IsSameOrDescendant(string parent, string candidate)
    {
        string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar;
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));
        return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)), full,
                   StringComparison.OrdinalIgnoreCase) ||
               full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static void DeleteOwnedStaging(string staging, string parent)
    {
        string full = Path.GetFullPath(staging);
        string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar + ".cw-raw-stage-";
        if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Directory.Exists(full) &&
            (File.GetAttributes(full) & FileAttributes.ReparsePoint) == 0)
            Directory.Delete(full, recursive: true);
    }
}
