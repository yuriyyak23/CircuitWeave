using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Per-field source versions. Version zero denotes the incoming state of that field.</summary>
public sealed record PackedStateEffectV1(int Block, IFieldSymbol Field, int SpanStart,
    PackedStateAccessKindV1 Kind, int Before, int After);
public sealed record PackedStatePhiV1(int Block, IFieldSymbol Field, int Version,
    ImmutableDictionary<int, int> Incoming);
public sealed record PackedStateSsaV1(ImmutableArray<PackedStateEffectV1> Effects,
    ImmutableArray<PackedStatePhiV1> Joins, ImmutableDictionary<IFieldSymbol, int> ExitVersions);

internal static class PackedStateSsaBuilder
{
    internal static PackedStateSsaV1 Build(IMethodBodyOperation body, PackedStateAccessV1[] accesses,
        CancellationToken token)
    {
        var cfg = ControlFlowGraph.Create(body, token);
        if (cfg.Blocks.Length > 128 || accesses.Length > 1024 ||
            cfg.Blocks.Any(b => !b.IsReachable || b.EnclosingRegion.Kind is not
                (ControlFlowRegionKind.Root or ControlFlowRegionKind.LocalLifetime)))
            throw new InvalidOperationException("Packed state requires a bounded reachable CFG without handlers.");
        var fields = accesses.Select(a => a.Field).Distinct<IFieldSymbol>(SymbolEqualityComparer.Default).ToArray();
        var sites = accesses.ToDictionary(a => (a.SpanStart, a.SpanLength));
        var effects = ImmutableArray.CreateBuilder<PackedStateEffectV1>();
        var phis = ImmutableArray.CreateBuilder<PackedStatePhiV1>();
        var exits = new Dictionary<int, Dictionary<IFieldSymbol, int>>();
        var seen = new HashSet<(int, PackedStateAccessKindV1)>();
        int version = 0;
        foreach (var block in cfg.Blocks)
        {
            token.ThrowIfCancellationRequested();
            var predecessors = block.Predecessors.Select(e => e.Source.Ordinal).Distinct().ToArray();
            if (block.Predecessors.Any(e => e.Semantics is not
                    (ControlFlowBranchSemantics.Return or ControlFlowBranchSemantics.Regular)) ||
                predecessors.Any(p => p >= block.Ordinal) ||
                block.Kind != BasicBlockKind.Entry && predecessors.Length == 0)
                throw new InvalidOperationException("Unsupported state CFG edge or recurrence.");
            var current = new Dictionary<IFieldSymbol, int>(SymbolEqualityComparer.Default);
            foreach (var field in fields)
            {
                int first = predecessors.Length == 0 ? 0 : exits[predecessors[0]][field];
                if (predecessors.Any(p => exits[p][field] != first))
                {
                    if (phis.Count >= 4096) throw new InvalidOperationException("State join budget exceeded.");
                    first = ++version;
                    phis.Add(new(block.Ordinal, field, first,
                        predecessors.ToImmutableDictionary(p => p, p => exits[p][field])));
                }
                current.Add(field, first);
            }

            void Effect(IFieldReferenceOperation reference, PackedStateAccessKindV1 kind)
            {
                var span = reference.Syntax.Span;
                if (!sites.TryGetValue((span.Start, span.Length), out var site)) return;
                if (!SymbolEqualityComparer.Default.Equals(reference.Field, site.Field) ||
                    site.Kind != PackedStateAccessKindV1.ReadWrite && site.Kind != kind ||
                    !seen.Add((span.Start, kind)))
                    throw new InvalidOperationException("Ambiguous packed-state field effect.");
                int before = current[site.Field];
                if (kind == PackedStateAccessKindV1.Write) current[site.Field] = ++version;
                effects.Add(new(block.Ordinal, site.Field, span.Start, kind, before, current[site.Field]));
            }

            void Visit(IOperation op, int depth)
            {
                if (depth > 96) throw new InvalidOperationException("Packed state expression is too deep.");
                // A compound update reads its old value before evaluating the RHS, then commits.
                if (op is IAssignmentOperation { Target: IFieldReferenceOperation target } assignment)
                {
                    if (op is ICompoundAssignmentOperation) Effect(target, PackedStateAccessKindV1.Read);
                    Visit(assignment.Value, depth + 1);
                    Effect(target, PackedStateAccessKindV1.Write);
                }
                else if (op is IIncrementOrDecrementOperation { Target: IFieldReferenceOperation increment })
                {
                    Effect(increment, PackedStateAccessKindV1.Read);
                    Effect(increment, PackedStateAccessKindV1.Write);
                }
                else if (op is IFieldReferenceOperation field) Effect(field, PackedStateAccessKindV1.Read);
                else foreach (var child in op.ChildOperations) Visit(child, depth + 1);
            }

            foreach (var operation in block.Operations) Visit(operation, 0);
            if (block.BranchValue is { } condition) Visit(condition, 0);
            exits.Add(block.Ordinal, current);
        }
        if (seen.Count != accesses.Sum(a => a.Kind == PackedStateAccessKindV1.ReadWrite ? 2 : 1))
            throw new InvalidOperationException("Not every source field access maps to a unique CFG effect.");
        return new(effects.ToImmutable(), phis.ToImmutable(),
            exits[cfg.Blocks[^1].Ordinal].ToImmutableDictionary(SymbolEqualityComparer.Default));
    }
}
