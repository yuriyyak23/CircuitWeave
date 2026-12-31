using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Frozen architectural expectation for one retirement. Ordinals and memory versions start at zero.</summary>
public sealed record CpuWindowFrame(Guid AttemptId, int Ordinal, ushort ProgramCounter, byte Accumulator,
    string InitialImageSha256, string ResultImageSha256, ushort NextPc, int Cycles, ImmutableArray<StaOracleRead> Reads,
    StaOracleWrite? Write, string SourceSha256, string CanonicalBirSha256, string? EffectMapSha256)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public byte? NextAccumulator { get; init; }

    public bool IsCma() => !Reads.IsDefaultOrEmpty && Reads[0]?.Value == 0x2F;

    public PinnedStaOracleResult AsSta()
    {
        if (Write is null || Reads.IsDefault || Reads.Length != 3 || Reads[0]?.Value != 0x32)
            throw new VerificationRefusal("HWV1040", "Only an ordered STA frame has a store expectation.");
        return new(AttemptId, CanonicalBirSha256, InitialImageSha256, ProgramCounter, Accumulator, Reads,
            Write, NextPc, Cycles, ResultImageSha256)
        { SourceSha256 = SourceSha256, EffectMapSha256 = EffectMapSha256 };
    }
}

/// <summary>One program snapshot and the verified calendar selected for each instruction.</summary>
public sealed record CpuWindowPlan(Guid AttemptId, string BindingSha256, ImmutableArray<CpuWindowFrame> Frames,
    ImmutableArray<StepStaScheduleV1?> Schedules)
{
    /// <summary>Whether the two-cycle operand unit issues PC+1 before opcode capture.</summary>
    public bool UsesEarlyOperandAddress()
    {
        if (OperandAddress?.ResultLatencyCycles != 2 || Schedules.IsDefaultOrEmpty || Schedules[0] is not { } entry ||
            entry.Problem.MemoryPorts is not [var memory] || entry.Certificate.Assignments.IsDefaultOrEmpty)
            return false;
        var low = entry.Certificate.Assignments.FirstOrDefault(a => a.OperationId == "sta.read-low");
        return low is not null && low.StartCycle == memory.ReadLatencyCycles + 2;
    }

    /// <summary>Optional independently bound address unit for the two operand reads.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ScheduleOperationProfile? OperandAddress { get; init; }

    /// <summary>Target reservation for the CMA accumulator complement.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ScheduleOperationProfile? CmaComplement { get; init; }

    /// <summary>Recompute the graph identity even for a record copy with changed calendar or frame pins.</summary>
    public string SemanticId
    {
        get
        {
            if (BindingSha256 is not { Length: 64 } || !BindingSha256.All(char.IsAsciiHexDigitLower) ||
                Schedules.IsDefault || Frames.IsDefault || Schedules.Length != Frames.Length)
                throw new VerificationRefusal("HWV1040", "Missing program binding or calendar pins.");
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            sha.AppendData("cw.window.control/v1"u8);
            sha.AppendData(Convert.FromHexString(BindingSha256));
            sha.AppendData(Convert.FromHexString(ExpectationDigest(AttemptId, Frames)));
            var dispatch = CertifyDispatch();
            sha.AppendData(Convert.FromHexString(dispatch.Certificate.ProblemDigest));
            using var placementBytes = new MemoryStream();
            using (var writer = new BinaryWriter(placementBytes, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(dispatch.EnabledEdges);
                writer.Write(dispatch.Certificate.Assignments.Length);
                foreach (var assignment in dispatch.Certificate.Assignments.OrderBy(a => a.OperationId, StringComparer.Ordinal))
                {
                    writer.Write(assignment.OperationId);
                    writer.Write(assignment.StartCycle);
                    writer.Write(assignment.ResourceId ?? "");
                    writer.Write(assignment.ResourceInstance ?? -1);
                }
            }
            sha.AppendData(placementBytes.GetBuffer().AsSpan(0, checked((int)placementBytes.Length)));
            for (int i = 0; i < Frames.Length; i++)
            {
                if (Frames[i].Write is null)
                {
                    if (Schedules[i] is not null)
                        throw new VerificationRefusal("HWV1040", "A NOP cannot carry the STA certificate.");
                    sha.AppendData([0]);
                    continue;
                }
                if (Schedules[i]?.Certificate?.ProblemDigest is not { Length: 64 } pin ||
                    !pin.All(char.IsAsciiHexDigitLower))
                    throw new VerificationRefusal("HWV1040", "Missing STA calendar pin.");
                sha.AppendData([1]);
                sha.AppendData(Convert.FromHexString(pin));
            }
            return "cw_window_" + Convert.ToHexStringLower(sha.GetHashAndReset());
        }
    }

    /// <summary>Bind the ordered external expectations before source admission or execution.</summary>
    public static string ExpectationDigest(Guid attemptId, ImmutableArray<CpuWindowFrame> frames)
    {
        if (attemptId == Guid.Empty || frames.IsDefault || frames.Length is < 2 or > 64)
            throw new VerificationRefusal("HWV1040", "A window requires one attempt and 2 through 64 explicit expectations.");
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true);
        bool mixed = frames.Any(frame => frame?.IsCma() == true);
        writer.Write(mixed ? "cw.cpu-window/expectation/v2" : "cw.cpu-window/expectation/v1");
        writer.Write(attemptId.ToByteArray());
        writer.Write(frames.Length);
        void WritePin(string? value)
        {
            if (value is not { Length: 64 } || !value.All(char.IsAsciiHexDigitLower))
                throw new VerificationRefusal("HWV1040", "A window digest is missing or noncanonical.");
            writer.Write(Convert.FromHexString(value));
        }
        string? fetchOnlyBir = null;
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = frames[i];
            if (frame is null || frame.AttemptId != attemptId || frame.Ordinal != i ||
                frame.Reads.IsDefault || frame.Reads.Length is not (1 or 3) || frame.Reads.Any(r => r is null) ||
                frame.Reads[0].Address != frame.ProgramCounter ||
                i > 0 && (frames[i - 1].NextPc != frame.ProgramCounter ||
                    frames[i - 1].ResultImageSha256 != frame.InitialImageSha256 ||
                    frame.Accumulator != (frames[i - 1].NextAccumulator ?? frames[i - 1].Accumulator) ||
                    frame.SourceSha256 != frames[0].SourceSha256))
                throw new VerificationRefusal("HWV1040", $"Discontinuous retirement, image or attempt at ordinal {i}.");
            bool cma = frame.IsCma();
            if (cma ? frame.NextAccumulator != unchecked((byte)~frame.Accumulator) : frame.NextAccumulator is not null)
                throw new VerificationRefusal("HWV1040", $"Invalid accumulator retirement at ordinal {i}.");
            writer.Write(i);
            writer.Write(frame.ProgramCounter);
            writer.Write(frame.Accumulator);
            if (mixed)
                writer.Write(frame.NextAccumulator ?? frame.Accumulator);
            writer.Write(frame.NextPc);
            writer.Write(frame.Cycles);
            writer.Write(frame.Reads.Length);
            foreach (var read in frame.Reads)
            {
                writer.Write(read.Address);
                writer.Write(read.Value);
            }
            if (frame.Write is { } write)
            {
                if (frame.Reads.Length != 3 || frame.Reads[0].Value != 0x32 ||
                    frame.Reads[1].Address != unchecked((ushort)(frame.ProgramCounter + 1)) ||
                    frame.Reads[2].Address != unchecked((ushort)(frame.ProgramCounter + 2)) ||
                    write.Address != (frame.Reads[1].Value | frame.Reads[2].Value << 8) ||
                    write.Value != frame.Accumulator || frame.Cycles != 13 ||
                    frame.NextPc != unchecked((ushort)(frame.ProgramCounter + 3)))
                    throw new VerificationRefusal("HWV1040", $"Invalid STA reads, store or retirement at ordinal {i}.");
                writer.Write(write.Address);
                writer.Write(write.Value);
                WritePin(frame.EffectMapSha256);
            }
            else if (i == 0 || frame.Reads.Length != 1 || frame.Reads[0].Value is not (0 or 0x2F) ||
                frame.EffectMapSha256 is not null || frame.Cycles != 4 ||
                frame.NextPc != unchecked((ushort)(frame.ProgramCounter + 1)) ||
                frame.ResultImageSha256 != frame.InitialImageSha256)
                throw new VerificationRefusal("HWV1040", "A fetch-only frame requires a valid NOP or CMA retirement.");
            else if (!cma)
            {
                // Fetch-only v1 encodes the three method identities and source,
                // never the current PC or memory version. One dispatch has one body.
                fetchOnlyBir ??= frame.CanonicalBirSha256;
                if (frame.CanonicalBirSha256 != fetchOnlyBir)
                    throw new VerificationRefusal("HWV1040", $"NOP binding changed at ordinal {i}.");
            }
            WritePin(frame.SourceSha256);
            WritePin(frame.CanonicalBirSha256);
            WritePin(frame.InitialImageSha256);
            WritePin(frame.ResultImageSha256);
        }
        writer.Flush();
        return Convert.ToHexStringLower(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
    }

    /// <summary>Enabled idle edges after each commit. Carry all resource reservations across dispatch.</summary>
    public ImmutableArray<int> DispatchGaps() => CertifyDispatch().Gaps;

    /// <summary>Apply a single-lane allocation to both operators of the approved two-lane pool.</summary>
    public CpuWindowPlan ReserveSingleAdder(CancellationToken token = default)
    {
        _ = CertifyDispatch(token);
        var entry = Schedules[0]!;
        var problem = entry.Problem;
        var address = problem.Operations.Single(op => op.Id == "sta.form-address");
        var pc = problem.Operations.Single(op => op.Id == "step.next-pc");
        var memory = problem.MemoryPorts.Single();
        var pool = problem.Resources.SingleOrDefault(r => r.Id == address.RequiredResourceId);
        if (pool is not { Capacity: 2 } || pc.RequiredResourceId != pool.Id ||
            address.ResultLatencyCycles is not (1 or 2) || pc.ResultLatencyCycles is not (1 or 2) ||
            address.ResourceOccupancyCycles is < 1 or > 32 || pc.ResourceOccupancyCycles is < 1 or > 32 ||
            entry.Certificate.Assignments.Single(a => a.OperationId == pc.Id).ResourceInstance != 1)
            throw new VerificationRefusal("HWV1042", "An approved two-lane ADD16 pool with an actual conflicting reservation is required.");
        var units = problem.Resources.Where(r => r.Id != memory.ResourceId)
            .Select(r => r.Id == pool.Id ? r with { Capacity = 1 } : r).ToImmutableArray();
        int interval = problem.Resources.Single(r => r.Id == memory.ResourceId).IssueIntervalCycles;
        long delay = problem.Operations.Single(op => op.Id == "step.fetch-opcode").CombinationalDelayPicoseconds!.Value;
        var schedules = Schedules.Select(schedule =>
        {
            token.ThrowIfCancellationRequested();
            return schedule is null ? null : StepStaScheduleV1.CreateSerial(schedule.Problem.BirIntent!, memory,
                interval, 0, problem.ClockDomain, problem.ClockPeriodPicoseconds, delay, address, pc, units);
        }).ToImmutableArray();
        var result = this with { Schedules = schedules };
        _ = result.CertifyDispatch(token);
        return result;
    }

    public CpuWindowSchedule CertifyDispatch(CancellationToken token = default)
    {
        if (Schedules.IsDefaultOrEmpty || Schedules.Length != Frames.Length || Schedules[0] is not { } entry)
            throw new VerificationRefusal("HWV1040", "Window requires a serial entry calendar.");
        _ = ExpectationDigest(AttemptId, Frames);
        var target = entry.Problem;
        var memory = target.MemoryPorts.Single();
        var capacities = target.Resources.ToDictionary(row => row.Id, StringComparer.Ordinal);
        var slots = entry.Certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        var form = slots["sta.form-address"];
        var pc = slots["step.next-pc"];
        var addressProfile = target.Operations.Single(row => row.Id == form.OperationId);
        var pcProfile = target.Operations.Single(row => row.Id == pc.OperationId);
        if (form.ResourceId is null || pc.ResourceId is null || form.ResourceInstance != 0 ||
            pc.ResourceInstance is not (0 or 1) || pc.ResourceInstance == 1 && pc.ResourceId != form.ResourceId ||
            addressProfile.ResultLatencyCycles is not (1 or 2) ||
            addressProfile.ResourceOccupancyCycles < addressProfile.ResultLatencyCycles ||
            pcProfile.ResultLatencyCycles is not (1 or 2) ||
            pcProfile.ResourceOccupancyCycles < pcProfile.ResultLatencyCycles ||
            pc.StartCycle + pcProfile.ResultLatencyCycles != entry.RetirementCycle ||
            entry.RetirementCycle > 254)
            throw new VerificationRefusal("HWV1040", "Missing or unsupported address/PC reservation.");
        bool fold = form.ResourceId == pc.ResourceId && form.ResourceInstance == pc.ResourceInstance;
        int interval = capacities[memory.ResourceId].IssueIntervalCycles;
        int nopRetire = CpuWindowSchedule.NopRetirementCycle(entry);
        int pcLatency = pcProfile.ResultLatencyCycles.Value;
        int addressInterval = Math.Max(capacities[form.ResourceId].IssueIntervalCycles, addressProfile.ResourceOccupancyCycles);
        int pcInterval = Math.Max(capacities[pc.ResourceId].IssueIntervalCycles, pcProfile.ResourceOccupancyCycles);
        int cmaInterval = 0, cmaRetire = 0, cmaSlot = 0;
        if (Frames.Any(frame => frame.IsCma()) != (CmaComplement is not null))
            throw new VerificationRefusal("HWV1042", "CMA frames require a bound complement unit.");
        if (CmaComplement is { } complement)
        {
            if (complement is not { Id: "cma.complement", ResultLatencyCycles: 1 or 2,
                    ResourceModelKnown: true, ResourceOccupancyCycles: >= 1 and <= 32,
                    CombinationalDelayPicoseconds: >= 0, RequiredResourceId: { } unitId } ||
                complement.ResourceOccupancyCycles < complement.ResultLatencyCycles ||
                complement.CombinationalDelayPicoseconds > target.ClockPeriodPicoseconds ||
                unitId == memory.ResourceId || unitId == form.ResourceId || unitId == pc.ResourceId ||
                unitId == OperandAddress?.RequiredResourceId ||
                !capacities.TryGetValue(unitId, out var unit) || unit.Capacity != 1 ||
                unit.IssueIntervalCycles is < 1 or > 32)
                throw new VerificationRefusal("HWV1042", "CMA needs a distinct bounded complement unit.");
            cmaInterval = Math.Max(unit.IssueIntervalCycles, complement.ResourceOccupancyCycles);
            cmaRetire = CpuWindowSchedule.CmaRetirementCycle(entry, complement);
            cmaSlot = cmaRetire - complement.ResultLatencyCycles.Value;
        }
        int operandInterval = 0, lowSlot = 0, highSlot = 0;
        bool earlyOperandAddress = UsesEarlyOperandAddress();
        if (OperandAddress is { } operand)
        {
            if (operand is not { Id: "sta.operand-address", ResultLatencyCycles: 1 or 2,
                    ResourceModelKnown: true, ResourceOccupancyCycles: >= 1 and <= 32,
                    CombinationalDelayPicoseconds: >= 0 } ||
                operand.ResourceOccupancyCycles < operand.ResultLatencyCycles ||
                operand.CombinationalDelayPicoseconds > target.ClockPeriodPicoseconds ||
                operand.RequiredResourceId is not { } resourceId ||
                resourceId == memory.ResourceId || resourceId == form.ResourceId || resourceId == pc.ResourceId ||
                !capacities.TryGetValue(resourceId, out var unit) || unit.Capacity != 1 ||
                unit.IssueIntervalCycles is < 1 or > 32)
                throw new VerificationRefusal("HWV1040", "Operand address requires a distinct single-lane unit with one- or two-cycle latency and bounded reservations.");
            operandInterval = Math.Max(unit.IssueIntervalCycles, operand.ResourceOccupancyCycles);
            int operandLatency = operand.ResultLatencyCycles.Value;
            lowSlot = slots["sta.read-low"].StartCycle - operandLatency;
            highSlot = slots["sta.read-high"].StartCycle - operandLatency;
            int fetchReady = checked(slots["step.fetch-opcode"].StartCycle +
                target.Operations.Single(op => op.Id == "step.fetch-opcode").ResultLatencyCycles!.Value);
            int lowReady = checked(slots["sta.read-low"].StartCycle +
                target.Operations.Single(op => op.Id == "sta.read-low").ResultLatencyCycles!.Value);
            if (lowSlot < 0 || highSlot - lowSlot < operandInterval ||
                (earlyOperandAddress ? lowSlot != fetchReady - 1 || highSlot != lowReady - 1 || highSlot < fetchReady :
                    lowSlot < fetchReady || highSlot < lowReady) || slots["sta.read-high"].StartCycle < lowReady)
                throw new VerificationRefusal("HWV1040", "Operand address transfers do not fit the certified read calendar.");
        }
        int nextFetch = 0, addressFree = 0, pcFree = 0, memoryFree = 0, operandFree = 0, cmaFree = 0;
        var gaps = ImmutableArray.CreateBuilder<int>(Frames.Length);
        for (int i = 0; i < Frames.Length; i++)
        {
            bool store = Frames[i].Write is not null;
            if (store != (Schedules[i] is not null) || Schedules[i] is { } variant &&
                (!variant.Problem.Resources.SequenceEqual(target.Resources) ||
                 !variant.Problem.Operations.SequenceEqual(target.Operations) ||
                 !variant.Problem.MemoryPorts.SequenceEqual(target.MemoryPorts) ||
                 !variant.Certificate.Assignments.SequenceEqual(entry.Certificate.Assignments) ||
                 variant.Problem.ClockDomain != target.ClockDomain ||
                 variant.Problem.ClockPeriodPicoseconds != target.ClockPeriodPicoseconds ||
                 variant.RetirementCycle != entry.RetirementCycle))
                throw new VerificationRefusal("HWV1040", "Every memory and functional unit needs the same target across dispatch.");

            bool cma = Frames[i].IsCma();
            int retire = store ? entry.RetirementCycle : cma ? cmaRetire : nopRetire;
            int pcSlot = store ? pc.StartCycle : retire - pcLatency;
            int start = Math.Max(nextFetch, Math.Max(memoryFree, pcFree - pcSlot));
            if (cma) start = Math.Max(start, cmaFree - cmaSlot);
            if (store) start = Math.Max(start, addressFree - form.StartCycle);
            if ((store && OperandAddress is not null) || earlyOperandAddress)
                start = Math.Max(start, operandFree - lowSlot);
            if (store && fold && pcSlot - form.StartCycle < addressInterval)
                throw new VerificationRefusal("HWV1040", "Address and PC overlap on the selected shared lane.");
            if (i > 0) gaps.Add(checked(start - nextFetch));
            memoryFree = start + (store ? slots["sta.write-accumulator"].StartCycle : 0) + interval;
            pcFree = start + pcSlot + pcInterval;
            if (cma) cmaFree = start + cmaSlot + cmaInterval;
            if (store) addressFree = start + form.StartCycle + addressInterval;
            if (store && OperandAddress is not null)
                operandFree = start + highSlot + operandInterval;
            else if (earlyOperandAddress)
                operandFree = start + lowSlot + operandInterval;
            if (fold) addressFree = pcFree;
            nextFetch = start + retire + 1;
        }
        gaps.Add(0);
        if (gaps.Any(delay => delay is < 0 or > 255))
            throw new VerificationRefusal("HWV1040", "Dispatch gap exceeds the controller counter.");
        return CpuWindowSchedule.Compose(this, gaps.MoveToImmutable(), token);
    }
}

public sealed record ClockedWindowRetirement(int Ordinal, ImmutableDictionary<string, ulong> FinalState,
    ImmutableArray<ClockedStaBusSample> Bus, int EnabledEdges);
