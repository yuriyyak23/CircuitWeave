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

        var types = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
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

        var used = new HashSet<string>(module.Ports.Select(p => p.Name)
            .Concat(module.Nodes.Select(n => n.Id)), StringComparer.Ordinal);
        string Fresh(string basis)
        {
            string candidate = basis;
            int suffix = 0;
            while (!used.Add(candidate)) candidate = basis + "_rom" + (++suffix).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return candidate;
        }

        var expanded = new List<HwNode>(module.Nodes.Count + roms.Sum(r => r.Words.Length * 3 + 1));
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

            string zeroId = Fresh(rom.Id + "_rom_zero");
            expanded.Add(new HwConstantNode(zeroId, rom.ResultType,
                new string('0', rom.ResultType.Width), rom.Origin));
            string selected = zeroId;
            int addressableCount = addressType.Width >= 8
                ? rom.Words.Length
                : Math.Min(rom.Words.Length, 1 << addressType.Width);
            for (int i = 0; i < addressableCount; i++)
            {
                string addressId = Fresh(rom.Id + "_rom_address_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                string wordId = Fresh(rom.Id + "_rom_word_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                string equalId = Fresh(rom.Id + "_rom_equal_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                string muxId = Fresh(i == addressableCount - 1 ? rom.Id : rom.Id + "_rom_select_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                string addressBits = Convert.ToString(i, 2).PadLeft(addressType.Width, '0');
                string bits = rom.Words[i];
                if (bits.Length != rom.ResultType.Width || bits.Any(c => c is not ('0' or '1')))
                    throw new InvalidDataException("ROM word does not match its result width.");
                expanded.Add(new HwConstantNode(addressId, addressType, addressBits, rom.Origin));
                expanded.Add(new HwConstantNode(wordId, rom.ResultType, bits, rom.Origin));
                expanded.Add(new HwOperationNode(equalId, "eq", [rom.Address, addressId],
                    new HwBitVectorType(1), Origin: rom.Origin));
                expanded.Add(new HwOperationNode(muxId, "mux", [equalId, wordId, selected],
                    rom.ResultType, Origin: rom.Origin));
                selected = muxId;
            }
            types[rom.Id] = rom.ResultType;
        }
        return module with { Nodes = expanded };
    }
}
