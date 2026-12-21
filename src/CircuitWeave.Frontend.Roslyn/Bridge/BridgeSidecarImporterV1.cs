// CW-INT-03: read-only, fail-closed consumer of unqualified HardwareBridge v1 facts.
// This parser never uses HardwareBridge assemblies, Roslyn compilation, or an evidence gate.
using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

public enum BridgeImportState { Candidate, Rejected, Blocked }

public sealed record BridgeImportDiagnostic(BridgeImportState State, string Code, string Message);
public sealed record BridgeCapturedInput(string RelativePath, string Role, string Sha256, long Bytes);
public sealed record BridgeRootSelection(
    string TypeName, string MethodName, int? MetadataToken,
    IReadOnlyList<string> TypeArguments, IReadOnlyList<string> MethodArguments);

/// <summary>
/// Source bytes were independently read, but neither methods nor hardware bindings are admitted.
/// All digest properties represent different identity domains and must never be interchanged.
/// </summary>
public sealed record BridgeImportedClosure(
    string BridgeSnapshotDigest, string? CompanionSourceInputDigest,
    string? CompilerPeSha256, string? CompilerPdbSha256,
    string? ReportedGitHead, string CapturedWorkspaceSha256,
    IReadOnlyList<BridgeCapturedInput> Inputs, IReadOnlyList<BridgeRootSelection> Roots);

public sealed record BridgeImportResult(
    BridgeImportDiagnostic Diagnostic, BridgeImportedClosure? Closure = null)
{
    public BridgeImportState State => Diagnostic.State;
}

/// <summary>
/// Caller supplies an independently owned workspace (not the sidecar's directory), current expected
/// Bridge SnapshotDigest, and ordered reference image paths. PE/PDB paths are separately bound.
/// A trusted caller must provide its own source/binding qualification before using this with
/// IHardwareFrontend; the sidecar contains NO hardware intent or source authority.
/// </summary>
public sealed record BridgeV1ImportRequest(
    ReadOnlyMemory<byte> SidecarBytes,
    string OwnedWorkspace,
    string ExpectedLiveSnapshotDigest,
    IReadOnlyList<string> ReferenceImagePaths,
    string? CompilerPePath = null,
    string? CompilerPdbPath = null,
    string? ReportedGitHead = null);

public static class BridgeSidecarImporterV1
{
    public const string Schema = "hybridcpu.hardwarebridge.sidecar/v1";
    public const int MaxSidecarBytes = 16 * 1024 * 1024;
    private const string SnapshotSchema = "hybridcpu.hardwarebridge.source-snapshot/v1";
    private const string FactsSchema = "hybridcpu.hardwarebridge.compiler-facts/v1";
    private const string OracleSchema = "hybridcpu.hardwarebridge.golden-observation/v1";
    private const long MaxAggregateInputBytes = 67_108_864;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly string[] EnvelopeKeys = ["Schema", "PayloadSha256", "Payload"];
    private static readonly string[] PayloadKeys = ["Schema", "Source", "Facts", "GoldenOracle"];
    private static readonly string[] SourceKeys = [
        "Schema", "AssemblyName", "LanguageHostMode", "AdmissionPolicy", "CompilerVersion",
        "RoslynVersion", "Documents", "References", "Roots", "BodyReferenceIndices",
        "MetadataReferenceIndices", "SnapshotDigest"];
    private static readonly string[] FactKeys = [
        "Schema", "Status", "SnapshotDigest", "SourceInputDigest", "ArtifactSchema",
        "PeSha256", "PdbSha256", "GraphDigest", "GraphContractDigest", "ImportStatus",
        "RootIdentities", "Methods", "Edges", "SourceMaps", "Diagnostics"];
    private static readonly string[] MethodKeys = [
        "StableIdentity", "AssemblyIdentity", "ModuleName", "DeclaringType", "MethodName",
        "CanonicalSignature", "MetadataToken", "IdentityDigest", "PeSha256",
        "ImportStatus", "DirectCallees"];
    private static readonly string[] EdgeKeys = [
        "StableId", "Caller", "Callee", "IlOffset", "MetadataToken"];
    private static readonly string[] MapKeys = [
        "MethodIdentity", "PeSha256", "PdbSha256", "MethodToken", "IlOffset",
        "IrIndex", "Document", "Checksum", "Line", "Column"];
    private static readonly string[] DiagnosticKeys = [
        "Layer", "Code", "Severity", "Message", "Source", "Start", "Length"];
    private static readonly string[] OracleKeys = [
        "Schema", "AdapterId", "TrustedSourceLabel", "Status", "Cases"];
    private static readonly string[] CaseKeys = [
        "A", "B", "Output", "Status", "Diagnostic"];

    public static BridgeImportResult Import(
        BridgeV1ImportRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.SidecarBytes.IsEmpty || request.SidecarBytes.Length > MaxSidecarBytes)
                Reject("CWINT03_SIZE", "Sidecar must contain 1..16 MiB of bytes.");
            if (!HashToken(request.ExpectedLiveSnapshotDigest))
                Reject("CWINT03_EXPECTED", "Independent current SnapshotDigest is required.");
            if (request.ReferenceImagePaths is null)
                Block("CWINT03_REFERENCES", "Ordered workspace reference paths were not supplied.");
            if (!string.IsNullOrEmpty(request.ReportedGitHead) &&
                (request.ReportedGitHead.Length != 40 ||
                 !request.ReportedGitHead.All(Uri.IsHexDigit)))
                Reject("CWINT03_GIT", "Reported Git HEAD has invalid syntax.");

            using JsonDocument doc = JsonDocument.Parse(request.SidecarBytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32
            });
            JsonElement envelope = doc.RootElement;
            Shape(envelope, EnvelopeKeys);
            // The v1 writer emits compact System.Text.Json bytes. Do not accept a different
            // representation, including changed property order, insignificant spaces or duplicate keys.
            if (!request.SidecarBytes.Span.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(envelope)))
                Reject("CWINT03_CANONICAL", "Envelope is not writer-canonical JSON.");
            RequireString(envelope, "Schema", Schema);
            string payloadHash = RequiredHash(envelope, "PayloadSha256");
            JsonElement payload = envelope.GetProperty("Payload");
            Shape(payload, PayloadKeys);
            if (Sha(Utf8.GetBytes(payload.GetRawText())) != payloadHash)
                Reject("CWINT03_PAYLOAD_SHA", "Canonical raw payload SHA-256 mismatch.");
            RequireString(payload, "Schema", Schema);
            JsonElement source = payload.GetProperty("Source");
            Shape(source, SourceKeys);
            RequireString(source, "Schema", SnapshotSchema);
            foreach (string field in new[] {
                "AssemblyName", "LanguageHostMode", "AdmissionPolicy",
                "CompilerVersion", "RoslynVersion" })
                NonEmpty(source, field, 256);
            string snapshot = RequiredHash(source, "SnapshotDigest");
            if (snapshot != request.ExpectedLiveSnapshotDigest)
                Reject("CWINT03_STALE", "Bridge snapshot differs from independently expected live digest.");

            // Re-derive the writer's preimage in its precise field order (excluding SnapshotDigest).
            ArrayBufferWriter<byte> buffer = new ArrayBufferWriter<byte>();
            using (Utf8JsonWriter writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                foreach (string field in SourceKeys[..^1])
                {
                    writer.WritePropertyName(field);
                    source.GetProperty(field).WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            if (Sha(buffer.WrittenSpan) != snapshot)
                Reject("CWINT03_SNAPSHOT_SHA", "Bridge source snapshot self-digest mismatch.");

            JsonElement documents = source.GetProperty("Documents");
            JsonElement references = source.GetProperty("References");
            JsonElement selectors = source.GetProperty("Roots");
            Count(documents, 1, 128, "documents");
            Count(references, 0, 128, "references");
            Count(selectors, 1, 32, "roots");
            int[] body = Indices(source.GetProperty("BodyReferenceIndices"), references.GetArrayLength());
            int[] metadata = Indices(source.GetProperty("MetadataReferenceIndices"), references.GetArrayLength());
            if (body.Intersect(metadata).Any())
                Reject("CWINT03_ROLES", "Reference body and metadata-only roles overlap.");
            if (request.ReferenceImagePaths.Count != references.GetArrayLength())
                Block("CWINT03_REFERENCES", "Ordered reference file paths do not match source inventory.");

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<(string Path, string Role, string Hash, long Bytes)> sourceInputs = new List<(string Path, string Role, string Hash, long Bytes)>();
            long aggregate = 0;
            foreach (JsonElement item in documents.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                Shape(item, ["VirtualPath", "Sha256", "Utf8Bytes"]);
                string path = SafeRelativePath(NonEmpty(item, "VirtualPath", 512));
                if (!seen.Add(path))
                    Reject("CWINT03_PATH_COLLISION", "Duplicate or case-colliding source path.");
                long length = RequiredInt(item, "Utf8Bytes");
                if (length < 0 || length > 1_048_576)
                    Reject("CWINT03_BUDGET", "Source text byte budget exceeded.");
                aggregate = checked(aggregate + length);
                sourceInputs.Add((path, "source", RequiredHash(item, "Sha256"), length));
            }
            HashSet<string> referenceHashes = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> metadataHashes = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> ownedBodyHashes = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < references.GetArrayLength(); i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                JsonElement item = references[i];
                Shape(item, ["Index", "Sha256", "Bytes", "Role"]);
                if (RequiredInt(item, "Index") != i)
                    Reject("CWINT03_REFERENCE_ORDER", "Reference index is noncanonical.");
                long length = RequiredInt(item, "Bytes");
                if (length < 1 || length > 33_554_432)
                    Reject("CWINT03_BUDGET", "Reference byte budget exceeded.");
                string hash = RequiredHash(item, "Sha256");
                if (!referenceHashes.Add(hash))
                    Reject("CWINT03_REFERENCES", "Duplicate reference image digest.");
                aggregate = checked(aggregate + length);
                string role = body.Contains(i) ? "owned-body" :
                    metadata.Contains(i) ? "metadata-only" : "unselected";
                RequireString(item, "Role", role);
                if (role == "metadata-only") metadataHashes.Add(hash);
                if (role == "owned-body") ownedBodyHashes.Add(hash);
                string path = SafeRelativePath(request.ReferenceImagePaths[i]);
                if (!seen.Add(path))
                    Reject("CWINT03_PATH_COLLISION", "Source/reference path alias or case collision.");
                sourceInputs.Add((path, role, hash, length));
            }
            if (aggregate > MaxAggregateInputBytes)
                Reject("CWINT03_BUDGET", "Aggregate v1 source/reference budget exceeded.");

            List<BridgeRootSelection> roots = new List<BridgeRootSelection>();
            HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> selectorsWithoutToken = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement root in selectors.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                Shape(root, ["TypeName", "MethodName", "MetadataToken", "TypeArguments", "MethodArguments"]);
                string type = NonEmpty(root, "TypeName", 256);
                string method = NonEmpty(root, "MethodName", 256);
                int? token = root.GetProperty("MetadataToken").ValueKind == JsonValueKind.Null
                    ? null : checked((int)RequiredInt(root, "MetadataToken"));
                if (token is < 0) Reject("CWINT03_ROOT", "Invalid metadata token.");
                string[] typeArgs = Arguments(root.GetProperty("TypeArguments"));
                string[] methodArgs = Arguments(root.GetProperty("MethodArguments"));
                if (token is null && (typeArgs.Length > 0 || methodArgs.Length > 0))
                    Reject("CWINT03_AMBIGUOUS_ROOT", "Generic root requires exact metadata token.");
                string identity = JsonSerializer.Serialize(new
                {
                    TypeName = type, MethodName = method, MetadataToken = token,
                    TypeArguments = typeArgs, MethodArguments = methodArgs
                });
                if (!keys.Add(identity))
                    Reject("CWINT03_DUPLICATE_ROOT", "Duplicate exact root selector.");
                if (token is null && !selectorsWithoutToken.Add(type + "\n" + method))
                    Reject("CWINT03_AMBIGUOUS_ROOT", "Unbound overloads share root type and method.");
                roots.Add(new(type, method, token, typeArgs, methodArgs));
            }
            foreach (BridgeRootSelection root in roots.Where(r => r.MetadataToken is null))
                if (roots.Count(r => r.TypeName == root.TypeName && r.MethodName == root.MethodName) != 1)
                    Reject("CWINT03_AMBIGUOUS_ROOT", "Untokened selector overlaps another root.");

            JsonElement facts = payload.GetProperty("Facts");
            string? companionDigest = null, peHash = null, pdbHash = null;
            bool candidate = false, rejectedFacts = false;
            if (facts.ValueKind != JsonValueKind.Null)
            {
                Shape(facts, FactKeys);
                RequireString(facts, "Schema", FactsSchema);
                RequireString(facts, "SnapshotDigest", snapshot);
                string status = NonEmpty(facts, "Status", 32);
                if (status is not ("Candidate" or "Rejected"))
                    Reject("CWINT03_FACT_STATUS", "Unknown compiler facts status.");
                rejectedFacts = status == "Rejected";
                companionDigest = OptionalHash(facts, "SourceInputDigest");
                peHash = OptionalHash(facts, "PeSha256");
                pdbHash = OptionalHash(facts, "PdbSha256");
                JsonElement rootIdentities = facts.GetProperty("RootIdentities");
                JsonElement methods = facts.GetProperty("Methods");
                JsonElement edges = facts.GetProperty("Edges");
                JsonElement maps = facts.GetProperty("SourceMaps");
                JsonElement diagnostics = facts.GetProperty("Diagnostics");
                Count(rootIdentities, 0, 32, "compiler roots");
                Count(methods, 0, 8192, "methods");
                Count(edges, 0, 65536, "edges");
                Count(maps, 0, 65536, "source maps");
                Count(diagnostics, 0, 8192, "diagnostics");
                foreach (JsonElement value in rootIdentities.EnumerateArray())
                    if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                        Reject("CWINT03_FACTS", "Invalid root identity.");
                HashSet<string> methodKeys = new HashSet<string>(StringComparer.Ordinal);
                Dictionary<string, JsonElement> methodRows = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                foreach (JsonElement m in methods.EnumerateArray())
                {
                    Shape(m, MethodKeys);
                    string identity = NonEmpty(m, "StableIdentity", 2048);
                    if (!methodKeys.Add(identity)) Reject("CWINT03_FACTS", "Duplicate method identity.");
                    methodRows.Add(identity, m);
                    string methodPe = RequiredHash(m, "PeSha256");
                    if (metadataHashes.Contains(methodPe))
                        Reject("CWINT03_UNOWNED_BODY", "Compiler method claims metadata-only image as executable body.");
                    if (methodPe != peHash && !ownedBodyHashes.Contains(methodPe))
                        Reject("CWINT03_UNBOUND_METHOD_PE", "Executable method PE is neither primary nor owned-body.");
                    if (NonEmpty(m, "ImportStatus", 32) != "Success")
                        Reject("CWINT03_FACTS", "Imported method is not a successful software candidate.");
                    Count(m.GetProperty("DirectCallees"), 0, 8192, "direct callees");
                }
                if (candidate || status == "Candidate")
                {
                    string[] rootIds = rootIdentities.EnumerateArray()
                        .Select(x => x.GetString()!).ToArray();
                    if (rootIds.Distinct(StringComparer.Ordinal).Count() != rootIds.Length ||
                        rootIds.Any(id => !methodRows.ContainsKey(id)))
                        Reject("CWINT03_ROOT_FACTS", "Compiler roots are not in its imported method inventory.");
                    foreach (BridgeRootSelection selection in roots)
                    {
                        int matches = rootIds.Count(id =>
                        {
                            JsonElement row = methodRows[id];
                            return row.GetProperty("DeclaringType").GetString() == selection.TypeName &&
                                row.GetProperty("MethodName").GetString() == selection.MethodName &&
                                (selection.MetadataToken is null ||
                                 row.GetProperty("MetadataToken").GetInt32() == selection.MetadataToken);
                        });
                        if (matches != 1)
                            Reject("CWINT03_ROOT_FACTS", "Selected source root does not uniquely match imported compiler method.");
                    }
                    if (methodRows.Values.Any(row => row.GetProperty("DirectCallees")
                        .EnumerateArray().Any(x => !methodRows.ContainsKey(x.GetString() ?? ""))))
                        Reject("CWINT03_UNOWNED_BODY", "Imported method claims callee without owned executable body.");
                }
                foreach (JsonElement edge in edges.EnumerateArray())
                {
                    Shape(edge, EdgeKeys);
                    if (status == "Candidate" &&
                        (!methodRows.ContainsKey(NonEmpty(edge, "Caller", 2048)) ||
                         !methodRows.ContainsKey(NonEmpty(edge, "Callee", 2048))))
                        Reject("CWINT03_UNOWNED_BODY", "Unclosed compiler call edge.");
                }
                foreach (JsonElement map in maps.EnumerateArray())
                {
                    Shape(map, MapKeys);
                    string mapPe = RequiredHash(map, "PeSha256");
                    if (metadataHashes.Contains(mapPe))
                        Reject("CWINT03_UNOWNED_BODY", "Source map claims a metadata-only assembly.");
                    if (status == "Candidate" &&
                        (mapPe != peHash || RequiredHash(map, "PdbSha256") != pdbHash ||
                         !methodRows.ContainsKey(NonEmpty(map, "MethodIdentity", 2048))))
                        Reject("CWINT03_MAP", "Primary PDB source map is bound to the wrong PE/PDB/method.");
                    // PDB source checksum algorithm/length is not fixed by the sidecar contract.
                    JsonElement checksum = map.GetProperty("Checksum");
                    if (checksum.ValueKind is not (JsonValueKind.Null or JsonValueKind.String) ||
                        checksum.ValueKind == JsonValueKind.String &&
                        (checksum.GetString()?.Length ?? 0) > 256)
                        Reject("CWINT03_MAP", "Invalid primary PDB map checksum.");
                }
                foreach (JsonElement diagnostic in diagnostics.EnumerateArray())
                    Shape(diagnostic, DiagnosticKeys);
                if (status == "Candidate")
                {
                    if (companionDigest is null || peHash is null || pdbHash is null ||
                        facts.GetProperty("ImportStatus").GetString() != "Success" ||
                        methods.GetArrayLength() == 0 || rootIdentities.GetArrayLength() != roots.Count ||
                        string.IsNullOrWhiteSpace(facts.GetProperty("GraphDigest").GetString()) ||
                        string.IsNullOrWhiteSpace(facts.GetProperty("GraphContractDigest").GetString()))
                        Reject("CWINT03_FACTS", "Candidate facts are incomplete or do not cover selected roots.");
                    candidate = true;
                }
                else if (peHash is not null || pdbHash is not null || companionDigest is not null)
                    Reject("CWINT03_REJECTED_HASH", "Rejected compiler facts must not claim compiler artifacts.");
            }

            JsonElement oracle = payload.GetProperty("GoldenOracle");
            if (oracle.ValueKind != JsonValueKind.Null) ValidateUntrustedOracle(oracle);

            string rootPath = OwnedFileReader.ValidateWorkspace(request.OwnedWorkspace);
            List<BridgeCapturedInput> captured = new List<BridgeCapturedInput>(sourceInputs.Count + 2);
            foreach ((string Path, string Role, string Hash, long Bytes) item in sourceInputs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = OwnedFileReader.Resolve(rootPath, item.Path);
                OwnedFileReader.Verify(path, item.Hash, item.Bytes, cancellationToken,
                    validateUtf8: item.Role == "source");
                captured.Add(new(item.Path, item.Role, item.Hash, item.Bytes));
            }
            if (candidate)
            {
                if (request.CompilerPePath is null || request.CompilerPdbPath is null)
                    Block("CWINT03_PE_PDB", "Candidate PE and PDB paths must be supplied independently.");
                foreach ((string, string, string) entry in new[] { (request.CompilerPePath!, "compiler-pe", peHash!),
                                             (request.CompilerPdbPath!, "compiler-pdb", pdbHash!) })
                {
                    string relative = SafeRelativePath(entry.Item1);
                    if (!seen.Add(relative))
                        Reject("CWINT03_PATH_COLLISION", "Compiler binary path overlaps another input.");
                    string full = OwnedFileReader.Resolve(rootPath, relative);
                    long measured = OwnedFileReader.Verify(full, entry.Item3, 33_554_432,
                        cancellationToken, isMax: true);
                    captured.Add(new(relative, entry.Item2, entry.Item3, measured));
                }
            }
            // CapturedWorkspaceSha256 is a deterministic receipt of re-read inputs, NOT Git HEAD,
            // not Bridge SnapshotDigest, and not Companion SourceInputDigest.
            byte[] captureBytes = Utf8.GetBytes(string.Join("\n",
                captured.Select(x => x.Role + "\t" + x.RelativePath + "\t" + x.Bytes +
                                     "\t" + x.Sha256)) + "\n");
            BridgeImportedClosure closure = new BridgeImportedClosure(snapshot, companionDigest, peHash, pdbHash,
                request.ReportedGitHead, Sha(captureBytes), captured.AsReadOnly(), roots.AsReadOnly());
            if (rejectedFacts)
                return new(new(BridgeImportState.Rejected, "CWINT03_COMPILER_REJECTED",
                    "Bridge compiler reported Rejected; captured source is not a hardware admission."), closure);
            if (!candidate)
                return new(new(BridgeImportState.Blocked, "CWINT03_NO_COMPILER_FACTS",
                    "No independently qualified compiler candidate is present."), closure);
            return new(new(BridgeImportState.Candidate, "CWINT03_UNQUALIFIED_CANDIDATE",
                "Live input bytes match declared software facts; independent binding and RTL gates remain blocked."), closure);
        }
        catch (BridgeImportRefusal ex)
        {
            return new(new(ex.State, ex.Code, ex.Message));
        }
        catch (OperationCanceledException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_CANCELLED", "Import was cancelled."));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or OverflowException or
            InvalidOperationException or KeyNotFoundException or DecoderFallbackException or
            ArgumentException)
        {
            return new(new(BridgeImportState.Rejected, "CWINT03_MALFORMED",
                "Malformed or unsupported strict bridge contract: " + ex.Message));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(new(BridgeImportState.Blocked, "CWINT03_IO",
                "Owned workspace input is not readable: " + ex.Message));
        }
    }

    private static void ValidateUntrustedOracle(JsonElement oracle)
    {
        Shape(oracle, OracleKeys);
        RequireString(oracle, "Schema", OracleSchema);
        RequireString(oracle, "AdapterId", "explicit-trusted-addword32/v1");
        NonEmpty(oracle, "TrustedSourceLabel", 256);
        string status = NonEmpty(oracle, "Status", 32);
        if (status is not ("Observed" or "Blocked"))
            Reject("CWINT03_ORACLE", "Unknown observation status.");
        JsonElement cases = oracle.GetProperty("Cases");
        Count(cases, 1, 512, "oracle cases");
        bool anyBlocked = false;
        foreach (JsonElement c in cases.EnumerateArray())
        {
            Shape(c, CaseKeys);
            string caseStatus = NonEmpty(c, "Status", 32);
            if (caseStatus is not ("Observed" or "Blocked"))
                Reject("CWINT03_ORACLE", "Unknown case status.");
            bool observed = caseStatus == "Observed";
            anyBlocked |= !observed;
            JsonElement a = c.GetProperty("A");
            JsonElement b = c.GetProperty("B");
            JsonElement output = c.GetProperty("Output");
            Shape(a, ["Width", "Signed", "Bits"]);
            Shape(b, ["Width", "Signed", "Bits"]);
            if (output.ValueKind != JsonValueKind.Null)
                Shape(output, ["Width", "Signed", "Bits"]);
            JsonElement diagnostic = c.GetProperty("Diagnostic");
            if (diagnostic.ValueKind is not (JsonValueKind.Null or JsonValueKind.String))
                Reject("CWINT03_ORACLE", "Invalid observation diagnostic.");
            if (observed)
            {
                Vector(a);
                Vector(b);
                Vector(output);
                if (a.GetProperty("Signed").GetBoolean() != b.GetProperty("Signed").GetBoolean() ||
                    a.GetProperty("Signed").GetBoolean() != output.GetProperty("Signed").GetBoolean())
                    Reject("CWINT03_ORACLE", "Observed vector signedness mismatch.");
            }
            else if (output.ValueKind != JsonValueKind.Null)
                Reject("CWINT03_ORACLE", "Blocked observation has fabricated output.");
        }
        if (status == "Observed" && anyBlocked || status == "Blocked" && !anyBlocked)
            Reject("CWINT03_ORACLE", "Observation aggregate status mismatches cases.");
    }

    private static void Vector(JsonElement vector)
    {
        Shape(vector, ["Width", "Signed", "Bits"]);
        if (RequiredInt(vector, "Width") != 32 ||
            vector.GetProperty("Signed").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            vector.GetProperty("Bits").GetUInt64() > uint.MaxValue)
            Reject("CWINT03_ORACLE", "Noncanonical observed 32-bit vector.");
    }

    private static void Shape(JsonElement element, IReadOnlyList<string> keys)
    {
        if (element.ValueKind != JsonValueKind.Object)
            Reject("CWINT03_SCHEMA", "Expected JSON object.");
        int i = 0;
        foreach (JsonProperty prop in element.EnumerateObject())
        {
            if (i >= keys.Count || prop.Name != keys[i++])
                Reject("CWINT03_SCHEMA", "Unknown, reordered or duplicate JSON property: " + prop.Name);
        }
        if (i != keys.Count)
            Reject("CWINT03_SCHEMA", "Required JSON field missing.");
    }

    private static void RequireString(JsonElement element, string key, string expected)
    {
        if (element.GetProperty(key).ValueKind != JsonValueKind.String ||
            element.GetProperty(key).GetString() != expected)
            Reject("CWINT03_SCHEMA", "Incorrect schema/role/identity field: " + key);
    }

    private static string NonEmpty(JsonElement element, string field, int max)
    {
        string? v = element.GetProperty(field).GetString();
        if (string.IsNullOrWhiteSpace(v) || v.Length > max || v.Any(char.IsControl))
            Reject("CWINT03_IDENTITY", "Invalid field: " + field);
        return v;
    }

    private static string RequiredHash(JsonElement element, string field)
    {
        string? value = element.GetProperty(field).GetString();
        if (!HashToken(value)) Reject("CWINT03_SHA", "Invalid uppercase SHA-256: " + field);
        return value!;
    }

    private static string? OptionalHash(JsonElement element, string field)
    {
        JsonElement property = element.GetProperty(field);
        return property.ValueKind == JsonValueKind.Null ? null : RequiredHash(element, field);
    }

    private static bool HashToken(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    private static long RequiredInt(JsonElement element, string field) =>
        element.GetProperty(field).GetInt64();

    private static void Count(JsonElement array, int min, int max, string field)
    {
        if (array.ValueKind != JsonValueKind.Array ||
            array.GetArrayLength() < min || array.GetArrayLength() > max)
            Reject("CWINT03_BUDGET", "Invalid count/budget: " + field);
    }

    private static int[] Indices(JsonElement array, int upperExclusive)
    {
        Count(array, 0, 128, "reference selection");
        int[] result = array.EnumerateArray().Select(x => x.GetInt32()).ToArray();
        if (result.Any(i => i < 0 || i >= upperExclusive) ||
            result.Distinct().Count() != result.Length)
            Reject("CWINT03_ROLES", "Invalid or duplicate reference role indices.");
        return result;
    }

    private static string[] Arguments(JsonElement array)
    {
        Count(array, 0, 8, "generic arguments");
        return array.EnumerateArray().Select(v =>
        {
            string? s = v.GetString();
            if (string.IsNullOrWhiteSpace(s) || s.Length > 256 || s.Any(char.IsControl))
                Reject("CWINT03_AMBIGUOUS_ROOT", "Unqualified generic identity.");
            return s;
        }).ToArray();
    }

    internal static string SafeRelativePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512 ||
            value[0] == '/' || value.Contains('\\') || value.Contains(':') ||
            value.Any(char.IsControl) || value.Split('/').Any(part =>
                part.Length == 0 || part == "." || part == ".." ||
                part.StartsWith(' ') || part.EndsWith(' ') ||
                part.EndsWith('.') || WindowsDeviceName(part)))
            Reject("CWINT03_PATH", "Unsafe noncanonical relative path.");
        return value;
    }

    private static bool WindowsDeviceName(string segment)
    {
        string stem = segment.Split('.')[0].ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" ||
            stem.Length == 4 &&
            (stem.StartsWith("COM", StringComparison.Ordinal) ||
             stem.StartsWith("LPT", StringComparison.Ordinal)) &&
            stem[3] is >= '1' and <= '9';
    }

    internal static string Sha(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes));

    internal static void Reject(string code, string message) =>
        throw new BridgeImportRefusal(BridgeImportState.Rejected, code, message);
    internal static void Block(string code, string message) =>
        throw new BridgeImportRefusal(BridgeImportState.Blocked, code, message);

    internal sealed class BridgeImportRefusal(BridgeImportState state, string code, string message)
        : ArgumentException(message)
    {
        public BridgeImportState State { get; } = state;
        public string Code { get; } = code;
    }
}

/// <summary>Symlink-averse, bounded, read-only actual byte verification. Never writes a source.</summary>
internal static class OwnedFileReader
{
    public static string ValidateWorkspace(string workspace)
    {
        if (string.IsNullOrWhiteSpace(workspace) || !Path.IsPathFullyQualified(workspace))
            throw new IOException("Independent owned workspace must be an absolute directory.");
        string root = Path.GetFullPath(workspace);
        if (!Directory.Exists(root)) throw new IOException("Owned workspace is missing.");
        for (DirectoryInfo? dir = new DirectoryInfo(root); dir is not null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Owned workspace or ancestor is a symlink/reparse point.");
        return root;
    }

    public static string Resolve(string root, string relative)
    {
        BridgeSidecarImporterV1.SafeRelativePath(relative);
        string full = Path.GetFullPath(Path.Combine(root,
            relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("Path escapes owned workspace.");
        string cursor = root;
        string[] segments = relative.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            cursor = Path.Combine(cursor, segments[i]);
            if (!File.Exists(cursor) && !Directory.Exists(cursor))
                throw new IOException("Required owned input is missing.");
            if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Symlink/reparse-point input refused.");
        }
        return full;
    }

    public static long Verify(string fullPath, string expectedHash, long expectedLength,
        CancellationToken cancellationToken, bool isMax = false, bool validateUtf8 = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 65_536, options: FileOptions.SequentialScan);
        if ((!isMax && fs.Length != expectedLength) ||
            (isMax && (fs.Length == 0 || fs.Length > expectedLength)))
            BridgeSidecarImporterV1.Reject("CWINT03_STALE_BYTES",
                "Actual file length differs from declared byte budget.");
        using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] rented = ArrayPool<byte>.Shared.Rent(65_536);
        char[]? chars = validateUtf8 ? ArrayPool<char>.Shared.Rent(65_536) : null;
        Decoder? decoder = validateUtf8 ? new UTF8Encoding(false, true).GetDecoder() : null;
        long total = 0;
        try
        {
            int count;
            while ((count = fs.Read(rented, 0, rented.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                total = checked(total + count);
                if (total > (isMax ? expectedLength : fs.Length))
                    BridgeSidecarImporterV1.Reject("CWINT03_STALE_BYTES",
                        "Input grew while it was being read.");
                sha.AppendData(rented, 0, count);
                if (decoder is not null)
                {
                    try { decoder.GetChars(rented, 0, count, chars!, 0, flush: false); }
                    catch (DecoderFallbackException)
                    {
                        BridgeSidecarImporterV1.Reject("CWINT03_SOURCE_ENCODING", "Source is not strict UTF-8.");
                    }
                }
            }
            if (decoder is not null)
            {
                try { decoder.GetChars(Array.Empty<byte>(), 0, 0, chars!, 0, flush: true); }
                catch (DecoderFallbackException)
                {
                    BridgeSidecarImporterV1.Reject("CWINT03_SOURCE_ENCODING", "Truncated source UTF-8 sequence.");
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
            if (chars is not null) ArrayPool<char>.Shared.Return(chars);
        }
        if ((!isMax && total != expectedLength) ||
            (isMax && total != fs.Length) ||
            Convert.ToHexString(sha.GetHashAndReset()) != expectedHash)
            BridgeSidecarImporterV1.Reject("CWINT03_STALE_BYTES",
                "Actual source/reference/PE/PDB bytes or identity are stale.");
        if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Input became a symlink/reparse point.");
        return total;
    }
}
