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
    Func<IArrayElementReferenceOperation, string>? loadMemory = null)
{
    private const int MaxOwnedHelperDepth = 8;

    public string Lower(IOperation operation)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (operation.Type is null || RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { } type)
            throw new BehavioralExpressionRefusalException("Only built-in scalar typed expressions are supported.");
        switch (operation)
        {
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
            case IFlowCaptureReferenceOperation captureReference:
                if (captures is null)
                    throw new BehavioralExpressionRefusalException(
                        $"Unsupported operation kind {operation.Kind}.");
                if (captureReference.IsInitialization)
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture initialization through an out argument is unsupported.");
                if (!captures.TryGetValue(captureReference.Id, out var captured))
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture reference is unavailable in the current CFG block state.");
                if (RoslynBehavioralScalarBuilder.ScalarType(captureReference.Type) != captured.Type)
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture reference type does not match its exact capture definition.");
                return captured.Value;
            case ILiteralOperation literal when literal.ConstantValue.HasValue:
                return emit(BehavioralOpcode.Constant, [], type, literal, ConstantBits(literal.ConstantValue.Value!, type), null, null);
            case IConversionOperation conversion when conversion.Conversion.IsIdentity &&
                SymbolEqualityComparer.Default.Equals(conversion.Operand.Type, conversion.Type):
                return emit(BehavioralOpcode.Copy, [Lower(conversion.Operand)], type, conversion, null, null, null);
            // Roslyn classifies implicit constant-expression conversions separately
            // from numeric conversions (for example the zero in ulongValue == 0).
            case IConversionOperation { IsImplicit: true, IsChecked: false, OperatorMethod: null,
                Conversion: { Exists: true, IsUserDefined: false, IsNumeric: false },
                ConstantValue: { HasValue: true, Value: { } converted },
                Operand: ILiteralOperation { Type.SpecialType: SpecialType.System_Int32 } } literalConversion
                when !type.IsBoolean:
                return emit(BehavioralOpcode.Constant, [], type, literalConversion,
                    ConstantBits(converted, type), null, null);
            case IConversionOperation conversion when BehavioralScalarOperationRules.TryGetBuiltInConversion(
                conversion, out _, out _, out BehavioralConversionKind kind):
            {
                return emit(BehavioralOpcode.Convert, [Lower(conversion.Operand)], type, conversion, null, null, kind);
            }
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
            case IBinaryOperation binary when binary.OperatorMethod is null && !binary.IsChecked:
            {
                if (!BehavioralScalarOperationRules.TryGetBinaryOpcode(binary.OperatorKind, out BehavioralOpcode opcode) ||
                    binary.LeftOperand.Type is null || binary.RightOperand.Type is null)
                    throw new BehavioralExpressionRefusalException("Unsupported binary operation, overload, or mixed-width operands.");
                BehavioralScalarType? left = RoslynBehavioralScalarBuilder.ScalarType(binary.LeftOperand.Type);
                BehavioralScalarType? right = RoslynBehavioralScalarBuilder.ScalarType(binary.RightOperand.Type);
                if (left is null || right is null ||
                    !BehavioralScalarOperationRules.HasValidSignature(opcode, [left, right], type))
                    throw new BehavioralExpressionRefusalException("Binary operation has no defined signature in the scalar semantic catalog.");
                return emit(opcode, [Lower(binary.LeftOperand), Lower(binary.RightOperand)], type, binary, null, null, null);
            }
            case IUnaryOperation unary when unary.OperatorMethod is null && !unary.IsChecked:
            {
                if (!BehavioralScalarOperationRules.TryGetUnaryOpcode(unary.OperatorKind, out BehavioralOpcode opcode) ||
                    unary.Operand.Type is null || RoslynBehavioralScalarBuilder.ScalarType(unary.Operand.Type) is not { } operandType ||
                    !BehavioralScalarOperationRules.HasValidSignature(opcode, [operandType], type))
                    throw new BehavioralExpressionRefusalException("Unsupported unary operation or overload.");
                return emit(opcode, [Lower(unary.Operand)], type, unary, null, null, null);
            }
            default:
                throw new BehavioralExpressionRefusalException($"Unsupported operation kind {operation.Kind}.");
        }
    }

    private string LowerConstantLookup(IArrayElementReferenceOperation read, BehavioralScalarType type)
    {
        if (!OwnedConstantLookup.TryBind(read, constantTables, out var index, out var entries, out int maximumIndex,
                cancellationToken) ||
            RoslynBehavioralScalarBuilder.ScalarType(index.Type) is not { } addressType)
            throw new BehavioralExpressionRefusalException(
                "A constant lookup requires a fresh or proven immutable scalar array and an in-range index.");

        string Constant(IOperation entry) => emit(BehavioralOpcode.Constant, [], type, entry,
            ConstantBits(entry.ConstantValue.Value!, type), null, null);

        if (OwnedConstantLookup.IntegerConstant(index, out var fixedIndex))
            return Constant(entries[(int)fixedIndex]);

        // Lower the address once. A balanced tree keeps the lookup depth logarithmic.
        string address = Lower(index);
        if (emitRom is not null)
            return emitRom(address, type, read, entries.Take(maximumIndex + 1).Select(entry =>
                ConstantBits(entry.ConstantValue.Value!, type)).ToImmutableArray());
        var predicateType = new BehavioralScalarType("bool", 1, false, true);
        string Build(int first, int last)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (first == last) return Constant(entries[first]);
            int split = first + (last - first + 1) / 2;
            string pivot = emit(BehavioralOpcode.Constant, [], addressType, index, split, null, null);
            string condition = emit(BehavioralOpcode.LessThan, [address, pivot], predicateType,
                index, null, null, null);
            return emit(BehavioralOpcode.Select, [condition, Build(first, split - 1), Build(split, last)],
                type, read, null, null, null);
        }
        return Build(0, maximumIndex);
    }

    private string LowerOwnedPureHelper(IInvocationOperation invocation)
        => LowerOwnedCall(invocation.TargetMethod, invocation.Arguments, invocation.Type,
            invocation.Instance is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance }
            && expansionDepth > 0);

    private string LowerOwnedCall(IMethodSymbol method, ImmutableArray<IArgumentOperation> actuals,
        ITypeSymbol? resultType, bool sameStateReceiver, IOperation? getterSite = null)
    {
        if (ownedExpressions is null || expansionDepth >= MaxOwnedHelperDepth ||
            !method.IsStatic && (!sameStateReceiver || stateValues is null) ||
            method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.ReturnsVoid || method.Parameters.Length != actuals.Length ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            activeMethods?.Contains(method) == true)
            throw new BehavioralExpressionRefusalException("Call target is outside the exact owned bounded pure-helper closure.");

        if (!ownedExpressions.TryGetValue(method, out var expression) || chargeExpansion is null)
            throw new BehavioralExpressionRefusalException("Call target has no exact owned helper expression.");
        chargeExpansion();

        IOperation?[] argumentValues = new IOperation?[method.Parameters.Length];
        foreach (IArgumentOperation argument in actuals.OrderBy(argument => argument.Syntax.SpanStart))
        {
            if (argument.Parameter is null || argument.ArgumentKind != ArgumentKind.Explicit ||
                argument.Parameter.Ordinal < 0 || argument.Parameter.Ordinal >= argumentValues.Length ||
                !SymbolEqualityComparer.Default.Equals(argument.Parameter,
                    method.Parameters[argument.Parameter.Ordinal]) ||
                argumentValues[argument.Parameter.Ordinal] is not null || argument.Parameter.RefKind != RefKind.None)
                throw new BehavioralExpressionRefusalException("Helper arguments must bind exactly once to ordinary value parameters.");
            argumentValues[argument.Parameter.Ordinal] = argument.Value;
        }
        if (argumentValues.Any(argument => argument is null))
            throw new BehavioralExpressionRefusalException("Optional or omitted helper arguments are unsupported.");

        // Evaluate in source argument order, then bind the converted values by exact parameter ordinal.
        var bound = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
        foreach (IArgumentOperation argument in actuals.OrderBy(argument => argument.Syntax.SpanStart))
        {
            IParameterSymbol parameter = argument.Parameter!;
            string value = Lower(argument.Value);
            if (argument.Value.Type is null || RoslynBehavioralScalarBuilder.ScalarType(argument.Value.Type) !=
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type))
                throw new BehavioralExpressionRefusalException("Helper argument conversion does not match the declared scalar parameter type.");
            bound.Add(parameter, value);
        }

        if (expression is null || expression.Type is null ||
            !SymbolEqualityComparer.Default.Equals(expression.Type, method.ReturnType) ||
            RoslynBehavioralScalarBuilder.ScalarType(expression.Type) != RoslynBehavioralScalarBuilder.ScalarType(resultType))
            throw new BehavioralExpressionRefusalException("Owned helper must have one scalar expression return with the exact result type.");

        var active = activeMethods ?? new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        active.Add(method);
        try
        {
            // A helper can only see its own formals. Capture IDs are local to the caller's CFG.
            var nested = new BehavioralScalarExpressionLowerer(emit, new(SymbolEqualityComparer.Default),
                bound, cancellationToken, null, ownedExpressions, expansionDepth + 1, active, chargeExpansion,
                // Getter analysis proves a single field read on this. Resolve it at the caller's site.
                stateValues: method.IsStatic ? null : getterSite is null ? stateValues : _ => stateValues!(getterSite),
                emitRom: emitRom);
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
