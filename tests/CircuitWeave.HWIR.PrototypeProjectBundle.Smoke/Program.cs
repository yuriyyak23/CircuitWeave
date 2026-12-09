using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static void Refuses(byte[] bytes, PrototypeCandidateProjectBundleExpectedPinsV1 expected, string label)
{
    try
    {
        _ = PrototypeCandidateProjectBundleReaderV1.Read(bytes, expected);
    }
    catch (HwCanonicalException)
    {
        return;
    }
    throw new InvalidOperationException("Reader accepted " + label + ".");
}

var sourceBytes = Encoding.UTF8.GetBytes("namespace Fixture; public static class Utils { public static byte GetLow(ushort value) => (byte)value; }");
string sourcePath = "src/Utils.cs";
string sourceSha = Sha(sourceBytes);
string symbolSha = new string('b', 64);
var expected = new PrototypeCandidateProjectBundleExpectedPinsV1(
    "fixture-run-001", new string('1', 64), new string('2', 64), new string('3', 64),
    "fixture-producer", new string('4', 64), sourcePath, sourceSha,
    "Fixture.Utils", "GetLow(System.UInt16):System.Byte", symbolSha);

var u8 = new HwBitVectorType(8);
var u16 = new HwBitVectorType(16);
var ports = new[]
{
    new HwPortContract("value", HwPortDirection.Input, u16),
    new HwPortContract("result", HwPortDirection.Output, u8)
};
var origin = new HwSourceOrigin("fixture.invalid/research-only", "NotEstablished", sourcePath,
    "Fixture", "Utils", "GetLow", sourceSha, HwSourceRole.Primary);
var module = new HwModule("get_low", "GetLow", ports,
    [new HwOperationNode("low_byte", "trunc", ["value"], u8),
     new HwOutputDriveNode("out", "result", "low_byte")], [],
    new HwHardwareContract("fixture.get-low", HwModuleKind.Combinational, ports,
        new HwTimingContract(0, 1), Overflow: HwOverflowMode.Wrap), origin);
var design = new HwDesign("hwir/v0.1", "get_low", [module],
    new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt"), []);
var prototype = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
if (!prototype.Accepted || prototype.Validated is not { Status: "CandidateOnly" })
    throw new InvalidOperationException("synthetic candidate fixture refused: " +
        string.Join("; ", prototype.Diagnostics.Select(d => d.Code + ": " + d.Message)));
var candidate = prototype.Validated!;
var payload = PrototypeCandidatePayloadV1Codec.Create(candidate);
byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(payload);
byte[] hwirBytes = Convert.FromBase64String(payload.PayloadBase64);
string canonicalSha = new CanonicalHwirSerializer().ComputeSha256(design);

byte[] MakeBundle(JsonNode? mutation = null)
{
    var bundle = new
    {
        schema = PrototypeCandidateProjectBundleReaderV1.Schema,
        qualification = "CandidateOnly",
        requestedMode = "Prototype",
        effectiveMode = "Prototype",
        run = new
        {
            runId = expected.RunId,
            requestSha256 = expected.RequestSha256,
            cscCaptureSha256 = expected.CscCaptureSha256,
            candidateHandoffSha256 = expected.CandidateHandoffSha256,
            producerId = expected.ProducerId,
            producerSha256 = expected.ProducerSha256
        },
        sourceRevision = "NotEstablished",
        sourceInventory = new
        {
            files = new[] { new { path = sourcePath, byteLength = sourceBytes.Length, sha256 = sourceSha, contentBase64 = Convert.ToBase64String(sourceBytes) } }
        },
        selectedDeclaration = new
        {
            sourcePath,
            sourceSha256 = sourceSha,
            declaringType = expected.DeclaringType,
            methodSignature = expected.MethodSignature,
            symbolSha256 = expected.SelectedSymbolSha256,
            rootModule = design.TopModule
        },
        designSet = new
        {
            topModule = design.TopModule,
            innerHwirBase64 = Convert.ToBase64String(hwirBytes),
            rawHwirSha256 = Sha(hwirBytes),
            canonicalHwirSha256 = canonicalSha,
            candidateDesignDigest = candidate.CandidateDesignDigest,
            candidatePayloadBase64 = Convert.ToBase64String(payloadBytes)
        },
        rtl = new { status = "NotRun", files = Array.Empty<object>() },
        sourceToRtl = "Unmapped"
    };
    JsonNode root = JsonSerializer.SerializeToNode(bundle,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
    if (mutation is not null) root = mutation;
    return JsonSerializer.SerializeToUtf8Bytes(root);
}

byte[] expectedFixtureBytes = MakeBundle();
byte[] positiveBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
    "Fixtures", "synthetic-candidate.json"));
Check(positiveBytes.AsSpan().SequenceEqual(expectedFixtureBytes),
    "shared synthetic fixture bytes match the deterministic expected bundle exactly");
var result = PrototypeCandidateProjectBundleReaderV1.Read(positiveBytes, expected);
Check(result.RunId == expected.RunId && result.RequestSha256 == expected.RequestSha256 &&
      result.CscCaptureSha256 == expected.CscCaptureSha256 && result.CandidateHandoffSha256 == expected.CandidateHandoffSha256,
    "exact externally pinned run/request/capture/handoff identity is preserved");
Check(result.Candidate.Status == "CandidateOnly" && result.Candidate.Design.TopModule == "get_low" &&
      result.RawHwirSha256 == Sha(hwirBytes) && result.CanonicalHwirSha256 == canonicalSha &&
      result.Candidate.CandidateDesignDigest == candidate.CandidateDesignDigest,
    "exact CandidateOnly design bytes and distinct digest domains revalidate");
Check(result.Sources.Count == 1 && result.Sources[0].Path == sourcePath &&
      result.Sources[0].Bytes.AsSpan().SequenceEqual(sourceBytes) &&
      result.RtlStatus == "NotRun" && result.RtlFiles.Count == 0 &&
      result.SourceRevision == "NotEstablished" && result.SourceToRtl == "Unmapped",
    "source inventory is byte-pinned and all unsupported/promotion stages remain explicit");

void Mutate(string label, Action<JsonNode> edit)
{
    JsonNode root = JsonNode.Parse(positiveBytes)!;
    edit(root);
    Refuses(JsonSerializer.SerializeToUtf8Bytes(root), expected, label);
}

Mutate("unknown schema version", n => n["schema"] = "circuitweave.hwir-prototype-project-bundle/v2");
Mutate("unrequested mode", n => n["requestedMode"] = "Engineering");
Mutate("effective-mode mismatch", n => n["effectiveMode"] = "Engineering");
Mutate("qualification promotion", n => n["qualification"] = "Qualified");
Mutate("source-revision promotion", n => n["sourceRevision"] = "fee1c8b05cc67a148871bb7a6b705ea18ee53c39");
Mutate("mapped source-to-RTL promotion", n => n["sourceToRtl"] = "Mapped");
Mutate("RTL stage promotion", n => n["rtl"]!["status"] = "Emitted");
Mutate("unbound RTL artifact", n => n["rtl"]!["files"] = new JsonArray(new JsonObject { ["path"] = "rtl/top.sv" }));
Mutate("unsafe source path", n => n["sourceInventory"]!["files"]![0]!["path"] = "../Utils.cs");
Mutate("source byte mutation", n => n["sourceInventory"]!["files"]![0]!["contentBase64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("changed")));
Mutate("selected root mismatch", n => n["selectedDeclaration"]!["rootModule"] = "other");
Mutate("top mismatch", n => n["designSet"]!["topModule"] = "other");
Mutate("raw digest mutation", n => n["designSet"]!["rawHwirSha256"] = new string('0', 64));
Mutate("canonical digest mutation", n => n["designSet"]!["canonicalHwirSha256"] = new string('0', 64));
Mutate("candidate digest mutation", n => n["designSet"]!["candidateDesignDigest"] = new string('0', 64));
Mutate("request pin mutation", n => n["run"]!["requestSha256"] = new string('0', 64));
Mutate("producer pin mutation", n => n["run"]!["producerSha256"] = new string('0', 64));
Mutate("unknown field", n => n["unreviewed"] = true);

Refuses(positiveBytes, expected with { RunId = "other-run" }, "caller run pin mismatch");
Refuses(positiveBytes, expected with { SelectedSymbolSha256 = new string('9', 64) }, "caller owned-symbol pin mismatch");
Console.WriteLine("Proposed Prototype project-bundle reader PASS; shared fixture byte identity, CandidateOnly/RTL NotRun, and 20 promotion/pin refusals verified.");
