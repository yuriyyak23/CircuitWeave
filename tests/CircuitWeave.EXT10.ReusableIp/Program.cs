using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.IP;
using CircuitWeave.IP.External.ReusableIp;

var checks = 0;
void Check(bool ok, string name)
{
    checks++;
    if (!ok) throw new InvalidOperationException("EXT10 FAIL: " + name);
}
void Reject(string code, Action action)
{
    checks++;
    try { action(); }
    catch (IpQualificationException ex) when (ex.Code == code) { return; }
    throw new InvalidOperationException("EXT10 expected refusal " + code);
}
static string GitBlob(byte[] data)
{
    var header = Encoding.ASCII.GetBytes("blob " + data.Length + "\0");
    return Convert.ToHexString(SHA1.HashData(header.Concat(data).ToArray())).ToLowerInvariant();
}
static string Sha(byte[] data) =>
    Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

Check(PulpReusableIpProfiles.All.All(p => p.FileClosure.All(f =>
    f.Sha256 is { Length: 64 })), "all production files have independent SHA-256 pins");
Check(PulpReusableIpProfiles.CommonCommit.Length == 40, "full common_cells commit pin");
Check(PulpReusableIpProfiles.AxiCommit.Length == 40, "full AXI commit pin");
Check(PulpReusableIpProfiles.Fifo.TopModule == "fifo_v3" &&
      PulpReusableIpProfiles.Fifo.Ports.Single(x => x.Name == "data_i").Width == "32", "FIFO data width");
Check(PulpReusableIpProfiles.Fifo.Temporal.ReadWriteCollision.Contains("NOT qualified"), "FIFO collision blocked");
Check(PulpReusableIpProfiles.Fifo.Parameters.Single(x => x.Name == "DEPTH").Value == "8" &&
      PulpReusableIpProfiles.Fifo.Ports.Single(x => x.Name == "usage_o").Width == "3",
      "FIFO full occupancy overflows three-bit usage_o; not an empty oracle");
Check(PulpReusableIpProfiles.Cdc.Temporal.TargetRestrictions.Contains("RDC/CDC signoff"), "CDC signoff blocked");
Check(PulpReusableIpProfiles.AxiCut.FileClosure.Any(x => x.Path == "src/spill_register_flushable.sv"), "AXI transitive spill closure");
Check(PulpReusableIpProfiles.AxiCut.Ports.Any(x => x.Name == "mst_resp_i"), "AXI handshake port");
Check(PulpReusableIpProfiles.AxiCut.Temporal.Latency.Contains("elastic"), "AXI variable latency");

// Synthetic in-memory blobs exercise the same strict closure/SHA-1 validation.
// They are NOT upstream RTL, a source download, an equivalence oracle or license approval.
var root = "fixture://upstream-ip";
var rtl = Encoding.UTF8.GetBytes("module fixture(input clk_i, input rst_ni, input [31:0] data_i, output [31:0] data_o); endmodule\n");
var license = Encoding.UTF8.GetBytes("SOLDERPAD HARDWARE LICENSE version 0.51 (synthetic test fixture)");
var dependency = Encoding.UTF8.GetBytes("module fixture_dep; endmodule\n");
var profile = new ReusableIpProfile("fixture.fifo", root,
    "0123456789abcdef0123456789abcdef01234567", "v1.2.3", "fixture", "SHL-0.51",
    Array.AsReadOnly(new[]
    {
        new ReusableIpFilePin(root, "src/fixture.sv", GitBlob(rtl), Sha(rtl)),
        new ReusableIpFilePin(root, "LICENSE", GitBlob(license), Sha(license)),
        new ReusableIpFilePin(PulpReusableIpProfiles.CommonCells, "src/dependency.sv", GitBlob(dependency), Sha(dependency))
    }),
    Array.AsReadOnly(new[]
    {
        new ReusableIpPort("data_i", "input", "32"),
        new ReusableIpPort("data_o", "output", "32")
    }),
    Array.AsReadOnly(new[] { new ReusableIpParameter("DATA_WIDTH", "32") }),
    new ReusableIpTemporalPolicy("posedge clk; async active-low reset",
        "one cycle", "push/pop valid-ready", "not proven", "no target"));
var files = new[]
{
    new OfflineIpFile(root, "src/fixture.sv", rtl),
    new OfflineIpFile(root, "LICENSE", license),
    new OfflineIpFile(PulpReusableIpProfiles.CommonCells, "src/dependency.sv", dependency)
};
var catalog = new PulpOfflineSnapshotCatalog();
var snapshot = catalog.ImportProfile(profile, files);
Check(snapshot.Source.Repository == root && snapshot.Files.Count == 3, "profile import complete");
Check(snapshot.Files.Single(x => x.Path == "src/fixture.sv").Sha256 == Sha(rtl), "per-file sha256");
Check(snapshot.SourceDigest == Sha(snapshot.CopyLocalArtifacts().SourceBytes.ToArray()), "source bundle digest");
Check(snapshot.DependencyPins.Count == 1 && snapshot.DependencyPins[0].Version == "1.39.0",
    "explicit cross-repository dep pin");
Check(catalog.ListSnapshotsAsync("fixture.fifo", CancellationToken.None)
    .GetAwaiter().GetResult().Count == 1, "catalog returns only imported source candidates");
Check(catalog.ListSnapshotsAsync("pulp.common-cells.fifo-v3", CancellationToken.None)
    .GetAwaiter().GetResult().Count == 0, "fixture not forged as PULP");
var expectation = PulpOfflineSnapshotCatalog.ExpectationFor(profile);
PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation);
checks++;
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation with { Commit = new string('f', 40) }));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation with { Release = "v9.9.9" }));
Reject(IpDiagnosticCodes.UnknownLicense, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation with { LicenseSpdx = "MIT" }));
Reject(IpDiagnosticCodes.PortMismatch, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot,
        expectation with { Ports = [new ReusableIpPort("data_i", "input", "16"), profile.Ports[1]] }));
Reject(IpDiagnosticCodes.PortMismatch, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot,
        expectation with { Parameters = [new ReusableIpParameter("DATA_WIDTH", "16")] }));
Reject(IpDiagnosticCodes.ResetMismatch, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation with
    {
        Temporal = expectation.Temporal with { ClockAndReset = "posedge clk; synchronous reset" }
    }));
Reject(IpDiagnosticCodes.TimingMismatch, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation with
    {
        Temporal = expectation.Temporal with { Latency = "two cycles" }
    }));
Reject(IpDiagnosticCodes.UnrepresentableCollision, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation with
    {
        Temporal = expectation.Temporal with { ReadWriteCollision = "write-first approved" }
    }));
Reject(IpDiagnosticCodes.UnsupportedTarget, () =>
    PulpOfflineSnapshotCatalog.RequireExactExpectation(snapshot, expectation with
    {
        Temporal = expectation.Temporal with { TargetRestrictions = "all FPGA/ASIC approved" }
    }));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    catalog.ImportProfile(profile with { Release = "v1.02.3" }, files));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    catalog.ImportProfile(profile with { Commit = "unversioned" }, files));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    catalog.ImportProfile(profile with { Ports = null! }, files));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    catalog.ImportProfile(profile with { Ports = [profile.Ports[0], profile.Ports[0]] }, files));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    catalog.ImportProfile(profile with
    {
        Ports = [profile.Ports[0] with { Direction = "input-output" }, profile.Ports[1]]
    }, files));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    catalog.ImportProfile(profile with
    {
        Parameters = [profile.Parameters[0], profile.Parameters[0]]
    }, files));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    catalog.ImportProfile(profile with
    {
        Temporal = profile.Temporal with { ClockAndReset = "" }
    }, files));
Reject(IpDiagnosticCodes.DependencyMismatch, () => catalog.ImportProfile(profile, files[..2]));
Reject(IpDiagnosticCodes.DependencyMismatch, () => catalog.ImportProfile(profile with
{
    FileClosure = profile.FileClosure.Select((p, i) =>
        i == 0 ? p with { Sha256 = null! } : p).ToArray()
}, files));
Reject(IpDiagnosticCodes.DependencyMismatch, () => catalog.ImportProfile(profile with
{
    FileClosure = profile.FileClosure.Select((p, i) =>
        i == 0 ? p with { Sha256 = new string('A', 64) } : p).ToArray()
}, files));
Reject(IpDiagnosticCodes.DependencyMismatch, () => catalog.ImportProfile(profile with
{
    FileClosure = [profile.FileClosure[0], profile.FileClosure[0], profile.FileClosure[2]]
}, files));
Reject(IpDiagnosticCodes.SourceMismatch, () => catalog.ImportProfile(profile,
    [files[0] with { Bytes = Encoding.UTF8.GetBytes("tampered") }, files[1], files[2]]));
Reject(IpDiagnosticCodes.SourceMismatch, () => catalog.ImportProfile(
    profile with { FileClosure = profile.FileClosure.Select((p, i) =>
        i == 0 ? p with { Sha256 = new string('0', 64) } : p).ToArray() }, files));
Reject(IpDiagnosticCodes.DependencyMismatch, () => catalog.ImportProfile(profile,
    [files[0], files[1], files[1]]));
Reject(IpDiagnosticCodes.DependencyMismatch, () => catalog.ImportProfile(profile,
    [files[0], files[1], files[2] with { Path = "src/unknown.sv" }]));
Reject(IpDiagnosticCodes.SourceMismatch, () => catalog.ImportProfile(profile,
    [files[0] with { Path = "../escape.sv" }, files[1], files[2]]));
Reject(IpDiagnosticCodes.UnknownProvider, () => catalog.Import("unknown", files));
Reject(IpDiagnosticCodes.DependencyMismatch, () =>
    catalog.Import(PulpReusableIpProfiles.Fifo.Id, files)); // never substitute synthetic files

// The immutable bytes remain valid after caller mutates original input.
var pristineRtl = (byte[])rtl.Clone();
rtl[0] ^= 0x1;
Check(snapshot.SourceDigest == Sha(snapshot.CopyLocalArtifacts().SourceBytes.ToArray()), "deep copied source");
var contract = new HwHardwareContract("fixture.fifo", HwModuleKind.Combinational,
    [new HwPortContract("data_i", HwPortDirection.Input, new HwBitVectorType(32)),
     new HwPortContract("data_o", HwPortDirection.Output, new HwBitVectorType(32))],
    new HwTimingContract(0, 1));
var target = new IpTargetPin("test", "test-fpga", "circt", "synthetic", new string('a', 64));
var manifest = snapshot.DraftLocalManifest(contract, target, []);
var request = new HardwareIpQuery(contract, new HwTargetDescription(
    target.Name, target.Family, target.Backend, target.Technology, target.ToolchainDigest), true);
Reject(IpDiagnosticCodes.UnknownLicense, () =>
    snapshot.AttemptLocalQualification(manifest, request, []));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    snapshot.AttemptLocalQualification(manifest with { SchemaVersion = "cwip.local/v2" }, request, []));
Reject(IpDiagnosticCodes.InvalidManifest, () =>
    snapshot.AttemptLocalQualification(manifest with { Version = "1.2.4" }, request, []));
Reject(IpDiagnosticCodes.UnknownLicense, () =>
    snapshot.AttemptLocalQualification(manifest with { LicenseSpdx = "Apache-2.0" }, request, []));
Reject(IpDiagnosticCodes.SourceMismatch, () =>
    snapshot.AttemptLocalQualification(manifest with { SourceDigest = new string('b', 64) }, request, []));
Reject(IpDiagnosticCodes.DependencyMismatch, () =>
    snapshot.AttemptLocalQualification(manifest with { Dependencies = [] }, request, []));
Check(!IpLicensePolicy.IsAllowed("SHL-0.51"), "no accidental Solderpad license approval");

// Synthetic, explicitly licensed fixture: prove that a *future* SPDX allowlist
// expansion and even a permissive injected authority cannot promote a clocked
// PULP source snapshot via a forged combinational cwip.local/v1 contract.
var mitLicense = Encoding.UTF8.GetBytes("Synthetic MIT fixture, NOT PULP source or legal approval");
var mitProfile = profile with
{
    LicenseSpdx = "MIT",
    FileClosure = profile.FileClosure.Select(p =>
        p.Path == "LICENSE" ? p with { GitBlobSha1 = GitBlob(mitLicense), Sha256 = Sha(mitLicense) } : p).ToArray()
};
var mitFiles = new[]
{
    files[0] with { Bytes = pristineRtl },
    files[1] with { Bytes = mitLicense },
    files[2]
};
var mitSnapshot = catalog.ImportProfile(mitProfile, mitFiles);
var mitManifest = mitSnapshot.DraftLocalManifest(contract, target, []);
var permissiveAuthority = new ForgedAuthority();
Reject(IpDiagnosticCodes.UnrepresentableClockEdge, () =>
    mitSnapshot.AttemptLocalQualification(mitManifest, request, [], permissiveAuthority));
Check(permissiveAuthority.Calls == 0,
    "no independent authority consulted for unrepresentable temporal semantics");
Reject(IpDiagnosticCodes.UnsupportedTarget, () =>
    mitSnapshot.AttemptLocalQualification(mitManifest,
        new HardwareIpQuery(contract, new HwTargetDescription(
            target.Name, target.Family, target.Backend, "wrong-tech", target.ToolchainDigest),
            true), [], permissiveAuthority));
Reject(IpDiagnosticCodes.SourceMismatch, () =>
    mitSnapshot.AttemptLocalQualification(mitManifest with
    {
        SourceDigest = new string('f', 64)
    }, request, [], permissiveAuthority));
Check(!mitSnapshot.Files.Any(x => x.Sha256 is null || x.Sha256.Length != 64),
    "full strong digest inventory");
Console.WriteLine($"EXT10 source/policy checks PASS: {checks}; EDA NOT RUN; provider lock BLOCKED");

sealed class ForgedAuthority : IHardwareIpEvidenceAuthority
{
    public int Calls { get; private set; }
    public bool IsVerified(HwEvidenceReference evidence, IpLocalManifest manifest,
        HwTargetDescription target)
    {
        Calls++;
        return true;
    }
}
