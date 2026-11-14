using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.IP.External.CsrGeneration;

public sealed class CsrContractException(string code, string reason) : InvalidOperationException(code + ": " + reason)
{
    public string Code { get; } = code;
}

/// <summary>Admission for the deliberately small EXT09 whole-word CSR subset.</summary>
public static class CsrContract
{
    public const int MaxRegisters = 256;
    public const uint MaxAddress = 0xfffc;

    // Accellera SystemRDL 2.0, Table 2 (keywords) and Annex D (reserved).
    // Additional built-in property names are conservatively rejected too.
    // This is NOT a general SystemRDL lexer/parser.
    private static readonly HashSet<string> ReservedIdentifiers =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "abstract", "accesstype", "addressingtype", "addrmap", "alias",
            "all", "bit", "boolean", "bothedge", "compact",
            "component", "componentwidth", "constraint", "default", "encode",
            "enum", "external", "false", "field", "fullalign",
            "hw", "inside", "internal", "level", "longint",
            "mem", "na", "negedge", "nonsticky", "number",
            "onreadtype", "onwritetype", "posedge", "property", "r",
            "rclr", "ref", "reg", "regalign", "regfile",
            "rset", "ruser", "rw", "rw1", "signal",
            "string", "struct", "sw", "this", "true",
            "type", "unsigned", "w", "w1", "wclr",
            "woclr", "woset", "wot", "wr", "wset",
            "wuser", "wzc", "wzs", "wzt",
            "alternate", "byte", "int", "precedencetype", "real",
            "shortint", "shortreal", "signed", "with", "within",
            // Conservative property-name restriction for generated identifiers.
            "name", "desc", "reset", "regwidth", "fieldwidth",
            "accesswidth", "alignment", "value", "onread", "onwrite",
            "counter", "next"
        };

    public static void Validate(CsrRegisterMap? map)
    {
        if (map is null || !Identifier(map.Name) || map.Registers is null ||
            map.Registers.Count is < 1 or > MaxRegisters)
            throw new CsrContractException("EXT09_SPEC", "Invalid map identity or register count.");
        if (map.RegisterWidthBits != 32 || !map.ByteEnables ||
            map.Endian != CsrEndianness.Little ||
            map.Bus is not (CsrBusProtocol.Apb4 or CsrBusProtocol.Axi4Lite))
            throw new CsrContractException("EXT09_UNSUPPORTED",
                "Only LE 32-bit, byte-strobed APB4 or AXI4-Lite is supported.");
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<uint> offsets = new HashSet<uint>();
        foreach (CsrRegister? register in map.Registers)
        {
            if (register is null || !Identifier(register.Name) || !names.Add(register.Name))
                throw new CsrContractException("EXT09_SPEC", "Null, invalid or duplicate register.");
            if (register.WidthBits != 32 || register.ResetValue > uint.MaxValue ||
                register.Access is not (CsrSoftwareAccess.ReadOnly or
                    CsrSoftwareAccess.WriteOnly or CsrSoftwareAccess.ReadWrite))
                throw new CsrContractException("EXT09_SEMANTICS",
                    "Register width, reset or software access is unsupported.");
            if (register.ByteOffset > MaxAddress || (register.ByteOffset & 3) != 0 ||
                !offsets.Add(register.ByteOffset))
                throw new CsrContractException("EXT09_OVERLAP",
                    "Overlapping, unaligned or out-of-range byte address.");
        }
    }

    private static bool Identifier(string? text) =>
        !string.IsNullOrEmpty(text) && text.Length <= 64 &&
        (char.IsAsciiLetter(text[0]) || text[0] == '_') &&
        text.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') &&
        !text.StartsWith("__", StringComparison.Ordinal) &&
        !ReservedIdentifiers.Contains(text);

    public static bool Digest(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static string Sha256(ReadOnlySpan<byte> content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    /// <summary>Domain-separated command identity. Binds each approved host receipt
    /// to the exact canonical source, target, runtime pin, argv and output manifest.
    /// This is an integrity check, NOT authentication of the host or RTL.</summary>
    public static string CommandDigest(CsrGenerationPlan plan, CsrToolCommand command)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(command);
        using MemoryStream bytes = new System.IO.MemoryStream();
        using (BinaryWriter writer = new System.IO.BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("CircuitWeave.EXT09.command/v1");
            writer.Write(plan.InputSha256);
            writer.Write(plan.TargetSha256);
            writer.Write(plan.Pin.ToolId);
            writer.Write(plan.Pin.Version);
            writer.Write(plan.Pin.ExecutablePath);
            writer.Write(plan.Pin.ExecutableSha256);
            writer.Write(plan.Pin.DependencyClosureSha256);
            writer.Write(plan.InputRelativePath);
            writer.Write(command.Id);
            writer.Write(command.ToolId);
            writer.Write(command.Arguments.Count);
            foreach (string argument in command.Arguments)
                writer.Write(argument);
            writer.Write(plan.ExpectedOutputs.Count);
            foreach (string output in plan.ExpectedOutputs)
                writer.Write(output);
        }
        return Sha256(bytes.ToArray());
    }

    /// <summary>Canonical, fixed-template SystemRDL input only; NOT a CSR RTL generator.
    /// No include, import, user-provided RDL text, arbitrary expressions or hooks.</summary>
    public static byte[] SystemRdlBytes(CsrRegisterMap map)
    {
        Validate(map);
        StringBuilder source = new StringBuilder();
        source.Append("addrmap ").Append(map.Name).Append(" {\n");
        foreach (CsrRegister? r in map.Registers.OrderBy(r => r.ByteOffset))
        {
            string access = r.Access switch
            {
                CsrSoftwareAccess.ReadOnly => "r",
                CsrSoftwareAccess.WriteOnly => "w",
                CsrSoftwareAccess.ReadWrite => "rw",
                _ => throw new CsrContractException("EXT09_SEMANTICS", "Unknown access.")
            };
            source.Append("  reg {\n")
                .Append("    regwidth = 32;\n")
                .Append("    field {\n")
                .Append("      sw = ").Append(access).Append(";\n")
                .Append("      hw = r;\n")
                .Append("      reset = 32'h")
                .Append(r.ResetValue.ToString("x8", CultureInfo.InvariantCulture))
                .Append(";\n")
                .Append("    } value[31:0];\n")
                .Append("  } ").Append(r.Name).Append(" @ 0x")
                .Append(r.ByteOffset.ToString("x4", CultureInfo.InvariantCulture))
                .Append(";\n");
        }
        source.Append("};\n");
        return Encoding.UTF8.GetBytes(source.ToString());
    }
}

/// <summary>Small software bus reference, independent of any PeakRDL-generated HDL.
/// This supplies test vectors and expected data, NOT verification authority.</summary>
public sealed class CsrSoftwareReference
{
    private readonly Dictionary<uint, (CsrSoftwareAccess Access, uint Reset)> _registers;
    private readonly Dictionary<uint, uint> _values;

    public CsrSoftwareReference(CsrRegisterMap map)
    {
        CsrContract.Validate(map);
        _registers = map.Registers.ToDictionary(x => x.ByteOffset,
            x => (x.Access, (uint)x.ResetValue));
        _values = new Dictionary<uint, uint>();
        Reset();
    }

    public void Reset()
    {
        _values.Clear();
        foreach (KeyValuePair<uint, (CsrSoftwareAccess Access, uint Reset)> entry in _registers)
            _values.Add(entry.Key, entry.Value.Reset);
    }

    public bool TryRead(uint byteOffset, out uint data)
    {
        data = 0;
        if (!_registers.TryGetValue(byteOffset, out (CsrSoftwareAccess Access, uint Reset) r) ||
            r.Access == CsrSoftwareAccess.WriteOnly)
            return false;
        data = _values[byteOffset];
        return true;
    }

    public bool TryWrite(uint byteOffset, uint data, byte writeStrobes)
    {
        if (!_registers.TryGetValue(byteOffset, out (CsrSoftwareAccess Access, uint Reset) r) ||
            r.Access == CsrSoftwareAccess.ReadOnly ||
            (writeStrobes & 0xf0) != 0)
            return false;
        uint mask = 0;
        for (int lane = 0; lane < 4; lane++)
            if ((writeStrobes & (1 << lane)) != 0)
                mask |= 0xffu << (lane * 8);
        _values[byteOffset] = (_values[byteOffset] & ~mask) | (data & mask);
        return true;
    }
}
