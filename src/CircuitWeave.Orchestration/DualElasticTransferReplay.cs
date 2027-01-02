using System.Collections.Immutable;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

/// <summary>Independent ordered transactions for one worker, including reset-flushed inputs.</summary>
public sealed record DualElasticWorkerExpectations(ImmutableArray<ElasticTransferTuple> AcceptedInputs,
    ImmutableArray<ElasticTransferTuple> ExpectedOutputs);

public sealed record DualElasticWorkerEdge(bool InValid, bool InReady, ElasticTransferTuple? Input);

/// <summary>Pre-rising-edge observations, with workers in instance order.</summary>
public sealed record DualElasticEdge(bool Reset, ImmutableArray<DualElasticWorkerEdge> Workers,
    bool OutValid, bool OutReady, int? OutWorker, ElasticTransferTuple? Output);

/// <summary>Expected handshake and shared output immediately after a rising edge.</summary>
public sealed record DualElasticPostEdge(bool OutValid, int? OutWorker, ElasticTransferTuple? Output,
    bool Worker0InReady, bool Worker1InReady);

public sealed record DualElasticReplayResult(ImmutableArray<int> Accepted, ImmutableArray<int> Retired,
    ImmutableArray<int> Dropped, int Edges, int ContendedGrants, int SharedStallEdges, int ResetEdges)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<int> ContendedGrantsByWorker { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public int ConsecutiveContendedAlternations { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<int> SharedSlotReplacementsByWorker { get; init; }
}

/// <summary>Replay independent worker pipelines and the shared registered round-robin slot.</summary>
public static class DualElasticTransferReplay
{
    private readonly record struct Transaction(int Worker, int Ordinal);

    public static DualElasticReplayResult Replay(ElasticHandshakePlan plan,
        ImmutableArray<DualElasticWorkerExpectations> workers, ImmutableArray<DualElasticEdge> edges,
        CancellationToken token = default) => ReplayCore(plan, plan, workers, edges, null, token);

    /// <summary>Replay workers with independent stage counts, using first-worker port order for both tuples.</summary>
    public static DualElasticReplayResult Replay(ElasticHandshakePlan first, ElasticHandshakePlan second,
        ImmutableArray<DualElasticWorkerExpectations> workers, ImmutableArray<DualElasticEdge> edges,
        CancellationToken token = default)
    {
        RequireDistinctWorkers(first, second);
        return ReplayCore(first, second, workers, edges, null, token);
    }

    public static DualElasticReplayResult Replay(ElasticHandshakePlan plan,
        ImmutableArray<DualElasticWorkerExpectations> workers, ImmutableArray<DualElasticEdge> edges,
        Action<int, DualElasticPostEdge> observePostEdge, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(observePostEdge);
        return ReplayCore(plan, plan, workers, edges, observePostEdge, token);
    }

    public static DualElasticReplayResult Replay(ElasticHandshakePlan first, ElasticHandshakePlan second,
        ImmutableArray<DualElasticWorkerExpectations> workers, ImmutableArray<DualElasticEdge> edges,
        Action<int, DualElasticPostEdge> observePostEdge, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(observePostEdge);
        RequireDistinctWorkers(first, second);
        return ReplayCore(first, second, workers, edges, observePostEdge, token);
    }

    private static void RequireDistinctWorkers(ElasticHandshakePlan first, ElasticHandshakePlan second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        // The two-plan path represents the distinct-root profile. Its issued
        // top requires separate module definitions, even when payload contracts match.
        string[] modules = [first.CoreModule, first.WrapperModule, second.CoreModule, second.WrapperModule];
        if (first.Invocation == Guid.Empty || second.Invocation == Guid.Empty ||
            first.Invocation == second.Invocation || modules.Any(string.IsNullOrEmpty) ||
            modules.Distinct(StringComparer.Ordinal).Count() != modules.Length)
            throw new InvalidDataException("FG-DUAL-ELASTIC: Distinct worker invocations and modules are required.");
    }

    private static DualElasticReplayResult ReplayCore(ElasticHandshakePlan first, ElasticHandshakePlan second,
        ImmutableArray<DualElasticWorkerExpectations> workers, ImmutableArray<DualElasticEdge> edges,
        Action<int, DualElasticPostEdge>? observePostEdge, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        token.ThrowIfCancellationRequested();
        ElasticHandshakePlan[] plans = [first, second];
        if (!DualElasticWorkers.HaveMatchingPortContracts(first, second))
            throw new InvalidDataException("FG-DUAL-ELASTIC: The two issued workers must have identical port contracts by exact name.");
        if (workers.IsDefault || workers.Length != 2 || edges.IsDefaultOrEmpty || edges.Length > 65_536 ||
            edges[0] is not { Reset: true } || plans.Any(plan => plan.ValidStages.IsDefaultOrEmpty ||
                plan.ValidStages.Length > 64 || plan.OutputStages is < 0 or > 16))
            throw new InvalidDataException("Expected two workers and a bounded trace beginning with reset.");

        int[] inputWidths = first.Ports.Where(p => p.Direction == HwPortDirection.Input &&
                p.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset) &&
                p.Name is not (HwClockedProfiles.ValidInput or "out_ready"))
            .Select(p => p.Type.Width).ToArray();
        int[] outputWidths = first.Ports.Where(p => p.Direction == HwPortDirection.Output &&
                p.Name is not (HwClockedProfiles.ValidOutput or "in_ready"))
            .Select(p => p.Type.Width).ToArray();
        static void Shape(ElasticTransferTuple? tuple, int[] widths)
        {
            if (tuple is null || tuple.Fields.IsDefault || tuple.Fields.Length != widths.Length)
                throw new InvalidDataException("Invalid dual elastic tuple shape.");
            for (int i = 0; i < widths.Length; i++)
                if (tuple.Fields[i] is not { } bits || bits.Length != widths[i] || bits.Any(c => c is not ('0' or '1')))
                    throw new InvalidDataException("Invalid dual elastic tuple field.");
        }
        static bool Matches(ElasticTransferTuple a, ElasticTransferTuple b) =>
            a.Fields.AsSpan().SequenceEqual(b.Fields.AsSpan());

        for (int w = 0; w < 2; w++)
        {
            var expected = workers[w];
            if (expected is null || expected.AcceptedInputs.IsDefault || expected.ExpectedOutputs.IsDefault ||
                expected.AcceptedInputs.Length > edges.Length || expected.AcceptedInputs.Length != expected.ExpectedOutputs.Length)
                throw new InvalidDataException("Expected paired bounded independent worker transactions.");
            for (int i = 0; i < expected.AcceptedInputs.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                Shape(expected.AcceptedInputs[i], inputWidths);
                Shape(expected.ExpectedOutputs[i], outputWidths);
            }
        }

        var core = new Transaction?[2][];
        var slots = new Transaction?[2][];
        var ready = new bool[2][];
        for (int w = 0; w < 2; w++)
        {
            core[w] = new Transaction?[plans[w].ValidStages.Length];
            slots[w] = new Transaction?[plans[w].OutputStages];
            ready[w] = new bool[plans[w].OutputStages];
        }
        var accepted = new int[2];
        var retired = new int[2];
        var dropped = new int[2];
        var stalled = new ElasticTransferTuple?[2];
        var tail = new Transaction?[2];
        var enable = new bool[2];
        var incoming = new Transaction?[2];
        Transaction? shared = null;
        int preferred = 0;
        int contendedGrants = 0, sharedStallEdges = 0, resetEdges = 0;
        int[] contendedGrantsByWorker = [0, 0];
        int[] sharedSlotReplacementsByWorker = [0, 0];
        int previousContendedGrant = -1;
        int consecutiveContendedAlternations = 0;
        // Walk from oldest to newest, including the shared slot. Equal payloads
        // must never hide an ordinal gap, duplication or reordering.
        void CheckConservation(int edge)
        {
            for (int w = 0; w < 2; w++)
            {
                int next = retired[w] + dropped[w];
                void Visit(Transaction? item)
                {
                    if (item is { } tx && (tx.Worker != w || tx.Ordinal != next++))
                        throw new InvalidDataException($"FG-08/09-CONSERVATION: Worker {w} order differs at edge {edge}.");
                }
                if (shared?.Worker == w) Visit(shared);
                for (int i = slots[w].Length - 1; i >= 0; i--) Visit(slots[w][i]);
                for (int i = core[w].Length - 1; i >= 0; i--) Visit(core[w][i]);
                if (next != accepted[w])
                    throw new InvalidDataException($"FG-08/09-CONSERVATION: Worker {w} occupancy differs at edge {edge}.");
            }
        }
        static Transaction? Tail(Transaction?[] coreStages, Transaction?[] outputSlots) =>
            outputSlots.Length == 0 ? coreStages[^1] : outputSlots[^1];
        static int Grant(Transaction? currentShared, bool outputReady, int preferredWorker,
            Transaction?[] workerTails) => currentShared.HasValue && !outputReady ? -1 :
                workerTails[preferredWorker].HasValue ? preferredWorker :
                workerTails[1 - preferredWorker].HasValue ? 1 - preferredWorker : -1;
        static bool InputReady(int worker, Transaction?[] coreStages, Transaction?[] outputSlots,
            int grant)
        {
            bool downstream = grant == worker;
            for (int slot = outputSlots.Length - 1; slot >= 0; slot--)
                downstream |= outputSlots[slot] is null;
            return coreStages[^1] is null || downstream;
        }
        for (int edge = 0; edge < edges.Length; edge++)
        {
            token.ThrowIfCancellationRequested();
            InvalidDataException Refuse(string reason) => new($"Dual elastic edge {edge}: {reason}");
            var row = edges[edge] ?? throw Refuse("Missing observation.");
            if (row.Workers.IsDefault || row.Workers.Length != 2 || row.Workers.Any(w => w is null))
                throw Refuse("Expected two worker observations.");
            if (row.Reset)
            {
                resetEdges++;
                if (row.OutValid || row.Output is not null || row.OutWorker is not null ||
                    row.Workers.Any(w => w.InReady || (!w.InValid && w.Input is not null)))
                    throw Refuse("Reset must mask input ready and output valid, and omit inactive payloads.");
                // A producer can drive valid during reset without a transfer.
                // Legacy reset rows omit the input tuple; a supplied tuple
                // remains an observation of the external pins, never a queue entry.
                foreach (var worker in row.Workers)
                    if (worker.Input is not null) Shape(worker.Input, inputWidths);
                if (shared is { } flushed) dropped[flushed.Worker]++;
                shared = null;
                preferred = 0;
                previousContendedGrant = -1;
                for (int w = 0; w < 2; w++)
                {
                    dropped[w] += core[w].Count(t => t.HasValue) + slots[w].Count(t => t.HasValue);
                    Array.Clear(core[w]);
                    Array.Clear(slots[w]);
                    stalled[w] = null;
                }
                CheckConservation(edge);
                observePostEdge?.Invoke(edge, new DualElasticPostEdge(false, null, null, false, false));
                continue;
            }

            if (row.OutValid != shared.HasValue || row.OutWorker != shared?.Worker)
                throw Refuse("Shared output valid or worker tag disagrees with occupancy.");
            if (shared is { } output)
            {
                Shape(row.Output, outputWidths);
                if (!Matches(row.Output!, workers[output.Worker].ExpectedOutputs[output.Ordinal]))
                    throw Refuse("Shared output differs from the independent expectation.");
                if (row.OutReady) retired[output.Worker]++;
                else sharedStallEdges++;
            }
            else if (row.Output is not null) throw Refuse("Unexpected output payload.");

            for (int w = 0; w < 2; w++) tail[w] = Tail(core[w], slots[w]);
            int grant = Grant(shared, row.OutReady, preferred, tail);
            if (grant >= 0)
            {
                if (row.OutReady && shared is { } retiring && retiring.Worker != grant)
                    sharedSlotReplacementsByWorker[grant]++;

                if (tail[0].HasValue && tail[1].HasValue)
                {
                    contendedGrants++;
                    contendedGrantsByWorker[grant]++;
                    if (previousContendedGrant == 1 - grant) consecutiveContendedAlternations++;
                    previousContendedGrant = grant;
                }
                else previousContendedGrant = -1;
            }

            for (int w = 0; w < 2; w++)
            {
                bool downstream = grant == w;
                for (int slot = slots[w].Length - 1; slot >= 0; slot--)
                {
                    downstream |= slots[w][slot] is null;
                    ready[w][slot] = downstream;
                }
                enable[w] = core[w][^1] is null || downstream;
                var sample = row.Workers[w];
                if (sample.InReady != enable[w]) throw Refuse("Worker ready disagrees with its pipeline occupancy.");
                if (sample.InValid) Shape(sample.Input, inputWidths);
                else if (sample.Input is not null) throw Refuse("Unexpected input payload.");
                if (stalled[w] is { } held && (!sample.InValid || !Matches(sample.Input!, held)))
                    throw Refuse("A stalled producer changed its pending input.");
                stalled[w] = sample.InValid && !enable[w] ? sample.Input : null;
                incoming[w] = null;
                if (sample.InValid && enable[w])
                {
                    int ordinal = accepted[w];
                    if (ordinal >= workers[w].AcceptedInputs.Length ||
                        !Matches(sample.Input!, workers[w].AcceptedInputs[ordinal]))
                        throw Refuse("Unexpected worker input transfer.");
                    incoming[w] = new(w, ordinal);
                    accepted[w]++;
                }
            }

            if (!shared.HasValue || row.OutReady)
            {
                shared = grant < 0 ? null : tail[grant];
                if (grant >= 0) preferred = 1 - grant;
            }
            for (int w = 0; w < 2; w++)
            {
                // Downstream-first updates preserve the pre-edge source values.
                for (int slot = slots[w].Length - 1; slot >= 0; slot--)
                    if (ready[w][slot]) slots[w][slot] = slot == 0 ? core[w][^1] : slots[w][slot - 1];
                if (enable[w])
                {
                    for (int stage = core[w].Length - 1; stage > 0; stage--) core[w][stage] = core[w][stage - 1];
                    core[w][0] = incoming[w];
                }
            }
            CheckConservation(edge);
            if (observePostEdge is not null)
            {
                for (int w = 0; w < 2; w++) tail[w] = Tail(core[w], slots[w]);
                int postGrant = Grant(shared, row.OutReady, preferred, tail);
                bool worker0Ready = InputReady(0, core[0], slots[0], postGrant);
                bool worker1Ready = InputReady(1, core[1], slots[1], postGrant);
                DualElasticPostEdge postEdge = shared is { } post
                    ? new DualElasticPostEdge(true, post.Worker, workers[post.Worker].ExpectedOutputs[post.Ordinal],
                        worker0Ready, worker1Ready)
                    : new DualElasticPostEdge(false, null, null, worker0Ready, worker1Ready);
                observePostEdge(edge, postEdge);
            }
        }
        if (shared.HasValue || core.Any(p => p.Any(t => t.HasValue)) || slots.Any(p => p.Any(t => t.HasValue)))
            throw new InvalidDataException("Dual elastic trace ended with occupied slots.");
        for (int w = 0; w < 2; w++)
            if (stalled[w] is not null || accepted[w] != workers[w].AcceptedInputs.Length ||
                accepted[w] != retired[w] + dropped[w])
                throw new InvalidDataException("Dual elastic trace ended before consuming and draining all transactions.");
        return new([.. accepted], [.. retired], [.. dropped], edges.Length, contendedGrants, sharedStallEdges, resetEdges)
        {
            ContendedGrantsByWorker = [.. contendedGrantsByWorker],
            ConsecutiveContendedAlternations = consecutiveContendedAlternations,
            SharedSlotReplacementsByWorker = [.. sharedSlotReplacementsByWorker]
        };
    }
}
