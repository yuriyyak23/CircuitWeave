using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>Structural admission for the bounded, single-transaction temporal sharing FSM.</summary>
internal static class TemporalValidator
{
    internal static string? Check(HwModule module, int latency, CancellationToken token)
    {
        if (latency is < 4 or > 18 || module.Contract?.Timing is not { } timing ||
            timing.InitiationInterval != latency)
            return "Temporal sharing requires latency and initiation interval N+2 in the range 4..18.";

        int stages = latency - 2;
        HwRegisterNode[] registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        if (registers.Length == 0 || string.IsNullOrEmpty(registers[0].Enable))
            return "Temporal FSM requires one shared external enable and reset-dominates-hold on every register.";
        string sharedEnable = registers[0].Enable!;
        if (sharedEnable == HwClockedProfiles.ValidInput ||
            registers.Any(register => register.Enable != sharedEnable ||
                register.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold))
            return "Temporal FSM requires one shared external enable and reset-dominates-hold on every register.";
        if (module.Ports.Count(port => port.Name == sharedEnable && port.Kind == HwSignalKind.Data &&
                port.Direction == HwPortDirection.Input && port.Type == new HwBitVectorType(1)) != 1)
            return "Temporal FSM enable must be a unique one-bit data input.";

        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        Dictionary<string, HwRegisterNode> phases = registers.Where(register => register.Id.StartsWith("cw_phase_", StringComparison.Ordinal))
            .ToDictionary(register => register.Id, StringComparer.Ordinal);
        if (phases.Count != latency || Enumerable.Range(0, latency)
                .Any(index => !phases.ContainsKey($"cw_phase_{index}")))
            return "Temporal FSM must contain exactly cw_phase_0 through cw_phase_(N+1).";

        HwResetContract? reset = module.Contract.Reset;
        if (reset is null || reset.Value != string.Empty)
            return "Temporal FSM module reset value must be empty; registers carry their own reset patterns.";
        for (int index = 0; index < latency; index++)
        {
            token.ThrowIfCancellationRequested();
            HwRegisterNode phase = phases[$"cw_phase_{index}"];
            if (phase.Type != new HwBitVectorType(1) || phase.Reset?.Value != (index == 0 ? "1" : "0") ||
                phase.NextValue != $"cw_phase_{(index + latency - 1) % latency}")
                return $"Temporal phase cw_phase_{index} must be a one-bit reset token in the exact cyclic ring.";
        }

        HwRegisterNode[] done = registers.Where(register => register.Id == "cw_done").ToArray();
        if (done.Length != 1 || done[0].Type != new HwBitVectorType(1) ||
            done[0].Reset?.Value != "0" || done[0].NextValue != $"cw_phase_{latency - 1}")
            return "Temporal FSM cw_done must reset low and sample the final phase.";
        if (module.Ports.Count(port => port.Name == HwClockedProfiles.ValidOutput &&
                port.Direction == HwPortDirection.Output && port.Kind == HwSignalKind.Data &&
                port.Type == new HwBitVectorType(1) && port.ClockDomain == timing.ClockDomain) != 1 ||
            module.Nodes.OfType<HwOutputDriveNode>().Count(drive =>
                drive.OutputPort == HwClockedProfiles.ValidOutput && drive.Value == "cw_done") != 1)
            return "Temporal FSM out_valid must be driven directly by cw_done.";

        HwRegisterNode[] slots = registers.Where(register => register.Id.StartsWith("cw_slot_", StringComparison.Ordinal))
            .ToArray();
        if (slots.Length != stages || Enumerable.Range(1, stages).Any(index =>
                slots.Count(slot => slot.Id == $"cw_slot_{index}") != 1))
            return "Temporal FSM must contain exactly cw_slot_1 through cw_slot_N.";
        HwOperationNode[] units = module.Nodes.OfType<HwOperationNode>()
            .Where(operation => operation.Id == "cw_shared_fu").ToArray();
        if (units.Length != 1 || units[0].Opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor"))
            return "Temporal FSM requires exactly one supported cw_shared_fu arithmetic operation.";
        HwOperationNode unit = units[0];

        foreach (int index in Enumerable.Range(1, stages))
        {
            HwRegisterNode slot = slots.Single(register => register.Id == $"cw_slot_{index}");
            if (slot.Type != unit.ResultType ||
                !nodes.TryGetValue(slot.NextValue, out HwNode? next) ||
                next is not HwMuxNode { } mux || mux.Condition != $"cw_phase_{index}" ||
                mux.WhenTrue != unit.Id || mux.WhenFalse != slot.Id || mux.ResultType != slot.Type)
                return $"Temporal stage cw_slot_{index} must load cw_shared_fu on its phase and otherwise hold.";
        }

        HwRegisterNode[] samples = registers.Where(register => register.Id.StartsWith("cw_sample_", StringComparison.Ordinal))
            .ToArray();
        if (Enumerable.Range(0, samples.Length).Any(index =>
                samples.Count(sample => sample.Id == $"cw_sample_{index}") != 1))
            return "Temporal inputs must be captured in consecutively numbered cw_sample_0-based registers.";
        foreach (HwRegisterNode sample in samples)
        {
            if (!nodes.TryGetValue(sample.NextValue, out HwNode? sampleNext) ||
                sampleNext is not HwMuxNode sampleMux || sampleMux.Condition != "cw_phase_0" ||
                sampleMux.WhenFalse != sample.Id ||
                !module.Ports.Any(port => port.Name == sampleMux.WhenTrue &&
                    port.Direction == HwPortDirection.Input && port.Kind == HwSignalKind.Data &&
                    port.Type == sample.Type) || sample.Reset?.Value != new string('0', sample.Type.Width))
                return $"Temporal sample {sample.Id} must capture a data input in phase zero and otherwise hold at reset zero.";
        }
        if (samples.Select(sample => ((HwMuxNode)nodes[sample.NextValue]).WhenTrue)
                .Distinct(StringComparer.Ordinal).Count() != samples.Length)
            return "Temporal sample registers must capture distinct data inputs.";

        Dictionary<string, int> slotPhases = slots.ToDictionary(slot => slot.Id,
            slot => int.Parse(slot.Id.AsSpan("cw_slot_".Length), System.Globalization.CultureInfo.InvariantCulture),
            StringComparer.Ordinal);

        bool Available(string root, int phase)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            Stack<string> pending = new Stack<string>();
            pending.Push(root);
            while (pending.TryPop(out string? signal))
            {
                token.ThrowIfCancellationRequested();
                if (!seen.Add(signal)) continue;
                if (!nodes.TryGetValue(signal, out HwNode? node) || phases.ContainsKey(signal) ||
                    signal == "cw_done" || signal == unit.Id ||
                    slotPhases.TryGetValue(signal, out int issue) && issue >= phase)
                    return false;
                switch (node)
                {
                    case HwRegisterNode or HwConstantNode:
                        break;
                    case HwOperationNode operation:
                        foreach (string input in operation.Operands) pending.Push(input);
                        break;
                    case HwMuxNode mux:
                        pending.Push(mux.Condition);
                        pending.Push(mux.WhenTrue);
                        pending.Push(mux.WhenFalse);
                        break;
                    case HwRomReadNode rom:
                        pending.Push(rom.Address);
                        break;
                    default:
                        return false;
                }
            }
            return true;
        }

        // Each selected cone may read sampled inputs, source state and earlier slots.
        foreach (string operand in unit.Operands)
        {
            string selected = operand;
            for (int index = 1; index < stages; index++)
            {
                if (!nodes.TryGetValue(selected, out HwNode? selector) ||
                    selector is not HwMuxNode selectorMux || selectorMux.Condition != $"cw_phase_{index}")
                    return "Temporal shared-FU operands require phase1..phaseN-1 selector chains.";
                if (!Available(selectorMux.WhenTrue, index))
                    return "Temporal FU input depends on an unavailable value at its issue phase.";
                selected = selectorMux.WhenFalse;
            }
            if (!Available(selected, stages))
                return "Temporal FU final issue input depends on an unavailable value.";
        }

        HwRegisterNode[] outputRegisters = registers.Where(register =>
            module.Nodes.OfType<HwOutputDriveNode>().Any(drive =>
                drive.OutputPort != HwClockedProfiles.ValidOutput && drive.Value == register.Id)).ToArray();
        HwOutputDriveNode[] drives = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
        HwPortContract[] outputPorts = module.Ports.Where(port => port.Direction == HwPortDirection.Output &&
            port.Kind == HwSignalKind.Data && port.Name != HwClockedProfiles.ValidOutput).ToArray();
        if (drives.Length != outputPorts.Length + 1 ||
            outputPorts.Length == 0)
            return "Temporal outputs must have one explicit drive per data output.";
        foreach (HwPortContract output in outputPorts)
        {
            token.ThrowIfCancellationRequested();
            HwOutputDriveNode[] portDrives = drives.Where(item => item.OutputPort == output.Name).ToArray();
            if (portDrives.Length != 1)
                return $"Temporal output '{output.Name}' must have exactly one register driver.";
            HwOutputDriveNode drive = portDrives[0];
            HwRegisterNode? outputRegister = outputRegisters.SingleOrDefault(item => item.Id == drive.Value);
            if (outputRegister is null || outputRegister.Type != output.Type ||
                !nodes.TryGetValue(outputRegister.NextValue, out HwNode? next) ||
                next is not HwMuxNode outputMux || outputMux.Condition != $"cw_phase_{latency - 1}" ||
                outputMux.WhenFalse != outputRegister.Id ||
                outputMux.ResultType != output.Type || !Available(outputMux.WhenTrue, latency - 1))
                return $"Temporal output '{output.Name}' must be a register updated on the last phase and otherwise held.";
        }

        HashSet<string> outputRegisterIds = outputRegisters.Select(register => register.Id).ToHashSet(StringComparer.Ordinal);
        foreach (HwRegisterNode state in registers.Where(register => !phases.ContainsKey(register.Id) &&
                     register.Id != "cw_done" && !register.Id.StartsWith("cw_slot_", StringComparison.Ordinal) &&
                     !register.Id.StartsWith("cw_sample_", StringComparison.Ordinal) &&
                     !outputRegisterIds.Contains(register.Id)))
        {
            if (!nodes.TryGetValue(state.NextValue, out HwNode? next) ||
                next is not HwMuxNode stateMux || stateMux.Condition != $"cw_phase_{latency - 1}" ||
                stateMux.WhenFalse != state.Id || stateMux.ResultType != state.Type ||
                !Available(stateMux.WhenTrue, latency - 1))
                return $"Temporal state register '{state.Id}' must commit on the final phase and otherwise hold.";
        }

        // The shared operation may be steered by phase-controlled muxes; constrain
        // the node vocabulary so no second execution resource or hidden state exists.
        HwOperationNode[] allOperations = module.Nodes.OfType<HwOperationNode>().ToArray();
        if (module.Nodes.Any(node => node is not (HwRegisterNode or HwOperationNode or
                HwMuxNode or HwOutputDriveNode or HwConstantNode or HwRomReadNode)) ||
            allOperations.Count(operation => operation.Id == unit.Id) != 1 ||
            allOperations.Any(operation => operation.Id != unit.Id && operation.Opcode == unit.Opcode))
            return "Temporal FSM contains nodes outside its registers, mux steering, one shared operation and output drives.";

        return null;
    }
}
