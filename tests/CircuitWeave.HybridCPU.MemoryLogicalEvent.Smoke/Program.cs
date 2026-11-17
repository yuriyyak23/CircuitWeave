using CircuitWeave.HWIR;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using HybridCPU.Compiler.HardwareBridge.Hwir;
using System.Numerics;
using System.Text.Json;

if (args.Length > 0 && args[0] == "--pipeline-step")
    return await RunPipelineStepCandidate(args[1..]);

if (args.Length is not (7 or 8))
{
    Console.Error.WriteLine("Usage: <controller.cs> <binding.cs> <active-head> <publication-directory> <source-inventory.json> <captured-sources.json> <source-dependencies.json> [verified-rtl-run-directory]");
    return 2;
}

byte[] controller = File.ReadAllBytes(args[0]);
byte[] binding = File.ReadAllBytes(args[1]);
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign validated = BridgeHwirExplicitScalarLoadLogicalEvent.Compile(controller, binding, args[2], toolchain);
byte[] canonical = new CanonicalHwirSerializer().Serialize(validated);
Directory.CreateDirectory(args[3]);
RunIndependentTransitionVectors(validated.Design.Modules.Single(), Path.Combine(args[3], "memory-logical-event-vectors.txt"));
HardwareMlirModule candidateMlir = new HierarchicalCirctMlirLowerer().LowerToMlir(validated,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));
File.WriteAllText(Path.Combine(args[3], "memory-logical-event.mlir"), candidateMlir.Text, new System.Text.UTF8Encoding(false));
WriteSystemVerilogTestbench(validated.Design.Modules.Single(), Path.Combine(args[3], "memory-logical-event.tb.sv"));
string sourceDigest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(controller.Concat(binding).ToArray())).ToLowerInvariant();
byte[] inventoryBytes = File.ReadAllBytes(args[4]); byte[] capturedBytes = File.ReadAllBytes(args[5]); byte[] dependencyBytes = File.ReadAllBytes(args[6]);
string Sha(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
byte[]? rtlBytes = null, rtlMlirBytes = null, rtlRunBytes = null, simulationBytes = null;
if (args.Length == 8)
{
    string evidenceDirectory = Path.GetFullPath(args[7]);
    rtlBytes = File.ReadAllBytes(Path.Combine(evidenceDirectory, "memory-logical-event-rtl.sv"));
    rtlMlirBytes = File.ReadAllBytes(Path.Combine(evidenceDirectory, "memory-logical-event.mlir"));
    rtlRunBytes = File.ReadAllBytes(Path.Combine(evidenceDirectory, "memory-logical-event-rtl-run.json"));
    simulationBytes = File.ReadAllBytes(Path.Combine(evidenceDirectory, "simulation.log"));
    using var run = System.Text.Json.JsonDocument.Parse(rtlRunBytes);
    System.Text.Json.JsonElement root = run.RootElement;
    string[] failedReceiptChecks = new string?[]
    {
        root.GetProperty("schema").GetString() == "circuitweave.hybridcpu.memory-logical-event-rtl-run/v1" ? null : "schema",
        root.GetProperty("status").GetString() == "candidate-rtl-simulated-unqualified" ? null : "status",
        root.GetProperty("source").GetProperty("controllerSha256").GetString() == BridgeHwirExplicitScalarLoadLogicalEvent.ControllerSha256 ? null : "controller hash",
        root.GetProperty("source").GetProperty("bindingSha256").GetString() == BridgeHwirExplicitScalarLoadLogicalEvent.BindingSha256 ? null : "binding hash",
        root.GetProperty("lowering").GetProperty("canonicalHwirBytesSha256").GetString() == Sha(canonical) ? null : "canonical HWIR byte hash",
        root.GetProperty("rtl").GetProperty("sha256").GetString() == Sha(rtlBytes) ? null : "RTL hash",
        root.GetProperty("lowering").GetProperty("mlirSha256").GetString() == Sha(rtlMlirBytes) ? null : "MLIR hash",
        root.GetProperty("simulation").GetProperty("logSha256").GetString() == Sha(simulationBytes) ? null : "simulation log hash",
        root.GetProperty("simulation").GetProperty("result").GetString() == "PASS" ? null : "simulation result",
        root.GetProperty("simulation").GetProperty("vectors").GetInt32() == 400 ? null : "vector count",
        System.Text.Encoding.UTF8.GetString(simulationBytes).StartsWith("PASS independent memory logical-event RTL vectors: 400", StringComparison.Ordinal) ? null : "simulation log content"
    }.Where(x => x is not null).Select(x => x!).ToArray();
    if (failedReceiptChecks.Length != 0)
        throw new InvalidDataException("RTL run receipt mismatch: " + string.Join(", ", failedReceiptChecks));
}
using (var inventory = System.Text.Json.JsonDocument.Parse(inventoryBytes))
using (var captured = System.Text.Json.JsonDocument.Parse(capturedBytes))
using (var dependencies = System.Text.Json.JsonDocument.Parse(dependencyBytes))
{
    var inv = inventory.RootElement; var cap = captured.RootElement; var dep = dependencies.RootElement;
    string reportDigest = inv.GetProperty("semanticReportSha256").GetString()!;
    if (inv.GetProperty("disposition").GetString() != "incomplete-unqualified" ||
        cap.GetProperty("schema").GetString() != "circuitweave.captured-sources/v1" ||
        cap.GetProperty("inventorySha256").GetString() != Sha(inventoryBytes) ||
        dep.GetProperty("semanticReportSha256").GetString() != reportDigest)
        throw new InvalidDataException("Source inventory/capture/dependency provenance does not join.");
    var capturedFiles = cap.GetProperty("files").EnumerateArray().ToDictionary(f => f.GetProperty("path").GetString()!, StringComparer.OrdinalIgnoreCase);
    int checkedFiles = 0;
    foreach (var file in inv.GetProperty("capturedSourceFiles").EnumerateArray())
    {
        string path = file.GetProperty("path").GetString()!; long length = file.GetProperty("length").GetInt64(); string digest = file.GetProperty("sha256").GetString()!;
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != length || Sha(File.ReadAllBytes(path)) != digest || !capturedFiles.TryGetValue(path, out var item))
            throw new InvalidDataException("Captured source is missing, stale, or absent from source bundle: " + path);
        byte[] preview = item.GetProperty("bytes").GetBytesFromBase64();
        if (preview.LongLength != length || Sha(preview) != digest) throw new InvalidDataException("Captured source bundle bytes differ: " + path);
        checkedFiles++;
    }
    if (checkedFiles != capturedFiles.Count) throw new InvalidDataException("Captured source bundle has unindexed files.");
    Console.WriteLine($"Verified {checkedFiles} exact captured source files and inventory/dependency digests.");
}
byte[] candidateNote = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.logical-event-candidate/v1", disposition = "producerObservedUnqualified",
    timeBasis = "serializedLogicalEventOrder", physicalCyclesEstablished = false,
    sourceCaptureSha256 = Sha(capturedBytes), sourceInventorySha256 = Sha(inventoryBytes),
    sourceDependencySha256 = Sha(dependencyBytes), sourcePairSha256 = sourceDigest,
    hwirSha256 = validated.CanonicalDigest, nodes = validated.Design.Modules.Single().Nodes.Count,
    eventHorizon = 4096, outstandingCapacity = 8,
    excludedClaims = new[] { "physicalClock", "reset", "stall", "simultaneousArbitration", "physicalRamTiming", "cpuEquivalence" },
    rtlSimulation = rtlBytes is null ? "not-supplied" : "400 independent logical-event vectors passed in Icarus; not cycle or Golden equivalence",
    rtlSha256 = rtlBytes is null ? null : Sha(rtlBytes),
    rtlRunSha256 = rtlRunBytes is null ? null : Sha(rtlRunBytes)
});
var supplements = new List<StudioSupplementArtifact> {
    new StudioSupplementArtifact("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventoryBytes, Sha(inventoryBytes)),
    new StudioSupplementArtifact("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capturedBytes, Sha(capturedBytes)),
    new StudioSupplementArtifact("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencyBytes, Sha(dependencyBytes)),
    new StudioSupplementArtifact("memory-logical-event-candidate", StudioArtifactKind.CandidateRunProvenance, "memory-logical-event-candidate.json", candidateNote, Sha(candidateNote))
};
if (rtlBytes is not null && rtlMlirBytes is not null && rtlRunBytes is not null && simulationBytes is not null)
{
    supplements.Add(new StudioSupplementArtifact("memory-logical-event-rtl", StudioArtifactKind.SystemVerilog, "memory-logical-event-rtl.sv", rtlBytes, Sha(rtlBytes)));
    supplements.Add(new StudioSupplementArtifact("memory-logical-event-mlir", StudioArtifactKind.Mlir, "memory-logical-event.mlir", rtlMlirBytes, Sha(rtlMlirBytes)));
    supplements.Add(new StudioSupplementArtifact("memory-logical-event-rtl-run", StudioArtifactKind.CandidateRunProvenance, "memory-logical-event-rtl-run.json", rtlRunBytes, Sha(rtlRunBytes)));
    supplements.Add(new StudioSupplementArtifact("memory-logical-event-simulation-log", StudioArtifactKind.CandidateRunProvenance, "memory-logical-event-simulation.log", simulationBytes, Sha(simulationBytes)));
}
var stages = Enum.GetValues<CompilationStage>().Select(stage => new CompilationStageRecord(stage,
    stage == CompilationStage.HardwareIrValidation || (rtlBytes is not null && stage is CompilationStage.RtlEmission or CompilationStage.IndependentVerification)
        ? CompilationStageStatus.Completed : CompilationStageStatus.NotRun,
    stage switch
    {
        CompilationStage.HardwareIrValidation => "Bounded logical-event candidate passed HWIR semantic validation.",
        CompilationStage.RtlEmission when rtlBytes is not null => "CIRCT emitted a source-bound combinational candidate; see hash-pinned run receipt.",
        CompilationStage.IndependentVerification when rtlBytes is not null => "Icarus matched an independent logical-event reference for 400 vectors; no cycle/Golden equivalence.",
        _ => "Not run for this source inventory/event-transition candidate."
    })).ToArray();
var request = new StudioCompilerPublicationRequest("hybridcpu-memory-logical-event", "HybridCPU explicit scalar-load logical-event candidate",
    "memory-logical-event-" + validated.CanonicalDigest[..12], validated,
    new HwTargetDescription("logical-event-combinational", "unqualified", "candidate", "HWIR comb"), stages,
    Supplements: supplements, SourceDigest: sourceDigest);
StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, Path.GetFullPath(args[3]));

byte[] mutated = (byte[])controller.Clone();
mutated[mutated.Length / 2] ^= 1;
try
{
    BridgeHwirExplicitScalarLoadLogicalEvent.Compile(mutated, binding, args[2], toolchain);
    throw new InvalidOperationException("Mutated controller source was accepted.");
}
catch (InvalidDataException)
{
}

Console.WriteLine($"Published StructuralOnly bounded logical-event HWIR: {validated.Design.Modules.Single().Nodes.Count} nodes; HWIR SHA-256 {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(canonical)).ToLowerInvariant()}");
Console.WriteLine($"Manifest: {receipt.StableManifestPath}; snapshot: {receipt.SnapshotDigest}");
Console.WriteLine("Scope remains logical event order only; no physical clock, reset, RAM, or CPU equivalence.");
return 0;

static void RunIndependentTransitionVectors(HwModule module, string vectorPath,
    IEnumerable<string>? additionalOutputNames = null, bool includePostEdgeStallProbe = false,
    string? evaluatorEvidencePath = null)
{
    var inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToDictionary(p => p.Name, p => BigInteger.Zero, StringComparer.Ordinal);
    var drivers = module.Nodes.OfType<HwOutputDriveNode>().ToDictionary(n => n.OutputPort, n => n.Value, StringComparer.Ordinal);
    var nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
    var widths = module.Ports.ToDictionary(p => p.Name, p => p.Type.Width, StringComparer.Ordinal);
    BigInteger Mask(int width) => (BigInteger.One << width) - BigInteger.One;
    Dictionary<string, BigInteger> Evaluate()
    {
        var cache = new Dictionary<string, BigInteger>(inputs, StringComparer.Ordinal);
        BigInteger Signal(string id)
        {
            if (cache.TryGetValue(id, out var found)) return found;
            HwNode node = nodes[id]; BigInteger result = node switch
            {
                HwConstantNode c => Convert.ToUInt64(c.BitPattern, 2),
                HwMuxNode m => Signal(m.Condition) != BigInteger.Zero ? Signal(m.WhenTrue) : Signal(m.WhenFalse),
                HwOperationNode o => Apply(o),
                _ => throw new InvalidDataException("Independent evaluator refused node " + node.GetType().Name)
            };
            cache[id] = result;
            return result;
        }
        BigInteger Apply(HwOperationNode op)
        {
            var a = op.Operands.Select(Signal).ToArray();
            BigInteger value = op.Opcode switch
            {
                "eq" => a[0] == a[1] ? BigInteger.One : BigInteger.Zero,
                "and" => a.Aggregate((x, y) => x & y),
                "or" => a.Aggregate(BigInteger.Zero, (x, y) => x | y),
                "xor" => a.Aggregate(BigInteger.Zero, (x, y) => x ^ y),
                "add" => a.Aggregate(BigInteger.Zero, (x, y) => x + y),
                "ult64" => a[0] < a[1] ? BigInteger.One : BigInteger.Zero,
                "zext" or "trunc" or "bitcast" => a[0],
                _ => throw new InvalidDataException("Independent evaluator missing opcode " + op.Opcode)
            };
            return value & Mask(op.ResultType.Width);
        }
        return drivers.ToDictionary(kv => kv.Key, kv => Signal(kv.Value), StringComparer.Ordinal);
    }
    string[] fields = ["phase", "id", "device", "address", "size", "bank_index", "bank_generation", "data", "succeeded", "published_cycle"];
    var slots = Enumerable.Range(0, 8).Select(_ => new Slot()).ToArray(); uint eventCount = 0; ulong cycle = 0, nextId = 1;
    var random = new Random(0x4d454d32); int checkedSteps = 0;
    string[] inputNames = module.Ports.Where(p => p.Direction == HwPortDirection.Input).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
    string[] outputNames = module.Ports.Where(p => p.Direction == HwPortDirection.Output).Select(p => p.Name)
        .Concat(additionalOutputNames ?? []).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToArray();
    using var vectors = new StreamWriter(vectorPath, false, new System.Text.UTF8Encoding(false));
    int[] directedEvents = [0,1,1,1,2,0,0,0,0, 1,1,1,1,1,1,1,1,1, 2,2,2,2,2,2,2,2, 0,3,0,1,3,1,0,
        0,0,0,3,1,3,1,1,2,0,1,1,3,2];
    int gateDisabledSteps = 0, enabledStallSteps = 0, edgeTwoCompletionChecks = 0;
    int staleQueuedHeadChecks = 0, canceledInServiceChecks = 0, canceledPublishedTakeChecks = 0;
    for (int step = 0; step < 400; step++)
    {
        // The transition interface accepts explicit current state. Start a fresh
        // source-initialized trace here so queue tombstone/cancel ordering is
        // deterministic; this is not a hardware reset port or reset claim.
        if (step == 33)
        {
            slots = Enumerable.Range(0, 8).Select(_ => new Slot()).ToArray();
            eventCount = 0; cycle = 0; nextId = 1;
        }
        int eventKind = step < directedEvents.Length ? directedEvents[step] : step % 4;
        int size = step == 32 ? 3 : new[] { 1, 2, 4, 8 }[random.Next(4)];
        ulong requestId = step == 4 ? 1UL : step is >= 18 and <= 25 ? (ulong)(step - 17) : step is 27 or 30 ? nextId - 1 :
            step == 36 ? 1UL : step == 38 ? 2UL : step == 41 ? 3UL : step is 45 or 46 ? 4UL : (ulong)random.Next(1, 18);
        bool pipelineEnabled = step == 2 ? false : step < 5 || step is >= 33 and <= 46 ? true : random.Next(2) != 0;
        bool stallProbe = step is 1 or 3 || (step >= 5 && random.Next(2) != 0);
        if (inputs.ContainsKey("pipeline_enabled")) inputs["pipeline_enabled"] = pipelineEnabled ? 1 : 0;
        inputs["event_count"] = eventCount; inputs["cycle"] = cycle; inputs["next_id"] = nextId; inputs["event_kind"] = eventKind;
        inputs["request_id"] = requestId; inputs["device"] = (ulong)random.NextInt64(1, 1000); inputs["address"] = (ulong)random.NextInt64(0, long.MaxValue);
        inputs["size"] = size; inputs["bank_index"] = random.Next(0, 32); inputs["bank_generation"] = 1 + random.Next(0, 20); inputs["capture_ok"] = BigInteger.One;
        inputs["backend_valid"] = BigInteger.Zero; inputs["backend_succeeded"] = random.Next(2); inputs["backend_data"] = (ulong)random.NextInt64(0, long.MaxValue);
        for (int i = 0; i < slots.Length; i++)
        {
            Slot s = slots[i];
            foreach (string f in fields) inputs[$"s{i}_{f}"] = s.Get(f);
        }
        Slot? oldest = slots.Where(s => s.Phase == 1).OrderBy(s => s.Id).FirstOrDefault();
        if (eventKind == 1 && oldest is not null)
        {
            inputs["backend_valid"] = 1; inputs["backend_id"] = oldest.Id; inputs["backend_device"] = oldest.Device;
            inputs["backend_address"] = oldest.Address; inputs["backend_size"] = oldest.Size; inputs["backend_bank_index"] = oldest.Bank;
            inputs["backend_bank_generation"] = oldest.Generation;
        }
        var actual = Evaluate();
        var expected = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
        bool valid = (!inputs.ContainsKey("pipeline_enabled") || pipelineEnabled) && eventCount < 4096 && nextId is > 0 and <= 4097 && cycle <= eventCount && (ulong)eventCount + 1 >= nextId;
        if (oldest is not null && eventKind == 1)
        {
            valid &= inputs["backend_valid"] == 1;
            foreach (string f in new[] { "id", "device", "address", "size", "bank_index", "bank_generation" })
                valid &= inputs["backend_" + f] == oldest.Get(f);
        }
        bool accept = eventKind == 0 && valid && size is 1 or 2 or 4 or 8 && slots.Any(s => s.Phase == 0);
        bool advance = eventKind == 1 && valid; int free = Array.FindIndex(slots, s => s.Phase == 0);
        Check("valid", valid ? 1 : 0);
        if (outputNames.Contains("pipeline_edge", StringComparer.Ordinal))
        {
            expected["pipeline_edge"] = pipelineEnabled ? 1 : 0;
            if (!pipelineEnabled) gateDisabledSteps++;
            if (pipelineEnabled && stallProbe && eventKind == 1)
            {
                enabledStallSteps++;
            }
        }
        if (step == 1 && (slots[0].Phase != 1 || cycle != 0))
            throw new InvalidDataException("Directed request was not queued before its first enabled memory edge.");
        if (step == 2 && (slots[0].Phase != 2 || cycle != 1))
            throw new InvalidDataException("Disabled pipeline invocation advanced the in-service request.");
        if (step == 3)
        {
            if (slots[0].Phase != 2 || cycle != 1)
                throw new InvalidDataException("Disabled hold before second enabled edge was not preserved.");
        }
        Check("next_event_count", valid ? eventCount + 1 : eventCount); Check("next_cycle", advance ? cycle + 1 : cycle); Check("next_request_id", accept ? nextId + 1 : nextId);
        Check("admission_status", eventKind == 0 && valid ? (size is 1 or 2 or 4 or 8 ? free >= 0 ? 1 : 2 : 3) : 0);
        Check("accepted_id", accept ? nextId : 0); Check("serviced", advance && oldest is not null ? 1 : 0);
        foreach (string f in new[] { "id", "device", "address", "size", "bank_index", "bank_generation" })
            Check("service_" + f, advance && oldest is not null ? oldest.Get(f) : 0);
        int published = 0; bool take = false, cancel = false;
        for (int i = 0; i < slots.Length; i++)
        {
            Slot s = slots[i]; bool remove = valid && ((eventKind == 2 && s.Phase == 3 && s.Id == requestId) || (eventKind == 3 && s.Phase != 0 && s.Id == requestId));
            take |= valid && eventKind == 2 && s.Phase == 3 && s.Id == requestId; cancel |= valid && eventKind == 3 && s.Phase != 0 && s.Id == requestId;
            bool publish = advance && s.Phase == 2; bool service = advance && oldest == s;
            int phase = remove ? 0 : accept && free == i ? 1 : service ? 2 : publish ? 3 : s.Phase;
            ulong data = service ? (ulong)inputs["backend_data"] & (s.Size == 8 ? ulong.MaxValue : (1UL << ((int)s.Size * 8)) - 1) : s.Data;
            bool succeeded = service ? inputs["backend_succeeded"] == 1 : s.Succeeded;
            ulong pubCycle = publish ? cycle + 1 : s.PublishedCycle;
            Check($"next_s{i}_phase", phase); Check($"next_s{i}_data", data); Check($"next_s{i}_succeeded", succeeded ? 1 : 0); Check($"next_s{i}_published_cycle", pubCycle);
            if (publish) published++;
        }
        Check("taken", take ? 1 : 0); Check("canceled", cancel ? 1 : 0); Check("published_count", published);
        if (step == 36)
        {
            if (!cancel || slots.Single(s => s.Id == 1).Phase != 1)
                throw new InvalidDataException("Directed cancellation did not remove the queued FIFO head.");
            staleQueuedHeadChecks++;
        }
        if (step == 37 && (actual["serviced"] != 1 || actual["service_id"] != 2))
            throw new InvalidDataException("Service after a canceled FIFO head did not select the next live request.");
        if (step == 38)
        {
            if (!cancel || slots.Single(s => s.Id == 2).Phase != 2)
                throw new InvalidDataException("Directed cancellation did not remove an in-service completion.");
            canceledInServiceChecks++;
        }
        if (step == 39 && (actual["serviced"] != 1 || actual["service_id"] != 3))
            throw new InvalidDataException("Canceled in-service identity blocked the next queued read.");
        if (step == 40 && (published != 1 || !actual.ContainsKey("next_s2_phase") || actual["next_s2_phase"] != 3))
            throw new InvalidDataException("Live queued read did not publish on the edge after service.");
        if (step == 45 && !cancel)
            throw new InvalidDataException("Published completion could not be canceled before take.");
        if (step == 46 && (take || actual["taken"] != 0))
        {
            throw new InvalidDataException("Canceled published completion remained available to take.");
        }
        if (step == 46) canceledPublishedTakeChecks++;
        if (take)
        {
            Slot taken = slots.Single(s => s.Phase == 3 && s.Id == requestId);
            Check("taken_data", taken.Data); Check("taken_succeeded", taken.Succeeded ? 1 : 0); Check("taken_published_cycle", taken.PublishedCycle);
        }
        else { Check("taken_data", 0); Check("taken_succeeded", 0); Check("taken_published_cycle", 0); }
        var nextSlots = new Slot[8];
        for (int i = 0; i < slots.Length; i++)
        {
            Slot s = slots[i]; bool remove = valid && ((eventKind == 2 && s.Phase == 3 && s.Id == requestId) || (eventKind == 3 && s.Phase != 0 && s.Id == requestId));
            bool publish = advance && s.Phase == 2; bool service = advance && oldest == s; bool insert = accept && free == i;
            nextSlots[i] = remove ? new Slot() : insert ? new Slot(1,nextId,(ulong)inputs["device"],(ulong)inputs["address"],(uint)size,(uint)inputs["bank_index"],(ulong)inputs["bank_generation"]) :
                new Slot(publish ? 3 : service ? 2 : s.Phase,s.Id,s.Device,s.Address,s.Size,s.Bank,s.Generation,service ? (ulong)inputs["backend_data"] & (s.Size == 8 ? ulong.MaxValue : (1UL << ((int)s.Size*8))-1) : s.Data,service ? inputs["backend_succeeded"]==1 : s.Succeeded,publish ? cycle+1 : s.PublishedCycle);
        }
        for (int i = 0; i < nextSlots.Length; i++)
            foreach (string f in fields)
                if (nextSlots[i].Phase != 0 || f == "phase") Check($"next_s{i}_{f}", nextSlots[i].Get(f));
        slots = nextSlots; if(valid) eventCount++; if(advance) cycle++; if(accept) nextId++; checkedSteps++;
        if (step == 3)
        {
            if (slots[0].Phase != 3 || slots[0].PublishedCycle != 2 || cycle != 2)
                throw new InvalidDataException("Explicit scalar-load completion was not published at the second enabled controller edge.");
            edgeTwoCompletionChecks++;
        }
        foreach (string name in outputNames)
        {
            if (expected.ContainsKey(name)) continue;
            if (name.StartsWith("next_s", StringComparison.Ordinal) && name.EndsWith("_phase", StringComparison.Ordinal) == false)
            {
                int separator = name.IndexOf('_', 6);
                if (separator > 6 && int.TryParse(name.AsSpan(6, separator - 6), out int slot) &&
                    expected.TryGetValue($"next_s{slot}_phase", out BigInteger phase) && phase == 0)
                { expected[name] = actual[name]; continue; } // Payload of an empty slot is source-defined as unspecified.
            }
            throw new InvalidDataException($"Independent model has no expectation for output {name}.");
        }
        vectors.WriteLine(string.Join(' ', inputNames.Select(n => inputs[n].ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Concat(outputNames.Select(n => expected[n].ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .Concat(includePostEdgeStallProbe ? [stallProbe ? "1" : "0"] : [])));
        void Check(string key, BigInteger expectedValue)
        {
            expected[key] = expectedValue;
            if (!actual.TryGetValue(key, out BigInteger observed)) throw new InvalidDataException($"HWIR output missing {key}.");
            if (observed != expectedValue) throw new InvalidDataException($"{key} mismatch at step {step}: expected {expectedValue}, actual {observed}");
        }
    }
    vectors.Flush();
    Console.WriteLine($"Independent HWIR evaluator matched {checkedSteps} serialized logical-event transitions (seed 0x4d454d32).");
    if (outputNames.Contains("pipeline_edge", StringComparer.Ordinal))
    {
        if (gateDisabledSteps == 0 || enabledStallSteps == 0 || edgeTwoCompletionChecks != 1)
            throw new InvalidDataException("Pipeline gate directed coverage incomplete.");
        Console.WriteLine($"Pipeline gate coverage: disabled holds={gateDisabledSteps}; enabled+post-edge-stall advances={enabledStallSteps}; edge-2 completion checks={edgeTwoCompletionChecks}.");
    }
    if (staleQueuedHeadChecks != 1 || canceledInServiceChecks != 1 || canceledPublishedTakeChecks != 1)
        throw new InvalidDataException("Directed queue/cancel/take lifecycle coverage incomplete.");
    Console.WriteLine("Directed lifecycle coverage: canceled queued head skipped; canceled in-service completion suppressed; canceled published completion unavailable to take.");
    if (evaluatorEvidencePath is not null)
    {
        byte[] report = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.hybridcpu.pipeline-memory-independent-evaluator/v1",
            result = "PASS",
            vectors = checkedSteps,
            directedTrace = new { startStep = 33, endStep = 46, stateBasis = "explicit source-initialized transition inputs; not physical reset" },
            staleQueuedHeadSkippedChecks = staleQueuedHeadChecks,
            canceledInServiceCompletionSuppressedChecks = canceledInServiceChecks,
            canceledPublishedCompletionUnavailableToTakeChecks = canceledPublishedTakeChecks,
            pipelineDisabledHoldChecks = gateDisabledSteps,
            enabledPostEdgeStallAdvanceChecks = enabledStallSteps,
            secondEnabledControllerEdgePublicationChecks = edgeTwoCompletionChecks,
            reference = "Separate C# state-transition model checked every HWIR output; generated RTL testbench consumes the same serialized expected vectors."
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllBytes(evaluatorEvidencePath, report);
    }

}

static void WriteSystemVerilogTestbench(HwModule module, string path, bool includePostEdgeStallProbe = false)
{
    string[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
    string[] outputs = module.Ports.Where(p => p.Direction == HwPortDirection.Output).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
    var text = new System.Text.StringBuilder();
    text.AppendLine("module memory_logical_event_tb;");
    foreach (HwPortContract port in module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))
        text.AppendLine($"  {(port.Direction == HwPortDirection.Input ? "reg" : "wire")}{(port.Type.Width == 1 ? "" : $" [{port.Type.Width - 1}:0]")} {port.Name};");
    foreach (HwPortContract port in module.Ports.Where(p => p.Direction == HwPortDirection.Output).OrderBy(p => p.Name, StringComparer.Ordinal))
        text.AppendLine($"  reg{(port.Type.Width == 1 ? "" : $" [{port.Type.Width - 1}:0]")} expected_{port.Name};");
    text.Append("  " + module.Name + " dut (");
    text.Append(string.Join(", ", module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => $".{p.Name}({p.Name})")));
    text.AppendLine(");");
    text.AppendLine(includePostEdgeStallProbe ? "  integer fd, scanned, checked_vectors, stall_after_edge;" : "  integer fd, scanned, checked_vectors;");
    text.AppendLine("  initial begin");
    text.AppendLine(includePostEdgeStallProbe
        ? "    fd = $fopen(\"pipeline-memory-step-vectors.txt\", \"r\"); if (fd == 0) $fatal(1, \"cannot open vector file\");"
        : "    fd = $fopen(\"memory-logical-event-vectors.txt\", \"r\"); if (fd == 0) $fatal(1, \"cannot open vector file\");");
    text.AppendLine("    checked_vectors = 0;");
    string format = string.Join(" ", Enumerable.Repeat("%d", inputs.Length + outputs.Length + (includePostEdgeStallProbe ? 1 : 0)));
    string variables = string.Join(", ", inputs.Concat(outputs.Select(n => "expected_" + n))
        .Concat(includePostEdgeStallProbe ? ["stall_after_edge"] : []));
    text.AppendLine($"    while (!$feof(fd)) begin scanned = $fscanf(fd, \"{format}\", {variables}); if (scanned == {inputs.Length + outputs.Length + (includePostEdgeStallProbe ? 1 : 0)}) begin #1;");
    foreach (string output in outputs)
    {
        int separator = output.StartsWith("next_s", StringComparison.Ordinal) ? output.IndexOf('_', 6) : -1;
        int slot = 0;
        bool slotPayload = output.StartsWith("next_s", StringComparison.Ordinal) && !output.EndsWith("_phase", StringComparison.Ordinal) &&
            separator > 6 && int.TryParse(output.AsSpan(6, separator - 6), out slot);
        string check = $"if ({output} !== expected_{output}) $fatal(1, \"{output} mismatch vector %0d\", checked_vectors);";
        text.AppendLine(slotPayload
            ? $"      if (expected_next_s{slot}_phase != 0) {check}"
            : "      " + check);
    }
    if (outputs.Contains("pipeline_edge", StringComparer.Ordinal))
    {
        text.AppendLine("      if (!pipeline_enabled && (pipeline_edge !== 1'b0 || valid !== 1'b0)) $fatal(1, \"disabled invocation advanced memory state vector %0d\", checked_vectors);");
        if (includePostEdgeStallProbe)
            text.AppendLine("      if (pipeline_enabled && stall_after_edge && event_kind == 1 && pipeline_edge !== 1'b1) $fatal(1, \"post-edge stall suppressed enabled memory edge vector %0d\", checked_vectors);");
    }
    text.AppendLine("      checked_vectors = checked_vectors + 1; end end");
    text.AppendLine("    $fclose(fd); if (checked_vectors != 400) $fatal(1, \"expected 400 vectors, saw %0d\", checked_vectors);");
    text.AppendLine(outputs.Contains("pipeline_edge", StringComparer.Ordinal)
        ? "    $display(\"PASS pipeline-step memory logical-event RTL vectors: %0d\", checked_vectors); $finish;"
        : "    $display(\"PASS independent memory logical-event RTL vectors: %0d\", checked_vectors); $finish;");
    text.AppendLine("  end");
    text.AppendLine("endmodule");
    File.WriteAllText(path, text.ToString(), new System.Text.UTF8Encoding(false));
}

static async Task<int> RunPipelineStepCandidate(string[] pipelineArgs)
{
    if (pipelineArgs.Length is not (8 or 9))
    {
        Console.Error.WriteLine("Usage: --pipeline-step <controller.cs> <binding.cs> <stage-flow.cs> <active-head> <candidate-run-directory> <source-inventory.json> <captured-sources.json> <source-dependencies.json> [publication-directory]");
        return 2;
    }
    byte[] controller = File.ReadAllBytes(pipelineArgs[0]);
    byte[] binding = File.ReadAllBytes(pipelineArgs[1]);
    byte[] stageFlow = File.ReadAllBytes(pipelineArgs[2]);
    string head = pipelineArgs[3];
    string evidenceDirectory = Path.GetFullPath(pipelineArgs[4]);
    string? publicationDirectory = pipelineArgs.Length == 9 ? Path.GetFullPath(pipelineArgs[8]) : null;
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    HwValidatedDesign validated = BridgeHwirPipelineMemoryLogicalEvent.Compile(controller, binding, stageFlow, head, toolchain);
    HwModule top = validated.Design.Modules.Single(m => m.Id == validated.Design.TopModule);
    HwModule eventModule = validated.Design.Modules.Single(m => m.Id == "pipeline_gated_explicit_scalar_load_logical_event");
    Directory.CreateDirectory(evidenceDirectory);
    string vectorPath = Path.Combine(evidenceDirectory, "pipeline-memory-step-vectors.txt");
    Directory.CreateDirectory(evidenceDirectory);
    string evaluatorEvidencePath = Path.Combine(evidenceDirectory, "pipeline-memory-step-independent-evaluator.json");
    RunIndependentTransitionVectors(eventModule, vectorPath, ["pipeline_edge"], includePostEdgeStallProbe: true,
        evaluatorEvidencePath: evaluatorEvidencePath);
    HardwareMlirModule mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(validated,
        new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));
    string mlirPath = Path.Combine(evidenceDirectory, "pipeline-memory-step.mlir");
    File.WriteAllText(mlirPath, mlir.Text, new System.Text.UTF8Encoding(false));
    string testbenchPath = Path.Combine(evidenceDirectory, "pipeline-memory-step.tb.sv");
    WriteSystemVerilogTestbench(top, testbenchPath, includePostEdgeStallProbe: true);
    if (publicationDirectory is null)
    {
        Console.WriteLine($"Generated pipeline-step candidate: {validated.Design.Modules.Count} modules, {top.Ports.Count} top ports, digest {validated.CanonicalDigest}.");
        return 0;
    }

    string Sha(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    string[] evidenceFiles = ["pipeline-memory-step-rtl.sv", "pipeline-memory-step.mlir", "pipeline-memory-step-vectors.txt", "pipeline-memory-step.tb.sv", "pipeline-memory-step-rtl-run.json", "simulation.log", "pipeline-memory-step-independent-evaluator.json"];
    byte[][] evidence = evidenceFiles.Select(name => File.ReadAllBytes(Path.Combine(evidenceDirectory, name))).ToArray();
    using (var receipt = System.Text.Json.JsonDocument.Parse(evidence[4]))
    {
        var root = receipt.RootElement;
        string[] failed = new string?[]
        {
            root.GetProperty("schema").GetString() == "circuitweave.hybridcpu.pipeline-memory-step-rtl-run/v1" ? null : "schema",
            root.GetProperty("status").GetString() == "candidate-rtl-simulated-unqualified" ? null : "status",
            root.GetProperty("source").GetProperty("controllerSha256").GetString() == BridgeHwirExplicitScalarLoadLogicalEvent.ControllerSha256 ? null : "controller hash",
            root.GetProperty("source").GetProperty("bindingSha256").GetString() == BridgeHwirExplicitScalarLoadLogicalEvent.BindingSha256 ? null : "binding hash",
            root.GetProperty("source").GetProperty("stageFlowSha256").GetString() == BridgeHwirPipelineMemoryLogicalEvent.StageFlowSha256 ? null : "stage-flow hash",
            root.GetProperty("hwirSha256").GetString() == validated.CanonicalDigest ? null : "HWIR canonical digest",
            root.GetProperty("rtlSha256").GetString() == Sha(evidence[0]) ? null : "RTL hash",
            root.GetProperty("mlirSha256").GetString() == Sha(evidence[1]) ? null : "MLIR hash",
            root.GetProperty("vectorsSha256").GetString() == Sha(evidence[2]) ? null : "vectors hash",
            root.GetProperty("testbenchSha256").GetString() == Sha(evidence[3]) ? null : "testbench hash",
            root.GetProperty("simulationLogSha256").GetString() == Sha(evidence[5]) ? null : "simulation log hash",
            root.GetProperty("independentEvaluatorSha256").GetString() == Sha(evidence[6]) ? null : "independent evaluator report hash",
            root.GetProperty("vectors").GetInt32() == 400 ? null : "vector count",
            System.Text.Encoding.UTF8.GetString(evidence[5]).StartsWith("PASS pipeline-step memory logical-event RTL vectors: 400", StringComparison.Ordinal) ? null : "simulation log result"
        }.Where(x => x is not null).Select(x => x!).ToArray();
        if (failed.Length != 0) throw new InvalidDataException("Pipeline-step RTL receipt mismatch: " + string.Join(", ", failed));
    }
    using (var evaluator = System.Text.Json.JsonDocument.Parse(evidence[6]))
    {
        JsonElement report = evaluator.RootElement;
        if (report.GetProperty("result").GetString() != "PASS" ||
            report.GetProperty("staleQueuedHeadSkippedChecks").GetInt32() != 1 ||
            report.GetProperty("canceledInServiceCompletionSuppressedChecks").GetInt32() != 1 ||
            report.GetProperty("canceledPublishedCompletionUnavailableToTakeChecks").GetInt32() != 1)
            throw new InvalidDataException("Directed controller queue lifecycle evidence is missing or failed.");
    }

    byte[] inventoryBytes = File.ReadAllBytes(pipelineArgs[5]);
    byte[] capturedBytes = File.ReadAllBytes(pipelineArgs[6]);
    byte[] dependencyBytes = File.ReadAllBytes(pipelineArgs[7]);
    using (var inventory = System.Text.Json.JsonDocument.Parse(inventoryBytes))
    using (var captured = System.Text.Json.JsonDocument.Parse(capturedBytes))
    using (var dependencies = System.Text.Json.JsonDocument.Parse(dependencyBytes))
    {
        JsonElement inv = inventory.RootElement, cap = captured.RootElement, dep = dependencies.RootElement;
        if (inv.GetProperty("disposition").GetString() != "incomplete-unqualified" ||
            cap.GetProperty("schema").GetString() != "circuitweave.captured-sources/v1" ||
            cap.GetProperty("inventorySha256").GetString() != Sha(inventoryBytes) ||
            dep.GetProperty("semanticReportSha256").GetString() != inv.GetProperty("semanticReportSha256").GetString())
            throw new InvalidDataException("Pipeline-step source inventory/capture/dependency provenance does not join.");
        var capturedFiles = cap.GetProperty("files").EnumerateArray()
            .ToDictionary(f => f.GetProperty("path").GetString()!, StringComparer.OrdinalIgnoreCase);
        int checkedFiles = 0;
        foreach (JsonElement file in inv.GetProperty("capturedSourceFiles").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            long length = file.GetProperty("length").GetInt64();
            string digest = file.GetProperty("sha256").GetString()!;
            if (!File.Exists(path) || new FileInfo(path).Length != length || Sha(File.ReadAllBytes(path)) != digest || !capturedFiles.TryGetValue(path, out JsonElement capturedFile))
                throw new InvalidDataException("Captured source is missing, stale, or absent from source bundle: " + path);
            byte[] preview = capturedFile.GetProperty("bytes").GetBytesFromBase64();
            if (preview.LongLength != length || Sha(preview) != digest) throw new InvalidDataException("Captured source bundle bytes differ: " + path);
            checkedFiles++;
        }
        if (checkedFiles != capturedFiles.Count) throw new InvalidDataException("Captured source bundle has unindexed files.");
        Console.WriteLine($"Verified {checkedFiles} exact captured files for pipeline-step publication.");
    }

    byte[] receiptBytes = evidence[4];
    var supplements = new List<StudioSupplementArtifact>
    {
        new("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventoryBytes, Sha(inventoryBytes)),
        new("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capturedBytes, Sha(capturedBytes)),
        new("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencyBytes, Sha(dependencyBytes)),
        new("pipeline-step-rtl", StudioArtifactKind.SystemVerilog, "pipeline-memory-step-rtl.sv", evidence[0], Sha(evidence[0])),
        new("pipeline-step-mlir", StudioArtifactKind.Mlir, "pipeline-memory-step.mlir", evidence[1], Sha(evidence[1])),
        new("pipeline-step-vectors", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step-vectors.txt", evidence[2], Sha(evidence[2])),
        new("pipeline-step-testbench", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step.tb.sv", evidence[3], Sha(evidence[3])),
        new("pipeline-step-run-receipt", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step-rtl-run.json", receiptBytes, Sha(receiptBytes)),
        new("pipeline-step-simulation-log", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step-simulation.log", evidence[5], Sha(evidence[5])),
        new("pipeline-step-independent-evaluator", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step-independent-evaluator.json", evidence[6], Sha(evidence[6]))
    };
    byte[] provenance = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.hybridcpu.pipeline-memory-step-candidate/v1",
        status = "candidateOnly",
        verification = "StructuralOnly",
        source = new { controllerSha256 = BridgeHwirExplicitScalarLoadLogicalEvent.ControllerSha256, bindingSha256 = BridgeHwirExplicitScalarLoadLogicalEvent.BindingSha256, stageFlowSha256 = BridgeHwirPipelineMemoryLogicalEvent.StageFlowSha256 },
        sourceOrder = "pipeCtrl.Enabled gate -> CycleCount increment -> memory controller logical edge -> explicit/single-lane completion refresh -> WB -> Memory -> hazard stall decision",
        scope = "One already-admitted CPU_Core invocation; gate composes to serialized memory event candidate. Secure admission and CWT shared-core dedup/rebase are not modeled.",
        excluded = new[] { "physicalClock", "physicalReset", "physicalRamPorts", "ramLatency", "ramCollisions", "securePipelineAdmission", "sharedCoreCwtDedupAndRebase", "trap", "retire", "cpuEquivalence", "GoldenEquivalence" },
        hwirSha256 = validated.CanonicalDigest,
        rtlSha256 = Sha(evidence[0]),
        rtlRunSha256 = Sha(receiptBytes)
    });
    supplements.Add(new("pipeline-step-provenance", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step-candidate.json", provenance, Sha(provenance)));
    var stages = Enum.GetValues<CompilationStage>().Select(stage => new CompilationStageRecord(stage,
        stage is CompilationStage.HardwareIrValidation or CompilationStage.RtlEmission or CompilationStage.IndependentVerification
            ? CompilationStageStatus.Completed : CompilationStageStatus.NotRun,
        stage switch
        {
            CompilationStage.HardwareIrValidation => "Three-module pipeline-step gated memory event passed HWIR validation.",
            CompilationStage.RtlEmission => "CIRCT emitted the bounded combinational hierarchy; no physical clock/reset/RAM implementation.",
            CompilationStage.IndependentVerification => "Icarus matched 400 source-derived logical transitions including disabled hold, enabled post-edge stall and second-enabled-edge completion publication.",
            _ => "Not run for this source-bound abstract pipeline-step slice."
        })).ToArray();
    var request = new StudioCompilerPublicationRequest("hybridcpu-pipeline-memory-logical-step",
        "HybridCPU abstract pipeline-step gated memory logical event", "pipeline-memory-step-" + validated.CanonicalDigest[..12], validated,
        new HwTargetDescription("logical-pipeline-step-combinational", "unqualified", "candidate", "HWIR comb"), stages,
        Supplements: supplements, SourceDigest: Sha(controller.Concat(binding).Concat(stageFlow).ToArray()));
    StudioPublicationReceipt published = await new StudioSnapshotPublisher().PublishAsync(request, publicationDirectory);
    Console.WriteLine($"Published StructuralOnly pipeline-step candidate: {validated.Design.Modules.Count} modules, {top.Ports.Count} top ports; digest {validated.CanonicalDigest}.");
    Console.WriteLine($"Manifest: {published.StableManifestPath}; snapshot: {published.SnapshotDigest}.");
    Console.WriteLine("Pipeline step is abstract; physical clock/reset/RAM, secure admission, CWT shared-core dedup and CPU equivalence remain unqualified.");
    return 0;
}

sealed class Slot(int phase = 0, ulong id = 0, ulong device = 0, ulong address = 0, uint size = 0, uint bank = 0, ulong generation = 0, ulong data = 0, bool succeeded = false, ulong publishedCycle = 0)
{
    public int Phase = phase; public ulong Id = id, Device = device, Address = address, Generation = generation, Data = data, PublishedCycle = publishedCycle;
    public uint Size = size, Bank = bank; public bool Succeeded = succeeded;
    public BigInteger Get(string f) => f switch { "phase"=>Phase,"id"=>Id,"device"=>Device,"address"=>Address,"size"=>Size,"bank_index"=>Bank,"bank_generation"=>Generation,"data"=>Data,"succeeded"=>Succeeded?1:0,"published_cycle"=>PublishedCycle,_=>throw new InvalidDataException(f) };
}
