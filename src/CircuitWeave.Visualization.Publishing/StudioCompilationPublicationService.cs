using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.PassExecution;
using CircuitWeave.Orchestration.External.Acceptance;
using CircuitWeave.Visualization;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>
/// Compiler integration, not a second executor or evidence authority.
/// Accepted compilation cannot be repackaged as a candidate, and research
/// cannot obtain an accepted result by calling CompileAsync.
/// </summary>
public sealed class StudioCompilationPublicationService(
    IHardwareCompilationCoordinator compiler,
    IStudioSnapshotPublisher publisher) : IStudioCompilationPublicationService
{
    public async Task<StudioCompilationPublicationResult> CompileAndPublishAsync(
        HardwareCompilationRequest request, string projectId, string title,
        string buildId, string workspaceRoot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        HardwareCompilationResult result = await compiler.CompileAsync(request, cancellationToken)
            .ConfigureAwait(false);
        if (!result.Accepted || result.ValidatedDesign is null)
            return new(result, null,
                "CWSP0101: CompileAsync did not promote a validated design; use the separate research lifecycle for candidate diagnostics.");
        // This publisher is expressly candidate-only. A genuinely promoted
        // compiler result requires a different independently attested consumer
        // contract, not a forged CandidateOnly status or a stripped proof stage.
        return new(result, null,
            "CWSP0103: Promoted compilation cannot be represented by the candidate-only Studio v1 publication contract.");
    }

    public async Task<StudioCandidatePublicationResult> ResearchAndPublishCandidateAsync(
        HardwareCompilationRequest request, string projectId, string title,
        string buildId, string workspaceRoot,
        IReadOnlyList<StudioCandidateRawReport>? rawReports = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Sha256(request.Source?.SourceInputsDigest) ||
            !Sha256(request.Binding?.Source?.SourceDigest) ||
            !Sha256(request.Binding?.Source?.SymbolDigest) ||
            !Sha256(request.OwnedSourceClosure?.PrimaryAssemblyDigest) ||
            !Sha256(request.Target?.ToolchainDigest) ||
            request.Source?.Toolchain is null ||
            string.IsNullOrWhiteSpace(request.Source.Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(request.Source.Toolchain.LanguageVersion) ||
            string.IsNullOrWhiteSpace(request.Source.Toolchain.BackendId))
            return new(null, null,
                "CWSP0901: Candidate publication requires source/symbol/input and target toolchain SHA-256 pins.");

        // Capture the pointer BEFORE invoking the compiler. The publisher will
        // compare it under its workspace lock: a concurrent build cannot silently
        // replace a project updated while research was running.
        string? pointerDigest;
        bool requireMissing;
        try
        {
            if (string.IsNullOrWhiteSpace(workspaceRoot) ||
                !Path.IsPathFullyQualified(workspaceRoot) || !Directory.Exists(workspaceRoot) ||
                LinkedDirectoryChain(workspaceRoot))
                return new(null, null, "CWSP0902: Existing, nonlinked absolute publication workspace required.");
            string manifest = Path.Combine(workspaceRoot, "studio.project.json");
            requireMissing = !File.Exists(manifest);
            if (!requireMissing)
            {
                if ((File.GetAttributes(manifest) & FileAttributes.ReparsePoint) != 0)
                    return new(null, null, "CWSP0902: Existing Studio pointer is a symlink.");
                byte[] current = await StudioCurrentSnapshotIntegrity.ReadManifestAsync(manifest, cancellationToken)
                    .ConfigureAwait(false);
                pointerDigest = Sha(current);
            }
            else
                pointerDigest = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(null, null, "CWSP0902: Unable to read immutable publication pointer: " + ex.GetType().Name);
        }

        HardwareCandidateResearchResult candidate = await compiler.ResearchCandidateAsync(
            request, cancellationToken).ConfigureAwait(false);
        if (candidate.Status != HardwareCandidateStatus.Candidate ||
            candidate.ValidatedDesign is null || candidate.CandidateRtl is null ||
            candidate.ValidatedDesign.Diagnostics is null ||
            candidate.CandidateRtl.Files is null ||
            candidate.CandidateRtl.Diagnostics is null ||
            candidate.Diagnostics is null || candidate.Stages is null)
            return new(candidate, null,
                "CWSP0903: Research refused before complete validated HWIR and candidate RTL; stable pointer unchanged.");

        try
        {
            // Detach the in-memory producer graph using the existing normative
            // codec, rather than trusting a Studio preview digest.
            CanonicalHwirSerializer codec = new CanonicalHwirSerializer();
            // hwp-scalar-v1 emits a historical semantic admission digest, not
            // the normative domain-separated HWIR wire identity. Keep the
            // validator's digest for EXT15 and the codec digest for exact bytes.
            string codecDigest = codec.ComputeSha256(candidate.ValidatedDesign.Design);
            byte[] canonical = codec.Serialize(candidate.ValidatedDesign with
            {
                CanonicalDigest = codecDigest
            });
            HwValidatedDesign design = candidate.ValidatedDesign with
            {
                Design = codec.Deserialize(canonical),
                Diagnostics = Array.AsReadOnly(candidate.ValidatedDesign.Diagnostics.ToArray())
            };
            RtlSourceFile[] rtl = candidate.CandidateRtl.Files.ToArray();
            string rtlSetDigest = HardwareCompilationCoordinator.ComputeRtlSetDigest(rtl);
            HardwareBackendResult frozenBackend = candidate.CandidateRtl with
            {
                Files = Array.AsReadOnly(rtl),
                Diagnostics = Array.AsReadOnly(candidate.CandidateRtl.Diagnostics.ToArray())
            };
            CompilationStageRecord[] stages = candidate.Stages.ToArray();
            HardwareCandidateResearchResult frozen = candidate with
            {
                ValidatedDesign = design,
                CandidateRtl = frozenBackend,
                Stages = Array.AsReadOnly(stages),
                Diagnostics = Array.AsReadOnly(candidate.Diagnostics.ToArray())
            };
            Ext15PreflightReport preflight = Ext15CandidatePublicationPreflight.Inspect(
                frozen, Ext15CandidatePublicationPreflight.CandidateTrust,
                design.CanonicalDigest, rtlSetDigest);
            if (preflight.Disposition != Ext15PreflightDisposition.CandidateOnly)
                return new(candidate, null,
                    preflight.DiagnosticCode + ": " + preflight.Message);

            // The exact canonical HWIR bytes and emitted RTL are distinct from
            // the Studio structural preview. No proof artifact is synthesized.
            List<StudioSupplementArtifact> supplements = new List<StudioSupplementArtifact>();
            Add("cw-int09-hwir", "cw-int09-canonical-hwir.json", canonical);
            if ((candidate.PassJournal is null) != (candidate.PassJournalInputSnapshot is null))
                return new(candidate, null,
                    "CWSP0905: Pass journal and retained canonical snapshot must be present together.");
            if (candidate.PassJournal is { } passJournal)
            {
                // Validate before writing *any* new snapshot. The journal is an
                // unqualified pass observation and cannot grant functional proof.
                if (candidate.PassJournalInputSnapshot is not { } inputSnapshot ||
                    stages.Length != Enum.GetValues<CompilationStage>().Length)
                    return new(candidate, null,
                        "CWSP0905: Pass journal has no retained canonical input snapshot or complete stage set.");
                byte[] passBytes = HardwarePassJournalCodec.Serialize(passJournal, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!passBytes.AsSpan().SequenceEqual(inputSnapshot.CopyJournalBytes()))
                    return new(candidate, null,
                        "CWSP0905: Journal differs from the retained producer snapshot.");
                HardwarePassExecutionJournal frozenPass =
                    HardwarePassJournalCodec.Deserialize(passBytes, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                byte[] originalCanonicalBytes = inputSnapshot.CopyCanonicalBytes();
                byte[] postCanonicalBytes = inputSnapshot.CopyPostCanonicalBytes();
                string normalizedDigest = codec.ComputeSha256(design.Design with { Evidence = [] });
                byte[] normalizedCandidate = codec.Serialize(design with
                {
                    Design = design.Design with { Evidence = [] },
                    CanonicalDigest = normalizedDigest
                });
                if (!postCanonicalBytes.AsSpan().SequenceEqual(normalizedCandidate))
                    return new(candidate, null,
                        "CWSP0905: Candidate HWIR differs from the retained producer snapshot.");
                HardwarePassJournalCodec.RequireOriginal(frozenPass, originalCanonicalBytes);
                cancellationToken.ThrowIfCancellationRequested();
                HardwarePassJournalCodec.RequireCandidate(frozenPass, design.Design);
                cancellationToken.ThrowIfCancellationRequested();
                CompilationStageRecord passStage =
                    stages[(int)CompilationStage.HardwareIrValidation];
                if (passStage.Stage != CompilationStage.HardwareIrValidation ||
                    passStage.Status != CompilationStageStatus.Completed ||
                    !string.Equals(passStage.Message,
                        HardwarePassJournalCodec.CompletedStageMessage(frozenPass),
                        StringComparison.Ordinal))
                    return new(candidate, null,
                        "CWSP0905: Pass journal SHA and exact completion message are not bound to the completed HWIR validation stage.");
                Add("cw-int07-pass-journal", "cw-int07-pass-journal.json", passBytes);
            }
            Add("cw-int09-journal", "cw-int09-stages.json", StudioVisualizationJson.Serialize(new
            {
                SchemaVersion = "cw-int-09.stage-journal/v1",
                Disposition = "candidateUnqualified",
                Stages = stages,
                Verification = new
                {
                    Status = "notRun",
                    EvidenceAuthority = "none",
                    Reason = "ResearchCandidateAsync does not invoke the independent P06 ladder."
                },
                Preflight = preflight
            }));
            Add("cw-int09-diagnostics", "cw-int09-diagnostics.json", StudioVisualizationJson.Serialize(new
            {
                SchemaVersion = "cw-int-09.diagnostics/v1",
                Disposition = "candidateUnqualified",
                Diagnostics = frozen.Diagnostics,
                BackendDiagnostics = frozenBackend.Diagnostics
            }));
            Add("cw-int09-pins", "cw-int09-pins.json", StudioVisualizationJson.Serialize(new
            {
                SchemaVersion = "cw-int-09.pins/v1",
                Disposition = "candidateUnqualified",
                SourceInputsSha256 = request.Source.SourceInputsDigest,
                request.Binding.Source.SourceDigest,
                request.Binding.Source.SymbolDigest,
                OwnedAssemblySha256 = request.OwnedSourceClosure?.PrimaryAssemblyDigest,
                HwirSemanticAdmissionDigest = design.CanonicalDigest,
                HwirCodecDigest = codecDigest,
                HwirFileSha256 = Sha(canonical),
                RtlSetSha256 = rtlSetDigest,
                Rtl = rtl.OrderBy(x => x.Path, StringComparer.Ordinal)
                    .Select(x => new { OriginalRelativePath = x.Path, x.Sha256, ByteLength = Encoding.UTF8.GetByteCount(x.Content) })
                    .ToArray(),
                Target = new
                {
                    request.Target.Name,
                    request.Target.Family,
                    request.Target.Backend,
                    request.Target.Technology,
                    request.Target.ToolchainDigest
                },
                Toolchain = request.Source.Toolchain,
                Backend = new
                {
                    request.BackendOptions.BackendId,
                    request.BackendOptions.ToolchainPath,
                    LoweringDigestClaim = frozenBackend.LoweringDigest,
                    NativeExecutionIndependentlyAttested = false
                },
                BindingsLockDigest = request.BindingLock is null ? null :
                    CircuitWeave.Bindings.HardwareBindingLockCodec.Sha256(request.BindingLock)
            }));

            // External reports have no evidence authority, even when the raw
            // bytes contain a success string. Keep them unindexed in Studio v1.
            if (rawReports is { Count: > 16 })
                return new(candidate, null, "CWSP0904: Too many external raw reports.");
            HashSet<string> originalPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> reportIds = new HashSet<string>(StringComparer.Ordinal);
            List<object> index = new List<object>();
            int i = 0;
            foreach (StudioCandidateRawReport report in (rawReports ?? [])
                .OrderBy(x => x?.Id, StringComparer.Ordinal))
            {
                if (report is null || !SafeName(report.Id) ||
                    !SafeRelativePath(report.OriginalRelativePath) ||
                    !reportIds.Add(report.Id) || !originalPaths.Add(report.OriginalRelativePath) ||
                    !Sha256(report.Sha256) || report.Bytes is null ||
                    report.Bytes.Length is < 1 or > 32 * 1024 * 1024 ||
                    !SafeName(report.ToolId) || string.IsNullOrWhiteSpace(report.ToolVersion) ||
                    report.ToolVersion.Length > 128 || !Sha256(report.ToolBinarySha256))
                    return new(candidate, null,
                        "CWSP0904: Duplicate, unsafe, stale or unpinned external raw report.");
                byte[] reportBytes = (byte[])report.Bytes.Clone();
                if (Sha(reportBytes) != report.Sha256)
                    return new(candidate, null,
                        "CWSP0904: Duplicate, unsafe, stale or unpinned external raw report.");
                string file = $"cw-int09-raw-{i++:D3}.bin";
                supplements.Add(new StudioSupplementArtifact(
                    "cw-int09-raw-" + (i - 1).ToString("D3"),
                    StudioArtifactKind.CandidateRunProvenance, file,
                    reportBytes, report.Sha256, Unindexed: true));
                index.Add(new
                {
                    report.Id,
                    report.OriginalRelativePath,
                    SnapshotName = file,
                    report.Sha256,
                    ByteLength = reportBytes.LongLength,
                    report.ToolId,
                    report.ToolVersion,
                    ToolBinarySha256Claim = report.ToolBinarySha256,
                    EvidenceAuthority = "none",
                    Disposition = "candidateUnqualified"
                });
            }
            if (index.Count > 0)
            {
                byte[] indexBytes = StudioVisualizationJson.Serialize(new
                {
                    SchemaVersion = "cw-int-09.raw-reports/v1",
                    Disposition = "candidateUnqualified",
                    Reports = index
                });
                supplements.Add(new StudioSupplementArtifact("cw-int09-raw-index",
                    StudioArtifactKind.CandidateRunProvenance,
                    "cw-int09-raw-index.json", indexBytes, Sha(indexBytes), Unindexed: true));
            }

            cancellationToken.ThrowIfCancellationRequested();
            StudioCompilerPublicationRequest publication = new(
                projectId, title, buildId, design, request.Target, Array.AsReadOnly(stages),
                frozenBackend, supplements,
                SourceDigest: request.Source.SourceInputsDigest,
                BindingsLockDigest: request.BindingLock is null ? null :
                    CircuitWeave.Bindings.HardwareBindingLockCodec.Sha256(request.BindingLock),
                ExpectedManifestSha256: pointerDigest,
                RequireMissingManifest: requireMissing);
            StudioPublicationReceipt receipt = await publisher.PublishAsync(
                publication, workspaceRoot, cancellationToken).ConfigureAwait(false);
            if (receipt.Status != StudioPublicationStatus.CandidateOnly)
                return new(candidate, null,
                    "CWSP0905: Publisher did not return candidate-only status; inspect workspace pointer before retry.");
            return new(candidate, receipt, null);

            void Add(string id, string file, byte[] bytes) =>
                supplements.Add(new StudioSupplementArtifact(id,
                    StudioArtifactKind.CandidateRunProvenance, file, bytes, Sha(bytes)));
        }
        catch (Exception ex) when (ex is StudioVisualizationException or
            HwCanonicalException or ArgumentException or IOException or
            UnauthorizedAccessException or InvalidOperationException)
        {
            return new(candidate, null,
                "CWSP0905: Candidate publication refused: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static bool LinkedDirectoryChain(string path)
    {
        for (DirectoryInfo? folder = new DirectoryInfo(Path.GetFullPath(path));
            folder is not null; folder = folder.Parent)
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                return true;
        return false;
    }

    private static bool Sha256(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static bool SafeName(string? value) => value is { Length: >= 1 and <= 64 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool SafeRelativePath(string? value) =>
        value is { Length: >= 1 and <= 240 } &&
        !Path.IsPathRooted(value) && !value.Contains('\\') &&
        !value.Contains(':') && !value.Any(char.IsControl) &&
        value.Split('/').All(segment => segment is not ("" or "." or ".."));
}
