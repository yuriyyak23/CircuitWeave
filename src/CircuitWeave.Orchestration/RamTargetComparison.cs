using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace CircuitWeave.Orchestration;

/// <summary>One issued physical result and its optional independently bound target observation.</summary>
public sealed record RamRankingCandidate(CompilationResult<ClockedCompilationOutcome> Compilation,
    RamEvidenceImport.TargetObservation? Observation)
{
    [JsonIgnore]
    public RamEquivalencePair? Equivalence { get; init; }
}

public sealed record RamEquivalencePair(RamEvidenceImport.EquivalenceObservation Reference,
    RamEvidenceImport.EquivalenceObservation Implementation, string ExpectedConstraintsSha256);

public sealed record RamEquivalenceReview(RamEvidenceImport.EquivalenceObservation Reference,
    RamEvidenceImport.EquivalenceObservation Implementation, string ConstraintsSha256)
{
    public string Status => "NotRun";
}

public sealed record RamTargetRanking(string Status, string Reason,
    ImmutableArray<string> Selections, ImmutableArray<string> Objectives,
    ImmutableArray<string> ParetoSelections,
    ImmutableArray<RamEvidenceImport.TargetObservation> OrderedObservations)
{
    [JsonIgnore]
    public ImmutableDictionary<string, RamEquivalenceReview> EquivalenceReviews { get; internal init; } =
        ImmutableDictionary<string, RamEquivalenceReview>.Empty;
}

/// <summary>Ranks only exact issued candidates with complete comparable target observations.
/// A missing observation leaves target ranking unrun; structural ranking remains available separately.</summary>
public static class RamTargetComparison
{
    public static RamTargetRanking Rank(IEnumerable<RamRankingCandidate> candidates,
        ImmutableArray<string> priorities, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (priorities.IsDefaultOrEmpty || priorities.Length > 8 ||
            priorities.Distinct(StringComparer.Ordinal).Count() != priorities.Length ||
            priorities.Any(p => p is not ("latencyCycles" or "initiationIntervalCycles" or
                "lut" or "dsp" or "bram" or "areaUm2" or "powerW" or "fmaxHz")))
            throw new ArgumentException("Expected distinct measured target objectives.", nameof(priorities));

        token.ThrowIfCancellationRequested();
        int maximumRows = RamCapacitySearch.MaximumPairs + RamExplorationCapabilities.Current.BaseSelections.Length;
        List<RamRankingCandidate> inventory = new List<RamRankingCandidate>();
        foreach (RamRankingCandidate candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (inventory.Count >= maximumRows)
                throw new ArgumentException("Candidate inventory exceeds the ranking budget.", nameof(candidates));
            inventory.Add(candidate);
        }
        RamRankingCandidate[] rows = inventory.ToArray();
        if (rows.Length == 0 || rows.Length > maximumRows)
            throw new ArgumentException("Expected a bounded nonempty candidate inventory.", nameof(candidates));
        HashSet<string> selections = new HashSet<string>(StringComparer.Ordinal);
        HashSet<(string Hwir, string Rtl)> implementations = new();
        List<RamEvidenceImport.TargetObservation> observations = new List<RamEvidenceImport.TargetObservation>();
        ImmutableDictionary<string, RamEquivalenceReview>.Builder reviews = ImmutableDictionary.CreateBuilder<string, RamEquivalenceReview>(StringComparer.Ordinal);
        foreach (RamRankingCandidate row in rows)
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(row);
            CompilationResult<ClockedCompilationOutcome> compilation = row.Compilation;
            ArgumentNullException.ThrowIfNull(compilation);
            (ClockedCandidate? issued, HWIR.HwValidatedDesign _) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
            string digest = RamEvidenceImport.DigestOpened(compilation, issued);
            CompilationResult<ClockedCompilationOutcome> first = rows[0].Compilation;
            if (first.RequestSha256 != compilation.RequestSha256 || first.SnapshotSha256 != compilation.SnapshotSha256 ||
                first.Profile.Allocation!.BirSha256 != compilation.Profile.Allocation!.BirSha256)
                throw new InvalidDataException("RAM ranking requires one admitted workload and BIR.");
            string selection = compilation.Profile!.Allocation!.Opcode ?? "dedicated";
            if (!selections.Add(selection))
                throw new InvalidDataException("Duplicate physical selection.");
            if (row.Equivalence is { } pair)
            {
                ArgumentNullException.ThrowIfNull(pair.Reference);
                (Verification.External.ExternalEvidenceSubmission? reference, Verification.External.ExternalEvidenceSubmission _) = pair.Reference.PairForReview(pair.Implementation,
                    pair.ExpectedConstraintsSha256);
                RamEvidenceImport referenceEvidence = pair.Reference.Evidence;
                if (referenceEvidence.CompilerInvocation != compilation.Invocation || referenceEvidence.CandidateSha256 != digest ||
                    referenceEvidence.BindingSha256 is null || reference.SourceDigest != compilation.SnapshotSha256 ||
                    reference.HwirDigest != issued.HwirSha256 || reference.RtlDigest != issued.RtlSha256)
                    throw new InvalidDataException("Equivalence review differs from the issued candidate.");
                reviews.Add(selection, new(pair.Reference, pair.Implementation, pair.ExpectedConstraintsSha256));
            }
            if (row.Observation is not { } observation)
                continue;
            RamEvidenceImport evidence = observation.Evidence;
            if (observation.Selection != selection || evidence.CompilerInvocation != compilation.Invocation ||
                evidence.CandidateSha256 != digest || evidence.BindingSha256 is null ||
                observation.RequestSha256 != compilation.RequestSha256 ||
                observation.BirSha256 != compilation.Profile.Allocation.BirSha256)
                throw new InvalidDataException("Target observation differs from the issued candidate.");
            if (!implementations.Add((evidence.Submission.HwirDigest, evidence.Submission.RtlDigest)))
                throw new InvalidDataException("RAM observations require distinct physical implementations.");
            if (observations.Count != 0)
                observations[0].Compare(observation);
            observations.Add(observation);
        }

        token.ThrowIfCancellationRequested();
        if (observations.Count != rows.Length || observations.Any(o =>
                priorities.Any(p => !o.Evidence.Measurements.ContainsKey(p))))
            return new("NotRun", "CompleteComparableTargetObservationsRequired", [], priorities, [], [])
                { EquivalenceReviews = reviews.ToImmutable() };

        // Normalize only for ordering. Return the original observations and
        // all their evidence pins, without interpreting a rank as verification.
        static decimal Cost(RamEvidenceImport.TargetObservation row, string metric) =>
            metric == "fmaxHz" ? -row.Evidence.Measurements[metric] : row.Evidence.Measurements[metric];
        bool Dominates(RamEvidenceImport.TargetObservation left, RamEvidenceImport.TargetObservation right)
        {
            bool better = false;
            foreach (string metric in priorities)
            {
                token.ThrowIfCancellationRequested();
                int comparison = Cost(left, metric).CompareTo(Cost(right, metric));
                if (comparison > 0) return false;
                better |= comparison < 0;
            }
            return better;
        }

        IOrderedEnumerable<RamEvidenceImport.TargetObservation> ordered = observations.OrderBy(o => Cost(o, priorities[0]));
        foreach (string? priority in priorities.Skip(1))
            ordered = ordered.ThenBy(o => Cost(o, priority));
        ImmutableArray<RamEvidenceImport.TargetObservation> ranked = ordered.ThenBy(o => o.Selection, StringComparer.Ordinal).ToImmutableArray();
        IReadOnlyList<RamEvidenceImport.TargetObservation> pareto = RamArchitectureMetrics.Frontier(ranked, Dominates, token);
        token.ThrowIfCancellationRequested();
        return new("Ranked", "ComparableBoundTargetObservations",
            [.. ranked.Select(o => o.Selection)], priorities, [.. pareto.Select(o => o.Selection)], ranked)
            { EquivalenceReviews = reviews.ToImmutable() };
    }
}
