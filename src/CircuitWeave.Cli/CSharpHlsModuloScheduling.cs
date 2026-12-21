using CircuitWeave.Verification.Scheduling;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed class ModuloSearchExhaustedException(int attempts, int maximumStartCycle, ModuloScheduleOutcome outcome, int resourceMinimumII)
    : InvalidOperationException(outcome switch
    {
        ModuloScheduleOutcome.ResourceBound => "Resource demand exceeds the requested initiation interval.",
        ModuloScheduleOutcome.RecurrenceBound => "Loop recurrence exceeds the requested initiation interval.",
        ModuloScheduleOutcome.TimingBound => "An operation exceeds the clock period even in isolation.",
        _ => "Bounded modulo search exhausted without a certificate."
    })
{
    public ModuloSearchExhaustedException(int attempts, int maximumStartCycle)
        : this(attempts, maximumStartCycle, ModuloScheduleOutcome.SearchExhausted, 1) { }

    public int Attempts { get; } = attempts;
    public int MaximumStartCycle { get; } = maximumStartCycle;
    public ModuloScheduleOutcome Outcome { get; } = outcome;
    public int ResourceMinimumII { get; } = resourceMinimumII;
    /// <summary>Null denotes a recurrence with no finite feasible II.</summary>
    public long? RecurrenceMinimumII { get; init; }
}

public static partial class CSharpHlsScheduling
{
    public static CSharpHlsScheduleV1 ScheduleModulo(ScheduleProblemInput problem, int maximumStartCycle = 256,
        int searchBudget = 20_000, CancellationToken cancellationToken = default)
    {
        ModuloScheduleResult result = ModuloScheduling.ScheduleModulo(problem, maximumStartCycle, searchBudget, cancellationToken);
        ScheduleCertificate certificate = result.Certificate ?? throw new ModuloSearchExhaustedException(result.Attempts, result.MaximumStartCycle, result.Outcome, result.ResourceMinimumII)
            { RecurrenceMinimumII = result.RecurrenceMinimumII };
        cancellationToken.ThrowIfCancellationRequested();
        return ProjectVerifiedSchedule(problem, certificate);
    }
}
