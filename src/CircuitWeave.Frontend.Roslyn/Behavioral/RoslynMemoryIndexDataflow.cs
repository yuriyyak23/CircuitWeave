using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    // Resolve the value reaching a local index, not the first assignment to its name.
    // Each bit in a fact may be one. OR joins all incoming paths, including the latch.
    private static Dictionary<IOperation, uint> LocalIndexMasks(BasicBlock[] blocks, BasicBlock entry,
        Dictionary<BasicBlock, HashSet<BasicBlock>> successors, CancellationToken token)
    {
        Dictionary<IOperation, uint> uses = new Dictionary<IOperation, uint>(ReferenceEqualityComparer.Instance);
        Dictionary<BasicBlock, List<(ILocalSymbol? Local, IOperation? Value, bool Read)>> transfers = new Dictionary<BasicBlock, List<(ILocalSymbol? Local, IOperation? Value, bool Read)>>();
        int budget = 8192;
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            List<(ILocalSymbol? Local, IOperation? Value, bool Read)> actions = transfers[block] = [];
            void Scan(IOperation operation, int depth)
            {
                if (--budget < 0 || depth > 64)
                    throw new InvalidOperationException("Memory index analysis exceeded the CFG operation budget.");
                switch (operation)
                {
                    case ISimpleAssignmentOperation { Target: ILocalReferenceOperation target } assignment:
                        Scan(assignment.Value, depth + 1);
                        actions.Add((target.Local, assignment.Value, false));
                        break;
                    case IVariableDeclaratorOperation variable:
                        if (variable.Initializer is { } initializer) Scan(initializer.Value, depth + 1);
                        actions.Add((variable.Symbol, variable.Initializer?.Value, false));
                        break;
                    case IIncrementOrDecrementOperation { Target: ILocalReferenceOperation increment }:
                        actions.Add((increment.Local, null, false));
                        break;
                    case ICompoundAssignmentOperation { Target: ILocalReferenceOperation target } compound:
                        Scan(compound.Value, depth + 1);
                        actions.Add((target.Local, null, false));
                        break;
                    case IArrayElementReferenceOperation { Indices: [var index] } access:
                        Scan(access.ArrayReference, depth + 1);
                        Scan(index, depth + 1);
                        if (index.Type?.SpecialType == SpecialType.System_Int32 &&
                            index.DescendantsAndSelf().All(op => op is ILocalReferenceOperation or
                                IParameterReferenceOperation or ILiteralOperation or IParenthesizedOperation or
                                IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false } ||
                                op is IConversionOperation { OperatorMethod: null } conversion &&
                                    (conversion.Conversion.IsIdentity ||
                                     Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                                         conversion, out _, out _, out _))))
                            actions.Add((null, index, true));
                        break;
                    default:
                        foreach (IOperation child in operation.ChildOperations) Scan(child, depth + 1);
                        break;
                }
            }
            foreach (IOperation operation in block.Operations) Scan(operation, 0);
            if (block.BranchValue is { } branch) Scan(branch, 0);
        }
        if (!transfers.Values.Any(rows => rows.Any(row => row.Read))) return uses;

        // Missing means unknown, including an uninitialized local at method entry.
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, uint>> inputs = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, uint>>
        {
            [entry] = new(SymbolEqualityComparer.Default)
        };
        Queue<BasicBlock> pending = new Queue<BasicBlock>();
        HashSet<BasicBlock> queued = new HashSet<BasicBlock> { entry };
        pending.Enqueue(entry);
        int remaining = 1_048_576;
        while (pending.TryDequeue(out BasicBlock? block))
        {
            token.ThrowIfCancellationRequested();
            queued.Remove(block);
            Dictionary<ILocalSymbol, uint> facts = new Dictionary<ILocalSymbol, uint>(inputs[block], SymbolEqualityComparer.Default);
            uint Mask(IOperation? value) => value switch
            {
                { ConstantValue: { HasValue: true, Value: int n } } => unchecked((uint)n),
                ILocalReferenceOperation { Local.RefKind: RefKind.None } local =>
                    facts.GetValueOrDefault(local.Local, uint.MaxValue),
                IParenthesizedOperation group => Mask(group.Operand),
                IConversionOperation { OperatorMethod: null, Conversion.IsIdentity: true } copy => Mask(copy.Operand),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32 } andOp => Mask(andOp.LeftOperand) & Mask(andOp.RightOperand),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr,
                    OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } union =>
                    Mask(union.LeftOperand) | Mask(union.RightOperand),
                _ => uint.MaxValue
            };
            remaining -= transfers[block].Count + facts.Count + 1;
            if (remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
            foreach ((ILocalSymbol? local, IOperation? value, bool read) in transfers[block])
            {
                if (read) uses[value!] = Mask(value);
                else if (local is { Type.SpecialType: SpecialType.System_Int32, RefKind: RefKind.None })
                {
                    uint bits = Mask(value);
                    if (bits == uint.MaxValue) facts.Remove(local);
                    else facts[local] = bits;
                }
            }
            foreach (BasicBlock next in successors[block])
            {
                bool changed = false;
                if (!inputs.TryGetValue(next, out Dictionary<ILocalSymbol, uint>? merged))
                {
                    inputs.Add(next, new(facts, SymbolEqualityComparer.Default));
                    changed = true;
                }
                else
                {
                    foreach ((ILocalSymbol? local, uint prior) in merged.ToArray())
                    {
                        uint union = prior | facts.GetValueOrDefault(local, uint.MaxValue);
                        if (union == prior) continue;
                        if (union == uint.MaxValue) merged.Remove(local);
                        else merged[local] = union;
                        changed = true;
                    }
                }
                if (changed && queued.Add(next)) pending.Enqueue(next);
            }
        }
        return uses;
    }
}
