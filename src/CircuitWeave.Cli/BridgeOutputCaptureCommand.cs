using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;

namespace CircuitWeave.Cli;

/// <summary>
/// Produces a Core-owned combined V2/V4 workspace from externally pinned bytes.
/// This command never establishes Csc execution, response consumption, provenance,
/// trust, or hardware admission.
/// </summary>
public static class BridgeOutputCaptureCommand
{
    private const string ChunkPath = "bridge-v4-output/chunk-00000000.jsonl";
    private const int BufferSize = 64 * 1024;

    private sealed record Options(string BaseWorkspace, string BaseIndex, string BaseIndexSha,
        string BaseClosureSha, string CscProfile, string CscProfileSha, string CaptureRootSha,
        string CaptureIndexSha, string Manifest, string ManifestSha, string OutputWorkspace,
        string OutputIndex, string OutputWitness);
    private sealed record BaseChunk(string Path, string Sha256, long Bytes);
    private sealed record OutputRow(string Path, string Role, string Sha256, long Bytes);

    /// <summary>Arguments include <c>bridge capture-csc-outputs</c> at positions zero and one.</summary>
    public static int Run(string[] args)
    {
        try
        {
            Options o = Parse(args);
            byte[] baseIndex = ReadPinned(o.BaseIndex, BridgeSegmentIndexImporterV2.MaxIndexBytes,
                o.BaseIndexSha, "base V2 index");
            byte[] profileBytes = ReadPinned(o.CscProfile, CscClosureProfileV1.MaxProfileBytes,
                o.CscProfileSha, "Csc profile");
            byte[] manifestBytes = ReadPinned(o.Manifest, BridgeV4OutputManifestV1.MaxManifestBytes,
                o.ManifestSha, "Csc output manifest");
            string baseWorkspace = ExistingDirectory(o.BaseWorkspace);
            CheckNoReparse(baseWorkspace, requireLeaf: true);
            string outputWorkspace = NewTempChild(o.OutputWorkspace, directory: true);
            string outputIndexPath = NewTempChild(o.OutputIndex, directory: false);
            string outputWitnessPath = NewTempChild(o.OutputWitness, directory: false);
            if (PathEquals(baseWorkspace, outputWorkspace) || Under(outputWorkspace, baseWorkspace) ||
                Under(baseWorkspace, outputWorkspace) || PathEquals(outputIndexPath, outputWitnessPath))
                throw new InvalidDataException("Base and output paths must be distinct.");

            BridgeV2IndexResult baseResult = BridgeSegmentIndexImporterV2.Import(new(
                baseIndex, baseWorkspace, o.BaseClosureSha.ToUpperInvariant(), o.BaseIndexSha.ToUpperInvariant()));
            if (baseResult.State != BridgeImportState.Candidate || baseResult.Inputs is null)
                throw new InvalidDataException("Independent V2 import failed: " + baseResult.Diagnostic.Code + ": " + baseResult.Diagnostic.Message);
            BaseChunk[] chunks = ReadBaseChunks(baseIndex);

            Directory.CreateDirectory(outputWorkspace);
            CheckNoReparse(outputWorkspace, requireLeaf: true);
            CopyBaseWorkspace(baseWorkspace, outputWorkspace, baseResult.Inputs, chunks);

            CscClosureProfileV1.Profile profile = DeserializeProfile(profileBytes);
            CscClosureProfileV1.Result profileAudit = CscClosureProfileV1.Audit(outputWorkspace,
                profileBytes, o.CscProfileSha.ToUpperInvariant(), baseIndex,
                o.BaseIndexSha.ToUpperInvariant(), o.BaseClosureSha.ToUpperInvariant());
            if (profileAudit.Status != "CandidateOnly" || profileAudit.Execution != "NotEstablished" ||
                profileAudit.Provenance != "NotEstablished" || profileAudit.Admission != "NotAdmitted")
                throw new InvalidDataException("Csc profile audit returned a non-candidate status.");

            BridgeV4OutputManifestV1.Manifest manifest = BridgeV4OutputManifestV1.Parse(
                manifestBytes, o.ManifestSha, o.CaptureIndexSha, o.CaptureRootSha, profile);
            List<OutputRow> rows = new List<OutputRow>(manifest.Outputs.Length);
            foreach (BridgeV4OutputManifestV1.Output output in manifest.Outputs)
            {
                string logical = LogicalPath(output.LogicalPath);
                CopyPinnedFile(output.SourcePath, outputWorkspace, logical, output.Bytes,
                    output.Sha256, BridgeV4OutputManifestV1.MaxOutputBytes);
                rows.Add(new(logical, output.Role, output.Sha256.ToUpperInvariant(), output.Bytes));
            }
            rows.Sort((a, b) => StringComparer.Ordinal.Compare(a.Path, b.Path));
            if (rows.Zip(rows.Skip(1), (a, b) => StringComparer.Ordinal.Compare(a.Path, b.Path) < 0).Any(ok => !ok))
                throw new InvalidDataException("V4 rows must have unique UTF-16 ordinal paths.");

            string chunkPath = ChooseChunkPath(chunks, rows);
            byte[] chunkBytes = SerializeRows(rows);
            WriteWorkspaceFile(outputWorkspace, chunkPath, chunkBytes);
            string outputClosureSha = Sha(chunkBytes);
            string baseIndexSha = o.BaseIndexSha.ToUpperInvariant();
            string baseClosureSha = o.BaseClosureSha.ToUpperInvariant();
            string argvSha = manifest.PrimaryArgvSha256.ToUpperInvariant();
            string crosswalkSha = manifest.TaskCrosswalkSha256.ToUpperInvariant();
            string comparisonSha = manifest.DirectBuildComparisonSha256.ToUpperInvariant();

            byte[] witness = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Schema = BridgeSegmentIndexImporterV4.TaskOutputWitnessSchema,
                BaseIndexSha256 = o.CaptureIndexSha.ToUpperInvariant(),
                BaseClosureSha256 = o.CaptureRootSha.ToUpperInvariant(),
                PrimaryNodeId = manifest.PrimaryNodeId,
                PrimaryArgvSha256 = argvSha,
                ResourceOutputStatus = manifest.ResourceOutputStatus,
                TaskCrosswalkSha256 = crosswalkSha,
                DirectBuildComparisonSha256 = comparisonSha,
                Outputs = rows,
                Disposition = "unqualified-software-output-observation",
                TaskExecution = "NotEstablished",
                ResponseConsumption = "NotEstablished",
                Provenance = "NotEstablished",
                Admission = "NotAdmitted"
            });
            string witnessSha = Sha(witness);
            byte[] outputIndex = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Schema = BridgeSegmentIndexImporterV4.Schema,
                Disposition = "unqualified-software-output-observation",
                BaseIndexSha256 = o.CaptureIndexSha.ToUpperInvariant(),
                BaseClosureSha256 = o.CaptureRootSha.ToUpperInvariant(),
                TaskOutputWitnessSha256 = witnessSha,
                PrimaryNodeId = manifest.PrimaryNodeId,
                PrimaryArgvSha256 = argvSha,
                ResourceOutputStatus = manifest.ResourceOutputStatus,
                TaskCrosswalkSha256 = crosswalkSha,
                DirectBuildComparisonSha256 = comparisonSha,
                Chunks = new[] { new { Path = chunkPath, Sha256 = outputClosureSha, Bytes = chunkBytes.Length, Rows = rows.Count } },
                ClosureSha256 = outputClosureSha,
                TaskExecution = "NotEstablished",
                ResponseConsumption = "NotEstablished",
                Provenance = "NotEstablished",
                Admission = "NotAdmitted"
            });
            WriteNewFile(outputIndexPath, outputIndex);
            WriteNewFile(outputWitnessPath, witness);

            BridgeV4OutputIndexResult imported = BridgeSegmentIndexImporterV4.Import(new(
                baseIndex, baseClosureSha, baseIndexSha, o.CaptureRootSha.ToUpperInvariant(),
                o.CaptureIndexSha.ToUpperInvariant(), profileBytes, o.CscProfileSha.ToUpperInvariant(),
                outputWorkspace, outputIndex, outputClosureSha, Sha(outputIndex), witness, witnessSha));
            if (imported.State != BridgeImportState.Candidate || imported.Execution != "NotEstablished" ||
                imported.Provenance != "NotEstablished" || imported.Admission != "NotAdmitted")
                throw new InvalidDataException("Independent V4 import failed: " + imported.Diagnostic.Code + ": " + imported.Diagnostic.Message);

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.bridge-v4-output-capture-receipt/v1",
                status = "CandidateOnly",
                workspace = outputWorkspace,
                outputIndex = outputIndexPath,
                outputIndexSha256 = Sha(outputIndex).ToLowerInvariant(),
                outputClosureSha256 = outputClosureSha.ToLowerInvariant(),
                outputWitness = outputWitnessPath,
                outputWitnessSha256 = witnessSha.ToLowerInvariant(),
                outputs = rows.Count,
                outputBytes = rows.Sum(x => x.Bytes),
                independentImport = imported.Diagnostic.Code,
                taskExecution = "NotEstablished",
                responseConsumption = "NotEstablished",
                provenance = "NotEstablished",
                admission = "NotAdmitted"
            }));
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
                                   InvalidDataException or JsonException or OverflowException or NotSupportedException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.bridge-v4-output-capture-refusal/v1",
                disposition = "Blocked",
                reason = ex.Message,
                taskExecution = "NotEstablished",
                provenance = "NotEstablished",
                admission = "NotAdmitted"
            }));
            return 2;
        }
    }

    private static Options Parse(string[] args)
    {
        if (args.Length < 2 || args[0] != "bridge" || args[1] != "capture-csc-outputs")
            throw new ArgumentException("Expected bridge capture-csc-outputs.");
        string[] names = ["--base-workspace", "--base-index", "--base-index-sha256", "--base-closure-sha256",
            "--csc-profile", "--csc-profile-sha256", "--capture-root-sha256", "--capture-index-sha256",
            "--manifest", "--manifest-sha256", "--output-workspace", "--output-index", "--output-witness"];
        Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !names.Contains(args[i], StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !map.TryAdd(args[i], args[i + 1]))
                throw new ArgumentException("Unknown, duplicate, or empty option " + args[i]);
        }
        if (map.Count != names.Length) throw new ArgumentException("All 13 options are required.");
        foreach (string name in new[] { "--base-workspace", "--base-index", "--csc-profile", "--manifest", "--output-workspace", "--output-index", "--output-witness" })
            if (!Path.IsPathFullyQualified(map[name])) throw new ArgumentException("Absolute path required for " + name);
        foreach (string name in new[] { "--base-index-sha256", "--base-closure-sha256", "--csc-profile-sha256", "--capture-root-sha256", "--capture-index-sha256", "--manifest-sha256" })
            RequireHash(map[name], name);
        return new(map["--base-workspace"], map["--base-index"], map["--base-index-sha256"], map["--base-closure-sha256"],
            map["--csc-profile"], map["--csc-profile-sha256"], map["--capture-root-sha256"], map["--capture-index-sha256"],
            map["--manifest"], map["--manifest-sha256"], map["--output-workspace"], map["--output-index"], map["--output-witness"]);
    }

    private static CscClosureProfileV1.Profile DeserializeProfile(byte[] bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        return JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(bytes) ??
            throw new InvalidDataException("Csc profile JSON is empty.");
    }

    private static BaseChunk[] ReadBaseChunks(byte[] indexBytes)
    {
        using JsonDocument doc = JsonDocument.Parse(indexBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement chunks = doc.RootElement.GetProperty("Chunks");
        if (chunks.ValueKind != JsonValueKind.Array || chunks.GetArrayLength() is < 1 or > BridgeSegmentIndexImporterV2.MaxChunks)
            throw new InvalidDataException("Base V2 chunk inventory is invalid.");
        List<BaseChunk> result = new List<BaseChunk>();
        foreach (JsonElement chunk in chunks.EnumerateArray())
        {
            string path = LogicalPath(chunk.GetProperty("Path").GetString() ?? string.Empty);
            string sha = chunk.GetProperty("Sha256").GetString() ?? string.Empty;
            long bytes = chunk.GetProperty("Bytes").GetInt64();
            RequireHash(sha, "base chunk");
            if (bytes is < 1 or > BridgeSegmentIndexImporterV2.MaxChunkBytes)
                throw new InvalidDataException("Base V2 chunk exceeds limit.");
            result.Add(new(path, sha, bytes));
        }
        return result.ToArray();
    }

    private static void CopyBaseWorkspace(string sourceRoot, string outputRoot,
        IReadOnlyList<BridgeCapturedInput> inputs, IReadOnlyList<BaseChunk> chunks)
    {
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (BridgeCapturedInput item in inputs)
        {
            string path = LogicalPath(item.RelativePath);
            if (!seen.Add(path)) throw new InvalidDataException("Duplicate V2 input path.");
            total = checked(total + item.Bytes);
            if (total > BridgeSegmentIndexImporterV2.MaxWorkspaceBytes) throw new InvalidDataException("V2 copy exceeds workspace budget.");
            CopyPinnedFile(Path.Combine(sourceRoot, Native(path)), outputRoot, path, item.Bytes, item.Sha256,
                BridgeSegmentIndexImporterV2.MaxWorkspaceBytes);
        }
        foreach (BaseChunk chunk in chunks)
        {
            if (!seen.Add(chunk.Path)) throw new InvalidDataException("V2 chunk aliases an input path.");
            total = checked(total + chunk.Bytes);
            if (total > BridgeSegmentIndexImporterV2.MaxWorkspaceBytes) throw new InvalidDataException("V2 copy exceeds workspace budget.");
            CopyPinnedFile(Path.Combine(sourceRoot, Native(chunk.Path)), outputRoot, chunk.Path, chunk.Bytes, chunk.Sha256,
                BridgeSegmentIndexIndexChunkLimit());
        }
    }

    private static long BridgeSegmentIndexIndexChunkLimit() => BridgeSegmentIndexImporterV2.MaxChunkBytes;

    private static string ChooseChunkPath(IReadOnlyList<BaseChunk> chunks, IReadOnlyList<OutputRow> outputs)
    {
        HashSet<string> occupied = chunks.Select(x => x.Path).Concat(outputs.Select(x => x.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (occupied.Contains(ChunkPath)) throw new InvalidDataException("V4 chunk path collides with an existing Core input/output.");
        return ChunkPath;
    }

    private static byte[] SerializeRows(IReadOnlyList<OutputRow> rows)
    {
        using MemoryStream stream = new MemoryStream();
        foreach (OutputRow row in rows)
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(row);
            stream.Write(bytes);
            stream.WriteByte((byte)'\n');
            if (stream.Length > 64 * 1024) throw new InvalidDataException("V4 output chunk exceeds 64 KiB.");
        }
        if (rows.Count < 3 || rows.Count > BridgeV4OutputManifestV1.MaxOutputCount)
            throw new InvalidDataException("V4 output row count is outside bounds.");
        return stream.ToArray();
    }

    private static void CopyPinnedFile(string sourcePath, string outputRoot, string logical,
        long expectedBytes, string expectedSha, long maxBytes)
    {
        RequireHash(expectedSha, "copy source");
        if (expectedBytes < 0 || expectedBytes > maxBytes)
            throw new InvalidDataException($"Pinned file length {expectedBytes} for '{logical}' exceeds copy bound {maxBytes}.");
        string source = ExistingFile(sourcePath);
        CheckNoReparse(source, requireLeaf: true);
        FileInfo before = new(source);
        if (before.Length != expectedBytes) throw new InvalidDataException("Pinned source length changed before copy.");
        string target = WorkspacePath(outputRoot, logical);
        CreateParents(outputRoot, Path.GetDirectoryName(target)!);
        using FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.SequentialScan);
        using FileStream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.SequentialScan);
        using IncrementalHash hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[BufferSize];
        long total = 0;
        while (true)
        {
            int read = input.Read(buffer, 0, buffer.Length);
            if (read == 0) break;
            total = checked(total + read);
            if (total > maxBytes) throw new InvalidDataException("Pinned file exceeded copy bound while streaming.");
            hasher.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
        }
        output.Flush(flushToDisk: true);
        FileInfo after = new(source);
        if (total != expectedBytes || !Convert.ToHexString(hasher.GetHashAndReset()).Equals(expectedSha, StringComparison.OrdinalIgnoreCase) ||
            after.Length != before.Length || after.LastWriteTimeUtc != before.LastWriteTimeUtc ||
            (after.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Source changed or differs from pinned bytes during copy: " + source);
    }

    private static void WriteWorkspaceFile(string root, string relative, byte[] bytes)
    {
        string path = WorkspacePath(root, relative);
        CreateParents(root, Path.GetDirectoryName(path)!);
        WriteNewFile(path, bytes);
    }

    private static void WriteNewFile(string path, byte[] bytes)
    {
        CheckNoReparse(path, requireLeaf: false);
        using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    private static byte[] ReadPinned(string path, int limit, string expectedSha, string label)
    {
        RequireHash(expectedSha, label);
        string file = ExistingFile(path);
        CheckNoReparse(file, requireLeaf: true);
        FileInfo info = new FileInfo(file);
        if (info.Length is < 1 || info.Length > limit) throw new InvalidDataException(label + " is empty or exceeds its limit.");
        byte[] bytes = File.ReadAllBytes(file);
        if (bytes.LongLength != info.Length || !Sha(bytes).Equals(expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(label + " changed or differs from its external pin.");
        return bytes;
    }

    private static string ExistingDirectory(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path)) throw new InvalidDataException("Base workspace is missing.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    private static string ExistingFile(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) throw new InvalidDataException("Expected absolute file is missing: " + path);
        return Path.GetFullPath(path);
    }
    private static string NewTempChild(string path, bool directory)
    {
        string full = Path.GetFullPath(path);
        string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        string? parent = Path.GetDirectoryName(full);
        if (parent is null || !PathEquals(Path.TrimEndingDirectorySeparator(parent), temp) ||
            PathEquals(full, temp) || File.Exists(full) || Directory.Exists(full))
            throw new InvalidDataException("Output must be a new direct child of TEMP.");
        CheckNoReparse(parent, requireLeaf: true);
        _ = directory;
        return full;
    }

    private static string WorkspacePath(string root, string relative)
    {
        string safe = LogicalPath(relative);
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string result = Path.GetFullPath(Path.Combine(fullRoot, Native(safe)));
        if (!Under(result, fullRoot)) throw new InvalidDataException("Relative workspace path escaped root.");
        return result;
    }
    private static void CreateParents(string root, string parent)
    {
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string fullParent = Path.GetFullPath(parent);
        if (!UnderOrEqual(fullParent, fullRoot)) throw new InvalidDataException("Output directory escaped workspace.");
        string relative = Path.GetRelativePath(fullRoot, fullParent);
        string current = fullRoot;
        if (relative != ".")
            foreach (string part in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                if (!Directory.Exists(current)) Directory.CreateDirectory(current);
                FileAttributes attributes = File.GetAttributes(current);
                if ((attributes & FileAttributes.ReparsePoint) != 0 || (attributes & FileAttributes.Directory) == 0)
                    throw new InvalidDataException("Linked or non-directory output ancestor is forbidden.");
            }
        CheckNoReparse(fullRoot, requireLeaf: true);
    }
    private static void CheckNoReparse(string path, bool requireLeaf)
    {
        string full = Path.GetFullPath(path);
        bool exists = File.Exists(full) || Directory.Exists(full);
        if (requireLeaf && !exists) throw new InvalidDataException("Expected path does not exist: " + full);
        if (exists && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Reparse points and symbolic links are forbidden: " + full);
        string? parent = exists && Directory.Exists(full) ? full : Path.GetDirectoryName(full);
        while (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
        {
            DirectoryInfo directory = new DirectoryInfo(parent);
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked path ancestor is forbidden: " + parent);
            string? next = directory.Parent?.FullName;
            if (next == parent) break;
            parent = next;
        }
    }
    private static string LogicalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 2048 || path.Contains('\\') || path.StartsWith('/') ||
            path.Contains(':') || path.Split('/').Any(x => x.Length == 0 || x is "." or ".."))
            throw new InvalidDataException("Unsafe/noncanonical relative path.");
        return path;
    }
    private static string Native(string path) => path.Replace('/', Path.DirectorySeparatorChar);
    private static bool Under(string path, string root) => !PathEquals(path, root) && UnderOrEqual(path, root);
    private static bool UnderOrEqual(string path, string root)
    {
        string p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string r = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return PathEquals(p, r) || p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
    private static bool PathEquals(string a, string b) => StringComparer.OrdinalIgnoreCase.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)));
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static void RequireHash(string hash, string name)
    {
        if (hash is not { Length: 64 } || hash.Any(c => !Uri.IsHexDigit(c))) throw new InvalidDataException("Invalid SHA-256: " + name);
    }
}
