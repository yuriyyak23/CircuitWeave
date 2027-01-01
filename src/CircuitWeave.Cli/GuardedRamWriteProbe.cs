using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Cli;

/// <summary>Samples the native register-bank write selection at the active edge.</summary>
internal sealed record GuardedRamWriteProbe(int Bank, int Cells, HwModule Module, byte[] Rtl)
{
    internal byte[]? ResetBank { get; init; }
    internal static string PortName(int chunk) => "cw_write_" + chunk.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static GuardedRamWriteProbe Create(HwModule original, byte[] native, int bank, int cells, bool stateProbe = false)
    {
        const string wrapper = "cw_guarded_ram_probe";
        const string instance = "cw_probe_dut";
        static bool Safe(string s) => !string.IsNullOrEmpty(s) && s.Length <= 128 &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        static string Id(string s) => "\\" + s + " ";
        static void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException("FG14-RAM-PROBE: Unsupported native register-bank graph.");
        }

        Require(bank >= 0 && cells is > 0 and <= 16 && native is { Length: > 0 and <= 8_388_608 } &&
            Safe(original.Name) && original.Name != wrapper && original.Instances.Count == 0 &&
            original.Ports.All(p => Safe(p.Name) && p.Direction is HwPortDirection.Input or HwPortDirection.Output &&
                p.Type.Width is >= 1 and <= 64 && !p.Type.FourState));
        var ports = original.Ports.ToList();
        var names = ports.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        Require(names.Count == ports.Count && !names.Contains(instance));
        var nodes = original.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        Require(nodes.Keys.All(Safe));
        string bankPrefix = FormattableString.Invariant($"cw_mem_{bank}_");
        Require(nodes.Values.OfType<HwRegisterNode>().Count(reg => reg.Id.StartsWith(bankPrefix, StringComparison.Ordinal)) == cells);
        var types = ports.ToDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
        foreach (var node in original.Nodes)
        {
            HwBitVectorType? type = node switch
            {
                HwRegisterNode r => r.Type, HwMuxNode m => m.ResultType,
                HwOperationNode o => o.ResultType, HwConstantNode c => c.Type,
                HwRomReadNode r => r.ResultType, _ => null
            };
            if (type is not null) Require(types.TryAdd(node.Id, type));
        }
        bool Width(string id, int width) => types.TryGetValue(id, out var type) && type.Width == width && !type.FourState;
        var chains = new List<List<HwMuxNode>>();
        string? clock = null, reset = null, enable = null;
        for (int cell = 0; cell < cells; cell++)
        {
            string id = FormattableString.Invariant($"cw_mem_{bank}_{cell}");
            Require(nodes.GetValueOrDefault(id) is HwRegisterNode);
            var reg = (HwRegisterNode)nodes[id];
            Require(reg.Type == new HwBitVectorType(8) && reg.Enable is not null &&
                reg.Reset is { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } &&
                reg.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold);
            clock ??= reg.Clock; reset ??= reg.Reset!.Signal; enable ??= reg.Enable;
            Require(clock == reg.Clock && reset == reg.Reset!.Signal && enable == reg.Enable);
            var chain = new List<HwMuxNode>();
            string wire = reg.NextValue;
            while (wire != id)
            {
                Require(chain.Count < 2 && nodes.GetValueOrDefault(wire) is HwMuxNode);
                var mux = (HwMuxNode)nodes[wire];
                Require(mux.ResultType == reg.Type && Width(mux.Condition, 1) && Width(mux.WhenTrue, 8));
                chain.Add(mux);
                wire = mux.WhenFalse;
            }
            chains.Add(chain);
        }
        bool Input(string? name) => name is not null && ports.Any(p => p.Name == name &&
            p.Direction == HwPortDirection.Input && p.Type.Width == 1);
        Require(Input(clock) && Input(reset) && Input(enable) && clock != reset && clock != enable && reset != enable);
        int chunks = (cells + 5) / 6;
        for (int chunk = 0; chunk < chunks; chunk++)
        {
            string name = PortName(chunk);
            Require(names.Add(name) && !nodes.ContainsKey(name));
            ports.Add(new(name, HwPortDirection.Output, new HwBitVectorType(10 * Math.Min(6, cells - 6 * chunk))));
        }

        string Ref(string id) => instance + "." + Id(id);
        var sv = new StringBuilder();
        sv.Append("\nmodule ").Append(wrapper).Append('(');
        sv.Append(string.Join(", ", ports.Select(p =>
            (p.Direction == HwPortDirection.Input ? "input wire " : "output wire ") +
            FormattableString.Invariant($"[{p.Type.Width - 1}:0] ") + Id(p.Name))));
        sv.Append(");\n  ").Append(Id(original.Name)).Append(instance).Append(" (");
        sv.Append(string.Join(", ", original.Ports.Select(p => "." + Id(p.Name) + "(" + Id(p.Name) + ")")));
        sv.Append(");\n");
        for (int chunk = 0; chunk < chunks; chunk++)
        {
            string name = PortName(chunk);
            int width = 10 * Math.Min(6, cells - 6 * chunk);
            string sampled = name + "_sample";
            Require(names.Add(sampled) && !nodes.ContainsKey(sampled));
            sv.Append(FormattableString.Invariant($"  logic [{width - 1}:0] ")).Append(sampled).Append(";\n  assign ")
                .Append(name).Append(" = ");
            if (stateProbe)
            {
                var fields = Enumerable.Range(0, width / 10).Reverse().Select(i =>
                    FormattableString.Invariant($"{{{sampled}[{10 * i + 8} +: 2], {Ref($"cw_mem_{bank}_{6 * chunk + i}")}}}"));
                sv.Append('{').AppendJoin(", ", fields).Append('}');
            }
            else sv.Append(sampled);
            sv.Append(";\n  always_ff @(posedge ")
                .Append(Id(clock!)).Append(") begin\n    if (").Append(Id(reset!)).Append(" || !")
                .Append(Id(enable!)).Append(") ").Append(sampled).Append(" <= '0;\n    else begin\n");
            for (int i = 0; i < Math.Min(6, cells - 6 * chunk); i++)
            {
                var chain = chains[6 * chunk + i];
                string any = chain.Count == 0 ? "1'b0" : string.Join(" | ", chain.Select(m => Ref(m.Condition)));
                string both = chain.Count == 2 ? "(" + Ref(chain[0].Condition) + " & " + Ref(chain[1].Condition) + ")" : "1'b0";
                string data = "8'b0";
                for (int j = chain.Count - 1; j >= 0; j--)
                    data = "(" + Ref(chain[j].Condition) + " ? " + Ref(chain[j].WhenTrue) + " : " + data + ")";
                sv.Append(FormattableString.Invariant($"      {sampled}[{10 * i} +: 10] <= {{"))
                    .Append(both).Append(", (").Append(any).Append("), ").Append(data).Append("};\n");
            }
            sv.Append("    end\n  end\n");
        }
        sv.Append("endmodule\n");
        byte[] suffix = Encoding.UTF8.GetBytes(sv.ToString());
        byte[] rtl = new byte[checked(native.Length + suffix.Length)];
        native.CopyTo(rtl, 0);
        suffix.CopyTo(rtl, native.Length);
        var module = new HwModule(wrapper, wrapper, ports, [], []);
        return new(bank, cells, module, rtl)
        {
            ResetBank = stateProbe ? Enumerable.Range(0, cells).Select(cell =>
                Convert.ToByte(((HwRegisterNode)nodes[FormattableString.Invariant($"cw_mem_{bank}_{cell}")]).Reset!.Value, 2)).ToArray() : null
        };
    }
}
