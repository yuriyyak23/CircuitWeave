// CW-INT-03 external segmented index v2 *reader* proposal; does not modify the Bridge v1 writer.
using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Independent current closure digest MUST come from the caller, never from the index itself.
/// Chunk bytes contain canonical UTF-8 JSONL rows; full digest is SHA256 of their ordered concatenation.
/// </summary>
public sealed record BridgeV2IndexRequest(
    ReadOnlyMemory<byte> IndexBytes, string OwnedWorkspace,
    string ExpectedLiveClosureSha256, string ExpectedIndexSha256,
    string? ReportedGitHead = null);

public sealed record BridgeV2IndexResult(
    BridgeImportDiagnostic Diagnostic, string? ClosureSha256 = null,
    string? IndexSha256 = null, string? WorkspaceCaptureSha256 = null,
    string? ReportedGitHead = null,
    IReadOnlyList<BridgeCapturedInput>? Inputs = null,
    IReadOnlyList<BridgeRootSelection>? Roots = null)
{
    public BridgeImportState State => Diagnostic.State;
}

/// <summary>
/// Versioned source/reference transport, NOT a v1 SourceSnapshot, compiler admission, or proof.
/// At most 1 MiB index + 4 MiB one chunk is resident at once; actual files are SHA-streamed.
/// No path is inferred from the sidecar and the entire workspace is read-only.
/// </summary>
public static class BridgeSegmentIndexImporterV2
{
    public const string Schema = "circuitweave.bridge-source-closure-index/v2";
    public const int MaxIndexBytes = 1_048_576;
    public const int MaxChunkBytes = 4_194_304;
    public const int MaxChunks = 256;
    public const int MaxRows = 8192;
    public const long MaxWorkspaceBytes = 536_870_912;
    public const long MaxChunkManifestBytes = 67_108_864;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static BridgeV2IndexResult Import(
        BridgeV2IndexRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.IndexBytes.IsEmpty || request.IndexBytes.Length > MaxIndexBytes)
                Refuse("CWINT03_V2_INDEX_SIZE", "Empty or oversized v2 index.");
            if (!HashToken(request.ExpectedLiveClosureSha256))
                Refuse("CWINT03_V2_EXPECTED", "External expected live closure hash is required.");
            if (!HashToken(request.ExpectedIndexSha256))
                Refuse("CWINT03_V2_INDEX_PIN", "Independent full index SHA-256 pin is required.");
            // ClosureSha256 covers raw chunk bytes, NOT selected roots, chunk metadata or
            // policies. An independent pin of the entire canonical index binds those fields.
            string actualIndexSha = BridgeSidecarImporterV1.Sha(request.IndexBytes.Span);
            if (actualIndexSha != request.ExpectedIndexSha256)
                Refuse("CWINT03_V2_INDEX_SHA", "Actual index bytes differ from caller-owned index pin.");
            if (request.ReportedGitHead is not null &&
                (request.ReportedGitHead.Length != 40 ||
                 !request.ReportedGitHead.All(Uri.IsHexDigit)))
                Refuse("CWINT03_V2_GIT", "Untrusted Git HEAD label has invalid syntax.");
            using JsonDocument doc = JsonDocument.Parse(request.IndexBytes, new JsonDocumentOptions
            {
                MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false
            });
            JsonElement index = doc.RootElement;
            Shape(index, ["Schema", "Roots", "Chunks", "ClosureSha256"]);
            StringField(index, "Schema", Schema);
            Canonical(request.IndexBytes.Span, index);
            JsonElement rootArray = index.GetProperty("Roots");
            ArrayCount(rootArray, 1, 32);
            List<BridgeRootSelection> roots = new List<BridgeRootSelection>();
            HashSet<string> rootKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement r in rootArray.EnumerateArray())
            {
                Shape(r, ["TypeName", "MethodName", "MetadataToken", "TypeArguments", "MethodArguments"]);
                string type = Id(r, "TypeName");
                string method = Id(r, "MethodName");
                JsonElement tokenElement = r.GetProperty("MetadataToken");
                int? token = tokenElement.ValueKind == JsonValueKind.Null ? null : tokenElement.GetInt32();
                if (token is < 0) Refuse("CWINT03_V2_ROOT", "Invalid root token.");
                string[] typeArgs = Strings(r.GetProperty("TypeArguments"), 8);
                string[] methodArgs = Strings(r.GetProperty("MethodArguments"), 8);
                if (token is null && (typeArgs.Length != 0 || methodArgs.Length != 0))
                    Refuse("CWINT03_V2_ROOT", "Untokened generic root is ambiguous.");
                string rootIdentity = JsonSerializer.Serialize(new
                {
                    TypeName = type, MethodName = method, MetadataToken = token,
                    TypeArguments = typeArgs, MethodArguments = methodArgs
                });
                if (!rootKeys.Add(rootIdentity))
                    Refuse("CWINT03_V2_ROOT", "Duplicate exact root selector.");
                if (token is null && roots.Any(other =>
                    other.TypeName == type && other.MethodName == method))
                    Refuse("CWINT03_V2_ROOT", "Ambiguous root overload.");
                roots.Add(new(type, method, token,
                    Array.AsReadOnly(typeArgs), Array.AsReadOnly(methodArgs)));
            }
            foreach (BridgeRootSelection? r in roots.Where(r => r.MetadataToken is null))
                if (roots.Count(x => x.TypeName == r.TypeName && x.MethodName == r.MethodName) != 1)
                    Refuse("CWINT03_V2_ROOT", "Ambiguous root selector.");

            JsonElement chunks = index.GetProperty("Chunks");
            ArrayCount(chunks, 1, MaxChunks);
            // Reserve the ENTIRE ordered chunk namespace before any source row is
            // processed. Otherwise a row can alias a *later* chunk that has not yet
            // been encountered by the streaming loop.
            HashSet<string> allChunkPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? priorDeclaredChunk = null;
            foreach (JsonElement descriptor in chunks.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                Shape(descriptor, ["Path", "Sha256", "Bytes", "Rows"]);
                string name = BridgeSidecarImporterV1.SafeRelativePath(Id(descriptor, "Path"));
                if (!allChunkPaths.Add(name) ||
                    priorDeclaredChunk is not null &&
                    string.CompareOrdinal(priorDeclaredChunk, name) >= 0)
                    Refuse("CWINT03_V2_CHUNK_ORDER", "Chunk paths not strictly sorted or unique.");
                priorDeclaredChunk = name;
            }
            string expectedClosure = Hash(index, "ClosureSha256");
            if (expectedClosure != request.ExpectedLiveClosureSha256)
                Refuse("CWINT03_V2_STALE", "Current externally expected closure differs from index.");
            string root = OwnedFileReader.ValidateWorkspace(request.OwnedWorkspace);
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenChunks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<BridgeCapturedInput> captured = new List<BridgeCapturedInput>();
            string? priorChunk = null, priorRow = null;
            int rowCount = 0, sourceCount = 0;
            long budget = 0, chunkBudget = 0;
            using IncrementalHash closureHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (JsonElement chunk in chunks.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                Shape(chunk, ["Path", "Sha256", "Bytes", "Rows"]);
                string chunkPath = BridgeSidecarImporterV1.SafeRelativePath(Id(chunk, "Path"));
                if (!seenChunks.Add(chunkPath) ||
                    priorChunk is not null && string.CompareOrdinal(priorChunk, chunkPath) >= 0)
                    Refuse("CWINT03_V2_CHUNK_ORDER", "Chunk paths not strictly sorted or unique.");
                priorChunk = chunkPath;
                long length = chunk.GetProperty("Bytes").GetInt64();
                int rows = chunk.GetProperty("Rows").GetInt32();
                if (length is < 1 or > MaxChunkBytes || rows is < 1 or > MaxRows)
                    Refuse("CWINT03_V2_BUDGET", "Chunk size/row budget exceeded.");
                chunkBudget = checked(chunkBudget + length);
                if (chunkBudget > MaxChunkManifestBytes)
                    Refuse("CWINT03_V2_BUDGET", "Aggregate chunk byte budget exceeded.");
                string expectedHash = Hash(chunk, "Sha256");
                byte[] chunkBytes = ReadExactChunk(OwnedFileReader.Resolve(root, chunkPath), (int)length,
                    cancellationToken);
                if (BridgeSidecarImporterV1.Sha(chunkBytes) != expectedHash)
                    Refuse("CWINT03_V2_CHUNK_SHA", "Raw chunk bytes have incorrect SHA-256.");
                closureHasher.AppendData(chunkBytes);
                int pos = 0, seenRows = 0;
                while (pos < chunkBytes.Length)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int end = Array.IndexOf(chunkBytes, (byte)'\n', pos);
                    if (end < 0 || end == pos)
                        Refuse("CWINT03_V2_LINE", "Missing LF or empty JSONL record.");
                    ReadOnlyMemory<byte> line = chunkBytes.AsMemory(pos, end - pos);
                    using JsonDocument rowDoc = JsonDocument.Parse(line, new JsonDocumentOptions
                    {
                        MaxDepth = 8, AllowTrailingCommas = false,
                        CommentHandling = JsonCommentHandling.Disallow
                    });
                    JsonElement value = rowDoc.RootElement;
                    Shape(value, ["Path", "Role", "Sha256", "Bytes"]);
                    Canonical(line.Span, value);
                    string path = BridgeSidecarImporterV1.SafeRelativePath(Id(value, "Path"));
                    if (priorRow is not null && string.CompareOrdinal(priorRow, path) >= 0)
                        Refuse("CWINT03_V2_ROW_ORDER", "Full index path order is not canonical.");
                    if (!seenPaths.Add(path) || allChunkPaths.Contains(path))
                        Refuse("CWINT03_V2_COLLISION", "Source/reference path overlaps any chunk, including later chunks.");
                    priorRow = path;
                    string role = Id(value, "Role");
                    if (role is not ("source" or "generated-source" or "owned-body" or "metadata-only" or
                                    "unselected" or "compiler-pe" or "compiler-pdb"))
                        Refuse("CWINT03_V2_ROLE", "Unknown input role.");
                    long fileSize = value.GetProperty("Bytes").GetInt64();
                    bool sourceText = role is "source" or "generated-source";
                    long max = sourceText ? 2_097_152 : 33_554_432;
                    if (fileSize < (role == "source" ? 0 : 1) || fileSize > max)
                        Refuse("CWINT03_V2_BUDGET", "Individual source/image budget exceeded.");
                    budget = checked(budget + fileSize);
                    if (budget > MaxWorkspaceBytes)
                        Refuse("CWINT03_V2_BUDGET", "Aggregate indexed input exceeds 512 MiB.");
                    string hash = Hash(value, "Sha256");
                    OwnedFileReader.Verify(OwnedFileReader.Resolve(root, path), hash, fileSize,
                        cancellationToken, validateUtf8: sourceText);
                    captured.Add(new(path, role, hash, fileSize));
                    if (role == "source") sourceCount++;
                    rowCount++;
                    if (rowCount > MaxRows)
                        Refuse("CWINT03_V2_BUDGET", "More than 8192 source/reference rows.");
                    seenRows++;
                    pos = end + 1;
                }
                if (seenRows != rows)
                    Refuse("CWINT03_V2_ROW_COUNT", "Chunk row count mismatches index.");
            }
            if (sourceCount == 0)
                Refuse("CWINT03_V2_SOURCE", "No source-owned documents in closure.");
            string actualClosure = Convert.ToHexString(closureHasher.GetHashAndReset());
            if (actualClosure != expectedClosure)
                Refuse("CWINT03_V2_CLOSURE_SHA", "Ordered full closure digest differs.");
            // Double-read all physical inputs after the full ordered import. A file or
            // manifest chunk changed after its first successful read must not yield a
            // receipt. This detects drift, but is NOT an atomic filesystem snapshot:
            // CW-INT-04 must still freeze/recheck before trusting executable bodies.
            foreach (JsonElement descriptor in chunks.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string chunkPath = Id(descriptor, "Path");
                OwnedFileReader.Verify(
                    OwnedFileReader.Resolve(root, chunkPath),
                    Hash(descriptor, "Sha256"),
                    descriptor.GetProperty("Bytes").GetInt64(), cancellationToken);
            }
            foreach (BridgeCapturedInput input in captured)
            {
                cancellationToken.ThrowIfCancellationRequested();
                OwnedFileReader.Verify(
                    OwnedFileReader.Resolve(root, input.RelativePath),
                    input.Sha256, input.Bytes, cancellationToken,
                    validateUtf8: input.Role is "source" or "generated-source");
            }
            string receipt = BridgeSidecarImporterV1.Sha(Utf8.GetBytes(string.Join("\n",
                captured.Select(x => x.Role + "\t" + x.RelativePath + "\t" + x.Bytes +
                                     "\t" + x.Sha256)) + "\n"));
            return new(new(BridgeImportState.Candidate, "CWINT03_V2_UNQUALIFIED_CLOSURE",
                "Indexed current source bytes captured; no compiler/body semantics or binding qualified."),
                actualClosure, actualIndexSha, receipt, request.ReportedGitHead,
                captured.AsReadOnly(), roots.AsReadOnly());
        }
        catch (V2Refusal ex)
        {
            return new(new(BridgeImportState.Rejected, ex.Code, ex.Message));
        }
        catch (BridgeSidecarImporterV1.BridgeImportRefusal ex)
        {
            return new(new(ex.State, ex.Code, ex.Message));
        }
        catch (OperationCanceledException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_V2_CANCELLED", "Index import cancelled."));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException
            or FormatException or OverflowException or DecoderFallbackException or KeyNotFoundException)
        {
            return new(new(BridgeImportState.Rejected, "CWINT03_V2_MALFORMED",
                "Malformed or unsupported v2 contract: " + ex.Message));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_V2_IO",
                "Index/workspace bytes missing or unreadable: " + ex.Message));
        }
    }

    private static byte[] ReadExactChunk(string full, int bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using FileStream file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        if (file.Length != bytes)
            Refuse("CWINT03_V2_TRUNCATED", "Indexed chunk byte size mismatch.");
        byte[] data = new byte[bytes];
        int offset = 0;
        while (offset < data.Length)
        {
            token.ThrowIfCancellationRequested();
            int count = file.Read(data, offset, data.Length - offset);
            if (count == 0)
                Refuse("CWINT03_V2_TRUNCATED", "Indexed chunk ended early.");
            offset += count;
        }
        if (file.ReadByte() != -1)
            Refuse("CWINT03_V2_TRUNCATED", "Indexed chunk grew during read.");
        return data;
    }

    private static void Shape(JsonElement element, IReadOnlyList<string> fields)
    {
        if (element.ValueKind != JsonValueKind.Object) Refuse("CWINT03_V2_SCHEMA", "Expected object.");
        int n = 0;
        foreach (JsonProperty p in element.EnumerateObject())
            if (n >= fields.Count || p.Name != fields[n++])
                Refuse("CWINT03_V2_SCHEMA", "Unknown, reordered or duplicate property: " + p.Name);
        if (n != fields.Count) Refuse("CWINT03_V2_SCHEMA", "Missing required property.");
    }

    private static void Canonical(ReadOnlySpan<byte> raw, JsonElement element)
    {
        if (!raw.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(element)))
            Refuse("CWINT03_V2_CANONICAL", "JSON must be compact, writer-canonical UTF-8.");
    }

    private static void StringField(JsonElement obj, string field, string expected)
    {
        if (obj.GetProperty(field).GetString() != expected)
            Refuse("CWINT03_V2_SCHEMA", "Unsupported schema " + field);
    }

    private static string Id(JsonElement obj, string field)
    {
        string? s = obj.GetProperty(field).GetString();
        if (string.IsNullOrWhiteSpace(s) || s.Length > 512 || s.Any(char.IsControl))
            Refuse("CWINT03_V2_IDENTITY", "Invalid identity/path " + field);
        return s!;
    }

    private static string Hash(JsonElement obj, string field)
    {
        string? s = obj.GetProperty(field).GetString();
        if (!HashToken(s)) Refuse("CWINT03_V2_SHA", "Bad uppercase SHA-256 " + field);
        return s!;
    }

    private static bool HashToken(string? s) =>
        s is { Length: 64 } && s.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    private static void ArrayCount(JsonElement array, int min, int max)
    {
        if (array.ValueKind != JsonValueKind.Array ||
            array.GetArrayLength() < min || array.GetArrayLength() > max)
            Refuse("CWINT03_V2_BUDGET", "Array length outside supported bound.");
    }

    private static string[] Strings(JsonElement array, int max)
    {
        ArrayCount(array, 0, max);
        return array.EnumerateArray().Select(x =>
        {
            string? value = x.GetString();
            if (string.IsNullOrWhiteSpace(value) || value.Length > 256 ||
                value.Any(char.IsControl))
                Refuse("CWINT03_V2_ROOT", "Invalid exact generic argument.");
            return value!;
        }).ToArray();
    }

    private static void Refuse(string code, string message) => throw new V2Refusal(code, message);
    private sealed class V2Refusal(string code, string message) : Exception(message)
    {
        public string Code { get; } = code;
    }
}
