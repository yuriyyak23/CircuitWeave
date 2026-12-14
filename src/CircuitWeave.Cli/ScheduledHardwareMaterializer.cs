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

        ArgumentNullException.ThrowIfNull(frontend);
        ArgumentNullException.ThrowIfNull(certificate);
        if (clock is not { Edge: HwClockEdge.Rising, StallPort: null, EnablePort: { } enable,
                Reset: { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } reset } ||
            string.IsNullOrWhiteSpace(clock.ModuleId) || string.IsNullOrWhiteSpace(semanticId))
            return Refuse("A single rising clock, synchronous reset, enable and explicit semantic ID are required.");

        // Resolve once. Never trust a caller-supplied stage list, projected graph or hardware candidate.
        var source = frontend.ProjectStraightLineSchedule(request, binding, cancellationToken);
        if (source.Candidate is not { Modules: [var module] } design ||
            module.Contract is not { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None } ||
            module.Origin is null || module.Instances.Count != 0 ||
            module.Nodes.OfType<HwOutputDriveNode>().ToArray() is not [var drive] ||
            module.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray() is not [var output])
            return Refuse(source.Refusal ?? "Expected one pure scalar result.");
        var built = ScheduleProblemBuilder.BuildStraightLinePure(source.Projection, clock.ClockPort,
            periodPicoseconds, timing, resources);
        if (built.Problem is not { } problem) return Refuse(built.Refusal ?? "Missing schedule problem.");
        var check = ScheduleCertificateVerifier.Verify(problem, certificate);
        if (!check.Feasible) return Refuse(check.Refusal ?? "Schedule verification failed.");
        if (certificate.Assignments.Any(a => a.StartCycle != 0) ||
            problem.Operations.Any(op => op.ResultLatencyCycles != 0 || op.RequiredResourceId is null ||
                op.ResourceOccupancyCycles != 1) || problem.Resources.Any(r => r.IssueIntervalCycles != 1))
            return Refuse("Single-stage materialization requires combinational operations at cycle zero and II=1.");

        var names = module.Ports.Select(p => p.Name).Concat(module.Nodes.Select(n => n.Id))
            .ToHashSet(StringComparer.Ordinal);
        if (new[] { clock.ClockPort, reset.Signal, enable }.Any(id => string.IsNullOrWhiteSpace(id) || !names.Add(id)) ||
            reset.Value?.Length != output.Type.Width || reset.Value.Any(bit => bit is not ('0' or '1')))
            return Refuse("Control names must be distinct and reset bits must match the result.");
        string register = "stage0_result";
        while (!names.Add(register)) register += "_";
        HwPortContract[] ports = [new(clock.ClockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock),
            new(reset.Signal, HwPortDirection.Input, new(1), HwSignalKind.Reset),
            new(enable, HwPortDirection.Input, new(1)), .. module.Ports];
        HwNode[] nodes = [.. module.Nodes.Where(n => n is not HwOutputDriveNode),
            new HwRegisterNode(register, output.Type, clock.ClockPort, drive.Value, enable, reset,
                drive.Origin ?? module.Origin, HwRegisterEnablePolicy.ResetDominatesHold),
            drive with { Value = register }];
        var contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, ports,
            new(1, 1, clock.ClockPort), reset);
        var stage = new HwModule(clock.ModuleId, clock.ModuleId, ports, nodes, [], contract, module.Origin,
            ClockDomains: [new(clock.ClockPort, clock.Edge, reset.Signal)]);
        var candidate = new HwDesign("hwir/v0.1", stage.Id, [stage],
            design.Toolchain with { HardwareLanguageProfile = "hwp-clocked-sync-enable-v1" }, []);
        return new FailClosedHardwareIrValidator().Validate(candidate, cancellationToken);
    }
}
