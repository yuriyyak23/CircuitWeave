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

// Resolving current Golden bodies and validating evidence remain explicit unimplemented gates.
Check(new HardwareBindingEvidenceGate() is IHardwareBindingEvidenceGate,
    "evidence gate remains independent of lock serialization");
Console.WriteLine("Bindings lock G1b smoke PASS (synthetic fixture only; no Golden/RTL qualification).");
