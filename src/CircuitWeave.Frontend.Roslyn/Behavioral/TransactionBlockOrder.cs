namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// At most 64 byte cells per transaction bank. Cells covers all iterations;
// a relative offset can distinguish accesses only within the same iteration.
internal readonly record struct TransactionAddressRange(ulong Cells, string? InductionPhi, long Offset)
{
    internal bool IntersectsInPhase(TransactionAddressRange other) =>
        (Cells & other.Cells) != 0 &&
        (InductionPhi is null || InductionPhi != other.InductionPhi || Offset == other.Offset);
}

/// <summary>One ordering of scalar instructions and memory effects for both lowering and execution.</summary>
internal sealed record TransactionBlockOrder(
    Dictionary<int, BehavioralInstruction> Instructions,
    Dictionary<int, BehavioralMemoryOperation> Effects, int[] Positions)
{
    // Derived only from the validated executable SSA. Never trust a saved range
    // or a source-level hint when deciding whether a write can be bypassed.
    internal IReadOnlyDictionary<string, TransactionAddressRange>? AddressRanges { get; init; }

    internal ulong PossibleCells(string address) =>
        AddressRanges is { } ranges && ranges.TryGetValue(address, out var range) ? range.Cells : ulong.MaxValue;

    internal bool MayOverlap(string left, string right)
    {
        if (AddressRanges is not { } ranges || !ranges.TryGetValue(left, out var a) ||
            !ranges.TryGetValue(right, out var b)) return true;
        return a.IntersectsInPhase(b);
    }

    internal static TransactionBlockOrder Create(BehavioralFunctionBodyBlock block,
        IEnumerable<BehavioralMemoryOperation> memory)
    {
        Dictionary<int, BehavioralInstruction> instructions = block.Instructions.ToDictionary(
            i => i.EffectOrder ?? throw new InvalidDataException("Cyclic BIR requires exact instruction order."));
        Dictionary<int, BehavioralMemoryOperation> effects = memory.ToDictionary(effect => effect.Order);
        int[] order = instructions.Keys.Concat(effects.Keys).Order().ToArray();
        if (order.Distinct().Count() != order.Length || order.Any(i => i < 0))
            throw new InvalidDataException("Cyclic BIR instruction/effect order overlaps.");
        return new(instructions, effects, order);
    }
}
