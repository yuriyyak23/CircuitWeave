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
            "eq" or "lt_signed" or "lt_unsigned" => operation.ResultType == new HwBitVectorType(1) &&
                arguments.Count == 2 && arguments[0].Type == arguments[1].Type &&
                (operation.Opcode == "eq" || (operation.Opcode == "lt_signed") ==
                    (arguments[0].Type.Signedness == HwSignedness.Signed)),
            "shl64_mask6" or "lshr64_mask6" or "ashr64_mask6" => operation.ResultType == new HwBitVectorType(64) &&
                arguments.Count == 2 && arguments[0].Type == operation.ResultType &&
                arguments[1].Type is { } countType &&
                (countType == new HwBitVectorType(32) || countType == new HwBitVectorType(64)),
            "mux" => arguments.Count == 3 && arguments[0].Type == new HwBitVectorType(1) &&
                arguments[1].Type == operation.ResultType && arguments[2].Type == operation.ResultType,
            "add" or "sub" or "mul" or "and" or "or" or "xor" => BinaryEqual(),
            "divw32_trunc0" => operation.ResultType == new HwBitVectorType(32) &&
                arguments.Count == 2 && arguments.All(x => x.Type == new HwBitVectorType(32)),
            "divuw32_divzero_ones" => operation.ResultType == new HwBitVectorType(32) &&
                arguments.Count == 2 && arguments.All(x => x.Type == new HwBitVectorType(32)),
            "shl32_mask5" or "lshr32_mask5" or "ashr32_mask5" => operation.ResultType == new HwBitVectorType(32) &&
                arguments.Count == 2 && arguments.All(x => x.Type == operation.ResultType),
            "not" => Unary() && arguments[0].Type == operation.ResultType,
            // A narrowing unchecked conversion copies low bits even when the
            // destination changes signed interpretation (for example ulong to int).
            "trunc" => Unary() &&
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
            "eq" => arguments[0].Bits == arguments[1].Bits ? 1 : 0,
            "lt_signed" => SignExtend(arguments[0]) < SignExtend(arguments[1]) ? 1 : 0,
            "lt_unsigned" => arguments[0].Bits < arguments[1].Bits ? 1 : 0,
            "shl64_mask6" => arguments[0].Bits << (int)(arguments[1].Bits & 63),
            "lshr64_mask6" => arguments[0].Bits >> (int)(arguments[1].Bits & 63),
            "ashr64_mask6" => SignExtend(arguments[0]) >> (int)(arguments[1].Bits & 63),
            "add" => arguments[0].Bits + arguments[1].Bits,
            "sub" => arguments[0].Bits - arguments[1].Bits,
            "mul" => arguments[0].Bits * arguments[1].Bits,
            "divw32_trunc0" => DivideWord32(arguments[0].Bits, arguments[1].Bits),
            "divuw32_divzero_ones" => DivideUnsignedWord32(arguments[0].Bits, arguments[1].Bits),
            "and" => arguments[0].Bits & arguments[1].Bits,
            "or" => arguments[0].Bits | arguments[1].Bits,
            "xor" => arguments[0].Bits ^ arguments[1].Bits,
            "shl32_mask5" => arguments[0].Bits << (int)(arguments[1].Bits & 31),
            "lshr32_mask5" => arguments[0].Bits >> (int)(arguments[1].Bits & 31),
            "ashr32_mask5" => SignExtend(arguments[0]) >> (int)(arguments[1].Bits & 31),
            "mux" => arguments[0].Bits.IsZero ? arguments[2].Bits : arguments[1].Bits,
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

    private static BigInteger DivideWord32(BigInteger dividendBits, BigInteger divisorBits)
    {
        BigInteger mask = (BigInteger.One << 32) - BigInteger.One;
        BigInteger signBit = BigInteger.One << 31;
        BigInteger dividend = (dividendBits & signBit) == BigInteger.Zero
            ? dividendBits
            : dividendBits - (BigInteger.One << 32);
        BigInteger divisor = (divisorBits & signBit) == BigInteger.Zero
            ? divisorBits
            : divisorBits - (BigInteger.One << 32);
        if (divisor.IsZero) return mask;
        // BigInteger division truncates toward zero. The overflow case wraps to
        // the same low 32-bit pattern as the pinned Golden special case.
        return (dividend / divisor) & mask;
    }

    private static BigInteger DivideUnsignedWord32(BigInteger dividendBits, BigInteger divisorBits)
    {
        BigInteger mask = (BigInteger.One << 32) - BigInteger.One;
        BigInteger dividend = dividendBits & mask;
        BigInteger divisor = divisorBits & mask;
        return divisor.IsZero ? mask : dividend / divisor;
    }

    private static bool ValidType(HwBitVectorType? type) =>
        type is { Width: >= 1 and <= 65536, FourState: false } &&
        type.Signedness is HwSignedness.Unsigned or HwSignedness.Signed;

    private static BigInteger Mask(int width) => (BigInteger.One << width) - BigInteger.One;

    private static void Fail(string code, string reason) =>
        throw new HwScalarEvaluationException(code, reason);
}
