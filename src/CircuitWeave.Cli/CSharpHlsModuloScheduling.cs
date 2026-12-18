using CircuitWeave.Verification.Scheduling;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed class ModuloSearchExhaustedException(int attempts, int maximumStartCycle)
    : InvalidOperationException("Bounded modulo search exhausted without a certificate.")
{
    public int Attempts { get; } = attempts;
    public int MaximumStartCycle { get; } = maximumStartCycle;
}

public static partial class CSharpHlsScheduling
{
    public static CSharpHlsScheduleV1 ScheduleModulo(ScheduleProblemInput problem, int maximumStartCycle = 256,
        int searchBudget = 20_000, CancellationToken cancellationToken = default)
    {
        var result = ModuloScheduling.ScheduleModulo(problem, maximumStartCycle, searchBudget, cancellationToken);
        var certificate = result.Certificate ?? throw new ModuloSearchExhaustedException(result.Attempts, result.MaximumStartCycle);
        return CheckedSchedule(problem, certificate, cancellationToken);
    }
}