using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>
/// External hardware intent, not a Golden fact or an RTL acceptance receipt.
/// Version v1 deliberately retains the existing hwir/v0.1 node wire format.
/// </summary>
public sealed record HwSequentialClockIntent(
    string ModuleId, string ClockPort, HwClockEdge Edge, HwResetContract? Reset,
    string? EnablePort, string? StallPort);

/// <summary>Explicit 1R/1W memory wiring; a CLR array is never an inferred RAM.</summary>
public sealed record HwSequentialMemoryIntent(
    string ModuleId, string MemoryNodeId, string ReadAddressPort, string ReadDataPort,
    string ReadEnablePort, string WriteAddressPort, string WriteDataPort,
    string WriteEnablePort);

/// <summary>Ready/valid port declarations do not prove stable payload under backpressure.</summary>
public sealed record HwSequentialChannelIntent(
    string ModuleId, string ChannelNodeId, string PayloadPort,
    string ValidPort, string ReadyPort, bool HoldPayloadWhileStalled);

/// <summary>
/// Explicitly unresolved CPU facts. No caller can self-qualify rank4 or retire timing.
/// </summary>
public sealed record HwSequentialCpuIntent(
    int SmtContexts, int TypedLanes, int HardPinnedLane,
    string Rank4Disposition, string StoreReplayStatus, string TrapRetireStatus);

public sealed record HwSequentialIntentV1(
    string Version, string CanonicalHwirSha256, string GoldenSourceSha256,
    IReadOnlyList<HwSequentialClockIntent> Clocks,
    IReadOnlyList<HwSequentialMemoryIntent> Memories,
    IReadOnlyList<HwSequentialChannelIntent> Channels,
    HwSequentialCpuIntent? Cpu = null);

public enum HwSequentialIntentStatus { Refused, Blocked }

public sealed record HwSequentialIntentReview(
    HwSequentialIntentStatus Status, IReadOnlyList<HwDiagnostic> Diagnostics)
{
    // Only the existing Coordinator + independent verification authority can promote RTL.
    public bool CanEmitOrAcceptRtl => false;
}

/// <summary>
/// Fail-closed, bounded S3/S4 structural preflight for externally specified stateful HWIR.
/// Does not run the Golden model, infer physical timing, emit RTL, or certify cycle traces.
/// In particular a successful inspection is Blocked, NEVER Accepted/Verified.
/// </summary>
public sealed class HwSequentialIntentPreflight
{
    public const string ContractVersion = "cw-sequential-intent/v1";
    private const int MaxModules = 81;
    private const int MaxBindings = 512;

    public HwSequentialIntentReview Inspect(
        HwDesign design, HwSequentialIntentV1 intent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(intent);
        cancellationToken.ThrowIfCancellationRequested();
        List<HwDiagnostic> errors = [];
        List<HwDiagnostic> memoryNotes = [];
        void Fail(string code, string message) =>
            errors.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, message));

        if (intent.Version != ContractVersion ||
            !IsDigest(intent.CanonicalHwirSha256) ||
            !IsDigest(intent.GoldenSourceSha256))
            Fail("CW-INT13-001", "Unknown contract version or malformed canonical/source SHA-256.");
        if (design.SchemaVersion != "hwir/v0.1" || design.Modules is null ||
            design.Modules.Count is < 1 or > MaxModules ||
            intent.Clocks is null || intent.Memories is null || intent.Channels is null ||
            intent.Clocks.Count > MaxBindings || intent.Memories.Count > MaxBindings ||
            intent.Channels.Count > MaxBindings ||
            intent.Clocks.Any(x => x is null) ||
            intent.Memories.Any(x => x is null) ||
            intent.Channels.Any(x => x is null))
        {
            Fail("CW-INT13-002", "Null or unbounded design and external bindings.");
            return new(HwSequentialIntentStatus.Refused, errors);
        }

        HwStructuralPreflightResult structure = new HardwareIrStructuralPreflight().Check(design, cancellationToken);
        if (!structure.WellFormed)
        {
            errors.AddRange(structure.Diagnostics);
            return new(HwSequentialIntentStatus.Refused, errors);
        }
        if (design.Evidence is not { Count: 0 })
            Fail("CW-INT13-003", "Preflight does not interpret evidence or promote unqualified source receipts.");

        try
        {
            string digest = new CanonicalHwirSerializer().ComputeSha256(design);
            if (!string.Equals(digest, intent.CanonicalHwirSha256, StringComparison.Ordinal))
                Fail("CW-INT13-004", "Canonical HWIR digest differs from external intent binding.");
        }
        catch (Exception exception) when (exception is HwCanonicalException or ArgumentException)
        {
            Fail("CW-INT13-004", "Canonical HWIR encoding refused: " + exception.Message);
        }

        Dictionary<string, HwModule> modules = design.Modules.ToDictionary(m => m.Id, StringComparer.Ordinal);
        if (!modules.ContainsKey(design.TopModule))
            Fail("CW-INT13-005", "Top module is missing.");
        else
        {
            HashSet<string> reachable = new(StringComparer.Ordinal);
            Stack<string> pending = new();
            pending.Push(design.TopModule);
            while (pending.Count != 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string current = pending.Pop();
                if (!reachable.Add(current)) continue;
                foreach (HwInstanceNode inst in modules[current].Instances)
                    pending.Push(inst.ModuleReference);
            }
            if (reachable.Count != modules.Count)
                Fail("CW-INT13-005", "Disconnected modules cannot masquerade as one canonical CPU hierarchy.");
        }

        // v1 instance mappings carry widths, not temporal domain ownership.
        // Check clock/reset signal kinds and prevent output-to-input or multi-driver
        // promotion before downstream tools interpret the graph.
        foreach (HwModule parent in design.Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (parent.Contract?.Ports is not { } declared ||
                declared.Count != parent.Ports.Count ||
                !declared.OrderBy(p => p.Name, StringComparer.Ordinal)
                    .SequenceEqual(parent.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)))
                Fail("CW-INT13-018", "Module contract and declared ports differ: " + parent.Id);

            HwMemoryNode[] ownedMemories = parent.Nodes.OfType<HwMemoryNode>().ToArray();
            if (ownedMemories.Length > 1 ||
                (ownedMemories.Length == 1 &&
                 parent.Contract?.Memory != ownedMemories[0].Contract) ||
                (ownedMemories.Length == 0 && parent.Contract?.Memory is not null))
                Fail("CW-INT13-019", "Memory node and module memory contract differ: " + parent.Id);

            HashSet<string> outputsDriven = new(StringComparer.Ordinal);
            foreach (HwOutputDriveNode drive in parent.Nodes.OfType<HwOutputDriveNode>())
                if (!outputsDriven.Add(drive.OutputPort))
                    Fail("CW-INT13-020", "Multiple output drivers at " + parent.Id + "." + drive.OutputPort);

            foreach (HwInstanceNode instance in parent.Instances)
            {
                cancellationToken.ThrowIfCancellationRequested();
                HwModule child = modules[instance.ModuleReference]; // resolved in structural preflight
                foreach (HwPortContract remote in child.Ports)
                {
                    string localName = instance.PortConnections[remote.Name];
                    HwPortContract? localPort = parent.Ports.FirstOrDefault(p => p.Name == localName);
                    if (remote.Kind is HwSignalKind.Clock or HwSignalKind.Reset)
                    {
                        if (remote.Direction != HwPortDirection.Input ||
                            localPort is null || localPort.Direction != HwPortDirection.Input ||
                            localPort.Kind != remote.Kind || localPort.Type != remote.Type)
                            Fail("CW-INT13-020", "Instance clock/reset is not a parent clock/reset input: " +
                                parent.Id + "." + instance.Id + "." + remote.Name);
                    }
                    if (remote.Direction == HwPortDirection.Output)
                    {
                        bool parentOutput = localPort is { Direction: HwPortDirection.Output } &&
                            localPort.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset);
                        bool internalWire = localPort is null &&
                            parent.Nodes.OfType<HwWireNode>().Any(w => w.Id == localName);
                        if (!parentOutput && !internalWire)
                            Fail("CW-INT13-020", "Instance output cannot drive a parent input/clock/reset: " +
                                parent.Id + "." + instance.Id + "." + remote.Name);
                        if (!outputsDriven.Add(localName))
                            Fail("CW-INT13-020", "Multiple instance output drivers at " +
                                parent.Id + "." + localName);
                    }
                }
            }
        }

        Dictionary<string, HwSequentialClockIntent> clocks = new Dictionary<string, HwSequentialClockIntent>(StringComparer.Ordinal);
        foreach (HwSequentialClockIntent item in intent.Clocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!clocks.TryAdd(item.ModuleId, item))
                Fail("CW-INT13-006", "Duplicate clock intent for module " + item.ModuleId);
            if (!modules.ContainsKey(item.ModuleId))
                Fail("CW-INT13-006", "Clock intent points to an unknown module.");
        }

        foreach (HwModule module in design.Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HwRegisterNode[] registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
            HwMemoryNode[] memories = module.Nodes.OfType<HwMemoryNode>().ToArray();
            HwChannelNode[] channels = module.Nodes.OfType<HwChannelNode>().ToArray();
            bool stateful = registers.Length != 0 || memories.Length != 0 || channels.Length != 0;
            if (!stateful)
            {
                if (clocks.ContainsKey(module.Id))
                    Fail("CW-INT13-006", "Clock intent supplied for a module without stateful nodes.");
                continue;
            }
            if (!clocks.TryGetValue(module.Id, out HwSequentialClockIntent? clock))
            {
                Fail("CW-INT13-006", "Stateful module has no explicit clock intent: " + module.Id);
                continue;
            }
            if (module.ClockDomains is not { Count: 1 } ||
                module.ClockDomains[0].Name != clock.ClockPort ||
                module.ClockDomains[0].Edge != clock.Edge ||
                clock.Edge != HwClockEdge.Rising ||
                module.ClockDomains[0].ResetName != clock.Reset?.Signal ||
                module.Contract?.Kind != HwModuleKind.Clocked ||
                module.Contract.Reset != clock.Reset ||
                !Input(module, clock.ClockPort, 1, HwSignalKind.Clock))
                Fail("CW-INT13-007", "Clock edge/domain/reset disagrees with explicit clocked module contract.");
            if (clock.Reset is not null &&
                (clock.Reset.Kind != HwResetKind.Synchronous ||
                 clock.Reset.Polarity != HwResetPolarity.ActiveHigh ||
                 !Input(module, clock.Reset.Signal, 1, HwSignalKind.Reset)))
                Fail("CW-INT13-008", "Reset edge/polarity/kind is unsupported or disconnected.");
            if (clock.EnablePort is not null &&
                !Input(module, clock.EnablePort, 1, HwSignalKind.Data))
                Fail("CW-INT13-009", "Register enable is missing or not a one-bit input.");
            if (clock.StallPort is not null &&
                (!Input(module, clock.StallPort, 1, HwSignalKind.Data) ||
                 clock.EnablePort is null || clock.StallPort == clock.EnablePort))
                Fail("CW-INT13-010", "Stall must be independent and explicitly declared; hold semantics remain unproved.");
            if (module.Origin is null ||
                registers.Any(r => r.Origin is null) ||
                memories.Any(m => m.Origin is null) ||
                channels.Any(c => c.Origin is null))
                Fail("CW-INT13-023", "Stateful module/node requires source-origin metadata (not source-byte proof).");
            foreach (HwRegisterNode? register in registers)
            {
                if (register.Clock != clock.ClockPort ||
                    register.Enable != clock.EnablePort ||
                    register.Reset != clock.Reset ||
                    (clock.Reset is null && !Bits(register.InitialValue, register.Type.Width)) ||
                    (clock.Reset is not null &&
                        (!Bits(clock.Reset.Value, register.Type.Width) ||
                         register.InitialValue is not null)) ||
                    (clock.EnablePort is not null && clock.Reset is not null &&
                     register.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold) ||
                    ((clock.EnablePort is null || clock.Reset is null) &&
                     register.EnablePolicy is not null) ||
                    module.Ports.Any(p => p.Name == register.NextValue &&
                        p.Direction != HwPortDirection.Input))
                    Fail("CW-INT13-011", "Register " + register.Id +
                        " has a mismatched next-state clock/reset/enable/initialization policy.");
            }
            foreach (HwMemoryNode? memory in memories)
            {
                HwSequentialMemoryIntent[] bindings = intent.Memories.Where(x => x.ModuleId == module.Id &&
                    x.MemoryNodeId == memory.Id).ToArray();
                if (bindings.Length != 1)
                {
                    Fail("CW-INT13-012", "Each memory requires exactly one explicit port binding.");
                    continue;
                }
                HwMemoryContract c = memory.Contract;
                HwSequentialMemoryIntent b = bindings[0];
                int addressWidth = 1;
                while (addressWidth < 31 && (1L << addressWidth) < c.Depth) addressWidth++;
                if (c.Depth is < 2 or > 4096 || c.WordWidth is < 1 or > 256 ||
                    c.ReadPorts != 1 || c.WritePorts != 1 || c.ReadLatency != 1 ||
                    c.ByteEnable || c.ClockDomain != clock.ClockPort ||
                    c.ReadDuringWrite is not (HwReadDuringWrite.OldData or
                        HwReadDuringWrite.NewData or HwReadDuringWrite.NoChange) ||
                    !Input(module, b.ReadAddressPort, addressWidth, HwSignalKind.Data) ||
                    !Output(module, b.ReadDataPort, c.WordWidth) ||
                    !Input(module, b.ReadEnablePort, 1, HwSignalKind.Data) ||
                    !Input(module, b.WriteAddressPort, addressWidth, HwSignalKind.Data) ||
                    !Input(module, b.WriteDataPort, c.WordWidth, HwSignalKind.Data) ||
                    !Input(module, b.WriteEnablePort, 1, HwSignalKind.Data) ||
                    new[] { b.ReadAddressPort, b.ReadDataPort, b.ReadEnablePort,
                        b.WriteAddressPort, b.WriteDataPort, b.WriteEnablePort }
                        .Distinct(StringComparer.Ordinal).Count() != 6)
                    Fail("CW-INT13-013", "Memory geometry/latency/collision or wiring is ambiguous; no implicit RAM/alias arbitration.");
                else
                {
                    // The declared depth and exact address-port widths define a finite
                    // address domain. A non-power-of-two depth leaves some encodings out
                    // of range, and this contract carries no executable bounds-fault rule.
                    if (!HwMemoryRegionAnalyzerV1.IsPowerOfTwoExtent(c.Depth))
                        Fail("CW-INT13-025", "The declared address width includes out-of-range values and no explicit memory bounds behavior is represented.");

                    HwMemoryRegionV1 region = new(memory.Id, (ulong)c.Depth);
                    HwMemoryViewV1 wholeRegion = new(memory.Id + ".whole", memory.Id, 0, (ulong)c.Depth);
                    HwMemoryAliasKind alias = HwMemoryRegionAnalyzerV1.ClassifySymbolicAddresses(
                        region, wholeRegion, b.ReadAddressPort,
                        region, wholeRegion, b.WriteAddressPort);
                    if (alias == HwMemoryAliasKind.MayAlias)
                        memoryNotes.Add(new("CW-INT13-024", HwDiagnosticSeverity.Info,
                            $"Read and write address inputs may alias in region '{memory.Id}'. The explicit read-during-write policy remains required."));

                }
                // hwir/v0.1 has no memory-read-result node. An unrelated output
                // drive is a bypass, NOT a connected RAM read.
                if (module.Nodes.OfType<HwOutputDriveNode>()
                        .Any(d => d.OutputPort == b.ReadDataPort) ||
                    module.Instances.Any(i =>
                        modules.TryGetValue(i.ModuleReference, out HwModule? child) &&
                        child.Ports.Any(p => p.Direction == HwPortDirection.Output &&
                            i.PortConnections.TryGetValue(p.Name, out string? mapped) &&
                            mapped == b.ReadDataPort)))
                    Fail("CW-INT13-021", "RAM read output is bypass-driven; hwir/v0.1 lacks an explicit memory read-result node.");
            }
            foreach (HwChannelNode? channel in channels)
            {
                HwSequentialChannelIntent[] bindings = intent.Channels.Where(x => x.ModuleId == module.Id &&
                    x.ChannelNodeId == channel.Id).ToArray();
                if (bindings.Length != 1)
                {
                    Fail("CW-INT13-014", "Each ready-valid channel requires one explicit port binding.");
                    continue;
                }
                HwSequentialChannelIntent b = bindings[0];
                HwPortContract? valid = module.Ports.FirstOrDefault(p => p.Name == b.ValidPort);
                HwPortContract? ready = module.Ports.FirstOrDefault(p => p.Name == b.ReadyPort);
                HwPortContract? payload = module.Ports.FirstOrDefault(p => p.Name == b.PayloadPort);
                if (channel.Valid != b.ValidPort || channel.Ready != b.ReadyPort ||
                    b.PayloadPort == b.ValidPort || b.PayloadPort == b.ReadyPort ||
                    channel.ClockDomain != clock.ClockPort ||
                    valid is not { Kind: HwSignalKind.Data or HwSignalKind.Channel or HwSignalKind.Memory } ||
                    ready is not { Kind: HwSignalKind.Data or HwSignalKind.Channel or HwSignalKind.Memory } ||
                    payload is not { Kind: HwSignalKind.Data or HwSignalKind.Channel or HwSignalKind.Memory } ||
                    valid.Type != new HwBitVectorType(1) ||
                    ready.Type != new HwBitVectorType(1) ||
                    valid.Direction == ready.Direction ||
                    valid.Direction == HwPortDirection.InOut ||
                    ready.Direction == HwPortDirection.InOut ||
                    payload.Type != channel.PayloadType ||
                    payload.Direction != valid.Direction || !b.HoldPayloadWhileStalled)
                    Fail("CW-INT13-015", "Ready-valid direction/payload/hold contract is incomplete or ambiguous.");
            }
        }
        foreach (HwSequentialMemoryIntent binding in intent.Memories)
            if (!modules.TryGetValue(binding.ModuleId, out HwModule? m) ||
                !m.Nodes.OfType<HwMemoryNode>().Any(n => n.Id == binding.MemoryNodeId))
                Fail("CW-INT13-012", "Orphaned memory port binding.");
        foreach (HwSequentialChannelIntent binding in intent.Channels)
            if (!modules.TryGetValue(binding.ModuleId, out HwModule? m) ||
                !m.Nodes.OfType<HwChannelNode>().Any(n => n.Id == binding.ChannelNodeId))
                Fail("CW-INT13-014", "Orphaned ready-valid binding.");

        if (intent.Cpu is { } cpu &&
            (cpu.SmtContexts != 4 || cpu.TypedLanes != 8 || cpu.HardPinnedLane != 6 ||
             cpu.Rank4Disposition != "unresolved" ||
             cpu.StoreReplayStatus != "unqualified" ||
             cpu.TrapRetireStatus != "unqualified"))
            Fail("CW-INT13-016", "CPU shape/rank4/lane6/replay/trap intent cannot override unresolved Golden contracts.");

        if (errors.Count != 0) return new(HwSequentialIntentStatus.Refused, [.. errors, .. memoryNotes]);
        memoryNotes.Insert(0, new HwDiagnostic("CW-INT13-017", HwDiagnosticSeverity.Warning,
                "Structural intent matches the pinned candidate only. Independent Golden source/step " +
                "and native RTL multicycle evidence, collision, stall/replay and retire qualification are missing."));
        return new(HwSequentialIntentStatus.Blocked, memoryNotes);
    }

    private static bool IsDigest(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Bits(string? value, int width) =>
        width is > 0 and <= 256 && value is not null &&
        value.Length == width && value.All(c => c is '0' or '1');
    private static bool Input(HwModule module, string port, int width, HwSignalKind kind) =>
        module.Ports.Any(p => p.Name == port && p.Direction == HwPortDirection.Input &&
            p.Kind == kind && p.Type == new HwBitVectorType(width));
    private static bool Output(HwModule module, string port, int width) =>
        module.Ports.Any(p => p.Name == port && p.Direction == HwPortDirection.Output &&
            p.Type == new HwBitVectorType(width));
}
