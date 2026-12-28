using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

MemoryRegionRegressionChecks.Run();
BankedRamImageReaderChecks.Run();
BankedRamDesignCodecV2Checks.Run();

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
var bits = new HwBitVectorType(8);
var port = new HwPortContract("a", HwPortDirection.Input, bits);
var constant = new HwConstantNode("c", bits, "00000001");
var operation = new HwOperationNode("sum", "add", ["a", "c"], bits);
var module = new HwModule("top", "top", [port], [constant, operation], []);
var design = new HwDesign("hwir/v0.1", "top", [module],
    new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt"), []);
var check = new HardwareIrStructuralPreflight();
var good = check.Check(design);
Check(good.WellFormed && good.Diagnostics.Count == 0, "well-formed structural fixture");
var primaryOrigin = new HwSourceOrigin("https://example.invalid/repo", new string('a', 40), "src/Primary.cs", "Example", "Cpu", "Run", new string('1', 64), HwSourceRole.Primary, 1, 1);
var nestedOrigin = primaryOrigin with { Path = "src/Nested.cs", Type = "FaultRecord", Member = "Reason", IdentityDigest = new string('2', 64), Line = 10, Column = 5 };
var multiOriginPorts = new[] { new HwPortContract("in", HwPortDirection.Input, bits), new HwPortContract("out", HwPortDirection.Output, bits) };
var multiOriginModule = new HwModule("multi", "multi", multiOriginPorts,
    [new HwOutputDriveNode("drive", "out", "in", nestedOrigin)], [],
    new HwHardwareContract("multi-source-origin.smoke.v1", HwModuleKind.Combinational, multiOriginPorts, new HwTimingContract(0, 1)), primaryOrigin);
var multiOriginDesign = new HwDesign("hwir/v0.1", "multi", [multiOriginModule],
    new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt"), []);
var multiOriginValidation = new FailClosedHardwareIrValidator().Validate(multiOriginDesign);
Check(multiOriginValidation.Validated is not null,
    "valid node-level provenance can differ from module primary provenance: " + string.Join("; ", multiOriginValidation.Diagnostics.Select(d => d.Code + " " + d.Message)));
var canonicalSerializer = new CanonicalHwirSerializer();
byte[] canonicalV01 = canonicalSerializer.Serialize(multiOriginValidation.Validated!);
var canonicalRoundTrip = new FailClosedHardwareIrValidator().Validate(canonicalSerializer.Deserialize(canonicalV01));
Check(canonicalRoundTrip.Validated is not null &&
      canonicalSerializer.Serialize(canonicalRoundTrip.Validated).AsSpan().SequenceEqual(canonicalV01),
    "canonical hwir/v0.1 serialize/deserialize round-trip remains stable");
var maxPortModule = module with { Ports = Enumerable.Range(0, 1024).Select(i => port with { Name = "p" + i }).ToArray(), Nodes = [] };
var maxPortDesign = design with { Modules = [maxPortModule] };
Check(check.Check(maxPortDesign).WellFormed, "1024 ports are structurally admitted");
var excessPortDesign = design with { Modules = [maxPortModule with { Ports = [.. maxPortModule.Ports, port with { Name = "p1024" }] }] };
Check(check.Check(excessPortDesign).Diagnostics.Any(d => d.Code == "HWI0102"), "1025 ports are structurally refused");
Check(new FailClosedHardwareIrValidator().Validate(excessPortDesign).Diagnostics.Any(d => d.Code == "HWI0300"), "1025 ports are refused before semantic traversal");
var mappedChild = maxPortModule with { Id = "child", Name = "child" };
var connections = maxPortModule.Ports.ToDictionary(p => p.Name, p => p.Name);
var mappedTop = maxPortModule with { Instances = [new HwInstanceNode("child_inst", "child", connections, new Dictionary<string, string>())] };
var mappedDesign = design with { Modules = [mappedTop, mappedChild] };
Check(check.Check(mappedDesign).WellFormed, "1024 instance connections are structurally admitted");
var excessConnections = new Dictionary<string, string>(connections) { ["p1024"] = "p0" };
var excessMapping = mappedDesign with { Modules = [mappedTop with { Instances = [new HwInstanceNode("child_inst", "child", excessConnections, new Dictionary<string, string>())] }, mappedChild] };
Check(check.Check(excessMapping).Diagnostics.Any(d => d.Code == "HWI0108"), "1025 instance connections are refused");

void Refuses(HwDesign candidate, string code)
{
    var result = check.Check(candidate);
    Check(!result.WellFormed && result.Diagnostics.Any(d => d.Code == code),
        $"Expected {code}: {string.Join("; ", result.Diagnostics.Select(d => d.Message))}");
    var again = check.Check(candidate);
    Check(result.Diagnostics.Select(d => d.ToString()).SequenceEqual(
        again.Diagnostics.Select(d => d.ToString())), "diagnostic replay is deterministic");
}

Refuses(design with { SchemaVersion = "hwir/v999" }, "HWI0100");
Refuses(design with { TopModule = "missing" }, "HWI0101");
Refuses(design with { Modules = [module, module] }, "HWI0101");
Refuses(design with { Modules = [module with
{
    Ports = [port with { Type = new HwBitVectorType(0) }]
}] }, "HWI0102");
Refuses(design with { Modules = [module with
{
    Nodes = [constant, constant, operation]
}] }, "HWI0103");
Refuses(design with { Modules = [module with
{
    Nodes = [constant with { BitPattern = "0000000x" }, operation]
}] }, "HWI0104");
Refuses(design with { Modules = [module with
{
    Nodes = [constant, operation with { Operands = ["a", "not-declared"] }]
}] }, "HWI0105");
Refuses(design with { Modules = [module with
{
    Nodes = [constant, operation with { Opcode = "" }]
}] }, "HWI0106");
Refuses(design with { Modules = [module with
{
    Nodes = [constant, operation with { Operands = ["sum", "c"] }]
}] }, "HWI0109");
Refuses(design with { Modules = [module with
{
    Nodes = [constant, new HwRegisterNode("reg", bits, "clk", "a", null, null)]
}] }, "HWI0107");
Refuses(design with { Modules = [module with
{
    Nodes = [constant, operation, new HwInstanceNode("inst", "missing",
        new Dictionary<string,string>(), new Dictionary<string,string>())]
}] }, "HWI0103");
Refuses(design with { Modules = [module with
{
    Instances = [new HwInstanceNode("inst", "missing",
        new Dictionary<string,string>(), new Dictionary<string,string>())]
}] }, "HWI0108");
var self = new HwModule("self", "self", [], [], [
    new HwInstanceNode("recursive", "self", new Dictionary<string,string>(),
        new Dictionary<string,string>())
]);
Refuses(design with { TopModule = "self", Modules = [self] }, "HWI0109");

// Structural admission does not supply a hardware contract or provenance.
var semanticValidator = new FailClosedHardwareIrValidator();
var semantic = semanticValidator.Validate(design);
Check(!semantic.Accepted && semantic.Validated is null, "structurally valid fixture without a contract must be refused semantically");
Console.WriteLine("HWIR structural preflight smoke PASS (not validated HWIR, synthesis, or equivalence).");
