using System.Numerics;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Fail-closed structural and scalar typing checks for the experimental scalar graph.</summary>
internal sealed class BehavioralScalarIrValidator(int maxInstructions = 256)
{
    public bool Validate(BehavioralScalarControlFlowFunction function, out string? reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) || !IsLowerHexSha256(function.SemanticTextSha256) ||
            function.Parameters.Count > 64 || function.Parameters.Any(parameter => !CanonicalType(parameter)) ||
            function.Blocks.Count != 4 || function.BlockArguments.Count != 1 ||
            function.EntryBlock != "entry" || !CanonicalType(function.ReturnType))
            return Fail("Only the bounded entry/true/false/join CFG is supported.", out reason);
        var blocks = function.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
        if (blocks.Count != 4 || !blocks.ContainsKey("entry") || !blocks.ContainsKey("true") ||
            !blocks.ContainsKey("false") || !blocks.ContainsKey("join"))
            return Fail("CFG block identities are invalid or duplicated.", out reason);
        var definitions = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        var argumentOrdinals = new HashSet<int>();
        int instructionCount = 0;
        bool AddInstructions(BehavioralBasicBlock block, Dictionary<string, BehavioralScalarType> visible)
        {
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (++instructionCount > maxInstructions || string.IsNullOrWhiteSpace(instruction.Result) ||
                    !CanonicalType(instruction.Type) || instruction.Origin.Start < 0 || instruction.Origin.Length < 0 ||
                    definitions.ContainsKey(instruction.Result) || instruction.Operands.Any(o => !visible.ContainsKey(o)) ||
                    !SignatureValid(instruction, visible) || !InstructionMetadataValid(instruction, visible) ||
                    (instruction.Opcode == BehavioralOpcode.Argument &&
                     (block.Id != function.EntryBlock || instruction.ArgumentOrdinal is not int ordinal ||
                      ordinal >= function.Parameters.Count || function.Parameters[ordinal] != instruction.Type ||
                      !argumentOrdinals.Add(ordinal)))) return false;
                definitions.Add(instruction.Result, instruction.Type);
                visible.Add(instruction.Result, instruction.Type);
            }
            return true;
        }
        BehavioralBasicBlock entry = blocks["entry"], whenTrue = blocks["true"], whenFalse = blocks["false"], join = blocks["join"];
        var entryValues = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        if (!AddInstructions(entry, entryValues))
            return Fail("Entry instruction identity, dominance, signature, or budget is invalid.", out reason);
        var trueValues = new Dictionary<string, BehavioralScalarType>(entryValues, StringComparer.Ordinal);
        if (!AddInstructions(whenTrue, trueValues))
            return Fail("True-arm instruction identity, dominance, signature, or budget is invalid.", out reason);
        var falseValues = new Dictionary<string, BehavioralScalarType>(entryValues, StringComparer.Ordinal);
        if (!AddInstructions(whenFalse, falseValues))
            return Fail("False-arm instruction identity, dominance, signature, or budget is invalid.", out reason);
        var joinValues = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        foreach (var pair in entryValues) joinValues.Add(pair.Key, pair.Value);
        foreach (var pair in trueValues.Where(pair => !entryValues.ContainsKey(pair.Key))) joinValues.Add(pair.Key, pair.Value);
        foreach (var pair in falseValues.Where(pair => !entryValues.ContainsKey(pair.Key))) joinValues.Add(pair.Key, pair.Value);
        if (!AddInstructions(join, joinValues))
            return Fail("Join instruction identity, dominance, signature, or budget is invalid.", out reason);
        if (entry.Terminator is not { Kind: BehavioralTerminatorKind.ConditionalBranch,
                Condition: { } condition, TrueTarget: "true", FalseTarget: "false", ReturnValue: null } ||
            !entryValues.TryGetValue(condition, out BehavioralScalarType? predicate) || !predicate.IsBoolean || predicate.Width != 1 ||
            whenTrue.Terminator is not { Kind: BehavioralTerminatorKind.Branch, Condition: null,
                TrueTarget: "join", FalseTarget: null, ReturnValue: null } ||
            whenFalse.Terminator is not { Kind: BehavioralTerminatorKind.Branch, Condition: null,
                TrueTarget: "join", FalseTarget: null, ReturnValue: null } ||
            join.Terminator is not { Kind: BehavioralTerminatorKind.Return, Condition: null,
                TrueTarget: null, FalseTarget: null, ReturnValue: { } returnValue })
            return Fail("CFG terminators do not match the single acyclic if/else join profile.", out reason);
        BehavioralBlockArgument merge = function.BlockArguments[0];
        if (join.Instructions.Count != 0 || merge.BlockId != "join" || string.IsNullOrWhiteSpace(merge.Id) ||
            definitions.ContainsKey(merge.Id) || !CanonicalType(merge.Type) || merge.Type != function.ReturnType ||
            merge.IncomingByPredecessor.Count != 2 || !merge.IncomingByPredecessor.TryGetValue("true", out string? trueValue) ||
            !merge.IncomingByPredecessor.TryGetValue("false", out string? falseValue) ||
            !trueValues.TryGetValue(trueValue, out BehavioralScalarType? trueType) || trueType != merge.Type ||
            !falseValues.TryGetValue(falseValue, out BehavioralScalarType? falseType) || falseType != merge.Type ||
            !StringComparer.Ordinal.Equals(returnValue, merge.Id))
            return Fail("Join argument must have exactly the typed true/false predecessor map and be returned.", out reason);
        return true;
    }

    public bool Validate(IReadOnlyList<BehavioralInstruction> instructions, BehavioralScalarType returnType,
        string returnValue, out string? reason)
    {
        reason = null;
        if (instructions.Count is < 1 || instructions.Count > maxInstructions || string.IsNullOrEmpty(returnValue))
            return Fail("Instruction/return budget or return identity is invalid.", out reason);
        var values = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        foreach (BehavioralInstruction instruction in instructions)
        {
            if (string.IsNullOrWhiteSpace(instruction.Result) || instruction.Type.Width is < 1 or > 64 ||
                !CanonicalType(instruction.Type) ||
                instruction.Origin.Start < 0 || instruction.Origin.Length < 0 || values.ContainsKey(instruction.Result))
                return Fail("Duplicate identity, invalid type width, or invalid origin.", out reason);
            if (instruction.Operands.Any(operand => !values.ContainsKey(operand)))
                return Fail("Operand is undefined or does not dominate its use.", out reason);
            if (!SignatureValid(instruction, values))
                return Fail("Opcode operand/result type signature is invalid.", out reason);
            if (instruction.Opcode == BehavioralOpcode.Constant)
            {
                if (instruction.ConstantBits is not { } bits || bits < 0 || bits >= (BigInteger.One << instruction.Type.Width))
                    return Fail("Constant bit pattern does not fit its declared width.", out reason);
            }
            else if (instruction.ConstantBits is not null)
                return Fail("Nonconstant instruction carries constant bits.", out reason);
            if (instruction.Opcode == BehavioralOpcode.Argument)
            {
                if (instruction.ArgumentOrdinal is not int ordinal || ordinal < 0)
                    return Fail("Argument ordinal is missing or negative.", out reason);
            }
            else if (instruction.ArgumentOrdinal is not null)
                return Fail("Nonargument instruction carries an argument ordinal.", out reason);
            if (instruction.Opcode == BehavioralOpcode.Convert)
            {
                if (instruction.ConversionKind is not { } conversion ||
                    !ConversionSignatureValid(instruction, values, conversion))
                    return Fail("Integral conversion source, target, or conversion kind is invalid.", out reason);
            }
            else if (instruction.ConversionKind is not null)
                return Fail("Nonconversion instruction carries conversion metadata.", out reason);
            values.Add(instruction.Result, instruction.Type);
        }
        if (!CanonicalType(returnType) || !values.TryGetValue(returnValue, out BehavioralScalarType? actual) || actual != returnType)
            return Fail("Return value is undefined or differs from the function return type.", out reason);
        return true;
    }

    private static bool CanonicalType(BehavioralScalarType type)
    {
        (int Width, bool Signed, bool Boolean)? expected = type.ClrType switch
        {
            "bool" or "global::System.Boolean" => (1, false, true),
            "sbyte" or "global::System.SByte" => (8, true, false),
            "byte" or "global::System.Byte" => (8, false, false),
            "short" or "global::System.Int16" => (16, true, false),
            "ushort" or "global::System.UInt16" => (16, false, false),
            "char" or "global::System.Char" => (16, false, false),
            "int" or "global::System.Int32" => (32, true, false),
            "uint" or "global::System.UInt32" => (32, false, false),
            "long" or "global::System.Int64" => (64, true, false),
            "ulong" or "global::System.UInt64" => (64, false, false),
            _ => null
        };
        return expected is { } shape && type.Width == shape.Width &&
            type.IsSigned == shape.Signed && type.IsBoolean == shape.Boolean;
    }

    private static bool IsLowerHexSha256(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool SignatureValid(BehavioralInstruction i, Dictionary<string, BehavioralScalarType> values)
    {
        bool Arity(int n) => i.Operands.Count == n;
        BehavioralScalarType Operand(int n) => values[i.Operands[n]];
        switch (i.Opcode)
        {
            case BehavioralOpcode.Argument: return Arity(0) && i.ConstantBits is null;
            case BehavioralOpcode.Constant: return Arity(0);
            case BehavioralOpcode.Copy: return Arity(1) && Operand(0) == i.Type;
            case BehavioralOpcode.Convert: return Arity(1) && !Operand(0).IsBoolean && !i.Type.IsBoolean;
            case BehavioralOpcode.Add: case BehavioralOpcode.Subtract: case BehavioralOpcode.Multiply:
            case BehavioralOpcode.BitwiseAnd: case BehavioralOpcode.BitwiseOr: case BehavioralOpcode.BitwiseXor:
                return Arity(2) && Operand(0) == Operand(1) && Operand(0) == i.Type && !i.Type.IsBoolean;
            case BehavioralOpcode.ShiftLeft:
                return Arity(2) && (i.Type.Width is 32 or 64) && Operand(0) == i.Type &&
                    Operand(1) is { Width: 32, IsSigned: true, IsBoolean: false } count &&
                    count.ClrType is "int" or "global::System.Int32" && !i.Type.IsBoolean;
            case BehavioralOpcode.Equal: case BehavioralOpcode.NotEqual:
                return Arity(2) && Operand(0) == Operand(1) && i.Type.IsBoolean && i.Type.Width == 1;
            case BehavioralOpcode.LessThan: case BehavioralOpcode.LessThanOrEqual:
            case BehavioralOpcode.GreaterThan: case BehavioralOpcode.GreaterThanOrEqual:
                return Arity(2) && Operand(0) == Operand(1) && !Operand(0).IsBoolean && i.Type.IsBoolean && i.Type.Width == 1;
            case BehavioralOpcode.UnaryPlus: case BehavioralOpcode.Negate: case BehavioralOpcode.OnesComplement:
                return Arity(1) && Operand(0) == i.Type && !i.Type.IsBoolean;
            case BehavioralOpcode.LogicalNot:
                return Arity(1) && Operand(0).IsBoolean && i.Type.IsBoolean && i.Type.Width == 1;
            case BehavioralOpcode.Select:
                return Arity(3) && Operand(0).IsBoolean && Operand(0).Width == 1 &&
                    Operand(1) == Operand(2) && Operand(1) == i.Type;
            default: return false;
        }
    }

    private static bool InstructionMetadataValid(BehavioralInstruction instruction,
        Dictionary<string, BehavioralScalarType> values)
    {
        if (instruction.Opcode == BehavioralOpcode.Constant)
        {
            if (instruction.ConstantBits is not { } bits || bits < 0 || bits >= (BigInteger.One << instruction.Type.Width))
                return false;
        }
        else if (instruction.ConstantBits is not null)
            return false;

        if (instruction.Opcode == BehavioralOpcode.Argument)
        {
            if (instruction.ArgumentOrdinal is not int ordinal || ordinal < 0) return false;
        }
        else if (instruction.ArgumentOrdinal is not null)
            return false;

        if (instruction.Opcode == BehavioralOpcode.Convert)
            return instruction.ConversionKind is { } conversion && ConversionSignatureValid(instruction, values, conversion);
        return instruction.ConversionKind is null;
    }

    private static bool ConversionSignatureValid(BehavioralInstruction instruction,
        Dictionary<string, BehavioralScalarType> values, BehavioralConversionKind kind)
    {
        if (instruction.Operands.Count != 1 || !values.TryGetValue(instruction.Operands[0], out BehavioralScalarType? source) ||
            source.IsBoolean || instruction.Type.IsBoolean)
            return false;
        BehavioralConversionKind expected = instruction.Type.Width > source.Width
            ? source.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend
            : instruction.Type.Width < source.Width
                ? BehavioralConversionKind.Truncate
                : BehavioralConversionKind.Reinterpret;
        return kind == expected;
    }

    private static bool Fail(string message, out string? reason) { reason = message; return false; }
}
