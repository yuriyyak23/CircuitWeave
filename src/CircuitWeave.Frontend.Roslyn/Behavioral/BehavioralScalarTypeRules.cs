using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Shared diagnostic scalar type shape rules used by the typed Behavioral IR validators and
/// their materializer. This does not change source admission or the HWIR wire contract.
/// </summary>
internal static class BehavioralScalarTypeRules
{
    public static bool IsSupportedArithmeticSourceType(ITypeSymbol? type) => type?.SpecialType is
        SpecialType.System_Boolean or SpecialType.System_Byte or SpecialType.System_SByte or
        SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or
        SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64;

    public static bool IsCanonical(BehavioralScalarType? type)
    {
        if (type is null) return false;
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
}
