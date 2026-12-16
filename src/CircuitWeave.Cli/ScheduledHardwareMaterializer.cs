using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

/// <summary>Materializes checked schedule assignments as a fixed enabled register pipeline.</summary>
public static class ScheduledHardwareMaterializer
{
    public static HwValidationResult MaterializeSingleStage(this BoundedRoslynHardwareFrontend frontend,
        HardwareSourceRequest request, HardwareBindingEntry binding, HwSequentialClockIntent clock,
        string semanticId, long periodPicoseconds, IReadOnlyList<ScheduleOperationTimingBinding> timing,
        IReadOnlyList<ScheduleResourceCapacity> resources, ScheduleCertificate certificate,
        CancellationToken cancellationToken = default) =>
        Materialize(frontend, request, binding, clock, semanticId, periodPicoseconds, timing,
            resources, certificate, singleStage: true, cancellationToken);

    public static HwValidationResult MaterializePipeline(this BoundedRoslynHardwareFrontend frontend,
        HardwareSourceRequest request, HardwareBindingEntry binding, HwSequentialClockIntent clock,
        string semanticId, long periodPicoseconds, IReadOnlyList<ScheduleOperationTimingBinding> timing,
        IReadOnlyList<ScheduleResourceCapacity> resources, ScheduleCertificate certificate,
        CancellationToken cancellationToken = default) =>
        Materialize(frontend, request, binding, clock, semanticId, periodPicoseconds, timing,
            resources, certificate, singleStage: false, cancellationToken);

    private static HwValidationResult Materialize(BoundedRoslynHardwareFrontend frontend,
        HardwareSourceRequest request, HardwareBindingEntry binding, HwSequentialClockIntent clock,
        string semanticId, long periodPicoseconds, IReadOnlyList<ScheduleOperationTimingBinding> timing,
        IReadOnlyList<ScheduleResourceCapacity> resources, ScheduleCertificate certificate,
        bool singleStage, CancellationToken cancellationToken)
    {
        ScheduledDatapathV1 plan;
        HwDesign design;
        try
        {
            plan = PlanDatapath(frontend, request, binding, clock, semanticId, periodPicoseconds, timing,
                resources, certificate, out design, cancellationToken);
        }
        catch (InvalidDataException ex) { return Refuse(ex.Message); }
        return Emit(plan, design, clock, semanticId, singleStage, cancellationToken);
    }

    private static HwValidationResult Refuse(string reason) =>
        new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, reason)]);

    internal static HwValidationResult Emit(ScheduledDatapathV1 plan, HwDesign design,
        HwSequentialClockIntent clock, string semanticId, bool singleStage, CancellationToken cancellationToken)
    {
        if (singleStage && plan.LatencyCycles != 1)
            return Refuse("The current clocked HWIR profile admits one registered stage only.");
        var module = design.Modules.Single();
        var reset = clock.Reset!;
        HwPortContract[] ports = [new(clock.ClockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock),
            new(reset.Signal, HwPortDirection.Input, new(1), HwSignalKind.Reset),
            new(clock.EnablePort!, HwPortDirection.Input, new(1)), .. module.Ports];
        HwNode[] nodes = [.. plan.Constants, .. plan.Operations, .. plan.RomReads, .. plan.Multiplexers,
            .. plan.Registers.Select(r => r.Register), .. plan.Outputs];
        if (!singleStage)
        {
            var names = ports.Select(p => p.Name).Concat(nodes.Select(n => n.Id)).ToHashSet(StringComparer.Ordinal);
            if (!names.Add(HwClockedProfiles.ValidInput) || !names.Add(HwClockedProfiles.ValidOutput))
                return Refuse("The schedule collides with reserved pipeline valid ports.");
            ports = [.. ports, new(HwClockedProfiles.ValidInput, HwPortDirection.Input, new(1)),
                new(HwClockedProfiles.ValidOutput, HwPortDirection.Output, new(1))];
            var validNodes = new List<HwNode>();
            string signal = HwClockedProfiles.ValidInput;
            string Fresh(string id)
            {
                while (!names.Add(id)) id += "_";
                return id;
            }
            for (int i = 0; i < plan.LatencyCycles; i++)
            {
                string next = Fresh(FormattableString.Invariant($"stage{i}_valid"));
                validNodes.Add(new HwRegisterNode(next, new(1), clock.ClockPort, signal, clock.EnablePort,
                    reset with { Value = "0" }, module.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
                signal = next;
            }
            validNodes.Add(new HwOutputDriveNode(Fresh("pipeline_valid_drive"), HwClockedProfiles.ValidOutput,
                signal, module.Origin));
            nodes = [.. nodes, .. validNodes];
        }
        var contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, ports,
            new(plan.LatencyCycles, 1, clock.ClockPort), singleStage ? reset : reset with { Value = "" });
        var stage = new HwModule(clock.ModuleId, clock.ModuleId, ports, nodes, [], contract, module.Origin,
            ClockDomains: [new(clock.ClockPort, clock.Edge, reset.Signal)]);
        var candidate = new HwDesign("hwir/v0.1", stage.Id, [stage],
            design.Toolchain with { HardwareLanguageProfile = singleStage ? "hwp-clocked-sync-enable-v1" : HwClockedProfiles.FixedPipeline }, []);
        return new FailClosedHardwareIrValidator().Validate(candidate, cancellationToken);
    }

    /// <summary>Plan register forwarding for a bounded fixed pipeline. Multi-stage plans carry no admission.</summary>
    public static ScheduledDatapathV1 PlanDatapath(this BoundedRoslynHardwareFrontend frontend,
        HardwareSourceRequest request, HardwareBindingEntry binding, HwSequentialClockIntent clock,
        string semanticId, long periodPicoseconds, IReadOnlyList<ScheduleOperationTimingBinding> timing,
        IReadOnlyList<ScheduleResourceCapacity> resources, ScheduleCertificate certificate,
        out HwDesign scalarDesign, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frontend);
        ArgumentNullException.ThrowIfNull(certificate);
        if (clock is not { Edge: HwClockEdge.Rising, StallPort: null, EnablePort: { } enable,
                Reset: { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } reset } ||
            string.IsNullOrWhiteSpace(clock.ModuleId) || string.IsNullOrWhiteSpace(semanticId))
            throw new InvalidDataException("A single rising clock, synchronous reset, enable and explicit semantic ID are required.");

        // Resolve once. Never trust a caller-supplied stage list, projected graph or hardware candidate.
        var source = frontend.ProjectStraightLineSchedule(request, binding, cancellationToken);
        if (source.Candidate is not { Modules: [var module] } design ||
            module.Contract is not { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None } ||
            module.Origin is null || module.Instances.Count != 0 ||
            module.Nodes.OfType<HwOutputDriveNode>().ToArray() is not [_] ||
            module.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray() is not [var output])
            throw new InvalidDataException(source.Refusal ?? "Expected one pure scalar result.");
        var built = ScheduleProblemBuilder.BuildStraightLinePure(source.Projection, clock.ClockPort,
            periodPicoseconds, timing, resources);
        if (built.Problem is not { } problem) throw new InvalidDataException(built.Refusal ?? "Missing schedule problem.");
        var names = module.Ports.Select(p => p.Name).Concat(module.Nodes.Select(n => n.Id))
            .ToHashSet(StringComparer.Ordinal);
        if (new[] { clock.ClockPort, reset.Signal, enable }.Any(id => string.IsNullOrWhiteSpace(id) || !names.Add(id)) ||
            reset.Value?.Length != output.Type.Width || reset.Value.Any(bit => bit is not ('0' or '1')))
            throw new InvalidDataException("Control names must be distinct and reset bits must match the result.");
        scalarDesign = design;
        return ScheduledDatapathV1.Build(module, source.Projection!, problem, certificate, clock, names, cancellationToken);
    }
}
