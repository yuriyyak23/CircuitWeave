using System.Collections.Immutable;

namespace CircuitWeave.Orchestration;

/// <summary>One issued physical result and its optional independently bound target observation.</summary>
public sealed record RamRankingCandidate(CompilationResult<ClockedCompilationOutcome> Compilation,
    RamEvidenceImport.TargetObservation? Observation);

public sealed record RamTargetRanking(string Status, string Reason,
    ImmutableArray<string> Selections, ImmutableArray<string> Objectives,
    ImmutableArray<string> ParetoSelections,
    ImmutableArray<RamEvidenceImport.TargetObservation> OrderedObservations);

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
        var inventory = new List<RamRankingCandidate>();
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (inventory.Count >= RamCapacitySearch.MaximumPairs + 1)
                throw new ArgumentException("Candidate inventory exceeds the ranking budget.", nameof(candidates));
            inventory.Add(candidate);
        }
        var rows = inventory.ToArray();
        if (rows.Length == 0 || rows.Length > RamCapacitySearch.MaximumPairs + 1)
            throw new ArgumentException("Expected a bounded nonempty candidate inventory.", nameof(candidates));
        var selections = new HashSet<string>(StringComparer.Ordinal);
        var observations = new List<RamEvidenceImport.TargetObservation>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(row);
            var compilation = row.Compilation;
            ArgumentNullException.ThrowIfNull(compilation);
            var digest = RamEvidenceImport.CandidateDigest(compilation);
            var first = rows[0].Compilation;
            if (first.RequestSha256 != compilation.RequestSha256 || first.SnapshotSha256 != compilation.SnapshotSha256 ||
                first.Profile.Allocation!.BirSha256 != compilation.Profile.Allocation!.BirSha256)
                throw new InvalidDataException("RAM ranking requires one admitted workload and BIR.");
            var selection = compilation.Profile!.Allocation!.Opcode ?? "dedicated";
            if (!selections.Add(selection))
                throw new InvalidDataException("Duplicate physical selection.");
            if (row.Observation is not { } observation)
                continue;
            var evidence = observation.Evidence;
            if (observation.Selection != selection || evidence.CompilerInvocation != compilation.Invocation ||
                evidence.CandidateSha256 != digest || evidence.BindingSha256 is null ||
                observation.RequestSha256 != compilation.RequestSha256 ||
                observation.BirSha256 != compilation.Profile.Allocation.BirSha256)
                throw new InvalidDataException("Target observation differs from the issued candidate.");
            if (observations.Count != 0)
                observations[0].Compare(observation);
            observations.Add(observation);
        }

        if (observations.Count != rows.Length || observations.Any(o =>
                priorities.Any(p => !o.Evidence.Measurements.ContainsKey(p))))
            return new("NotRun", "CompleteComparableTargetObservationsRequired", [], priorities, [], []);

        // Normalize only for ordering. Return the original observations and
        // all their evidence pins, without interpreting a rank as verification.
        static decimal Cost(RamEvidenceImport.TargetObservation row, string metric) =>
            metric == "fmaxHz" ? -row.Evidence.Measurements[metric] : row.Evidence.Measurements[metric];
        bool Dominates(RamEvidenceImport.TargetObservation left, RamEvidenceImport.TargetObservation right)
        {
            bool better = false;
            foreach (var metric in priorities)
            {
                token.ThrowIfCancellationRequested();
                int comparison = Cost(left, metric).CompareTo(Cost(right, metric));
                if (comparison > 0) return false;
                better |= comparison < 0;
            }
            return better;
        }

        var ordered = observations.OrderBy(o => Cost(o, priorities[0]));
        foreach (var priority in priorities.Skip(1))
            ordered = ordered.ThenBy(o => Cost(o, priority));
        var ranked = ordered.ThenBy(o => o.Selection, StringComparer.Ordinal).ToImmutableArray();
        var pareto = ImmutableArray.CreateBuilder<string>();
        foreach (var row in ranked)
        {
            token.ThrowIfCancellationRequested();
            if (!ranked.Any(other => Dominates(other, row))) pareto.Add(row.Selection);
        }
        return new("Ranked", "ComparableBoundTargetObservations",
            [.. ranked.Select(o => o.Selection)], priorities, pareto.ToImmutable(), ranked);
    }
}
