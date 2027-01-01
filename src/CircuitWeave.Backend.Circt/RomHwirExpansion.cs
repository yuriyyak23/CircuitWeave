using CircuitWeave.HWIR;
using CircuitWeave.Contracts;

namespace CircuitWeave.Backend.Circt;

/// <summary>Chooses a bounded, combinational emission view of canonical ROM reads.</summary>
internal static class RomHwirExpansion
{
    public static HwModule Expand(HwModule module) =>
        Expand(module, FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances - module.Instances.Count,
            "HWC0712", default);

    internal static HwModule Expand(HwModule module, int maxNodes, string refusal, CancellationToken token)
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

        HashSet<string> used = new(module.Ports.Select(p => p.Name)
            .Concat(module.Nodes.Select(n => n.Id)).Concat(module.Instances.Select(i => i.Id))
            .Concat(module.Instances.SelectMany(i => i.PortConnections.Values)), StringComparer.Ordinal);
        int serial = 0;
        string Fresh()
        {
            string candidate;
            do
            {
                candidate = "cw_rom_" + (serial++).ToString(System.Globalization.CultureInfo.InvariantCulture);
            } while (!used.Add(candidate));
            return candidate;
        }

        // Canonical identity is independent of the order of the input nodes.
        // Assign helper names and choose the first producer in ordinal order.
        List<HwNode> expanded = module.Nodes.Where(n => n is not HwRomReadNode).ToList();
        int required = expanded.Count;
        Dictionary<(string Address, HwBitVectorType Type, string Image), string> producers = [];
        foreach (var rom in roms.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (!types.TryGetValue(rom.Address, out var addressType) ||
                addressType.Width is < 1 or > 64 || rom.ResultType.Width is < 1 or > 64 ||
                addressType.FourState || rom.ResultType.FourState)
                throw new CirctScalarCandidateException(refusal, "Expected a bound, two-state ROM with widths 1..64.");

            RomDecisionPlan plan = RomDecisionPlan.Choose(rom.Words, addressType.Width, rom.ResultType.Width,
                rom.ResultType.Signedness == HwSignedness.Signed);
            // Exact width was checked for every word, so the concatenation
            // uniquely identifies both the word count and all word boundaries.
            var key = (rom.Address, rom.ResultType, string.Concat((IEnumerable<string>)rom.Words));
            if (producers.TryGetValue(key, out var producer))
            {
                if (++required > maxNodes)
                    throw new CirctScalarCandidateException(refusal, "Shared ROM result exceeds the module budget.");
                expanded.Add(new HwOperationNode(rom.Id, "bitcast", [producer], rom.ResultType, Origin: rom.Origin));
                continue;
            }
            producers.Add(key, rom.Id);
            var unsigned = addressType with { Signedness = HwSignedness.Unsigned };
            bool cast = addressType != unsigned && plan.Steps[plan.Root].Word is null;
            int cost = (plan.AddressOpcode is null ? plan.NodeCount : plan.AddressCost) + (cast ? 1 : 0);
            if (cost > maxNodes - required)
                throw new CirctScalarCandidateException(refusal,
                    $"Combinational ROM expansion exceeds the {maxNodes}-node module budget.");
            required += cost;
            int before = expanded.Count;
            string address = rom.Address;
            if (cast)
            {
                address = Fresh();
                expanded.Add(new HwOperationNode(address, "bitcast", [rom.Address], unsigned, Origin: rom.Origin));
            }

            string Literal(int value)
            {
                string name = Fresh();
                expanded.Add(new HwConstantNode(name, unsigned,
                    Convert.ToString(value, 2).PadLeft(unsigned.Width, '0'), rom.Origin));
                return name;
            }

            string? zero = null;
            Dictionary<int, string> predicates = [];
            string Predicate(int test)
            {
                if (predicates.TryGetValue(test, out string? known)) return known;
                string result = Fresh();
                if (test == 1 && unsigned.Width == 1)
                    expanded.Add(new HwOperationNode(result, "eq", [address, Literal(0)],
                        new HwBitVectorType(1), Origin: rom.Origin));
                else if (test > 0)
                    expanded.Add(new HwOperationNode(result, "lt_unsigned", [address, Literal(test)],
                        new HwBitVectorType(1), Origin: rom.Origin));
                else
                {
                    string masked = Fresh();
                    expanded.Add(new HwOperationNode(masked, "and", [address, Literal(1 << ~test)],
                        unsigned, Origin: rom.Origin));
                    zero ??= Literal(0);
                    expanded.Add(new HwOperationNode(result, "eq", [masked, zero],
                        new HwBitVectorType(1), Origin: rom.Origin));
                }
                predicates.Add(test, result);
                return result;
            }

            if (plan.AddressOpcode is { } opcode)
            {
                var word = rom.ResultType with { Signedness = HwSignedness.Unsigned };
                bool full = unsigned.Width <= 8 && rom.Words.Length == 1 << unsigned.Width;
                string index = address;
                if (unsigned.Width != word.Width)
                {
                    index = Fresh();
                    expanded.Add(new HwOperationNode(index, unsigned.Width < word.Width ? "zext" : "trunc",
                        [address], word, Origin: rom.Origin));
                }
                if (plan.AddressSelectorBits is { } selectorBits)
                {
                    string selector = Fresh();
                    expanded.Add(new HwConstantNode(selector, word, selectorBits, rom.Origin));
                    string selected = Fresh();
                    expanded.Add(new HwOperationNode(selected, "and", [index, selector], word, Origin: rom.Origin));
                    index = selected;
                }
                if (plan.AddressMultiplier is { } multiplier)
                {
                    string literal = Fresh();
                    expanded.Add(new HwConstantNode(literal, word,
                        Convert.ToString(unchecked((long)multiplier), 2).PadLeft(word.Width, '0'), rom.Origin));
                    string scaled = Fresh();
                    expanded.Add(new HwOperationNode(scaled, "mul", [index, literal], word, Origin: rom.Origin));
                    index = scaled;
                }
                string basis = Fresh();
                expanded.Add(new HwConstantNode(basis, word, plan.AddressMaskBits ?? rom.Words[0], rom.Origin));
                string data = full && word == rom.ResultType ? rom.Id : Fresh();
                expanded.Add(new HwOperationNode(data, opcode, [basis, index], word, Origin: rom.Origin));
                if (word != rom.ResultType)
                {
                    string signed = full ? rom.Id : Fresh();
                    expanded.Add(new HwOperationNode(signed, "bitcast", [data], rom.ResultType, Origin: rom.Origin));
                    data = signed;
                }
                if (!full)
                {
                    // Compare the original unsigned address before narrowing.
                    string fallback = Fresh();
                    expanded.Add(new HwConstantNode(fallback, rom.ResultType, new string('0', word.Width), rom.Origin));
                    expanded.Add(new HwOperationNode(rom.Id, "mux",
                        [Predicate(rom.Words.Length), data, fallback], rom.ResultType, Origin: rom.Origin));
                }
            }
            else
            {
                // Interned children precede their parents. Keep the public result
                // identity on the root even when the entire image is constant.
                string[] ids = new string[plan.Steps.Count];
                for (int i = 0; i < ids.Length; i++)
                {
                    var step = plan.Steps[i];
                    ids[i] = i == plan.Root ? rom.Id : Fresh();
                    if (step.Word is { } bits)
                        expanded.Add(new HwConstantNode(ids[i], rom.ResultType, bits, rom.Origin));
                    else
                        expanded.Add(new HwOperationNode(ids[i], "mux",
                            [Predicate(step.Test), ids[step.Low], ids[step.High]], rom.ResultType, Origin: rom.Origin));
                }
            }
            if (expanded.Count - before != cost)
                throw new CirctScalarCandidateException(refusal, "ROM expansion disagrees with its node budget.");
        }
        return module with { Nodes = expanded };
    }
}
