using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;

namespace CircuitWeave.Visualization.Publishing.External.ArtifactProjection;

/// <summary>
/// Opt-in, file-only projection over the existing StudioCompilationPublicationService
/// and StudioSnapshotPublisher. No tool launch, schema promotion or proof acceptance.
/// </summary>
public sealed class ExternalToolPublicationProjection : IExternalToolPublicationProjection
{
    public IReadOnlyList<ExternalToolPublicationItem> Describe(
        string compiledSnapshotDigest, IReadOnlyList<ExternalToolPublicationItem> candidates)
    {
        ExternalProjectionRules.RequireDigest(compiledSnapshotDigest, "compiled snapshot");
        if (candidates is null || candidates.Count > 32 || candidates.Any(x => x is null))
            throw ExternalProjectionRules.Refuse("EXT1401", "Invalid candidate inventory.");
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ExternalToolPublicationItem candidate in candidates)
        {
            ExternalProjectionRules.ValidateIdentity(candidate);
            if (!seen.Add(candidate.RelativePath))
                throw ExternalProjectionRules.Refuse("EXT1402", "Duplicate raw source path.");
        }
        return Array.AsReadOnly(candidates
            .OrderBy(x => x.Role, StringComparer.Ordinal)
            .ThenBy(x => x.RelativePath, StringComparer.Ordinal)
            .ToArray());
    }

    public static IStudioSnapshotPublisher CreatePublisher(ExternalPublicationBatch batch) =>
        new ExternalArtifactProjectionPublisher(batch);

    /// <summary>Uses the established compiler-to-publication seam unchanged.</summary>
    public static IStudioCompilationPublicationService CreateCompilationService(
        IHardwareCompilationCoordinator compiler, ExternalPublicationBatch batch) =>
        new StudioCompilationPublicationService(compiler, CreatePublisher(batch));
}

internal sealed class ExternalArtifactProjectionPublisher : IStudioSnapshotPublisher
{
    private readonly ExternalPublicationBatch _batch;
    private readonly StudioSnapshotPublisher _publisher;

    public ExternalArtifactProjectionPublisher(ExternalPublicationBatch proposed)
    {
        _batch = ExternalProjectionRules.FreezeAndValidate(proposed);
        _publisher = new StudioSnapshotPublisher(new ExternalArtifactBundleExporter(_batch));
    }

    public Task<StudioPublicationReceipt> PublishAsync(
        StudioCompilerPublicationRequest request, string workspaceRoot,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request is null || request.ValidatedDesign is null ||
            request.ValidatedDesign.Design is null || request.Target is null ||
            request.ProjectId != _batch.ProjectId || request.BuildId != _batch.BuildId ||
            request.SourceDigest != _batch.SourceDigest ||
            request.BindingsLockDigest != _batch.BindingsLockDigest ||
            request.ValidatedDesign.CanonicalDigest != _batch.HwirDigest ||
            request.Target.ToolchainDigest != _batch.ToolchainDigest ||
            StudioCandidateEvidenceGate.TargetIdentity(request.Target) != _batch.TargetDigest)
            throw ExternalProjectionRules.Refuse("EXT1405",
                "Stale source/lock/HWIR/target/toolchain or build identity.");

        // The generic P13 publisher admits unqualified extra supplements and
        // lexical mapping proposals. EXT14 must instead publish exactly the
        // preapproved raw closure; unlisted files could escape its digest graph.
        if (request.Supplements is { Count: > 0 } || request.MappingCandidates is not null)
            throw ExternalProjectionRules.Refuse("EXT1408",
                "Unpinned supplements or mapping candidates cannot enter the EXT14 snapshot.");

        // The validated design record is caller-supplied. A matching *claimed*
        // digest is insufficient: independently re-encode the exact current
        // design with the normative domain-separated canonical HWIR codec.
        HwDesign frozenDesign;
        try
        {
            CanonicalHwirSerializer serializer = new CanonicalHwirSerializer();
            // Serialize verifies the claimed canonical digest; Deserialize creates
            // a detached design tree. The caller cannot change graph/source-map
            // bytes between this validation and asynchronous snapshot staging.
            frozenDesign = serializer.Deserialize(serializer.Serialize(request.ValidatedDesign));
        }
        catch (HwCanonicalException ex)
        {
            throw ExternalProjectionRules.Refuse("EXT1410",
                "HWIR canonical identity/encoding refused: " + ex.Code);
        }

        // Detach caller collections before validating them and passing them to
        // the asynchronous publisher. A stage/RTL array must not change after
        // the closure check. This is not an independent semantic admission.
        CompilationStageRecord[]? frozenStages = request.Stages?.ToArray();
        if (frozenStages is null ||
            StudioCandidateEvidenceGate.Stages(frozenStages) != StudioPublicationStatus.CandidateOnly)
            throw ExternalProjectionRules.Refuse("EXT1409",
                "External artifacts require completed HWIR validation with no blocked/refused stages.");

        RtlSourceFile[]? frozenFiles = request.Backend?.Files?.ToArray();
        if (request.Backend is not { Accepted: true } ||
            frozenFiles is null || frozenFiles.Length != _batch.Rtl.Count ||
            frozenFiles.Any(f => f is null) ||
            !frozenFiles.OrderBy(f => f.Path, StringComparer.Ordinal)
                .Select(f => new ExternalRtlPublicationPin(f.Path, f.Sha256))
                .SequenceEqual(_batch.Rtl))
            throw ExternalProjectionRules.Refuse("EXT1405",
                "RTL source path/hash closure does not match the pinned backend result.");

        // The underlying publisher additionally checks actual RTL content
        // hashes, source-map/graph bytes and immutable snapshot CAS.
        HardwareBackendResult frozenBackend = request.Backend with
        {
            Files = Array.AsReadOnly(frozenFiles)
        };
        return _publisher.PublishAsync(request with
        {
            ValidatedDesign = request.ValidatedDesign with { Design = frozenDesign },
            Backend = frozenBackend,
            Stages = Array.AsReadOnly(frozenStages)
        }, workspaceRoot, cancellationToken);
    }
}

internal sealed class ExternalArtifactBundleExporter(
    ExternalPublicationBatch batch) : IStudioArtifactBundleExporter
{
    private readonly IStudioArtifactBundleExporter _base = new StudioArtifactBundleExporter();

    public StudioExportBundle Export(HwDesign design, StudioExportOptions options,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StudioExportBundle original = _base.Export(design, options, cancellationToken);
        SortedDictionary<string, byte[]> files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach ((string? name, byte[]? bytes) in original.Files)
            files.Add(name, bytes);
        List<StudioArtifactReference> artifacts = original.Project.Artifacts.ToList();
        List<object> projected = new List<object>();

        for (int i = 0; i < batch.Artifacts.Count; i++)
        {
            ExternalRawPublicationArtifact artifact = batch.Artifacts[i];
            string role = artifact.Identity.Role;
            string suffix = role switch
            {
                "yosys-json" => ".json",
                "sby-report" or "eqy-report" or "mcy-report" => ".json",
                "vcd" => ".vcd",
                "fst" => ".fst",
                _ => ".bin" // v1 has no scoped report, CSR or IP-map kind
            };
            string output = $"ext14-{i:D3}-{role}{suffix}";
            byte[] bytes = (byte[])artifact.Bytes.Clone();
            if (!files.TryAdd(output, bytes))
                throw ExternalProjectionRules.Refuse("EXT1402", "Projected artifact name collision.");

            // Studio v1 understands Yosys, VCD and FST as data-only artifacts.
            // A formal raw report is indexed only when a strict formal candidate
            // receipt references it; VerificationReport remains no proof authority.
            string id = $"ext14-{i:D3}";
            bool formalReportReferenced = batch.FormalRuns?.Any(run => run.ReportArtifactId == id) == true;
            StudioArtifactKind? kind = role switch
            {
                "yosys-json" => StudioArtifactKind.YosysNetlist,
                "vcd" => StudioArtifactKind.VcdWaveform,
                "fst" => StudioArtifactKind.FstWaveform,
                "sby-report" or "eqy-report" or "mcy-report" when formalReportReferenced => StudioArtifactKind.VerificationReport,
                _ => (StudioArtifactKind?)null
            };
            if (kind.HasValue)
                artifacts.Add(new StudioArtifactReference(id, kind.Value, output,
                    artifact.Identity.Sha256, artifact.ByteLength, role switch
                    {
                        "yosys-json" or "sby-report" or "eqy-report" or "mcy-report" => "application/json",
                        "vcd" => "text/x-vcd",
                        _ => "application/octet-stream"
                    }));

            projected.Add(new
            {
                Id = id,
                Role = role,
                RawSourcePath = artifact.Identity.RelativePath,
                SnapshotFile = output,
                IndexedInStudioV1 = kind.HasValue,
                artifact.Identity.Sha256,
                artifact.ByteLength,
                artifact.Identity.FormatVersion,
                artifact.Identity.ProofScopeId,
                Tool = new
                {
                    artifact.Tool.ToolId,
                    artifact.Tool.Version,
                    artifact.Tool.ExecutableSha256,
                    artifact.Tool.SpdxLicense,
                    artifact.Tool.DistributionPolicy
                },
                Disposition = "candidateUnqualified"
            });
        }

        if (batch.FormalRuns is { Count: > 0 })
        {
            foreach (ExternalFormalRunCandidate run in batch.FormalRuns)
            {
                byte[] receipt = StudioVisualizationJson.Serialize(run);
                string path = $"ext14-formal-run-{run.ToolId}-{run.ProofScopeId}.json";
                if (!files.TryAdd(path, receipt))
                    throw ExternalProjectionRules.Refuse("EXT1412", "Formal receipt path collision.");
                artifacts.Add(new StudioArtifactReference(
                    $"ext14-formal-{run.ToolId}-{run.ProofScopeId}",
                    StudioArtifactKind.CandidateRunProvenance, path,
                    Convert.ToHexString(SHA256.HashData(receipt)).ToLowerInvariant(),
                    receipt.LongLength, "application/json"));
            }
        }

        // Unindexed, immutable diagnostic index. Exactly the same snapshot digest
        // calculation as the existing publisher covers its bytes and every raw file.
        byte[] graph = StudioVisualizationJson.Serialize(new
        {
            SchemaVersion = "cwstudio.external-projection/v1",
            batch.ProjectId,
            batch.BuildId,
            Disposition = "candidateUnqualified",
            EvidenceAuthority = "none",
            batch.SourceDigest,
            batch.BindingsLockDigest,
            batch.HwirDigest,
            batch.TargetDigest,
            batch.ToolchainDigest,
            Rtl = batch.Rtl.OrderBy(x => x.RelativePath, StringComparer.Ordinal)
                .Select((x, i) => new
                {
                    x.RelativePath,
                    x.Sha256,
                    SnapshotFile = $"rtl-{i:D3}.sv"
                }).ToArray(),
            Artifacts = projected,
            IndependentAttestation = batch.IndependentAttestation is null ? null : new
            {
                batch.IndependentAttestation.AuthorityId,
                batch.IndependentAttestation.RelativePath,
                batch.IndependentAttestation.Sha256,
                VerifiedByPublisher = false
            },
            Notice = "Raw tool output and an attestation pointer are unqualified. " +
                     "A report status, hash, syntax, or tool exit code does not establish C# to RTL equivalence."
        });
        if (!files.TryAdd("ext14-artifact-projection.json", graph))
            throw ExternalProjectionRules.Refuse("EXT1402", "Projection index collision.");

        // The core publisher replaces studio.project.json from Project and
        // retains canonical graph/source-map payload bytes from the base exporter.
        return original with
        {
            Project = original.Project with
            {
                Artifacts = artifacts.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray()
            },
            Files = files
        };
    }
}

internal static class ExternalProjectionRules
{
    private static readonly HashSet<string> Roles =
    [
        "yosys-json", "vcd", "fst", "sby-report", "eqy-report", "mcy-report",
        "csr-map", "ip-map"
    ];

    public static ExternalPublicationBatch FreezeAndValidate(ExternalPublicationBatch batch)
    {
        if (batch is null ||
            !Name(batch.ProjectId) || !Name(batch.BuildId) ||
            batch.Rtl is null || batch.Rtl.Count is < 1 or > 16 ||
            batch.Artifacts is null || batch.Artifacts.Count is < 1 or > 32)
            throw Refuse("EXT1401", "Invalid publication identity or inventory.");
        RequireDigest(batch.SourceDigest, "source");
        RequireDigest(batch.BindingsLockDigest, "bindings lock");
        RequireDigest(batch.HwirDigest, "HWIR");
        RequireDigest(batch.TargetDigest, "target");
        RequireDigest(batch.ToolchainDigest, "toolchain");

        HashSet<string> rtlPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ExternalRtlPublicationPin? rtl in batch.Rtl)
        {
            if (rtl is null || !PathIsSafe(rtl.RelativePath) ||
                !rtlPaths.Add(rtl.RelativePath) ||
                !rtl.RelativePath.EndsWith(".sv", StringComparison.OrdinalIgnoreCase) &&
                !rtl.RelativePath.EndsWith(".v", StringComparison.OrdinalIgnoreCase))
                throw Refuse("EXT1402", "Unsafe or duplicated RTL path.");
            RequireDigest(rtl.Sha256, "RTL");
        }

        Dictionary<string, ExternalRawPublicationArtifact> rawByPath = new Dictionary<string, ExternalRawPublicationArtifact>(
            StringComparer.OrdinalIgnoreCase);
        List<ExternalRawPublicationArtifact> frozenArtifacts = new List<ExternalRawPublicationArtifact>(batch.Artifacts.Count);
        long total = 0;
        foreach (ExternalRawPublicationArtifact? artifact in batch.Artifacts)
        {
            if (artifact is null || artifact.Identity is null || artifact.Tool is null)
                throw Refuse("EXT1401", "Null artifact or missing executable pin.");
            ValidateIdentity(artifact.Identity);
            if (rtlPaths.Contains(artifact.Identity.RelativePath))
                throw Refuse("EXT1402", "Raw tool output aliases a backend RTL input path.");
            if (artifact.Verified || artifact.Disposition != "candidateUnqualified")
                throw Refuse("EXT1407", "Unapproved verified/trust promotion flag.");
            if (artifact.Bytes is null || artifact.ByteLength is < 1 or > 32 * 1024 * 1024 ||
                artifact.Bytes.LongLength != artifact.ByteLength)
                throw Refuse("EXT1403", "Raw artifact byte length mismatch or limit exceeded.");
            total += artifact.ByteLength;
            if (total > 48L * 1024 * 1024)
                throw Refuse("EXT1403", "Raw payload limit (48 MiB) exceeded.");
            ExternalNativeToolPin tool = artifact.Tool;
            if (!Name(tool.ToolId) || !Token(tool.Version, 96) ||
                !Token(tool.SpdxLicense, 96) ||
                tool.DistributionPolicy is not ("noNativeRedistribution" or "redistributionReviewed"))
                throw Refuse("EXT1404", "Invalid executable, license or redistribution pin.");
            RequireDigest(tool.ExecutableSha256, "native executable");

            // Hash ONLY the detached bytes. Hashing caller-owned memory before
            // cloning permits a concurrent mutation to silently change the
            // unindexed SBY/EQY/MCY/CSR/IP payload after its hash check.
            ExternalRawPublicationArtifact frozen = artifact with { Bytes = (byte[])artifact.Bytes.Clone() };
            if (Sha(frozen.Bytes) != frozen.Identity.Sha256)
                throw Refuse("EXT1403", "Raw artifact SHA-256 mismatch after freeze.");
            if (!rawByPath.TryAdd(frozen.Identity.RelativePath, frozen))
                throw Refuse("EXT1402", "Duplicate source artifact path.");
            frozenArtifacts.Add(frozen);
        }

        if (batch.IndependentAttestation is { } proof)
        {
            if (!Name(proof.AuthorityId) || !PathIsSafe(proof.RelativePath) ||
                rawByPath.ContainsKey(proof.RelativePath) ||
                rtlPaths.Contains(proof.RelativePath))
                throw Refuse("EXT1406", "Attestation pointer is unsafe or aliases raw output.");
            RequireDigest(proof.Sha256, "independent attestation pointer");
        }

        // Freeze order is deterministic; all bytes were checked AFTER detaching.
        ExternalRawPublicationArtifact[] byRole = frozenArtifacts.OrderBy(x => x.Identity.Role, StringComparer.Ordinal)
            .ThenBy(x => x.Identity.RelativePath, StringComparer.Ordinal).ToArray();
        ExternalPublicationBatch frozenBatch = batch with
        {
            Rtl = Array.AsReadOnly(batch.Rtl.OrderBy(x => x.RelativePath, StringComparer.Ordinal)
                .ToArray()),
            Artifacts = Array.AsReadOnly(byRole)
        };
        if (batch.FormalRuns is { Count: > 0 })
            frozenBatch = frozenBatch with { FormalRuns = FreezeFormalRuns(frozenBatch) };
        return frozenBatch;
    }

    private static IReadOnlyList<ExternalFormalRunCandidate> FreezeFormalRuns(ExternalPublicationBatch batch)
    {
        if (batch.FormalRuns is null || batch.FormalRuns.Count > 16)
            throw Refuse("EXT1411", "Invalid formal candidate inventory.");
        Dictionary<string, ExternalRawPublicationArtifact> ids = batch.Artifacts.Select((a, i) => (a, id: $"ext14-{i:D3}"))
            .ToDictionary(x => x.id, x => x.a, StringComparer.Ordinal);
        HashSet<string> scopes = new HashSet<string>(StringComparer.Ordinal);
        List<ExternalFormalRunCandidate> result = new List<ExternalFormalRunCandidate>();
        foreach (ExternalFormalRunCandidate? candidate in batch.FormalRuns)
        {
            if (candidate is null || candidate.SchemaVersion != "cwstudio.formal-run-candidate/v1" ||
                candidate.ProjectId != batch.ProjectId || candidate.BuildId != batch.BuildId ||
                candidate.Disposition != "candidateUnqualified" ||
                candidate.ToolId is not ("sby" or "eqy" or "mcy") ||
                !Token(candidate.ToolVersion, 96) || !Token(candidate.ProofScopeId, 100) ||
                !Token(candidate.Mode, 96) || !Token(candidate.Engine, 96) ||
                !Token(candidate.TopModule, 100) || !Token(candidate.ClaimedStatus, 96) ||
                candidate.ExitCode is < -1 or > 255 || !scopes.Add(candidate.ToolId + ":" + candidate.ProofScopeId) ||
                candidate.PropertyIds is null || candidate.PropertyIds.Count is < 1 or > 256 ||
                candidate.AssumptionIds is null || candidate.AssumptionIds.Count > 256 ||
                candidate.Witnesses is null || candidate.Witnesses.Count > 256)
                throw Refuse("EXT1411", "Malformed or ambiguous formal candidate.");
            foreach (string digest in new[] { candidate.ToolExecutableSha256, candidate.PropertySetSha256,
                         candidate.SourceDigest, candidate.BindingsLockDigest, candidate.HwirDigest,
                         candidate.TargetDigest, candidate.ToolchainDigest, candidate.ReportSha256 })
                RequireDigest(digest, "formal candidate");
            if (candidate.ToolId == "mcy")
            {
                if (candidate.MutationSuiteSha256 is null)
                    throw Refuse("EXT1411", "MCY candidate requires a mutation-suite digest.");
                RequireDigest(candidate.MutationSuiteSha256, "mutation suite");
            }
            else if (candidate.MutationSuiteSha256 is not null)
                throw Refuse("EXT1411", "Mutation-suite identity is supported only for MCY candidates.");
            if (candidate.SourceDigest != batch.SourceDigest || candidate.BindingsLockDigest != batch.BindingsLockDigest ||
                candidate.HwirDigest != batch.HwirDigest || candidate.TargetDigest != batch.TargetDigest ||
                candidate.ToolchainDigest != batch.ToolchainDigest)
                throw Refuse("EXT1411", "Formal candidate compile identity mismatch.");
            if (!ids.TryGetValue(candidate.ReportArtifactId, out ExternalRawPublicationArtifact? report) ||
                report.Identity.Role != candidate.ToolId + "-report" || report.Tool.ToolId != candidate.ToolId ||
                report.Tool.Version != candidate.ToolVersion || report.Tool.ExecutableSha256 != candidate.ToolExecutableSha256 ||
                report.Identity.ProofScopeId != candidate.ProofScopeId || report.Identity.Sha256 != candidate.ReportSha256 ||
                report.ByteLength != candidate.ReportByteLength || candidate.ReportByteLength != report.Bytes.LongLength)
                throw Refuse("EXT1411", "Formal report pin, tool, or scope mismatch.");
            try
            {
                using JsonDocument doc = JsonDocument.Parse(report.Bytes);
                JsonElement root = doc.RootElement;
                if (root.GetProperty("toolId").GetString() != candidate.ToolId ||
                    root.GetProperty("proofScopeId").GetString() != candidate.ProofScopeId)
                    throw Refuse("EXT1411", "Formal report declares a different tool or proof scope.");
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            { throw Refuse("EXT1411", "Formal report must contain toolId and proofScopeId."); }
            ValidateLinks(candidate.ReferenceRtlArtifacts, batch.Rtl, "reference RTL");
            ValidateLinks(candidate.ImplementationRtlArtifacts, batch.Rtl, "implementation RTL");
            foreach (ExternalFormalWitnessLink? witness in candidate.Witnesses)
                if (witness is null || !ids.TryGetValue(witness.ArtifactId, out ExternalRawPublicationArtifact? w) ||
                    w.Identity.Role is not ("vcd" or "fst") || w.Identity.Sha256 != witness.Sha256 ||
                    w.ByteLength != witness.ByteLength || !candidate.PropertyIds.Contains(witness.PropertyId, StringComparer.Ordinal))
                    throw Refuse("EXT1411", "Witness is not linked to a pinned waveform/property.");
            result.Add(candidate with { PropertyIds = Array.AsReadOnly(candidate.PropertyIds.ToArray()),
                AssumptionIds = Array.AsReadOnly(candidate.AssumptionIds.ToArray()),
                ReferenceRtlArtifacts = Array.AsReadOnly(candidate.ReferenceRtlArtifacts.ToArray()),
                ImplementationRtlArtifacts = Array.AsReadOnly(candidate.ImplementationRtlArtifacts.ToArray()),
                Witnesses = Array.AsReadOnly(candidate.Witnesses.ToArray()) });
        }
        return Array.AsReadOnly(result.ToArray());

        static void ValidateLinks(IReadOnlyList<ExternalFormalArtifactLink>? links,
            IReadOnlyList<ExternalRtlPublicationPin> rtl, string label)
        {
            if (links is null || links.Count is < 1 or > 16) throw Refuse("EXT1411", "Missing " + label + ".");
            foreach (ExternalFormalArtifactLink? link in links)
            {
                if (link is null || !int.TryParse(link.ArtifactId.Replace("rtl-", ""), out int i) ||
                    i < 0 || i >= rtl.Count || link.ArtifactId != $"rtl-{i:D3}" || rtl[i].Sha256 != link.Sha256)
                    throw Refuse("EXT1411", "Unpinned " + label + " link.");
            }
        }
    }

    public static void ValidateIdentity(ExternalToolPublicationItem item)
    {
        if (item is null || !Roles.Contains(item.Role) ||
            !PathIsSafe(item.RelativePath) ||
            item.FormatVersion is not null && !Token(item.FormatVersion, 96) ||
            item.ProofScopeId is not null && !Name(item.ProofScopeId))
            throw Refuse("EXT1402", "Unsupported role, path, format or proof scope.");
        RequireDigest(item.Sha256, "raw output");
        bool extensionAllowed = item.Role switch
        {
            "yosys-json" => Ends(item.RelativePath, ".json"),
            "vcd" => Ends(item.RelativePath, ".vcd"),
            "fst" => Ends(item.RelativePath, ".fst"),
            "sby-report" or "eqy-report" or "mcy-report" =>
                Ends(item.RelativePath, ".json", ".txt", ".log", ".xml"),
            "csr-map" or "ip-map" =>
                Ends(item.RelativePath, ".json", ".csv", ".yaml", ".yml", ".xml", ".lock"),
            _ => false
        };
        if (!extensionAllowed)
            throw Refuse("EXT1402", "Raw artifact extension is not valid for the declared role.");
        if (item.Role is "sby-report" or "eqy-report" or "mcy-report" &&
            !Name(item.ProofScopeId))
            throw Refuse("EXT1406", "Formal output requires a precise proof scope ID.");
    }

    private static bool Ends(string path, params string[] extensions) =>
        extensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    private static bool Name(string? value) =>
        value is { Length: >= 1 and <= 100 } &&
        value.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
            or >= '0' and <= '9' or '_' or '-');

    private static bool Token(string? value, int limit) =>
        value is { Length: >= 1 } && value.Length <= limit &&
        value.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
            or >= '0' and <= '9' or '.' or '_' or '-' or '+');

    private static bool PathIsSafe(string? path) =>
        path is { Length: >= 1 and <= 240 } && !path.Contains('\\') &&
        path.Split('/').All(segment =>
            segment is { Length: >= 1 and <= 100 } && segment is not ("." or "..") &&
            segment.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
                or >= '0' and <= '9' or '.' or '_' or '-'));

    public static void RequireDigest(string? value, string label)
    {
        if (value is not { Length: 64 } ||
            !value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw Refuse("EXT1403", "Invalid lower-case SHA-256 for " + label + ".");
    }

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static StudioVisualizationException Refuse(string code, string reason) =>
        new(code + ": " + reason);
}
