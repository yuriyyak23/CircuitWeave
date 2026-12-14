using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

/// <summary>One combinational stage followed by an enabled output register. No implicit retiming.</summary>
public static class ScheduledHardwareMaterializer
{
    public static HwValidationResult MaterializeSingleStage(this BoundedRoslynHardwareFrontend frontend,
        HardwareSourceRequest request, HardwareBindingEntry binding, HwSequentialClockIntent clock,
        string semanticId, long periodPicoseconds, IReadOnlyList<ScheduleOperationTimingBinding> timing,
        IReadOnlyList<ScheduleResourceCapacity> resources, ScheduleCertificate certificate,
        CancellationToken cancellationToken = default)
    {
        static HwValidationResult Refuse(string reason) =>
            new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, reason)]);

        ScheduledDatapathV1 plan;
        HwDesign design;
        try
        {
            plan = PlanDatapath(frontend, request, binding, clock, semanticId, periodPicoseconds, timing,
                resources, certificate, out design, cancellationToken);
        }
        catch (InvalidDataException ex) { return Refuse(ex.Message); }
        if (plan.LatencyCycles != 1)
            return Refuse("The current clocked HWIR profile admits one registered stage only.");
        var module = design.Modules.Single();
        var reset = clock.Reset!;
        HwPortContract[] ports = [new(clock.ClockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock),
            new(reset.Signal, HwPortDirection.Input, new(1), HwSignalKind.Reset),
            new(clock.EnablePort!, HwPortDirection.Input, new(1)), .. module.Ports];
        HwNode[] nodes = [.. plan.Constants, .. plan.Operations, .. plan.Registers.Select(r => r.Register), plan.Output];
        var contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, ports,
            new(1, 1, clock.ClockPort), reset);
        var stage = new HwModule(clock.ModuleId, clock.ModuleId, ports, nodes, [], contract, module.Origin,
            ClockDomains: [new(clock.ClockPort, clock.Edge, reset.Signal)]);
        var candidate = new HwDesign("hwir/v0.1", stage.Id, [stage],
            design.Toolchain with { HardwareLanguageProfile = "hwp-clocked-sync-enable-v1" }, []);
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
