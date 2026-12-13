namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// Synthetic diagnostic experiment only. This model is deliberately separate from the
// scalar Behavioral IR and is not serialized, admitted, or used by production routing.
internal sealed record BehavioralMultiResultOutput(int Ordinal, string Name,
    BehavioralScalarType Type, string Value);

internal sealed record BehavioralMultiResultFunction(string ExactSymbol, string SemanticTextSha256,
    IReadOnlyList<BehavioralScalarType> Parameters, IReadOnlyList<BehavioralInstruction> Instructions,
    IReadOnlyList<BehavioralMultiResultOutput> Outputs);

internal sealed record BehavioralMultiResultBuildResult(BehavioralMultiResultFunction? Function,
    string? RefusalCode, string? RefusalReason)
{
    public bool Accepted => Function is not null;
    public static BehavioralMultiResultBuildResult Refuse(string code, string reason) => new(null, code, reason);
}

internal sealed class BehavioralMultiResultIrValidator(int maxInstructions = 256, int maxResults = 16)
{
    public bool Validate(BehavioralMultiResultFunction function, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(function);
        reason = null;
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) ||
            function.SemanticTextSha256 is not { Length: 64 } hash ||
            hash.Any(character => character is not (>= '0' and <= '9' or >= 'a' and <= 'f')) ||
            function.Parameters.Count > 64 ||
            function.Parameters.Any(parameter => parameter is null || !CanonicalScalarType(parameter)) ||
            function.Instructions.Count is < 1 || function.Instructions.Count > maxInstructions ||
            function.Outputs.Count is < 2 || function.Outputs.Count > maxResults)
            return Fail("Multi-result function identity or graph bounds are invalid.", out reason);
        if (function.Outputs.Select(output => output.Ordinal).Where((ordinal, index) => ordinal != index).Any() ||
            function.Outputs.Any(output => string.IsNullOrWhiteSpace(output.Name) || string.IsNullOrWhiteSpace(output.Value)) ||
            function.Outputs.Select(output => output.Name).Distinct(StringComparer.Ordinal).Count() != function.Outputs.Count)
            return Fail("Output ordinals must be contiguous and names/values nonempty and unique.", out reason);
        foreach (BehavioralMultiResultOutput output in function.Outputs)
        {
            if (output.Type is null)
                return Fail("Output has no scalar type.", out reason);
            if (!new BehavioralScalarIrValidator(maxInstructions)
                    .Validate(function.Instructions, output.Type, output.Value, out string? scalarReason))
                return Fail("Output " + output.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    " failed scalar graph validation: " + scalarReason, out reason);
        }
        var argumentOrdinals = new HashSet<int>();
        foreach (BehavioralInstruction argument in function.Instructions.Where(instruction => instruction.Opcode == BehavioralOpcode.Argument))
            if (argument.ArgumentOrdinal is not int ordinal || ordinal < 0 || ordinal >= function.Parameters.Count ||
                argument.Type != function.Parameters[ordinal] || !argumentOrdinals.Add(ordinal))
                return Fail("Argument ordinal/type does not match the ordered parameter signature.", out reason);
        return true;
    }

    private static bool CanonicalScalarType(BehavioralScalarType type)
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

    private static bool Fail(string message, out string? reason) { reason = message; return false; }
}
