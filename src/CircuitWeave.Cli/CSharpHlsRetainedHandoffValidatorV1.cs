using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CircuitWeave.Cli;

/// <summary>Validates a retained Studio handoff as a bounded replay, without asserting external trust.</summary>
internal static class CSharpHlsRetainedHandoffValidatorV1
{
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
            var validator = new Validator(handoffPath);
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
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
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

    private sealed class Validator
    {
        private readonly string _handoffPath;
        private readonly string _root;
        private long _total;
        private int _files;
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
            JsonObject h = ParseObject(handoffBytes, "retained handoff");
            Require(S(h, "schema") == "circuitweave.studio.csharp-hls-retained-live-handoff/v2", "Unsupported retained handoff schema.");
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
            JsonObject responseReceipt = Obj(response["receipt"]!);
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
            _ = attached;

            JsonObject bundlePin = Obj(h["generatorObservationBundle"]!);
            byte[] zip = ReadPinBytes(bundlePin, "observation bundle", MaxFileBytes);
            VerifyZip(zip, route, routeSha);
            ValidatePublication(Obj(h["publication"]!), route, req, capture, image, source, atomicSha, responseCanonicalHwir);

            return new JsonObject
            {
                ["schema"] = "circuitweave.core.retained-handoff-validation/v1",
                ["status"] = "VerifiedBoundedReplay", ["qualification"] = "CandidateOnly",
                ["authenticatedExternalTrust"] = false,
                ["identities"] = new JsonObject { ["requestSha256"] = req, ["captureSha256"] = capture, ["producerImageSha256"] = image, ["producerSourceSnapshotSha256"] = source, ["routeReceiptSha256"] = routeSha },
                ["checks"] = JsonSerializer.SerializeToNode(_checks),
                ["limits"] = new JsonObject { ["filesRead"] = _files, ["bytesRead"] = _total, ["maxFiles"] = MaxFiles, ["maxTotalBytes"] = MaxTotalBytes },
                ["freshCapture"] = "NotRun", ["studioLoader"] = "EvidenceUnavailable", ["targetQualification"] = "NotEstablished",
                ["evidenceUnavailable"] = new JsonArray("original source capture bytes", "semantic-context bytes", "producer compiler source-snapshot bytes", "Studio loader receipt", "host-budget attestation bytes")
            };
        }

        private void ValidatePublication(JsonObject publication, JsonObject route, string req, string capture, string image, string source, string atomicSha, string responseCanonicalHwir)
        {
            JsonArray rows = publication["files"] as JsonArray ?? throw new InvalidDataException("Publication files missing.");
            Require(rows.Count <= MaxFiles, "Publication file count exceeds bound.");
            long total = 0;
            var byPath = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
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
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonNode? item in artifacts)
            {
                JsonObject artifact = Obj(item!); string id = S(artifact, "id"); Require(ids.Add(id), "Duplicate manifest artifact id.");
                string path = "publication/" + SafeRelative(S(artifact, "relativePath"));
                Require(byPath.TryGetValue(path, out byte[]? content), "Manifest artifact is absent from publication rows: " + id);
                Require(content!.LongLength == L(artifact, "byteLength") && Hash(content).Equals(S(artifact, "sha256"), StringComparison.OrdinalIgnoreCase), "Manifest artifact pin mismatch: " + id);
            }
            JsonObject atomicArtifact = artifacts.Select(n => Obj(n!)).Single(a => S(a, "id") == "csharp-hls-atomic-receipt");
            Require(S(atomicArtifact, "sha256").Equals(atomicSha, StringComparison.OrdinalIgnoreCase), "Atomic receipt SHA pin mismatch.");
            string atomicPath = "publication/" + SafeRelative(S(atomicArtifact, "relativePath"));
            JsonObject atomic = ParseObject(byPath[atomicPath], "atomic receipt");
            Require(S(atomic, "status") == "CandidateOnly" && S(atomic, "verificationStatus") == "NotRun" && S(atomic, "rtlMapping") == "Unmapped", "Atomic receipt qualification changed.");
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
            Require(S(route, "finalHlsRequestSha256").Equals(req, StringComparison.OrdinalIgnoreCase), "Publication request does not join route receipt.");
            _checks.Add(new { id = "publication-manifest-and-artifact-pins", status = "Verified", canonicalHwirSha256 = canonicalHwir, previewSha256 = previewSha });
        }

        private void VerifyZip(byte[] zipBytes, JsonObject route, string routeSha)
        {
            using var memory = new MemoryStream(zipBytes, false);
            using var archive = new ZipArchive(memory, ZipArchiveMode.Read, false);
            Require(archive.Entries.Count is >= 1 and <= 128, "Observation ZIP entry count is out of bounds.");
            JsonArray steps = route["steps"] as JsonArray ?? throw new InvalidDataException("Route steps missing.");
            Require(steps.Count is >= 1 and <= 42, "Observation route step count is out of bounds.");
            Require(archive.Entries.Count == 1 + (steps.Count * 3), "Observation ZIP contains an unexpected entry count.");
            Require(archive.Entries.Select(e => e.FullName).Distinct(StringComparer.Ordinal).Count() == archive.Entries.Count, "Observation ZIP contains duplicate entry names.");
            long uncompressedTotal = 0;
            var expectedNames = new HashSet<string>(StringComparer.Ordinal) { "bundle.json" };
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
                VerifyEntry(archive, prefix + "generator-request.json", S(step, "generatorRequestSha256"));
                VerifyEntry(archive, prefix + "manifest.json", S(step, "manifestSha256"));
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

        private static byte[] ReadZipEntry(ZipArchiveEntry entry, int limit)
        {
            if (entry.Length < 0 || entry.Length > limit) throw new InvalidDataException("Observation ZIP entry exceeds bounded read.");
            using Stream input = entry.Open(); using var output = new MemoryStream(checked((int)entry.Length));
            byte[] buffer = new byte[81920]; int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (output.Length + read > limit) throw new InvalidDataException("Observation ZIP entry exceeds bounded read.");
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
            var info = new FileInfo(full);
            if (!info.Exists || info.Length < 0 || info.Length > limit || info.Length > MaxFileBytes) throw new IOException("File missing or exceeds bounded read: " + Path.GetFileName(full));
            if (++_files > MaxFiles) throw new IOException("File count exceeds bound.");
            _total = checked(_total + info.Length); if (_total > MaxTotalBytes) throw new IOException("Total byte budget exceeded.");
            using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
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

        private static JsonObject ParseObject(byte[] bytes, string label) => JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException(label + " is not a JSON object.");
        private static JsonObject Obj(JsonNode n) => n as JsonObject ?? throw new InvalidDataException("Expected JSON object.");
        private static string S(JsonObject o, string key, bool required = true) => o[key]?.GetValue<string>() ?? (required ? throw new InvalidDataException("Missing string " + key) : null)!;
        private static string Digest(JsonObject o, string key) { string x = S(o, key); if (x.Length != 64 || !x.All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid SHA-256 " + key); return x; }
        private static string PinSha(JsonNode pin) => Digest(Obj(pin), "sha256");
        private static long L(JsonObject o, string key) => o[key]?.GetValue<long>() ?? throw new InvalidDataException("Missing integer " + key);
        private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    }
}
