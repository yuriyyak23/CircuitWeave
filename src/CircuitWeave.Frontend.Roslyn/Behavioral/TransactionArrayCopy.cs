using CircuitWeave.Frontend;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.FlowAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// Kept only for the lifetime of the exact source CFG. Each backing contributes
// its own proof, even when both arguments refer to the same bank.
internal readonly record struct CopyBounds(int Maximum, CopyTail? Source = null, CopyTail? Destination = null);

internal readonly record struct CopyTail(int End, int Depth, int MaximumOffset)
{
    // Lane i executes iff i < End - offset, hence offset + i < End.
    internal ulong Length(int lane)
    {
        if (lane < 0 || lane >= End) throw new InvalidDataException("Array.Copy lane exceeds its proven end.");
        return (ulong)Math.Min(MaximumOffset + 1, End - lane);
    }
}

internal readonly record struct TransactionArrayCopy(
    IOperation Source, IOperation? SourceIndex, IOperation Destination, IOperation? DestinationIndex,
    int Count, IOperation? CountExpression)
{
    internal CopyTail? ProveTail(IOperation? index, ulong high, int maximum, ulong extent)
    {
        // The two reads of the local must see the same version, including
        // named-argument calls. The binder already requires effect-free backings.
        static ILocalSymbol? Local(IOperation? value) =>
            value is not null && OwnedConstantLookup.Unwrap(value) is ILocalReferenceOperation
                { Local: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 } local }
                ? local : null;
        static bool Stable(IOperation? value) => TryConstantIndex(value, out _) || Local(value) is not null;

        if (Local(index) is not { } offset || !Stable(SourceIndex) || !Stable(DestinationIndex) ||
            CountExpression is null || OwnedConstantLookup.Unwrap(CountExpression) is not IBinaryOperation
            {
                OperatorKind: BinaryOperatorKind.Subtract, OperatorMethod: null, IsLifted: false,
                Type.SpecialType: SpecialType.System_Int32, LeftOperand: var limit, RightOperand: var subtrahend
            } || !SymbolEqualityComparer.Default.Equals(offset, Local(subtrahend)) ||
            !TryNonNegativeInt(limit, out int end) || end > 16 || maximum > end ||
            high > (ulong)end || (ulong)end > extent || extent > RamAllocationPlan.MaximumBankElements ||
            !RamAllocationPlan.SupportsBankDepth((int)extent))
            return null;
        return new(end, (int)extent, (int)high);
    }

    internal static bool TryConstantIndex(IOperation? index, out int value)
    {
        value = 0;
        if (index is null) return true;
        if (index.ConstantValue is not { HasValue: true, Value: int literal }) return false;
        value = literal;
        return true;
    }

    internal IEnumerable<(int Ordinal, IOperation Expression)> ScalarArguments(IInvocationOperation call)
    {
        int arity = call.TargetMethod.Parameters.Length;
        foreach (IArgumentOperation argument in TransactionHelperFlow.Actuals(call))
        {
            int? parameterOrdinal = argument.Parameter?.Ordinal;
            if (parameterOrdinal == 1 && SourceIndex is { } source && !TryConstantIndex(source, out _))
                yield return (1, source);
            else if (parameterOrdinal == 3 && DestinationIndex is { } destination && !TryConstantIndex(destination, out _))
                yield return (3, destination);
            else if ((arity == 3 && parameterOrdinal == 2 || arity == 5 && parameterOrdinal == 4) &&
                CountExpression is { } countExpression)
                yield return (4, countExpression);
        }
    }

    /// <summary>Resolves the maximum copy count after range analysis proves the dynamic count is bounded.</summary>
    internal bool TryResolveCount(int? nonnegativeUpperBound, out int maximum)
    {
        maximum = Count;
        if (Count >= 0) return ValidConstant(SourceIndex, Count) && ValidConstant(DestinationIndex, Count);
        if (nonnegativeUpperBound is not int upper || upper is < 0 or > 16) return false;
        maximum = upper;
        return ValidConstant(SourceIndex, maximum) && ValidConstant(DestinationIndex, maximum);
    }

    internal static bool IsFrameworkCopy(IInvocationOperation call, Compilation compilation)
    {
        ITypeSymbol array = compilation.GetSpecialType(SpecialType.System_Array);
        return array.TypeKind != TypeKind.Error && call.Instance is null &&
            call.TargetMethod is { Name: "Copy", IsStatic: true, ReturnsVoid: true, IsGenericMethod: false } method &&
            SymbolEqualityComparer.Default.Equals(method.ContainingType, array);
    }

    internal static bool TryBind(IInvocationOperation call, Compilation compilation, out TransactionArrayCopy copy)
    {
        copy = default;
        IMethodSymbol method = call.TargetMethod;
        ITypeSymbol array = compilation.GetSpecialType(SpecialType.System_Array);
        int arity = method.Parameters.Length;
        if (!IsFrameworkCopy(call, compilation) ||
            arity is not (3 or 5) || call.Arguments.Length != arity ||
            call.Arguments.Any(argument => argument.ArgumentKind != ArgumentKind.Explicit ||
                argument.Parameter is null || argument.Parameter.Ordinal < 0 || argument.Parameter.Ordinal >= arity ||
                argument.Parameter.RefKind != RefKind.None || argument.InConversion.IsUserDefined ||
                argument.OutConversion.IsUserDefined))
            return false;

        IArgumentOperation[] arguments = new IArgumentOperation[arity];
        foreach (IArgumentOperation argument in call.Arguments)
            if (arguments[argument.Parameter!.Ordinal] is not null) return false;
            else arguments[argument.Parameter.Ordinal] = argument;
        int destinationOrdinal = arity == 5 ? 2 : 1;
        if (arguments.Any(argument => argument is null) ||
            !SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, array) ||
            !SymbolEqualityComparer.Default.Equals(method.Parameters[destinationOrdinal].Type, array) ||
            arity == 5 && (!IsInt(method.Parameters[1].Type) || !IsInt(method.Parameters[3].Type)) ||
            !IsInt(method.Parameters[^1].Type))
            return false;

        IOperation? sourceIndex = arity == 5 ? arguments[1].Value : null;
        IOperation? destinationIndex = arity == 5 ? arguments[3].Value : null;
        if (BackingOperand(arguments[0], array) is not { } source ||
            BackingOperand(arguments[destinationOrdinal], array) is not { } destination ||
            arity == 5 && (sourceIndex?.Type?.SpecialType != SpecialType.System_Int32 ||
                destinationIndex?.Type?.SpecialType != SpecialType.System_Int32) ||
            !TryCount(arguments[^1].Value, out int count, out IOperation? countExpression) ||
            count >= 0 && (!ValidConstant(sourceIndex, count) || !ValidConstant(destinationIndex, count)))
            return false;

        copy = new(source, sourceIndex, destination, destinationIndex, count, countExpression);
        return true;
    }

    private static bool ValidConstant(IOperation? index, int count) =>
        !TryConstantIndex(index, out int value) || (value >= 0 && value <= int.MaxValue - count);

    private static bool IsInt(ITypeSymbol type) => type.SpecialType == SpecialType.System_Int32;

    private static IOperation? BackingOperand(IArgumentOperation argument, ITypeSymbol array)
    {
        IOperation value = OwnedConstantLookup.Unwrap(argument.Value);
        // A conditional later argument can make Roslyn save the already
        // converted System.Array. This binds call shape only. Both consumers
        // must still resolve the exact capture to a dominating byte[] formal.
        if (value is IFlowCaptureReferenceOperation && argument.InConversion.IsIdentity &&
            SymbolEqualityComparer.Default.Equals(value.Type, array)) return value;
        if (value is IConversionOperation { IsImplicit: true, IsTryCast: false, OperatorMethod: null,
                Conversion: { Exists: true, IsReference: true, IsUserDefined: false } } conversion &&
            SymbolEqualityComparer.Default.Equals(conversion.Type, array))
            value = OwnedConstantLookup.Unwrap(conversion.Operand);
        else if (!argument.InConversion.Exists || !argument.InConversion.IsReference) return null;
        // Backing references are effect-free. Index expressions are evaluated
        // separately in the original call argument order.
        return value is (IParameterReferenceOperation { Parameter.RefKind: RefKind.None } or
                ILocalReferenceOperation { Local.RefKind: RefKind.None } or IFlowCaptureReferenceOperation) &&
            value.Type is IArrayTypeSymbol { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte }
            ? value : null;
    }

    private static bool TryNonNegativeInt(IOperation value, out int result)
    {
        result = 0;
        if (value.Type?.SpecialType != SpecialType.System_Int32 ||
            value.ConstantValue is not { HasValue: true, Value: int constant } || constant < 0)
            return false;
        result = constant;
        return true;
    }

    private static bool TryCount(IOperation value, out int maximum, out IOperation? expression)
    {
        maximum = 0;
        expression = null;
        if (TryNonNegativeInt(value, out int constant))
        {
            if (constant > 16) return false;
            maximum = constant;
            return true;
        }

        if (value.Type?.SpecialType != SpecialType.System_Int32 || value.ConstantValue.HasValue) return false;
        if (OwnedConstantLookup.Unwrap(value) is IBinaryOperation
            {
                OperatorKind: BinaryOperatorKind.And,
                OperatorMethod: null,
                IsLifted: false,
                LeftOperand: var left,
                RightOperand: var right
            } && left.Type?.SpecialType == SpecialType.System_Int32 && right.Type?.SpecialType == SpecialType.System_Int32)
        {
            if (TryNonNegativeInt(left, out int leftMask) && leftMask <= 16)
            {
                maximum = leftMask;
                expression = value;
                return true;
            }
            if (TryNonNegativeInt(right, out int rightMask) && rightMask <= 16)
            {
                maximum = rightMask;
                expression = value;
                return true;
            }
        }
        // The binder records only call shape. A separate range-analysis witness
        // must prove the dynamic count is nonnegative and at most sixteen.
        maximum = -1;
        expression = value;
        return true;
    }
}
