using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

public sealed record RamWritebackPlan(string BirSha256, string ParentArchitectureSha256,
    string ParentCheckpointSha256, string ParentHwirSha256, int LatchPhase, int HeaderPhase,
    ImmutableArray<string> Registers)
{
    public string Schema => "circuitweave.ram-writeback/v1";
    public int DelayEnabledEdges => 1;
    public string Forwarding => "PendingBankImage";
}

public sealed record RamWritebackCandidate(RamWritebackPlan Plan, string PlanSha256, Guid Invocation,
    string RequestSha256, string SnapshotSha256, ClockedCompilationOutcome Result)
{
    public string? CertificateSha256 { get; init; }
    public RamWritebackScheduleCertificate? Certificate { get; init; }
    public string Publication => "NotRun";
    public string Verification => "NotRun";
}

public sealed partial class HardwareCompiler
{
    /// <summary>Overlap latch writeback with the next header, retaining one
    /// transaction token. No change to iteration distance or completion bound.</summary>
    public Task<RamWritebackCandidate> PipelineRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, bool emitRtl, CancellationToken token = default) =>
        PipelineRamWritebackAsync(input, store, hwirCheckpoint, "dedicated", emitRtl, token);

    /// <summary>Replay an exact combinational allocation. Multi-cycle units and
    /// registered memory ports require distinct launch and commit proofs.</summary>
    public Task<RamWritebackCandidate> PipelineRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool emitRtl,
        CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, false, null, emitRtl, token);

    public Task<RamWritebackCandidate> PipelineCertifiedRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool emitRtl,
        CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, null, emitRtl, token);

    public Task<RamWritebackCandidate> PipelineBirBoundRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, bool emitRtl, CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, "dedicated", true, null, emitRtl, token,
            bindBirSchedule: true);

    /// <summary>Certify latch writeback against one exact combinational shared allocation.</summary>
    public Task<RamWritebackCandidate> PipelineSharedRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool emitRtl,
        CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, null, emitRtl, token,
            bindBirSchedule: true, bindSharedSchedule: true);

    /// <summary>Certify the complete checked BIR dataflow and periodic control of shared writeback.</summary>
    public Task<RamWritebackCandidate> PipelineFullBirRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool emitRtl,
        CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, null, emitRtl, token,
            bindBirSchedule: true, bindSharedSchedule: true, fullBirSchedule: true);

    public Task<RamWritebackCandidate> ReplayFullBirRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        string? expectedLoweredHwirSha256, bool emitRtl, CancellationToken token = default)
    {
        RequireCertificatePin(expectedCertificateSha256);
        if (expectedLoweredHwirSha256 is not null && !HardwareBuildSession.IsSha256(expectedLoweredHwirSha256))
            throw new InvalidDataException("A canonical lowered HWIR pin is required for exact writeback replay.");
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, expectedCertificateSha256,
            emitRtl, token, bindBirSchedule: true, bindSharedSchedule: true, expectedLoweredHwirSha256,
            fullBirSchedule: true);
    }

    /// <summary>Replay the exact shared allocation and require the approved certificate pin.</summary>
    public Task<RamWritebackCandidate> ReplaySharedRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        bool emitRtl, CancellationToken token = default)
        => ReplaySharedRamWritebackAsync(input, store, hwirCheckpoint, selection, expectedCertificateSha256,
            null, emitRtl, token);

    public Task<RamWritebackCandidate> ReplaySharedRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        string? expectedLoweredHwirSha256, bool emitRtl, CancellationToken token = default)
    {
        RequireCertificatePin(expectedCertificateSha256);
        if (expectedLoweredHwirSha256 is not null && !HardwareBuildSession.IsSha256(expectedLoweredHwirSha256))
            throw new InvalidDataException("A canonical lowered HWIR pin is required for exact writeback replay.");
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, expectedCertificateSha256,
            emitRtl, token, bindBirSchedule: true, bindSharedSchedule: true, expectedLoweredHwirSha256);
    }

    /// <summary>Validate the selection syntax for the single-latch shared writeback profile.</summary>
    public static bool IsSharedWritebackSelection(string? selection) =>
        RamAllocationPlan.SupportsTemporalUnit(selection) && RamAllocationPlan.UnitTiming(selection) is null &&
        RamMemoryPortPolicy.Parse(selection) is null;

    public Task<RamWritebackCandidate> ReplayBirBoundRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string expectedCertificateSha256,
        bool emitRtl, CancellationToken token = default)
    {
        RequireCertificatePin(expectedCertificateSha256);
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, "dedicated", true,
            expectedCertificateSha256, emitRtl, token, bindBirSchedule: true);
    }

    public Task<RamWritebackCandidate> ReplayCertifiedRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        bool emitRtl, CancellationToken token = default)
    {
        RequireCertificatePin(expectedCertificateSha256);
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true,
            expectedCertificateSha256, emitRtl, token);
    }

    private static void RequireCertificatePin(string digest)
    {
        if (digest is not { Length: 64 } || !digest.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("A canonical writeback certificate pin is required for replay.");
    }

    private async Task<RamWritebackCandidate> PipelineRamWritebackCoreAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool certified,
        string? expectedCertificateSha256, bool emitRtl, CancellationToken token, bool bindBirSchedule = false,
        bool bindSharedSchedule = false, string? expectedLoweredHwirSha256 = null, bool fullBirSchedule = false)
    {
        string? opcode = selection == "dedicated" ? null : selection;
        if (string.IsNullOrEmpty(selection) || opcode is not null &&
            (!RamAllocationPlan.SupportsTemporalUnit(opcode) || RamAllocationPlan.UnitTiming(opcode) is not null))
            throw new InvalidDataException("Expected a dedicated or combinational shared RAM selection.");
        token.ThrowIfCancellationRequested();
        var stages = persistentMemory ?? throw new InvalidDataException("A persistent RAM frontend is required.");
        if (bindSharedSchedule && !IsSharedWritebackSelection(selection))
            throw new InvalidDataException("Shared writeback requires an explicit combinational allocation without staged ports.");
        if (certified && !bindSharedSchedule && opcode is not null)
            throw new InvalidDataException("Certified writeback requires an exact dedicated HWIR checkpoint.");
        var saved = await stages.ResumePhysicalAsync(input, snapshot, request, store, hwirCheckpoint, opcode, token,
            requireHwir: certified)
            .ConfigureAwait(false);
        if (saved.CheckpointSha256 != hwirCheckpoint || saved.ReplayedHwirSha256 is not { } parent ||
            saved.ArchitectureCheckpointSha256 is not { } architecture ||
            saved.Allocation is not { MemorySchedule: null, Units.IsDefault: false } allocation ||
            allocation.Opcode != opcode || allocation.Units.Any(unit => unit.Timing is not null) ||
            !allocation.TryReservations(out _) ||
            saved.ReferenceState is not { } reference || saved.Validation.Validated is not { } original ||
            original.Design.Modules is not [var module] || !RamArchitectureMetrics.MatchesPlan(module, allocation))
            throw new InvalidDataException("Expected the exact register-bank HWIR checkpoint for this allocation.");
        var loop = reference.LoopBound;
        if (!loop.NestedLoops.IsDefault || loop.Latches.Skip(1).Any() ||
            loop.Phases.Single(p => p.Block == loop.Latch).FalseTarget is not null)
            throw new InvalidDataException("Writeback overlap requires a single unconditional latch.");
        int latch = loop.Phases.Single(p => p.Block == loop.Latch).Phase;
        int header = loop.Phases.Single(p => p.Block == loop.Header).Phase;
        string pc = $"cw_pc_{latch}";
        var lookup = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        if (latch == header || !lookup.ContainsKey($"cw_edge_{latch}_{header}") ||
            lookup.Keys.Count(k => k.StartsWith($"cw_edge_{latch}_", StringComparison.Ordinal)) != 1 ||
            lookup.Keys.Concat(module.Ports.Select(p => p.Name)).Any(k => k.StartsWith("cw_wb_", StringComparison.Ordinal)))
            throw new InvalidDataException("Writeback requires an unconditional latch to header edge and free controller names.");
        if (certified && (lookup.GetValueOrDefault(pc) is not HwRegisterNode latchControl ||
            lookup.GetValueOrDefault($"cw_pc_{header}") is not HwRegisterNode headerControl ||
            latchControl.Enable is null || latchControl.Reset is not
                { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh, Value: "0" } ||
            latchControl.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold ||
            !SameWritebackControl(latchControl, headerControl)))
            throw new InvalidDataException("Writeback requires the same enabled-edge and reset contract at latch and header.");

        var targets = ImmutableArray.CreateBuilder<string>();
        foreach (var bank in allocation.Banks)
        for (int i = 0; i < bank.Elements; i++)
        {
            token.ThrowIfCancellationRequested();
            string id = $"cw_mem_{bank.Ordinal}_{i}";
            if (lookup.GetValueOrDefault(id) is not HwRegisterNode reg)
                throw new InvalidDataException("Register bank is incomplete.");
            if (reg.NextValue == id) continue;
            if (certified && !SameWritebackControl((HwRegisterNode)lookup[pc], reg))
                throw new InvalidDataException("The pending image must share clock, enable and reset with the bank.");
            if (lookup.GetValueOrDefault(reg.NextValue) is not HwMuxNode gate ||
                gate.Condition != pc || gate.WhenFalse != id)
                throw new InvalidDataException("Only writes confined to the loop latch can be pipelined.");
            targets.Add(id);
        }
        if (targets.Count == 0) throw new InvalidDataException("No latch writes to pipeline.");
        var plan = new RamWritebackPlan(allocation.BirSha256, architecture, hwirCheckpoint, parent,
            latch, header, targets.ToImmutable());
        // The parent architecture and HWIR pins already bind the selected units.
        var planPin = CompilerStageGraph.Hash(plan.Schema, plan);
        RamWritebackScheduleCertificate? certificate = null;
        string? certificatePin = null;
        int writebackDelay = plan.DelayEnabledEdges;
        if (certified)
        {
            if (bindSharedSchedule == allocation.Units.IsEmpty)
                throw new InvalidDataException("Certified writeback allocation differs from its profile.");
            int interval = RamWritebackSchedule.InitiationInterval(loop, token);
            if (bindSharedSchedule)
            {
                certificate = RamWritebackSchedule.Create(plan, reference, allocation, interval, token, fullBirSchedule);
                RamWritebackSchedule.Verify(plan, reference, allocation, interval, certificate, token, fullBirSchedule);
            }
            else if (bindBirSchedule)
            {
                certificate = RamWritebackSchedule.Create(plan, reference, interval, token);
                RamWritebackSchedule.Verify(plan, reference, interval, certificate, token);
            }
            else
            {
                certificate = RamWritebackSchedule.Create(plan, interval, token);
                RamWritebackSchedule.Verify(plan, interval, certificate, token);
            }
            var placements = certificate.Schedule.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
            var delays = placements.Values.Where(a => a.OperationId.StartsWith("capture:", StringComparison.Ordinal))
                .Select(a => checked(placements["commit:" + a.OperationId["capture:".Length..]].StartCycle - a.StartCycle))
                .Distinct().ToArray();
            if (delays is not [1])
                throw new InvalidDataException("The writeback materializer requires one enabled edge from capture to commit.");
            writebackDelay = delays[0];
            string certificateSchema = fullBirSchedule ? "circuitweave.ram-writeback-certificate/v4" :
                bindSharedSchedule ? "circuitweave.ram-writeback-certificate/v3" :
                bindBirSchedule ? "circuitweave.ram-writeback-certificate/v2" : "circuitweave.ram-writeback-certificate/v1";
            certificatePin = CompilerStageGraph.Hash(certificateSchema,
                new { RequestSha256 = request, SnapshotSha256 = snapshot, Selection = selection, Certificate = certificate });
            if (expectedCertificateSha256 is not null && certificatePin != expectedCertificateSha256)
                throw new InvalidDataException("Writeback certificate does not match the retained replay pin.");
        }
        var validation = LowerWriteback(original.Design, module, lookup, plan, writebackDelay, bindBirSchedule, token);
        if (certified && validation.Validated is { } lowered &&
            (original.TransactionFsm is not { } originalTiming || lowered.TransactionFsm != originalTiming))
            throw new InvalidDataException("Writeback lowering changed the admitted transaction timing or handshake.");
        var invocation = Guid.NewGuid();
        var outcome = await clocked.CompileAsync(new(validation, emitRtl)
            { ExpectedHwirSha256 = expectedLoweredHwirSha256 }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(plan, planPin, invocation, request, snapshot, outcome)
        { Certificate = certificate, CertificateSha256 = certificatePin };
    }

    private static bool SameWritebackControl(HwRegisterNode first, HwRegisterNode second) =>
        first.Clock == second.Clock && first.Enable == second.Enable &&
        first.EnablePolicy == second.EnablePolicy && second.Reset is { } reset &&
        first.Reset == reset with { Value = first.Reset?.Value ?? "" };

    private static HwValidationResult LowerWriteback(HwDesign design, HwModule module,
        Dictionary<string, HwNode> lookup, RamWritebackPlan plan, int delayEnabledEdges,
        bool bindBirSchedule, CancellationToken token)
    {
        if (delayEnabledEdges != 1)
            throw new InvalidDataException("The writeback materializer supports one pending register stage.");
        var targets = plan.Registers.ToHashSet(StringComparer.Ordinal);
        string Read(string id) => targets.Contains(id) ? "cw_wb_visible_" + id : id;
        const string pending = "cw_wb_pending";
        var nodes = new List<HwNode>();
        var latch = (HwRegisterNode)lookup[$"cw_pc_{plan.LatchPhase}"];
        nodes.Add(latch with { Id = pending, NextValue = latch.Id });
        foreach (var node in module.Nodes)
        {
            token.ThrowIfCancellationRequested();
            if (node is HwRegisterNode reg && targets.Contains(reg.Id))
            {
                // Capture the final ordered image, including guarded holds and RAW
                // forwarding. Until drain the pending value is the logical bank.
                string data = "cw_wb_data_" + reg.Id, next = "cw_wb_commit_" + reg.Id;
                if (bindBirSchedule)
                {
                    // The certified pending port issues only at the latch.
                    // Keep the register on the shared transaction enable.
                    string capture = "cw_wb_capture_" + reg.Id;
                    nodes.Add(new HwMuxNode(capture, latch.Id, reg.NextValue, data, reg.Type));
                    nodes.Add(reg with { Id = data, NextValue = capture });
                }
                else nodes.Add(reg with { Id = data });
                nodes.Add(new HwMuxNode(Read(reg.Id), pending, data, reg.Id, reg.Type));
                nodes.Add(new HwMuxNode(next, pending, data, reg.Id, reg.Type));
                nodes.Add(reg with { NextValue = next });
                continue;
            }
            nodes.Add(node switch
            {
                HwOperationNode op => op with { Operands = op.Operands.Select(Read).ToArray() },
                HwMuxNode mux => mux with { Condition = Read(mux.Condition), WhenTrue = Read(mux.WhenTrue),
                    WhenFalse = Read(mux.WhenFalse) },
                HwRegisterNode other => other with { NextValue = Read(other.NextValue) },
                HwRomReadNode rom => rom with { Address = Read(rom.Address) },
                HwOutputDriveNode drive when !targets.Contains(drive.Value) => drive,
                HwConstantNode => node,
                _ => throw new InvalidDataException("Unsupported register-bank consumer in writeback pipeline.")
            });
        }
        return new FailClosedHardwareIrValidator().Validate(design with
            { Modules = [module with { Nodes = nodes.ToArray() }], Evidence = [] }, token);
    }
}
