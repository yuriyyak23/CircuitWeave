using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HybridCPU_ISE.Arch;
using YAKSys_Hybrid_CPU;
using YAKSys_Hybrid_CPU.Core;
using YAKSys_Hybrid_CPU.Core.Registers;
using YAKSys_Hybrid_CPU.Core.Registers.Retire;
using static YAKSys_Hybrid_CPU.Processor.CPU_Core;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string HashFile(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

if (args.Length != 1 || !Path.IsPathFullyQualified(args[0]))
    throw new ArgumentException("Expected one absolute JSONL output path under TEMP.");
var outputPath = Path.GetFullPath(args[0]);
var tempPath = Path.GetFullPath(Path.GetTempPath());
Require(outputPath.StartsWith(tempPath, StringComparison.OrdinalIgnoreCase), "Output must be under TEMP.");
Require(!File.Exists(outputPath), "Refusing to overwrite an existing observation file.");
for (var directory = new DirectoryInfo(Path.GetDirectoryName(outputPath)!); directory is not null; directory = directory.Parent)
    Require((directory.Attributes & FileAttributes.ReparsePoint) == 0, "Output path contains a reparse point.");

var modelAssembly = typeof(Processor.CPU_Core).Assembly.Location;
var sourceRoot = Environment.GetEnvironmentVariable("HYBRIDCPU_ISE_SOURCE_ROOT")
    ?? throw new InvalidOperationException("Set HYBRIDCPU_ISE_SOURCE_ROOT to the read-only ISE project root for source hashing.");
var sourceHashes = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["CPU_Core.PacketOwnerIssue.cs"] = HashFile(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "CPU_Core.PacketOwnerIssue.cs")),
    ["MicroOpScheduler.PacketOwner.cs"] = HashFile(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "Admission", "MicroOpScheduler.PacketOwner.cs")),
    ["MicroOpScheduler.Admission.cs"] = HashFile(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "Admission", "MicroOpScheduler.Admission.cs")),
    ["CPU_Core.PipelineExecution.StageFlow.cs"] = HashFile(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "ExecutionFlow", "StageFlow", "CPU_Core.PipelineExecution.StageFlow.cs"))
};
var localMaskCaptureSha = Environment.GetEnvironmentVariable("CW_PACKET_OWNER_LOCAL_MASK_CAPTURE_SOURCE_SHA256");
var localMaskCaptureEnabled = !string.IsNullOrWhiteSpace(localMaskCaptureSha);
var telemetrySourceSha = Environment.GetEnvironmentVariable("CW_PACKET_OWNER_LOCAL_MASK_TELEMETRY_STATE_SHA256");

var opcodes = new uint[] { IsaOpcodeValues.ADD, IsaOpcodeValues.SUB, IsaOpcodeValues.AND, IsaOpcodeValues.OR, IsaOpcodeValues.XOR };
var scenarios = 0;
await using var output = new StreamWriter(new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None));
foreach (ShadowFrontendMode mode in Enum.GetValues<ShadowFrontendMode>())
foreach (int vt in Enumerable.Range(0, 4))
foreach (int width in new[] { 2, 4 })
foreach (bool primed in new[] { false, true })
foreach (bool mutate in new[] { false, true })
foreach (bool coarseConflict in new[] { false, true })
foreach (uint opcode in opcodes)
{
    PodController savedPod = Processor.Pods[0];
    Processor.CPU_Core? core = null;
    int replacementStart = coarseConflict ? 21 : 6;
    int stride = coarseConflict ? 1 : 4;
    try
    {
        Processor.Pods[0] = new PodController(0, 0, new MicroOpScheduler());
        var memory = new Processor.MainMemoryArea();
        memory.AllocateMemory(0, 0x10000);
        foreach (ulong pc in new[] { 0x1000UL, 0x2000UL })
        {
            byte[] raw = new byte[256];
            for (int slot = 0; slot < width; slot++)
            {
                var instruction = new VLIW_Instruction
                {
                    OpCode = opcode,
                    DestSrc1Pointer = VLIW_Instruction.PackArchRegs((byte)((pc == 0x1000 ? 5 : replacementStart) + slot * stride), 1, 2)
                };
                Require(instruction.TryWriteBytes(raw.AsSpan(slot * 32, 32)), "Could not encode VLIW instruction.");
            }
            Require(memory.TryWritePhysicalRange(pc, raw), "Could not write VLIW bundle.");
            memory.PublishVliwBundleAnnotations(pc, new VliwBundleAnnotations(Enumerable.Range(0, 8)
                .Select(_ => new InstructionSlotMetadata(VtId.Create(vt), SlotMetadata.Default)).ToArray()));
        }

        core = new Processor.CPU_Core(0, CpuCorePlatformContext.CreateFixed(memory, ProcessorMode.Emulation));
        core.ConfigureShadowFrontend(mode);
        core.PrepareExecutionStart(0x1000, vt);
        core.SetClusterPreparedMode(true);
        core.VectorConfig.FSP_Enabled = 0;
        core.WriteCommittedArch(vt, 1, 19);
        core.WriteCommittedArch(vt, 2, 23);
        ulong expectedValue = opcode switch
        {
            IsaOpcodeValues.ADD => 42,
            IsaOpcodeValues.SUB => unchecked(19UL - 23UL),
            IsaOpcodeValues.AND => 19,
            IsaOpcodeValues.OR => 23,
            _ => 4
        };
        IEnumerable<int> DestinationRegisters(int start) => Enumerable.Range(0, width).Select(slot => start + slot * stride);
        bool DestinationsComplete(int start) => DestinationRegisters(start).All(reg => core.ReadCommittedArch(vt, reg) == expectedValue);

        var primingCycles = 0;
        if (primed)
        {
            for (; primingCycles < 24 && !DestinationsComplete(5); primingCycles++) core.ExecutePipelineCycle();
            Require(DestinationsComplete(5), "Priming instructions did not retire.");
            core.FlushPipeline();
            foreach (int reg in DestinationRegisters(5)) core.WriteCommittedArch(vt, reg, 0);
            core.WriteCommittedPc(vt, 0x1000);
            core.WriteActiveLivePc(0x1000);
        }

        var effects = new List<RetireRecord>();
        var cycleTrace = new List<object>();
        void CaptureCycle(string phase, int step)
        {
            var currentPacket = core.Runtime.Admission.Handoff.IssuePacket;
            var decision = core.TestLastPacketOwnerDecision;
            var lanes = Enumerable.Range(0, 8).Select(index =>
            {
                var lane = currentPacket.GetPhysicalLane((byte)index);
                var attempt = lane.MicroOp?.PostStageBIssuedAttempt;
                return new
                {
                    physicalLane = index,
                    slotIndex = lane.SlotIndex,
                    isOccupied = lane.IsOccupied,
                    hasMicroOp = lane.MicroOp is not null,
                    hasAttempt = attempt is not null,
                    attemptCurrent = attempt?.IsCurrent,
                    scheduledPhysicalLane = attempt?.ScheduledOperation.PhysicalLane,
                    scheduledVirtualThreadId = attempt?.ScheduledOperation.OperationId.VirtualThreadId,
                    attemptWorkingSlotIndex = attempt?.ScheduledOperation.OperationId.WorkingSlotIndex,
                    microOpRuntimeType = lane.MicroOp?.GetType().FullName,
                    nonScalarSelection = lane.IsNonScalarSelection
                };
            }).ToArray();
            var physicalMaskCapture = localMaskCaptureEnabled
                ? new
                {
                    valid = true,
                    nonScalarExecutableMask = core.Runtime.Telemetry.TestLastPacketOwnerMasks.NonScalarExecutable,
                    physicalExecutableMask = core.Runtime.Telemetry.TestLastPacketOwnerMasks.PhysicalExecutable,
                    localSelectedMask = core.Runtime.Telemetry.TestLastPacketOwnerMasks.LocalSelected,
                    captureCycle = core.Runtime.Telemetry.TestLastPacketOwnerMasks.CaptureCycle,
                    packetPc = core.Runtime.Telemetry.TestLastPacketOwnerMasks.PacketPc,
                    localSelectedValid = core.Runtime.Telemetry.TestLastPacketOwnerMasks.LocalSelectedValid,
                    draftScalarMask = core.Runtime.Telemetry.TestLastPacketOwnerMasks.DraftScalarMask,
                    draftAuxiliaryMask = core.Runtime.Telemetry.TestLastPacketOwnerMasks.DraftAuxiliaryMask,
                    resultScalarMask = core.Runtime.Telemetry.TestLastPacketOwnerMasks.ResultScalarMask,
                    resultAuxiliaryMask = core.Runtime.Telemetry.TestLastPacketOwnerMasks.ResultAuxiliaryMask,
                    schedulerAdmitted = core.Runtime.Telemetry.TestLastPacketOwnerAdmitted
                }
                : null;
            var decisionRecord = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["selected"] = decision.Selected,
                ["issued"] = decision.Issued,
                ["reason"] = decision.Reason.ToString(),
                ["unmapped"] = decision.Unmapped,
                ["current"] = decision.Current,
                ["sourceCurrent"] = decision.SourceCurrent
            };
            if (localMaskCaptureEnabled)
            {
                decisionRecord["callerLocalSelectedMask"] = decision.Selected;
                decisionRecord["callerLocalSelectedMaskSourceSha256"] = localMaskCaptureSha;
            }
            cycleTrace.Add(new
            {
                phase,
                step,
                cycleCount = core.Runtime.Telemetry.CycleCount,
                decodeValid = core.GetDecodeStage().Valid,
                packet = new { pc = currentPacket.PC, scalarIssueMask = currentPacket.ScalarIssueMask, selectedSlotMask = currentPacket.SelectedSlotMask, unmappedSelectedSlotMask = currentPacket.UnmappedSelectedSlotMask, usesIssuePacketAsExecutionSource = currentPacket.UsesIssuePacketAsExecutionSource },
                lastOwnerDecision = decisionRecord,
                physicalMaskCapture,
                lanes,
                retiredRegisterWrites = effects.Select(record => new { vt = record.VtId, archReg = record.ArchReg, value = record.Value }).ToArray()
            });
        }
        core.RetireCoordinator.TestAfterRetireRecord = record =>
        {
            if (record.Kind == RetireRecordKind.RegisterWrite)
            {
                Require(record.Value == core.ReadCommittedArch(record.VtId, record.ArchReg), "Retire callback observed a value not committed to architectural state.");
                effects.Add(record);
            }
        };

        ulong servedWarmBefore = core.ReadShadowFrontendSnapshot().ServedWarm;
        int issueCycles = 0;
        for (; issueCycles < 12 && !core.GetDecodeStage().Valid; issueCycles++)
        {
            core.ExecutePipelineCycle();
            CaptureCycle("issue", issueCycles);
        }
        var handoff = core.Runtime.Admission.Handoff.IssuePacket;
        Require(core.GetDecodeStage().Valid, "Decode did not become valid before the issue limit.");
        Require(handoff.UsesIssuePacketAsExecutionSource, "Execution did not use the issue packet as source.");

        int firstWidth = coarseConflict ? 1 : width;
        var attempts = Enumerable.Range(0, firstWidth)
            .Select(lane => handoff.GetPhysicalLane((byte)lane).MicroOp?.PostStageBIssuedAttempt)
            .ToArray();
        Require(attempts.All(attempt => attempt is not null), "A granted scalar lane has no PostStageBIssuedAttempt.");
        Require(attempts.Distinct().Count() == firstWidth, "Scalar lanes share a PostStageBIssuedAttempt identity.");
        Require(System.Numerics.BitOperations.PopCount((uint)handoff.ScalarIssueMask) == firstWidth, "Scalar issue mask does not match granted packet prefix.");
        for (int lane = 0; lane < firstWidth; lane++)
        {
            Require(attempts[lane]!.ScheduledOperation.PhysicalLane == lane, "Scheduled lane differs from packet physical lane.");
            Require(attempts[lane]!.ScheduledOperation.OperationId.VirtualThreadId == vt, "Scheduled VT differs from packet owner.");
        }
        Require(effects.Count == 0, "Register effects appeared before the execution/retire cycles.");

        var attemptSnapshot = attempts.Select((attempt, lane) => new
        {
            packetLane = lane,
            isCurrentAtGrant = attempt!.IsCurrent,
            scheduledPhysicalLane = attempt.ScheduledOperation.PhysicalLane,
            virtualThreadId = attempt.ScheduledOperation.OperationId.VirtualThreadId,
            hasRegisterEffectAtGrant = attempt.ScalarRegisterWriteEffect is not null
        }).ToArray();

        if (primed && mode == ShadowFrontendMode.ColdWarm)
            Require(core.ReadShadowFrontendSnapshot().ServedWarm > servedWarmBefore, "Primed ColdWarm case did not record a warm service.");

        var invalidatedAttempts = false;
        if (mutate)
        {
            core.VectorConfig.VL = core.VectorConfig.VL;
            invalidatedAttempts = attempts.All(attempt => !attempt!.IsCurrent && attempt.ScalarRegisterWriteEffect is null);
            Require(invalidatedAttempts, "Source invalidation did not retire packet-owner attempt identity.");
            bool staleRejected = false;
            try { attempts[0]!.CompleteScalarRegisterWrite(RetireRecord.RegisterWrite(vt, 3, expectedValue)); }
            catch (RetireEffectIdentityContractViolationException) { staleRejected = true; }
            Require(staleRejected, "Invalidated packet-owner attempt accepted a stale register effect.");
            core.WriteCommittedPc(vt, 0x2000);
            core.WriteActiveLivePc(0x2000);
        }

        int finalStart = mutate ? replacementStart : 5;
        int executionCycles = 0;
        for (; executionCycles < 24 && !DestinationsComplete(finalStart); executionCycles++)
        {
            core.ExecutePipelineCycle();
            CaptureCycle(mutate ? "post-invalidation-retry" : "execution-retire", executionCycles);
        }
        Require(DestinationsComplete(finalStart), "Expected destination registers did not reach committed state.");
        int[] expectedRegisters = DestinationRegisters(finalStart).ToArray();
        int[] retiredRegisters = effects.Select(record => record.ArchReg).ToArray();
        Require(expectedRegisters.SequenceEqual(retiredRegisters), "Retire register order differs from the original slot order.");
        Require(effects.All(record => record.VtId == vt && record.Value == expectedValue), "Retire record VT/value differs from the issued packet.");
        if (mutate)
            Require(DestinationRegisters(5).All(reg => core.ReadCommittedArch(vt, reg) == 0), "Invalidated old packet wrote a stale destination.");
        else
        {
            foreach (var attempt in attempts)
            {
                Require(attempt!.ScalarRegisterWriteEffect is not null, "Retired attempt did not acquire a scalar register effect.");
                bool duplicateRejected = false;
                try { attempt.CompleteScalarRegisterWrite(RetireRecord.RegisterWrite(vt, 3, expectedValue)); }
                catch (RetireEffectIdentityContractViolationException) { duplicateRejected = true; }
                Require(duplicateRejected, "Attempt accepted an effect with mismatched retirement identity.");
            }
        }

        var row = new
        {
            schema = "circuitweave.packet-owner-runtime-case/v1",
            scenario = new { shadowFrontendMode = mode.ToString(), vt, width, primed, mutate, coarseConflict, opcode },
            timing = new { primingCycles, issueCycles, executionCycles, note = "ExecutePipelineCycle software steps; no external clock/reset/stall signal exposed." },
            packet = new { pc = handoff.PC, scalarIssueMask = handoff.ScalarIssueMask, selectedSlotMask = handoff.SelectedSlotMask, unmappedSelectedSlotMask = handoff.UnmappedSelectedSlotMask },
            attemptsAtGrant = attemptSnapshot,
            cycleTrace,
            invalidatedAttempts,
            retire = new { registerWrites = effects.Select(record => new { vt = record.VtId, archReg = record.ArchReg, value = record.Value }).ToArray() },
            assertions = new { issuePacketIsExecutionSource = true, uniqueLaneAttemptIdentity = true, noEarlyRetire = true, originalOrderedRetire = true, staleAttemptRejected = mutate }
        };
        await output.WriteLineAsync(JsonSerializer.Serialize(row));
        scenarios++;
    }
    finally
    {
        try
        {
            if (core is not null)
            {
                core.RetireCoordinator.TestAfterRetireRecord = null;
                core.SetPipelineMode(false);
                core.FlushPipeline();
            }
        }
        finally { Processor.Pods[0] = savedPod; }
    }
}

int expectedScenarioCount = Enum.GetValues<ShadowFrontendMode>().Length * 4 * 2 * 2 * 2 * 2 * opcodes.Length;
Require(scenarios == expectedScenarioCount, $"Expected {expectedScenarioCount} scenarios from the active ShadowFrontendMode enum, produced {scenarios}.");
await output.DisposeAsync();
Console.WriteLine(JsonSerializer.Serialize(new
{
    status = "PASS_ACTIVE_MODEL_PACKET_OWNER_RUNTIME_ORACLE",
    scenarios,
    modelAssembly,
    modelAssemblySha256 = HashFile(modelAssembly),
    activeSourceHashes = sourceHashes,
    callerLocalSelectedMaskCapture = localMaskCaptureEnabled ? new { instrumentedCallerSourceSha256 = localMaskCaptureSha, instrumentedTelemetryStateSha256 = telemetrySourceSha, telemetryOnly = true } : null,
    observationsPath = outputPath,
    observationBytes = new FileInfo(outputPath).Length,
    observationSha256 = HashFile(outputPath),
    scope = "Software CPU pipeline issue packet ownership, granted attempts, invalidation and ordered retire; no RTL equivalence or physical clock/reset/stall model."
}));
