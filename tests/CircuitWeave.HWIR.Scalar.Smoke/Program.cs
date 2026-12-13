using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;
using System.Numerics;
using System.Text.Json.Nodes;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static void VerifyResearchSourceOriginFixture()
{
    const string fixture = "Fixtures/source-origin-research-v1";
    string root = Path.Combine(AppContext.BaseDirectory, fixture);
    var pins = new ResearchSourceOriginPinsV1(
        SidecarSha256: "bcdf7071dc07f24740f374186bad5e37c2f96ba246843ea8a22842a486ca9358",
        RunManifestSha256: "1a8ef74e88df86f72a1041e030461565817c7e049e4e2bd9826c646c43d88900",
        CscInputCaptureSha256: "8f9f6825974e52d8ff97bd48fe814b2b9e4e62f7bfcdcbbb9c672b56db1d9339",
        ProjectSha256: "88ca3e5ac5d4b53b55305e3d1a368e32b5a0f55a0aa42be834419351470b31e6",
        SourceSha256: "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6",
        AssemblySha256: "1df944dfb698545546d3bf9cb045c38aafec7c32c593d1080adf03765d553389",
        RunId: "20261207T235833626Z-a5ef955651824a65a1272615f7dfa3eb",
        SourceRelativePath: "emu8080.Core/Utils.cs",
        DeclaringType: "emu8080.Core.Utils",
        MethodName: "GetLow",
        ParameterType: "System.UInt16",
        ReturnType: "System.Byte");
    ResearchSourceOriginEvidenceV1 evidence = ResearchSourceOriginEvidenceVerifierV1.Verify(
        Path.Combine(root, "sidecar.json"), Path.Combine(root, "run-manifest.json"),
        Path.Combine(root, "csc-inputs/csc-input-capture.json"), Path.Combine(root, "captured-project/emu8080.Core.csproj"),
        Path.Combine(root, "csc-inputs"), Path.Combine(root, "emu8080.Core.dll"), pins);
    Check(evidence.Status == "ResearchOnly" && evidence.SourceRevision == "NotEstablished" &&
          evidence.MethodSignature == "GetLow(System.UInt16):System.Byte" &&
          evidence.Disposition == "DoNotPromoteSourceRevisionOrCandidateOnly",
        "pinned real 8080 source-origin evidence remains research-only and identifies the exact owned symbol");

    ExpectRefusal("source SHA mutation", pins with { SourceSha256 = new string('0', 64) });
    ExpectRefusal("assembly overload mismatch", pins with { ParameterType = "System.Int32" });
    ExpectRefusal("source path traversal", pins with { SourceRelativePath = "../Utils.cs" });
    Console.WriteLine("Pinned 8080 source-origin fixture PASS; byte, symbol, and traversal mutations refused.");

    void ExpectRefusal(string label, ResearchSourceOriginPinsV1 altered)
    {
        try
        {
            _ = ResearchSourceOriginEvidenceVerifierV1.Verify(
                Path.Combine(root, "sidecar.json"), Path.Combine(root, "run-manifest.json"),
                Path.Combine(root, "csc-inputs/csc-input-capture.json"), Path.Combine(root, "captured-project/emu8080.Core.csproj"),
                Path.Combine(root, "csc-inputs"), Path.Combine(root, "emu8080.Core.dll"), altered);
        }
        catch (HwCanonicalException e) when (e.Code == "HWI0424") { return; }
        throw new Exception($"Research source-origin verifier accepted {label}.");
    }
}

VerifyResearchSourceOriginFixture();
var u64 = new HwBitVectorType(64);
var u32 = new HwBitVectorType(32);
var s32 = new HwBitVectorType(32, HwSignedness.Signed);
var s64 = new HwBitVectorType(64, HwSignedness.Signed);
var ports = new[]
{
    new HwPortContract("lhs", HwPortDirection.Input, u64),
    new HwPortContract("rhs", HwPortDirection.Input, u64),
    new HwPortContract("result", HwPortDirection.Output, u64)
};
var origin = new HwSourceOrigin("github.com/yuriyyak23/HybridCPU-v2",
    "6946ccab9d888f7dae0a4d8e18480f436138acd9",
    "HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs",
    "Golden", "ScalarAluOps", "AddWord", new string('a', 64), HwSourceRole.Primary);
var nodes = new HwNode[]
{
    new HwOperationNode("l32", "trunc", ["lhs"], u32),
    new HwOperationNode("r32", "trunc", ["rhs"], u32),
    new HwOperationNode("sum", "add", ["l32","r32"], u32),
    new HwOperationNode("signed32", "bitcast", ["sum"], s32),
    new HwOperationNode("wideSigned", "sext", ["signed32"], s64),
    new HwOperationNode("wideUnsigned", "bitcast", ["wideSigned"], u64),
    new HwOutputDriveNode("out_driver", "result", "wideUnsigned")
};
var contract = new HwHardwareContract("scalar.addword", HwModuleKind.Combinational,
    ports, new HwTimingContract(0,1), Overflow: HwOverflowMode.Wrap);
var module = new HwModule("alu", "alu", ports, nodes, [], contract, origin);
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt");
var design = new HwDesign("hwir/v0.1", "alu", [module], toolchain, []);
var validator = new ScalarCombinationalHardwareIrValidator();
var sourceOriginFixture = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "8080-source-origin-partial-v1.json"));
var sourceOrigin = PartialSourceOriginBindingV1Reader.Read(sourceOriginFixture);
Check(sourceOrigin.Status == "PartialSourceOriginVerified" && sourceOrigin.Scope == "SourceTextOnly" &&
    sourceOrigin.SourceRows.Count == 7 && sourceOrigin.SourceRevision == "NotEstablished" && !sourceOrigin.SdkClosureComplete,
    "8080 source-origin reader retains source-only scope and overlay/compiler gaps");
void SourceOriginRefuses(byte[] bytes, string label)
{
    try { _ = PartialSourceOriginBindingV1Reader.Read(bytes); throw new Exception("source-origin reader accepted " + label); }
    catch (HwCanonicalException e) when (e.Code == "HWI0423") { }
}
var sourceOriginNode = JsonNode.Parse(sourceOriginFixture)!;
sourceOriginNode["compilationIdentity"]!["sdkClosureComplete"] = true;
SourceOriginRefuses(System.Text.Encoding.UTF8.GetBytes(sourceOriginNode.ToJsonString()), "promoted SDK closure mutation");
sourceOriginNode = JsonNode.Parse(sourceOriginFixture)!;
sourceOriginNode["bindings"]!["sourceRows"]![0]!["targetMatchesCapture"] = false;
SourceOriginRefuses(System.Text.Encoding.UTF8.GetBytes(sourceOriginNode.ToJsonString()), "source-byte linkage mutation");
sourceOriginNode = JsonNode.Parse(sourceOriginFixture)!;
sourceOriginNode["bindings"]!["sourceRows"]![0]!["path"] = "../escape.cs";
SourceOriginRefuses(System.Text.Encoding.UTF8.GetBytes(sourceOriginNode.ToJsonString()), "path traversal mutation");
var actual = validator.Validate(design);
Check(actual.Accepted && actual.Validated is not null &&
      actual.Validated.CanonicalDigest.Length == 64, "canonical scalar candidate accepted");
Check(actual.Validated!.CanonicalDigest == validator.Validate(design).Validated!.CanonicalDigest,
    "deterministic replay");
var prototype = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(
    design with { Modules = [module with { Origin = origin with { Commit = "NotEstablished" } }] });
if (!prototype.Accepted || prototype.Validated is not { Status: "CandidateOnly" } candidate)
    throw new Exception("prototype candidate keeps unestablished revision explicit");
var envelope = PrototypeCandidateEnvelopeV1Codec.Create(candidate,
    new string('b', 64), new string('c', 64), "CircuitWeave.Core/Prototype");
var envelopeBytes = PrototypeCandidateEnvelopeV1Codec.Serialize(envelope);
var envelopeRoundTrip = PrototypeCandidateEnvelopeV1Codec.Deserialize(envelopeBytes);
Check(envelopeRoundTrip == envelope && envelopeRoundTrip.CanonicalHwirStatus == "NotRun" &&
      envelopeRoundTrip.SourceRevision == "NotEstablished",
    "versioned provenance envelope round-trips without claiming canonical HWIR");
var candidatePayload = PrototypeCandidatePayloadV1Codec.Create(candidate);
byte[] candidateArtifactBytes = PrototypeCandidatePayloadV1Codec.Serialize(candidatePayload);
var candidateRoundTrip = PrototypeCandidatePayloadV1Codec.Deserialize(candidateArtifactBytes);
Check(candidateRoundTrip.Artifact == candidatePayload &&
      candidateRoundTrip.Candidate.CandidateDesignDigest == candidate.CandidateDesignDigest &&
      candidateRoundTrip.Candidate.Status == "CandidateOnly" &&
      candidatePayload.Schema == "circuitweave.hwir-prototype-payload/v1" &&
      candidatePayload.PayloadEncoding == "hwir-v0.1-candidate-json/base64" &&
      candidatePayload.SourceRevision == "NotEstablished",
    "versioned candidate payload preserves exact deterministic bytes and revalidates semantic digest");
var strictCandidate = new FailClosedHardwareIrValidator().Validate(candidateRoundTrip.Candidate.Design);
Check(!strictCandidate.Accepted && strictCandidate.Validated is null &&
      strictCandidate.Diagnostics.Any(d => d.Code == "HWI0301"),
    "prototype payload cannot bypass strict v0.1 provenance validation");
try
{
    _ = new CanonicalHwirSerializer().Deserialize(candidateArtifactBytes);
    throw new Exception("prototype envelope was accepted as strict canonical HWIR");
}
catch (HwCanonicalException e) when (e.Code == "HWI0400") { }
try
{
    _ = PrototypeCandidatePayloadV1Codec.Deserialize(candidateArtifactBytes
        .AsSpan(0, candidateArtifactBytes.Length - 1).ToArray());
    throw new Exception("truncated prototype artifact was accepted");
}
catch (HwCanonicalException e) when (e.Code == "HWI0412") { }
byte[] selectedSource = "public static byte GetLow(ushort value) => (byte)value;"u8.ToArray();
var binding = PrototypeCandidateBindingV2Codec.Create(candidate,
    new string('b', 64), new string('c', 64), "CircuitWeave.Core/Prototype",
    "emu8080.Core/Utils.cs", "emu8080.Core.Utils",
    "GetLow(System.UInt16):System.Byte", selectedSource);
var bindingBytes = PrototypeCandidateBindingV2Codec.Serialize(binding);
Check(PrototypeCandidateBindingV2Codec.Deserialize(bindingBytes) == binding &&
      binding.SourceFileSha256 == Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(selectedSource)) &&
      binding.SelectedSymbolSha256.Length == 64 && binding.CanonicalHwirStatus == "NotRun",
    "v2 binding joins candidate, exact source bytes, owned symbol identity, and run hashes while remaining CandidateOnly");
var handoff = PrototypeCandidateHandoffV2Codec.Create(candidate, binding);
byte[] handoffBytes = PrototypeCandidateHandoffV2Codec.Serialize(handoff);
var handoffRoundTrip = PrototypeCandidateHandoffV2Codec.Deserialize(handoffBytes);
Check(handoffRoundTrip.Handoff == handoff &&
      handoffRoundTrip.Candidate.CandidateDesignDigest == binding.CandidateDesignDigest &&
      handoffRoundTrip.Binding == binding && handoffRoundTrip.Binding.CanonicalHwirStatus == "NotRun",
    "v2 handoff atomically binds semantic CandidateOnly bytes to exact source and Roslyn identity");
byte[] retainedCoreStudioVector = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
    "Fixtures", "core-run-20261206-candidate-handoff-v2.json"));
Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(retainedCoreStudioVector)) ==
      "5b31455abe3dda477c349851c33dc9fec56f6d682a59596988ebaadcb00f5033",
    "retained cross-repository vector hash is unchanged");
var retainedVectorResult = PrototypeCandidateHandoffV2Codec.Deserialize(retainedCoreStudioVector);
Check(PrototypeCandidateHandoffV2Codec.Serialize(retainedVectorResult.Handoff)
        .AsSpan().SequenceEqual(retainedCoreStudioVector) &&
      retainedVectorResult.Candidate.Status == "CandidateOnly" &&
      retainedVectorResult.Binding.CanonicalHwirStatus == "NotRun" &&
      retainedVectorResult.Binding.SourceRevision == "NotEstablished",
    "retained Core handoff vector round-trips byte-for-byte without status promotion");
var retainedStrictValidation = new FailClosedHardwareIrValidator().Validate(retainedVectorResult.Candidate.Design);
Check(!retainedStrictValidation.Accepted && retainedStrictValidation.Validated is null &&
      retainedStrictValidation.Diagnostics.Any(d => d.Code == "HWI0301"),
    "fresh 8080 GetLow candidate remains refused by strict canonical validation while source commit is NotEstablished");
Check(retainedVectorResult.Binding.SourcePath == "emu8080.Core/Utils.cs" &&
      retainedVectorResult.Binding.DeclaringType == "emu8080.Core.Utils" &&
      retainedVectorResult.Binding.MethodSignature == "GetLow(System.UInt16):System.Byte" &&
      retainedVectorResult.Binding.SourceFileSha256 == "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6",
    "retained candidate is bound to the exact selected 8080 method and captured source bytes");
var retainedModule = retainedVectorResult.Candidate.Design.Modules.Single();
for (int input = 0; input <= ushort.MaxValue; input++)
{
    BigInteger actualByte = EvaluateCandidate(retainedModule, (ushort)input);
    byte referenceByte = unchecked((byte)((ushort)input & 0xff));
    Check(actualByte == referenceByte, $"Captured GetLow HWIR/reference mismatch at 0x{input:X4}.");
}
var mutatedModule = retainedModule with
{
    Nodes = retainedModule.Nodes.Select(n => n is HwOperationNode { Id: "n0003" } op
        ? op with { Opcode = "or" }
        : n).ToArray()
};
bool mutationCaught = Enumerable.Range(0, ushort.MaxValue + 1)
    .Any(input => EvaluateCandidate(mutatedModule, (ushort)input) !=
        unchecked((byte)((ushort)input & 0xff)));
Check(mutationCaught, "full-domain GetLow oracle catches an AND-to-OR mutation");
Console.WriteLine("Captured GetLow CandidateOnly HWIR matches all 65,536 UInt16 inputs and rejects an AND-to-OR mutation.");

// SyntheticOnly structural capability fixture: an 8-bit add with carry-in drives
// separate result and carry outputs. This is not source-bound 8080 evidence.
var u8alu = new HwBitVectorType(8);
var u9alu = new HwBitVectorType(9);
var u1alu = new HwBitVectorType(1);
var aluPorts = new[]
{
    new HwPortContract("a", HwPortDirection.Input, u8alu),
    new HwPortContract("b", HwPortDirection.Input, u8alu),
    new HwPortContract("carry_in", HwPortDirection.Input, u1alu),
    new HwPortContract("result", HwPortDirection.Output, u8alu),
    new HwPortContract("carry", HwPortDirection.Output, u1alu)
};
var syntheticOrigin = new HwSourceOrigin("synthetic-only", new string('1', 40),
    "fixtures/synthetic/AluAddWithCarry.cs", "SyntheticOnly", "AluFixture", "AddWithCarry",
    new string('2', 64), HwSourceRole.Primary);
var aluNodes = new HwNode[]
{
    new HwOperationNode("a9", "zext", ["a"], u9alu),
    new HwOperationNode("b9", "zext", ["b"], u9alu),
    new HwOperationNode("ci9", "zext", ["carry_in"], u9alu),
    new HwOperationNode("ab_sum", "add", ["a9", "b9"], u9alu),
    new HwOperationNode("sum9", "add", ["ab_sum", "ci9"], u9alu),
    new HwOperationNode("result8", "trunc", ["sum9"], u8alu),
    new HwOperationNode("result9", "zext", ["result8"], u9alu),
    new HwOperationNode("discarded_high", "sub", ["sum9", "result9"], u9alu),
    new HwConstantNode("zero9", u9alu, "000000000"),
    new HwOperationNode("no_carry", "eq", ["discarded_high", "zero9"], u1alu),
    new HwOperationNode("carry_out", "not", ["no_carry"], u1alu),
    new HwOutputDriveNode("result_drive", "result", "result8"),
    new HwOutputDriveNode("carry_drive", "carry", "carry_out")
};
var aluContract = new HwHardwareContract("synthetic.alu.add-with-carry",
    HwModuleKind.Combinational, aluPorts, new HwTimingContract(0, 1), Overflow: HwOverflowMode.Wrap);
var aluModule = new HwModule("synthetic_alu", "synthetic_alu", aluPorts, aluNodes, [], aluContract, syntheticOrigin);
var aluToolchain = toolchain with { SdkVersion = "11.0.101" };
var aluDesign = new HwDesign("hwir/v0.1", aluModule.Id, [aluModule], aluToolchain, []);
var aluValidation = new FailClosedHardwareIrValidator().Validate(aluDesign);
Check(aluValidation.Accepted && aluValidation.Validated is not null,
    $"multi-output synthetic ALU HWIR accepted: {string.Join(", ", aluValidation.Diagnostics.Select(d => d.Code))}");
var canonical = new CanonicalHwirSerializer();
byte[] aluCanonicalBytes = canonical.Serialize(aluValidation.Validated!);
if (args.Length > 0) File.WriteAllBytes(args[0], aluCanonicalBytes);
HwDesign aluRoundTrip = canonical.Deserialize(aluCanonicalBytes);
var aluRoundTripValidation = new FailClosedHardwareIrValidator().Validate(aluRoundTrip);
Check(aluRoundTripValidation.Accepted && aluRoundTripValidation.Validated is not null &&
      canonical.Serialize(aluRoundTripValidation.Validated).AsSpan().SequenceEqual(aluCanonicalBytes),
    "multi-output synthetic ALU canonical HWIR v0.1 round-trips and revalidates byte-identically");

for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
for (int carryIn = 0; carryIn <= 1; carryIn++)
{
    IReadOnlyDictionary<string, BigInteger> actualOutputs = EvaluateMultiOutput(aluModule, a, b, carryIn);
    int total = a + b + carryIn;
    Check(actualOutputs["result"] == (total & byte.MaxValue) &&
          actualOutputs["carry"] == (total > byte.MaxValue ? BigInteger.One : BigInteger.Zero),
        $"synthetic ALU multi-output oracle mismatch at a={a}, b={b}, carry={carryIn}");
}
string aluCanonicalSha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(aluCanonicalBytes));
Console.WriteLine($"SyntheticOnly multi-output 8-bit add/carry HWIR matches 131,072 independent vectors; canonical bytes round-trip; bytes={aluCanonicalBytes.Length}; rawSha256={aluCanonicalSha256}; validatorDigest={aluValidation.Validated.CanonicalDigest}; sdkIdentity={aluToolchain.SdkVersion}.");

var missingAluOutput = aluModule with
{
    Nodes = aluNodes.Where(node => node is not HwOutputDriveNode { OutputPort: "carry" }).ToArray()
};
Refuses(aluDesign with { Modules = [missingAluOutput] }, "HWI0206");
var duplicateAluOutput = aluModule with
{
    Nodes = [..aluNodes, new HwOutputDriveNode("carry_drive_duplicate", "carry", "carry_out")]
};
Refuses(aluDesign with { Modules = [duplicateAluOutput] }, "HWI0206");
var wrongAluOutput = aluModule with
{
    Nodes = aluNodes.Select(node => node is HwOutputDriveNode { OutputPort: "carry" } drive
        ? drive with { Value = "result8" }
        : node).ToArray()
};
Refuses(aluDesign with { Modules = [wrongAluOutput] }, "HWI0206");
var invertedCarryAlu = aluModule with
{
    Nodes = aluNodes.Select(node => node is HwOutputDriveNode { OutputPort: "carry" } drive
        ? drive with { Value = "no_carry" }
        : node).ToArray()
};
Check(validator.Validate(aluDesign with { Modules = [invertedCarryAlu] }).Accepted &&
      Enumerable.Range(0, 256).SelectMany(a => Enumerable.Range(0, 256)
          .SelectMany(b => Enumerable.Range(0, 2).Select(c => (a, b, c))))
          .Any(vector => EvaluateMultiOutput(invertedCarryAlu, vector.a, vector.b, vector.c)["carry"] !=
              ((vector.a + vector.b + vector.c) > byte.MaxValue ? BigInteger.One : BigInteger.Zero)),
    "independent ALU oracle detects a valid but semantically inverted carry-output mapping");
try
{
    _ = PrototypeCandidateHandoffV2Codec.Create(candidate,
        binding with { CandidateDesignDigest = new string('d', 64) });
    throw new Exception("candidate handoff accepted a binding for another candidate digest");
}
catch (HwCanonicalException e) when (e.Code == "HWI0413") { }
try
{
    _ = PrototypeCandidateHandoffV2Codec.Deserialize(handoffBytes
        .AsSpan(0, handoffBytes.Length - 1).ToArray());
    throw new Exception("truncated candidate handoff was accepted");
}
catch (HwCanonicalException e) when (e.Code == "HWI0413") { }
try
{
    PrototypeCandidateBindingV2Codec.Serialize(binding with { MethodSignature = "GetHigh(System.UInt16):System.Byte" });
    throw new Exception("prototype binding allowed changing the selected method without recomputing its digest");
}
catch (HwCanonicalException e) when (e.Code == "HWI0411") { }
try
{
    PrototypeCandidateEnvelopeV1Codec.Serialize(envelope with { CanonicalHwirStatus = "Passed" });
    throw new Exception("prototype envelope promoted canonical HWIR status");
}
catch (HwCanonicalException e) when (e.Code == "HWI0410") { }
void Refuses(HwDesign candidate, string expected)
{
    var result = validator.Validate(candidate);
    Check(!result.Accepted && result.Validated is null &&
        result.Diagnostics.Any(d => d.Code == expected),
        $"Expected {expected}, got {string.Join(", ", result.Diagnostics.Select(d => d.Code))}");
}

static BigInteger EvaluateCandidate(HwModule module, ushort input)
{
    var inputPort = module.Ports.Single(p => p.Name == "value" && p.Direction == HwPortDirection.Input);
    var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
    {
        [inputPort.Name] = new(inputPort.Type, new BigInteger(input))
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, new HwScalarValue(constant.Type,
                    new BigInteger(Convert.ToUInt64(constant.BitPattern, 2))));
                break;
            case HwOperationNode operation:
                HwScalarValue[] operands = operation.Operands.Select(id => values[id]).ToArray();
                values.Add(operation.Id, HwScalarReferenceEvaluator.Evaluate(operation, operands));
                break;
        }
    }
    var drive = module.Nodes.OfType<HwOutputDriveNode>().Single(d => d.OutputPort == "result");
    return values[drive.Value].Bits;
}

static IReadOnlyDictionary<string, BigInteger> EvaluateMultiOutput(HwModule module, int a, int b, int carryIn)
{
    var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
    {
        ["a"] = new(module.Ports.Single(p => p.Name == "a").Type, a),
        ["b"] = new(module.Ports.Single(p => p.Name == "b").Type, b),
        ["carry_in"] = new(module.Ports.Single(p => p.Name == "carry_in").Type, carryIn)
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, new HwScalarValue(constant.Type,
                    new BigInteger(Convert.ToUInt64(constant.BitPattern, 2))));
                break;
            case HwOperationNode operation:
                HwScalarValue[] operands = operation.Operands.Select(id => values[id]).ToArray();
                HwScalarValue result = operation.Opcode switch
                {
                    "eq" => new HwScalarValue(operation.ResultType,
                        operands[0].Bits == operands[1].Bits ? BigInteger.One : BigInteger.Zero),
                    "not" => new HwScalarValue(operation.ResultType,
                        (~operands[0].Bits) & ((BigInteger.One << operation.ResultType.Width) - BigInteger.One)),
                    _ => HwScalarReferenceEvaluator.Evaluate(operation, operands)
                };
                values.Add(operation.Id, result);
                break;
        }
    }
    return module.Nodes.OfType<HwOutputDriveNode>().ToDictionary(
        drive => drive.OutputPort, drive => values[drive.Value].Bits, StringComparer.Ordinal);
}
HwDesign With(HwModule modified) => design with { Modules = [modified] };
Refuses(With(module with { Origin = null }), "HWI0201");
var locatedNodes = nodes.Select(n => n is HwOperationNode op
    ? op with { Origin = origin with { Line = 25, Column = 12 } }
    : n).ToArray();
Check(validator.Validate(With(module with { Nodes = locatedNodes })).Accepted,
    "exact primary origin may carry operation coordinates");
Refuses(With(module with { Nodes = nodes.Select(n => n is HwOperationNode op && op.Id == "sum"
    ? op with { Origin = origin with { IdentityDigest = new string('b', 63), Line = 25, Column = 12 } }
    : n).ToArray() }), "HWI0201");
Refuses(With(module with { Nodes = nodes.Select(n => n is HwOperationNode op && op.Id == "sum"
    ? op with { Origin = origin with { Commit = new string('b', 40), Line = 25, Column = 12 } }
    : n).ToArray() }), "HWI0201");
Refuses(With(module with { Nodes = nodes.Select(n => n is HwOperationNode op && op.Id == "sum"
    ? op with { Origin = origin with { Line = 25, Column = null } }
    : n).ToArray() }), "HWI0201");
Refuses(With(module with { Contract = null }), "HWI0203");
Refuses(With(module with { Nodes = nodes.Where(n => n is not HwOutputDriveNode).ToArray() }), "HWI0206");
Refuses(With(module with { Nodes = [..nodes, new HwOutputDriveNode("driver2", "result", "wideUnsigned")] }),
    "HWI0206");
Refuses(With(module with { Nodes = nodes.Select(n =>
    n is HwOperationNode o && o.Id == "sum" ? o with { Opcode = "saturating_add" } : n).ToArray() }),
    "HWI0205");
Refuses(With(module with { Nodes = nodes.Select(n =>
    n is HwOperationNode o && o.Id == "sum" ? o with { Overflow = HwOverflowMode.CheckedTrap } : n).ToArray() }),
    "HWI0205");
Refuses(With(module with { Nodes = nodes.Select(n =>
    n is HwOperationNode o && o.Id == "wideSigned" ? o with { Opcode = "zext" } : n).ToArray() }),
    "HWI0205");
Refuses(With(module with { Nodes = [..nodes, new HwRegisterNode("state", u32, "clk","sum",null,null)] }),
    "HWI0107");
Refuses(design with { Evidence = [new HwEvidenceReference("proof",new string('a',64),
    HwProofLevel.Functional,"","","","")] }, "HWI0200");
Refuses(design with { Toolchain = toolchain with { HardwareLanguageProfile = "full-csharp" } }, "HWI0200");
Console.WriteLine("Scalar HWIR semantic candidate smoke PASS (not Golden↔RTL equivalence).");
