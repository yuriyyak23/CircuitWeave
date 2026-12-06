using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;
using System.Numerics;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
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
