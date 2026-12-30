using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

internal static class RamWritebackMemoryMapping
{
    private sealed record Placement(string OperationId, string ResourceId, string PortId, int Cycle,
        int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles);
    private sealed record Row(string InstancePathId, string LogicalNodeId, int Bank, int Phase, int Order,
        string BackingId, int InputVersion, int? OutputVersion, FixedSourceOrigin? SourceOrigin,
        string Disposition, string? Reason, Placement? Image, Placement? Capture, Placement? Commit);

    private sealed record BankIssue(Placement Image, Placement? Capture, Placement? Commit);

    // Check physical issue identity independently of optional source provenance.
    // The ordinary full-BIR path and the mapping writer use the same binding.
    internal static void VerifyUnfusedIssues(IRamTransactionState reference, RamWritebackPlan plan,
        RamWritebackScheduleCertificate certificate, CancellationToken token) =>
        _ = BindIssues(reference, plan, certificate, token, foldHeader: false);

    private static Dictionary<(int Phase, int Order), BankIssue> BindIssues(IRamTransactionState reference,
        RamWritebackPlan plan, RamWritebackScheduleCertificate certificate, CancellationToken token, bool foldHeader)
    {
        token.ThrowIfCancellationRequested();
        Dictionary<string, ScheduleAssignment> assignments = certificate.Schedule.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        Placement PlacementFor(string operation, string resource, int latency)
        {
            if (!assignments.TryGetValue(operation, out ScheduleAssignment? assignment) || assignment.ResourceId != resource ||
                assignment.ResourceInstance != 0 || assignment.StartCycle < 0 ||
                assignment.StartCycle > certificate.InitiationInterval)
                throw new InvalidDataException("Missing certified RAM image placement.");
            return new(operation, resource, resource + "#0", assignment.StartCycle, latency, 1, 1);
        }
        RamLoopBound loop = reference.LoopBound;
        var offsets = RamWritebackSchedule.PeriodicOffsets(loop, token, allowBalanced: !foldHeader);
        int ii = certificate.InitiationInterval;
        if (ii != offsets[loop.Latch] + (foldHeader ? 0 : 1) ||
            !loop.Phases.Any(p => p.Block == loop.Header && p.Phase == plan.HeaderPhase) ||
            !loop.Phases.Any(p => p.Block == loop.Latch && p.Phase == plan.LatchPhase))
            throw new InvalidDataException("RAM mapping differs from the verified loop placement.");
        Dictionary<int, int> periodic = new();
        foreach (var phase in loop.Phases)
        {
            token.ThrowIfCancellationRequested();
            if (!offsets.TryGetValue(phase.Block, out int offset)) continue;
            int cycle = !foldHeader ? offset : phase.Block == loop.Header ? ii - 1 : offset - 1;
            string id = FormattableString.Invariant($"phase:{phase.Phase}");
            if (!assignments.TryGetValue(id, out var placement) || placement.StartCycle != cycle ||
                !periodic.TryAdd(phase.Phase, cycle))
                throw new InvalidDataException("RAM mapping phase differs from the verified placement.");
        }
        if (foldHeader) periodic.Remove(plan.HeaderPhase);
        // A physical bank image is issued once per enabled cycle, even when
        // multiple logical BIR phases can select it on mutually exclusive paths.
        Dictionary<(string Resource, int Cycle), string> images = new();
        foreach (var assignment in assignments.Values)
        {
            token.ThrowIfCancellationRequested();
            if (assignment.ResourceId is not { } resource || !resource.StartsWith("read:", StringComparison.Ordinal))
                continue;
            if (assignment.ResourceInstance != 0 ||
                !images.TryAdd((resource, assignment.StartCycle), assignment.OperationId))
                throw new InvalidDataException("Ambiguous certified RAM image placement.");
        }
        Dictionary<(int Phase, int Order), BankIssue> issues = new();
        System.Collections.Immutable.ImmutableArray<RamBankLayout> banks = reference.BankLayouts;
        if (banks.IsDefault || banks.Length != loop.Banks.Length) throw new InvalidDataException("Invalid RAM banks.");
        for (int ordinal = 0; ordinal < banks.Length; ordinal++)
        {
            token.ThrowIfCancellationRequested();
            var bank = banks[ordinal];
            if (bank is null || bank.Ordinal != ordinal || loop.Banks[ordinal].Target != bank.Target ||
                string.IsNullOrWhiteSpace(bank.BackingRegion) || bank.Accesses.IsDefault)
                throw new InvalidDataException("Invalid RAM backing identity.");
            string b = bank.Ordinal.ToString(CultureInfo.InvariantCulture);
            string resource = "read:" + b;
            Placement? capture = null, commit = null;
            if (bank.Accesses.Any(a => a.IsWrite && periodic.ContainsKey(a.Phase)))
            {
                capture = PlacementFor("capture:" + b, "capture:" + b, 1);
                commit = PlacementFor("commit:" + b, "commit:" + b, 1);
                if (capture.Cycle != ii - 1 || commit.Cycle != ii)
                    throw new InvalidDataException("RAM mapping differs from pending-image timing.");
            }
            Dictionary<int, BankIssue> byCycle = new();
            foreach (var access in bank.Accesses.OrderBy(a => a.Phase))
            {
                token.ThrowIfCancellationRequested();
                if (!periodic.TryGetValue(access.Phase, out int cycle)) continue;
                string logical = FormattableString.Invariant($"bir:{access.Phase}:{access.Order}");
                if (!assignments.TryGetValue(logical, out var assignment) || assignment.StartCycle != cycle)
                    throw new InvalidDataException("Missing or mistimed certified BIR access.");
                if (!byCycle.TryGetValue(cycle, out var issue))
                {
                    // The lowest numbered phase at this offset owns the image ID.
                    if (!images.Remove((resource, cycle), out var imageId) ||
                        imageId != FormattableString.Invariant($"read:{b}:{access.Phase}"))
                        throw new InvalidDataException("RAM access lacks its certified bank image.");
                    issue = new(PlacementFor(imageId, resource, 0), capture, commit);
                    byCycle.Add(cycle, issue);
                }
                if (!issues.TryAdd((access.Phase, access.Order), issue))
                    throw new InvalidDataException("Duplicate logical RAM access.");
            }
        }
        if (images.Count != 0) throw new InvalidDataException("Unbound certified RAM image.");
        return issues;
    }

    internal static byte[] Encode(IRamTransactionState reference, RamAllocationPlan allocation, HwDesign design,
        RamWritebackPlan plan, string planPin, RamWritebackScheduleCertificate certificate, string certificatePin,
        string request, string snapshot, string hwir, string selection, CancellationToken token, bool foldHeader)
    {
        token.ThrowIfCancellationRequested();
        if (design.Modules is not [var module] || module.Id != design.TopModule || module.Instances.Count != 0 ||
            module.Nodes.OfType<HwInstanceNode>().Any() || allocation.BirSha256 != reference.BirSha256 ||
            plan.BirSha256 != reference.BirSha256 || !allocation.MatchesLoop(reference.LoopBound) ||
            selection != (allocation.Opcode ?? "dedicated") ||
            allocation.MemorySchedule is not null || certificate.Schedule.Assignments.IsDefault)
            throw new InvalidDataException("RAM mapping requires the admitted root, allocation and schedule.");
        string path = "instance-path:" + Convert.ToHexStringLower(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new[] { design.TopModule })));
        var issues = BindIssues(reference, plan, certificate, token, foldHeader);
        List<Row> rows = new();
        foreach (var bank in reference.BankLayouts.OrderBy(b => b.Ordinal))
        {
            foreach (var access in bank.Accesses.OrderBy(a => a.Phase).ThenBy(a => a.Order))
            {
                token.ThrowIfCancellationRequested();
                FixedSourceOrigin? origin = access.SourceSpan is { } span
                    ? new(span.Path, span.Start, span.Length, span.SourceSha256) : null;
                if (origin is not null && (string.IsNullOrWhiteSpace(origin.FileId) || origin.SpanStart < 0 ||
                    origin.SpanLength <= 0 || (long)origin.SpanStart + origin.SpanLength > int.MaxValue ||
                    origin.SourceSha256 is not { Length: 64 } || !origin.SourceSha256.All(char.IsAsciiHexDigitLower)))
                    throw new InvalidDataException("Invalid RAM source origin.");
                string? reason = !issues.TryGetValue((access.Phase, access.Order), out var issue)
                    ? "OutsidePeriodicSchedule" : origin is null ? "SourceOriginUnavailable" : null;
                if (reason is not null) issue = null;
                rows.Add(new(path, FormattableString.Invariant($"bir:{access.Phase}:{access.Order}"), bank.Ordinal,
                    access.Phase, access.Order, bank.BackingRegion, access.InputVersion, access.OutputVersion, origin,
                    reason is null ? "Mapped" : "Unmapped", reason, issue?.Image, issue?.Capture, issue?.Commit));
            }
        }
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = selection == "dedicated" ? "circuitweave.ram-writeback-memory-mapping/v1"
                : "circuitweave.ram-writeback-memory-mapping/v2", requestSha256 = request,
            snapshotSha256 = snapshot, birSha256 = reference.BirSha256, planSha256 = planPin,
            certificateSha256 = certificatePin, hwirSha256 = hwir, selectionId = selection,
            scope = "PeriodicBankImages", timingUnit = "enabledEdges", rows
        }, JsonSerializerOptions.Web);
    }
}
