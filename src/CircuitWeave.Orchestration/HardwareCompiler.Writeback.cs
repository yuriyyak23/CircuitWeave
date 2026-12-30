using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public sealed record RamWritebackPlan(string BirSha256, string ParentArchitectureSha256,
    string ParentCheckpointSha256, string ParentHwirSha256, int LatchPhase, int HeaderPhase,
    ImmutableArray<string> Registers)
{
    public string Schema => "circuitweave.ram-writeback/v1";
    public int DelayEnabledEdges => 1;
    public string Forwarding => "PendingBankImage";
}

/// <summary>Identity of a completed folded RTL replay. This receipt grants no publication or evidence authority.</summary>
public sealed class RamFoldedRtlReplayIdentity
{
    internal RamFoldedRtlReplayIdentity(Guid invocation, string requestSha256, string snapshotSha256,
        string selection, RamWritebackPlan plan, string planSha256, string certificateSha256,
        string mappingSha256, string loweredHwirSha256, string rtlSha256)
    {
        Invocation = invocation;
        RequestSha256 = requestSha256;
        SnapshotSha256 = snapshotSha256;
        Selection = selection;
        BirSha256 = plan.BirSha256;
        ParentArchitectureSha256 = plan.ParentArchitectureSha256;
        ParentCheckpointSha256 = plan.ParentCheckpointSha256;
        ParentHwirSha256 = plan.ParentHwirSha256;
        PlanSha256 = planSha256;
        CertificateSha256 = certificateSha256;
        MappingSha256 = mappingSha256;
        LoweredHwirSha256 = loweredHwirSha256;
        RtlSha256 = rtlSha256;
    }

    public Guid Invocation { get; }
    public string RequestSha256 { get; }
    public string SnapshotSha256 { get; }
    public string Selection { get; }
    public string BirSha256 { get; }
    public string ParentArchitectureSha256 { get; }
    public string ParentCheckpointSha256 { get; }
    public string ParentHwirSha256 { get; }
    public string PlanSha256 { get; }
    public string CertificateSha256 { get; }
    public string MappingSha256 { get; }
    public string LoweredHwirSha256 { get; }
    public string RtlSha256 { get; }
}

public sealed record RamWritebackCandidate(RamWritebackPlan Plan, string PlanSha256, Guid Invocation,
    string RequestSha256, string SnapshotSha256, ClockedCompilationOutcome Result)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? MemoryMapping { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? MemoryMappingSha256 { get; init; }
    public string? CertificateSha256 { get; init; }
    public RamWritebackScheduleCertificate? Certificate { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public RamFoldedRtlReplayIdentity? FoldedRtlReplayIdentity { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public CompilationResult<ClockedCompilationOutcome>? FoldedRtlCompilation { get; internal init; }
    internal RamWritebackScheduleCertificate? HeaderFusionSchedule { get; init; }
    public string Publication => "NotRun";
    public string Verification => "NotRun";
}

/// <summary>Enabled-cycle feasibility of evaluating the next header at the current latch.</summary>
public sealed record RamWritebackHeaderFusionAnalysis(string RequestSha256, string SnapshotSha256,
    RamWritebackPlan Parent, int ParentInitiationInterval, RamWritebackScheduleCertificate Schedule)
{
    public string PhysicalRealization => "NotRun";
}

public sealed partial class HardwareCompiler
{
    public Task<RamWritebackCandidate> PipelineRamWritebackHeaderFusionMappingAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, "dedicated", true, null, false, token,
            bindBirSchedule: true, fullBirSchedule: true, headerFusion: HeaderFusionMode.Materialize, includeMapping: true);

    public Task<RamWritebackCandidate> ReplayRamWritebackHeaderFusionMappingAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string certPin, string hwirPin, bool emitRtl,
        CancellationToken token = default) =>
        ReplayRamWritebackHeaderFusionMappingAsync(input, store, hwirCheckpoint, certPin, hwirPin, null, emitRtl, token);

    public Task<RamWritebackCandidate> ReplayRamWritebackHeaderFusionMappingAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string certPin, string hwirPin, string? mappingPin,
        bool emitRtl, CancellationToken token = default)
    {
        RequireCertificatePin(certPin);
        if (hwirPin is not { Length: 64 } || !hwirPin.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("A canonical lowered HWIR pin is required.");
        if (mappingPin is not null && !HardwareBuildSession.IsSha256(mappingPin))
            throw new InvalidDataException("A canonical memory mapping pin is required.");
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, "dedicated", true, certPin, emitRtl, token,
            bindBirSchedule: true, expectedLoweredHwirSha256: hwirPin, fullBirSchedule: true,
            headerFusion: HeaderFusionMode.Materialize, includeMapping: true, expectedMemoryMappingSha256: mappingPin);
    }
    private enum HeaderFusionMode { None, Analyze, Materialize }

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

    /// <summary>Certify the checked BIR dataflow and periodic control of dedicated or shared writeback.</summary>
    public Task<RamWritebackCandidate> PipelineFullBirRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool emitRtl,
        CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, null, emitRtl, token,
            bindBirSchedule: true, bindSharedSchedule: selection != "dedicated", fullBirSchedule: true);

    /// <summary>Map the unfused periodic bank images of a verified full-BIR candidate.</summary>
    public Task<RamWritebackCandidate> PipelineFullBirRamWritebackMappingAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, null, false, token,
            bindBirSchedule: true, bindSharedSchedule: selection != "dedicated", fullBirSchedule: true,
            includeMapping: true);

    /// <summary>Check all three retained identities before emitting unfused writeback RTL.</summary>
    public Task<RamWritebackCandidate> ReplayFullBirRamWritebackMappingAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        string expectedLoweredHwirSha256, string expectedMemoryMappingSha256, bool emitRtl,
        CancellationToken token = default)
    {
        RequireCertificatePin(expectedCertificateSha256);
        if (expectedLoweredHwirSha256 is not { Length: 64 } || !expectedLoweredHwirSha256.All(char.IsAsciiHexDigitLower) ||
            expectedMemoryMappingSha256 is not { Length: 64 } || !expectedMemoryMappingSha256.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Canonical lowered HWIR and mapping pins are required for full-BIR replay.");
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, expectedCertificateSha256,
            emitRtl, token, bindBirSchedule: true, bindSharedSchedule: selection != "dedicated",
            expectedLoweredHwirSha256: expectedLoweredHwirSha256, fullBirSchedule: true, includeMapping: true,
            expectedMemoryMappingSha256: expectedMemoryMappingSha256);
    }

    /// <summary>Check a shorter enabled-cycle placement against the exact dedicated parent.</summary>
    public async Task<RamWritebackHeaderFusionAnalysis> AnalyzeRamWritebackHeaderFusionAsync(
        HardwareMemoryBirRequest input, CompilerStageStore store, string hwirCheckpoint,
        CancellationToken token = default)
    {
        RamWritebackCandidate baseline = await PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, "dedicated",
            true, null, false, token, bindBirSchedule: true, fullBirSchedule: true, headerFusion: HeaderFusionMode.Analyze)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (baseline.Result.Candidate is null || baseline.Certificate is not { } certificate ||
            baseline.HeaderFusionSchedule is not { } fused)
            throw new InvalidDataException("Header-fusion analysis requires a validated pending-image baseline.");
        return new(baseline.RequestSha256, baseline.SnapshotSha256, baseline.Plan,
            certificate.InitiationInterval, fused);
    }

    /// <summary>Materialize the verified folded-header placement as an unpublished HWIR candidate.</summary>
    public Task<RamWritebackCandidate> PipelineRamWritebackHeaderFusionAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, "dedicated", true, null, false, token,
            bindBirSchedule: true, fullBirSchedule: true, headerFusion: HeaderFusionMode.Materialize);

    /// <summary>Fold a dedicated header while retaining combinational lanes in the loop body.</summary>
    public Task<RamWritebackCandidate> PipelineSharedRamWritebackHeaderFusionAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, null, false, token,
            bindBirSchedule: true, bindSharedSchedule: true, fullBirSchedule: true, headerFusion: HeaderFusionMode.Materialize);

    /// <summary>Materialize the verified shared folded placement and its memory mapping.</summary>
    public Task<RamWritebackCandidate> PipelineSharedRamWritebackHeaderFusionMappingAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, CancellationToken token = default) =>
        PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, null, false, token,
            bindBirSchedule: true, bindSharedSchedule: true, fullBirSchedule: true,
            headerFusion: HeaderFusionMode.Materialize, includeMapping: true);

    /// <summary>Replay a folded-header candidate against its approved certificate and lowered HWIR.</summary>
    public Task<RamWritebackCandidate> ReplayRamWritebackHeaderFusionAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string expectedCertificateSha256,
        string expectedLoweredHwirSha256, bool emitRtl, CancellationToken token = default) =>
        ReplayRamWritebackHeaderFusionCoreAsync(input, store, hwirCheckpoint, "dedicated", false,
            expectedCertificateSha256, expectedLoweredHwirSha256, emitRtl, token);

    /// <summary>Replay the shared folded placement and require its exact certificate and HWIR.</summary>
    public Task<RamWritebackCandidate> ReplaySharedRamWritebackHeaderFusionAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        string expectedLoweredHwirSha256, bool emitRtl, CancellationToken token = default) =>
        ReplayRamWritebackHeaderFusionCoreAsync(input, store, hwirCheckpoint, selection, true,
            expectedCertificateSha256, expectedLoweredHwirSha256, emitRtl, token);

    /// <summary>Replay the shared folded placement and bind its mapping before backend emission.</summary>
    public Task<RamWritebackCandidate> ReplaySharedRamWritebackHeaderFusionMappingAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        string expectedLoweredHwirSha256, string? mappingPin, bool emitRtl, CancellationToken token = default) =>
        ReplayRamWritebackHeaderFusionCoreAsync(input, store, hwirCheckpoint, selection, true,
            expectedCertificateSha256, expectedLoweredHwirSha256, emitRtl, token, includeMapping: true, mappingPin: mappingPin);

    private Task<RamWritebackCandidate> ReplayRamWritebackHeaderFusionCoreAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool shared, string expectedCertificateSha256,
        string expectedLoweredHwirSha256, bool emitRtl, CancellationToken token,
        bool includeMapping = false, string? mappingPin = null)
    {
        RequireCertificatePin(expectedCertificateSha256);
        if (expectedLoweredHwirSha256 is not { Length: 64 } || !expectedLoweredHwirSha256.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("A canonical lowered HWIR pin is required for folded-header replay.");
        if (mappingPin is not null && !HardwareBuildSession.IsSha256(mappingPin))
            throw new InvalidDataException("A canonical memory mapping pin is required.");
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, expectedCertificateSha256,
            emitRtl, token, bindBirSchedule: true, bindSharedSchedule: shared, expectedLoweredHwirSha256: expectedLoweredHwirSha256,
            fullBirSchedule: true, headerFusion: HeaderFusionMode.Materialize, includeMapping: includeMapping,
            expectedMemoryMappingSha256: mappingPin);
    }

    public Task<RamWritebackCandidate> ReplayFullBirRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, string expectedCertificateSha256,
        string? expectedLoweredHwirSha256, bool emitRtl, CancellationToken token = default)
    {
        RequireCertificatePin(expectedCertificateSha256);
        if (expectedLoweredHwirSha256 is not null && !HardwareBuildSession.IsSha256(expectedLoweredHwirSha256))
            throw new InvalidDataException("A canonical lowered HWIR pin is required for exact writeback replay.");
        return PipelineRamWritebackCoreAsync(input, store, hwirCheckpoint, selection, true, expectedCertificateSha256,
            emitRtl, token, bindBirSchedule: true, bindSharedSchedule: selection != "dedicated", expectedLoweredHwirSha256,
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
        bool bindSharedSchedule = false, string? expectedLoweredHwirSha256 = null, bool fullBirSchedule = false,
        HeaderFusionMode headerFusion = HeaderFusionMode.None, bool includeMapping = false,
        string? expectedMemoryMappingSha256 = null, bool reportProfileRefusal = false)
    {
        string? opcode = selection == "dedicated" ? null : selection;
        if (string.IsNullOrEmpty(selection) || opcode is not null &&
            (!RamAllocationPlan.SupportsTemporalUnit(opcode) || RamAllocationPlan.UnitTiming(opcode) is not null))
            throw new InvalidDataException("Expected a dedicated or combinational shared RAM selection.");
        token.ThrowIfCancellationRequested();
        PersistentHardwareMemoryStages stages = persistentMemory ?? throw new InvalidDataException("A persistent RAM frontend is required.");
        if (bindSharedSchedule && !IsSharedWritebackSelection(selection))
            throw new InvalidDataException("Shared writeback requires an explicit combinational allocation without staged ports.");
        if (certified && !bindSharedSchedule && opcode is not null)
            throw new InvalidDataException("Certified writeback requires an exact dedicated HWIR checkpoint.");
        MemoryBirCheckpointResult saved = await stages.ResumePhysicalAsync(input, snapshot, request, store, hwirCheckpoint, opcode, token,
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
        RamLoopBound loop = reference.LoopBound;
        if (!loop.NestedLoops.IsDefault || loop.Latches.Skip(1).Any() ||
            loop.Phases.Single(p => p.Block == loop.Latch).FalseTarget is not null)
            throw new InvalidDataException("Writeback overlap requires a single unconditional latch.");
        int latch = loop.Phases.Single(p => p.Block == loop.Latch).Phase;
        int header = loop.Phases.Single(p => p.Block == loop.Header).Phase;
        string pc = $"cw_pc_{latch}";
        Dictionary<string, HwNode> lookup = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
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

        ImmutableArray<string>.Builder targets = ImmutableArray.CreateBuilder<string>();
        HashSet<int> writtenBanks = new HashSet<int>();
        foreach (RamRegisterBank bank in allocation.Banks)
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
            writtenBanks.Add(bank.Ordinal);
        }
        if (targets.Count == 0) throw new InvalidDataException("No latch writes to pipeline.");
        RamWritebackPlan plan = new RamWritebackPlan(allocation.BirSha256, architecture, hwirCheckpoint, parent,
            latch, header, targets.ToImmutable());
        // The parent architecture and HWIR pins already bind the selected units.
        string planPin = CompilerStageGraph.Hash(plan.Schema, plan);
        RamWritebackScheduleCertificate? certificate = null;
        RamWritebackScheduleCertificate? headerFusionSchedule = null;
        RamWritebackSchedule.VerifiedHeaderFusionPlacement? verifiedHeaderFusion = null;
        string? certificatePin = null;
        if (certified)
        {
            if (bindSharedSchedule == allocation.Units.IsEmpty)
                throw new InvalidDataException("Certified writeback allocation differs from its profile.");
            int interval = RamWritebackSchedule.InitiationInterval(loop, token,
                allowBalanced: fullBirSchedule && headerFusion == HeaderFusionMode.None);
            if (bindSharedSchedule || fullBirSchedule)
            {
                certificate = RamWritebackSchedule.Create(plan, reference, allocation, interval, token, fullBirSchedule, reportProfileRefusal);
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
            string certificateSchema = fullBirSchedule
                ? (bindSharedSchedule ? "circuitweave.ram-writeback-certificate/v4" : "circuitweave.ram-writeback-certificate/v5") :
                bindSharedSchedule ? "circuitweave.ram-writeback-certificate/v3" :
                bindBirSchedule ? "circuitweave.ram-writeback-certificate/v2" : "circuitweave.ram-writeback-certificate/v1";
            certificatePin = CompilerStageGraph.Hash(certificateSchema,
                new { RequestSha256 = request, SnapshotSha256 = snapshot, Selection = selection, Certificate = certificate });
            if (headerFusion != HeaderFusionMode.Materialize &&
                expectedCertificateSha256 is not null && certificatePin != expectedCertificateSha256)
                throw new InvalidDataException("Writeback certificate does not match the retained replay pin.");
            if (fullBirSchedule)
            {
                VerifyWritebackController(loop, lookup, token);
                if (headerFusion == HeaderFusionMode.None && !includeMapping)
                    RamWritebackMemoryMapping.VerifyUnfusedIssues(reference, plan, certificate, token);
            }
            if (headerFusion != HeaderFusionMode.None)
            {
                headerFusionSchedule = RamWritebackSchedule.AnalyzeHeaderFusion(plan, reference, allocation, token, reportProfileRefusal);
                verifiedHeaderFusion = RamWritebackSchedule.VerifiedHeaderFusionPlacement.Verify(
                    plan, reference, allocation, headerFusionSchedule, token);
                if (headerFusion == HeaderFusionMode.Materialize)
                {
                    RamWritebackScheduleCertificate fused = verifiedHeaderFusion.Certificate;
                    RamWritebackSchedule.RequirePendingImagePlacement(fused, writtenBanks, token);
                    string foldedSchema = bindSharedSchedule
                        ? "circuitweave.ram-writeback-certificate/v8" : "circuitweave.ram-writeback-certificate/v6";
                    certificatePin = CompilerStageGraph.Hash(foldedSchema,
                        new { RequestSha256 = request, SnapshotSha256 = snapshot, Selection = selection, Certificate = fused });
                    if (expectedCertificateSha256 is not null && certificatePin != expectedCertificateSha256)
                        throw new InvalidDataException("Folded-header certificate does not match the retained replay pin.");
                }
            }
        }
        HwValidationResult validation = LowerWriteback(original.Design, module, lookup, plan, certificate, writtenBanks,
            bindBirSchedule, token);
        if (headerFusion == HeaderFusionMode.Materialize)
        {
            if (validation.Validated is not { } pendingImage || verifiedHeaderFusion is not { } placement)
                throw new InvalidDataException("Folded-header lowering requires a validated pending-image baseline and placement.");
            try
            {
                validation = RamWritebackHeaderFusion.Lower(pendingImage, placement, token);
            }
            catch (RamFoldedNodeBudgetException error) when (!reportProfileRefusal)
            {
                throw new InvalidDataException(error.Message, error);
            }
            certificate = placement.Certificate;
        }
        if (certified && validation.Validated is { } lowered &&
            (original.TransactionFsm is not { } originalTiming || lowered.TransactionFsm != originalTiming))
            throw new InvalidDataException("Writeback lowering changed the admitted transaction timing or handshake.");
        Guid invocation = Guid.NewGuid();
        ClockedCompilationOutcome outcome = await clocked.CompileAsync(new(validation, emitRtl && !includeMapping)
            { ExpectedHwirSha256 = expectedLoweredHwirSha256 }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        byte[]? mapping = null;
        string? mappingSha256 = null;
        if (includeMapping && outcome.Candidate is { } mappedCandidate)
        {
            if (certificate is null || certificatePin is null)
                throw new InvalidDataException("A RAM mapping requires the verified writeback certificate.");
            // Validate the mapping against the same frozen HWIR used for emission.
            // Only a complete mapping can reach the backend on this path.
            mapping = RamWritebackMemoryMapping.Encode(reference, allocation, mappedCandidate.OpenDesign().Design,
                plan, planPin, certificate, certificatePin, request, snapshot, mappedCandidate.HwirSha256, selection, token,
                foldHeader: headerFusion == HeaderFusionMode.Materialize);
            mappingSha256 = Convert.ToHexStringLower(SHA256.HashData(mapping));
            token.ThrowIfCancellationRequested();
            if (expectedMemoryMappingSha256 is not null && mappingSha256 != expectedMemoryMappingSha256)
                throw new InvalidDataException("Memory mapping does not match the retained replay pin.");
            if (emitRtl)
                outcome = await clocked.EmitAsync(mappedCandidate, token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        if (includeMapping && headerFusion == HeaderFusionMode.None &&
            outcome.Outcome == CompilerOutcome.CandidateOnly &&
            (outcome.Candidate is not { } mapped || mappingSha256 is null ||
             expectedLoweredHwirSha256 is not null && mapped.HwirSha256 != expectedLoweredHwirSha256 ||
             emitRtl && (mapped.RtlSha256 is not { } rtl || !HardwareBuildSession.IsSha256(rtl))))
            throw new InvalidDataException("Unfused mapping candidate differs from the verified replay.");
        if (headerFusion == HeaderFusionMode.Materialize &&
            outcome is not ({ Outcome: CompilerOutcome.CandidateOnly, Candidate: not null } or
                { Outcome: CompilerOutcome.BackendFailed, PartialHwir: not null }))
            return new(plan, planPin, invocation, request, snapshot, outcome);
        RamFoldedRtlReplayIdentity? replayIdentity = null;
        CompilationResult<ClockedCompilationOutcome>? replayCompilation = null;
        if (headerFusion == HeaderFusionMode.Materialize && includeMapping && emitRtl &&
            expectedCertificateSha256 is not null && expectedLoweredHwirSha256 is not null &&
            expectedMemoryMappingSha256 is not null && outcome.Outcome == CompilerOutcome.CandidateOnly)
        {
            if (outcome is not { PartialHwir: null, Candidate: { RtlSha256: { } rtlPin } finalCandidate } ||
                certificate is null || certificatePin is null || mappingSha256 is null ||
                certificatePin != expectedCertificateSha256 || mappingSha256 != expectedMemoryMappingSha256 ||
                finalCandidate.HwirSha256 != expectedLoweredHwirSha256 ||
                !HardwareBuildSession.IsSha256(rtlPin) || invocation == Guid.Empty)
                throw new InvalidDataException("Folded RTL replay differs from its verified pins.");
            replayIdentity = new(invocation, request, snapshot, selection, plan, planPin, certificatePin,
                mappingSha256, finalCandidate.HwirSha256, rtlPin);
            replayCompilation = ClockedResult(invocation, request, snapshot, validation, outcome);
        }
        return new(plan, planPin, invocation, request, snapshot, outcome)
        { Certificate = certificate, CertificateSha256 = certificatePin, HeaderFusionSchedule = headerFusionSchedule,
            MemoryMapping = mapping, MemoryMappingSha256 = mappingSha256, FoldedRtlReplayIdentity = replayIdentity,
            FoldedRtlCompilation = replayCompilation };
    }

    private static bool SameWritebackControl(HwRegisterNode first, HwRegisterNode second) =>
        first.Clock == second.Clock && first.Enable == second.Enable &&
        first.EnablePolicy == second.EnablePolicy && second.Reset is { } reset &&
        first.Reset == reset with { Value = first.Reset?.Value ?? "" };

    private static void VerifyWritebackController(RamLoopBound loop, Dictionary<string, HwNode> nodes,
        CancellationToken token)
    {
        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(phase => phase.Block, StringComparer.Ordinal);
        string Pc(int phase) => FormattableString.Invariant($"cw_pc_{phase}");
        HwBitVectorType bit = new HwBitVectorType(1);
        HwRegisterNode latch = (HwRegisterNode)nodes[Pc(phases[loop.Latch].Phase)];
        Dictionary<int, HashSet<string>> incoming = loop.Phases.Select(phase => phase.Phase).Prepend(0)
            .ToDictionary(phase => phase, _ => new HashSet<string>(StringComparer.Ordinal));

        VerifyUnconditional(ReadEdge(0, phases[loop.Entry].Phase));
        foreach (RamControlPhase phase in loop.Phases)
        {
            token.ThrowIfCancellationRequested();
            int target = phase.TrueTarget is { } successor ? phases[successor].Phase : 0;
            HwMuxNode taken = ReadEdge(phase.Phase, target);
            if (phase.FalseTarget is { } alternative)
            {
                HwMuxNode other = ReadEdge(phase.Phase, phases[alternative].Phase);
                if (nodes.GetValueOrDefault(other.WhenTrue) is not HwOperationNode { Opcode: "not", Operands: [var input] } invert ||
                    input != taken.WhenTrue || invert.ResultType != bit)
                    throw new InvalidDataException("The RAM branch edges must use complementary predicates.");
            }
            else VerifyUnconditional(taken);
        }

        foreach ((int phase, HashSet<string>? expected) in incoming)
        {
            token.ThrowIfCancellationRequested();
            if (nodes.GetValueOrDefault(Pc(phase)) is not HwRegisterNode register ||
                register.Type != bit || register.Reset?.Value != (phase == 0 ? "1" : "0") ||
                !SameWritebackControl(latch, register))
                throw new InvalidDataException("Certified RAM phases must advance on the same enabled edge.");

            // Match the complete OR of transitions driving the state register.
            Stack<string> pending = new Stack<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            pending.Push(register.NextValue);
            while (pending.TryPop(out string? current))
            {
                token.ThrowIfCancellationRequested();
                if (expected.Remove(current)) continue;
                if (!seen.Add(current) || nodes.GetValueOrDefault(current) is not HwOperationNode
                    { Opcode: "or", Operands: [var left, var right] } join || join.ResultType != bit)
                    throw new InvalidDataException("A RAM phase has an unexpected incoming control edge.");
                pending.Push(left);
                pending.Push(right);
            }
            if (expected.Count != 0)
                throw new InvalidDataException("A RAM phase is missing an incoming control edge.");
        }

        HwMuxNode ReadEdge(int from, int to)
        {
            string id = FormattableString.Invariant($"cw_edge_{from}_{to}");
            if (nodes.GetValueOrDefault(id) is not HwMuxNode mux || mux.ResultType != bit ||
                mux.Condition != Pc(from) ||
                nodes.GetValueOrDefault(mux.WhenFalse) is not HwConstantNode { BitPattern: "0" } zero || zero.Type != bit ||
                !incoming[to].Add(id))
                throw new InvalidDataException("The physical RAM control edge differs from the certified phase graph.");
            return mux;
        }

        void VerifyUnconditional(HwMuxNode edge)
        {
            if (nodes.GetValueOrDefault(edge.WhenTrue) is not HwConstantNode { BitPattern: "1" } one || one.Type != bit)
                throw new InvalidDataException("A certified RAM control edge must be unconditional.");
        }
    }

    private static HwValidationResult LowerWriteback(HwDesign design, HwModule module,
        Dictionary<string, HwNode> lookup, RamWritebackPlan plan, RamWritebackScheduleCertificate? certificate,
        IReadOnlySet<int> writtenBanks, bool bindBirSchedule, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (certificate is not null)
            RamWritebackSchedule.RequirePendingImagePlacement(certificate, writtenBanks, token);
        else if (bindBirSchedule)
            throw new InvalidDataException("BIR-bound lowering requires a verified writeback certificate.");
        HashSet<string> targets = plan.Registers.ToHashSet(StringComparer.Ordinal);
        string Read(string id) => targets.Contains(id) ? "cw_wb_visible_" + id : id;
        const string pending = "cw_wb_pending";
        List<HwNode> nodes = new List<HwNode>();
        HwRegisterNode latch = (HwRegisterNode)lookup[$"cw_pc_{plan.LatchPhase}"];
        nodes.Add(latch with { Id = pending, NextValue = latch.Id });
        foreach (HwNode node in module.Nodes)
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
