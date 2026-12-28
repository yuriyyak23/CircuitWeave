using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>
/// Structural diagnostics only. Success is never a HwValidatedDesign and grants
/// neither semantic hardware admission nor permission to emit/accept RTL.
/// </summary>
public sealed record HwStructuralPreflightResult(bool WellFormed,
    IReadOnlyList<HwDiagnostic> Diagnostics);

/// <summary>
/// Deterministic, fail-closed structural checks before the full HWIR semantic
/// validator. Width-dependent opcodes, time, X propagation and equivalence remain
/// the responsibility of the separate semantic admission/verification ladder.
/// </summary>
public sealed class HardwareIrStructuralPreflight
{
    public HwStructuralPreflightResult Check(HwDesign design,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        List<HwDiagnostic> failures = new List<HwDiagnostic>();
        void Error(string code, string detail) =>
            failures.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, detail));

        if (design.SchemaVersion == "hwir/v0.2")
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (design.Toolchain?.HardwareLanguageProfile == "hwp-banked-ram-1r1w-v1")
            {
                HwModule? module = design.Modules is { Count: 1 } ? design.Modules[0] : null;
                if (module?.Nodes is not { Count: 2 } || module.Ports is not { Count: 7 } ||
                    module.Instances is not { Count: 0 } || module.Id != design.TopModule ||
                    module.Nodes.OfType<HwBankedRam1R1WNode>().ToArray() is not [var ram] ||
                    module.Nodes.OfType<HwOutputDriveNode>().ToArray() is not [var drive] ||
                    drive.Value != ram.Id || ram.Contract is null ||
                    ram.Contract.ClockDomain != ram.Clock ||
                    module.Contract is not { Kind: HwModuleKind.Memory, Reset: null } contract ||
                    contract.Memory != ram.Contract ||
                    contract.Timing != new HwTimingContract(1, 1, ram.Clock) ||
                    module.ClockDomains is not [var domain] ||
                    domain != new HwClockDomain(ram.Clock, HwClockEdge.Rising, null) ||
                    contract.Ports is not { Count: 7 } ||
                    contract.Ports.Any(p => p is null) || module.Ports.Any(p => p is null) ||
                    !contract.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)
                        .SequenceEqual(module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)))
                    Error("HWI0111", "Banked RAM profile requires one top module, one RAM and one output drive with a matching clock.");
                else
                {
                    try
                    {
                        BankedRamPortValidatorV1.Validate(new BankedRamProfileV1(ram.Id, ram.Clock,
                            ram.ReadAddress, ram.ReadEnable, ram.WriteAddress, ram.WriteData,
                            ram.WriteEnable, ram.Contract.ReadDuringWrite, ram.InitialBanks),
                            drive.OutputPort, ram.Clock, module.Ports, cancellationToken);
                    }
                    catch (Exception e) when (e is InvalidDataException or ArgumentException)
                    {
                        Error("HWI0111", "Banked RAM profile has invalid ports, identifiers, collision mode or initial banks.");
                    }
                }
            }
            Error("HWI0110", "HWIR v0.2 strict admission is unavailable pending a banked RAM semantic contract for registered read-data initialization, disabled read enable and edge/collision ordering, including NoChange, and a v0.2 canonical digest/serializer-consumer contract.");
            return new(false, failures);
        }

        if (design.SchemaVersion != "hwir/v0.1" ||
            string.IsNullOrWhiteSpace(design.TopModule) ||
            design.Modules is null || design.Modules.Count == 0 ||
            design.Toolchain is null ||
            string.IsNullOrWhiteSpace(design.Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(design.Toolchain.BackendId))
        {
            Error("HWI0100", "HWIR schema/top/toolchain/modules are not fully specified.");
            return new(false, failures);
        }
        Dictionary<string, HwModule> modules = new Dictionary<string, HwModule>(StringComparer.Ordinal);
        foreach (HwModule? m in design.Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (m is null || string.IsNullOrWhiteSpace(m.Id) ||
                string.IsNullOrWhiteSpace(m.Name) || m.Ports is null ||
                m.Nodes is null || m.Instances is null)
            {
                Error("HWI0101", "Module ID/name/ports/nodes/instances are required.");
                continue;
            }
            if (!modules.TryAdd(m.Id, m))
                Error("HWI0101", $"Duplicate module ID '{m.Id}'.");
        }
        if (!modules.ContainsKey(design.TopModule))
            Error("HWI0101", $"Missing top module '{design.TopModule}'.");

        // Reject malformed record fields across the ENTIRE design before traversing
        // children: a valid parent may otherwise dereference an invalid child port,
        // null operand, or null instance mapping. These are typed HWI refusals, not
        // programmer exceptions. Bound recursion and operand fan-out up front.
        if (modules.Count > 81)
            Error("HWI0100", "Structural module budget (81) exceeded.");
        foreach (HwModule? m in modules.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            if (m.Ports.Count > 1024 || m.Ports.Any(port =>
                port is null || string.IsNullOrWhiteSpace(port.Name) || port.Type is null))
                Error("HWI0102", $"Module '{m.Id}' contains a null/invalid port or exceeds 1024 ports.");
            if (m.Contract?.Ports is { } declaredPorts &&
                (declaredPorts.Count > 1024 || declaredPorts.Any(port =>
                    port is null || string.IsNullOrWhiteSpace(port.Name) || port.Type is null)))
                Error("HWI0102", $"Module '{m.Id}' contains an invalid declared contract port.");
            if (m.Nodes.Count > FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances ||
                (long)m.Nodes.Count + m.Instances.Count > FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances ||
                m.Nodes.Any(node =>
                node is null || string.IsNullOrWhiteSpace(node.Id) ||
                node is HwConstantNode { Type: null } ||
                node is HwOperationNode { ResultType: null } ||
                node is HwMuxNode { ResultType: null } ||
                node is HwRomReadNode { ResultType: null } ||
                node is HwWireNode { WireType: null } ||
                node is HwRegisterNode { Type: null } ||
                node is HwRam1R1WNode { Contract: null } ||
                node is HwChannelNode { PayloadType: null }))
                Error("HWI0103", $"Module '{m.Id}' contains a null/invalid node or exceeds the combined {FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances}-item node/instance budget.");
            if (m.Nodes.OfType<HwRomReadNode>().Sum(rom => (long)(rom.Words.IsDefault ? 0 : rom.Words.Length)) > 4096)
                Error("HWI0103", $"Module '{m.Id}' exceeds the aggregate 4096-word ROM budget.");
            foreach (HwNode node in m.Nodes)
            {
                if (node is HwBankedRam1R1WNode)
                    Error("HWI0107", $"Module '{m.Id}' contains a banked RAM unsupported by the v0.1 structural profile.");
                if (node is HwOperationNode op &&
                    (op.Operands is null || op.Operands.Count > 128 ||
                     op.Operands.Any(string.IsNullOrWhiteSpace)))
                    Error("HWI0105", $"Module '{m.Id}' has null/invalid operation dependencies.");
                if (node is HwMuxNode mux &&
                    (string.IsNullOrWhiteSpace(mux.Condition) ||
                     string.IsNullOrWhiteSpace(mux.WhenTrue) ||
                     string.IsNullOrWhiteSpace(mux.WhenFalse)))
                    Error("HWI0105", $"Module '{m.Id}' has null/invalid mux dependencies.");
                if (node is HwRomReadNode rom &&
                    (string.IsNullOrWhiteSpace(rom.Address) || rom.Words.IsDefault ||
                     rom.Words.Length is < 1 or > 256 || rom.Words.Any(string.IsNullOrWhiteSpace)))
                    Error("HWI0105", $"Module '{m.Id}' has null/invalid bounded ROM dependencies.");
                if (node is HwRegisterNode reg && string.IsNullOrWhiteSpace(reg.NextValue))
                    Error("HWI0107", $"Module '{m.Id}' has null/invalid register next-state dependency.");
                if (node is HwRam1R1WNode ram && (string.IsNullOrWhiteSpace(ram.Clock) ||
                    string.IsNullOrWhiteSpace(ram.ReadAddress) || string.IsNullOrWhiteSpace(ram.ReadEnable) ||
                    string.IsNullOrWhiteSpace(ram.WriteAddress) || string.IsNullOrWhiteSpace(ram.WriteData) ||
                    string.IsNullOrWhiteSpace(ram.WriteEnable) || ram.InitialBytes.IsDefault || ram.InitialBytes.Length > 4096))
                    Error("HWI0107", $"Module '{m.Id}' has null/invalid executable RAM fields or initialization.");
            }
            if (m.Instances.Count > 128 || m.Instances.Any(inst =>
                inst is null || string.IsNullOrWhiteSpace(inst.Id) ||
                string.IsNullOrWhiteSpace(inst.ModuleReference) ||
                inst.PortConnections is null || inst.Parameters is null ||
                inst.PortConnections.Count > 1024 ||
                inst.PortConnections.Any(kv =>
                    string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))))
                Error("HWI0108", $"Module '{m.Id}' contains invalid instance mappings or exceeds 128 instances.");
        }
        if (failures.Count > 0)
            return new(false, failures.ToArray());

        foreach (HwModule? m in modules.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Dictionary<string, HwBitVectorType> symbols = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
            Dictionary<string, HwNode> nodes = new Dictionary<string, HwNode>(StringComparer.Ordinal);
            foreach (HwPortContract? port in m.Ports)
            {
                if (port is null || string.IsNullOrWhiteSpace(port.Name) ||
                    port.Type is null || port.Type.Width < 1 || port.Type.Width > 65536 ||
                    !symbols.TryAdd(port.Name, port.Type))
                    Error("HWI0102", $"Module '{m.Id}' has an invalid/duplicate port or bit width.");
            }
            foreach (HwNode? n in m.Nodes)
            {
                if (n is null || string.IsNullOrWhiteSpace(n.Id) ||
                    n is HwInstanceNode || !nodes.TryAdd(n.Id, n) ||
                    symbols.ContainsKey(n.Id))
                {
                    Error("HWI0103", $"Module '{m.Id}' has a duplicate/invalid node ID or mixed instance ownership.");
                    continue;
                }
                HwBitVectorType? ty = n switch
                {
                    HwConstantNode c => c.Type,
                    HwOperationNode o => o.ResultType,
                    HwMuxNode u => u.ResultType,
                    HwRomReadNode r => r.ResultType,
                    HwWireNode w => w.WireType,
                    HwRegisterNode reg => reg.Type,
                    HwRam1R1WNode => new HwBitVectorType(8),
                    HwChannelNode ch => ch.PayloadType,
                    _ => null
                };
                if (ty is not null)
                {
                    if (ty.Width < 1 || ty.Width > 65536)
                        Error("HWI0102", $"Node '{n.Id}' has invalid width '{ty.Width}'.");
                    symbols[n.Id] = ty;
                }
                if (n is HwConstantNode constant &&
                    (constant.BitPattern is null ||
                     constant.BitPattern.Length != constant.Type.Width ||
                     constant.BitPattern.Any(ch => ch is not ('0' or '1' or 'x' or 'X' or 'z' or 'Z')) ||
                     !constant.Type.FourState &&
                     constant.BitPattern.Any(ch => ch is 'x' or 'X' or 'z' or 'Z')))
                    Error("HWI0104", $"Constant '{n.Id}' has invalid bit-pattern or unadmitted X/Z.");
            }
            HashSet<string> instanceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (HwInstanceNode? inst in m.Instances)
            {
                if (inst is null || string.IsNullOrWhiteSpace(inst.Id) ||
                    symbols.ContainsKey(inst.Id) || nodes.ContainsKey(inst.Id) ||
                    !instanceIds.Add(inst.Id))
                {
                    Error("HWI0103", $"Duplicate/invalid instance ID in '{m.Id}'.");
                    continue;
                }
                if (!modules.TryGetValue(inst.ModuleReference, out HwModule? referenced))
                {
                    Error("HWI0108", $"Unresolved instance module '{inst.ModuleReference}'.");
                    continue;
                }
                if (inst.PortConnections is null || inst.Parameters is null ||
                    referenced.Ports is null ||
                    referenced.Ports.Select(p => p.Name)
                        .Except(inst.PortConnections.Keys, StringComparer.Ordinal).Any() ||
                    inst.PortConnections.Keys.Except(referenced.Ports.Select(p => p.Name),
                        StringComparer.Ordinal).Any())
                {
                    Error("HWI0108", $"Instance '{inst.Id}' has incomplete/unknown port mappings.");
                    continue;
                }
                foreach (KeyValuePair<string, string> connection in inst.PortConnections)
                {
                    if (!symbols.TryGetValue(connection.Value, out HwBitVectorType? wireType))
                    {
                        Error("HWI0105", $"Instance '{inst.Id}' references missing signal '{connection.Value}'.");
                        continue;
                    }
                    HwPortContract remotePort = referenced.Ports.Single(p => p.Name == connection.Key);
                    if (remotePort.Type.Width != wireType.Width ||
                        remotePort.Type.Signedness != wireType.Signedness ||
                        remotePort.Type.FourState != wireType.FourState)
                        Error("HWI0102", $"Instance '{inst.Id}' port '{connection.Key}' has mismatched type.");
                }
            }

            Dictionary<string, string[]> graph = new Dictionary<string, string[]>(StringComparer.Ordinal);
            void HasSignal(string from, string? referenced)
            {
                if (string.IsNullOrWhiteSpace(referenced) || !symbols.ContainsKey(referenced))
                    Error("HWI0105", $"'{from}' references missing signal '{referenced}'.");
            }
            foreach (HwNode? node in nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch (node)
                {
                    case HwOperationNode op:
                        if (string.IsNullOrWhiteSpace(op.Opcode) || op.Operands is null ||
                            op.Operands.Count == 0 || op.Faults == HwFaultSemantics.Refused)
                            Error("HWI0106", $"Operation '{op.Id}' is incomplete/refused.");
                        else
                        {
                            foreach (string input in op.Operands) HasSignal(op.Id, input);
                            graph[op.Id] = op.Operands.ToArray();
                        }
                        break;
                    case HwMuxNode mux:
                        HasSignal(mux.Id, mux.Condition);
                        HasSignal(mux.Id, mux.WhenTrue);
                        HasSignal(mux.Id, mux.WhenFalse);
                        if (symbols.TryGetValue(mux.Condition, out HwBitVectorType? selector) && selector.Width != 1 ||
                            symbols.TryGetValue(mux.WhenTrue, out HwBitVectorType? yes) && yes != mux.ResultType ||
                            symbols.TryGetValue(mux.WhenFalse, out HwBitVectorType? no) && no != mux.ResultType)
                            Error("HWI0102", $"Mux '{mux.Id}' has invalid selector/data widths.");
                        graph[mux.Id] = [mux.Condition, mux.WhenTrue, mux.WhenFalse];
                        break;
                    case HwRomReadNode rom:
                        HasSignal(rom.Id, rom.Address);
                        if (symbols.TryGetValue(rom.Address, out HwBitVectorType? addressType) &&
                            (addressType.Width < 1 || addressType.Width > 64 || addressType.FourState ||
                             addressType.Width < 8 && rom.Words.Length > (1 << addressType.Width)) ||
                            rom.Words.IsDefault || rom.Words.Length is < 1 or > 256 ||
                            rom.Words.Any(word => word is null || word.Length != rom.ResultType.Width ||
                                word.Any(bit => bit is not ('0' or '1'))))
                            Error("HWI0102", $"ROM read '{rom.Id}' has invalid address geometry or word patterns.");
                        graph[rom.Id] = [rom.Address];
                        break;
                    case HwRegisterNode reg:
                        HasSignal(reg.Id, reg.NextValue);
                        if (reg.Enable is not null) HasSignal(reg.Id, reg.Enable);
                        if (!m.Ports.Any(p => p.Name == reg.Clock && p.Kind == HwSignalKind.Clock) ||
                            symbols.TryGetValue(reg.NextValue, out HwBitVectorType? next) && next != reg.Type ||
                            reg.Enable is not null && symbols.TryGetValue(reg.Enable, out HwBitVectorType? en) && en.Width != 1)
                            Error("HWI0107", $"Register '{reg.Id}' has invalid clock/next/enable contract.");
                        break;
                    case HwMemoryNode memory:
                        if (memory.Contract is null || memory.Contract.Depth <= 0 ||
                            memory.Contract.WordWidth <= 0 ||
                            memory.Contract.ReadPorts < 0 || memory.Contract.WritePorts <= 0 ||
                            memory.Contract.ReadLatency < 0 ||
                            string.IsNullOrWhiteSpace(memory.Contract.ClockDomain))
                            Error("HWI0107", $"Memory '{memory.Id}' has incomplete geometry/timing.");
                        break;
                    case HwRam1R1WNode ram:
                        string[] ramDependencies = [ram.ReadAddress, ram.ReadEnable,
                            ram.WriteAddress, ram.WriteData, ram.WriteEnable];
                        foreach (string dependency in ramDependencies) HasSignal(ram.Id, dependency);
                        HwMemoryContract? ramContract = ram.Contract;
                        if (ramContract is null || ramContract.Depth is < 2 or > 4096 ||
                            ramContract.WordWidth != 8 || ramContract.ReadPorts != 1 ||
                            ramContract.WritePorts != 1 || ramContract.ReadLatency != 1 ||
                            ramContract.ClockDomain != ram.Clock || ram.InitialBytes.IsDefault ||
                            ram.InitialBytes.Length != ramContract.Depth ||
                            !m.Ports.Any(port => port.Name == ram.Clock && port.Kind == HwSignalKind.Clock &&
                                port.Direction == HwPortDirection.Input) ||
                            ramDependencies.Any(dependency => !symbols.ContainsKey(dependency)))
                            Error("HWI0107", $"Executable RAM '{ram.Id}' has invalid geometry, clock or bound ports.");
                        break;
                    case HwChannelNode channel:
                        HasSignal(channel.Id, channel.Valid);
                        HasSignal(channel.Id, channel.Ready);
                        HwBitVectorType controlType = new(1);
                        if (channel.Valid == channel.Ready || channel.Valid == channel.Id || channel.Ready == channel.Id ||
                            channel.Valid is { } valid && symbols.TryGetValue(valid, out HwBitVectorType? validType) &&
                            validType != controlType ||
                            channel.Ready is { } ready && symbols.TryGetValue(ready, out HwBitVectorType? readyType) &&
                            readyType != controlType)
                            Error("HWI0107", $"Channel '{channel.Id}' requires distinct unsigned one-bit valid and ready signals.");
                        if (string.IsNullOrWhiteSpace(channel.ClockDomain))
                            Error("HWI0107", $"Channel '{channel.Id}' has no clock domain.");
                        break;
                    case HwAssertionNode assertion:
                        HasSignal(assertion.Id, assertion.Expression);
                        if (string.IsNullOrWhiteSpace(assertion.ClockDomain))
                            Error("HWI0107", $"Assertion '{assertion.Id}' has no clock domain.");
                        break;
                }
            }
            // A child output may depend on any child input. Conservatively model
            // every mapped input as a dependency of each internal output wire;
            // no unqualified cross-module combinational feedback is admitted.
            foreach (HwInstanceNode instance in m.Instances)
            {
                if (!modules.TryGetValue(instance.ModuleReference, out HwModule? child)) continue;
                string[] inputs = child.Ports.Where(p => p.Direction == HwPortDirection.Input && instance.PortConnections.ContainsKey(p.Name))
                    .Select(p => instance.PortConnections[p.Name]).ToArray();
                foreach (HwPortContract? output in child.Ports.Where(p => p.Direction == HwPortDirection.Output && instance.PortConnections.ContainsKey(p.Name)))
                {
                    string target = instance.PortConnections[output.Name];
                    if (nodes.TryGetValue(target, out HwNode? wire) && wire is HwWireNode)
                        graph[target] = graph.TryGetValue(target, out string[]? existing) ? existing.Concat(inputs).ToArray() : inputs;
                }
            }
            HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
            void Walk(string id)
            {
                if (!graph.TryGetValue(id, out string[]? inputs)) return;
                if (visited.Contains(id)) return;
                if (!active.Add(id))
                {
                    Error("HWI0109", $"Combinational dependency cycle in module '{m.Id}' at '{id}'.");
                    return;
                }
                foreach (string dependency in inputs) Walk(dependency);
                active.Remove(id);
                visited.Add(id);
            }
            foreach (string? id in graph.Keys.Order(StringComparer.Ordinal)) Walk(id);
        }

        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> inProgress = new HashSet<string>(StringComparer.Ordinal);
        void WalkModules(string id)
        {
            if (!modules.TryGetValue(id, out HwModule? m) || seen.Contains(id)) return;
            if (!inProgress.Add(id))
            {
                Error("HWI0109", $"Module hierarchy cycle at '{id}'.");
                return;
            }
            foreach (HwInstanceNode? inst in m.Instances.OrderBy(x => x.Id, StringComparer.Ordinal))
                WalkModules(inst.ModuleReference);
            inProgress.Remove(id);
            seen.Add(id);
        }
        foreach (string? id in modules.Keys.Order(StringComparer.Ordinal)) WalkModules(id);
        return new(failures.Count == 0, failures.ToArray());
    }
}
