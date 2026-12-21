using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization.Publishing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Cli;

/// <summary>Attaches independently produced, candidate-only source→HWIR→RTL evidence to a new publication copy.</summary>
internal static class CSharpHlsAttachRtlLineageCommand
{
    private const string EvidenceSchemaV1 = "circuitweave.csharp-hls-source-hwir-rtl-evidence/v1";
    private const string EvidenceSchemaV2 = "circuitweave.csharp-hls-source-hwir-rtl-evidence/v2";
    private const string EvidenceSchemaV3 = "circuitweave.csharp-hls-source-hwir-rtl-evidence/v3";
    private const string EvidenceIdV1 = "csharp-hls-source-hwir-rtl-evidence";
    private const string EvidenceIdV2 = "csharp-hls-source-hwir-rtl-evidence-v2";
    private const string OriginalIndexId = "csharp-hls-source-hwir-design-index";
    private const string OriginalIndexFile = "csharp-hls-source-hwir-design-index.v3.json";
    private const string EvidenceFileV1 = "csharp-hls-source-hwir-rtl-evidence.v1.json";
    private const string EvidenceFileV2 = "csharp-hls-source-hwir-rtl-evidence.v2.json";
    private const string EvidenceFileV3 = "csharp-hls-source-hwir-rtl-evidence.v3.json";
    private const string PublicationEvidenceSchema = "circuitweave.csharp-hls-publication-evidence/v4";
    private const string AtomicSchema = "circuitweave.csharp-hls-atomic-receipt/v6";
    private const int MaxManifestBytes = 4 * 1024 * 1024;
    private const int MaxArtifactBytes = 32 * 1024 * 1024;
    private const int MaxEvidenceBytes = 512 * 1024;
    private const int MaxManifestArtifacts = 256;
    private const int MaxSnapshotArtifacts = 320;
    private const long MaxSnapshotArtifactBytes = 128L * 1024 * 1024;
    private const long MaxProofArtifactBytes = 32L * 1024 * 1024;

    public static int Run(string[] args)
    {
        try
        {
            if (args.Length < 8 || (args.Length - 8) % 2 != 0 || args[0] != "csharp-hls" || args[1] != "attach-rtl-lineage" ||
                args[2] != "--publication" || args[4] != "--evidence" || args[6] != "--output")
                throw new InvalidDataException("Usage: csharp-hls attach-rtl-lineage --publication <studio.project.json> --evidence <verified JSON> --output <new publication directory> [--verifier-attestation-public-key <pem> --verifier-attestation-public-key-sha256 <sha256> --verifier-attestation-key-id <id>]");

            Dictionary<string, string> optional = new(StringComparer.Ordinal);
            for (int i = 8; i < args.Length; i += 2)
                if (args[i] is not ("--verifier-attestation-public-key" or "--verifier-attestation-public-key-sha256" or "--verifier-attestation-key-id") ||
                    !optional.TryAdd(args[i], args[i + 1]))
                    throw new InvalidDataException("Unknown or duplicate verifier trust option.");
            string[] trustNames = ["--verifier-attestation-public-key", "--verifier-attestation-public-key-sha256", "--verifier-attestation-key-id"];
            bool anyTrust = trustNames.Any(optional.ContainsKey), allTrust = trustNames.All(optional.ContainsKey);
            if (anyTrust != allTrust) throw new InvalidDataException("Verifier attestation trust options must be supplied as a complete group.");

            string manifestPath = Path.GetFullPath(args[3]);
            string sourceRoot = Path.GetDirectoryName(manifestPath)!;
            string outputRoot = Path.GetFullPath(args[7]);
            if (!File.Exists(manifestPath) || !Directory.Exists(sourceRoot)) throw new InvalidDataException("Publication manifest is missing.");
            if (Directory.Exists(outputRoot) || File.Exists(outputRoot)) throw new InvalidDataException("Output destination already exists; refusing to write.");
            if (string.Equals(outputRoot, sourceRoot, StringComparison.OrdinalIgnoreCase) ||
                IsWithin(outputRoot, sourceRoot) || IsWithin(sourceRoot, outputRoot)) throw new InvalidDataException("Input and output publication directories must not overlap.");
            RejectLinkedAncestors(sourceRoot);
            RejectLinkedAncestors(Path.GetDirectoryName(outputRoot)!);

            byte[] manifestBytes = ReadBounded(manifestPath, MaxManifestBytes);
            JsonObject manifest = ParseObject(manifestBytes, "Studio manifest");
            if (GetString(manifest, "schemaVersion") != "cwstudio.project/v1") throw new InvalidDataException("Input is not a Studio project manifest.");
            JsonArray artifactRows = manifest["artifacts"] as JsonArray ?? throw new InvalidDataException("Manifest artifact list is missing.");
            Dictionary<string, Artifact> artifacts = ReadArtifacts(sourceRoot, artifactRows);
            Artifact Get(string id) => artifacts.TryGetValue(id, out Artifact? a) ? a : throw new InvalidDataException("Required publication artifact is missing: " + id);
            Artifact receiptArtifact = Get("csharp-hls-atomic-receipt");
            JsonObject receipt = ParseObject(receiptArtifact.Bytes, "atomic receipt");
            if (GetString(receipt, "schema") != "circuitweave.csharp-hls-atomic-receipt/v5" ||
                GetString(receipt, "status") != "CandidateOnly" || GetString(receipt, "verificationStatus") != "NotRun" ||
                GetString(receipt, "rtlMapping") != "Unmapped")
                throw new InvalidDataException("Only an unmapped, candidate-only atomic receipt v5 can be extended.");
            Artifact publicationArtifact = Get("csharp-hls-publication-evidence");
            JsonObject publicationEvidence = ParseObject(publicationArtifact.Bytes, "publication evidence");
            if (GetString(publicationEvidence, "schema") != "circuitweave.csharp-hls-publication-evidence/v3" ||
                GetString(publicationEvidence, "status") != "CandidateOnly" || GetString(publicationEvidence, "verificationStatus") != "NotRun" ||
                GetString(publicationEvidence, "rtlMapping") != "Unmapped")
                throw new InvalidDataException("Only publication evidence v3 with Unmapped RTL lineage can be extended.");

            byte[] evidenceBytes = ReadBounded(Path.GetFullPath(args[5]), MaxEvidenceBytes);
            JsonObject evidence = ParseObject(evidenceBytes, "lineage evidence");
            ValidateEvidence(evidence);
            string evidenceSchema = GetString(evidence, "schema");
            bool signedVerifierEvidence = evidenceSchema == EvidenceSchemaV3;
            bool exhaustiveFiniteDomainEvidence = evidenceSchema is EvidenceSchemaV2 or EvidenceSchemaV3;
            if (!signedVerifierEvidence || !allTrust)
                throw new InvalidDataException("CWHLS2003: new lineage mappings require evidence v3 and an externally pinned independent-verifier key; unsigned v1/v2 evidence cannot create a mapping.");
            string evidenceId = evidenceSchema switch { EvidenceSchemaV3 => "csharp-hls-source-hwir-rtl-evidence-v3", EvidenceSchemaV2 => EvidenceIdV2, _ => EvidenceIdV1 };
            string evidenceFile = evidenceSchema switch { EvidenceSchemaV3 => EvidenceFileV3, EvidenceSchemaV2 => EvidenceFileV2, _ => EvidenceFileV1 };
            List<Artifact> proofArtifacts = ReadProofArtifacts(Path.GetDirectoryName(Path.GetFullPath(args[5]))!, evidence);
            ValidateProofArtifactBindings(evidence, proofArtifacts);
            JsonObject selectedRoot = ValidatePinsAndSelectRoot(evidence, receipt, publicationEvidence, Get);
            Artifact? verifierAttestationArtifact = signedVerifierEvidence
                ? VerifyAndReadVerifierAttestation(evidence, receipt, optional[trustNames[0]], optional[trustNames[1]], optional[trustNames[2]])
                : null;
            ValidateRtlEndpoints(evidence, Get);
            byte[] oldIndexBytes = Get("csharp-hls-design-index").Bytes;
            if (GetString(evidence["hwir"] as JsonObject ?? throw new InvalidDataException("HWIR evidence is missing."), "sourceMappingArtifactId") != "csharp-hls-design-index" ||
                GetString(evidence["hwir"]!.AsObject(), "sourceMappingSha256") != Sha(oldIndexBytes))
                throw new InvalidDataException("Evidence source mapping pin does not identify the original v5 design index.");

            JsonObject newIndex = ParseObject(oldIndexBytes, "design index");
            JsonObject newMap = ParseObject(Get("csharp-hls-rtl-location-map").Bytes, "RTL location map");
            ApplyMapping(evidence, selectedRoot, newIndex, newMap, Get);
            byte[] newIndexBytes = CanonicalJson(newIndex);
            byte[] newMapBytes = CanonicalJson(newMap);
            string newIndexSha = Sha(newIndexBytes);
            string mapSha = Sha(newMapBytes);
            string evidenceSha = Sha(evidenceBytes);

            JsonObject evidencePin = new() { ["artifactId"] = evidenceId, ["sha256"] = evidenceSha };
            publicationEvidence["schema"] = PublicationEvidenceSchema;
            publicationEvidence["rtlMapping"] = "ExactLocationCandidate";
            publicationEvidence["sourceHwirRtlEvidence"] = evidencePin.DeepClone();
            publicationEvidence["designIndex"]!["sha256"] = newIndexSha;
            publicationEvidence["rtlLocationMap"]!["sha256"] = mapSha;
            byte[] publicationV4Bytes = CanonicalJson(publicationEvidence);
            string publicationV4Sha = Sha(publicationV4Bytes);

            receipt["schema"] = AtomicSchema;
            receipt["rtlMapping"] = "ExactLocationCandidate";
            receipt["sourceHwirRtlEvidence"] = evidencePin.DeepClone();
            receipt["designIndex"]!["sha256"] = newIndexSha;
            receipt["rtlLocationMap"]!["sha256"] = mapSha;
            byte[] receiptV6Bytes = CanonicalJson(receipt);
            string receiptV6Sha = Sha(receiptV6Bytes);

            // Build immutable payload set and new content-addressed snapshot before creating output.
            artifacts["csharp-hls-design-index"] = Get("csharp-hls-design-index") with { Bytes = newIndexBytes };
            artifacts["csharp-hls-rtl-location-map"] = Get("csharp-hls-rtl-location-map") with { Bytes = newMapBytes };
            artifacts["csharp-hls-publication-evidence"] = publicationArtifact with { FileName = "csharp-hls-publication-evidence.v4.json", Bytes = publicationV4Bytes };
            artifacts["csharp-hls-atomic-receipt"] = receiptArtifact with { FileName = "csharp-hls-atomic-receipt.v6.json", Bytes = receiptV6Bytes };
            artifacts[evidenceId] = new(evidenceId, "candidateRunProvenance", evidenceFile, evidence, evidenceBytes);
            artifacts[OriginalIndexId] = new(OriginalIndexId, "candidateRunProvenance", OriginalIndexFile,
                ParseObject(oldIndexBytes, "original design index"), oldIndexBytes);
            artifacts["csharp-hls-publication-evidence-v3"] = new("csharp-hls-publication-evidence-v3", "candidateRunProvenance",
                "csharp-hls-publication-evidence.v3.json", publicationEvidence, publicationArtifact.Bytes);
            artifacts["csharp-hls-atomic-receipt-v5"] = new("csharp-hls-atomic-receipt-v5", "candidateRunProvenance",
                "csharp-hls-atomic-receipt.v5.json", receipt, receiptArtifact.Bytes);
            foreach (Artifact proofArtifact in proofArtifacts)
                artifacts.Add(proofArtifact.Id, proofArtifact);
            if (verifierAttestationArtifact is not null)
                artifacts.Add(verifierAttestationArtifact.Id, verifierAttestationArtifact);

            ValidateSnapshotArtifactSet(artifacts);

            byte[] snapshotPayload = BuildSnapshotPayload(artifacts, out string snapshotDigest);
            JsonArray updatedRows = new();
            foreach (Artifact a in artifacts.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                JsonObject row = FindManifestArtifact(artifactRows, a.Id)?.DeepClone().AsObject() ?? new JsonObject();
                row["id"] = a.Id;
                row["kind"] = a.Kind;
                row["relativePath"] = "snapshots/" + snapshotDigest + "/" + a.FileName;
                row["sha256"] = Sha(a.Bytes);
                row["byteLength"] = a.Bytes.LongLength;
                row["mediaType"] = a.Id is EvidenceIdV1 or EvidenceIdV2 or "csharp-hls-source-hwir-rtl-evidence-v3" or "csharp-hls-independent-verifier-attestation" || a.Id.StartsWith("csharp-hls-atomic-receipt", StringComparison.Ordinal) ||
                    a.Id.StartsWith("csharp-hls-publication-evidence", StringComparison.Ordinal) ? "application/json" :
                    FindManifestArtifact(artifactRows, a.Id)?["mediaType"]?.GetValue<string>() ?? "application/json";
                updatedRows.Add(row);
            }
            manifest["artifacts"] = updatedRows;
            byte[] newManifestBytes = CanonicalJson(manifest);
            if (newManifestBytes.Length > MaxManifestBytes) throw new InvalidDataException("Updated manifest exceeds its bounded size.");
            string outputParent = Path.GetDirectoryName(outputRoot)!;
            Directory.CreateDirectory(outputParent);
            string stagingRoot = Path.Combine(outputParent,
                "." + Path.GetFileName(outputRoot) + ".staging-" + Guid.NewGuid().ToString("N"));
            using var witness = PublicationDirectoryWitness.CreateNew(stagingRoot);
            string snapshotsPath = Path.Combine(stagingRoot, "snapshots", snapshotDigest);
            Directory.CreateDirectory(snapshotsPath);
            RejectLinkedAncestors(snapshotsPath);
            static void WriteNew(string path, byte[] bytes)
            {
                using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            foreach (Artifact a in artifacts.Values)
                WriteNew(Path.Combine(snapshotsPath, a.FileName), a.Bytes);
            WriteNew(Path.Combine(stagingRoot, "studio.project.json"), newManifestBytes);
            // A same-volume directory rename makes the complete publication visible at once.
            // If another writer wins the destination race, Move fails and the target is untouched.
            RejectLinkedAncestors(stagingRoot);
            witness.RequireSource(stagingRoot);
            ConfirmInstalledAttachment(stagingRoot, newManifestBytes, snapshotDigest, artifacts, CancellationToken.None);
            try { witness.MoveTo(outputRoot); }
            catch (Exception moveError) when (witness.MoveAttempted && moveError is IOException or UnauthorizedAccessException)
            {
                // A filesystem can install the directory and lose the acknowledgement.
                // Retry transient reads only. The original directory must remain identifiable.
                using CancellationTokenSource recovery = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                try
                {
                    for (int delay = 50; ; delay *= 3)
                    {
                        recovery.Token.ThrowIfCancellationRequested();
                        try
                        {
                            RejectLinkedAncestors(outputRoot);
                            using var installed = witness.HoldInstalled(outputRoot);
                            ConfirmInstalledAttachment(outputRoot, newManifestBytes, snapshotDigest, artifacts, recovery.Token);
                            witness.HoldInstalled(outputRoot)?.Dispose();
                            recovery.Token.ThrowIfCancellationRequested();
                            break;
                        }
                        catch (IOException unavailable) when (delay <= 450 &&
                            unavailable is not (FileNotFoundException or DirectoryNotFoundException or
                                EndOfStreamException or PathTooLongException))
                        {
                            if (recovery.Token.WaitHandle.WaitOne(delay))
                                recovery.Token.ThrowIfCancellationRequested();
                        }
                    }
                }
                catch (Exception readError) when (readError is IOException or InvalidDataException or
                    UnauthorizedAccessException or OperationCanceledException or ArgumentException)
                {
                    throw new CompilerPublicationUnconfirmedException(Sha(newManifestBytes), null,
                        new AggregateException(moveError, readError));
                }
            }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "CandidateOnly", code = "CWHLS0000", publication = Path.Combine(outputRoot, "studio.project.json"),
                studioSnapshot = snapshotDigest,
                publicationEvidence = new { schema = PublicationEvidenceSchema, artifactId = "csharp-hls-publication-evidence", sha256 = publicationV4Sha },
                atomicReceipt = new { schema = AtomicSchema, artifactId = "csharp-hls-atomic-receipt", sha256 = receiptV6Sha },
                rtl = new { mapping = "ExactLocationCandidate" }, verification = new { status = "NotRun", independentlyVerified = false },
                externalVerifierAttestation = new { validated = signedVerifierEvidence, artifactId = verifierAttestationArtifact?.Id }
            }));
            _ = snapshotPayload;
            return 0;
        }
        catch (CompilerPublicationUnconfirmedException error)
        {
            Console.Error.WriteLine(CSharpHlsPublicationService.UnconfirmedResponse(error).Payload);
            return 2;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or FormatException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2003", message = ex.Message }));
            return 2;
        }
    }

    private sealed record Artifact(string Id, string Kind, string FileName, JsonObject Json, byte[] Bytes);

    private static void ConfirmInstalledAttachment(string root, byte[] manifest, string snapshot,
        Dictionary<string, Artifact> artifacts, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RejectLinkedAncestors(root);
        string pointer = Path.Combine(root, "studio.project.json");
        string snapshots = Path.Combine(root, "snapshots");
        string folder = Path.Combine(snapshots, snapshot);
        RejectLinkedAncestors(folder);
        if (!Directory.Exists(folder) ||
            !MatchesEntries(root, ["studio.project.json", "snapshots"], token) ||
            !MatchesEntries(snapshots, [snapshot], token) ||
            !MatchesEntries(folder, artifacts.Values.Select(a => a.FileName), token))
            throw new InvalidDataException("Installed attachment directory differs from the proposed dataset.");

        string manifestPin = Sha(manifest);
        byte[] observed = CSharpHlsOpenRamVariantsCommand.ReadPinned(pointer, manifestPin, MaxManifestBytes, token);
        if (!observed.AsSpan().SequenceEqual(manifest))
            throw new InvalidDataException("Installed attachment manifest differs from the proposal.");
        foreach (Artifact artifact in artifacts.Values)
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = CSharpHlsOpenRamVariantsCommand.ReadPinned(Path.Combine(folder, artifact.FileName),
                Sha(artifact.Bytes), MaxArtifactBytes, token);
            if (!bytes.AsSpan().SequenceEqual(artifact.Bytes))
                throw new InvalidDataException("Installed attachment artifact differs from the proposal.");
        }
        token.ThrowIfCancellationRequested();
        _ = CSharpHlsOpenRamVariantsCommand.ReadPinned(pointer, manifestPin, MaxManifestBytes, token);
    }

    private static bool MatchesEntries(string directory, IEnumerable<string> expected, CancellationToken token)
    {
        HashSet<string> remaining = expected.ToHashSet(StringComparer.Ordinal);
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            token.ThrowIfCancellationRequested();
            if (!remaining.Remove(Path.GetFileName(entry)) ||
                (File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) return false;
        }
        return remaining.Count == 0;
    }

    internal static bool IsBoundedArtifactTotal(long currentBytes, long nextBytes, long maxBytes) =>
        currentBytes >= 0 && nextBytes >= 0 && maxBytes >= 0 && currentBytes <= maxBytes && nextBytes <= maxBytes - currentBytes;

    private static void ValidateSnapshotArtifactSet(Dictionary<string, Artifact> artifacts)
    {
        if (artifacts.Count is < 1 or > MaxSnapshotArtifacts)
            throw new InvalidDataException("Snapshot artifact count exceeds its bound.");
        long totalBytes = 0;
        HashSet<string> fileNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (Artifact artifact in artifacts.Values)
        {
            if (string.IsNullOrWhiteSpace(artifact.FileName) || Path.GetFileName(artifact.FileName) != artifact.FileName ||
                artifact.FileName is "." or ".." || !fileNames.Add(artifact.FileName))
                throw new InvalidDataException("Snapshot artifact file names are unsafe or collide.");
            if (!IsBoundedArtifactTotal(totalBytes, artifact.Bytes.LongLength, MaxSnapshotArtifactBytes))
                throw new InvalidDataException("Snapshot artifact aggregate exceeds its byte bound.");
            totalBytes += artifact.Bytes.LongLength;
        }
    }

    private static Dictionary<string, Artifact> ReadArtifacts(string root, JsonArray rows)
    {
        if (rows.Count is < 1 or > MaxManifestArtifacts)
            throw new InvalidDataException("Manifest artifact count exceeds its bound.");
        Dictionary<string, Artifact> result = new(StringComparer.Ordinal);
        HashSet<string> inputPaths = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> fileNames = new(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (JsonNode? item in rows)
        {
            JsonObject row = item as JsonObject ?? throw new InvalidDataException("Malformed manifest artifact row.");
            string id = GetString(row, "id");
            string relative = GetString(row, "relativePath");
            if (Path.IsPathRooted(relative) || relative.Contains('\\') || relative.Split('/').Any(s => s is "" or "." or ".."))
                throw new InvalidDataException("Unsafe manifest artifact path.");
            string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsWithin(full, root) || !File.Exists(full)) throw new InvalidDataException("Manifest artifact is missing or escapes publication: " + id);
            if (!inputPaths.Add(full)) throw new InvalidDataException("Manifest artifact paths are duplicated.");
            RejectLinkedPath(full);
            byte[] bytes = ReadBounded(full, MaxArtifactBytes);
            if (!IsBoundedArtifactTotal(totalBytes, bytes.LongLength, MaxSnapshotArtifactBytes))
                throw new InvalidDataException("Manifest artifact aggregate exceeds its byte bound.");
            totalBytes += bytes.LongLength;
            if (GetString(row, "sha256") != Sha(bytes) || row["byteLength"]?.GetValue<long>() != bytes.LongLength)
                throw new InvalidDataException("Manifest artifact SHA/length mismatch: " + id);
            JsonObject parsed;
            try { parsed = JsonNode.Parse(bytes) as JsonObject ?? new JsonObject(); }
            catch (JsonException) { parsed = new JsonObject(); }
            string fileName = Path.GetFileName(relative);
            if (!fileNames.Add(fileName)) throw new InvalidDataException("Manifest artifact output file names collide.");
            string kind = GetString(row, "kind");
            if (!result.TryAdd(id, new(id, kind, fileName, parsed, bytes))) throw new InvalidDataException("Duplicate manifest artifact ID.");
        }
        return result;
    }

    private static JsonObject ValidatePinsAndSelectRoot(JsonObject e, JsonObject receipt, JsonObject pe,
        Func<string, Artifact> get)
    {
        foreach (string field in new[] { "requestSha256", "captureSha256", "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256", "rootId" })
        {
            JsonNode? expected = receipt[field];
            if (expected is null || e[field]?.ToJsonString() != expected.ToJsonString()) throw new InvalidDataException("Evidence identity pin mismatch: " + field);
        }
        foreach (string field in new[] { "sourceInventory", "capturedSources", "sourceClassification", "hwir", "designIndex", "rtlLocationMap", "rtl", "backendEmission" })
        {
            JsonObject? pin = receipt[field] as JsonObject;
            if (pin is null) { if (field == "rtl" || field == "backendEmission") continue; throw new InvalidDataException("Receipt pin missing: " + field); }
            string id = GetString(pin, "artifactId");
            Artifact artifact = get(id);
            if (GetString(pin, "sha256") != Sha(artifact.Bytes)) throw new InvalidDataException("Receipt pin mismatch: " + id);
        }
        CompareEvidencePin(e, receipt, "source", get, "capturedSources");
        CompareEvidencePin(e, receipt, "hwir", get, "hwir");
        CompareEvidencePin(e, receipt, "rtl", get, "rtl");
        JsonObject sourcePin = receipt["capturedSources"]!.AsObject();
        JsonObject inventoryPin = receipt["sourceInventory"]!.AsObject();
        if (GetString(e["source"]!.AsObject(), "artifactId") != GetString(sourcePin, "artifactId") ||
            GetString(e["source"]!.AsObject(), "artifactSha256") != GetString(sourcePin, "sha256"))
            throw new InvalidDataException("Evidence source artifact pin does not match captured sources.");
        JsonObject inventory = get(GetString(inventoryPin, "artifactId")).Json;
        JsonObject captured = get(GetString(sourcePin, "artifactId")).Json;
        ValidateCapturedSource(e["source"]!.AsObject(), inventory, captured);
        JsonObject designIndex = get(GetString(receipt["designIndex"]!.AsObject(), "artifactId")).Json;
        if (GetString(designIndex, "schema") != CSharpHlsDesignIndexCodecV1.Schema ||
            GetString(designIndex, "snapshotSha256") != GetString(e, "snapshotSha256") ||
            GetString(designIndex, "companionSha256") != GetString(e, "companionSha256"))
            throw new InvalidDataException("Design-index snapshot/companion pins do not match the evidence.");
        JsonObject locationMap = get(GetString(receipt["rtlLocationMap"]!.AsObject(), "artifactId")).Json;
        if (GetString(locationMap, "snapshotSha256") != GetString(e, "snapshotSha256") ||
            GetString(locationMap, "companionSha256") != GetString(e, "companionSha256"))
            throw new InvalidDataException("RTL location map snapshot/companion pins do not match the evidence.");
        JsonArray roots = designIndex["roots"] as JsonArray ?? throw new InvalidDataException("Design index roots missing.");
        string rootId = GetString(e, "rootId");
        JsonObject root = roots.Select(n => n!.AsObject()).SingleOrDefault(r => GetString(r, "rootId") == rootId)
            ?? throw new InvalidDataException("Selected root is absent from design index.");
        if (GetString(root, "status") != "CandidateHwirPublished" || GetString(root, "rtlMapping") != "Unmapped" ||
            GetString(root, "canonicalHwirSha256") != GetString(e["hwir"]!.AsObject(), "artifactSha256") ||
            GetString(root, "validatorDigest") != GetString(e["hwir"]!.AsObject(), "validatorDigest"))
            throw new InvalidDataException("Selected root is not the pinned published HWIR candidate.");
        JsonObject hw = e["hwir"]!.AsObject();
        if (GetString(root, "designArtifactId") != GetString(hw, "artifactId") ||
            GetString(root, "designArtifactSha256") != GetString(hw, "artifactSha256") ||
            GetString(root, "canonicalHwirSha256") != GetString(hw, "artifactSha256") ||
            GetString(root, "moduleName") != GetString(hw, "module"))
            throw new InvalidDataException("HWIR evidence artifact does not match selected root.");
        ValidateArtifactPins(e, receipt, oldDesignIndexSha: GetString(hw, "sourceMappingSha256"));
        return root;
    }

    private static void CompareEvidencePin(JsonObject evidence, JsonObject receipt, string section, Func<string, Artifact> get, string receiptField)
    {
        JsonObject report = evidence[section] as JsonObject ?? throw new InvalidDataException("Evidence section missing: " + section);
        JsonObject pin = receipt[receiptField] as JsonObject ?? throw new InvalidDataException("Receipt pin missing: " + receiptField);
        if (GetString(report, "artifactId") != GetString(pin, "artifactId") || GetString(report, "artifactSha256") != GetString(pin, "sha256") ||
            Sha(get(GetString(pin, "artifactId")).Bytes) != GetString(report, "artifactSha256"))
            throw new InvalidDataException("Evidence artifact pin mismatch: " + section);
    }

    private static void ValidateArtifactPins(JsonObject evidence, JsonObject receipt, string oldDesignIndexSha)
    {
        JsonArray pins = evidence["artifactPins"] as JsonArray ?? throw new InvalidDataException("Evidence artifactPins are required.");
        Dictionary<string, string> actual = new(StringComparer.Ordinal);
        foreach (JsonObject item in pins.Select(n => n!.AsObject()))
        {
            string digest = GetString(item, "sha256"); Digest(digest, "artifactPins.sha256");
            if (!actual.TryAdd(GetString(item, "name"), digest))
                throw new InvalidDataException("Evidence contains duplicate artifact pin names.");
        }
        Dictionary<string, string> expected = new(StringComparer.Ordinal)
        {
            ["request"] = GetString(receipt, "requestSha256"), ["capture"] = GetString(receipt, "captureSha256"),
            ["producer-image"] = GetString(receipt, "producerImageSha256"),
            ["producer-source-snapshot"] = GetString(receipt, "producerSourceSnapshotSha256"),
            ["snapshot"] = GetString(receipt, "snapshotSha256"), ["companion"] = GetString(receipt, "companionSha256"),
            ["source"] = GetString(evidence["source"]!.AsObject(), "sha256"),
            ["canonical-hwir"] = GetString(evidence["hwir"]!.AsObject(), "artifactSha256"),
            ["rtl"] = GetString(evidence["rtl"]!.AsObject(), "artifactSha256"),
            ["source-mapping-index"] = oldDesignIndexSha,
            ["verifier-script"] = GetString(evidence["verifier"]!.AsObject(), "scriptSha256")
        };
        if (actual.Count != expected.Count) throw new InvalidDataException("Evidence artifact pin inventory is not exact.");
        foreach ((string name, string digest) in expected)
            if (!actual.TryGetValue(name, out string? value) || value != digest)
                throw new InvalidDataException("Evidence artifact pin disagrees with publication: " + name);
        JsonObject hwir = evidence["hwir"]!.AsObject();
        if (hwir["sourceMappingArtifactId"] is JsonValue mappingId && mappingId.GetValue<string>() != "csharp-hls-design-index")
            throw new InvalidDataException("Evidence source mapping artifact ID is unsupported.");
        JsonArray files = evidence["equivalence"]!["files"]!.AsArray();
        if (files.Count is < 1 or > 128) throw new InvalidDataException("Evidence proof file list exceeds its bound.");
        foreach (JsonObject file in files.Select(n => n!.AsObject()))
        {
            string path = GetString(file, "path");
            if (Path.IsPathRooted(path) || path.Contains('\\') || path.Split('/').Any(s => s is "" or "." or ".."))
                throw new InvalidDataException("Evidence proof file path is unsafe.");
        }
    }

    private static List<Artifact> ReadProofArtifacts(string evidenceDirectory, JsonObject evidence)
    {
        JsonArray files = evidence["equivalence"]!["files"]!.AsArray();
        if (files.Count is < 1 or > 64) throw new InvalidDataException("Evidence proof file list exceeds its bound.");
        List<Artifact> result = new(files.Count);
        long totalBytes = 0;
        for (int i = 0; i < files.Count; i++)
        {
            JsonObject row = files[i]!.AsObject();
            string relative = GetString(row, "path");
            if (Path.IsPathRooted(relative) || relative.Contains('\\') || relative.Split('/').Any(s => s is "" or "." or ".."))
                throw new InvalidDataException("Evidence proof file path is unsafe.");
            string full = Path.GetFullPath(Path.Combine(evidenceDirectory, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsWithin(full, evidenceDirectory) || !File.Exists(full)) throw new InvalidDataException("Evidence proof file is missing.");
            RejectLinkedPath(full);
            byte[] bytes = ReadBounded(full, MaxArtifactBytes);
            if (!IsBoundedArtifactTotal(totalBytes, bytes.LongLength, MaxProofArtifactBytes))
                throw new InvalidDataException("Proof artifact aggregate exceeds its byte bound.");
            totalBytes += bytes.LongLength;
            if (Sha(bytes) != GetString(row, "sha256")) throw new InvalidDataException("Evidence proof file SHA mismatch: " + relative);
            string id = "csharp-hls-source-hwir-rtl-proof-" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
            string fileName = "source-hwir-rtl-proof-" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + ".bin";
            result.Add(new(id, "candidateRunProvenance", fileName, new JsonObject(), bytes));
        }
        return result;
    }

    private static void ValidateProofArtifactBindings(JsonObject evidence, IReadOnlyList<Artifact> artifacts)
    {
        JsonArray rows = evidence["equivalence"]!["files"]!.AsArray();
        Dictionary<string, byte[]> files = new(StringComparer.Ordinal);
        for (int i = 0; i < rows.Count; i++)
        {
            string path = GetString(rows[i]!.AsObject(), "path");
            if (!files.TryAdd(path, artifacts[i].Bytes)) throw new InvalidDataException("Evidence proof file paths are duplicated.");
        }
        if (GetString(evidence, "schema") is EvidenceSchemaV2 or EvidenceSchemaV3)
        {
            ValidateFiniteUInt16ProofArtifacts(evidence, files);
            return;
        }
        string[] required = ["candidate-rtl.sv", "getlow-miter.sv", "hwir-reference.sv", "low-7-mutant.sv",
            "mutant-model.log", "mutant-model.ys", "mutant-verify.log", "mutant-verify.ys", "positive.log",
            "positive.ys", "verify-csharp-hls-add-rtl.py"];
        if (files.Count != required.Length || required.Any(path => !files.ContainsKey(path)))
            throw new InvalidDataException("GetLow proof file inventory is incomplete or unsupported.");
        string FileSha(string path) => Sha(files[path]);
        JsonObject equivalence = evidence["equivalence"]!.AsObject();
        JsonObject mutant = equivalence["mutant"]!.AsObject();
        if (FileSha("candidate-rtl.sv") != GetString(evidence["rtl"]!.AsObject(), "artifactSha256") ||
            FileSha("hwir-reference.sv") != GetString(equivalence, "referenceSha256") ||
            FileSha("getlow-miter.sv") != GetString(equivalence, "harnessSha256") ||
            FileSha("positive.log") != GetString(equivalence, "proofLogSha256") ||
            FileSha("positive.log") != GetString(equivalence, "positiveLogSha256") ||
            FileSha("positive.log") != GetString(mutant, "positiveLogSha256") ||
            FileSha("mutant-verify.log") != GetString(mutant, "negativeLogSha256") ||
            FileSha("verify-csharp-hls-add-rtl.py") != GetString(evidence["verifier"]!.AsObject(), "scriptSha256"))
            throw new InvalidDataException("GetLow proof role digests do not match the manifest-bound support files.");
        string positive = new UTF8Encoding(false, true).GetString(files["positive.log"]);
        string mutantVerify = new UTF8Encoding(false, true).GetString(files["mutant-verify.log"]);
        string mutantModel = new UTF8Encoding(false, true).GetString(files["mutant-model.log"]);
        if (!positive.Contains("SAT proof finished - no model found: SUCCESS!", StringComparison.Ordinal) ||
            !mutantVerify.Contains("proof did fail", StringComparison.OrdinalIgnoreCase) ||
            !mutantModel.Contains("SAT proof finished - model found: FAIL!", StringComparison.Ordinal) ||
            !System.Text.RegularExpressions.Regex.IsMatch(mutantModel, @"\\value\s+\S*\s*(?:128|80)\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new InvalidDataException("GetLow proof logs do not contain the claimed positive proof and 0x80 mutant counterexample.");
    }

    internal static void ValidateFiniteUInt16ProofArtifacts(JsonObject evidence, Dictionary<string, byte[]> files)
    {
        string[] required = ["candidate-rtl.sv", "canonical-hwir.json", "source-expected.mem", "hwir-expected.mem",
            "tb.sv", "source-hwir.log", "hwir-rtl.log", "rtl-mutant.sv", "rtl-mutant.log", "verify-exhaustive.ps1"];
        if (files.Count != required.Length || required.Any(path => !files.ContainsKey(path)))
            throw new InvalidDataException("Finite UInt16 proof file inventory is incomplete or unsupported.");

        string FileSha(string path) => Sha(files[path]);
        JsonObject sourceToHwir = evidence["equivalence"]!["sourceToHwir"]!.AsObject();
        JsonObject hwirToRtl = evidence["equivalence"]!["hwirToRtl"]!.AsObject();
        JsonObject mutant = evidence["equivalence"]!["mutant"]!.AsObject();
        if (FileSha("candidate-rtl.sv") != GetString(evidence["rtl"]!.AsObject(), "artifactSha256") ||
            FileSha("canonical-hwir.json") != GetString(evidence["hwir"]!.AsObject(), "artifactSha256") ||
            FileSha("source-hwir.log") != GetString(sourceToHwir, "logSha256") ||
            FileSha("hwir-rtl.log") != GetString(hwirToRtl, "logSha256") ||
            FileSha("rtl-mutant.log") != GetString(mutant, "negativeLogSha256") ||
            FileSha("verify-exhaustive.ps1") != GetString(evidence["verifier"]!.AsObject(), "scriptSha256"))
            throw new InvalidDataException("Finite UInt16 proof role digests do not match the manifest-bound support files.");
        string candidateRtl = new UTF8Encoding(false, true).GetString(files["candidate-rtl.sv"]);
        string mutantRtl = new UTF8Encoding(false, true).GetString(files["rtl-mutant.sv"]);
        const string expectedSlice = "value[7:0]";
        if (System.Text.RegularExpressions.Regex.Matches(candidateRtl, System.Text.RegularExpressions.Regex.Escape(expectedSlice)).Count != 1 ||
            mutantRtl != candidateRtl.Replace(expectedSlice, "value[6:0]", StringComparison.Ordinal))
            throw new InvalidDataException("Finite UInt16 negative proof must use only the declared low-byte width mutant of the pinned candidate RTL.");
        if (files["source-expected.mem"].Length != 262144 || files["hwir-expected.mem"].Length != 262144 ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(files["source-expected.mem"]), SHA256.HashData(files["hwir-expected.mem"])) ||
            !files["source-expected.mem"].AsSpan().SequenceEqual(files["hwir-expected.mem"]))
            throw new InvalidDataException("Finite UInt16 proof vectors must contain identical 65,536-value source and HWIR outputs.");

        string sourceHwirLog = new UTF8Encoding(false, true).GetString(files["source-hwir.log"]);
        string hwirRtlLog = new UTF8Encoding(false, true).GetString(files["hwir-rtl.log"]);
        string rtlMutantLog = new UTF8Encoding(false, true).GetString(files["rtl-mutant.log"]);
        if (!sourceHwirLog.Contains("PASS 65536/65536 values", StringComparison.Ordinal) ||
            !hwirRtlLog.Contains("PASS 65536/65536 values", StringComparison.Ordinal) ||
            !rtlMutantLog.Contains("DETECTED at 0x0080", StringComparison.Ordinal))
            throw new InvalidDataException("Finite UInt16 proof logs do not establish both complete positive comparisons and the declared width-mutant counterexample.");
    }

    private static void ValidateCapturedSource(JsonObject source, JsonObject inventory, JsonObject captured)
    {
        if (GetString(inventory, "schema") != "circuitweave.source-coverage-index/v1" ||
            GetString(captured, "schema") != "circuitweave.captured-sources/v1")
            throw new InvalidDataException("Source inventory/capture linkage is invalid.");
        string relPath = GetString(source, "path").Replace('\\', '/');
        JsonArray files = inventory["capturedSourceFiles"] as JsonArray ?? throw new InvalidDataException("Captured source inventory missing.");
        JsonObject row = files.Select(n => n!.AsObject()).SingleOrDefault(f => GetString(f, "relativePath") == relPath)
            ?? throw new InvalidDataException("Evidence source is not in captured inventory.");
        if (GetString(row, "sha256") != GetString(source, "sha256")) throw new InvalidDataException("Evidence source SHA does not match inventory.");
        JsonArray capturedFiles = captured["files"] as JsonArray ?? throw new InvalidDataException("Captured source bytes missing.");
        JsonObject sourceFile = capturedFiles.Select(n => n!.AsObject()).SingleOrDefault(f => GetString(f, "path").Replace('\\', '/') == GetString(row, "path").Replace('\\', '/'))
            ?? throw new InvalidDataException("Evidence source bytes are absent.");
        byte[] sourceBytes = Convert.FromBase64String(GetString(sourceFile, "bytes"));
        if (Sha(sourceBytes) != GetString(source, "sha256") || sourceBytes.LongLength != row["length"]!.GetValue<long>())
            throw new InvalidDataException("Captured source bytes do not match evidence/inventory.");
        string text = new UTF8Encoding(false, true).GetString(sourceBytes);
        // Roslyn source spans start after an optional UTF-8 BOM; the decoded
        // string retains U+FEFF, so remove only that leading transport marker.
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        int start = source["declarationStart"]!.GetValue<int>(), length = source["declarationLength"]!.GetValue<int>();
        string declaration = Utf16Slice(text, start, length);
        if (Sha(Encoding.UTF8.GetBytes(declaration)) != GetString(source, "declarationSha256"))
            throw new InvalidDataException("Captured declaration bytes do not match evidence.");
        ValidateGetLowSignature(declaration, source);
    }

    private static void ValidateGetLowSignature(string declaration, JsonObject source)
    {
        // A method declaration is only valid inside a type. Parse it in the
        // static containing type required by the supported extension-method
        // profile, then validate the declaration node itself below.
        SyntaxNode syntax = CSharpSyntaxTree.ParseText("static class __CapturedSource {\n" + declaration + "\n}").GetRoot();
        if (syntax.ContainsDiagnostics) throw new InvalidDataException("Captured source declaration has C# syntax errors.");
        MethodDeclarationSyntax method = syntax.DescendantNodes().OfType<MethodDeclarationSyntax>().SingleOrDefault()
            ?? throw new InvalidDataException("Captured declaration must contain exactly one method.");
        JsonArray evidenceParameters = source["parameters"] as JsonArray ?? throw new InvalidDataException("Source parameter evidence is missing.");
        if (method.TypeParameterList is not null || !method.Modifiers.Any(token => token.IsKind(SyntaxKind.StaticKeyword)) ||
            method.ParameterList.Parameters.Select((p, i) => p.Modifiers.Any(m => !m.IsKind(SyntaxKind.ThisKeyword)) ||
                (p.Modifiers.Count > 0 && i != 0) || p.Default is not null || p.AttributeLists.Count != 0).Any(invalid => invalid) ||
            evidenceParameters.Count != method.ParameterList.Parameters.Count)
            throw new InvalidDataException("Captured method shape or claimed parameter cardinality is unsupported.");
        if (!GetString(source, "symbol").EndsWith("." + method.Identifier.ValueText, StringComparison.Ordinal) ||
            GetString(source, "returnType") != CanonicalPrimitiveType(method.ReturnType))
            throw new InvalidDataException("Captured method identity or return type disagrees with source evidence.");
        for (int i = 0; i < method.ParameterList.Parameters.Count; i++)
        {
            ParameterSyntax parameter = method.ParameterList.Parameters[i];
            JsonObject claimed = evidenceParameters[i]!.AsObject();
            if (GetString(claimed, "name") != parameter.Identifier.ValueText ||
                GetString(claimed, "type") != CanonicalPrimitiveType(parameter.Type ?? throw new InvalidDataException("Captured parameter type is missing.")))
                throw new InvalidDataException("Claimed ordered parameter identity/type disagrees with the captured declaration.");
        }
    }

    private static string CanonicalPrimitiveType(TypeSyntax syntax)
    {
        string name = syntax switch
        {
            PredefinedTypeSyntax predefined => predefined.Keyword.Kind() switch
            {
                SyntaxKind.BoolKeyword => "System.Boolean", SyntaxKind.ByteKeyword => "System.Byte",
                SyntaxKind.SByteKeyword => "System.SByte", SyntaxKind.ShortKeyword => "System.Int16",
                SyntaxKind.UShortKeyword => "System.UInt16", SyntaxKind.IntKeyword => "System.Int32",
                SyntaxKind.UIntKeyword => "System.UInt32", SyntaxKind.LongKeyword => "System.Int64",
                SyntaxKind.ULongKeyword => "System.UInt64", SyntaxKind.CharKeyword => "System.Char",
                _ => throw new InvalidDataException("Captured source signature uses a non-scalar type.")
            },
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText switch
            {
                "Boolean" => "System.Boolean", "Byte" => "System.Byte", "SByte" => "System.SByte",
                "Int16" => "System.Int16", "UInt16" => "System.UInt16", "Int32" => "System.Int32",
                "UInt32" => "System.UInt32", "Int64" => "System.Int64", "UInt64" => "System.UInt64",
                "Char" => "System.Char", _ => throw new InvalidDataException("Captured source signature uses an unresolved type alias.")
            },
            _ when syntax.ToString().StartsWith("System.", StringComparison.Ordinal) &&
                syntax.ToString() is "System.Boolean" or "System.Byte" or "System.SByte" or "System.Int16" or
                    "System.UInt16" or "System.Int32" or "System.UInt32" or "System.Int64" or "System.UInt64" or "System.Char"
                => syntax.ToString(),
            _ => throw new InvalidDataException("Captured source signature uses an unsupported or ambiguous type form.")
        };
        return name;
    }

    private static (int Width, string Signedness) PrimitiveTypeFacts(string typeName) => typeName switch
    {
        "System.Boolean" => (1, "unsigned"),
        "System.Byte" or "System.SByte" => (8, typeName == "System.Byte" ? "unsigned" : "signed"),
        "System.Int16" or "System.UInt16" => (16, typeName == "System.UInt16" ? "unsigned" : "signed"),
        "System.Int32" or "System.UInt32" => (32, typeName == "System.UInt32" ? "unsigned" : "signed"),
        "System.Int64" or "System.UInt64" => (64, typeName == "System.UInt64" ? "unsigned" : "signed"),
        "System.Char" => (16, "unsigned"),
        _ => throw new InvalidDataException("Evidence signature contains an unsupported scalar type.")
    };

    private static void ApplyMapping(JsonObject evidence, JsonObject root, JsonObject index, JsonObject map, Func<string, Artifact> get)
    {
        JsonObject src = evidence["source"]!.AsObject(), hwir = evidence["hwir"]!.AsObject(), rtl = evidence["rtl"]!.AsObject();
        JsonObject output = rtl["output"]!.AsObject();
        byte[] rtlBytes = get(GetString(rtl, "artifactId")).Bytes;
        (int line, int column) = FindOutputPortLocation(new UTF8Encoding(false, true).GetString(rtlBytes),
            GetString(rtl, "module"), GetString(output, "port"));
        string rootId = GetString(evidence, "rootId");
        root["rtlStatus"] = "CandidateOnly"; root["rtlMapping"] = "ExactLocationCandidate";
        root["rtlArtifactId"] = GetString(rtl, "artifactId"); root["rtlArtifactSha256"] = GetString(rtl, "artifactSha256");
        root["rtlCode"] = "CWHLS2101"; root["rtlMessage"] = "Independent source-HWIR-RTL evidence attached; candidate only.";
        JsonArray rows = map["roots"] as JsonArray ?? throw new InvalidDataException("RTL location map roots missing.");
        JsonArray indexRoots = index["roots"] as JsonArray ?? throw new InvalidDataException("Design index roots missing.");
        JsonObject row = rows.Select(n => n!.AsObject()).SingleOrDefault(r => GetString(r, "rootId") == rootId)
            ?? throw new InvalidDataException("Selected root is absent from RTL location map.");
        JsonObject indexRoot = indexRoots.Select(n => n!.AsObject()).SingleOrDefault(r => GetString(r, "rootId") == rootId)
            ?? throw new InvalidDataException("Selected root is absent from design index.");
        if (GetString(indexRoot, "rtlMapping") != "Unmapped") throw new InvalidDataException("Selected design-index root already has RTL mapping.");
        if (GetString(row, "status") != "Unmapped") throw new InvalidDataException("Selected root already has RTL mapping.");
        row["status"] = "ExactLocationCandidate"; row["reason"] = null;
        row["symbolIdentitySha256"] = GetString(src, "symbolIdentitySha256"); row["sourcePath"] = GetString(src, "path");
        row["sourceSha256"] = GetString(src, "sha256"); row["sourceSpanStart"] = src["declarationStart"]!.GetValue<int>();
        row["sourceSpanLength"] = src["declarationLength"]!.GetValue<int>();
        JsonArray mappings = root["sourceHwirMappings"] as JsonArray ?? throw new InvalidDataException("Selected root source-HWIR mappings missing.");
        string driverId = GetString(hwir, "outputDriverId");
        JsonObject[] sourceMapRows = mappings.Select(n => n!.AsObject()).Where(m =>
            GetString(m, "hwirElementKind") == "module" && GetString(m, "hwirElementId") == GetString(hwir, "module") &&
            GetString(m, "sourcePath") == GetString(src, "path") &&
            m["sourceSpanStart"]!.GetValue<int>() == src["declarationStart"]!.GetValue<int>() &&
            m["sourceSpanLength"]!.GetValue<int>() == src["declarationLength"]!.GetValue<int>() &&
            GetString(m, "sourceIdentitySha256") == GetString(src, "symbolIdentitySha256")).ToArray();
        JsonObject[] driveRows = mappings.Select(n => n!.AsObject()).Where(m =>
            GetString(m, "hwirElementKind") == "node" && GetString(m, "hwirElementId") == driverId &&
            GetString(m, "sourcePath") == GetString(src, "path") &&
            m["sourceSpanStart"]!.GetValue<int>() == src["declarationStart"]!.GetValue<int>() &&
            m["sourceSpanLength"]!.GetValue<int>() == src["declarationLength"]!.GetValue<int>() &&
            GetString(m, "sourceIdentitySha256") == GetString(src, "symbolIdentitySha256")).ToArray();
        if (sourceMapRows.Length != 1 || driveRows.Length != 1 ||
            GetString(sourceMapRows[0], "sourceSymbol") != GetString(src, "symbol") ||
            GetString(driveRows[0], "canonicalHwirSha256") != GetString(hwir, "artifactSha256"))
            throw new InvalidDataException("Evidence source symbol/declaration and output driver do not match one original source-HWIR mapping pair.");
        JsonObject sourceRow = sourceMapRows[0];
        row["sourceSpanSha256"] = GetString(sourceRow, "sourceSpanSha256");
        row["sourceLine"] = sourceRow["sourceLine"]!.GetValue<int>(); row["sourceColumn"] = sourceRow["sourceColumn"]!.GetValue<int>();
        row["hwirArtifactId"] = GetString(hwir, "artifactId"); row["canonicalHwirSha256"] = GetString(hwir, "artifactSha256");
        row["hwirOutputNodeId"] = driverId; row["rtlArtifactId"] = GetString(rtl, "artifactId");
        row["rtlArtifactSha256"] = GetString(rtl, "artifactSha256"); row["rtlModule"] = GetString(rtl, "module");
        row["rtlSignal"] = GetString(output, "port"); row["rtlLine"] = line; row["rtlColumn"] = column;
        indexRoot["rtlMapping"] = "ExactLocationCandidate";
        if (GetString(output, "port") != "result" || GetString(hwir["outputPort"]!.AsObject(), "name") != "result")
            throw new InvalidDataException("Current location-map contract only permits the `result` output endpoint.");
        map["snapshotSha256"] = GetString(evidence, "snapshotSha256"); map["companionSha256"] = GetString(evidence, "companionSha256");
    }

    private static Artifact VerifyAndReadVerifierAttestation(JsonObject evidence, JsonObject receipt,
        string publicKeyPath, string expectedPublicKeySha256, string trustedKeyId)
    {
        RejectLinkedAncestors(publicKeyPath);
        byte[] publicKeyPem = ReadBounded(Path.GetFullPath(publicKeyPath), 16 * 1024);
        byte[] attestationBytes;
        try { attestationBytes = Convert.FromBase64String(GetString(evidence, "verifierAttestationBase64")); }
        catch (FormatException) { throw new InvalidDataException("Verifier attestation envelope is not valid base64."); }
        CSharpHlsVerifierAttestationV1 attestation = CSharpHlsVerifierAttestationV1Codec.Read(attestationBytes);
        JsonObject source = evidence["source"]!.AsObject(), hwir = evidence["hwir"]!.AsObject();
        JsonObject rtl = evidence["rtl"]!.AsObject(), verifier = evidence["verifier"]!.AsObject();
        JsonObject equivalence = evidence["equivalence"]!.AsObject();
        JsonObject sourceToHwir = equivalence["sourceToHwir"]!.AsObject();
        JsonObject hwirToRtl = equivalence["hwirToRtl"]!.AsObject();
        JsonObject mutant = equivalence["mutant"]!.AsObject();
        CSharpHlsVerifierAttestationBindingV1 binding = new(
            GetString(receipt, "requestSha256"), GetString(receipt, "captureSha256"),
            GetString(receipt, "producerImageSha256"), GetString(receipt, "producerSourceSnapshotSha256"),
            GetString(source, "sha256"), GetString(hwir, "artifactSha256"), GetString(hwir, "validatorDigest"),
            GetString(rtl, "artifactSha256"), GetString(verifier, "scriptSha256"),
            Sha(CanonicalJson(verifier)), GetString(sourceToHwir, "logSha256"),
            GetString(hwirToRtl, "logSha256"), GetString(mutant, "negativeLogSha256"),
            equivalence["vectors"]?.GetValue<int>() ?? -1, "PASS");
        if (!CSharpHlsVerifierAttestationV1Codec.VerifyBound(attestation, trustedKeyId, publicKeyPem,
                expectedPublicKeySha256, binding, DateTimeOffset.UtcNow))
            throw new InvalidDataException("CWHLS2003: independent verifier attestation signature, freshness, key pin or artifact binding is invalid.");
        return new("csharp-hls-independent-verifier-attestation", "candidateRunProvenance",
            "csharp-hls-independent-verifier-attestation.v1.json", new JsonObject(), attestationBytes);
    }

    private static void ValidateEvidence(JsonObject e)
    {
        string schema = GetString(e, "schema");
        bool finiteUInt16Evidence = schema is EvidenceSchemaV2 or EvidenceSchemaV3;
        if (schema is not (EvidenceSchemaV1 or EvidenceSchemaV2 or EvidenceSchemaV3) || GetString(e, "status") != "Verified" || GetString(e, "qualification") != "CandidateOnly")
            throw new InvalidDataException("Evidence schema/status/qualification is not admitted.");
        if (schema == EvidenceSchemaV3 && string.IsNullOrEmpty(GetString(e, "verifierAttestationBase64")))
            throw new InvalidDataException("Evidence v3 requires a signed independent-verifier receipt.");
        if (schema != EvidenceSchemaV3 && e.ContainsKey("verifierAttestationBase64"))
            throw new InvalidDataException("Signed verifier receipts are admitted only with evidence schema v3.");
        foreach (string f in new[] { "requestSha256", "captureSha256", "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256" }) Digest(GetString(e, f), f);
        JsonObject source = e["source"] as JsonObject ?? throw new InvalidDataException("Source evidence missing.");
        JsonObject hwir = e["hwir"] as JsonObject ?? throw new InvalidDataException("HWIR evidence missing.");
        JsonObject rtl = e["rtl"] as JsonObject ?? throw new InvalidDataException("RTL evidence missing.");
        Digest(GetString(source, "artifactSha256"), "source.artifactSha256"); Digest(GetString(source, "sha256"), "source.sha256");
        Digest(GetString(source, "declarationSha256"), "source.declarationSha256"); Digest(GetString(source, "symbolIdentitySha256"), "source.symbolIdentitySha256");
        Digest(GetString(hwir, "artifactSha256"), "hwir.artifactSha256"); Digest(GetString(hwir, "validatorDigest"), "hwir.validatorDigest");
        Digest(GetString(hwir, "sourceMappingSha256"), "hwir.sourceMappingSha256"); Digest(GetString(rtl, "artifactSha256"), "rtl.artifactSha256");
        JsonArray parameters = source["parameters"] as JsonArray ?? throw new InvalidDataException("Source parameter bindings are missing.");
        JsonArray hwirInputs = hwir["inputPorts"] as JsonArray ?? throw new InvalidDataException("HWIR input ports are missing.");
        JsonArray rtlInputs = rtl["inputs"] as JsonArray ?? throw new InvalidDataException("RTL input ports are missing.");
        if (parameters.Count == 0 || parameters.Count != hwirInputs.Count || parameters.Count != rtlInputs.Count)
            throw new InvalidDataException("Source, HWIR and RTL input cardinalities disagree.");
        foreach (JsonObject parameter in parameters.Select(n => n!.AsObject()))
        {
            string name = GetString(parameter, "name"), hwirPort = GetString(parameter, "hwirPort"), rtlPort = GetString(parameter, "rtlPort");
            JsonObject hi = hwirInputs.Select(n => n!.AsObject()).SingleOrDefault(p => GetString(p, "name") == hwirPort)
                ?? throw new InvalidDataException("Source parameter does not select exactly one HWIR input.");
            JsonObject ri = rtlInputs.Select(n => n!.AsObject()).SingleOrDefault(p => GetString(p, "port") == rtlPort)
                ?? throw new InvalidDataException("Source parameter does not select exactly one RTL input.");
            int hwirWidth = hi["width"]!.GetValue<int>(), rtlWidth = ri["width"]!.GetValue<int>();
            string hwirSign = GetString(hi, "signedness"), rtlSign = GetString(ri, "signedness");
            (int sourceWidth, string sourceSign) = PrimitiveTypeFacts(GetString(parameter, "type"));
            bool bitVectorSignednessPair = GetString(parameter, "type") == "System.Int32" && hwirWidth == 32 &&
                hwirSign == "signed" && rtlSign == "unsigned" &&
                GetString(e["equivalence"]!.AsObject(), "inputDomain") == "All 2^32 Int32 bit patterns";
            if (GetString(ri, "sourceName") != name || sourceWidth != hwirWidth || sourceSign != hwirSign ||
                hwirWidth != rtlWidth || hwirSign != rtlSign && !bitVectorSignednessPair)
                throw new InvalidDataException("Source/HWIR/RTL input endpoint identities or widths disagree.");
        }
        (int sourceReturnWidth, string sourceReturnSign) = PrimitiveTypeFacts(GetString(source, "returnType"));
        if (GetString(source, "hwirOutputPort") != GetString(hwir["outputPort"]!.AsObject(), "name") ||
            GetString(source, "rtlOutputPort") != GetString(rtl["output"]!.AsObject(), "port") ||
            GetString(rtl, "module") != GetString(hwir, "module") ||
            sourceReturnWidth != hwir["outputPort"]!["width"]!.GetValue<int>() ||
            sourceReturnSign != GetString(hwir["outputPort"]!.AsObject(), "signedness") ||
            hwir["outputPort"]!["width"]!.GetValue<int>() != rtl["output"]!["width"]!.GetValue<int>() ||
            GetString(hwir["outputPort"]!.AsObject(), "signedness") != GetString(rtl["output"]!.AsObject(), "signedness"))
            throw new InvalidDataException("Source, HWIR and RTL output endpoint identities disagree.");
        JsonObject equivalence = e["equivalence"]!.AsObject();
        if (GetString(equivalence, "status") != "PASS")
            throw new InvalidDataException("Evidence has no passing bounded source-HWIR-RTL relation.");
        if (finiteUInt16Evidence)
        {
            if (GetString(equivalence, "relation") != "captured-source-to-canonical-HWIR-to-selected-RTL-output" ||
                GetString(equivalence, "inputDomain") != "All UInt16 input values 0x0000–0xffff" ||
                equivalence["vectors"]?.GetValue<int>() != 65536 || parameters.Count != 1 ||
                GetString(parameters[0]!.AsObject(), "type") != "System.UInt16" ||
                GetString(sourceToHwirEvidence(equivalence), "status") != "PASS" ||
                GetString(hwirToRtlEvidence(equivalence), "status") != "PASS")
                throw new InvalidDataException("Finite UInt16 evidence must prove both exact 65,536-value source→HWIR and HWIR→RTL comparisons.");
            JsonObject mutant = equivalence["mutant"] as JsonObject ?? throw new InvalidDataException("Finite UInt16 mutant evidence is missing.");
            Digest(GetString(sourceToHwirEvidence(equivalence), "logSha256"), "equivalence.sourceToHwir.logSha256");
            Digest(GetString(hwirToRtlEvidence(equivalence), "logSha256"), "equivalence.hwirToRtl.logSha256");
            if (GetString(mutant, "status") != "DETECTED" || GetString(mutant, "detectedAt") != "0x0080")
                throw new InvalidDataException("Finite UInt16 evidence must detect the declared low-byte width mutant at 0x0080.");
            Digest(GetString(mutant, "negativeLogSha256"), "equivalence.mutant.negativeLogSha256");
        }
        else if (GetString(equivalence, "relation") != "canonical-HWIR-output-to-selected-RTL-output")
            throw new InvalidDataException("Evidence relation is outside the v1 source-HWIR-RTL contract.");
        foreach (JsonNode? file in equivalence["files"]!.AsArray()) Digest(GetString(file!.AsObject(), "sha256"), "equivalence.files.sha256");
    }

    private static JsonObject sourceToHwirEvidence(JsonObject equivalence) =>
        equivalence["sourceToHwir"] as JsonObject ?? throw new InvalidDataException("Finite UInt16 source→HWIR evidence is missing.");

    private static JsonObject hwirToRtlEvidence(JsonObject equivalence) =>
        equivalence["hwirToRtl"] as JsonObject ?? throw new InvalidDataException("Finite UInt16 HWIR→RTL evidence is missing.");

    private sealed record RtlPort(string Direction, string Name, int Width, string Signedness, int Line, int Column);

    private static void ValidateRtlEndpoints(JsonObject evidence, Func<string, Artifact> get)
    {
        JsonObject rtl = evidence["rtl"]!.AsObject();
        string module = GetString(rtl, "module");
        string text = new UTF8Encoding(false, true).GetString(get(GetString(rtl, "artifactId")).Bytes);
        RtlPort[] ports = ParseRtlPorts(text, module);
        JsonObject[] inputs = (rtl["inputs"] as JsonArray ?? throw new InvalidDataException("RTL input evidence is missing."))
            .Select(n => n!.AsObject()).ToArray();
        RtlPort[] actualInputs = ports.Where(p => p.Direction == "input").ToArray();
        RtlPort[] actualOutputs = ports.Where(p => p.Direction == "output").ToArray();
        if (actualInputs.Length != inputs.Length || actualOutputs.Length != 1)
            throw new InvalidDataException("RTL module input/output declarations do not match the evidence cardinality.");
        foreach (JsonObject claimed in inputs)
        {
            string port = GetString(claimed, "port");
            RtlPort actual = actualInputs.SingleOrDefault(p => p.Name == port)
                ?? throw new InvalidDataException("Evidence input port is absent or ambiguous in candidate RTL: " + port);
            if (actual.Width != claimed["width"]!.GetValue<int>() || actual.Signedness != GetString(claimed, "signedness"))
                throw new InvalidDataException("Evidence input width/signedness disagrees with candidate RTL: " + port);
        }
        JsonObject output = rtl["output"]!.AsObject();
        RtlPort actualOutput = actualOutputs[0];
        if (actualOutput.Name != GetString(output, "port") || actualOutput.Width != output["width"]!.GetValue<int>() ||
            actualOutput.Signedness != GetString(output, "signedness"))
            throw new InvalidDataException("Evidence output endpoint disagrees with candidate RTL declaration.");
    }

    private static RtlPort[] ParseRtlPorts(string text, string module)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int[] starts = lines.Select((line, index) => (line, index)).Where(x => System.Text.RegularExpressions.Regex.IsMatch(
            x.line, @"^\s*module\s+" + System.Text.RegularExpressions.Regex.Escape(module) + @"\s*\(" )).Select(x => x.index).ToArray();
        if (starts.Length != 1) throw new InvalidDataException("RTL module declaration is missing or ambiguous.");
        int end = Array.FindIndex(lines, starts[0] + 1, line => line.Trim() == ");");
        if (end < 0) throw new InvalidDataException("RTL module port list is incomplete or unsupported.");
        List<RtlPort> ports = [];
        for (int i = starts[0] + 1; i < end; i++)
        {
            string clean = lines[i].Split("//", 2, StringSplitOptions.None)[0];
            if (string.IsNullOrWhiteSpace(clean)) continue;
            System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(clean,
                @"^\s*(input|output)\s+(signed\s+)?(?:\[(\d+):(\d+)\]\s*)?([A-Za-z_][A-Za-z0-9_$]*)\s*,?\s*$");
            if (!match.Success) throw new InvalidDataException("RTL module contains an unsupported port declaration.");
            int width = 1;
            if (match.Groups[3].Success)
            {
                if (!int.TryParse(match.Groups[3].Value, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out int msb) ||
                    !int.TryParse(match.Groups[4].Value, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out int lsb))
                    throw new InvalidDataException("RTL port range is outside the supported bound.");
                long widthLong = Math.Abs((long)msb - lsb) + 1;
                if (widthLong is < 1 or > 64) throw new InvalidDataException("RTL port width is outside the supported scalar bound.");
                width = (int)widthLong;
            }
            string name = match.Groups[5].Value;
            ports.Add(new(match.Groups[1].Value, name, width, match.Groups[2].Success ? "signed" : "unsigned",
                i + 1, clean.IndexOf(name, StringComparison.Ordinal) + 1));
        }
        if (ports.Count == 0 || ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != ports.Count)
            throw new InvalidDataException("RTL module port list is empty or contains duplicate names.");
        return ports.ToArray();
    }

    private static byte[] BuildSnapshotPayload(Dictionary<string, Artifact> artifacts, out string digest)
    {
        StringBuilder text = new();
        foreach (Artifact a in artifacts.Values.OrderBy(a => a.FileName, StringComparer.Ordinal))
            text.Append(a.FileName).Append(':').Append(a.Bytes.LongLength).Append(':').Append(Sha(a.Bytes)).Append('\n');
        digest = Sha(Encoding.UTF8.GetBytes(text.ToString()));
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static (int Line, int Column) FindOutputPortLocation(string text, string module, string port)
    {
        RtlPort[] matches = ParseRtlPorts(text, module).Where(p => p.Direction == "output" && p.Name == port).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("RTL output port declaration is missing or ambiguous.");
        return (matches[0].Line, matches[0].Column);
    }
    private static string Utf16Slice(string text, int start, int length) => start >= 0 && length >= 1 && start <= text.Length - length
        ? text.Substring(start, length) : throw new InvalidDataException("Declaration span is outside captured bytes.");
    private static JsonObject? FindManifestArtifact(JsonArray rows, string id) => rows.Select(n => n!.AsObject()).SingleOrDefault(a => GetString(a, "id") == id);
    private static JsonObject ParseObject(byte[] bytes, string label) => JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException(label + " is not a JSON object.");
    private static byte[] CanonicalJson(JsonNode node) => JsonSerializer.SerializeToUtf8Bytes(node, new JsonSerializerOptions { WriteIndented = false });
    private static byte[] ReadBounded(string path, int max) { FileInfo fi = new FileInfo(path); if (!fi.Exists || fi.Length < 1 || fi.Length > max) throw new InvalidDataException("File size outside bound: " + path); return File.ReadAllBytes(path); }
    private static string GetString(JsonObject obj, string name) => obj[name]?.GetValue<string>() ?? throw new InvalidDataException("Missing string field: " + name);
    private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    private static void Digest(string? value, string name) { if (value is not { Length: 64 } || value.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))) throw new InvalidDataException("Malformed SHA-256: " + name); }
    private static bool IsWithin(string child, string parent) => Path.GetFullPath(child).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    private static void RejectLinkedPath(string path) { FileSystemInfo i = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path); if (i.Exists && (i.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Reparse points are refused: " + path); }
    private static void RejectLinkedAncestors(string path)
    {
        for (DirectoryInfo? dir = new DirectoryInfo(Path.GetFullPath(path)); dir is not null; dir = dir.Parent)
            RejectLinkedPath(dir.FullName);
    }
}
