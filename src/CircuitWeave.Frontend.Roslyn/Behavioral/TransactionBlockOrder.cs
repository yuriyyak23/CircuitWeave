namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// At most 64 byte cells per transaction bank. Cells covers all iterations;
// progressions tied to the same loop's induction identity can also be compared
// within one iteration, even if they combine different scalar header phis.
internal readonly record struct TransactionAddressRange(ulong Cells, string? InductionPhi, long First, long Step, int Trips)
{
    // The affine part starts after zero to three exceptional values.
    internal long? SecondSeed { get; init; }
    internal long? ThirdSeed { get; init; }
    internal long? TailFirst { get; init; }

    internal bool IntersectsInPhase(TransactionAddressRange other)
    {
        if ((Cells & other.Cells) == 0) return false;
        if (InductionPhi is null || InductionPhi != other.InductionPhi || Trips != other.Trips) return true;
        if (First == other.First) return true;
        if (Trips <= 1) return false;
        long second = SecondSeed ?? TailFirst ?? First + Step;
        long otherSecond = other.SecondSeed ?? other.TailFirst ?? other.First + other.Step;
        if (second == otherSecond) return true;
        if (Trips <= 2) return false;
        long third = ThirdSeed ?? (SecondSeed.HasValue ? TailFirst!.Value : second + Step);
        long otherThird = other.ThirdSeed ?? (other.SecondSeed.HasValue ? other.TailFirst!.Value : otherSecond + other.Step);
        if (third == otherThird) return true;
        if (Trips <= 3) return false;
        long fourth = ThirdSeed.HasValue ? TailFirst!.Value : third + Step;
        long otherFourth = other.ThirdSeed.HasValue ? other.TailFirst!.Value : otherThird + other.Step;
        long delta = Step - other.Step;
        long difference = otherFourth - fourth;
        if (delta == 0) return difference == 0;
        long trip = difference / delta;
        return difference % delta == 0 && trip >= 0 && trip < Trips - 3;
    }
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
