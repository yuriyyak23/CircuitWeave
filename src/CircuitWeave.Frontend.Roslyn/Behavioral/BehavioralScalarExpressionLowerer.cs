using System.Collections.Immutable;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Shared typed lowering of built-in scalar operations and owned pure helpers.</summary>
internal sealed class BehavioralScalarExpressionLowerer(
    Func<BehavioralOpcode, IReadOnlyList<string>, BehavioralScalarType, IOperation,
        BigInteger?, int?, BehavioralConversionKind?, string> emit,
    Dictionary<ILocalSymbol, string> locals,
    Dictionary<IParameterSymbol, string> arguments,
    CancellationToken cancellationToken,
    Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>? captures = null,
    IReadOnlyDictionary<IMethodSymbol, IOperation>? ownedExpressions = null,
    int expansionDepth = 0,
    HashSet<IMethodSymbol>? activeMethods = null,
    Action? chargeExpansion = null,
    Func<IOperation, string?>? stateValues = null,
    IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? constantTables = null,
    Func<string, BehavioralScalarType, IOperation, ImmutableArray<BigInteger>, string>? emitRom = null,
    Func<IArrayElementReferenceOperation, string>? loadMemory = null,
    Func<IOperation, string?>? effectExpression = null,
    bool sourceScalarBody = false,
    IReadOnlyDictionary<ILocalSymbol, (string Extent, int MinimumLength)>? boundedZeroArrays = null,
    SemanticModel? sourceModel = null,
    IReadOnlyDictionary<ILocalSymbol, ImmutableArray<string>>? boundedRectangularArrays = null,
    IReadOnlyDictionary<CaptureId, ImmediateStaticDelegate.CapturedReceiver>? delegateReceivers = null)
{
    private const int MaxOwnedHelperDepth = 8;
    // Linear bodies alone track declarations. CFG callers supply their own incoming SSA map.
    private HashSet<ILocalSymbol>? declaredLocals;
    private Dictionary<ILocalSymbol, IArrayCreationOperation>? localTables;
    private IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? Tables => localTables ?? constantTables;
    private Dictionary<ILocalSymbol, (string Extent, int MinimumLength)>? localBoundedZeroArrays;
    private IReadOnlyDictionary<ILocalSymbol, (string Extent, int MinimumLength)>? BoundedZeroArrays =>
        localBoundedZeroArrays ?? boundedZeroArrays;
    private Dictionary<ILocalSymbol, ImmutableArray<string>>? localBoundedRectangularArrays;
    private IReadOnlyDictionary<ILocalSymbol, ImmutableArray<string>>? BoundedRectangularArrays =>
        localBoundedRectangularArrays ?? boundedRectangularArrays;

    private static readonly BehavioralScalarType BooleanType = new("bool", 1, false, true);

    private string BooleanConstant(bool value, IOperation source) =>
        emit(BehavioralOpcode.Constant, [], BooleanType, source, value ? BigInteger.One : BigInteger.Zero,
            null, null);

    private string BooleanNot(string value, IOperation source) =>
        emit(BehavioralOpcode.LogicalNot, [value], BooleanType, source, null, null, null);

    private string? BooleanAnd(string? left, string? right, IOperation source) => left is null ? right : right is null ? left :
        left == right ? left : emit(BehavioralOpcode.BitwiseAnd, [left, right], BooleanType, source, null, null, null);

    private string? BooleanOr(string? left, string? right, IOperation source) => left is null || right is null ? null :
        left == right ? left : emit(BehavioralOpcode.BitwiseOr, [left, right], BooleanType, source, null, null, null);

    private string BooleanValue(string? value, IOperation source) => value ?? BooleanConstant(true, source);

    private string? SelectCondition(string condition, string? whenTrue, string? whenFalse, IOperation source)
    {
        if (whenTrue is null && whenFalse is null) return null;
        return Select(condition, BooleanValue(whenTrue, source), BooleanValue(whenFalse, source), BooleanType, source);
    }

    private string Select(string condition, string whenTrue, string whenFalse,
        BehavioralScalarType type, IOperation source) => whenTrue == whenFalse ? whenTrue :
        emit(BehavioralOpcode.Select, [condition, whenTrue, whenFalse], type, source, null, null, null);

    public string Lower(IOperation operation)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (operation.Type is null || RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { } type)
            throw new BehavioralExpressionRefusalException("Only built-in scalar typed expressions are supported.");
        if (effectExpression?.Invoke(operation) is { } composed) return composed;
        switch (operation)
        {
            case IPropertyReferenceOperation or IInvocationOperation when loadMemory is null &&
                OwnedConstantLookup.TryEmptyArrayQuery(operation, out int emptyValue):
                return emit(BehavioralOpcode.Constant, [], type, operation, emptyValue, null, null);
            case IPropertyReferenceOperation or IInvocationOperation
                when loadMemory is null &&
                    OwnedConstantLookup.TryBoundedArrayQuery(operation, out var localZeroShapeReceiver,
                        out var localZeroShapeQuery) &&
                    localZeroShapeReceiver is ILocalReferenceOperation localZeroShapeArray &&
                    BoundedZeroArrays is { } localZeroShapeArrays &&
                    localZeroShapeArrays.TryGetValue(localZeroShapeArray.Local, out var localZeroShapeBinding):
                return LowerBoundedArrayQuery(localZeroShapeQuery, localZeroShapeBinding.Extent, operation, type);
            case IPropertyReferenceOperation or IInvocationOperation when loadMemory is null &&
                OwnedConstantLookup.TryBoundedArrayQuery(operation, out var rectangularReceiver, out var localRectangularQuery) &&
                rectangularReceiver is ILocalReferenceOperation rectangularLocal &&
                BoundedRectangularArrays is { } rectangularArrays &&
                rectangularArrays.TryGetValue(rectangularLocal.Local, out var rectangularValues):
                return LowerRectangularQuery(rectangularValues, localRectangularQuery,
                    OwnedConstantLookup.BoundedArrayAxis(operation), operation, type);
            case IPropertyReferenceOperation or IInvocationOperation
                when loadMemory is null &&
                    OwnedConstantLookup.TryFreshBoundedQuery(operation, cancellationToken,
                        out IOperation freshZeroShapeExtent, out var freshZeroShapeQuery, sourceModel):
                string freshZeroShapeValue = Lower(freshZeroShapeExtent);
                return LowerBoundedArrayQuery(freshZeroShapeQuery, freshZeroShapeValue, operation, type);
            case IPropertyReferenceOperation or IInvocationOperation
                when loadMemory is null &&
                    OwnedConstantLookup.TryFreshBoundedRectangularQuery(operation, cancellationToken,
                        out var rectangularExtents, out var rectangularQuery, out int rectangularAxis, sourceModel):
                return LowerRectangularQuery(LowerRectangularExtents(rectangularExtents), rectangularQuery,
                    rectangularAxis, operation, type);
            case IArrayElementReferenceOperation localZeroRead when loadMemory is null &&
                OwnedConstantLookup.Unwrap(localZeroRead.ArrayReference) is ILocalReferenceOperation localZeroReadArray &&
                BoundedZeroArrays is { } zeroReadArrays && zeroReadArrays.TryGetValue(localZeroReadArray.Local, out var zeroReadBinding) &&
                OwnedConstantLookup.TryBoundedZeroIndex(localZeroRead, zeroReadBinding.MinimumLength, cancellationToken, sourceModel):
                _ = Lower(localZeroRead.Indices[0]);
                return emit(BehavioralOpcode.Constant, [], type, localZeroRead, BigInteger.Zero, null, null);
            case IArrayElementReferenceOperation localRectangularRead when loadMemory is null &&
                OwnedConstantLookup.Unwrap(localRectangularRead.ArrayReference) is ILocalReferenceOperation rectangularReadLocal &&
                BoundedRectangularArrays is { } rectangularReadArrays &&
                rectangularReadArrays.TryGetValue(rectangularReadLocal.Local, out var rectangularReadShape) &&
                rectangularReadShape.Length == localRectangularRead.Indices.Length:
                // Declaration admission proves every read on this exact local.
                foreach (IOperation index in localRectangularRead.Indices) _ = Lower(index);
                return emit(BehavioralOpcode.Constant, [], type, localRectangularRead, BigInteger.Zero, null, null);
            case IArrayElementReferenceOperation freshRead when loadMemory is null &&
                OwnedConstantLookup.TryFreshBoundedRead(freshRead, cancellationToken, out IOperation freshExtent, sourceModel):
                _ = Lower(freshExtent);
                _ = Lower(freshRead.Indices[0]);
                return emit(BehavioralOpcode.Constant, [], type, freshRead, BigInteger.Zero, null, null);
            case IArrayElementReferenceOperation rectangularRead when loadMemory is null &&
                OwnedConstantLookup.TryFreshBoundedRectangularRead(rectangularRead, cancellationToken,
                    out var readExtents, sourceModel):
                foreach (IOperation extent in readExtents) _ = Lower(extent);
                foreach (IOperation index in rectangularRead.Indices) _ = Lower(index);
                return emit(BehavioralOpcode.Constant, [], type, rectangularRead, BigInteger.Zero, null, null);
            case IPropertyReferenceOperation length when OwnedConstantLookup.TryBindLength(length, Tables, out int size):
                return emit(BehavioralOpcode.Constant, [], type, length, size, null, null);
            case IPropertyReferenceOperation or IInvocationOperation when loadMemory is null &&
                OwnedConstantLookup.TryRowQuery(operation, Tables, cancellationToken, out var selectedRows, sourceModel):
                return LowerRowProperty(operation, selectedRows, type);
            case IInvocationOperation dimension when OwnedConstantLookup.TryBindDimension(dimension, Tables, out int extent):
                return emit(BehavioralOpcode.Constant, [], type, dimension, extent, null, null);
            case IArrayElementReferenceOperation element when loadMemory is not null:
                return loadMemory(element);
            case IParenthesizedOperation parenthesized:
                return Lower(parenthesized.Operand);
            case IParameterReferenceOperation parameter:
                if (!arguments.TryGetValue(parameter.Parameter, out string? argument))
                {
                    if (expansionDepth != 0)
                        throw new BehavioralExpressionRefusalException("Unbound parameter in an owned helper.");
                    argument = emit(BehavioralOpcode.Argument, [], type, parameter, null,
                        parameter.Parameter.Ordinal, null);
                    arguments.Add(parameter.Parameter, argument);
                }
                return argument;
            case IFieldReferenceOperation { Field.IsConst: false } field when stateValues is not null &&
                stateValues(field) is { } stateValue:
                if (field.Type is null ||
                    RoslynBehavioralScalarBuilder.ScalarType(field.Type) is not { } fieldType ||
                    fieldType != type)
                    throw new BehavioralExpressionRefusalException("Packed state field type changed during lowering.");
                return stateValue;
            case IPropertyReferenceOperation property when stateValues is not null &&
                property.Property.GetMethod is { } accessor && ownedExpressions?.ContainsKey(accessor) != true &&
                stateValues(property) is { } backingValue:
                return backingValue;
            case IPropertyReferenceOperation property when stateValues is not null &&
                property.Property.GetMethod is { } getter && ownedExpressions?.ContainsKey(getter) == true:
                return LowerOwnedCall(getter, [], property.Type, true, property);
            case ILocalReferenceOperation local when locals.TryGetValue(local.Local, out string? current):
                return current;
            case ILocalReferenceOperation missing when declaredLocals is not null:
                throw new BehavioralExpressionRefusalException(declaredLocals.Contains(missing.Local)
                    ? "Local read before its first assignment." : "Local is outside this linear body.");
            case IFlowCaptureReferenceOperation captureReference:
                if (captures is null)
                    throw new BehavioralExpressionRefusalException(
                        $"Unsupported operation kind {operation.Kind}.");
                if (captureReference.IsInitialization)
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture initialization through an out argument is unsupported.");
                if (!captures.TryGetValue(captureReference.Id, out (string Value, BehavioralScalarType Type) captured))
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture reference is unavailable in the current CFG block state.");
                if (RoslynBehavioralScalarBuilder.ScalarType(captureReference.Type) != captured.Type)
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture reference type does not match its exact capture definition.");
                return captured.Value;
            case ILiteralOperation literal when literal.ConstantValue.HasValue:
                return emit(BehavioralOpcode.Constant, [], type, literal, ConstantBits(literal.ConstantValue.Value!, type), null, null);
            case IDefaultValueOperation defaultValue:
                return emit(BehavioralOpcode.Constant, [], type, defaultValue, BigInteger.Zero, null, null);
            case IConversionOperation defaultConversion when
                defaultConversion.Operand is IDefaultValueOperation &&
                !defaultConversion.IsChecked &&
                defaultConversion.OperatorMethod is null && defaultConversion.Conversion.Exists &&
                !defaultConversion.Conversion.IsUserDefined &&
                (defaultConversion.Operand.Type is null ||
                 RoslynBehavioralScalarBuilder.ScalarType(defaultConversion.Operand.Type) is not null):
                return emit(BehavioralOpcode.Constant, [], type, defaultConversion, BigInteger.Zero, null, null);
            case IConversionOperation conversion when
                RoslynScalarOperationFacts.IsScalarIdentityConversion(conversion):
                return emit(BehavioralOpcode.Copy, [Lower(conversion.Operand)], type, conversion, null, null, null);
            case IConversionOperation literalConversion when
                BehavioralScalarOperationRules.IsImplicitIntegerLiteral(literalConversion):
                return emit(BehavioralOpcode.Constant, [], type, literalConversion,
                    ConstantBits(literalConversion.ConstantValue.Value!, type), null, null);
            case IConversionOperation conversion when BehavioralScalarOperationRules.TryGetBuiltInConversion(
                conversion, out _, out _, out BehavioralConversionKind kind, ownedExpressions):
            {
                return emit(BehavioralOpcode.Convert, [Lower(conversion.Operand)], type, conversion, null, null, kind);
            }
            case ISwitchExpressionOperation selection:
                return LowerSwitch(selection, type);
            case IIsPatternOperation match when SupportsScalarPattern(match):
                // Evaluate the selector once, even when several leaves compare it.
                return LowerPattern(match.Pattern, Lower(match.Value),
                    RoslynBehavioralScalarBuilder.ScalarType(match.Value.Type)!, type);
            case IConditionalOperation conditional when conditional.IsRef is false && ConditionalArmsMatch(conditional):
            {
                BehavioralScalarType? conditionType = RoslynBehavioralScalarBuilder.ScalarType(conditional.Condition.Type);
                BehavioralScalarType? trueType = RoslynBehavioralScalarBuilder.ScalarType(conditional.WhenTrue!.Type);
                BehavioralScalarType? falseType = RoslynBehavioralScalarBuilder.ScalarType(conditional.WhenFalse!.Type);
                if (conditionType is null || trueType is null || falseType is null ||
                    !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select,
                        [conditionType, trueType, falseType], type))
                    throw new BehavioralExpressionRefusalException("Conditional selection has no defined signature in the scalar semantic catalog.");
                return emit(BehavioralOpcode.Select,
                    [Lower(conditional.Condition), Lower(conditional.WhenTrue!), Lower(conditional.WhenFalse!)],
                    type, conditional, null, null, null);
            }
            case IArrayElementReferenceOperation lookup:
                return LowerConstantLookup(lookup, type);
            case IFieldReferenceOperation { Field.IsConst: true, ConstantValue.HasValue: true } constant:
                return emit(BehavioralOpcode.Constant, [], type, constant,
                    ConstantBits(constant.ConstantValue.Value!, type), null, null);
            case IInvocationOperation invocation:
                return LowerOwnedPureHelper(invocation);
            case IBinaryOperation predicate when
                predicate.OperatorKind is (BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr) &&
                !predicate.IsLifted && RoslynScalarOperationFacts.IsPureShortCircuitBoolean(predicate, behavioral: true):
            {
                // The operation-facts gate proves both operands are pure scalar values.
                // Select may therefore materialize the short-circuit result without
                // introducing an effectful control-flow edge.
                if (!type.IsBoolean ||
                    RoslynBehavioralScalarBuilder.ScalarType(predicate.LeftOperand.Type) != type ||
                    RoslynBehavioralScalarBuilder.ScalarType(predicate.RightOperand.Type) != type ||
                    !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select, [type, type, type], type))
                    throw new BehavioralExpressionRefusalException("Expected a pure Boolean scalar predicate.");
                string condition = Lower(predicate.LeftOperand);
                string other = Lower(predicate.RightOperand);
                bool conjunction = predicate.OperatorKind == BinaryOperatorKind.ConditionalAnd;
                string skipped = emit(BehavioralOpcode.Constant, [], type, predicate,
                    conjunction ? BigInteger.Zero : BigInteger.One, null, null);
                return emit(BehavioralOpcode.Select, [condition, conjunction ? other : skipped,
                    conjunction ? skipped : other], type, predicate, null, null, null);
            }
            case IBinaryOperation division when
                RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(division, out int exponent):
                return EmitUnsignedPowerOfTwo(division.OperatorKind, exponent, type,
                    Lower(division.LeftOperand), division.RightOperand, division);
            case IBinaryOperation division when
                RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(division, out int signedExponent):
                return EmitSignedPowerOfTwo(division.OperatorKind, signedExponent, type,
                    Lower(division.LeftOperand), division.RightOperand, division);
            case IBinaryOperation constantDivision when
                RoslynScalarOperationFacts.IsSafeConstantDivisionOrRemainder(constantDivision):
                if (constantDivision.OperatorKind == BinaryOperatorKind.Divide)
                    return Lower(constantDivision.LeftOperand);
                string constantDividend = Lower(constantDivision.LeftOperand);
                string constantZero = emit(BehavioralOpcode.Constant, [], type, constantDivision,
                    BigInteger.Zero, null, null);
                return emit(BehavioralOpcode.BitwiseAnd, [constantDividend, constantZero], type,
                    constantDivision, null, null, null);
            case IBinaryOperation checkedDivision when
                RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(checkedDivision):
                if (checkedDivision.OperatorKind == BinaryOperatorKind.Divide)
                    return Lower(checkedDivision.LeftOperand);
                string checkedDividend = Lower(checkedDivision.LeftOperand);
                string checkedZero = emit(BehavioralOpcode.Constant, [], type, checkedDivision,
                    BigInteger.Zero, null, null);
                return emit(BehavioralOpcode.BitwiseAnd, [checkedDividend, checkedZero], type,
                    checkedDivision, null, null, null);
            case IBinaryOperation checkedIdentity when
                RoslynScalarOperationFacts.TryGetSafeCheckedArithmeticIdentity(checkedIdentity, out bool resultIsZero):
                if (!resultIsZero)
                    return Lower(checkedIdentity.LeftOperand);
                return emit(BehavioralOpcode.Constant, [], type, checkedIdentity,
                    BigInteger.Zero, null, null);
            case IBinaryOperation checkedBooleanBitwise when
                RoslynScalarOperationFacts.IsSafeCheckedBooleanBitwise(checkedBooleanBitwise):
            {
                if (!BehavioralScalarOperationRules.TryGetBinaryOpcode(checkedBooleanBitwise.OperatorKind,
                        out BehavioralOpcode opcode) || !type.IsBoolean ||
                    !BehavioralScalarOperationRules.HasValidSignature(opcode, [type, type], type))
                    throw new BehavioralExpressionRefusalException("Checked Boolean bitwise operation has no defined signature.");
                return emit(opcode, [Lower(checkedBooleanBitwise.LeftOperand),
                    Lower(checkedBooleanBitwise.RightOperand)], type, checkedBooleanBitwise, null, null, null);
            }
            case IBinaryOperation checkedComparison when
                RoslynScalarOperationFacts.IsSafeCheckedComparison(checkedComparison):
            {
                if (!BehavioralScalarOperationRules.TryGetBinaryOpcode(checkedComparison.OperatorKind,
                        out BehavioralOpcode opcode) || !type.IsBoolean ||
                    RoslynBehavioralScalarBuilder.ScalarType(checkedComparison.LeftOperand.Type) is not { } leftType ||
                    RoslynBehavioralScalarBuilder.ScalarType(checkedComparison.RightOperand.Type) is not { } rightType ||
                    !BehavioralScalarOperationRules.HasValidSignature(opcode, [leftType, rightType], type))
                    throw new BehavioralExpressionRefusalException("Checked comparison has no defined signature.");
                return emit(opcode, [Lower(checkedComparison.LeftOperand),
                    Lower(checkedComparison.RightOperand)], type, checkedComparison, null, null, null);
            }
            case IUnaryOperation checkedBooleanNot when
                RoslynScalarOperationFacts.IsSafeCheckedBooleanNot(checkedBooleanNot):
            {
                if (!type.IsBoolean || !BehavioralScalarOperationRules.HasValidSignature(
                        BehavioralOpcode.LogicalNot, [type], type))
                    throw new BehavioralExpressionRefusalException("Checked Boolean logical-not has no defined signature.");
                return emit(BehavioralOpcode.LogicalNot, [Lower(checkedBooleanNot.Operand)],
                    type, checkedBooleanNot, null, null, null);
            }
            case IBinaryOperation shift when SupportsShiftExpression(shift):
                return LowerShiftExpression(shift, type);
            case IBinaryOperation binary when binary.OperatorMethod is null && !binary.IsLifted &&
                (!binary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedIntegralBitwise(binary) ||
                    RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary)):
            {
                if (!BehavioralScalarOperationRules.TryGetBinaryOpcode(binary.OperatorKind, out BehavioralOpcode opcode) ||
                    binary.LeftOperand.Type is null || binary.RightOperand.Type is null)
                    throw new BehavioralExpressionRefusalException("Unsupported binary operation, overload, or mixed-width operands.");
                BehavioralScalarType? left = RoslynBehavioralScalarBuilder.ScalarType(binary.LeftOperand.Type);
                BehavioralScalarType? right = RoslynBehavioralScalarBuilder.ScalarType(binary.RightOperand.Type);
                if (left is null || right is null ||
                    !BehavioralScalarOperationRules.HasValidSignature(opcode, [left, right], type))
                    throw new BehavioralExpressionRefusalException("Binary operation has no defined signature in the scalar semantic catalog.");
                // Keep literal alignment masks (~7, -8) as signed constants
                // for the ordered loop-bound and memory-address proofs.
                string LowerOperand(IOperation operand)
                {
                    if (opcode is (BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor) &&
                        binary.Type?.SpecialType == SpecialType.System_Int32 &&
                        operand is IUnaryOperation
                        {
                            OperatorKind: UnaryOperatorKind.BitwiseNegation or UnaryOperatorKind.Minus,
                            OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32,
                            Operand: ILiteralOperation { Type.SpecialType: SpecialType.System_Int32 },
                            ConstantValue: { HasValue: true, Value: int mask }
                        })
                        return emit(BehavioralOpcode.Constant, [], type, operand, ConstantBits(mask, type), null, null);
                    return Lower(operand);
                }
                return emit(opcode, [LowerOperand(binary.LeftOperand), LowerOperand(binary.RightOperand)],
                    type, binary, null, null, null);
            }
            case IUnaryOperation unary when unary.OperatorMethod is null && !unary.IsLifted &&
                (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedNegation(unary)):
            {
                if (!BehavioralScalarOperationRules.TryGetUnaryOpcode(unary.OperatorKind, out BehavioralOpcode opcode) ||
                    unary.Operand.Type is null || RoslynBehavioralScalarBuilder.ScalarType(unary.Operand.Type) is not { } operandType ||
                    !BehavioralScalarOperationRules.HasValidSignature(opcode, [operandType], type))
                    throw new BehavioralExpressionRefusalException("Unsupported unary operation or overload.");
                return emit(opcode, [Lower(unary.Operand)], type, unary, null, null, null);
            }
            case IUnaryOperation checkedUnary when RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(checkedUnary):
            {
                if (checkedUnary.OperatorKind == UnaryOperatorKind.Plus)
                    return Lower(checkedUnary.Operand);
                return emit(BehavioralOpcode.OnesComplement, [Lower(checkedUnary.Operand)],
                    type, checkedUnary, null, null, null);
            }
            default:
                throw new BehavioralExpressionRefusalException($"Unsupported operation kind {operation.Kind}.");
        }
    }

    private string LowerBoundedArrayQuery(OwnedConstantLookup.BoundedArrayQuery query, string extent,
        IOperation source, BehavioralScalarType type) => query switch
    {
        OwnedConstantLookup.BoundedArrayQuery.Length => extent,
        OwnedConstantLookup.BoundedArrayQuery.LongLength => emit(BehavioralOpcode.Convert,
            [extent], type, source, null, null, BehavioralConversionKind.SignExtend),
        OwnedConstantLookup.BoundedArrayQuery.Rank => emit(BehavioralOpcode.Constant, [], type, source,
            BigInteger.One, null, null),
        OwnedConstantLookup.BoundedArrayQuery.LowerBound => emit(BehavioralOpcode.Constant, [], type, source,
            BigInteger.Zero, null, null),
        OwnedConstantLookup.BoundedArrayQuery.UpperBound => emit(BehavioralOpcode.Subtract,
            [extent, emit(BehavioralOpcode.Constant, [], type, source, BigInteger.One, null, null)],
            type, source, null, null, null),
        _ => throw new BehavioralExpressionRefusalException("Unsupported bounded array shape query.")
    };

    internal ImmutableArray<string> LowerRectangularExtents(ImmutableArray<IOperation> extents)
    {
        var values = ImmutableArray.CreateBuilder<string>(extents.Length);
        foreach (var extent in extents)
            values.Add(Lower(extent));
        return values.MoveToImmutable();
    }

    private string LowerRectangularQuery(ImmutableArray<string> values, OwnedConstantLookup.BoundedArrayQuery query,
        int axis, IOperation source, BehavioralScalarType type)
    {
        if (query == OwnedConstantLookup.BoundedArrayQuery.Rank)
            return emit(BehavioralOpcode.Constant, [], type, source, values.Length, null, null);
        if (axis >= 0)
            return LowerBoundedArrayQuery(query, values[axis], source, type);

        // All extents are signed Int32. With at most four extents bounded by
        // 256 and a final product bounded by 256, every prefix product fits Int32.
        BehavioralScalarType extentType = new("int", 32, true, false);
        string length = values[0];
        for (int i = 1; i < values.Length; i++)
            length = emit(BehavioralOpcode.Multiply, [length, values[i]], extentType, source, null, null, null);
        return LowerBoundedArrayQuery(query, length, source, type);
    }

    internal static bool SupportsScalarSwitch(ISwitchExpressionOperation selection)
    {
        if (selection.Arms.Length is < 2 or > 5 ||
            RoslynBehavioralScalarBuilder.ScalarType(selection.Value.Type) is null ||
            RoslynBehavioralScalarBuilder.ScalarType(selection.Type) is null ||
            !OwnedScalarExpressions.Total(selection.Value))
            return false;
        for (int i = 0; i < selection.Arms.Length; i++)
        {
            var arm = selection.Arms[i];
            if (arm.Locals.Length != 0 || !SymbolEqualityComparer.Default.Equals(arm.Value.Type, selection.Type) ||
                !OwnedScalarExpressions.Total(arm.Value)) return false;
            if (i == selection.Arms.Length - 1)
                return arm.Pattern is IDiscardPatternOperation && arm.Guard is null;
            if (!SupportsGuardedPattern(arm.Pattern, arm.Guard, selection.Value.Type)) return false;
        }
        return false;
    }

    private string LowerSwitch(ISwitchExpressionOperation selection, BehavioralScalarType type)
    {
        BehavioralScalarType boolean = new("bool", 1, false, true);
        if (!SupportsScalarSwitch(selection) ||
            RoslynBehavioralScalarBuilder.ScalarType(selection.Value.Type) is not { } input ||
            !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select, [boolean, type, type], type))
            throw new BehavioralExpressionRefusalException("Expected a bounded pure scalar switch with a final discard.");
        string selector = Lower(selection.Value);
        List<(string Test, string Value)> choices = [];
        for (int i = 0; i < selection.Arms.Length - 1; i++)
        {
            var arm = selection.Arms[i];
            string test = LowerGuardedPattern(arm.Pattern, arm.Guard, selector, input, boolean);
            choices.Add((test, Lower(arm.Value)));
        }
        string result = Lower(selection.Arms[^1].Value);
        // Earlier matching arms take precedence, even when patterns overlap.
        for (int i = choices.Count - 1; i >= 0; i--)
            result = emit(BehavioralOpcode.Select, [choices[i].Test, choices[i].Value, result],
                type, selection.Arms[i], null, null, null);
        return result;
    }

    internal static bool SupportsGuardedPattern(IPatternOperation pattern, IOperation? guard, ITypeSymbol? input) =>
        SupportsPattern(pattern, input) && (guard is null ||
            (guard.Type?.SpecialType == SpecialType.System_Boolean && OwnedScalarExpressions.Total(guard)));

    private string LowerGuardedPattern(IPatternOperation pattern, IOperation? guard,
        string selector, BehavioralScalarType input, BehavioralScalarType boolean)
    {
        string test = LowerPattern(pattern, selector, input, boolean);
        return guard is null ? test :
            emit(BehavioralOpcode.BitwiseAnd, [test, Lower(guard)], boolean, guard, null, null, null);
    }

    internal static bool SupportsScalarPattern(IIsPatternOperation match) =>
        match.Type?.SpecialType == SpecialType.System_Boolean && SupportsPattern(match.Pattern, match.Value.Type);

    private static bool SupportsPattern(IPatternOperation root, ITypeSymbol? input)
    {
        if (RoslynBehavioralScalarBuilder.ScalarType(input) is not { } scalar) return false;

        bool ExactConstant(IOperation value) => value.ConstantValue is { HasValue: true, Value: not null } &&
            SymbolEqualityComparer.Default.Equals(value.Type, input);

        bool Supported(IPatternOperation pattern, int depth)
        {
            if (depth > 16 || !SymbolEqualityComparer.Default.Equals(pattern.InputType, input))
                return false;
            return pattern switch
            {
                IConstantPatternOperation constant => ExactConstant(constant.Value),
                IRelationalPatternOperation relation => !scalar.IsBoolean && ExactConstant(relation.Value) &&
                    relation.OperatorKind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual
                        or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual,
                INegatedPatternOperation negated => Supported(negated.Pattern, depth + 1),
                IBinaryPatternOperation binary when binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or =>
                    Supported(binary.LeftPattern, depth + 1) && Supported(binary.RightPattern, depth + 1),
                _ => false
            };
        }
        return Supported(root, 1);
    }

    private string LowerPattern(IPatternOperation pattern, string selector,
        BehavioralScalarType input, BehavioralScalarType boolean)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pattern is INegatedPatternOperation negated)
            return emit(BehavioralOpcode.LogicalNot, [LowerPattern(negated.Pattern, selector, input, boolean)],
                boolean, pattern, null, null, null);
        if (pattern is IBinaryPatternOperation binary)
        {
            // Both subtrees are total, constant-only predicates. No calls, bindings or extra reads.
            string left = LowerPattern(binary.LeftPattern, selector, input, boolean);
            string right = LowerPattern(binary.RightPattern, selector, input, boolean);
            return emit(binary.OperatorKind == BinaryOperatorKind.And ? BehavioralOpcode.BitwiseAnd : BehavioralOpcode.BitwiseOr,
                [left, right], boolean, pattern, null, null, null);
        }
        var opcode = BehavioralOpcode.Equal;
        IOperation value;
        if (pattern is IConstantPatternOperation constant) value = constant.Value;
        else if (pattern is IRelationalPatternOperation relation &&
            BehavioralScalarOperationRules.TryGetBinaryOpcode(relation.OperatorKind, out opcode))
            value = relation.Value;
        else throw new BehavioralExpressionRefusalException("Unsupported scalar pattern.");
        if (!BehavioralScalarOperationRules.HasValidSignature(opcode, [input, input], boolean))
            throw new BehavioralExpressionRefusalException("Invalid scalar pattern comparison.");
        var bound = emit(BehavioralOpcode.Constant, [], input, value,
            ConstantBits(value.ConstantValue.Value!, input), null, null);
        return emit(opcode, [selector, bound], boolean, pattern, null, null, null);
    }

    internal static bool SupportsCompoundShift(ICompoundAssignmentOperation shift, bool hasRangeProof = false)
    {
        if (shift.OperatorKind is not (BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                BinaryOperatorKind.UnsignedRightShift) ||
            shift.OperatorMethod is not null || shift.IsLifted ||
            !shift.InConversion.Exists || !shift.OutConversion.Exists ||
            shift.InConversion.IsUserDefined || shift.OutConversion.IsUserDefined ||
            shift.Value.Type?.SpecialType != SpecialType.System_Int32 ||
            !SymbolEqualityComparer.Default.Equals(shift.Target.Type, shift.Type) ||
            RoslynBehavioralScalarBuilder.ScalarType(shift.Type) is not { IsBoolean: false } type)
            return false;
        return type.Width is 8 or 16
            ? shift.InConversion.IsNumeric && shift.OutConversion.IsNumeric &&
              (!shift.IsChecked || hasRangeProof || RoslynScalarOperationFacts.IsSafeCheckedNarrowUpdate(shift))
            : type.Width is 32 or 64 && shift.InConversion.IsIdentity && shift.OutConversion.IsIdentity;
    }

    // Checked C# shifts retain the same masked bit semantics as unchecked shifts.
    // OperatorMethod and IsLifted gates still keep user-defined and lifted forms out.
    internal static bool SupportsShiftExpression(IBinaryOperation shift) =>
        (shift.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
            BinaryOperatorKind.UnsignedRightShift) &&
        shift.OperatorMethod is null && !shift.IsLifted &&
        shift.LeftOperand.Type is not null && shift.RightOperand.Type is not null && shift.Type is not null &&
        shift.RightOperand.Type.SpecialType == SpecialType.System_Int32 &&
        SymbolEqualityComparer.Default.Equals(shift.LeftOperand.Type, shift.Type) &&
        RoslynBehavioralScalarBuilder.ScalarType(shift.Type) is { IsBoolean: false, Width: 32 or 64 } &&
        RoslynBehavioralScalarBuilder.ScalarType(shift.RightOperand.Type) is { IsBoolean: false };

    internal string LowerShiftExpression(IBinaryOperation shift, BehavioralScalarType type,
        string? boundLeft = null, string? boundCount = null)
    {
        if (!SupportsShiftExpression(shift) || RoslynBehavioralScalarBuilder.ScalarType(shift.Type) != type)
            throw new BehavioralExpressionRefusalException("Unsupported shift operand or count type.");
        BehavioralScalarType count = RoslynBehavioralScalarBuilder.ScalarType(shift.RightOperand.Type)!;
        BehavioralScalarType operand = type;
        if (shift.OperatorKind == BinaryOperatorKind.UnsignedRightShift && type.IsSigned)
            operand = new BehavioralScalarType(type.Width == 32 ? "uint" : "ulong", type.Width, false, false);
        string left = boundLeft ?? Lower(shift.LeftOperand);
        if (operand != type)
            left = emit(BehavioralOpcode.Convert, [left], operand, shift.LeftOperand, null, null,
                BehavioralConversionKind.Reinterpret);
        BehavioralOpcode opcode = shift.OperatorKind == BinaryOperatorKind.LeftShift
            ? BehavioralOpcode.ShiftLeft : BehavioralOpcode.ShiftRight;
        if (!BehavioralScalarOperationRules.HasValidSignature(opcode, [operand, count], operand))
            throw new BehavioralExpressionRefusalException("Shift expression has no defined scalar signature.");
        // A negative literal may arrive as unary minus. Preserve the signed
        // count bits so the shift and its bound verifier see the same constant.
        string countValue = boundCount ?? (shift.RightOperand is IUnaryOperation
            { OperatorKind: UnaryOperatorKind.Minus, OperatorMethod: null, IsLifted: false,
              Operand: ILiteralOperation, ConstantValue: { HasValue: true, Value: int literalCount } }
            ? emit(BehavioralOpcode.Constant, [], count, shift.RightOperand,
                ConstantBits(literalCount, count), null, null)
            : Lower(shift.RightOperand));
        string shifted = emit(opcode, [left, countValue], operand, shift, null, null, null);
        return operand == type ? shifted :
            emit(BehavioralOpcode.Convert, [shifted], type, shift, null, null,
                BehavioralConversionKind.Reinterpret);
    }

    // Both local SSA and packed state resolve their own target and commit the returned value.
    // The shift itself uses the promoted left width, including its C# shift-count mask.
    internal string LowerCompoundShift(ICompoundAssignmentOperation shift, string? previous = null, bool hasRangeProof = false)
    {
        if (!SupportsCompoundShift(shift, hasRangeProof))
            throw new BehavioralExpressionRefusalException("Unsupported compound shift or conversion.");
        var opcode = shift.OperatorKind == BinaryOperatorKind.LeftShift
            ? BehavioralOpcode.ShiftLeft : BehavioralOpcode.ShiftRight;
        var target = RoslynBehavioralScalarBuilder.ScalarType(shift.Type)!;
        var count = RoslynBehavioralScalarBuilder.ScalarType(shift.Value.Type)!;
        var promoted = target.Width < 32 ? count : target;
        // >>>= first promotes a signed narrow operand with sign extension. Only
        // the shift itself sees those bits as unsigned. Restore the storage type.
        var operand = shift.OperatorKind == BinaryOperatorKind.UnsignedRightShift && promoted.IsSigned
            ? new BehavioralScalarType(promoted.Width == 32 ? "uint" : "ulong", promoted.Width, false, false)
            : promoted;
        if (!BehavioralScalarOperationRules.HasValidSignature(opcode, [operand, count], operand))
            throw new BehavioralExpressionRefusalException("Compound shift has no defined scalar signature.");
        string left = previous ?? Lower(shift.Target);
        if (target != promoted)
            left = emit(BehavioralOpcode.Convert, [left], promoted, shift.Target, null, null,
                target.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend);
        if (operand != promoted)
            left = emit(BehavioralOpcode.Convert, [left], operand, shift.Target, null, null,
                BehavioralConversionKind.Reinterpret);
        string shifted = emit(opcode, [left, Lower(shift.Value)], operand, shift, null, null, null);
        return target == operand ? shifted :
            emit(BehavioralOpcode.Convert, [shifted], target, shift, null, null,
                target.Width < operand.Width ? BehavioralConversionKind.Truncate : BehavioralConversionKind.Reinterpret);
    }

    internal void LowerLocalShift(ICompoundAssignmentOperation shift, bool hasRangeProof = false)
    {
        if (shift.Target is not ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } } local ||
            !locals.ContainsKey(local.Local))
            throw new BehavioralExpressionRefusalException("Compound shift requires an initialized by-value local.");
        locals[local.Local] = LowerCompoundShift(shift, hasRangeProof: hasRangeProof);
    }

    internal static bool SupportsSafeConstantCompoundDivisionOrRemainder(ICompoundAssignmentOperation compound) =>
        RoslynScalarOperationFacts.IsSafeConstantCompoundDivisionOrRemainder(compound) &&
        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false };

    internal static bool SupportsUnsignedPowerOfTwoCompoundDivision(ICompoundAssignmentOperation compound) =>
        RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(compound, out _) &&
        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false };

    internal static bool SupportsSignedPowerOfTwoCompoundDivision(ICompoundAssignmentOperation compound, bool hasRangeProof = false) =>
        (RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(compound, out _) ||
         (hasRangeProof && RoslynScalarOperationFacts.IsSignedNegativeUnitCompoundDivision(compound))) &&
        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false };

    internal void LowerLocalSignedPowerOfTwoCompoundDivision(ICompoundAssignmentOperation compound, bool hasRangeProof = false)
    {
        if (!SupportsSignedPowerOfTwoCompoundDivision(compound, hasRangeProof) ||
            compound.Target is not ILocalReferenceOperation { Local: { } local } ||
            !locals.TryGetValue(local, out string? previous))
            throw new BehavioralExpressionRefusalException(
                "Signed power-of-two compound division requires an initialized by-value local and exact divisor.");
        if (!RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(compound, out int exponent))
        {
            if (!hasRangeProof || !RoslynScalarOperationFacts.IsSignedNegativeUnitCompoundDivision(compound))
                throw new BehavioralExpressionRefusalException("Signed compound division requires an exact divisor and range proof.");
            exponent = 0;
        }
        BehavioralScalarType type = RoslynBehavioralScalarBuilder.ScalarType(compound.Type)!;
        locals[local] = EmitSignedPowerOfTwo(compound.OperatorKind, exponent, type, previous, compound.Value, compound);
    }

    private string EmitSignedPowerOfTwo(BinaryOperatorKind kind, int exponent, BehavioralScalarType type,
        string dividend, IOperation divisor, IOperation source)
    {
        IOperation operand = source is IBinaryOperation binary ? binary.LeftOperand :
            ((ICompoundAssignmentOperation)source).Target;
        bool negative = RoslynScalarOperationFacts.IsNegativeSignedDivisor(divisor);
        string Negate(string value) => emit(BehavioralOpcode.Negate, [value], type, source, null, null, null);
        if (type.Width == 32 && RoslynScalarOperationFacts.HasNonnegativeInt32Mask(operand))
        {
            string result = EmitUnsignedPowerOfTwo(kind, exponent, type, dividend, divisor, source);
            return negative && kind == BinaryOperatorKind.Divide ? Negate(result) : result;
        }
        BehavioralScalarType countType = new("int", 32, true, false);
        string Constant(BigInteger value, BehavioralScalarType t) =>
            emit(BehavioralOpcode.Constant, [], t, divisor, value, null, null);
        string Binary(BehavioralOpcode op, string left, string right) =>
            emit(op, [left, right], type, source, null, null, null);

        // Arithmetic shift supplies an all-ones sign mask for negative dividends.
        // Adding at most divisor-1 before shifting implements truncation toward zero.
        string sign = Binary(BehavioralOpcode.ShiftRight, dividend, Constant(type.Width - 1, countType));
        string bias = Binary(BehavioralOpcode.BitwiseAnd, sign, Constant((BigInteger.One << exponent) - 1, type));
        string adjusted = Binary(BehavioralOpcode.Add, dividend, bias);
        string quotient = Binary(BehavioralOpcode.ShiftRight, adjusted, Constant(exponent, countType));
        if (kind == BinaryOperatorKind.Divide) return negative ? Negate(quotient) : quotient;
        string product = Binary(BehavioralOpcode.ShiftLeft, quotient, Constant(exponent, countType));
        return Binary(BehavioralOpcode.Subtract, dividend, product);
    }

    internal void LowerLocalUnsignedPowerOfTwoCompoundDivision(ICompoundAssignmentOperation compound)
    {
        if (!SupportsUnsignedPowerOfTwoCompoundDivision(compound) ||
            compound.Target is not ILocalReferenceOperation { Local: { } local } ||
            !locals.TryGetValue(local, out string? previous) ||
            !RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(compound, out int exponent))
            throw new BehavioralExpressionRefusalException(
                "Unsigned power-of-two compound division requires an initialized by-value local and exact divisor.");

        BehavioralScalarType type = RoslynBehavioralScalarBuilder.ScalarType(compound.Type)!;
        locals[local] = EmitUnsignedPowerOfTwo(compound.OperatorKind, exponent, type, previous, compound.Value, compound);
    }

    private string EmitUnsignedPowerOfTwo(BinaryOperatorKind kind, int exponent, BehavioralScalarType type,
        string dividend, IOperation divisor, IOperation source)
    {
        bool quotient = kind == BinaryOperatorKind.Divide;
        BehavioralOpcode opcode = quotient ? BehavioralOpcode.ShiftRight : BehavioralOpcode.BitwiseAnd;
        BehavioralScalarType rhsType = quotient ? new BehavioralScalarType("int", 32, true, false) : type;
        if (!BehavioralScalarOperationRules.HasValidSignature(opcode, [type, rhsType], type))
            throw new BehavioralExpressionRefusalException("Unsigned power-of-two operation has no defined signature.");

        string rhs = emit(BehavioralOpcode.Constant, [], rhsType, divisor,
            quotient ? exponent : (BigInteger.One << exponent) - 1, null, null);
        return emit(opcode, [dividend, rhs], type, source, null, null, null);
    }

    internal void LowerLocalSafeConstantCompoundDivisionOrRemainder(ICompoundAssignmentOperation compound)
    {
        if (!SupportsSafeConstantCompoundDivisionOrRemainder(compound) ||
            compound.Target is not ILocalReferenceOperation { Local: { } local } ||
            !locals.TryGetValue(local, out string? previous))
            throw new BehavioralExpressionRefusalException("Safe compound division or remainder requires an initialized by-value local.");
        if (compound.OperatorKind == BinaryOperatorKind.Remainder)
        {
            var type = RoslynBehavioralScalarBuilder.ScalarType(compound.Type)!;
            string zero = emit(BehavioralOpcode.Constant, [], type, compound, BigInteger.Zero, null, null);
            locals[local] = emit(BehavioralOpcode.BitwiseAnd, [previous, zero], type, compound, null, null, null);
        }
    }

    internal static bool SupportsSafeCheckedConstantCompoundDivisionOrRemainder(ICompoundAssignmentOperation compound) =>
        RoslynScalarOperationFacts.IsSafeCheckedConstantCompoundDivisionOrRemainder(compound) &&
        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false };

    internal void LowerLocalSafeCheckedConstantCompoundDivisionOrRemainder(ICompoundAssignmentOperation compound)
    {
        if (!SupportsSafeCheckedConstantCompoundDivisionOrRemainder(compound) ||
            compound.Target is not ILocalReferenceOperation { Local: { } local } ||
            !locals.TryGetValue(local, out string? previous))
            throw new BehavioralExpressionRefusalException("Safe checked compound division or remainder requires an initialized by-value local.");
        if (compound.OperatorKind == BinaryOperatorKind.Remainder)
        {
            var type = RoslynBehavioralScalarBuilder.ScalarType(compound.Type)!;
            string zero = emit(BehavioralOpcode.Constant, [], type, compound, BigInteger.Zero, null, null);
            locals[local] = emit(BehavioralOpcode.BitwiseAnd, [previous, zero], type, compound, null, null, null);
        }
    }

    internal static bool SupportsSafeCheckedCompoundArithmeticIdentity(ICompoundAssignmentOperation compound) =>
        RoslynScalarOperationFacts.TryGetSafeCheckedCompoundArithmeticIdentity(compound, out _) &&
        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false };

    internal void LowerLocalSafeCheckedCompoundArithmeticIdentity(ICompoundAssignmentOperation compound)
    {
        if (!SupportsSafeCheckedCompoundArithmeticIdentity(compound) ||
            compound.Target is not ILocalReferenceOperation { Local: { } local } ||
            !locals.ContainsKey(local))
            throw new BehavioralExpressionRefusalException("Safe checked compound identity requires an initialized by-value local.");
        if (!RoslynScalarOperationFacts.TryGetSafeCheckedCompoundArithmeticIdentity(compound, out bool resultIsZero) ||
            !resultIsZero)
            return;
        locals[local] = emit(BehavioralOpcode.Constant, [],
            RoslynBehavioralScalarBuilder.ScalarType(compound.Type)!, compound, BigInteger.Zero, null, null);
    }

    internal static bool SupportsNarrowCompoundAssignment(ICompoundAssignmentOperation compound,
        bool hasCheckedRangeProof = false)
    {
        if (compound.OperatorMethod is not null || compound.IsLifted ||
            compound.IsChecked && !RoslynScalarOperationFacts.IsSafeCheckedNarrowUpdate(compound) &&
                !hasCheckedRangeProof ||
            !compound.InConversion.Exists || !compound.OutConversion.Exists ||
            !compound.InConversion.IsNumeric || !compound.OutConversion.IsNumeric ||
            !SymbolEqualityComparer.Default.Equals(compound.Target.Type, compound.Type) ||
            RoslynBehavioralScalarBuilder.ScalarType(compound.Target.Type) is not
                { Width: 8 or 16, IsBoolean: false } target ||
            RoslynBehavioralScalarBuilder.ScalarType(compound.Type) != target ||
            RoslynBehavioralScalarBuilder.ScalarType(compound.Value.Type) is not
                { Width: 32, IsSigned: true, IsBoolean: false } promoted ||
            !BehavioralScalarOperationRules.TryGetBinaryOpcode(compound.OperatorKind, out var opcode) ||
            opcode is not (BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply or
                BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor))
            return false;
        return BehavioralScalarOperationRules.HasValidSignature(opcode, [promoted, promoted], promoted);
    }

    internal string LowerNarrowCompoundAssignment(ICompoundAssignmentOperation compound, bool hasCheckedRangeProof = false)
    {
        if (!SupportsNarrowCompoundAssignment(compound, hasCheckedRangeProof) ||
            !BehavioralScalarOperationRules.TryGetBinaryOpcode(compound.OperatorKind, out var opcode))
            throw new BehavioralExpressionRefusalException("Unsupported narrow compound assignment or conversion.");
        var target = RoslynBehavioralScalarBuilder.ScalarType(compound.Target.Type)!;
        var promoted = RoslynBehavioralScalarBuilder.ScalarType(compound.Value.Type)!;
        string left = emit(BehavioralOpcode.Convert, [Lower(compound.Target)], promoted, compound.Target, null, null,
            target.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend);
        string value = emit(opcode, [left, Lower(compound.Value)], promoted, compound, null, null, null);
        return emit(BehavioralOpcode.Convert, [value], target, compound, null, null,
            BehavioralConversionKind.Truncate);
    }

    internal void LowerLocalNarrowCompoundAssignment(ICompoundAssignmentOperation compound, bool hasCheckedRangeProof = false)
    {
        if (compound.Target is not ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } } local ||
            !locals.ContainsKey(local.Local))
            throw new BehavioralExpressionRefusalException("Narrow compound assignment requires an initialized by-value local.");
        locals[local.Local] = LowerNarrowCompoundAssignment(compound, hasCheckedRangeProof);
    }

    internal void DeclareLocal(IVariableDeclaratorOperation variable, IMethodSymbol owner)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var symbol = variable.Symbol;
        declaredLocals ??= new(SymbolEqualityComparer.Default);
        if (symbol.Type is IArrayTypeSymbol)
        {
            if (loadMemory is null && OwnedConstantLookup.TryLocalBoundedZeroArray(variable, owner, cancellationToken,
                out var bounded, out int minimumLength))
            {
                if (!declaredLocals.Add(symbol))
                    throw new BehavioralExpressionRefusalException("Expected one bounded array declaration.");
                string extent = Lower(bounded.DimensionSizes[0]);
                localBoundedZeroArrays ??= boundedZeroArrays is null ? new(SymbolEqualityComparer.Default) :
                    new(boundedZeroArrays, SymbolEqualityComparer.Default);
                localBoundedZeroArrays.Add(symbol, (extent, minimumLength));
                return;
            }
            if (loadMemory is null && OwnedConstantLookup.TryLocalBoundedRectangularArray(variable, owner,
                cancellationToken, out var rectangular))
            {
                if (!declaredLocals.Add(symbol))
                    throw new BehavioralExpressionRefusalException("Expected one bounded rectangular array declaration.");
                var extents = LowerRectangularExtents(rectangular.DimensionSizes);
                localBoundedRectangularArrays ??= boundedRectangularArrays is null ? new(SymbolEqualityComparer.Default) :
                    new(boundedRectangularArrays, SymbolEqualityComparer.Default);
                localBoundedRectangularArrays.Add(symbol, extents);
                return;
            }
            if (!OwnedConstantLookup.TryLocalTable(variable, owner, cancellationToken, out var creation) ||
                !declaredLocals.Add(symbol))
                throw new BehavioralExpressionRefusalException("A local table requires one nonescaping constant array initializer.");
            localTables ??= constantTables is null ? new(SymbolEqualityComparer.Default) :
                new(constantTables, SymbolEqualityComparer.Default);
            localTables.Add(symbol, creation);
            return;
        }
        if (symbol.RefKind != RefKind.None || RoslynBehavioralScalarBuilder.ScalarType(symbol.Type) is null ||
            !SymbolEqualityComparer.Default.Equals(symbol.ContainingSymbol, owner) ||
            (symbol.IsConst && variable.Initializer is null) || !declaredLocals.Add(symbol))
            throw new BehavioralExpressionRefusalException("Expected a unique by-value scalar local of this method.");
        if (variable.Initializer is not { } initializer) return;
        if (!SymbolEqualityComparer.Default.Equals(initializer.Value.Type, symbol.Type))
            throw new BehavioralExpressionRefusalException("Local initializer has a different scalar type.");
        locals.Add(symbol, Lower(initializer.Value));
    }

    private sealed record LoweredArm(BehavioralScalarExpressionLowerer Frame,
        Dictionary<ILocalSymbol, string> Values, List<Func<string, string>> Exits, string? ContinuesWhen);
    private sealed record LoweredBreak(IOperation Source, string? Test, Dictionary<ILocalSymbol, string> Values);
    private sealed record LoweredSection(BehavioralScalarExpressionLowerer Frame,
        Dictionary<ILocalSymbol, string> Values, string? ContinuesWhen, List<LoweredBreak> Breaks,
        Func<string?, string?, string> Resolve);
    private sealed record SectionResult(string? Returned, List<LoweredBreak> Breaks,
        Func<string?, string?, string> Resolve);

    private (string? ContinuesWhen, Func<string?, string> Resolve) PrepareNestedSwitch(
        OwnedScalarExpressions.LocalSwitch plan, IMethodSymbol owner,
        Func<OwnedScalarExpressions.PartialArm, BehavioralScalarExpressionLowerer, bool, LoweredArm>? lowerArm,
        bool captureContinuation)
    {
        var inner = LowerLocalSwitch(plan, owner, lowerArm, captureSwitchContinuation: captureContinuation);
        var source = plan.Selection;
        string? gate = null;
        if (captureContinuation)
        {
            string? Continues(SectionResult? result)
            {
                if (result is null) return null;
                if (result.Breaks.Count == 0) return BooleanConstant(false, source);
                string? value = BooleanConstant(false, source);
                foreach (var exit in result.Breaks)
                {
                    value = BooleanOr(value, exit.Test, exit.Source);
                    if (value is null) break;
                }
                return value;
            }
            gate = Continues(inner.Default);
            for (int i = inner.Cases.Count - 1; i >= 0; i--)
            {
                var (test, section) = inner.Cases[i];
                gate = SelectCondition(test, Continues(section), gate, source);
            }
        }
        string Resolve(string? continuation)
        {
            string ResolveSection(SectionResult? section) => section is null ? continuation ??
                throw new BehavioralExpressionRefusalException("Unmatched nested switch lacks a continuation.") :
                section.Resolve(continuation, section.Returned ?? continuation);
            string unmatched = ResolveSection(inner.Default);
            string selected = unmatched;
            var resultType = RoslynBehavioralScalarBuilder.ScalarType(owner.ReturnType) ??
                throw new BehavioralExpressionRefusalException("Nested switch requires a scalar method result.");
            for (int i = inner.Cases.Count - 1; i >= 0; i--)
            {
                var (test, section) = inner.Cases[i];
                string value = ReferenceEquals(section, inner.Default) ? unmatched : ResolveSection(section);
                selected = Select(test, value, selected, resultType, source);
            }
            return selected;
        }
        return (gate, Resolve);
    }

    internal string LowerReturnChoice(IBlockOperation block, int index, IMethodSymbol owner)
    {
        int remaining = OwnedScalarExpressions.MaxLocalSteps;
        HashSet<ILocalSymbol> declared = new(SymbolEqualityComparer.Default);
        if (declaredLocals is not null) declared.UnionWith(declaredLocals);
        var plan = OwnedScalarExpressions.PlanGuardSequence(block, index, owner, declared, ref remaining);
        if (plan is null || RoslynBehavioralScalarBuilder.ScalarType(owner.ReturnType) is not { } type)
            throw new BehavioralExpressionRefusalException("Expected bounded pure returns of the method type on every path.");

        BehavioralScalarExpressionLowerer Project(BehavioralScalarExpressionLowerer parent,
            Dictionary<ILocalSymbol, string> child)
        {
            // Only the continuing path reaches this scope, including first assignments.
            var next = parent.ForkAndApply([], owner, out var values);
            foreach (var (symbol, value) in child)
                if (parent.declaredLocals?.Contains(symbol) == true) values[symbol] = value;
            return next;
        }

        BehavioralScalarExpressionLowerer Merge(BehavioralScalarExpressionLowerer frame,
            IConditionalOperation choice, string condition, Dictionary<ILocalSymbol, string> left,
            Dictionary<ILocalSymbol, string> right)
        {
            if (RoslynBehavioralScalarBuilder.ScalarType(choice.Condition.Type) is not { } selector ||
                !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select, [selector, type, type], type))
                throw new BehavioralExpressionRefusalException("Invalid continuing branch signature.");
            var merged = frame.ForkAndApply([], owner, out var values);
            // Only outer symbols defined on both continuing paths can be read after the join.
            foreach (var (symbol, a) in left)
            {
                if (frame.declaredLocals?.Contains(symbol) != true ||
                    !right.TryGetValue(symbol, out var b)) continue;
                if (a == b) { values[symbol] = a; continue; }
                if (RoslynBehavioralScalarBuilder.ScalarType(symbol.Type) is not { } scalar ||
                    !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select,
                        [selector, scalar, scalar], scalar))
                    throw new BehavioralExpressionRefusalException("Invalid continuing local type.");
                values[symbol] = emit(BehavioralOpcode.Select, [condition, a, b], scalar, choice, null, null, null);
            }
            return merged;
        }

        LoweredArm Arm(
            OwnedScalarExpressions.PartialArm arm, BehavioralScalarExpressionLowerer frame,
            bool captureContinuation = false)
        {
            var path = frame;
            List<Func<string, string>> exits = [];
            string? continues = null;
            foreach (var branch in arm.Exits)
            {
                path = path.ForkAndApply(branch.Before, owner, out _);
                if (branch is OwnedScalarExpressions.PartialScope scope)
                {
                    // The child owns its declarations, while its exits still target the
                    // same return continuation as the surrounding arm.
                    var child = Arm(scope.Body, path.ForkAndApply([], owner, out _), captureContinuation);
                    exits.AddRange(child.Exits);
                    if (captureContinuation)
                        continues = BooleanAnd(continues, child.ContinuesWhen, scope.Block);
                    path = Project(path, child.Values);
                    continue;
                }
                if (branch is OwnedScalarExpressions.PartialSwitch dispatch)
                {
                    path = path.ForkAndApply([], owner, out _);
                    var inner = path.PrepareNestedSwitch(dispatch.Plan, owner, Arm, captureContinuation);
                    exits.Add(shared => inner.Resolve(shared));
                    if (captureContinuation)
                        continues = BooleanAnd(continues, inner.ContinuesWhen, dispatch.Selection);
                    continue;
                }
                if (branch.Source is not IConditionalOperation guard)
                    throw new BehavioralExpressionRefusalException("Unsupported partial return branch.");
                string test = path.Lower(guard.Condition);
                if (branch is OwnedScalarExpressions.NestedJoin join)
                {
                    var left = Arm(join.Left, path, captureContinuation);
                    var right = Arm(join.Right, path, captureContinuation);
                    path = Merge(path, join.Guard, test, left.Values, right.Values);
                    // Both arms resume the same already-lowered suffix, with their own exits.
                    exits.Add(shared => emit(BehavioralOpcode.Select,
                        [test, Resume(left.Exits, shared), Resume(right.Exits, shared)],
                        type, join.Guard, null, null, null));
                    if (captureContinuation)
                        continues = BooleanAnd(continues,
                            SelectCondition(test, left.ContinuesWhen, right.ContinuesWhen, join.Guard), join.Guard);
                    continue;
                }
                if (branch is not OwnedScalarExpressions.PartialExit exit)
                    throw new BehavioralExpressionRefusalException("Unsupported partial return branch.");
                string result = Visit(exit.Result, path);
                exits.Add(shared => emit(BehavioralOpcode.Select,
                    [test, exit.ReturnsOnTrue ? result : shared, exit.ReturnsOnTrue ? shared : result],
                    type, exit.Guard, null, null, null));
                if (exit.Continuing is { Exits.Count: 0, Tail.Count: 0 })
                {
                    if (captureContinuation)
                    {
                        string continueTest = exit.ReturnsOnTrue ? BooleanNot(test, exit.Guard) : test;
                        continues = BooleanAnd(continues, continueTest, exit.Guard);
                    }
                    continue;
                }
                var nested = Arm(exit.Continuing, path, captureContinuation);
                exits.AddRange(nested.Exits);
                if (captureContinuation)
                {
                    string continueTest = exit.ReturnsOnTrue ? BooleanNot(test, exit.Guard) : test;
                    continues = BooleanAnd(continues,
                        BooleanAnd(continueTest, nested.ContinuesWhen, exit.Guard), exit.Guard);
                }
                path = Project(path, nested.Values);
            }
            var tail = path.ForkAndApply(arm.Tail, owner, out var continuing);
            return new(tail, continuing, exits, continues);
        }

        static string Resume(List<Func<string, string>> exits, string shared)
        {
            for (int i = exits.Count - 1; i >= 0; i--) shared = exits[i](shared);
            return shared;
        }

        string Visit(OwnedScalarExpressions.ReturnTree node, BehavioralScalarExpressionLowerer frame)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node.ContinuingArm is { } continuing)
            {
                var path = Arm(continuing, frame);
                return Resume(path.Exits, VisitBody(node, Project(frame, path.Values)));
            }
            return VisitBody(node, frame);
        }

        string VisitBody(OwnedScalarExpressions.ReturnTree node, BehavioralScalarExpressionLowerer frame)
        {
            if (node.AfterBranch is { Count: > 0 } continuation)
                frame = frame.ForkAndApply(continuation, owner, out _);
            if (node.Prefix is { Count: > 0 } prefix)
                frame = frame.ForkAndApply(prefix, owner, out _);
            if (node.ScopedContinuation is { } scopedContinuation)
            {
                var start = frame.ForkAndApply([], owner, out _);
                var body = Arm(scopedContinuation.Body, start);
                var continuationFrame = Project(frame, body.Values);
                if (scopedContinuation.AfterBlock is { Count: > 0 } afterBlock)
                    continuationFrame = continuationFrame.ForkAndApply(afterBlock, owner, out _);
                string suffix = Visit(scopedContinuation.Suffix, continuationFrame);
                return Resume(body.Exits, suffix);
            }
            if (node.ScopedReturn is { } scopedReturn)
            {
                var scoped = frame.ForkAndApply([], owner, out _);
                return Visit(scopedReturn, scoped);
            }
            if (node.Switch is { } dispatch)
            {
                var next = frame.ForkAndApply([], owner, out _);
                var exits = next.LowerLocalSwitch(dispatch.Plan, owner,
                    (segment, start, capture) => Arm(segment, start, capture));
                string? shared = dispatch.Suffix is null ? null : Visit(dispatch.Suffix, next);
                // Resume only within the selected section. Its last edge either returns or breaks.
                string Resolve(SectionResult? section)
                {
                    if (section is null) return shared ??
                        throw new BehavioralExpressionRefusalException("Switch lacks a result or continuation.");
                    return section.Resolve(shared, section.Returned ?? shared);
                }
                string unmatched = Resolve(exits.Default);
                string result = unmatched;
                for (int i = exits.Cases.Count - 1; i >= 0; i--)
                {
                    var (test, section) = exits.Cases[i];
                    string selected = ReferenceEquals(section, exits.Default) ? unmatched : Resolve(section);
                    if (selected != result)
                        result = emit(BehavioralOpcode.Select, [test, selected, result],
                            type, dispatch.Plan.Selection, null, null, null);
                }
                return result;
            }
            if (node.Join is null && node.Yes is null && node.No is null) return frame.Lower(node.Value);
            if (node.Value is not IConditionalOperation choice ||
                RoslynBehavioralScalarBuilder.ScalarType(choice.Condition.Type) is not { } selector ||
                !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select, [selector, type, type], type))
                throw new BehavioralExpressionRefusalException("Invalid conditional return signature.");
            string condition = frame.Lower(choice.Condition);
            if (node.Join is { } join)
            {
                var left = Arm(join.Left, frame);
                var right = Arm(join.Right, frame);
                var merged = Merge(frame, choice, condition, left.Values, right.Values);
                string shared = Visit(join.Suffix, merged);
                return emit(BehavioralOpcode.Select, [condition, Resume(left.Exits, shared), Resume(right.Exits, shared)],
                    type, choice, null, null, null);
            }
            if (node.Yes is null || node.No is null)
                throw new BehavioralExpressionRefusalException("Missing conditional result.");
            string onTrue = Visit(node.Yes, frame);
            string onFalse = Visit(node.No, frame);
            return emit(BehavioralOpcode.Select, [condition, onTrue, onFalse],
                type, choice, null, null, null);
        }
        return Visit(plan, this);
    }

    internal void LowerLocalSwitch(ISwitchOperation selection, IMethodSymbol owner)
    {
        int remaining = OwnedScalarExpressions.MaxLocalSteps;
        if (declaredLocals is null ||
            OwnedScalarExpressions.PlanSwitch(selection, owner, declaredLocals, ref remaining, 1) is not { } plan)
            throw new BehavioralExpressionRefusalException("Expected bounded scalar switch sections ending in break.");
        LowerLocalSwitch(plan, owner);
    }

    private (List<(string Test, SectionResult Result)> Cases, SectionResult? Default) LowerLocalSwitch(
        OwnedScalarExpressions.LocalSwitch plan, IMethodSymbol owner,
        Func<OwnedScalarExpressions.PartialArm, BehavioralScalarExpressionLowerer, bool, LoweredArm>? lowerArm = null,
        bool captureSwitchContinuation = false)
    {
        var selection = plan.Selection;
        if (RoslynBehavioralScalarBuilder.ScalarType(selection.Value.Type) is not { } input)
            throw new BehavioralExpressionRefusalException("Expected a declared scalar switch frame.");
        if (RoslynBehavioralScalarBuilder.ScalarType(owner.ReturnType) is not { } returnType)
            throw new BehavioralExpressionRefusalException("Switch continuation requires a scalar method result.");
        BehavioralScalarType boolean = BooleanType;
        string selector = Lower(selection.Value);
        List<(string Test, Dictionary<ILocalSymbol, string> Values)> arms = [];
        List<(string Test, SectionResult Result)> cases = [];
        SectionResult? defaultResult = null;
        // Without default the unmatched path retains exactly the incoming bindings.
        var fallback = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
        foreach (var (section, body) in plan.Arms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? test = null;
            foreach (var label in section.Labels)
            {
                string match;
                IOperation origin;
                if (label is IPatternCaseClauseOperation pattern)
                {
                    origin = pattern;
                    match = LowerGuardedPattern(pattern.Pattern, pattern.Guard, selector, input, boolean);
                }
                else if (label is ISingleValueCaseClauseOperation { Value: var value })
                {
                    origin = value;
                    string constant = emit(BehavioralOpcode.Constant, [], input, value,
                        ConstantBits(value.ConstantValue.Value!, input), null, null);
                    match = emit(BehavioralOpcode.Equal, [selector, constant], boolean, value, null, null, null);
                }
                else throw new BehavioralExpressionRefusalException("Unsupported scalar case label.");
                test = test is null ? match :
                    emit(BehavioralOpcode.BitwiseOr, [test, match], boolean, origin, null, null, null);
            }
            LoweredArm Segment(OwnedScalarExpressions.PartialArm segment, BehavioralScalarExpressionLowerer start,
                bool captureContinuation)
            {
                if (lowerArm is not null) return lowerArm(segment, start, captureContinuation);
                if (segment.Exits.Count != 0)
                    throw new BehavioralExpressionRefusalException("Switch return requires a result continuation.");
                var frame = start.ForkAndApply(segment.Tail, owner, out var bindings);
                return new(frame, bindings, [], null);
            }

            LoweredSection LowerBody(OwnedScalarExpressions.SectionBody sectionBody,
                BehavioralScalarExpressionLowerer start, string? incomingGate, IOperation breakSource)
            {
                var current = start;
                string? active = incomingGate;
                List<LoweredBreak> breaks = [];
                List<Func<string?, string?, string>> resolutions = [];
                foreach (OwnedScalarExpressions.SectionPoint point in sectionBody.Breaks)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? before = active;
                    bool capture = sectionBody.Breaks.Count != 0 || sectionBody.EndsInBreak;
                    var prefix = Segment(point.Prefix, current, capture);
                    string? reachable = BooleanAnd(active, prefix.ContinuesWhen, point.Source);
                    if (point is OwnedScalarExpressions.NestedSwitchPoint innerSwitch)
                    {
                        current = prefix.Frame.ForkAndApply([], owner, out _);
                        var inner = current.PrepareNestedSwitch(innerSwitch.Plan, owner, lowerArm, captureContinuation: true);
                        active = BooleanAnd(reachable, inner.ContinuesWhen, innerSwitch.Selection);
                        resolutions.Add((shared, next) =>
                        {
                            string selected = Resume(prefix.Exits, inner.Resolve(next));
                            return before is null || next is null ? selected : Select(before, selected,
                                next, returnType, innerSwitch.Selection);
                        });
                        continue;
                    }
                    if (point is OwnedScalarExpressions.ScopedSectionPoint scoped)
                    {
                        var child = LowerBody(scoped.Body, prefix.Frame.ForkAndApply([], owner, out _), reachable, scoped.Block);
                        breaks.AddRange(child.Breaks);
                        active = child.ContinuesWhen;
                        current = prefix.Frame.ForkAndApply([], owner, out var outerValues);
                        if (scoped.Body.CanContinue && prefix.Frame.declaredLocals is { } outerDeclarations)
                        {
                            foreach (var (symbol, childValue) in child.Values)
                                if (outerDeclarations.Contains(symbol)) outerValues[symbol] = childValue;
                        }
                        resolutions.Add((shared, next) =>
                        {
                            string selected = Resume(prefix.Exits, child.Resolve(shared, next));
                            return before is null || next is null ? selected : Select(before, selected,
                                next, returnType, scoped.Block);
                        });
                        continue;
                    }
                    if (point is not (OwnedScalarExpressions.BreakPoint or OwnedScalarExpressions.NestedBreakPoint))
                        throw new BehavioralExpressionRefusalException("Unsupported switch section point.");
                    var guard = point.Source as IConditionalOperation ??
                        throw new BehavioralExpressionRefusalException("Expected a conditional switch section point.");
                    string condition = prefix.Frame.Lower(guard.Condition);
                    if (point is OwnedScalarExpressions.BreakPoint direct)
                    {
                        string breakCondition = direct.OnTrue ? condition : BooleanNot(condition, guard);
                        string? effectiveBreak = BooleanAnd(reachable, breakCondition, guard);
                        prefix.Frame.ForkAndApply(direct.Taken, owner, out var taken);
                        breaks.Add(new(guard, effectiveBreak, taken));
                        string keepCondition = direct.OnTrue ? BooleanNot(condition, guard) : condition;
                        active = BooleanAnd(reachable, keepCondition, guard);
                        current = prefix.Frame.ForkAndApply(direct.Continuing, owner, out _);
                        resolutions.Add((shared, next) =>
                        {
                            string selected = Select(BooleanValue(effectiveBreak, guard),
                                shared ?? throw new BehavioralExpressionRefusalException("Break lacks a switch continuation."),
                                next ?? throw new BehavioralExpressionRefusalException("Break guard lacks a continuing result."),
                                returnType, guard);
                            selected = Resume(prefix.Exits, selected);
                            return before is null || next is null ? selected : Select(BooleanValue(before, guard), selected,
                                next, returnType, guard);
                        });
                        continue;
                    }
                    if (point is not OwnedScalarExpressions.NestedBreakPoint nested)
                        throw new BehavioralExpressionRefusalException("Unsupported switch section point.");
                    string yesGate = BooleanValue(BooleanAnd(reachable, condition, guard), guard);
                    string noGate = BooleanValue(BooleanAnd(reachable, BooleanNot(condition, guard), guard), guard);
                    var yes = LowerBody(nested.Yes, prefix.Frame.ForkAndApply([], owner, out _), yesGate, nested.Guard);
                    var no = LowerBody(nested.No, prefix.Frame.ForkAndApply([], owner, out _), noGate, nested.Guard);
                    breaks.AddRange(yes.Breaks);
                    breaks.AddRange(no.Breaks);
                    bool yesContinues = nested.Yes.CanContinue;
                    bool noContinues = nested.No.CanContinue;
                    active = yesContinues && noContinues
                        ? BooleanOr(yes.ContinuesWhen, no.ContinuesWhen, nested.Guard)
                        : yesContinues ? yes.ContinuesWhen
                        : noContinues ? no.ContinuesWhen
                        : BooleanConstant(false, nested.Guard);
                    current = prefix.Frame.ForkAndApply([], owner, out var values);
                    IEnumerable<ILocalSymbol> joinSymbols = values.Keys.Concat(yes.Values.Keys)
                        .Concat(no.Values.Keys).Distinct<ILocalSymbol>(SymbolEqualityComparer.Default);
                    foreach (ILocalSymbol symbol in joinSymbols.ToArray())
                    {
                        if (prefix.Frame.declaredLocals?.Contains(symbol) != true) continue;
                        string? onTrue = null, onFalse = null;
                        bool hasTrue = yesContinues && yes.Values.TryGetValue(symbol, out onTrue);
                        bool hasFalse = noContinues && no.Values.TryGetValue(symbol, out onFalse);
                        if (yesContinues && noContinues)
                        {
                            if (hasTrue != hasFalse) continue;
                            if (!hasTrue) continue;
                            values[symbol] = onTrue == onFalse ? onTrue! :
                                RoslynBehavioralScalarBuilder.ScalarType(symbol.Type) is { } scalar
                                    ? Select(condition, onTrue!, onFalse!, scalar, nested.Guard)
                                    : throw new BehavioralExpressionRefusalException("Unsupported nested switch local type.");
                        }
                        else if (yesContinues && hasTrue) values[symbol] = onTrue!;
                        else if (noContinues && hasFalse) values[symbol] = onFalse!;
                    }
                    resolutions.Add((shared, next) =>
                    {
                        string onTrue = yes.Resolve(shared, next);
                        string onFalse = no.Resolve(shared, next);
                        string selected = Select(condition, onTrue, onFalse, returnType, nested.Guard);
                        selected = Resume(prefix.Exits, selected);
                        return before is null || next is null ? selected : Select(BooleanValue(before, nested.Guard), selected,
                            next, returnType, nested.Guard);
                    });
                }

                bool captureTail = captureSwitchContinuation || sectionBody.Breaks.Count != 0 || sectionBody.EndsInBreak;
                string? beforeTail = active;
                var path = Segment(sectionBody.Tail, current, captureTail);
                string? reachableTail = BooleanAnd(active, path.ContinuesWhen, breakSource);
                if (sectionBody.EndsInBreak)
                    breaks.Add(new(breakSource, reachableTail, path.Values));
                string? returned = sectionBody.ReturnedValue is { } value ? path.Frame.Lower(value) : null;

                string Resolve(string? shared, string? continuation)
                {
                    string? selected = returned ?? (sectionBody.EndsInBreak ? shared : continuation);
                    if (path.Exits.Count != 0)
                        selected = Resume(path.Exits, selected ?? throw new BehavioralExpressionRefusalException(
                            "Partial return lacks a continuation."));
                    if (beforeTail is not null && continuation is not null && selected is not null)
                        selected = Select(BooleanValue(beforeTail, breakSource), selected, continuation,
                            returnType, breakSource);
                    for (int i = resolutions.Count - 1; i >= 0; i--)
                        selected = resolutions[i](shared, selected);
                    return selected ?? throw new BehavioralExpressionRefusalException("Switch path lacks a return or continuation.");
                }

                string? continues = sectionBody.EndsInBreak || returned is not null
                    ? BooleanConstant(false, breakSource) : reachableTail;
                return new(path.Frame, path.Values, continues, breaks, Resolve);
            }

            LoweredSection lowered = LowerBody(body, this, null, section.Exit);
            string? returned = section.Exit is IReturnOperation { ReturnedValue: { } valueToReturn }
                ? lowered.Frame.Lower(valueToReturn) : null;
            if (section.Exit is IBranchOperation)
                lowered.Breaks.Add(new(section.Exit, lowered.ContinuesWhen, lowered.Values));
            var result = new SectionResult(returned, lowered.Breaks,
                (shared, continuation) => lowered.Resolve(shared, returned ?? continuation));
            // A section can own both a source-ordered case and the unmatched default edge.
            if (section.HasDefault) defaultResult = result;
            if (test is not null) cases.Add((test, result));
            if (result.Breaks.Count == 0) continue;
            Dictionary<ILocalSymbol, string> values = new(locals, SymbolEqualityComparer.Default);
            foreach (ILocalSymbol symbol in result.Breaks[0].Values.Keys.ToArray())
            {
                if (declaredLocals?.Contains(symbol) != true) continue;
                if (result.Breaks.Any(point => !point.Values.ContainsKey(symbol))) continue;
                string selected = result.Breaks[^1].Values[symbol];
                for (int i = result.Breaks.Count - 2; i >= 0; i--)
                {
                    var point = result.Breaks[i];
                    if (point.Test is null)
                    {
                        selected = point.Values[symbol];
                        continue;
                    }
                    if (RoslynBehavioralScalarBuilder.ScalarType(symbol.Type) is not { } scalar ||
                        !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select,
                            [boolean, scalar, scalar], scalar))
                        throw new BehavioralExpressionRefusalException("Invalid conditional break value type.");
                    selected = Select(point.Test, point.Values[symbol], selected, scalar, point.Source);
                }
                values[symbol] = selected;
            }
            if (section.HasDefault) fallback = values;
            if (test is not null) arms.Add((test, values));
        }
        static string Resume(List<Func<string, string>> exits, string shared)
        {
            for (int i = exits.Count - 1; i >= 0; i--) shared = exits[i](shared);
            return shared;
        }
        if (defaultResult is { Breaks.Count: 0 })
        {
            // No unmatched edge reaches the suffix. Seed the merge with a real break path.
            if (arms.Count == 0) return (cases, defaultResult);
            fallback = arms[^1].Values;
            arms.RemoveAt(arms.Count - 1);
        }
        // Iterate frame insertion order. Private section symbols never cross the join.
        foreach (var (symbol, initial) in fallback)
        {
            if (declaredLocals?.Contains(symbol) != true || arms.Any(a => !a.Values.ContainsKey(symbol))) continue;
            if (RoslynBehavioralScalarBuilder.ScalarType(symbol.Type) is not { } type ||
                !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select, [boolean, type, type], type))
                throw new BehavioralExpressionRefusalException("Unsupported switch local type.");
            string merged = initial;
            // Match the result chain's first-match priority even for overlapping ranges.
            for (int i = arms.Count - 1; i >= 0; i--)
            {
                string value = arms[i].Values[symbol];
                if (value != merged)
                    merged = emit(BehavioralOpcode.Select, [arms[i].Test, value, merged], type, selection, null, null, null);
            }
            locals[symbol] = merged;
        }
        return (cases, defaultResult);
    }

    internal void LowerLocalChoice(IConditionalOperation branch, IMethodSymbol owner)
    {
        int remaining = OwnedScalarExpressions.MaxLocalSteps;
        var choice = OwnedScalarExpressions.PlanChoice(branch, owner, ref remaining) ??
            throw new BehavioralExpressionRefusalException("Expected pure local branches within depth and step limits.");
        LowerLocalChoice(choice, owner);
    }

    private void LowerLocalChoice(OwnedScalarExpressions.LocalChoice choice, IMethodSymbol owner)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var branch = choice.Branch;
        if (declaredLocals is not { } incomingDeclarations ||
            choice.Targets.Any(local => !incomingDeclarations.Contains(local)) ||
            RoslynBehavioralScalarBuilder.ScalarType(branch.Condition.Type) is not { } selector)
            throw new BehavioralExpressionRefusalException("Expected bounded pure updates to declared scalar locals.");
        string condition = Lower(branch.Condition);
        // Both arms start from the same incoming frame. Each sees its own preceding writes.
        ForkAndApply(choice.Yes, owner, out var left);
        ForkAndApply(choice.No, owner, out var right);
        foreach (var local in choice.Targets)
        {
            if (!left.TryGetValue(local, out var onTrue) || !right.TryGetValue(local, out var onFalse))
            {
                // A later simple assignment can initialize this local on all paths.
                // Until then a read must fail through the ordinary missing-value check.
                locals.Remove(local);
                continue;
            }
            if (RoslynBehavioralScalarBuilder.ScalarType(local.Type) is not { } type ||
                !BehavioralScalarOperationRules.HasValidSignature(BehavioralOpcode.Select, [selector, type, type], type))
                throw new BehavioralExpressionRefusalException("Unsupported conditional local type.");
            locals[local] = emit(BehavioralOpcode.Select, [condition, onTrue, onFalse], type, branch, null, null, null);
        }
    }

    private BehavioralScalarExpressionLowerer ForkAndApply(IReadOnlyList<OwnedScalarExpressions.LocalStep> updates,
        IMethodSymbol owner, out Dictionary<ILocalSymbol, string> values)
    {
        values = new(locals, SymbolEqualityComparer.Default);
        var arm = new BehavioralScalarExpressionLowerer(emit, values, arguments, cancellationToken,
            ownedExpressions: ownedExpressions, expansionDepth: expansionDepth,
            activeMethods: activeMethods, chargeExpansion: chargeExpansion, constantTables: Tables,
            emitRom: emitRom, sourceScalarBody: sourceScalarBody, boundedZeroArrays: BoundedZeroArrays,
            sourceModel: sourceModel, boundedRectangularArrays: BoundedRectangularArrays);
        if (declaredLocals is not null)
            arm.declaredLocals = new(declaredLocals, SymbolEqualityComparer.Default);
        foreach (var step in updates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (step.Scope is { } scope)
            {
                var outerDeclared = arm.declaredLocals;
                arm.ForkAndApply(scope, owner, out var childValues);
                if (outerDeclared is not null)
                    foreach (var (symbol, value) in childValues)
                        if (outerDeclared.Contains(symbol)) values[symbol] = value;
                continue;
            }
            if (step.Nested is { } nested) arm.LowerLocalChoice(nested, owner);
            else if (step.Switch is { } selection) arm.LowerLocalSwitch(selection, owner);
            else if (step.Operation is IVariableDeclarationGroupOperation group)
            {
                foreach (var variable in group.Declarations[0].Declarators)
                    arm.DeclareLocal(variable, owner);
            }
            else arm.LowerLocalUpdate(step.Operation);
        }
        return arm;
    }

    internal void LowerLocalScope(IBlockOperation block, IMethodSymbol owner)
    {
        int remaining = OwnedScalarExpressions.MaxLocalSteps;
        HashSet<ILocalSymbol> declared = declaredLocals is null
            ? new(SymbolEqualityComparer.Default)
            : new(declaredLocals, SymbolEqualityComparer.Default);
        if (OwnedScalarExpressions.PlanLocalScope(block, owner, declared, ref remaining) is not { } scope)
            throw new BehavioralExpressionRefusalException("Expected a bounded lexical scope of scalar local updates.");
        ForkAndApply(scope, owner, out var childValues);
        foreach (var (symbol, value) in childValues)
            if (declaredLocals?.Contains(symbol) == true) locals[symbol] = value;
    }

    internal void LowerLocalUpdate(IOperation operation)
    {
        var target = OwnedScalarExpressions.UpdateTarget(operation, out bool checkedRangeProof);
        if (target is null || target.Local.RefKind != RefKind.None || target.Local.IsConst ||
            !SymbolEqualityComparer.Default.Equals(target.Type, target.Local.Type) ||
            declaredLocals?.Contains(target.Local) != true)
            throw new BehavioralExpressionRefusalException("Expected an update of a declared by-value local.");
        if (operation is ISimpleAssignmentOperation set)
        {
            // First assignment has no previous SSA value. Evaluate before binding.
            string replacement = Lower(set.Value);
            locals[target.Local] = replacement;
            return;
        }
        if (!locals.TryGetValue(target.Local, out var previous))
            throw new BehavioralExpressionRefusalException("Local update reads a value before its first assignment.");
        switch (operation)
        {
            case IIncrementOrDecrementOperation increment:
                LowerLocalIncrement(increment, checkedRangeProof);
                return;
            case ICompoundAssignmentOperation unsignedPowerOfTwo
                when SupportsUnsignedPowerOfTwoCompoundDivision(unsignedPowerOfTwo):
                LowerLocalUnsignedPowerOfTwoCompoundDivision(unsignedPowerOfTwo);
                return;
            case ICompoundAssignmentOperation signedPowerOfTwo
                when SupportsSignedPowerOfTwoCompoundDivision(signedPowerOfTwo, checkedRangeProof):
                LowerLocalSignedPowerOfTwoCompoundDivision(signedPowerOfTwo, checkedRangeProof);
                return;
            case ICompoundAssignmentOperation shift when SupportsCompoundShift(shift, checkedRangeProof):
                LowerLocalShift(shift, checkedRangeProof);
                return;
            case ICompoundAssignmentOperation safe when SupportsSafeConstantCompoundDivisionOrRemainder(safe):
                LowerLocalSafeConstantCompoundDivisionOrRemainder(safe);
                return;
            case ICompoundAssignmentOperation checkedSafe when SupportsSafeCheckedCompoundArithmeticIdentity(checkedSafe):
                LowerLocalSafeCheckedCompoundArithmeticIdentity(checkedSafe);
                return;
            case ICompoundAssignmentOperation checkedDivision when SupportsSafeCheckedConstantCompoundDivisionOrRemainder(checkedDivision):
                LowerLocalSafeCheckedConstantCompoundDivisionOrRemainder(checkedDivision);
                return;
            case ICompoundAssignmentOperation narrow when SupportsNarrowCompoundAssignment(narrow, checkedRangeProof):
                LowerLocalNarrowCompoundAssignment(narrow, checkedRangeProof);
                return;
            case ICompoundAssignmentOperation compound when
                RoslynBehavioralScalarBuilder.ScalarType(target.Type) is { } type &&
                (!compound.IsChecked || checkedRangeProof || RoslynScalarOperationFacts.IsSafeCheckedBooleanCompoundBitwise(compound) ||
                    RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(compound)) &&
                BehavioralScalarOperationRules.TryGetBinaryOpcode(compound.OperatorKind, out var opcode) &&
                BehavioralScalarOperationRules.HasValidSignature(opcode, [type, type], type):
                string right = Lower(compound.Value);
                locals[target.Local] = emit(opcode, [previous, right], type, compound, null, null, null);
                return;
            default:
                throw new BehavioralExpressionRefusalException("Unsupported scalar local update.");
        }
    }

    internal void LowerLocalIncrement(IIncrementOrDecrementOperation increment, bool hasCheckedRangeProof = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (increment.OperatorMethod is not null || (increment.IsChecked && !hasCheckedRangeProof) || increment.IsLifted ||
            increment.Kind is not (OperationKind.Increment or OperationKind.Decrement) ||
            increment.Target is not ILocalReferenceOperation target ||
            target.Local.RefKind != RefKind.None || target.Local.IsConst ||
            increment.Type is null || target.Type is null ||
            !SymbolEqualityComparer.Default.Equals(increment.Type, target.Type) ||
            !SymbolEqualityComparer.Default.Equals(target.Local.Type, target.Type) ||
            RoslynBehavioralScalarBuilder.ScalarType(target.Type) is not { IsBoolean: false } type ||
            !locals.TryGetValue(target.Local, out string? current))
            throw new BehavioralExpressionRefusalException(
                "Increment or decrement requires an initialized by-value integer local and a built-in operator.");
        if (increment.IsChecked && !hasCheckedRangeProof)
            throw new BehavioralExpressionRefusalException(
                "Checked increment or decrement requires an incoming range proof for the stored result.");

        BehavioralOpcode opcode = increment.Kind == OperationKind.Increment
            ? BehavioralOpcode.Add : BehavioralOpcode.Subtract;
        if (!BehavioralScalarOperationRules.HasValidSignature(opcode, [type, type], type))
            throw new BehavioralExpressionRefusalException(
                "Increment or decrement has no defined wrapping scalar operation.");
        string one = emit(BehavioralOpcode.Constant, [], type, increment,
            BigInteger.One, null, null);
        string updated = emit(opcode, [current, one], type, increment,
            null, null, null);
        locals[target.Local] = updated;
    }

    internal string LowerCheckedReturnIncrement(IIncrementOrDecrementOperation increment)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!increment.IsChecked || increment.Target is not ILocalReferenceOperation target ||
            !locals.TryGetValue(target.Local, out string? previous))
            throw new BehavioralExpressionRefusalException(
                "A checked increment expression result requires an initialized local and a checked operation.");

        // The caller supplies the range proof after CFG/preflight analysis. Keep
        // the existing local lowering as the single source of scalar validation
        // and update semantics, then select the expression value by C# form.
        LowerLocalIncrement(increment, hasCheckedRangeProof: true);
        return increment.IsPostfix ? previous : locals[target.Local];
    }

    private string LowerConstantLookup(IArrayElementReferenceOperation read, BehavioralScalarType type)
    {
        if (OwnedConstantLookup.TryJaggedRead(read, Tables, cancellationToken, out var rows,
                out int firstAddress, out int lastAddress, sourceModel))
            return LowerJagged(read, type, rows, firstAddress, lastAddress);
        if (OwnedConstantLookup.Unwrap(read.ArrayReference) is IArrayElementReferenceOperation)
            throw new BehavioralExpressionRefusalException(
                "A jagged lookup needs fresh nonempty scalar rows, at most 256 words and a safe column for every selected row.");
        if (!OwnedConstantLookup.TryBind(read, Tables, out var dimensions, out var entries,
                out int minimumIndex, out int maximumIndex,
                cancellationToken, sourceModel))
            throw new BehavioralExpressionRefusalException(
                "A constant lookup requires an immutable scalar array of rank 1 to 4, at most 256 elements and an in-range index on every axis.");

        string Constant(IOperation entry) => emit(BehavioralOpcode.Constant, [], type, entry,
            ConstantBits(entry.ConstantValue.Value!, type), null, null);

        // Even a single reachable cell or zero-filled table must evaluate
        // every dynamic coordinate exactly once in source order.
        if (entries.Count == 0 || minimumIndex == maximumIndex)
        {
            foreach (var coordinate in read.Indices)
                if (!OwnedConstantLookup.IntegerConstant(coordinate, out _)) Lower(coordinate);
            return entries.Count == 0
                ? emit(BehavioralOpcode.Constant, [], type, read, BigInteger.Zero, null, null)
                : Constant(entries[minimumIndex]);
        }
        IOperation index = dimensions.Length == 1 ? read.Indices[0] : read;
        BehavioralScalarType addressType;
        string address;
        if (dimensions.Length == 1)
        {
            addressType = RoslynBehavioralScalarBuilder.ScalarType(index.Type)
                ?? throw new BehavioralExpressionRefusalException("Unsupported lookup index type.");
            address = Lower(index);
        }
        else
        {
            // Each coordinate was proved nonnegative and below its extent.
            // Every row-major prefix therefore fits in [0,255] as well.
            addressType = new("int", 32, true, false);
            address = LowerCoordinate(read.Indices[0], addressType);
            for (int axis = 1; axis < dimensions.Length; axis++)
            {
                var coordinate = read.Indices[axis];
                string next = LowerCoordinate(coordinate, addressType);
                string extent = emit(BehavioralOpcode.Constant, [], addressType, coordinate, dimensions[axis], null, null);
                string row = emit(BehavioralOpcode.Multiply, [address, extent], addressType, read, null, null, null);
                address = emit(BehavioralOpcode.Add, [row, next], addressType, read, null, null, null);
            }
        }
        return EmitLookup(address, addressType, index, type, read, minimumIndex, maximumIndex,
            i => ConstantBits(entries[i].ConstantValue.Value!, type), i => entries[i]);
    }

    private string LowerRowProperty(IOperation property,
        OwnedConstantLookup.JaggedRows rows, BehavioralScalarType type)
    {
        // The bounded selector remains Int32 even when the projected length is Int64.
        BehavioralScalarType addressType = new("int", 32, true, false);
        string row = LowerCoordinate(rows.Index, addressType);
        int minimum = OwnedConstantLookup.RowValue(property, rows.MinimumLength);
        if (minimum == OwnedConstantLookup.RowValue(property, rows.MaximumLength))
            return emit(BehavioralOpcode.Constant, [], type, property, minimum, null, null);
        return EmitLookup(row, addressType, rows.Index, type, property, rows.First, rows.Last,
            i => OwnedConstantLookup.RowValue(property, rows.Lengths[i]), _ => property);
    }

    private string LowerJagged(IArrayElementReferenceOperation read, BehavioralScalarType type,
        OwnedConstantLookup.JaggedRows rows, int first, int last)
    {
        BehavioralScalarType addressType = new("int", 32, true, false);
        BigInteger Word(int i) => rows.Entries[i] is { } entry
            ? ConstantBits(entry.ConstantValue.Value!, type) : BigInteger.Zero;
        BigInteger initial = Word(first);
        if (Enumerable.Range(first, last - first + 1).All(i => Word(i) == initial))
        {
            if (!OwnedConstantLookup.IntegerConstant(rows.Index, out _)) Lower(rows.Index);
            if (!OwnedConstantLookup.IntegerConstant(read.Indices[0], out _)) Lower(read.Indices[0]);
            return emit(BehavioralOpcode.Constant, [], type, read, initial, null, null);
        }
        string row = LowerCoordinate(rows.Index, addressType);
        // Uniform prefix strides need no second ROM. The last row's length
        // cannot affect its start, even when it differs from the prefix.
        string start;
        if (rows.First != rows.Last && rows.Lengths.Take(rows.Last).All(n => n == rows.Lengths[0]))
        {
            int stride = rows.Lengths[0];
            start = row;
            if (stride != 1)
            {
                bool shift = BitOperations.IsPow2(stride);
                string scale = emit(BehavioralOpcode.Constant, [], addressType, rows.Index,
                    shift ? BitOperations.Log2((uint)stride) : stride, null, null);
                start = emit(shift ? BehavioralOpcode.ShiftLeft : BehavioralOpcode.Multiply,
                    [row, scale], addressType, read.ArrayReference, null, null, null);
            }
        }
        else
        {
            int[] offsets = new int[rows.Last + 1];
            for (int i = 1; i < offsets.Length; i++)
                offsets[i] = offsets[i - 1] + rows.Lengths[i - 1];
            start = EmitLookup(row, addressType, rows.Index, addressType, read.ArrayReference,
                rows.First, rows.Last, i => offsets[i], _ => rows.Index);
        }
        string column = LowerCoordinate(read.Indices[0], addressType);
        string address = emit(BehavioralOpcode.Add, [start, column], addressType, read, null, null, null);
        return EmitLookup(address, addressType, read, type, read, first, last, Word, i => rows.Entries[i] ?? read);
    }

    private string EmitLookup(string address, BehavioralScalarType addressType, IOperation index,
        BehavioralScalarType type, IOperation read, int minimumIndex, int maximumIndex,
        Func<int, BigInteger> bits, Func<int, IOperation> origin)
    {
        if (emitRom is not null && minimumIndex != maximumIndex)
            return emitRom(address, type, read, Enumerable.Range(0, maximumIndex + 1).Select(bits).ToImmutableArray());
        string Build(int first, int last)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (first == last) return emit(BehavioralOpcode.Constant, [], type, origin(first), bits(first), null, null);
            int split = first + (last - first + 1) / 2;
            string pivot = emit(BehavioralOpcode.Constant, [], addressType, index, split, null, null);
            string condition = emit(BehavioralOpcode.LessThan, [address, pivot], BooleanType,
                index, null, null, null);
            return emit(BehavioralOpcode.Select, [condition, Build(first, split - 1), Build(split, last)],
                type, read, null, null, null);
        }
        return Build(minimumIndex, maximumIndex);
    }

    private string LowerCoordinate(IOperation coordinate, BehavioralScalarType target)
    {
        if (RoslynBehavioralScalarBuilder.ScalarType(coordinate.Type) is not { IsBoolean: false } source)
            throw new BehavioralExpressionRefusalException("A table lookup requires integral coordinates.");
        if (OwnedConstantLookup.IntegerConstant(coordinate, out var literal))
            return emit(BehavioralOpcode.Constant, [], target, coordinate, literal, null, null);
        string value = Lower(coordinate);
        if (source == target) return value;
        if (!BehavioralScalarOperationRules.TryGetConversionKind(source, target, out var conversion))
            throw new BehavioralExpressionRefusalException("Unsupported table coordinate conversion.");
        return emit(BehavioralOpcode.Convert, [value], target, coordinate, null, null, conversion);
    }

    private string LowerOwnedPureHelper(IInvocationOperation invocation)
    {
        // A newly created static method group can be invoked in the same expression
        // without storing a delegate or extending its lifetime. Resolve the exact
        // method symbol, then lower its scalar body through the ordinary helper path.
        if (ImmediateStaticDelegate.TryResolve(invocation, out IMethodSymbol target, sourceModel) ||
            ImmediateStaticDelegate.TryResolveCaptured(invocation, delegateReceivers, out target))
            return LowerOwnedCall(target, invocation.Arguments, invocation.Type, sameStateReceiver: false,
                delegateInvoke: invocation.TargetMethod);

        if (invocation.TargetMethod.MethodKind == MethodKind.LocalFunction &&
            !ImmediateStaticDelegate.TryResolveDirectLocal(invocation, out _, sourceModel))
            throw new BehavioralExpressionRefusalException("A local helper requires an exact capture-free static target.");

        return LowerOwnedCall(invocation.TargetMethod, invocation.Arguments, invocation.Type,
            invocation.Instance is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance }
            && expansionDepth > 0);
    }

    private string LowerOwnedCall(IMethodSymbol method, ImmutableArray<IArgumentOperation> actuals,
        ITypeSymbol? resultType, bool sameStateReceiver, IOperation? getterSite = null,
        IMethodSymbol? delegateInvoke = null)
    {
        if (ownedExpressions is null || expansionDepth >= MaxOwnedHelperDepth ||
            !method.IsStatic && (!sameStateReceiver || stateValues is null) ||
            method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.ReturnsVoid || method.Parameters.Length != actuals.Length ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            activeMethods?.Contains(method) == true)
            throw new BehavioralExpressionRefusalException("Call target is outside the exact owned bounded pure-helper closure.");

        if (!ownedExpressions.TryGetValue(method, out IOperation? expression) || chargeExpansion is null)
            throw new BehavioralExpressionRefusalException("Call target has no exact owned helper expression.");
        chargeExpansion();

        IOperation?[] argumentValues = new IOperation?[method.Parameters.Length];
        bool allowLiteralDefaults = delegateInvoke is not null || method.MethodKind == MethodKind.LocalFunction;
        var orderedArguments = actuals.OrderBy(argument => argument.ArgumentKind != ArgumentKind.Explicit)
            .ThenBy(argument => argument.Syntax.SpanStart).ToArray();
        foreach (IArgumentOperation argument in orderedArguments)
        {
            int ordinal = argument.Parameter?.Ordinal ?? -1;
            IParameterSymbol? invocationParameter = delegateInvoke is null ||
                (uint)ordinal >= (uint)delegateInvoke.Parameters.Length
                ? null : delegateInvoke.Parameters[ordinal];
            IParameterSymbol? expectedParameter = (uint)ordinal < (uint)method.Parameters.Length
                ? method.Parameters[ordinal] : null;
            bool exactParameter = delegateInvoke is null
                ? expectedParameter is not null &&
                  SymbolEqualityComparer.Default.Equals(argument.Parameter, expectedParameter)
                : invocationParameter is not null && expectedParameter is not null &&
                  SymbolEqualityComparer.Default.Equals(argument.Parameter, invocationParameter) &&
                  SymbolEqualityComparer.Default.Equals(invocationParameter.Type, expectedParameter.Type);
            if ((argument.ArgumentKind != ArgumentKind.Explicit &&
                 (!allowLiteralDefaults || !ImmediateStaticDelegate.IsLiteralDefaultArgument(argument))) ||
                !exactParameter ||
                argumentValues[ordinal] is not null || argument.Parameter!.RefKind != RefKind.None)
                throw new BehavioralExpressionRefusalException("Helper arguments must bind exactly once to ordinary value parameters.");
            argumentValues[ordinal] = argument.Value;
        }
        if (argumentValues.Any(argument => argument is null))
            throw new BehavioralExpressionRefusalException("A helper parameter has no bound argument.");

        // Evaluate in source argument order, then bind the converted values by exact parameter ordinal.
        Dictionary<IParameterSymbol, string> bound = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
        foreach (IArgumentOperation argument in orderedArguments)
        {
            IParameterSymbol parameter = method.Parameters[argument.Parameter!.Ordinal];
            string value = Lower(argument.Value);
            if (argument.Value.Type is null || RoslynBehavioralScalarBuilder.ScalarType(argument.Value.Type) !=
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) ||
                delegateInvoke is not null && !SymbolEqualityComparer.Default.Equals(argument.Value.Type,
                    delegateInvoke.Parameters[argument.Parameter.Ordinal].Type))
                throw new BehavioralExpressionRefusalException("Helper argument conversion does not match the declared scalar parameter type.");
            bound.Add(parameter, value);
        }

        if (expression is null || expression is IBlockOperation &&
            !ReferenceEquals(OwnedScalarExpressions.SubstitutionBody(expression, method, cancellationToken), expression))
            throw new BehavioralExpressionRefusalException("Unsupported helper block or local initializer.");
        if ((expression is not IBlockOperation &&
             !SymbolEqualityComparer.Default.Equals(expression.Type, method.ReturnType)) ||
            RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is not { } returnType ||
            returnType != RoslynBehavioralScalarBuilder.ScalarType(resultType))
            throw new BehavioralExpressionRefusalException("Owned helper result type differs from the call.");

        HashSet<IMethodSymbol> active = activeMethods ?? new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        active.Add(method);
        try
        {
            // A helper can only see its own formals. Capture IDs are local to the caller's CFG.
            Dictionary<ILocalSymbol, string> frame = new(SymbolEqualityComparer.Default);
            BehavioralScalarExpressionLowerer nested = new BehavioralScalarExpressionLowerer(emit, frame,
                bound, cancellationToken, null, ownedExpressions, expansionDepth + 1, active, chargeExpansion,
                // Getter analysis proves a single field read on this. Resolve it at the caller's site.
                stateValues: method.IsStatic ? null : getterSite is null ? stateValues : _ => stateValues!(getterSite),
                emitRom: emitRom);
            if (expression is IBlockOperation block)
            {
                for (int i = 0; i < block.Operations.Length - 1; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (block.Operations[i] is ISwitchOperation selection)
                    {
                        if (OwnedScalarExpressions.HasSwitchReturn(selection))
                            return nested.LowerReturnChoice(block, i, method);
                        nested.LowerLocalSwitch(selection, method);
                        continue;
                    }
                    if (block.Operations[i] is IConditionalOperation branch)
                    {
                        if (OwnedScalarExpressions.IsReturnGuard(branch))
                            return nested.LowerReturnChoice(block, i, method);
                        nested.LowerLocalChoice(branch, method);
                        continue;
                    }
                    if (block.Operations[i] is IBlockOperation scope)
                    {
                        if (OwnedScalarExpressions.IsScopedReturnGuard(scope))
                            return nested.LowerReturnChoice(block, i, method);
                        nested.LowerLocalScope(scope, method);
                        continue;
                    }
                    if (block.Operations[i] is IExpressionStatementOperation statement)
                    {
                        nested.LowerLocalUpdate(statement.Operation);
                        continue;
                    }
                    var group = (IVariableDeclarationGroupOperation)block.Operations[i];
                    foreach (var variable in group.Declarations[0].Declarators)
                        nested.DeclareLocal(variable, method);
                }
                return block.Operations[^1] switch
                {
                    IReturnOperation { ReturnedValue: { } value } => nested.Lower(value),
                    IConditionalOperation or ISwitchOperation or IBlockOperation =>
                        nested.LowerReturnChoice(block, block.Operations.Length - 1, method),
                    _ => throw new BehavioralExpressionRefusalException("Missing terminal helper return.")
                };
            }
            return nested.Lower(expression);
        }
        finally
        {
            active.Remove(method);
        }
    }

    internal static bool ConditionalArmsMatch(IConditionalOperation conditional)
    {
        ITypeSymbol? trueType = conditional.WhenTrue?.Type;
        ITypeSymbol? falseType = conditional.WhenFalse?.Type;
        ITypeSymbol? resultType = conditional.Type;
        return trueType is not null && falseType is not null && resultType is not null &&
            SymbolEqualityComparer.Default.Equals(trueType, falseType) &&
            SymbolEqualityComparer.Default.Equals(trueType, resultType);
    }

    private static BigInteger ConstantBits(object value, BehavioralScalarType type)
    {
        BigInteger number = value switch
        {
            bool boolean => boolean ? BigInteger.One : BigInteger.Zero,
            char character => character,
            sbyte n => n, byte n => n, short n => n, ushort n => n,
            int n => n, uint n => n, long n => n, ulong n => n,
            _ => throw new BehavioralExpressionRefusalException("Unsupported constant representation.")
        };
        return number & ((BigInteger.One << type.Width) - BigInteger.One);
    }
}

internal sealed class BehavioralExpressionRefusalException(string message) : Exception(message);
