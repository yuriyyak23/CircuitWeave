using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.ToolBridge;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
static void Refuses(Action test, string expected)
{
    try { test(); }
    catch (CirctScalarCandidateException ex)
    {
        Check(ex.Code == expected, $"Expected {expected}, got {ex.Code}: {ex.Message}");
        return;
    }
    throw new Exception("Expected refusal " + expected);
}
static async Task RefusesAsync(Func<Task> test, string expected)
{
    try { await test(); }
    catch (CirctScalarCandidateException ex)
    {
        Check(ex.Code == expected, $"Expected {expected}, got {ex.Code}: {ex.Message}");
        return;
    }
    throw new Exception("Expected async refusal " + expected);
}
if (args.Length != 4)
    throw new ArgumentException("Expected pinned-Golden-file manifest circt-opt-absolute-path workspace-absolute-path");

var sourceBytes = File.ReadAllBytes(args[0]);
var manifest = HardwareManifestCodec.LoadFile(args[1]);
var binding = manifest.Bindings.Single(b => b.BindingId == "hybridcpu.scalar.addword.v1");
var golden = new GoldenAddWordCandidateCompiler()
    .Compile(sourceBytes, binding, manifest.Toolchain);

var options = new HardwareBackendOptions("circt-cli", args[2], "portable",
    new Dictionary<string,string>());
var lowerer = new CirctMlirLowerer();
var mlir = lowerer.LowerToMlir(golden.ValidatedHwir, options);
Check(mlir.Text.Contains("hw.module @scalar_addw(", StringComparison.Ordinal),
    "Actual hw.module emission");
Check(mlir.Text.Contains("comb.add bin", StringComparison.Ordinal) &&
    mlir.Text.Contains("comb.extract", StringComparison.Ordinal) &&
    mlir.Text.Contains("comb.replicate", StringComparison.Ordinal) &&
    mlir.Text.Contains("comb.concat", StringComparison.Ordinal),
    "Untruncated AddWord operator path in CIRCT comb/hw");
Check(mlir.ContentDigest == lowerer.LowerToMlir(golden.ValidatedHwir, options).ContentDigest,
    "MLIR deterministic replay");
Refuses(() => lowerer.LowerToMlir(golden.ValidatedHwir with
{
    CanonicalDigest = new string('0', 64)
}, options), "HWC0701");
Refuses(() => lowerer.LowerToMlir(golden.ValidatedHwir, options with
{
    BackendId = "not-circt"
}), "HWC0700");


// A stale or forged digest cannot bypass semantic HWIR admission.
static HwValidatedDesign Mutate(HwValidatedDesign validated, Func<HwModule, HwModule> rewrite)
{
    var design = validated.Design;
    return validated with
    {
        Design = design with { Modules = [rewrite(design.Modules.Single())] }
    };
}
var originalModule = golden.ValidatedHwir.Design.Modules.Single();
var addNode = originalModule.Nodes.OfType<HwOperationNode>().First(n => n.Opcode == "add");
var sextNode = originalModule.Nodes.OfType<HwOperationNode>().First(n => n.Opcode == "sext");
var invalidOpcode = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = module.Nodes.Select(n => n == addNode ?
        addNode with { Opcode = "unrecognized-rotate" } : n).ToArray()
});
Refuses(() => lowerer.LowerToMlir(invalidOpcode, options), "HWC0701");

var danglingReference = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = module.Nodes.Select(n => n == addNode ?
        addNode with { Operands = ["n_absent", "op2"] } : n).ToArray()
});
Refuses(() => lowerer.LowerToMlir(danglingReference, options), "HWC0701");

var wrongSignedness = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = module.Nodes.Select(n => n == sextNode ?
        sextNode with
        {
            ResultType = new HwBitVectorType(sextNode.ResultType.Width,
                HwSignedness.Unsigned)
        } : n).ToArray()
});
Refuses(() => lowerer.LowerToMlir(wrongSignedness, options), "HWC0701");

var unclockedRegister = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = [..module.Nodes, new HwRegisterNode("unclocked", new HwBitVectorType(64,
        HwSignedness.Unsigned), "missing_clock", "op1", null, null)]
});
Refuses(() => lowerer.LowerToMlir(unclockedRegister, options), "HWC0701");
var incompleteMemory = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = [..module.Nodes, new HwMemoryNode("memory", null!)]
});
Refuses(() => lowerer.LowerToMlir(incompleteMemory, options), "HWC0701");

// Order of node declarations is not HWIR dependency order. A *valid* forward
// reference must lower in topological order; an unbound ref above must refuse.
var reordered = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = module.Nodes.Reverse().ToArray()
});
var revalidated = new ScalarCombinationalHardwareIrValidator().Validate(reordered.Design);
Check(revalidated.Accepted && revalidated.Validated is not null,
    "Reordered, acyclic operations remain a legal HWIR candidate");
var reorderedMlir = lowerer.LowerToMlir(revalidated.Validated!, options);
Check(reorderedMlir.Text == mlir.Text &&
    reorderedMlir.ContentDigest == mlir.ContentDigest &&
    revalidated.Validated!.CanonicalDigest == golden.ValidatedHwir.CanonicalDigest,
    "Canonical digest and deterministic MLIR survive reversed node declaration order");

// The scalar IR validator permits these *shapes*, but the CIRCT adapter
// must enforce its own strict complexity, HDL naming and SSA namespace.
var reservedName = Mutate(golden.ValidatedHwir, module => module with { Name = "module" });
var reservedValidated = new ScalarCombinationalHardwareIrValidator()
    .Validate(reservedName.Design);
Check(reservedValidated.Accepted && reservedValidated.Validated is not null,
    "Reserved-SV-name fixture must be a semantically valid HWIR input");
Refuses(() => lowerer.LowerToMlir(reservedValidated.Validated!, options), "HWC0702");

var oversized = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = [..module.Nodes, ..Enumerable.Range(0, 260)
        .Select(i => (HwNode)new HwOperationNode("extra_" + i, "bitcast",
            ["op1"], new HwBitVectorType(64, HwSignedness.Unsigned)))]
});
Refuses(() => lowerer.LowerToMlir(oversized, options), "HWC0702");

// A user-named SSA node must never shadow the sign-extension lowering's
// synthesized %nXXXX_sign helper. The added alias is intentionally dead.
var helperCollision = Mutate(golden.ValidatedHwir, module => module with
{
    Nodes = [..module.Nodes, new HwOperationNode(sextNode.Id + "_sign", "bitcast",
        ["op1"], new HwBitVectorType(64, HwSignedness.Unsigned))]
});
var helperValidated = new ScalarCombinationalHardwareIrValidator()
    .Validate(helperCollision.Design);
Check(helperValidated.Accepted && helperValidated.Validated is not null,
    "Helper-collision fixture must be legal scalar HWIR");
var helperMlir = lowerer.LowerToMlir(helperValidated.Validated!, options);
var definedNames = System.Text.RegularExpressions.Regex.Matches(helperMlir.Text,
    @"(?m)^\s*(%[a-zA-Z_][a-zA-Z0-9_]*)\s*=")
    .Select(m => m.Groups[1].Value).ToArray();
Check(definedNames.Length == definedNames.Distinct(StringComparer.Ordinal).Count() &&
    helperMlir.Text.Contains("%" + sextNode.Id + "_sign_ = comb.extract",
        StringComparison.Ordinal),
    "Lowerer must mint collision-free deterministic SSA helper names");

var denied = await new CirctCliBackend().EmitAsync(golden.ValidatedHwir, options);
Check(!denied.Accepted && denied.Files.Count == 0 &&
    denied.Diagnostics.Any(d => d.Code == "HWC0709"),
    "Accepted backend must remain explicitly fail-closed");

var tool = args[2];
Check(Path.IsPathFullyQualified(tool) && File.Exists(tool), "CIRCT executable must be absolute.");
var toolDigest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(tool))).ToLowerInvariant();
var bridge = new PinnedProcessToolBridge([new PinnedTool("circt-opt", tool, toolDigest)]);
// P10 ToolBridge deliberately rejects LD_* and all ambient loader overrides.
var env = new Dictionary<string,string>(StringComparer.Ordinal);
Directory.CreateDirectory(args[3]);

// These are deliberately fake *negative-only* bridge responses: positive CI
// must use PinnedProcessToolBridge and the real circt-opt executable.
ToolInvocationResult ProbeReply(ToolInvocation invocation,
    int exportExit = 0, bool exportTruncated = false,
    string banner = "LLVM version 24.0.0git\nCIRCT firtool-1.160.0",
    string? hash = null, string? exportedText = null)
{
    var isVersion = invocation.Arguments.SequenceEqual(["--version"]);
    return new ToolInvocationResult(invocation.ToolId,
        hash ?? CirctScalarCandidateEmitter.QualifiedCirctOptExecutableSha256,
        isVersion ? 0 : exportExit,
        isVersion ? banner : exportedText ?? "module scalar_addw(input wire a);\nendmodule\n",
        "", TimeSpan.Zero, !isVersion && exportTruncated);
}
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new PinnedProcessToolBridge([])).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "missing-tool"),
    "HWC0706");
// An untrusted dynamic loader environment must be rejected, not used as a
// workaround for P10's root-owned executable policy.
await RefusesAsync(() => new CirctScalarCandidateEmitter(bridge)
    .EmitCandidateAsync(golden.ValidatedHwir, args[3], "circt-opt",
        new Dictionary<string, string> { ["LD_LIBRARY_PATH"] = "/tmp" }),
    "HWC0706");
await RefusesAsync(() => new CirctScalarCandidateEmitter(bridge)
    .EmitCandidateAsync(golden.ValidatedHwir, args[3], "circt-opt",
        new Dictionary<string, string> { ["PATH"] = "/tmp/untrusted" }),
    "HWC0706");
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try
    {
        await new CirctScalarCandidateEmitter(bridge).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt",
            cancellationToken: cancelled.Token);
        throw new Exception("Precancelled native candidate must not run.");
    }
    catch (OperationCanceledException) { }
}
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new PinnedProcessToolBridge([new PinnedTool("circt-opt", tool,
            new string('0', 64))])).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0708");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => ProbeReply(inv,
            banner: "CIRCT firtool-0.0.0"))).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0708");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => ProbeReply(inv,
            hash: new string('f', 64)))).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0708");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => ProbeReply(inv, exportExit: 2))).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0707");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => ProbeReply(inv, exportTruncated: true))).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0707");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => ProbeReply(inv,
            banner: "CIRCT firtool-1.160.0-modified"))).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0708");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => ProbeReply(inv,
            exportedText: "module scalar_addw(input wire a);\nendmodule\nmodule other();\nendmodule\n"))).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0707");
var mlirPath = Path.Combine(args[3], "cw_" + mlir.ContentDigest + ".mlir");
Check(!File.Exists(mlirPath), "Failed export must clean up its temporary MLIR file");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => inv.Arguments.SequenceEqual(["--version"])
            ? ProbeReply(inv) : throw new TimeoutException("fixture export timeout")))
        .EmitCandidateAsync(golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0706");
Check(!File.Exists(mlirPath), "Tool failure must clean up temporary MLIR");
File.WriteAllText(mlirPath, "protected-existing-sentinel");
await RefusesAsync(() => new CirctScalarCandidateEmitter(
        new ProbeBridge(inv => ProbeReply(inv))).EmitCandidateAsync(
            golden.ValidatedHwir, args[3], "circt-opt"),
    "HWC0705");
Check(File.ReadAllText(mlirPath) == "protected-existing-sentinel",
    "Refused CreateNew must not overwrite or delete a pre-existing workspace path");
File.Delete(mlirPath);

var emitter = new CirctScalarCandidateEmitter(bridge);
var first = await emitter.EmitCandidateAsync(golden.ValidatedHwir,
    args[3], "circt-opt", env);
var repeat = await emitter.EmitCandidateAsync(golden.ValidatedHwir,
    args[3], "circt-opt", env);
Check(first.MlirSha256 == mlir.ContentDigest &&
    first.CirctExecutableSha256 == toolDigest &&
    first.SystemVerilogSha256 == repeat.SystemVerilogSha256,
    "Pinned CIRCT replay digests");
Check(first.SystemVerilogText.Contains("module scalar_addw", StringComparison.Ordinal),
    "Actual SystemVerilog emitted from external CIRCT CLI.");
Check(first.VersionToolAudit is not null && first.ExportToolAudit is not null &&
    first.VersionToolAudit.ExitCode == 0 && first.ExportToolAudit.ExitCode == 0 &&
    first.ExportToolAudit.StdoutSha256 == first.SystemVerilogSha256 &&
    first.VersionToolAudit.ToolId == first.ExportToolAudit.ToolId,
    "Positive native P10 ToolBridge must return both matching process audits.");
// A conflict on the second owned output happens after the SV was created.
// Roll back only this invocation's partial file and preserve the foreign path.
var rollbackRoot = Path.Combine(args[3], "cw-int08-rollback");
Directory.CreateDirectory(rollbackRoot);
var protectedFileList = Path.Combine(rollbackRoot, "scalar_addw.f");
File.WriteAllText(protectedFileList, "protected-existing-filelist");
CirctScalarCandidateException rollbackRefusal;
try
{
    CirctCandidateWorkspace.Materialize(golden.ValidatedHwir, first, rollbackRoot);
    throw new Exception("Expected refusal HWC0716");
}
catch (CirctScalarCandidateException error) when (error.Code == "HWC0716")
{
    rollbackRefusal = error;
}
bool partialOutputRemains = File.Exists(Path.Combine(rollbackRoot, "scalar_addw.sv"));
Check((OperatingSystem.IsWindows() ? !partialOutputRemains : partialOutputRemains) &&
    File.ReadAllText(protectedFileList) == "protected-existing-filelist",
    "failed materialization rolls back by handle where supported and preserves foreign paths");
if (!OperatingSystem.IsWindows())
    Check(rollbackRefusal.Data["CandidateWorkspace.RollbackFailure"] is string rollbackDiagnostic &&
        rollbackDiagnostic.Contains("partial output was retained", StringComparison.Ordinal),
        "platform without identity-bound deletion reports retained partial output on original refusal");

// Two publishers contending for the same fixed output names must produce one
// complete winner. The losing invocation must not remove or alter the winner's
// files while unwinding its CreateNew refusal.
var concurrentRoot = Path.Combine(args[3], "cw-int08-concurrent");
Directory.CreateDirectory(concurrentRoot);
using (var startPublishers = new ManualResetEventSlim(false))
{
    Task<(CirctCandidateWorkspace.Receipt? Receipt, Exception? Error)> Publish() =>
        Task.Run(() =>
        {
            startPublishers.Wait();
            try
            {
                return (Receipt: (CirctCandidateWorkspace.Receipt?)
                    CirctCandidateWorkspace.Materialize(
                        golden.ValidatedHwir, first, concurrentRoot), Error: (Exception?)null);
            }
            catch (Exception error) { return (Receipt: null, Error: error); }
        });
    Task<(CirctCandidateWorkspace.Receipt? Receipt, Exception? Error)> one = Publish();
    Task<(CirctCandidateWorkspace.Receipt? Receipt, Exception? Error)> two = Publish();
    startPublishers.Set();
    var outcomes = await Task.WhenAll(one, two);
    Check(outcomes.Count(o => o.Receipt is not null) == 1 &&
        outcomes.Count(o => o.Error is CirctScalarCandidateException
            { Code: "HWC0716" }) == 1,
        "Concurrent fixed-path publishers have exactly one winner and one typed refusal");
    var winner = outcomes.Single(o => o.Receipt is not null).Receipt!;
    CirctCandidateWorkspace.Recheck(winner, concurrentRoot);
    Check(File.ReadAllText(Path.Combine(concurrentRoot, "scalar_addw.f")) ==
        "scalar_addw.sv\n" &&
        SHA256.HashData(File.ReadAllBytes(Path.Combine(concurrentRoot, "scalar_addw.sv")))
            .SequenceEqual(SHA256.HashData(Encoding.UTF8.GetBytes(first.SystemVerilogText))),
        "Losing concurrent publisher preserves the winner's exact committed bytes");
}

// CW-INT-08 partial delivery: actual P00 native CIRCT output is sealed
// into an owned candidate workspace. This does NOT enable production native
// execution (CW-INT-14 isolation remains required) or promote any RTL.
var sealedRoot = Path.Combine(args[3], "cw-int08-session");
Directory.CreateDirectory(sealedRoot);
var candidateFiles = CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first, sealedRoot);
Check(candidateFiles.TrustState == "CandidateOnly" &&
    candidateFiles.Version == CirctCandidateWorkspace.ContractVersion &&
    candidateFiles.CandidateRtl.Accepted &&
    candidateFiles.CandidateRtl.Files.Count == 1 &&
    candidateFiles.CandidateRtl.Files[0].Path == "scalar_addw.sv" &&
    candidateFiles.FileListPath == "scalar_addw.f" &&
    candidateFiles.CandidateRtl.Files[0].Sha256 == first.SystemVerilogSha256,
    "Native candidate must be materialized with byte-backed RTL and relative filelist");
CirctCandidateWorkspace.Recheck(candidateFiles, sealedRoot);
CirctCandidateWorkspace.RecheckAgainstDesign(golden.ValidatedHwir,
    candidateFiles, sealedRoot);
Check(candidateFiles.VersionAuditSha256 == first.VersionToolAudit!.DeterministicDigest &&
    candidateFiles.ExportAuditSha256 == first.ExportToolAudit!.DeterministicDigest &&
    candidateFiles.CandidateRtl.LoweringDigest is { Length: 64 },
    "v2 receipt must preserve both P10 audits separately from lowering identity");
Check(File.ReadAllText(Path.Combine(sealedRoot, "scalar_addw.f")) ==
    "scalar_addw.sv\n", "ordered filelist references only the owned SV");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with
    { CirctExecutableSha256 = new string('f', 64) }, sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with
    { ScalarAdmissionSha256 = new string('0', 64) }, sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with
    { CirctExportExitCode = 1 }, sealedRoot), "HWC0715");
// This deliberately forges the *negative test* audit hash along with
// malformed content, so the structural preflight is exercised, not only the
// earlier correct audit mismatch refusal. Never used for positive emission.
static CirctScalarCandidateArtifacts NegativeMalformedOutput(
    CirctScalarCandidateArtifacts original, string text)
{
    string sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
        .ToLowerInvariant();
    return original with
    {
        SystemVerilogText = text,
        SystemVerilogSha256 = sha,
        ExportToolAudit = original.ExportToolAudit! with { StdoutSha256 = sha }
    };
}
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir,
    NegativeMalformedOutput(first, "module scalar_addw(input wire a);\n"),
    sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir,
    NegativeMalformedOutput(first,
        "module scalar_addw(input wire a);\n/* endmodule */\n"),
    sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir,
    NegativeMalformedOutput(first,
        first.SystemVerilogText + "\nassign injected = 1'b1;\n"),
    sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with { VersionToolAudit = null },
    sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with { ExportToolAudit = null },
    sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with
    {
        ExportToolAudit = first.ExportToolAudit! with
            { InputSha256 = new string('z', 64) }
    }, sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with
    {
        ExportToolAudit = first.ExportToolAudit! with { ExitCode = 9 }
    }, sealedRoot), "HWC0715");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first with
    {
        VersionToolAudit = first.VersionToolAudit! with { ToolId = "wrong-tool" }
    }, sealedRoot), "HWC0715");
var empty = first with { SystemVerilogText = "", SystemVerilogSha256 = new string('0', 64) };
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, empty, sealedRoot), "HWC0715");

// Mutation tests check LIVE bytes after successful materialization.
string candidateSv = Path.Combine(sealedRoot, "scalar_addw.sv");
string candidateList = Path.Combine(sealedRoot, "scalar_addw.f");
File.AppendAllText(candidateSv, "// forged RTL\n");
Refuses(() => CirctCandidateWorkspace.Recheck(candidateFiles, sealedRoot), "HWC0716");
File.WriteAllText(candidateSv, first.SystemVerilogText, new UTF8Encoding(false));
CirctCandidateWorkspace.Recheck(candidateFiles, sealedRoot);
File.WriteAllBytes(candidateSv, []);
Refuses(() => CirctCandidateWorkspace.Recheck(candidateFiles, sealedRoot), "HWC0716");
File.WriteAllText(candidateSv, first.SystemVerilogText, new UTF8Encoding(false));
CirctCandidateWorkspace.Recheck(candidateFiles, sealedRoot);
File.AppendAllText(candidateList, "outside.sv\n");
Refuses(() => CirctCandidateWorkspace.Recheck(candidateFiles, sealedRoot), "HWC0716");
File.WriteAllText(candidateList, "scalar_addw.sv\n", new UTF8Encoding(false));
CirctCandidateWorkspace.Recheck(candidateFiles, sealedRoot);
Refuses(() => CirctCandidateWorkspace.Recheck(
    candidateFiles with { FileListPath = "../outside.f" }, sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.Recheck(
    candidateFiles with { CandidateRtl = candidateFiles.CandidateRtl with
    {
        Files = [candidateFiles.CandidateRtl.Files[0] with
            { Path = "../outside.sv" }]
    } }, sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.Recheck(
    candidateFiles with { CandidateRtl = candidateFiles.CandidateRtl with
    { LoweringDigest = new string('a', 64) } }, sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.Recheck(
    candidateFiles with { VersionAuditSha256 = new string('f', 64) },
    sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.Recheck(
    candidateFiles with { ExportToolAudit = first.ExportToolAudit! with
        { InputSha256 = new string('a', 64) } },
    sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.RecheckAgainstDesign(
    golden.ValidatedHwir with { CanonicalDigest = new string('0', 64) },
    candidateFiles, sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.RecheckAgainstDesign(
    invalidOpcode, candidateFiles, sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.RecheckAgainstDesign(
    unclockedRegister, candidateFiles, sealedRoot), "HWC0716");
Refuses(() => CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, first, sealedRoot), "HWC0716"); // overwrite denied

// Independent session replay: bytes/digests must be identical, even though
// the workspace paths themselves differ.
var replayRoot = Path.Combine(args[3], "cw-int08-replay");
Directory.CreateDirectory(replayRoot);
var replay = CirctCandidateWorkspace.Materialize(
    golden.ValidatedHwir, repeat, replayRoot);
CirctCandidateWorkspace.Recheck(replay, replayRoot);
CirctCandidateWorkspace.RecheckAgainstDesign(golden.ValidatedHwir,
    replay, replayRoot);
Check(replay.CandidateRtl.LoweringDigest == candidateFiles.CandidateRtl.LoweringDigest &&
    replay.FileListSha256 == candidateFiles.FileListSha256 &&
    replay.CandidateRtl.Files[0].Sha256 == candidateFiles.CandidateRtl.Files[0].Sha256,
    "byte-identical native replay must produce identical versioned provenance");
if (OperatingSystem.IsLinux())
{
    var link = Path.Combine(args[3], "cw-int08-workspace-link");
    Directory.CreateSymbolicLink(link, replayRoot);
    Refuses(() => CirctCandidateWorkspace.Recheck(replay, link), "HWC0716");
    Directory.Delete(link);
}
Check(File.ReadAllBytes(args[0]).AsSpan().SequenceEqual(sourceBytes),
    "Golden source must remain byte-identical after CIRCT invocation and replay");
Console.WriteLine($"CW-INT-08 candidate-only files: sv={candidateFiles.CandidateRtl.Files[0].Sha256} " +
    $"filelist={candidateFiles.FileListSha256} lowering={candidateFiles.CandidateRtl.LoweringDigest} " +
    $"replay={replay.CandidateRtl.Files[0].Sha256}; CW-INT-14 isolation BLOCKED");

// Legacy P00 file location remains supported for its independent iverilog harness.
await File.WriteAllTextAsync(Path.Combine(args[3], "scalar_addw.sv"),
    first.SystemVerilogText, new UTF8Encoding(false));

// Separately compile the two unmodified original Golden method ASTs
// as a real .NET oracle for the *generated RTL* testbench.
var originalSyntax = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(sourceBytes),
    path: GoldenAddWordCandidateCompiler.GoldenPath);
var originalRoot = originalSyntax.GetCompilationUnitRoot();
var ns = originalRoot.Members.OfType<NamespaceDeclarationSyntax>().Single(x =>
    x.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
var type = ns.Members.OfType<ClassDeclarationSyntax>().Single(x =>
    x.Identifier.ValueText == "ScalarAluOps");
var addWord = type.Members.OfType<MethodDeclarationSyntax>().Single(x =>
    x.Identifier.ValueText == "AddWord");
var extension = type.Members.OfType<MethodDeclarationSyntax>().Single(x =>
    x.Identifier.ValueText == "SignExtendWord");
var projected = originalRoot.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(
    ns.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(
        type.WithMembers(SyntaxFactory.List<MemberDeclarationSyntax>([addWord,extension]))))));
var oracleCompilation = CSharpCompilation.Create(
    "GoldenAddWordRtlOracle",
    [CSharpSyntaxTree.Create(projected)],
    [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
        optimizationLevel: OptimizationLevel.Release, checkOverflow: false));
using var binary = new MemoryStream();
var emit = oracleCompilation.Emit(binary);
Check(emit.Success, "Exact Golden method AST oracle must compile: " +
    string.Join("; ", emit.Diagnostics));
binary.Position = 0;
var csharpAssembly = AssemblyLoadContext.Default.LoadFromStream(binary);
var oracle = csharpAssembly.GetType(GoldenAddWordCandidateCompiler.GoldenType)!
    .GetMethod("AddWord", BindingFlags.NonPublic | BindingFlags.Static)!;

var tb = new StringBuilder();
tb.AppendLine("module tb;");
tb.AppendLine("  reg [63:0] op1, op2;");
tb.AppendLine("  wire [63:0] result;");
tb.AppendLine("  scalar_addw dut(.op1(op1), .op2(op2), .result(result));");
tb.AppendLine("  initial begin");
var edges = new ulong[]{0,1,2,0x7fffffff,0x80000000,0xffffffff,
    0x100000000,0xffffffffffffffff,0x8000000000000000,0xffffffff00000000};
var count = 0;
void Vector(ulong a, ulong b)
{
    var expected = (ulong)oracle.Invoke(null, [a,b])!;
    tb.AppendLine($"    op1 = 64'h{a:x16}; op2 = 64'h{b:x16}; #1;");
    tb.AppendLine($"    if (result !== 64'h{expected:x16}) begin");
    tb.AppendLine($"      $display(\"Golden/RTL mismatch at vector {count}\"); $fatal(1);");
    tb.AppendLine("    end");
    count++;
}
foreach (var a in edges)
foreach (var b in edges)
    Vector(a,b);
var random = new Random(20261110);
for (var i=0; i<2048;i++)
    Vector(unchecked((ulong)random.NextInt64()), unchecked((ulong)random.NextInt64()));
tb.AppendLine($"    $display(\"Independent Golden C# projection vs CIRCT RTL PASS ({count} vectors)\");");
tb.AppendLine("    $finish;");
tb.AppendLine("  end");
tb.AppendLine("endmodule");
await File.WriteAllTextAsync(Path.Combine(args[3], "tb.sv"), tb.ToString(),
    new UTF8Encoding(false));
Console.WriteLine($"provenance: golden-commit={GoldenAddWordCandidateCompiler.GoldenCommit} " +
    $"golden-blob={golden.OriginalGitBlobSha1} source-sha256={golden.OriginalSourceSha256} " +
    $"projection-sha256={golden.ProjectionSourceSha256} " +
    $"closure-sha256={golden.OwnedClosureSha256} " +
    $"symbol-sha256={golden.SelectedSymbolSha256} " +
    $"manifest-sha256={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[1]))).ToLowerInvariant()} " +
    $"hwir-sha256={golden.ValidatedHwir.CanonicalDigest}");
Console.WriteLine($"Pinned CIRCT candidate: mlir={first.MlirSha256} rtl={first.SystemVerilogSha256} " +
    $"tool={first.CirctExecutableSha256}; {count} Golden C# oracle vectors written; " +
    "no accepted RTL or formal/CPU proof.");


/// <summary>In-memory negative-only bridge; never used by positive or simulator runs.</summary>
sealed class ProbeBridge(Func<ToolInvocation, ToolInvocationResult> respond) : IHardwareToolBridge
{
    public Task<ToolInvocationResult> InvokeAsync(ToolInvocation invocation,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(respond(invocation));
}
