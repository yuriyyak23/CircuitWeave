using System.Collections;
using System.Collections.Immutable;
using System.Globalization;
using CircuitWeave.Frontend;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

/// <summary>Enabled-cycle evidence for the fixed, one-token writeback lowering.</summary>
public sealed record RamWritebackScheduleCertificate(string PlanSha256, int InitiationInterval,
    ScheduleCertificate Schedule)
{
    public int ResourceMinimumII { get; init; } = 1;
    public int RecurrenceMinimumII { get; init; } = 2;
}

internal sealed class RamWritebackProfileLimitException(string message) : InvalidOperationException(message);

/// <summary>Refusal to schedule the placement required by the RAM materializer.</summary>
public sealed class RamWritebackScheduleRefusedException : InvalidOperationException
{
    internal RamWritebackScheduleRefusedException(int initiationInterval, ModuloScheduleResult result)
        : base(result.PlacementRefusal is { } detail
            ? $"Writeback modulo schedule rejected: {result.Outcome}. {detail}"
            : $"Writeback modulo schedule rejected: {result.Outcome}.")
    {
        InitiationInterval = initiationInterval;
        Outcome = result.Outcome;
        ResourceMinimumII = result.ResourceMinimumII;
        RecurrenceMinimumII = result.RecurrenceMinimumII;
    }

    public int InitiationInterval { get; }
    public ModuloScheduleOutcome Outcome { get; }
    public int ResourceMinimumII { get; }
    public long? RecurrenceMinimumII { get; }
}

internal static class RamWritebackSchedule
{
    private sealed record FoldedControl(RamLoopBound Loop,
        ImmutableArray<RamPhaseTransfer> Transfers, ImmutableArray<RamPhaseBranch> Branches);

    // The pending-image materializer implements one capture and one commit per
    // written bank. Check that handoff independently of the caller's full replay.
    internal static void RequirePendingImagePlacement(RamWritebackScheduleCertificate certificate,
        IReadOnlySet<int> writtenBanks, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (certificate is null || writtenBanks is null || certificate.InitiationInterval is < 2 or > 1024 ||
            certificate.Schedule is null || certificate.Schedule.Assignments.IsDefault)
            throw new InvalidDataException("Invalid pending-image placement.");

        Dictionary<string, int> expected = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (int bank in writtenBanks)
        {
            token.ThrowIfCancellationRequested();
            if (bank < 0) throw new InvalidDataException("Invalid pending-image bank.");
            string b = bank.ToString(CultureInfo.InvariantCulture);
            expected.Add("capture:" + b, certificate.InitiationInterval - 1);
            expected.Add("commit:" + b, certificate.InitiationInterval);
        }
        foreach (ScheduleAssignment? assignment in certificate.Schedule.Assignments)
        {
            token.ThrowIfCancellationRequested();
            if (assignment is null || assignment.OperationId is null)
                throw new InvalidDataException("Invalid pending-image assignment.");
            if (!assignment.OperationId.StartsWith("capture:", StringComparison.Ordinal) &&
                !assignment.OperationId.StartsWith("commit:", StringComparison.Ordinal)) continue;
            if (!expected.Remove(assignment.OperationId, out int start) || assignment.StartCycle != start ||
                assignment.ResourceId != assignment.OperationId || assignment.ResourceInstance != 0)
                throw new InvalidDataException("Pending-image placement differs from the physical bank binding.");
        }
        if (expected.Count != 0)
            throw new InvalidDataException("Pending-image placement omits a physical bank binding.");
    }

    // The physical FSM advances one phase per enabled edge. Only unfused
    // full-BIR replay can certify more than one phase at the same offset.
    internal static int InitiationInterval(RamLoopBound loop, CancellationToken token, bool allowBalanced = false) =>
        PeriodicOffsets(loop, token, allowBalanced)[loop.Latch] + 1;

    internal static Dictionary<string, int> PeriodicOffsets(RamLoopBound loop, CancellationToken token, bool allowBalanced)
    {
        token.ThrowIfCancellationRequested();
        if (!loop.HasCanonicalLoop() || !loop.NestedLoops.IsDefault || loop.Latches.Count() != 1)
            throw new InvalidDataException("Writeback requires one canonical, unnested loop.");
        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        if (!phases.TryGetValue(loop.Header, out RamControlPhase? header) || header.TrueTarget is null ||
            header.FalseTarget is null || !phases.TryGetValue(loop.Latch, out RamControlPhase? latch) ||
            latch.TrueTarget != loop.Header || latch.FalseTarget is not null || loop.Header == loop.Latch)
            throw new InvalidDataException("Writeback requires a conditional header and unconditional latch.");
        // A block must have the same enabled-edge offset on every incoming
        // path. Conflicting offsets also reject all non-latch cycles.
        Dictionary<string, int> offsets = new(StringComparer.Ordinal) { [loop.Header] = 0 };
        Queue<(string Block, int Cycle)> pending = new();
        pending.Enqueue((header.TrueTarget, 1));
        while (pending.TryDequeue(out var item))
        {
            token.ThrowIfCancellationRequested();
            if (offsets.TryGetValue(item.Block, out int prior))
            {
                if (prior != item.Cycle)
                    throw new InvalidDataException("Writeback requires equal enabled-edge lengths at each join.");
                continue;
            }
            if (!phases.TryGetValue(item.Block, out var phase) || item.Block == header.FalseTarget ||
                item.Block == loop.Preheader || phase.TrueTarget is null)
                throw new InvalidDataException("Writeback body must reach the unique latch without side exits.");
            offsets.Add(item.Block, item.Cycle);
            if (item.Block == loop.Latch) continue;
            pending.Enqueue((phase.TrueTarget, item.Cycle + 1));
            if (phase.FalseTarget is { } alternative)
            {
                if (!allowBalanced || alternative == phase.TrueTarget)
                    throw new InvalidDataException("Writeback requires a straight-line loop body.");
                pending.Enqueue((alternative, item.Cycle + 1));
            }
        }
        if (!offsets.ContainsKey(loop.Latch) || offsets.ContainsKey(header.FalseTarget) ||
            offsets.ContainsKey(loop.Preheader))
            throw new InvalidDataException("Writeback requires a distinct loop exit and preheader.");
        if (offsets.Count != offsets[loop.Latch] + 1 &&
            phases.Values.Any(p => !offsets.ContainsKey(p.Block) &&
                (p.TrueTarget is { } yes && offsets.ContainsKey(yes) && yes != loop.Header ||
                 p.FalseTarget is { } no && offsets.ContainsKey(no) && no != loop.Header)))
            throw new InvalidDataException("Writeback body has a nonperiodic side entry.");
        return offsets;
    }

    internal static RamWritebackScheduleCertificate Create(RamWritebackPlan plan, int initiationInterval,
        CancellationToken token)
    {
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = LegacyProject(plan, initiationInterval, token);
        return CreateCertificate(projection, initiationInterval, token);
    }

    internal static void Verify(RamWritebackPlan plan, int initiationInterval,
        RamWritebackScheduleCertificate certificate, CancellationToken token)
    {
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = LegacyProject(plan, initiationInterval, token);
        // A feasible alternative schedule is insufficient. The HWIR implements this
        // particular placement and lane binding, so compare those before admission.
        if (certificate is null || certificate.PlanSha256 != projection.PlanPin ||
            certificate.InitiationInterval != initiationInterval || certificate.ResourceMinimumII != 1 ||
            certificate.RecurrenceMinimumII != RecurrenceMinimumII(projection.Problem, token) ||
            certificate.Schedule is null ||
            certificate.Schedule.Assignments.IsDefault ||
            !certificate.Schedule.Assignments.SequenceEqual(projection.Assignments))
            throw new InvalidDataException("Writeback certificate differs from the lowered placement.");
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(projection.Problem,
            certificate.Schedule, projection.Descriptors, token);
        if (!check.Feasible)
            throw new InvalidDataException($"Writeback schedule rejected: {check.Refusal}");
    }

    // The v1 overloads above retain the original projection for retained receipts.
    // The v2 projection binds the checked BIR memory identities and actual phase
    // traversal, including guarded writes and source-version identities.
    internal static RamWritebackScheduleCertificate Create(RamWritebackPlan plan, IRamTransactionState reference,
        int initiationInterval, CancellationToken token)
    {
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = Project(plan, reference, initiationInterval, token);
        return CreateCertificate(projection, initiationInterval, token);
    }

    internal static void Verify(RamWritebackPlan plan, IRamTransactionState reference, int initiationInterval,
        RamWritebackScheduleCertificate certificate, CancellationToken token)
    {
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = Project(plan, reference, initiationInterval, token);
        if (certificate is null || certificate.PlanSha256 != projection.PlanPin ||
            certificate.InitiationInterval != initiationInterval ||
            certificate.ResourceMinimumII != ResourceMinimumII(projection.Problem) ||
            certificate.RecurrenceMinimumII != RecurrenceMinimumII(projection.Problem, token) ||
            certificate.Schedule is null ||
            certificate.Schedule.Assignments.IsDefault ||
            !certificate.Schedule.Assignments.SequenceEqual(projection.Assignments))
            throw new InvalidDataException("Writeback certificate differs from the BIR phase placement.");
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(projection.Problem,
            certificate.Schedule, projection.Descriptors, token);
        if (!check.Feasible)
            throw new InvalidDataException($"Writeback schedule rejected: {check.Refusal}");
    }

    // v3 additionally binds the actual combinational shared-unit allocation.
    // The v2 entry points continue to project the original bank-only problem.
    internal static RamWritebackScheduleCertificate Create(RamWritebackPlan plan, IRamTransactionState reference,
        RamAllocationPlan allocation, int initiationInterval, CancellationToken token, bool fullBirSchedule = false,
        bool reportProfileRefusal = false)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = Project(plan, reference, initiationInterval, token, allocation, fullBirSchedule,
            reportProfileRefusal: reportProfileRefusal);
        return CreateCertificate(projection, initiationInterval, token, fullBirSchedule);
    }

    internal static RamWritebackScheduleCertificate AnalyzeHeaderFusion(RamWritebackPlan plan,
        IRamTransactionState reference, RamAllocationPlan allocation, CancellationToken token,
        bool reportProfileRefusal = false)
    {
        int interval = InitiationInterval(reference.LoopBound, token, allowBalanced: true) - 1;
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = Project(plan, reference, interval, token, allocation,
            fullBirSchedule: true, foldHeader: true, reportProfileRefusal: reportProfileRefusal);
        return CreateCertificate(projection, interval, token, fullBirSchedule: true);
    }

    private static RamWritebackScheduleCertificate CreateCertificate(
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors,
            ImmutableArray<ScheduleAssignment> Assignments) projection, int initiationInterval, CancellationToken token,
        bool fullBirSchedule = false)
    {
        // The FSM fixes the legal phase and the retained allocation fixes the lane.
        // Schedule only placements the pending-image materializer can implement.
        ModuloScheduleResult result = ModuloScheduling.ScheduleEnabledModulo(projection.Problem, projection.Descriptors,
            projection.Assignments, token);
        if (result.Certificate is not { } schedule)
            throw new RamWritebackScheduleRefusedException(initiationInterval, result);
        if (result.RecurrenceMinimumII is not long recurrence || recurrence != (fullBirSchedule ? initiationInterval : 2) ||
            !schedule.Assignments.SequenceEqual(projection.Assignments))
            throw new InvalidDataException("Writeback scheduling changed the supported phase or lane binding.");
        return new(projection.PlanPin, initiationInterval, schedule)
        {
            ResourceMinimumII = result.ResourceMinimumII,
            RecurrenceMinimumII = checked((int)recurrence)
        };
    }

    internal static void Verify(RamWritebackPlan plan, IRamTransactionState reference, RamAllocationPlan allocation,
        int initiationInterval, RamWritebackScheduleCertificate certificate, CancellationToken token, bool fullBirSchedule = false)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = Project(plan, reference, initiationInterval, token, allocation, fullBirSchedule);
        VerifyProjection(projection, initiationInterval, certificate, token, fullBirSchedule);
    }

    /// <summary>Placement admitted for the exact reference, plan and certificate. Only
    /// verification can construct this handoff to the header-fusion materializer.</summary>
    internal sealed class VerifiedHeaderFusionPlacement
    {
        private VerifiedHeaderFusionPlacement(RamWritebackPlan plan, RamAllocationPlan allocation,
            RamWritebackScheduleCertificate certificate, FoldedControl control)
        {
            Plan = plan;
            Allocation = allocation;
            Certificate = certificate;
            Loop = control.Loop;
            Transfers = control.Transfers;
            Branches = control.Branches;
        }

        internal RamWritebackPlan Plan { get; }
        internal RamAllocationPlan Allocation { get; }
        internal RamWritebackScheduleCertificate Certificate { get; }
        internal RamLoopBound Loop { get; }
        internal ImmutableArray<RamPhaseTransfer> Transfers { get; }
        internal ImmutableArray<RamPhaseBranch> Branches { get; }

        internal static VerifiedHeaderFusionPlacement Verify(RamWritebackPlan plan, IRamTransactionState reference,
            RamAllocationPlan allocation, RamWritebackScheduleCertificate certificate, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(allocation);
            FoldedControl control = new FoldedControl(reference.LoopBound,
                reference.GetPhaseTransfers(token), reference.GetPhaseBranches(token));
            int interval = InitiationInterval(control.Loop, token, allowBalanced: true) - 1;
            (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments) projection = Project(plan, reference, interval, token, allocation,
                fullBirSchedule: true, foldHeader: true, foldedControl: control);
            VerifyProjection(projection, interval, certificate, token, fullBirSchedule: true);
            return new(plan, allocation, certificate, control);
        }
    }

    private static void VerifyProjection(
        (string PlanPin, ScheduleProblemInput Problem, Dictionary<string, ResourceDescriptor> Descriptors,
            ImmutableArray<ScheduleAssignment> Assignments) projection, int initiationInterval,
        RamWritebackScheduleCertificate certificate, CancellationToken token, bool fullBirSchedule)
    {
        if (certificate is null || certificate.PlanSha256 != projection.PlanPin ||
            certificate.InitiationInterval != initiationInterval ||
            certificate.ResourceMinimumII != SharedResourceMinimumII(projection.Problem, token) ||
            certificate.RecurrenceMinimumII != RecurrenceMinimumII(projection.Problem, token, fullBirSchedule) ||
            certificate.Schedule is null || certificate.Schedule.Assignments.IsDefault ||
            !certificate.Schedule.Assignments.SequenceEqual(projection.Assignments))
            throw new InvalidDataException("Writeback certificate differs from the selected BIR allocation and placement.");
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(projection.Problem,
            certificate.Schedule, projection.Descriptors, token);
        if (!check.Feasible)
            throw new InvalidDataException($"Writeback schedule rejected: {check.Refusal}");
    }

    // Bind the entire allocation, even when only some uses enter the modulo calendar.
    private static void RequireSharedUses(RamAllocationPlan allocation, ImmutableArray<RamPhaseOperation> operations,
        CancellationToken token)
    {
        Dictionary<string, RamPhaseOperation> results = new(StringComparer.Ordinal);
        foreach (var operation in operations)
        {
            token.ThrowIfCancellationRequested();
            if (operation.ResultId is { } result && !results.TryAdd(result, operation))
                throw new InvalidDataException("Sharing requires unambiguous SSA results.");
        }
        foreach (var unit in allocation.Units)
        {
            token.ThrowIfCancellationRequested();
            string opcode = (unit.Opcode ?? allocation.Opcode) switch
            {
                "add" => "Add", "sub" => "Subtract", "mul" => "Multiply",
                "and" => "BitwiseAnd", "or" => "BitwiseOr", "xor" => "BitwiseXor",
                _ => throw new InvalidDataException("Unsupported shared BIR operation.")
            };
            string type = FormattableString.Invariant($"{(unit.Signed ? 's' : 'u')}{unit.Width}");
            foreach (var use in unit.Uses)
            {
                token.ThrowIfCancellationRequested();
                if (!results.Remove(use.Result, out var op) || op.Phase != use.Phase || op.Order < 0 ||
                    op.Bank is not null || op.IsWrite || op.Opcode != opcode ||
                    op.TypeIdentity != type && !(op.TypeIdentity == "bool" && unit.Width == 1 && !unit.Signed) ||
                    op.ScalarOperands.IsDefault || op.ScalarOperands is not [var left, var right] ||
                    use.Left != left || use.Right != right || use.ReadyAfter is not null ||
                    use.OriginalNode != FormattableString.Invariant($"cw_alloc_{op.Phase}_{op.Order}"))
                    throw new InvalidDataException("Shared issue differs from the checked BIR instruction.");
            }
        }
    }

    private static int SharedResourceMinimumII(ScheduleProblemInput problem, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var resources = problem.Resources.ToDictionary(resource => resource.Id, StringComparer.Ordinal);
        Dictionary<string, long> occupancy = new(StringComparer.Ordinal);
        int minimum = 1;
        foreach (ScheduleOperationProfile operation in problem.Operations)
        {
            token.ThrowIfCancellationRequested();
            if (operation.RequiredResourceId is not { } id) continue;
            ScheduleResourceCapacity resource = resources[id];
            int duration = Math.Max(operation.ResourceOccupancyCycles, resource.IssueIntervalCycles);
            occupancy[id] = occupancy.GetValueOrDefault(id) + duration;
            minimum = Math.Max(minimum, duration);
        }
        foreach ((string id, long cycles) in occupancy)
        {
            token.ThrowIfCancellationRequested();
            int capacity = resources[id].Capacity;
            minimum = Math.Max(minimum, checked((int)((cycles + capacity - 1) / capacity)));
        }
        return minimum;
    }

    private static int RecurrenceMinimumII(ScheduleProblemInput problem, CancellationToken token, bool fullBirSchedule = false)
    {
        long? bound = ModuloScheduling.RecurrenceMinimumII(problem, token);
        // Full BIR projections include the entire single-token control recurrence.
        // Older schemas bind the two-edge pending-image recurrence alone.
        int expected = fullBirSchedule ? problem.InitiationInterval!.Value : 2;
        if (bound != expected || bound > problem.InitiationInterval)
            throw new InvalidDataException("Writeback recurrence differs from the admitted pending-bank pipeline.");
        return expected;
    }

    // Every projected resource is one dedicated port, occupied for one enabled edge per issue.
    private static int ResourceMinimumII(ScheduleProblemInput problem) =>
        problem.Operations.GroupBy(operation => operation.RequiredResourceId, StringComparer.Ordinal)
            .Max(group => group.Count());

    private static (string PlanPin, ScheduleProblemInput Problem,
        Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments)
        Project(RamWritebackPlan plan, IRamTransactionState reference, int ii, CancellationToken token,
        RamAllocationPlan? allocation = null, bool fullBirSchedule = false, bool foldHeader = false,
        FoldedControl? foldedControl = null, bool reportProfileRefusal = false)
    {
        token.ThrowIfCancellationRequested();
        Exception ProfileLimit(string message) => reportProfileRefusal
            ? new RamWritebackProfileLimitException(message) : new InvalidDataException(message);
        RamLoopBound loop = foldedControl?.Loop ?? reference.LoopBound;
        ImmutableArray<RamBankLayout> banks = reference.BankLayouts;
        RamMemorySsaView? memory = reference.MemorySsa;
        var offsets = PeriodicOffsets(loop, token, fullBirSchedule && allocation is not null);
        // Count alternatives before folding. Header and latch intentionally
        // share a cycle after fusion even on a straight path.
        bool balancedBody = offsets.Count > offsets[loop.Latch] + 1;
        if (ii != offsets[loop.Latch] + (foldHeader ? 0 : 1) || ii is < 2 or > 1024 ||
            foldHeader && (!fullBirSchedule || allocation is null) ||
            plan.BirSha256 != reference.BirSha256 || loop.BirSha256 != reference.BirSha256 ||
            memory is null || memory.BirSha256 != reference.BirSha256 ||
            banks.IsDefaultOrEmpty || banks.Length > 4 || banks.Length != loop.Banks.Length ||
            memory.Blocks.IsDefault || memory.Sources.IsDefault || plan.Registers.IsDefaultOrEmpty)
            throw new InvalidDataException("Writeback requires the exact bounded BIR memory state.");

        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        if (phases[loop.Header].Phase != plan.HeaderPhase || phases[loop.Latch].Phase != plan.LatchPhase)
            throw new InvalidDataException("Writeback loop placement differs from its plan.");
        if (foldHeader)
        {
            foreach (string block in offsets.Keys.ToArray())
                offsets[block] = block == loop.Header ? ii - 1 : offsets[block] - 1;
        }

        HashSet<int> writtenBanks = new HashSet<int>();
        HashSet<string> registerIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string register in plan.Registers)
        {
            token.ThrowIfCancellationRequested();
            string[] parts = register.Split('_');
            if (parts.Length != 4 || parts[0] != "cw" || parts[1] != "mem" ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) ||
                !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                bank < 0 || bank >= banks.Length || banks[bank] is null || index < 0 || index >= banks[bank].Elements ||
                register != FormattableString.Invariant($"cw_mem_{bank}_{index}") || !registerIds.Add(register))
                throw new InvalidDataException("Invalid writeback register identity.");
            writtenBanks.Add(bank);
        }

        Dictionary<int, RamControlPhase> phaseByNumber = loop.Phases.ToDictionary(p => p.Phase);
        int accessCount = 0;
        HashSet<string> backingIds = new(StringComparer.Ordinal);
        HashSet<(int Phase, int Order)> accessIds = new();
        for (int i = 0; i < banks.Length; i++)
        {
            RamBankLayout? bank = banks[i];
            if (bank is null || bank.Ordinal != i || bank.Target != loop.Banks[i].Target ||
                string.IsNullOrWhiteSpace(bank.BackingRegion) || !backingIds.Add(bank.BackingRegion) ||
                bank.Offset != 0 || !RamAllocationPlan.SupportsBankDepth(bank.Elements) || bank.Accesses.IsDefault)
                throw new InvalidDataException("Invalid writeback bank layout.");
            accessCount = checked(accessCount + bank.Accesses.Length);
            if (accessCount > 512 || bank.Accesses.Any(a => a is null) ||
                bank.Accesses.Count(a => a.IsWrite) != loop.Banks[i].WriteCount ||
                bank.Accesses.Count(a => !a.IsWrite) != loop.Banks[i].ReadCount ||
                writtenBanks.Contains(i) != bank.Accesses.Any(a => a.IsWrite))
                throw new InvalidDataException("Writeback bank accesses differ from the loop witness.");
            foreach (RamBankAccess? access in bank.Accesses)
            {
                token.ThrowIfCancellationRequested();
                if (access is null || !phaseByNumber.ContainsKey(access.Phase) || access.Order < 0 ||
                    !accessIds.Add((access.Phase, access.Order)) ||
                    access.IsWrite && access.Phase != plan.LatchPhase ||
                    foldHeader && access.Phase == plan.HeaderPhase)
                    throw new InvalidDataException("Invalid writeback access.");
            }
        }

        if (fullBirSchedule)
            ValidateMemoryVersions(loop, banks, memory, accessCount, token);

        // JsonIgnore on the guard and required reads protects the legacy wire
        // format. Include them explicitly in this versioned problem identity.
        string birProjection = CompilerStageGraph.Hash("circuitweave.ram-writeback-bir/v2", new
        {
            Plan = plan, Loop = loop, Memory = memory,
            Banks = banks.Select(b => new
            {
                b.Target, b.BackingRegion, b.Ordinal, b.Offset, b.Elements, b.InitialVersion,
                Accesses = b.Accesses.Select(a => new
                {
                    a.Phase, a.Order, a.IndexValue, a.DataValue, a.InputVersion, a.OutputVersion,
                    a.GuardValueId, RequiredReadOrders = a.RequiredReadOrders.IsDefault
                        ? (ImmutableArray<int>?)null : a.RequiredReadOrders
                })
            })
        });
        ImmutableArray<ScheduleOperationProfile>.Builder operations = ImmutableArray.CreateBuilder<ScheduleOperationProfile>();
        ImmutableArray<ScheduleAssignment>.Builder assignments = ImmutableArray.CreateBuilder<ScheduleAssignment>();
        ImmutableArray<ScheduleDependence>.Builder edges = ImmutableArray.CreateBuilder<ScheduleDependence>();
        ImmutableArray<ScheduleResourceCapacity>.Builder resources = ImmutableArray.CreateBuilder<ScheduleResourceCapacity>();
        Dictionary<string, ResourceDescriptor> descriptors = new Dictionary<string, ResourceDescriptor>(StringComparer.Ordinal);
        string AddResource(string id, ResourceKind kind, string backing)
        {
            resources.Add(new(id, 1, 1));
            descriptors.Add(id, new(id, kind, ResourceTimeDomain.EnabledCycles, backing, 1));
            return id;
        }
        string AddOp(string id, int start, int latency, string resource)
        {
            operations.Add(new(id, latency, null, true, resource, 1));
            assignments.Add(new(id, start, resource, 0));
            return id;
        }
        // A register bank exposes one forwarded whole-bank image. Mutually
        // exclusive phases at the same offset sample that same image. Keep the
        // per-access BIR data, guards and order distinct from the physical issue.
        Dictionary<(int Bank, int Phase), string> imageIds = new();
        Dictionary<(int Phase, int Order), string> readImages = new();
        foreach (RamBankLayout bank in banks)
        {
            Dictionary<int, string> byOffset = new();
            foreach (var access in bank.Accesses.OrderBy(a => a.Phase))
            {
                string image = FormattableString.Invariant($"read:{bank.Ordinal}:{access.Phase}");
                if (offsets.TryGetValue(phaseByNumber[access.Phase].Block, out int cycle))
                {
                    byOffset.TryAdd(cycle, image);
                    image = byOffset[cycle];
                }
                imageIds[(bank.Ordinal, access.Phase)] = image;
                if (!access.IsWrite && !readImages.TryAdd((access.Phase, access.Order), image))
                    throw new InvalidDataException("Ambiguous writeback read identity.");
            }
        }
        foreach (RamBankLayout bank in banks)
        {
            token.ThrowIfCancellationRequested();
            string b = bank.Ordinal.ToString(CultureInfo.InvariantCulture);
            // The combinational muxes see an entire bank image in parallel.
            // One issue per occupied offset represents that image, including preservation
            // of untouched cells on guarded writes.
            List<string> bankReads = new List<string>();
            string? readResource = null;
            foreach (int phase in bank.Accesses.Select(a => a.Phase).Distinct()
                .OrderBy(p => offsets.GetValueOrDefault(phaseByNumber[p].Block, int.MaxValue)))
            {
                if (!offsets.TryGetValue(phaseByNumber[phase].Block, out int offset)) continue;
                readResource ??= AddResource("read:" + b, ResourceKind.MemoryReadPort,
                    "live-bank:" + b + ":forwarded");
                string read = imageIds[(bank.Ordinal, phase)];
                if (bankReads.Contains(read, StringComparer.Ordinal)) continue;
                bankReads.Add(AddOp(read, offset, 0, readResource));
            }
            if (!writtenBanks.Contains(bank.Ordinal)) continue;
            string capture = AddOp("capture:" + b, ii - 1, 1,
                AddResource("capture:" + b, ResourceKind.MemoryWritePort, "pending-bank:" + b));
            string commit = AddOp("commit:" + b, ii, 1,
                AddResource("commit:" + b, ResourceKind.MemoryWritePort, "live-bank:" + b));
            foreach (string read in bankReads)
            {
                edges.Add(new(read, capture, 0, 0, ScheduleDependenceKind.Control));
                edges.Add(new(capture, read, 1, 1, ScheduleDependenceKind.Value));
            }
            // A guarded write or its address/data may depend on a read from
            // another bank in the same phase. Preserve those producer edges.
            foreach (RamBankAccess? write in bank.Accesses.Where(a => a.IsWrite))
            {
                if (!offsets.ContainsKey(phaseByNumber[write.Phase].Block) || write.RequiredReadOrders.IsDefault)
                    continue;
                foreach (int order in write.RequiredReadOrders)
                {
                    if (!readImages.TryGetValue((write.Phase, order), out string? producer))
                        throw new InvalidDataException("Writeback read dependency is missing.");
                    if (!bankReads.Contains(producer, StringComparer.Ordinal) &&
                        !edges.Any(e => e.ProducerId == producer && e.ConsumerId == capture))
                        edges.Add(new(producer, capture, 0, 0, ScheduleDependenceKind.Value));
                }
            }
            edges.Add(new(capture, commit, 1, 0, ScheduleDependenceKind.Value));
            edges.Add(new(commit, capture, 1, 1, ScheduleDependenceKind.Control));
        }
        string problemIdentity = "ram-writeback:" + birProjection;
        string planPin = CompilerStageGraph.Hash(plan.Schema, plan);
        if (allocation is not null)
        {
            if (allocation.BirSha256 != reference.BirSha256 || !allocation.MatchesLoop(loop) ||
                allocation.Units.IsDefault || (allocation.Units.IsEmpty && !fullBirSchedule) ||
                allocation.MemorySchedule is not null ||
                allocation.Units.Any(unit => unit is null || unit.Timing is not null || unit.Uses.IsDefaultOrEmpty) ||
                !allocation.TryReservations(out _, out ImmutableDictionary<string, FunctionalUnitReservation>? bindings))
                throw new InvalidDataException("Writeback requires an exact unstaged allocation and combinational unit reservations.");

            // Header computations are cloned onto the latch edge by the folded
            // materializer. A shared selector still observes the original header
            // PC, so issuing a shared unit there would bypass its certified lane.
            if (foldHeader && allocation.Units.Any(unit => unit.Uses.Any(use => use.Phase == plan.HeaderPhase)))
                throw new InvalidDataException("Folded header cannot issue a shared functional unit.");

            ImmutableArray<RamChannelPool> pools = allocation.ChannelPools();
            foreach (RamChannelPool pool in pools)
            {
                string id = pool.ResourceId();
                resources.Add(new(id, pool.Capacity, 1));
                descriptors.Add(id, new(id, ResourceKind.FunctionalUnit, ResourceTimeDomain.EnabledCycles,
                    id, pool.Capacity));
            }

            // Each operation is a concrete issue of the retained physical unit.
            // Assign stable bounded operation names and bind the actual lane.
            Dictionary<string, (string Id, int Phase)> producers = new Dictionary<string, (string Id, int Phase)>(StringComparer.Ordinal);
            Dictionary<(int Phase, string Value), string> readsByValue = new Dictionary<(int Phase, string Value), string>();
            foreach (RamBankLayout bank in banks)
                foreach (RamBankAccess? access in bank.Accesses.Where(a => !a.IsWrite))
                    if (!readsByValue.TryAdd((access.Phase, access.DataValue), readImages[(access.Phase, access.Order)]))
                        throw new InvalidDataException("Ambiguous shared writeback read value.");
            List<(RamUnitUse Use, string Id)> issues = new List<(RamUnitUse Use, string Id)>();
            // The retained PC mux selects one operand pair for each physical
            // unit. Equal offsets in distinct balanced phases are alternatives,
            // not concurrent issues. Never merge different units on a lane.
            Dictionary<(string Resource, int Lane, int Cycle), (string Unit, string Id)> laneIssues = new();
            bool combinedIssues = false;
            int issue = 0;
            foreach (RamSharedUnit unit in allocation.Units)
                foreach (RamUnitUse use in unit.Uses)
                {
                    token.ThrowIfCancellationRequested();
                    string id = FormattableString.Invariant($"fu:{issue++}");
                    if (use.IssueOffset != 0 || !phaseByNumber.TryGetValue(use.Phase, out RamControlPhase? phase) ||
                        !bindings.TryGetValue(use.Result, out FunctionalUnitReservation? binding) ||
                        binding.ResultLatency != 0 || binding.Occupancy != 1 || binding.IssueInterval != 1)
                        throw new InvalidDataException("Invalid combinational shared-unit issue.");
                    if (!offsets.TryGetValue(phase.Block, out int offset)) continue;
                    bool physicalIssue = true;
                    if (balancedBody)
                    {
                        var key = (binding.ResourceId, binding.Instance, offset);
                        if (laneIssues.TryGetValue(key, out var existing))
                        {
                            // TryReservations checks strictly increasing, unique
                            // use phases per unit. RequireSharedUses checks both
                            // operands and the exact BIR identity of every use.
                            if (existing.Unit != unit.Id)
                                throw ProfileLimit("Balanced writeback has conflicting shared units on one lane and cycle.");
                            id = existing.Id;
                            physicalIssue = false;
                            combinedIssues = true;
                        }
                        else laneIssues.Add(key, (unit.Id, id));
                    }
                    if (!producers.TryAdd(use.Result, (id, use.Phase)))
                        throw new InvalidDataException("Ambiguous shared-unit result.");
                    issues.Add((use, id));
                    if (!physicalIssue) continue;
                    operations.Add(new(id, 0, null, true, binding.ResourceId, 1));
                    assignments.Add(new(id, offset, binding.ResourceId, binding.Instance));
                }
            if (issues.Count == 0 && !allocation.Units.IsEmpty && !fullBirSchedule)
                throw new InvalidDataException("No periodic shared-unit issue.");
            // Alternatives can share a physical predecessor (including a
            // forwarded bank image). Preserve every distinct dependency.
            HashSet<ScheduleDependence>? physicalEdges = combinedIssues ? new() : null;
            void IssueEdge(ScheduleDependence edge)
            {
                if (physicalEdges is null || physicalEdges.Add(edge)) edges.Add(edge);
            }
            foreach ((RamUnitUse? use, string? consumer) in issues)
            {
                token.ThrowIfCancellationRequested();
                foreach (string operand in new[] { use.Left, use.Right }.Distinct(StringComparer.Ordinal))
                {
                    if (producers.TryGetValue(operand, out (string Id, int Phase) producer) && producer.Phase == use.Phase)
                        IssueEdge(new(producer.Id, consumer, 0, 0, ScheduleDependenceKind.Value));
                    if (readsByValue.TryGetValue((use.Phase, operand), out string? read))
                        IssueEdge(new(read, consumer, 0, 0, ScheduleDependenceKind.Value));
                }
            }
            foreach (RamBankLayout bank in banks)
                foreach (RamBankAccess? write in bank.Accesses.Where(a => a.IsWrite))
                {
                    if (!offsets.ContainsKey(phaseByNumber[write.Phase].Block)) continue;
                    string capture = FormattableString.Invariant($"capture:{bank.Ordinal}");
                    foreach (string? operand in new[] { write.IndexValue, write.DataValue, write.GuardValueId }
                        .Distinct(StringComparer.Ordinal))
                        if (operand is not null && producers.TryGetValue(operand, out (string Id, int Phase) producer) &&
                            producer.Phase == write.Phase &&
                            !edges.Any(e => e.ProducerId == producer.Id && e.ConsumerId == capture))
                            edges.Add(new(producer.Id, capture, 0, 0, ScheduleDependenceKind.Value));
                }
            if (fullBirSchedule)
            {
                ImmutableArray<RamPhaseOperation> phaseOperations = reference.GetPhaseOperations(token);
                if (phaseOperations.IsDefaultOrEmpty || phaseOperations.Length > 1024 ||
                    phaseOperations.Any(operation => operation is null || !phaseByNumber.ContainsKey(operation.Phase)))
                    throw new InvalidDataException("Full BIR writeback requires bounded checked phase dataflow.");
                if (issues.Count == 0 && !allocation.Units.IsEmpty)
                {
                    if (loop.Entry != loop.Preheader || phases.Count != offsets.Count + 2 ||
                        !phases.TryGetValue(loop.Entry, out var entry) || entry.Phase != 1 ||
                        entry.TrueTarget != loop.Header || entry.FalseTarget is not null ||
                        phases[loop.Header].FalseTarget is not { } exitId || !phases.TryGetValue(exitId, out var exit) ||
                        exit.TrueTarget is not null || exit.FalseTarget is not null)
                        throw new InvalidDataException("Nonperiodic sharing requires an entry preheader and terminal exit.");
                    if (allocation.Units.Any(unit => unit.Uses.Length != 2 ||
                        unit.Uses[0].Phase != entry.Phase || unit.Uses[1].Phase != exit.Phase))
                        throw new InvalidDataException("Shared unit must issue once at entry and once at exit.");
                }
                if (!allocation.Units.IsEmpty)
                    RequireSharedUses(allocation, phaseOperations, token);
                RamControlPhase[] orderedPhases = phaseByNumber.Values.Where(phase => offsets.ContainsKey(phase.Block))
                    .OrderBy(phase => foldHeader && phase.Phase == plan.HeaderPhase ? -1 : offsets[phase.Block]).ToArray();
                RamPhaseOperation[] periodic = phaseOperations.Where(operation => offsets.ContainsKey(phaseByNumber[operation.Phase].Block))
                    .OrderBy(operation => foldHeader && operation.Phase == plan.HeaderPhase
                        ? -1 : offsets[phaseByNumber[operation.Phase].Block]).ThenBy(operation => operation.Order).ToArray();
                if (periodic.Length == 0 || periodic.Any(operation => operation.Order < 0 ||
                    operation.InputOrders.IsDefault || string.IsNullOrWhiteSpace(operation.Opcode)))
                    throw new InvalidDataException("Invalid periodic BIR operation inventory.");
                if (operations.Count + orderedPhases.Length + periodic.Length > 1024)
                    throw ProfileLimit("Full BIR writeback exceeds the periodic operation bound.");

                string PhaseId(int phase) => FormattableString.Invariant($"phase:{phase}");
                Dictionary<int, (int Phase, int Distance, int Separation)> nextPhases = new Dictionary<int, (int Phase, int Distance, int Separation)>();
                Dictionary<int, int> alternatives = new();
                foreach (var control in orderedPhases)
                    if (control.Block != loop.Header && control.FalseTarget is { } other)
                        alternatives.Add(control.Phase, phases[other].Phase);
                for (int i = 0; i < orderedPhases.Length; i++)
                {
                    int phase = orderedPhases[i].Phase;
                    int next = phases[orderedPhases[i].TrueTarget!].Phase;
                    int distance = (foldHeader ? phase == plan.HeaderPhase : phase == plan.LatchPhase) ? 1 : 0;
                    int separation = foldHeader && phase == plan.LatchPhase ? 0 : 1;
                    nextPhases.Add(phase, (next, distance, separation));
                    operations.Add(new(PhaseId(phase), separation, null, true, null, 0));
                    assignments.Add(new(PhaseId(phase), offsets[orderedPhases[i].Block], null, null));
                    edges.Add(new(PhaseId(phase), PhaseId(next), separation, distance, ScheduleDependenceKind.Control));
                    if (alternatives.TryGetValue(phase, out int alternative))
                        edges.Add(new(PhaseId(phase), PhaseId(alternative), separation, distance, ScheduleDependenceKind.Control));
                }

                Dictionary<(int Phase, int Order), (int Ordinal, RamBankAccess Access)> accessRows = banks.SelectMany(bank => bank.Accesses.Select(access => (bank.Ordinal, Access: access)))
                    .Where(row => nextPhases.ContainsKey(row.Access.Phase))
                    .ToDictionary(row => (row.Access.Phase, row.Access.Order));
                HashSet<(int Phase, int Order)> seen = new HashSet<(int Phase, int Order)>();
                HashSet<string> usedSharedResults = new HashSet<string>(StringComparer.Ordinal);
                Dictionary<(int Phase, string Value), int> phaseResults = new Dictionary<(int Phase, string Value), int>();
                Dictionary<(int Phase, int Bank), int> lastWrites = new();
                Dictionary<(int Phase, int Bank), List<int>> pendingReads = new();
                HashSet<(int Phase, string Value)> carriedInputs = new();
                HashSet<string> headerInputs = new HashSet<string>(StringComparer.Ordinal);
                foreach (RamPhaseOperation operation in periodic)
                {
                    token.ThrowIfCancellationRequested();
                    if (operation.ResultId is { } result && !phaseResults.TryAdd((operation.Phase, result), operation.Order))
                        throw new InvalidDataException("Full BIR writeback redefines a phase value.");
                }
                foreach (RamPhaseOperation? operation in periodic)
                {
                    token.ThrowIfCancellationRequested();
                    int phase = operation.Phase;
                    string id = BirId(phase, operation.Order);
                    if (!seen.Add((phase, operation.Order)))
                        throw new InvalidDataException("Full BIR writeback contains duplicate operation identity.");
                    if (!operation.ScalarOperands.IsDefault)
                    {
                        if (operation.Bank is not null || operation.IsWrite || operation.ResultId is null ||
                            (operation.Opcode == "Constant") != operation.ScalarConstantBits.HasValue ||
                            operation.ScalarConversion is not null && operation.Opcode != "Convert")
                            throw new InvalidDataException("Full BIR writeback has inconsistent scalar operation details.");
                        SortedSet<int> inputs = new SortedSet<int>();
                        foreach (string operand in operation.ScalarOperands)
                        {
                            token.ThrowIfCancellationRequested();
                            if (string.IsNullOrWhiteSpace(operand))
                                throw new InvalidDataException("Full BIR writeback has an invalid scalar operand.");
                            if (phaseResults.TryGetValue((phase, operand), out int producerOrder))
                                inputs.Add(producerOrder);
                            else
                                carriedInputs.Add((phase, operand));
                        }
                        if (!inputs.SequenceEqual(operation.InputOrders))
                            throw new InvalidDataException("Full BIR writeback scalar operands differ from the phase dependencies.");
                    }
                    operations.Add(new(id, 0, null, true, null, 0));
                    assignments.Add(new(id, offsets[phaseByNumber[phase].Block], null, null));
                    edges.Add(new(PhaseId(phase), id, 0, 0, ScheduleDependenceKind.Control));
                    (int Phase, int Distance, int Separation) successor = nextPhases[phase];
                    edges.Add(new(id, PhaseId(successor.Phase), successor.Separation, successor.Distance,
                        ScheduleDependenceKind.Control));

                    if (alternatives.TryGetValue(phase, out int alternativePhase))
                        edges.Add(new(id, PhaseId(alternativePhase), successor.Separation, successor.Distance,
                            ScheduleDependenceKind.Control));

                    // A shared issue computes the value described by the BIR row. Its
                    // actual input dependencies reach the physical issue before the result.
                    string consumer = id;
                    if (operation.ResultId is { } result && producers.TryGetValue(result, out (string Id, int Phase) physical))
                    {
                        if (physical.Phase != phase || operation.Bank is not null || !usedSharedResults.Add(result))
                            throw new InvalidDataException("Full BIR writeback has an ambiguous shared-unit result.");
                        consumer = physical.Id;
                        edges.Add(new(PhaseId(phase), consumer, 0, 0, ScheduleDependenceKind.Control));
                        edges.Add(new(consumer, id, 0, 0, ScheduleDependenceKind.Value));
                    }
                    foreach (int input in operation.InputOrders)
                    {
                        if (input >= operation.Order || !seen.Contains((phase, input)))
                            throw new InvalidDataException("Full BIR writeback references an unavailable phase value.");
                        edges.Add(new(BirId(phase, input), consumer, 0, 0, ScheduleDependenceKind.Control));
                    }

                    if (operation.Bank is int bank)
                    {
                        if (!accessRows.Remove((phase, operation.Order), out (int Ordinal, RamBankAccess Access) access) || bank != access.Ordinal ||
                            operation.IsWrite != access.Access.IsWrite ||
                            operation.ResultId != (operation.IsWrite ? null : access.Access.DataValue))
                            throw new InvalidDataException("Full BIR writeback differs from the checked memory effects.");
                        // Reconstruct the ordered bank hazards instead of trusting
                        // the producer's list of edges. Extra inputs (e.g. hold) remain legal.
                        var key = (phase, bank);
                        if (!pendingReads.TryGetValue(key, out var reads))
                            pendingReads.Add(key, reads = []);
                        if (lastWrites.TryGetValue(key, out int priorWrite) && !operation.InputOrders.Contains(priorWrite) ||
                            operation.IsWrite && reads.Any(read => !operation.InputOrders.Contains(read)))
                            throw new InvalidDataException($"Missing ordered RAM dependency in bank {bank}, phase {phase}.");
                        if (operation.IsWrite)
                        {
                            reads.Clear();
                            lastWrites[key] = operation.Order;
                        }
                        else reads.Add(operation.Order);

                        void RequireOperand(string value)
                        {
                            if (string.IsNullOrWhiteSpace(value))
                                throw new InvalidDataException("Missing writeback memory operand.");
                            if (phaseResults.TryGetValue((phase, value), out int definition))
                            {
                                if (!operation.InputOrders.Contains(definition))
                                    throw new InvalidDataException("Memory operand lacks its phase producer.");
                            }
                            else
                                carriedInputs.Add((phase, value));
                        }
                        RequireOperand(access.Access.IndexValue);
                        if (access.Access.GuardValueId is { } guard) RequireOperand(guard);
                        if (operation.IsWrite) RequireOperand(access.Access.DataValue);
                        // Each individual access depends on its forwarded bank image. The
                        // image resource represents a whole bank, separate from read results.
                        string image = imageIds[(bank, phase)];
                        edges.Add(new(image, id, 0, 0, ScheduleDependenceKind.Value));
                        if (operation.IsWrite)
                            edges.Add(new(id, FormattableString.Invariant($"capture:{bank}"), 0, 0, ScheduleDependenceKind.Control));
                    }
                    else if (operation.IsWrite || accessRows.ContainsKey((phase, operation.Order)))
                        throw new InvalidDataException("Full BIR writeback has an unbound memory operation.");
                    if (edges.Count > 16384)
                        throw ProfileLimit("Full BIR writeback exceeds the periodic dependence bound.");
                }
                if (accessRows.Count != 0 || usedSharedResults.Count != producers.Count)
                    throw new InvalidDataException("Full BIR writeback omits a memory effect or shared-unit issue.");
                ImmutableArray<RamPhaseTransfer> phaseTransfers = foldedControl?.Transfers ?? reference.GetPhaseTransfers(token);
                if (phaseTransfers.IsDefault)
                    throw new InvalidDataException("Full BIR writeback lacks checked phase transfers.");
                if (phaseTransfers.Length > 16384)
                    throw ProfileLimit("Full BIR writeback exceeds the phase transfer bound.");
                HashSet<(int Producer, int Consumer, string Argument)> transferIds = new HashSet<(int Producer, int Consumer, string Argument)>();
                HashSet<ScheduleDependence> valueEdges = new HashSet<ScheduleDependence>();
                Dictionary<(int Phase, int Order), RamPhaseOperation> periodicOperations = periodic.ToDictionary(operation => (operation.Phase, operation.Order));
                foreach (RamPhaseTransfer? transfer in phaseTransfers)
                {
                    token.ThrowIfCancellationRequested();
                    if (transfer is null || !phaseByNumber.ContainsKey(transfer.ProducerPhase) ||
                        !phaseByNumber.ContainsKey(transfer.ConsumerPhase) || string.IsNullOrWhiteSpace(transfer.ArgumentId) ||
                        string.IsNullOrWhiteSpace(transfer.IncomingValueId) ||
                        !transferIds.Add((transfer.ProducerPhase, transfer.ConsumerPhase, transfer.ArgumentId)))
                        throw new InvalidDataException("Full BIR writeback has an invalid SSA phase transfer.");
                    if (foldHeader && (transfer.ProducerPhase == plan.HeaderPhase || transfer.ConsumerPhase == plan.HeaderPhase ||
                        balancedBody && nextPhases.ContainsKey(transfer.ConsumerPhase)) &&
                        transfer.ArgumentOrdinal is not >= 0)
                        throw new InvalidDataException("Folded-header placement requires physical phi identities.");
                    // Preheader and exit transfers are part of the checked BIR identity,
                    // while the calendar represents only repeating loop edges.
                    if (!nextPhases.TryGetValue(transfer.ProducerPhase, out (int Phase, int Distance, int Separation) next) ||
                        !nextPhases.ContainsKey(transfer.ConsumerPhase)) continue;
                    if (next.Phase != transfer.ConsumerPhase &&
                        (!alternatives.TryGetValue(transfer.ProducerPhase, out int alternate) || alternate != transfer.ConsumerPhase))
                        throw new InvalidDataException("Full BIR writeback contains a noncanonical carried SSA edge.");
                    string producer = PhaseId(transfer.ProducerPhase);
                    int latency = next.Separation;
                    if (transfer.ProducerOrder is int order)
                    {
                        if (!periodicOperations.TryGetValue((transfer.ProducerPhase, order), out RamPhaseOperation? source) ||
                            source.ResultId != transfer.IncomingValueId)
                            throw new InvalidDataException("Full BIR writeback cannot bind an SSA transfer source.");
                        producer = BirId(transfer.ProducerPhase, order);
                        latency = 0;
                    }
                    else
                    {
                        // A forwarded block argument must itself be bound on the
                        // preceding edge. A local definition needs its exact order.
                        if (phaseResults.ContainsKey((transfer.ProducerPhase, transfer.IncomingValueId)))
                            throw new InvalidDataException("A periodic SSA transfer omits its producer order.");
                        carriedInputs.Add((transfer.ProducerPhase, transfer.IncomingValueId));
                    }
                    // The phase control edge supplies the one-edge register timing.
                    // Retain a value edge for the exact producer and carried distance.
                    ScheduleDependence valueEdge = new ScheduleDependence(producer, PhaseId(transfer.ConsumerPhase), latency,
                        next.Distance, ScheduleDependenceKind.Value);
                    if (valueEdges.Add(valueEdge)) edges.Add(valueEdge);
                    if (edges.Count > 16384)
                        throw ProfileLimit("Full BIR writeback exceeds the periodic dependence bound.");
                }
                ImmutableArray<RamPhaseBranch> branches = foldedControl?.Branches ?? reference.GetPhaseBranches(token);
                if (branches.IsDefaultOrEmpty)
                    throw new InvalidDataException("Full BIR writeback lacks checked branch identity.");
                if (branches.Length > 32)
                    throw ProfileLimit("Full BIR writeback exceeds the branch inventory bound.");
                HashSet<int> branchPhases = new HashSet<int>();
                int periodicBranches = 0;
                foreach (RamPhaseBranch? branch in branches)
                {
                    token.ThrowIfCancellationRequested();
                    if (branch is null || !branchPhases.Add(branch.Phase) || string.IsNullOrWhiteSpace(branch.ConditionValueId) ||
                        !phaseByNumber.TryGetValue(branch.Phase, out RamControlPhase? control) ||
                        !phaseByNumber.TryGetValue(branch.TruePhase, out RamControlPhase? whenTrue) ||
                        !phaseByNumber.TryGetValue(branch.FalsePhase, out RamControlPhase? whenFalse) ||
                        control.TrueTarget != whenTrue.Block || control.FalseTarget != whenFalse.Block)
                        throw new InvalidDataException("Full BIR writeback has an invalid branch identity.");
                    if (!nextPhases.TryGetValue(branch.Phase, out (int Phase, int Distance, int Separation) next)) continue;
                    if (next.Phase != branch.TruePhase || (branch.Phase == plan.HeaderPhase
                        ? nextPhases.ContainsKey(branch.FalsePhase)
                        : !alternatives.TryGetValue(branch.Phase, out int otherPhase) || otherPhase != branch.FalsePhase))
                        throw new InvalidDataException("Full BIR writeback requires the checked conditional loop header.");
                    if (foldHeader && branch.Phase == plan.HeaderPhase && !branch.HeaderFusionEligible)
                        throw new InvalidDataException("The checked BIR does not support evaluating the next header at the latch.");
                    periodicBranches++;
                    string producer = PhaseId(branch.Phase);
                    int latency = 1;
                    if (branch.ProducerOrder is int order)
                    {
                        if (!periodicOperations.TryGetValue((branch.Phase, order), out RamPhaseOperation? source) ||
                            source.ResultId != branch.ConditionValueId)
                            throw new InvalidDataException("Full BIR writeback cannot bind the branch condition source.");
                        producer = BirId(branch.Phase, order);
                        latency = 0;
                    }
                    else
                        carriedInputs.Add((branch.Phase, branch.ConditionValueId));
                    ScheduleDependence branchEdge = new ScheduleDependence(producer, PhaseId(next.Phase), latency,
                        next.Distance, ScheduleDependenceKind.Value);
                    if (valueEdges.Add(branchEdge)) edges.Add(branchEdge);
                    if (branch.Phase != plan.HeaderPhase)
                    {
                        ScheduleDependence otherEdge = new(producer, PhaseId(branch.FalsePhase), latency,
                            next.Distance, ScheduleDependenceKind.Value);
                        if (valueEdges.Add(otherEdge)) edges.Add(otherEdge);
                    }
                }
                if (periodicBranches != 1 + alternatives.Count)
                    throw new InvalidDataException("Full BIR writeback requires all periodic branch identities.");
                // An address, predicate or stored value entering via a phi must
                // have a transfer on the periodic path, including the loop backedge.
                var priorPhases = nextPhases.Select(pair => (From: pair.Key, To: pair.Value.Phase))
                    .Concat(alternatives.Select(pair => (From: pair.Key, To: pair.Value)))
                    .ToLookup(edge => edge.To, edge => edge.From);
                if (alternatives.Count != 0)
                {
                    // A join's physical argument slot and logical id must form a
                    // bijection, with exactly one value on each incoming edge.
                    HashSet<(int Phase, int Ordinal)> slots = new();
                    foreach (var group in phaseTransfers.Where(t => priorPhases[t.ConsumerPhase].Skip(1).Any())
                                 .GroupBy(t => (t.ConsumerPhase, t.ArgumentId)))
                    {
                        token.ThrowIfCancellationRequested();
                        if (group.First().ArgumentOrdinal is not int ordinal || ordinal < 0 ||
                            !slots.Add((group.Key.ConsumerPhase, ordinal)) ||
                            group.Any(t => t.ArgumentOrdinal != ordinal) ||
                            !priorPhases[group.Key.ConsumerPhase].ToHashSet().SetEquals(group.Select(t => t.ProducerPhase)))
                            throw new InvalidDataException("Writeback join requires a unique phi slot and every incoming value.");
                    }
                }
                foreach (var input in carriedInputs)
                {
                    token.ThrowIfCancellationRequested();
                    if (phaseResults.ContainsKey(input) ||
                        !priorPhases.Contains(input.Phase) || priorPhases[input.Phase].Any(from =>
                            !transferIds.Contains((from, input.Phase, input.Value))))
                        throw new InvalidDataException("Missing or ambiguous periodic SSA transfer for a writeback operand.");
                    if (input.Phase == plan.HeaderPhase) headerInputs.Add(input.Value);
                }
                if (headerInputs.Count != 0)
                {
                    int preheaderPhase = loop.Phases.Single(phase => phase.Block == loop.Preheader).Phase;
                    foreach (string input in headerInputs)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!transferIds.Contains((preheaderPhase, plan.HeaderPhase, input)) ||
                            !transferIds.Contains((plan.LatchPhase, plan.HeaderPhase, input)))
                            throw new InvalidDataException("Full BIR writeback header operand lacks a preheader or latch transfer.");
                    }
                }
                var addresses = new RamInductionAddress(loop, phaseOperations, phaseTransfers, token,
                    alternatives.Count == 0 ? null : offsets, branches);
                RefinePhaseMemoryOrder(banks, periodicOperations, addresses, edges, token);
                if (edges.Count > 16384)
                    throw ProfileLimit("Full BIR writeback exceeds the periodic dependence bound.");
                if (loop.MaximumIterations > 1)
                    AddCarriedBankOrders(banks, periodicOperations, readImages, addresses, assignments, edges, token);
                if (edges.Count > 16384)
                    throw ProfileLimit("Full BIR writeback exceeds the periodic dependence bound.");
                string fullSchema = allocation.Units.IsEmpty
                    ? "circuitweave.ram-writeback-full-bir/v5" : "circuitweave.ram-writeback-full-bir/v4";
                var fullProjection = new { Plan = planPin, Bir = birProjection, Allocation = allocation,
                    Operations = phaseOperations, Transfers = phaseTransfers, Branches = branches };
                string fullPin = foldHeader
                    ? CompilerStageGraph.Hash("circuitweave.ram-writeback-folded-header/v1", new
                    {
                        Projection = fullProjection,
                        Scalars = phaseOperations.Where(operation => operation.Phase == plan.HeaderPhase)
                            .Select(operation => new
                            {
                                operation.Order, operation.ScalarOperands,
                                Constant = operation.ScalarConstantBits?.ToString(CultureInfo.InvariantCulture),
                                operation.ScalarConversion
                            }),
                        PhiOrdinals = phaseTransfers.Where(transfer =>
                                transfer.ProducerPhase == plan.HeaderPhase || transfer.ConsumerPhase == plan.HeaderPhase ||
                                balancedBody && nextPhases.ContainsKey(transfer.ConsumerPhase))
                            .Select(transfer => transfer.ArgumentOrdinal),
                        Phases = orderedPhases.Select(phase => new { phase.Phase, Cycle = offsets[phase.Block] })
                    })
                    : CompilerStageGraph.Hash(fullSchema, fullProjection);
                problemIdentity = "ram-writeback:" + fullPin;
            }
            if (operations.Count > 1024 || resources.Count > 128 || edges.Count > 16384)
                throw ProfileLimit("Writeback exceeds the schedule verifier bounds.");
            if (!fullBirSchedule)
            {
                string sharedPin = CompilerStageGraph.Hash("circuitweave.ram-writeback-shared-bir/v3",
                    new { Plan = planPin, Bir = birProjection, Allocation = allocation });
                problemIdentity = "ram-writeback:" + sharedPin;
            }
        }
        ScheduleProblemInput problem = new ScheduleProblemInput(problemIdentity, 0, ii,
            operations.ToImmutable(), edges.ToImmutable(), resources.ToImmutable());
        return (planPin, problem, descriptors, assignments.ToImmutable());
    }

    private static string BirId(int phase, int order) => FormattableString.Invariant($"bir:{phase}:{order}");

    private static void AddCarriedBankOrders(ImmutableArray<RamBankLayout> banks,
        Dictionary<(int Phase, int Order), RamPhaseOperation> operations,
        Dictionary<(int Phase, int Order), string> readImages, RamInductionAddress addresses,
        ImmutableArray<ScheduleAssignment>.Builder assignments, ImmutableArray<ScheduleDependence>.Builder edges,
        CancellationToken token)
    {
        Dictionary<string, int> starts = new(StringComparer.Ordinal);
        foreach (ScheduleAssignment assignment in assignments)
            if (!starts.TryAdd(assignment.OperationId, assignment.StartCycle))
                throw new InvalidDataException("Ambiguous issue cycle in the bank calendar.");
        // Snapshot the physical order before adding any derived distance edges.
        // A speculative address proof cannot supply its own fallback.
        HashSet<ScheduleDependence> physicalOrder = edges.ToHashSet();
        foreach (RamBankLayout bank in banks)
        {
            token.ThrowIfCancellationRequested();
            var accesses = bank.Accesses.Where(a => operations.ContainsKey((a.Phase, a.Order))).ToArray();
            if (!accesses.Any(a => a.IsWrite)) continue;
            string capture = FormattableString.Invariant($"capture:{bank.Ordinal}");
            string commit = FormattableString.Invariant($"commit:{bank.Ordinal}");
            foreach (RamBankAccess access in accesses)
            {
                token.ThrowIfCancellationRequested();
                string? physical = access.IsWrite ? capture : readImages.GetValueOrDefault((access.Phase, access.Order));
                if (physical is null || !starts.TryGetValue(physical, out int issue) ||
                    !starts.TryGetValue(BirId(access.Phase, access.Order), out int logical) || issue != logical)
                    throw new InvalidDataException("Bank carried order requires the BIR access and its physical issue in the same cycle.");
            }
            Dictionary<(string Producer, string Consumer), int> nearest = new();
            bool checkedFallback = false;
            foreach (RamBankAccess from in accesses)
            foreach (RamBankAccess to in accesses)
            {
                token.ThrowIfCancellationRequested();
                if (!from.IsWrite && !to.IsWrite) continue;
                if (!addresses.TryMinimumPositiveDistance(from, to, bank.Elements, out int? proven))
                {
                    if (checkedFallback) continue;
                    // Pending capture forwards to the following read (RAW).
                    // Reads precede capture (WAR) and the old commit must
                    // precede the next capture (WAW), even for an opaque index.
                    if (!physicalOrder.Contains(new(capture, commit, 1, 0, ScheduleDependenceKind.Value)) ||
                        !physicalOrder.Contains(new(commit, capture, 1, 1, ScheduleDependenceKind.Control)))
                        throw new InvalidDataException("Unproved RAM distance requires complete bank capture and commit order.");
                    foreach (var read in accesses)
                    {
                        if (read.IsWrite) continue;
                        string image = readImages[(read.Phase, read.Order)];
                        if (!physicalOrder.Contains(new(image, capture, 0, 0, ScheduleDependenceKind.Control)) ||
                            !physicalOrder.Contains(new(capture, image, 1, 1, ScheduleDependenceKind.Value)))
                            throw new InvalidDataException("Unproved RAM distance requires ordered reads and pending-image forwarding.");
                    }
                    checkedFallback = true;
                    continue;
                }
                if (proven is not int distance) continue;

                // In the required placement every read shares its image issue
                // cycle, and all writes share the latch cycle with capture.
                // RAW uses forwarding, WAR targets capture, WAW starts at commit.
                string producer = !from.IsWrite ? readImages[(from.Phase, from.Order)] :
                    to.IsWrite ? commit : capture;
                string consumer = to.IsWrite ? capture : readImages[(to.Phase, to.Order)];
                var key = (producer, consumer);
                // With one cycle of separation and positive II, the shortest
                // distance is the strongest constraint for these endpoints.
                if (!nearest.TryGetValue(key, out int prior) || distance < prior)
                    nearest[key] = distance;
            }

            foreach (var pair in nearest.OrderBy(e => e.Key.Producer, StringComparer.Ordinal)
                .ThenBy(e => e.Key.Consumer, StringComparer.Ordinal))
                edges.Add(new(pair.Key.Producer, pair.Key.Consumer, 1, pair.Value, ScheduleDependenceKind.EffectOrder));
        }
    }

    private static void RefinePhaseMemoryOrder(ImmutableArray<RamBankLayout> banks,
        Dictionary<(int Phase, int Order), RamPhaseOperation> operations, RamInductionAddress addresses,
        ImmutableArray<ScheduleDependence>.Builder edges, CancellationToken token)
    {
        HashSet<ScheduleDependence> removed = new();
        List<ScheduleDependence> restored = new();
        foreach (RamBankLayout bank in banks)
        foreach (var phase in bank.Accesses.Where(a => operations.ContainsKey((a.Phase, a.Order))).GroupBy(a => a.Phase))
        {
            token.ThrowIfCancellationRequested();
            RamBankAccess[] rows = phase.OrderBy(a => a.Order).ToArray();
            string[] ids = rows.Select(a => BirId(a.Phase, a.Order)).ToArray();
            List<int> reads = new();
            int lastWrite = -1;
            bool refined = false;
            for (int i = 0; i < rows.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                RamBankAccess access = rows[i];
                void DropIfDisjoint(int previous)
                {
                    if (addresses.MayOverlapInPhase(rows[previous], access, bank.Elements)) return;
                    refined |= removed.Add(new(ids[previous], ids[i], 0, 0, ScheduleDependenceKind.Control));
                }

                // A write has no SSA result. Its edge into the next bank access
                // is from the conservative memory order, never a scalar input.
                if (lastWrite >= 0) DropIfDisjoint(lastWrite);
                if (!access.IsWrite)
                {
                    reads.Add(i);
                    continue;
                }
                foreach (int previous in reads)
                {
                    RamBankAccess read = rows[previous];
                    if (read.DataValue == access.IndexValue || read.DataValue == access.DataValue ||
                        read.DataValue == access.GuardValueId || access.RequiredReadOrders.IsDefault ||
                        access.RequiredReadOrders.Contains(read.Order)) continue;
                    DropIfDisjoint(previous);
                }
                reads.Clear();
                lastWrite = i;
            }
            if (!refined) continue;

            // Removing a bank-order edge can expose an older overlapping
            // access hidden behind a disjoint write. Rebuild that order using
            // the remaining direct edges and explicitly restore uncovered pairs.
            Dictionary<int, int> byOrder = Enumerable.Range(0, rows.Length).ToDictionary(i => rows[i].Order);
            BitArray[] predecessors = new BitArray[rows.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                RamBankAccess access = rows[i];
                BitArray covered = new(rows.Length);
                predecessors[i] = covered;
                foreach (int input in operations[(access.Phase, access.Order)].InputOrders)
                {
                    if (!byOrder.TryGetValue(input, out int from) ||
                        removed.Contains(new(ids[from], ids[i], 0, 0, ScheduleDependenceKind.Control))) continue;
                    covered.Or(predecessors[from]);
                    covered[from] = true;
                }
                for (int from = i - 1; from >= 0; from--)
                {
                    if (covered[from] || !rows[from].IsWrite && !access.IsWrite ||
                        !addresses.MayOverlapInPhase(rows[from], access, bank.Elements)) continue;
                    restored.Add(new(ids[from], ids[i], 0, 0, ScheduleDependenceKind.Control));
                    covered.Or(predecessors[from]);
                    covered[from] = true;
                }
            }
        }
        if (removed.Count == 0) return;
        int remaining = 0;
        for (int i = 0; i < edges.Count; i++)
            if (!removed.Contains(edges[i])) edges[remaining++] = edges[i];
        edges.Count = remaining;
        edges.AddRange(restored);
    }

    private static void ValidateMemoryVersions(RamLoopBound loop, ImmutableArray<RamBankLayout> banks,
        RamMemorySsaView memory, int accessCount, CancellationToken token)
    {
        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(phase => phase.Block, StringComparer.Ordinal);
        int blockCount = phases.Count * banks.Length;
        if (memory.Blocks.Length != blockCount || memory.Sources.Length > banks.Length + blockCount + accessCount)
            throw new InvalidDataException("Writeback memory SSA differs from the bounded block and access inventory.");
        Dictionary<string, List<string>> predecessors = phases.Keys.ToDictionary(block => block, _ => new List<string>(), StringComparer.Ordinal);
        foreach (RamControlPhase phase in loop.Phases)
        {
            if (phase.TrueTarget is { } yes) predecessors[yes].Add(phase.Block);
            if (phase.FalseTarget is { } no) predecessors[no].Add(phase.Block);
        }
        HashSet<string> targets = banks.Select(bank => bank.Target).ToHashSet(StringComparer.Ordinal);
        Dictionary<(string Block, string Target), RamBlockMemory> blocks = new Dictionary<(string Block, string Target), RamBlockMemory>();
        foreach (RamBlockMemory? row in memory.Blocks)
        {
            token.ThrowIfCancellationRequested();
            if (row is null || row.Block is null || row.Target is null || !phases.ContainsKey(row.Block) ||
                !targets.Contains(row.Target) || !blocks.TryAdd((row.Block, row.Target), row))
                throw new InvalidDataException("Writeback memory SSA has an invalid block or target.");
        }
        if (targets.Count != banks.Length)
            throw new InvalidDataException("Writeback memory SSA does not cover every block and bank.");
        HashSet<(string Target, int Version)> sources = new HashSet<(string Target, int Version)>();
        HashSet<(string Target, string Source)> sourceIds = new HashSet<(string Target, string Source)>();
        foreach (RamVersionSource? source in memory.Sources)
        {
            token.ThrowIfCancellationRequested();
            if (source is null || source.Target is null || !targets.Contains(source.Target) || source.Version < 0 ||
                string.IsNullOrWhiteSpace(source.SourceVersionId) || !sources.Add((source.Target, source.Version)) ||
                !sourceIds.Add((source.Target, source.SourceVersionId)))
                throw new InvalidDataException("Writeback memory SSA has an invalid source version.");
        }

        HashSet<(string Target, int Version)> definitions = new HashSet<(string Target, int Version)>();
        foreach (RamBankLayout bank in banks)
        {
            definitions.Add((bank.Target, bank.InitialVersion));
            ILookup<int, RamBankAccess> accesses = bank.Accesses.ToLookup(access => access.Phase);
            RamLoopBank witness = loop.Banks[bank.Ordinal];
            RamBlockMemory header = blocks[(loop.Header, bank.Target)];
            if (header.EntryVersion != witness.HeaderVersion ||
                header.PhiInputs is not { Count: 2 } headerInputs ||
                !headerInputs.TryGetValue(loop.Preheader, out int fromEntry) || fromEntry != witness.PreheaderVersion ||
                !headerInputs.TryGetValue(loop.Latch, out int fromLatch) || fromLatch != witness.LatchVersion)
                throw new InvalidDataException("Writeback memory phi differs from the loop witness.");
            foreach (RamControlPhase phase in loop.Phases)
            {
                token.ThrowIfCancellationRequested();
                RamBlockMemory row = blocks[(phase.Block, bank.Target)];
                List<string> incoming = predecessors[phase.Block];
                int version = row.EntryVersion;
                if (row.PhiInputs is { } phi)
                {
                    if (phi.Count != incoming.Count || incoming.Count < 2 ||
                        incoming.Any(block => !phi.TryGetValue(block, out int input) ||
                            input != blocks[(block, bank.Target)].ExitVersion) ||
                        !definitions.Add((bank.Target, version)))
                        throw new InvalidDataException("Writeback memory phi does not bind its predecessor versions.");
                }
                else if (phase.Block == loop.Entry ? incoming.Count != 0 || version != bank.InitialVersion :
                    incoming.Count == 0 || incoming.Any(block => blocks[(block, bank.Target)].ExitVersion != version))
                    throw new InvalidDataException("Writeback memory entry differs from its predecessor versions.");
                foreach (RamBankAccess? access in accesses[phase.Phase].OrderBy(access => access.Order))
                {
                    if (access.InputVersion != version)
                        throw new InvalidDataException("Writeback access differs from its active memory version.");
                    if (access.OutputVersion is not int output) continue;
                    if (!definitions.Add((bank.Target, output)))
                        throw new InvalidDataException("Writeback access redefines a memory version.");
                    version = output;
                }
                if (row.ExitVersion != version)
                    throw new InvalidDataException("Writeback memory exit differs from the last access.");
            }
        }
        if (!definitions.SetEquals(sources))
            throw new InvalidDataException("Writeback memory definitions differ from their source identities.");
    }

    private static (string PlanPin, ScheduleProblemInput Problem,
        Dictionary<string, ResourceDescriptor> Descriptors, ImmutableArray<ScheduleAssignment> Assignments)
        LegacyProject(RamWritebackPlan plan, int ii, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (ii is < 2 or > 1024 || plan.Registers.IsDefaultOrEmpty ||
            plan.Registers.Length > 4 * RamAllocationPlan.MaximumBankElements ||
            plan.Registers.Distinct(StringComparer.Ordinal).Count() != plan.Registers.Length)
            throw new InvalidDataException("Invalid writeback period or register image.");
        // One port represents the parallel image of a bank, matching the generated
        // register muxes. Each bank has separate live and pending register storage.
        SortedSet<int> banks = new SortedSet<int>();
        foreach (string register in plan.Registers)
        {
            token.ThrowIfCancellationRequested();
            string[] parts = register.Split('_');
            if (parts.Length != 4 || parts[0] != "cw" || parts[1] != "mem" ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) ||
                !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                bank < 0 || index < 0 || register != FormattableString.Invariant($"cw_mem_{bank}_{index}"))
                throw new InvalidDataException("Invalid writeback register identity.");
            banks.Add(bank);
        }
        if (banks.Count > 4) throw new InvalidDataException("Writeback exceeds the supported bank count.");
        string pin = CompilerStageGraph.Hash(plan.Schema, plan);
        ImmutableArray<ScheduleOperationProfile>.Builder operations = ImmutableArray.CreateBuilder<ScheduleOperationProfile>();
        ImmutableArray<ScheduleAssignment>.Builder assignments = ImmutableArray.CreateBuilder<ScheduleAssignment>();
        ImmutableArray<ScheduleDependence>.Builder edges = ImmutableArray.CreateBuilder<ScheduleDependence>();
        ImmutableArray<ScheduleResourceCapacity>.Builder resources = ImmutableArray.CreateBuilder<ScheduleResourceCapacity>();
        Dictionary<string, ResourceDescriptor> descriptors = new Dictionary<string, ResourceDescriptor>(StringComparer.Ordinal);

        string AddResource(string id, ResourceKind kind, string backing)
        {
            resources.Add(new(id, 1, 1));
            descriptors.Add(id, new(id, kind, ResourceTimeDomain.EnabledCycles, backing, 1));
            return id;
        }
        string AddOp(string id, int start, int latency, string resource)
        {
            operations.Add(new(id, latency, null, true, resource, 1));
            assignments.Add(new(id, start, resource, 0));
            return id;
        }
        foreach (int bank in banks)
        {
            string b = bank.ToString(CultureInfo.InvariantCulture);
            string live = "live-bank:" + b, pending = "pending-bank:" + b;
            // Header consumes the forwarded image at the first phase. The latch
            // captures at the last phase; the next enabled edge commits pending.
            string read = AddOp("header:" + b, 0, 0,
                AddResource("read:" + b, ResourceKind.MemoryReadPort, live + ":forwarded"));
            string capture = AddOp("capture:" + b, ii - 1, 1,
                AddResource("capture:" + b, ResourceKind.MemoryWritePort, pending));
            string commit = AddOp("commit:" + b, ii, 1,
                AddResource("commit:" + b, ResourceKind.MemoryWritePort, live));
            edges.Add(new(read, capture, 0, 0, ScheduleDependenceKind.Control));
            edges.Add(new(capture, commit, 1, 0, ScheduleDependenceKind.Value));
            // Forwarding exposes the captured image to the following header.
            edges.Add(new(capture, read, 1, 1, ScheduleDependenceKind.Value));
            // Pending storage cannot be overwritten before its previous commit.
            edges.Add(new(commit, capture, 1, 1, ScheduleDependenceKind.Control));
        }
        ScheduleProblemInput problem = new ScheduleProblemInput("ram-writeback:" + pin, 0, ii,
            operations.ToImmutable(), edges.ToImmutable(), resources.ToImmutable());
        return (pin, problem, descriptors, assignments.ToImmutable());
    }
}
