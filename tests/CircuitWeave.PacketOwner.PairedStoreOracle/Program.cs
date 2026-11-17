using System.Text.Json;
using HybridCPU_ISE.Arch;
using YAKSys_Hybrid_CPU;
using YAKSys_Hybrid_CPU.Core;
using YAKSys_Hybrid_CPU.Core.Registers;
using YAKSys_Hybrid_CPU.Memory;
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
const string expectedCaller = "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203";
const string expectedScheduler = "1c9194930d14c1f1521c4eab6dd63b10438f45513088960e57ab1800929bd95f";
Require(Sha(callerPath) == expectedCaller && Sha(schedulerPath) == expectedScheduler, "Active packet-owner source hashes differ from the audited bytes.");

const int vt = 0;
const ulong codePc = 0x1000;
const ulong sentinel = 0xA5A5A5A5;
ulong[] targets = { 0x4000, 0x4040 };
ulong[] values = { 0x11223344, 0x55667788 };
var savedPod = Processor.Pods[0];
var savedMemorySubsystem = Processor.Memory;
Processor.CPU_Core? core = null;
try
{
    Processor.Pods[0] = new PodController(0, 0, new MicroOpScheduler());
    var memory = new Processor.MainMemoryArea();
    memory.AllocateMemory(0, 0x10000);
    byte[] raw = new byte[256];
    for (int slot = 0; slot < 2; slot++)
    {
        var store = new VLIW_Instruction
        {
            OpCode = IsaOpcodeValues.SW,
            Immediate = checked((ushort)targets[slot]),
            DestSrc1Pointer = VLIW_Instruction.PackArchRegs(VLIW_Instruction.NoArchReg, 0, (byte)(2 + slot))
        };
        Require(store.TryWriteBytes(raw.AsSpan(slot * 32, 32)), "Could not encode a canonical paired SW bundle slot.");
    }
    Require(memory.TryWritePhysicalRange(codePc, raw), "Could not write the two-store source bundle.");
    memory.PublishVliwBundleAnnotations(codePc, new VliwBundleAnnotations(
        Enumerable.Range(0, 8).Select(_ => new InstructionSlotMetadata(VtId.Create(vt), SlotMetadata.Default)).ToArray()));
    byte[] sentinelBytes = BitConverter.GetBytes((uint)sentinel);
    foreach (ulong target in targets)
        Require(memory.TryWritePhysicalRange(target, sentinelBytes), $"Could not initialize paired-store sentinel at {target:x}.");

    var processor = default(Processor);
    var memorySubsystem = MemorySubsystem.CreateForMainMemory(ref processor, memory);
    Processor.Memory = memorySubsystem;
    var geometry = memorySubsystem.PublishedPhysicalBankGeometry;
    Require(geometry.BankCount == 8 && geometry.BankWidthBytes == 64 && geometry.Generation.IsIssued,
        $"Unexpected published physical bank geometry: {geometry}.");
    int[] banks = targets.Select(address => (int)(address / (ulong)geometry.BankWidthBytes % (ulong)geometry.BankCount)).ToArray();
    Require(banks.SequenceEqual(new[] { 0, 1 }), "Probe addresses do not map to distinct current published banks.");
    Require(targets.All(address => address % (ulong)geometry.BankWidthBytes + 4 <= (ulong)geometry.BankWidthBytes),
        "A paired SW crosses its physical bank width.");

    core = new Processor.CPU_Core(0,
        CpuCorePlatformContext.CreateFixed(memory, ProcessorMode.Emulation).WithMemorySubsystem(memorySubsystem));
    core.ConfigureShadowFrontend(ShadowFrontendMode.Off);
    core.PrepareExecutionStart(codePc, vt);
    core.SetClusterPreparedMode(true);
    core.VectorConfig.FSP_Enabled = 0;
    core.WriteCommittedArch(vt, 2, values[0]);
    core.WriteCommittedArch(vt, 3, values[1]);

    byte[] ReadBytes(ulong address)
    {
        byte[] bytes = new byte[4];
        Require(memory.TryReadPhysicalRange(address, bytes), $"Could not read physical target {address:x}.");
        return bytes;
    }
    bool AllCommitted() => targets.Select((address, index) => BitConverter.ToUInt32(ReadBytes(address)) == (uint)values[index]).All(value => value);
    bool AllSentinel() => targets.All(address => BitConverter.ToUInt32(ReadBytes(address)) == (uint)sentinel);
    Require(AllSentinel(), "Paired-store sentinels were not established.");

    var observations = new List<object>();
    for (int cycle = 0; cycle < 32 && !AllCommitted(); cycle++)
    {
        core.ExecutePipelineCycle();
        var packet = core.Runtime.Admission.Handoff.IssuePacket;
        var dependencySummary = core.Runtime.Admission.Handoff.DependencySummary;
        string pairHazard = "NoDependencySummary";
        ulong memoryConflictMask = 0;
        if (dependencySummary is { } summary)
        {
            memoryConflictMask = summary.MemoryConflictMask;
            pairHazard = summary.QueryPairHazard(0, 1, packet.ScalarIssueMask, out var effect).ToString() + ":" + effect;
        }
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
                memoryAddress = op is LoadStoreMicroOp memoryOp ? memoryOp.MemoryAddress : (ulong?)null,
                memoryBankId = op is LoadStoreMicroOp bankedOp ? bankedOp.MemoryBankId : (int?)null,
                usesBaseRegisterAddressing = op is LoadStoreMicroOp basedOp && basedOp.UsesBaseRegisterAddressing,
                addressDisplacement = op is LoadStoreMicroOp displacedOp ? displacedOp.AddressDisplacement : (long?)null,
                attemptCurrent = attempt?.IsCurrent,
                workingSlotIndex = attempt?.ScheduledOperation.OperationId.WorkingSlotIndex,
                scheduledPhysicalLane = attempt?.ScheduledOperation.PhysicalLane,
                scheduledVirtualThread = attempt?.ScheduledOperation.OperationId.VirtualThreadId,
                canonicalStorePlan = op is StoreMicroOp typedStore && typedStore.CanonicalStorePlan is { } plan
                    ? new { plan.SourceRegisterId, plan.BaseRegisterId, plan.SignedDisplacement, plan.AccessSize, bindingOpcode = plan.GeneratedBinding.Opcode }
                    : null
            };
        }).Where(lane => lane.runtimeType?.EndsWith("StoreMicroOp", StringComparison.Ordinal) == true).ToArray();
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
            dependencies = new { memoryConflictMask = $"0x{memoryConflictMask:x16}", pairHazard },
            geometry = new { geometry.BankCount, geometry.BankWidthBytes, generation = geometry.Generation.Value },
            banks,
            storeLanes,
            targetBytes = targets.Select(ReadBytes).Select(bytes => Convert.ToHexString(bytes).ToLowerInvariant()).ToArray(),
            allCommitted = AllCommitted()
        });
    }

    await File.WriteAllTextAsync(output + ".observations.json", JsonSerializer.Serialize(observations, new JsonSerializerOptions { WriteIndented = true }));
    Require(AllCommitted(), "Both canonical paired Stores did not commit within 32 software cycles.");
    var admissionRow = observations.Select(row => JsonSerializer.SerializeToElement(row))
        .FirstOrDefault(row => row.GetProperty("storeLanes").GetArrayLength() > 0 &&
            row.GetProperty("telemetry").GetProperty("LocalSelectedValid").GetBoolean() &&
            row.GetProperty("telemetry").GetProperty("CaptureCycle").GetUInt64() == row.GetProperty("runtimeCycleCount").GetUInt64());
    Require(admissionRow.ValueKind != JsonValueKind.Undefined, "No paired Store packet-owner admission was observed.");
    JsonElement telemetry = admissionRow.GetProperty("telemetry");
    Require(telemetry.GetProperty("LocalSelectedValid").GetBoolean() &&
        telemetry.GetProperty("CaptureCycle").GetUInt64() == admissionRow.GetProperty("runtimeCycleCount").GetUInt64(),
        "Paired Store caller-local selection capture is not fresh.");
    Require(telemetry.GetProperty("admitted").GetBoolean() && telemetry.GetProperty("reason").GetString() == "None" &&
        telemetry.GetProperty("LocalSelected").GetByte() == 0x03 && telemetry.GetProperty("selected").GetByte() == 0x03 &&
        telemetry.GetProperty("issued").GetByte() == 0x03, "Both Store source slots were not admitted together.");
    Require(telemetry.GetProperty("PhysicalExecutable").GetByte() == 0x30 &&
        telemetry.GetProperty("NonScalarExecutable").GetByte() == 0x30, "Paired Stores did not claim both executable LSU lanes 4/5.");
    JsonElement packetAtGrant = admissionRow.GetProperty("packet");
    Require(packetAtGrant.GetProperty("UsesIssuePacketAsExecutionSource").GetBoolean() &&
        packetAtGrant.GetProperty("ScalarIssueMask").GetByte() == 0 && packetAtGrant.GetProperty("SelectedSlotMask").GetByte() == 0x03,
        "Paired Store handoff did not preserve both auxiliary source slots.");
    JsonElement lanes = admissionRow.GetProperty("storeLanes");
    Require(lanes.GetArrayLength() == 2, "Packet must contain exactly the two paired Store carriers.");
    foreach (JsonElement lane in lanes.EnumerateArray())
    {
        int slot = lane.GetProperty("sourceSlot").GetInt32();
        Require(slot is 0 or 1 && lane.GetProperty("occupied").GetBoolean() && lane.GetProperty("attemptCurrent").GetBoolean(),
            "One paired Store lacks its occupied lane/current issued attempt.");
        Require(lane.GetProperty("physicalLane").GetInt32() == 4 + slot && lane.GetProperty("scheduledPhysicalLane").GetInt32() == 4 + slot &&
            lane.GetProperty("workingSlotIndex").GetInt32() == slot && lane.GetProperty("scheduledVirtualThread").GetInt32() == vt,
            "Paired Store source-slot to physical-lane attempt mapping is inconsistent.");
        JsonElement plan = lane.GetProperty("canonicalStorePlan");
        Require(plan.GetProperty("SourceRegisterId").GetInt32() == 2 + slot && plan.GetProperty("BaseRegisterId").GetInt32() == 0 &&
            plan.GetProperty("SignedDisplacement").GetInt64() == (long)targets[slot] && plan.GetProperty("AccessSize").GetInt32() == 4 &&
            plan.GetProperty("bindingOpcode").GetInt32() == 174, "Paired canonical Store plan does not match its source slot.");
    }
    Require(AllCommitted(), "Final paired-store memory state differs from the source values.");

    var receipt = new
    {
        schema = "circuitweave.packet-owner-store-runtime-probe/v1",
        status = "PASS_ACTIVE_MODEL_CANONICAL_PAIRED_STORES",
        modelAssembly = typeof(Processor.CPU_Core).Assembly.Location,
        modelAssemblySha256 = Sha(typeof(Processor.CPU_Core).Assembly.Location),
        activeSources = new { callerSha256 = expectedCaller, schedulerSha256 = expectedScheduler },
        scenario = new { mnemonic = "SW", sourceSlots = new[] { 0, 1 }, baseRegister = 0, sourceRegisters = new[] { 2, 3 }, targets, banks, bankCount = geometry.BankCount, bankWidthBytes = geometry.BankWidthBytes, sentinel, values },
        resultMemoryBytes = targets.Select(ReadBytes).Select(bytes => Convert.ToHexString(bytes).ToLowerInvariant()).ToArray(),
        cpuCycleObservations = observations,
        limitations = new[] { "One successful canonical paired-SW software scenario only; no forced second-attempt rejection case.", "Software ExecutePipelineCycle observations, not physical clock/reset/stall or RAM-port cycle timing.", "No paired-Store RTL, replay/trap, CPU-top or pinned-Golden parity." }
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
    Processor.Memory = savedMemorySubsystem;
}
