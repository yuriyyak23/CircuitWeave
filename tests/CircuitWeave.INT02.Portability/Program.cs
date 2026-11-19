using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

// Isolated TEMP-only synthetic v1 interchange. No Golden or Bridge runtime dependency.
static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b));
static byte[] J(object o) => JsonSerializer.SerializeToUtf8Bytes(o);
static void Require(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}
static void Refuses(Action action, string code)
{
    try { action(); }
    catch (BridgeImportRefusal ex)
    {
        Require(ex.Code == code, "Expected " + code + ", got " + ex.Code);
        return;
    }
    throw new Exception("Expected " + code + " refusal");
}

const string version = "94f59223b36659c9162620224f91349ac79fb896";
const string importSchema = "circuitweave.bridge-import/v1";
const string sidecarSchema = "hybridcpu.hardwarebridge.sidecar/v1";
const string sourceSchema = "hybridcpu.hardwarebridge.source-snapshot/v1";
var root = Path.Combine(Path.GetTempPath(), "cw-int02-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var importDir = Path.Combine(root, "moved-checkout-independent-name");
var factsDir = Path.Combine(importDir, "bridge");
Directory.CreateDirectory(factsDir);
var indexPath = Path.Combine(importDir, "input.json");
var factsPath = Path.Combine(factsDir, "facts.json");
var golden = Path.Combine(root, "GOLDEN_INPUT_READ_ONLY.txt");
File.WriteAllBytes(golden, Encoding.UTF8.GetBytes("Golden source bytes must never change\n"));
string goldenBefore = Sha(File.ReadAllBytes(golden));

try
{
    (byte[] bytes, string snapshot) MakeSidecar(string schema = sourceSchema)
    {
        var docs = new[] { new { VirtualPath = "src/Fixture.cs",
            Sha256 = new string('A', 64), Utf8Bytes = 27 } };
        var references = Array.Empty<object>();
        var roots = new[] { new { TypeName = "Fixture", MethodName = "AddWord",
            MetadataToken = (int?)null, TypeArguments = Array.Empty<string>(),
            MethodArguments = Array.Empty<string>() } };
        var body = Array.Empty<int>();
        var metadata = Array.Empty<int>();
        var preimage = new {
            Schema = schema, AssemblyName = "Fixture", LanguageHostMode = "CSharp13",
            AdmissionPolicy = "candidate-only", CompilerVersion = "11-rc",
            RoslynVersion = "illustrative", Documents = docs,
            References = references, Roots = roots,
            BodyReferenceIndices = body, MetadataReferenceIndices = metadata
        };
        string digest = Sha(J(preimage));
        var source = new {
            preimage.Schema, preimage.AssemblyName, preimage.LanguageHostMode,
            preimage.AdmissionPolicy, preimage.CompilerVersion, preimage.RoslynVersion,
            preimage.Documents, preimage.References, preimage.Roots,
            preimage.BodyReferenceIndices, preimage.MetadataReferenceIndices,
            SnapshotDigest = digest
        };
        var payload = new {
            Schema = sidecarSchema, Source = source, Facts = (object?)null,
            GoldenOracle = (object?)null
        };
        return (J(new {
            Schema = sidecarSchema, PayloadSha256 = Sha(J(payload)), Payload = payload
        }), digest);
    }

    (byte[] artifact, string snapshot) = MakeSidecar();
    File.WriteAllBytes(factsPath, artifact);
    string artifactSha = Sha(artifact);
    void Index(string path, string revision = version, string schema = importSchema,
        string? hash = null, string? digest = null)
    {
        File.WriteAllBytes(indexPath, J(new {
            schema, bridgeRevision = revision,
            artifact = new { path, sha256 = hash ?? artifactSha, schema = sidecarSchema },
            sourceSnapshotDigest = digest ?? snapshot
        }));
    }
    BridgeImportReceipt Read(CancellationToken token = default) =>
        BridgeSidecarImportV1.Read(indexPath, version, artifactSha, snapshot, token);

    Index("bridge/facts.json");
    var accepted = Read();
    Require(accepted.Status == "ImportedUnqualified" &&
        accepted.FactsStatus == "Absent" && accepted.OracleStatus == "Absent" &&
        accepted.ArtifactSha256 == artifactSha, "Actual sidecar bytes not bound");
    Console.WriteLine("PASS portable import of exact pinned sidecar bytes " + artifactSha);

    var outBefore = Console.Out;
    using var output = new StringWriter();
    try
    {
        Console.SetOut(output);
        int exit = await CircuitWeave.Cli.Program.Main([
            "bridge", "inspect", "--index", indexPath,
            "--expected-revision", version, "--expected-sha256", artifactSha,
            "--expected-snapshot", snapshot
        ]);
        Require(exit == 0, "CLI positive import exit");
    }
    finally { Console.SetOut(outBefore); }
    using (JsonDocument doc = JsonDocument.Parse(output.ToString()))
        Require(doc.RootElement.GetProperty("Status").GetString() == "ImportedUnqualified" &&
                doc.RootElement.GetProperty("independentRtlAcceptance").GetString() == "NotRun" &&
                doc.RootElement.GetProperty("physicalSignoff").GetString() == "NotRun",
                "Software-facts import must not promote evidence");
    Console.WriteLine("PASS CLI reports import only; RTL/physical NotRun");

    Index("bridge/facts.json", new string('a', 40));
    Refuses(() => Read(), "CWINT0203");
    Index("bridge/facts.json", schema: "circuitweave.bridge-import/v99");
    Refuses(() => Read(), "CWINT0205");
    Index("bridge/facts.json", hash: new string('0', 64));
    Refuses(() => Read(), "CWINT0203");
    Index("bridge/facts.json", digest: new string('0', 64));
    Refuses(() => Read(), "CWINT0203");
    Index("bridge/NOT-PRESENT.json");
    Refuses(() => Read(), "CWINT0201");
    Index("../GOLDEN_INPUT_READ_ONLY.txt");
    Refuses(() => Read(), "CWINT0206");
    Index("C:\\Users\\Yuriy\\Desktop\\HybridCPU Compilers\\facts.json");
    Refuses(() => Read(), "CWINT0206");
    Console.WriteLine("PASS bad revision/schema/hash/snapshot, missing file, traversal and Desktop path refused");

    Index("bridge/facts.json");
    File.WriteAllBytes(indexPath, Encoding.UTF8.GetBytes(
        "{\"schema\":\"circuitweave.bridge-import/v1\",\"schema\":\"circuitweave.bridge-import/v1\",\"bridgeRevision\":\"" + version + "\",\"artifact\":{\"path\":\"bridge/facts.json\",\"sha256\":\"" + artifactSha + "\",\"schema\":\"" + sidecarSchema + "\"},\"sourceSnapshotDigest\":\"" + snapshot + "\"}"));
    Refuses(() => Read(), "CWINT0205");
    Console.WriteLine("PASS duplicate JSON property refused");

    Index("bridge/facts.json");
    var bad = artifact.ToArray();
    bad[^2] = (byte)'1'; // invalid trailing JSON / digest
    File.WriteAllBytes(factsPath, bad);
    Refuses(() => Read(), "CWINT0204");
    Console.WriteLine("PASS mutated raw artifact bytes refused by independent hash");

    (byte[] unknown, string unknownSnapshot) = MakeSidecar("hybridcpu.hardwarebridge.source-snapshot/v2");
    File.WriteAllBytes(factsPath, unknown);
    artifactSha = Sha(unknown);
    snapshot = unknownSnapshot;
    Index("bridge/facts.json");
    Refuses(() => Read(), "CWINT0205");
    Console.WriteLine("PASS recomputed hash but unknown source schema rejected");

    (artifact, snapshot) = MakeSidecar();
    File.WriteAllBytes(factsPath, artifact);
    artifactSha = Sha(artifact);
    Index("bridge/facts.json");
    using (var cancel = new CancellationTokenSource())
    {
        cancel.Cancel();
        try { _ = Read(cancel.Token); throw new Exception("Cancellation accepted"); }
        catch (OperationCanceledException) { Console.WriteLine("PASS pre-cancel refusal"); }
    }

    string linked = Path.Combine(importDir, "linked.json");
    try
    {
        File.CreateSymbolicLink(linked, factsPath);
        Index("linked.json");
        Refuses(() => Read(), "CWINT0206");
        Console.WriteLine("PASS symlink import refusal");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
    {
        Console.WriteLine("NotRun symlink creation unavailable: " + ex.GetType().Name);
    }

    Require(Sha(File.ReadAllBytes(golden)) == goldenBefore, "Golden test source was changed");
    Console.WriteLine("PASS Golden test source SHA before/after: " + goldenBefore);
    Console.WriteLine("PASS CW-INT-02 read-only managed tests; native/Golden real build NotRun");
}
finally { Directory.Delete(root, recursive: true); }
