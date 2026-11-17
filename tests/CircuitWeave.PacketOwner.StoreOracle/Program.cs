using System.Text.Json;
using HybridCPU_ISE.Arch;
using YAKSys_Hybrid_CPU;
using YAKSys_Hybrid_CPU.Core;
using YAKSys_Hybrid_CPU.Core.Registers;
using static YAKSys_Hybrid_CPU.Processor.CPU_Core;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

if (args.Length != 1 || !Path.IsPathFullyQualified(args[0]))
    throw new ArgumentException("Expected one absolute JSON output path.");
var output = Path.GetFullPath(args[0]);
var sourceRoot = Environment.GetEnvironmentVariable("HYBRIDCPU_ISE_SOURCE_ROOT")
    ?? throw new InvalidOperationException("Set HYBRIDCPU_ISE_SOURCE_ROOT to the read-only ISE project root.");
var callerPath = Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "CPU_Core.PacketOwnerIssue.cs");
var schedulerPath = Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "Admission", "MicroOpScheduler.PacketOwner.cs");
var expectedCaller = "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203";
var expectedScheduler = "1c9194930d14c1f1521c4eab6dd63b10438f45513088960e57ab1800929bd95f";
Require(Sha(callerPath) == expectedCaller && Sha(schedulerPath) == expectedScheduler, "Active packet-owner source hashes differ from the audited bytes.");

const int vt = 0;
const ulong codePc = 0x1000;
const ulong storeAddress = 0x8004;
const ulong baseAddress = 0x8000;
const ulong storeValue = 0x12345678;
const ulong sentinel = 0xA5A5A5A5;
var savedPod = Processor.Pods[0];
Processor.CPU_Core? core = null;
try
{
    Processor.Pods[0] = new PodController(0, 0, new MicroOpScheduler());
    var memory = new Processor.MainMemoryArea();
    memory.AllocateMemory(0, 0x10000);
    byte[] raw = new byte[256];
    var store = new VLIW_Instruction
    {
        OpCode = IsaOpcodeValues.SW,
        Immediate = 4,
        DestSrc1Pointer = VLIW_Instruction.PackArchRegs(VLIW_Instruction.NoArchReg, 1, 2)
    };
    Require(store.TryWriteBytes(raw.AsSpan(0, 32)), "Could not encode the canonical singleton SW.");
    Require(memory.TryWritePhysicalRange(codePc, raw), "Could not write the source bundle.");
    memory.PublishVliwBundleAnnotations(codePc, new VliwBundleAnnotations(
        Enumerable.Range(0, 8).Select(_ => new InstructionSlotMetadata(VtId.Create(vt), SlotMetadata.Default)).ToArray()));
    byte[] sentinelBytes = BitConverter.GetBytes((uint)sentinel);
    Require(memory.TryWritePhysicalRange(storeAddress, sentinelBytes), "Could not initialize the store target sentinel.");

    core = new Processor.CPU_Core(0, CpuCorePlatformContext.CreateFixed(memory, ProcessorMode.Emulation));
    core.ConfigureShadowFrontend(ShadowFrontendMode.Off);
    core.PrepareExecutionStart(codePc, vt);
    core.SetClusterPreparedMode(true);
    core.VectorConfig.FSP_Enabled = 0;
    core.WriteCommittedArch(vt, 1, baseAddress);
    core.WriteCommittedArch(vt, 2, storeValue);

    var observations = new List<object>();
    byte[] observedMemory = new byte[4];
    bool ReadTarget() => memory.TryReadPhysicalRange(storeAddress, observedMemory) && BitConverter.ToUInt32(observedMemory) == (uint)storeValue;
    Require(memory.TryReadPhysicalRange(storeAddress, observedMemory) && BitConverter.ToUInt32(observedMemory) == (uint)sentinel, "Store target sentinel was not established.");

    for (int cycle = 0; cycle < 32 && !ReadTarget(); cycle++)
    {
        core.ExecutePipelineCycle();
        var packet = core.Runtime.Admission.Handoff.IssuePacket;
        var masks = core.Runtime.Telemetry.TestLastPacketOwnerMasks;
        var decision = core.TestLastPacketOwnerDecision;
        var storeLanes = Enumerable.Range(0, 8).Select(index =>
        {
            var lane = packet.GetPhysicalLane((byte)index);
            var op = lane.MicroOp;
            var attempt = op?.PostStageBIssuedAttempt;
            return new
            {
                physicalLane = index,
                sourceSlot = lane.SlotIndex,
                occupied = lane.IsOccupied,
                runtimeType = op?.GetType().FullName,
                attemptCurrent = attempt?.IsCurrent,
                workingSlotIndex = attempt?.ScheduledOperation.OperationId.WorkingSlotIndex,
                scheduledPhysicalLane = attempt?.ScheduledOperation.PhysicalLane,
                scheduledVirtualThread = attempt?.ScheduledOperation.OperationId.VirtualThreadId,
                canonicalStorePlan = op is StoreMicroOp typedStore && typedStore.CanonicalStorePlan is { } plan
                    ? new { plan.SourceRegisterId, plan.BaseRegisterId, plan.SignedDisplacement, plan.AccessSize, bindingOpcode = plan.GeneratedBinding.Opcode }
                    : null
            };
        }).Where(lane => lane.runtimeType?.EndsWith("StoreMicroOp", StringComparison.Ordinal) == true).ToArray();
        foreach (var lane in storeLanes)
        {
            Require(lane.occupied && lane.attemptCurrent == true, "Observed Store carrier is not occupied with a current attempt.");
            Require(lane.physicalLane is 4 or 5 && lane.scheduledPhysicalLane == lane.physicalLane, "Singleton Store did not retain the physical LSU lane 4/5.");
            Require(lane.sourceSlot == 0 && lane.workingSlotIndex == 0 && lane.scheduledVirtualThread == vt, "Store source-slot/attempt mapping is inconsistent.");
            Require(lane.canonicalStorePlan is { SourceRegisterId: 2, BaseRegisterId: 1, SignedDisplacement: 4, AccessSize: 4 }, "Store carrier lacks the expected canonical decoded address plan.");
        }
        bool targetChanged = memory.TryReadPhysicalRange(storeAddress, observedMemory) && BitConverter.ToUInt32(observedMemory) != (uint)sentinel;
        observations.Add(new
        {
            cycle,
            runtimeCycleCount = core.Runtime.Telemetry.CycleCount,
            telemetry = new
            {
                masks.LocalSelected,
                masks.PhysicalExecutable,
                masks.NonScalarExecutable,
                masks.CaptureCycle,
                masks.PacketPc,
                masks.LocalSelectedValid,
                masks.DraftScalarMask,
                masks.DraftAuxiliaryMask,
                masks.ResultScalarMask,
                masks.ResultAuxiliaryMask,
                admitted = core.Runtime.Telemetry.TestLastPacketOwnerAdmitted,
                selected = decision.Selected,
                issued = decision.Issued,
                reason = decision.Reason.ToString()
            },
            packet = new { packet.PC, packet.ScalarIssueMask, packet.SelectedSlotMask, packet.UsesIssuePacketAsExecutionSource },
            storeLanes,
            targetChanged,
            targetCommitted = ReadTarget()
        });
        if (!ReadTarget())
            Require(!targetChanged, "Store target changed before the complete committed store value appeared.");
    }

    Require(ReadTarget(), "Canonical singleton Store did not commit its expected SW value within 32 CPU cycles.");
    Require(observations.Count > 0, "No CPU cycle observations were captured.");
    Require(observations.Any(row => JsonSerializer.Serialize(row).Contains("StoreMicroOp", StringComparison.Ordinal)), "Store carrier never appeared in the packet trace.");
    var capturedAdmission = observations.FirstOrDefault(row => JsonSerializer.Serialize(row).Contains("StoreMicroOp", StringComparison.Ordinal));
    Require(capturedAdmission is not null, "No Store packet-owner admission observation was captured.");
    string admissionJson = JsonSerializer.Serialize(capturedAdmission);
    using (JsonDocument admission = JsonDocument.Parse(admissionJson))
    {
        JsonElement row = admission.RootElement;
        JsonElement telemetry = row.GetProperty("telemetry");
        Require(telemetry.GetProperty("LocalSelectedValid").GetBoolean() && telemetry.GetProperty("CaptureCycle").GetUInt64() == row.GetProperty("runtimeCycleCount").GetUInt64(), "Store local-mask telemetry is not a fresh source capture.");
        Require(telemetry.GetProperty("LocalSelected").GetByte() == 1 && telemetry.GetProperty("selected").GetByte() == 1 && telemetry.GetProperty("issued").GetByte() == 1, "Store source-slot selection/issue masks are not the singleton source bit.");
        Require(telemetry.GetProperty("PhysicalExecutable").GetByte() is 0x10 or 0x20, "Store executable mask is not one physical lane 4/5.");
        Require(row.GetProperty("packet").GetProperty("SelectedSlotMask").GetByte() == 1 && row.GetProperty("packet").GetProperty("ScalarIssueMask").GetByte() == 0, "Store source slot was not handed off as an auxiliary Store selection.");
        JsonElement lanes = row.GetProperty("storeLanes");
        Require(lanes.GetArrayLength() == 1, "Singleton Store packet materialized other Store carriers.");
    }
    using (JsonDocument finalCycle = JsonDocument.Parse(JsonSerializer.Serialize(observations[^1])))
        Require(finalCycle.RootElement.GetProperty("targetCommitted").GetBoolean(), "Final cycle receipt does not record the committed target value.");
    byte[] after = new byte[4];
    Require(memory.TryReadPhysicalRange(storeAddress, after) && BitConverter.ToUInt32(after) == (uint)storeValue, "Committed memory does not match the source register value.");

    var receipt = new
    {
        schema = "circuitweave.packet-owner-store-runtime-probe/v1",
        status = "PASS_ACTIVE_MODEL_CANONICAL_SINGLETON_STORE",
        modelAssembly = typeof(Processor.CPU_Core).Assembly.Location,
        modelAssemblySha256 = Sha(typeof(Processor.CPU_Core).Assembly.Location),
        activeSources = new { callerSha256 = expectedCaller, schedulerSha256 = expectedScheduler },
        instruction = new { mnemonic = "SW", immediate = 4, baseRegister = 1, sourceRegister = 2, target = storeAddress, sentinel, storeValue },
        resultMemoryBytes = Convert.ToHexString(after).ToLowerInvariant(),
        cpuCycleObservations = observations,
        limitations = new[] { "One ALU-independent canonical singleton Store scenario only.", "Software ExecutePipelineCycle observations, not physical clock/reset/stall or memory port timing.", "No RTL scheduler, Golden parity, trap/replay, or paired-store proof." }
    };
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    await File.WriteAllTextAsync(output, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
    Console.WriteLine(JsonSerializer.Serialize(new { status = receipt.status, cycles = observations.Count, output }));
}
finally
{
    if (core is not null)
    {
        core.SetPipelineMode(false);
        core.FlushPipeline();
    }
    Processor.Pods[0] = savedPod;
}
