using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    private static bool IsRegionAncestor(ControlFlowRegion ancestor, ControlFlowRegion region)
    {
        for (ControlFlowRegion? current = region; current is not null; current = current.EnclosingRegion)
            if (ReferenceEquals(current, ancestor)) return true;
        return false;
    }

    private static bool TryIntegralShape(ITypeSymbol? type, out int width, out bool signed)
    {
        (width, signed) = type?.SpecialType switch
        {
            SpecialType.System_Byte => (8, false),
            SpecialType.System_SByte => (8, true),
            SpecialType.System_Int16 => (16, true),
            SpecialType.System_UInt16 or SpecialType.System_Char => (16, false),
            SpecialType.System_Int32 => (32, true),
            SpecialType.System_UInt32 => (32, false),
            _ => (0, false)
        };
        return width != 0;
    }

    // Facts are represented as possible one-bits after conversion to Int32.
    // Narrow stores truncate, then extend the possible sign bit when signed.
    private static uint NormalizeIntegralMask(uint bits, ITypeSymbol? type)
    {
        if (!TryIntegralShape(type, out int width, out bool signed)) return uint.MaxValue;
        if (width == 32) return bits;
        uint lowMask = (1u << width) - 1;
        bits &= lowMask;
        if (signed && (bits & (1u << (width - 1))) != 0)
            bits |= ~lowMask;
        return bits;
    }

    private static bool TryConstantMask(IOperation value, out uint bits)
    {
        bits = 0;
        if (!value.ConstantValue.HasValue || value.ConstantValue.Value is null ||
            !TryIntegralShape(value.Type, out _, out _)) return false;
        bits = value.ConstantValue.Value switch
        {
            sbyte n => unchecked((uint)n),
            byte n => n,
            short n => unchecked((uint)n),
            ushort n => n,
            char n => n,
            int n => unchecked((uint)n),
            uint n => n,
            _ => uint.MaxValue
        };
        return value.ConstantValue.Value is sbyte or byte or short or ushort or char or int or uint;
    }

    // Re-evaluating an expression from the post-scan facts is valid only when
    // none of its operands can change a local during evaluation.
    private static bool PureIndexValue(IOperation? value) => value switch
    {
        { ConstantValue: { HasValue: true, Value: sbyte or byte or short or ushort or char or int or uint } } => true,
        ILiteralOperation => true,
        ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
        IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
        IFieldReferenceOperation { Field.IsConst: true, Instance: null } => true,
        IParenthesizedOperation group => PureIndexValue(group.Operand),
        IConversionOperation { OperatorMethod: null } conversion
            when conversion.Conversion.Exists && TryIntegralShape(conversion.Type, out _, out _) &&
                         TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                 (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                 (!conversion.IsChecked || Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                     conversion, out _, out _, out _)) =>
            PureIndexValue(conversion.Operand),
        IUnaryOperation { OperatorMethod: null, IsLifted: false,
            OperatorKind: UnaryOperatorKind.Plus or UnaryOperatorKind.BitwiseNegation } unary
            when (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary)) &&
                 TryIntegralShape(unary.Type, out _, out _) &&
                 SymbolEqualityComparer.Default.Equals(unary.Operand.Type, unary.Type) =>
            PureIndexValue(unary.Operand),
        IBinaryOperation checkedIdentity
            when RoslynScalarOperationFacts.TryGetSafeCheckedArithmeticIdentity(checkedIdentity, out _) =>
            PureIndexValue(checkedIdentity.LeftOperand),
        IBinaryOperation unsignedPowerOfTwoDivision
            when RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(unsignedPowerOfTwoDivision, out _) =>
            PureIndexValue(unsignedPowerOfTwoDivision.LeftOperand) &&
            PureIndexValue(unsignedPowerOfTwoDivision.RightOperand),
        IBinaryOperation checkedDivision
            when RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(checkedDivision) =>
            PureIndexValue(checkedDivision.LeftOperand),
        IBinaryOperation checkedShift
            when Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(checkedShift) =>
            PureIndexValue(checkedShift.LeftOperand) && PureIndexValue(checkedShift.RightOperand),
        IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false,
            Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32,
            OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
                BinaryOperatorKind.And or
                BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr } binary =>
            PureIndexValue(binary.LeftOperand) && PureIndexValue(binary.RightOperand),
        _ => false
    };

    // Resolve the value reaching a local index, not the first assignment to its name.
    // Each bit in a fact may be one. OR joins all incoming paths, including the latch.
    private static Dictionary<IOperation, uint> LocalIndexMasks(BasicBlock[] blocks, BasicBlock entry,
        Dictionary<BasicBlock, HashSet<BasicBlock>> successors, CancellationToken token, Compilation compilation,
        out Dictionary<IOperation, int> upperBounds)
    {
        Dictionary<IOperation, uint> uses = new Dictionary<IOperation, uint>(ReferenceEqualityComparer.Instance);
        upperBounds = new Dictionary<IOperation, int>(ReferenceEqualityComparer.Instance);
        Dictionary<BasicBlock, List<(ILocalSymbol? Local, IOperation? Value, bool Read)>> transfers = new Dictionary<BasicBlock, List<(ILocalSymbol? Local, IOperation? Value, bool Read)>>();
        Dictionary<CaptureId, List<(BasicBlock Block, ControlFlowRegion Region, IOperation Value, int SpanStart)>> captureDefinitions = new();
        Dictionary<BasicBlock, List<int>> captureAliasWriteStarts = new();
        Dictionary<BasicBlock, HashSet<BasicBlock>> predecessors = blocks.ToDictionary(
            block => block, _ => new HashSet<BasicBlock>());
        foreach (var (from, targets) in successors)
            foreach (var target in targets) predecessors[target].Add(from);
        Dictionary<BasicBlock, HashSet<BasicBlock>> dominators = blocks.ToDictionary(
            block => block, block => new HashSet<BasicBlock>(blocks));
        dominators[entry] = [entry];
        bool domChanged;
        do
        {
            domChanged = false;
            foreach (BasicBlock block in blocks)
            {
                if (ReferenceEquals(block, entry)) continue;
                if (predecessors[block].Count == 0)
                {
                    if (!dominators[block].SetEquals([block]))
                    {
                        dominators[block] = [block];
                        domChanged = true;
                    }
                    continue;
                }
                HashSet<BasicBlock> next = new(blocks);
                foreach (BasicBlock predecessor in predecessors[block])
                    next.IntersectWith(dominators[predecessor]);
                next.Add(block);
                if (!next.SetEquals(dominators[block]))
                {
                    dominators[block] = next;
                    domChanged = true;
                }
            }
        } while (domChanged);
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            void Collect(IOperation operation, int depth)
            {
                if (depth > 64) return;
                if (operation is IFlowCaptureOperation capture &&
                    capture.Value.Type?.SpecialType == SpecialType.System_Int32)
                {
                    if (!captureDefinitions.TryGetValue(capture.Id, out var definitions))
                        captureDefinitions[capture.Id] = definitions = [];
                    definitions.Add((block, block.EnclosingRegion, capture.Value, capture.Syntax.SpanStart));
                }
                if (operation is IInvocationOperation invocation &&
                    invocation.Arguments.Any(argument => argument.Parameter?.RefKind is not null &&
                        argument.Parameter.RefKind != RefKind.None))
                {
                    if (!captureAliasWriteStarts.TryGetValue(block, out var starts))
                        captureAliasWriteStarts[block] = starts = [];
                    starts.Add(operation.Syntax.SpanStart);
                }
                foreach (IOperation child in operation.ChildOperations)
                    Collect(child, depth + 1);
            }
            foreach (IOperation operation in block.Operations) Collect(operation, 0);
            if (block.BranchValue is { } branch) Collect(branch, 0);
        }
        IOperation? ResolveCapture(IFlowCaptureReferenceOperation reference, BasicBlock readBlock, int readSpan)
        {
            if (!captureDefinitions.TryGetValue(reference.Id, out var definitions)) return null;
            var candidates = definitions.Where(definition =>
                dominators[readBlock].Contains(definition.Block) &&
                IsRegionAncestor(definition.Region, readBlock.EnclosingRegion) &&
                (definition.Block != readBlock || definition.SpanStart < readSpan)).ToArray();
            if (candidates.Length == 0) return null;
            if (candidates.Length == 1) return candidates[0].Value;

            (BasicBlock Block, ControlFlowRegion Region, IOperation Value, int SpanStart)? latest = null;
            foreach (var candidate in candidates)
            {
                bool dominatesEveryOther = candidates.All(other =>
                    other.Block == candidate.Block
                        ? other.SpanStart <= candidate.SpanStart
                        : dominators[candidate.Block].Contains(other.Block));
                if (!dominatesEveryOther) continue;
                if (latest is not null) return null;
                latest = candidate;
            }
            return latest?.Value;
        }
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
                    case IFlowCaptureOperation capture:
                        Scan(capture.Value, depth + 1);
                        break;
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
                    case IInvocationOperation copyCall when Behavioral.TransactionArrayCopy.TryBind(copyCall, compilation, out var copy):
                        foreach (var (_, index) in copy.ScalarArguments(copyCall))
                        {
                            Scan(index, depth + 1);
                            // Count controls which lanes execute but is not an address.
                            // Snapshot its reaching local mask at this exact argument
                            // position, after earlier actuals and before later actuals.
                            if (PureIndexValue(index)) actions.Add((null, index, true));
                        }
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
                        IOperation? capturedValue = index is IFlowCaptureReferenceOperation reference
                            ? ResolveCapture(reference, block, index.Syntax.SpanStart)
                            : null;
                        IOperation? indexedValue = capturedValue is not null &&
                            !captureAliasWriteStarts.Any(pair =>
                                dominators[block].Contains(pair.Key) &&
                                (pair.Key != block || pair.Value.Any(start => start <= index.Syntax.SpanStart)))
                            ? capturedValue : index;
                        if (indexedValue?.Type?.SpecialType == SpecialType.System_Int32 &&
                            (PureIndexValue(indexedValue) || indexedValue.DescendantsAndSelf().All(op => op is ILocalReferenceOperation or
                                IParameterReferenceOperation or ILiteralOperation or IParenthesizedOperation or
                                IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false } ||
                                op is IConversionOperation { OperatorMethod: null } conversion &&
                                    conversion.Conversion.Exists &&
                                    ((!conversion.IsChecked && conversion.Conversion.IsIdentity) ||
                                     Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                                         conversion, out _, out _, out _)))))
                            actions.Add((null, indexedValue, true));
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
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>> upperInputs = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>>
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
            Dictionary<ILocalSymbol, int> numericFacts = new Dictionary<ILocalSymbol, int>(upperInputs[block], SymbolEqualityComparer.Default);
            uint Mask(IOperation? value) =>
                value is not ICompoundAssignmentOperation && !PureIndexValue(value) ? uint.MaxValue : value switch
            {
                IOperation constant when TryConstantMask(constant, out uint bits) =>
                    NormalizeIntegralMask(bits, constant.Type),
                ILocalReferenceOperation { Local.RefKind: RefKind.None } local =>
                    facts.GetValueOrDefault(local.Local, uint.MaxValue),
                IParenthesizedOperation group => Mask(group.Operand),
                IConversionOperation { OperatorMethod: null } conversion
                    when conversion.Conversion.Exists && TryIntegralShape(conversion.Type, out _, out _) &&
                         TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                         (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                         (!conversion.IsChecked || Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                             conversion, out _, out _, out _)) =>
                    NormalizeIntegralMask(NormalizeIntegralMask(Mask(conversion.Operand), conversion.Operand.Type),
                        conversion.Type),
                IUnaryOperation { OperatorKind: UnaryOperatorKind.Plus, OperatorMethod: null,
                    IsLifted: false } plus
                    when (!plus.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(plus)) &&
                         TryIntegralShape(plus.Type, out _, out _) &&
                         SymbolEqualityComparer.Default.Equals(plus.Operand.Type, plus.Type) =>
                    NormalizeIntegralMask(Mask(plus.Operand), plus.Type),
                IUnaryOperation { OperatorKind: UnaryOperatorKind.BitwiseNegation, OperatorMethod: null,
                    IsLifted: false } complement
                    when (!complement.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(complement)) &&
                         TryIntegralShape(complement.Type, out _, out _) &&
                         SymbolEqualityComparer.Default.Equals(complement.Operand.Type, complement.Type) =>
                    // A possible one is not a guaranteed one. Only the constant arm above
                    // has enough information to clear bits after a complement.
                    NormalizeIntegralMask(uint.MaxValue, complement.Type),
                IBinaryOperation checkedIdentity
                    when RoslynScalarOperationFacts.TryGetSafeCheckedArithmeticIdentity(checkedIdentity,
                        out bool checkedIdentityZero) &&
                         TryIntegralShape(checkedIdentity.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedIdentityZero
                        ? 0u : Mask(checkedIdentity.LeftOperand), checkedIdentity.Type),
                IBinaryOperation unsignedPowerOfTwoDivision
                    when RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(unsignedPowerOfTwoDivision,
                             out int unsignedDivisorShift) &&
                         TryIntegralShape(unsignedPowerOfTwoDivision.Type, out _, out bool unsignedResultSigned) &&
                         !unsignedResultSigned =>
                    NormalizeIntegralMask(unsignedPowerOfTwoDivision.OperatorKind == BinaryOperatorKind.Divide
                        ? Mask(unsignedPowerOfTwoDivision.LeftOperand) >> unsignedDivisorShift
                        : Mask(unsignedPowerOfTwoDivision.LeftOperand) & ((1u << unsignedDivisorShift) - 1),
                        unsignedPowerOfTwoDivision.Type),
                IBinaryOperation checkedDivision
                    when RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(checkedDivision) &&
                         TryIntegralShape(checkedDivision.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedDivision.OperatorKind == BinaryOperatorKind.Remainder
                        ? 0u : Mask(checkedDivision.LeftOperand), checkedDivision.Type),
                ICompoundAssignmentOperation checkedIdentity
                    when RoslynScalarOperationFacts.TryGetSafeCheckedCompoundArithmeticIdentity(checkedIdentity,
                        out bool checkedCompoundZero) &&
                         checkedIdentity.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None } &&
                         TryIntegralShape(checkedIdentity.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedCompoundZero
                        ? 0u : Mask(checkedIdentity.Target), checkedIdentity.Type),
                ICompoundAssignmentOperation unsignedPowerOfTwoDivisionCompound
                    when RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(
                             unsignedPowerOfTwoDivisionCompound, out int unsignedCompoundShift) &&
                         unsignedPowerOfTwoDivisionCompound.Target is ILocalReferenceOperation
                             { Local.RefKind: RefKind.None } compoundTarget &&
                         TryIntegralShape(unsignedPowerOfTwoDivisionCompound.Type, out _, out bool compoundSigned) &&
                         !compoundSigned =>
                    NormalizeIntegralMask(
                        unsignedPowerOfTwoDivisionCompound.OperatorKind == BinaryOperatorKind.Divide
                            ? Mask(compoundTarget) >> unsignedCompoundShift
                            : Mask(compoundTarget) & ((1u << unsignedCompoundShift) - 1),
                        unsignedPowerOfTwoDivisionCompound.Type),
                ICompoundAssignmentOperation checkedDivisionCompound
                    when RoslynScalarOperationFacts.IsSafeCheckedConstantCompoundDivisionOrRemainder(
                        checkedDivisionCompound) &&
                         checkedDivisionCompound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None } &&
                         TryIntegralShape(checkedDivisionCompound.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedDivisionCompound.OperatorKind == BinaryOperatorKind.Remainder
                        ? 0u : Mask(checkedDivisionCompound.Target), checkedDivisionCompound.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsLifted: false,
                    IsChecked: false } andOp when TryIntegralShape(andOp.Type, out _, out _) =>
                    NormalizeIntegralMask(Mask(andOp.LeftOperand) & Mask(andOp.RightOperand), andOp.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr,
                    OperatorMethod: null, IsChecked: false, IsLifted: false } union
                    when TryIntegralShape(union.Type, out _, out _) =>
                    NormalizeIntegralMask(Mask(union.LeftOperand) | Mask(union.RightOperand), union.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract,
                    OperatorMethod: null, IsChecked: false, IsLifted: false } arithmetic
                    when TryIntegralShape(arithmetic.Type, out int width, out _) &&
                         arithmetic.LeftOperand.Type?.SpecialType == arithmetic.Type.SpecialType &&
                         arithmetic.RightOperand.Type?.SpecialType == arithmetic.Type.SpecialType =>
                    NormalizeIntegralMask(ArithmeticMask(arithmetic.LeftOperand, arithmetic.RightOperand,
                        arithmetic.OperatorKind == BinaryOperatorKind.Subtract, width), arithmetic.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Multiply, OperatorMethod: null,
                    IsChecked: false, IsLifted: false } product
                    when TryIntegralShape(product.Type, out int productWidth, out _) &&
                         SymbolEqualityComparer.Default.Equals(product.Type, product.LeftOperand.Type) &&
                         SymbolEqualityComparer.Default.Equals(product.Type, product.RightOperand.Type) =>
                    NormalizeIntegralMask(ProductMask(product.LeftOperand, product.RightOperand, productWidth),
                        product.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift, OperatorMethod: null, IsLifted: false } shift
                    when TryIntegralShape(shift.Type, out _, out _) &&
                         SymbolEqualityComparer.Default.Equals(shift.Type, shift.LeftOperand.Type) &&
                         TryIntegralShape(shift.RightOperand.Type, out _, out _) =>
                    NormalizeIntegralMask(ShiftMask(shift.LeftOperand, shift.RightOperand, shift.OperatorKind),
                        shift.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } target,
                    Value: { } updateValue } update when PureIndexValue(update.Value) &&
                        TryIntegralShape(target.Type, out int updateWidth, out _) &&
                        SymbolEqualityComparer.Default.Equals(target.Type, update.Type) &&
                        SymbolEqualityComparer.Default.Equals(target.Type, updateValue.Type) =>
                    NormalizeIntegralMask(ArithmeticMask(target, update.Value,
                        update.OperatorKind == BinaryOperatorKind.Subtract, updateWidth), target.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Multiply,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } multiplyTarget,
                    Value: { } multiplyValue } multiply
                    when PureIndexValue(multiply.Value) &&
                         TryIntegralShape(multiplyTarget.Type, out int multiplyWidth, out _) &&
                         SymbolEqualityComparer.Default.Equals(multiplyTarget.Type, multiply.Type) &&
                         SymbolEqualityComparer.Default.Equals(multiplyTarget.Type, multiplyValue.Type) =>
                    NormalizeIntegralMask(ProductMask(multiplyTarget, multiply.Value, multiplyWidth),
                        multiplyTarget.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                    BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                    BinaryOperatorKind.ExclusiveOr,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } narrowTarget } narrow
                    when Behavioral.BehavioralScalarExpressionLowerer.SupportsNarrowCompoundAssignment(narrow) &&
                         PureIndexValue(narrow.Value) =>
                    NormalizeIntegralMask(narrow.OperatorKind switch
                    {
                        BinaryOperatorKind.Add => ArithmeticMask(narrowTarget, narrow.Value, subtract: false),
                        BinaryOperatorKind.Subtract => ArithmeticMask(narrowTarget, narrow.Value, subtract: true),
                        BinaryOperatorKind.Multiply => ProductMask(narrowTarget, narrow.Value),
                        BinaryOperatorKind.And => Mask(narrowTarget) & Mask(narrow.Value),
                        BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr =>
                            Mask(narrowTarget) | Mask(narrow.Value),
                        _ => uint.MaxValue
                    }, narrowTarget.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift, OperatorMethod: null, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } target,
                    Value: { } updateValue } update when PureIndexValue(update.Value) &&
                        TryIntegralShape(target.Type, out _, out _) &&
                        SymbolEqualityComparer.Default.Equals(target.Type, update.Type) &&
                        TryIntegralShape(updateValue.Type, out _, out _) =>
                    NormalizeIntegralMask(ShiftMask(target, update.Value, update.OperatorKind), target.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } narrowTarget } narrowShift
                    when Behavioral.BehavioralScalarExpressionLowerer.SupportsCompoundShift(narrowShift) &&
                         PureIndexValue(narrowShift.Value) =>
                    NormalizeIntegralMask(ShiftMask(narrowTarget, narrowShift.Value, narrowShift.OperatorKind),
                        narrowTarget.Type),
                _ => uint.MaxValue
            };
            int? UpperBound(IOperation? value)
            {
                if (value is null || !PureIndexValue(value)) return null;
                if (value is IOperation constant && TryConstantMask(constant, out _))
                {
                    int? exact = constant.ConstantValue.Value switch
                    {
                        sbyte n when n >= 0 => n,
                        byte n => n,
                        short n when n >= 0 => n,
                        ushort n => n,
                        char n => n,
                        int n when n >= 0 => n,
                        uint n when n <= 16 => (int)n,
                        _ => null
                    };
                    if (exact is { } exactValue && exactValue <= 16) return exactValue;
                    return null;
                }
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local &&
                    numericFacts.TryGetValue(local.Local, out int localUpper))
                    return localUpper;
                if (value is IParenthesizedOperation group) return UpperBound(group.Operand);
                // MayBits is a conservative envelope. A clear sign bit proves every
                // represented signed value nonnegative; the mask itself bounds its maximum.
                uint possible = Mask(value);
                return (possible & 0x80000000u) == 0 && possible <= 16 ? (int)possible : null;
            }
            uint ShiftMask(IOperation left, IOperation right, BinaryOperatorKind kind)
            {
                uint value = Mask(left), count = Mask(right);
                int? exact = TryConstantMask(right, out uint rawCount) ? (int)(rawCount & 31) : null;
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
                        BinaryOperatorKind.RightShift => left.Type?.SpecialType == SpecialType.System_UInt32
                            ? value >> amount : unchecked((uint)(unchecked((int)value) >> amount)),
                        BinaryOperatorKind.UnsignedRightShift => value >> amount,
                        _ => uint.MaxValue
                    };
                }
                return result;
            }
            uint ProductMask(IOperation left, IOperation right, int width = 32)
            {
                uint leftMay = Mask(left), rightMay = Mask(right);
                uint leftMust = TryConstantMask(left, out uint leftConstant) ? leftConstant : 0;
                uint rightMust = TryConstantMask(right, out uint rightConstant) ? rightConstant : 0;
                if (width < 32)
                {
                    uint widthMask = (1u << width) - 1;
                    leftMay &= widthMask;
                    rightMay &= widthMask;
                    leftMust &= widthMask;
                    rightMust &= widthMask;
                }

                uint resultMay = 0, resultMust = 0;
                for (int shift = 0; shift < width; shift++)
                {
                    uint flag = 1u << shift;
                    if ((rightMay & flag) == 0) continue;
                    remaining -= width;
                    if (remaining < 0)
                        throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                    uint rowMay = leftMay << shift;
                    uint rowMust = (rightMust & flag) != 0 ? leftMust << shift : 0;
                    (resultMay, resultMust) = AddAbstractMasks(resultMay, resultMust, rowMay, rowMust, width);
                }
                // When both operands are definitely non-negative, their possible-bit
                // masks provide unsigned upper bounds. Intersect with the dense bit
                // envelope through the product bound when it does not wrap.
                bool leftSigned = TryIntegralShape(left.Type, out _, out bool leftIsSigned) && leftIsSigned;
                bool rightSigned = TryIntegralShape(right.Type, out _, out bool rightIsSigned) && rightIsSigned;
                if ((!leftSigned || (leftMay & 0x80000000u) == 0) &&
                    (!rightSigned || (rightMay & 0x80000000u) == 0))
                {
                    ulong upper = (ulong)leftMay * rightMay;
                    ulong limit = width == 32 ? uint.MaxValue : (1UL << width) - 1;
                    if (upper <= limit)
                    {
                        int highest = -1;
                        for (int bit = 0; bit < 32; bit++)
                            if ((upper & (1UL << bit)) != 0) highest = bit;
                        uint envelope = highest < 0 ? 0u : highest == 31 ? uint.MaxValue :
                            (1u << (highest + 1)) - 1;
                        resultMay &= envelope;
                    }
                }
                return resultMay;
            }
            (uint May, uint Must) AddAbstractMasks(uint leftMay, uint leftMust,
                uint rightMay, uint rightMust, int width)
            {
                int carries = 1;
                uint may = 0, must = 0;
                for (int bit = 0; bit < width; bit++)
                {
                    uint flag = 1u << bit;
                    int nextCarries = 0, sumValues = 0;
                    for (int x = 0; x <= 1; x++)
                    for (int y = 0; y <= 1; y++)
                    for (int carry = 0; carry <= 1; carry++)
                    {
                        if ((carries & (1 << carry)) == 0 ||
                            x == 0 && (leftMust & flag) != 0 || x == 1 && (leftMay & flag) == 0 ||
                            y == 0 && (rightMust & flag) != 0 || y == 1 && (rightMay & flag) == 0)
                            continue;
                        int value = x + y + carry;
                        sumValues |= 1 << (value & 1);
                        nextCarries |= 1 << (value >> 1);
                    }
                    if ((sumValues & 2) != 0) may |= flag;
                    if (sumValues == 2) must |= flag;
                    carries = nextCarries;
                }
                return (may, must);
            }
            uint ArithmeticMask(IOperation left, IOperation right, bool subtract, int width = 32)
            {
                uint leftMay = Mask(left), rightMay = Mask(right);
                uint leftMust = TryConstantMask(left, out uint leftConstant) ? leftConstant : 0;
                uint rightMust = TryConstantMask(right, out uint rightConstant) ? rightConstant : 0;
                // Track both possible carry values. Unknown bits may be zero or one.
                // Discard the final carry, matching unchecked Int32 arithmetic.
                int carries = 1;
                uint result = 0;
                for (int bit = 0; bit < width; bit++)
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
                return NormalizeIntegralMask(result, left.Type);
            }
            remaining -= transfers[block].Count + facts.Count + 1;
            if (remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
            foreach ((ILocalSymbol? local, IOperation? value, bool read) in transfers[block])
            {
                if (read)
                {
                    uses[value!] = Mask(value);
                    if (UpperBound(value) is { } upper) upperBounds[value!] = upper;
                    else upperBounds.Remove(value!);
                }
                else if (local is { RefKind: RefKind.None } && TryIntegralShape(local.Type, out _, out _))
                {
                    uint bits = value is null ? uint.MaxValue : NormalizeIntegralMask(Mask(value), local.Type);
                    if (bits == uint.MaxValue) facts.Remove(local);
                    else facts[local] = bits;
                    int? upper = value is not null && SymbolEqualityComparer.Default.Equals(local.Type, value.Type)
                        ? UpperBound(value) : null;
                    if (upper is { } knownUpper && knownUpper <= 16) numericFacts[local] = knownUpper;
                    else numericFacts.Remove(local);
                }
            }
            foreach (BasicBlock next in successors[block])
            {
                bool changed = false;
                if (!inputs.TryGetValue(next, out Dictionary<ILocalSymbol, uint>? merged))
                {
                    inputs.Add(next, new(facts, SymbolEqualityComparer.Default));
                    upperInputs.Add(next, new(numericFacts, SymbolEqualityComparer.Default));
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
                    Dictionary<ILocalSymbol, int> numericMerged = upperInputs[next];
                    // A numeric upper bound is a must fact: all incoming paths must
                    // carry one. Join surviving bounds with Max, and never resurrect
                    // a key after an unknown predecessor removed it.
                    foreach ((ILocalSymbol? local, int prior) in numericMerged.ToArray())
                    {
                        if (!numericFacts.TryGetValue(local, out int incoming))
                        {
                            numericMerged.Remove(local);
                            changed = true;
                            continue;
                        }
                        int maximum = Math.Max(prior, incoming);
                        if (maximum == prior) continue;
                        numericMerged[local] = maximum;
                        changed = true;
                    }
                }
                if (changed && queued.Add(next)) pending.Enqueue(next);
            }
        }
        return uses;
    }
}
