using CircuitWeave.HWIR;
using CircuitWeave.Contracts;

namespace CircuitWeave.Backend.Circt;

/// <summary>Expands bounded canonical ROM reads into the common compare/mux graph.</summary>
internal static class RomHwirExpansion
{
    public static HwModule Expand(HwModule module)
    {
        HwRomReadNode[] roms = module.Nodes.OfType<HwRomReadNode>().ToArray();
        if (roms.Length == 0) return module;

        Dictionary<string, HwBitVectorType> types = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
        foreach (HwPortContract port in module.Ports) types[port.Name] = port.Type;
        foreach (HwNode node in module.Nodes)
        {
            switch (node)
            {
                case HwConstantNode c: types[c.Id] = c.Type; break;
                case HwOperationNode o: types[o.Id] = o.ResultType; break;
                case HwMuxNode m: types[m.Id] = m.ResultType; break;
                case HwRomReadNode r: types[r.Id] = r.ResultType; break;
                case HwRegisterNode r: types[r.Id] = r.Type; break;
                case HwWireNode w: types[w.Id] = w.WireType; break;
            }
        }

        HashSet<string> used = new HashSet<string>(module.Ports.Select(p => p.Name)
            .Concat(module.Nodes.Select(n => n.Id)), StringComparer.Ordinal);
        string Fresh(string basis)
        {
            string candidate = basis;
            int suffix = 0;
            while (!used.Add(candidate)) candidate = basis + "_rom" + (++suffix).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return candidate;
        }

        List<HwNode> expanded = new List<HwNode>(module.Nodes.Count + roms.Sum(r => r.Words.Length * 3 + 1));
        foreach (HwNode node in module.Nodes)
        {
            if (node is not HwRomReadNode rom)
            {
                expanded.Add(node);
                continue;
            }
            if (rom.Words.IsDefaultOrEmpty || rom.Words.Length > 256 ||
                !types.TryGetValue(rom.Address, out HwBitVectorType addressType))
                throw new InvalidDataException("ROM read is empty, oversized, or has an unbound address.");

            if (addressType.Width < 8 && rom.Words.Length > 1 << addressType.Width)
                throw new InvalidDataException("ROM word count exceeds its address capacity.");
            HwBitVectorType unsignedAddressType = addressType with { Signedness = HwSignedness.Unsigned };
            string address = rom.Address;
            if (addressType != unsignedAddressType)
            {
                address = Fresh(rom.Id + "_rom_unsigned");
                expanded.Add(new HwOperationNode(address, "bitcast", [rom.Address],
                    unsignedAddressType, Origin: rom.Origin));
            }

            string HasAddressBelow(int limit)
            {
                string threshold = Fresh(rom.Id + "_rom_limit");
                string condition = Fresh(rom.Id + "_rom_below");
                expanded.Add(new HwConstantNode(threshold, unsignedAddressType,
                    Convert.ToString(limit, 2).PadLeft(addressType.Width, '0'), rom.Origin));
                expanded.Add(new HwOperationNode(condition, "lt_unsigned", [address, threshold],
                    new HwBitVectorType(1), Origin: rom.Origin));
                return condition;
            }

            string WordTree(int first, int end, string id)
            {
                if (end - first == 1)
                {
                    string bits = rom.Words[first];
                    if (bits.Length != rom.ResultType.Width || bits.Any(c => c is not ('0' or '1')))
                        throw new InvalidDataException("ROM word does not match its result width.");
                    expanded.Add(new HwConstantNode(id, rom.ResultType, bits, rom.Origin));
                    return id;
                }
                int mid = first + (end - first) / 2;
                string lower = WordTree(first, mid, Fresh(rom.Id + "_rom_data"));
                string upper = WordTree(mid, end, Fresh(rom.Id + "_rom_data"));
                expanded.Add(new HwOperationNode(id, "mux", [HasAddressBelow(mid), lower, upper],
                    rom.ResultType, Origin: rom.Origin));
                return id;
            }

            bool fullAddressSpace = addressType.Width <= 8 && rom.Words.Length == 1 << addressType.Width;
            // The final operation owns the original id so all consumers keep the same reference.
            if (fullAddressSpace)
                WordTree(0, rom.Words.Length, rom.Id);
            else
            {
                string data = WordTree(0, rom.Words.Length, Fresh(rom.Id + "_rom_data"));
                string zero = Fresh(rom.Id + "_rom_zero");
                expanded.Add(new HwConstantNode(zero, rom.ResultType,
                    new string('0', rom.ResultType.Width), rom.Origin));
                expanded.Add(new HwOperationNode(rom.Id, "mux",
                    [HasAddressBelow(rom.Words.Length), data, zero], rom.ResultType, Origin: rom.Origin));
            }
        }
        return module with { Nodes = expanded };
    }
}
