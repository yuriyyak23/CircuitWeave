using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Bind the producer's logical commit counts and guarded coverage to both physical PC traces.</summary>
internal sealed class GuardedRamProbeCoverage
{
    internal readonly record struct Commit(int Phase, int? WriteStep);
    private sealed record Lane(int Phase, int Bank, int FirstOrder, int SecondOrder,
        bool Neither, bool FirstWriter, bool SecondWriter);
    private sealed record Evidence(int Transactions, int Commits, int Writes,
        int SharedEdges, int SeparateEdges, Lane[] Lanes);

    private readonly Evidence evidence;
    private readonly GuardedRamTrace.Transaction[] transactions;
    private Commit[]? sharedPath;
    private IReadOnlyList<int[][]>? sharedImages;
    private int[][]? sharedResetImage;

    internal GuardedRamProbeCoverage(JsonElement element, GuardedRamTrace.Vectors vectors, int bank)
    {
        evidence = element.Deserialize<Evidence>(ClockedParityCommand.Strict)
            ?? throw new InvalidDataException("Missing guarded lane evidence.");
        transactions = vectors.Transactions;
        Require(evidence.Transactions == transactions.Length && evidence.Commits >= transactions.Length &&
            evidence.Writes == transactions.Sum(t => t.Writes.Length) &&
            evidence.Lanes is { Length: >= 1 and <= 256 } && evidence.Lanes.All(l => l is not null &&
                l.Phase > 0 && l.Bank >= 0 && l.FirstOrder >= 0 && l.FirstOrder < l.SecondOrder) &&
            evidence.Lanes.SequenceEqual(evidence.Lanes.OrderBy(l => l.Phase).ThenBy(l => l.Bank)) &&
            evidence.Lanes.Any(l => l.Bank == bank && l.Neither && l.FirstWriter && l.SecondWriter),
            "Missing selected-lane coverage or inconsistent guarded transaction counts.");
        bool sourceOrder = vectors.Schema == "circuitweave.ram-guarded-vectors/v2";
        foreach (var transaction in transactions)
        {
            var writes = transaction.Writes;
            var ordered = sourceOrder ? writes.OrderBy(w => w.Step).ThenBy(w => w.Order) :
                writes.OrderBy(w => w.Step).ThenBy(w => w.Bank).ThenBy(w => w.Order);
            Require(writes.SequenceEqual(ordered) && writes.DistinctBy(w => (w.Step, w.Order)).Count() == writes.Length &&
                writes.All(w => w.Step > 0 && w.Phase > 0 && w.Order >= 0),
                "Guarded vector write order differs from its schema.");
        }
    }

    internal void CheckSide(string side, IReadOnlyList<Commit> logical, int[][] resetImage,
        IReadOnlyList<int[][]> images, int edges)
    {
        if (sharedResetImage is null) sharedResetImage = resetImage;
        else
            Require(SameBankImage(sharedResetImage, resetImage),
                "Shared and separate RAM reset images differ by physical bank ordinal.");
        Require(edges == (side == "shared" ? evidence.SharedEdges : evidence.SeparateEdges),
            "Guarded physical edge count differs from the plan.");
        CheckImages(images);
        Require(logical.Count(c => c.Phase != 0) == evidence.Commits,
            "Guarded logical commit count differs from the sampled HWIR path.");
        if (sharedPath is null) sharedPath = logical.ToArray();
        else Require(sharedPath.SequenceEqual(logical), "Shared and separate logical commit paths differ.");

        var laneKeys = evidence.Lanes.Select(lane => (lane.Phase, lane.Bank)).ToHashSet();
        int index = 0;
        foreach (var transaction in transactions)
        {
            Require(index < logical.Count && logical[index++].Phase == 0, "Missing guarded launch marker.");
            int start = index;
            var writesByStep = transaction.Writes.ToLookup(write => write.Step);
            while (index < logical.Count && logical[index].Phase != 0)
            {
                int step = index - start + 1;
                var writes = writesByStep[step].ToArray();
                Require(logical[index].WriteStep == (writes.Length > 0 ? step : (int?)null) &&
                    writes.All(write => write.Phase == logical[index].Phase),
                    "Guarded write step or phase differs from the logical commit path.");
                Require(writes.Where(write => laneKeys.Contains((write.Phase, write.Bank)))
                        .CountBy(write => write.Bank).All(count => count.Value == 1),
                    "Two writers fired on the same guarded lane in one commit.");
                index++;
            }
            Require(writesByStep.All(group => group.Key <= index - start),
                "Guarded vector write falls outside the transaction commit path.");
        }
        Require(index == logical.Count, "Extra guarded launch marker.");

        var visits = logical.CountBy(c => c.Phase).ToDictionary();
        var stores = transactions.SelectMany(t => t.Writes).ToLookup(w => (w.Phase, w.Bank));
        var seen = new HashSet<(int Phase, int Bank)>();
        foreach (var lane in evidence.Lanes)
        {
            var key = (lane.Phase, lane.Bank);
            Require(lane.Bank < images[0].Length && seen.Add(key), "Unknown bank or repeated guarded lane.");
            var writes = stores[key];
            int first = writes.Count(w => w.Order == lane.FirstOrder);
            int second = writes.Count(w => w.Order == lane.SecondOrder);
            int visitsAtPhase = visits.GetValueOrDefault(lane.Phase);
            Require(first + second == writes.Count() && first + second <= visitsAtPhase &&
                lane.Neither == (visitsAtPhase > first + second) &&
                lane.FirstWriter == (first > 0) && lane.SecondWriter == (second > 0),
                "Guarded lane coverage differs from enabled commits and independent writers.");
        }
    }

    private void CheckImages(IReadOnlyList<int[][]> images)
    {
        Require(images.Count == transactions.Length && images.All(banks => banks.Length == images[0].Length),
            "Missing physical bank image at retirement.");
        // Vectors identify targets by name, HWIR by ordinal. Match entire
        // histories so the correspondence cannot change between retirements.
        // Exact symbol identity remains part of the allocation/BIR replay.
        var targets = transactions[0].Banks.Keys.ToHashSet(StringComparer.Ordinal);
        Require(targets.Count == images[0].Length && transactions.All(t => targets.SetEquals(t.Banks.Keys)),
            "Independent RAM target set differs across transactions.");
        for (int bank = 0; bank < images[0].Length; bank++)
        {
            bool Matches(string target)
            {
                for (int i = 0; i < images.Count; i++)
                    if (transactions[i].Banks[target] is not { } cells ||
                        !images[i][bank].AsSpan().SequenceEqual(cells)) return false;
                return true;
            }
            string? match = targets.FirstOrDefault(Matches);
            Require(match is not null && targets.Remove(match), "Committed RAM image differs from the independent history.");
        }
        if (sharedImages is not null)
            for (int i = 0; i < images.Count; i++)
                Require(SameBankImage(sharedImages[i], images[i]),
                    "Shared and separate RAM images differ at retirement.");
        sharedImages ??= images;
    }

    private static bool SameBankImage(int[][] first, int[][] second)
    {
        if (first.Length != second.Length) return false;
        for (int bank = 0; bank < first.Length; bank++)
            if (!first[bank].AsSpan().SequenceEqual(second[bank])) return false;
        return true;
    }

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException("FG14-GUARDED-COVERAGE: " + reason);
    }
}
