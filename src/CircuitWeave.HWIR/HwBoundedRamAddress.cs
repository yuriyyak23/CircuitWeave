using System.Globalization;
using System.Numerics;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>Decoded source, offset and masks for a bounded RAM address.</summary>
public sealed record HwBoundedRamAddress(string Port, string? OffsetBits, string? MaskBits)
{
    // One RAM and one drive, plus up to three operations and three constants per address.
    internal const int MaximumModuleNodes = 14;
    public string? InnerMaskBits { get; init; }

    private static readonly HwBitVectorType S32 = new(32, HwSignedness.Signed);

    /// <summary>
    /// Decodes both address chains and rejects extra operations or unused constants.
    /// </summary>
    public static bool TryDecode(HwModule module, HwRam1R1WNode ram,
        out HwBoundedRamAddress read, out HwBoundedRamAddress write)
    {
        read = null!;
        write = null!;
        if (module?.Ports is null || module.Nodes is null || ram?.Contract is not { Depth: >= 2 and <= 4096 } memory ||
            (memory.Depth & (memory.Depth - 1)) != 0 ||
            module.Nodes.Count is < 2 or > MaximumModuleNodes || module.Nodes.Count(n => n is HwRam1R1WNode) != 1 ||
            !module.Nodes.Contains(ram) || module.Nodes.Any(n => n is null || string.IsNullOrEmpty(n.Id)) ||
            module.Ports.Any(p => p is null || string.IsNullOrEmpty(p.Name)) ||
            module.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != module.Ports.Count ||
            module.Nodes.Select(n => n.Id).Distinct(StringComparer.Ordinal).Count() != module.Nodes.Count)
            return false;

        var operations = module.Nodes.OfType<HwOperationNode>().ToDictionary(n => n.Id, StringComparer.Ordinal);
        var constants = module.Nodes.OfType<HwConstantNode>().ToDictionary(n => n.Id, StringComparer.Ordinal);
        var usedOperations = new HashSet<string>(StringComparer.Ordinal);
        var usedConstants = new HashSet<string>(StringComparer.Ordinal);
        var narrowType = new HwBitVectorType(BitOperations.Log2((uint)memory.Depth));

        bool Decode(string signal, out HwBoundedRamAddress address)
        {
            address = null!;
            if (string.IsNullOrEmpty(signal)) return false;
            if (module.Ports.Any(p => p.Name == signal &&
                p.Direction == HwPortDirection.Input && p.Kind == HwSignalKind.Data &&
                p.Type == narrowType))
            {
                address = new HwBoundedRamAddress(signal, null, null);
                return true;
            }

            if (!ReadAddressOperation(signal, "and", out string source, out string maskBits, out var mask) ||
                mask >= memory.Depth) return false;

            string? offsetBits = null;
            string? innerMaskBits = null;
            if (operations.ContainsKey(source))
            {
                if (!ReadAddressOperation(source, "add", out source, out offsetBits, out var offset))
                    return false;
                if (operations.ContainsKey(source))
                {
                    if (!ReadAddressOperation(source, "and", out source, out innerMaskBits, out var innerMask) ||
                        innerMask >= memory.Depth) return false;

                    // BIR stores the offset as raw Int32 bits. The inner mask
                    // bounds the input to [0, innerMask] before the addition.
                    int delta = unchecked((int)(uint)offset);
                    if (delta == 0 || (long)delta + (int)innerMask > int.MaxValue) return false;
                }
            }
            if (!IsSignedInt32Port(source)) return false;

            address = new HwBoundedRamAddress(source, offsetBits, maskBits) { InnerMaskBits = innerMaskBits };
            return true;
        }

        bool ReadAddressOperation(string signal, string opcode, out string input,
            out string bits, out BigInteger constantValue)
        {
            input = bits = "";
            constantValue = default;
            if (!operations.TryGetValue(signal, out var operation) || operation.Opcode != opcode ||
                operation.ResultType != S32 || operation.Overflow != HwOverflowMode.Wrap ||
                operation.Faults != HwFaultSemantics.None ||
                operation.Operands is not [var first, var second] ||
                string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second) || !usedOperations.Add(signal))
                return false;

            if (constants.ContainsKey(first)) (first, second) = (second, first);
            if (constants.ContainsKey(first) || !TryConstant(second, out constantValue)) return false;
            input = first;
            bits = constants[second].BitPattern;
            usedConstants.Add(second);
            return true;
        }

        bool TryConstant(string id, out BigInteger value)
        {
            value = default;
            if (!constants.TryGetValue(id, out HwConstantNode? constant) || constant.Type != S32 ||
                constant.BitPattern is not { Length: 32 } || constant.BitPattern.Any(c => c is not ('0' or '1')))
                return false;
            return BigInteger.TryParse(constant.BitPattern, NumberStyles.BinaryNumber,
                CultureInfo.InvariantCulture, out value);
        }

        bool IsSignedInt32Port(string name) => module.Ports.Count(p => p.Name == name &&
            p.Direction == HwPortDirection.Input && p.Kind == HwSignalKind.Data && p.Type == S32) == 1;

        if (!Decode(ram.ReadAddress, out HwBoundedRamAddress decodedRead) ||
            !Decode(ram.WriteAddress, out HwBoundedRamAddress decodedWrite) ||
            usedOperations.Count != operations.Count || usedConstants.Count != constants.Count ||
            module.Nodes.Any(n => n is not (HwRam1R1WNode or HwOutputDriveNode or HwOperationNode or HwConstantNode)))
            return false;
        read = decodedRead;
        write = decodedWrite;
        return true;
    }
}
