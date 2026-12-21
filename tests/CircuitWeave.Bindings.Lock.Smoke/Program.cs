using CircuitWeave.Bindings;
using CircuitWeave.Contracts;

// All admitted resolutions in this smoke are synthetic fixtures.
// Neither an owned Roslyn body nor equivalence to Golden has been established.
static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static void Refuses(Action run, string expected)
{
    try { run(); }
    catch (HardwareBindingLockException ex)
    {
        Check(ex.Code == expected, $"Expected {expected}, got {ex.Code}: {ex.Message}");
        return;
    }
    throw new Exception($"Expected refusal {expected}");
}

HardwareBindingsManifest sample = HardwareManifestCodec.LoadFile("samples/HybridCPU/bindings.v0.2.json");
HardwareBindingEntry original = sample.Bindings.Single(b => b.BindingId == "hybridcpu.scalar.addword.v1");
HardwareBindingSource seedSource = original.Source with
{
    Assembly = "YAKSys_Hybrid_CPU",
    SourceDigest = new string('a', 64),
    SymbolDigest = new string('b', 64)
};
HardwareBindingEntry binding = original with { Source = seedSource };
HardwareBindingsManifest manifest = sample with { Bindings = [binding] };
HwSourceSymbolIdentity source = new HwSourceSymbolIdentity(seedSource.Repository, seedSource.Commit, seedSource.Path,
    seedSource.Assembly!, seedSource.Type, seedSource.Member, seedSource.MemberKind,
    seedSource.ParameterTypes, seedSource.ReturnType, seedSource.GenericArity,
    seedSource.SourceDigest, seedSource.SymbolDigest);
HwHardwareContract contract = new HwHardwareContract(binding.Hardware.SemanticId, HwModuleKind.Combinational,
[
    new HwPortContract("lhs", HwPortDirection.Input, new HwBitVectorType(64)),
    new HwPortContract("rhs", HwPortDirection.Input, new HwBitVectorType(64)),
    new HwPortContract("result", HwPortDirection.Output,
        new HwBitVectorType(64, HwSignedness.Mixed))
], new HwTimingContract(0, 1), Overflow: HwOverflowMode.Wrap);
HwSourceClosure closure = new HwSourceClosure(new string('c', 64),
    [new string('d', 64)], [new string('e', 64)]);
BindingResolutionResult Admit(HardwareBindingEntry entry, HwSourceSymbolIdentity identity,
    HwHardwareContract hw, HwSourceClosure? owned = null) =>
    new(HwAdmissionVerdict.Admitted, entry, identity, hw, [],
        owned ?? closure);

BindingResolutionResult result = Admit(binding, source, contract);
HwTargetDescription target = new HwTargetDescription("portable", "generic", "circt",
    ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
HardwareBindingLockWriter lockWriter = new HardwareBindingLockWriter();
HardwareBindingsLock one = lockWriter.CreateLock(manifest, [result], target);
Check(one.SchemaVersion == HardwareBindingLockCodec.SchemaVersion, "version pin");
Check(one.Bindings.Count == 1 && one.Bindings[0].Status == "proposed", "not promoted");
string canonical = HardwareBindingLockCodec.CanonicalJson(one);
Check(canonical == HardwareBindingLockCodec.CanonicalJson(HardwareBindingLockCodec.Parse(canonical)),
    "canonical parse replay");
Check(HardwareBindingLockCodec.Sha256(one) == HardwareBindingLockCodec.Sha256(
    HardwareBindingLockCodec.Parse(canonical)), "digest replay");
HardwareBindingLockCodec.RequireCurrent(one, manifest, [result], target);

// Source/contract/target/SDK mutations must invalidate the snapshot.
HwSourceSymbolIdentity changedSource = source with { SourceDigest = new string('f', 64) };
Refuses(() => lockWriter.CreateLock(manifest, [Admit(binding, changedSource, contract)], target),
    HardwareBindingDiagnosticCodes.StaleSource);
Refuses(() => HardwareBindingLockCodec.RequireCurrent(one, manifest,
    [Admit(binding, changedSource, contract)], target),
    HardwareBindingLockDiagnosticCodes.StaleLock);
Refuses(() => lockWriter.CreateLock(manifest,
    [Admit(binding, source with { Assembly = "Wrong.Assembly" }, contract)], target),
    HardwareBindingLockDiagnosticCodes.IdentityMismatch);
Refuses(() => lockWriter.CreateLock(manifest,
    [Admit(binding, source, contract with { Timing = new HwTimingContract(1, 1) })], target),
    HardwareBindingLockDiagnosticCodes.ContractMismatch);
Refuses(() => lockWriter.CreateLock(manifest, [Admit(binding, source, contract, new HwSourceClosure(
    "", [], []))], target), HardwareBindingLockDiagnosticCodes.MissingOwnedBody);
Refuses(() => lockWriter.CreateLock(manifest, [], target),
    HardwareBindingLockDiagnosticCodes.MissingResolution);
Refuses(() => lockWriter.CreateLock(manifest, [result, result], target),
    HardwareBindingLockDiagnosticCodes.MissingResolution);
Refuses(() => lockWriter.CreateLock(manifest, [result],
    target with { ToolchainDigest = new string('a', 64) }),
    HardwareBindingLockDiagnosticCodes.UnpinnedTarget);
Refuses(() => HardwareBindingLockCodec.RequireCurrent(one, manifest, [result],
    target with { Family = "changed" }), HardwareBindingLockDiagnosticCodes.StaleLock);
HardwareBindingsManifest changedManifest = manifest with { Toolchain = manifest.Toolchain with { SdkPin = "11.0.999" } };
Refuses(() => HardwareBindingLockCodec.RequireCurrent(one, changedManifest, [result],
    target with { ToolchainDigest = HardwareBindingLockCodec.ComputeToolchainDigest(changedManifest) }),
    HardwareBindingLockDiagnosticCodes.StaleLock);
Refuses(() => HardwareBindingLockCodec.Parse(canonical.Replace("\"bindings\":",
    "\"unknown\":123,\"bindings\":")), HardwareBindingLockDiagnosticCodes.InvalidLock);
Refuses(() => HardwareBindingLockCodec.Parse(canonical.Replace("\"manifestDigest\":",
    "\"manifestDigest\":\"" + new string('a', 64) + "\",\"manifestDigest\":")),
    HardwareBindingLockDiagnosticCodes.InvalidLock);
Refuses(() => HardwareBindingLockCodec.Parse(canonical.Replace(
    "\"schemaVersion\":\"hwbindings.lock/v0.1\"",
    "\"schemaVersion\":\"hwbindings.lock/v9\"")), HardwareBindingLockDiagnosticCodes.InvalidLock);
Refuses(() => HardwareBindingLockCodec.Parse(canonical.Replace(
    "\"status\":\"proposed\"", "\"status\":\"verified-without-evidence\"")),
    HardwareBindingLockDiagnosticCodes.InvalidLock);
Refuses(() => HardwareBindingLockCodec.Parse(canonical.Replace(
    new string('b', 64), "not-a-digest")),
    HardwareBindingLockDiagnosticCodes.InvalidLock);

// CW-INT-04: multi-lock snapshot tests exercise the writer, NOT independent Golden admission.
// All inputs below are deliberately synthetic, and no verified status is manufactured.
const string multiProfile = HardwareBindingLockCodec.MultiBindingProfile;
HardwareBindingEntry multiA = binding with
{
    Policy = binding.Policy with { LanguageProfile = multiProfile }
};
HardwareBindingSource multiSourceB = binding.Source with
{
    Member = "AddWordSecond",
    SymbolDigest = new string('7', 64)
};
HardwareBindingEntry multiB = multiA with
{
    BindingId = "hybridcpu.scalar.addword.second.v1",
    Source = multiSourceB,
    Hardware = binding.Hardware with { ModuleName = "scalar_addw_second" }
};
HardwareBindingsManifest multiManifest = manifest with
{
    Toolchain = manifest.Toolchain with { HardwareLanguageProfile = multiProfile },
    Bindings = [multiA, multiB]
};
HwTargetDescription multiTarget = target with
{
    ToolchainDigest = HardwareBindingLockCodec.ComputeToolchainDigest(multiManifest)
};
HwSourceSymbolIdentity multiSymbolB = source with
{
    Member = multiSourceB.Member,
    SymbolDigest = multiSourceB.SymbolDigest
};
HwSourceClosure multiClosure = closure with
{
    PrimaryPdbDigest = new string('1', 64),
    CompilerInputsDigest = new string('2', 64),
    OwnedBodyGraphDigest = new string('3', 64)
};
BindingResolutionResult multiResultA = Admit(multiA, source, contract, multiClosure);
BindingResolutionResult multiResultB = Admit(multiB, multiSymbolB, contract,
    multiClosure with { OwnedBodyGraphDigest = new string('4', 64) });
HardwareBindingsLock multiLock = lockWriter.CreateLock(multiManifest,
    [multiResultB, multiResultA], multiTarget);
Check(multiLock.SchemaVersion == HardwareBindingLockCodec.MultiBindingSchemaVersion &&
    multiLock.Bindings.Count == 2, "explicit multi-lock version and complete binding count");
HardwareBindingLockCodec.RequireCurrent(multiLock, multiManifest,
    [multiResultA, multiResultB], multiTarget);
Check(HardwareBindingLockCodec.Sha256(multiLock) ==
    HardwareBindingLockCodec.Sha256(HardwareBindingLockCodec.Parse(
        HardwareBindingLockCodec.CanonicalJson(multiLock))), "multi-lock canonical replay");
VersionedHardwareBindingsLock versionedMulti = HardwareBindingLockCodec.ParseVersioned(
    HardwareBindingLockCodec.CanonicalJson(multiLock));
Check(versionedMulti.SchemaVersion == HardwareBindingLockCodec.MultiBindingSchemaVersion &&
    versionedMulti.V03 is not null && versionedMulti.V01 is null &&
    versionedMulti.V02 is null, "qualified multi-lock is not the P01 authoring lock");
Check(HardwareBindingLockCodec.ParseVersioned(canonical).V01 is not null &&
    HardwareBindingLockCodec.ParseVersioned(canonical).V03 is null,
    "legacy scalar lock continues to use the original versioned reader");
Check(multiLock.Bindings.Select(b => b.BindingId).SequenceEqual(
    new[] { multiA.BindingId, multiB.BindingId }.Order(StringComparer.Ordinal)),
    "multi-lock deterministic ordinal binding ID ordering");

// Hidden entries cannot be ignored by a selected-ID check.
HardwareBindingEntry hidden = multiB with
{
    BindingId = "hybridcpu.scalar.hidden.v1",
    Source = multiSourceB with { Member = "Hidden" },
    Hardware = multiB.Hardware with { ModuleName = "hidden_module" }
};
Refuses(() => lockWriter.CreateLock(multiManifest with
    { Bindings = [multiA, multiB, hidden] },
    [multiResultA, multiResultB], multiTarget),
    HardwareBindingLockDiagnosticCodes.MissingResolution);
Refuses(() => lockWriter.CreateLock(multiManifest,
    [multiResultA], multiTarget),
    HardwareBindingLockDiagnosticCodes.MissingResolution);
Refuses(() => lockWriter.CreateLock(multiManifest,
    [multiResultA, multiResultA], multiTarget),
    HardwareBindingLockDiagnosticCodes.MissingResolution);

// Duplicate module, exact source symbol, and case-confusable IDs are rejected.
HardwareBindingEntry duplicateModule = multiB with
    { Hardware = multiB.Hardware with { ModuleName = multiA.Hardware.ModuleName } };
Refuses(() => lockWriter.CreateLock(multiManifest with
    { Bindings = [multiA, duplicateModule] },
    [multiResultA, multiResultB with { Binding = duplicateModule }], multiTarget),
    HardwareBindingLockDiagnosticCodes.DuplicateSourceOrModule);
HardwareBindingEntry repeatedSymbol = multiB with
    { Source = multiA.Source };
Refuses(() => lockWriter.CreateLock(multiManifest with
    { Bindings = [multiA, repeatedSymbol] },
    [multiResultA, multiResultB with { Binding = repeatedSymbol, ResolvedSource = source }],
    multiTarget), HardwareBindingLockDiagnosticCodes.DuplicateSourceOrModule);
HardwareBindingEntry caseAlias = multiB with { BindingId = multiA.BindingId.ToUpperInvariant() };
Refuses(() => lockWriter.CreateLock(multiManifest with { Bindings = [multiA, caseAlias] },
    [multiResultA, multiResultB with { Binding = caseAlias }], multiTarget),
    HardwareBindingLockDiagnosticCodes.DuplicateSourceOrModule);

// Unknown hardware roles cannot reach the semantic multi-lock writer.
try
{
    HardwareBindingEntry unknownKind = multiB with
        { Hardware = multiB.Hardware with { Kind = "unsupported-native-kind" } };
    lockWriter.CreateLock(multiManifest with { Bindings = [multiA, unknownKind] },
        [multiResultA, multiResultB with { Binding = unknownKind }], multiTarget);
    throw new Exception("Unknown hardware kind was accepted.");
}
catch (HardwareManifestException ex)
{
    Check(ex.Code == HardwareManifestDiagnosticCodes.InvalidValue,
        "Unknown hardware kind must fail strict manifest validation.");
}

// Legacy scalar profile has no multi-resolution promotion path.
HardwareBindingEntry legacyB = multiB with { Policy = binding.Policy };
Refuses(() => lockWriter.CreateLock(manifest with { Bindings = [binding, legacyB] },
    [result, multiResultB with { Binding = legacyB }], target),
    HardwareBindingLockDiagnosticCodes.UnsupportedBatchProfile);
Refuses(() => HardwareBindingLockCodec.Parse(
    HardwareBindingLockCodec.CanonicalJson(multiLock).Replace(
        HardwareBindingLockCodec.MultiBindingSchemaVersion,
        HardwareBindingLockCodec.SchemaVersion)),
    HardwareBindingLockDiagnosticCodes.InvalidLock);

// Cross-role/primary assembly reclassification, target, SDK, source and policy drift.
Refuses(() => lockWriter.CreateLock(multiManifest,
    [multiResultA with { OwnedSourceClosure = multiClosure with
        { MetadataOnlyReferenceDigests = [multiClosure.PrimaryAssemblyDigest] } },
        multiResultB], multiTarget),
    HardwareBindingLockDiagnosticCodes.MissingOwnedBody);
Refuses(() => HardwareBindingLockCodec.RequireCurrent(multiLock, multiManifest,
    [multiResultA, multiResultB with { ResolvedSource = multiSymbolB with
        { SourceDigest = new string('f', 64) } }], multiTarget),
    HardwareBindingLockDiagnosticCodes.StaleLock);
Refuses(() => HardwareBindingLockCodec.RequireCurrent(multiLock, multiManifest,
    [multiResultA, multiResultB], multiTarget with { Name = "changed-target" }),
    HardwareBindingLockDiagnosticCodes.StaleLock);
HardwareBindingsManifest driftSdk = multiManifest with
    { Toolchain = multiManifest.Toolchain with { SdkPin = "11.0.changed" } };
Refuses(() => HardwareBindingLockCodec.RequireCurrent(multiLock, driftSdk,
    [multiResultA, multiResultB], multiTarget with
        { ToolchainDigest = HardwareBindingLockCodec.ComputeToolchainDigest(driftSdk) }),
    HardwareBindingLockDiagnosticCodes.StaleLock);
Refuses(() => HardwareBindingLockCodec.RequireCurrent(multiLock, multiManifest with
    { Bindings = [multiA, multiB with { Source = multiB.Source with { GenericArity = 1 } }] },
    [multiResultA, multiResultB], multiTarget),
    HardwareBindingLockDiagnosticCodes.StaleLock);

// ResolveAll is just a batch call into the same independent P02 verifier.
// An unconfigured resolver returns refusal per binding, never admitted results.
HardwareBindingResolver withoutVerifier = new HardwareBindingResolver();
IReadOnlyList<BindingResolutionResult> batch = withoutVerifier.ResolveAll(multiManifest,
    new Dictionary<string, HwSourceClosure>(StringComparer.Ordinal)
    {
        [multiA.BindingId] = closure,
        [multiB.BindingId] = closure
    });
Check(batch.Count == 2 && batch.All(x => x.Verdict == HwAdmissionVerdict.Refused),
    "No independent verifier means no admitted batch");
Refuses(() => lockWriter.CreateLock(multiManifest, batch, multiTarget),
    HardwareBindingLockDiagnosticCodes.MissingResolution);
Refuses(() => withoutVerifier.ResolveAll(multiManifest,
    new Dictionary<string, HwSourceClosure> { [multiA.BindingId] = closure }),
    HardwareBindingLockDiagnosticCodes.MissingResolution);
Refuses(() => withoutVerifier.ResolveAll(multiManifest,
    new Dictionary<string, HwSourceClosure>
    {
        [multiA.BindingId] = closure, [multiB.BindingId] = closure,
        ["unlisted.binding"] = closure
    }), HardwareBindingLockDiagnosticCodes.MissingResolution);
using (CancellationTokenSource cancelBatch = new CancellationTokenSource())
{
    cancelBatch.Cancel();
    try
    {
        withoutVerifier.ResolveAll(multiManifest, new Dictionary<string, HwSourceClosure>(),
            cancelBatch.Token);
        throw new Exception("Cancelled batch was not cancelled");
    }
    catch (OperationCanceledException) { }
}

// Resolving current Golden bodies and validating evidence remain explicit unimplemented gates.
Check(new HardwareBindingEvidenceGate() is IHardwareBindingEvidenceGate,
    "evidence gate remains independent of lock serialization");
Console.WriteLine("Bindings lock G1b smoke PASS (synthetic fixture only; no Golden/RTL qualification).");
