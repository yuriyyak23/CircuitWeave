using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using HybridCPU.Compiler.HardwareBridge.Hwir;

if (args.Length > 0 && args[0] == "--publish")
    return await PublishAsync(args);
if (args.Length > 0 && args[0] == "--csr-access")
    return RunCsrAccess(args);
if (args.Length > 0 && args[0] == "--publish-csr-access")
    return await PublishCsrAccessAsync(args);
if (args.Length != 5)
{
    Console.Error.WriteLine("Usage: <PowerControlCsr.cs> <CPU_Core.FSM.cs> <CsrAddresses.cs> <active-head> <output-directory>");
    return 2;
}
byte[] helper = File.ReadAllBytes(args[0]), states = File.ReadAllBytes(args[1]), addresses = File.ReadAllBytes(args[2]);
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign validated = BridgeHwirPowerControlCsr.Compile(helper, states, addresses, args[3], toolchain);
HwModule module = validated.Design.Modules.Single();
Check(module.Nodes.Count <= 257, "single-module operation remains inside scalar emitter node cap");
var options = new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>());
HardwareMlirModule mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(validated, options);
var drivers = module.Nodes.OfType<HwOutputDriveNode>().ToDictionary(x => x.OutputPort, x => x.Value, StringComparer.Ordinal);
var inputs = module.Ports.Where(x => x.Direction == HwPortDirection.Input).ToDictionary(x => x.Name, x => BigInteger.Zero, StringComparer.Ordinal);
var nodes = module.Nodes.ToDictionary(x => x.Id, StringComparer.Ordinal);
BigInteger Mask(int width) => (BigInteger.One << width) - 1;
long comparisons = 0;
Directory.CreateDirectory(args[4]);
using var vectors = new StreamWriter(new FileStream(Path.Combine(args[4], "power-control-csr-vectors.txt"), FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false));
Dictionary<string, BigInteger> Evaluate(uint state, ulong raw)
{
    var values = new Dictionary<string, BigInteger>(inputs, StringComparer.Ordinal) { ["state"] = state, ["raw_value"] = raw };
    BigInteger Signal(string id)
    {
        if (values.TryGetValue(id, out BigInteger value)) return value;
        HwNode node = nodes[id];
        value = node switch
        {
            HwConstantNode c => Convert.ToUInt64(c.BitPattern, 2),
            HwMuxNode m => Signal(m.Condition) != 0 ? Signal(m.WhenTrue) : Signal(m.WhenFalse),
            HwOperationNode o => Apply(o),
            _ => throw new InvalidDataException("Unsupported node " + node.GetType().Name)
        };
        values[id] = value;
        return value;
        BigInteger Apply(HwOperationNode op)
        {
            BigInteger[] a = op.Operands.Select(Signal).ToArray();
            BigInteger result = op.Opcode switch
            {
                "eq" => a[0] == a[1] ? BigInteger.One : BigInteger.Zero,
                "ult64" => a[0] < a[1] ? BigInteger.One : BigInteger.Zero,
                "and" => a[0] & a[1],
                "zext" => a[0],
                "trunc" => a[0] & Mask(op.ResultType.Width),
                _ => throw new InvalidDataException("Unsupported opcode " + op.Opcode)
            };
            return result & Mask(op.ResultType.Width);
        }
    }
    return drivers.ToDictionary(x => x.Key, x => Signal(x.Value), StringComparer.Ordinal);
}
void Compare(uint state, ulong raw)
{
    comparisons++;
    var got = Evaluate(state, raw);
    bool expectedPerformance = state is >= 100 and <= 115;
    uint expectedState = raw is 0 or 1 or 2 or 3 or 6 ? checked((uint)raw) : uint.MaxValue;
    Check(got["performance"] == (expectedPerformance ? 1 : 0), "IsPerformanceState");
    Check(got["target_csr"] == (expectedPerformance ? 0x346 : 0x345), "ResolveTargetCsr");
    Check(got["encoded_state"] == state, "EncodeState");
    Check(got["decoded_power_state"] == expectedState, "DecodePowerState");
    Check(got["performance_level"] == (uint)raw, "DecodePerformanceLevel");
    vectors.WriteLine(string.Join(' ', state.ToString("X8", CultureInfo.InvariantCulture), raw.ToString("X16", CultureInfo.InvariantCulture),
        (expectedPerformance ? 1 : 0).ToString("X1", CultureInfo.InvariantCulture), (expectedPerformance ? 0x346 : 0x345).ToString("X4", CultureInfo.InvariantCulture),
        state.ToString("X16", CultureInfo.InvariantCulture), expectedState.ToString("X8", CultureInfo.InvariantCulture), ((uint)raw).ToString("X8", CultureInfo.InvariantCulture)));
}
for (uint state = 0; state <= ushort.MaxValue; state++) Compare(state, state);
foreach (uint state in new uint[] { 0, 1, 2, 3, 6, 99, 100, 101, 114, 115, 116, uint.MaxValue, 0x80000000 }) Compare(state, 0);
var rng = new Random(0x43535231);
byte[] word = new byte[8];
for (int i = 0; i < 250_000; i++)
{
    rng.NextBytes(word); uint state = BitConverter.ToUInt32(word, 0); ulong raw = BitConverter.ToUInt64(word, 0); Compare(state, raw);
}
foreach (ulong raw in new ulong[] { 0, 1, 2, 3, 6, 7, uint.MaxValue, 0x1_0000_0000, ulong.MaxValue, 0x8000_0000_0000_0000 }) Compare(0, raw);

WriteNew(Path.Combine(args[4], "power-control-csr.hwir.json"), new CanonicalHwirSerializer().Serialize(validated));
WriteNew(Path.Combine(args[4], "power-control-csr.mlir"), Encoding.UTF8.GetBytes(mlir.Text));
Console.WriteLine($"PowerControlCsr source HWIR accepted; {module.Nodes.Count} nodes; {comparisons} independent pinned-source expectation cases passed.");
Console.WriteLine("HWIR=" + validated.CanonicalDigest + " MLIR=" + mlir.ContentDigest + " disposition=CandidateOnly");
return 0;

static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException("PowerControlCsr candidate mismatch: " + message); }
static void WriteNew(string path, byte[] bytes) { using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); file.Write(bytes); }

static int RunCsrAccess(string[] a)
{
    if (a.Length != 5) throw new ArgumentException("Usage: --csr-access <CsrFile.cs> <CsrAccessPolicy.cs> <active-head> <output-dir>");
    byte[] csr = File.ReadAllBytes(a[1]), policy = File.ReadAllBytes(a[2]);
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    HwValidatedDesign validated = BridgeHwirCsrAccess.Compile(csr, policy, a[3], toolchain);
    HwModule module = validated.Design.Modules.Single();
    var options = new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>());
    HardwareMlirModule mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(validated, options);
    var drivers = module.Nodes.OfType<HwOutputDriveNode>().ToDictionary(x => x.OutputPort, x => x.Value, StringComparer.Ordinal);
    var nodes = module.Nodes.ToDictionary(x => x.Id, StringComparer.Ordinal);
    string[] inputs = { "policy", "privilege", "is_write" };
    Dictionary<string, BigInteger> Evaluate(uint p, int level, bool write)
    {
        var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
        { ["policy"] = p, ["privilege"] = unchecked((uint)level), ["is_write"] = write ? 1 : 0 };
        BigInteger Mask(int width) => (BigInteger.One << width) - 1;
        BigInteger Signal(string id)
        {
            if (values.TryGetValue(id, out BigInteger value)) return value;
            HwNode node = nodes[id];
            value = node switch
            {
                HwConstantNode c => Convert.ToUInt64(c.BitPattern, 2),
                HwMuxNode m => Signal(m.Condition) != 0 ? Signal(m.WhenTrue) : Signal(m.WhenFalse),
                HwOperationNode o => Apply(o),
                _ => throw new InvalidDataException("Unsupported HWIR node " + node.GetType().Name)
            };
            values[id] = value;
            return value;
            BigInteger Apply(HwOperationNode op)
            {
                BigInteger[] x = op.Operands.Select(Signal).ToArray();
                BigInteger result = op.Opcode switch
                {
                    "eq" => x[0] == x[1] ? BigInteger.One : BigInteger.Zero,
                    "and" => x[0] & x[1], "or" => x[0] | x[1], "not" => ~x[0],
                    "mux" => x[0] != 0 ? x[1] : x[2],
                    _ => throw new InvalidDataException("Unsupported opcode " + op.Opcode)
                };
                return result & Mask(op.ResultType.Width);
            }
        }
        return drivers.ToDictionary(x => x.Key, x => Signal(x.Value), StringComparer.Ordinal);
    }
    bool BelowMachine(int value) => value < 3;
    bool BelowSupervisor(int value) => value < 1;
    (bool Fault, uint Required) Expected(uint p, int level, bool write)
    {
        if (!write)
        {
            if (level == 3) return (false, 0);
            bool denied = p == 0 && BelowMachine(level);
            return (denied, denied ? 3u : 0u);
        }
        bool readOnlyOrHardware = p is 1 or 3;
        bool machineDenied = p == 0 && BelowMachine(level);
        bool supervisorDenied = p == 2 && BelowSupervisor(level);
        bool fault = readOnlyOrHardware || machineDenied || supervisorDenied;
        return (fault, !fault ? 0u : supervisorDenied ? 1u : 3u);
    }
    string vectorPath = Path.Combine(a[4], "csr-access-vectors.txt");
    Directory.CreateDirectory(a[4]);
    long count = 0;
    using (var vectors = new StreamWriter(new FileStream(vectorPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)))
    {
        void Compare(uint p, int level, bool write)
        {
            var expected = Expected(p, level, write); var got = Evaluate(p, level, write); count++;
            if (got["fault"] != (expected.Fault ? 1 : 0) || got["required_level"] != expected.Required)
                throw new InvalidOperationException($"CSR access expectation mismatch p={p:X8} privilege={level:X8} write={write}");
            vectors.WriteLine($"{p:X8} {unchecked((uint)level):X8} {(write ? 1 : 0):X1} {(expected.Fault ? 1 : 0):X1} {expected.Required:X8}");
        }
        int[] levels = { int.MinValue, -4, -3, -2, -1, 0, 1, 2, 3, 4, int.MaxValue };
        for (uint p = 0; p < 256; p++) foreach (int level in levels) { Compare(p, level, false); Compare(p, level, true); }
        foreach (uint p in new uint[] { 0, 1, 2, 3, 4, uint.MaxValue, 0x80000000, 0x7fffffff })
            foreach (int level in levels) { Compare(p, level, false); Compare(p, level, true); }
        var rng = new Random(0x43535232); byte[] raw = new byte[8];
        for (int i = 0; i < 100_000; i++)
        {
            rng.NextBytes(raw); uint p = BitConverter.ToUInt32(raw, 0); int level = BitConverter.ToInt32(raw, 4);
            Compare(p, level, (i & 1) != 0);
        }
    }
    WriteNew(Path.Combine(a[4], "csr-access.hwir.json"), new CanonicalHwirSerializer().Serialize(validated));
    WriteNew(Path.Combine(a[4], "csr-access.mlir"), Encoding.UTF8.GetBytes(mlir.Text));
    Console.WriteLine($"CSR access source HWIR accepted; {module.Nodes.Count} nodes; {count} raw-enum expectation cases passed.");
    Console.WriteLine("HWIR=" + validated.CanonicalDigest + " MLIR=" + mlir.ContentDigest + " disposition=CandidateOnly");
    return 0;
}

static async Task<int> PublishCsrAccessAsync(string[] a)
{
    if (a.Length != 9) throw new ArgumentException("Usage: --publish-csr-access <CsrFile.cs> <CsrAccessPolicy.cs> <active-head> <run-dir> <source-inventory.json> <captured-sources.json> <source-dependencies.json> <publication-dir>");
    string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    byte[] csr = File.ReadAllBytes(a[1]), policy = File.ReadAllBytes(a[2]);
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    HwValidatedDesign design = BridgeHwirCsrAccess.Compile(csr, policy, a[3], toolchain);
    string run = Path.GetFullPath(a[4]);
    byte[] hwir = File.ReadAllBytes(Path.Combine(run, "csr-access.hwir.json"));
    byte[] mlir = File.ReadAllBytes(Path.Combine(run, "csr-access.mlir"));
    byte[] rtl = File.ReadAllBytes(Path.Combine(run, "csr-access.sv"));
    byte[] vectors = File.ReadAllBytes(Path.Combine(run, "csr-access-vectors.txt"));
    byte[] simulation = File.ReadAllBytes(Path.Combine(run, "simulation.log"));
    byte[] circt = File.ReadAllBytes(Path.Combine(run, "circt.log"));
    byte[] iverilog = File.ReadAllBytes(Path.Combine(run, "iverilog.log"));
    byte[] testbench = File.ReadAllBytes(Path.Combine(Directory.GetCurrentDirectory(), "tests/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/CsrAccessVectors.sv"));
    if (Sha(hwir) != Sha(new CanonicalHwirSerializer().Serialize(design)) ||
        !Encoding.UTF8.GetString(simulation).StartsWith("PASS CsrAccess: 105808 raw-enum expectation vectors", StringComparison.Ordinal) ||
        !Encoding.UTF8.GetString(circt).Contains("CIRCT firtool-1.160.0", StringComparison.Ordinal) ||
        !Encoding.UTF8.GetString(iverilog).StartsWith("Icarus Verilog version 12.0 (stable)", StringComparison.Ordinal) ||
        Sha(csr) != BridgeHwirCsrAccess.FileSha256 || Sha(policy) != BridgeHwirCsrAccess.PolicySha256)
        throw new InvalidDataException("CSR access candidate inputs, emitted artifacts or simulation receipt failed validation.");

    byte[] inventory = File.ReadAllBytes(a[5]), dependencies = File.ReadAllBytes(a[7]);
    var capture = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(a[6]))?.AsObject()
        ?? throw new InvalidDataException("Invalid captured-sources document.");
    if (capture["schema"]?.GetValue<string>() != "circuitweave.captured-sources/v1" ||
        capture["inventorySha256"]?.GetValue<string>() != Sha(inventory))
        throw new InvalidDataException("Captured source bundle does not match the source inventory.");
    System.Text.Json.Nodes.JsonArray files = capture["files"]?.AsArray() ?? throw new InvalidDataException("Captured source files missing.");
    void AddSource(string path, byte[] bytes)
    {
        string full = Path.GetFullPath(path);
        System.Text.Json.Nodes.JsonNode? existing = files.FirstOrDefault(n => string.Equals(n?["path"]?.GetValue<string>(), full, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (!Convert.FromBase64String(existing["bytes"]!.GetValue<string>()).SequenceEqual(bytes))
                throw new InvalidDataException("Captured source bytes differ from active CSR inputs: " + full);
            return;
        }
        files.Add(new System.Text.Json.Nodes.JsonObject { ["path"] = full, ["bytes"] = Convert.ToBase64String(bytes) });
    }
    AddSource(a[1], csr);
    AddSource(a[2], policy);
    byte[] captureBytes = Encoding.UTF8.GetBytes(capture.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    var sourceInventory = System.Text.Json.JsonDocument.Parse(inventory);
    var sourceDependencies = System.Text.Json.JsonDocument.Parse(dependencies);
    using (sourceInventory) using (sourceDependencies)
        if (sourceInventory.RootElement.GetProperty("semanticReportSha256").GetString() != sourceDependencies.RootElement.GetProperty("semanticReportSha256").GetString())
            throw new InvalidDataException("Inventory/dependency identities differ.");

    var receipt = new
    {
        schema = "circuitweave.csr-access-run/v1", status = "candidate-rtl-simulated",
        sourceSha256 = new { csrFile = Sha(csr), policy = Sha(policy) },
        hwirSha256 = design.CanonicalDigest, hwirArtifactSha256 = Sha(hwir), mlirSha256 = Sha(mlir), rtlSha256 = Sha(rtl),
        vectorsSha256 = Sha(vectors), sourceVectorCount = 105808, simulatedVectorCount = 105808,
        simulationResult = "PASS CsrAccess: 105808 raw-enum expectation vectors", simulationLogSha256 = Sha(simulation),
        circtVersion = "CIRCT firtool-1.160.0", circtArchiveSha256 = "1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823",
        circtExecutableSha256 = "187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e", circtLogSha256 = Sha(circt),
        iverilogVersion = "Icarus Verilog version 12.0 (stable) ()", iverilogExecutableSha256 = "a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631",
        iverilogLogSha256 = Sha(iverilog), testbenchSha256 = Sha(testbench), trust = "StructuralOnly; candidate simulation is not Golden equivalence"
    };
    byte[] receiptBytes = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(receipt, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    WriteNew(Path.Combine(run, "csr-access-run.json"), receiptBytes);
    var supplements = new[]
    {
        new StudioSupplementArtifact("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
        new StudioSupplementArtifact("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", captureBytes, Sha(captureBytes)),
        new StudioSupplementArtifact("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Sha(dependencies)),
        new StudioSupplementArtifact("csr-access-mlir", StudioArtifactKind.Mlir, "csr-access.mlir", mlir, Sha(mlir)),
        new StudioSupplementArtifact("csr-access-rtl", StudioArtifactKind.SystemVerilog, "csr-access.sv", rtl, Sha(rtl)),
        new StudioSupplementArtifact("csr-access-vectors", StudioArtifactKind.CandidateRunProvenance, "csr-access-vectors.txt", vectors, Sha(vectors)),
        new StudioSupplementArtifact("csr-access-testbench", StudioArtifactKind.CandidateRunProvenance, "CsrAccessVectors.sv", testbench, Sha(testbench)),
        new StudioSupplementArtifact("csr-access-simulation", StudioArtifactKind.CandidateRunProvenance, "simulation.log", simulation, Sha(simulation)),
        new StudioSupplementArtifact("csr-access-circt-log", StudioArtifactKind.CandidateRunProvenance, "circt.log", circt, Sha(circt)),
        new StudioSupplementArtifact("csr-access-iverilog-log", StudioArtifactKind.CandidateRunProvenance, "iverilog.log", iverilog, Sha(iverilog)),
        new StudioSupplementArtifact("csr-access-run-receipt", StudioArtifactKind.CandidateRunProvenance, "csr-access-run.json", receiptBytes, Sha(receiptBytes))
    };
    var stages = Enum.GetValues<CompilationStage>().Select(s => new CompilationStageRecord(s,
        s == CompilationStage.HardwareIrValidation ? CompilationStageStatus.Completed : CompilationStageStatus.NotRun,
        s == CompilationStage.HardwareIrValidation ? "Pinned CSR privilege checks passed bounded HWIR validation." : "Not run; CSR policy helper is a combinational source slice." )).ToArray();
    var request = new StudioCompilerPublicationRequest("hybridcpu-csr-access", "HybridCPU CSR access-policy combinational candidate",
        "csr-access-" + design.CanonicalDigest[..12], design, new HwTargetDescription("combinational", "generic", "circt", "HWIR comb candidate"), stages,
        Supplements: supplements, SourceDigest: Sha(csr.Concat(policy).ToArray()));
    string publication = Path.GetFullPath(a[8]);
    Directory.CreateDirectory(publication);
    var published = await new StudioSnapshotPublisher().PublishAsync(request, publication);
    Console.WriteLine($"Published StructuralOnly CSR access candidate; manifest={published.StableManifestPath}; snapshot={published.SnapshotDigest}");
    return 0;
}

static async Task<int> PublishAsync(string[] a)
{
    if (a.Length != 11) throw new ArgumentException("Usage: --publish <helper.cs> <state.cs> <addresses.cs> <head> <run-dir> <source-inventory.json> <captured-sources.json> <source-dependencies.json> <simulation-receipt.json> <publication-dir>");
    byte[] helper = File.ReadAllBytes(a[1]), state = File.ReadAllBytes(a[2]), addresses = File.ReadAllBytes(a[3]);
    string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    HwValidatedDesign design = BridgeHwirPowerControlCsr.Compile(helper, state, addresses, a[4], toolchain);
    byte[] inventory = File.ReadAllBytes(a[6]), capture = File.ReadAllBytes(a[7]), dependencies = File.ReadAllBytes(a[8]);
    string run = Path.GetFullPath(a[5]);
    byte[] hwir = File.ReadAllBytes(Path.Combine(run, "power-control-csr.hwir.json"));
    byte[] mlir = File.ReadAllBytes(Path.Combine(run, "power-control-csr.mlir"));
    byte[] rtl = File.ReadAllBytes(Path.Combine(run, "power-control-csr.sv"));
    byte[] vectors = File.ReadAllBytes(Path.Combine(run, "power-control-csr-vectors.txt"));
    byte[] simLog = File.ReadAllBytes(Path.Combine(run, "power-control-csr-simulation.log"));
    byte[] circtLog = File.ReadAllBytes(Path.Combine(run, "circt-tool.log"));
    byte[] iverilogLog = File.ReadAllBytes(Path.Combine(run, "iverilog-tool.log"));
    byte[] testbench = File.ReadAllBytes(Path.Combine(Directory.GetCurrentDirectory(), "tests/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/PowerControlCsrVectors.sv"));
    byte[] receipt = File.ReadAllBytes(a[9]);
    using (var doc = System.Text.Json.JsonDocument.Parse(receipt))
    {
        var root = doc.RootElement;
        if (root.GetProperty("schema").GetString() != "circuitweave.power-control-csr-run/v1" ||
            root.GetProperty("status").GetString() != "candidate-rtl-simulated" ||
            root.GetProperty("hwirSha256").GetString() != design.CanonicalDigest || root.GetProperty("hwirArtifactSha256").GetString() != Sha(hwir) || root.GetProperty("mlirSha256").GetString() != Sha(mlir) ||
            root.GetProperty("rtlSha256").GetString() != Sha(rtl) || root.GetProperty("vectorsSha256").GetString() != Sha(vectors) ||
            root.GetProperty("sourceVectorCount").GetInt32() != 315559 || root.GetProperty("simulatedVectorCount").GetInt32() != 315559 ||
            root.GetProperty("circtExecutableSha256").GetString() != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
            root.GetProperty("circtVersion").GetString() != "CIRCT firtool-1.160.0" ||
            root.GetProperty("iverilogVersion").GetString() != "Icarus Verilog version 12.0 (stable) ()" ||
            root.GetProperty("iverilogExecutableSha256").GetString() != "a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631" ||
            root.GetProperty("simulationResult").GetString() != "PASS PowerControlCsr: 315559 pinned-source expectation vectors" ||
            root.GetProperty("simulationLogSha256").GetString() != Sha(simLog) || !Encoding.UTF8.GetString(simLog).StartsWith("PASS PowerControlCsr: 315559 pinned-source expectation vectors", StringComparison.Ordinal) ||
            root.GetProperty("circtToolLogSha256").GetString() != Sha(circtLog) || root.GetProperty("iverilogToolLogSha256").GetString() != Sha(iverilogLog) ||
            root.GetProperty("testbenchSha256").GetString() != Sha(testbench))
            throw new InvalidDataException("Power-control candidate receipt differs from exact inputs or verified tools.");
    }
    using (var cap = System.Text.Json.JsonDocument.Parse(capture))
    {
        if (cap.RootElement.GetProperty("schema").GetString() != "circuitweave.captured-sources/v1" || cap.RootElement.GetProperty("inventorySha256").GetString() != Sha(inventory))
            throw new InvalidDataException("Captured source bundle does not match inventory.");
        string[] exact = [a[1], a[2], a[3]];
        byte[][] exactBytes = [helper, state, addresses];
        var files = cap.RootElement.GetProperty("files").EnumerateArray().ToDictionary(x => x.GetProperty("path").GetString()!, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < exact.Length; i++)
            if (!files.TryGetValue(Path.GetFullPath(exact[i]), out var file) || !file.GetProperty("bytes").GetBytesFromBase64().SequenceEqual(exactBytes[i]))
                throw new InvalidDataException("Power-control source bytes differ from published captured sources.");
    }
    var inventoryDoc = System.Text.Json.JsonDocument.Parse(inventory); var dependencyDoc = System.Text.Json.JsonDocument.Parse(dependencies);
    using (inventoryDoc) using (dependencyDoc)
        if (inventoryDoc.RootElement.GetProperty("semanticReportSha256").GetString() != dependencyDoc.RootElement.GetProperty("semanticReportSha256").GetString())
            throw new InvalidDataException("Inventory/dependency report identities differ.");
    var supplements = new[] {
        new StudioSupplementArtifact("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
        new StudioSupplementArtifact("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capture, Sha(capture)),
        new StudioSupplementArtifact("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Sha(dependencies)),
        new StudioSupplementArtifact("power-control-mlir", StudioArtifactKind.Mlir, "power-control-csr.mlir", mlir, Sha(mlir)),
        new StudioSupplementArtifact("power-control-run-hwir", StudioArtifactKind.CandidateRunProvenance, "power-control-csr-run-hwir.json", hwir, Sha(hwir)),
        new StudioSupplementArtifact("power-control-rtl", StudioArtifactKind.SystemVerilog, "power-control-csr.sv", rtl, Sha(rtl)),
        new StudioSupplementArtifact("power-control-vectors", StudioArtifactKind.CandidateRunProvenance, "power-control-csr-vectors.txt", vectors, Sha(vectors)),
        new StudioSupplementArtifact("power-control-testbench", StudioArtifactKind.CandidateRunProvenance, "PowerControlCsrVectors.sv", testbench, Sha(testbench)),
        new StudioSupplementArtifact("power-control-simulation-log", StudioArtifactKind.CandidateRunProvenance, "simulation.log", simLog, Sha(simLog)),
        new StudioSupplementArtifact("power-control-circt-tool-log", StudioArtifactKind.CandidateRunProvenance, "circt-tool.log", circtLog, Sha(circtLog)),
        new StudioSupplementArtifact("power-control-iverilog-tool-log", StudioArtifactKind.CandidateRunProvenance, "iverilog-tool.log", iverilogLog, Sha(iverilogLog)),
        new StudioSupplementArtifact("power-control-run-receipt", StudioArtifactKind.CandidateRunProvenance, "power-control-csr-run.json", receipt, Sha(receipt))
    };
    var stages = Enum.GetValues<CompilationStage>().Select(s => new CompilationStageRecord(s,
        s == CompilationStage.HardwareIrValidation ? CompilationStageStatus.Completed : CompilationStageStatus.NotRun,
        s == CompilationStage.HardwareIrValidation ? "Pinned source projection passed bounded HWIR validation." : "Not run as a system-interface combinational slice." )).ToArray();
    string sourceDigest = Sha(helper.Concat(state).Concat(addresses).ToArray());
    var request = new StudioCompilerPublicationRequest("hybridcpu-power-control-csr", "HybridCPU PowerControlCsr combinational candidate",
        "power-control-csr-" + design.CanonicalDigest[..12], design,
        new HwTargetDescription("combinational", "generic", "circt", "HWIR comb candidate"), stages,
        Supplements: supplements, SourceDigest: sourceDigest);
    string publicationDirectory = Path.GetFullPath(a[10]);
    Directory.CreateDirectory(publicationDirectory);
    var published = await new StudioSnapshotPublisher().PublishAsync(request, publicationDirectory);
    Console.WriteLine($"Published StructuralOnly PowerControlCsr candidate; manifest={published.StableManifestPath}; snapshot={published.SnapshotDigest}");
    return 0;
}
