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

    internal static byte[] Encode(IRamTransactionState reference, RamAllocationPlan allocation, HwDesign design,
        RamWritebackPlan plan, string planPin, RamWritebackScheduleCertificate certificate, string certificatePin,
        string request, string snapshot, string hwir, string selection, CancellationToken token)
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
        HashSet<int> periodic = new HashSet<int>();
        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        string? current = loop.Header;
        while (current is not null && periodic.Add(phases[current].Phase))
        {
            token.ThrowIfCancellationRequested();
            if (current == loop.Latch) break;
            current = phases[current].TrueTarget;
        }
        if (!periodic.Contains(plan.LatchPhase)) throw new InvalidDataException("Incomplete periodic RAM path.");
        periodic.Remove(plan.HeaderPhase);
        List<Row> rows = new List<Row>();
        System.Collections.Immutable.ImmutableArray<RamBankLayout> banks = reference.BankLayouts;
        if (banks.IsDefault || banks.Length != loop.Banks.Length) throw new InvalidDataException("Invalid RAM banks.");
        foreach (RamBankLayout? bank in banks.OrderBy(b => b.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (bank.Ordinal < 0 || bank.Ordinal >= loop.Banks.Length || loop.Banks[bank.Ordinal].Target != bank.Target ||
                string.IsNullOrWhiteSpace(bank.BackingRegion) || bank.Accesses.IsDefault)
                throw new InvalidDataException("Invalid RAM backing identity.");
            string b = bank.Ordinal.ToString(CultureInfo.InvariantCulture);
            foreach (RamBankAccess? access in bank.Accesses.OrderBy(a => a.Phase).ThenBy(a => a.Order))
            {
                token.ThrowIfCancellationRequested();
                FixedSourceOrigin? origin = access.SourceSpan is { } span
                    ? new(span.Path, span.Start, span.Length, span.SourceSha256) : null;
                if (origin is not null && (string.IsNullOrWhiteSpace(origin.FileId) || origin.SpanStart < 0 ||
                    origin.SpanLength <= 0 || (long)origin.SpanStart + origin.SpanLength > int.MaxValue ||
                    origin.SourceSha256 is not { Length: 64 } || !origin.SourceSha256.All(char.IsAsciiHexDigitLower)))
                    throw new InvalidDataException("Invalid RAM source origin.");
                string? reason = !periodic.Contains(access.Phase) ? "OutsidePeriodicSchedule" :
                    origin is null ? "SourceOriginUnavailable" : null;
                Placement? image = null, capture = null, commit = null;
                if (reason is null)
                {
                    string logical = FormattableString.Invariant($"bir:{access.Phase}:{access.Order}");
                    if (!assignments.ContainsKey(logical)) throw new InvalidDataException("Missing certified BIR access.");
                    image = PlacementFor(FormattableString.Invariant($"read:{b}:{access.Phase}"), "read:" + b, 0);
                    if (bank.Accesses.Any(a => a.IsWrite && periodic.Contains(a.Phase)))
                    {
                        capture = PlacementFor("capture:" + b, "capture:" + b, 1);
                        commit = PlacementFor("commit:" + b, "commit:" + b, 1);
                    }
                }
                rows.Add(new(path, FormattableString.Invariant($"bir:{access.Phase}:{access.Order}"), bank.Ordinal,
                    access.Phase, access.Order, bank.BackingRegion, access.InputVersion, access.OutputVersion, origin,
                    reason is null ? "Mapped" : "Unmapped", reason, image, capture, commit));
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
