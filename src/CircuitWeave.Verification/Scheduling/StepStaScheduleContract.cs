using System.Collections.Immutable;

namespace CircuitWeave.Verification.Scheduling;

/// <summary>Static schedule contract joining ProcessOp opcode fetch with the pinned STA transition.</summary>
public sealed record StepStaScheduleV1(ScheduleProblemInput Problem, ScheduleCertificate Certificate,
    IReadOnlyList<ScheduleResourceCalendarEntry> Calendar, int RetirementCycle)
{
    public const int ExpectedRetirementCycle = 13;

    public static StepStaScheduleV1 Create(ScheduleBirIntent birIntent)
    {
        ArgumentNullException.ThrowIfNull(birIntent);
        ScheduleOperationProfile[] operations =
        [
            new("step.fetch-opcode", 1, 100, true, StaScheduleV1.ReadResource, 1),
            new("sta.read-low", 1, 100, true, StaScheduleV1.ReadResource, 1),
            new("sta.read-high", 1, 100, true, StaScheduleV1.ReadResource, 1),
            new("sta.form-address", 1, 100, true, StaScheduleV1.ArithmeticResource, 1),
            new("sta.write-accumulator", 1, 100, true, StaScheduleV1.WriteResource, 1),
            new("step.next-pc", 1, 100, true, StaScheduleV1.ArithmeticResource, 1),
            new("step.retire", 0, 0, true, null, 0)
        ];
        ScheduleDependence[] edges =
        [
            new("step.fetch-opcode", "sta.read-low", 1, 0, ScheduleDependenceKind.EffectOrder),
            new("sta.read-low", "sta.read-high", 1, 0, ScheduleDependenceKind.EffectOrder),
            new("sta.read-high", "sta.form-address", 1, 0, ScheduleDependenceKind.Value),
            new("sta.form-address", "sta.write-accumulator", 1, 0, ScheduleDependenceKind.Value),
            new("sta.write-accumulator", "step.next-pc", 1, 0, ScheduleDependenceKind.EffectOrder),
            new("step.next-pc", "step.retire", 8, 0, ScheduleDependenceKind.Control)
        ];
        ScheduleResourceCapacity[] resources =
        [
            new(StaScheduleV1.ReadResource, 1, 1),
            new(StaScheduleV1.WriteResource, 1, 1),
            new(StaScheduleV1.ArithmeticResource, 1, 1)
        ];
        ScheduleProblemInput problem = new("8080-step", 1000, null,
            operations.ToImmutableArray(), edges.ToImmutableArray(), resources.ToImmutableArray())
        {
            BirIntent = birIntent,
            MemoryPorts =
            [
                new(StaScheduleV1.ReadResource, 1, 1, 1, 1, true),
                new(StaScheduleV1.WriteResource, 1, 1, 1, 1, true)
            ]
        };
        ScheduleCertificate certificate = new(problem.ComputeDigest(),
            [
                new("step.fetch-opcode", 0, StaScheduleV1.ReadResource, 0),
                new("sta.read-low", 1, StaScheduleV1.ReadResource, 0),
                new("sta.read-high", 2, StaScheduleV1.ReadResource, 0),
                new("sta.form-address", 3, StaScheduleV1.ArithmeticResource, 0),
                new("sta.write-accumulator", 4, StaScheduleV1.WriteResource, 0),
                new("step.next-pc", 5, StaScheduleV1.ArithmeticResource, 0),
                new("step.retire", ExpectedRetirementCycle, null, null)
            ])
        { BirIntentDigest = birIntent.ComputeDigest() };
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate);
        if (!check.Feasible)
            throw new InvalidDataException(check.Refusal ?? "Step/STA schedule certificate is infeasible.");
        return new(problem, certificate,
            ScheduleCertificateVerifier.CreateResourceCalendar(problem, certificate), ExpectedRetirementCycle);
    }
}
