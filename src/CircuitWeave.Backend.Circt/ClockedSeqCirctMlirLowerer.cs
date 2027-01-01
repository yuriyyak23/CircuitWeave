using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>Candidate MLIR for synchronous registers with typed next-state logic.</summary>
internal sealed class ClockedSeqCirctMlirLowerer : IHardwareMlirLowerer
{
    private const int MaximumNodes = 512;

    public HardwareMlirModule LowerToMlir(HwValidatedDesign candidate, HardwareBackendOptions options,
        CancellationToken cancellationToken = default) => Lower(candidate, options, null, cancellationToken);

    internal HardwareMlirModule LowerGuardedRamProbeToMlir(HwValidatedDesign candidate, HardwareBackendOptions options,
        int bank, int cells, CancellationToken token, bool stateProbe = false, bool intentProbe = false) =>
        Lower(candidate, options, (bank, cells), token, stateProbe, intentProbe);

    private HardwareMlirModule Lower(HwValidatedDesign candidate, HardwareBackendOptions options,
        (int Bank, int Cells)? probe, CancellationToken cancellationToken, bool stateProbe = false, bool intentProbe = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        static CirctScalarCandidateException Refusal(string reason) => new("HWC0710", reason);
        if (intentProbe && (!stateProbe || probe is null))
            throw Refusal("Intent probe requires a guarded RAM state probe.");
        if (options.BackendId != "circt-cli" || candidate.Design.Modules.Count != 1)
            throw Refusal("Expected one clocked module and explicit circt-cli backend.");
        HwModule original = candidate.Design.Modules.Single();
        if (original.Ports.Count is < 4 or > 64 || original.Nodes.Count is < 2 or > MaximumNodes || original.Instances.Count != 0)
            throw Refusal("Clocked module exceeds interface or graph limits.");
        // The native SV emitter and CIRCT must preserve the same unescaped names.
        if (!ScalarCirctMlirLowerer.SafeName(original.Name) ||
            original.Ports.Any(port => !ScalarCirctMlirLowerer.SafeName(port.Name)))
            throw Refusal("Clocked module and ports require safe unescaped SystemVerilog identifiers.");
        string[] portOrder = original.Ports.Select(port => port.Name).ToArray();
        var serializer = new CanonicalHwirSerializer();
        byte[] bytes = serializer.Serialize(candidate);
        HwValidationResult check = new FailClosedHardwareIrValidator().Validate(serializer.Deserialize(bytes), cancellationToken);
        if (!check.Accepted || check.Validated is null || check.Validated.CanonicalDigest != candidate.CanonicalDigest)
            throw Refusal("Invalid or changed HWIR identity.");
        bool transaction = check.Validated.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm;
        bool fixedPipeline = check.Validated.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.FixedPipeline;
        HwTransactionFsmInterface? transactionInterface = check.Validated.TransactionFsm;
        if (transaction && transactionInterface is null)
            throw Refusal("Missing validated transaction interface.");
        HwFixedPipelineInterface? pipelineInterface = check.Validated.FixedPipeline;
        if (fixedPipeline && pipelineInterface is null)
            throw Refusal("Missing validated fixed-pipeline interface.");
        if (probe is not null && (!transaction || probe.Value.Bank < 0 || probe.Value.Cells is < 1 or > 16))
            throw Refusal("Unsupported guarded RAM probe.");
        // Keep canonical HWIR as the source identity. Expand only the private emission view.
        HwModule module = RomHwirExpansion.Expand(check.Validated.Design.Modules.Single(),
            MaximumNodes, "HWC0710", cancellationToken);
        var registers = module.Nodes.OfType<HwRegisterNode>().OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
        var drives = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
        bool unsupportedCounts = transaction ? registers.Length is < 1 or > 128 || drives.Length != 2 :
            fixedPipeline ? registers.Length is < 1 or > 128 || drives.Length is < 1 or > 64 :
            registers.Length is < 1 or > 17 || drives.Length != registers.Length;
        if (unsupportedCounts ||
            module.ClockDomains is not { Count: 1 } domains || domains[0].Edge != HwClockEdge.Rising)
            throw Refusal("Unsupported synchronous register or output count.");
        HwPortContract? Port(string name) => module.Ports.SingleOrDefault(p => p.Name == name);
        static bool BitInput(HwPortContract? p, HwSignalKind kind) =>
            p is { Direction: HwPortDirection.Input, Type.Width: 1, Type.FourState: false } && p.Kind == kind;
        string clockName = registers[0].Clock;
        string? resetName = registers[0].Reset?.Signal;
        if (resetName is null || !BitInput(Port(clockName), HwSignalKind.Clock) ||
            !BitInput(Port(resetName), HwSignalKind.Reset) || clockName == resetName)
            throw Refusal("Unsupported clock or reset interface.");
        var registerById = registers.ToDictionary(r => r.Id, StringComparer.Ordinal);
        foreach (var register in registers)
        {
            if (register.Clock != clockName ||
                register.Reset is not { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } reset ||
                reset.Signal != resetName || register.Enable is null ||
                !BitInput(Port(register.Enable), HwSignalKind.Data) ||
                register.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold || register.InitialValue is not null ||
                register.Type.Width is < 1 or > 64 || register.Type.FourState ||
                reset.Value.Length != register.Type.Width || reset.Value.Any(c => c is not ('0' or '1')))
                throw Refusal("Unsupported register, reset or enable policy.");
        }
        if (transaction && (transactionInterface!.ClockPort != clockName ||
            registers.Any(r => r.Enable != transactionInterface.EnablePort) ||
            !drives.Any(d => d.OutputPort == transactionInterface.CompletionPort)))
            throw Refusal("Transaction controls or completion differ from validated metadata.");
        if (fixedPipeline && (registers.Any(r => r.Enable != pipelineInterface!.EnablePort) ||
            pipelineInterface!.ValidStages.IsDefaultOrEmpty ||
            !drives.Any(d => d.OutputPort == HwClockedProfiles.ValidOutput)))
            throw Refusal("Fixed-pipeline controls or valid output differ from validated metadata.");
        if (drives.Select(d => d.Value).Distinct(StringComparer.Ordinal).Count() != drives.Length ||
            drives.Any(d => !registerById.TryGetValue(d.Value, out var r) ||
                Port(d.OutputPort) is not { Direction: HwPortDirection.Output, Kind: HwSignalKind.Data } p || p.Type != r.Type) ||
            module.Ports.Count(p => p.Direction == HwPortDirection.Output) != drives.Length ||
            module.Ports.Any(p => p.Type.FourState || p.Type.Width is < 1 or > 64 ||
                (p.Name != clockName && p.Name != resetName &&
                 (p.Kind != HwSignalKind.Data || p.Direction == HwPortDirection.InOut))))
            throw Refusal("Unsupported registered output or data interface.");
        if (portOrder.Distinct(StringComparer.Ordinal).Count() != portOrder.Length || portOrder.Any(name => Port(name) is null))
            throw Refusal("Port order differs from frozen interface.");
        // Use the original names as SSA identifiers, and choose a disjoint internal prefix.
        string prefix = "cw_seq_";
        while (module.Ports.Any(p => p.Name.StartsWith(prefix, StringComparison.Ordinal))) prefix += "_";
        List<(string Name, int Width)> probePorts = [];
        List<List<HwMuxNode>> probeChains = [];
        if (probe is { } spec)
        {
            string bankPrefix = FormattableString.Invariant($"cw_mem_{spec.Bank}_");
            var bankRegisters = registers.Where(r => r.Id.StartsWith(bankPrefix, StringComparison.Ordinal)).ToArray();
            if (bankRegisters.Length != spec.Cells) throw Refusal("Probe requires the exact complete bank.");
            var nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            var types = module.Ports.ToDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
            foreach (var node in module.Nodes)
            {
                HwBitVectorType? type = node switch
                {
                    HwRegisterNode r => r.Type, HwMuxNode m => m.ResultType,
                    HwOperationNode o => o.ResultType, HwConstantNode c => c.Type, _ => null
                };
                if (type is not null) types.Add(node.Id, type);
            }
            for (int cell = 0; cell < spec.Cells; cell++)
            {
                string id = FormattableString.Invariant($"cw_mem_{spec.Bank}_{cell}");
                if (nodes.GetValueOrDefault(id) is not HwRegisterNode r || r.Type != new HwBitVectorType(8) ||
                    r.Enable != transactionInterface!.EnablePort || r.Reset?.Signal != resetName)
                    throw Refusal("Invalid probe cell register.");
                List<HwMuxNode> chain = [];
                string wire = r.NextValue;
                while (wire != id)
                {
                    if (chain.Count >= 2 || nodes.GetValueOrDefault(wire) is not HwMuxNode mux ||
                        mux.ResultType != r.Type || types.GetValueOrDefault(mux.Condition) != new HwBitVectorType(1) ||
                        types.GetValueOrDefault(mux.WhenTrue) != r.Type)
                        throw Refusal("Invalid probe cell write chain.");
                    chain.Add(mux);
                    wire = mux.WhenFalse;
                }
                probeChains.Add(chain);
            }
            for (int chunk = 0; chunk < (spec.Cells + 5) / 6; chunk++)
            {
                string name = "cw_write_" + chunk.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (types.ContainsKey(name)) throw Refusal("Probe port collides with graph.");
                probePorts.Add((name, 10 * Math.Min(6, spec.Cells - 6 * chunk)));
            }
            if (intentProbe)
            {
                if (types.ContainsKey("cw_write_intent")) throw Refusal("Probe port collides with graph.");
                probePorts.Add(("cw_write_intent", 14));
            }
            if (module.Ports.Count + probePorts.Count > 64 ||
                module.Ports.Where(p => p.Direction == HwPortDirection.Output).Sum(p => p.Type.Width) +
                probePorts.Sum(p => p.Width) > 256)
                throw Refusal("Probe exceeds output or port budget.");
        }
        string ports = string.Join(", ", portOrder.Select(name => Port(name)!).Select(p => p.Direction == HwPortDirection.Input
            ? FormattableString.Invariant($"in %{p.Name} : i{p.Type.Width}") : FormattableString.Invariant($"out {p.Name} : i{p.Type.Width}"))
            .Concat(probePorts.Select(p => FormattableString.Invariant($"out {p.Name} : i{p.Width}"))));
        var lines = new StringBuilder();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var port in module.Ports.Where(p => p.Direction == HwPortDirection.Input))
            values.Add(port.Name, "%" + port.Name);
        // All right-hand sides see the previous state, including cross-register feedback.
        for (int i = 0; i < registers.Length; i++)
            values.Add(registers[i].Id, "%" + prefix + "q" + (registers.Length == 1 ? "" : i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        int serial = 0;
        string Fresh() => "%" + prefix + "v" + (serial++).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var pending = module.Nodes.Where(n => n is not (HwRegisterNode or HwOutputDriveNode)).OrderBy(n => n.Id, StringComparer.Ordinal).ToList();
        while (pending.Count != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool progress = false;
            foreach (var node in pending.ToArray())
            {
                string[] deps = node switch
                {
                    HwConstantNode => [],
                    HwOperationNode op => op.Operands.ToArray(),
                    HwMuxNode mux => [mux.Condition, mux.WhenTrue, mux.WhenFalse],
                    _ => throw Refusal("Unsupported clocked combinational node.")
                };
                if (deps.Any(d => !values.ContainsKey(d))) continue;
                string[] args = deps.Select(d => values[d]).ToArray();
                string id = Fresh();
                if (node is HwConstantNode constant)
                {
                    if (constant.Type.FourState || constant.Type.Width is < 1 or > 64)
                        throw Refusal("Unsupported constant type.");
                    lines.AppendLine(FormattableString.Invariant($"    {id} = hw.constant {Convert.ToUInt64(constant.BitPattern, 2)} : i{constant.Type.Width}"));
                }
                else if (node is HwMuxNode mux)
                {
                    if (mux.ResultType.FourState || mux.ResultType.Width is < 1 or > 64) throw Refusal("Unsupported mux type.");
                    lines.AppendLine(FormattableString.Invariant($"    {id} = comb.mux bin {args[0]}, {args[1]}, {args[2]} : i{mux.ResultType.Width}"));
                }
                else if (node is HwOperationNode op)
                {
                    int widthOut = op.ResultType.Width;
                    if (op.ResultType.FourState || widthOut is < 1 or > 64 ||
                        op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None)
                        throw Refusal("Unsupported clocked operation type or effects.");
                    int InputWidth(string name) => module.Ports.FirstOrDefault(p => p.Name == name)?.Type.Width ??
                        module.Nodes.First(n => n.Id == name) switch
                        {
                            HwRegisterNode r => r.Type.Width,
                            HwConstantNode c => c.Type.Width,
                            HwOperationNode o => o.ResultType.Width,
                            HwMuxNode m => m.ResultType.Width,
                            _ => throw Refusal("Missing operand type.")
                        };
                    if (op.Opcode is "add" or "sub" or "mul" or "and" or "or" or "xor" && args.Length == 2)
                        lines.AppendLine(FormattableString.Invariant($"    {id} = comb.{op.Opcode} bin {args[0]}, {args[1]} : i{widthOut}"));
                    else if (op.Opcode is "shl32_mask5" or "lshr32_mask5" or "ashr32_mask5" or
                             "shl64_mask6" or "lshr64_mask6" or "ashr64_mask6" && args.Length == 2)
                    {
                        int shiftWidth = op.Opcode.EndsWith("32_mask5", StringComparison.Ordinal) ? 32 : 64;
                        int maskWidth = shiftWidth == 32 ? 5 : 6;
                        if (op.ResultType != new HwBitVectorType(shiftWidth) ||
                            InputWidth(deps[0]) != shiftWidth || InputWidth(deps[1]) != shiftWidth)
                            throw Refusal("Unsupported masked shift type.");

                        // C# masks the shift count before shifting. CIRCT shifts use
                        // the full operand, so explicitly zero the upper count bits.
                        string low = Fresh();
                        string zero = Fresh();
                        string masked = Fresh();
                        int upperWidth = shiftWidth - maskWidth;
                        lines.AppendLine(FormattableString.Invariant($"    {low} = comb.extract {args[1]} from 0 : (i{shiftWidth}) -> i{maskWidth}"));
                        lines.AppendLine(FormattableString.Invariant($"    {zero} = hw.constant 0 : i{upperWidth}"));
                        lines.AppendLine(FormattableString.Invariant($"    {masked} = comb.concat {zero}, {low} : i{upperWidth}, i{maskWidth}"));
                        string shift = op.Opcode switch
                        {
                            "shl32_mask5" or "shl64_mask6" => "shl",
                            "lshr32_mask5" or "lshr64_mask6" => "shru",
                            _ => "shrs"
                        };
                        lines.AppendLine(FormattableString.Invariant($"    {id} = comb.{shift} bin {args[0]}, {masked} : i{shiftWidth}"));
                    }
                    else if (op.Opcode is "eq" or "lt_signed" or "lt_unsigned" && args.Length == 2)
                        lines.AppendLine(FormattableString.Invariant($"    {id} = comb.icmp bin {(op.Opcode == "eq" ? "eq" : op.Opcode == "lt_signed" ? "slt" : "ult")} {args[0]}, {args[1]} : i{InputWidth(deps[0])}"));
                    else if (op.Opcode == "mux" && args.Length == 3)
                        lines.AppendLine(FormattableString.Invariant($"    {id} = comb.mux bin {args[0]}, {args[1]}, {args[2]} : i{widthOut}"));
                    else if (op.Opcode == "not" && args.Length == 1)
                    {
                        string ones = Fresh();
                        lines.AppendLine(FormattableString.Invariant($"    {ones} = hw.constant -1 : i{widthOut}"));
                        lines.AppendLine(FormattableString.Invariant($"    {id} = comb.xor bin {args[0]}, {ones} : i{widthOut}"));
                    }
                    else if (op.Opcode == "bitcast" && args.Length == 1 && InputWidth(deps[0]) == widthOut)
                    {
                        values.Add(node.Id, args[0]);
                        pending.Remove(node);
                        progress = true;
                        continue;
                    }
                    else if (op.Opcode == "trunc" && args.Length == 1)
                        lines.AppendLine(FormattableString.Invariant($"    {id} = comb.extract {args[0]} from 0 : (i{InputWidth(deps[0])}) -> i{widthOut}"));
                    else if (op.Opcode is "sext" or "zext" && args.Length == 1 && widthOut > InputWidth(deps[0]))
                    {
                        int inputWidth = InputWidth(deps[0]);
                        int extension = widthOut - inputWidth;
                        string fill = Fresh();
                        if (op.Opcode == "zext")
                            lines.AppendLine(FormattableString.Invariant($"    {fill} = hw.constant 0 : i{extension}"));
                        else
                        {
                            string sign = Fresh();
                            lines.AppendLine(FormattableString.Invariant($"    {sign} = comb.extract {args[0]} from {inputWidth - 1} : (i{inputWidth}) -> i1"));
                            lines.AppendLine(FormattableString.Invariant($"    {fill} = comb.replicate {sign} : (i1) -> i{extension}"));
                        }
                        lines.AppendLine(FormattableString.Invariant($"    {id} = comb.concat {fill}, {args[0]} : i{extension}, i{inputWidth}"));
                    }
                    else throw Refusal("Unsupported clocked operation.");
                }
                values.Add(node.Id, id);
                pending.Remove(node);
                progress = true;
            }
            if (!progress) throw Refusal("Missing or cyclic combinational dependency.");
        }
        var header = new StringBuilder(FormattableString.Invariant($"module {{\n  hw.module @{module.Name}({ports}) {{\n    %{prefix}clock = seq.to_clock %{clockName}\n"));
        var state = new StringBuilder();
        for (int i = 0; i < registers.Length; i++)
        {
            var register = registers[i];
            if (!values.TryGetValue(register.NextValue, out var next))
                throw Refusal("Missing next-state value.");
            string resetId = "%" + prefix + "reset" + (registers.Length == 1 ? "" : i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            BigInteger resetValue = BigInteger.Zero;
            foreach (char bit in register.Reset!.Value)
                resetValue = (resetValue << 1) + (bit == '1' ? 1 : 0);
            header.Append(FormattableString.Invariant($"    {resetId} = hw.constant {resetValue} : i{register.Type.Width}\n"));
            state.Append(FormattableString.Invariant($"    {values[register.Id]} = seq.compreg.ce {next}, %{prefix}clock, %{register.Enable} reset %{resetName}, {resetId} : i{register.Type.Width}\n"));
        }
        var outputPorts = portOrder.Select(name => Port(name)!).Where(port => port.Direction == HwPortDirection.Output).ToArray();
        var driveByPort = drives.ToDictionary(d => d.OutputPort, StringComparer.Ordinal);
        List<string> outputValueList = outputPorts.Select(port => values[driveByPort[port.Name].Value]).ToList();
        List<string> outputTypeList = outputPorts.Select(port => FormattableString.Invariant($"i{port.Type.Width}")).ToList();
        if (probe is not null)
        {
            string Emit(string expression)
            {
                string id = Fresh();
                lines.Append("    ").Append(id).Append(" = ").Append(expression).Append('\n');
                return id;
            }
            string one = Emit("hw.constant 1 : i1");
            string zeroBit = Emit("hw.constant 0 : i1");
            string zeroByte = Emit("hw.constant 0 : i8");
            string disabled = Emit($"comb.xor bin %{transactionInterface!.EnablePort}, {one} : i1");
            string clear = Emit($"comb.or bin %{resetName}, {disabled} : i1");
            for (int chunk = 0; chunk < (probeChains.Count + 5) / 6; chunk++)
            {
                int count = Math.Min(6, probeChains.Count - 6 * chunk);
                List<string> fields = [];
                for (int i = 0; i < count; i++)
                {
                    var chain = probeChains[6 * chunk + i];
                    string any = chain.Count == 0 ? zeroBit : values[chain[0].Condition];
                    string both = zeroBit;
                    if (chain.Count == 2)
                    {
                        string second = values[chain[1].Condition];
                        both = Emit($"comb.and bin {any}, {second} : i1");
                        any = Emit($"comb.or bin {any}, {second} : i1");
                    }
                    if (stateProbe)
                    {
                        // Capture only the pre-edge intent flags. The byte is the
                        // actual post-edge RAM register, including reset/hold.
                        string stateFlags = Emit($"comb.concat {both}, {any} : i1, i1");
                        string sampled = Fresh();
                        string zeroFlags = Emit("hw.constant 0 : i2");
                        state.Append(FormattableString.Invariant($"    {sampled} = seq.compreg.ce {stateFlags}, %{prefix}clock, {one} reset {clear}, {zeroFlags} : i2\n"));
                        string cellId = FormattableString.Invariant($"cw_mem_{probe.Value.Bank}_{6 * chunk + i}");
                        fields.Add(Emit($"comb.concat {sampled}, {values[cellId]} : i2, i8"));
                        continue;
                    }
                    string data = zeroByte;
                    for (int j = chain.Count - 1; j >= 0; j--)
                        data = Emit($"comb.mux bin {values[chain[j].Condition]}, {values[chain[j].WhenTrue]}, {data} : i8");
                    string flags = Emit($"comb.concat {both}, {any} : i1, i1");
                    fields.Add(Emit($"comb.concat {flags}, {data} : i2, i8"));
                }
                fields.Reverse();
                string packed = fields[0];
                int packedWidth = 10;
                foreach (string field in fields.Skip(1))
                {
                    packed = Emit(FormattableString.Invariant($"comb.concat {packed}, {field} : i{packedWidth}, i10"));
                    packedWidth += 10;
                }
                string sample = packed;
                if (!stateProbe)
                {
                    string zero = Emit(FormattableString.Invariant($"hw.constant 0 : i{packedWidth}"));
                    sample = Fresh();
                    state.Append(FormattableString.Invariant($"    {sample} = seq.compreg.ce {packed}, %{prefix}clock, {one} reset {clear}, {zero} : i{packedWidth}\n"));
                }
                outputValueList.Add(sample);
                outputTypeList.Add(FormattableString.Invariant($"i{packedWidth}"));
            }
            if (intentProbe)
            {
                // Observe the pre-edge write mux independently of the RAM Q outputs.
                string active = zeroBit;
                string collision = zeroBit;
                string address = Emit("hw.constant 0 : i4");
                string data = zeroByte;
                string zeroAddress = address;
                for (int cell = 0; cell < probeChains.Count; cell++)
                {
                    var chain = probeChains[cell];
                    string any = chain.Count == 0 ? zeroBit : values[chain[0].Condition];
                    if (chain.Count == 2)
                    {
                        string second = values[chain[1].Condition];
                        string duplicate = Emit($"comb.and bin {any}, {second} : i1");
                        collision = Emit($"comb.or bin {collision}, {duplicate} : i1");
                        any = Emit($"comb.or bin {any}, {second} : i1");
                    }
                    string overlap = Emit($"comb.and bin {active}, {any} : i1");
                    collision = Emit($"comb.or bin {collision}, {overlap} : i1");
                    active = Emit($"comb.or bin {active}, {any} : i1");
                    string cellAddress = Emit(FormattableString.Invariant($"hw.constant {cell} : i4"));
                    string selectedAddress = Emit($"comb.mux bin {any}, {cellAddress}, {zeroAddress} : i4");
                    address = Emit($"comb.or bin {address}, {selectedAddress} : i4");
                    string cellData = zeroByte;
                    for (int j = chain.Count - 1; j >= 0; j--)
                        cellData = Emit($"comb.mux bin {values[chain[j].Condition]}, {values[chain[j].WhenTrue]}, {cellData} : i8");
                    data = Emit($"comb.or bin {data}, {cellData} : i8");
                }
                string flags = Emit($"comb.concat {collision}, {active} : i1, i1");
                string upper = Emit($"comb.concat {flags}, {address} : i2, i4");
                string intent = Emit($"comb.concat {upper}, {data} : i6, i8");
                string zero = Emit("hw.constant 0 : i14");
                string sample = Fresh();
                state.Append(FormattableString.Invariant($"    {sample} = seq.compreg.ce {intent}, %{prefix}clock, {one} reset {clear}, {zero} : i14\n"));
                outputValueList.Add(sample);
                outputTypeList.Add("i14");
            }
        }
        string outputValues = string.Join(", ", outputValueList);
        string outputTypes = string.Join(", ", outputTypeList);
        string text = header.ToString() + lines.ToString().Replace(Environment.NewLine, "\n", StringComparison.Ordinal) +
            state.ToString() + $"    hw.output {outputValues} : {outputTypes}\n  }}\n}}\n";
        return new(text, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
    }
}
