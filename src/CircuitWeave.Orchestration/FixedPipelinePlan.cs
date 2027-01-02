using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

/// <summary>A structural plan, without timing admission. A boundary is the edge after its zero-based cycle.</summary>
public sealed record PipelineRegister(string SourceValue, int Boundary, HwRegisterNode Register);
/// <summary>Certificate issue and actual physical lane after common subexpression elimination.</summary>
public sealed record FixedOperationBinding(string OperationId, string Signature, string LogicalValue,
    string PhysicalNode, ScheduleAssignment Issue, FunctionalUnitReservation Unit, int ReadyCycle);

public sealed record FixedRegisterBinding(string Id, string SourceValue, int Boundary, string NextValue,
    int Width, string ResetBits);

/// <summary>Derived from the exact plan consumed by Emit. Reconstructed from the admitted
/// architecture and schedule, independent of any invocation or backend evidence.</summary>
public sealed record FixedBindingReport(string ArchitectureStageSha256, string ScheduleStageSha256,
    string ProblemDigest, int LatencyEnabledEdges, int InitiationIntervalEnabledEdges,
    string Clock, string Reset, string Enable, bool DedicatedForwarding,
    ImmutableArray<FixedOperationBinding> Operations, ImmutableArray<ScheduleDependence> Dependencies,
    ImmutableArray<FixedRegisterBinding> Forwarding, ImmutableArray<string> OutputValues)
{
    // Preserve fixed-bindings/v1 byte identity. The extended projection has its own explicit encoder.
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<ScheduledRootImplementation> Roots { get; internal init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<ConditionalUnitBinding> ConditionalUnits { get; internal init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    internal ScheduleCertificate? Certificate { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? AdmittedBirSha256 { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    internal string? HwirSha256 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? InstancePathId { get; init; }

    public byte[] EncodeCompositionV4(string requestSha256, string snapshotSha256, string birSha256) =>
        FixedCompositionMapping.EncodeV4(this, requestSha256, snapshotSha256, birSha256);

    public byte[] EncodeCompositionV3(string requestSha256, string snapshotSha256, string birSha256) =>
        FixedCompositionMapping.Encode(this, requestSha256, snapshotSha256, birSha256);

    public byte[] EncodeComposition()
    {
        if (Roots.IsDefaultOrEmpty) throw new InvalidDataException("Missing admitted root mapping.");
        return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            new { schema = "circuitweave.fixed-bindings/v2", bindings = this, roots = Roots, conditionalUnits = ConditionalUnits },
            System.Text.Json.JsonSerializerOptions.Web);
    }

    public byte[] Encode() => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
        new { schema = "circuitweave.fixed-bindings/v1", bindings = this }, System.Text.Json.JsonSerializerOptions.Web);
}

public sealed record FixedPipelinePlan(string ProblemDigest, int LatencyCycles,
    ImmutableArray<HwOperationNode> Operations, ImmutableArray<HwConstantNode> Constants,
    ImmutableArray<PipelineRegister> Registers, HwOutputDriveNode Output,
    ImmutableDictionary<string, int> OperationCycles)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableDictionary<string, FunctionalUnitReservation> Reservations { get; init; } =
        ImmutableDictionary<string, FunctionalUnitReservation>.Empty;

    internal ImmutableDictionary<string, string> PhysicalAliases { get; init; } =
        ImmutableDictionary<string, string>.Empty;
    internal string PhysicalNode(string logical) => PhysicalAliases.GetValueOrDefault(logical, logical);

    // Check the report against the frozen, admitted materialization. Canonical serialization
    // may reorder declarations, and CSE or conditional steering may share a physical node.
    internal void ValidateMaterialization(HwDesign design, FixedBindingReport report,
        PreparedHardwareSchedule prepared, ScheduleCertificate certificate, HwSequentialClockIntent clock,
        string semanticId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (design.SchemaVersion != "hwir/v0.1" || design.Evidence.Count != 0 ||
            design.Toolchain != (prepared.Design.Toolchain with { HardwareLanguageProfile = HwClockedProfiles.FixedPipeline }) ||
            design.Modules is not [{ Contract.Kind: HwModuleKind.Clocked, Instances.Count: 0 } module])
            throw new InvalidDataException("Fixed bindings require one standalone clocked module.");
        if (module.Id != design.TopModule || module.Id != clock.ModuleId || module.Name != clock.ModuleId ||
            module.Contract.Timing.LatencyCycles != report.LatencyEnabledEdges ||
            report.InitiationIntervalEnabledEdges != 1 || module.Contract.Timing.InitiationInterval != 1)
            throw new InvalidDataException("Materialized fixed-pipeline identity or timing differs from the binding report.");
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        Dictionary<string, HwPortContract> ports = module.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
        HwModule source = prepared.Design.Modules.Single();
        var expectedPorts = WithValidPorts(BoundaryPorts(source, clock));
        if (ports.Count != expectedPorts.Length ||
            expectedPorts.Any(port => !ports.TryGetValue(port.Name, out var actual) || actual != port) ||
            module.Origin != source.Origin || module.Contract.SemanticId != semanticId ||
            module.Contract.Memory is not null || module.Contract.Overflow != HwOverflowMode.Wrap ||
            module.Contract.Faults != HwFaultSemantics.None ||
            report.Clock != clock.ClockPort || report.Reset != clock.Reset!.Signal || report.Enable != clock.EnablePort ||
            module.Contract.Reset != (clock.Reset with { Value = "" }) ||
            module.Contract.Timing.ClockDomain != clock.ClockPort ||
            module.ClockDomains is not [var domain] ||
            domain != new HwClockDomain(clock.ClockPort, clock.Edge, report.Reset))
            throw new InvalidDataException("Materialized fixed-pipeline controls differ from the binding report.");
        // Compare against the exact rewritten nodes installed by Emit. Source operations
        // may alias a representative, and lowering may also introduce auxiliary nodes.
        Dictionary<string, HwNode> expectedLogic = Constants.Cast<HwNode>().Concat(Operations).Concat(RomReads).Concat(Multiplexers)
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        if (nodes.Count != expectedLogic.Count + Registers.Length + Outputs.Length + LatencyCycles + 1)
            throw new InvalidDataException("Materialized fixed-pipeline node inventory differs from the admitted plan.");
        static bool SameLogic(HwNode expected, HwNode actual) => (expected, actual) switch
        {
            (HwConstantNode e, HwConstantNode a) => e == a,
            (HwOperationNode e, HwOperationNode a) => e.Id == a.Id && e.Opcode == a.Opcode &&
                e.ResultType == a.ResultType && e.Overflow == a.Overflow && e.Faults == a.Faults &&
                e.Origin == a.Origin && e.Operands.SequenceEqual(a.Operands, StringComparer.Ordinal),
            (HwRomReadNode e, HwRomReadNode a) => e.Id == a.Id && e.Address == a.Address &&
                e.ResultType == a.ResultType && e.Origin == a.Origin && e.Words.SequenceEqual(a.Words),
            (HwMuxNode e, HwMuxNode a) => e.Id == a.Id && e.Condition == a.Condition &&
                e.WhenTrue == a.WhenTrue && e.WhenFalse == a.WhenFalse &&
                e.ResultType == a.ResultType && e.Origin == a.Origin,
            _ => false
        };
        if (module.Nodes.Count(n => n is HwConstantNode or HwOperationNode or HwRomReadNode or HwMuxNode) != expectedLogic.Count)
            throw new InvalidDataException("Materialized logic inventory differs from the fixed plan.");
        foreach (HwNode expected in expectedLogic.Values)
        {
            token.ThrowIfCancellationRequested();
            if (!nodes.TryGetValue(expected.Id, out HwNode? actual) || !SameLogic(expected, actual))
                throw new InvalidDataException("Materialized logic differs from the fixed plan: " + expected.Id);
        }
        var projected = prepared.Projection.Operations;
        if (report.ProblemDigest != ProblemDigest || certificate.ProblemDigest != ProblemDigest ||
            report.Certificate != certificate || report.LatencyEnabledEdges != LatencyCycles ||
            !report.Dependencies.SequenceEqual(prepared.Problem.Dependences) ||
            report.Operations.Length != projected.Count || report.Operations.Length != certificate.Assignments.Length)
            throw new InvalidDataException("Fixed binding report differs from the admitted schedule.");
        var assignments = certificate.Assignments.ToDictionary(issue => issue.OperationId, StringComparer.Ordinal);
        for (int i = 0; i < projected.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var operation = projected[i];
            var binding = report.Operations[i];
            if (binding.OperationId != operation.OperationId || binding.Signature != operation.Signature ||
                binding.LogicalValue != operation.ResultValueId ||
                !assignments.TryGetValue(operation.OperationId, out var issue) || binding.Issue != issue ||
                !Reservations.TryGetValue(operation.OperationId, out var unit) || binding.Unit != unit ||
                binding.ReadyCycle != unit.ReadyCycle(issue.StartCycle) ||
                binding.PhysicalNode != PhysicalNode(operation.ResultValueId) ||
                !nodes.TryGetValue(binding.PhysicalNode, out HwNode? node) ||
                node is not (HwOperationNode or HwMuxNode or HwRomReadNode))
                throw new InvalidDataException("Materialized operation or FU binding differs from the admitted schedule: " +
                    operation.OperationId);
        }
        if (report.Forwarding.Length != Registers.Length ||
            module.Nodes.OfType<HwRegisterNode>().Count() != Registers.Length + LatencyCycles)
            throw new InvalidDataException("Materialized register inventory differs from the fixed binding plan.");
        HashSet<string> reserved = expectedPorts.Select(port => port.Name).Concat(expectedLogic.Keys)
            .Concat(Registers.Select(register => register.Register.Id)).Concat(Outputs.Select(output => output.Id))
            .ToHashSet(StringComparer.Ordinal);
        foreach (HwNode expected in ValidChain(LatencyCycles, clock, source.Origin, reserved))
        {
            token.ThrowIfCancellationRequested();
            if (!nodes.TryGetValue(expected.Id, out HwNode? actual) || actual != expected)
                throw new InvalidDataException("Materialized valid chain differs from the fixed plan: " + expected.Id);
        }
        for (int i = 0; i < Registers.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            PipelineRegister expected = Registers[i];
            FixedRegisterBinding binding = report.Forwarding[i];
            HwRegisterNode reg = expected.Register;
            if (binding.Id != reg.Id || binding.SourceValue != expected.SourceValue || binding.Boundary != expected.Boundary ||
                binding.NextValue != reg.NextValue || binding.Width != reg.Type.Width || binding.ResetBits != reg.Reset?.Value ||
                !nodes.TryGetValue(reg.Id, out HwNode? actual) || actual is not HwRegisterNode materialized ||
                materialized.Type != reg.Type || materialized.Clock != reg.Clock || materialized.Clock != report.Clock ||
                materialized.NextValue != reg.NextValue || materialized.Enable != reg.Enable || materialized.Enable != report.Enable ||
                materialized.Reset != reg.Reset || materialized.Reset?.Signal != report.Reset ||
                materialized.EnablePolicy != reg.EnablePolicy || materialized.InitialValue != reg.InitialValue ||
                materialized.Origin != reg.Origin)
                throw new InvalidDataException("A materialized forwarding register differs from its fixed binding.");
        }
        if (report.OutputValues.Length != Outputs.Length || report.Roots.Length != Outputs.Length)
            throw new InvalidDataException("Materialized output inventory differs from the admitted roots.");
        HashSet<string> expectedOutputs = Outputs.Select(o => o.OutputPort).ToHashSet(StringComparer.Ordinal);
        expectedOutputs.Add(HwClockedProfiles.ValidOutput);
        if (!expectedOutputs.SetEquals(module.Ports.Where(p => p.Direction == HwPortDirection.Output).Select(p => p.Name)) ||
            !expectedOutputs.SetEquals(module.Nodes.OfType<HwOutputDriveNode>().Select(d => d.OutputPort)))
            throw new InvalidDataException("Materialized output ports or drivers differ from the fixed-pipeline interface.");
        for (int i = 0; i < Outputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            HwOutputDriveNode output = Outputs[i];
            ScheduledRootImplementation root = report.Roots[i];
            if (root.Interface.Output.Name != output.OutputPort || root.OutputDriver != output.Id ||
                root.OutputSignal != output.Value || report.OutputValues[i] != output.Value ||
                !ports.TryGetValue(output.OutputPort, out HwPortContract? port) || port != root.Interface.Output ||
                port.Direction != HwPortDirection.Output || !nodes.TryGetValue(output.Id, out HwNode? node) ||
                node is not HwOutputDriveNode driver || driver != output ||
                module.Nodes.OfType<HwOutputDriveNode>().Count(d => d.OutputPort == output.OutputPort) != 1)
                throw new InvalidDataException("A materialized output differs from its admitted root binding.");
        }
    }

    public ImmutableArray<HwRomReadNode> RomReads { get; init; } = [];
    public ImmutableArray<HwMuxNode> Multiplexers { get; init; } = [];
    public ImmutableArray<HwOutputDriveNode> Outputs { get; init; } = [Output];

    internal FixedBindingReport DescribeBindings(CompilerStageGraph graph, BehavioralScheduleProjectionV1 projection,
        ScheduleProblemInput problem, ScheduleCertificate certificate, HwSequentialClockIntent clock,
        bool dedicatedForwarding, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Dictionary<string, ScheduleAssignment> assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        ImmutableArray<FixedOperationBinding>.Builder operations = ImmutableArray.CreateBuilder<FixedOperationBinding>();
        foreach (BehavioralScheduleOperationV1 op in projection.Operations)
        {
            token.ThrowIfCancellationRequested();
            ScheduleAssignment issue = assignments[op.OperationId];
            FunctionalUnitReservation unit = Reservations[op.OperationId];
            operations.Add(new(op.OperationId, op.Signature, op.ResultValueId, PhysicalNode(op.ResultValueId),
                issue, unit, unit.ReadyCycle(issue.StartCycle)));
        }
        return new(graph.Keys.Single(k => k.Step == CompilerStep.Architecture).Digest,
            graph.Keys.Single(k => k.Step == CompilerStep.Schedule).Digest, ProblemDigest, LatencyCycles, 1,
            clock.ClockPort, clock.Reset!.Signal, clock.EnablePort!, dedicatedForwarding, operations.ToImmutable(),
            problem.Dependences, [.. Registers.Select(r => new FixedRegisterBinding(r.Register.Id, r.SourceValue,
                r.Boundary, r.Register.NextValue, r.Register.Type.Width, r.Register.Reset!.Value))],
            [.. Outputs.Select(o => o.Value)]) { Certificate = certificate };
    }

    internal static void ValidateSchedule(ScheduleProblemInput problem, ScheduleCertificate certificate, CancellationToken token)
    {
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate, token);
        if (!check.Feasible) throw new InvalidDataException(check.Refusal);
        if (problem.InitiationInterval is not (null or 1) || problem.Dependences.Any(edge => edge.IterationDistance != 0))
            throw new InvalidDataException("Fixed lowering cannot implement periodic feedback or a non-unit II.");
        if (problem.Operations.Any(op => op.ResultLatencyCycles is not (>= 0 and <= 64) || op.RequiredResourceId is null ||
                op.ResourceOccupancyCycles != 1) || problem.Resources.Any(r => r.IssueIntervalCycles != 1) ||
            certificate.Assignments.Any(a => a.StartCycle >= 64) ||
            certificate.Assignments.Select(a => (a.ResourceId, a.ResourceInstance)).Distinct().Count()
                != certificate.Assignments.Length)
            throw new InvalidDataException("A fixed II=1 pipeline needs dedicated combinational instances and at most 64 stages.");
    }

    public static FixedPipelinePlan Build(HwModule module, BehavioralScheduleProjectionV1 projection,
        ScheduleProblemInput problem, ScheduleCertificate certificate, HwSequentialClockIntent clock,
        HashSet<string> names, CancellationToken token, IReadOnlyDictionary<string,string>? outputResets = null, bool dedicatedForwarding = false)
    {
        ValidateSchedule(problem, certificate, token);
        Dictionary<string, int> starts = certificate.Assignments.ToDictionary(a => a.OperationId, a => a.StartCycle, StringComparer.Ordinal);
        var operationByValue = projection.Operations.ToDictionary(op => op.ResultValueId, op => op.OperationId,
            StringComparer.Ordinal);
        if (operationByValue.Count != starts.Count || !operationByValue.Values.ToHashSet(StringComparer.Ordinal)
                .SetEquals(starts.Keys))
            throw new InvalidDataException("Fixed schedule operation identities differ from the BIR projection.");
        var expectedEdges = new HashSet<(string Producer, string Consumer)>();
        foreach (var operation in projection.Operations)
        {
            token.ThrowIfCancellationRequested();
            foreach (string operand in operation.OperandValueIds)
                if (operationByValue.TryGetValue(operand, out string? producer))
                    expectedEdges.Add((producer, operation.OperationId));
        }
        var valueEdges = problem.Dependences.Where(edge => edge.Kind == ScheduleDependenceKind.Value)
            .Select(edge => (edge.ProducerId, edge.ConsumerId)).ToArray();
        if (valueEdges.Length != expectedEdges.Count || !expectedEdges.SetEquals(valueEdges))
            throw new InvalidDataException("Fixed schedule value dependences differ from the BIR projection.");
        // Model registered result latency by explicit forwarding after a single-cycle
        // combinational implementation. This never relaxes the clock period check.
        Dictionary<string, ScheduleResourceCapacity> capacities = problem.Resources.ToDictionary(r => r.Id, StringComparer.Ordinal);
        Dictionary<string, ScheduleAssignment> assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        ImmutableDictionary<string, FunctionalUnitReservation> reservations = problem.Operations.ToImmutableDictionary(op => op.Id, op =>
        {
            ScheduleResourceCapacity resource = capacities[op.RequiredResourceId!];
            // The dedicated pipeline can receive a new transaction every enabled cycle.
            return new FunctionalUnitReservation(resource.Id, resource.Capacity,
                assignments[op.Id].ResourceInstance!.Value, op.ResultLatencyCycles!.Value,
                op.ResourceOccupancyCycles, resource.IssueIntervalCycles, MinimumLaunchGap: 1);
        }, StringComparer.Ordinal);
        Dictionary<string, int> ready = reservations.ToDictionary(pair => pair.Key,
            pair => pair.Value.ReadyCycle(starts[pair.Key]), StringComparer.Ordinal);
        // All outputs commit together. A registered terminal operation can finish
        // after the last issue cycle, even when it has no scheduled consumer.
        int latency = Math.Max(1, Math.Max(starts.Values.DefaultIfEmpty(-1).Max() + 1, ready.Values.DefaultIfEmpty(0).Max()));
        if (latency > 64 ||
            problem.Dependences.Any(edge => starts[edge.ConsumerId] < ready[edge.ProducerId]))
            throw new InvalidDataException("Registered result is unavailable at the scheduled use or commit edge.");
        Dictionary<string, int> cycles = projection.Operations.ToDictionary(op => op.ResultValueId, op => starts[op.OperationId],
            StringComparer.Ordinal);
        Dictionary<string, int> readyByValue = projection.Operations.ToDictionary(op => op.ResultValueId, op => ready[op.OperationId],
            StringComparer.Ordinal);
        Dictionary<string, HwNode> ops = module.Nodes.Where(n => n is HwOperationNode or HwRomReadNode or HwMuxNode)
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        static IReadOnlyList<string> Operands(HwNode node) => node switch
        {
            HwOperationNode op => op.Operands,
            HwRomReadNode rom => [rom.Address],
            HwMuxNode mux => [mux.Condition, mux.WhenTrue, mux.WhenFalse],
            _ => throw new InvalidDataException("Unsupported scheduled operation.")
        };
        ImmutableArray<HwConstantNode> constants = module.Nodes.OfType<HwConstantNode>().ToImmutableArray();
        var constantsById = constants.ToDictionary(c => c.Id, StringComparer.Ordinal);
        HwPortContract[] inputPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
        foreach (string value in projection.InputValueIds)
        {
            token.ThrowIfCancellationRequested();
            if (projection.InputArgumentOrdinals.TryGetValue(value, out int ordinal))
            {
                if ((uint)ordinal >= (uint)inputPorts.Length ||
                    !projection.InputArgumentTypes.TryGetValue(value, out var argumentType) ||
                    inputPorts[ordinal].Type != argumentType)
                    throw new InvalidDataException("Fixed HWIR formal type differs from the BIR projection: " + value);
                continue;
            }
            if (!projection.InputLiterals.TryGetValue(value, out var expected) ||
                !constantsById.TryGetValue(value, out var actual) ||
                actual.Type != expected.Type || actual.BitPattern != expected.Bits)
                throw new InvalidDataException("Fixed HWIR literal differs from the BIR projection: " + value);
        }
        Dictionary<string, HwBitVectorType> types = module.Ports.Where(p => p.Direction == HwPortDirection.Input)
            .ToDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
        foreach (HwNode op in ops.Values)
            types.Add(op.Id, op switch
            {
                HwOperationNode operation => operation.ResultType,
                HwMuxNode mux => mux.ResultType,
                HwRomReadNode rom => rom.ResultType,
                _ => throw new InvalidDataException("Unknown scheduled result type.")
            });
        foreach (HwConstantNode c in constants) types.Add(c.Id, c.Type);
        HwOutputDriveNode[] drives = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
        HwPortContract[] outputPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray();
        string InputSignal(string value)
        {
            if (!projection.InputArgumentOrdinals.TryGetValue(value, out int ordinal))
                return value;
            if ((uint)ordinal >= (uint)inputPorts.Length)
                throw new InvalidDataException("Scheduled argument ordinal is outside its formal input list.");
            return inputPorts[ordinal].Name;
        }

        if (drives.Length is < 1 or > 16 || drives.Length != projection.ReturnValueIds.Count ||
            projection.ReturnTypes.IsDefault || projection.ReturnTypes.Length != drives.Length ||
            outputPorts.Length != drives.Length || drives.Select(d => d.OutputPort).Distinct(StringComparer.Ordinal).Count() != drives.Length ||
            outputResets is not null && outputResets.Count != drives.Length ||
            module.Nodes.Count != ops.Count + constants.Length + drives.Length || cycles.Keys.Any(id => !ops.ContainsKey(id)))
            throw new InvalidDataException("Scheduled BIR results do not map to the scalar operation graph.");
        for (int i = 0; i < drives.Length; i++)
        {
            HwOutputDriveNode drive = drives[i];
            string resultValue = InputSignal(projection.ReturnValueIds[i]);
            if (drive.Value != resultValue)
                throw new InvalidDataException("A scheduled output drives a different operation result than its root returns.");
            HwPortContract port = outputPorts[i];
            if (port.Name != drive.OutputPort || port.Type != projection.ReturnTypes[i])
                throw new InvalidDataException("Fixed HWIR output order or type differs from the BIR projection: " +
                    drive.OutputPort);
            string? bits = outputResets is null ? clock.Reset?.Value : outputResets.GetValueOrDefault(drive.OutputPort);
            if (!types.TryGetValue(drive.Value, out HwBitVectorType? type) || type != port.Type ||
                bits is null || bits.Length != type.Width || bits.Any(bit => bit is not ('0' or '1')))
                throw new InvalidDataException("Each scheduled drive requires a unique typed output and matching reset bits.");
        }

        HwBitVectorType? SignalType(string value) => types.GetValueOrDefault(value);
        HwOperationNode? AuxiliaryOperation(string value) =>
            !operationByValue.ContainsKey(value) ? ops.GetValueOrDefault(value) as HwOperationNode : null;

        // Value-edge sets alone cannot detect an operand swap, an opcode
        // substitution or a different formal/constant in the same slot.
        foreach (var operation in projection.Operations)
        {
            token.ThrowIfCancellationRequested();
            HwNode node = ops[operation.ResultValueId];
            string kind = operation.Signature.Split(':', 2)[0];
            if (kind == "Negate")
            {
                if (ConditionalUnitAllocation.MatchNegation(operation, node, InputSignal,
                        SignalType, id => constantsById.GetValueOrDefault(id)) is not { } zero ||
                    projection.InputValueIds.Contains(zero))
                    throw new InvalidDataException("Fixed HWIR negation differs from the BIR projection: " +
                        operation.OperationId);
                continue;
            }
            if (kind.StartsWith("Convert.", StringComparison.Ordinal))
            {
                if (!ConditionalUnitAllocation.MatchesFixedConversion(operation, node, InputSignal,
                        SignalType, AuxiliaryOperation))
                    throw new InvalidDataException("Fixed HWIR conversion differs from the BIR projection: " +
                        operation.OperationId);
                continue;
            }
            if (kind is "ShiftLeft" or "ShiftRight")
            {
                if (!ConditionalUnitAllocation.MatchesFixedShift(operation, node, kind, InputSignal,
                        SignalType, AuxiliaryOperation))
                    throw new InvalidDataException("Fixed HWIR shift differs from the BIR projection: " +
                        operation.OperationId);
                continue;
            }
            if (kind is "Equal" or "NotEqual" or "LessThan" or "LessThanOrEqual" or
                "GreaterThan" or "GreaterThanOrEqual")
            {
                if (!MatchesComparison(operation, kind, node))
                    throw new InvalidDataException("Fixed HWIR comparison differs from the BIR projection: " +
                        operation.OperationId);
                continue;
            }
            if (kind.StartsWith("RomRead.", StringComparison.Ordinal))
            {
                if (operation.RomImage is not { } expected || expected.Words.IsDefaultOrEmpty ||
                    node is not HwRomReadNode rom || rom.Words.IsDefault ||
                    kind != FormattableString.Invariant($"RomRead.{expected.Words.Length}") ||
                    rom.ResultType != expected.ResultType ||
                    !rom.Words.AsSpan().SequenceEqual(expected.Words.AsSpan()) ||
                    operation.OperandValueIds is not [var address] || rom.Address != InputSignal(address))
                    throw new InvalidDataException("Fixed HWIR ROM differs from the BIR projection: " +
                        operation.OperationId);
                continue;
            }
            if (types[operation.ResultValueId] != operation.ResultType)
                throw new InvalidDataException("Fixed HWIR operation result type differs from the BIR projection: " +
                    operation.OperationId);
            bool matchesKind = kind switch
            {
                "Add" => node is HwOperationNode { Opcode: "add" },
                "Subtract" => node is HwOperationNode { Opcode: "sub" },
                "Multiply" => node is HwOperationNode { Opcode: "mul" },
                "BitwiseAnd" => node is HwOperationNode { Opcode: "and" },
                "BitwiseOr" => node is HwOperationNode { Opcode: "or" },
                "BitwiseXor" => node is HwOperationNode { Opcode: "xor" },
                "OnesComplement" or "LogicalNot" => node is HwOperationNode { Opcode: "not" },
                "Select" => node is HwOperationNode { Opcode: "mux" } or HwMuxNode,
                _ => false
            };
            if (!matchesKind ||
                node is HwOperationNode { Overflow: not HwOverflowMode.Wrap } or
                    HwOperationNode { Faults: not HwFaultSemantics.None } ||
                !Operands(node).SequenceEqual(operation.OperandValueIds.Select(InputSignal), StringComparer.Ordinal))
                throw new InvalidDataException("Fixed HWIR operation or ordered operands differ from the BIR projection: " +
                    operation.OperationId);
        }

        bool MatchesComparison(BehavioralScheduleOperationV1 operation, string kind, HwNode node)
        {
            if (operation.OperandValueIds is not [var first, var second])
                return false;
            string left = InputSignal(first), right = InputSignal(second);
            if (!types.TryGetValue(left, out var type) || type != types.GetValueOrDefault(right) ||
                type.FourState || type.Signedness == HwSignedness.Mixed)
                return false;
            bool equality = kind is "Equal" or "NotEqual";
            string? clrType = (type.Width, type.Signedness) switch
            {
                (1, HwSignedness.Unsigned) when equality => "bool",
                (8, HwSignedness.Signed) => "sbyte",
                (8, HwSignedness.Unsigned) => "byte",
                (16, HwSignedness.Signed) => "short",
                (16, HwSignedness.Unsigned) when operation.Signature.EndsWith("(char,char)", StringComparison.Ordinal) => "char",
                (16, HwSignedness.Unsigned) => "ushort",
                (32, HwSignedness.Signed) => "int",
                (32, HwSignedness.Unsigned) => "uint",
                (64, HwSignedness.Signed) => "long",
                (64, HwSignedness.Unsigned) => "ulong",
                _ => null
            };
            if (clrType is null || operation.Signature != $"{kind}:bool({clrType},{clrType})")
                return false;

            var bit = new HwBitVectorType(1);
            if (kind is "NotEqual" or "LessThanOrEqual" or "GreaterThanOrEqual")
            {
                if (node is not HwOperationNode { Opcode: "not", Operands: [var inner],
                        Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None } inverse ||
                    inverse.ResultType != bit || operationByValue.ContainsKey(inner) ||
                    !ops.TryGetValue(inner, out node!))
                    return false;
            }
            if (kind is "GreaterThan" or "LessThanOrEqual")
                (left, right) = (right, left);
            string opcode = equality ? "eq" :
                type.Signedness == HwSignedness.Signed ? "lt_signed" : "lt_unsigned";
            return node is HwOperationNode { Operands: [var actualLeft, var actualRight],
                    Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None } comparator &&
                comparator.Opcode == opcode && comparator.ResultType == bit &&
                actualLeft == left && actualRight == right;
        }

        // Lowering may expand one BIR op into several casts, comparisons or shifts.
        // Internal nodes inherit their owner's cycle, never a new independent schedule slot.
        HashSet<string> roots = cycles.Keys.ToHashSet(StringComparer.Ordinal);
        Stack<string> pending = new Stack<string>();
        HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
        var physicalEdges = new HashSet<(string Producer, string Consumer)>();
        foreach (string root in roots)
        {
            int cycle = cycles[root];
            visited.Clear();
            pending.Push(root);
            while (pending.TryPop(out string? id))
            {
                token.ThrowIfCancellationRequested();
                if (!visited.Add(id)) continue;
                foreach (string value in Operands(ops[id]))
                {
                    if (operationByValue.TryGetValue(value, out string? producer))
                    {
                        physicalEdges.Add((producer, operationByValue[root]));
                        continue;
                    }
                    if (!ops.ContainsKey(value)) continue;
                    if (cycles.TryGetValue(value, out int assigned))
                    {
                        if (assigned != cycle) throw new InvalidDataException("Ambiguous auxiliary operation owner.");
                    }
                    else cycles.Add(value, cycle);
                    pending.Push(value);
                }
            }
        }
        if (cycles.Count != ops.Count) throw new InvalidDataException("Unscheduled scalar logic remains.");
        if (!expectedEdges.SetEquals(physicalEdges))
            throw new InvalidDataException("Fixed HWIR value dependences differ from the certified BIR projection.");

        ImmutableArray<PipelineRegister>.Builder registers = ImmutableArray.CreateBuilder<PipelineRegister>();
        Dictionary<(string, int, string), string> paths = new Dictionary<(string, int, string), string>();
        string Forward(string value, int consumer, string? outputReset = null)
        {
            int birth = cycles.GetValueOrDefault(value);
            if (readyByValue.TryGetValue(value, out int readyCycle) && consumer < readyCycle)
                throw new InvalidDataException("A physical operand is used before its scheduled result is ready.");
            if (birth > consumer) throw new InvalidDataException("An operand is used before its scheduled definition.");
            if (constantsById.ContainsKey(value)) birth = outputReset is null ? consumer : 0;
            string signal = value;
            for (int edge = birth; edge < consumer; edge++)
            {
                HwBitVectorType type = types[value];
                string bits = edge == consumer - 1 && outputReset is not null ? outputReset : new string('0', type.Width);
                if (!dedicatedForwarding && paths.TryGetValue((value, edge, bits), out string? prior)) { signal = prior; continue; }
                if (registers.Count >= 4096) throw new InvalidDataException("Forwarding register budget exceeded.");
                HwResetContract reset = clock.Reset! with { Value = bits };
                string id = FormattableString.Invariant($"stage{edge}_r{registers.Count}");
                while (!names.Add(id)) id += "_";
                HwRegisterNode reg = new HwRegisterNode(id, type, clock.ClockPort, signal, clock.EnablePort, reset,
                    ops.GetValueOrDefault(value)?.Origin ?? module.Origin, HwRegisterEnablePolicy.ResetDominatesHold);
                registers.Add(new(value, edge, reg));
                // Dedicated forwarding replicates a delay chain per operand/output use.
                // Both policies preserve the same sampled value, boundary and reset.
                if (!dedicatedForwarding) paths.Add((value, edge, bits), id);
                signal = id;
            }
            return signal;
        }

        // Bind physical representatives before constructing any forwarding paths.
        // HWIR node order is not a dependency order. Only certified, pure operations
        // with the same resource class, input signals and availability can coalesce.
        Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        string ResolveAlias(string value) => aliases.GetValueOrDefault(value, value);
        Dictionary<string, string?> resources = projection.Operations.ToDictionary(op => op.ResultValueId,
            op => assignments[op.OperationId].ResourceId, StringComparer.Ordinal);
        // Dedicated forwarding selects register replication only. Use the same
        // combinational implementation in both forwarding variants.
        List<HwOperationNode> representatives = new List<HwOperationNode>();
        foreach (HwOperationNode op in module.Nodes.OfType<HwOperationNode>())
        {
            token.ThrowIfCancellationRequested();
            if (!roots.Contains(op.Id) || op.Faults != HwFaultSemantics.None) continue;
            HwOperationNode? prior = representatives.Find(other =>
                cycles[other.Id] == cycles[op.Id] && readyByValue[other.Id] == readyByValue[op.Id] &&
                resources[other.Id] == resources[op.Id] && other.Opcode == op.Opcode &&
                other.ResultType == op.ResultType && other.Overflow == op.Overflow &&
                other.Operands.SequenceEqual(op.Operands, StringComparer.Ordinal));
            if (prior is null) representatives.Add(op);
            else aliases.Add(op.Id, prior.Id);
        }
        ImmutableDictionary<string, FunctionalUnitReservation>.Builder physicalReservations = reservations.ToBuilder();
        foreach ((string? alias, string? representative) in aliases)
            physicalReservations[operationByValue[alias]] = reservations[operationByValue[representative]];
        ImmutableArray<HwOperationNode>.Builder rewritten = ImmutableArray.CreateBuilder<HwOperationNode>();
        ImmutableArray<HwRomReadNode>.Builder romReads = ImmutableArray.CreateBuilder<HwRomReadNode>();
        foreach (HwOperationNode op in module.Nodes.OfType<HwOperationNode>())
        {
            token.ThrowIfCancellationRequested();
            if (aliases.ContainsKey(op.Id)) continue;
            rewritten.Add(op with
            {
                Operands = op.Operands.Select(v => Forward(ResolveAlias(v), cycles[op.Id])).ToImmutableArray()
            });
        }
        foreach (HwRomReadNode rom in module.Nodes.OfType<HwRomReadNode>())
        {
            token.ThrowIfCancellationRequested();
            romReads.Add(rom with { Address = Forward(ResolveAlias(rom.Address), cycles[rom.Id]) });
        }
        ImmutableArray<HwMuxNode> muxes = module.Nodes.OfType<HwMuxNode>().Select(mux => mux with
        {
            Condition = Forward(ResolveAlias(mux.Condition), cycles[mux.Id]),
            WhenTrue = Forward(ResolveAlias(mux.WhenTrue), cycles[mux.Id]),
            WhenFalse = Forward(ResolveAlias(mux.WhenFalse), cycles[mux.Id])
        }).ToImmutableArray();
        ImmutableArray<HwOutputDriveNode> outputs = drives.Select(drive => drive with
        {
            Value = Forward(ResolveAlias(drive.Value), latency, outputResets is null ? clock.Reset!.Value : outputResets[drive.OutputPort])
        }).ToImmutableArray();
        return new(certificate.ProblemDigest, latency, rewritten.ToImmutable(), constants,
            registers.ToImmutable(), outputs[0], cycles.ToImmutableDictionary(StringComparer.Ordinal))
        {
            // A certified issue can disappear through CSE. Report its representative's
            // instance rather than the unused slot in the pre-lowering certificate.
            Reservations = physicalReservations.ToImmutable(),
            PhysicalAliases = aliases.ToImmutableDictionary(StringComparer.Ordinal),
            Outputs = outputs,
            Multiplexers = muxes,
            RomReads = romReads.ToImmutable()
        };
    }
    private static HwValidationResult Refuse(string reason) =>
        new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, reason)]);

    private static HwPortContract[] BoundaryPorts(HwModule module, HwSequentialClockIntent clock) =>
        [new(clock.ClockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock),
         new(clock.Reset!.Signal, HwPortDirection.Input, new(1), HwSignalKind.Reset),
         new(clock.EnablePort!, HwPortDirection.Input, new(1)), .. module.Ports];

    private static HwPortContract[] WithValidPorts(HwPortContract[] ports) =>
        [.. ports, new(HwClockedProfiles.ValidInput, HwPortDirection.Input, new(1)),
         new(HwClockedProfiles.ValidOutput, HwPortDirection.Output, new(1))];

    private static IEnumerable<HwNode> ValidChain(int latency, HwSequentialClockIntent clock,
        HwSourceOrigin? origin, HashSet<string> reserved)
    {
        string Fresh(string id)
        {
            while (!reserved.Add(id)) id += "_";
            return id;
        }

        string signal = HwClockedProfiles.ValidInput;
        for (int i = 0; i < latency; i++)
        {
            string next = Fresh(FormattableString.Invariant($"stage{i}_valid"));
            yield return new HwRegisterNode(next, new(1), clock.ClockPort, signal, clock.EnablePort,
                clock.Reset! with { Value = "0" }, origin, HwRegisterEnablePolicy.ResetDominatesHold);
            signal = next;
        }
        yield return new HwOutputDriveNode(Fresh("pipeline_valid_drive"), HwClockedProfiles.ValidOutput,
            signal, origin);
    }

    public static HwValidationResult Emit(FixedPipelinePlan plan, HwDesign design,
        HwSequentialClockIntent clock, string semanticId, bool singleStage, CancellationToken cancellationToken)
    {
        if (singleStage && plan.LatencyCycles != 1)
            return Refuse("The current clocked HWIR profile admits one registered stage only.");
        HwModule module = design.Modules.Single();
        HwResetContract reset = clock.Reset!;
        HwPortContract[] ports = BoundaryPorts(module, clock);
        HwNode[] nodes = [.. plan.Constants, .. plan.Operations, .. plan.RomReads, .. plan.Multiplexers,
            .. plan.Registers.Select(r => r.Register), .. plan.Outputs];
        if (!singleStage)
        {
            HashSet<string> names = ports.Select(p => p.Name).Concat(nodes.Select(n => n.Id)).ToHashSet(StringComparer.Ordinal);
            if (!names.Add(HwClockedProfiles.ValidInput) || !names.Add(HwClockedProfiles.ValidOutput))
                return Refuse("The schedule collides with reserved pipeline valid ports.");
            ports = WithValidPorts(ports);
            nodes = [.. nodes, .. ValidChain(plan.LatencyCycles, clock, module.Origin, names)];
        }
        HwHardwareContract contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, ports,
            new(plan.LatencyCycles, 1, clock.ClockPort), singleStage ? reset : reset with { Value = "" });
        HwModule stage = new HwModule(clock.ModuleId, clock.ModuleId, ports, nodes, [], contract, module.Origin,
            ClockDomains: [new(clock.ClockPort, clock.Edge, reset.Signal)]);
        HwDesign candidate = new HwDesign("hwir/v0.1", stage.Id, [stage],
            design.Toolchain with { HardwareLanguageProfile = singleStage ? "hwp-clocked-sync-enable-v1" : HwClockedProfiles.FixedPipeline }, []);
        return new FailClosedHardwareIrValidator().Validate(candidate, cancellationToken);
    }

}

