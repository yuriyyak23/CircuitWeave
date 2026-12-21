using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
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
        FixedPipelinePlan physical = new Orchestration.FixedPipelinePlan(plan.ProblemDigest, plan.LatencyCycles,
            plan.Operations, plan.Constants,
            [.. plan.Registers.Select(r => new Orchestration.PipelineRegister(r.SourceValue, r.Boundary, r.Register))],
            plan.Output, plan.OperationCycles)
        {
            RomReads = plan.RomReads, Multiplexers = plan.Multiplexers, Outputs = plan.Outputs
        };
        return Orchestration.FixedPipelinePlan.Emit(physical, design, clock, semanticId, singleStage, cancellationToken);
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
        BehavioralScheduleProjectionResult source = frontend.ProjectStraightLineSchedule(request, binding, cancellationToken);
        if (source.Candidate is not { Modules: [var module] } design ||
            module.Contract is not { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None } ||
            module.Origin is null || module.Instances.Count != 0 || source.Projection is null)
            throw new InvalidDataException(source.Refusal ?? "Expected a projected pure combinational design.");
        ScheduleProblemBuildResult built = ScheduleProblemBuilder.BuildStraightLinePure(source.Projection, clock.ClockPort,
            periodPicoseconds, timing, resources);
        if (built.Problem is not { } problem) throw new InvalidDataException(built.Refusal ?? "Missing schedule problem.");
        HashSet<string> names = module.Ports.Select(p => p.Name).Concat(module.Nodes.Select(n => n.Id))
            .ToHashSet(StringComparer.Ordinal);
        if (new[] { clock.ClockPort, reset.Signal, enable }.Any(id => string.IsNullOrWhiteSpace(id) || !names.Add(id)))
            throw new InvalidDataException("Control names must be distinct.");
        scalarDesign = design;
        return ScheduledDatapathV1.Build(module, source.Projection!, problem, certificate, clock, names, cancellationToken);
    }
}

