using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>A same-compilation owned helper that mutates one caller's packed state value.</summary>
internal sealed record PackedStateCall(IMethodSymbol Method, int StateOrdinal, PackedStateSsaV1 Ssa)
{
    // A negative ordinal denotes the implicit instance receiver.
    public bool HasInstanceReceiver => StateOrdinal < 0;
    // Populated only after every object argument has resolved to the same caller storage.
    internal IReadOnlySet<int>? ReceiverOrdinals { get; init; }
    internal bool IsReceiver(int ordinal) => ordinal == StateOrdinal || ReceiverOrdinals?.Contains(ordinal) == true;
    public bool IsSetter => Method.MethodKind == MethodKind.PropertySet;

    // Only the first incoming read and final outgoing definition cross the call.
    // Intermediate versions and path predicates remain in the cloned executable graph.
    internal IEnumerable<(PackedStateFieldBindingV1 Field, PackedStateAccessKindV1 Kind)> BoundaryEffects()
    {
        var reads = new Dictionary<PackedStateFieldBindingV1, int>();
        var writes = new Dictionary<PackedStateFieldBindingV1, int>();
        foreach (var effect in Ssa.Effects)
        {
            if (effect.ReadValue is { Version: 0 })
                reads.TryAdd(effect.Location, effect.Sequence);
            if (effect.Kind == PackedStateAccessKindV1.Write)
                writes[effect.Location] = effect.Sequence;
        }
        var used = Ssa.ExecutableInstructions.SelectMany(i => i.Operands).ToHashSet(StringComparer.Ordinal);
        var ordered = new List<(int Order, PackedStateFieldBindingV1 Field, PackedStateAccessKindV1 Kind)>();
        foreach (var (field, initial) in Ssa.InitialValues)
        {
            if (!Ssa.ExitVersions.TryGetValue(field, out int exit) ||
                (exit != 0) != writes.ContainsKey(field))
                throw new InvalidOperationException("Packed helper boundary disagrees with its exit versions.");

            // A conditional hold can consume the initial value without a source read.
            // Make that implicit input visible before any of the helper's writes.
            if (reads.TryGetValue(field, out int read))
            {
                // A later CFG block can read version zero on a sibling branch.
                // Its incoming dependency must precede the merged caller definition.
                if (writes.TryGetValue(field, out int lastWrite) && lastWrite < read)
                    read = -1;
                ordered.Add((read, field, PackedStateAccessKindV1.Read));
            }
            else if (used.Contains(initial))
                ordered.Add((-1, field, PackedStateAccessKindV1.Read));
            if (writes.TryGetValue(field, out int write))
                ordered.Add((write, field, PackedStateAccessKindV1.Write));
        }
        foreach (var effect in ordered.OrderBy(e => e.Order).ThenBy(e => e.Field.LeastSignificantBit))
            yield return (effect.Field, effect.Kind);
    }
}
