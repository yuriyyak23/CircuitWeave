using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

/// <summary>A structural plan, without timing admission. A boundary is the edge after its zero-based cycle.</summary>
public sealed record ScheduledRegisterV1(string SourceValue, int Boundary, HwRegisterNode Register);
public sealed record ScheduledDatapathV1(string ProblemDigest, int LatencyCycles,
    ImmutableArray<HwOperationNode> Operations, ImmutableArray<HwConstantNode> Constants,
    ImmutableArray<ScheduledRegisterV1> Registers, HwOutputDriveNode Output,
    ImmutableDictionary<string, int> OperationCycles)
{
    public ImmutableArray<HwRomReadNode> RomReads { get; init; } = [];
    public ImmutableArray<HwMuxNode> Multiplexers { get; init; } = [];
    public ImmutableArray<HwOutputDriveNode> Outputs { get; init; } = [Output];

    internal static ScheduledDatapathV1 Build(HwModule module, BehavioralScheduleProjectionV1 projection,
        ScheduleProblemInput problem, ScheduleCertificate certificate, HwSequentialClockIntent clock,
        HashSet<string> names, CancellationToken token, IReadOnlyDictionary<string,string>? outputResets = null)
    {
        FixedPipelinePlan plan = Orchestration.FixedPipelinePlan.Build(module, projection, problem, certificate, clock,
            names, token, outputResets);
        return new(plan.ProblemDigest, plan.LatencyCycles, plan.Operations, plan.Constants,
            [.. plan.Registers.Select(r => new ScheduledRegisterV1(r.SourceValue, r.Boundary, r.Register))],
            plan.Output, plan.OperationCycles)
        {
            RomReads = plan.RomReads, Multiplexers = plan.Multiplexers, Outputs = plan.Outputs
        };
    }
}
