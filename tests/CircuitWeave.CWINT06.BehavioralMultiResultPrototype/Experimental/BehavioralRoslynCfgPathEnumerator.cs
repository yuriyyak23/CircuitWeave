using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

/// <summary>
/// Bounded, diagnostic Roslyn CFG path enumerator. It extracts branch predicates and block
/// sequences only; callers must supply typed effect projection and exact source bindings.
/// Loops, exceptional edges, switch dispatch, and implicit fallthrough ambiguities refuse.
/// </summary>
internal sealed record BehavioralRoslynCfgPath(string Id, IReadOnlyList<int> BlockOrdinals,
    IReadOnlyList<(string ValueId, bool ExpectedValue)> Predicates, int ExitBlockOrdinal);

internal sealed record BehavioralRoslynCfgPredicateBinding(string ValueId, bool Inverted = false);

internal sealed record BehavioralRoslynCfgPathResult(IReadOnlyList<BehavioralRoslynCfgPath>? Paths,
    string? Refusal)
{
    public bool Accepted => Paths is not null;
}

internal static class BehavioralRoslynCfgPathEnumerator
{
    private const int MaxBlocks = 32;
    private const int MaxPaths = 64;

    public static BehavioralRoslynCfgPathResult TryEnumerate(ControlFlowGraph cfg,
        Func<IOperation, BehavioralRoslynCfgPredicateBinding?> predicateBinding)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        ArgumentNullException.ThrowIfNull(predicateBinding);
        BehavioralRoslynCfgPathResult Refuse(string reason) => new(null, reason);
        if (cfg.Blocks.Length is < 3 or > MaxBlocks)
            return Refuse("CFG block count is outside the bounded path profile.");
        BasicBlock[] entries = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Entry).ToArray();
        BasicBlock[] exits = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Exit).ToArray();
        if (entries.Length != 1 || exits.Length != 1)
            return Refuse("CFG must have one entry and one exit.");
        if (cfg.Blocks.Any(block => block.Operations.Concat(block.BranchValue is { } value ? [value] : [])
                .SelectMany(DescendantsAndSelf).Any(operation =>
                    operation is ILoopOperation or ISwitchOperation or ITryOperation)))
            return Refuse("Loop, switch, and try operations are outside the path profile.");
        if (cfg.Blocks.SelectMany(block => new[] { block.FallThroughSuccessor, block.ConditionalSuccessor })
                .Where(branch => branch is not null).Any(branch => branch!.Semantics is not
                    (ControlFlowBranchSemantics.Regular or ControlFlowBranchSemantics.Return)))
            return Refuse("Exceptional and process-termination edges are outside the path profile.");

        var result = new List<BehavioralRoslynCfgPath>();
        var active = new HashSet<int>();
        var reached = new HashSet<int>();
        var blockPath = new List<int>();
        var predicates = new List<(string ValueId, bool ExpectedValue)>();
        int terminalPathsVisited = 0;
        string? refusal = null;
        Visit(entries[0]);
        if (refusal is not null) return Refuse(refusal);
        if (reached.Count != cfg.Blocks.Length)
            return Refuse("Every Roslyn CFG block must belong to an enumerated entry-to-exit path.");
        if (result.Count == 0 || result.Count > MaxPaths)
            return Refuse("CFG produced no paths or exceeded the path cap.");
        return new(result, null);

        void Visit(BasicBlock block)
        {
            if (refusal is not null) return;
            if (!active.Add(block.Ordinal)) { refusal = "Cyclic CFG is outside the acyclic path profile."; return; }
            reached.Add(block.Ordinal);
            blockPath.Add(block.Ordinal);
            if (block.Kind == BasicBlockKind.Exit)
            {
                if (++terminalPathsVisited > MaxPaths)
                {
                    refusal = "CFG exceeds the bounded path count.";
                    blockPath.RemoveAt(blockPath.Count - 1);
                    active.Remove(block.Ordinal);
                    return;
                }
                var normalized = new Dictionary<string, bool>(StringComparer.Ordinal);
                bool feasible = true;
                foreach ((string valueId, bool expected) in predicates)
                {
                    if (normalized.TryGetValue(valueId, out bool prior) && prior != expected)
                    {
                        feasible = false;
                        break;
                    }
                    normalized[valueId] = expected;
                }
                if (feasible)
                    result.Add(new("path-" + result.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        blockPath.ToArray(), normalized.Select(pair => (pair.Key, pair.Value)).ToArray(), block.Ordinal));
            }
            else
            {
                BasicBlock? fall = block.FallThroughSuccessor?.Destination;
                BasicBlock? conditional = block.ConditionalSuccessor?.Destination;
                bool hasConditional = block.ConditionalSuccessor is not null;
                if (hasConditional)
                {
                    if (block.BranchValue is null || fall is null || conditional is null ||
                        block.ConditionKind is not (ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse))
                    { refusal = "Conditional CFG block lacks a uniquely mapped predicate and two successors."; }
                    else if (predicateBinding(block.BranchValue) is not { ValueId.Length: > 0 } binding)
                    { refusal = "Conditional CFG predicate has no caller-supplied typed SSA binding."; }
                    else
                    {
                        bool conditionalValue = (block.ConditionKind == ControlFlowConditionKind.WhenTrue) ^ binding.Inverted;
                        predicates.Add((binding.ValueId, conditionalValue));
                        Visit(conditional);
                        predicates.RemoveAt(predicates.Count - 1);
                        predicates.Add((binding.ValueId, !conditionalValue));
                        Visit(fall);
                        predicates.RemoveAt(predicates.Count - 1);
                    }
                }
                else if (fall is not null)
                    Visit(fall);
                else if (block.Kind != BasicBlockKind.Exit)
                    refusal = "Non-exit CFG block has no supported successor.";
            }
            blockPath.RemoveAt(blockPath.Count - 1);
            active.Remove(block.Ordinal);
        }
    }

    private static IEnumerable<IOperation> DescendantsAndSelf(IOperation operation)
    {
        yield return operation;
        foreach (IOperation child in operation.ChildOperations)
        foreach (IOperation nested in DescendantsAndSelf(child)) yield return nested;
    }
}
