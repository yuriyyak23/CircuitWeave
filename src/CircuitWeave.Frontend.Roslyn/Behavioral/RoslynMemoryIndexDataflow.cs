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
    private static bool PureIndexValue(IOperation? value, Func<IInvocationOperation, bool>? pureCall = null) => value switch
    {
        { ConstantValue: { HasValue: true, Value: sbyte or byte or short or ushort or char or int or uint } } => true,
        ILiteralOperation => true,
        ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
        IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
        IFieldReferenceOperation { Field.IsConst: true, Instance: null } => true,
        IParenthesizedOperation group => PureIndexValue(group.Operand, pureCall),
        IConversionOperation { OperatorMethod: null } conversion
            when conversion.Conversion.Exists && TryIntegralShape(conversion.Type, out _, out _) &&
                         TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                 (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                 (!conversion.IsChecked || Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                     conversion, out _, out _, out _)) =>
            PureIndexValue(conversion.Operand, pureCall),
        IUnaryOperation { OperatorMethod: null, IsLifted: false,
            OperatorKind: UnaryOperatorKind.Plus or UnaryOperatorKind.BitwiseNegation } unary
            when (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary)) &&
                 TryIntegralShape(unary.Type, out _, out _) &&
                 SymbolEqualityComparer.Default.Equals(unary.Operand.Type, unary.Type) =>
            PureIndexValue(unary.Operand, pureCall),
        IBinaryOperation checkedIdentity
            when RoslynScalarOperationFacts.TryGetSafeCheckedArithmeticIdentity(checkedIdentity, out _) =>
            PureIndexValue(checkedIdentity.LeftOperand, pureCall),
        IBinaryOperation unsignedPowerOfTwoDivision
            when RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(unsignedPowerOfTwoDivision, out _) =>
            PureIndexValue(unsignedPowerOfTwoDivision.LeftOperand, pureCall) &&
            PureIndexValue(unsignedPowerOfTwoDivision.RightOperand, pureCall),
        IBinaryOperation checkedDivision
            when RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(checkedDivision) =>
            PureIndexValue(checkedDivision.LeftOperand, pureCall),
        IBinaryOperation checkedShift
            when Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(checkedShift) =>
            PureIndexValue(checkedShift.LeftOperand, pureCall) && PureIndexValue(checkedShift.RightOperand, pureCall),
        IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false,
            Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32,
            OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
                BinaryOperatorKind.And or
                BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr } binary =>
            PureIndexValue(binary.LeftOperand, pureCall) && PureIndexValue(binary.RightOperand, pureCall),
        IInvocationOperation call when pureCall?.Invoke(call) == true =>
            call.Arguments.All(argument => PureIndexValue(argument.Value, pureCall)),
        IConditionalOperation { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no } choice
            when pureCall is not null &&
                 Behavioral.BehavioralScalarExpressionLowerer.ConditionalArmsMatch(choice) &&
                 Behavioral.OwnedScalarExpressions.Total(choice.Condition) =>
            PureIndexValue(yes, pureCall) && PureIndexValue(no, pureCall),
        _ => false
    };

    // Resolve the value reaching a local index, not the first assignment to its name.
    // Each bit in a fact may be one. OR joins all incoming paths, including the latch.
    private static Dictionary<IOperation, uint> LocalIndexMasks(BasicBlock[] blocks, BasicBlock entry,
        Dictionary<BasicBlock, HashSet<BasicBlock>> successors, CancellationToken token, Compilation compilation,
        IReadOnlyDictionary<IMethodSymbol, IOperation>? helpers,
        out Dictionary<IOperation, int> upperBounds)
    {
        IOperation? HelperBody(IInvocationOperation call) =>
            call.Instance is null && call.TargetMethod is { IsStatic: true, IsGenericMethod: false } method &&
            SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly) &&
            SymbolEqualityComparer.Default.Equals(call.Type, method.ReturnType) &&
            helpers is not null && helpers.TryGetValue(method, out var body) &&
            (body is IBlockOperation || SymbolEqualityComparer.Default.Equals(body.Type, method.ReturnType))
                ? body : null;
        bool IsOwnedHelper(IInvocationOperation call) => HelperBody(call) is not null;

        Dictionary<IOperation, uint> uses = new Dictionary<IOperation, uint>(ReferenceEqualityComparer.Instance);
        upperBounds = new Dictionary<IOperation, int>(ReferenceEqualityComparer.Instance);
        Dictionary<BasicBlock, List<(ILocalSymbol? Local, IOperation? Value, bool Read, bool Update)>> transfers = new();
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
        bool needsNumericCopyBounds = false;
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            List<(ILocalSymbol? Local, IOperation? Value, bool Read, bool Update)> actions = transfers[block] = [];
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
                        actions.Add((target.Local, assignment.Value, false, false));
                        break;
                    case IVariableDeclaratorOperation variable:
                        if (variable.Initializer is { } initializer) Scan(initializer.Value, depth + 1);
                        actions.Add((variable.Symbol, variable.Initializer?.Value, false, false));
                        break;
                    case IIncrementOrDecrementOperation
                    {
                        Parent: IExpressionStatementOperation,
                        Kind: OperationKind.Increment,
                        OperatorMethod: null,
                        IsChecked: false,
                        IsLifted: false,
                        Type.SpecialType: SpecialType.System_Int32,
                        Target: ILocalReferenceOperation
                        {
                            Local: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 } incrementLocal
                        } incrementTarget
                    } increment
                        when SymbolEqualityComparer.Default.Equals(increment.Type, incrementTarget.Type):
                        // Keep the possible-bit fact conservative. The numeric count
                        // transfer separately proves whether the increment stays <= 16.
                        actions.Add((incrementLocal, increment, false, true));
                        break;
                    case IIncrementOrDecrementOperation { Target: ILocalReferenceOperation decrementTarget } decrement
                        when Behavioral.TransactionBoundaryProjector.IsStandaloneInt32Decrement(decrement):
                        actions.Add((decrementTarget.Local, decrement, false, true));
                        break;
                    case IIncrementOrDecrementOperation { Target: ILocalReferenceOperation increment }:
                        actions.Add((increment.Local, null, false, false));
                        break;
                    case ICompoundAssignmentOperation { Target: ILocalReferenceOperation target } compound:
                        Scan(compound.Value, depth + 1);
                        // The old target value is read before the RHS. Only retain a
                        // transfer when the RHS cannot modify it or another local.
                        actions.Add((target.Local, PureIndexValue(compound.Value) ? compound : null, false, true));
                        break;
                    case IArgumentOperation { Parameter.RefKind: not RefKind.None,
                        Value: ILocalReferenceOperation argument }:
                        actions.Add((argument.Local, null, false, false));
                        break;
                    case IInvocationOperation copyCall when Behavioral.TransactionArrayCopy.TryBind(copyCall, compilation, out var copy):
                        needsNumericCopyBounds |= copy.Count < 0;
                        foreach (var (_, index) in copy.ScalarArguments(copyCall))
                        {
                            Scan(index, depth + 1);
                            // Count controls which lanes execute but is not an address.
                            // Snapshot its reaching local mask at this exact argument
                            // position, after earlier actuals and before later actuals.
                            if (PureIndexValue(index, IsOwnedHelper)) actions.Add((null, index, true, false));
                        }
                        break;
                    case IInvocationOperation invocation:
                        foreach (IOperation child in invocation.ChildOperations) Scan(child, depth + 1);
                        // A later argument may assign the local before the call writes through its alias.
                        foreach (var actual in invocation.Arguments)
                            if (actual.Parameter is { RefKind: not RefKind.None } &&
                                actual.Value is ILocalReferenceOperation aliased)
                                actions.Add((aliased.Local, null, false, false));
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
                            actions.Add((null, indexedValue, true, false));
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
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>> lowerInputs = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>>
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
            Dictionary<ILocalSymbol, int> numericMinimums = new Dictionary<ILocalSymbol, int>(lowerInputs[block], SymbolEqualityComparer.Default);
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
            static int? BinaryUpperBound(BinaryOperatorKind kind, int? left, int? right)
            {
                if (kind == BinaryOperatorKind.And && (left.HasValue || right.HasValue))
                    return Math.Min(left ?? int.MaxValue, right ?? int.MaxValue);
                if (kind is BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr &&
                    left is int leftUpper && right is int rightUpper)
                {
                    // A bound is a numeric interval, so include all lower bits.
                    uint envelope = System.Numerics.BitOperations.RoundUpToPowerOf2(
                        (uint)Math.Max(leftUpper, rightUpper) + 1) - 1;
                    return envelope <= 16 ? (int)envelope : null;
                }
                if (kind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Multiply) ||
                    left is not int a || right is not int b) return null;
                // Both operands lie in 0..16, so neither operation can wrap.
                int upper = kind == BinaryOperatorKind.Add ? a + b : a * b;
                return upper <= 16 ? upper : null;
            }

            static int? PowerOfTwoUpperBound(BinaryOperatorKind kind, int shift, int? operand)
            {
                if (kind == BinaryOperatorKind.Divide)
                    return operand is int upper ? upper >> shift : null;
                uint remainder = (1u << shift) - 1;
                uint maximum = operand is int bound ? Math.Min((uint)bound, remainder) : remainder;
                return maximum <= 16 ? (int)maximum : null;
            }

            // Missing means the value may be outside the bounded copy profile.
            HashSet<IMethodSymbol> activeHelpers = new(SymbolEqualityComparer.Default);
            int? HelperBlockUpperBound(IBlockOperation block, IMethodSymbol method, int depth,
                Dictionary<ISymbol, int> frame)
            {
                HashSet<ILocalSymbol> declared = new(SymbolEqualityComparer.Default);
                for (int i = 0; i < block.Operations.Length; i++)
                {
                    IOperation statement = block.Operations[i];
                    if (statement is IReturnOperation { ReturnedValue: { } result })
                        return i == block.Operations.Length - 1 &&
                            SymbolEqualityComparer.Default.Equals(result.Type, method.ReturnType)
                            ? UpperBound(result, depth + 1, frame) : null;

                    int planBudget = Behavioral.OwnedScalarExpressions.MaxLocalSteps;
                    if ((statement is IConditionalOperation guard && Behavioral.OwnedScalarExpressions.IsReturnGuard(guard)) ||
                        (statement is IBlockOperation scope && Behavioral.OwnedScalarExpressions.IsScopedReturnGuard(scope)) ||
                        (statement is ISwitchOperation dispatch && Behavioral.OwnedScalarExpressions.HasSwitchReturn(dispatch)))
                    {
                        var plan = Behavioral.OwnedScalarExpressions.PlanGuardSequence(block, i, method,
                            new(declared, SymbolEqualityComparer.Default), ref planBudget);
                        return plan is null ? null : ReturnUpperBound(plan, frame, declared);
                    }
                    if (statement is IConditionalOperation branch)
                    {
                        if (Behavioral.OwnedScalarExpressions.PlanChoice(branch, method, ref planBudget) is not { } choice ||
                            !ApplyChoice(choice, frame, declared)) return null;
                    }
                    else if (statement is ISwitchOperation selection)
                    {
                        if (Behavioral.OwnedScalarExpressions.PlanSwitch(selection, method, declared, ref planBudget, 1)
                                is not { IsTerminal: false } switchPlan ||
                            !ApplySwitch(switchPlan, frame, declared, out _)) return null;
                    }
                    else if (statement is IBlockOperation lexical)
                    {
                        if (Behavioral.OwnedScalarExpressions.PlanLocalScope(lexical, method, declared, ref planBudget)
                                is not { } steps ||
                            !ApplyLocalScope(steps, frame, declared)) return null;
                    }
                    else if (!ApplyLocal(statement is IExpressionStatementOperation expression ? expression.Operation : statement,
                                 frame, declared)) return null;
                }
                return null;

                int? ReturnUpperBound(Behavioral.OwnedScalarExpressions.ReturnTree node,
                    Dictionary<ISymbol, int> incoming, HashSet<ILocalSymbol> incomingLocals)
                {
                    token.ThrowIfCancellationRequested();
                    if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                    Dictionary<ISymbol, int> values = new(incoming, SymbolEqualityComparer.Default);
                    HashSet<ILocalSymbol> locals = new(incomingLocals, SymbolEqualityComparer.Default);
                    int early = 0;
                    if (node.ContinuingArm is { } continuing && !ApplyScopedArm(continuing, values, locals, out early) ||
                        node.AfterBranch is { } after && !ApplySteps(after, values, locals) ||
                        node.Prefix is { } prefix && !ApplySteps(prefix, values, locals)) return null;

                    int? body;
                    if (node.Switch is { } dispatch)
                    {
                        if (!ApplySwitch(dispatch.Plan, values, locals, out int exit) ||
                            dispatch.Plan.IsTerminal != (dispatch.Suffix is null)) return null;
                        early = Math.Max(early, exit);
                        body = dispatch.Suffix is { } suffix ? ReturnUpperBound(suffix, values, locals) : exit;
                    }
                    else if (node.ScopedContinuation is { } continuation)
                    {
                        if (!ApplyScopedArm(continuation.Body, values, locals, out int exit) ||
                            !ApplySteps(continuation.AfterBlock, values, locals)) return null;
                        early = Math.Max(early, exit);
                        body = ReturnUpperBound(continuation.Suffix, values, locals);
                    }
                    else if (node.ScopedReturn is { } scoped)
                        body = ReturnUpperBound(scoped, values, locals);
                    else if (node.Join is { } join)
                    {
                        if (node.Value is not IConditionalOperation guard ||
                            !Behavioral.OwnedScalarExpressions.Total(guard.Condition) ||
                            !ApplyJoinedArms(join.Left, join.Right, values, locals, out int exit)) return null;
                        early = Math.Max(early, exit);
                        body = ReturnUpperBound(join.Suffix, values, locals);
                    }
                    else if (node.Yes is null && node.No is null)
                        body = UpperBound(node.Value, depth + 1, values);
                    else if (node.Yes is { } yes && node.No is { } no &&
                             node.Value is IConditionalOperation choice &&
                             Behavioral.OwnedScalarExpressions.Total(choice.Condition) &&
                             ReturnUpperBound(yes, values, locals) is int onTrue &&
                             ReturnUpperBound(no, values, locals) is int onFalse)
                        body = Math.Max(onTrue, onFalse);
                    else return null;
                    return body is int bound ? Math.Max(early, bound) : null;
                }

                bool ApplyScopedArm(Behavioral.OwnedScalarExpressions.PartialArm arm,
                    Dictionary<ISymbol, int> values, HashSet<ILocalSymbol> locals, out int early)
                {
                    Dictionary<ISymbol, int> scoped = new(values, SymbolEqualityComparer.Default);
                    if (!ApplyPartialArm(arm, scoped, new(locals, SymbolEqualityComparer.Default), out early))
                        return false;
                    ProjectLocals(scoped, values, locals);
                    return true;
                }

                bool ApplyJoinedArms(Behavioral.OwnedScalarExpressions.PartialArm left,
                    Behavioral.OwnedScalarExpressions.PartialArm right, Dictionary<ISymbol, int> values,
                    HashSet<ILocalSymbol> locals, out int early)
                {
                    early = 0;
                    Dictionary<ISymbol, int> yes = new(values, SymbolEqualityComparer.Default);
                    Dictionary<ISymbol, int> no = new(values, SymbolEqualityComparer.Default);
                    if (!ApplyPartialArm(left, yes, new(locals, SymbolEqualityComparer.Default), out int leftExit) ||
                        !ApplyPartialArm(right, no, new(locals, SymbolEqualityComparer.Default), out int rightExit))
                        return false;
                    early = Math.Max(leftExit, rightExit);
                    MergeLocals(yes, no, values, locals);
                    return true;
                }

                // Keep the continuing frame separate from early return results.
                // All proved results are nonnegative, so zero is the neutral maximum.
                bool ApplyPartialArm(Behavioral.OwnedScalarExpressions.PartialArm arm,
                    Dictionary<ISymbol, int> values, HashSet<ILocalSymbol> locals, out int early)
                {
                    early = 0;
                    foreach (var branch in arm.Exits)
                    {
                        token.ThrowIfCancellationRequested();
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        if (!ApplySteps(branch.Before, values, locals)) return false;
                        int exit;
                        switch (branch)
                        {
                            case Behavioral.OwnedScalarExpressions.PartialScope scope:
                                if (!ApplyScopedArm(scope.Body, values, locals, out exit)) return false;
                                break;
                            case Behavioral.OwnedScalarExpressions.PartialSwitch dispatch:
                                if (dispatch.Plan.IsTerminal || !ApplySwitch(dispatch.Plan, values, locals, out exit))
                                    return false;
                                break;
                            case Behavioral.OwnedScalarExpressions.NestedJoin join:
                                if (!Behavioral.OwnedScalarExpressions.Total(join.Guard.Condition) ||
                                    !ApplyJoinedArms(join.Left, join.Right, values, locals, out exit)) return false;
                                break;
                            case Behavioral.OwnedScalarExpressions.PartialExit returning:
                                if (!Behavioral.OwnedScalarExpressions.Total(returning.Guard.Condition) ||
                                    ReturnUpperBound(returning.Result, values, locals) is not int returned ||
                                    !ApplyScopedArm(returning.Continuing, values, locals, out int nestedExit)) return false;
                                exit = Math.Max(returned, nestedExit);
                                break;
                            default: return false;
                        }
                        early = Math.Max(early, exit);
                    }
                    return ApplySteps(arm.Tail, values, locals);
                }

                static void ProjectLocals(Dictionary<ISymbol, int> source, Dictionary<ISymbol, int> destination,
                    HashSet<ILocalSymbol> locals)
                {
                    foreach (ILocalSymbol local in locals)
                    {
                        if (source.TryGetValue(local, out int bound)) destination[local] = bound;
                        else destination.Remove(local);
                    }
                }

                bool ApplySwitch(Behavioral.OwnedScalarExpressions.LocalSwitch plan,
                    Dictionary<ISymbol, int> values, HashSet<ILocalSymbol> locals, out int early)
                {
                    early = 0;
                    int returned = 0;
                    // A missing default leaves the incoming frame available on no-match.
                    Dictionary<ISymbol, int>? continuation = null;
                    if (!plan.Arms.Any(arm => arm.Section.HasDefault)) RecordBreak(values);
                    foreach (var (section, body) in plan.Arms)
                    {
                        token.ThrowIfCancellationRequested();
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        Dictionary<ISymbol, int> selected = new(values, SymbolEqualityComparer.Default);
                        if (!ApplySection(body, selected, new(locals, SymbolEqualityComparer.Default))) return false;
                        if (!body.CanContinue) continue;
                        if (section.Exit is IBranchOperation { BranchKind: BranchKind.Break })
                            RecordBreak(selected);
                        else if (section.Exit is IReturnOperation { ReturnedValue: { } result })
                        {
                            if (!RecordReturn(result, selected)) return false;
                        }
                        else return false;
                    }
                    if (plan.IsTerminal != (continuation is null)) return false;
                    if (continuation is not null) ProjectLocals(continuation, values, locals);
                    early = returned;
                    return true;

                    void RecordBreak(Dictionary<ISymbol, int> from)
                    {
                        if (continuation is null)
                        {
                            continuation = new(SymbolEqualityComparer.Default);
                            ProjectLocals(from, continuation, locals);
                        }
                        else MergeLocals(continuation, from, continuation, locals);
                    }

                    bool RecordReturn(IOperation value, Dictionary<ISymbol, int> from)
                    {
                        if (UpperBound(value, depth + 1, from) is not int bound) return false;
                        returned = Math.Max(returned, bound);
                        return true;
                    }

                    bool ApplySection(Behavioral.OwnedScalarExpressions.SectionBody body,
                        Dictionary<ISymbol, int> current, HashSet<ILocalSymbol> declaredInSection)
                    {
                        foreach (var point in body.Breaks)
                        {
                            token.ThrowIfCancellationRequested();
                            if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                            if (!ApplySegment(point.Prefix)) return false;
                            switch (point)
                            {
                                case Behavioral.OwnedScalarExpressions.BreakPoint direct:
                                    Dictionary<ISymbol, int> taken = new(current, SymbolEqualityComparer.Default);
                                    Dictionary<ISymbol, int> next = new(current, SymbolEqualityComparer.Default);
                                    if (!ApplySteps(direct.Taken, taken, new(declaredInSection, SymbolEqualityComparer.Default)) ||
                                        !ApplySteps(direct.Continuing, next, new(declaredInSection, SymbolEqualityComparer.Default)))
                                        return false;
                                    RecordBreak(taken);
                                    ProjectLocals(next, current, declaredInSection);
                                    break;
                                case Behavioral.OwnedScalarExpressions.NestedBreakPoint nested:
                                    Dictionary<ISymbol, int> yes = new(current, SymbolEqualityComparer.Default);
                                    Dictionary<ISymbol, int> no = new(current, SymbolEqualityComparer.Default);
                                    if (!ApplySection(nested.Yes, yes, new(declaredInSection, SymbolEqualityComparer.Default)) ||
                                        !ApplySection(nested.No, no, new(declaredInSection, SymbolEqualityComparer.Default)))
                                        return false;
                                    if (!nested.Yes.CanContinue && !nested.No.CanContinue) return true;
                                    if (nested.Yes.CanContinue && nested.No.CanContinue)
                                        MergeLocals(yes, no, current, declaredInSection);
                                    else ProjectLocals(nested.Yes.CanContinue ? yes : no, current, declaredInSection);
                                    break;
                                case Behavioral.OwnedScalarExpressions.ScopedSectionPoint scoped:
                                    Dictionary<ISymbol, int> child = new(current, SymbolEqualityComparer.Default);
                                    if (!ApplySection(scoped.Body, child, new(declaredInSection, SymbolEqualityComparer.Default)))
                                        return false;
                                    if (!scoped.Body.CanContinue) return true;
                                    ProjectLocals(child, current, declaredInSection);
                                    break;
                                case Behavioral.OwnedScalarExpressions.NestedSwitchPoint innerSwitch:
                                    if (!ApplySwitch(innerSwitch.Plan, current, declaredInSection, out int nestedReturn))
                                        return false;
                                    returned = Math.Max(returned, nestedReturn);
                                    if (innerSwitch.Plan.IsTerminal) return true;
                                    break;
                                default: return false;
                            }
                        }
                        if (!ApplySegment(body.Tail)) return false;
                        if (body.EndsInBreak) RecordBreak(current);
                        return body.ReturnedValue is not { } result || RecordReturn(result, current);

                        bool ApplySegment(Behavioral.OwnedScalarExpressions.PartialArm segment)
                        {
                            if (!ApplyPartialArm(segment, current, declaredInSection, out int exit)) return false;
                            returned = Math.Max(returned, exit);
                            return true;
                        }
                    }
                }

                bool ApplyChoice(Behavioral.OwnedScalarExpressions.LocalChoice choice,
                    Dictionary<ISymbol, int> values, HashSet<ILocalSymbol> locals)
                {
                    if (!Behavioral.OwnedScalarExpressions.Total(choice.Branch.Condition) ||
                        choice.Targets.Any(local => !locals.Contains(local))) return false;
                    Dictionary<ISymbol, int> yes = new(values, SymbolEqualityComparer.Default);
                    Dictionary<ISymbol, int> no = new(values, SymbolEqualityComparer.Default);
                    if (!ApplySteps(choice.Yes, yes, new(locals, SymbolEqualityComparer.Default)) ||
                        !ApplySteps(choice.No, no, new(locals, SymbolEqualityComparer.Default))) return false;

                    MergeLocals(yes, no, values, choice.Targets);
                    return true;
                }

                static void MergeLocals(Dictionary<ISymbol, int> yes, Dictionary<ISymbol, int> no,
                    Dictionary<ISymbol, int> values, IEnumerable<ILocalSymbol> locals)
                {
                    foreach (ILocalSymbol local in locals)
                    {
                        if (yes.TryGetValue(local, out int onTrue) && no.TryGetValue(local, out int onFalse))
                            values[local] = Math.Max(onTrue, onFalse);
                        else values.Remove(local);
                    }
                }

                bool ApplySteps(IReadOnlyList<Behavioral.OwnedScalarExpressions.LocalStep> steps,
                    Dictionary<ISymbol, int> values, HashSet<ILocalSymbol> locals)
                {
                    foreach (var step in steps)
                    {
                        token.ThrowIfCancellationRequested();
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        if (step.Switch is { } dispatch)
                        {
                            // LocalStep switches are planned with returns disabled.
                            if (dispatch.IsTerminal || !ApplySwitch(dispatch, values, locals, out _)) return false;
                        }
                        else if (step.Nested is { } nested)
                        {
                            if (!ApplyChoice(nested, values, locals)) return false;
                        }
                        else if (step.Scope is { } scope)
                        {
                            if (!ApplyLocalScope(scope, values, locals)) return false;
                        }
                        else if (!ApplyLocal(step.Operation, values, locals)) return false;
                    }
                    return true;
                }

                bool ApplyLocalScope(IReadOnlyList<Behavioral.OwnedScalarExpressions.LocalStep> steps,
                    Dictionary<ISymbol, int> values, HashSet<ILocalSymbol> locals)
                {
                    Dictionary<ISymbol, int> scoped = new(values, SymbolEqualityComparer.Default);
                    if (!ApplySteps(steps, scoped, new(locals, SymbolEqualityComparer.Default))) return false;
                    ProjectLocals(scoped, values, locals);
                    return true;
                }

                bool ApplyLocal(IOperation statement, Dictionary<ISymbol, int> values, HashSet<ILocalSymbol> locals)
                {
                    if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                    if (statement is IVariableDeclarationGroupOperation
                        { Declarations: [{ Initializer: null, Declarators: var variables }] })
                    {
                        foreach (IVariableDeclaratorOperation variable in variables)
                        {
                            ILocalSymbol local = variable.Symbol;
                            if (local.RefKind != RefKind.None || local.IsConst ||
                                !SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, method) ||
                                !locals.Add(local))
                                return false;
                            if (variable.Initializer?.Value is not { } initializer) continue;
                            if (!SetBound(local, initializer, values)) return false;
                        }
                        return true;
                    }
                    if (Behavioral.OwnedScalarExpressions.UpdateTarget(statement) is not { } target ||
                        target.Local.RefKind != RefKind.None || target.Local.IsConst ||
                        !locals.Contains(target.Local)) return false;
                    if (statement is ISimpleAssignmentOperation { IsRef: false, Value: var rhs })
                        return SetBound(target.Local, rhs, values);
                    if (statement is ICompoundAssignmentOperation compound &&
                        !PureIndexValue(compound.Value, IsOwnedHelper)) return false;
                    if (statement is not (ICompoundAssignmentOperation or IIncrementOrDecrementOperation))
                        return false;

                    // The update reads the old local before evaluating its pure RHS.
                    // Analyze against the old frame before replacing the local fact.
                    int? updated = UpperBound(statement, depth + 1, values, update: true);
                    if (updated is int upper) values[target.Local] = upper;
                    else values.Remove(target.Local);
                    return true;
                }

                bool SetBound(ILocalSymbol local, IOperation rhs, Dictionary<ISymbol, int> values)
                {
                    if (!SymbolEqualityComparer.Default.Equals(rhs.Type, local.Type) ||
                        !PureIndexValue(rhs, IsOwnedHelper)) return false;
                    if (UpperBound(rhs, depth + 1, values) is int bound) values[local] = bound;
                    else values.Remove(local);
                    return true;
                }
            }

            int? UpperBound(IOperation? value, int depth = 0, IReadOnlyDictionary<ISymbol, int>? frame = null,
                bool update = false, IReadOnlyDictionary<ISymbol, int>? frameLower = null)
            {
                if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                if (value is null || depth >= 32) return null;
                int? Bound(IOperation operand) => UpperBound(operand, depth + 1, frame, frameLower: frameLower);
                if (update && value is IIncrementOrDecrementOperation increment &&
                    Behavioral.OwnedScalarExpressions.UpdateTarget(increment) is { } incrementTarget &&
                    incrementTarget.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 &&
                    SymbolEqualityComparer.Default.Equals(increment.Type, incrementTarget.Type))
                {
                    int? prior = Bound(incrementTarget);
                    if (increment.Kind == OperationKind.Increment) return prior is int upper && upper < 16 ? upper + 1 : null;
                    int? minimum = LowerBound(incrementTarget, depth + 1, frame, frameLower);
                    return increment.Kind == OperationKind.Decrement && minimum is int lower && lower >= 1 && prior is int upperBound
                        ? upperBound - 1 : null;
                }
                if (update && value is ICompoundAssignmentOperation divisionUpdate &&
                    divisionUpdate.Type?.SpecialType == SpecialType.System_UInt32 &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(divisionUpdate) &&
                    RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(divisionUpdate, out int updateShift))
                    return PowerOfTwoUpperBound(divisionUpdate.OperatorKind, updateShift,
                        Bound(divisionUpdate.Target));
                if (update && value is ICompoundAssignmentOperation compoundUpdate && PureIndexValue(compoundUpdate.Value, IsOwnedHelper) &&
                    Behavioral.TransactionBoundaryProjector.LocalUpdate(compoundUpdate) is not null &&
                    compoundUpdate.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                        BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                        BinaryOperatorKind.ExclusiveOr)
                {
                    if (compoundUpdate.OperatorKind == BinaryOperatorKind.Subtract)
                        return TryConstantMask(compoundUpdate.Value, out uint subtrahend) && subtrahend == 0
                            ? Bound(compoundUpdate.Target) : null;
                    return BinaryUpperBound(compoundUpdate.OperatorKind, Bound(compoundUpdate.Target), Bound(compoundUpdate.Value));
                }
                if (update && value is ICompoundAssignmentOperation shiftUpdate &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsCompoundShift(shiftUpdate) &&
                    PureIndexValue(shiftUpdate.Value, IsOwnedHelper) &&
                    Bound(shiftUpdate.Target) is int shiftInput)
                {
                    if (TryConstantMask(shiftUpdate.Value, out uint rawCount))
                    {
                        int amount = (int)(rawCount & 31);
                        if (shiftUpdate.OperatorKind != BinaryOperatorKind.LeftShift) return shiftInput >> amount;
                        long maximum = (long)shiftInput << amount;
                        return maximum <= 16 ? (int)maximum : null;
                    }
                    return shiftUpdate.OperatorKind != BinaryOperatorKind.LeftShift ? shiftInput : null;
                }
                if (!PureIndexValue(value, IsOwnedHelper)) return null;
                if (value is IConditionalOperation { WhenTrue: { } yes, WhenFalse: { } no })
                    return Bound(yes) is int onTrue && Bound(no) is int onFalse ? Math.Max(onTrue, onFalse) : null;
                if (value is IParameterReferenceOperation parameter && frame is not null &&
                    frame.TryGetValue(parameter.Parameter, out int parameterUpper))
                    return parameterUpper;
                if (value is IInvocationOperation call && HelperBody(call) is { } expression)
                {
                    IMethodSymbol method = call.TargetMethod;
                    if (call.Arguments.Length != method.Parameters.Length || activeHelpers.Count >= 8) return null;
                    Dictionary<ISymbol, int> arguments = new(SymbolEqualityComparer.Default);
                    Dictionary<ISymbol, int> lowerArguments = new(SymbolEqualityComparer.Default);
                    HashSet<IParameterSymbol> seen = new(SymbolEqualityComparer.Default);
                    foreach (IArgumentOperation actual in Behavioral.TransactionHelperFlow.Actuals(call))
                    {
                        if (actual is not { ArgumentKind: ArgumentKind.Explicit,
                                Parameter: { RefKind: RefKind.None } formal } ||
                            (uint)formal.Ordinal >= (uint)method.Parameters.Length ||
                            !SymbolEqualityComparer.Default.Equals(method.Parameters[formal.Ordinal], formal) ||
                            !SymbolEqualityComparer.Default.Equals(actual.Value.Type, formal.Type) ||
                            !seen.Add(formal)) return null;
                        if (Bound(actual.Value) is int bound) arguments.Add(formal, bound);
                        if (LowerBound(actual.Value, depth + 1, frame, frameLower) is int minimum)
                            lowerArguments.Add(formal, minimum);
                    }
                    // Bound actuals in the caller's frame, then analyze the result
                    // using only the callee's exact formal symbols.
                    if (!activeHelpers.Add(method)) return null;
                    try
                    {
                        if (expression is IBlockOperation block)
                        {
                            int? pairedMaximum = HelperBlockLowerBound(block, method, depth + 1,
                                new(lowerArguments, SymbolEqualityComparer.Default), new(arguments, SymbolEqualityComparer.Default), out int? pairedUpper);
                            return pairedMaximum is not null ? pairedUpper : HelperBlockUpperBound(block, method, depth + 1, arguments);
                        }
                        return UpperBound(expression, depth + 1, arguments, frameLower: lowerArguments);
                    }
                    finally { activeHelpers.Remove(method); }
                }
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local)
                {
                    if (frame is not null)
                        return frame.TryGetValue(local.Local, out int helperUpper) ? helperUpper : null;
                    if (numericFacts.TryGetValue(local.Local, out int localUpper)) return localUpper;
                }
                if (value is IParenthesizedOperation group) return Bound(group.Operand);
                if (value is IConversionOperation { OperatorMethod: null,
                        Conversion: { Exists: true, IsUserDefined: false } } conversion &&
                    (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                    TryIntegralShape(conversion.Type, out _, out _) &&
                    TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                    Bound(conversion.Operand) is int converted)
                    return converted; // Every supported integral destination represents 0..16.

                if (value is IBinaryOperation division && division.Type?.SpecialType == SpecialType.System_UInt32 &&
                    RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(division, out int divisorShift) &&
                    PowerOfTwoUpperBound(division.OperatorKind, divisorShift,
                        Bound(division.LeftOperand)) is int divisionBound)
                    return divisionBound;

                if (value is IBinaryOperation shift &&
                    shift.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(shift) &&
                    Bound(shift.LeftOperand) is int shiftedUpper)
                {
                    if (TryConstantMask(shift.RightOperand, out uint rawCount))
                    {
                        int amount = (int)(rawCount & 31);
                        if (shift.OperatorKind != BinaryOperatorKind.LeftShift) return shiftedUpper >> amount;
                        long maximum = (long)shiftedUpper << amount;
                        if (maximum <= 16) return (int)maximum;
                    }
                    else if (shift.OperatorKind != BinaryOperatorKind.LeftShift)
                        return shiftedUpper; // The effective count may be zero.
                }

                if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false, IsChecked: false,
                        Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32,
                        OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Multiply or BinaryOperatorKind.And } binary &&
                    SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) &&
                    SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type))
                {
                    if (BinaryUpperBound(binary.OperatorKind, Bound(binary.LeftOperand),
                            Bound(binary.RightOperand)) is int upper)
                        return upper;
                }
                // MayBits is a conservative envelope. A clear sign bit proves every
                // represented signed value nonnegative; the mask itself bounds its maximum.
                uint possible = Mask(value);
                return possible <= 16 ? (int)possible : null;
            }

            int? HelperBlockLowerBound(IBlockOperation block, IMethodSymbol method, int depth,
                Dictionary<ISymbol, int> minimums, Dictionary<ISymbol, int> maximums, out int? maximumResult)
            {
                maximumResult = null;
                foreach (IOperation statement in block.Operations)
                {
                    if (statement is IReturnOperation { ReturnedValue: { } result })
                    {
                        if (!SymbolEqualityComparer.Default.Equals(result.Type, method.ReturnType)) return null;
                        maximumResult = UpperBound(result, depth + 1, maximums, frameLower: minimums);
                        return LowerBound(result, depth + 1, maximums, minimums);
                    }
                    IOperation operation = statement is IExpressionStatementOperation expression
                        ? expression.Operation : statement;
                    if (operation is IVariableDeclarationGroupOperation
                        { Declarations: [{ Initializer: not null, Declarators: var variables }] })
                    {
                        foreach (IVariableDeclaratorOperation variable in variables)
                        {
                            if (variable.Initializer?.Value is not { } rhs ||
                                !SymbolEqualityComparer.Default.Equals(rhs.Type, variable.Symbol.Type)) return null;
                            if (UpperBound(rhs, depth + 1, maximums) is int max) maximums[variable.Symbol] = max;
                            else maximums.Remove(variable.Symbol);
                            if (LowerBound(rhs, depth + 1, maximums, minimums) is int min) minimums[variable.Symbol] = min;
                            else minimums.Remove(variable.Symbol);
                        }
                        continue;
                    }
                    if (Behavioral.OwnedScalarExpressions.UpdateTarget(operation) is not { } target ||
                        operation is not IIncrementOrDecrementOperation increment ||
                        !TransactionBoundaryProjector.IsStandaloneInt32Decrement(increment)) return null;
                    int? updatedMax = UpperBound(operation, depth + 1, maximums, update: true, frameLower: minimums);
                    int? updatedMin = LowerBound(operation, depth + 1, maximums, minimums, update: true);
                    if (updatedMax is int upperValue) maximums[target.Local] = upperValue;
                    else maximums.Remove(target.Local);
                    if (updatedMin is int lowerValue) minimums[target.Local] = lowerValue;
                    else minimums.Remove(target.Local);
                }
                return null;
            }
            int? LowerBound(IOperation? value, int depth = 0,
                IReadOnlyDictionary<ISymbol, int>? frame = null,
                IReadOnlyDictionary<ISymbol, int>? frameLower = null, bool update = false)
            {
                if (--remaining < 0) throw new InvalidOperationException("Memory index analysis exceeded the CFG operation budget.");
                if (value is null || depth >= 32) return null;
                if (update && value is IIncrementOrDecrementOperation increment &&
                    Behavioral.OwnedScalarExpressions.UpdateTarget(increment) is { } target &&
                    target.Type?.SpecialType == SpecialType.System_Int32 &&
                    SymbolEqualityComparer.Default.Equals(increment.Type, target.Type))
                {
                    int? priorMinimum = LowerBound(target, depth + 1, frame, frameLower);
                    int? priorMaximum = UpperBound(target, depth + 1, frame, frameLower: frameLower);
                    if (increment.Kind == OperationKind.Increment && priorMinimum is int beforeIncrement &&
                        priorMaximum is int upper && upper < 16) return beforeIncrement + 1;
                    if (increment.Kind == OperationKind.Decrement && priorMinimum is int beforeDecrement &&
                        beforeDecrement >= 1 && priorMaximum is int decrementUpper && decrementUpper <= 16)
                        return beforeDecrement - 1;
                    return null;
                }
                if (!PureIndexValue(value, IsOwnedHelper)) return null;
                int? Minimum(IOperation operand) => LowerBound(operand, depth + 1, frame, frameLower);
                int? Maximum(IOperation operand) => UpperBound(operand, depth + 1, frame, frameLower: frameLower);
                if (value.ConstantValue is { HasValue: true, Value: int constant } && constant >= 0 && constant <= 16)
                    return constant;
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local)
                {
                    if (frameLower is not null)
                        return frameLower.TryGetValue(local.Local, out int helperMinimum) ? helperMinimum : null;
                    return numericMinimums.TryGetValue(local.Local, out int localMinimum) ? localMinimum : null;
                }
                if (value is IParameterReferenceOperation parameter && frameLower is not null &&
                    frameLower.TryGetValue(parameter.Parameter, out int parameterMinimum))
                    return parameterMinimum;
                if (value is IInvocationOperation call && HelperBody(call) is { } expression)
                {
                    IMethodSymbol method = call.TargetMethod;
                    if (call.Arguments.Length != method.Parameters.Length || activeHelpers.Count >= 8) return null;
                    Dictionary<ISymbol, int> minimums = new(SymbolEqualityComparer.Default);
                    Dictionary<ISymbol, int> maximums = new(SymbolEqualityComparer.Default);
                    HashSet<IParameterSymbol> seen = new(SymbolEqualityComparer.Default);
                    foreach (IArgumentOperation actual in Behavioral.TransactionHelperFlow.Actuals(call))
                    {
                        if (actual is not { ArgumentKind: ArgumentKind.Explicit, Parameter: { RefKind: RefKind.None } formal } ||
                            (uint)formal.Ordinal >= (uint)method.Parameters.Length ||
                            !SymbolEqualityComparer.Default.Equals(method.Parameters[formal.Ordinal], formal) ||
                            !SymbolEqualityComparer.Default.Equals(actual.Value.Type, formal.Type) || !seen.Add(formal)) return null;
                        if (UpperBound(actual.Value, depth + 1, frame, frameLower: frameLower) is int max) maximums.Add(formal, max);
                        if (LowerBound(actual.Value, depth + 1, frame, frameLower) is int min) minimums.Add(formal, min);
                    }
                    if (!activeHelpers.Add(method)) return null;
                    try
                    {
                        if (expression is IBlockOperation block)
                        {
                            int? minimum = HelperBlockLowerBound(block, method, depth + 1, minimums, maximums,
                                out int? maximum);
                            return minimum is int lower && maximum is int upper && lower <= upper ? lower : null;
                        }
                        return LowerBound(expression, depth + 1, maximums, minimums);
                    }
                    finally { activeHelpers.Remove(method); }
                }
                if (value is IParenthesizedOperation group) return Minimum(group.Operand);
                if (value is IConditionalOperation { WhenTrue: { } yes, WhenFalse: { } no })
                    return Minimum(yes) is int onTrue && Minimum(no) is int onFalse ? Math.Min(onTrue, onFalse) : null;
                if (value is IConversionOperation { OperatorMethod: null } conversion &&
                    conversion.Conversion.Exists && (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                    SymbolEqualityComparer.Default.Equals(conversion.Type, conversion.Operand.Type))
                    return Minimum(conversion.Operand);
                if (value is IBinaryOperation binary && binary.OperatorMethod is null && !binary.IsLifted &&
                    !binary.IsChecked && binary.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 &&
                    SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) &&
                    SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type))
                {
                    if (binary.OperatorKind == BinaryOperatorKind.And &&
                        (TryConstantMask(binary.LeftOperand, out uint leftMask) && leftMask <= 16 ||
                         TryConstantMask(binary.RightOperand, out uint rightMask) && rightMask <= 16) &&
                        Maximum(binary) is <= 16)
                        return 0;
                    if (binary.OperatorKind is BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
                    {
                        bool constantLeft = TryConstantMask(binary.LeftOperand, out uint leftBits) && leftBits <= 16;
                        bool constantRight = TryConstantMask(binary.RightOperand, out uint rightBits) && rightBits <= 16;
                        int? sourceMinimum = constantLeft ? Minimum(binary.RightOperand) :
                            constantRight ? Minimum(binary.LeftOperand) : null;
                        if (sourceMinimum is int nonnegative && nonnegative >= 0 && Maximum(binary) is <= 16)
                            return binary.OperatorKind == BinaryOperatorKind.Or
                                ? (int)(constantLeft ? leftBits : rightBits) : 0;
                    }
                    int? leftMinimum = Minimum(binary.LeftOperand), rightMinimum = Minimum(binary.RightOperand);
                    if (binary.OperatorKind == BinaryOperatorKind.Add && leftMinimum is int addLeft &&
                        rightMinimum is int addRight && Maximum(binary) is <= 16)
                        return addLeft + addRight;
                    if (binary.OperatorKind == BinaryOperatorKind.Subtract && leftMinimum is int subtractLeft &&
                        Maximum(binary.RightOperand) is int subtractRight && Maximum(binary) is <= 16 &&
                        subtractLeft >= subtractRight)
                        return subtractLeft - subtractRight;
                    if (binary.OperatorKind == BinaryOperatorKind.Multiply && leftMinimum is int multiplyLeft &&
                        rightMinimum is int multiplyRight && Maximum(binary) is <= 16)
                        return multiplyLeft * multiplyRight;
                }
                if (value is IBinaryOperation shift &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(shift) &&
                    Minimum(shift.LeftOperand) is int shiftMinimum &&
                    TryConstantMask(shift.RightOperand, out uint rawCount))
                {
                    int amount = (int)(rawCount & 31);
                    if (shift.OperatorKind is BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift)
                        return shiftMinimum >> amount;
                    if (shift.OperatorKind == BinaryOperatorKind.LeftShift && Maximum(shift) is <= 16)
                        return shiftMinimum << amount;
                }
                return null;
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
            remaining -= transfers[block].Count + facts.Count + numericFacts.Count + 1;
            if (remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
            foreach ((ILocalSymbol? local, IOperation? value, bool read, bool update) in transfers[block])
            {
                if (read)
                {
                    uses[value!] = Mask(value);
                    if (needsNumericCopyBounds)
                    {
                        if (UpperBound(value) is { } upper) upperBounds[value!] = upper;
                        else upperBounds.Remove(value!);
                    }
                }
                else if (local is { RefKind: RefKind.None } && TryIntegralShape(local.Type, out _, out _))
                {
                    // A nested mutation already had its own transfer. Do not
                    // evaluate its expression again against post-update facts.
                    bool available = value is not null && (update || PureIndexValue(value, IsOwnedHelper));
                    uint bits = !available ? uint.MaxValue : NormalizeIntegralMask(Mask(value), local.Type);
                    int? upper = needsNumericCopyBounds && available && value is not null &&
                        SymbolEqualityComparer.Default.Equals(local.Type, value.Type)
                        ? UpperBound(value, update: update) : null;
                    int? lower = needsNumericCopyBounds && available && value is not null &&
                        SymbolEqualityComparer.Default.Equals(local.Type, value.Type)
                        ? LowerBound(value, update: update) : null;
                    if (bits == uint.MaxValue) facts.Remove(local);
                    else facts[local] = bits;
                    if (upper is { } knownUpper) numericFacts[local] = knownUpper;
                    else numericFacts.Remove(local);
                    if (lower is { } knownLower) numericMinimums[local] = knownLower;
                    else numericMinimums.Remove(local);
                }
            }
            foreach (BasicBlock next in successors[block])
            {
                bool changed = false;
                if (!inputs.TryGetValue(next, out Dictionary<ILocalSymbol, uint>? merged))
                {
                    inputs.Add(next, new(facts, SymbolEqualityComparer.Default));
                    upperInputs.Add(next, new(numericFacts, SymbolEqualityComparer.Default));
                    lowerInputs.Add(next, new(numericMinimums, SymbolEqualityComparer.Default));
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
                    Dictionary<ILocalSymbol, int> lowerMerged = lowerInputs[next];
                    // A lower bound is also a must fact. Join with Min across all
                    // predecessors and drop it as soon as one path is unknown.
                    foreach ((ILocalSymbol? local, int prior) in lowerMerged.ToArray())
                    {
                        if (!numericMinimums.TryGetValue(local, out int incoming))
                        {
                            lowerMerged.Remove(local);
                            changed = true;
                            continue;
                        }
                        int minimum = Math.Min(prior, incoming);
                        if (minimum == prior) continue;
                        lowerMerged[local] = minimum;
                        changed = true;
                    }
                }
                if (changed && queued.Add(next)) pending.Enqueue(next);
            }
        }
        return uses;
    }
}
