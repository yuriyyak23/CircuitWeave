using System.Collections.Immutable;

namespace CircuitWeave.Verification.Scheduling;

/// <summary>Bounded STA schedule contract for the pinned 8080 memory transition.</summary>
public sealed record StaScheduleV1(ScheduleProblemInput Problem,
    ScheduleCertificate Certificate, IReadOnlyList<ScheduleResourceCalendarEntry> Calendar,
    int CompletionCycle)
{
    public const int ExpectedCompletionCycle = 13;
    public const string ReadResource = "sta.memory.read";
    public const string WriteResource = "sta.memory.write";
    public const string ArithmeticResource = "sta.alu";

    public static StaScheduleV1 Create(ScheduleBirIntent birIntent)
    {
        ArgumentNullException.ThrowIfNull(birIntent);
        ScheduleProblemInput problem = BuildProblem(birIntent);
        ImmutableArray<ScheduleAssignment> assignments =
        [
            new("sta.read-low", 0, ReadResource, 0),
            new("sta.read-high", 1, ReadResource, 0),
            new("sta.form-address", 2, ArithmeticResource, 0),
            new("sta.write-accumulator", 3, WriteResource, 0),
            new("sta.next-pc", 4, ArithmeticResource, 0),
            new("sta.retire", ExpectedCompletionCycle, null, null)
        ];
        ScheduleCertificate certificate = new(problem.ComputeDigest(), assignments)
        {
            BirIntentDigest = birIntent.ComputeDigest()
        };
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate);
        if (!check.Feasible)
            throw new InvalidDataException(check.Refusal ?? "STA schedule certificate is infeasible.");
        IReadOnlyList<ScheduleResourceCalendarEntry> calendar =
            ScheduleCertificateVerifier.CreateResourceCalendar(problem, certificate);
        return new(problem, certificate, calendar, ExpectedCompletionCycle);
    }

    public static ScheduleCertificateCheck Verify(StaScheduleV1? schedule)
    {
        if (schedule is null)
            return new(false, "STA schedule is null.");
        ScheduleCertificateCheck generic = ScheduleCertificateVerifier.Verify(schedule.Problem, schedule.Certificate);
        if (!generic.Feasible)
            return generic;
        if (schedule.CompletionCycle != ExpectedCompletionCycle ||
            schedule.Certificate.Assignments.Length != 6 ||
            schedule.Certificate.Assignments.Single(a => a.OperationId == "sta.retire").StartCycle != ExpectedCompletionCycle)
            return new(false, "STA schedule must retire exactly at cycle 13.");
        if (schedule.Certificate.Assignments.Count(a => a.ResourceId == ReadResource) != 2 ||
            schedule.Certificate.Assignments.Count(a => a.ResourceId == WriteResource) != 1)
            return new(false, "STA schedule must contain two reads and one write reservation.");
        return new(true, null);
    }

    private static ScheduleProblemInput BuildProblem(ScheduleBirIntent intent)
    {
        ScheduleOperationProfile[] operations =
        [
            new("sta.read-low", 1, 100, true, ReadResource, 1),
            new("sta.read-high", 1, 100, true, ReadResource, 1),
            new("sta.form-address", 1, 100, true, ArithmeticResource, 1),
            new("sta.write-accumulator", 1, 100, true, WriteResource, 1),
            new("sta.next-pc", 1, 100, true, ArithmeticResource, 1),
            new("sta.retire", 0, 0, true, null, 0)
        ];
        ScheduleDependence[] dependences =
        [
            new("sta.read-low", "sta.read-high", 1, 0, ScheduleDependenceKind.EffectOrder),
            new("sta.read-high", "sta.form-address", 1, 0, ScheduleDependenceKind.Value),
            new("sta.form-address", "sta.write-accumulator", 1, 0, ScheduleDependenceKind.Value),
            new("sta.write-accumulator", "sta.next-pc", 1, 0, ScheduleDependenceKind.EffectOrder),
            new("sta.next-pc", "sta.retire", 9, 0, ScheduleDependenceKind.Control)
        ];
        ScheduleResourceCapacity[] resources =
        [
            new(ReadResource, 1, 1),
            new(WriteResource, 1, 1),
            new(ArithmeticResource, 1, 1)
        ];
        return new ScheduleProblemInput("sta", 1000, null,
            operations.ToImmutableArray(), dependences.ToImmutableArray(), resources.ToImmutableArray())
        {
            BirIntent = intent,
            MemoryPorts =
            [
                new(ReadResource, 1, 1, 1, 1, true),
                new(WriteResource, 1, 1, 1, 1, true)
            ]
        };
    }
}
