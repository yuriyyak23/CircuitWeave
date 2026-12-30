using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>Candidate-only SystemVerilog for validated, single-clock register graphs.</summary>
public sealed class ClockedRegisterSystemVerilogEmitter
{
    public string Emit(HwValidatedDesign candidate) => EmitCore(candidate, false, false, false, false);

    /// <summary>Candidate lowering with explicit reset/enable/hold selection on each register D input.</summary>
    public string EmitExplicitRegisterMux(HwValidatedDesign candidate) => EmitCore(candidate, true, false, false, false);

    /// <summary>Lower wide state registers into independently named byte banks.</summary>
    public string EmitByteBanked(HwValidatedDesign candidate) => EmitCore(candidate, false, false, false, true);

    /// <summary>Separate the synchronous state registers from their combinational next-state module.</summary>
    public string EmitHierarchical(HwValidatedDesign candidate) => EmitCore(candidate, false, true, false, false);

    /// <summary>Preserve named combinational and state nets for synthesis-time debug inspection.</summary>
    public string EmitDebug(HwValidatedDesign candidate) => EmitCore(candidate, false, false, true, false);

    private string EmitCore(HwValidatedDesign candidate, bool explicitRegisterMux, bool hierarchical, bool debug, bool byteBank)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        HwValidationResult checkedDesign = new FailClosedHardwareIrValidator().Validate(candidate.Design);
        if (!checkedDesign.Accepted || checkedDesign.Validated?.CanonicalDigest != candidate.CanonicalDigest ||
            candidate.Design.Toolchain.HardwareLanguageProfile is not ("hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset or HwClockedProfiles.FixedPipeline or HwClockedProfiles.Temporal or HwClockedProfiles.TransactionFsm or "hwp-clocked-init-enable-v1" or "hwp-clocked-init-enable-phase-output-v1" or HwClockedProfiles.BoundedRam1R1W))
            throw new InvalidDataException("Clocked candidate failed validation or canonical identity changed.");
        HwModule module = candidate.Design.Modules.Single();
        if ((explicitRegisterMux || hierarchical || debug || byteBank) && candidate.Design.Toolchain.HardwareLanguageProfile is not
            ("hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset))
            throw new InvalidDataException("Explicit register mux lowering requires a direct synchronous register profile.");
        if (candidate.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.BoundedRam1R1W)
            return EmitBoundedRam(candidate, module);
        HwRegisterNode[] registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        HwOutputDriveNode[] outputs = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
        if (candidate.Design.Toolchain.HardwareLanguageProfile is "hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset or HwClockedProfiles.FixedPipeline or HwClockedProfiles.Temporal or HwClockedProfiles.TransactionFsm)
        {
            return EmitSynchronousGraph(candidate, module, registers, outputs, explicitRegisterMux, hierarchical, debug, byteBank);
        }
        if (explicitRegisterMux)
            throw new InvalidDataException("Explicit register mux lowering requires a synchronous register graph.");
        return EmitResetlessInitialCounter(candidate, module, registers, outputs);
    }

    private static string EmitBoundedRam(HwValidatedDesign candidate, HwModule module)
    {
        if (module.Instances.Count != 0 || module.Nodes.Count(n => n is HwRam1R1WNode) != 1 ||
            module.Nodes.Any(n => n is not (HwRam1R1WNode or HwOutputDriveNode or HwOperationNode or HwConstantNode)) ||
            !ScalarCirctMlirLowerer.SafeName(module.Name))
            throw new InvalidDataException("Bounded RAM profile requires one standalone RAM and output drives.");

        HwRam1R1WNode ram = module.Nodes.OfType<HwRam1R1WNode>().Single();
        HwMemoryContract contract = ram.Contract;
        if (contract.Depth < 2 || contract.Depth > 4096 || (contract.Depth & (contract.Depth - 1)) != 0 ||
            contract.WordWidth != 8 || contract.ReadPorts != 1 || contract.WritePorts != 1 ||
            contract.ReadLatency != 1 || contract.ByteEnable || contract.ClockDomain is null ||
            contract.ReadDuringWrite is not (HwReadDuringWrite.OldData or HwReadDuringWrite.NewData or HwReadDuringWrite.NoChange) ||
            ram.InitialBytes.IsDefault || ram.InitialBytes.Length != contract.Depth ||
            module.Nodes.OfType<HwOutputDriveNode>().Count(d => d.Value == ram.Id) != 1 ||
            module.Nodes.OfType<HwOutputDriveNode>().Any(d => d.Value != ram.Id))
            throw new InvalidDataException("Bounded RAM geometry, initial image or read result is unsupported.");

        string[] identifiers = [ram.Id, ram.Clock, ram.ReadAddress, ram.ReadEnable,
            ram.WriteAddress, ram.WriteData, ram.WriteEnable];
        if (identifiers.Any(id => !ScalarCirctMlirLowerer.SafeName(id)) ||
            identifiers.Distinct(StringComparer.Ordinal).Count() != identifiers.Length ||
            module.Nodes.OfType<HwOutputDriveNode>().Any(d => !ScalarCirctMlirLowerer.SafeName(d.Id) ||
                !ScalarCirctMlirLowerer.SafeName(d.OutputPort)))
            throw new InvalidDataException("Bounded RAM contains unsafe or conflicting identifiers.");

        int addressWidth = System.Numerics.BitOperations.Log2((uint)contract.Depth);
        HwPortContract clock = RequiredPort(ram.Clock, HwPortDirection.Input, HwSignalKind.Clock, 1);
        HwOperationNode[] addressMasks = module.Nodes.OfType<HwOperationNode>().ToArray();
        HwConstantNode[] constants = module.Nodes.OfType<HwConstantNode>().ToArray();
        (string readAddressPort, string readAddressExpression) = AddressPort(ram.ReadAddress);
        (string writeAddressPort, string writeAddressExpression) = AddressPort(ram.WriteAddress);
        HwPortContract readAddress = RequiredPort(readAddressPort, HwPortDirection.Input, HwSignalKind.Data,
            readAddressPort == ram.ReadAddress ? addressWidth : 32);
        HwPortContract readEnable = RequiredPort(ram.ReadEnable, HwPortDirection.Input, HwSignalKind.Data, 1);
        HwPortContract writeAddress = RequiredPort(writeAddressPort, HwPortDirection.Input, HwSignalKind.Data,
            writeAddressPort == ram.WriteAddress ? addressWidth : 32);
        HwPortContract writeData = RequiredPort(ram.WriteData, HwPortDirection.Input, HwSignalKind.Data, 8);
        HwPortContract writeEnable = RequiredPort(ram.WriteEnable, HwPortDirection.Input, HwSignalKind.Data, 1);
        HwOutputDriveNode drive = module.Nodes.OfType<HwOutputDriveNode>().Single();
        HwPortContract output = RequiredPort(drive.OutputPort, HwPortDirection.Output, HwSignalKind.Data, 8);
        if (module.Ports.Count != 7 || clock.ClockDomain != contract.ClockDomain ||
            new[] { readAddress, readEnable, writeAddress, writeData, writeEnable }.Any(p => p.ClockDomain is not null && p.ClockDomain != contract.ClockDomain))
            throw new InvalidDataException("Bounded RAM ports do not match its single clock-domain contract.");

        if (addressMasks.Any(operation => operation.Id != ram.ReadAddress && operation.Id != ram.WriteAddress) ||
            constants.Any(constant => !addressMasks.Any(operation => operation.Operands.Contains(constant.Id, StringComparer.Ordinal))))
            throw new InvalidDataException("Bounded RAM allows only address mask operations and their constants.");

        StringBuilder text = new();
        text.AppendLine("// Candidate only; synchronous bounded 1R/1W RAM lowering.");
        text.AppendLine("// canonical-hwir-sha256: " + candidate.CanonicalDigest);
        string[] portDeclarations = module.Ports.Select(p =>
            $"{(p.Direction == HwPortDirection.Output ? "output" : "input")} logic {(p.Type.Width == 1 ? "" : $"[{p.Type.Width - 1}:0] ")}{p.Name}").ToArray();
        text.AppendLine($"module {module.Name}({string.Join(", ", portDeclarations)});");
        HashSet<string> used = module.Ports.Select(p => p.Name).Concat(module.Nodes.Select(n => n.Id))
            .ToHashSet(StringComparer.Ordinal);
        string storage = ram.Id + "_mem";
        while (!used.Add(storage)) storage += "_";
        text.AppendLine($"  logic [7:0] {storage} [0:{contract.Depth - 1}];");
        text.AppendLine($"  logic [7:0] {ram.Id};");
        text.AppendLine("  initial begin");
        text.AppendLine($"    {ram.Id} = 8'h00;");
        for (int i = 0; i < ram.InitialBytes.Length; i++)
            text.AppendLine($"    {storage}[{i}] = 8'h{ram.InitialBytes[i]:X2};");
        text.AppendLine("  end");
        // The array and read register also have explicit initialization.
        text.AppendLine($"  always @(posedge {clock.Name}) begin");
        text.AppendLine($"    if ({writeEnable.Name}) {storage}[{writeAddressExpression}] <= {writeData.Name};");
        if (contract.ReadDuringWrite == HwReadDuringWrite.NoChange)
            text.AppendLine($"    if ({readEnable.Name} && !({writeEnable.Name} && ({writeAddressExpression} == {readAddressExpression}))) {ram.Id} <= {storage}[{readAddressExpression}];");
        else if (contract.ReadDuringWrite == HwReadDuringWrite.NewData)
        {
            text.AppendLine($"    if ({readEnable.Name}) begin");
            text.AppendLine($"      if ({writeEnable.Name} && ({writeAddressExpression} == {readAddressExpression})) {ram.Id} <= {writeData.Name};");
            text.AppendLine($"      else {ram.Id} <= {storage}[{readAddressExpression}];");
            text.AppendLine("    end");
        }
        else
            text.AppendLine($"    if ({readEnable.Name}) {ram.Id} <= {storage}[{readAddressExpression}];");
        text.AppendLine("  end");
        text.AppendLine($"  assign {output.Name} = {ram.Id};");
        text.AppendLine("endmodule");
        return text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);

        HwPortContract RequiredPort(string name, HwPortDirection direction, HwSignalKind kind, int width)
        {
            HwPortContract port = module.Ports.SingleOrDefault(p => p.Name == name)
                ?? throw new InvalidDataException("Bounded RAM port is missing.");
            if (port.Direction != direction || port.Kind != kind || port.Type != new HwBitVectorType(width) ||
                port.Type.FourState || !ScalarCirctMlirLowerer.SafeName(port.Name))
                throw new InvalidDataException("Bounded RAM port has an unsupported type or direction.");
            return port;
        }

        (string Port, string Expression) AddressPort(string signal)
        {
            HwOperationNode? operation = addressMasks.SingleOrDefault(node => node.Id == signal);
            if (operation is null) return (signal, signal);
            if (operation.Opcode != "and" || operation.Operands.Count != 2 ||
                operation.ResultType != new HwBitVectorType(32, HwSignedness.Signed))
                throw new InvalidDataException("Bounded RAM address operation is not a signed int32 mask.");
            HwConstantNode constant = constants.Single(node => operation.Operands.Contains(node.Id, StringComparer.Ordinal));
            string input = operation.Operands.Single(value => value != constant.Id);
            int mask = Convert.ToInt32(constant.BitPattern, 2);
            int width = module.Ports.SingleOrDefault(port => port.Name == input &&
                port.Direction == HwPortDirection.Input)?.Type.Width ?? 0;
            if (mask < 0 || mask >= contract.Depth || width is not (32) && width != addressWidth ||
                module.Ports.Count(port => port.Name == input && port.Direction == HwPortDirection.Input &&
                    port.Type == (width == 32 ? new HwBitVectorType(32, HwSignedness.Signed) : new HwBitVectorType(addressWidth))) != 1)
                throw new InvalidDataException("Bounded RAM address mask is outside its exact source and depth bounds.");
            return (input, $"({input} & 32'b{constant.BitPattern})");
        }
    }

    private static string EmitSynchronousGraph(HwValidatedDesign candidate, HwModule module,
        HwRegisterNode[] registers, HwOutputDriveNode[] outputs, bool explicitRegisterMux, bool hierarchical, bool debug, bool byteBank)
    {
        if (registers.Length == 0 || outputs.Length == 0 || module.Instances.Count != 0 ||
            module.Ports.Any(p => p.Direction == HwPortDirection.InOut || p.Type.FourState ||
                p.Type.Width is < 1 or > 64 || !ScalarCirctMlirLowerer.SafeName(p.Name)) ||
            !ScalarCirctMlirLowerer.SafeName(module.Name) ||
            module.Nodes.Any(n => !ScalarCirctMlirLowerer.SafeName(n.Id)))
            throw new InvalidDataException("Clocked graph contains an unsupported port, node or instance.");

        HwPortContract[] clocks = module.Ports.Where(p => p.Kind == HwSignalKind.Clock).ToArray();
        if (clocks.Length != 1 || clocks[0].Direction != HwPortDirection.Input ||
            module.Ports.Any(p => p.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset or HwSignalKind.Data)))
            throw new InvalidDataException("Clocked graph requires one explicit input clock and data/reset ports.");
        string clock = clocks[0].Name;
        foreach (HwRegisterNode register in registers)
        {
            if (register.Clock != clock || register.Enable is null ||
                register.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold || register.Reset is null ||
                register.Reset.Kind != HwResetKind.Synchronous || register.Reset.Polarity != HwResetPolarity.ActiveHigh ||
                register.Type.FourState ||
                register.Type.Width is < 1 or > 64 || register.InitialValue is not null)
                throw new InvalidDataException("Clocked graph register policy is unsupported.");
            HwPortContract resetPort = module.Ports.SingleOrDefault(p => p.Name == register.Reset.Signal)
                ?? throw new InvalidDataException("Clocked register reset port is missing.");
            if (resetPort.Direction != HwPortDirection.Input || resetPort.Kind != HwSignalKind.Reset ||
                resetPort.Type != new HwBitVectorType(1) ||
                register.Reset.Value.Length != register.Type.Width || register.Reset.Value.Any(c => c is not ('0' or '1')))
                throw new InvalidDataException("Clocked register reset contract is unsupported.");
        }

        // Structural validation has already proved single drivers, types and acyclicity.
        // Declare every net before its continuous assignment so HWIR order is immaterial.
        HwNode[] logicNodes = module.Nodes.Where(n => n is HwOperationNode or HwMuxNode)
            .OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
        if (module.Nodes.Any(n => n is not (HwConstantNode or HwOperationNode or HwMuxNode or HwRomReadNode or
            HwRegisterNode or HwOutputDriveNode)))
            throw new InvalidDataException("Unsupported node in synchronous graph.");

        StringBuilder text = new();
        text.AppendLine("// Candidate only; synchronous register graph lowering.");
        text.AppendLine("// canonical-hwir-sha256: " + candidate.CanonicalDigest);
        string[] portDeclarations = module.Ports.Select(p =>
            $"{(p.Direction == HwPortDirection.Output ? "output" : "input")} logic {(p.Type.Width == 1 ? "" : $"[{p.Type.Width - 1}:0] ")}{p.Name}").ToArray();
        text.AppendLine($"module {module.Name}({string.Join(", ", portDeclarations)});");
        string keep = debug ? "(* keep = \"true\" *) " : "";
        Dictionary<string, string> banks = new(StringComparer.Ordinal);
        HashSet<string> names = module.Ports.Select(p => p.Name).Concat(module.Nodes.Select(n => n.Id))
            .ToHashSet(StringComparer.Ordinal);
        if (byteBank)
        {
            foreach (HwRegisterNode register in registers.Where(r => r.Type.Width >= 32 && r.Type.Width % 8 == 0))
            {
                string bank = register.Id + "_bytes";
                while (!names.Add(bank)) bank += "_";
                banks.Add(register.Id, bank);
            }
            if (banks.Count == 0) throw new InvalidDataException("Byte banking requires a wide byte-aligned state register.");
        }
        foreach (HwRegisterNode register in registers.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            if (banks.TryGetValue(register.Id, out string? bank))
            {
                int count = register.Type.Width / 8;
                text.AppendLine($"  logic [7:0] {bank} [0:{count - 1}];");
                text.AppendLine($"  wire [{register.Type.Width - 1}:0] {register.Id};");
                for (int i = 0; i < count; i++)
                    text.AppendLine($"  assign {register.Id}[{8 * i + 7}:{8 * i}] = {bank}[{i}];");
            }
            else text.AppendLine($"  {keep}logic [{register.Type.Width - 1}:0] {register.Id};");
        }

        StringBuilder logic = hierarchical ? new StringBuilder() : text;
        Dictionary<string, string> boundary = new(StringComparer.Ordinal);
        if (hierarchical)
        {
            Dictionary<string, HwBitVectorType> types = new(StringComparer.Ordinal);
            foreach (HwPortContract port in module.Ports) types.Add(port.Name, port.Type);
            foreach (HwNode node in module.Nodes)
            {
                HwBitVectorType? type = node switch
                {
                    HwRegisterNode r => r.Type, HwConstantNode c => c.Type,
                    HwOperationNode o => o.ResultType, HwMuxNode m => m.ResultType,
                    HwRomReadNode r => r.ResultType, _ => null
                };
                if (type is not null) types.Add(node.Id, type);
            }
            HashSet<string> reserved = module.Ports.Select(p => p.Name)
                .Concat(module.Nodes.Select(n => n.Id)).ToHashSet(StringComparer.Ordinal);
            string[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input)
                .Select(p => p.Name).Concat(registers.OrderBy(r => r.Id, StringComparer.Ordinal).Select(r => r.Id)).ToArray();
            string[] values = registers.Select(r => r.NextValue).Concat(outputs.Select(o => o.Value))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            for (int i = 0; i < values.Length; i++)
            {
                string alias = "cw_next_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                while (!reserved.Add(alias)) alias += "_";
                boundary.Add(values[i], alias);
            }
            string child = module.Name + "_next_state";
            string instance = "cw_next_state";
            while (!reserved.Add(instance)) instance += "_";
            foreach (string value in values)
                text.AppendLine($"  wire [{types[value].Width - 1}:0] {boundary[value]};");
            string[] connections = inputs.Select(id => $".{id}({id})")
                .Concat(values.Select(id => $".{boundary[id]}({boundary[id]})")).ToArray();
            text.AppendLine($"  {child} {instance}({string.Join(", ", connections)});");
            string[] declarations = inputs.Select(id => $"input wire [{types[id].Width - 1}:0] {id}")
                .Concat(values.Select(id => $"output wire [{types[id].Width - 1}:0] {boundary[id]}")).ToArray();
            logic.AppendLine($"module {child}({string.Join(", ", declarations)});");
        }

        foreach (HwConstantNode constant in module.Nodes.OfType<HwConstantNode>().OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            if (constant.BitPattern.Length != constant.Type.Width || constant.BitPattern.Any(c => c is not ('0' or '1')))
                throw new InvalidDataException("Clocked graph constant is malformed.");
            logic.AppendLine($"  localparam logic [{constant.Type.Width - 1}:0] {constant.Id} = {constant.Type.Width}'b{constant.BitPattern};");
        }

        foreach (HwNode node in logicNodes)
        {
            int width = node is HwMuxNode mux ? mux.ResultType.Width : ((HwOperationNode)node).ResultType.Width;
            logic.AppendLine($"  {keep}wire [{width - 1}:0] {node.Id};");
        }
        // A data ROM may be addressed by another ROM (e.g. row offsets).
        // Declare all the signals before any procedural use, regardless of id order.
        var roms = module.Nodes.OfType<HwRomReadNode>().OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
        foreach (var rom in roms)
            logic.AppendLine($"  logic [{rom.ResultType.Width - 1}:0] {rom.Id};");
        foreach (var rom in roms)
        {
            int width = rom.ResultType.Width;
            // Exact case labels preserve default-zero for every unmatched
            // address. No wildcard matches or additional clocked state.
            var groups = Enumerable.Range(0, rom.Words.Length)
                .Where(i => rom.Words[i].Contains('1'))
                .GroupBy(i => rom.Words[i], StringComparer.Ordinal).ToArray();
            if (groups.Length == 0)
            {
                logic.AppendLine($"  assign {rom.Id} = '0;");
                continue;
            }
            logic.AppendLine("  always_comb begin");
            logic.AppendLine($"    case (64'($unsigned({rom.Address})))");
            foreach (var group in groups)
            {
                string labels = string.Join(", ", group.Select(i => FormattableString.Invariant($"64'd{i}")));
                logic.AppendLine(FormattableString.Invariant($"      {labels}: {rom.Id} = {width}'b{group.Key};"));
            }
            logic.AppendLine($"      default: {rom.Id} = '0;");
            logic.AppendLine("    endcase");
            logic.AppendLine("  end");
        }
        foreach (HwNode node in logicNodes)
        {
            string expression = node is HwMuxNode mux
                ? $"{mux.Condition} ? {mux.WhenTrue} : {mux.WhenFalse}"
                : OperationExpression((HwOperationNode)node);
            logic.AppendLine($"  assign {node.Id} = {expression};");
        }
        if (hierarchical)
        {
            foreach ((string value, string alias) in boundary.OrderBy(pair => pair.Value, StringComparer.Ordinal))
                logic.AppendLine($"  assign {alias} = {value};");
            logic.AppendLine("endmodule");
        }

        foreach (HwRegisterNode register in registers.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            if (banks.TryGetValue(register.Id, out string? bank))
            {
                int count = register.Type.Width / 8;
                for (int i = 0; i < count; i++)
                {
                    string resetByte = register.Reset!.Value!.Substring(register.Type.Width - 8 * (i + 1), 8);
                    text.AppendLine($"  always_ff @(posedge {clock}) begin");
                    text.AppendLine($"    if ({register.Reset.Signal}) {bank}[{i}] <= 8'b{resetByte};");
                    text.AppendLine($"    else if ({register.Enable}) {bank}[{i}] <= {register.NextValue}[{8 * i + 7}:{8 * i}];");
                    text.AppendLine("  end");
                }
                continue;
            }
            string next = hierarchical ? boundary[register.NextValue] : register.NextValue;
            text.AppendLine($"  always_ff @(posedge {clock}) begin");
            if (explicitRegisterMux)
                text.AppendLine($"    {register.Id} <= {register.Reset!.Signal} ? {register.Type.Width}'b{register.Reset.Value} : ({register.Enable} ? {next} : {register.Id});");
            else
            {
                text.AppendLine($"    if ({register.Reset!.Signal}) {register.Id} <= {register.Type.Width}'b{register.Reset.Value};");
                text.AppendLine($"    else if ({register.Enable}) {register.Id} <= {next};");
            }
            text.AppendLine("  end");
        }
        foreach (HwOutputDriveNode drive in outputs.OrderBy(o => o.OutputPort, StringComparer.Ordinal))
        {
            text.AppendLine($"  assign {drive.OutputPort} = {(hierarchical ? boundary[drive.Value] : drive.Value)};");
        }
        text.AppendLine("endmodule");
        if (hierarchical) text.Append(logic);
        return text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);

        static string OperationExpression(HwOperationNode operation)
        {
            string[] operands = operation.Operands.ToArray();
            return operation.Opcode switch
            {
                "add" => $"{operands[0]} + {operands[1]}",
                "sub" => $"{operands[0]} - {operands[1]}",
                "mul" => $"{operands[0]} * {operands[1]}",
                "and" => $"{operands[0]} & {operands[1]}",
                "or" => $"{operands[0]} | {operands[1]}",
                "xor" => $"{operands[0]} ^ {operands[1]}",
                "not" => $"~{operands[0]}",
                "eq" => $"({operands[0]} == {operands[1]})",
                "lt_signed" => $"($signed({operands[0]}) < $signed({operands[1]}))",
                "lt_unsigned" => $"({operands[0]} < {operands[1]})",
                "mux" => $"({operands[0]} ? {operands[1]} : {operands[2]})",
                "shl32_mask5" or "shl64_mask6" => $"{operands[0]} << {operands[1]}[{(operation.Opcode.EndsWith("32_mask5", StringComparison.Ordinal) ? 4 : 5)}:0]",
                "lshr32_mask5" or "lshr64_mask6" => $"{operands[0]} >> {operands[1]}[{(operation.Opcode.EndsWith("32_mask5", StringComparison.Ordinal) ? 4 : 5)}:0]",
                "ashr32_mask5" or "ashr64_mask6" => $"$signed({operands[0]}) >>> {operands[1]}[{(operation.Opcode.EndsWith("32_mask5", StringComparison.Ordinal) ? 4 : 5)}:0]",
                "trunc" => $"{operands[0]}[{operation.ResultType.Width - 1}:0]",
                "sext" => $"$signed({operands[0]})",
                "zext" or "bitcast" => operands[0],
                _ => throw new InvalidDataException($"Clocked graph opcode '{operation.Opcode}' has no RTL expression mapping.")
            };
        }
    }

    private static string EmitResetlessInitialCounter(HwValidatedDesign candidate, HwModule module,
        HwRegisterNode[] registers, HwOutputDriveNode[] outputs)
    {
        HwConstantNode[] constants = module.Nodes.OfType<HwConstantNode>().ToArray();
        HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
        bool guardedSchedulerShape = module.Ports.Count == 4 && constants.Length == 2 && operations.Length == 3 && module.Nodes.Count == 7;
        bool directCounterShape = module.Ports.Count == 3 && constants.Length == 1 && operations.Length == 1 && module.Nodes.Count == 4;
        bool schedulerTdmPhaseShape = module.Ports.Count == 17 && constants.Length == 15 && operations.Length == 23 && module.Nodes.Count == 47;
        if (registers.Length != 1 || outputs.Length != (schedulerTdmPhaseShape ? 8 : 1) ||
            (!guardedSchedulerShape && !directCounterShape && !schedulerTdmPhaseShape) || module.Instances.Count != 0 ||
            module.Ports.Any(p => !ScalarCirctMlirLowerer.SafeName(p.Name)) || !ScalarCirctMlirLowerer.SafeName(module.Name))
            throw new InvalidDataException("Resetless initial-value emission requires a bounded counter register, increment, and direct state output.");

        HwRegisterNode reg = registers[0];
        HwConstantNode one = constants.SingleOrDefault(c => c.Type == reg.Type && c.BitPattern == new string('0', reg.Type.Width - 1) + "1")
            ?? throw new InvalidDataException("Counter increment constant must be one at the register width.");
        HwOperationNode increment = operations.SingleOrDefault(o => o.Id == reg.NextValue)
            ?? throw new InvalidDataException("Register next value must be the bounded increment operation.");
        HwOutputDriveNode drive = outputs[0];
        if (reg.Enable is null || reg.EnablePolicy is not null || reg.Reset is not null || reg.InitialValue is null ||
            reg.Type.Signedness != HwSignedness.Unsigned || reg.Type.FourState || reg.Type.Width is < 1 or > 64 ||
            increment.Id != reg.NextValue || increment.Opcode != "add" || increment.ResultType != reg.Type ||
            increment.Overflow != HwOverflowMode.Wrap || increment.Faults != HwFaultSemantics.None ||
            increment.Operands.Count != 2 || increment.Operands[0] != reg.Id || increment.Operands[1] != one.Id ||
            drive.Value != reg.Id || drive.OutputPort == reg.Clock ||
            drive.OutputPort == increment.Id || !ScalarCirctMlirLowerer.SafeName(reg.Id) ||
            !ScalarCirctMlirLowerer.SafeName(reg.Clock) || !ScalarCirctMlirLowerer.SafeName(drive.OutputPort) ||
            !ScalarCirctMlirLowerer.SafeName(increment.Id))
            throw new InvalidDataException("Resetless counter requires a wrapping unsigned increment, explicit initial bits, enable, and direct registered output.");

        HwPortContract clock = module.Ports.SingleOrDefault(p => p.Name == reg.Clock)
            ?? throw new InvalidDataException("Clock port is missing.");
        HwPortContract output = module.Ports.SingleOrDefault(p => p.Name == drive.OutputPort)
            ?? throw new InvalidDataException("Counter output port is missing.");
        if (clock.Direction != HwPortDirection.Input || clock.Kind != HwSignalKind.Clock ||
            output.Direction != HwPortDirection.Output || output.Kind != HwSignalKind.Data || output.Type != reg.Type ||
            module.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != module.Ports.Count)
            throw new InvalidDataException("Counter ports must be distinct, explicitly typed, and contain the direct state output.");

        int width = reg.Type.Width;
        string initial = Convert.ToUInt64(reg.InitialValue, 2).ToString("X", System.Globalization.CultureInfo.InvariantCulture);
        StringBuilder logic = new StringBuilder();
        if (directCounterShape)
        {
            HwPortContract enable = module.Ports.SingleOrDefault(p => p.Name == reg.Enable)
                ?? throw new InvalidDataException("Counter enable port is missing.");
            if (module.Ports.Count != 3 || enable.Direction != HwPortDirection.Input || enable.Kind != HwSignalKind.Data || enable.Type != new HwBitVectorType(1) ||
                operations[0] != increment || constants[0] != one)
                throw new InvalidDataException("Direct counter ports/nodes do not match clock, enable and output contract.");
            logic.AppendLine($"  wire [{width - 1}:0] {increment.Id} = {reg.Id} + {width}'h1;");
            logic.AppendLine($"  always_ff @(posedge {clock.Name}) if ({enable.Name}) {reg.Id} <= {increment.Id};");
        }
        else if (guardedSchedulerShape)
        {
            HwConstantNode eight = constants.SingleOrDefault(c => c.Type == new HwBitVectorType(32) && c.BitPattern == new string('0', 28) + "1000")
                ?? throw new InvalidDataException("Scheduler bundle guard constant must be 32-bit eight.");
            HwOperationNode equal = operations.SingleOrDefault(o => o.Opcode == "eq" && o.Operands.SequenceEqual(new[] { "bundle_count", eight.Id }) &&
                o.ResultType == new HwBitVectorType(1)) ?? throw new InvalidDataException("Scheduler bundle-count equality is missing.");
            HwOperationNode valid = operations.SingleOrDefault(o => o.Id == reg.Enable && o.Opcode == "and" &&
                o.Operands.SequenceEqual(new[] { "bundle_present", equal.Id }) && o.ResultType == new HwBitVectorType(1))
                ?? throw new InvalidDataException("Scheduler valid-call enable is not wired from presence and eight-slot shape.");
            HwPortContract present = module.Ports.SingleOrDefault(p => p.Name == "bundle_present")
                ?? throw new InvalidDataException("Scheduler bundle presence port is missing.");
            HwPortContract bundleCount = module.Ports.SingleOrDefault(p => p.Name == "bundle_count")
                ?? throw new InvalidDataException("Scheduler bundle count port is missing.");
            if (present.Direction != HwPortDirection.Input || present.Kind != HwSignalKind.Data || present.Type != new HwBitVectorType(1) ||
                bundleCount.Direction != HwPortDirection.Input || bundleCount.Kind != HwSignalKind.Data || bundleCount.Type != new HwBitVectorType(32) ||
                operations.Any(o => o.Id != increment.Id && o.Id != equal.Id && o.Id != valid.Id) ||
                constants.Any(c => c.Id != one.Id && c.Id != eight.Id))
                throw new InvalidDataException("Scheduler guard ports/nodes exceed the source-derived call-prefix shape.");
            logic.AppendLine($"  localparam logic [31:0] {eight.Id} = 32'h8;");
            logic.AppendLine($"  wire {equal.Id} = ({bundleCount.Name} == {eight.Id});");
            logic.AppendLine($"  wire {valid.Id} = {present.Name} && {equal.Id};");
            logic.AppendLine($"  localparam logic [{width - 1}:0] {one.Id} = {width}'h1;");
            logic.AppendLine($"  wire [{width - 1}:0] {increment.Id} = {reg.Id} + {one.Id};");
            logic.AppendLine($"  always_ff @(posedge {clock.Name}) if ({valid.Id}) {reg.Id} <= {increment.Id};");
        }
        else
        {
            HwConstantNode eight = constants.SingleOrDefault(c => c.Id == "eight" && c.Type == new HwBitVectorType(32) && c.BitPattern == new string('0', 28) + "1000")
                ?? throw new InvalidDataException("Scheduler TDM bundle-size constant changed.");
            HwConstantNode mask = constants.SingleOrDefault(c => c.Id == "period_mask" && c.Type == reg.Type && c.BitPattern == new string('0', width - 6) + new string('1', 6))
                ?? throw new InvalidDataException("Scheduler TDM phase mask must select the low six post-increment bits.");
            HwConstantNode zero = constants.SingleOrDefault(c => c.Id == "zero_u64" && c.Type == reg.Type && c.BitPattern == new string('0', width))
                ?? throw new InvalidDataException("Scheduler TDM zero constant is missing.");
            HwOperationNode equal = Op("eq", "bundle_count", eight.Id, "count_is_eight");
            HwOperationNode valid = Op("and", "bundle_present", equal.Id, "valid_call");
            HwOperationNode phase = Op("and", reg.Id, mask.Id, "count_phase");
            HwOperationNode phaseZero = Op("eq", phase.Id, zero.Id, "phase_zero");
            HwOperationNode pipelineDisabled = operations.SingleOrDefault(o => o.Id == "pipeline_disabled" && o.Opcode == "not" &&
                o.Operands.SequenceEqual(new[] { "pipelined_fsp_enabled" }) && o.ResultType == new HwBitVectorType(1))
                ?? throw new InvalidDataException("FSP pipeline bypass gate is missing.");
            HwOperationNode boundaryClear = operations.SingleOrDefault(o => o.Id == "boundary_clear" && o.Opcode == "not" &&
                o.Operands.SequenceEqual(new[] { "boundary_guard_blocked" }) && o.ResultType == new HwBitVectorType(1))
                ?? throw new InvalidDataException("Boundary legality gate is missing.");
            HwOperationNode outerGatesClear = Op("and", pipelineDisabled.Id, boundaryClear.Id, "outer_gates_clear");
            HwOperationNode decodeEnabled = Op("and", valid.Id, outerGatesClear.Id, "decode_enabled");
            HwOperationNode tdm = Op("and", decodeEnabled.Id, phaseZero.Id, "tdm_slot_value");
            HwBitVectorType u8 = new HwBitVectorType(8);
            HwConstantNode eligibleMask = constants.SingleOrDefault(c => c.Id == "eligible_mask" && c.Type == u8 && c.BitPattern == "00001111")
                ?? throw new InvalidDataException("Eligible VT mask must select the four modeled SMT ways.");
            HwConstantNode backgroundMask = constants.SingleOrDefault(c => c.Id == "background_mask" && c.Type == u8 && c.BitPattern == "00001110")
                ?? throw new InvalidDataException("Background-thread mask must select VTs 1 through 3.");
            HwConstantNode zeroU8 = constants.SingleOrDefault(c => c.Id == "zero_u8" && c.Type == u8 && c.BitPattern == "00000000")
                ?? throw new InvalidDataException("Visible-ready mask zero constant is missing.");
            HwOperationNode readyPortMask = operations.SingleOrDefault(o => o.Id == "ready_port_mask" && o.Opcode == "and" &&
                o.Operands.SequenceEqual(new[] { "smt_port_valid_mask", "smt_port_nonnull_mask" }) && o.ResultType == u8)
                ?? throw new InvalidDataException("Per-VT valid/non-null port condition is missing.");
            HwOperationNode eligibleNormalized = operations.SingleOrDefault(o => o.Id == "eligible_normalized" && o.Opcode == "and" &&
                o.Operands.SequenceEqual(new[] { "eligible_virtual_thread_mask", eligibleMask.Id }) && o.ResultType == u8)
                ?? throw new InvalidDataException("Runnable SMT mask normalization is missing.");
            HwOperationNode visibleReady = operations.SingleOrDefault(o => o.Id == "visible_ready_mask" && o.Opcode == "and" &&
                o.Operands.SequenceEqual(new[] { readyPortMask.Id, eligibleNormalized.Id }) && o.ResultType == u8)
                ?? throw new InvalidDataException("Live-ready port/runnable mask intersection is missing.");
            HwOperationNode backgroundCandidates = operations.SingleOrDefault(o => o.Id == "background_candidates" && o.Opcode == "and" &&
                o.Operands.SequenceEqual(new[] { visibleReady.Id, backgroundMask.Id }) && o.ResultType == u8)
                ?? throw new InvalidDataException("Visible-ready background mask operation is missing.");
            HwOperationNode backgroundNone = operations.SingleOrDefault(o => o.Id == "background_none" && o.Opcode == "eq" &&
                o.Operands.SequenceEqual(new[] { backgroundCandidates.Id, zeroU8.Id }) && o.ResultType == new HwBitVectorType(1))
                ?? throw new InvalidDataException("Background candidate empty check is missing.");
            HwOperationNode backgroundReady = operations.SingleOrDefault(o => o.Id == "background_ready" && o.Opcode == "not" &&
                o.Operands.SequenceEqual(new[] { backgroundNone.Id }) && o.ResultType == new HwBitVectorType(1))
                ?? throw new InvalidDataException("Background readiness inversion is missing.");
            HwOperationNode force = Op("and", tdm.Id, backgroundReady.Id, "force_tdm_value");
            HwOperationNode creditDisabled = operations.SingleOrDefault(o => o.Id == "credit_disabled" && o.Opcode == "not" &&
                o.Operands.SequenceEqual(new[] { "credit_fairness_enabled" }) && o.ResultType == new HwBitVectorType(1))
                ?? throw new InvalidDataException("Credit fairness inversion is missing.");
            HwOperationNode legacy = Op("and", force.Id, creditDisabled.Id, "legacy_rotate_value");
            HwOperationNode[] rankMuxes = Enumerable.Range(0, 4).Select(i => operations.SingleOrDefault(o =>
                o.Id == $"legacy_rank_value{i}" && o.Opcode == "mux" &&
                o.Operands.SequenceEqual(new[] { legacy.Id, $"rank{i}_rotated", $"rank{i}_base" }) &&
                o.ResultType == new HwBitVectorType(2)) ?? throw new InvalidDataException($"Legacy rank mux {i} changed.")).ToArray();
            HwPortContract present = Input("bundle_present", new HwBitVectorType(1));
            HwPortContract bundleCount = Input("bundle_count", new HwBitVectorType(32));
            Input("pipelined_fsp_enabled", new HwBitVectorType(1));
            Input("boundary_guard_blocked", new HwBitVectorType(1));
            Input("smt_port_valid_mask", u8);
            Input("smt_port_nonnull_mask", u8);
            Input("eligible_virtual_thread_mask", u8);
            Input("credit_fairness_enabled", new HwBitVectorType(1));
            foreach (string name in new[] { "is_tdm_slot", "force_tdm", "legacy_tdm_rotate" })
                Output(name, new HwBitVectorType(1));
            for (int i = 0; i < 4; i++) Output($"legacy_rank_{i}", new HwBitVectorType(2));
            if (present.Kind != HwSignalKind.Data || bundleCount.Kind != HwSignalKind.Data ||
                !module.Ports.Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]
                { "call_clock", "bundle_present", "bundle_count", "pipelined_fsp_enabled", "boundary_guard_blocked", "smt_port_valid_mask", "smt_port_nonnull_mask", "eligible_virtual_thread_mask", "credit_fairness_enabled", "cycle_count", "is_tdm_slot", "force_tdm", "legacy_tdm_rotate", "legacy_rank_0", "legacy_rank_1", "legacy_rank_2", "legacy_rank_3" }) ||
                operations.Any(o => o.Id != increment.Id && o.Id != equal.Id && o.Id != valid.Id && o.Id != phase.Id &&
                    o.Id != phaseZero.Id && o.Id != pipelineDisabled.Id && o.Id != boundaryClear.Id &&
                    o.Id != outerGatesClear.Id && o.Id != decodeEnabled.Id && o.Id != tdm.Id && o.Id != force.Id &&
                    o.Id != readyPortMask.Id && o.Id != eligibleNormalized.Id && o.Id != visibleReady.Id &&
                    o.Id != backgroundCandidates.Id &&
                    o.Id != backgroundNone.Id && o.Id != backgroundReady.Id &&
                    o.Id != creditDisabled.Id && o.Id != legacy.Id && !rankMuxes.Contains(o)) ||
                constants.Any(c => c.Id != one.Id && c.Id != eight.Id && c.Id != mask.Id && c.Id != zero.Id &&
                    c.Id != eligibleMask.Id && c.Id != backgroundMask.Id && c.Id != zeroU8.Id &&
                    !Enumerable.Range(0, 4).Any(i => c.Id == $"rank{i}_base" || c.Id == $"rank{i}_rotated")) ||
                !outputs.Select(o => o.OutputPort).ToHashSet(StringComparer.Ordinal).SetEquals(new[]
                { "cycle_count", "is_tdm_slot", "force_tdm", "legacy_tdm_rotate", "legacy_rank_0", "legacy_rank_1", "legacy_rank_2", "legacy_rank_3" }) ||
                outputs.Single(o => o.OutputPort == "is_tdm_slot").Value != "tdm_slot_value" ||
                outputs.Single(o => o.OutputPort == "force_tdm").Value != "force_tdm_value" ||
                outputs.Single(o => o.OutputPort == "legacy_tdm_rotate").Value != "legacy_rotate_value" ||
                Enumerable.Range(0, 4).Any(i => outputs.Single(o => o.OutputPort == $"legacy_rank_{i}").Value != rankMuxes[i].Id))
                throw new InvalidDataException("Scheduler TDM phase graph has an unexpected node, output, or source gate.");

            logic.AppendLine($"  localparam logic [31:0] {eight.Id} = 32'h8;");
            logic.AppendLine($"  localparam logic [{width - 1}:0] {one.Id} = {width}'h1;");
            logic.AppendLine($"  localparam logic [{width - 1}:0] {mask.Id} = {width}'h3f;");
            logic.AppendLine($"  localparam logic [{width - 1}:0] {zero.Id} = '0;");
            logic.AppendLine($"  localparam logic [7:0] {eligibleMask.Id} = 8'h0f;");
            logic.AppendLine($"  localparam logic [7:0] {backgroundMask.Id} = 8'h0e;");
            logic.AppendLine($"  localparam logic [7:0] {zeroU8.Id} = 8'h00;");
            for (int i = 0; i < 4; i++)
            {
                logic.AppendLine($"  localparam logic [1:0] rank{i}_base = 2'd{i};");
                logic.AppendLine($"  localparam logic [1:0] rank{i}_rotated = 2'd{(i + 1) % 4};");
            }
            logic.AppendLine($"  wire {equal.Id} = ({bundleCount.Name} == {eight.Id});");
            logic.AppendLine($"  wire {valid.Id} = {present.Name} && {equal.Id};");
            logic.AppendLine($"  wire [{width - 1}:0] {increment.Id} = {reg.Id} + {one.Id};");
            logic.AppendLine($"  always_ff @(posedge {clock.Name}) if ({valid.Id}) {reg.Id} <= {increment.Id};");
            logic.AppendLine($"  wire [{width - 1}:0] {phase.Id} = {reg.Id} & {mask.Id};");
            logic.AppendLine($"  wire {phaseZero.Id} = ({phase.Id} == {zero.Id});");
            logic.AppendLine($"  wire {pipelineDisabled.Id} = !pipelined_fsp_enabled;");
            logic.AppendLine($"  wire {boundaryClear.Id} = !boundary_guard_blocked;");
            logic.AppendLine($"  wire {outerGatesClear.Id} = {pipelineDisabled.Id} && {boundaryClear.Id};");
            logic.AppendLine($"  wire {decodeEnabled.Id} = {valid.Id} && {outerGatesClear.Id};");
            logic.AppendLine($"  wire {tdm.Id} = {decodeEnabled.Id} && {phaseZero.Id};");
            logic.AppendLine($"  wire [7:0] {readyPortMask.Id} = smt_port_valid_mask & smt_port_nonnull_mask;");
            logic.AppendLine($"  wire [7:0] {eligibleNormalized.Id} = eligible_virtual_thread_mask & {eligibleMask.Id};");
            logic.AppendLine($"  wire [7:0] {visibleReady.Id} = {readyPortMask.Id} & {eligibleNormalized.Id};");
            logic.AppendLine($"  wire [7:0] {backgroundCandidates.Id} = {visibleReady.Id} & {backgroundMask.Id};");
            logic.AppendLine($"  wire {backgroundNone.Id} = ({backgroundCandidates.Id} == {zeroU8.Id});");
            logic.AppendLine($"  wire {backgroundReady.Id} = !{backgroundNone.Id};");
            logic.AppendLine($"  wire {force.Id} = {tdm.Id} && {backgroundReady.Id};");
            logic.AppendLine($"  wire {creditDisabled.Id} = !credit_fairness_enabled;");
            logic.AppendLine($"  wire {legacy.Id} = {force.Id} && {creditDisabled.Id};");
            for (int i = 0; i < 4; i++)
                logic.AppendLine($"  wire [1:0] legacy_rank_value{i} = {legacy.Id} ? rank{i}_rotated : rank{i}_base;");

            HwOperationNode Op(string opcode, string lhs, string rhs, string id) => operations.SingleOrDefault(o => o.Id == id &&
                o.Opcode == opcode && o.Operands.SequenceEqual(new[] { lhs, rhs }) &&
                o.ResultType == (opcode == "eq" || id is "valid_call" or "outer_gates_clear" or "decode_enabled" or "tdm_slot_value" or "force_tdm_value" or "legacy_rotate_value" ? new HwBitVectorType(1) : reg.Type))
                ?? throw new InvalidDataException($"Scheduler TDM operation '{id}' does not match the source contract.");
            HwPortContract Input(string name, HwBitVectorType type) => module.Ports.SingleOrDefault(p => p.Name == name &&
                p.Direction == HwPortDirection.Input && p.Kind == HwSignalKind.Data && p.Type == type)
                ?? throw new InvalidDataException($"Scheduler TDM input '{name}' is missing or mistyped.");
            HwPortContract Output(string name, HwBitVectorType type) => module.Ports.SingleOrDefault(p => p.Name == name &&
                p.Direction == HwPortDirection.Output && p.Kind == HwSignalKind.Data && p.Type == type)
                ?? throw new InvalidDataException($"Scheduler TDM output '{name}' is missing or mistyped.");
        }
        StringBuilder text = new StringBuilder();
        text.AppendLine("// Candidate only; initial bits map the active C# field initializer; this module has no runtime reset.");
        text.AppendLine("// Target-specific power-up initialization and physical call-clock mapping remain unqualified.");
        text.AppendLine("// canonical-hwir-sha256: " + candidate.CanonicalDigest);
        string[] portDeclarations = module.Ports.Select(p =>
            $"{(p.Direction == HwPortDirection.Output ? "output" : "input")} logic {(p.Type.Width == 1 ? "" : $"[{p.Type.Width - 1}:0] ")}{p.Name}").ToArray();
        text.AppendLine($"module {module.Name}({string.Join(", ", portDeclarations)});");
        text.AppendLine($"  logic [{width - 1}:0] {reg.Id};");
        text.Append(logic);
        foreach (HwOutputDriveNode outputDrive in outputs)
            text.AppendLine($"  assign {outputDrive.OutputPort} = {outputDrive.Value};");
        text.AppendLine($"  initial {reg.Id} = {width}'h{initial};");
        text.AppendLine("endmodule");
        return text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
