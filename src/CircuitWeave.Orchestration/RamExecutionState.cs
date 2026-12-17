using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

/// <summary>Mapping of enabled physical edges to atomic reference transitions.</summary>
public sealed record RamExecutionPhase(int Phase, string? Block, string Action, int? NextPhase);

public sealed class RamExecutionState
{
    private readonly ImmutableDictionary<string, int> entry;
    public ImmutableArray<RamExecutionPhase> Phases { get; }
    public IRamTransactionState Logical { get; }
    public int Phase { get; }
    public int EnabledEdges { get; }
    public int MaximumEnabledEdges { get; }

    internal static RamExecutionState Bind(RamAllocationPlan plan, IRamTransactionState reference)
    {
        if (reference.BirSha256 != plan.BirSha256 || reference.NextBlock is not null ||
            reference.EnabledEdges != 0 || reference.OutValid || !plan.Phases.SequenceEqual(reference.LoopBound.Phases))
            throw new InvalidDataException("Physical phase mapping requires the pinned BIR reset state.");
        var phases = Describe(plan);
        var entry = plan.Phases.ToImmutableDictionary(p => p.Block, p => plan.LaunchPhase(p.Phase), StringComparer.Ordinal);
        return new(phases, entry, reference, 0, 0, plan.MaximumEnabledEdges(reference.MaximumEnabledEdges));
    }

    public static ImmutableArray<RamExecutionPhase> Describe(RamAllocationPlan plan)
    {
        if (!plan.TryReservations(out _)) throw new InvalidDataException("Invalid RAM phase reservations.");
        var phases = new List<RamExecutionPhase> { new(0, null, "SampleInputs", null) };

        foreach (var block in plan.Phases)
        {
            int launch = plan.LaunchPhase(block.Phase);

            if (launch != block.Phase)
            {
                phases.Add(new(launch, block.Block, "CaptureOperands", launch + 1));
                phases.Add(new(launch + 1, block.Block, "CaptureLowProduct", launch + 2));
                phases.Add(new(launch + 2, block.Block, "CaptureResult", block.Phase));
            }
            phases.Add(new(block.Phase, block.Block, "CommitBlock", null));
        }
        var ordered = phases.OrderBy(p => p.Phase).ToImmutableArray();
        if (ordered.Where((p, i) => p.Phase != i).Any() || ordered.Length != plan.PhysicalPhaseCount() + 1)
            throw new InvalidDataException("Incomplete physical phase mapping.");
        return ordered;
    }

    private RamExecutionState(ImmutableArray<RamExecutionPhase> phases, ImmutableDictionary<string, int> entry,
        IRamTransactionState logical, int phase, int edges, int maximum)
    {
        Phases = phases;
        this.entry = entry;
        Logical = logical;
        Phase = phase;
        EnabledEdges = edges;
        MaximumEnabledEdges = maximum;
    }

    public RamExecutionState RisingEdge(bool reset, bool enable, ReadOnlySpan<ulong> inputs,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (reset && !enable)
        {
            // Reset is synchronous and dominates enable in the materialized registers.
            return new(Phases, entry, Logical.RisingEdge(true, false, inputs, token), 0, 0, MaximumEnabledEdges);
        }
        if (reset) return new(Phases, entry, Logical.RisingEdge(true, enable, inputs, token), 0, 0, MaximumEnabledEdges);
        if (!enable) return this;
        int edges = Phase == 0 ? 1 : checked(EnabledEdges + 1);
        if (edges > MaximumEnabledEdges) throw new InvalidDataException("Physical execution exceeded its edge bound.");
        if (Phases[Phase].NextPhase is int next)
            return new(Phases, entry, Logical, next, edges, MaximumEnabledEdges);
        var logical = Logical.RisingEdge(false, true, inputs, token);
        int target = logical.NextBlock is null ? 0 : entry[logical.NextBlock];
        return new(Phases, entry, logical, target, edges, MaximumEnabledEdges);
    }
}
