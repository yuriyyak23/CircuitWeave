using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

/// <summary>Compares target axes after both retained CPU windows have passed cold replay.</summary>
internal static class CpuWindowPhysicalAxes
{
    private static VerificationRefusal Refuse(string reason) =>
        new("FG-CPU-WINDOW-TARGET", reason);

    internal static bool IsPhysicalAxis(string? axis) =>
        axis is "target-clock" or "target-fu-budget" or "target-fu-capacity" or "target-fu-ii" or
            "target-ram-read-latency" or "target-ram-ii";

    private static ScheduleProblemInput FirstProblem(CpuWindowPlan plan) =>
        !plan.Schedules.IsDefaultOrEmpty && plan.Schedules[0] is { } first
            ? first.Problem : throw Refuse("Missing initial schedule.");

    private static string Digest<T>(T value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static ScheduleProblemInput NormalizeRamReadLatency(ScheduleProblemInput problem, int readLatency)
    {
        int delta = readLatency - problem.MemoryPorts.Single().ReadLatencyCycles;
        return problem with
        {
            MemoryPorts = problem.MemoryPorts.Select(port => port with { ReadLatencyCycles = readLatency }).ToImmutableArray(),
            Operations = problem.Operations.Select(operation =>
                operation.Id is "step.fetch-opcode" or "sta.read-low" or "sta.read-high"
                    ? operation with { ResultLatencyCycles = operation.ResultLatencyCycles + delta,
                        ResourceOccupancyCycles = operation.ResourceOccupancyCycles + delta } : operation)
                .ToImmutableArray(),
            Dependences = problem.Dependences.Select(edge => edge switch
            {
                { ProducerId: "step.fetch-opcode", ConsumerId: "sta.read-low" or "step.next-pc",
                  Kind: ScheduleDependenceKind.Control, IterationDistance: 0 } or
                { ProducerId: "sta.read-low" or "sta.read-high", ConsumerId: "sta.form-address",
                  Kind: ScheduleDependenceKind.Value, IterationDistance: 0 } =>
                    edge with { MinimumSeparationCycles = edge.MinimumSeparationCycles + delta },
                _ => edge
            }).ToImmutableArray()
        };
    }

    private static ScheduleProblemInput NormalizeRamIssueInterval(ScheduleProblemInput problem, string resource,
        int interval, int delta) =>
        problem with
        {
            Resources = problem.Resources.Select(r => r.Id == resource ? r with { IssueIntervalCycles = interval } : r)
                .ToImmutableArray(),
            Dependences = problem.Dependences.Select(edge => edge switch
            {
                { ProducerId: "step.fetch-opcode", ConsumerId: "sta.read-low",
                  Kind: ScheduleDependenceKind.EffectOrder, IterationDistance: 0 } or
                { ProducerId: "sta.read-low", ConsumerId: "sta.read-high",
                  Kind: ScheduleDependenceKind.EffectOrder, IterationDistance: 0 } or
                { ProducerId: "sta.read-high", ConsumerId: "sta.write-accumulator",
                  Kind: ScheduleDependenceKind.EffectOrder, IterationDistance: 0 } =>
                    edge with { MinimumSeparationCycles = edge.MinimumSeparationCycles + delta },
                _ => edge
            }).ToImmutableArray()
        };

    private static object Target(CpuWindowPlan plan)
    {
        var problem = FirstProblem(plan);
        // Target inputs are independent of the exact source symbol and BIR intent.
        return new
        {
            problem.ClockDomain, problem.ClockPeriodPicoseconds, problem.InitiationInterval,
            Memory = problem.MemoryPorts.ToArray(),
            Resources = problem.Resources.OrderBy(r => r.Id, StringComparer.Ordinal).ToArray(),
            Fetch = problem.Operations.Single(op => op.Id == "step.fetch-opcode"),
            Address = problem.Operations.Single(op => op.Id == "sta.form-address"),
            NextPc = problem.Operations.Single(op => op.Id == "step.next-pc"),
            plan.OperandAddress, plan.CmaComplement
        };
    }

    /// <summary>Checks target equality without binding source-dependent BIR identities.</summary>
    internal static void RequireSameTarget(CpuWindowCheckpointSnapshot before, CpuWindowCheckpointSnapshot after,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var (a, b) in new[] { (before.Dedicated.Plan, after.Dedicated.Plan),
                     (before.Shared.Plan, after.Shared.Plan) })
        {
            token.ThrowIfCancellationRequested();
            if (Digest(Target(a)) != Digest(Target(b)))
                throw Refuse("Compiler input comparison requires the same target.");

            if (a.Schedules.Length != b.Schedules.Length)
                throw Refuse("Compiler input comparison requires the same number of frame calendars.");
            for (int i = 0; i < a.Schedules.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var previous = a.Schedules[i];
                var current = b.Schedules[i];
                if (previous is null && current is null) continue;
                if (previous is null || current is null || previous.RetirementCycle != current.RetirementCycle ||
                    (previous.Problem with { BirIntent = null }).ComputeDigest(token) !=
                    (current.Problem with { BirIntent = null }).ComputeDigest(token) ||
                    !previous.Certificate.Assignments.SequenceEqual(current.Certificate.Assignments) ||
                    !previous.Calendar.SequenceEqual(current.Calendar))
                    throw Refuse($"Compiler input comparison requires the same target and calendar at frame {i}.");
            }
        }
    }

    internal static object Compare(string axis, CpuWindowCheckpointSnapshot before,
        CpuWindowCheckpointSnapshot after, CancellationToken token)
    {
        if (!IsPhysicalAxis(axis))
            throw Refuse("Unknown physical axis.");

        bool capacityAxis = axis is "target-fu-budget" or "target-fu-capacity";
        bool issueIntervalAxis = axis is "target-fu-budget" or "target-fu-ii";
        bool readLatencyAxis = axis == "target-ram-read-latency";
        bool ramIntervalAxis = axis == "target-ram-ii";
        bool anyFuChange = false;
        object CompareSide(string side, CpuWindowPlan a, CpuWindowPlan b)
        {
            token.ThrowIfCancellationRequested();
            if (a.Schedules.IsDefaultOrEmpty || b.Schedules.IsDefault || a.Schedules.Length != b.Schedules.Length)
                throw Refuse("Target comparison requires the same frame calendar.");

            var first = FirstProblem(a);
            var second = FirstProblem(b);
            var memoryIds = first.MemoryPorts.Select(p => p.ResourceId).ToHashSet(StringComparer.Ordinal);
            // The serial STA problem omits the separately certified operand
            // address and CMA slots. Include those explicit reservations.
            var usedResources = first.Operations.Select(op => op.RequiredResourceId)
                .Append(a.OperandAddress?.RequiredResourceId).Append(a.CmaComplement?.RequiredResourceId)
                .OfType<string>().ToHashSet(StringComparer.Ordinal);
            if (first.MemoryPorts is not [var beforeMemory] || second.MemoryPorts is not [var afterMemory] ||
                (readLatencyAxis
                    ? beforeMemory.ReadLatencyCycles == afterMemory.ReadLatencyCycles ||
                      beforeMemory != (afterMemory with { ReadLatencyCycles = beforeMemory.ReadLatencyCycles })
                    : beforeMemory != afterMemory) ||
                first.Resources.Length != second.Resources.Length)
                throw Refuse("Memory ports or resource inventory differ outside the selected axis.");

            var oldResources = first.Resources.OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
            var newResources = second.Resources.OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
            int beforeRamInterval = 0, afterRamInterval = 0;
            var capacityChanges = new List<object>();
            for (int i = 0; i < oldResources.Length; i++)
            {
                var oldResource = oldResources[i];
                var newResource = newResources[i];
                if (oldResource.Id != newResource.Id)
                    throw Refuse("Resource identity changed.");
                bool capacityChanged = oldResource.Capacity != newResource.Capacity;
                bool intervalChanged = oldResource.IssueIntervalCycles != newResource.IssueIntervalCycles;
                if (ramIntervalAxis && oldResource.Id == beforeMemory.ResourceId)
                {
                    beforeRamInterval = oldResource.IssueIntervalCycles;
                    afterRamInterval = newResource.IssueIntervalCycles;
                    if (oldResource.Capacity != 1 || capacityChanged || !intervalChanged ||
                        beforeRamInterval < beforeMemory.ReadLatencyCycles + 2 || beforeRamInterval > 32 ||
                        afterRamInterval < afterMemory.ReadLatencyCycles + 2 || afterRamInterval > 32)
                        throw Refuse("The RAM issue interval must change within the supported serial profile.");
                    continue;
                }
                if (capacityChanged || intervalChanged)
                {
                    if ((capacityChanged && !capacityAxis) || (intervalChanged && !issueIntervalAxis) ||
                        memoryIds.Contains(oldResource.Id) || !usedResources.Contains(oldResource.Id) ||
                        oldResource.Capacity < 1 || newResource.Capacity < 1 ||
                        oldResource.IssueIntervalCycles is < 1 or > 32 || newResource.IssueIntervalCycles is < 1 or > 32)
                        throw Refuse($"Resource {oldResource.Id} is outside the selected axis or has no bound operation.");
                    capacityChanges.Add(new { oldResource.Id, beforeCapacity = oldResource.Capacity,
                        afterCapacity = newResource.Capacity, beforeIssueInterval = oldResource.IssueIntervalCycles,
                        afterIssueInterval = newResource.IssueIntervalCycles });
                    anyFuChange = true;
                }
            }
            if (ramIntervalAxis && beforeRamInterval == 0)
                throw Refuse("Missing the serial RAM resource for the issue interval comparison.");

            bool clockChanged = first.ClockPeriodPicoseconds != second.ClockPeriodPicoseconds;
            if (axis == "target-clock" ? !clockChanged : clockChanged)
                throw Refuse("The selected target axis must change by itself.");

            var problems = new List<object>();
            for (int i = 0; i < a.Schedules.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var x = a.Schedules[i];
                var y = b.Schedules[i];
                if ((x is null) != (y is null))
                    throw Refuse("Scheduled frame kinds differ.");
                if (x is null || y is null) continue;
                // Normalize only the requested target field. BIR, operations,
                // dependencies, memory, timing and all other resource facts stay pinned.
                var normalized = y.Problem with
                {
                    ClockPeriodPicoseconds = axis == "target-clock" ? x.Problem.ClockPeriodPicoseconds : y.Problem.ClockPeriodPicoseconds,
                    Resources = capacityAxis || issueIntervalAxis
                        ? y.Problem.Resources.Select(r =>
                        {
                            if (memoryIds.Contains(r.Id)) return r;
                            var old = x.Problem.Resources.FirstOrDefault(resource => resource.Id == r.Id)
                                ?? throw Refuse($"Unknown resource {r.Id} in {side} frame {i}.");
                            return r with
                            {
                                Capacity = capacityAxis ? old.Capacity : r.Capacity,
                                IssueIntervalCycles = issueIntervalAxis ? old.IssueIntervalCycles : r.IssueIntervalCycles
                            };
                        }).ToImmutableArray()
                        : y.Problem.Resources
                };
                if (readLatencyAxis)
                    normalized = NormalizeRamReadLatency(normalized, beforeMemory.ReadLatencyCycles);
                if (ramIntervalAxis)
                    normalized = NormalizeRamIssueInterval(normalized, beforeMemory.ResourceId,
                        beforeRamInterval, beforeRamInterval - afterRamInterval);
                if (x.Problem.ComputeDigest(token) != normalized.ComputeDigest(token) ||
                    x.Problem.ClockPeriodPicoseconds != first.ClockPeriodPicoseconds ||
                    y.Problem.ClockPeriodPicoseconds != second.ClockPeriodPicoseconds ||
                    !x.Problem.MemoryPorts.SequenceEqual(first.MemoryPorts) ||
                    !y.Problem.MemoryPorts.SequenceEqual(second.MemoryPorts) ||
                    !x.Problem.Resources.SequenceEqual(first.Resources) || !y.Problem.Resources.SequenceEqual(second.Resources))
                    throw Refuse($"Other target or semantic facts changed in {side} frame {i}.");
                string beforeProblem = x.Problem.ComputeDigest(token);
                string afterProblem = y.Problem.ComputeDigest(token);
                problems.Add(readLatencyAxis
                    ? new { ordinal = i, before = beforeProblem, after = afterProblem,
                        beforeReadLatencyCycles = beforeMemory.ReadLatencyCycles, afterReadLatencyCycles = afterMemory.ReadLatencyCycles,
                        beforeRetirementCycle = x.RetirementCycle, afterRetirementCycle = y.RetirementCycle }
                    : ramIntervalAxis
                    ? new { ordinal = i, before = beforeProblem, after = afterProblem,
                        beforeRamIssueIntervalCycles = beforeRamInterval, afterRamIssueIntervalCycles = afterRamInterval,
                        beforeRetirementCycle = x.RetirementCycle, afterRetirementCycle = y.RetirementCycle }
                    : new { ordinal = i, before = beforeProblem, after = afterProblem });
            }
            if (Digest(a.OperandAddress) != Digest(b.OperandAddress) || Digest(a.CmaComplement) != Digest(b.CmaComplement))
                throw Refuse("Optional target operations changed.");

            return new
            {
                side,
                beforeTargetSha256 = Digest(Target(a)), afterTargetSha256 = Digest(Target(b)),
                beforePeriodPicoseconds = first.ClockPeriodPicoseconds, afterPeriodPicoseconds = second.ClockPeriodPicoseconds,
                capacityChanges, problems
            };
        }

        var dedicated = CompareSide("dedicated", before.Dedicated.Plan, after.Dedicated.Plan);
        var shared = CompareSide("shared", before.Shared.Plan, after.Shared.Plan);
        if ((capacityAxis || issueIntervalAxis) && !anyFuChange)
            throw Refuse("The selected FU budget must change in at least one variant.");
        return new
        {
            axis,
            dedicated, shared
        };
    }
}
