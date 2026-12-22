using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>
/// Bounded semantic admission for explicitly described, 2-state combinational
/// (including acyclic hierarchy) and one-rising-clock synchronous-state graphs.
/// Does not infer RAM port wiring, async reset, unknown-state, shifts, FP, IP,
/// scheduling, equivalence, or implementation proof. Those paths refuse.
/// </summary>
internal sealed class BoundedHwirSemanticValidator : IHardwareIrValidator
{
    private const string BoundedRamProfile = HwClockedProfiles.BoundedRam1R1W;
    private const int MaxModules = 81;
    private const int MaxNodes = FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances;
    private const int MaxPorts = 1024;
    private const int MaxInstances = 128;
    private const int MaxWidth = 256;

    public HwValidationResult Validate(HwDesign design, CancellationToken cancellationToken = default)
        => ValidateCore(design, allowPrototypeProvenanceGap: false, cancellationToken);

    /// <summary>
    /// Validates candidate semantics while retaining an explicit NotEstablished Git commit.
    /// The returned design is not accepted by the strict Validate path or a qualification lock.
    /// </summary>
    public HwPrototypeValidationResult ValidatePrototypeCandidate(HwDesign design,
        CancellationToken cancellationToken = default)
    {
        HwValidationResult result = ValidateCore(design, allowPrototypeProvenanceGap: true,
            cancellationToken);
        return result.Accepted && result.Validated is { } validated
            ? new(true, new HwPrototypeValidatedDesign(validated.Design,
                Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
                    "CircuitWeave/HWIR/prototype-candidate/v1\n" + validated.CanonicalDigest))),
                "CandidateOnly", ["git-commit"]), [])
            : new(false, null, result.Diagnostics);
    }

    private HwValidationResult ValidateCore(HwDesign design, bool allowPrototypeProvenanceGap,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(design);
        cancellationToken.ThrowIfCancellationRequested();
        List<HwDiagnostic> errors = new List<HwDiagnostic>();
        void Error(string code, string detail) =>
            errors.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, detail));

        // Reject resource amplification BEFORE invoking recursive structural preflight.
        if (design.Modules is null || design.Modules.Count is < 1 or > MaxModules ||
            design.Evidence is null || design.Evidence.Count > 128 ||
            design.Modules.Any(m => m is null || m.Ports is null || m.Nodes is null ||
                m.Instances is null || m.Ports.Count > MaxPorts || m.Nodes.Count > MaxNodes ||
                m.Instances.Count > MaxInstances ||
                m.Nodes.Count + m.Instances.Count > MaxNodes))
        {
            Error("HWI0300", "HWIR exceeds module/port/node/instance bounds or has null collections.");
            return new(false, null, errors);
        }

        HwStructuralPreflightResult preflight = new HardwareIrStructuralPreflight().Check(design, cancellationToken);
        if (!preflight.WellFormed) return new(false, null, preflight.Diagnostics);

        string profile = design.Toolchain.HardwareLanguageProfile;
        if (profile is not ("hwp-scalar-v1" or "hwp-hwir-comb-v1" or "hwp-clocked-sync-v1" or "hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset or HwClockedProfiles.FixedPipeline or HwClockedProfiles.Temporal or HwClockedProfiles.TransactionFsm or "hwp-clocked-init-enable-v1" or "hwp-clocked-init-enable-phase-output-v1" or BoundedRamProfile) ||
            string.IsNullOrWhiteSpace(design.Toolchain.LanguageVersion) ||
            string.IsNullOrWhiteSpace(design.Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(design.Toolchain.BackendId))
            Error("HWI0300", "Only pinned scalar/comb/clocked-sync candidate profiles are admitted.");
        if (design.Evidence.Count != 0)
            Error("HWI0300", "Evidence references require an independent consumer gate; no proof admitted here.");
        if (profile == "hwp-scalar-v1" && design.Modules.Count != 1)
            Error("HWI0300", "Scalar profile requires exactly one module.");
        if ((profile is "hwp-clocked-sync-v1" or "hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset or HwClockedProfiles.FixedPipeline or HwClockedProfiles.Temporal or HwClockedProfiles.TransactionFsm or "hwp-clocked-init-enable-v1" or "hwp-clocked-init-enable-phase-output-v1" or BoundedRamProfile) && design.Modules.Count != 1)
            Error("HWI0300", "Clocked profile has no qualified cross-module temporal composition.");

        HwTransactionFsmInterface? transactionInterface = null;
        HwFixedPipelineInterface? pipelineInterface = null;
        Dictionary<string, HwModule> modules = design.Modules.ToDictionary(m => m.Id, StringComparer.Ordinal);
        foreach (HwModule? module in design.Modules.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            CheckModule(module, modules, profile, Error, cancellationToken,
                allowPrototypeProvenanceGap, out HwTransactionFsmInterface? moduleTransactionInterface, out pipelineInterface);
            transactionInterface ??= moduleTransactionInterface;
        }

        if (errors.Count != 0) return new(false, null, errors);
        try
        {
            string digest = new CanonicalHwirSerializer().ComputeSha256(design);
            return new(true, new HwValidatedDesign(design, digest, [])
            {
                TransactionFsm = transactionInterface, FixedPipeline = pipelineInterface
            }, []);
        }
        catch (HwCanonicalException e)
        {
            Error(e.Code, e.Message);
            return new(false, null, errors);
        }
    }

    private static bool SafeType(HwBitVectorType? t) =>
        t is { Width: >= 1 and <= MaxWidth, FourState: false } &&
        t.Signedness is HwSignedness.Signed or HwSignedness.Unsigned;

    private static int AddressWidth(int depth)
    {
        int width = 0;
        for (int value = depth - 1; value > 0; value >>= 1) width++;
        return width;
    }

    private static bool IsHex(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f';

    private static bool ValidOrigin(HwSourceOrigin? origin, HwSourceOrigin? moduleOrigin = null,
        bool allowPrototypeProvenanceGap = false) =>
        origin is not null &&
        (origin.Role == HwSourceRole.Primary ||
            origin.Role == HwSourceRole.DependencyBody && moduleOrigin is not null &&
            origin.Repository == moduleOrigin.Repository && origin.Commit == moduleOrigin.Commit) &&
        !string.IsNullOrWhiteSpace(origin.Repository) &&
        (origin.Commit is { Length: 40 } && origin.Commit.All(IsHex) ||
            allowPrototypeProvenanceGap && origin.Commit == "NotEstablished") &&
        !string.IsNullOrWhiteSpace(origin.Path) &&
        !string.IsNullOrWhiteSpace(origin.Assembly) &&
        !string.IsNullOrWhiteSpace(origin.Type) &&
        !string.IsNullOrWhiteSpace(origin.Member) &&
        origin.IdentityDigest is { Length: 64 } && origin.IdentityDigest.All(IsHex) &&
        ((origin.Line is null && origin.Column is null) || (origin.Line is > 0 && origin.Column is > 0));

    private static void CheckModule(HwModule m, Dictionary<string,HwModule> modules,
        string profile, Action<string,string> error, CancellationToken ct,
        bool allowPrototypeProvenanceGap,
        out HwTransactionFsmInterface? transactionInterface, out HwFixedPipelineInterface? pipelineInterface)
    {
        pipelineInterface = null;
        transactionInterface = null;
        void Error(string code, string message) => error(code, $"Module '{m.Id}': {message}");
        if (!ValidOrigin(m.Origin, allowPrototypeProvenanceGap: allowPrototypeProvenanceGap))
            Error("HWI0301", "Pinned primary source provenance is required.");
        if (m.ArchitecturalTags is { Count: > 0 })
            Error("HWI0308", "Architecture-specific tags are not assigned semantics by this profile.");

        bool ramProfile = profile == BoundedRamProfile;
        HwHardwareContract? contract = m.Contract;
        if (contract is null || string.IsNullOrWhiteSpace(contract.SemanticId) ||
            contract.Ports is null || contract.Timing is null ||
            contract.Ports.Count != m.Ports.Count ||
            !contract.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)
                .SequenceEqual(m.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)) ||
            contract.Overflow != HwOverflowMode.Wrap || contract.Faults != HwFaultSemantics.None ||
            (ramProfile ? contract.Memory is null : contract.Memory is not null))
        {
            Error("HWI0301", "Explicit, identical module/port contract, wrap/no-fault semantics and no memory are required.");
            return;
        }

        bool clocked = contract.Kind is HwModuleKind.Clocked or HwModuleKind.Memory;
        bool pipeline = profile == HwClockedProfiles.FixedPipeline;
        bool temporal = profile == HwClockedProfiles.Temporal;
        bool transactionFsm = profile == HwClockedProfiles.TransactionFsm;
        bool phaseOutputProfile = profile == "hwp-clocked-init-enable-phase-output-v1";
        bool initOnlyProfile = profile is "hwp-clocked-init-enable-v1" or "hwp-clocked-init-enable-phase-output-v1";
        if ((profile is "hwp-clocked-sync-v1" or "hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset or HwClockedProfiles.FixedPipeline or HwClockedProfiles.Temporal or HwClockedProfiles.TransactionFsm or "hwp-clocked-init-enable-v1" or "hwp-clocked-init-enable-phase-output-v1") != (clocked && !ramProfile) ||
            ramProfile && contract.Kind != HwModuleKind.Memory ||
            (!clocked && contract.Kind != HwModuleKind.Combinational))
            Error("HWI0305", "Module kind does not match the admitted hardware profile.");

        HwPortContract[] clocks = m.Ports.Where(p => p.Kind == HwSignalKind.Clock).ToArray();
        HwPortContract[] resets = m.Ports.Where(p => p.Kind == HwSignalKind.Reset).ToArray();
        HwRegisterNode[] registers = m.Nodes.OfType<HwRegisterNode>().ToArray();
        string? clockName = null;
        if (clocked)
        {
            HwClockDomain? domain = m.ClockDomains is { Count: 1 } ? m.ClockDomains[0] : null;
            HwResetContract? reset = contract.Reset;
            bool resetContractValid = (initOnlyProfile || ramProfile)
                ? resets.Length == 0 && domain?.ResetName is null && reset is null
                : resets.Length == 1 && domain?.ResetName == resets[0].Name && reset is not null &&
                  reset.Kind == HwResetKind.Synchronous && reset.Polarity == HwResetPolarity.ActiveHigh &&
                  reset.Signal == resets[0].Name &&
                   (profile is not (HwClockedProfiles.PerRegisterReset or HwClockedProfiles.FixedPipeline or HwClockedProfiles.Temporal or HwClockedProfiles.TransactionFsm) ||
                   reset.Value == string.Empty);
            if (m.Instances.Count != 0 ||
                (pipeline ? contract.Timing is not { LatencyCycles: >= 1 and <= 64, InitiationInterval: 1 }
                    : temporal ? contract.Timing is not { LatencyCycles: >= 4 and <= 18 } || contract.Timing.InitiationInterval != contract.Timing.LatencyCycles
                    : transactionFsm ? contract.Timing is not { LatencyCycles: >= 2 and <= 65536 } || contract.Timing.InitiationInterval != contract.Timing.LatencyCycles
                    : contract.Timing is not { LatencyCycles: 1, InitiationInterval: 1 }) ||
                clocks.Length != 1 ||
                domain is null || domain.Edge != HwClockEdge.Rising ||
                domain.Name != clocks[0].Name ||
                contract.Timing.ClockDomain != domain.Name ||
                !resetContractValid ||
                (ramProfile ? registers.Length != 0 : registers.Length == 0))
                Error("HWI0304", initOnlyProfile || ramProfile
                    ? "Resetless clocked admission requires one explicit rising clock, an explicit per-register initial value, II=1, latency=1, and no reset or instances."
                    : "Clocked admission requires one explicit rising clock, active-high synchronous reset, II=1, latency=1, registers and no instances.");
            else
                clockName = domain.Name;
        }
        else if (contract.Timing is not { LatencyCycles: 0, InitiationInterval: 1, ClockDomain: null } ||
                 contract.Reset is not null || clocks.Length != 0 || resets.Length != 0 ||
                 m.ClockDomains is { Count: > 0 } || registers.Length != 0)
            Error("HWI0304", "Combinational modules cannot have clock/reset/state/latency.");

        HwRam1R1WNode[] executableRams = m.Nodes.OfType<HwRam1R1WNode>().ToArray();
        if (ramProfile)
        {
            if (executableRams.Length != 1 || m.Nodes.Count < 2 || m.Nodes.Count > 6 ||
                m.Nodes.OfType<HwOutputDriveNode>().Count() != 1 || m.Instances.Count != 0 ||
                registers.Length != 0 || m.Nodes.Any(node => node is HwMemoryNode or
                    HwMuxNode or HwRomReadNode or HwWireNode or HwChannelNode or HwAssertionNode))
                Error("HWI0306", "Bounded RAM profile allows one executable RAM, one output drive and bounded address-mask nodes only.");
            if (executableRams.Length == 1)
            {
                HwRam1R1WNode ram = executableRams[0];
                HwMemoryContract? memory = ram.Contract;
                int addressWidth = memory is null ? 0 : AddressWidth(memory.Depth);
                HwOperationNode[] addressMasks = m.Nodes.OfType<HwOperationNode>().ToArray();
                bool AddressSignal(string signal)
                {
                    HwOperationNode? operation = addressMasks.SingleOrDefault(node => node.Id == signal);
                    if (operation is null || operation.Opcode != "and" ||
                        operation.ResultType != new HwBitVectorType(32, HwSignedness.Signed) ||
                        operation.Overflow != HwOverflowMode.Wrap || operation.Faults != HwFaultSemantics.None ||
                        operation.Operands.Count != 2) return false;
                    HwConstantNode? constant = m.Nodes.OfType<HwConstantNode>()
                        .SingleOrDefault(node => operation.Operands.Contains(node.Id, StringComparer.Ordinal));
                    if (constant is null || constant.Type != operation.ResultType) return false;
                    string[] inputs = operation.Operands.Where(value => value != constant.Id).ToArray();
                    if (inputs.Length != 1) return false;
                    string input = inputs[0];
                    if (m.Ports.Count(value => value.Name == input && value.Direction == HwPortDirection.Input &&
                        value.Kind == HwSignalKind.Data && value.Type == new HwBitVectorType(32, HwSignedness.Signed)) != 1)
                        return false;
                    if (!System.Numerics.BigInteger.TryParse(constant.BitPattern,
                        System.Globalization.NumberStyles.BinaryNumber, null, out BigInteger bits)) return false;
                    return bits >= 0 && bits < memory!.Depth;
                }
                bool powerOfTwo = memory is { Depth: >= 2 and <= 4096 } &&
                    (memory.Depth & (memory.Depth - 1)) == 0;
                string[] signalNames = [ram.Clock, ram.ReadEnable,
                    ram.WriteData, ram.WriteEnable];
                Func<string, HwPortDirection, int, HwSignalKind, bool> boundPort =
                    (string name, HwPortDirection direction, int width, HwSignalKind kind) =>
                    m.Ports.Count(port => port.Name == name && port.Direction == direction &&
                        port.Type == new HwBitVectorType(width) && port.Kind == kind) == 1;
                HwClockDomain? ramDomain = m.ClockDomains is { Count: 1 } ? m.ClockDomains[0] : null;
                HwOutputDriveNode? ramDrive = m.Nodes.OfType<HwOutputDriveNode>().SingleOrDefault();
                bool oneDrive = m.Nodes.OfType<HwOutputDriveNode>().Count() == 1;
                if (memory is null || !powerOfTwo || memory.WordWidth != 8 ||
                    memory.ReadPorts != 1 || memory.WritePorts != 1 || memory.ReadLatency != 1 ||
                    memory.ByteEnable || memory.ClockDomain != ram.Clock ||
                    memory.ReadDuringWrite is not (HwReadDuringWrite.OldData or HwReadDuringWrite.NewData or HwReadDuringWrite.NoChange) ||
                    ram.InitialBytes.IsDefault || ram.InitialBytes.Length != memory.Depth ||
                    signalNames.Distinct(StringComparer.Ordinal).Count() != signalNames.Length ||
                    !boundPort(ram.Clock, HwPortDirection.Input, 1, HwSignalKind.Clock) ||
                    m.Ports.Count(port => port.Name == ram.Clock && port.ClockDomain == ram.Clock) != 1 ||
                    !(boundPort(ram.ReadAddress, HwPortDirection.Input, addressWidth, HwSignalKind.Data) ||
                      AddressSignal(ram.ReadAddress)) ||
                    !boundPort(ram.ReadEnable, HwPortDirection.Input, 1, HwSignalKind.Data) ||
                    !(boundPort(ram.WriteAddress, HwPortDirection.Input, addressWidth, HwSignalKind.Data) ||
                      AddressSignal(ram.WriteAddress)) ||
                    !boundPort(ram.WriteData, HwPortDirection.Input, 8, HwSignalKind.Data) ||
                    !boundPort(ram.WriteEnable, HwPortDirection.Input, 1, HwSignalKind.Data) ||
                    m.Ports.Count != 7 || contract.Kind != HwModuleKind.Memory ||
                    addressMasks.Any(operation => operation.Id != ram.ReadAddress && operation.Id != ram.WriteAddress) ||
                    addressMasks.Any(operation => !m.Nodes.OfType<HwConstantNode>().Any(constant => operation.Operands.Contains(constant.Id, StringComparer.Ordinal))) ||
                    addressMasks.Any(operation => operation.Operands.Where(value => !m.Nodes.OfType<HwConstantNode>().Any(constant => constant.Id == value)).Any(value => !m.Ports.Any(port => port.Name == value))) ||
                    contract.Memory != memory || contract.Reset is not null ||
                    ramDomain != new HwClockDomain(ram.Clock, HwClockEdge.Rising, null) ||
                    contract.Timing != new HwTimingContract(1, 1, ram.Clock) ||
                    !oneDrive || ramDrive is null ||
                    ramDrive.Value != ram.Id ||
                    m.Ports.Count(port => port.Direction == HwPortDirection.Output &&
                        port.Kind == HwSignalKind.Data && port.Type == new HwBitVectorType(8) &&
                        port.Name == ramDrive.OutputPort) != 1)
                    Error("HWI0306", "Executable RAM geometry, full-range port bindings, rising clock, no-reset timing, initialized storage or registered read result is invalid.");
            }
        }
        else if (executableRams.Length != 0)
            Error("HWI0306", "Executable bounded RAM nodes require the dedicated bounded RAM profile.");

        Dictionary<string, HwBitVectorType> signals = new Dictionary<string,HwBitVectorType>(StringComparer.Ordinal);
        Dictionary<string, HwBitVectorType> outputTypes = new Dictionary<string,HwBitVectorType>(StringComparer.Ordinal);
        Dictionary<string, HwBitVectorType> wireTypes = new Dictionary<string,HwBitVectorType>(StringComparer.Ordinal);
        foreach (HwPortContract? port in m.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (port.Kind == HwSignalKind.Data && port.ClockDomain is not null &&
                (!clocked || port.ClockDomain != contract.Timing.ClockDomain))
                Error("HWI0304", $"Port '{port.Name}' declares an unqualified data clock domain.");
            if (!SafeType(port.Type) || port.Direction == HwPortDirection.InOut)
            {
                Error("HWI0308", $"Port '{port.Name}' has unsupported width/signedness/X-state or inout.");
                continue;
            }
            if (port.Kind == HwSignalKind.Data &&
                port.Direction == HwPortDirection.Input)
                signals.Add(port.Name,port.Type);
            else if (port.Kind == HwSignalKind.Data &&
                     port.Direction == HwPortDirection.Output)
                outputTypes.Add(port.Name,port.Type);
            else if (clocked && port.Direction == HwPortDirection.Input &&
                port.Type == new HwBitVectorType(1) &&
                port.Kind is HwSignalKind.Clock or HwSignalKind.Reset &&
                (port.ClockDomain is null || port.ClockDomain == clockName ||
                    port.ClockDomain == contract.Timing.ClockDomain))
            {
                // Clock/reset are never data operands. They are identified only by
                // explicit contracts and cannot be used in implicit combinational logic.
            }
            else
                Error("HWI0304", $"Port '{port.Name}' has unsupported clock/reset/data role.");
        }

        // Values of outputs are not operands. Every output must be driven explicitly,
        // either by a drive node or by exactly one child's output pin.
        foreach (HwNode? n in m.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            // A composed module may contain nodes projected from multiple exact
            // source declarations. Bind each node origin independently rather
            // than forcing it to equal the module's primary origin.
            if (n.Origin is not null && !ValidOrigin(n.Origin, m.Origin, allowPrototypeProvenanceGap))
                Error("HWI0301", $"Node '{n.Id}' has an invalid/unbound source origin.");
            HwBitVectorType? type = n switch
            {
                HwConstantNode constantTypeNode => constantTypeNode.Type,
                HwOperationNode o => o.ResultType,
                HwMuxNode x => x.ResultType,
                HwRomReadNode romTypeNode => romTypeNode.ResultType,
                HwRam1R1WNode => new HwBitVectorType(8),
                HwWireNode w => w.WireType,
                HwRegisterNode r => r.Type,
                _ => null
            };
            if (type is not null)
            {
                if (!SafeType(type))
                    Error("HWI0308", $"Node '{n.Id}' has unsupported type/X-state.");
                else
                    signals[n.Id] = type;
            }
            if (n is HwWireNode wire)
            {
                if (profile != "hwp-hwir-comb-v1" || clocked || !SafeType(wire.WireType))
                    Error("HWI0307", $"Internal wire '{wire.Id}' requires the combinational hierarchy profile.");
                else wireTypes.Add(wire.Id, wire.WireType);
            }
            if (n is HwMemoryNode mem)
                Error("HWI0306", $"Memory '{mem.Id}' has no explicit address/port/collision wiring model; RDW and multi-port arbitration are not admitted.");
            if (n is HwRam1R1WNode ram && (!ramProfile || ram.InitialBytes.IsDefault ||
                ram.InitialBytes.Length != ram.Contract.Depth))
                Error("HWI0306", $"Executable RAM '{ram.Id}' is not admitted by a complete dedicated profile.");
            if (n is HwRomReadNode rom &&
                (rom.Words.IsDefault || rom.Words.Length is < 1 or > 256 ||
                 !SafeType(rom.ResultType) || rom.Words.Any(word => word is null ||
                    word.Length != rom.ResultType.Width || word.Any(bit => bit is not ('0' or '1')))))
                Error("HWI0308", $"ROM read '{rom.Id}' requires 1..256 dense words with exact 2-state result-width patterns.");
            if (n is HwChannelNode or HwAssertionNode)
                Error("HWI0305", $"Node '{n.Id}' has unqualified channel/assertion timing semantics.");
            if (n is HwInstanceNode)
                Error("HWI0307", $"Instance '{n.Id}' must only occur in Instances.");
            if (n is HwConstantNode c &&
                (c.BitPattern is null || c.Type is null ||
                 c.BitPattern.Length != c.Type.Width ||
                 c.BitPattern.Any(b => b is not ('0' or '1'))))
                Error("HWI0308", $"Constant '{n.Id}' requires an exact 2-state bit pattern.");
        }

        if (m.Nodes.OfType<HwRomReadNode>().Sum(rom => (long)(rom.Words.IsDefault ? 0 : rom.Words.Length)) > 4096)
            Error("HWI0308", "Module exceeds the aggregate 4096-word ROM budget.");

        if (pipeline && contract.Timing is { } timing &&
            FixedPipelineValidator.Check(m, timing.LatencyCycles, ct, out pipelineInterface) is { } problem)
            Error("HWI0304", problem);
        if (temporal && contract.Timing is { } temporalTiming &&
            TemporalValidator.Check(m, temporalTiming.LatencyCycles, ct) is { } temporalProblem)
            Error("HWI0304", temporalProblem);
        if (transactionFsm)
        {
            string? transactionProblem = TransactionFsmValidator.Check(m, ct,
                out HwTransactionFsmInterface? validatedInterface);
            if (transactionProblem is not null)
                Error("HWI0304", transactionProblem);
            else
                transactionInterface = validatedInterface;
        }

        bool TypeOf(string id, out HwBitVectorType type) => signals.TryGetValue(id, out type!);
        bool DependsOnRegister(string id, HashSet<string>? visited = null)
        {
            if (registers.Any(r => r.Id == id)) return true;
            visited ??= new HashSet<string>(StringComparer.Ordinal);
            if (!visited.Add(id)) return false;
            HwOperationNode? operation = m.Nodes.OfType<HwOperationNode>().SingleOrDefault(o => o.Id == id);
            if (operation is not null) return operation.Operands.Any(operand => DependsOnRegister(operand, visited));
            HwRomReadNode? rom = m.Nodes.OfType<HwRomReadNode>().SingleOrDefault(o => o.Id == id);
            if (rom is not null) return DependsOnRegister(rom.Address, visited);
            HwMuxNode? mux = m.Nodes.OfType<HwMuxNode>().SingleOrDefault(o => o.Id == id);
            return mux is not null && (DependsOnRegister(mux.Condition, visited) ||
                DependsOnRegister(mux.WhenTrue, visited) || DependsOnRegister(mux.WhenFalse, visited));
        }
        Dictionary<string, string> drivers = new Dictionary<string,string>(StringComparer.Ordinal);
        void Drive(string port, string id, HwBitVectorType type)
        {
            if ((!outputTypes.TryGetValue(port, out HwBitVectorType? expected) && !wireTypes.TryGetValue(port, out expected)) || type != expected)
                Error("HWI0303", $"Driver '{id}' has absent or type-mismatched output port '{port}'.");
            if (!drivers.TryAdd(port,id))
                Error("HWI0303", $"Output '{port}' has multiple drivers: '{drivers[port]}' and '{id}'.");
        }

        foreach (HwNode? node in m.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            switch (node)
            {
                case HwOperationNode op:
                    if (op.Faults != HwFaultSemantics.None ||
                        op.Overflow != HwOverflowMode.Wrap || !SafeType(op.ResultType) ||
                        op.Operands is null || op.Operands.Any(x => !signals.ContainsKey(x)))
                    {
                        Error("HWI0302", $"Operation '{op.Id}' has unresolved operand, overflow, fault or type.");
                        break;
                    }
                    HwBitVectorType[] operands = op.Operands.Select(x => signals[x]).ToArray();
                    bool valid = op.Opcode switch
                    {
                        "add" or "sub" or "mul" or "and" or "or" or "xor" =>
                            operands.Length == 2 && operands.All(x => x == op.ResultType),
                        // Golden DivideWord's total signed-32 contract is kept
                        // separate from generic arithmetic and all wider divides.
                        "divw32_trunc0" => op.ResultType == new HwBitVectorType(32) &&
                            operands.Length == 2 && operands.All(x => x == new HwBitVectorType(32)),
                        // Golden DivideUnsignedWord uses low-u32 unsigned division,
                        // an all-ones divisor-zero result, then explicit sign extension.
                        "divuw32_divzero_ones" => op.ResultType == new HwBitVectorType(32) &&
                            operands.Length == 2 && operands.All(x => x == new HwBitVectorType(32)),
                        // Exact 32-bit bit-pattern shifts. The low five bits of the
                        // unsigned second operand determine the shift; ashr treats bit 31 as sign.
                        "shl32_mask5" or "lshr32_mask5" or "ashr32_mask5" =>
                            op.ResultType == new HwBitVectorType(32) && operands.Length == 2 &&
                            operands.All(x => x == op.ResultType),
                        "shl64_mask6" or "lshr64_mask6" or "ashr64_mask6" => op.ResultType == new HwBitVectorType(64) && operands.Length == 2 && operands.All(x => x == op.ResultType),
                        "slt64" => op.ResultType == new HwBitVectorType(1) && operands.Length == 2 &&
                            operands.All(x => x == new HwBitVectorType(64, HwSignedness.Signed)),
                        "ult64" => op.ResultType == new HwBitVectorType(1) && operands.Length == 2 &&
                            operands.All(x => x == new HwBitVectorType(64)),
                        "clz64" or "ctz64" or "popcount64" or "revbytes64" or "brev8_64" => op.ResultType == new HwBitVectorType(64) && operands.Length == 1 && operands[0] == new HwBitVectorType(64),
                        "eq" => operands.Length == 2 && operands[0] == operands[1] &&
                            op.ResultType == new HwBitVectorType(1),
                        "lt_signed" or "lt_unsigned" => operands.Length == 2 &&
                            operands[0].Width == operands[1].Width && operands[0].Width > 1 &&
                            operands[0].Signedness == operands[1].Signedness &&
                            operands[0].Signedness == (op.Opcode == "lt_signed"
                                ? HwSignedness.Signed : HwSignedness.Unsigned) &&
                            op.ResultType == new HwBitVectorType(1),
                        "mux" => operands.Length == 3 && operands[0] == new HwBitVectorType(1) &&
                            operands[1] == op.ResultType && operands[2] == op.ResultType,
                        "not" => operands.Length == 1 && operands[0] == op.ResultType,
                        // Truncation preserves the low bits; signedness of the
                        // destination determines their interpretation.
                        "trunc" => operands.Length == 1 &&
                            operands[0].Width > op.ResultType.Width,
                        "sext" => operands.Length == 1 &&
                            operands[0].Width < op.ResultType.Width &&
                            operands[0].Signedness == HwSignedness.Signed &&
                            op.ResultType.Signedness == HwSignedness.Signed,
                        "zext" => operands.Length == 1 &&
                            operands[0].Width < op.ResultType.Width &&
                            operands[0].Signedness == HwSignedness.Unsigned &&
                            op.ResultType.Signedness == HwSignedness.Unsigned,
                        "bitcast" => operands.Length == 1 &&
                            operands[0].Width == op.ResultType.Width,
                        _ => false
                    };
                    if (!valid)
                        Error("HWI0302", $"Operation '{op.Id}' opcode '{op.Opcode}' has no qualified operand/sign/width semantics.");
                    break;
                case HwMuxNode mux:
                    if (!TypeOf(mux.Condition,out HwBitVectorType? condition) ||
                        condition != new HwBitVectorType(1) ||
                        !TypeOf(mux.WhenTrue,out HwBitVectorType? yes) || yes != mux.ResultType ||
                        !TypeOf(mux.WhenFalse,out HwBitVectorType? no) || no != mux.ResultType)
                        Error("HWI0302", $"Mux '{mux.Id}' selector/data types differ or are unresolved.");
                    break;
                case HwRomReadNode rom:
                    if (!SafeType(rom.ResultType) || rom.Words.IsDefault ||
                        rom.Words.Length is < 1 or > 256 || !TypeOf(rom.Address, out HwBitVectorType addressType) ||
                        !SafeType(addressType) || addressType.Width > 64 ||
                        addressType.Width < 8 && rom.Words.Length > (1 << addressType.Width) ||
                        rom.Words.Any(word => word is null || word.Length != rom.ResultType.Width ||
                            word.Any(bit => bit is not ('0' or '1'))))
                        Error("HWI0302", $"ROM read '{rom.Id}' has invalid address, geometry or word value.");
                    break;
                case HwRegisterNode reg:
                    bool enableContractValid = initOnlyProfile
                        ? reg.Enable is not null && reg.EnablePolicy is null
                        : reg.Enable is not null
                            ? (profile is "hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset or HwClockedProfiles.FixedPipeline or HwClockedProfiles.Temporal or HwClockedProfiles.TransactionFsm) && reg.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold
                            : reg.EnablePolicy is null;
                    bool initializationValid = initOnlyProfile
                        ? reg.InitialValue is not null && reg.InitialValue.Length == (reg.Type?.Width ?? 0) && reg.InitialValue.All(x => x is '0' or '1')
                        : reg.InitialValue is null;
                    if (!enableContractValid || !initializationValid)
                        Error("HWI0304", $"Register '{reg.Id}' has missing or unsupported explicit reset/enable/initial-state contract.");
                    if (!clocked || clockName is null || reg.Clock != clockName ||
                        (initOnlyProfile ? reg.Reset is not null :
                            reg.Reset is not { } registerReset || contract.Reset is not { } moduleReset ||
                            (profile == HwClockedProfiles.PerRegisterReset || pipeline || temporal || transactionFsm
                                ? registerReset.Signal != moduleReset.Signal || registerReset.Kind != moduleReset.Kind ||
                                  registerReset.Polarity != moduleReset.Polarity
                                : registerReset != moduleReset)) ||
                        !SafeType(reg.Type) ||
                        !TypeOf(reg.NextValue,out HwBitVectorType? next) || next != reg.Type ||
                        (reg.Enable is not null &&
                         (!TypeOf(reg.Enable,out HwBitVectorType? enable) || enable != new HwBitVectorType(1))) ||
                        (!initOnlyProfile && (reg.Reset?.Value is null || reg.Reset.Value.Length != reg.Type.Width || reg.Reset.Value.Any(x => x is not ('0' or '1')))))
                        Error("HWI0304", $"Register '{reg.Id}' has missing/inexact clock/edge/reset/next/enable semantics.");
                    break;
                case HwOutputDriveNode drive:
                    // A latency=1 clocked contract cannot drive an output from
                    // a current-cycle input or a combinational bypass. Without a
                    // separately versioned output timing model, admit only direct
                    // register-output drivers (no implicit fall-through path).
                    if (clocked && !(registers.Any(r => r.Id == drive.Value) ||
                        ramProfile && executableRams.Any(ram => ram.Id == drive.Value) ||
                        (phaseOutputProfile && DependsOnRegister(drive.Value))))
                        Error("HWI0304", $"Clocked output '{drive.OutputPort}' bypasses a register.");
                    if (!outputTypes.ContainsKey(drive.OutputPort))
                        Error("HWI0303", $"Explicit drive '{drive.Id}' must target an output port.");
                    else if (!TypeOf(drive.Value,out HwBitVectorType? driverType))
                        Error("HWI0303", $"Driver '{drive.Id}' uses missing value '{drive.Value}'.");
                    else Drive(drive.OutputPort,drive.Id,driverType);
                    break;
            }
        }

        foreach (HwInstanceNode? instance in m.Instances.OrderBy(i => i.Id, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            if (instance.Origin is not null && instance.Origin != m.Origin ||
                instance.IpBindingId is not null || instance.Parameters is null ||
                instance.Parameters.Count != 0)
            {
                Error("HWI0307", $"Instance '{instance.Id}' requires explicit same-source unparameterized non-IP ownership.");
                continue;
            }
            if (clocked || profile != "hwp-hwir-comb-v1" ||
                !modules.TryGetValue(instance.ModuleReference, out HwModule? child) ||
                child.Contract?.Kind != HwModuleKind.Combinational ||
                instance.PortConnections is null ||
                child.Ports.Count != instance.PortConnections.Count)
            {
                Error("HWI0307", $"Instance '{instance.Id}' has unknown/unqualified module or mappings.");
                continue;
            }
            foreach (HwPortContract? remote in child.Ports.OrderBy(p => p.Name,StringComparer.Ordinal))
            {
                if (!instance.PortConnections.TryGetValue(remote.Name,out string? local))
                {
                    Error("HWI0307", $"Instance '{instance.Id}' missing port '{remote.Name}'.");
                    continue;
                }
                if (remote.Direction == HwPortDirection.Input)
                {
                    if (!TypeOf(local,out HwBitVectorType? source) || source != remote.Type)
                        Error("HWI0307", $"Instance '{instance.Id}' input '{remote.Name}' is unresolved or mismatched.");
                }
                else if (remote.Direction == HwPortDirection.Output)
                    Drive(local, instance.Id + "." + remote.Name, remote.Type);
                else
                    Error("HWI0307", $"Instance '{instance.Id}' inout '{remote.Name}' is not qualified.");
            }
        }
        foreach (string? port in outputTypes.Keys.Order(StringComparer.Ordinal))
            if (!drivers.ContainsKey(port))
                Error("HWI0303", $"Output '{port}' has no explicit driver.");
        foreach (string? wire in wireTypes.Keys.Order(StringComparer.Ordinal))
            if (!drivers.ContainsKey(wire))
                Error("HWI0303", $"Internal wire '{wire}' has no explicit instance output driver.");

        // Identity maps / no renaming or implicit port promotion; no output may also
        // be read as an internal wire. Structural preflight already rejects comb
        // dependency cycles and module hierarchy cycles.
        if (outputTypes.Count == 0)
            Error("HWI0303", "Module must have at least one driven output.");
    }
}
