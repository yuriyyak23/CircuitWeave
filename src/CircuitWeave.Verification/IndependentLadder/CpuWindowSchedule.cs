using System.Collections.Immutable;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>One normal dispatcher timeline in enabled clock edges, including cross-instruction reservations.</summary>
public sealed record CpuWindowSchedule(ScheduleProblemInput Problem, ScheduleCertificate Certificate,
    ImmutableArray<int> Gaps, int EnabledEdges, ImmutableArray<ScheduleResourceCalendarEntry> Reservations)
{
    /// <summary>First NOP retirement slot after fetch and the reserved PC update.</summary>
    public static int NopRetirementCycle(StepStaScheduleV1 entry)
    {
        var memory = entry.Problem.MemoryPorts.Single();
        int interval = entry.Problem.Resources.Single(row => row.Id == memory.ResourceId).IssueIntervalCycles;
        int? latency = entry.Problem.Operations.Single(op => op.Id == "step.next-pc").ResultLatencyCycles;
        if (latency is not (1 or 2))
            throw new VerificationRefusal("HWV1042", "NOP requires a one- or two-cycle PC result.");
        return Math.Max(interval, checked(memory.ReadLatencyCycles + 1 + latency.Value));
    }

    /// <summary>First enabled edge on which both architectural results are ready.</summary>
    public static int CmaRetirementCycle(StepStaScheduleV1 entry, ScheduleOperationProfile complement)
    {
        if (complement.ResultLatencyCycles is not (1 or 2))
            throw new VerificationRefusal("HWV1042", "CMA requires a one- or two-cycle complement result.");
        int fetchReady = checked(entry.Problem.MemoryPorts.Single().ReadLatencyCycles + 1);
        return Math.Max(NopRetirementCycle(entry), checked(fetchReady + complement.ResultLatencyCycles.Value));
    }

    internal static CpuWindowSchedule Compose(CpuWindowPlan plan, ImmutableArray<int> gaps, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var entry = plan.Schedules[0]!;
        var target = entry.Problem;
        var memory = target.MemoryPorts.Single();
        int interval = target.Resources.Single(r => r.Id == memory.ResourceId).IssueIntervalCycles;
        int nopRetire = NopRetirementCycle(entry);
        bool earlyOperandAddress = plan.UsesEarlyOperandAddress();
        var operations = ImmutableArray.CreateBuilder<ScheduleOperationProfile>();
        var dependencies = ImmutableArray.CreateBuilder<ScheduleDependence>();
        var placements = ImmutableArray.CreateBuilder<ScheduleAssignment>();
        int start = 0;
        string? previousCommit = null, previousWrite = null;

        for (int i = 0; i < plan.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string prefix = FormattableString.Invariant($"i{i}.");
            string fetch = prefix + "step.fetch-opcode";
            string pc = prefix + "step.next-pc";
            string retire = prefix + "step.retire";
            var frame = plan.Frames[i];
            var schedule = plan.Schedules[i];
            int retireCycle = schedule?.RetirementCycle ?? nopRetire;
            if (previousCommit is not null)
            {
                dependencies.Add(new(previousCommit, fetch, 1, 0, ScheduleDependenceKind.Control));
                if (earlyOperandAddress)
                    dependencies.Add(new(previousCommit, prefix + "sta.low-address", 1, 0, ScheduleDependenceKind.Control));
            }
            // Even a write to an unchanged byte precedes every following version's
            // first read, including a fetch from a just-modified code address.
            if (previousWrite is not null)
                dependencies.Add(new(previousWrite, fetch, 1, 0, ScheduleDependenceKind.EffectOrder));

            if (schedule is not null)
            {
                if (schedule.Problem.BirIntent?.TypedBodyDigest != frame.CanonicalBirSha256 ||
                    schedule.Problem.ComputeDigest(token) != schedule.Certificate.ProblemDigest ||
                    !schedule.CheckMemoryCalendar(schedule.Problem.BirIntent, memory, interval, 0,
                        memory.ReadLatencyCycles + 1).Feasible)
                    throw new VerificationRefusal("HWV1042", $"Frame {i} has a substituted body or STA certificate.");
                foreach (var op in schedule.Problem.Operations)
                    operations.Add(op with { Id = prefix + op.Id });
                foreach (var edge in schedule.Problem.Dependences)
                    dependencies.Add(edge with { ProducerId = prefix + edge.ProducerId, ConsumerId = prefix + edge.ConsumerId });
                foreach (var assignment in schedule.Certificate.Assignments)
                    placements.Add(assignment with
                    {
                        OperationId = prefix + assignment.OperationId,
                        StartCycle = checked(start + assignment.StartCycle)
                    });
                if (plan.OperandAddress is { } operand)
                {
                    int latency = operand.ResultLatencyCycles!.Value;
                    var slots = schedule.Certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
                    string lowAddress = prefix + "sta.low-address";
                    string highAddress = prefix + "sta.high-address";
                    string lowRead = prefix + "sta.read-low";
                    string highRead = prefix + "sta.read-high";
                    operations.Add(operand with { Id = lowAddress });
                    operations.Add(operand with { Id = highAddress });
                    placements.Add(new(lowAddress, checked(start + slots["sta.read-low"].StartCycle - latency),
                        operand.RequiredResourceId, 0));
                    placements.Add(new(highAddress, checked(start + slots["sta.read-high"].StartCycle - latency),
                        operand.RequiredResourceId, 0));
                    if (earlyOperandAddress)
                    {
                        // PC+1 is pure and can issue on the opcode response edge.
                        // The high issue coincides with the low response, and the
                        // low read still completes before the high request.
                        int reservation = Math.Max(operand.ResourceOccupancyCycles,
                            target.Resources.Single(row => row.Id == operand.RequiredResourceId).IssueIntervalCycles);
                        int fetchLatency = target.Operations.Single(op => op.Id == "step.fetch-opcode").ResultLatencyCycles!.Value;
                        dependencies.Add(new(fetch, highAddress, fetchLatency, 0, ScheduleDependenceKind.Control));
                        dependencies.Add(new(lowAddress, highAddress, reservation, 0, ScheduleDependenceKind.Control));
                    }
                    else
                    {
                        dependencies.Add(new(fetch, lowAddress,
                            target.Operations.Single(op => op.Id == "step.fetch-opcode").ResultLatencyCycles!.Value,
                            0, ScheduleDependenceKind.Control));
                        dependencies.Add(new(lowRead, highAddress,
                            target.Operations.Single(op => op.Id == "sta.read-low").ResultLatencyCycles!.Value,
                            0, ScheduleDependenceKind.Control));
                    }
                    dependencies.Add(new(lowAddress, lowRead, latency, 0, ScheduleDependenceKind.Value));
                    dependencies.Add(new(highAddress, highRead, latency, 0, ScheduleDependenceKind.Value));
                }
                previousWrite = prefix + "sta.write-accumulator";
            }
            else
            {
                // Fetch-only dispatch shares the PC incrementer. CMA also reserves a complement lane.
                var read = target.Operations.Single(op => op.Id == "step.fetch-opcode");
                var increment = target.Operations.Single(op => op.Id == "step.next-pc");
                var commit = target.Operations.Single(op => op.Id == "step.retire");
                operations.Add(read with { Id = fetch });
                operations.Add(increment with { Id = pc });
                operations.Add(commit with { Id = retire });
                dependencies.Add(new(fetch, pc, memory.ReadLatencyCycles + 1, 0, ScheduleDependenceKind.Control));
                int latency = increment.ResultLatencyCycles!.Value;
                if (frame.IsCma() && plan.CmaComplement is { } complement)
                {
                    retireCycle = CmaRetirementCycle(entry, complement);
                    string complementId = prefix + complement.Id;
                    int complementLatency = complement.ResultLatencyCycles!.Value;
                    operations.Add(complement with { Id = complementId });
                    dependencies.Add(new(fetch, complementId, memory.ReadLatencyCycles + 1, 0, ScheduleDependenceKind.Control));
                    dependencies.Add(new(complementId, retire, complementLatency, 0, ScheduleDependenceKind.Value));
                    placements.Add(new(complementId, start + retireCycle - complementLatency, complement.RequiredResourceId, 0));
                }
                dependencies.Add(new(pc, retire, latency, 0, ScheduleDependenceKind.Control));
                placements.Add(new(fetch, start, memory.ResourceId, 0));
                if (earlyOperandAddress && plan.OperandAddress is { } operand)
                {
                    // NOP discards the speculative PC+1 result. It still occupies
                    // the same operand lane as the first issue of a STA frame.
                    int issue = entry.Certificate.Assignments.Single(a => a.OperationId == "sta.read-low").StartCycle -
                        operand.ResultLatencyCycles!.Value;
                    string lowAddress = prefix + "sta.low-address";
                    operations.Add(operand with { Id = lowAddress });
                    placements.Add(new(lowAddress, checked(start + issue), operand.RequiredResourceId, 0));
                }
                int lane = entry.Certificate.Assignments.Single(a => a.OperationId == "step.next-pc").ResourceInstance!.Value;
                placements.Add(new(pc, start + retireCycle - latency, increment.RequiredResourceId, lane));
                placements.Add(new(retire, start + retireCycle, null, null));
            }
            previousCommit = retire;
            start = checked(start + retireCycle + 1 + gaps[i]);
        }

        // Per-STA typed intents and the private NOP binding remain separate in the
        // plan identity. Do not assign a constituent's BIR digest to the whole graph.
        var problem = new ScheduleProblemInput(target.ClockDomain, target.ClockPeriodPicoseconds, null,
            operations.ToImmutable(), dependencies.ToImmutable(), target.Resources) { MemoryPorts = target.MemoryPorts };
        var certificate = new ScheduleCertificate(problem.ComputeDigest(token), placements.ToImmutable());
        try
        {
            var reservations = ScheduleCertificateVerifier.MakeCpuWindowCalendar(problem, certificate, token);
            return new(problem, certificate, gaps, start, reservations.ToImmutableArray());
        }
        catch (InvalidDataException ex)
        {
            throw new VerificationRefusal("HWV1042", ex.Message);
        }
    }
}
