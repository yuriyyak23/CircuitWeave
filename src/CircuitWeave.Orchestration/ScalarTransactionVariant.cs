using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Installs an admitted scalar combinational body in a clocked wrapper or bounded transaction FSM.</summary>
internal static class ScalarTransactionVariant
{
    internal static HwValidationResult Build(HwDesign source, HardwareScheduleRequest constraints,
        string moduleName, bool fsm, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(constraints);
        token.ThrowIfCancellationRequested();
        HwValidationResult Refuse(string message) => new(false, null,
            [new("CWO-TXN-VARIANT-001", HwDiagnosticSeverity.Error, message)]);
        HwValidationResult admitted = new FailClosedHardwareIrValidator().Validate(source, token);
        if (!admitted.Accepted || admitted.Validated is null || admitted.Validated.Design.Modules is not [var admittedModule] ||
            admittedModule.Contract?.Kind != HwModuleKind.Combinational)
            return Refuse("Expected one fail-closed admitted scalar combinational BIR.");
        source = admitted.Validated.Design;
        if (source.Modules is not [var input] || input.Contract is not
            { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap } sourceContract ||
            input.Instances.Count != 0 || input.Origin is null ||
            string.IsNullOrWhiteSpace(source.Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(source.Toolchain.LanguageVersion) || string.IsNullOrWhiteSpace(source.Toolchain.BackendId) ||
            string.IsNullOrWhiteSpace(sourceContract.SemanticId) || string.IsNullOrWhiteSpace(moduleName))
            return Refuse("Expected one admitted pure scalar combinational BIR with pinned source and toolchain identity.");
        HwPortContract[] outputs = input.Ports.Where(p => p.Direction == HwPortDirection.Output && p.Kind == HwSignalKind.Data).ToArray();
        HwOutputDriveNode[] drives = input.Nodes.OfType<HwOutputDriveNode>().ToArray();
        if (outputs is not [var output] || drives is not [var drive] || drive.OutputPort != output.Name ||
            drive.Value is null || input.Ports.Any(p => p.Kind is HwSignalKind.Clock or HwSignalKind.Reset))
            return Refuse("Scalar BIR must expose exactly one directly driven data result and no clock/reset ports.");
        if (input.Nodes.Any(n => n is HwRegisterNode or HwMemoryNode or HwRam1R1WNode or HwChannelNode or HwAssertionNode or HwWireNode) ||
            input.Nodes.Any(n => n is not (HwConstantNode or HwOperationNode or HwMuxNode or HwRomReadNode or HwOutputDriveNode)))
            return Refuse("Scalar BIR contains stateful or unsupported effects that this wrapper cannot preserve.");
        if (constraints.ClockPort == constraints.ResetPort || constraints.ClockPort == constraints.EnablePort ||
            constraints.ResetPort == constraints.EnablePort || output.Name == constraints.ClockPort ||
            output.Name == constraints.ResetPort || output.Name == constraints.EnablePort ||
            input.Ports.Any(p => p.Name == constraints.ClockPort || p.Name == constraints.ResetPort || p.Name == constraints.EnablePort) ||
            constraints.OutputResetBits.Length != output.Type.Width ||
            constraints.OutputResetBits.Any(ch => ch is not ('0' or '1')))
            return Refuse("Clock, reset, enable and result reset bindings must be distinct and type exact.");

        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        foreach (HwPortContract port in input.Ports)
            if (!names.Add(port.Name)) return Refuse("Scalar BIR contains duplicate port names.");
        foreach (HwNode node in input.Nodes)
            if (!names.Add(node.Id)) return Refuse("Scalar BIR contains duplicate signal names.");
        if (fsm)
        {
            foreach (string name in new[] { constraints.ClockPort, constraints.ResetPort, constraints.EnablePort,
                         HwClockedProfiles.ValidOutput, "cw_pc_0", "cw_pc_1", "cw_pc_2", "cw_edge_0_1", "cw_edge_1_2",
                         "cw_edge_2_0", "cw_done", "cw_result", "cw_result_load", "cw_valid_drive" })
                if (!names.Add(name)) return Refuse("Scalar BIR collides with a reserved transaction control signal.");
            foreach (string name in input.Ports.Select(p => p.Name).Concat(input.Nodes.Select(n => n.Id)))
                if (name.StartsWith("cw_", StringComparison.Ordinal))
                    return Refuse("Scalar BIR collides with the reserved control namespace.");
        }
        else if (!names.Add("tx_result"))
            return Refuse("Scalar BIR collides with the temporal result register.");

        token.ThrowIfCancellationRequested();
        HwBitVectorType bit = new HwBitVectorType(1);
        HwResetContract reset = new HwResetContract(constraints.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "");
        List<HwPortContract> ports = new List<HwPortContract>
        {
            new(constraints.ClockPort, HwPortDirection.Input, bit, HwSignalKind.Clock),
            new(constraints.ResetPort, HwPortDirection.Input, bit, HwSignalKind.Reset),
            new(constraints.EnablePort, HwPortDirection.Input, bit)
        };
        ports.AddRange(input.Ports.Where(p => p.Direction == HwPortDirection.Input));
        ports.Add(output with { ClockDomain = constraints.ClockPort });
        if (fsm) ports.Add(new(HwClockedProfiles.ValidOutput, HwPortDirection.Output, bit, ClockDomain: constraints.ClockPort));
        List<HwNode> nodes = new List<HwNode>(input.Nodes.Count + 20);
        string nextId = "cw_result";
        string mappedResult = drive.Value;
        if (fsm)
        {
            // Idle->execute->commit->idle is the smallest transaction graph accepted by the
            // existing validator. The source combinational cone remains intact between samples
            // and commit, so all scalar BIR effects feed the held result.
            string zero = "cw_zero", one = "cw_one";
            nodes.Add(new HwConstantNode(zero, bit, "0", input.Origin));
            nodes.Add(new HwConstantNode(one, bit, "1", input.Origin));
            nodes.Add(new HwMuxNode("cw_edge_0_1", "cw_pc_0", one, zero, bit, input.Origin));
            nodes.Add(new HwMuxNode("cw_edge_1_2", "cw_pc_1", one, zero, bit, input.Origin));
            nodes.Add(new HwMuxNode("cw_edge_2_0", "cw_pc_2", one, zero, bit, input.Origin));
            nodes.Add(new HwRegisterNode("cw_pc_0", bit, constraints.ClockPort, "cw_edge_2_0", constraints.EnablePort,
                reset with { Value = "1" }, input.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
            nodes.Add(new HwRegisterNode("cw_pc_1", bit, constraints.ClockPort, "cw_edge_0_1", constraints.EnablePort,
                reset with { Value = "0" }, input.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
            nodes.Add(new HwRegisterNode("cw_pc_2", bit, constraints.ClockPort, "cw_edge_1_2", constraints.EnablePort,
                reset with { Value = "0" }, input.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
            nodes.Add(new HwRegisterNode("cw_done", bit, constraints.ClockPort, "cw_edge_2_0", constraints.EnablePort,
                reset with { Value = "0" }, input.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
            nodes.Add(new HwOutputDriveNode("cw_valid_drive", HwClockedProfiles.ValidOutput, "cw_done", input.Origin));

            // Capture every scalar argument while idle. Substitution rewrites the same
            // source combinational graph, preserving data dependencies through stalls.
            Dictionary<string, string> substitutions = new Dictionary<string, string>(StringComparer.Ordinal);
            int argument = 0;
            foreach (HwPortContract? port in input.Ports.Where(p => p.Direction == HwPortDirection.Input && p.Kind == HwSignalKind.Data))
            {
                token.ThrowIfCancellationRequested();
                string sample = $"cw_arg_{argument++}";
                substitutions.Add(port.Name, sample);
                string load = $"cw_arg_load_{argument}";
                nodes.Add(new HwMuxNode(load, "cw_pc_0", port.Name, sample, port.Type, input.Origin));
                nodes.Add(new HwRegisterNode(sample, port.Type, constraints.ClockPort, load, constraints.EnablePort,
                    reset with { Value = new string('0', port.Type.Width) }, input.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
            }
            string Map(string id) => substitutions.GetValueOrDefault(id, id);
            foreach (HwNode node in input.Nodes)
            {
                token.ThrowIfCancellationRequested();
                if (node is HwOutputDriveNode) continue;
                nodes.Add(node switch
                {
                    HwConstantNode c => c with { },
                    HwOperationNode op => op with { Operands = op.Operands.Select(Map).ToArray() },
                    HwMuxNode mux => mux with { Condition = Map(mux.Condition), WhenTrue = Map(mux.WhenTrue), WhenFalse = Map(mux.WhenFalse) },
                    HwRomReadNode rom => rom with { Address = Map(rom.Address) },
                    _ => throw new InvalidDataException("Unsupported scalar BIR node.")
                });
            }
            mappedResult = Map(drive.Value);
            nextId = "cw_result";
            nodes.Add(new HwMuxNode("cw_result_load", "cw_edge_2_0", mappedResult, "cw_result", output.Type, input.Origin));
            nodes.Add(new HwRegisterNode(nextId, output.Type, constraints.ClockPort, "cw_result_load", constraints.EnablePort,
                reset with { Value = constraints.OutputResetBits }, input.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
            nodes.Add(new HwOutputDriveNode("cw_result_drive", output.Name, nextId, input.Origin));
        }
        else
        {
            foreach (HwNode node in input.Nodes)
            {
                token.ThrowIfCancellationRequested();
                if (node is HwOutputDriveNode) continue;
                nodes.Add(node switch
                {
                    HwConstantNode c => c with { },
                    HwOperationNode op => op with { },
                    HwMuxNode mux => mux with { },
                    HwRomReadNode rom => rom with { },
                    _ => throw new InvalidDataException("Unsupported scalar BIR node.")
                });
            }
            mappedResult = drive.Value;
            nodes.Add(new HwRegisterNode("tx_result", output.Type, constraints.ClockPort, mappedResult,
                constraints.EnablePort, reset with { Value = constraints.OutputResetBits }, input.Origin,
                HwRegisterEnablePolicy.ResetDominatesHold));
            nodes.Add(new HwOutputDriveNode("tx_result_drive", output.Name, "tx_result", input.Origin));
        }

        HwTimingContract timing = new HwTimingContract(fsm ? 3 : 1, fsm ? 3 : 1, constraints.ClockPort);
        HwHardwareContract contract = new HwHardwareContract(sourceContract.SemanticId, HwModuleKind.Clocked, ports,
            timing, reset, Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None);
        HwModule module = new HwModule(moduleName, moduleName, ports, nodes, [], contract, input.Origin,
            ClockDomains: [new HwClockDomain(constraints.ClockPort, HwClockEdge.Rising, constraints.ResetPort)]);
        HwDesign design = new HwDesign("hwir/v0.1", moduleName, [module],
            source.Toolchain with { HardwareLanguageProfile = fsm ? HwClockedProfiles.TransactionFsm : HwClockedProfiles.PerRegisterReset }, []);
        return new FailClosedHardwareIrValidator().Validate(design, token);
    }
}
