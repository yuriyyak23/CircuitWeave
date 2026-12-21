using System.Collections.Immutable;
using CircuitWeave.Contracts;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class TransactionFsmMaterializer
{
    // Frozen projection of an already chosen allocation. No grouping, coloring or
    // replacement of a retained decision is permitted at this boundary.
    private sealed record PhysicalPlan(RamAllocationPlan? Allocation,
        ImmutableArray<HwPortContract> Ports, HwTimingContract Timing,
        ImmutableArray<RamBankLayout> Banks, ImmutableArray<RamControlPhase> Phases,
        ImmutableArray<int> Launches, ImmutableArray<int> CommitOffsets, int PhysicalPhases,
        ImmutableDictionary<string, RamChannelPool> Pools,
        ImmutableDictionary<string, FunctionalUnitReservation> Reservations,
        ImmutableDictionary<string, RamUnitUse> Uses)
    {
        internal static PhysicalPlan Bind(BehavioralFunctionBoundary boundary,
            IReadOnlyDictionary<string, TransactionBlockOrder> orders, RamLoopBound loop,
            ImmutableArray<RamBankLayout> banks, RamAllocationPlan? allocation,
            ImmutableArray<HwPortContract> ports, string clock, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ImmutableDictionary<string, FunctionalUnitReservation>? reservations = ImmutableDictionary<string, FunctionalUnitReservation>.Empty;
            if (allocation is not null && (!allocation.TryReservations(out _, out reservations) ||
                !allocation.MatchesChannelPolicy() || !allocation.MatchesLoop(loop) ||
                !allocation.Banks.SequenceEqual(banks.Select(b => new RamRegisterBank(b.Target, b.Ordinal, b.Elements)))))
                throw new InvalidDataException("RAM allocation differs from the executable BIR, banks or control.");
            if (!loop.Phases.SequenceEqual(boundary.Body.Blocks.Select((b, i) =>
                new RamControlPhase(b.Id, i + 1, b.TrueTarget, b.FalseTarget))))
                throw new InvalidDataException("RAM phase graph differs from the executable BIR.");
            if (allocation?.MemorySchedule is { } memory)
            {
                Dictionary<(int Phase, int Order), RamScheduledMemoryAccess> rows = memory.Accesses.ToDictionary(a => (a.Phase, a.Order));
                Dictionary<(int Phase, int Order), int> readCycles = memory.Accesses.Where(a => a.OutputVersion is null)
                    .ToDictionary(a => (a.Phase, a.Order), a => a.Cycle);
                foreach (RamBankLayout bank in banks)
                foreach (RamBankAccess effect in bank.Accesses)
                {
                    token.ThrowIfCancellationRequested();
                    if (!rows.Remove((effect.Phase, effect.Order), out RamScheduledMemoryAccess? access) ||
                        access.Bank != bank.Ordinal || access.Region != bank.BackingRegion ||
                        access.InputVersion != effect.InputVersion || access.OutputVersion != effect.OutputVersion ||
                        access.Guard != effect.GuardValueId || access.Address != effect.IndexValue || access.Data != effect.DataValue)
                        throw new InvalidDataException("Unbound memory effect, predicate or SSA version.");
                    // Layout dependencies include address, data, predicates and forwarded
                    // writes. Read data is registered, so same-cycle use is illegal.
                    if (effect.RequiredReadOrders.IsDefault)
                    {
                        if (readCycles.Any(r => r.Key.Phase == effect.Phase &&
                            r.Key.Order < effect.Order && r.Value >= access.Cycle))
                            throw new InvalidDataException("Memory effect precedes the conservative read barrier.");
                    }
                    else foreach (int order in effect.RequiredReadOrders)
                        if (order >= effect.Order || !readCycles.TryGetValue((effect.Phase, order), out int issued) ||
                            issued >= access.Cycle)
                            throw new InvalidDataException("Memory effect precedes a required registered result.");
                }
                if (rows.Count != 0) throw new InvalidDataException("Extra scheduled memory access.");
            }
            if (allocation is not null &&
                (allocation.MemorySchedule is not null || allocation.Units.Any(unit => unit.Timing is not null)))
                RamScheduleProjection.Verify(boundary, orders, allocation, reservations, token);
            ImmutableDictionary<string, RamUnitUse> uses = (allocation?.Units ?? []).SelectMany(u => u.Uses)
                .ToImmutableDictionary(u => u.Result, StringComparer.Ordinal);
            if (uses.Count != reservations.Count || uses.Keys.Any(id => !reservations.ContainsKey(id)))
                throw new InvalidDataException("Incomplete functional unit binding.");
            int maximum = allocation?.MaximumEnabledEdges(loop.MaximumEnabledEdges) ?? loop.MaximumEnabledEdges;
            return new(allocation, ports, new(maximum, maximum, clock), banks, loop.Phases,
                [.. loop.Phases.Select(p => allocation?.LaunchPhase(p.Phase) ?? p.Phase)],
                [.. loop.Phases.Select(p => allocation?.CommitOffset(p.Phase) ?? 0)],
                allocation?.PhysicalPhaseCount() ?? loop.Phases.Length,
                (allocation?.ChannelPools() ?? []).ToImmutableDictionary(p => p.ResourceId(), StringComparer.Ordinal),
                reservations, uses);
        }
    }
}
