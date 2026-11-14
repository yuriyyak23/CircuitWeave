using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.IP;
using CircuitWeave.IP.External;
using CircuitWeave.IP.External.FuseSoc;
using CircuitWeave.IP.External.Bender;

int checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new InvalidOperationException("EXT08 FAIL: " + name);
}
void Deny(Func<object?> action, string name)
{
    checks++;
    try { _ = action(); }
    catch (IpQualificationException e) when (e.Code == IpDiagnosticCodes.CatalogMismatch) { return; }
    throw new InvalidOperationException("EXT08 FAIL: expected fail-closed: " + name);
}
static string Sha(string x) => Convert.ToHexString(
    System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(x))).ToLowerInvariant();
static OfflineIpFile File(string path, string content) =>
    new(path, Encoding.UTF8.GetBytes(content), Sha(content));
static OfflineFuseSocCore Core(string text, params OfflineIpFile[] files) =>
    new(text, Sha(text), files);

const string dep = """
CAPI=2:
name: test:rtl:dep:2.0.0
license: MIT
filesets:
  rtl:
    file_type: verilogSource
    files:
      - rtl/dep.v
    depend: []
targets:
  default:
    filesets:
      - rtl
    toplevel: dep
""";
const string root = """
CAPI=2:
name: test:rtl:top:1.0.0
license: MIT
filesets:
  rtl:
    file_type: systemVerilogSource
    files:
      - rtl/top.sv
      - rtl/defs.svh
    depend:
      - test:rtl:dep:2.0.0
targets:
  default:
    filesets:
      - rtl
    toplevel: top
""";
var original = Encoding.UTF8.GetBytes("module top; endmodule");
var topFile = new OfflineIpFile("rtl/top.sv", original, Sha("module top; endmodule"));
var rootCore = Core(root, topFile, File("rtl/defs.svh", "define WIDTH 8"));
var depCore = Core(dep, File("rtl/dep.v", "module dep; endmodule"));
var fixture = new OfflineFuseSocSnapshot("test:rtl:top:1.0.0", "default",
    new Dictionary<string, string>(), [rootCore, depCore]);
var reader = new OfflineFuseSocCatalogReader(fixture);
var catalog = reader.ReadAsync(reader.SnapshotDigest, CancellationToken.None).Result;
Check(catalog.Count == 2 && catalog[0].CoreId == "test:rtl:dep:2.0.0",
    "ordered offline discovery");
var closure = reader.ResolveSnapshotAsync(reader.SnapshotDigest, CancellationToken.None).Result;
Check(closure.OrderedSources.Count == 3 &&
    closure.OrderedSources[0].Path == "rtl/dep.v" &&
    closure.OrderedSources[1].Path == "rtl/top.sv" &&
    closure.OrderedSources[2].IsInclude, "dependency-first fileset + include");
Check(closure.CorePins.Count == 2 && closure.DependencyDigests.Count == 1 &&
    closure.CorePins[0].CoreId == "test:rtl:dep:2.0.0", "exact pins");
Check(closure.OrderedSourceDigests.SequenceEqual(
    [Sha("module dep; endmodule"), Sha("module top; endmodule"), Sha("define WIDTH 8")]),
    "source byte SHA256");
Check(closure.ClosureDigest.Length == 64 &&
    closure.ClosureDigest == reader.ResolveSnapshotAsync(reader.SnapshotDigest,
        CancellationToken.None).Result.ClosureDigest, "stable replay digest");
Deny(() => reader.ReadAsync(new string('0', 64), CancellationToken.None).GetAwaiter().GetResult(),
    "catalog SHA mismatch");
Deny(() => reader.ResolveSnapshotAsync(new string('0', 64),
    CancellationToken.None).GetAwaiter().GetResult(), "lock SHA mismatch");
original[0] ^= 0x42;
Check(reader.ResolveSnapshotAsync(reader.SnapshotDigest, CancellationToken.None).Result.ClosureDigest ==
    closure.ClosureDigest, "immutable snapshot copied before caller mutation (TOCTOU)");
Deny(() => new OfflineFuseSocCatalogReader(fixture), "hash drift after mutation");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("../escape.sv", "x"), File("rtl/defs.svh", "define WIDTH 8")), depCore] }),
    "traversal/escape");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "module top; endmodule") with { IsLink = true },
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }), "symlink marker");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "changed") with { Sha256 = Sha("original") },
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }), "file hash drift");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore,
        Core(dep.Replace("2.0.0", "3.0.0"), File("rtl/dep.v", "module dep; endmodule"))] }),
    "conflicting core family versions");
var floating = new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root.Replace("test:rtl:dep:2.0.0", "test:rtl:dep:latest"),
        File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore] });
Deny(() => floating.ResolveSnapshotAsync(floating.SnapshotDigest,
    CancellationToken.None).Result, "floating CAPI dependency");
var missing = new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8"))] });
Deny(() => missing.ResolveSnapshotAsync(missing.SnapshotDigest, CancellationToken.None).Result,
    "missing dependency");
var cyclicDep = dep.Replace("depend: []", "depend:\n      - test:rtl:top:1.0.0");
var cycle = new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")),
     Core(cyclicDep, File("rtl/dep.v", "module dep; endmodule"))] });
Deny(() => cycle.ResolveSnapshotAsync(cycle.SnapshotDigest, CancellationToken.None).Result,
    "recursive dependencies");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root + "\nscripts:\n  build:\n    cmd: arbitrary", File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }), "script hook");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root.Replace("name: test:rtl:top:1.0.0",
        "name: test:rtl:top:1.0.0\nprovider:\n  name: github"), File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }), "remote provider");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root.Replace("license: MIT", "license: Unknown"),
        File("rtl/top.sv", "module top; endmodule"), File("rtl/defs.svh", "define WIDTH 8")), depCore] }),
    "unknown SPDX");
var escapedInclude = new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root.Replace("- rtl/top.sv", "- ../stolen.sv"),
        File("rtl/top.sv", "module top; endmodule"), File("rtl/defs.svh", "define WIDTH 8")),
     depCore] });
Deny(() => escapedInclude.ResolveSnapshotAsync(escapedInclude.SnapshotDigest,
    CancellationToken.None).Result, "include path escape in active fileset");
var absoluteInclude = new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root.Replace("- rtl/top.sv", "- /tmp/stolen.sv"),
        File("rtl/top.sv", "module top; endmodule"), File("rtl/defs.svh", "define WIDTH 8")),
     depCore] });
Deny(() => absoluteInclude.ResolveSnapshotAsync(absoluteInclude.SnapshotDigest,
    CancellationToken.None).Result, "absolute active file path");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "module top; `include \"../private.svh\" endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }),
    "implicit Verilog include resolution forbidden");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root.Replace("license: MIT", "license: MIT\nlicense: MIT"),
        File("rtl/top.sv", "module top; endmodule"), File("rtl/defs.svh", "define WIDTH 8")),
     depCore] }), "duplicate YAML license field");

var noDependencyTop = new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")),
     Core(dep.Replace("    toplevel: dep", ""), File("rtl/dep.v", "module dep; endmodule"))] });
Check(noDependencyTop.ResolveSnapshotAsync(noDependencyTop.SnapshotDigest,
    CancellationToken.None).Result.OrderedSources.Count == 3,
    "CAPI2 dependency default fileset without optional top");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/top.sv", "module top; endmodule"),
        File("rtl/TOP.SV", "module duplicate; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }),
    "cross-platform casefolded source collision");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root, File("rtl/CON.sv", "x"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }),
    "Windows reserved device-name path");
Deny(() => new OfflineFuseSocCatalogReader(fixture with { Cores =
    [Core(root.Replace("    toplevel: top",
        "    toplevel: top\n  inactive:\n    filesets:\n      - rtl\n    toplevel: inactive\n    hooks:\n      run: shell"),
        File("rtl/top.sv", "module top; endmodule"),
        File("rtl/defs.svh", "define WIDTH 8")), depCore] }),
    "hooks hidden in inactive target");

const string parameterCore = """
CAPI=2:
name: test:rtl:configured:1.0.0
license: Apache-2.0
filesets:
  rtl:
    file_type: systemVerilogSource
    files:
      - configured.sv
targets:
  default:
    filesets:
      - rtl
    toplevel: configured
    parameters:
      - WIDTH=8
parameters:
  WIDTH:
    datatype: int
    paramtype: vlogparam
""";
var configured = new OfflineFuseSocCatalogReader(new OfflineFuseSocSnapshot(
    "test:rtl:configured:1.0.0", "default",
    new Dictionary<string, string> { ["WIDTH"] = "8" },
    [Core(parameterCore, File("configured.sv", "module configured; endmodule"))]));
Check(configured.ResolveSnapshotAsync(configured.SnapshotDigest, CancellationToken.None)
    .Result.Parameters["WIDTH"] == "8", "explicit target parameter lock");
var nonNumeric = parameterCore.Replace("WIDTH=8", "WIDTH=abc");
var wrongInteger = new OfflineFuseSocCatalogReader(new OfflineFuseSocSnapshot(
    "test:rtl:configured:1.0.0", "default",
    new Dictionary<string, string> { ["WIDTH"] = "abc" },
    [Core(nonNumeric, File("configured.sv", "module configured; endmodule"))]));
Deny(() => wrongInteger.ResolveSnapshotAsync(wrongInteger.SnapshotDigest,
    CancellationToken.None).GetAwaiter().GetResult(), "reject non-numeric int parameter");
var boolParameter = parameterCore.Replace("WIDTH=8", "WIDTH=maybe")
    .Replace("datatype: int", "datatype: bool");
var wrongBool = new OfflineFuseSocCatalogReader(new OfflineFuseSocSnapshot(
    "test:rtl:configured:1.0.0", "default",
    new Dictionary<string, string> { ["WIDTH"] = "maybe" },
    [Core(boolParameter, File("configured.sv", "module configured; endmodule"))]));
Deny(() => wrongBool.ResolveSnapshotAsync(wrongBool.SnapshotDigest,
    CancellationToken.None).GetAwaiter().GetResult(), "reject non-boolean bool parameter");
Deny(() => new OfflineFuseSocCatalogReader(new OfflineFuseSocSnapshot(
    "test:rtl:configured:1.0.0", "default",
    new Dictionary<string, string> { ["WIDTH"] = "8" },
    [Core(parameterCore.Replace("vlogparam", "cmdlinearg"),
        File("configured.sv", "module configured; endmodule"))])),
    "reject command-line parameter binding");

var wrongParameter = new OfflineFuseSocCatalogReader(new OfflineFuseSocSnapshot(
    "test:rtl:configured:1.0.0", "default",
    new Dictionary<string, string> { ["WIDTH"] = "9" },
    [Core(parameterCore, File("configured.sv", "module configured; endmodule"))]));
Deny(() => wrongParameter.ResolveSnapshotAsync(wrongParameter.SnapshotDigest,
    CancellationToken.None).Result, "parameter conflict");
var unsupported = new OfflineFuseSocCatalogReader(new OfflineFuseSocSnapshot(
    "test:rtl:configured:1.0.0", "synthesis",
    new Dictionary<string, string>(), [Core(parameterCore,
        File("configured.sv", "module configured; endmodule"))]));
Deny(() => unsupported.ResolveSnapshotAsync(unsupported.SnapshotDigest,
    CancellationToken.None).Result, "unknown target");

// Existing compatibility checker is the only authority; catalog cannot confer evidence.
var contract = new HwHardwareContract("fixture.logic/v1", HwModuleKind.Combinational,
    [new HwPortContract("x", HwPortDirection.Input, new HwBitVectorType(8)),
     new HwPortContract("y", HwPortDirection.Output, new HwBitVectorType(8))],
    new HwTimingContract(0, 1));
var target = new HwTargetDescription("test-device", "test-fpga", "circt",
    "synthetic", new string('c', 64));
var candidate = new HardwareIpCandidate("fusesoc", "1.0.0",
    closure.RootCoreId, closure.TopModule, closure.LicenseSpdx!, contract,
    closure.ClosureDigest, closure.DependencyDigests);
var compatibility = ExternalIpCompatibilityGate.CompareUnqualified(closure, candidate,
    contract, target);
Check(!compatibility.Accepted && !compatibility.Evidence,
    "discovery cannot become verified even with matching contracts");
Deny(() => ExternalIpCompatibilityGate.CompareUnqualified(closure,
    candidate with { SourceDigest = new string('f', 64) }, contract, target),
    "candidate closure identity mismatch");
Deny(() => ExternalIpCompatibilityGate.CompareUnqualified(closure,
    candidate with { Provider = "trusted-but-wrong" }, contract, target),
    "candidate provider spoofing");

Deny(() => ExternalIpCompatibilityGate.CompareUnqualified(
    closure with { CorePins = Array.Empty<ExternalIpCorePin>() },
    candidate, contract, target), "forged empty root pin set");

// Real Bender.lock shape: packages + exact git revision + version + source + dependencies.
const string lockText = """
packages:
  common_cells:
    revision: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa
    version: 2.1.0
    source:
      Git: https://github.com/pulp-platform/common_cells.git
    dependencies: []
  top:
    revision: bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb
    version: 1.0.0
    source:
      Git: https://github.com/example/top.git
    dependencies:
      - common_cells
""";
var spdx = new Dictionary<string, string> { ["top"] = "MIT", ["common_cells"] = "Apache-2.0" };
var packages = new OfflineBenderPackage[]
{
    new("top", new string('b',40), "1.0.0", "https://github.com/example/top.git",
        [File("rtl/top.sv", "module top; endmodule")]),
    new("common_cells", new string('a',40), "2.1.0",
        "https://github.com/pulp-platform/common_cells.git",
        [File("rtl/lib.sv", "module lib; endmodule")])
};
OfflineBenderLockReader Bender(string text, OfflineBenderPackage[] owned,
    IReadOnlyDictionary<string,string>? licenses = null) =>
    new(text, Sha(text), "top", "default", "top", owned, licenses ?? spdx);
var bender = Bender(lockText, packages);
var bclosure = bender.ResolveSnapshotAsync(bender.LockDigest, CancellationToken.None).Result;
Check(bclosure.OrderedSources.Select(x => x.CoreId).SequenceEqual(["common_cells", "top"]),
    "Bender dependency-first ordered closure");
Check(bclosure.CorePins[0].Revision == "2.1.0" &&
    bclosure.CorePins[0].GitRevision == new string('a', 40) &&
    bclosure.CorePins[0].SourceUri == "https://github.com/pulp-platform/common_cells.git" &&
    bclosure.OrderedSourceDigests[0] == Sha("module lib; endmodule") &&
    bclosure.ClosureDigest.Length == 64, "Bender version and real file pin");
Check(!ExternalIpCompatibilityGate.CompareUnqualified(bclosure,
    new HardwareIpCandidate("bender", "1.0.0", "top", "top", "MIT", contract,
        bclosure.ClosureDigest, bclosure.DependencyDigests), contract, target).Accepted,
    "Bender cannot create verified evidence");
Deny(() => bender.ResolveSnapshotAsync(new string('0',64), CancellationToken.None).Result,
    "Bender lock pin drift");
Deny(() => Bender(lockText.Replace("2.1.0", "latest"), packages), "Bender floating version");
Deny(() => Bender(lockText.Replace(new string('a',40), "HEAD"), packages),
    "Bender unpinned revision");
Deny(() => Bender(lockText.Replace("https://github.com/example/top.git",
    "https://evil.invalid/execute.git"), packages), "unknown remote URL");
Deny(() => Bender(lockText.Replace("https://github.com/example/top.git",
    "https://github.com/example/./top.git"), packages), "URL normalization alias");
Deny(() => Bender(lockText.Replace("source:\n      Git: https://github.com/example/top.git",
    "source:\n      Shell: run.sh"), packages), "unknown remote hook");
Deny(() =>
{
    var cyclic = Bender(lockText.Replace("dependencies: []",
        "dependencies:\n      - top"), packages);
    return cyclic.ResolveSnapshotAsync(cyclic.LockDigest, CancellationToken.None)
        .GetAwaiter().GetResult();
}, "Bender recursive dependencies");
Deny(() => Bender(lockText, packages[..1]), "missing owned package");
Deny(() => Bender(lockText, [packages[0] with { Version = "1.0.1" }, packages[1]]),
    "package version mismatch");
Deny(() => Bender(lockText, [packages[0], packages[1] with {
    OrderedFiles = [File("rtl/lib.sv", "changed") with { Sha256 = Sha("original") }]
}]), "Bender source hash drift");
Deny(() => Bender(lockText, [packages[0], packages[1] with {
    OrderedFiles = [File("rtl/lib.sv", "module lib; endmodule") with { IsLink = true }]
}]), "Bender symlink");
Deny(() => Bender(lockText, packages, new Dictionary<string,string> {
    ["top"] = "GPL-3.0-only", ["common_cells"] = "MIT"
}), "SPDX policy disallows unsupported license");
Deny(() => Bender(lockText, [packages[0], packages[1] with {
    OrderedFiles = [File("rtl/lib.sv", "module lib; endmodule"),
        File("RTL/LIB.SV", "module aliased; endmodule")]
}]), "Bender Windows path case collision");
var aliasLock = lockText.Replace("https://github.com/example/top.git",
    "https://github.com/pulp-platform/common_cells.git");
Deny(() => Bender(aliasLock, [packages[0] with {
    SourceUrl = "https://github.com/pulp-platform/common_cells.git"
}, packages[1]]), "same Git URL with conflicting revisions");
Console.WriteLine("EXT08 PASS: " + checks + " independent offline catalog and negative checks.");
