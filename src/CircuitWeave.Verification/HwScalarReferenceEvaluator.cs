using System.Numerics;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Verification;

/// <summary>Portable, exact 2-state bit-pattern for independent scalar oracle evaluation.</summary>
public sealed record HwScalarValue(HwBitVectorType Type, BigInteger Bits);

/// <summary>A stable refusal for unsupported evaluator semantics.</summary>
public sealed class HwScalarEvaluationException(string code, string reason)
    : Exception($"{code}: {reason}")
{
    public string Code { get; } = code;
}

/// <summary>
/// Pure, bounded BigInteger reference evaluator; never emits RTL and never
/// infers missing timing, faults, rounding or 4-state semantics.
/// </summary>
public static class HwScalarReferenceEvaluator
{
    public static HwScalarValue Evaluate(HwOperationNode operation,
        IReadOnlyList<HwScalarValue> arguments)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(arguments);
        if (operation.Overflow != HwOverflowMode.Wrap ||
            operation.Faults != HwFaultSemantics.None ||
            !ValidType(operation.ResultType))
            Fail("HWV0500", "Only wrap/no-fault 2-state scalar operations are supported.");

        if (operation.Operands is null || arguments.Count != operation.Operands.Count ||
            arguments.Any(x => x is null || !ValidType(x.Type) ||
                x.Bits < BigInteger.Zero || x.Bits > Mask(x.Type.Width)))
            Fail("HWV0501", "Arguments must match declared operands and have exact valid bit patterns.");

        bool BinaryEqual() => arguments.Count == 2 &&
            arguments.All(x => x.Type == operation.ResultType);
        bool Unary() => arguments.Count == 1;
        bool SameSignedness() => Unary() &&
            arguments[0].Type.Signedness == operation.ResultType.Signedness;
        bool valid = operation.Opcode switch
        {
            "add" or "sub" or "mul" or "and" or "or" or "xor" => BinaryEqual(),
            "not" => Unary() && arguments[0].Type == operation.ResultType,
            "trunc" => SameSignedness() &&
                arguments[0].Type.Width > operation.ResultType.Width,
            "zext" => SameSignedness() &&
                arguments[0].Type.Signedness == HwSignedness.Unsigned &&
                arguments[0].Type.Width < operation.ResultType.Width,
            "sext" => SameSignedness() &&
                arguments[0].Type.Signedness == HwSignedness.Signed &&
                arguments[0].Type.Width < operation.ResultType.Width,
            "bitcast" => Unary() &&
                arguments[0].Type.Width == operation.ResultType.Width,
            _ => false
        };
        if (!valid)
            Fail("HWV0502", $"Unsupported opcode/width/sign rule '{operation.Opcode}'.");

        BigInteger bits = operation.Opcode switch
        {
            "add" => arguments[0].Bits + arguments[1].Bits,
            "sub" => arguments[0].Bits - arguments[1].Bits,
            "mul" => arguments[0].Bits * arguments[1].Bits,
            "and" => arguments[0].Bits & arguments[1].Bits,
            "or" => arguments[0].Bits | arguments[1].Bits,
            "xor" => arguments[0].Bits ^ arguments[1].Bits,
            "not" => ~arguments[0].Bits,
            "trunc" or "zext" or "bitcast" => arguments[0].Bits,
            "sext" => SignExtend(arguments[0]),
            _ => throw new InvalidOperationException("Validated opcode changed.")
        };
        return new HwScalarValue(operation.ResultType, bits & Mask(operation.ResultType.Width));
    }

    private static BigInteger SignExtend(HwScalarValue source)
    {
        BigInteger signBit = BigInteger.One << (source.Type.Width - 1);
        return (source.Bits & signBit) == BigInteger.Zero
            ? source.Bits
            : source.Bits - (BigInteger.One << source.Type.Width);
    }

    private static bool ValidType(HwBitVectorType? type) =>
        type is { Width: >= 1 and <= 65536, FourState: false } &&
        type.Signedness is HwSignedness.Unsigned or HwSignedness.Signed;

    private static BigInteger Mask(int width) => (BigInteger.One << width) - BigInteger.One;

    private static void Fail(string code, string reason) =>
        throw new HwScalarEvaluationException(code, reason);
}
