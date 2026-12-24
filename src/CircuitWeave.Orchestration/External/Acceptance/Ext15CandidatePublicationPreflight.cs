using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Orchestration.External.Acceptance;

/// <summary>
/// Read-only EXT15 candidate publication preflight. This is deliberately NOT an
/// evidence authority. In particular, no result type here can express Accepted.
/// The independent P02 evidence gate and P06 ladder retain sole promotion ownership.
/// </summary>
public static class Ext15CandidatePublicationPreflight
{
    public const string SchemaVersion = "cwext15.candidate-preflight/v1";
    public const string CandidateTrust = "candidateUnqualified";

    /// <summary>
    /// Checks the exact stage order and immutable candidate bytes before a producer
    /// considers candidate-only publication. Caller-provided stage/trust claims
    /// are never promoted into independent verification or binding authorization.
    /// </summary>
    public static Ext15PreflightReport Inspect(
        HardwareCandidateResearchResult? candidate,
        string? declaredTrust,
        string? expectedHwirSha256,
        string? expectedRtlSetSha256)
    {
        static Ext15PreflightReport Block(string code, string reason) =>
            new(SchemaVersion, Ext15PreflightDisposition.Blocked, code, reason, null, null);

        if (!string.Equals(declaredTrust, CandidateTrust, StringComparison.Ordinal))
            return Block("CWEXT1501",
                "Unknown or elevated trust claim: only candidateUnqualified is supported.");
        if (!Sha(expectedHwirSha256) || !Sha(expectedRtlSetSha256))
            return Block("CWEXT1502", "Both external expected SHA-256 pins are mandatory.");
        if (candidate is null || candidate.Status != HardwareCandidateStatus.Candidate ||
            candidate.CandidateRtl is null || candidate.ValidatedDesign is null)
            return Block("CWEXT1503", "A complete candidate research result is required.");
        if (candidate.Diagnostics is null ||
            candidate.Diagnostics.Any(d => d is null || d.Severity == HwDiagnosticSeverity.Error))
            return Block("CWEXT1504", "Candidate diagnostics are absent or contain an error.");

        // ResearchCandidateAsync intentionally never performs binding promotion,
        // independent verification or evidence promotion. Completed in any of those
        // positions is a contradiction, not an upgrade in trust.
        CompilationStage[] all = Enum.GetValues<CompilationStage>();
        CompilationStageStatus[] expected = new[]
        {
            CompilationStageStatus.NotRun,
            CompilationStageStatus.Completed,
            CompilationStageStatus.Completed,
            CompilationStageStatus.Completed,
            CompilationStageStatus.Completed,
            CompilationStageStatus.NotRun,
            CompilationStageStatus.NotRun
        };
        if (all.Length != expected.Length || candidate.Stages is null ||
            candidate.Stages.Count != all.Length ||
            candidate.Stages.Where((s, i) =>
                s is null || s.Stage != all[i] || s.Status != expected[i] ||
                string.IsNullOrWhiteSpace(s.Message)).Any())
            return Block("CWEXT1505", "Missing, reordered, contradictory or unknown stage.");

        if (!Sha(candidate.ValidatedDesign.CanonicalDigest) ||
            candidate.ValidatedDesign.CanonicalDigest != expectedHwirSha256)
            return Block("CWEXT1506", "Candidate HWIR identity is stale or mismatched.");

        // A caller can freely construct HwValidatedDesign with an arbitrary 64-hex
        // digest (including one of a Studio preview). Matching two caller-provided
        // strings does not prove that the underlying HWIR was ever validated.
        // Re-run the OWN semantic validator and compare the canonical identity.
        // This only checks semantic admission, NOT source/lock proof or equivalence.
        HwDesign? design = candidate.ValidatedDesign.Design;
        if (design is null || design.Toolchain is null ||
            design.Evidence is null || design.Evidence.Count > 128 ||
            design.Modules is null || design.Modules.Count is < 1 or > 81 ||
            design.Modules.Any(m => m is null ||
                m.Nodes is null || m.Nodes.Count > FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances ||
                m.Ports is null || m.Ports.Count > 128 ||
                m.Instances is null || m.Instances.Count > 128) ||
            candidate.ValidatedDesign.Diagnostics is null ||
            candidate.ValidatedDesign.Diagnostics.Any(d => d is null ||
                d.Severity == HwDiagnosticSeverity.Error))
            return Block("CWEXT1510",
                "Candidate has no bounded independently revalidated HWIR semantics.");
        try
        {
            IHardwareIrValidator semantic = design.Toolchain.HardwareLanguageProfile
                == "hwp-scalar-v1"
                ? new ScalarCombinationalHardwareIrValidator()
                : new FailClosedHardwareIrValidator();
            HwValidationResult checkedDesign = semantic.Validate(design);
            if (!checkedDesign.Accepted || checkedDesign.Validated is null ||
                checkedDesign.Diagnostics is null ||
                checkedDesign.Diagnostics.Any(d => d is null ||
                    d.Severity == HwDiagnosticSeverity.Error) ||
                checkedDesign.Validated.CanonicalDigest !=
                    candidate.ValidatedDesign.CanonicalDigest)
                return Block("CWEXT1510",
                    "HWIR canonical identity or real semantic admission differs from the claim.");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Malformed in-memory graph, stale writer or invalid subtype must not
            // escape to a caller that might retry publishing partial artifacts.
            return Block("CWEXT1510",
                "HWIR semantic revalidation failed closed.");
        }
        if (!candidate.CandidateRtl.Accepted ||
            candidate.CandidateRtl.Diagnostics is null ||
            candidate.CandidateRtl.Diagnostics.Any(d =>
                d is null || d.Severity == HwDiagnosticSeverity.Error))
            return Block("CWEXT1507", "Backend candidate emission failed or reported errors.");

        string computed;
        try
        {
            computed = HardwareCompilationCoordinator.ComputeRtlSetDigest(
                candidate.CandidateRtl.Files);
        }
        catch (ArgumentException)
        {
            return Block("CWEXT1508", "Candidate RTL file content, paths or hashes are invalid.");
        }

        if (computed != expectedRtlSetSha256)
            return Block("CWEXT1509", "Exact RTL set differs from the independently pinned set.");

        return new Ext15PreflightReport(SchemaVersion,
            Ext15PreflightDisposition.CandidateOnly, "CWEXT1500",
            "Candidate file integrity only; source/lock freshness, native EDA, " +
            "independent equivalence, provider proof and accepted publication NOT RUN.",
            expectedHwirSha256, computed);
    }

    private static bool Sha(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

/// <summary>No Accepted state: release authority cannot be inferred from a DTO.</summary>
public enum Ext15PreflightDisposition { Blocked, CandidateOnly }

public sealed record Ext15PreflightReport(
    string SchemaVersion,
    Ext15PreflightDisposition Disposition,
    string DiagnosticCode,
    string Message,
    string? HwirSha256,
    string? RtlSetSha256)
{
    public bool Accepted => false;
}
