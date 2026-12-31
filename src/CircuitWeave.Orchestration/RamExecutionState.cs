using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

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

    internal static RamExecutionState Bind(RamAllocationPlan plan, IRamTransactionState reference, HwModule module)
    {
        if (reference.BirSha256 != plan.BirSha256 || reference.NextBlock is not null ||
            reference.MaximumEnabledEdges != reference.LoopBound.MaximumEnabledEdges ||
            reference.EnabledEdges != 0 || reference.OutValid || !plan.MatchesLoop(reference.LoopBound))
            throw new InvalidDataException("Physical phase mapping requires the pinned BIR reset state.");
        RequireResetImage(plan, reference, module);
        ImmutableArray<RamExecutionPhase> phases = Describe(plan);
        ImmutableDictionary<string, int> entry = plan.Phases.ToImmutableDictionary(p => p.Block, p => plan.LaunchPhase(p.Phase), StringComparer.Ordinal);
        return new(phases, entry, reference, 0, 0, plan.MaximumEnabledEdges(reference.MaximumEnabledEdges));
    }

    internal static void RequireResetImage(RamAllocationPlan plan, IRamTransactionState reference, HwModule module)
    {
        static InvalidDataException Invalid() => new("Transaction reset storage differs from the pinned reference.");
        Dictionary<string, HwRegisterNode> nodes = module.Nodes.OfType<HwRegisterNode>().ToDictionary(r => r.Id, StringComparer.Ordinal);
        bool Matches(string id, HwBitVectorType type, ulong bits) =>
            nodes.TryGetValue(id, out HwRegisterNode? reg) && reg.Type == type &&
            reg.Reset?.Value == Convert.ToString((long)bits, 2).PadLeft(type.Width, '0') &&
            reg.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold;
        if (reference.Banks.Count != plan.Banks.Length ||
            reference.FieldOrdinals.Count != reference.CommittedFields.Count ||
            nodes.Keys.Count(id => id.StartsWith("cw_state_", StringComparison.Ordinal)) != reference.FieldOrdinals.Count ||
            !reference.FieldOrdinals.Values.Order().SequenceEqual(Enumerable.Range(0, reference.FieldOrdinals.Count)))
            throw Invalid();
        foreach ((string? target, int ordinal) in reference.FieldOrdinals)
        {
            string id = $"cw_state_{ordinal}";
            if (!reference.CommittedFields.TryGetValue(target, out ulong bits) || !nodes.TryGetValue(id, out HwRegisterNode? reg) ||
                !Matches(id, reg.Type, bits)) throw Invalid();
        }
        if (!reference.FieldLayouts.IsDefaultOrEmpty)
        {
            if (reference.FieldLayouts.Length != reference.FieldOrdinals.Count ||
                reference.FieldLayouts.Select(f => f?.Target).Distinct(StringComparer.Ordinal).Count() != reference.FieldLayouts.Length) throw Invalid();
            foreach (RamFieldLayout? field in reference.FieldLayouts)
                if (field is null || field.Target is null || !reference.FieldOrdinals.TryGetValue(field.Target, out int ordinal) || ordinal != field.Ordinal ||
                    !Matches($"cw_state_{ordinal}", new HwBitVectorType(field.Width,
                        field.Signed ? HwSignedness.Signed : HwSignedness.Unsigned), field.InitialBits)) throw Invalid();
        }
        if (!reference.BankLayouts.IsDefaultOrEmpty &&
            (reference.BankLayouts.Length != plan.Banks.Length ||
             reference.BankLayouts.Any(b => b is null || string.IsNullOrWhiteSpace(b.BackingRegion) || b.Accesses.IsDefault) ||
             reference.BankLayouts.Select(b => b.BackingRegion).Distinct(StringComparer.Ordinal).Count() != plan.Banks.Length))
            throw Invalid();
        if (plan.MemorySchedule is { } schedule && (reference.BankLayouts.IsDefaultOrEmpty ||
            !RamMemorySchedule.Create(schedule.Policy, reference.BankLayouts, reference.LoopBound, default, plan.Units,
                reference.AreWriteGuardsDisjoint)
                .SameSchedule(schedule))) throw Invalid();
        foreach (RamRegisterBank bank in plan.Banks)
        {
            if (!reference.Banks.TryGetValue(bank.Target, out RamBankSnapshot? snapshot) || snapshot.Writes != 0 ||
                snapshot.Elements.IsDefault || snapshot.Elements.Length != bank.Elements) throw Invalid();
            if (!reference.BankLayouts.IsDefaultOrEmpty)
            {
                RamBankLayout layout = reference.BankLayouts[bank.Ordinal];
                RamLoopBank witness = reference.LoopBound.Banks[bank.Ordinal];
                if (layout.Target != bank.Target || layout.Ordinal != bank.Ordinal || layout.Offset != 0 ||
                    layout.Elements != bank.Elements || layout.InitialVersion != snapshot.SsaVersion ||
                    layout.Accesses.Count(a => a.IsWrite) != witness.WriteCount ||
                    layout.Accesses.Count(a => !a.IsWrite) != witness.ReadCount) throw Invalid();
            }
            for (int i = 0; i < bank.Elements; i++)
                if (!Matches($"cw_mem_{bank.Ordinal}_{i}", new HwBitVectorType(8), snapshot.Elements[i])) throw Invalid();
        }
    }

    public static ImmutableArray<RamExecutionPhase> Describe(RamAllocationPlan plan)
    {
        if (!plan.TryReservations(out _)) throw new InvalidDataException("Invalid RAM phase reservations.");
        List<RamExecutionPhase> phases = new List<RamExecutionPhase> { new(0, null, "SampleInputs", null) };

        foreach (RamControlPhase block in plan.Phases)
        {
            int launch = plan.LaunchPhase(block.Phase);

            int count = plan.CommitOffset(block.Phase);
            int reads = plan.ReadCycles(block.Phase);
            (int Issue, int Latency)[] events = plan.Units.Where(u => u.Timing is not null)
                .SelectMany(u => u.Uses.Where(use => use.Phase == block.Phase)
                    .Select(use => (Issue: reads + use.IssueOffset, Latency: u.Timing!.ResultLatency)))
                .ToArray();
            for (int i = 0; i < count; i++)
            {
                string action = i < reads ? "CaptureMemoryRead" :
                    events.Any(e => e.Issue == i) ? "CaptureOperands" :
                    events.Any(e => e.Issue + e.Latency - 1 == i) ? "CaptureResult" :
                    events.Any(e => e.Latency == 3 && e.Issue + 1 == i) ? "CaptureLowProduct" :
                    throw new InvalidDataException("Unaccounted registered issue cycle.");
                phases.Add(new(launch + i, block.Block, action, i + 1 == count ? block.Phase : launch + i + 1));
            }
            phases.Add(new(block.Phase, block.Block, "CommitBlock", null));
        }
        ImmutableArray<RamExecutionPhase> ordered = phases.OrderBy(p => p.Phase).ToImmutableArray();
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

        if (reset) return new(Phases, entry, Logical.RisingEdge(true, enable, inputs, token), 0, 0, MaximumEnabledEdges);
        if (!enable) return this;
        int edges = Phase == 0 ? 1 : checked(EnabledEdges + 1);
        if (edges > MaximumEnabledEdges) throw new InvalidDataException("Physical execution exceeded its edge bound.");
        if (Phases[Phase].NextPhase is int next)
            return new(Phases, entry, Logical, next, edges, MaximumEnabledEdges);
        IRamTransactionState logical = Logical.RisingEdge(false, true, inputs, token);
        int target = logical.NextBlock is null ? 0 : entry[logical.NextBlock];
        return new(Phases, entry, logical, target, edges, MaximumEnabledEdges);
    }
}
