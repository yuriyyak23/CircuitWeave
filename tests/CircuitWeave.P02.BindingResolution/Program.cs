using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;

// Fixtures exercise an INJECTED authority; they are NOT Golden/RTL verification or formal proof.
static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static VerifiedBindingArtifact Artifact(string text)
{
    var bytes = Encoding.UTF8.GetBytes(text);
    return new VerifiedBindingArtifact(BindingResolutionDigests.Sha256(bytes), bytes);
}
static string Hash(string text) => Artifact(text).Sha256;
static string Codes(IEnumerable<HwDiagnostic> diagnostics) =>
    string.Join(",", diagnostics.Select(d => d.Code + ":" + d.Message));
static void RefuseResolution(string expected, Func<BindingResolutionResult> run)
{
    var result = run();
    Check(result.Verdict == HwAdmissionVerdict.Refused, "resolver admitted " + expected);
    Check(result.Diagnostics.Count == 1 && result.Diagnostics[0].Code == expected,
        "resolver expected " + expected + " got " + Codes(result.Diagnostics));
}
static void RefuseEvidence(string expected, Func<BindingEvidenceGateResult> run)
{
    var result = run();
    Check(result.Verdict == HwAdmissionVerdict.Refused, "gate admitted " + expected);
    Check(result.Diagnostics.Count == 1 && result.Diagnostics[0].Code == expected,
        "evidence expected " + expected + " got " + Codes(result.Diagnostics));
}

var sample = HardwareManifestCodec.LoadFile("samples/HybridCPU/bindings.v0.2.json");
var original = sample.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.addword.v1");
var sourceBytes = Artifact("class ScalarAluOps { static ulong AddWord(ulong lhs, ulong rhs) { return lhs + rhs; } }");
var primaryBody = Artifact("return lhs + rhs;");
var assembly = Artifact("fixture compiled assembly, not a real PE");
var helper = Artifact("fixture owned helper body");
var metadata = Artifact("fixture pinned reference metadata");
var requestedClosure = new HwSourceClosure(assembly.Sha256, [helper.Sha256], [metadata.Sha256]);
var draftIdentity = new HwSourceSymbolIdentity(original.Source.Repository,
    original.Source.Commit, original.Source.Path, "YAKSys_Hybrid_CPU",
    original.Source.Type, original.Source.Member, original.Source.MemberKind,
    original.Source.ParameterTypes, original.Source.ReturnType, original.Source.GenericArity,
    sourceBytes.Sha256);
var identity = draftIdentity with
{
    SymbolDigest = BindingResolutionDigests.ExactMethodSymbol(draftIdentity)
};
var binding = original with
{
    Source = original.Source with
    {
        Assembly = identity.Assembly,
        SourceDigest = identity.SourceDigest,
        SymbolDigest = identity.SymbolDigest
    }
};
var manifest = sample with { Bindings = [binding] };
var target = new HwTargetDescription("portable", "generic", "circt",
    ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
var contract = new HwHardwareContract(binding.Hardware.SemanticId,
    HwModuleKind.Combinational,
    [
        new HwPortContract("lhs", HwPortDirection.Input, new HwBitVectorType(64)),
        new HwPortContract("rhs", HwPortDirection.Input, new HwBitVectorType(64)),
        new HwPortContract("result", HwPortDirection.Output,
            new HwBitVectorType(64, HwSignedness.Mixed))
    ], new HwTimingContract(0, 1), Overflow: HwOverflowMode.Wrap);
var sourceVerification = new IndependentBindingSourceVerification(
    identity, contract, requestedClosure, target, BindingResolutionDigests.Target(target),
    manifest.Toolchain.HardwareLanguageProfile, target.ToolchainDigest!,
    BindingResolutionDigests.SemanticContract(contract), sourceBytes, assembly, primaryBody,
    [helper], [metadata], "independent/fixture-source-reader", "independent-source-verifier");

var resolver = new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification));
var result = resolver.Resolve(binding, requestedClosure);
Check(result.Verdict == HwAdmissionVerdict.Admitted, "injected owned closure should resolve");
Check(result.OwnedSourceClosure is not null &&
    result.OwnedSourceClosure.BodyReferenceDigests.Single() == helper.Sha256,
    "resolution must preserve the owned helper body");
Check(result.ResolvedSource?.SymbolDigest == identity.SymbolDigest &&
    result.ResolvedSource.ParameterTypes.SequenceEqual(identity.ParameterTypes) &&
    result.Contract?.SemanticId == contract.SemanticId &&
    result.Contract.Ports.Count == contract.Ports.Count,
    "resolved symbol and typed contract must be preserved without mutable caller aliases");
Check(BindingResolutionDigests.SemanticContract(contract) ==
    BindingResolutionDigests.SemanticContract(result.Contract!), "semantic digest replay");
for (var i = 0; i < 3; i++)
{
    var replay = resolver.Resolve(binding, requestedClosure);
    Check(replay == result || (replay.Verdict == result.Verdict &&
        Codes(replay.Diagnostics) == Codes(result.Diagnostics) &&
        replay.ResolvedSource?.SymbolDigest == result.ResolvedSource?.SymbolDigest &&
        replay.OwnedSourceClosure!.BodyReferenceDigests.SequenceEqual(
            result.OwnedSourceClosure!.BodyReferenceDigests)), "resolution deterministic replay");
}

// A caller and the injected verifier must not retain mutable closure aliases.
var callerBodyDigests = new List<string> { helper.Sha256 };
var callerMetadataDigests = new List<string> { metadata.Sha256 };
var callerClosure = new HwSourceClosure(assembly.Sha256,
    callerBodyDigests, callerMetadataDigests);
var snapshotResult = resolver.Resolve(binding, callerClosure);
Check(snapshotResult.Verdict == HwAdmissionVerdict.Admitted,
    "mutable input fixture must initially resolve");
callerBodyDigests[0] = Hash("post-verification body swap");
callerMetadataDigests.Clear();
Check(snapshotResult.OwnedSourceClosure!.BodyReferenceDigests.Single() == helper.Sha256 &&
    snapshotResult.OwnedSourceClosure.MetadataOnlyReferenceDigests.Single() == metadata.Sha256,
    "admitted closure must remain immutable after caller changes");

var sourceParamList = new List<string>(identity.ParameterTypes);
var mutableIdentity = identity with { ParameterTypes = sourceParamList };
var sourceWithMutableIdentity = sourceVerification with { Source = mutableIdentity };
var immutableResult = new HardwareBindingResolver(new FixtureSourceVerifier(sourceWithMutableIdentity))
    .Resolve(binding, requestedClosure);
Check(immutableResult.Verdict == HwAdmissionVerdict.Admitted,
    "mutable source identity list fixture must initially resolve");
sourceParamList[0] = "System.Object";
Check(immutableResult.ResolvedSource!.ParameterTypes[0] == "System.UInt64",
    "resolved parameter signature must not change post-verification");

// External verifiers ignoring cancellation cannot produce an admitted result.
using (var cancelled = new CancellationTokenSource())
{
    var cancellationResolver = new HardwareBindingResolver(
        new CancellingSourceVerifier(sourceVerification, cancelled));
    try
    {
        _ = cancellationResolver.Resolve(binding, requestedClosure, cancelled.Token);
        throw new Exception("Cancelled source verification was admitted.");
    }
    catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
}

// Source/assembly/body/closure/target/provider/semantic mutation refusals.
RefuseResolution(BindingResolutionDiagnosticCodes.MissingVerifier,
    () => new HardwareBindingResolver().Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.InvalidBinding,
    () => resolver.Resolve(binding with { Source = null! }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.InvalidBinding,
    () => resolver.Resolve(binding with { Policy = null! }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.InvalidBinding,
    () => resolver.Resolve(binding with { Policy = binding.Policy with
    { RequiredLadder = Enumerable.Repeat("exact-identity", 33).ToArray() } },
        requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.MissingOwnedBody,
    () => resolver.Resolve(binding, requestedClosure with { PrimaryAssemblyDigest = "" }));
RefuseResolution(BindingResolutionDiagnosticCodes.MissingOwnedBody,
    () => resolver.Resolve(binding, requestedClosure with
    { BodyReferenceDigests = [helper.Sha256, helper.Sha256] }));
RefuseResolution(BindingResolutionDiagnosticCodes.IdentityMismatch,
    () => resolver.Resolve(binding with { Source = binding.Source with { Assembly = "WrongAssembly" } },
        requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.IdentityMismatch,
    () => resolver.Resolve(binding with { Source = binding.Source with { Commit = "bad-commit" } },
        requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.IdentityMismatch,
    () => resolver.Resolve(binding with { Source = binding.Source with { Path = "../escape.cs" } },
        requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.IdentityMismatch,
    () => resolver.Resolve(binding with { Source = binding.Source with { GenericArity = 1 } },
        requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.IdentityMismatch,
    () => resolver.Resolve(binding with { Source = binding.Source with
    { ParameterTypes = ["System.Int32", "System.UInt64"] } }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.StaleSource,
    () => resolver.Resolve(binding with { Source = binding.Source with
    { SourceDigest = Hash("stale") } }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.StaleSource,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { SourceFile = new VerifiedBindingArtifact(Hash("oversized source"),
        new byte[4 * 1024 * 1024 + 1]) })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.MissingOwnedBody,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { PrimaryAssembly = Artifact("mutated assembly") })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.StaleSource,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { PrimaryBody = new VerifiedBindingArtifact(Hash("body"), ReadOnlyMemory<byte>.Empty) }))
    .Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.MissingOwnedBody,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { PrimaryBody = Artifact("not in pinned source") })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.MissingOwnedBody,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { OwnedBodyReferences = [] })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.TargetMismatch,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { Target = target with { Name = "wrong-target" } })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.TargetMismatch,
    () => resolver.Resolve(binding with
    { Policy = binding.Policy with { Target = "" } }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.TargetMismatch,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { ToolchainDigest = Hash("wrong-toolchain") })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.ContractMismatch,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { Contract = contract with { Timing = new HwTimingContract(1, 1) } }))
    .Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.ContractMismatch,
    () => resolver.Resolve(binding with
    { Hardware = binding.Hardware with { ResultWidth = null } }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.ContractMismatch,
    () => resolver.Resolve(binding with
    { Hardware = binding.Hardware with { Signedness = null } }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.ContractMismatch,
    () => resolver.Resolve(binding with
    { Hardware = binding.Hardware with { Overflow = null } }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.ContractMismatch,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { Contract = contract with { Faults = HwFaultSemantics.Trap } }))
    .Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.ContractMismatch,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { Contract = contract with
        { Ports = contract.Ports.Select((p, i) => i == 0 ?
            p with { Type = p.Type with { Width = 32 } } : p).ToArray() } }))
    .Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.ContractMismatch,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { Contract = contract with
        { Ports = contract.Ports.Select((p, i) => i == 0 ?
            p with { Type = p.Type with { FourState = true } } : p).ToArray() } }))
    .Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.UnqualifiedProvider,
    () => resolver.Resolve(binding with { Implementation = binding.Implementation with
    { ProviderId = "unqualified", ProviderVersion = "1" } }, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.UnqualifiedProvider,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { ProviderId = "unqualified" })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.UnqualifiedProvider,
    () => new HardwareBindingResolver(new FixtureSourceVerifier(sourceVerification with
    { Provider = Artifact("unqualified provider bytes") })).Resolve(binding, requestedClosure));
RefuseResolution(BindingResolutionDiagnosticCodes.UnsupportedProfile,
    () => resolver.Resolve(binding with { Hardware = binding.Hardware with
    { Kind = "memory" } }, requestedClosure));

var stages = new[] { "exact-identity", "golden-vectors", "rtl-simulation", "negative-refusal" };
var hwirBytes = Artifact("synthetic hwir artifact");
var rtlBytes = Artifact("synthetic rtl artifact");
var hwir = hwirBytes.Sha256;
var rtl = rtlBytes.Sha256;
var tool = Artifact("injected fixture tool binary");
HwProofLevel StageLevel(string stage) => stage is "golden-vectors" or "rtl-simulation"
    ? HwProofLevel.Functional : HwProofLevel.SyntaxOnly;

var references = stages.Select(s =>
{
    var payload = Artifact("independent injected test fixture " + s);
    return new HwEvidenceReference(s + ".receipt", payload.Sha256, StageLevel(s),
        identity.SourceDigest!, hwir, rtl, target.ToolchainDigest!);
}).ToArray();
binding = binding with
{
    Evidence = references.Select(x => new HardwareBindingEvidence
    {
        EvidenceId = x.EvidenceId,
        Digest = x.Digest,
        Level = x.Level.ToString().ToLowerInvariant()
    }).ToArray()
};
manifest = manifest with { Bindings = [binding] };
result = resolver.Resolve(binding, requestedClosure);
Check(result.Verdict == HwAdmissionVerdict.Admitted, "manifest evidence refs do not create resolution proof");
var bindingLock = HardwareBindingLockCodec.Create(manifest, [result], target);
var locked = bindingLock.Bindings.Single();
Check(locked.SemanticContractDigest == BindingResolutionDigests.SemanticContract(contract),
    "P02 contract hashing must match current v0.2 lock hashing");
Check(locked.ImplementationDigest == BindingResolutionDigests.Implementation(binding.Implementation),
    "P02 implementation hashing must match current v0.2 lock hashing");
Check(bindingLock.TargetDigest == BindingResolutionDigests.Target(target),
    "P02 target hashing must match current v0.2 lock hashing");
var lockDigest = HardwareBindingLockCodec.Sha256(bindingLock);

IndependentBindingEvidence MakePacket(HwEvidenceReference reference, string stage)
{
    var bytes = Artifact("independent injected test fixture " + stage);
    var anchors = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["source"] = reference.SourceDigest,
        ["source-symbol"] = locked.SourceSymbolDigest,
        ["hwir"] = reference.HwirDigest,
        ["rtl"] = reference.RtlDigest,
        ["toolchain"] = bindingLock.ToolchainDigest,
        ["tool"] = tool.Sha256,
        ["target"] = bindingLock.TargetDigest,
        ["lock"] = lockDigest,
        ["manifest"] = bindingLock.ManifestDigest,
        ["semantic-contract"] = locked.SemanticContractDigest,
        ["implementation"] = locked.ImplementationDigest,
        ["fixture-input"] = Hash("immutable fixture vectors " + stage)
    };
    return new IndependentBindingEvidence(reference.EvidenceId, stage,
        "injected-runner/" + stage, "fixture-tool/" + stage, "fixture-0.1", tool.Sha256,
        binding.BindingId, bindingLock.ManifestDigest, lockDigest, bindingLock.TargetDigest,
        reference.SourceDigest, locked.SourceSymbolDigest, locked.SemanticContractDigest,
        locked.ImplementationDigest!, reference.HwirDigest, reference.RtlDigest,
        reference.ToolchainDigest, "evidence/sha256/" + bytes.Sha256, bytes.Sha256, bytes.Bytes,
        anchors.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new BindingEvidenceInput(x.Key, x.Value)).ToArray(),
        sourceBytes, hwirBytes, rtlBytes, tool, target,
        Encoding.UTF8.GetBytes(HardwareManifestCodec.CanonicalJson(manifest)),
        Encoding.UTF8.GetBytes(HardwareBindingLockCodec.CanonicalJson(bindingLock)));
}
var packets = references.Select((r, i) => MakePacket(r, stages[i]))
    .ToDictionary(x => x.EvidenceId, StringComparer.Ordinal);
var validatedLedger = packets.ToDictionary(x => x.Key, x => x.Value.PayloadDigest,
    StringComparer.Ordinal);
var reader = new FixtureEvidenceReader(packets);
var attestor = new FixtureEvidenceVerifier(validatedLedger);
var gate = new HardwareBindingEvidenceGate(reader, attestor);
var accepted = gate.EvaluateDetailed(binding, bindingLock, references);
Check(accepted.Verdict == HwAdmissionVerdict.Admitted &&
    accepted.Diagnostics.Count == 0, "complete independent fixture ladder must admit references");
Check(gate.Evaluate(binding, bindingLock, references) == HwAdmissionVerdict.Admitted,
    "existing Evaluate API must be retained");
for (var i = 0; i < 4; i++)
    Check(gate.EvaluateDetailed(binding, bindingLock, references).Verdict == accepted.Verdict,
        "evidence deterministic replay");

// Reader mutation of caller-owned collections must not influence the pinned gate snapshot.
var callerEvidence = binding.Evidence.ToList();
var callerLocked = bindingLock.Bindings.ToList();
var callerReferences = references.ToList();
var mutableBinding = binding with { Evidence = callerEvidence };
var mutableLock = bindingLock with { Bindings = callerLocked };
var mutatingGate = new HardwareBindingEvidenceGate(
    new MutatingEvidenceReader(packets, () =>
    {
        callerEvidence.Clear();
        callerLocked.Clear();
        callerReferences.Clear();
    }), attestor);
Check(mutatingGate.EvaluateDetailed(mutableBinding, mutableLock, callerReferences).Verdict ==
    HwAdmissionVerdict.Admitted, "reader must not mutate previously validated caller inputs");

RefuseEvidence(BindingEvidenceDiagnosticCodes.MissingIndependentVerifier,
    () => new HardwareBindingEvidenceGate().EvaluateDetailed(binding, bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
    () => gate.EvaluateDetailed(binding with { Source = null! }, bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
    () => gate.EvaluateDetailed(binding with { Policy = null! }, bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
    () => gate.EvaluateDetailed(binding with
    { Evidence = Enumerable.Repeat(binding.Evidence[0], 33).ToArray() },
        bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
    () => gate.EvaluateDetailed(binding with
    { Evidence = [null!, .. binding.Evidence.Skip(1)] }, bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.MissingLadderStage,
    () => gate.EvaluateDetailed(binding with { Policy = binding.Policy with
    { RequiredLadder = ["exact-identity"] } }, bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.UnsupportedLadderStage,
    () => gate.EvaluateDetailed(binding with { Policy = binding.Policy with
    { RequiredLadder = [null!, .. binding.Policy.RequiredLadder.Skip(1)] } },
        bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.DuplicateOrMissingEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock,
        [references[0] with { EvidenceId = "" }, .. references[1..]]));
RefuseEvidence(BindingEvidenceDiagnosticCodes.DuplicateOrMissingEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock,
        [references[0] with { Level = (HwProofLevel)999 }, .. references[1..]]));
RefuseEvidence(BindingEvidenceDiagnosticCodes.DuplicateOrMissingEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock, [references[0], references[0],
        references[2], references[3]]));
RefuseEvidence(BindingEvidenceDiagnosticCodes.DuplicateOrMissingEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock, references[..3]));
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock,
        [references[0] with { SourceDigest = Hash("wrong-source") }, .. references[1..]]));
RefuseEvidence(BindingEvidenceDiagnosticCodes.StaleEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock,
        [references[0] with { ToolchainDigest = Hash("wrong-toolchain") }, .. references[1..]]));
RefuseEvidence(BindingEvidenceDiagnosticCodes.StaleEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock with
    { TargetDigest = Hash("wrong-target") }, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
    () => gate.EvaluateDetailed(binding with { Source = binding.Source with
    { SymbolDigest = Hash("changed-source") } }, bindingLock, references));

// A PASS string is not a proof. Byte changes invalidate the content address.
var first = references[0].EvidenceId;
var originalPacket = packets[first];
packets[first] = originalPacket with { Payload = new byte[8 * 1024 * 1024 + 1] };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { DeterministicInputs =
    Enumerable.Range(0, 129).Select(i => new BindingEvidenceInput(
        "input-" + i.ToString("D3"), Hash("input" + i))).ToArray() };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { Payload = Encoding.UTF8.GetBytes("{\"result\":\"PASS\"}") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { TargetDigest = Hash("other-target") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.StaleEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { SourceDigest = Hash("other-source") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.StaleEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { ToolDigest = Hash("other-tool") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { ToolBinary = Artifact("wrong executable bytes") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { HwirArtifact = Artifact("mutated HWIR bytes") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { RtlArtifact = Artifact("mutated RTL bytes") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { CanonicalManifestBytes = Encoding.UTF8.GetBytes("{}") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.StaleEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { CanonicalLockBytes = Encoding.UTF8.GetBytes("{}") };
RefuseEvidence(BindingEvidenceDiagnosticCodes.StaleEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { Target = target with { Name = "other-target" } };
RefuseEvidence(BindingEvidenceDiagnosticCodes.StaleEvidence,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { ToolVersion = "" };
RefuseEvidence(BindingEvidenceDiagnosticCodes.MissingProvenance,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { Stage = "golden-vectors" };
RefuseEvidence(BindingEvidenceDiagnosticCodes.MissingLadderStage,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { Stage = null! };
RefuseEvidence(BindingEvidenceDiagnosticCodes.MissingLadderStage,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket with { PayloadPath = "../../forged" };
RefuseEvidence(BindingEvidenceDiagnosticCodes.InvalidPayload,
    () => gate.EvaluateDetailed(binding, bindingLock, references));
packets[first] = originalPacket;
RefuseEvidence(BindingEvidenceDiagnosticCodes.IndependentVerificationFailed,
    () => new HardwareBindingEvidenceGate(reader, new FixtureEvidenceVerifier(
        new Dictionary<string, string>())).EvaluateDetailed(binding, bindingLock, references));
RefuseEvidence(BindingEvidenceDiagnosticCodes.ReaderOrVerifierFailure,
    () => new HardwareBindingEvidenceGate(new ThrowingReader(), attestor)
        .EvaluateDetailed(binding, bindingLock, references));

Console.WriteLine("P02 PASS: resolution positive=1 deterministic=3 negative=31; " +
    "evidence positive=1 deterministic=4 negative/mutation=33. " +
    "Fixture authority only; NO Golden, formal, synthesized or accepted RTL claims.");

sealed class FixtureSourceVerifier(IndependentBindingSourceVerification value)
    : IIndependentBindingSourceVerifier
{
    public IndependentBindingSourceVerification Verify(
        HardwareBindingEntry binding, HwSourceClosure closure,
        CancellationToken cancellationToken) => value;
}

sealed class CancellingSourceVerifier(
    IndependentBindingSourceVerification value, CancellationTokenSource source)
    : IIndependentBindingSourceVerifier
{
    public IndependentBindingSourceVerification Verify(
        HardwareBindingEntry binding, HwSourceClosure closure, CancellationToken cancellationToken)
    {
        source.Cancel();
        return value;
    }
}

sealed class MutatingEvidenceReader(
    Dictionary<string, IndependentBindingEvidence> packets, Action mutation)
    : IBindingEvidenceArtifactReader
{
    private bool _mutated;

    public IndependentBindingEvidence? Read(HwEvidenceReference reference)
    {
        if (!_mutated)
        {
            _mutated = true;
            mutation();
        }
        return packets.TryGetValue(reference.EvidenceId, out var packet) ? packet : null;
    }
}

sealed class FixtureEvidenceReader(Dictionary<string, IndependentBindingEvidence> packets)
    : IBindingEvidenceArtifactReader
{
    public IndependentBindingEvidence? Read(HwEvidenceReference reference) =>
        packets.TryGetValue(reference.EvidenceId, out var packet) ? packet : null;
}

sealed class FixtureEvidenceVerifier(IReadOnlyDictionary<string, string> trustedLedger)
    : IIndependentBindingEvidenceVerifier
{
    public IndependentEvidenceReceipt? Verify(
        HardwareBindingEntry binding, HardwareBindingsLock bindingLock,
        HwEvidenceReference reference, IndependentBindingEvidence packet)
    {
        if (!trustedLedger.TryGetValue(packet.EvidenceId, out var verifiedDigest) ||
            verifiedDigest != packet.PayloadDigest)
            return null;
        return new IndependentEvidenceReceipt(true, packet.EvidenceId, packet.Stage,
            packet.PayloadDigest, packet.LockDigest, packet.TargetDigest,
            packet.ToolDigest, packet.ToolVersion, "separate-fixture-verifier",
            "independent/fixture-audit");
    }
}

sealed class ThrowingReader : IBindingEvidenceArtifactReader
{
    public IndependentBindingEvidence? Read(HwEvidenceReference reference) =>
        throw new IOException("fixture tool unavailable");
}
