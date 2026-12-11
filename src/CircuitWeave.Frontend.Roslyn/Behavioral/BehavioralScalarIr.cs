using System.Numerics;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// Internal experiment only. These records are not serialized and are not a wire contract.
internal enum BehavioralOpcode { Argument, Constant, Copy, Convert, Add, Subtract, Multiply, ShiftLeft, ShiftRight, BitwiseAnd, BitwiseOr, BitwiseXor, Equal, NotEqual, LessThan, LessThanOrEqual, GreaterThan, GreaterThanOrEqual, UnaryPlus, Negate, OnesComplement, LogicalNot, Select }
internal enum BehavioralConversionKind { SignExtend, ZeroExtend, Truncate, Reinterpret }

internal sealed record BehavioralScalarType(string ClrType, int Width, bool IsSigned, bool IsBoolean);
internal sealed record BehavioralOrigin(string Path, int Start, int Length);
internal sealed record BehavioralInstruction(string Result, BehavioralOpcode Opcode,
    IReadOnlyList<string> Operands, BehavioralScalarType Type, BigInteger? ConstantBits,
    BehavioralOrigin Origin, int? ArgumentOrdinal = null, BehavioralConversionKind? ConversionKind = null);
internal sealed record BehavioralScalarFunction(string ExactSymbol, string SemanticTextSha256,
    IReadOnlyList<BehavioralScalarType> Parameters, BehavioralScalarType ReturnType,
    IReadOnlyList<BehavioralInstruction> Instructions, string ReturnValue,
    int BlockCount, int GraphNodeCount);

// Diagnostic-only CFG model. It is intentionally separate from the existing flat BIR API.
internal enum BehavioralTerminatorKind { Branch, ConditionalBranch, Return }
internal sealed record BehavioralTerminator(BehavioralTerminatorKind Kind,
    string? Condition, string? TrueTarget, string? FalseTarget, string? ReturnValue);
internal sealed record BehavioralBasicBlock(string Id, IReadOnlyList<BehavioralInstruction> Instructions,
    BehavioralTerminator Terminator);
internal sealed record BehavioralBlockArgument(string Id, string BlockId, BehavioralScalarType Type,
    IReadOnlyDictionary<string, string> IncomingByPredecessor);
internal sealed record BehavioralScalarControlFlowFunction(string ExactSymbol, string SemanticTextSha256, string EntryBlock,
    IReadOnlyList<BehavioralScalarType> Parameters, IReadOnlyList<BehavioralBasicBlock> Blocks,
    IReadOnlyList<BehavioralBlockArgument> BlockArguments, BehavioralScalarType ReturnType);

internal sealed record BehavioralIrResult(BehavioralScalarFunction? Function,
    string? RefusalCode, string? RefusalReason)
{
    public bool Accepted => Function is not null;
    public static BehavioralIrResult Refuse(string code, string reason) => new(null, code, reason);
}

internal sealed record BehavioralControlFlowIrResult(BehavioralScalarControlFlowFunction? Function,
    string? RefusalCode, string? RefusalReason)
{
    public bool Accepted => Function is not null;
    public static BehavioralControlFlowIrResult Refuse(string code, string reason) => new(null, code, reason);
}
