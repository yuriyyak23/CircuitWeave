using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Frontend;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

/// <summary>Independent transaction expectations for two BIR-backed RAM implementations.</summary>
internal static class GuardedRamTrace
{
    internal const int MaximumBytes = 256 * 1024;
    private const int MaximumEdges = 4096;

    private const string NamedBanksSchema = "circuitweave.ram-guarded-vectors/v3";

    internal sealed record Vectors(string Schema, string PinsSha256, Transaction[] Transactions,
        string[]? BankTargets = null, Dictionary<string, int[]>? ResetBanks = null)
    {
        internal bool UsesNamedBanks => Schema == NamedBanksSchema;
        internal bool UsesSourceOrder => Schema != "circuitweave.ram-guarded-vectors/v1";
    }
    internal sealed record Transaction(ulong[] Inputs, ulong ResultBits, Dictionary<string, int[]> Banks,
        Dictionary<string, ulong> Fields, Store[] Writes);
    internal sealed record Store(int Step, int Phase, int Bank, int Order, int Address, int Data);
    private sealed record Lane(int Phase, int Bank, RamScheduledMemoryAccess First, RamScheduledMemoryAccess Second);
    internal sealed record LaneEvidence(int Phase, int Bank, int FirstOrder, int SecondOrder,
        bool Neither, bool FirstWriter, bool SecondWriter);
    internal sealed record Evidence(int Transactions, int Commits, int Writes,
        int SharedEdges, int SeparateEdges, LaneEvidence[] Lanes,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? BankTargets = null);
    private sealed record Observation(int Edges, int Commits, int Writes, int[] Coverage, int[] Path);

    private static void Require(bool accepted, string reason)
    {
        if (!accepted) throw new InvalidDataException("FG11-GUARDED-TRACE: " + reason);
    }

    internal static Vectors Decode(byte[] bytes, string pin)
    {
        var input = JsonSerializer.Deserialize<Vectors>(bytes, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            MaxDepth = 8
        }) ?? throw new InvalidDataException("FG11-GUARDED-TRACE: Missing expectations.");
        Require((input.Schema is "circuitweave.ram-guarded-vectors/v1" or "circuitweave.ram-guarded-vectors/v2" or NamedBanksSchema) &&
            input.PinsSha256 == pin &&
            input.Transactions is { Length: >= 1 and <= 64 } &&
            input.Transactions.All(t => t is { Inputs.Length: <= 64, Writes.Length: <= MaximumEdges } &&
                t.Banks is not null && t.Fields is not null && t.Writes.All(w => w is not null)),
            "Expected 1..64 bounded transactions for this pinned pair.");
        if (input.UsesNamedBanks)
        {
            Require(input.BankTargets is { Length: >= 1 and <= 4 } &&
                input.BankTargets.All(name => !string.IsNullOrWhiteSpace(name)) &&
                input.BankTargets.Distinct(StringComparer.Ordinal).Count() == input.BankTargets.Length &&
                input.ResetBanks is { } reset && reset.Count == input.BankTargets.Length &&
                input.BankTargets.All(name => reset.TryGetValue(name, out var cells) &&
                    cells is { Length: > 0 } && cells.All(cell => cell is >= 0 and <= 255)),
                "Expected unique ordered bank targets and an exact named reset image.");
        }
        else
            Require(input.BankTargets is null && input.ResetBanks is null, "Named bank images require vectors/v3.");
        return input;
    }

    internal static object Compare(byte[] bytes, string pin, RamAllocationPlan sharedPlan, RamAllocationPlan separatePlan,
        RamHwirTrace shared, RamHwirTrace separate, GuardedRamRtlPlan? sharedRtl, GuardedRamRtlPlan? separateRtl, CancellationToken token)
    {
        var input = Decode(bytes, pin);
        string[]? bankTargets = input.UsesNamedBanks ? sharedPlan.Banks.Select(bank => bank.Target).ToArray() : null;
        if (bankTargets is not null)
            Require(bankTargets.SequenceEqual(input.BankTargets!, StringComparer.Ordinal) &&
                separatePlan.Banks.Select(bank => bank.Target).SequenceEqual(bankTargets, StringComparer.Ordinal),
                "Allocation bank identities differ from the independently pinned order.");

        var lanes = sharedPlan.MemorySchedule!.Accesses.Where(a => a.OutputVersion.HasValue)
            .GroupBy(a => (a.Phase, a.Bank)).Where(g => g.Count() == 2)
            .OrderBy(g => g.Key.Phase).ThenBy(g => g.Key.Bank)
            .Select(g => new Lane(g.Key.Phase, g.Key.Bank, g.First(), g.Last())).ToArray();
        Require(lanes.Length > 0, "Missing shared lane.");
        var first = Observe(shared, sharedPlan, lanes, input, sharedRtl, token);
        var second = Observe(separate, separatePlan, lanes, input, separateRtl, token);
        Require(first.Commits == second.Commits && first.Writes == second.Writes &&
            first.Path.SequenceEqual(second.Path) &&
            first.Coverage.SequenceEqual(second.Coverage), "Logical progress or lane coverage differs.");
        int? probeBank = sharedRtl?.ProbeBank;
        Require(lanes.Where((lane, i) => first.Coverage[i] == 7 && (probeBank is null || lane.Bank == probeBank)).Any(),
            "One shared lane in the selected bank must exercise each writer and both guards false.");
        var laneEvidence = lanes.Select((lane, i) => new LaneEvidence(lane.Phase, lane.Bank,
            lane.First.Order, lane.Second.Order, (first.Coverage[i] & 1) != 0,
            (first.Coverage[i] & 2) != 0, (first.Coverage[i] & 4) != 0)).ToArray();
        return new Evidence(input.Transactions.Length, first.Commits, first.Writes, first.Edges, second.Edges,
            laneEvidence, bankTargets);
    }

    private static Observation Observe(RamHwirTrace trace, RamAllocationPlan allocation, Lane[] lanes,
        Vectors input, GuardedRamRtlPlan? rtl, CancellationToken token)
    {
        int edges = 0, commits = 0, writes = 0;
        var coverage = new int[lanes.Length];
        var path = new List<int>();
        var writesInPlan = allocation.MemorySchedule!.Accesses.Where(a => a.OutputVersion.HasValue)
            .OrderBy(a => a.Order);
        // v1 serialized independent banks in ordinal order within one commit.
        // v2 preserves source order for interleaved writes across banks.
        var stores = (input.UsesSourceOrder ? writesInPlan : writesInPlan.OrderBy(a => a.Bank).ThenBy(a => a.Order))
            .ToLookup(a => a.Phase);
        ulong expectedResult = 0;
        void Edge(bool reset, bool enable, ulong[] inputs, ulong? completion = null,
            IReadOnlyList<Store>? writesAtCommit = null)
        {
            if (++edges > MaximumEdges)
                throw new InvalidDataException("FG11-GUARDED-TRACE: Physical edge budget exceeded.");
            trace.RisingEdge(reset, enable, inputs, token);
            if (reset) expectedResult = 0;
            else if (enable && trace.Reference.Logical.OutValid)
                expectedResult = completion ?? throw new InvalidDataException("FG11-GUARDED-TRACE: Unexpected completion.");
            rtl?.Add(reset, enable, inputs, trace.Reference.Logical.OutValid, expectedResult, writesAtCommit);
        }

        void CheckResetImage()
        {
            if (input.ResetBanks is not { } expected) return;
            var actual = trace.Reference.Logical.Banks;
            Require(actual.Count == expected.Count && actual.All(pair =>
                expected.TryGetValue(pair.Key, out var cells) &&
                pair.Value.Elements.Select(value => (int)value).SequenceEqual(cells)),
                "Reset bank differs from the independently pinned image.");
        }

        // Check reset dominance on a launched, unfinished transaction. The first
        // real launch below must see the reset image, not the aborted operation.
        Edge(true, false, []);
        CheckResetImage();
        Edge(false, true, input.Transactions[0].Inputs);
        Edge(true, false, []);
        CheckResetImage();
        foreach (var transaction in input.Transactions)
        {
            var idleInputs = new ulong[transaction.Inputs.Length];
            var writesByStep = rtl?.ProbeBank is not null ? transaction.Writes.ToLookup(w => w.Step) : null;
            Edge(false, true, transaction.Inputs);
            path.Add(0);
            int step = 0, index = 0;
            while (trace.Reference.Phase != 0)
            {
                var before = trace.Reference;
                Edge(false, false, idleInputs);
                var writesAtCommit = writesByStep is not null && before.Phase <= allocation.Phases.Length
                    ? writesByStep[step + 1].ToArray()
                    : null;
                Edge(false, true, idleInputs, transaction.ResultBits, writesAtCommit);
                if (before.Phase > allocation.Phases.Length) continue;
                path.Add(before.Phase);
                step++;
                commits++;
                var logical = trace.Reference.Logical;
                string block = allocation.Phases[before.Phase - 1].Block;
                ulong Value(string id) => logical.TryReadLastValue(block, id, out ulong value) ? value :
                    throw new InvalidDataException("FG11-GUARDED-TRACE: Missing committed BIR value.");
                bool Enabled(RamScheduledMemoryAccess row) => row.Guard is null || Value(row.Guard) != 0;
                foreach (var row in stores[before.Phase])
                {
                    if (!Enabled(row)) continue;
                    Require(index < transaction.Writes.Length, "Unexpected store.");
                    var store = transaction.Writes[index++];
                    Require(store.Step == step && store.Phase == row.Phase && store.Bank == row.Bank &&
                        store.Order == row.Order && store.Address >= 0 && (ulong)store.Address == Value(row.Address) &&
                        store.Data is >= 0 and <= 255 && (ulong)store.Data == Value(row.Data),
                        "Store position, address or data differs from the independent expectation.");
                    writes++;
                }
                for (int i = 0; i < lanes.Length; i++)
                {
                    var lane = lanes[i];
                    if (lane.Phase != before.Phase) continue;
                    bool left = Enabled(lane.First), right = Enabled(lane.Second);
                    Require(!left || !right, "Write guards overlap on the shared lane.");
                    coverage[i] |= left ? 2 : right ? 4 : 1;
                }
            }
            Edge(false, false, idleInputs);
            var completed = trace.Reference.Logical;
            Require(index == transaction.Writes.Length && completed.OutValid &&
                completed.ResultBits == transaction.ResultBits &&
                completed.CommittedFields.Count == transaction.Fields.Count &&
                completed.CommittedFields.All(p => transaction.Fields.TryGetValue(p.Key, out ulong bits) && p.Value == bits) &&
                completed.Banks.Count == transaction.Banks.Count, "Retirement, state or write count differs.");
            foreach (var (target, bank) in completed.Banks)
                Require(transaction.Banks.TryGetValue(target, out var cells) && cells is not null &&
                    cells.Length == bank.Elements.Length && bank.Elements.Select(b => (int)b).SequenceEqual(cells),
                    "Committed bank differs from the independently pinned image.");
        }
        token.ThrowIfCancellationRequested();
        return new(edges, commits, writes, coverage, path.ToArray());
    }
}
