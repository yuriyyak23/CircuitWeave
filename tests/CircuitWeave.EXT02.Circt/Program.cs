using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;
using CircuitWeave.EXT02.Tests;

// Run from the repository root. With no arguments this executes real, tool-free
// semantic/negative checks. --native additionally requires two operator-pinned
// executables, a trusted empty workspace, and the expected Verilator banner.
static void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException("EXT02 FAIL: " + reason);
}

static string Sha256(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

static bool IsSha(string? text) => text is { Length: 64 } &&
    text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

static void ExpectRefusal(Action action, string code)
{
    try { action(); }
    catch (CirctScalarCandidateException error)
    {
        Check(error.Code == code, "expected " + code + ", got " + error.Code);
        return;
    }
    throw new InvalidOperationException("EXT02 FAIL: expected refusal " + code);
}

static async Task ExpectRefusalAsync(Func<Task> action, string code)
{
    try { await action(); }
    catch (CirctScalarCandidateException error)
    {
        Check(error.Code == code, "expected " + code + ", got " + error.Code);
        return;
    }
    throw new InvalidOperationException("EXT02 FAIL: expected refusal " + code);
}

Check(args.Length == 0 || (args.Length == 7 && args[0] == "--native") ||
    (args.Length == 2 && args[0] is "--emit-eq" or "--emit-mux" or "--emit-hierarchy" or "--emit-shifts" or "--lower-hwir" && Path.IsPathFullyQualified(args[1])),
    "usage: [--native circt-opt-abs circt-sha verilator-abs verilator-sha workspace-abs exact-verilator-version]");

const string fixturePath = "tests/CircuitWeave.EXT02.Circt/IndependentScalarFixture.cs";
const string moduleName = "cw_ext02_signed_mix";
var sourceBytes = File.ReadAllBytes(fixturePath);
var sourceSha = Sha256(sourceBytes);
var sourceCommit = Environment.GetEnvironmentVariable("CW_EXT02_SOURCE_COMMIT");
if (sourceCommit is null) sourceCommit = new string('0', 40);
Check(sourceCommit.Length == 40 && sourceCommit.All(c =>
    c is >= '0' and <= '9' or >= 'a' and <= 'f'), "source commit SHA must be 40 lower-case hex");
var source = new HwSourceOrigin(
    "https://github.com/yuriyyak23/CircuitWeave", sourceCommit, fixturePath,
    "CircuitWeave.EXT02.Circt", "CircuitWeave.EXT02.Tests.IndependentScalarFixture",
    "Compute", sourceSha, HwSourceRole.Primary, Line: 9, Column: 26);

var signed8 = new HwBitVectorType(8, HwSignedness.Signed);
var signed16 = new HwBitVectorType(16, HwSignedness.Signed);
var unsigned16 = new HwBitVectorType(16, HwSignedness.Unsigned);
HwPortContract[] ports =
[
    new("signed_byte", HwPortDirection.Input, signed8),
    new("mask", HwPortDirection.Input, unsigned16),
    new("result", HwPortDirection.Output, unsigned16)
];
HwNode[] nodes =
[
    new HwOperationNode("extend", "sext", ["signed_byte"], signed16),
    new HwOperationNode("reinterpret", "bitcast", ["extend"], unsigned16),
    new HwOperationNode("mix", "xor", ["reinterpret", "mask"], unsigned16),
    new HwOutputDriveNode("drive_result", "result", "mix")
];
var hardwareContract = new HwHardwareContract("ext02-signed-xor-v1",
    HwModuleKind.Combinational, ports, new HwTimingContract(0, 1));
var module = new HwModule("ext02_root", moduleName, ports, nodes, [],
    hardwareContract, source);
var design = new HwDesign("hwir/v0.1", module.Id, [module],
    new HwToolchainIdentity("11.0", "15.0", "hwp-scalar-v1", "circt-cli"), []);

static HwValidatedDesign Validate(HwDesign input)
{
    var checkedDesign = new ScalarCombinationalHardwareIrValidator().Validate(input);
    Check(checkedDesign.Accepted && checkedDesign.Validated is not null,
        "fixture must be an admitted HWIR scalar design: " +
        string.Join("; ", checkedDesign.Diagnostics.Select(x => x.Code + " " + x.Message)));
    return checkedDesign.Validated!;
}
static void ExpectSemanticRefusal(HwDesign candidate, string code)
{
    var outcome = new ScalarCombinationalHardwareIrValidator().Validate(candidate);
    Check(!outcome.Accepted && outcome.Validated is null &&
        outcome.Diagnostics.Any(d => d.Code == code),
        "expected semantic/structural refusal " + code + ", got " +
        string.Join("; ", outcome.Diagnostics.Select(d => d.Code)));
}
var validated = Validate(design);
var options = new HardwareBackendOptions("circt-cli", "", null,
    new Dictionary<string, string>());
var lowerer = new ScalarCirctMlirLowerer();
var mlir = lowerer.LowerToMlir(validated, options);
var multiplyModule = module with
{
    Nodes = [new HwOperationNode("product", "mul", ["mask", "mask"], unsigned16),
        new HwOutputDriveNode("drive_result", "result", "product")]
};
var multiply = Validate(design with { Modules = [multiplyModule] });
Check(new FailClosedHardwareIrValidator().Validate(design with { Modules = [multiplyModule] }).Accepted,
    "bounded HWIR admission must accept typed multiplication");
Check(lowerer.LowerToMlir(multiply, options).Text.Contains("comb.mul bin %mask, %mask : i16", StringComparison.Ordinal),
    "typed multiplication must lower to comb.mul");
ExpectSemanticRefusal(design with { Modules = [multiplyModule with
{
    Nodes = [new HwOperationNode("product", "mul", ["signed_byte", "mask"], unsigned16),
        new HwOutputDriveNode("drive_result", "result", "product")]
}] }, "HWI0205");
Check(!new FailClosedHardwareIrValidator().Validate(design with { Modules = [multiplyModule with
{
    Nodes = [new HwOperationNode("product", "mul", ["signed_byte", "mask"], unsigned16),
        new HwOutputDriveNode("drive_result", "result", "product")]
}] }).Accepted, "bounded HWIR admission must reject mismatched multiply operands");
var eqPorts = new[] { ports[0], ports[1], new HwPortContract("result", HwPortDirection.Output, new HwBitVectorType(1)) };
var eqModule = module with { Ports = eqPorts, Contract = hardwareContract with { Ports = eqPorts },
    Nodes = [new HwOperationNode("equal", "eq", ["mask", "mask"], new HwBitVectorType(1)),
        new HwOutputDriveNode("drive_result", "result", "equal")] };
var equality = Validate(design with { Modules = [eqModule] });
Check(lowerer.LowerToMlir(equality, options).Text.Contains("comb.icmp bin eq %mask, %mask : i16", StringComparison.Ordinal),
    "equality uses operand width, not the one-bit result width");
ExpectSemanticRefusal(design with { Modules = [eqModule with { Nodes = [new HwOperationNode("equal", "eq", ["signed_byte", "mask"], new HwBitVectorType(1)),
    new HwOutputDriveNode("drive_result", "result", "equal")] }] }, "HWI0205");
var selectPorts = new[] { new HwPortContract("sel", HwPortDirection.Input, new HwBitVectorType(1)),
    new HwPortContract("a", HwPortDirection.Input, unsigned16), new HwPortContract("b", HwPortDirection.Input, unsigned16),
    new HwPortContract("result", HwPortDirection.Output, unsigned16) };
var selectModule = module with { Ports = selectPorts, Contract = hardwareContract with { Ports = selectPorts },
    Nodes = [new HwOperationNode("choice", "mux", ["sel", "a", "b"], unsigned16),
        new HwOutputDriveNode("drive_result", "result", "choice")] };
var selection = Validate(design with { Modules = [selectModule] });
Check(new FailClosedHardwareIrValidator().Validate(design with { Modules = [selectModule] }).Accepted &&
    lowerer.LowerToMlir(selection, options).Text.Contains("comb.mux bin %sel, %a, %b : i16", StringComparison.Ordinal),
    "typed selection is admitted and preserves condition, true and false operand order");
ExpectSemanticRefusal(design with { Modules = [selectModule with { Nodes = [new HwOperationNode("choice", "mux", ["a", "sel", "b"], unsigned16),
    new HwOutputDriveNode("drive_result", "result", "choice")] }] }, "HWI0205");
var childPorts = new[] { new HwPortContract("x", HwPortDirection.Input, unsigned16), new HwPortContract("result", HwPortDirection.Output, unsigned16) };
var childModule = new HwModule("child", "cw_hierarchy_child", childPorts,
    [new HwOutputDriveNode("drive", "result", "x", source)], [],
    new HwHardwareContract("fixture.child", HwModuleKind.Combinational, childPorts, new HwTimingContract(0, 1)), source);
var parentModule = new HwModule("parent", "cw_hierarchy_parent", selectPorts,
    [new HwWireNode("wire_a", unsigned16, source), new HwWireNode("wire_b", unsigned16, source),
     new HwMuxNode("choose", "sel", "wire_a", "wire_b", unsigned16, source), new HwOutputDriveNode("drive", "result", "choose", source)],
    [new HwInstanceNode("first", "child", new Dictionary<string,string> { ["x"] = "a", ["result"] = "wire_a" }, new Dictionary<string,string>(), Origin: source),
     new HwInstanceNode("second", "child", new Dictionary<string,string> { ["x"] = "b", ["result"] = "wire_b" }, new Dictionary<string,string>(), Origin: source)],
    new HwHardwareContract("fixture.parent", HwModuleKind.Combinational, selectPorts, new HwTimingContract(0, 1)), source);
var hierarchyDesign = design with { TopModule = "parent", Modules = [parentModule, childModule], Toolchain = design.Toolchain with { HardwareLanguageProfile = "hwp-hwir-comb-v1" } };
var hierarchyValidated = new FailClosedHardwareIrValidator().Validate(hierarchyDesign);
Check(hierarchyValidated.Accepted && hierarchyValidated.Validated is not null, "bounded hierarchy fixture validates");
var hierarchyMlir = new HierarchicalCirctMlirLowerer().LowerToMlir(hierarchyValidated.Validated!, options);
// Wires are HWIR connections; MLIR references the SSA results of each instance.
Check(hierarchyMlir.Text.Contains("%first_result_result = hw.instance \"first\" @cw_hierarchy_child(x: %a: i16) -> (result: i16)", StringComparison.Ordinal) &&
    hierarchyMlir.Text.Contains("%second_result_result = hw.instance \"second\" @cw_hierarchy_child(x: %b: i16) -> (result: i16)", StringComparison.Ordinal) &&
    hierarchyMlir.Text.Contains("%choose = comb.mux bin %sel, %first_result_result, %second_result_result : i16", StringComparison.Ordinal), "hierarchical instance wires and mux lower");
ExpectRefusal(() => new HierarchicalCirctMlirLowerer().LowerToMlir(hierarchyValidated.Validated! with { CanonicalDigest = new string('0',64) }, options), "HWC0711");
var reorderedHierarchy = new FailClosedHardwareIrValidator().Validate(hierarchyDesign with { Modules = [childModule, parentModule with
    { Nodes = parentModule.Nodes.Reverse().ToArray(), Instances = parentModule.Instances.Reverse().ToArray() }] });
Check(reorderedHierarchy.Accepted && new HierarchicalCirctMlirLowerer().LowerToMlir(reorderedHierarchy.Validated!, options) == hierarchyMlir,
    "hierarchical emission is stable under node, instance and module reordering");
var unsafeParent = parentModule with { Name = "module" };
var unsafeHierarchy = new FailClosedHardwareIrValidator().Validate(hierarchyDesign with { Modules = [unsafeParent, childModule] });
Check(unsafeHierarchy.Accepted, "unsafe emitter name is otherwise structurally valid");
ExpectRefusal(() => new HierarchicalCirctMlirLowerer().LowerToMlir(unsafeHierarchy.Validated!, options), "HWC0712");
if (args.Length == 2 && args[0] == "--emit-shifts")
{
    var u32 = new HwBitVectorType(32);
    HwPortContract[] shiftPorts = [new("value", HwPortDirection.Input, u32), new("amount", HwPortDirection.Input, u32),
        new("left", HwPortDirection.Output, u32), new("logical", HwPortDirection.Output, u32), new("arithmetic", HwPortDirection.Output, u32)];
    HwNode[] shiftNodes = [new HwOperationNode("a", "shl32_mask5", ["value", "amount"], u32),
        new HwOperationNode("b", "lshr32_mask5", ["value", "amount"], u32), new HwOperationNode("c", "ashr32_mask5", ["value", "amount"], u32),
        new HwOutputDriveNode("out_a", "left", "a"), new HwOutputDriveNode("out_b", "logical", "b"), new HwOutputDriveNode("out_c", "arithmetic", "c")];
    var shiftContract = new HwHardwareContract("test.masked32", HwModuleKind.Combinational, shiftPorts, new HwTimingContract(0, 1));
    var shiftModule = new HwModule("masked_shifts", "masked_shifts", shiftPorts, shiftNodes, [], shiftContract, source);
    var shiftDesign = hierarchyDesign with { TopModule = shiftModule.Id, Modules = [shiftModule] };
    var valid = new FailClosedHardwareIrValidator().Validate(shiftDesign);
    Check(valid.Accepted && valid.Validated is not null, "masked shifts admitted for u32 values and amounts");
    var invalid = shiftModule with { Nodes = [new HwOperationNode("a", "shl32_mask5", ["value", "amount"], unsigned16), ..shiftNodes.Skip(1)] };
    Check(!new FailClosedHardwareIrValidator().Validate(shiftDesign with { Modules = [invalid] }).Accepted, "wrong shift width refused");
    var result = new HierarchicalCirctMlirLowerer().LowerToMlir(valid.Validated!, options);
    var u64 = new HwBitVectorType(64);
    HwPortContract[] shift64Ports = [new("value", HwPortDirection.Input, u64), new("amount", HwPortDirection.Input, u64),
        new("arithmetic", HwPortDirection.Output, u64)];
    HwNode[] shift64Nodes = [new HwOperationNode("arith64", "ashr64_mask6", ["value", "amount"], u64),
        new HwOutputDriveNode("out_arith64", "arithmetic", "arith64")];
    var shift64Contract = new HwHardwareContract("test.masked64-arithmetic", HwModuleKind.Combinational, shift64Ports, new HwTimingContract(0, 1));
    var shift64Module = new HwModule("masked_arithmetic64", "masked_arithmetic64", shift64Ports, shift64Nodes, [], shift64Contract, source);
    var shift64Design = hierarchyDesign with { TopModule = shift64Module.Id, Modules = [shift64Module] };
    var valid64 = new FailClosedHardwareIrValidator().Validate(shift64Design);
    Check(valid64.Accepted && valid64.Validated is not null, "masked arithmetic shift admitted for u64 values and amounts");
    var result64 = new HierarchicalCirctMlirLowerer().LowerToMlir(valid64.Validated!, options);
    Check(result64.Text.Contains("comb.shrs bin", StringComparison.Ordinal) && result64.Text.Contains("i6", StringComparison.Ordinal),
        "masked 64-bit arithmetic shift lowers to signed shift with six-bit amount");
    using var target = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    var payload = Encoding.UTF8.GetBytes(result.Text); target.Write(payload);
    Console.WriteLine("Generated masked shift MLIR: " + result.ContentDigest);
    return;
}
if (args.Length == 2 && args[0] == "--lower-hwir")
{
    byte[] bytes = File.ReadAllBytes(args[1]);
    HwDesign imported = new CanonicalHwirSerializer().Deserialize(bytes);
    var validatedLarge = new FailClosedHardwareIrValidator().Validate(imported);
    Check(validatedLarge.Accepted && validatedLarge.Validated is not null,
        "saved large candidate passes full HWIR validation: " + string.Join("; ", validatedLarge.Diagnostics.Select(d => d.Code + " " + d.Message)));
    HwModule largeModule = validatedLarge.Validated!.Design.Modules.Single(m => m.Id == imported.TopModule);
    Check(largeModule.Nodes.Count is > 1024 and <= 2048 && largeModule.Ports.Count <= 256,
        "saved candidate exercises the raised node budget without exceeding other module bounds");
    HardwareMlirModule loweredLarge = new HierarchicalCirctMlirLowerer().LowerToMlir(validatedLarge.Validated!, options);
    Check(loweredLarge.Text.Contains("module {", StringComparison.Ordinal) &&
        loweredLarge.Text.Contains("canonical-hwir-sha256: " + validatedLarge.Validated.CanonicalDigest, StringComparison.Ordinal),
        "large source-bound HWIR lowers while preserving canonical identity");

    HwNode[] padding = Enumerable.Range(0, 2048 - largeModule.Nodes.Count)
        .Select(i => (HwNode)new HwConstantNode("budget_padding_" + i, new HwBitVectorType(1), "0", largeModule.Nodes.FirstOrDefault()?.Origin))
        .ToArray();
    HwModule boundaryModule = largeModule with { Nodes = largeModule.Nodes.Concat(padding).ToArray() };
    var boundary = new FailClosedHardwareIrValidator().Validate(validatedLarge.Validated.Design with
    {
        Modules = validatedLarge.Validated.Design.Modules.Select(m => m.Id == largeModule.Id ? boundaryModule : m).ToArray()
    });
    Check(boundary.Accepted && boundary.Validated is not null,
        "2,048-node upper-bound fixture remains valid HWIR");
    HardwareMlirModule boundaryMlir = new HierarchicalCirctMlirLowerer().LowerToMlir(boundary.Validated!, options);
    Check(boundaryMlir.Text.Length > 0 && IsSha(boundaryMlir.ContentDigest),
        "backend lowers the full 2,048-node HWIR upper boundary");
    var overBoundary = new FailClosedHardwareIrValidator().Validate(validatedLarge.Validated.Design with
    {
        Modules = validatedLarge.Validated.Design.Modules.Select(m => m.Id == largeModule.Id
            ? boundaryModule with { Nodes = [.. boundaryModule.Nodes, new HwConstantNode("over_budget", new HwBitVectorType(1), "0", largeModule.Nodes.FirstOrDefault()?.Origin)] }
            : m).ToArray()
    });
    Check(!overBoundary.Accepted && overBoundary.Diagnostics.Count > 0,
        "2,049-node module is refused during HWIR validation before backend lowering");
    File.WriteAllText(Path.ChangeExtension(args[1], ".mlir"), loweredLarge.Text, new UTF8Encoding(false));
    Console.WriteLine($"Lowered {largeModule.Nodes.Count} node / {largeModule.Ports.Count} port source-bound candidate and the 2,048-node HWIR upper boundary; HWIR preflight refused 2,049 nodes.");
    Console.WriteLine(Path.ChangeExtension(args[1], ".mlir"));
    return;
}
if (args.Length == 2 && args[0] == "--emit-hierarchy")
{
    using var target = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    var payload = Encoding.UTF8.GetBytes(hierarchyMlir.Text); target.Write(payload);
    Check(Sha256(payload) == hierarchyMlir.ContentDigest, "hierarchy MLIR digest");
    Console.WriteLine("Generated bounded hierarchy MLIR: " + hierarchyMlir.ContentDigest);
    return;
}
if (args.Length == 2 && args[0] == "--emit-mux")
{
    var candidate = selectModule with { Id = "cw_mux16", Name = "cw_mux16" };
    var lowered = lowerer.LowerToMlir(Validate(design with { TopModule = candidate.Id, Modules = [candidate] }), options);
    using var target = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    var payload = Encoding.UTF8.GetBytes(lowered.Text); target.Write(payload);
    Check(Sha256(payload) == lowered.ContentDigest, "emitted mux MLIR digest");
    Console.WriteLine("Generated validated mux MLIR: " + lowered.ContentDigest);
    return;
}
if (args.Length == 2 && args[0] == "--emit-eq")
{
    var eqInputs = new[] { new HwPortContract("a", HwPortDirection.Input, unsigned16),
        new HwPortContract("b", HwPortDirection.Input, unsigned16), eqPorts[2] };
    var comparison = eqModule with { Id = "cw_eq16", Name = "cw_eq16", Ports = eqInputs,
        Contract = hardwareContract with { Ports = eqInputs },
        Nodes = [new HwOperationNode("equal", "eq", ["a", "b"], new HwBitVectorType(1)),
            new HwOutputDriveNode("drive_result", "result", "equal")] };
    var output = lowerer.LowerToMlir(Validate(design with { TopModule = comparison.Id, Modules = [comparison] }), options);
    using var target = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    var payload = Encoding.UTF8.GetBytes(output.Text); target.Write(payload);
    Check(Sha256(payload) == output.ContentDigest, "emitted equality MLIR digest");
    Console.WriteLine("Generated validated equality MLIR: " + output.ContentDigest);
    return;
}
var canonicalHwir = new CanonicalHwirSerializer().ComputeSha256(design);
Check(IsSha(canonicalHwir) && IsSha(validated.CanonicalDigest) &&
    canonicalHwir != validated.CanonicalDigest,
    "canonical HWIR domain and scalar admission identities must remain distinct");
var strictValidated = new FailClosedHardwareIrValidator().Validate(design);
Check(strictValidated.Accepted && strictValidated.Validated is not null &&
    strictValidated.Validated.CanonicalDigest == canonicalHwir,
    "full HWIR validator must produce the canonical-wire identity");
var canonicalMlir = lowerer.LowerCanonicalToMlir(strictValidated.Validated!, options);
var canonicalSnapshot = new CanonicalHwirSerializer().Deserialize(
    new CanonicalHwirSerializer().Serialize(strictValidated.Validated!));
var canonicalScalar = new ScalarCombinationalHardwareIrValidator().Validate(canonicalSnapshot);
Check(canonicalScalar.Accepted && canonicalScalar.Validated is not null &&
    canonicalMlir == lowerer.LowerToMlir(canonicalScalar.Validated!, options) &&
    canonicalMlir.Text.Contains("canonical-hwir-sha256: " + canonicalHwir, StringComparison.Ordinal) &&
    canonicalMlir.Text.Contains("scalar-admission-sha256: " + canonicalScalar.Validated!.CanonicalDigest, StringComparison.Ordinal) &&
    canonicalHwir != canonicalScalar.Validated!.CanonicalDigest,
    "strict canonical input must lower to byte-identical canonical-round-trip scalar MLIR while retaining both digest domains");
Check(mlir.Text.Contains("hw.module @" + moduleName + "(in %mask : i16, in %signed_byte : i8, out result : i16)",
        StringComparison.Ordinal) &&
    mlir.Text.Contains("comb.extract %signed_byte from 7", StringComparison.Ordinal) &&
    mlir.Text.Contains("comb.replicate", StringComparison.Ordinal) &&
    mlir.Text.Contains("comb.concat", StringComparison.Ordinal) &&
    mlir.Text.Contains("comb.xor bin", StringComparison.Ordinal),
    "signed eight-bit extension, ordered ABI, and typed sixteen-bit XOR must lower");
Check(mlir.ContentDigest == Sha256(Encoding.UTF8.GetBytes(mlir.Text)) &&
    !mlir.Text.Contains('\r'),
    "MLIR must be LF-only, and digest must hash exactly exported UTF-8");
var reorderedPorts = module.Ports.Reverse().ToArray();
var reorderedModule = module with
{
    Ports = reorderedPorts,
    Nodes = module.Nodes.Reverse().ToArray()
};
var reordered = Validate(design with { Modules = [reorderedModule] });
Check(reordered.CanonicalDigest == validated.CanonicalDigest &&
    new CanonicalHwirSerializer().ComputeSha256(reordered.Design) == canonicalHwir &&
    lowerer.LowerToMlir(reordered, options) == mlir,
    "permuting the module port and node lists must preserve digests");

// Important: the existing scalar admission codec serializes Contract.Ports in
// declaration order, even though canonical HWIR wire format sorts them.
// EXT02 cannot change that out-of-allowlist API: test the limitation, never
// make the false claim that permuting Contract.Ports preserves scalar digest.
var reorderedContract = Validate(design with
{
    Modules = [module with { Contract = hardwareContract with { Ports = reorderedPorts } }]
});
Check(reorderedContract.CanonicalDigest != validated.CanonicalDigest &&
    new CanonicalHwirSerializer().ComputeSha256(reorderedContract.Design) == canonicalHwir &&
    lowerer.LowerToMlir(reorderedContract, options).ContentDigest != mlir.ContentDigest,
    "Contract.Ports order changes scalar admission SHA despite stable canonical HWIR SHA");

ExpectRefusal(() => lowerer.LowerToMlir(validated with
    { CanonicalDigest = new string('0', 64) }, options), "HWC0701");
ExpectRefusal(() => lowerer.LowerCanonicalToMlir(strictValidated.Validated! with
    { CanonicalDigest = new string('0', 64) }, options), "HWC0701");
var changedAfterStrictValidation = strictValidated.Validated! with
{
    Design = design with
    {
        Modules = [module with
        {
            Nodes = [new HwOperationNode("extend", "zext", ["signed_byte"], signed16),
                new HwOperationNode("reinterpret", "bitcast", ["extend"], unsigned16),
                new HwOperationNode("mix", "xor", ["reinterpret", "mask"], unsigned16),
                new HwOutputDriveNode("drive_result", "result", "mix")]
        }]
    }
};
ExpectRefusal(() => lowerer.LowerCanonicalToMlir(changedAfterStrictValidation, options), "HWC0701");
ExpectRefusal(() => lowerer.LowerToMlir(validated,
    options with { BackendId = "not-circt" }), "HWC0700");
HwValidatedDesign ChangeModule(Func<HwModule, HwModule> change) =>
    validated with { Design = design with { Modules = [change(module)] } };
var registerCandidate = ChangeModule(m => m with
{
    Nodes = [..m.Nodes, new HwRegisterNode("state", signed16, "clk",
        "extend", null, null)]
});
ExpectSemanticRefusal(registerCandidate.Design, "HWI0107");
ExpectRefusal(() => lowerer.LowerToMlir(registerCandidate, options), "HWC0701");

var memoryCandidate = ChangeModule(m => m with
{
    Nodes = [..m.Nodes, new HwMemoryNode("memory",
        new HwMemoryContract(8, 16, 1, 1, 1, HwReadDuringWrite.OldData, "clk", false))]
});
ExpectSemanticRefusal(memoryCandidate.Design, "HWI0202");
ExpectRefusal(() => lowerer.LowerToMlir(memoryCandidate, options), "HWC0701");

var clockCandidate = ChangeModule(m => m with
{
    Contract = hardwareContract with { Timing = new HwTimingContract(0, 1, "clk") }
});
ExpectSemanticRefusal(clockCandidate.Design, "HWI0203");
ExpectRefusal(() => lowerer.LowerToMlir(clockCandidate, options), "HWC0701");

var overflowCandidate = ChangeModule(m => m with
{
    Contract = hardwareContract with { Overflow = HwOverflowMode.Saturate }
});
ExpectSemanticRefusal(overflowCandidate.Design, "HWI0203");
ExpectRefusal(() => lowerer.LowerToMlir(overflowCandidate, options), "HWC0701");

var incorrectSignCandidate = ChangeModule(m => m with
{
    Nodes = m.Nodes.Select(n => n is HwOperationNode { Id: "extend" } op
        ? op with { Opcode = "zext" } : n).ToArray()
});
ExpectSemanticRefusal(incorrectSignCandidate.Design, "HWI0205");
ExpectRefusal(() => lowerer.LowerToMlir(incorrectSignCandidate, options), "HWC0701");

// A nonempty clock domain may be admitted by the older scalar validator
// (which does not hash ClockDomains) but MUST be refused by EXT02 lowering.
var explicitDomainDesign = design with
{
    Modules = [module with
    {
        ClockDomains = [new HwClockDomain("clk", HwClockEdge.Rising, null)]
    }]
};
var explicitDomainValidated = Validate(explicitDomainDesign);
ExpectRefusal(() => lowerer.LowerToMlir(explicitDomainValidated, options), "HWC0702");

// Bitwise complement preserves the admitted width through an all-ones XOR.
var validNot = Validate(design with
{
    Modules = [module with
    {
        Nodes = [
            new HwOperationNode("invert", "not", ["mask"], unsigned16),
            new HwOutputDriveNode("drive_result", "result", "invert")
        ]
    }]
});
var notMlir = lowerer.LowerToMlir(validNot, options);
Check(notMlir.Text.Contains("hw.constant -1 : i16", StringComparison.Ordinal) &&
    notMlir.Text.Contains("comb.xor bin %mask, %invert_ones : i16", StringComparison.Ordinal),
    "bitwise complement lowers to a same-width all-ones XOR");
var collisionNot = Validate(design with
{
    Modules = [module with
    {
        Nodes = [
            new HwOperationNode("invert_ones", "not", ["mask"], unsigned16),
            new HwOperationNode("invert", "not", ["mask"], unsigned16),
            new HwOutputDriveNode("drive_result", "result", "invert")
        ]
    }]
});
Check(lowerer.LowerToMlir(collisionNot, options).Text.Contains(
    "%invert_ones_ = hw.constant -1 : i16", StringComparison.Ordinal),
    "complement helper avoids collision with another HWIR node");
ExpectSemanticRefusal(design with
{
    Modules = [module with
    {
        Nodes = [
            new HwOperationNode("invert", "not", ["signed_byte"], unsigned16),
            new HwOutputDriveNode("drive_result", "result", "invert")
        ]
    }]
}, "HWI0205");
// Scalar constants preserve their exact two-state bit patterns.
var validConstant = Validate(design with
{
    Modules = [module with
    {
        Nodes = [..nodes, new HwConstantNode("zero", unsigned16, new string('0', 16))]
    }]
});
Check(lowerer.LowerToMlir(validConstant, options).Text.Contains("%zero = hw.constant 0 : i16", StringComparison.Ordinal),
    "scalar constant is emitted with its validated width");
var allOnesConstant = Validate(design with
{
    Modules = [module with
    {
        Nodes = [..nodes, new HwConstantNode("ones", unsigned16, new string('1', 16))]
    }]
});
Check(lowerer.LowerToMlir(allOnesConstant, options).Text.Contains("%ones = hw.constant 65535 : i16", StringComparison.Ordinal),
    "constant lowering preserves high-bit-set patterns");
var constantDriven = Validate(design with
{
    Modules = [module with
    {
        Nodes = [
            new HwConstantNode("ones64", new HwBitVectorType(64, HwSignedness.Unsigned), new string('1', 64)),
            new HwConstantNode("signed_min64", new HwBitVectorType(64, HwSignedness.Signed), "1" + new string('0', 63)),
            new HwConstantNode("result_constant", unsigned16, new string('1', 16)),
            new HwOutputDriveNode("drive_result", "result", "result_constant")
        ]
    }]
});
var constantDrivenMlir = lowerer.LowerToMlir(constantDriven, options).Text;
Check(constantDrivenMlir.Contains("%ones64 = hw.constant 18446744073709551615 : i64", StringComparison.Ordinal) &&
    constantDrivenMlir.Contains("%signed_min64 = hw.constant 9223372036854775808 : i64", StringComparison.Ordinal) &&
    constantDrivenMlir.Contains("hw.output %result_constant : i16", StringComparison.Ordinal),
    "64-bit signed and unsigned constant boundaries and constant output retain bit patterns");
if (Environment.GetEnvironmentVariable("CW_EXT02_CONSTANT_MLIR") is { Length: > 0 } constantMlirPath)
    File.WriteAllText(constantMlirPath, constantDrivenMlir);
ExpectSemanticRefusal(design with
{
    Modules = [module with { Nodes = [..nodes, new HwConstantNode("bad_bits", unsigned16, "2")] }]
}, "HWI0104");
var tooWideConstant = Validate(design with
{
    Modules = [module with { Nodes = [..nodes,
        new HwConstantNode("too_wide", new HwBitVectorType(65), new string('0', 65))] }]
});
ExpectRefusal(() => lowerer.LowerToMlir(tooWideConstant, options), "HWC0702");
ExpectRefusal(() => lowerer.LowerToMlir(ChangeModule(m => m with
{
    Name = "module"
}), options), "HWC0701"); // stale signed candidate digest must be checked first
var badNameDesign = design with { Modules = [module with { Name = "module" }] };
var badName = Validate(badNameDesign);
ExpectRefusal(() => lowerer.LowerToMlir(badName, options), "HWC0702");
foreach (var keyword in new[] { "bit", "byte", "int", "class", "clocking",
                                 "endclass", "covergroup", "longint", "alias",
                                 "assert", "assume", "initial", "packed", "highz0" })
{
    var keywordName = Validate(design with
    {
        Modules = [module with { Name = keyword }]
    });
    ExpectRefusal(() => lowerer.LowerToMlir(keywordName, options), "HWC0702");
}

// This deliberately coherent *HWIR* mutation changes signed input + sext to
// unsigned input + zext. Shape admission still succeeds, but it no longer
// implements the unmodified C# reference. This is exactly why a digest or
// Verilator syntax/lint check must not be promoted to verified C# equivalence.
var unsigned8 = new HwBitVectorType(8, HwSignedness.Unsigned);
var mutantPorts = ports.Select(p => p.Name == "signed_byte"
    ? p with { Type = unsigned8 } : p).ToArray();
var mutantNodes = nodes.Select(n => n is HwOperationNode { Id: "extend" } op
    ? op with { Opcode = "zext", ResultType = unsigned16 } : n).ToArray();
var mutantModule = module with
{
    Ports = mutantPorts,
    Contract = hardwareContract with { Ports = mutantPorts },
    Nodes = mutantNodes
};
var mutant = Validate(design with { Modules = [mutantModule] });
var mutantMlir = lowerer.LowerToMlir(mutant, options);
Check(mutant.CanonicalDigest != validated.CanonicalDigest &&
    mutantMlir.ContentDigest != mlir.ContentDigest &&
    mutantMlir.Text.Contains("hw.constant 0 : i8", StringComparison.Ordinal) &&
    !mutantMlir.Text.Contains("comb.replicate", StringComparison.Ordinal),
    "the sign-extension mutation must be an independently distinguishable candidate");
sbyte witness = -128;
const ushort witnessMask = 0x0023;
var sourceOracle = IndependentScalarFixture.Compute(witness, witnessMask);
var wrongZeroExtension = (ushort)((byte)witness ^ witnessMask);
Check(sourceOracle == 0xffa3 && wrongZeroExtension == 0x00a3 &&
    sourceOracle != wrongZeroExtension,
    "fixed signedness witness must catch zero-for-sign-extension mutation");
foreach (var value in new sbyte[] { -128, -1, 0, 1, 127 })
foreach (var mask in new ushort[] { 0, 0x55aa, 0xffff })
{
    var expected = unchecked((ushort)((short)value ^ (short)mask));
    Check(IndependentScalarFixture.Compute(value, mask) == expected,
        "C# source reference vector mismatch");
}
var denied = await new CirctCliBackend().EmitAsync(validated, options);
Check(!denied.Accepted && denied.Files.Count == 0 &&
    denied.Diagnostics.Any(x => x.Code == "HWC0709"),
    "acceptance-facing backend must remain closed");

if (OperatingSystem.IsLinux())
{
    var negativeDir = Path.Combine(Path.GetTempPath(),
        "cw-ext02-negative-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(negativeDir);
    try
    {
        await ExpectRefusalAsync(async () =>
            await new CirctScalarCandidateEmitter(new PinnedProcessToolBridge([]))
                .EmitCandidateAsync(validated, negativeDir, "unregistered-tool"),
            "HWC0706");
        await ExpectRefusalAsync(async () =>
            await new CirctScalarCandidateEmitter(new RejectedVersionBridge())
                .EmitCandidateAsync(validated, negativeDir, "circt-opt"),
            "HWC0708");

        // These synthetic replies are strictly NEGATIVE-ONLY. They never
        // produce a successful candidate; a real CIRCT bridge is mandatory
        // for any positive SystemVerilog claim.
        foreach (var brokenSv in new[]
        {
            "module wrong_name(input logic a);\nendmodule\n",
            "module cw_ext02_signed_mix(input logic a);\nendmodule\n" +
            "module extra(input logic b);\nendmodule\n",
            "module cw_ext02_signed_mix(input logic a);\n"
        })
            await ExpectRefusalAsync(() =>
                new CirctScalarCandidateEmitter(new NegativeExportBridge(brokenSv))
                    .EmitCandidateAsync(validated, negativeDir, "circt-opt"),
                "HWC0707");
        await ExpectRefusalAsync(() =>
            new CirctScalarCandidateEmitter(
                new NegativeExportBridge(
                    "module cw_ext02_signed_mix(input logic a);\nendmodule\n",
                    truncated: true))
                .EmitCandidateAsync(validated, negativeDir, "circt-opt"),
            "HWC0707");
        await ExpectRefusalAsync(() =>
            new CirctScalarCandidateEmitter(
                new NegativeExportBridge(
                    "module cw_ext02_signed_mix(input logic a);\nendmodule\n",
                    exportHash: new string('f', 64)))
                .EmitCandidateAsync(validated, negativeDir, "circt-opt"),
            "HWC0708");
    }
    finally { Directory.Delete(negativeDir, recursive: true); }
}
else
{
    Console.WriteLine("Linux ToolBridge refusal checks: NOT RUN (unsupported OS)");
}
Console.WriteLine("EXT02 offline scalar/digest/rejection/sign-extension witness: PASS");
Console.WriteLine("source-sha256=" + sourceSha + " declared-source-commit=" + sourceCommit);
Console.WriteLine("canonical-hwir-sha256=" + canonicalHwir +
    " scalar-admission-sha256=" + validated.CanonicalDigest +
    " mlir-sha256=" + mlir.ContentDigest);
Console.WriteLine("Signedness-mutant scalar-admission-sha256=" + mutant.CanonicalDigest +
    " mlir-sha256=" + mutantMlir.ContentDigest);

if (args.Length == 0)
{
    Console.WriteLine("CIRCT export, Verilator lint, native SV mutation: BLOCKED / NOT RUN (no explicit executable pins)");
    return;
}

Check(OperatingSystem.IsLinux(), "native CIRCT/Verilator invocation is Linux-only");
Check(IsSha(args[2]) && IsSha(args[4]), "both native SHA-256 pins are required");
Check(args[2] == CirctScalarCandidateEmitter.QualifiedCirctOptExecutableSha256,
    "CIRCT executable must match qualified firtool-1.160.0 pin");
Check(!string.IsNullOrWhiteSpace(args[6]), "exact Verilator version banner is required");
Check(Path.IsPathFullyQualified(args[1]) && Path.IsPathFullyQualified(args[3]) &&
    Path.IsPathFullyQualified(args[5]) && Directory.Exists(args[5]),
    "absolute executable paths and pre-existing workspace required");
Check(sourceCommit != new string('0', 40),
    "native evidence needs explicit CW_EXT02_SOURCE_COMMIT (not the offline placeholder)");

var bridge = new PinnedProcessToolBridge(
[
    new PinnedTool("circt-opt", args[1], args[2]),
    new PinnedTool("verilator", args[3], args[4])
], new ToolBridgeSecurityOptions { MaxConcurrentProcesses = 1,
    MaximumTimeout = TimeSpan.FromMinutes(2) });

var lintVersion = await bridge.InvokeAsync(new ToolInvocation(
    "verilator", ["--version"], args[5], TimeSpan.FromSeconds(30), 16_384));
Check(lintVersion.Succeeded && lintVersion.ToolId == "verilator" &&
    lintVersion.ExecutableSha256 == args[4] &&
    lintVersion.StandardOutput.Trim() == args[6],
    "Verilator binary digest and exact version must match operator-supplied pins");

var emitter = new CirctScalarCandidateEmitter(bridge);
var actual = await emitter.EmitCandidateAsync(validated, args[5], "circt-opt");
var changed = await emitter.EmitCandidateAsync(mutant, args[5], "circt-opt");
Check(actual.ModuleName == moduleName && actual.TrustState == "CandidateOnly" &&
    actual.CanonicalHwirSha256 == canonicalHwir &&
    actual.ScalarAdmissionSha256 == validated.CanonicalDigest &&
    actual.DeclaredSourceIdentitySha256 == sourceSha &&
    actual.MlirSha256 == mlir.ContentDigest &&
    actual.SystemVerilogSha256 == Sha256(Encoding.UTF8.GetBytes(actual.SystemVerilogText)) &&
    actual.CirctVersionExitCode == 0 && actual.CirctExportExitCode == 0 &&
    actual.CirctExecutableSha256 == args[2] &&
    actual.SystemVerilogSha256 != changed.SystemVerilogSha256,
    "real signed and mutated external candidate outputs and identities");
var replay = await emitter.EmitCandidateAsync(validated, args[5], "circt-opt");
Check(replay.SystemVerilogSha256 == actual.SystemVerilogSha256,
    "real CIRCT candidate replay must be byte deterministic");

static async Task WriteExclusiveAsync(string fullPath, string data)
{
    await using var stream = new FileStream(fullPath, FileMode.CreateNew,
        FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
    await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
    await writer.WriteAsync(data);
}
var originalFile = "cw_ext02_" + actual.SystemVerilogSha256[..16] + ".sv";
var mutantFile = "cw_ext02_mutant_" + changed.SystemVerilogSha256[..16] + ".sv";
await WriteExclusiveAsync(Path.Combine(args[5], originalFile), actual.SystemVerilogText);
await WriteExclusiveAsync(Path.Combine(args[5], mutantFile), changed.SystemVerilogText);
var originalPath = Path.Combine(args[5], originalFile);
var mutantPath = Path.Combine(args[5], mutantFile);
async Task CheckSvFilesAsync()
{
    Check(Sha256(await File.ReadAllBytesAsync(originalPath)) == actual.SystemVerilogSha256 &&
        Sha256(await File.ReadAllBytesAsync(mutantPath)) == changed.SystemVerilogSha256,
        "native candidate SV files changed between export and Verilator lint");
}
await CheckSvFilesAsync();

async Task<ToolInvocationResult> LintAsync(string fileName)
{
    var result = await bridge.InvokeAsync(new ToolInvocation(
        "verilator", ["--lint-only", "--top-module", moduleName, fileName],
        args[5], TimeSpan.FromSeconds(90), 262_144));
    Check(result.Succeeded && result.ToolId == "verilator" &&
        result.ExecutableSha256 == args[4], "independent Verilator syntax/lint refused: " +
        result.ExitCode + " truncated=" + result.OutputTruncated + " stderr=" +
        result.StandardError[..Math.Min(1024, result.StandardError.Length)]);
    return result;
}
var originalLint = await LintAsync(originalFile);
var mutantLint = await LintAsync(mutantFile);
await CheckSvFilesAsync();
Console.WriteLine("NATIVE candidate + sign-extension-mutant SV generated: CIRCT export exit=" +
    actual.CirctExportExitCode + ", version exit=" + actual.CirctVersionExitCode);
Console.WriteLine("NATIVE Verilator " + args[6] + ": original lint exit=" +
    originalLint.ExitCode + ", mutant lint exit=" + mutantLint.ExitCode);
Console.WriteLine("CIRCT executable-sha256=" + actual.CirctExecutableSha256 +
    " Verilator executable-sha256=" + args[4]);
Console.WriteLine("SV sha256=" + actual.SystemVerilogSha256 +
    " signedness-mutant SV sha256=" + changed.SystemVerilogSha256);
Console.WriteLine("VERDICT: candidate only. Linting both original and wrong-sign RTL is not equivalence.");
Console.WriteLine("Independent RTL functional/cycle evidence: BLOCKED / NOT RUN.");
// Deliberately no Accepted=true, no verification ladder call, no auto-execution.

sealed class RejectedVersionBridge : IHardwareToolBridge
{
    public Task<ToolInvocationResult> InvokeAsync(ToolInvocation call,
        CancellationToken cancellationToken = default) => Task.FromResult(
        new ToolInvocationResult(call.ToolId,
            CirctScalarCandidateEmitter.QualifiedCirctOptExecutableSha256, 3,
            "CIRCT unqualified-tool", "", TimeSpan.Zero, false));
}

sealed class NegativeExportBridge(string exportText, bool truncated = false,
    string? exportHash = null) : IHardwareToolBridge
{
    public Task<ToolInvocationResult> InvokeAsync(ToolInvocation call,
        CancellationToken cancellationToken = default)
    {
        var version = call.Arguments.SequenceEqual(["--version"]);
        return Task.FromResult(new ToolInvocationResult(
            call.ToolId,
            version ? CirctScalarCandidateEmitter.QualifiedCirctOptExecutableSha256 :
                exportHash ?? CirctScalarCandidateEmitter.QualifiedCirctOptExecutableSha256,
            0, version ? "CIRCT firtool-1.160.0\n" : exportText,
            "", TimeSpan.Zero, !version && truncated));
    }
}
