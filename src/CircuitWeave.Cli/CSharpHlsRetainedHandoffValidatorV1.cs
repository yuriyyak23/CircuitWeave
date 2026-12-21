using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Cli;

/// <summary>Validates a retained Studio handoff as a bounded replay, without asserting external trust.</summary>
internal static class CSharpHlsRetainedHandoffValidatorV1
{
    private const string HandoffV2Schema = "circuitweave.studio.csharp-hls-retained-live-handoff/v2";
    private const string HandoffV3Schema = "circuitweave.studio.csharp-hls-retained-live-handoff/v3";
    private const string LoaderReceiptSchema = "circuitweave.studio.loader-acceptance/v1";
    private const string LoaderTrustLabel = "Smoke observation from StudioWorkspaceLoader; not an independent trust or provenance attestation.";
    private const long MaxTotalBytes = 256L * 1024 * 1024;
    private const int MaxFileBytes = 64 * 1024 * 1024;
    private const int MaxFiles = 256;
    private const int MaxJsonBytes = 4 * 1024 * 1024;

    public static int Run(string[] args)
    {
        string? outputPath = null;
        try
        {
            string handoffPath = ParseArgs(args, out outputPath);
            Validator validator = new Validator(handoffPath);
            JsonObject report = validator.Validate();
            byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
            if (outputPath is not null) WriteNewOutput(outputPath, reportBytes);
            Console.Out.WriteLine(System.Text.Encoding.UTF8.GetString(reportBytes));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or
            ArgumentException or FormatException or InvalidOperationException or CryptographicException or NotSupportedException)
        {
            var failure = new { schema = "circuitweave.core.retained-handoff-validation/v1", status = "Refused",
                code = "CWHLS3200", message = ex.Message };
            Console.Error.WriteLine(JsonSerializer.Serialize(failure));
            return 2;
        }
    }

    private static string ParseArgs(string[] args, out string? output)
    {
        output = null;
        string? handoff = null;
        int start = args.Length >= 2 && args[0] == "csharp-hls" && args[1] == "validate-retained-handoff" ? 2 : 0;
        for (int i = start; i < args.Length; i++)
        {
            string flag = args[i];
            if (flag is not ("--handoff" or "--output") || i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("Expected --handoff <path> and optional --output <new-report.json>.");
            string value = args[++i];
            if (flag == "--handoff")
            {
                if (handoff is not null) throw new ArgumentException("Duplicate --handoff.");
                handoff = value;
            }
            else
            {
                if (output is not null) throw new ArgumentException("Duplicate --output.");
                output = value;
            }
        }
        return handoff ?? throw new ArgumentException("Missing --handoff.");
    }

    private static void WriteNewOutput(string path, byte[] bytes)
    {
        string full = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(full);
        if (directory is null || !Directory.Exists(directory)) throw new IOException("Output parent directory must already exist.");
        RejectReparseAncestors(directory);
        if (File.Exists(full) || Directory.Exists(full)) throw new IOException("Output must be a new file.");
        string temp = Path.Combine(directory, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            File.Move(temp, full, false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static void RejectReparseAncestors(string path)
    {
        string full = Path.GetFullPath(path);
        string? cursor = full;
        while (cursor is not null)
        {
            if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse path refused.");
            cursor = Path.GetDirectoryName(cursor);
        }
    }

    internal sealed class Validator
    {
        private readonly string _handoffPath;
        private readonly string _root;
        private long _total;
        private int _files;
        private bool _strictV3;
        private readonly Dictionary<string, byte[]> _cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<object> _checks = new();

        public Validator(string path)
        {
            _handoffPath = Path.GetFullPath(path);
            _root = Path.GetDirectoryName(_handoffPath) ?? throw new IOException("Handoff has no parent directory.");
            RejectReparseAncestors(_root);
        }

        public JsonObject Validate()
        {
            byte[] handoffBytes = ReadAbsolute(_handoffPath, 2 * 1024 * 1024);
            if (DeclaresV3Handoff(handoffBytes)) RejectDuplicateProperties(handoffBytes, "retained handoff v3");
            JsonObject h = ParseObject(handoffBytes, "retained handoff");
            string handoffSchema = S(h, "schema");
            bool handoffV3 = handoffSchema == HandoffV3Schema;
            _strictV3 = handoffV3;
            Require(IsSupportedRetainedHandoffSchema(handoffSchema), "Unsupported retained handoff schema.");
            if (handoffV3)
            {
                RequireOnlyProperties(h, "retained handoff v3", "schema", "status", "qualification", "requestSha256", "captureSha256", "producerImageSha256", "producerSourceSnapshotSha256", "routeReceiptSha256", "atomicReceiptSha256", "producerResponse", "producerReceipt", "hostReceipt", "generatorRouteReceipt", "generatorRouteInputEvidence", "generatorObservationBundle", "publication", "rtlStatus", "rtlMapping", "verification", "loaderReceipt");
                if (h.ContainsKey("loaderReceipt"))
                {
                    JsonObject pin = Obj(h["loaderReceipt"]!);
                    RequireOnlyProperties(pin, "loader receipt pin", "path", "byteLength", "sha256");
                }
            }
            Require(S(h, "status") == "CandidateOnly" && S(h, "qualification") == "CandidateOnly", "Handoff qualification must remain CandidateOnly.");
            string req = Digest(h, "requestSha256"), capture = Digest(h, "captureSha256"), image = Digest(h, "producerImageSha256"), source = Digest(h, "producerSourceSnapshotSha256");
            string routeSha = Digest(h, "routeReceiptSha256"), atomicSha = Digest(h, "atomicReceiptSha256");
            JsonObject response = ReadPin(h["producerResponse"]!, "producerResponse", MaxJsonBytes);
            JsonObject producer = ReadPin(h["producerReceipt"]!, "producerReceipt", MaxJsonBytes);
            JsonObject host = ReadPin(h["hostReceipt"]!, "hostReceipt", MaxJsonBytes);
            JsonObject route = ReadPin(h["generatorRouteReceipt"]!, "generatorRouteReceipt", MaxJsonBytes);
            JsonObject evidence2 = ReadPin(h["generatorRouteInputEvidence"]!, "generatorRouteInputEvidence", MaxJsonBytes);
            Require(S(route, "schema") == "circuitweave.csharp-hls-generator-route-receipt/v2", "Unsupported route receipt schema.");
            Require(S(route, "attachedCaptureSha256") == capture && S(route, "finalHlsRequestSha256") == req && S(route, "producerImageSha256") == image && S(route, "producerSourceSnapshotSha256") == source, "Route receipt identity join failed.");
            Require(S(h, "routeReceiptSha256") == PinSha(h["generatorRouteReceipt"]!), "Route receipt SHA join failed.");
            Require(S(Obj(h["generatorObservationBundle"]!), "routeReceiptSha256") == routeSha, "Observation bundle route receipt pin mismatch.");
            Require(S(response, "status") == "CandidateOnly", "Producer response is not CandidateOnly.");
            JsonObject responseReceipt = ReadResponseReceipt(response, producer);
            Require(S(responseReceipt, "requestSha256").Equals(req, StringComparison.OrdinalIgnoreCase) && S(responseReceipt, "captureSha256").Equals(capture, StringComparison.OrdinalIgnoreCase) && S(responseReceipt, "producerImageSha256").Equals(image, StringComparison.OrdinalIgnoreCase) && S(responseReceipt, "producerSourceSnapshotSha256").Equals(source, StringComparison.OrdinalIgnoreCase), "Producer response identity join failed.");
            string responseCanonicalHwir = Digest(response, "hwirSha256");
            Require(S(Obj(response["atomicReceipt"]!), "sha256").Equals(atomicSha, StringComparison.OrdinalIgnoreCase), "Producer response atomic receipt pin mismatch.");
            Require(S(producer, "requestSha256") == req && S(producer, "captureSha256") == capture && S(producer, "producerImageSha256") == image && S(producer, "producerSourceSnapshotSha256") == source, "Producer receipt identity join failed.");
            Require(S(host, "RequestSha256").Equals(req, StringComparison.OrdinalIgnoreCase) && S(host, "ProducerImageSha256").Equals(image, StringComparison.OrdinalIgnoreCase) && S(host, "ProducerSourceSnapshotSha256").Equals(source, StringComparison.OrdinalIgnoreCase) && S(host, "GeneratorRouteReceiptSha256").Equals(routeSha, StringComparison.OrdinalIgnoreCase), "Host receipt identity join failed.");
            Require(S(host, "StandardOutputSha256").Equals(PinSha(h["producerResponse"]!), StringComparison.OrdinalIgnoreCase), "Host stdout/producer response SHA join failed.");
            Require(S(host, "ManifestSha256").Equals(S(Obj(h["publication"]!), "manifestSha256"), StringComparison.OrdinalIgnoreCase), "Host/publication manifest SHA join failed.");
            string? routeBytes = S(host, "GeneratorRouteReceiptBytes", false);
            Require(routeBytes is not null && Hash(Convert.FromBase64String(routeBytes)).Equals(routeSha, StringComparison.OrdinalIgnoreCase), "Host embedded route receipt bytes do not match route SHA.");

            Require(S(evidence2, "schema") == "circuitweave.studio.generator-route-input-evidence/v2", "Unsupported nested input evidence schema.");
            JsonObject evidence1 = ReadPin(evidence2["priorEvidence"]!, "priorEvidence", MaxJsonBytes);
            Require(S(evidence1, "schema") == "circuitweave.studio.generator-route-input-evidence/v1", "Unsupported prior input evidence schema.");
            Require(S(evidence1, "producerRequestSha256").Equals(req, StringComparison.OrdinalIgnoreCase) && S(evidence1, "producerImageSha256").Equals(image, StringComparison.OrdinalIgnoreCase) && S(evidence1, "producerSourceSnapshotSha256").Equals(source, StringComparison.OrdinalIgnoreCase), "Input evidence identity join failed.");
            Require(PinSha(evidence1["routeReceipt"]!).Equals(routeSha, StringComparison.OrdinalIgnoreCase), "Prior input evidence route receipt pin mismatch.");
            JsonObject attachedPin = Obj(evidence1["attachedCapture"]!);
            JsonObject requestPin = Obj(evidence1["finalRequest"]!);
            byte[] attached = ReadPinBytes(attachedPin, "attached capture", 32 * 1024 * 1024);
            byte[] requestBytes = ReadPinBytes(requestPin, "final request", 32 * 1024 * 1024);
            Require(PinSha(evidence1["attachedCapture"]!).Equals(capture, StringComparison.OrdinalIgnoreCase), "Attached capture SHA mismatch.");
            Require(PinSha(evidence1["finalRequest"]!).Equals(req, StringComparison.OrdinalIgnoreCase), "Final request SHA mismatch.");
            CSharpHlsRequestResultV2 requestResult = CSharpHlsRequestReaderV2.Read(requestBytes, req);
            Require(requestResult.Status == "Ready" && requestResult.Request?.CaptureSha256?.Equals(capture, StringComparison.OrdinalIgnoreCase) == true, "Canonical request reader rejected request or capture identity.");
            CSharpHlsSemanticRequestFactoryV1.RequireRetainedCapture(attached, requestResult.Request!);

            JsonObject bundlePin = Obj(h["generatorObservationBundle"]!);
            byte[] zip = ReadPinBytes(bundlePin, "observation bundle", MaxFileBytes);
            VerifyZip(zip, route, routeSha, requestResult.Request!.Snapshot);
            string loaderStatus = "EvidenceUnavailable";
            ValidatePublication(Obj(h["publication"]!), route, req, capture, image, source, atomicSha, responseCanonicalHwir, producer,
                response.ContainsKey("schema") ? response : null,
                handoffV3 ? h : null,
                handoffV3 ? h["loaderReceipt"] : null, PinSha(h["producerReceipt"]!), out loaderStatus);

            JsonArray unavailable = new JsonArray("original source capture bytes", "semantic-context bytes", "producer compiler source-snapshot bytes", "host-budget attestation bytes");
            if (loaderStatus == "EvidenceUnavailable") unavailable.Add("Studio loader receipt");
            return new JsonObject
            {
                ["schema"] = "circuitweave.core.retained-handoff-validation/v1",
                ["status"] = "VerifiedBoundedReplay", ["qualification"] = "CandidateOnly",
                ["authenticatedExternalTrust"] = false,
                ["identities"] = new JsonObject { ["requestSha256"] = req, ["captureSha256"] = capture, ["producerImageSha256"] = image, ["producerSourceSnapshotSha256"] = source, ["routeReceiptSha256"] = routeSha },
                ["checks"] = JsonSerializer.SerializeToNode(_checks),
                ["limits"] = new JsonObject { ["filesRead"] = _files, ["bytesRead"] = _total, ["maxFiles"] = MaxFiles, ["maxTotalBytes"] = MaxTotalBytes },
                ["freshCapture"] = "NotRun", ["studioLoader"] = loaderStatus, ["targetQualification"] = "NotEstablished",
                ["evidenceUnavailable"] = unavailable
            };
        }

        private void ValidatePublication(JsonObject publication, JsonObject route, string req, string capture, string image, string source, string atomicSha, string responseCanonicalHwir,
            JsonObject producerReceipt, JsonObject? compilationResult,
            JsonObject? handoffV3,
            JsonNode? loaderReceiptPin, string producerReceiptSha, out string loaderStatus)
        {
            loaderStatus = "EvidenceUnavailable";
            JsonArray rows = publication["files"] as JsonArray ?? throw new InvalidDataException("Publication files missing.");
            Require(rows.Count <= MaxFiles, "Publication file count exceeds bound.");
            long total = 0;
            Dictionary<string, byte[]> byPath = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonNode? item in rows)
            {
                JsonObject row = Obj(item!); string rel = S(row, "path"); long bytes = L(row, "Bytes"); string sha = Digest(row, "sha256");
                byte[] content = ReadRelative(rel, MaxFileBytes);
                Require(content.LongLength == bytes && Hash(content).Equals(sha, StringComparison.OrdinalIgnoreCase), "Publication file row bytes or SHA mismatch: " + rel);
                Require(byPath.TryAdd(rel, content), "Duplicate publication path."); total += bytes;
            }
            Require(rows.Count == L(publication, "fileCount") && total == L(publication, "totalBytes"), "Publication totals mismatch.");
            string manifestPath = S(publication, "manifestPath");
            Require(byPath.TryGetValue(manifestPath, out byte[]? manifestBytes), "Publication manifest is not among pinned files.");
            Require(Hash(manifestBytes!).Equals(S(publication, "manifestSha256"), StringComparison.OrdinalIgnoreCase), "Publication manifest SHA mismatch.");
            JsonObject manifest = ParseObject(manifestBytes!, "Studio manifest");
            Require(S(manifest, "schemaVersion") == "cwstudio.project/v1", "Unsupported Studio manifest schema.");
            JsonArray artifacts = manifest["artifacts"] as JsonArray ?? throw new InvalidDataException("Manifest artifacts missing.");
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonNode? item in artifacts)
            {
                JsonObject artifact = Obj(item!); string id = S(artifact, "id"); Require(ids.Add(id), "Duplicate manifest artifact id.");
                string path = "publication/" + SafeRelative(S(artifact, "relativePath"));
                Require(byPath.TryGetValue(path, out byte[]? content), "Manifest artifact is absent from publication rows: " + id);
                Require(content!.LongLength == L(artifact, "byteLength") && Hash(content).Equals(S(artifact, "sha256"), StringComparison.OrdinalIgnoreCase), "Manifest artifact pin mismatch: " + id);
            }
            // The atomic receipt is the cross-artifact index. Checking that each manifest
            // row is self-consistent is insufficient unless its receipt pins resolve to
            // the same manifest entries (and therefore to the published bytes).
            JsonObject atomicArtifact = artifacts.Select(n => Obj(n!)).Single(a => S(a, "id") == "csharp-hls-atomic-receipt");
            string atomicPath = "publication/" + SafeRelative(S(atomicArtifact, "relativePath"));
            JsonObject atomic = ParseObject(byPath[atomicPath], "atomic receipt");
            if (compilationResult is not null)
                ValidateCompilationArtifacts(compilationResult, artifacts, byPath, atomic);
            string atomicRtlStatus = S(atomic, "rtlStatus");
            Require(IsSupportedAtomicRtlStatus(atomicRtlStatus),
                "Atomic receipt RTL status is unsupported.");
            foreach (string pinName in new[] { "sourceInventory", "capturedSources", "sourceClassification", "hwir", "designIndex" })
            {
                ValidateAtomicArtifactPin(atomic, artifacts, pinName, required: true);
            }
            // The location map is always present; emitted RTL and its backend evidence
            // are present exactly when RTL generation succeeded as CandidateOnly.
            ValidateAtomicArtifactPin(atomic, artifacts, "rtlLocationMap", required: true);
            foreach (string pinName in new[] { "rtl", "backendEmission" })
                ValidateAtomicArtifactPin(atomic, artifacts, pinName, required: atomicRtlStatus == "CandidateOnly");
            if (atomicRtlStatus == "CandidateOnly")
                ValidateBackendEmissionEvidence(atomic, artifacts, byPath);
            Require(S(atomicArtifact, "sha256").Equals(atomicSha, StringComparison.OrdinalIgnoreCase), "Atomic receipt SHA pin mismatch.");
            Require(S(atomic, "status") == "CandidateOnly" && S(atomic, "verificationStatus") == "NotRun" && S(atomic, "rtlMapping") == "Unmapped", "Atomic receipt qualification changed.");
            if (handoffV3 is not null)
                ValidateHandoffAtomicRtlState(handoffV3, atomic);
            Require(S(atomic, "requestSha256") == req && S(atomic, "captureSha256") == capture && S(atomic, "producerImageSha256") == image && S(atomic, "producerSourceSnapshotSha256") == source, "Atomic receipt identity mismatch.");
            Require(S(atomic, "snapshotSha256").Equals(S(publication, "snapshotSha256"), StringComparison.OrdinalIgnoreCase), "Atomic receipt/publication snapshot SHA mismatch.");
            string canonicalHwir = Digest(atomic, "canonicalHwirSha256");
            Require(responseCanonicalHwir.Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase), "Producer response canonical HWIR digest mismatch.");
            JsonObject hwirArtifact = Obj(atomic["hwir"]!);
            Require(S(hwirArtifact, "sha256").Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase), "Canonical HWIR receipt pin mismatch.");
            JsonObject canonical = artifacts.Select(n => Obj(n!)).Single(a => S(a, "id") == S(hwirArtifact, "artifactId"));
            Require(S(canonical, "kind") == "hardwareIr" && S(canonical, "sha256").Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase), "Canonical HWIR artifact mismatch.");
            JsonObject preview = artifacts.Select(n => Obj(n!)).Single(a => S(a, "id") == "hwir");
            string previewSha = S(preview, "sha256");
            Require(!previewSha.Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase), "Canonical HWIR and preview SHA domains unexpectedly coincide.");
            JsonObject designIndexPin = Obj(atomic["designIndex"]!);
            string designIndexArtifactId = S(designIndexPin, "artifactId");
            JsonObject designIndexArtifact = artifacts.Select(n => Obj(n!)).Single(a => S(a, "id") == designIndexArtifactId);
            string designIndexPath = "publication/" + SafeRelative(S(designIndexArtifact, "relativePath"));
            Require(byPath.TryGetValue(designIndexPath, out byte[]? designIndexBytes), "Manifest-pinned design index is absent from publication files.");
            JsonObject designIndex = ParseObject(designIndexBytes!, "design index");
            Require(Digest(producerReceipt, "manifestSha256").Equals(
                S(publication, "manifestSha256"), StringComparison.OrdinalIgnoreCase),
                "Producer receipt manifest SHA does not match the retained publication.");
            ValidateProducerHwirDigestJoin(producerReceipt, atomic, designIndex, previewSha);
            Require(S(route, "finalHlsRequestSha256").Equals(req, StringComparison.OrdinalIgnoreCase), "Publication request does not join route receipt.");
            if (loaderReceiptPin is not null)
            {
                ValidateLoaderReceipt(loaderReceiptPin, publication, manifest, artifacts, byPath, req, capture, image, source, atomicSha, producerReceiptSha);
                loaderStatus = "SmokeObserved";
            }
            _checks.Add(new { id = "publication-manifest-and-artifact-pins", status = "Verified", canonicalHwirSha256 = canonicalHwir, previewSha256 = previewSha });
        }

        private static JsonObject ReadResponseReceipt(JsonObject response, JsonObject producer)
        {
            if (!response.ContainsKey("schema"))
            {
                Require(!response.ContainsKey("producerReceipt"), "Unversioned response contains a v1 receipt.");
                return Obj(response["receipt"]!);
            }
            Require(S(response, "schema") == CSharpHlsCompilationResult.SchemaV1 && !response.ContainsKey("receipt") &&
                S(response, "code") == "CWHLS0000" && S(response, "profileId") == "hwp-scalar-v1" &&
                S(response, "policy") == "NotEstablished" && S(response, "verification") == "NotRun" &&
                response["independentlyVerified"]?.GetValue<bool>() == false,
                "Unsupported or ambiguous scalar compilation result.");
            JsonObject receipt = Obj(response["producerReceipt"]!);
            Require(JsonNode.DeepEquals(receipt, producer) &&
                S(receipt, "schema") == "circuitweave.csharp-hls-receipt/v1" &&
                S(receipt, "status") == "CandidateOnly" && S(receipt, "profileId") == S(response, "profileId"),
                "Embedded and retained producer receipts differ.");
            foreach (string key in new[] { "requestSha256", "snapshotSha256", "captureSha256", "companionSha256",
                "producerImageSha256", "producerSourceSnapshotSha256", "manifestSha256" })
                Require(Digest(response, key).Equals(Digest(receipt, key), StringComparison.OrdinalIgnoreCase),
                    "Compilation result receipt mismatch: " + key);
            Require(Digest(response, "studioSnapshot").Equals(Digest(receipt, "studioSnapshotSha256"), StringComparison.OrdinalIgnoreCase) &&
                S(response, "defaultRootId") == S(Obj(receipt["designIndex"]!), "defaultRootId"),
                "Compilation result snapshot or selected root mismatch.");
            return receipt;
        }

        private void ValidateCompilationArtifacts(JsonObject response, JsonArray manifest,
            IReadOnlyDictionary<string, byte[]> byPath, JsonObject atomic)
        {
            JsonArray rows = response["artifacts"] as JsonArray ?? throw new InvalidDataException("Missing compilation artifacts.");
            Require(rows.Count == manifest.Count, "Compilation artifact count mismatch.");
            Dictionary<string, JsonObject> published = manifest.Select(node => Obj(node!)).ToDictionary(a => S(a, "id"), StringComparer.Ordinal);
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonNode? node in rows)
            {
                JsonObject row = Obj(node!);
                string id = S(row, "id");
                Require(seen.Add(id) && published.ContainsKey(id), "Duplicate or unknown compilation artifact.");
                JsonObject artifact = published[id];
                Require(S(row, "relativePath") == S(artifact, "relativePath") &&
                    L(row, "byteLength") == L(artifact, "byteLength") &&
                    Digest(row, "sha256") == Digest(artifact, "sha256") &&
                    JsonNamingPolicy.CamelCase.ConvertName(S(row, "kind")) == S(artifact, "kind"),
                    "Compilation artifact differs from the manifest: " + id);
            }
            JsonObject CheckPointer(string key, string schema, string id)
            {
                JsonObject pointer = Obj(response[key]!);
                Require(S(pointer, "schema") == schema && S(pointer, "artifactId") == id && published.ContainsKey(id) &&
                    S(published[id], "kind") == "candidateRunProvenance" &&
                    Digest(pointer, "sha256") == Digest(published[id], "sha256"), "Invalid compilation pointer: " + key);
                return published[id];
            }
            CheckPointer("atomicReceipt", CSharpHlsAtomicProducerReceiptCodecV5.Schema, CSharpHlsAtomicProducerReceiptCodecV5.ArtifactId);
            JsonObject evidenceRow = CheckPointer("publicationEvidence", CSharpHlsPublicationEvidenceCodecV3.Schema,
                CSharpHlsPublicationEvidenceCodecV3.ArtifactId);
            JsonObject evidence = ParseObject(byPath["publication/" + SafeRelative(S(evidenceRow, "relativePath"))], "publication evidence");
            Require(S(atomic, "schema") == CSharpHlsAtomicProducerReceiptCodecV5.Schema &&
                S(evidence, "schema") == CSharpHlsPublicationEvidenceCodecV3.Schema &&
                Digest(response, "snapshotSha256") == Digest(atomic, "snapshotSha256") &&
                Digest(response, "companionSha256") == Digest(atomic, "companionSha256"),
                "Compilation result and atomic receipt disagree.");
            JsonObject expected = (JsonObject)atomic.DeepClone();
            expected.Remove("backendEmission");
            expected["schema"] = CSharpHlsPublicationEvidenceCodecV3.Schema;
            Require(JsonNode.DeepEquals(expected, evidence), "Publication evidence differs from the atomic receipt.");
        }

        internal static void ValidateProducerHwirDigestJoin(JsonObject producerReceipt, JsonObject atomicReceipt,
            JsonObject designIndex, string manifestPreviewSha256)
        {
            Require(S(designIndex, "schema") is "circuitweave.csharp-hls-design-index/v1" or
                "circuitweave.csharp-hls-design-index/v2" or "circuitweave.csharp-hls-design-index/v3",
                "Unsupported manifest-pinned design index schema.");
            Digest(producerReceipt, "manifestSha256");
            Digest(atomicReceipt, "canonicalHwirSha256");
            Digest(Obj(atomicReceipt["hwir"]!), "sha256");
            Require(manifestPreviewSha256.Length == 64 && manifestPreviewSha256.All(Uri.IsHexDigit),
                "Invalid SHA-256 manifest HWIR preview SHA.");

            JsonObject atomicHwir = Obj(atomicReceipt["hwir"]!);
            string canonicalHwir = S(atomicReceipt, "canonicalHwirSha256");
            Require(S(atomicHwir, "sha256").Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase),
                "Atomic receipt canonical HWIR pin is inconsistent.");
            JsonObject designIndexPin = Obj(atomicReceipt["designIndex"]!);
            Require(S(designIndexPin, "artifactId") == "csharp-hls-design-index",
                "Atomic receipt design-index artifact identity is unsupported.");

            JsonArray roots = designIndex["roots"] as JsonArray ??
                throw new InvalidDataException("Manifest-pinned design index roots are missing.");
            string rootId = S(atomicReceipt, "rootId");
            JsonObject[] matchingRoots = roots.Select(Obj).Where(root => S(root, "rootId") == rootId).ToArray();
            Require(matchingRoots.Length == 1, "Atomic receipt root does not identify exactly one design-index root.");
            JsonObject selectedRoot = matchingRoots[0];
            Require(S(selectedRoot, "designArtifactId") == S(atomicHwir, "artifactId") &&
                Digest(selectedRoot, "designArtifactSha256").Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase) &&
                Digest(selectedRoot, "canonicalHwirSha256").Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase),
                "Manifest-pinned design-index root does not match the atomic canonical HWIR pin.");

            JsonObject receiptHwir = Obj(producerReceipt["hwir"]!);
            Require(S(receiptHwir, "artifactId") == "hwir" &&
                Digest(receiptHwir, "canonicalSha256").Equals(canonicalHwir, StringComparison.OrdinalIgnoreCase),
                "Producer receipt canonical HWIR digest does not match the atomic receipt.");
            Require(Digest(receiptHwir, "previewSha256").Equals(manifestPreviewSha256, StringComparison.OrdinalIgnoreCase),
                "Producer receipt preview SHA does not match the manifest HWIR preview artifact.");
            Require(Digest(receiptHwir, "validatorDigest").Equals(Digest(selectedRoot, "validatorDigest"), StringComparison.OrdinalIgnoreCase),
                "Producer receipt validator digest does not match the manifest-pinned design index root.");
        }

        private void ValidateLoaderReceipt(JsonNode pin, JsonObject publication, JsonObject manifest, JsonArray manifestArtifacts,
            Dictionary<string, byte[]> publicationFiles, string req, string capture, string image, string source, string atomicSha, string producerReceiptSha)
        {
            byte[] receiptBytes = ReadPinBytes(pin, "Studio loader receipt", MaxJsonBytes);
            JsonObject receipt = ValidateLoaderReceiptEnvelopeIdentity(receiptBytes, req, capture, image, source, atomicSha, producerReceiptSha);
            JsonObject receiptPublication = Obj(receipt["publication"]!);
            RequireOnlyProperties(receiptPublication, "loader receipt publication", "path", "manifestByteLength", "manifestSha256");
            Require(S(receiptPublication, "path") == S(publication, "manifestPath") &&
                L(receiptPublication, "manifestByteLength") == publicationFiles[S(publication, "manifestPath")].LongLength &&
                S(receiptPublication, "manifestSha256").Equals(S(publication, "manifestSha256"), StringComparison.OrdinalIgnoreCase),
                "Studio loader receipt publication manifest join failed.");
            JsonObject loader = Obj(receipt["loader"]!);
            RequireOnlyProperties(loader, "loader receipt loader", "projectId", "sourceInventoryPresent", "capturedSourceCount", "hardwareIrPresent", "systemVerilogPresent", "artifacts");
            JsonArray rows = loader["artifacts"] as JsonArray ?? throw new InvalidDataException("Studio loader artifact rows missing.");
            Require(rows.Count == manifestArtifacts.Count, "Studio loader artifact inventory count differs from manifest.");
            Dictionary<string, JsonObject> manifestById = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            foreach (JsonNode? item in manifestArtifacts)
            {
                JsonObject artifact = Obj(item!);
                Require(manifestById.TryAdd(S(artifact, "id"), artifact), "Duplicate manifest artifact id.");
            }
            HashSet<string> loaderIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonNode? item in rows)
            {
                JsonObject row = Obj(item!); string id = S(row, "id");
                RequireOnlyProperties(row, "loader receipt artifact", "id", "kind", "sha256", "byteLength");
                Require(loaderIds.Add(id), "Duplicate Studio loader artifact row.");
                if (!manifestById.TryGetValue(id, out JsonObject? artifact)) throw new InvalidDataException("Studio loader artifact row is absent from manifest.");
                Require(S(row, "kind").Equals(S(artifact!, "kind"), StringComparison.OrdinalIgnoreCase) && L(row, "byteLength") == L(artifact!, "byteLength") &&
                    S(row, "sha256").Equals(S(artifact!, "sha256"), StringComparison.OrdinalIgnoreCase), "Studio loader artifact row differs from manifest: " + id);
            }
            bool inventory = manifestById.ContainsKey("csharp-hls-source-inventory");
            bool captured = manifestById.ContainsKey("csharp-hls-captured-sources");
            bool hwir = manifestArtifacts.Any(n => S(Obj(n!), "kind").Equals("hardwareIr", StringComparison.OrdinalIgnoreCase));
            bool rtl = manifestArtifacts.Any(n => S(Obj(n!), "kind").Equals("systemVerilog", StringComparison.OrdinalIgnoreCase));
            Require(loader["sourceInventoryPresent"]?.GetValue<bool>() == inventory &&
                loader["hardwareIrPresent"]?.GetValue<bool>() == hwir && loader["systemVerilogPresent"]?.GetValue<bool>() == rtl,
                "Studio loader presence observations differ from manifest artifacts.");
            int capturedCount = 0;
            if (captured)
            {
                string capturedArtifactPath = "publication/" + SafeRelative(S(manifestById["csharp-hls-captured-sources"], "relativePath"));
                JsonObject capturedSnapshot = ParseObject(publicationFiles[capturedArtifactPath], "captured source snapshot");
                JsonArray capturedFiles = capturedSnapshot["files"] as JsonArray ?? throw new InvalidDataException("Captured source snapshot files missing.");
                capturedCount = capturedFiles.Count;
            }
            Require(L(loader, "capturedSourceCount") == capturedCount, "Studio loader captured-source count is inconsistent with manifest source snapshot.");
            Require(S(loader, "projectId") == S(manifest, "projectId"), "Studio loader project identity differs from manifest.");
            _checks.Add(new { id = "studio-loader-receipt-manifest-identity", status = "SmokeObserved", authenticatedExternalTrust = false });
        }

        internal static bool IsSupportedRetainedHandoffSchema(string schema) => schema is HandoffV2Schema or HandoffV3Schema;

        internal static JsonObject ValidateLoaderReceiptEnvelopeIdentity(byte[] bytes, string requestSha, string captureSha,
            string imageSha, string sourceSnapshotSha, string atomicSha, string producerReceiptSha)
        {
            RejectDuplicateProperties(bytes, "Studio loader receipt");
            JsonObject receipt = ParseObjectForSchema(bytes, "Studio loader receipt", strictV3: true);
            RequireOnlyProperties(receipt, "Studio loader receipt", "schema", "status", "publication", "producer", "loader", "trust");
            Require(S(receipt, "schema") == LoaderReceiptSchema, "Unsupported Studio loader receipt schema.");
            Require(S(receipt, "status") == "Accepted", "Studio loader receipt is not Accepted.");
            Require(S(receipt, "trust") == LoaderTrustLabel, "Studio loader receipt trust classification is unsupported.");
            JsonObject identity = Obj(receipt["producer"]!);
            RequireOnlyProperties(identity, "loader receipt producer", "requestSha256", "captureSha256", "producerImageSha256", "producerSourceSnapshotSha256", "atomicReceiptSha256", "receiptSha256");
            Require(S(identity, "requestSha256").Equals(requestSha, StringComparison.OrdinalIgnoreCase) &&
                S(identity, "captureSha256").Equals(captureSha, StringComparison.OrdinalIgnoreCase) &&
                S(identity, "producerImageSha256").Equals(imageSha, StringComparison.OrdinalIgnoreCase) &&
                S(identity, "producerSourceSnapshotSha256").Equals(sourceSnapshotSha, StringComparison.OrdinalIgnoreCase) &&
                S(identity, "atomicReceiptSha256").Equals(atomicSha, StringComparison.OrdinalIgnoreCase) &&
                S(identity, "receiptSha256").Equals(producerReceiptSha, StringComparison.OrdinalIgnoreCase),
                "Studio loader receipt producer identity join failed.");
            return receipt;
        }

        internal static void ValidateAtomicArtifactPin(JsonObject atomic, JsonArray artifacts, string pinName, bool required)
        {
            if (atomic[pinName] is null)
            {
                Require(!required, "Atomic receipt artifact pin missing: " + pinName);
                return;
            }
            Require(required, "Atomic receipt artifact pin is present without candidate RTL status: " + pinName);
            JsonObject pin = Obj(atomic[pinName]!);
            string artifactId = S(pin, "artifactId");
            JsonObject target = artifacts.Select(n => Obj(n!)).SingleOrDefault(a => S(a, "id") == artifactId)
                ?? throw new InvalidDataException("Atomic receipt artifact pin does not resolve: " + pinName);
            Require(S(target, "sha256").Equals(Digest(pin, "sha256"), StringComparison.OrdinalIgnoreCase), "Atomic receipt/manifest artifact SHA join failed: " + pinName);
            (string? expectedId, string expectedKind) = ExpectedAtomicArtifactRole(pinName);
            Require(expectedId is null || artifactId == expectedId,
                "Atomic receipt pin resolves to an artifact with the wrong role: " + pinName);
            Require(S(target, "kind").Equals(expectedKind, StringComparison.OrdinalIgnoreCase),
                "Atomic receipt pin resolves to an artifact with the wrong kind: " + pinName);
        }

        internal void ValidateBackendEmissionEvidence(JsonObject atomic, JsonArray artifacts,
            Dictionary<string, byte[]> publicationFiles)
        {
            JsonObject emissionPin = Obj(atomic["backendEmission"]!);
            string emissionArtifactId = S(emissionPin, "artifactId");
            JsonObject emissionArtifact = artifacts.Select(n => Obj(n!))
                .Single(a => S(a, "id") == emissionArtifactId);
            string emissionPath = "publication/" + SafeRelative(S(emissionArtifact, "relativePath"));
            if (!publicationFiles.TryGetValue(emissionPath, out byte[]? emissionBytes) || emissionBytes is null)
                throw new InvalidDataException("Pinned backend-emission evidence is absent from the retained publication.");
            Require(emissionBytes.Length <= CSharpHlsBackendEmissionEvidenceCodecV1.MaximumBytes &&
                Hash(emissionBytes).Equals(Digest(emissionPin, "sha256"), StringComparison.OrdinalIgnoreCase),
                "Pinned backend-emission evidence bytes or SHA mismatch.");
            RejectDuplicateProperties(emissionBytes, "backend-emission evidence");
            JsonObject emission = ParseObject(emissionBytes, "backend-emission evidence");
            RequireOnlyProperties(emission, "backend-emission evidence", "schema", "status", "rootId",
                "contractVersion", "moduleName", "hwir", "scalarAdmissionSha256", "mlirSha256",
                "firtoolVersion", "firtoolSha256", "fileListPath", "fileListSha256", "versionAuditSha256",
                "exportAuditSha256", "loweringDigest", "rtl");
            Require(S(emission, "schema") == CSharpHlsBackendEmissionEvidenceCodecV1.Schema &&
                S(emission, "status") == "CandidateOnly" && S(emission, "rootId") == S(atomic, "rootId"),
                "Backend-emission evidence schema, status, or root does not match the atomic receipt.");

            JsonObject evidenceHwir = Obj(emission["hwir"]!);
            JsonObject atomicHwir = Obj(atomic["hwir"]!);
            RequireOnlyProperties(evidenceHwir, "backend-emission HWIR pin", "artifactId", "sha256");
            Require(S(evidenceHwir, "artifactId") == S(atomicHwir, "artifactId") &&
                S(evidenceHwir, "sha256").Equals(S(atomicHwir, "sha256"), StringComparison.OrdinalIgnoreCase) &&
                S(evidenceHwir, "sha256").Equals(Digest(atomic, "canonicalHwirSha256"), StringComparison.OrdinalIgnoreCase),
                "Backend-emission HWIR pin does not match the atomic receipt's canonical HWIR artifact.");

            JsonObject evidenceRtl = Obj(emission["rtl"]!);
            JsonObject atomicRtl = Obj(atomic["rtl"]!);
            RequireOnlyProperties(evidenceRtl, "backend-emission RTL pin", "artifactId", "sha256");
            Require(S(evidenceRtl, "artifactId") == S(atomicRtl, "artifactId") &&
                S(evidenceRtl, "sha256").Equals(S(atomicRtl, "sha256"), StringComparison.OrdinalIgnoreCase),
                "Backend-emission RTL pin does not match the atomic receipt's published RTL artifact.");
        }

        private static (string? ArtifactId, string Kind) ExpectedAtomicArtifactRole(string pinName) => pinName switch
        {
            "sourceInventory" => ("csharp-hls-source-inventory", "sourceInventory"),
            "capturedSources" => ("csharp-hls-captured-sources", "capturedSources"),
            "sourceClassification" => ("csharp-hls-source-classification", "candidateRunProvenance"),
            "hwir" => (null, "hardwareIr"),
            "designIndex" => ("csharp-hls-design-index", "candidateRunProvenance"),
            "rtl" => (null, "systemVerilog"),
            "rtlLocationMap" => ("csharp-hls-rtl-location-map", "candidateRunProvenance"),
            "backendEmission" => ("csharp-hls-backend-emission-evidence", "candidateRunProvenance"),
            _ => throw new InvalidDataException("Atomic receipt artifact pin has an unsupported role: " + pinName)
        };

        internal static void ValidateHandoffAtomicRtlState(JsonObject handoff, JsonObject atomic)
        {
            Require(S(handoff, "rtlStatus") == S(atomic, "rtlStatus") &&
                S(handoff, "rtlMapping") == S(atomic, "rtlMapping"),
                "Retained handoff RTL status or mapping differs from the atomic receipt.");
        }

        internal static bool IsSupportedAtomicRtlStatus(string? status) => status is "CandidateOnly" or "NotRun" or "Refused";

        // The coordinator visits children before their parent, then the root.
        // Join the exact attestation bytes without asserting external trust.
        private sealed record ObserverNode(string SourceRoot, IReadOnlyList<CSharpHlsSnapshotFileV1> Sources);

        private static List<ObserverNode> VerifyRouteSteps(JsonObject route, JsonArray steps, CSharpHlsSnapshotV1 snapshot)
        {
            List<ObserverNode> nodes = new(steps.Count);
            Require(S(route, "status") == "Ready", "Retained generator route is not ready.");
            string input = Digest(route, "captureSha256");
            string keyId = S(route, "attestationKeyId");
            int index = 0;
            void Match(string? projectId, RoslynGeneratorExecutionAttestationV1? signed,
                string sourceRoot, IReadOnlyList<CSharpHlsSnapshotFileV1> sources)
            {
                if (signed is null) return;
                nodes.Add(new(sourceRoot, sources));
                Require(index < steps.Count, "Missing generator step for an admitted attestation.");
                JsonObject step = Obj(steps[index++]!);
                Require(step.ContainsKey("projectId") && S(step, "projectId", false) == projectId &&
                    Digest(step, "inputCaptureSha256").Equals(input, StringComparison.OrdinalIgnoreCase),
                    "Retained generator project or capture chain mismatch.");
                input = Digest(step, "attachedCaptureSha256");
                string attestationSha = Convert.ToHexString(SHA256.HashData(
                    RoslynGeneratorExecutionAttestationV1Codec.SerializeCanonical(signed)));
                void Pin(string field, string expected) =>
                    Require(Digest(step, field).Equals(expected, StringComparison.OrdinalIgnoreCase),
                        "Retained generator attestation mismatch: " + field);
                Pin("attestationSha256", attestationSha);
                Pin("generatorRequestSha256", signed.RequestDocumentSha256);
                Pin("requestDigest", signed.RequestDigest);
                Pin("inputSnapshotSha256", signed.InputSnapshotSha256);
                Pin("manifestSha256", signed.ManifestSha256);
                Pin("hostBudgetAttestationSha256", signed.HostBudgetAttestationSha256);
                Pin("isolationReceiptSha256", signed.IsolationReceiptSha256);
                Require(signed.KeyId == keyId && signed.GeneratedSourceCount == L(step, "generatedSourceCount"),
                    "Retained generator signing identity or output count mismatch.");
            }
            void Visit(CSharpHlsProjectNodeSnapshotV1 node)
            {
                foreach (var child in node.ProjectReferences) Visit(child);
                Match(node.ProjectId, node.GeneratorAttestation, node.SourceRoot, node.Sources);
            }
            foreach (var node in snapshot.ProjectReferences ?? []) Visit(node);
            Match(null, snapshot.GeneratorAttestation, snapshot.SourceRoot, snapshot.Sources);
            Require(index == steps.Count && input.Equals(Digest(route, "attachedCaptureSha256"), StringComparison.OrdinalIgnoreCase),
                "Retained generator step coverage or final capture mismatch.");
            return nodes;
        }

        private void VerifyZip(byte[] zipBytes, JsonObject route, string routeSha, CSharpHlsSnapshotV1 snapshot)
        {
            using MemoryStream memory = new MemoryStream(zipBytes, false);
            using ZipArchive archive = new ZipArchive(memory, ZipArchiveMode.Read, false);
            Require(archive.Entries.Count is >= 1 and <= 128, "Observation ZIP entry count is out of bounds.");
            JsonArray steps = route["steps"] as JsonArray ?? throw new InvalidDataException("Route steps missing.");
            Require(steps.Count is >= 1 and <= 42, "Observation route step count is out of bounds.");
            var nodes = VerifyRouteSteps(route, steps, snapshot);
            Require(archive.Entries.Count == 1 + (steps.Count * 3), "Observation ZIP contains an unexpected entry count.");
            Require(archive.Entries.Select(e => e.FullName).Distinct(StringComparer.Ordinal).Count() == archive.Entries.Count, "Observation ZIP contains duplicate entry names.");
            long uncompressedTotal = 0;
            HashSet<string> expectedNames = new HashSet<string>(StringComparer.Ordinal) { "bundle.json" };
            for (int i = 0; i < steps.Count; i++)
            {
                JsonObject step = Obj(steps[i]!); string prefix = "nodes/" + i.ToString("D2") + "/";
                Require(S(step, "evidence") == "StructuralOnly" && S(step, "execution") == "NotEstablished", "Generator route evidence classification is not the retained unqualified state.");
                Require(L(step, "generatedSourceCount") == 0 && step["zeroOutputObserved"]?.GetValue<bool>() == true, "Retained route output count/observation state changed.");
                Require(expectedNames.Add(prefix + "generator-request.json") && expectedNames.Add(prefix + "manifest.json") && expectedNames.Add(prefix + "attestation.json"), "Duplicate expected observation path.");
                foreach (string entryName in new[] { prefix + "generator-request.json", prefix + "manifest.json", prefix + "attestation.json" })
                {
                    ZipArchiveEntry entry = archive.GetEntry(entryName) ?? throw new InvalidDataException("Observation ZIP entry missing: " + entryName);
                    Require(entry.Length <= MaxFileBytes, "Observation ZIP entry exceeds size bound.");
                    uncompressedTotal = checked(uncompressedTotal + entry.Length);
                    Require(uncompressedTotal <= MaxTotalBytes, "Observation ZIP uncompressed bytes exceed bound.");
                }
                VerifyObserverDocuments(archive, prefix, step, nodes[i]);
                VerifyEntry(archive, prefix + "attestation.json", S(step, "attestationSha256"));
            }
            ZipArchiveEntry bundleEntry = archive.GetEntry("bundle.json") ?? throw new InvalidDataException("Observation ZIP bundle.json is missing.");
            Require(bundleEntry.Length <= MaxJsonBytes, "Observation ZIP bundle.json exceeds size bound.");
            uncompressedTotal = checked(uncompressedTotal + bundleEntry.Length);
            Require(uncompressedTotal <= MaxTotalBytes, "Observation ZIP uncompressed bytes exceed bound.");
            JsonObject bundle = ParseObject(ReadZipEntry(bundleEntry, MaxJsonBytes), "observation bundle index");
            Require(S(bundle, "schema") == "circuitweave.csharp-hls-generator-observation-bundle/v1", "Unsupported observation bundle index schema.");
            Require(S(bundle, "routeReceiptSha256").Equals(routeSha, StringComparison.OrdinalIgnoreCase), "Observation bundle route identity mismatch.");
            JsonArray bundleSteps = bundle["steps"] as JsonArray ?? throw new InvalidDataException("Observation bundle steps missing.");
            Require(bundleSteps.Count == steps.Count, "Observation bundle step count differs from route receipt.");
            for (int i = 0; i < steps.Count; i++)
            {
                JsonObject routeStep = Obj(steps[i]!); JsonObject bundleStep = Obj(bundleSteps[i]!); JsonObject files = Obj(bundleStep["files"]!);
                Require(bundleStep.ContainsKey("projectId") && S(bundleStep, "projectId", false) == S(routeStep, "projectId", false) &&
                    Digest(bundleStep, "requestDigest").Equals(Digest(routeStep, "requestDigest"), StringComparison.OrdinalIgnoreCase) &&
                    Digest(bundleStep, "inputSnapshotSha256").Equals(Digest(routeStep, "inputSnapshotSha256"), StringComparison.OrdinalIgnoreCase) &&
                    L(bundleStep, "generatedSourceCount") == 0 && bundleStep["zeroOutputObserved"]?.GetValue<bool>() == true,
                    "Observation bundle project, generator input or output observation mismatch.");
                Require(L(bundleStep, "index") == i && S(bundleStep, "generatorRequestSha256").Equals(S(routeStep, "generatorRequestSha256"), StringComparison.OrdinalIgnoreCase) && S(bundleStep, "manifestSha256").Equals(S(routeStep, "manifestSha256"), StringComparison.OrdinalIgnoreCase) && S(bundleStep, "attestationSha256").Equals(S(routeStep, "attestationSha256"), StringComparison.OrdinalIgnoreCase), "Observation bundle step identity mismatch.");
                Require(S(bundleStep, "inputCaptureSha256").Equals(S(routeStep, "inputCaptureSha256"), StringComparison.OrdinalIgnoreCase) && S(bundleStep, "attachedCaptureSha256").Equals(S(routeStep, "attachedCaptureSha256"), StringComparison.OrdinalIgnoreCase), "Observation bundle capture identity mismatch.");
                JsonObject requestFile = Obj(files["generatorRequest"]!); JsonObject manifestFile = Obj(files["manifest"]!); JsonObject attestationFile = Obj(files["attestation"]!);
                ZipArchiveEntry requestEntry = archive.GetEntry($"nodes/{i:D2}/generator-request.json")!;
                ZipArchiveEntry manifestEntry = archive.GetEntry($"nodes/{i:D2}/manifest.json")!;
                ZipArchiveEntry attestationEntry = archive.GetEntry($"nodes/{i:D2}/attestation.json")!;
                Require(S(requestFile, "path") == requestEntry.FullName && L(requestFile, "byteLength") == requestEntry.Length && S(requestFile, "sha256").Equals(S(routeStep, "generatorRequestSha256"), StringComparison.OrdinalIgnoreCase), "Observation bundle request file pin mismatch.");
                Require(S(manifestFile, "path") == manifestEntry.FullName && L(manifestFile, "byteLength") == manifestEntry.Length && S(manifestFile, "sha256").Equals(S(routeStep, "manifestSha256"), StringComparison.OrdinalIgnoreCase), "Observation bundle manifest file pin mismatch.");
                Require(S(attestationFile, "path") == attestationEntry.FullName && L(attestationFile, "byteLength") == attestationEntry.Length && S(attestationFile, "sha256").Equals(S(routeStep, "attestationSha256"), StringComparison.OrdinalIgnoreCase), "Observation bundle attestation file pin mismatch.");
            }
            Require(expectedNames.SetEquals(archive.Entries.Select(e => e.FullName)), "Observation ZIP entries do not match the bounded bundle layout.");
            _checks.Add(new { id = "observation-zip-route-step-pins", status = "Verified" });
        }

        // This handoff only permits zero outputs, so the captured sources are
        // exactly the observer inputs. No compiler or generator is run on replay.
        private static void VerifyObserverDocuments(ZipArchive archive, string prefix, JsonObject step, ObserverNode node)
        {
            byte[] raw = ReadZipEntry(archive.GetEntry(prefix + "generator-request.json")!, MaxFileBytes);
            string pin = Digest(step, "generatorRequestSha256").ToLowerInvariant();
            Utf8JsonReader reader = new(raw);
            Require(reader.Read() && reader.TokenType == JsonTokenType.StartObject &&
                reader.Read() && reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals("schema") &&
                reader.Read() && reader.TokenType == JsonTokenType.String, "Missing generator request schema.");
            RoslynGeneratorSandboxRequest request = reader.GetString() switch
            {
                RoslynGeneratorSandboxRequestJsonV1.Schema => RoslynGeneratorSandboxRequestJsonV1.Read(raw, pin),
                RoslynGeneratorSandboxRequestJsonV2.Schema => RoslynGeneratorSandboxRequestJsonV2.Read(raw, pin),
                _ => throw new InvalidDataException("Unsupported retained generator request schema.")
            };
            Require(request.RequestDigest.Equals(Digest(step, "requestDigest"), StringComparison.OrdinalIgnoreCase),
                "Retained sandbox request digest differs from the route.");
            CSharpHlsGeneratedSourceManifestV1.ValidateObserverSources(node.Sources, node.SourceRoot, request);
            var manifest = CSharpHlsGeneratedSourceManifestV1.Read(
                ReadZipEntry(archive.GetEntry(prefix + "manifest.json")!, CSharpHlsGeneratedSourceManifestV1.MaxManifestBytes),
                Digest(step, "manifestSha256").ToLowerInvariant(), Digest(step, "inputSnapshotSha256").ToLowerInvariant(), request);
            Require(manifest.Sources.Count == 0, "Retained generator manifest contains unexpected outputs.");
        }

        private static byte[] ReadZipEntry(ZipArchiveEntry entry, int limit)
        {
            if (entry.Length < 0 || entry.Length > limit) throw new InvalidDataException("Observation ZIP entry exceeds bounded read.");
            using Stream input = entry.Open(); using MemoryStream output = new MemoryStream(checked((int)entry.Length));
            byte[] buffer = new byte[81920]; int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (output.Length + read > entry.Length) throw new InvalidDataException("Observation ZIP entry exceeds bounded read.");
                output.Write(buffer, 0, read);
            }
            if (output.Length != entry.Length) throw new InvalidDataException("Observation ZIP entry length differs from its declared length.");
            return output.ToArray();
        }

        private void VerifyEntry(ZipArchive zip, string name, string expected)
        {
            ZipArchiveEntry entry = zip.GetEntry(name) ?? throw new InvalidDataException("Observation ZIP entry missing: " + name);
            Require(entry.Length <= MaxFileBytes, "Observation ZIP entry exceeds size bound.");
            using Stream s = entry.Open(); using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[81920]; long bytes = 0; int read;
            while ((read = s.Read(buffer, 0, buffer.Length)) != 0)
            {
                bytes = checked(bytes + read);
                Require(bytes <= MaxFileBytes, "Observation ZIP entry exceeds size bound: " + name);
                sha.AppendData(buffer, 0, read);
            }
            Require(bytes == entry.Length, "Observation ZIP entry actual length differs from its declaration: " + name);
            Require(Convert.ToHexString(sha.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase), "Observation ZIP entry SHA mismatch: " + name);
        }

        private JsonObject ReadPin(JsonNode pin, string label, int limit)
        {
            byte[] bytes = ReadPinBytes(pin, label, limit);
            return ParseObject(bytes, label);
        }

        private byte[] ReadPinBytes(JsonNode pin, string label, int limit)
        {
            JsonObject p = Obj(pin); byte[] bytes = ReadRelative(S(p, "path"), limit);
            Require(bytes.LongLength == L(p, "byteLength") && Hash(bytes).Equals(Digest(p, "sha256"), StringComparison.OrdinalIgnoreCase), label + " length/SHA mismatch.");
            return bytes;
        }

        private byte[] ReadRelative(string relative, int limit)
        {
            string safe = SafeRelative(relative); string full = Path.GetFullPath(Path.Combine(_root, safe.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(_root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Reference escaped handoff root.");
            RejectPathComponents(full);
            if (!_cache.TryGetValue(full, out byte[]? bytes))
            {
                bytes = ReadAbsolute(full, limit); _cache.Add(full, bytes);
            }
            if (bytes.Length > limit) throw new IOException("Referenced file exceeds per-file bound.");
            return bytes;
        }

        private byte[] ReadAbsolute(string full, int limit)
        {
            RejectPathComponents(full);
            FileInfo info = new FileInfo(full);
            if (!info.Exists || info.Length < 0 || info.Length > limit || info.Length > MaxFileBytes) throw new IOException("File missing or exceeds bounded read: " + Path.GetFileName(full));
            if (++_files > MaxFiles) throw new IOException("File count exceeds bound.");
            _total = checked(_total + info.Length); if (_total > MaxTotalBytes) throw new IOException("Total byte budget exceeded.");
            using FileStream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != info.Length) throw new IOException("File changed during read.");
            byte[] bytes = new byte[checked((int)info.Length)]; stream.ReadExactly(bytes); return bytes;
        }

        private void RejectPathComponents(string full)
        {
            string? current = Path.GetPathRoot(full); if (current is null) throw new IOException("Invalid absolute path.");
            foreach (string part in full[ current.Length.. ].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse path refused.");
            }
        }

        private static string SafeRelative(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value) || value.Contains('\\') || value.Contains(':')) throw new IOException("Unsafe relative file reference.");
            string[] parts = value.Split('/'); if (parts.Any(p => p.Length == 0 || p is "." or "..")) throw new IOException("Unsafe relative file reference.");
            return string.Join('/', parts);
        }

        private JsonObject ParseObject(byte[] bytes, string label)
        {
            return ParseObjectForSchema(bytes, label, _strictV3);
        }
        internal static JsonObject ParseObjectForSchema(byte[] bytes, string label, bool strictV3)
        {
            if (strictV3) RejectDuplicateProperties(bytes, label);
            return JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException(label + " is not a JSON object.");
        }
        private static bool DeclaresV3Handoff(byte[] bytes)
        {
            using JsonDocument document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
                if (property.NameEquals("schema") && property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() == "circuitweave.studio.csharp-hls-retained-live-handoff/v3") return true;
            return false;
        }
        private static void RejectDuplicateProperties(byte[] bytes, string label)
        {
            using JsonDocument document = JsonDocument.Parse(bytes);
            Check(document.RootElement, label);
            static void Check(JsonElement element, string path)
            {
                if (element.ValueKind == JsonValueKind.Object)
                {
                    HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                    foreach (JsonProperty property in element.EnumerateObject())
                    {
                        if (!names.Add(property.Name)) throw new InvalidDataException($"Duplicate JSON property in {path}: {property.Name}");
                        Check(property.Value, path + "." + property.Name);
                    }
                }
                else if (element.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement item in element.EnumerateArray()) Check(item, path + "[]");
            }
        }
        private static void RequireOnlyProperties(JsonObject value, string label, params string[] allowed)
        {
            HashSet<string> set = new HashSet<string>(allowed, StringComparer.Ordinal);
            foreach (KeyValuePair<string, JsonNode?> property in value)
                Require(set.Contains(property.Key), $"Unknown property in {label}: {property.Key}");
        }
        private static JsonObject Obj(JsonNode n) => n as JsonObject ?? throw new InvalidDataException("Expected JSON object.");
        private static string S(JsonObject o, string key, bool required = true) => o[key]?.GetValue<string>() ?? (required ? throw new InvalidDataException("Missing string " + key) : null)!;
        private static string Digest(JsonObject o, string key) { string x = S(o, key); if (x.Length != 64 || !x.All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid SHA-256 " + key); return x; }
        private static string PinSha(JsonNode pin) => Digest(Obj(pin), "sha256");
        private static long L(JsonObject o, string key) => o[key]?.GetValue<long>() ?? throw new InvalidDataException("Missing integer " + key);
        private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    }
}
