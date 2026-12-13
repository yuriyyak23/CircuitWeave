using System.Text.RegularExpressions;

// Independent interpreter for the two synthetic fixtures' emitted text only.
// No HWIR nodes, BIR semantics or backend opcode tables are consulted.
internal static class DiagnosticMlirOracle
{
    internal static Func<uint, uint, uint, ulong[]> Compile(string text)
    {
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        var widths = new List<int>();
        var steps = new List<Func<uint[], uint>>();
        void Define(string name, int width)
        {
            if (width is < 1 or > 32) throw new InvalidDataException(name);
            slots.Add(name, widths.Count);
            widths.Add(width);
        }
        static uint Mask(int width) => uint.MaxValue >> (32 - width);
        string[] lines = text.Split('\n', StringSplitOptions.TrimEntries);
        int start = Array.FindIndex(lines, l => l.StartsWith("hw.module @", StringComparison.Ordinal));
        foreach (Match input in Regex.Matches(lines[start], @"in (%\w+) : i(\d+)"))
            Define(input.Groups[1].Value, int.Parse(input.Groups[2].Value));
        if (slots.Count != 3) throw new InvalidDataException("Expected three inputs.");

        foreach (string line in lines.Skip(start + 1))
        {
            int[] operands = Regex.Matches(line.Split(" = ")[^1], @"%\w+")
                .Select(m => slots[m.Value]).ToArray();
            int[] types = Regex.Matches(line, @"\bi(\d+)\b")
                .Select(m => int.Parse(m.Groups[1].Value)).ToArray();
            if (line.StartsWith("hw.output ", StringComparison.Ordinal))
            {
                if (!operands.Select(i => widths[i]).SequenceEqual(types)) throw new InvalidDataException(line);
                var state = new uint[slots.Count];
                return (x, y, z) =>
                {
                    state[0] = x;
                    state[1] = y;
                    state[2] = z;
                    for (int i = 0; i < steps.Count; i++)
                        state[i + 3] = steps[i](state) & Mask(widths[i + 3]);
                    return operands.Select(i => (ulong)state[i]).ToArray();
                };
            }

            string[] fields = line.Split(' ');
            int width = types[0];
            int a = operands.ElementAtOrDefault(0), b = operands.ElementAtOrDefault(1);
            if (fields[2] == "comb.concat")
            {
                if (types.Length != 2 || widths[a] != types[0] || widths[b] != types[1])
                    throw new InvalidDataException(line);
                width += types[1];
                steps.Add(v => (v[a] << types[1]) | v[b]);
            }
            else if (fields[2] == "comb.extract")
            {
                Match extract = Regex.Match(line, @" from (0|7) : ");
                if (!extract.Success || widths[a] != width || types[1] > width)
                    throw new InvalidDataException(line);
                int offset = int.Parse(extract.Groups[1].Value);
                width = types[1];
                steps.Add(v => v[a] >> offset);
            }
            else if (fields[2] == "comb.replicate")
            {
                if (operands.Length != 1 || types.Length != 2 || widths[a] != 1 || types[1] < 1 || types[1] > 32)
                    throw new InvalidDataException("Invalid sign-fill shape: " + line);
                int fillWidth = types[1];
                width = fillWidth;
                steps.Add(v => v[a] == 0 ? 0u : Mask(fillWidth));
            }
            else if (fields[2] == "comb.extsi")
            {
                if (operands.Length != 1 || types.Length != 2 || widths[a] != types[0] ||
                    types[0] is < 1 or >= 32 || types[1] <= types[0] || types[1] > 32)
                    throw new InvalidDataException("Invalid signed extension shape: " + line);
                int sourceWidth = types[0];
                int destinationWidth = types[1];
                width = destinationWidth;
                steps.Add(v =>
                {
                    uint sourceMask = Mask(sourceWidth);
                    uint value = v[a] & sourceMask;
                    uint signBit = 1u << (sourceWidth - 1);
                    if ((value & signBit) != 0)
                        value |= uint.MaxValue << sourceWidth;
                    return value & Mask(destinationWidth);
                });
            }
            else if (fields[2] == "hw.constant")
            {
                uint literal = unchecked((uint)int.Parse(fields[3]));
                steps.Add(_ => literal);
            }
            else
            {
                bool mux = fields[2] == "comb.mux";
                if (fields[3] != "bin" || operands.Length != (mux ? 3 : 2) ||
                    widths[a] != (mux ? 1 : width) || operands.Skip(1).Any(i => widths[i] != width))
                    throw new InvalidDataException(line);
                steps.Add(fields[2] switch
                {
                    "comb.and" => v => v[a] & v[b],
                    "comb.or" => v => v[a] | v[b],
                    "comb.xor" => v => v[a] ^ v[b],
                    "comb.add" => v => unchecked(v[a] + v[b]),
                    "comb.mux" => v => v[a] != 0 ? v[b] : v[operands[2]],
                    "comb.shrs" when width == 32 => v => unchecked((uint)((int)v[a] >> (int)v[b])),
                    "comb.icmp" when fields[4] == "eq" => v => v[a] == v[b] ? 1u : 0u,
                    "comb.icmp" when fields[4] == "slt" && width == 32 =>
                        v => (int)v[a] < (int)v[b] ? 1u : 0u,
                    _ => throw new InvalidDataException(line)
                });
                if (fields[2] == "comb.icmp") width = 1;
            }
            Define(fields[0], width);
        }
        throw new InvalidDataException("No hw.output.");
    }
}
