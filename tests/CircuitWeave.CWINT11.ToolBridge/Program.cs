using System.Text;
using System.Text.Json;
using CircuitWeave.ToolBridge;
using CircuitWeave.ToolBridge.External;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.External.Simulation;

// Transport-contract and refusal tests ONLY. No fake process result is native proof.
// The native DoD remains NOT RUN until CW-INT-14 isolation and pinned tools exist.
static void Check(bool ok, string why)
{
    if (!ok) throw new InvalidOperationException(why);
}
static void Write(string path, string text) =>
    File.WriteAllText(path, text, new UTF8Encoding(false));
static string Sha(string path) =>
    ImmutableVerificationEvidence.Sha256(File.ReadAllBytes(path));
static string Hash(string text) => ImmutableVerificationEvidence.HashText(text);

var root = Path.Combine(Path.GetTempPath(), "cw-int-11-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int passed = 0;
string rtlProfile = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures",
    "linux-rtl-emitter-profile.v1.proposed.json"), Encoding.UTF8);
var parsedRtlProfile = LinuxRtlEmitterProfileV1.Read(Encoding.UTF8.GetBytes(rtlProfile));
Check(parsedRtlProfile.OutputRelativePath == "candidate.sv" && parsedRtlProfile.CpuMillis == 30_000,
    "fixed RTL emitter v1 profile parsed (reader only)");
passed++;
{
    string toolchain = Path.Combine(root, "firtool");
    string outputStage = Path.Combine(root, "rtl-stage");
    string input = Path.Combine(root, "design.mlir");
    Directory.CreateDirectory(toolchain);
    Directory.CreateDirectory(outputStage);
    Write(input, "hw.module @top()\n");
    LinuxRtlEmitterCommandRecipeV1 recipe = LinuxRtlEmitterCommandRecipeV1.Create(
        parsedRtlProfile, toolchain, input, outputStage);
    Check(recipe.BubblewrapArguments.Contains("--unshare-net") &&
        recipe.BubblewrapArguments.Contains("--ro-bind") &&
        recipe.BubblewrapArguments.Contains("--bind") &&
        recipe.EmitterArguments.SequenceEqual(["/input/design.mlir", "--verilog", "-o", "/output/candidate.sv"]) &&
        recipe.WallTimeout == TimeSpan.FromMilliseconds(120_000) &&
        recipe.MaximumOutputBytes == 16_777_216,
        "RTL recipe is fixed argv data with declared bounds");
    try
    {
        _ = LinuxRtlEmitterCommandRecipeV1.Create(parsedRtlProfile,
            toolchain, input, Path.Combine(outputStage, "..", "rtl-stage"));
        throw new InvalidOperationException("noncanonical staging path unexpectedly accepted");
    }
    catch (InvalidOperationException error) when (error.Message.StartsWith("CW-RTL-RECIPE-001", StringComparison.Ordinal)) { }
    Write(input, new string('x', 4_194_305));
    try
    {
        _ = LinuxRtlEmitterCommandRecipeV1.Create(parsedRtlProfile, toolchain, input, outputStage);
        throw new InvalidOperationException("oversized RTL input unexpectedly accepted");
    }
    catch (InvalidOperationException error) when (error.Message.StartsWith("CW-RTL-RECIPE-001", StringComparison.Ordinal)) { }
    passed++;
}
foreach (string mutant in new[]
{
    rtlProfile.Replace("bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2", new string('0', 64)),
    rtlProfile.Replace("\"network\":false", "\"network\":true"),
    rtlProfile.Replace("\"maxOutputBytes\":16777216", "\"maxOutputBytes\":999999999"),
    rtlProfile.Replace("\"rw:private-staging:/output\"", "\"rw:private-staging:/\"")
})
{
    try { _ = LinuxRtlEmitterProfileV1.Read(Encoding.UTF8.GetBytes(mutant)); throw new InvalidOperationException("RTL profile mutation unexpectedly accepted."); }
    catch (InvalidDataException error) when (error.Message.StartsWith("CW-RTL-PROFILE-001", StringComparison.Ordinal)) { }
}
try
{
    _ = LinuxRtlEmitterProfileV1.Read(new byte[LinuxRtlEmitterProfileV1.MaximumProfileBytes + 1]);
    throw new InvalidOperationException("oversized RTL profile unexpectedly accepted");
}
catch (InvalidDataException error) when (error.Message.StartsWith("CW-RTL-PROFILE-001", StringComparison.Ordinal)) { }
passed++;
if (OperatingSystem.IsLinux() && File.Exists("/usr/bin/true"))
{
    // Exercise the real approved-action launch seam on Linux. A valid plan must
    // revalidate exact source bytes then stop at the missing OS-isolation driver;
    // no generic ToolBridge invocation is permitted. Mutated source bytes must
    // fail earlier at the pin recheck.
    string plannedInput = Path.Combine(root, "planned-design.mlir");
    Write(plannedInput, "pinned-input-bytes");
    string executable = "/usr/bin/true"; // hashed only; never executed by this fixture
    string executableSha = Sha(executable);
    var capability = new ExternalToolCapability("rtl-test", "emit-rtl", "v1",
        ["mlir"], ["systemverilog"], "linux");
    var action = new ExternalActionDefinition("emit", "emit-rtl", "mlir", "systemverilog",
        ["@input:design"], new ExternalActionBudget(TimeSpan.FromSeconds(30), 30_000,
            1_073_741_824, 16_384));
    var profile = new ExternalToolProfile("rtl-test",
        new PinnedTool("rtl-emitter", executable, executableSha), "fixture-v1", "linux",
        "https://example.invalid/rtl-emitter", "MIT", "NOTICE.txt", new string('a', 64),
        "SBOM.json", new string('b', 64), [capability], [action]);
    ExternalInputIdentity InputIdentity() => new("design", "planned-design.mlir", "mlir",
        new FileInfo(plannedInput).Length, Sha(plannedInput));
    var fakeBridge = new FixtureBridge(_ => throw new InvalidOperationException(
        "The RTL isolation refusal must happen before the generic bridge."));
    var planner = new ExternalToolActionPlanner(fakeBridge);
    ExternalPlannedAction validPlan = await planner.PlanAsync(profile, "emit", root,
        [InputIdentity()]);
    bool isolationRefused = false;
    try { _ = await planner.ExecuteApprovedAsync(validPlan, validPlan.ActionDigest); }
    catch (ExternalToolRefusal error) when (error.Code == "CW-EXT01-ISOLATION")
    { isolationRefused = true; }
    Check(isolationRefused && fakeBridge.Calls == 0,
        "approved Linux RTL action revalidates input then refuses before generic bridge without isolation driver");
    passed++;

    ExternalPlannedAction stalePlan = await planner.PlanAsync(profile, "emit", root,
        [InputIdentity()]);
    Write(plannedInput, "mutated-after-plan");
    bool driftRefused = false;
    try { _ = await planner.ExecuteApprovedAsync(stalePlan, stalePlan.ActionDigest); }
    catch (ExternalToolRefusal error) when (error.Code == "CW-EXT01-DRIFT")
    { driftRefused = true; }
    Check(driftRefused && fakeBridge.Calls == 0,
        "approved Linux RTL action refuses byte drift before isolation gate or generic bridge");
    passed++;
    Console.WriteLine("PASS: Linux approved-action byte recheck and pre-bridge isolation refusal");
}
else
{
    Console.WriteLine("SKIP: Linux approved-action isolation gate requires Linux host and /usr/bin/true pin target");
}
try
{
    string exe = Path.Combine(root, "fixture-tool.txt");
    string rtl = Path.Combine(root, "candidate.sv");
    string vectorPath = Path.Combine(root, "vectors.json");
    string output = Path.Combine(root, "observed.json");
    Write(exe, "INERT fixture identity; no actual binary execution");
    Write(rtl, "module scalar_add(input [7:0] a, output [7:0] b); assign b=a; endmodule\n");
    GoldenInputVector[] vectors =
    [
        new(new Dictionary<string, string> { ["a"] = "0xff" }),
        new(new Dictionary<string, string> { ["a"] = "0x00" })
    ];
    Write(vectorPath, JsonSerializer.Serialize(vectors));
    VerificationToolPin pin = new(exe, Sha(exe), "unit-only/1",
        ["candidate.sv", "vectors.json"],
        JsonSerializer.Serialize(new[] { exe, "candidate.sv", "vectors.json" }));
    VerificationMaterial Material() => new()
    {
        SimulatorTool = pin,
        RtlFiles = [new VerificationRtlFile("candidate.sv", Sha(rtl))],
        Vectors = vectors,
        VectorFileRelativePath = "vectors.json"
    };
    var toolIds = new Dictionary<VerificationStage, string>
    {
        [VerificationStage.RtlSimulation] = "unit-simulator"
    };
    var outputs = new Dictionary<VerificationStage, IReadOnlyList<string>>
    {
        [VerificationStage.RtlSimulation] = ["observed.json"]
    };
    const string trace = "[{\"Input\":{\"Inputs\":{\"a\":\"0xff\"}},\"Output\":{\"Outputs\":{\"b\":\"0xff\"}}}]";

    ToolInvocationResult Receipt(ToolInvocation inv, string stdout = trace,
        bool truncated = false, string stderr = "", string? binarySha = null)
    {
        string binary = binarySha ?? pin.Sha256;
        return new ToolInvocationResult(inv.ToolId, binary, 0, stdout, stderr,
            TimeSpan.FromMilliseconds(1), truncated)
        {
            Audit = new ToolAuditRecord(inv.ToolId, binary, new string('a', 64),
                Hash(stdout), Hash(stderr), 0, truncated ? ToolBridgeDiagnosticCodes.OutputLimit
                    : ToolBridgeDiagnosticCodes.Success, truncated, 1)
        };
    }
    async Task<VerificationToolRun> Run(FixtureBridge bridge,
        VerificationMaterial? material = null, CancellationToken ct = default)
    {
        var adapter = new ToolBridgeVerificationAdapter(bridge, toolIds, outputs);
        return await ((IIndependentRtlSimulator)adapter).RunAsync(material ?? Material(), root, ct);
    }
    async Task Refused(string name, FixtureBridge bridge,
        string? code = null, VerificationMaterial? material = null)
    {
        bool refusal = false;
        try { _ = await Run(bridge, material); }
        catch (VerificationRefusal e) when (code is null || e.Code == code)
        { refusal = true; }
        Check(refusal, name + " must refuse");
        Console.WriteLine("PASS (expected refusal): " + name);
        passed++;
    }

    // No native tool invocation: a forged PASS string alone cannot invent output artifacts.
    var fakePass = new FixtureBridge(inv => Task.FromResult(Receipt(inv, "PASS")));
    await Refused("text PASS without output artifact", fakePass);
    Check(fakePass.Calls == 1, "bridge call must actually be observed");

    var wrongPin = new FixtureBridge(inv => Task.FromResult(Receipt(inv)));
    await Refused("wrong executable pin", wrongPin, "HWV1102",
        Material() with { SimulatorTool = pin with { Sha256 = new string('f', 64) } });
    Check(wrongPin.Calls == 0, "wrong pin must cause ZERO executions");
    await Refused("wrong argv", wrongPin, "HWV1102",
        Material() with { SimulatorTool = pin with { Arguments = ["unexpected"] } });
    Check(wrongPin.Calls == 0, "unapproved argv must cause ZERO executions");

    await Refused("no explicit vector scope", wrongPin, "HWV1104",
        Material() with { VectorFileRelativePath = null });
    Check(wrongPin.Calls == 0, "missing vectors must not invoke a tool");

    // CW-INT-10 -> CW-INT-11 frozen session handshake. The same bytes must
    // appear in the approved snapshot inventory, not just a mutable vector list.
    var frozenScope = Material() with
    {
        FrozenRtlDirectory = root,
        FrozenInputPins =
        [
            new VerificationFilePin(Path.GetFullPath(vectorPath), Sha(vectorPath))
        ],
        ExpectedVectorPayloadSha256 = Sha(vectorPath)
    };
    await Refused("frozen input omitted from pins", wrongPin, "HWV1104",
        frozenScope with { FrozenInputPins = [] });
    await Refused("frozen input SHA differs", wrongPin, "HWV1104",
        frozenScope with
        {
            FrozenInputPins = [new VerificationFilePin(
                Path.GetFullPath(vectorPath), new string('f', 64))]
        });
    await Refused("frozen expected vector SHA differs", wrongPin, "HWV1104",
        frozenScope with { ExpectedVectorPayloadSha256 = new string('0', 64) });
    await Refused("frozen root redirected", wrongPin, "HWV1104",
        frozenScope with { FrozenRtlDirectory = Path.GetTempPath() });
    Check(wrongPin.Calls == 0,
        "invalid frozen-session input may not enter approved ToolBridge");


    var forgedAudit = new FixtureBridge(inv =>
        Task.FromResult(Receipt(inv, "PASS") with { Audit = null }));
    await Refused("zero tool-audit receipt", forgedAudit, "HWV1108");

    var outputLimit = new FixtureBridge(inv =>
        Task.FromResult(Receipt(inv, "PASS", truncated: true)));
    await Refused("censored output", outputLimit, "HWV1108");

    var dishonestOutput = new FixtureBridge(inv =>
        Task.FromResult(Receipt(inv, "PASS") with { StandardOutput = "not same bytes" }));
    await Refused("stdout/audit SHA mismatch", dishonestOutput, "HWV1108");

    var toolSubstitution = new FixtureBridge(inv =>
        Task.FromResult(Receipt(inv, "PASS", binarySha: new string('b', 64))));
    await Refused("ToolBridge executable pin swapped", toolSubstitution, "HWV1108");

    var unavailable = new FixtureBridge(inv =>
        throw new UnregisteredToolException(inv.ToolId));
    await Refused("unavailable native runtime", unavailable, "HWV1102");

    var timedOut = new FixtureBridge(inv =>
        throw new TimeoutException("deadline"));
    await Refused("ToolBridge timeout", timedOut, "HWV1107");

    Write(output, "old PASS");
    var stale = new FixtureBridge(inv => Task.FromResult(Receipt(inv, "PASS")));
    await Refused("pre-existing stale output", stale, "HWV1106");
    Check(stale.Calls == 0, "old output must not be deleted/reused");
    File.Delete(output);

    var mutatedRtl = new FixtureBridge(inv =>
    {
        Write(rtl, "module scalar_add; assign b=~a; endmodule");
        Write(output, trace);
        return Task.FromResult(Receipt(inv));
    });
    var frozen = Material();
    await Refused("RTL mutated between transport and attestation", mutatedRtl,
        "HWV0602", frozen);
    Check(mutatedRtl.Calls == 1, "RTL drift is detected after the fixture tool runs");
    Write(rtl, "module scalar_add(input [7:0] a, output [7:0] b); assign b=a; endmodule\n");
    File.Delete(output);

    var mutatedVector = new FixtureBridge(inv =>
    {
        Write(vectorPath, "[]");
        Write(output, trace);
        return Task.FromResult(Receipt(inv));
    });
    await Refused("vectors changed during native call", mutatedVector, "HWV1109");
    Write(vectorPath, JsonSerializer.Serialize(vectors));
    File.Delete(output);

    if (OperatingSystem.IsLinux())
    {
        string link = Path.Combine(root, "indirect");
        Directory.CreateSymbolicLink(link, root);
        var linkedArgs = new[] { "candidate.sv", "indirect/vectors.json" };
        var linkedPin = pin with { Arguments = linkedArgs,
            ExactCommandLine = JsonSerializer.Serialize(new[] { exe }.Concat(linkedArgs)) };
        var linked = Material() with { VectorFileRelativePath = "indirect/vectors.json",
            SimulatorTool = linkedPin };
        await Refused("symlinked vector path", wrongPin, "HWV0602", linked);
        Directory.Delete(link);
    }

    // Formal cannot launch without an independently declared bounded proof scope.
    var formalTools = new Dictionary<VerificationStage, string>(toolIds)
    {
        [VerificationStage.BoundedFormal] = "unit-formal"
    };
    var formalOutputs = new Dictionary<VerificationStage, IReadOnlyList<string>>(outputs)
    {
        [VerificationStage.BoundedFormal] = ["formal-receipt.json"]
    };
    var formalAdapter = new ToolBridgeVerificationAdapter(wrongPin, formalTools, formalOutputs);
    var noScope = Material() with
    {
        StageTools = new Dictionary<VerificationStage, VerificationToolPin>
        {
            [VerificationStage.BoundedFormal] = pin
        }
    };
    bool scopeBlocked = false;
    try
    {
        _ = await ((IIndependentVerificationTool)formalAdapter).RunAsync(
            VerificationStage.BoundedFormal, noScope, root, CancellationToken.None);
    }
    catch (VerificationRefusal e) when (e.Code == "HWV1105") { scopeBlocked = true; }
    Check(scopeBlocked && wrongPin.Calls == 0,
        "wrong formal bound/scope must refuse before invocation");
    Console.WriteLine("PASS: missing independent formal scope blocks before ToolBridge");
    passed++;

    // Fake formal PASS with no witness/artifact is never a scoped proof.
    var formalClaim = noScope with
    {
        Requirements = [new VerificationRequirement(
            VerificationStage.BoundedFormal, true, "bmc-depth-4", "all-outputs")]
    };
    bool proofMissing = false;
    var proofBridge = new FixtureBridge(inv =>
        Task.FromResult(Receipt(inv, JsonSerializer.Serialize(new { verdict = "PASS" }))));
    var proofAdapter = new ToolBridgeVerificationAdapter(proofBridge, formalTools, formalOutputs);
    try
    {
        _ = await ((IIndependentVerificationTool)proofAdapter).RunAsync(
            VerificationStage.BoundedFormal, formalClaim, root, CancellationToken.None);
    }
    catch (VerificationRefusal) { proofMissing = true; }
    Check(proofMissing && proofBridge.Calls == 1,
        "fake formal PASS without proof file must refuse");
    Console.WriteLine("PASS: fake formal PASS and missing witness/proof artifact");
    passed++;

    // Old direct Process constructor no longer runs anything, even when output
    // paths and a perfectly forged unit-only executable pin are supplied.
#pragma warning disable CS0618
    var oldAdapter = new PinnedProcessVerificationAdapter(outputs);
#pragma warning restore CS0618
    bool legacyBlocked = false;
    try
    {
        _ = await ((IIndependentRtlSimulator)oldAdapter).RunAsync(
            Material(), root, CancellationToken.None);
    }
    catch (VerificationRefusal e) when (e.Code == "HWV1100")
    { legacyBlocked = true; }
    Check(legacyBlocked, "legacy direct process adapter must fail closed");
    Console.WriteLine("PASS: historical direct subprocess path disabled");
    passed++;

    // Existing EXT03 provider uses exactly this transport with its own version,
    // digest and independent vector parser. This fake unit receipt is not a native run.
    var versionBridge = new FixtureBridge(inv => Task.FromResult(Receipt(inv, "iverilog fixture version")));
    var extTransport = new ToolBridgeSimulationTransport(versionBridge,
        new Dictionary<string, string> { ["iverilog"] = pin.Sha256 });
    var extResult = await extTransport.ExecuteAsync(new ExternalSimulationToolCommand(
        "iverilog", ["-V"], root, TimeSpan.FromSeconds(3)), CancellationToken.None);
    Check(versionBridge.Calls == 1 &&
        extResult.InvocationSha256 is { Length: 64 } &&
        extResult.ExecutableSha256 == pin.Sha256,
        "EXT03 transport must retain exact bridge binary/audit identity");
    Console.WriteLine("PASS: EXT03 Icarus transport delegates to ToolBridge only");
    passed++;

    using (var cts = new CancellationTokenSource())
    {
        cts.Cancel();
        bool cancelled = false;
        try { _ = await Run(wrongPin, Material(), cts.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled && wrongPin.Calls == 0, "pre-cancellation must bypass ToolBridge");
        Console.WriteLine("PASS: pre-cancellation has no tool invocation");
        passed++;
    }

    // Transport success is deliberately only an unqualified raw receipt. P06
    // must independently compare the full vector sequence, then gate proofs.
    var recorded = new FixtureBridge(inv =>
    {
        Write(output, trace);
        return Task.FromResult(Receipt(inv));
    });
    VerificationToolRun raw = await Run(recorded, frozenScope);
    Check(raw.ExitCode == 0 &&
        raw.OutputSha256 == ImmutableVerificationEvidence.Sha256(raw.OutputPayload) &&
        raw.TransportAuditSha256 is { Length: 64 } &&
        raw.StimulusSha256 == Sha(vectorPath) &&
        raw.OutputArtifacts.Count == 1 &&
        raw.OutputArtifacts[0].Sha256 == Sha(output) &&
        recorded.Calls == 1,
        "raw transport receipt must pin bytes; it cannot grant Verified");
    Console.WriteLine("PASS: raw receipt only (inert unit transport, not native verification)");
    passed++;
    Console.WriteLine($"CW-INT-11 UNIT PASS={passed}; native Icarus/Verilator/SBY/EQY NOT RUN");
    return 0;
}
finally
{
    Directory.Delete(root, recursive: true);
}

sealed class FixtureBridge(Func<ToolInvocation, Task<ToolInvocationResult>> dispatch)
    : IHardwareToolBridge
{
    public int Calls { get; private set; }
    public Task<ToolInvocationResult> InvokeAsync(ToolInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        return dispatch(invocation);
    }
}
