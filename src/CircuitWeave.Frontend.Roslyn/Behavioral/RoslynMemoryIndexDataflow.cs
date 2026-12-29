using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    // Re-evaluating an expression from the post-scan facts is valid only when
    // none of its operands can change a local during evaluation.
    private static bool PureIndexValue(IOperation? value) => value switch
    {
        { ConstantValue: { HasValue: true, Value: int } } => true,
        ILiteralOperation => true,
        ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
        IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
        IFieldReferenceOperation { Field.IsConst: true, Instance: null } => true,
        IParenthesizedOperation group => PureIndexValue(group.Operand),
        IConversionOperation { OperatorMethod: null, IsChecked: false, Conversion.IsIdentity: true } copy =>
            PureIndexValue(copy.Operand),
        IConversionOperation { OperatorMethod: null, IsImplicit: true, IsChecked: false,
            Conversion.IsNumeric: true, Type.SpecialType: SpecialType.System_Int32 } widen
            when widen.Operand.Type?.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte or
                SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Char =>
            PureIndexValue(widen.Operand),
        IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false,
            Type.SpecialType: SpecialType.System_Int32,
            OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.And or
                BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr or BinaryOperatorKind.LeftShift or
                BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift } binary =>
            PureIndexValue(binary.LeftOperand) && PureIndexValue(binary.RightOperand),
        _ => false
    };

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
                        // The old target value is read before the RHS. Only retain a
                        // transfer when the RHS cannot modify it or another local.
                        actions.Add((target.Local, PureIndexValue(compound.Value) ? compound : null, false));
                        break;
                    case IArgumentOperation { Parameter.RefKind: not RefKind.None,
                        Value: ILocalReferenceOperation argument }:
                        actions.Add((argument.Local, null, false));
                        break;
                    case IInvocationOperation invocation:
                        foreach (IOperation child in invocation.ChildOperations) Scan(child, depth + 1);
                        // A later argument may assign the local before the call writes through its alias.
                        foreach (var actual in invocation.Arguments)
                            if (actual.Parameter is { RefKind: not RefKind.None } &&
                                actual.Value is ILocalReferenceOperation aliased)
                                actions.Add((aliased.Local, null, false));
                        break;
                    case IArrayElementReferenceOperation { Indices: [var index] } access:
                        Scan(access.ArrayReference, depth + 1);
                        Scan(index, depth + 1);
                        if (index.Type?.SpecialType == SpecialType.System_Int32 &&
                            (PureIndexValue(index) || index.DescendantsAndSelf().All(op => op is ILocalReferenceOperation or
                                IParameterReferenceOperation or ILiteralOperation or IParenthesizedOperation or
                                IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false } ||
                                op is IConversionOperation { OperatorMethod: null } conversion &&
                                    (conversion.Conversion.IsIdentity ||
                                     Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                                         conversion, out _, out _, out _)))))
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
            uint Mask(IOperation? value) =>
                value is not ICompoundAssignmentOperation && !PureIndexValue(value) ? uint.MaxValue : value switch
            {
                { ConstantValue: { HasValue: true, Value: int n } } => unchecked((uint)n),
                ILocalReferenceOperation { Local.RefKind: RefKind.None } local =>
                    facts.GetValueOrDefault(local.Local, uint.MaxValue),
                IParenthesizedOperation group => Mask(group.Operand),
                IConversionOperation { OperatorMethod: null, Conversion.IsIdentity: true } copy => Mask(copy.Operand),
                // Only implicit, unchecked promotions of small integral types to
                // Int32 reach this branch. Signed values may extend the sign bit.
                IConversionOperation { OperatorMethod: null, IsImplicit: true, IsChecked: false,
                    Conversion.IsNumeric: true, Type.SpecialType: SpecialType.System_Int32 } widen =>
                    widen.Operand.Type?.SpecialType switch
                    {
                        SpecialType.System_Byte => 0xffu,
                        SpecialType.System_UInt16 or SpecialType.System_Char => 0xffffu,
                        _ => uint.MaxValue
                    },
                IBinaryOperation { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32 } andOp => Mask(andOp.LeftOperand) & Mask(andOp.RightOperand),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr,
                    OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } union =>
                    Mask(union.LeftOperand) | Mask(union.RightOperand),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32 } arithmetic =>
                    ArithmeticMask(arithmetic.LeftOperand, arithmetic.RightOperand,
                        arithmetic.OperatorKind == BinaryOperatorKind.Subtract),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift, OperatorMethod: null, IsChecked: false, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32, RightOperand.Type.SpecialType: SpecialType.System_Int32 } shift =>
                    ShiftMask(shift.LeftOperand, shift.RightOperand, shift.OperatorKind),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None,
                        Type.SpecialType: SpecialType.System_Int32 } } target,
                    Value.Type.SpecialType: SpecialType.System_Int32 } update when PureIndexValue(update.Value) =>
                    ArithmeticMask(target, update.Value, update.OperatorKind == BinaryOperatorKind.Subtract),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift, OperatorMethod: null, IsChecked: false, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None,
                        Type.SpecialType: SpecialType.System_Int32 } } target,
                    Value.Type.SpecialType: SpecialType.System_Int32 } update when PureIndexValue(update.Value) =>
                    ShiftMask(target, update.Value, update.OperatorKind),
                _ => uint.MaxValue
            };
            uint ShiftMask(IOperation left, IOperation right, BinaryOperatorKind kind)
            {
                uint value = Mask(left), count = Mask(right);
                int? exact = right.ConstantValue is { HasValue: true, Value: int n } ? n & 31 : null;
                uint result = 0;
                // CLR masks Int32 shift counts to five bits. Enumerate every
                // possible low-bit combination, including zero for unknown bits.
                for (int amount = 0; amount < 32; amount++)
                {
                    if (exact is { } known ? amount != known : ((uint)amount & ~count) != 0)
                        continue;
                    result |= kind switch
                    {
                        BinaryOperatorKind.LeftShift => value << amount,
                        BinaryOperatorKind.RightShift => unchecked((uint)(unchecked((int)value) >> amount)),
                        BinaryOperatorKind.UnsignedRightShift => value >> amount,
                        _ => uint.MaxValue
                    };
                }
                return result;
            }
            uint ArithmeticMask(IOperation left, IOperation right, bool subtract)
            {
                uint leftMay = Mask(left), rightMay = Mask(right);
                uint leftMust = left.ConstantValue is { HasValue: true, Value: int a } ? unchecked((uint)a) : 0;
                uint rightMust = right.ConstantValue is { HasValue: true, Value: int b } ? unchecked((uint)b) : 0;
                // Track both possible carry values. Unknown bits may be zero or one.
                // Discard the final carry, matching unchecked Int32 arithmetic.
                int carries = 1;
                uint result = 0;
                for (int bit = 0; bit < 32; bit++)
                {
                    uint flag = 1u << bit;
                    int next = 0;
                    for (int x = 0; x <= 1; x++)
                    for (int y = 0; y <= 1; y++)
                    for (int carry = 0; carry <= 1; carry++)
                    {
                        if ((carries & (1 << carry)) == 0 ||
                            x == 0 && (leftMust & flag) != 0 || x == 1 && (leftMay & flag) == 0 ||
                            y == 0 && (rightMust & flag) != 0 || y == 1 && (rightMay & flag) == 0)
                            continue;
                        int value = subtract ? x - y - carry : x + y + carry;
                        if ((value & 1) != 0) result |= flag;
                        int outgoing = subtract ? (value < 0 ? 1 : 0) : (value >> 1);
                        next |= 1 << outgoing;
                    }
                    carries = next;
                }
                return result;
            }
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
