using System.Collections.Immutable;

namespace CircuitWeave.Verification.Scheduling;

/// <summary>Static schedule contract joining ProcessOp opcode fetch with the pinned STA transition.</summary>
public sealed record StepStaScheduleV1(ScheduleProblemInput Problem, ScheduleCertificate Certificate,
    IReadOnlyList<ScheduleResourceCalendarEntry> Calendar, int RetirementCycle)
{
    public const int ExpectedRetirementCycle = 13;

    /// <summary>Identify the schedule with a temporary PC result computed before the store retires.</summary>
    public bool IsNextPcOverlapped() => Problem is not null && !Problem.Dependences.IsDefault &&
        Problem.Dependences.Any(edge => edge is { ProducerId: "sta.write-accumulator", ConsumerId: "step.retire",
            Kind: ScheduleDependenceKind.Control, IterationDistance: 0, MinimumSeparationCycles: >= 1 });

    /// <summary>
    /// Reopens a serial candidate against the caller's target, including the FU
    /// rows in problem-digest order. CheckMemoryCalendar alone checks memory
    /// timing but reconstructs arithmetic from the candidate's own profiles.
    /// </summary>
    public ScheduleCertificateCheck CheckTargetCalendar(ScheduleBirIntent? expectedIntent,
        ScheduleMemoryPortConstraint? memory, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile? address, ScheduleOperationProfile? nextPc,
        ImmutableArray<ScheduleResourceCapacity> units)
    {
        if (memory is not { ReadLatencyCycles: >= 0 and <= 30 } ||
            address is not { Id: "sta.form-address" } || nextPc is not { Id: "step.next-pc" } ||
            units.IsDefaultOrEmpty || units.Length > 31)
            return new(false, "Step/STA requires explicit memory, address and PC target profiles.");

        var check = CheckMemoryCalendar(expectedIntent, memory, issueIntervalCycles,
            maximumWaitCycles, memory.ReadLatencyCycles + 1);
        if (!check.Feasible) return check;

        // Successful reconstruction establishes the seven operation identities,
        // uniform memory delay and a single trailing shared memory resource.
        if (Problem.ClockDomain != clockDomain || Problem.ClockPeriodPicoseconds != periodPicoseconds ||
            Problem.Operations.Single(op => op.Id == "step.fetch-opcode").CombinationalDelayPicoseconds != memoryDelayPicoseconds)
            return new(false, "Step/STA clock or memory delay differs from the supplied target.");
        if (Problem.Operations.Single(op => op.Id == address.Id) != address ||
            Problem.Operations.Single(op => op.Id == nextPc.Id) != nextPc ||
            Problem.Resources.Length != units.Length + 1 ||
            !Problem.Resources.AsSpan(0, units.Length).SequenceEqual(units.AsSpan()))
            return new(false, "Step/STA operation timing, FU binding, capacity or issue interval differs from the supplied target.");
        return check;
    }

    /// <summary>
    /// Checks the fixed candidate against independently supplied timing for the shared
    /// BIR memory. Read latency measures publication of valid. Read consumption
    /// and write commitment determine when subsequent operations may use the effects.
    /// The issue interval covers consecutive accepted requests across reads and writes.
    /// </summary>
    public ScheduleCertificateCheck CheckMemoryCalendar(ScheduleBirIntent? expectedIntent,
        ScheduleMemoryPortConstraint? target, int? issueIntervalCycles, int? maximumWaitCycles,
        int? readConsumptionLatencyCycles = null)
    {
        if (target is null || target.ResourceId != "memory")
            return new(false, "Step/STA requires the target port contract for the shared BIR region 'memory'.");
        if (target.ReadPorts < 1 || target.WritePorts < 1)
            return new(false, "Step/STA requires explicit read and write capacity on the same backing.");
        if (target.ReadLatencyCycles < 0 || target.WriteLatencyCycles < 0 || issueIntervalCycles is null or < 1)
            return new(false, "Step/STA requires known read/write latency and a positive memory issue interval.");
        if (readConsumptionLatencyCycles is not int readConsumption ||
            readConsumption < target.ReadLatencyCycles)
            return new(false, "Step/STA requires the accepted-request-to-read-transfer latency, at or after response publication.");
        if (!target.RequiresHandshake || maximumWaitCycles != 0)
            return new(false, "The fixed Step/STA calendar requires ready/valid with a proven zero wait bound.");
        if (expectedIntent is null || Problem is null || Problem.BirIntent != expectedIntent)
            return new(false, "Step/STA requires an independently supplied matching BIR intent.");

        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(Problem, Certificate);
        if (!check.Feasible)
            return check;

        // Reconstruct from the submitted profiles and independent memory inputs.
        // The generic verifier alone cannot detect omitted semantic edges.
        StepStaScheduleV1 expected;
        try
        {
            if (Problem.Operations.Length != 7 || Problem.Resources.IsDefault ||
                Problem.MemoryPorts.IsDefaultOrEmpty || Problem.MemoryPorts.Length != 1 || Problem.MemoryPorts[0] != target ||
                readConsumption != (long)target.ReadLatencyCycles + 1)
                return new(false, "Serial schedule requires the matching shared memory profile and response transfer boundary.");
            ScheduleOperationProfile? address = Problem.Operations.FirstOrDefault(o => o.Id == "sta.form-address");
            ScheduleOperationProfile? pc = Problem.Operations.FirstOrDefault(o => o.Id == "step.next-pc");
            ScheduleOperationProfile? fetch = Problem.Operations.FirstOrDefault(o => o.Id == "step.fetch-opcode");
            if (address is null || pc is null || fetch?.CombinationalDelayPicoseconds is not long delay)
                return new(false, "Serial schedule lacks explicit operation profiles.");
            var units = Problem.Resources.Where(r => r.Id != target.ResourceId).ToImmutableArray();
            if (IsNextPcOverlapped())
                expected = CreateOverlapped(expectedIntent, target, issueIntervalCycles.Value,
                    maximumWaitCycles.Value, Problem.ClockDomain, Problem.ClockPeriodPicoseconds,
                    delay, address, pc, units);
            else
            {
                expected = CreateSerial(expectedIntent, target, issueIntervalCycles.Value,
                    maximumWaitCycles.Value, Problem.ClockDomain, Problem.ClockPeriodPicoseconds,
                    delay, address, pc, units);
                // Reopen schedules made before the second instance could be selected.
                if (!MatchesCandidate(expected) && expected.Certificate.Assignments.Any(assignment =>
                        assignment.OperationId == "step.next-pc" && assignment.ResourceInstance == 1) &&
                    Certificate.Assignments.Any(assignment => assignment.OperationId == "step.next-pc" &&
                        assignment.ResourceInstance == 0))
                    expected = CreateSerialCore(expectedIntent, target, issueIntervalCycles.Value,
                        maximumWaitCycles.Value, Problem.ClockDomain, Problem.ClockPeriodPicoseconds,
                        delay, address, pc, units, firstInstanceOnly: true);
            }
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
        {
            return new(false, "Serial schedule cannot be reconstructed from the supplied inputs.");
        }
        if (!MatchesCandidate(expected))
            return new(false, "Step/STA graph, resource calendar or retirement boundary differs from the candidate.");

        long nextIssue = 0;
        foreach (ScheduleResourceCalendarEntry entry in expected.Calendar)
        {
            if (entry.ResourceId != target.ResourceId)
                continue;
            int latency = entry.OperationId != "sta.write-accumulator"
                ? readConsumption : target.WriteLatencyCycles;
            if (entry.CompletionCycle - entry.IssueCycle != latency)
                return new(false, $"Target read transfer or write commit timing differs at '{entry.OperationId}'.");
            if (entry.IssueCycle < nextIssue)
                return new(false, $"Shared memory issue interval conflicts at '{entry.OperationId}'.");
            nextIssue = (long)entry.IssueCycle + issueIntervalCycles.Value;
        }
        return new(true, null);

        bool MatchesCandidate(StepStaScheduleV1 candidate) =>
            Certificate.ProblemDigest == candidate.Certificate.ProblemDigest &&
            Certificate.Assignments.SequenceEqual(candidate.Certificate.Assignments) &&
            RetirementCycle == candidate.RetirementCycle && Calendar is not null &&
            Calendar.Count == candidate.Calendar.Count && Calendar.SequenceEqual(candidate.Calendar);
    }

    /// <summary>Schedules the single outstanding request profile on accepted edges.
    /// The caller supplies aggregate FU timing for address assembly and PC update.
    /// Retirement follows PC completion. The instruction returns 13 T-states.
    /// Operation IDs below are schedule-local names. The supplied intent does not
    /// map them to BIR operations or establish same-attempt BIR lineage.
    /// </summary>
    public static StepStaScheduleV1 CreateSerial(ScheduleBirIntent intent,
        ScheduleMemoryPortConstraint memory, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units) =>
        CreateSerialCore(intent, memory, issueIntervalCycles, maximumWaitCycles, clockDomain,
            periodPicoseconds, memoryDelayPicoseconds, address, nextPc, units, firstInstanceOnly: false);

    /// <summary>Schedule PC calculation on the second ADD lane while the address lane is occupied.
    /// The store and architectural retirement remain ordered. The early PC result is temporary.</summary>
    public static StepStaScheduleV1 CreateOverlapped(ScheduleBirIntent intent,
        ScheduleMemoryPortConstraint memory, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units) =>
        CreateSerialCore(intent, memory, issueIntervalCycles, maximumWaitCycles, clockDomain,
            periodPicoseconds, memoryDelayPicoseconds, address, nextPc, units, firstInstanceOnly: false, overlapped: true);

    private static StepStaScheduleV1 CreateSerialCore(ScheduleBirIntent intent,
        ScheduleMemoryPortConstraint memory, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, bool firstInstanceOnly, bool overlapped = false)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(nextPc);
        if (memory.ResourceId != "memory" || memory.ReadPorts != 1 || memory.WritePorts != 1 ||
            !memory.RequiresHandshake || memory.ReadLatencyCycles is < 0 or > 30 ||
            memory.WriteLatencyCycles != 0 || maximumWaitCycles != 0 ||
            issueIntervalCycles < memory.ReadLatencyCycles + 2 || issueIntervalCycles > 32)
            throw new InvalidDataException("Expected one shared slot, immediate write commit, zero stalls and an issue interval covering read transfer and slot release.");
        if (address.Id != "sta.form-address" || nextPc.Id != "step.next-pc" ||
            address.ResultLatencyCycles is not (>= 1 and <= 1_000_000) ||
            nextPc.ResultLatencyCycles is not (>= 1 and <= 1_000_000) ||
            address.RequiredResourceId is null or "memory" || nextPc.RequiredResourceId is null or "memory" ||
            units.IsDefault || units.Length > 31)
            throw new InvalidDataException("Explicit address and PC functional unit profiles are required.");

        int transfer = memory.ReadLatencyCycles + 1;
        int high = 2 * issueIntervalCycles;
        int assemble = high + transfer;
        int store = Math.Max(high + issueIntervalCycles, assemble + address.ResultLatencyCycles.Value);
        int pc = store + 1;
        int pcInstance = 0;
        if (overlapped)
        {
            var matchingUnits = units.Where(u => u?.Id == address.RequiredResourceId).Take(2).ToArray();
            var unit = matchingUnits.Length == 1 ? matchingUnits[0] : null;
            if (address.RequiredResourceId != nextPc.RequiredResourceId || unit is not { Capacity: 2, IssueIntervalCycles: >= 1 and <= 32 } ||
                address.ResultLatencyCycles is not (1 or 2) ||
                address.ResourceOccupancyCycles is < 1 or > 32 || nextPc.ResourceOccupancyCycles is < 1 or > 32 ||
                nextPc.ResultLatencyCycles is not (1 or 2) ||
                address.ResourceOccupancyCycles < address.ResultLatencyCycles ||
                nextPc.ResourceOccupancyCycles < nextPc.ResultLatencyCycles)
                throw new InvalidDataException("Overlapped PC requires two distinct lanes of one ADD pool and bounded timing.");
            pc = checked(store + 1 - nextPc.ResultLatencyCycles.Value);
            int addressFree = checked(assemble + Math.Max(unit.IssueIntervalCycles, address.ResourceOccupancyCycles));
            int pcFree = checked(pc + Math.Max(unit.IssueIntervalCycles, nextPc.ResourceOccupancyCycles));
            if (pc < transfer || pc >= addressFree || pcFree <= assemble)
                throw new InvalidDataException("The PC issue must follow opcode readiness and overlap the address reservation.");
            pcInstance = 1;
        }
        else if (address.RequiredResourceId == nextPc.RequiredResourceId)
        {
            var unit = units.FirstOrDefault(u => u?.Id == address.RequiredResourceId);
            if (unit is null || unit.Capacity < 1 || unit.IssueIntervalCycles is < 1 or > 32 ||
                address.ResourceOccupancyCycles is < 1 or > 32)
                throw new InvalidDataException("Invalid shared FU reservation.");
            int free = assemble + Math.Max(unit.IssueIntervalCycles, address.ResourceOccupancyCycles);
            if (pc < free && unit.Capacity >= 2 && !firstInstanceOnly)
                pcInstance = 1;
            else
                pc = Math.Max(pc, free);
        }
        int retire = pc + nextPc.ResultLatencyCycles.Value;
        if (retire > 1_000_000)
            throw new InvalidDataException("Step retirement exceeds the schedule cycle bound.");

        ScheduleOperationProfile Read(string id) =>
            new(id, transfer, memoryDelayPicoseconds, true, memory.ResourceId, transfer);
        ScheduleProblemInput problem = new(clockDomain, periodPicoseconds, null,
            [Read("step.fetch-opcode"), Read("sta.read-low"), Read("sta.read-high"), address,
                new("sta.write-accumulator", 0, memoryDelayPicoseconds, true, memory.ResourceId, 1),
                nextPc, new("step.retire", 0, 0, true, null, 0)],
            Dependencies(transfer, issueIntervalCycles, address.ResultLatencyCycles.Value,
                nextPc.ResultLatencyCycles.Value, overlapped),
            units.Add(new(memory.ResourceId, 1, issueIntervalCycles)))
        { BirIntent = intent, MemoryPorts = [memory] };
        return Certify(problem,
            [new("step.fetch-opcode", 0, memory.ResourceId, 0),
                new("sta.read-low", issueIntervalCycles, memory.ResourceId, 0),
                new("sta.read-high", high, memory.ResourceId, 0),
                new(address.Id, assemble, address.RequiredResourceId, 0),
                new("sta.write-accumulator", store, memory.ResourceId, 0),
                new(nextPc.Id, pc, nextPc.RequiredResourceId, pcInstance),
                new("step.retire", retire, null, null)], retire);
    }

    private static ImmutableArray<ScheduleDependence> Dependencies(int transfer, int interval,
        int addressLatency, int retirementDelay, bool overlapped = false) =>
        [
            new("step.fetch-opcode", "sta.read-low", transfer, 0, ScheduleDependenceKind.Control),
            new("step.fetch-opcode", "sta.read-low", interval, 0, ScheduleDependenceKind.EffectOrder),
            new("sta.read-low", "sta.read-high", interval, 0, ScheduleDependenceKind.EffectOrder),
            new("sta.read-low", "sta.form-address", transfer, 0, ScheduleDependenceKind.Value),
            new("sta.read-high", "sta.form-address", transfer, 0, ScheduleDependenceKind.Value),
            new("sta.read-high", "sta.write-accumulator", interval, 0, ScheduleDependenceKind.EffectOrder),
            new("sta.form-address", "sta.write-accumulator", addressLatency, 0, ScheduleDependenceKind.Value),
            .. (overlapped
                ? new ScheduleDependence[]
                {
                    new("step.fetch-opcode", "step.next-pc", transfer, 0, ScheduleDependenceKind.Control),
                    new("sta.write-accumulator", "step.retire", 1, 0, ScheduleDependenceKind.Control)
                }
                : [new("sta.write-accumulator", "step.next-pc", 1, 0, ScheduleDependenceKind.EffectOrder)]),
            new("step.next-pc", "step.retire", retirementDelay, 0, ScheduleDependenceKind.Control)
        ];
    /// <summary>Builds a diagnostic candidate with illustrative timing and a caller-supplied intent.</summary>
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
        ScheduleResourceCapacity[] resources =
        [
            new(StaScheduleV1.ReadResource, 1, 1),
            new(StaScheduleV1.WriteResource, 1, 1),
            new(StaScheduleV1.ArithmeticResource, 1, 1)
        ];
        ScheduleProblemInput problem = new("8080-step", 1000, null,
            operations.ToImmutableArray(), Dependencies(1, 1, 1, 8), resources.ToImmutableArray())
        {
            BirIntent = birIntent,
            MemoryPorts =
            [
                new(StaScheduleV1.ReadResource, 1, 1, 1, 1, true),
                new(StaScheduleV1.WriteResource, 1, 1, 1, 1, true)
            ]
        };
        return Certify(problem,
            [
                new("step.fetch-opcode", 0, StaScheduleV1.ReadResource, 0),
                new("sta.read-low", 1, StaScheduleV1.ReadResource, 0),
                new("sta.read-high", 2, StaScheduleV1.ReadResource, 0),
                new("sta.form-address", 3, StaScheduleV1.ArithmeticResource, 0),
                new("sta.write-accumulator", 4, StaScheduleV1.WriteResource, 0),
                new("step.next-pc", 5, StaScheduleV1.ArithmeticResource, 0),
                new("step.retire", ExpectedRetirementCycle, null, null)
            ], ExpectedRetirementCycle);
    }

    private static StepStaScheduleV1 Certify(ScheduleProblemInput problem,
        ImmutableArray<ScheduleAssignment> assignments, int retirement)
    {
        ScheduleCertificate certificate = new(problem.ComputeDigest(), assignments)
        { BirIntentDigest = problem.BirIntent!.ComputeDigest() };
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate);
        if (!check.Feasible)
            throw new InvalidDataException(check.Refusal ?? "Step/STA schedule certificate is infeasible.");
        return new(problem, certificate,
            ScheduleCertificateVerifier.CreateResourceCalendar(problem, certificate), retirement);
    }
}
