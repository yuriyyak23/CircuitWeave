using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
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

static void RefusesLowering(Action action, string code, string label)
{
    try { action(); }
    catch (CirctScalarCandidateException error) when (error.Code == code) { return; }
    throw new InvalidOperationException("Prototype lowerer accepted or misclassified " + label + ".");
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
string canonicalSha = new CanonicalHwirSerializer().ComputeSha256(design);
var prototype = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
if (!prototype.Accepted || prototype.Validated is not { Status: "CandidateOnly" })
    throw new InvalidOperationException("synthetic candidate fixture refused: " +
        string.Join("; ", prototype.Diagnostics.Select(d => d.Code + ": " + d.Message)));
var candidate = prototype.Validated!;
var candidateLowerer = new PrototypeScalarCandidateMlirLowerer();
var backendOptions = new HardwareBackendOptions("circt-cli", "", null,
    new Dictionary<string, string>());
var loweredCandidate = candidateLowerer.LowerToMlir(candidate, backendOptions);
Check(loweredCandidate.Status == "CandidateOnly" &&
      loweredCandidate.SourceRevision == "NotEstablished" &&
      loweredCandidate.CandidateDesignDigest == candidate.CandidateDesignDigest &&
      loweredCandidate.ProvenanceGaps.SequenceEqual(candidate.ProvenanceGaps),
    "typed Prototype lowering keeps CandidateOnly and provenance gaps explicit");
Check(loweredCandidate.Module.Text.Contains(
          "comb.extract %value from 0 : (i16) -> i8", StringComparison.Ordinal) &&
      loweredCandidate.Module.Text.Contains("hw.output %low_byte : i8", StringComparison.Ordinal) &&
      loweredCandidate.Module.Text.Contains("hw.module @GetLow(in %value : i16, out result : i8)", StringComparison.Ordinal),
    "GetLow Prototype lowering preserves the module ABI and exact low-bit truncation");
Check(loweredCandidate.Module.ContentDigest == Sha(Encoding.UTF8.GetBytes(loweredCandidate.Module.Text)) &&
      loweredCandidate.Module.ContentDigest != canonicalSha &&
      loweredCandidate.Module.ContentDigest != candidate.CandidateDesignDigest &&
      candidate.CandidateDesignDigest != canonicalSha &&
      !loweredCandidate.Module.Text.Contains("canonical-hwir-sha256", StringComparison.Ordinal),
    "MLIR output, canonical serialization, and CandidateDesignDigest remain distinct domains");

const string capturedCandidateDesignDigest = "2584efebd7b1bc5143b2bfdbbde2904b24bb78a65a79f0189e0c3349148391a4";
byte[] capturedCandidateBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
    "Fixtures", "8080-getlow-candidate.hwir.json"));
Check(capturedCandidateBytes.Length == 5010 &&
      Sha(capturedCandidateBytes) == "eddf7d648792c759ca676c9e0e0248a641e43280d96a0df7b84903135094d2f8",
    "fresh 8080 candidate fixture is byte-pinned to the materialized exact-run payload");
var capturedEnvelope = new PrototypeCandidatePayloadV1(
    PrototypeCandidatePayloadV1Codec.Schema,
    "CandidateOnly",
    PrototypeCandidatePayloadV1Codec.PayloadEncoding,
    capturedCandidateDesignDigest,
    Sha(capturedCandidateBytes),
    "NotEstablished",
    Convert.ToBase64String(capturedCandidateBytes));
var capturedDecoded = PrototypeCandidatePayloadV1Codec.Deserialize(
    PrototypeCandidatePayloadV1Codec.Serialize(capturedEnvelope));
HwPrototypeValidatedDesign capturedCandidate = capturedDecoded.Candidate;
Check(capturedCandidate.CandidateDesignDigest == capturedCandidateDesignDigest &&
      capturedCandidate.Status == "CandidateOnly" && capturedCandidate.ProvenanceGaps.Contains("git-commit"),
    "captured exact-run HWIR is rehydrated only as a Prototype CandidateOnly design");
HwValidationResult capturedStrictCheck = new FailClosedHardwareIrValidator()
    .Validate(capturedCandidate.Design);
Check(!capturedStrictCheck.Accepted && capturedStrictCheck.Diagnostics.Any(d => d.Code == "HWI0301"),
    "exact captured 8080 payload preserves strict HWI0301 refusal");
var capturedLowering = candidateLowerer.LowerToMlir(capturedCandidate, backendOptions);
string capturedMlir = capturedLowering.Module.Text;
Check(capturedLowering.Status == "CandidateOnly" &&
      capturedLowering.SourceRevision == "NotEstablished" &&
      capturedLowering.CandidateDesignDigest == capturedCandidateDesignDigest &&
      capturedMlir.Contains("comb.concat %n0000_zeros, %value : i16, i16", StringComparison.Ordinal) &&
      capturedMlir.Contains("%n0002 = hw.constant 255 : i32", StringComparison.Ordinal) &&
      capturedMlir.Contains("%n0003 = comb.and bin %n0000, %n0002 : i32", StringComparison.Ordinal) &&
      capturedMlir.Contains("comb.extract %n0003 from 0 : (i32) -> i8", StringComparison.Ordinal) &&
      capturedMlir.Contains("hw.output %n0004 : i8", StringComparison.Ordinal),
    "actual seven-node 8080 GetLow graph lowers by typed widths and op semantics with ABI preserved");
HwModule capturedModule = capturedCandidate.Design.Modules.Single();
HwModule orMutationModule = capturedModule with
{
    Nodes = capturedModule.Nodes.Select(node => node is HwOperationNode { Id: "n0003" } operation
        ? operation with { Opcode = "or" }
        : node).ToArray()
};
HwDesign orMutationDesign = capturedCandidate.Design with { Modules = [orMutationModule] };
HwPrototypeValidationResult orMutationValidation = new FailClosedHardwareIrValidator()
    .ValidatePrototypeCandidate(orMutationDesign);
Check(orMutationValidation.Accepted && orMutationValidation.Validated is not null,
    "unsupported-op mutation remains a semantically valid Prototype candidate before lowering");
RefusesLowering(() => candidateLowerer.LowerToMlir(orMutationValidation.Validated!, backendOptions),
    "HWC0704", "captured graph opcode mutation from and to or");

var strictCheck = new FailClosedHardwareIrValidator().Validate(design);
Check(!strictCheck.Accepted && strictCheck.Diagnostics.Any(d => d.Code == "HWI0301"),
    "Prototype lowering does not make the source-unrevisioned design strict-valid");
RefusesLowering(() => candidateLowerer.LowerToMlir(
        candidate with { CandidateDesignDigest = new string('0', 64) }, backendOptions),
    "HWC0701", "candidate-digest mutation");
RefusesLowering(() => candidateLowerer.LowerToMlir(
        candidate with { Status = "Admitted" }, backendOptions),
    "HWC0701", "status promotion");
var invalidDesign = design with
{
    Modules = [module with
    {
        Nodes = [new HwOperationNode("low_byte", "xor", ["value", "value"], u8),
            new HwOutputDriveNode("out", "result", "low_byte")]
    }]
};
RefusesLowering(() => candidateLowerer.LowerToMlir(
        candidate with { Design = invalidDesign }, backendOptions),
    "HWC0701", "semantically invalid mutation");
var wideOutput = new HwPortContract("result", HwPortDirection.Output, new HwBitVectorType(32));
var unsupportedDesign = design with
{
    Modules = [module with
    {
        Ports = [ports[0], wideOutput],
        Contract = module.Contract! with { Ports = [ports[0], wideOutput] },
        Nodes = [new HwOperationNode("wide", "sext", ["value"], new HwBitVectorType(32)),
            new HwOutputDriveNode("out", "result", "wide")]
    }]
};
var unsupportedValidation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(unsupportedDesign);
Check(!unsupportedValidation.Accepted && unsupportedValidation.Diagnostics.Any(d => d.Code == "HWI0302"),
    "prototype validator deliberately rejects unsupported sext semantics before lowering");
RefusesLowering(() => candidateLowerer.LowerToMlir(
        candidate with { Design = unsupportedDesign }, backendOptions),
    "HWC0701", "unsupported sext opcode");
var payload = PrototypeCandidatePayloadV1Codec.Create(candidate);
byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(payload);
byte[] hwirBytes = Convert.FromBase64String(payload.PayloadBase64);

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
Mutate("missing requested mode", n => n.AsObject().Remove("requestedMode"));
Mutate("missing effective mode", n => n.AsObject().Remove("effectiveMode"));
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
Refuses(positiveBytes, expected with { ProducerSha256 = "not-a-sha256" }, "malformed external producer SHA-256 pin");
Console.WriteLine("Proposed Prototype project-bundle reader and typed scalar MLIR lowerer PASS; shared fixture byte identity, synthetic and exact captured 8080 seven-node GetLow semantics, distinct digest domains, strict refusal, unsupported-op refusal, CandidateOnly/RTL NotRun, and 23 bundle promotion/pin refusals verified.");
