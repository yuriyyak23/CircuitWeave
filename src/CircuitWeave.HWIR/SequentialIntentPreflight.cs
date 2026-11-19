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

        var structure = new HardwareIrStructuralPreflight().Check(design, cancellationToken);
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
                foreach (var inst in modules[current].Instances)
                    pending.Push(inst.ModuleReference);
            }
            if (reachable.Count != modules.Count)
                Fail("CW-INT13-005", "Disconnected modules cannot masquerade as one canonical CPU hierarchy.");
        }

        var clocks = new Dictionary<string, HwSequentialClockIntent>(StringComparer.Ordinal);
        foreach (var item in intent.Clocks)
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
            var registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
            var memories = module.Nodes.OfType<HwMemoryNode>().ToArray();
            var channels = module.Nodes.OfType<HwChannelNode>().ToArray();
            bool stateful = registers.Length != 0 || memories.Length != 0 || channels.Length != 0;
            if (!stateful)
            {
                if (clocks.ContainsKey(module.Id))
                    Fail("CW-INT13-006", "Clock intent supplied for a module without stateful nodes.");
                continue;
            }
            if (!clocks.TryGetValue(module.Id, out var clock))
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
                 clock.StallPort == clock.EnablePort))
                Fail("CW-INT13-010", "Stall must be independent and explicitly declared; hold semantics remain unproved.");
            foreach (var register in registers)
            {
                if (register.Clock != clock.ClockPort ||
                    register.Enable != clock.EnablePort ||
                    register.Reset != clock.Reset ||
                    (clock.Reset is null && !Bits(register.InitialValue, register.Type.Width)) ||
                    (clock.Reset is not null &&
                        (!Bits(clock.Reset.Value, register.Type.Width) ||
                         register.InitialValue is not null)) ||
                    (clock.EnablePort is not null && clock.Reset is not null &&
                     register.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold))
                    Fail("CW-INT13-011", "Register " + register.Id +
                        " has a mismatched next-state clock/reset/enable/initialization policy.");
            }
            foreach (var memory in memories)
            {
                var bindings = intent.Memories.Where(x => x.ModuleId == module.Id &&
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
                    c.ReadDuringWrite == HwReadDuringWrite.Undefined ||
                    !Input(module, b.ReadAddressPort, addressWidth, HwSignalKind.Data) ||
                    !Output(module, b.ReadDataPort, c.WordWidth) ||
                    !Input(module, b.ReadEnablePort, 1, HwSignalKind.Data) ||
                    !Input(module, b.WriteAddressPort, addressWidth, HwSignalKind.Data) ||
                    !Input(module, b.WriteDataPort, c.WordWidth, HwSignalKind.Data) ||
                    !Input(module, b.WriteEnablePort, 1, HwSignalKind.Data) ||
                    b.ReadAddressPort == b.WriteAddressPort ||
                    b.ReadEnablePort == b.WriteEnablePort)
                    Fail("CW-INT13-013", "Memory geometry/latency/collision or wiring is ambiguous; no implicit RAM/alias arbitration.");
            }
            foreach (var channel in channels)
            {
                var bindings = intent.Channels.Where(x => x.ModuleId == module.Id &&
                    x.ChannelNodeId == channel.Id).ToArray();
                if (bindings.Length != 1)
                {
                    Fail("CW-INT13-014", "Each ready-valid channel requires one explicit port binding.");
                    continue;
                }
                var b = bindings[0];
                var valid = module.Ports.FirstOrDefault(p => p.Name == b.ValidPort);
                var ready = module.Ports.FirstOrDefault(p => p.Name == b.ReadyPort);
                var payload = module.Ports.FirstOrDefault(p => p.Name == b.PayloadPort);
                if (channel.Valid != b.ValidPort || channel.Ready != b.ReadyPort ||
                    channel.ClockDomain != clock.ClockPort ||
                    valid?.Type != new HwBitVectorType(1) ||
                    ready?.Type != new HwBitVectorType(1) ||
                    valid.Direction == ready.Direction ||
                    valid.Direction == HwPortDirection.InOut ||
                    ready.Direction == HwPortDirection.InOut ||
                    payload?.Type != channel.PayloadType ||
                    payload.Direction != valid.Direction || !b.HoldPayloadWhileStalled)
                    Fail("CW-INT13-015", "Ready-valid direction/payload/hold contract is incomplete or ambiguous.");
            }
        }
        foreach (var binding in intent.Memories)
            if (!modules.TryGetValue(binding.ModuleId, out var m) ||
                !m.Nodes.OfType<HwMemoryNode>().Any(n => n.Id == binding.MemoryNodeId))
                Fail("CW-INT13-012", "Orphaned memory port binding.");
        foreach (var binding in intent.Channels)
            if (!modules.TryGetValue(binding.ModuleId, out var m) ||
                !m.Nodes.OfType<HwChannelNode>().Any(n => n.Id == binding.ChannelNodeId))
                Fail("CW-INT13-014", "Orphaned ready-valid binding.");

        if (intent.Cpu is { } cpu &&
            (cpu.SmtContexts != 4 || cpu.TypedLanes != 8 || cpu.HardPinnedLane != 6 ||
             cpu.Rank4Disposition != "unresolved" ||
             cpu.StoreReplayStatus != "unqualified" ||
             cpu.TrapRetireStatus != "unqualified"))
            Fail("CW-INT13-016", "CPU shape/rank4/lane6/replay/trap intent cannot override unresolved Golden contracts.");

        if (errors.Count != 0) return new(HwSequentialIntentStatus.Refused, errors);
        return new(HwSequentialIntentStatus.Blocked,
            [new HwDiagnostic("CW-INT13-017", HwDiagnosticSeverity.Warning,
                "Structural intent matches the pinned candidate only. Independent Golden source/step " +
                "and native RTL multicycle evidence, collision, stall/replay and retire qualification are missing.")]);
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
