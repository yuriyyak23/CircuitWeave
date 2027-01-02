using System.Collections.Immutable;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

/// <summary>Payload bits in the issued wrapper's port order, most significant bit first.</summary>
public sealed record ElasticTransferTuple(ImmutableArray<string> Fields);

/// <summary>Signals sampled before a rising edge. A payload is required whenever its valid is asserted outside reset.</summary>
public sealed record ElasticTransferTraceRow(bool Reset, bool InValid, bool InReady, ElasticTransferTuple? Input,
    bool OutValid, bool OutReady, ElasticTransferTuple? Output);

/// <summary>Independent transaction expectations and edge observations for a pinned wrapper invocation.
/// Each expected output belongs to the accepted input at the same ordinal, including inputs later flushed by reset.
/// </summary>
public sealed record ElasticTransferInputs(Guid Invocation, string WrapperSha256,
    ImmutableArray<ElasticTransferTuple> AcceptedInputs, ImmutableArray<ElasticTransferTuple> ExpectedOutputs,
    ImmutableArray<ElasticTransferTraceRow> Trace);

/// <summary>Observed transfers, synchronous-reset losses, and sampled rising edges.</summary>
public sealed record ElasticTransferReplayResult(int Accepted, int Retired, int Dropped, int Edges);

/// <summary>Handshake and valid payload after a rising edge, with the same reset and out-ready inputs.</summary>
public sealed record ElasticTransferPostEdge(bool InReady, bool OutValid, ElasticTransferTuple? Output);

/// <summary>Transfer counts and ordered post-edge observations.</summary>
public sealed record ElasticTransferReplayWithPostEdges(ElasticTransferReplayResult Transfers,
    ImmutableArray<ElasticTransferPostEdge> PostEdges);

/// <summary>Checks an elastic trace against declared pipeline occupancy.</summary>
public static class ElasticTransferReplay
{
    internal static ElasticTransferReplayResult Replay(ElasticHandshakePlan plan, ElasticTransferInputs input,
        CancellationToken token) => Replay(plan, input, plan.Invocation, token);

    internal static ElasticTransferReplayResult Replay(ElasticHandshakePlan plan, ElasticTransferInputs input,
        Guid expectedInvocation, CancellationToken token) => Replay(plan.Ports, plan.ValidStages.Length, plan.OutputStages,
            input, expectedInvocation, plan.WrapperSha256, null, token);

    internal static ElasticTransferReplayWithPostEdges ReplayWithPostEdges(ElasticHandshakePlan plan,
        ElasticTransferInputs input, CancellationToken token) => ReplayDeclaredOccupancy(plan.Ports,
            plan.ValidStages.Length, plan.OutputStages, input, plan.Invocation, plan.WrapperSha256, token);

    /// <summary>Derives post-edge observations from a pinned trace and the declared core and output depths.</summary>
    public static ElasticTransferReplayWithPostEdges ReplayDeclaredOccupancy(IReadOnlyList<HwPortContract> ports,
        int coreStages, int outputStages, ElasticTransferInputs input, Guid expectedInvocation,
        string expectedWrapperSha256, CancellationToken token = default)
    {
        var postEdges = ImmutableArray.CreateBuilder<ElasticTransferPostEdge>();
        var result = Replay(ports, coreStages, outputStages, input, expectedInvocation, expectedWrapperSha256,
            postEdges, token);
        return new(result, postEdges.ToImmutable());
    }

    private static ElasticTransferReplayResult Replay(IReadOnlyList<HwPortContract> ports, int coreStages,
        int outputStages, ElasticTransferInputs input, Guid expectedInvocation, string expectedWrapperSha256,
        ImmutableArray<ElasticTransferPostEdge>.Builder? postEdges, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(ports);
        ArgumentNullException.ThrowIfNull(input);
        token.ThrowIfCancellationRequested();
        if (coreStages is < 1 or > 64 || outputStages is < 0 or > 16)
            throw new InvalidDataException("Invalid elastic core or output depth.");
        if (expectedInvocation == Guid.Empty || input.Invocation != expectedInvocation ||
            !HardwareBuildSession.IsSha256(input.WrapperSha256) || input.WrapperSha256 != expectedWrapperSha256)
            throw new InvalidDataException("Elastic trace has a different invocation or wrapper pin.");
        if (input.Trace.IsDefaultOrEmpty || input.Trace.Length > 65_536 ||
            input.Trace[0] is not { Reset: true } || input.AcceptedInputs.IsDefault ||
            input.ExpectedOutputs.IsDefault || input.AcceptedInputs.Length > input.Trace.Length ||
            input.AcceptedInputs.Length != input.ExpectedOutputs.Length)
            throw new InvalidDataException("Expected a bounded elastic trace beginning with reset and paired expectations.");

        int[] inputWidths = ports.Where(p => p.Direction == HwPortDirection.Input &&
                p.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset) &&
                p.Name is not (HwClockedProfiles.ValidInput or "out_ready"))
            .Select(p => p.Type.Width).ToArray();
        int[] outputWidths = ports.Where(p => p.Direction == HwPortDirection.Output &&
                p.Name is not (HwClockedProfiles.ValidOutput or "in_ready"))
            .Select(p => p.Type.Width).ToArray();

        int accepted = 0, retired = 0, dropped = 0;
        var core = new int?[coreStages];
        var slots = new int?[outputStages];
        var ready = new bool[slots.Length];
        ElasticTransferTuple? stalledInput = null;
        static bool Matches(ElasticTransferTuple actual, ElasticTransferTuple expected) =>
            actual.Fields.AsSpan().SequenceEqual(expected.Fields.AsSpan());

        void CheckConservation(int edge)
        {
            int next = retired + dropped;
            void Visit(int? item)
            {
                if (item is int ordinal && ordinal != next++)
                    throw new InvalidDataException($"Elastic trace edge {edge}: Transaction order differs from occupancy.");
            }
            for (int slot = slots.Length - 1; slot >= 0; slot--) Visit(slots[slot]);
            for (int stage = core.Length - 1; stage >= 0; stage--) Visit(core[stage]);
            if (next != accepted)
                throw new InvalidDataException($"Elastic trace edge {edge}: Transaction conservation differs from occupancy.");
        }

        for (int edge = 0; edge < input.Trace.Length; edge++)
        {
            token.ThrowIfCancellationRequested();
            InvalidDataException Refuse(string reason) => new($"Elastic trace edge {edge}: {reason}");
            var row = input.Trace[edge] ?? throw Refuse("Missing observation.");
            if (row.Reset)
            {
                if (row.InReady || row.OutValid) throw Refuse("Reset must mask ready and valid.");
                if (row.InValid && row.Input is not null) RequireShape(row.Input, inputWidths, edge);
                dropped += core.Count(item => item.HasValue) + slots.Count(item => item.HasValue);
                Array.Clear(core);
                Array.Clear(slots);
                stalledInput = null;
                CheckConservation(edge);
                postEdges?.Add(new(false, false, null));
                continue;
            }

            bool downstreamReady = row.OutReady;
            for (int slot = slots.Length - 1; slot >= 0; slot--)
            {
                downstreamReady |= slots[slot] is null;
                ready[slot] = downstreamReady;
            }
            bool enable = core[^1] is null || downstreamReady;
            int? tail = slots.Length == 0 ? core[^1] : slots[^1];
            if (row.InReady != enable || row.OutValid != tail.HasValue)
                throw Refuse("Ready or valid disagrees with pipeline occupancy.");

            if (row.InValid) RequireShape(row.Input, inputWidths, edge);
            if (stalledInput is { } held && (!row.InValid || !Matches(row.Input!, held)))
                throw Refuse("The producer changed a pending input while stalled.");
            stalledInput = row.InValid && !enable ? row.Input : null;

            if (tail is int ordinal)
            {
                RequireShape(row.Output, outputWidths, edge);
                if (!Matches(row.Output!, input.ExpectedOutputs[ordinal]))
                    throw Refuse("Output payload differs from the independent expectation.");
                if (row.OutReady) retired++;
            }

            int? incoming = null;
            if (enable && row.InValid)
            {
                if (accepted >= input.AcceptedInputs.Length)
                    throw Refuse("Unexpected input transfer.");
                var expectedInput = input.AcceptedInputs[accepted];
                RequireShape(expectedInput, inputWidths, edge);
                RequireShape(input.ExpectedOutputs[accepted], outputWidths, edge);
                if (!Matches(row.Input!, expectedInput))
                    throw Refuse("Input transfer differs from the independent expectation.");
                incoming = accepted++;
            }

            // Update downstream first so all transfers use the pre-edge source.
            for (int slot = slots.Length - 1; slot >= 0; slot--)
                if (ready[slot]) slots[slot] = slot == 0 ? core[^1] : slots[slot - 1];
            if (enable)
            {
                for (int stage = core.Length - 1; stage > 0; stage--) core[stage] = core[stage - 1];
                core[0] = incoming;
            }

            CheckConservation(edge);

            if (postEdges is not null)
            {
                // Combinational ready is recomputed from the new occupancy while inputs remain held.
                bool postReady = row.OutReady;
                for (int slot = slots.Length - 1; slot >= 0; slot--)
                    postReady |= slots[slot] is null;
                postReady |= core[^1] is null;
                int? postTail = slots.Length == 0 ? core[^1] : slots[^1];
                postEdges.Add(new(postReady, postTail.HasValue,
                    postTail is int postOrdinal ? input.ExpectedOutputs[postOrdinal] : null));
            }
        }

        if (stalledInput is not null || accepted != input.AcceptedInputs.Length || accepted != retired + dropped)
            throw new InvalidDataException("Elastic trace ended before consuming all expectations and draining the pipeline.");
        return new(accepted, retired, dropped, input.Trace.Length);
    }

    private static void RequireShape(ElasticTransferTuple? tuple, int[] widths, int edge)
    {
        if (tuple is null || tuple.Fields.IsDefault || tuple.Fields.Length != widths.Length)
            throw new InvalidDataException($"Elastic trace edge {edge}: Invalid payload tuple.");
        for (int field = 0; field < widths.Length; field++)
            if (tuple.Fields[field] is not { } bits || bits.Length != widths[field] ||
                bits.Any(bit => bit is not ('0' or '1')))
                throw new InvalidDataException($"Elastic trace edge {edge}: Invalid payload field {field}.");
    }
}
