using System.Globalization;
using System.Numerics;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>Decoded source and optional wrapping offset and depth mask for a bounded RAM address.</summary>
public sealed record HwBoundedRamAddress(string Port, string? OffsetBits, string? MaskBits)
{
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
            module.Nodes.Count is < 2 or > 10 || module.Nodes.Count(n => n is HwRam1R1WNode) != 1 ||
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

            if (!operations.TryGetValue(signal, out HwOperationNode? root) ||
                root.Opcode != "and" || root.ResultType != S32 || root.Overflow != HwOverflowMode.Wrap ||
                root.Faults != HwFaultSemantics.None || root.Operands is not { Count: 2 } ||
                root.Operands.Any(string.IsNullOrEmpty) ||
                !usedOperations.Add(root.Id)) return false;
            string[] maskIds = root.Operands.Where(constants.ContainsKey).ToArray();
            string[] valueIds = root.Operands.Where(id => !constants.ContainsKey(id)).ToArray();
            if (maskIds.Length != 1 || valueIds.Length != 1 ||
                !TryConstant(maskIds[0], out BigInteger mask) ||
                mask < 0 || mask >= memory.Depth) return false;

            string source = valueIds[0];
            string? offsetBits = null;
            string? offsetConstantId = null;
            if (operations.TryGetValue(source, out HwOperationNode? add))
            {
                if (add.Opcode != "add" || add.ResultType != S32 || add.Overflow != HwOverflowMode.Wrap ||
                    add.Faults != HwFaultSemantics.None || add.Operands is not { Count: 2 } ||
                    add.Operands.Any(string.IsNullOrEmpty) ||
                    !usedOperations.Add(add.Id)) return false;
                string[] addConstants = add.Operands.Where(constants.ContainsKey).ToArray();
                string[] addInputs = add.Operands.Where(id => !constants.ContainsKey(id)).ToArray();
                if (addConstants.Length != 1 || addInputs.Length != 1 ||
                    !TryConstant(addConstants[0], out _) ||
                    !IsSignedInt32Port(addInputs[0])) return false;
                source = addInputs[0];
                offsetBits = constants[addConstants[0]].BitPattern;
                offsetConstantId = addConstants[0];
            }
            else if (!IsSignedInt32Port(source)) return false;

            address = new HwBoundedRamAddress(source, offsetBits, constants[maskIds[0]].BitPattern);
            usedConstants.Add(maskIds[0]);
            if (offsetConstantId is not null) usedConstants.Add(offsetConstantId);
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
