using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Core-owned, read-only software-facts import; not a binding lock or verification authority.</summary>
public sealed record BridgeImportReceipt(
    string Schema, string Status, string BridgeRevision, string ArtifactSha256,
    string SourceSnapshotDigest, string FactsStatus, string OracleStatus);

public sealed class BridgeImportRefusal(string code, string reason) : Exception(reason)
{
    public string Code { get; } = code;
}

/// <summary>
/// Ingests a caller-pinned existing Bridge sidecar/v1 through a Core-owned v1 descriptor.
/// The descriptor is NOT an attestation of Git HEAD, source documents, Csc closure or PE/PDB.
/// Caller supplies all three independent expected pins; digest validation proves only
/// self-consistency of bytes and software-fact shape.
/// </summary>
public static class BridgeSidecarImportV1
{
    public const string IndexSchema = "circuitweave.bridge-import/v1";
    public const string SidecarSchema = "hybridcpu.hardwarebridge.sidecar/v1";
    public const string SourceSchema = "hybridcpu.hardwarebridge.source-snapshot/v1";
    private const int MaxIndexBytes = 16 * 1024;
    private const int MaxSidecarBytes = 16 * 1024 * 1024;
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    public static BridgeImportReceipt Read(string indexPath, string expectedRevision,
        string expectedArtifactSha256, string expectedSnapshotDigest,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Revision(expectedRevision) || !Hash(expectedArtifactSha256) || !Hash(expectedSnapshotDigest))
            Refuse("CWINT0202", "Explicit revision, sidecar SHA-256 and snapshot digest pins are required.");
        string fullIndex = AbsoluteExistingFile(indexPath, MaxIndexBytes);
        using JsonDocument index = Parse(ReadBounded(fullIndex, MaxIndexBytes));
        JsonElement descriptor = index.RootElement;
        Exact(descriptor, "schema", "bridgeRevision", "artifact", "sourceSnapshotDigest");
        if (Text(descriptor, "schema") != IndexSchema)
            Refuse("CWINT0205", "Unknown Core import descriptor schema.");
        string revision = Text(descriptor, "bridgeRevision");
        if (!Revision(revision) || revision != expectedRevision)
            Refuse("CWINT0203", "Bridge revision differs from the caller-supplied pin.");
        if (Text(descriptor, "sourceSnapshotDigest") != expectedSnapshotDigest)
            Refuse("CWINT0203", "Source snapshot differs from the independent caller pin.");
        JsonElement artifact = Obj(descriptor, "artifact");
        Exact(artifact, "path", "sha256", "schema");
        if (Text(artifact, "schema") != SidecarSchema)
            Refuse("CWINT0205", "Unknown Bridge artifact schema.");
        if (Text(artifact, "sha256") != expectedArtifactSha256)
            Refuse("CWINT0203", "Sidecar descriptor hash differs from the caller pin.");
        string name = Text(artifact, "path");
        if (!SafeRelative(name))
            Refuse("CWINT0206", "Bridge artifact path must be a canonical non-traversing relative path.");
        string indexDir = Path.GetDirectoryName(fullIndex)!;
        string fullArtifact = Path.GetFullPath(Path.Combine(indexDir,
            name.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullArtifact.StartsWith(Path.TrimEndingDirectorySeparator(indexDir) +
            Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            Refuse("CWINT0206", "Bridge artifact escapes the import index directory.");
        fullArtifact = AbsoluteExistingFile(fullArtifact, MaxSidecarBytes);
        byte[] sidecarBytes = ReadBounded(fullArtifact, MaxSidecarBytes);
        string actualSha = Sha(sidecarBytes);
        if (actualSha != expectedArtifactSha256)
            Refuse("CWINT0204", "Actual imported bytes do not match the pinned SHA-256.");
        cancellationToken.ThrowIfCancellationRequested();

        using JsonDocument doc = Parse(sidecarBytes);
        JsonElement outer = doc.RootElement;
        Exact(outer, "Schema", "PayloadSha256", "Payload");
        if (Text(outer, "Schema") != SidecarSchema)
            Refuse("CWINT0205", "Unknown sidecar envelope schema.");
        JsonElement payload = Obj(outer, "Payload");
        Exact(payload, "Schema", "Source", "Facts", "GoldenOracle");
        if (Text(payload, "Schema") != SidecarSchema)
            Refuse("CWINT0205", "Unknown sidecar payload schema.");
        if (Text(outer, "PayloadSha256") != Sha(Encoding.UTF8.GetBytes(payload.GetRawText())))
            Refuse("CWINT0204", "Sidecar payload SHA-256 mismatch.");

        JsonElement source = Obj(payload, "Source");
        Exact(source, "Schema", "AssemblyName", "LanguageHostMode", "AdmissionPolicy",
            "CompilerVersion", "RoslynVersion", "Documents", "References", "Roots",
            "BodyReferenceIndices", "MetadataReferenceIndices", "SnapshotDigest");
        if (Text(source, "Schema") != SourceSchema)
            Refuse("CWINT0205", "Unknown source snapshot schema.");
        if (Text(source, "SnapshotDigest") != expectedSnapshotDigest)
            Refuse("CWINT0203", "Sidecar snapshot digest differs from the caller pin.");
        ValidateSource(source, expectedSnapshotDigest);

        string factsStatus = "Absent";
        JsonElement facts = payload.GetProperty("Facts");
        if (facts.ValueKind != JsonValueKind.Null)
        {
            Exact(facts, "Schema", "Status", "SnapshotDigest", "SourceInputDigest",
                "ArtifactSchema", "PeSha256", "PdbSha256", "GraphDigest",
                "GraphContractDigest", "ImportStatus", "RootIdentities", "Methods",
                "Edges", "SourceMaps", "Diagnostics");
            if (Text(facts, "Schema") != "hybridcpu.hardwarebridge.compiler-facts/v1" ||
                Text(facts, "SnapshotDigest") != expectedSnapshotDigest)
                Refuse("CWINT0205", "Unknown or stale compiler facts.");
            factsStatus = Text(facts, "Status");
            if (factsStatus is not ("Candidate" or "Rejected"))
                Refuse("CWINT0205", "Unsupported software-facts status.");
            foreach (string nameField in new[] { "RootIdentities", "Methods", "Edges", "SourceMaps", "Diagnostics" })
                _ = Array(facts, nameField, 20000);
            CheckFactRows(facts);
            if (factsStatus == "Candidate" &&
                (Text(facts, "ImportStatus") != "Success" ||
                 !Hash(Text(facts, "SourceInputDigest")) ||
                 !Hash(Text(facts, "PeSha256")) ||
                 !Hash(Text(facts, "PdbSha256")) ||
                 Array(facts, "Methods", 20000).GetArrayLength() == 0 ||
                 Array(facts, "RootIdentities", 20000).GetArrayLength() == 0))
                Refuse("CWINT0205", "Candidate compiler facts lack software closure identities.");
        }
        string oracleStatus = "Absent";
        JsonElement oracle = payload.GetProperty("GoldenOracle");
        if (oracle.ValueKind != JsonValueKind.Null)
        {
            Exact(oracle, "Schema", "AdapterId", "TrustedSourceLabel", "Status", "Cases");
            if (Text(oracle, "Schema") != "hybridcpu.hardwarebridge.golden-observation/v1" ||
                Text(oracle, "AdapterId") != "explicit-trusted-addword32/v1" ||
                string.IsNullOrWhiteSpace(Text(oracle, "TrustedSourceLabel")))
                Refuse("CWINT0205", "Unknown Golden observation schema or adapter.");
            oracleStatus = Text(oracle, "Status");
            if (oracleStatus is not ("Observed" or "Blocked"))
                Refuse("CWINT0205", "Golden observations cannot assert verification status.");
            JsonElement cases = Array(oracle, "Cases", 512);
            if (cases.GetArrayLength() == 0) Refuse("CWINT0205", "Golden observation cases missing.");
            foreach (JsonElement sample in cases.EnumerateArray())
            {
                Exact(sample, "A", "B", "Output", "Status", "Diagnostic");
                CheckWord(Obj(sample, "A"));
                CheckWord(Obj(sample, "B"));
                if (sample.GetProperty("Output").ValueKind != JsonValueKind.Null)
                    CheckWord(Obj(sample, "Output"));
                if (Text(sample, "Status") is not ("Observed" or "Blocked"))
                    Refuse("CWINT0205", "Unsupported observed case status.");
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(IndexSchema, "ImportedUnqualified", revision, actualSha,
            expectedSnapshotDigest, factsStatus, oracleStatus);
    }

    private static void ValidateSource(JsonElement s, string digest)
    {
        foreach (string field in new[] { "AssemblyName", "LanguageHostMode", "AdmissionPolicy",
            "CompilerVersion", "RoslynVersion" })
            if (string.IsNullOrWhiteSpace(Text(s, field)))
                Refuse("CWINT0205", "Incomplete source identity: " + field);
        JsonElement docs = Array(s, "Documents", 128);
        JsonElement refs = Array(s, "References", 128);
        JsonElement roots = Array(s, "Roots", 32);
        JsonElement body = Array(s, "BodyReferenceIndices", 128);
        JsonElement metadata = Array(s, "MetadataReferenceIndices", 128);
        if (docs.GetArrayLength() == 0 || roots.GetArrayLength() == 0)
            Refuse("CWINT0205", "Missing source documents or executable roots.");
        long total = 0;
        HashSet<string> paths = new HashSet<string>(Paths);
        foreach (JsonElement d in docs.EnumerateArray())
        {
            Exact(d, "VirtualPath", "Sha256", "Utf8Bytes");
            string name = Text(d, "VirtualPath");
            int size = Number(d, "Utf8Bytes");
            if (!SafeRelative(name) || !paths.Add(name) || !Hash(Text(d, "Sha256")) ||
                size is < 0 or > 1048576)
                Refuse("CWINT0205", "Unsafe or duplicate source document identity.");
            total += size;
        }
        HashSet<int> owned = Indices(body, refs.GetArrayLength());
        HashSet<int> meta = Indices(metadata, refs.GetArrayLength());
        if (owned.Overlaps(meta)) Refuse("CWINT0205", "Overlapping body/metadata references.");
        HashSet<string> imageHashes = new HashSet<string>(StringComparer.Ordinal);
        int i = 0;
        foreach (JsonElement r in refs.EnumerateArray())
        {
            Exact(r, "Index", "Sha256", "Bytes", "Role");
            int bytes = Number(r, "Bytes");
            if (Number(r, "Index") != i || !Hash(Text(r, "Sha256")) ||
                !imageHashes.Add(Text(r, "Sha256")) || bytes is < 1 or > 33554432 ||
                Text(r, "Role") != (owned.Contains(i) ? "owned-body" :
                    meta.Contains(i) ? "metadata-only" : "unselected"))
                Refuse("CWINT0205", "Invalid reference ordering, size or ownership role.");
            total += bytes;
            i++;
        }
        if (total > 67108864) Refuse("CWINT0205", "Aggregate source size budget exceeded.");
        HashSet<string> rootKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement r in roots.EnumerateArray())
        {
            Exact(r, "TypeName", "MethodName", "MetadataToken", "TypeArguments", "MethodArguments");
            if (!rootKeys.Add(r.GetRawText()) ||
                string.IsNullOrWhiteSpace(Text(r, "TypeName")) ||
                string.IsNullOrWhiteSpace(Text(r, "MethodName")) ||
                Array(r, "TypeArguments", 8).EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String) ||
                Array(r, "MethodArguments", 8).EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String))
                Refuse("CWINT0205", "Invalid root selector.");
        }
        byte[] preimage = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = Text(s, "Schema"), AssemblyName = Text(s, "AssemblyName"),
            LanguageHostMode = Text(s, "LanguageHostMode"),
            AdmissionPolicy = Text(s, "AdmissionPolicy"),
            CompilerVersion = Text(s, "CompilerVersion"),
            RoslynVersion = Text(s, "RoslynVersion"),
            Documents = docs, References = refs, Roots = roots,
            BodyReferenceIndices = body, MetadataReferenceIndices = metadata
        });
        if (Sha(preimage) != digest)
            Refuse("CWINT0204", "BridgeSourceSnapshotV1 self-digest is inconsistent.");
    }

    private static void CheckFactRows(JsonElement facts)
    {
        foreach (JsonElement x in Array(facts, "Methods", 20000).EnumerateArray())
            Exact(x, "StableIdentity", "AssemblyIdentity", "ModuleName", "DeclaringType",
                "MethodName", "CanonicalSignature", "MetadataToken", "IdentityDigest",
                "PeSha256", "ImportStatus", "DirectCallees");
        foreach (JsonElement x in Array(facts, "Edges", 20000).EnumerateArray())
            Exact(x, "StableId", "Caller", "Callee", "IlOffset", "MetadataToken");
        foreach (JsonElement x in Array(facts, "SourceMaps", 20000).EnumerateArray())
            Exact(x, "MethodIdentity", "PeSha256", "PdbSha256", "MethodToken",
                "IlOffset", "IrIndex", "Document", "Checksum", "Line", "Column");
        foreach (JsonElement x in Array(facts, "Diagnostics", 20000).EnumerateArray())
            Exact(x, "Layer", "Code", "Severity", "Message", "Source", "Start", "Length");
    }

    private static void CheckWord(JsonElement word)
    {
        Exact(word, "Width", "Signed", "Bits");
        int width = Number(word, "Width");
        if (width is not (8 or 16 or 32 or 64) ||
            word.GetProperty("Signed").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            word.GetProperty("Bits").ValueKind != JsonValueKind.Number ||
            !word.GetProperty("Bits").TryGetUInt64(out ulong bits) ||
            width != 64 && bits >> width != 0)
            Refuse("CWINT0205", "Noncanonical observed scalar word.");
    }

    private static HashSet<int> Indices(JsonElement items, int count)
    {
        HashSet<int> result = new HashSet<int>();
        foreach (JsonElement x in items.EnumerateArray())
            if (x.ValueKind != JsonValueKind.Number ||
                !x.TryGetInt32(out int i) || i < 0 || i >= count || !result.Add(i))
                Refuse("CWINT0205", "Invalid or duplicate reference index.");
        return result;
    }

    private static JsonDocument Parse(byte[] data)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(data,
                new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow });
            CheckDuplicateProperties(doc.RootElement);
            return JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (JsonException ex)
        {
            throw new BridgeImportRefusal("CWINT0205", "Malformed/duplicate JSON: " + ex.Message);
        }
    }

    private static void CheckDuplicateProperties(JsonElement item)
    {
        if (item.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty p in item.EnumerateObject())
                if (!fields.Add(p.Name)) Refuse("CWINT0205", "Duplicate JSON property: " + p.Name);
                else CheckDuplicateProperties(p.Value);
        }
        else if (item.ValueKind == JsonValueKind.Array)
            foreach (JsonElement x in item.EnumerateArray()) CheckDuplicateProperties(x);
    }

    private static void Exact(JsonElement item, params string[] names)
    {
        if (item.ValueKind != JsonValueKind.Object ||
            item.EnumerateObject().Count() != names.Length ||
            names.Any(n => !item.TryGetProperty(n, out _)) ||
            item.EnumerateObject().Any(p => !names.Contains(p.Name, StringComparer.Ordinal)))
            Refuse("CWINT0205", "Unknown, missing or extra schema fields.");
    }

    private static JsonElement Obj(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out JsonElement x) || x.ValueKind != JsonValueKind.Object)
            Refuse("CWINT0205", "Missing required object: " + name);
        return x;
    }

    private static JsonElement Array(JsonElement item, string name, int max)
    {
        if (!item.TryGetProperty(name, out JsonElement x) || x.ValueKind != JsonValueKind.Array ||
            x.GetArrayLength() > max)
            Refuse("CWINT0205", "Missing or oversized array: " + name);
        return x;
    }

    private static string Text(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out JsonElement x) || x.ValueKind != JsonValueKind.String)
            Refuse("CWINT0205", "Missing string field: " + name);
        return x.GetString()!;
    }
    private static int Number(JsonElement item, string name)
    {
        int value = 0;
        if (!item.TryGetProperty(name, out JsonElement x) ||
            x.ValueKind != JsonValueKind.Number || !x.TryGetInt32(out value))
            Refuse("CWINT0205", "Missing integer field: " + name);
        return value;
    }
    private static bool Revision(string? s) => s is { Length: 40 } &&
        s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Hash(string? s) => s is { Length: 64 } &&
        s.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    private static bool SafeRelative(string? path) =>
        !string.IsNullOrEmpty(path) && path.Length <= 512 &&
        !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') &&
        !path.Any(char.IsControl) &&
        path.Split('/').All(x => x.Length > 0 && x is not ("." or "..") &&
            !x.StartsWith(' ') && !x.EndsWith(' '));

    private static string AbsoluteExistingFile(string path, int max)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            Refuse("CWINT0206", "Import requires explicit absolute paths.");
        string full = Path.GetFullPath(path);
        if (!File.Exists(full)) Refuse("CWINT0201", "MissingBridge: required input file absent.");
        for (DirectoryInfo? p = new DirectoryInfo(Path.GetDirectoryName(full)!);
            p is not null; p = p.Parent)
            if (p.Exists && (p.Attributes & FileAttributes.ReparsePoint) != 0)
                Refuse("CWINT0206", "Symlinked import directory or ancestor unsupported.");
        FileInfo info = new FileInfo(full);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            Refuse("CWINT0206", "Symlinked import file unsupported.");
        if (info.Length is < 1 || info.Length > max)
            Refuse("CWINT0205", "Missing or oversized import file.");
        return full;
    }

    private static byte[] ReadBounded(string path, int max)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > max)
            Refuse("CWINT0205", "Import file exceeds byte limit.");
        using MemoryStream copy = new MemoryStream();
        stream.CopyTo(copy);
        if (copy.Length > max) Refuse("CWINT0205", "Import grew beyond byte limit.");
        return copy.ToArray();
    }

    private static void Refuse(string code, string reason) =>
        throw new BridgeImportRefusal(code, reason);
}

/// <summary>CLI diagnostic command. No output files, native tools or Golden execution.</summary>
internal static class BridgeSidecarImportCli
{
    public static int Run(string[] args)
    {
        try
        {
            if (args.Length != 10)
                throw new BridgeImportRefusal("CWINT0202", "Required: bridge inspect --index --expected-revision --expected-sha256 --expected-snapshot.");
            Dictionary<string, string> options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--index" or "--expected-revision" or "--expected-sha256" or "--expected-snapshot") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new BridgeImportRefusal("CWINT0202", "Unknown or duplicated bridge inspect option.");
            if (options.Count != 4)
                throw new BridgeImportRefusal("CWINT0202", "Missing bridge inspect option.");
            BridgeImportReceipt receipt = BridgeSidecarImportV1.Read(
                options["--index"], options["--expected-revision"],
                options["--expected-sha256"], options["--expected-snapshot"]);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                receipt.Schema, receipt.Status, receipt.BridgeRevision,
                receipt.ArtifactSha256, receipt.SourceSnapshotDigest,
                receipt.FactsStatus, receipt.OracleStatus,
                independentRtlAcceptance = "NotRun", targetObservation = "NotRun",
                physicalSignoff = "NotRun"
            }));
            return 0;
        }
        catch (BridgeImportRefusal ex)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = BridgeSidecarImportV1.IndexSchema, status = "Blocked",
                diagnostic = new { code = ex.Code, message = ex.Message },
                independentRtlAcceptance = "NotRun", physicalSignoff = "NotRun"
            }));
            return ex.Code == "CWINT0201" ? 3 : 2;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = BridgeSidecarImportV1.IndexSchema, status = "Blocked",
                diagnostic = new { code = "CWINT0206", message = ex.Message },
                independentRtlAcceptance = "NotRun", physicalSignoff = "NotRun"
            }));
            return 2;
        }
    }
}
