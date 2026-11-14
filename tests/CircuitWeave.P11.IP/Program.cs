using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Contracts;
using CircuitWeave.IP;

static string H(char c) => new(c, 64);
static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string WithoutField(string json, params string[] path)
{
    var node = JsonNode.Parse(json)!.AsObject();
    var cursor = node;
    for (var index = 0; index < path.Length - 1; index++)
        cursor = cursor[path[index]]!.AsObject();
    if (!cursor.Remove(path[^1])) throw new InvalidOperationException("Missing fixture field");
    return node.ToJsonString();
}
int checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new InvalidOperationException("P11 FAIL: " + name);
}
void Code(string expectedCode, Action action)
{
    checks++;
    try { action(); }
    catch (IpQualificationException ex) when (ex.Code == expectedCode) { return; }
    throw new InvalidOperationException("P11 expected refusal " + expectedCode);
}
void Has(HardwareIpCompatibility comparison, string code)
{
    Check(!comparison.Accepted && comparison.Diagnostics.Any(d => d.Code == code), "diagnostic " + code);
}
void Immutable(Action mutation)
{
    checks++;
    try { mutation(); }
    catch (NotSupportedException) { return; }
    throw new InvalidOperationException("P11 exposed mutable catalog/lock data");
}
var sourceBytes = Encoding.UTF8.GetBytes("synthetic local RTL source, NOT a proven hardware design");
var dependencyBytes = Encoding.UTF8.GetBytes("synthetic fixture-gates 2.1.0 payload");
var source = Sha(sourceBytes);
var dependencyDigest = Sha(dependencyBytes);
var bundle = new IpLocalArtifactBundle(sourceBytes,
    [new IpDependencyPayload("fixture-gates", "2.1.0", dependencyBytes)]);
var targetDigest = H('c');
var contract = new HwHardwareContract("fixture.add16/v1", HwModuleKind.Combinational,
    [
        new HwPortContract("lhs", HwPortDirection.Input, new HwBitVectorType(16)),
        new HwPortContract("rhs", HwPortDirection.Input, new HwBitVectorType(16)),
        new HwPortContract("sum", HwPortDirection.Output, new HwBitVectorType(16))
    ],
    new HwTimingContract(0, 1));
var target = new HwTargetDescription("test-device", "test-fpga", "circt", "synthetic-tech", targetDigest);
var proof = new HwEvidenceReference("fixture-proof", H('d'), HwProofLevel.Functional,
    source, H('e'), H('f'), targetDigest);
var manifest = new IpLocalManifest(IpLocalManifestCodec.Schema, "local-manifest", "1.2.3",
    "fixture.add16", "adder_top", "MIT", contract, source,
    [new IpDependencyPin("fixture-gates", "2.1.0", dependencyDigest)],
    new IpTargetPin(target.Name, target.Family, target.Backend, target.Technology!, targetDigest),
    [proof]);

// An explicitly injected fixture verifier exercises the authority boundary, NOT a
// production proof checker: these digests are synthetic, not C#↔RTL equivalence.
var testAuthority = new FixtureAuthority(proof);
var json = IpLocalManifestCodec.CanonicalJson(manifest);
var parsed = IpLocalManifestCodec.Parse(json);
Check(IpLocalManifestCodec.CanonicalJson(parsed) == json, "canonical round-trip");
// Verify that JSON deserialization cannot silently fill omitted semantic fields.
foreach (var field in new[] { "overflow", "faults", "reset", "memory", "timing", "ports" })
    Code(IpDiagnosticCodes.InvalidManifest,
        () => IpLocalManifestCodec.Parse(WithoutField(json, "contract", field)));
foreach (var field in new[] { "signedness", "fourState", "width" })
{
    var broken = JsonNode.Parse(json)!.AsObject();
    var ports = broken["contract"]!["ports"]!.AsArray();
    ports[0]!["type"]!.AsObject().Remove(field);
    Code(IpDiagnosticCodes.InvalidManifest,
        () => IpLocalManifestCodec.Parse(broken.ToJsonString()));
}
Code(IpDiagnosticCodes.InvalidManifest,
    () => IpLocalManifestCodec.Parse(WithoutField(json, "contract", "timing", "clockDomain")));
Code(IpDiagnosticCodes.InvalidManifest,
    () => IpLocalManifestCodec.Parse(WithoutField(json, "target", "technology")));
Code(IpDiagnosticCodes.InvalidManifest,
    () => IpLocalManifestCodec.Parse(WithoutField(json, "contract", "semanticId")));
IpLocalManifestCodec.VerifyArtifacts(parsed, bundle);
checks++;
Code(IpDiagnosticCodes.SourceMismatch, () =>
    IpLocalManifestCodec.VerifyArtifacts(parsed, bundle with
    {
        SourceBytes = Encoding.UTF8.GetBytes("changed source payload")
    }));
Code(IpDiagnosticCodes.DependencyMismatch, () =>
    IpLocalManifestCodec.VerifyArtifacts(parsed, bundle with
    {
        Dependencies = [new IpDependencyPayload("fixture-gates", "2.1.0",
            Encoding.UTF8.GetBytes("changed dependency payload"))]
    }));
Code(IpDiagnosticCodes.DependencyMismatch, () =>
    IpLocalManifestCodec.VerifyArtifacts(parsed, bundle with
    {
        Dependencies = [new IpDependencyPayload("fixture-gates", "2.1.1", dependencyBytes)]
    }));
Code(IpDiagnosticCodes.DependencyMismatch, () =>
    IpLocalManifestCodec.VerifyArtifacts(parsed, bundle with { Dependencies = [] }));
Check(IpLocalManifestCodec.Digest(parsed) == IpLocalManifestCodec.Digest(manifest), "digest round-trip");
var permuted = manifest with
{
    Contract = contract with { Ports = contract.Ports.Reverse().ToArray() }
};
Check(IpLocalManifestCodec.Digest(permuted) == IpLocalManifestCodec.Digest(manifest), "port-order invariant");
Check(IpLocalManifestCodec.Digest(manifest with { Version = "1.2.4" }) !=
    IpLocalManifestCodec.Digest(manifest), "version mutation changes digest");
Check(IpLocalManifestCodec.Digest(manifest with { SourceDigest = H('1'), EvidencePins = [] }) !=
    IpLocalManifestCodec.Digest(manifest), "source mutation changes digest");
Code(IpDiagnosticCodes.InvalidManifest,
    () => IpLocalManifestCodec.Parse(json.Replace("\"schemaVersion\":", "\"schemaVersion\":\"cwip.local/v1\",\"schemaVersion\":")));
Code(IpDiagnosticCodes.InvalidManifest,
    () => IpLocalManifestCodec.Parse(json.Replace("\"cwip.local/v1\"", "\"cwip.local/v42\"")));
Code(IpDiagnosticCodes.UnknownField,
    () => IpLocalManifestCodec.Parse(json.Replace("\"schemaVersion\":", "\"unexpectedField\":1,\"schemaVersion\":")));
Code(IpDiagnosticCodes.UnknownLicense,
    () => IpLocalManifestCodec.Parse(IpLocalManifestCodec.CanonicalJson(
        manifest).Replace("\"licenseSpdx\":\"MIT\"", "\"licenseSpdx\":\"Unlicensed\"")));
Code(IpDiagnosticCodes.InvalidDigest,
    () => IpLocalManifestCodec.Parse(json.Replace(source, "not-a-sha")));
Code(IpDiagnosticCodes.InvalidManifest,
    () => IpLocalManifestCodec.Parse(new string('x', 1_048_577)));
Code(IpDiagnosticCodes.DependencyMismatch,
    () => IpLocalManifestCodec.Validate(manifest with
    {
        Dependencies = [new IpDependencyPin("fixture-gates", "latest", dependencyDigest)]
    }));
Code(IpDiagnosticCodes.UnsupportedTarget,
    () => IpLocalManifestCodec.Validate(manifest with
    {
        Target = manifest.Target with { ToolchainDigest = "" }
    }));

var provider = new LocalManifestIpProvider([json], testAuthority);
Code(IpDiagnosticCodes.CatalogMismatch,
    () => new LocalManifestIpProvider([json, IpLocalManifestCodec.CanonicalJson(
        manifest with { TopModule = "different_top" })], testAuthority));
var twoVersions = new LocalManifestIpProvider(
    [IpLocalManifestCodec.CanonicalJson(manifest with { Version = "1.2.4" }), json],
    testAuthority);
Check(string.Join(",", twoVersions.Query(new HardwareIpQuery(contract, target, true))
    .Select(c => c.Version)) == "1.2.3,1.2.4",
    "deterministic qualified identity ordering");
Code(IpDiagnosticCodes.CatalogMismatch, () => new LocalManifestIpProvider(
    Enumerable.Range(0, 129).Select(i => IpLocalManifestCodec.CanonicalJson(
        manifest with { Version = "1.2." + i })), testAuthority));
var registry = new DeterministicIpProviderRegistry(
    [provider, new FuseSocIpProvider(), new IpXactIpProvider()]);
Check(ReferenceEquals(registry.Resolve("local-manifest"), provider), "registry resolves exact provider");
Code(IpDiagnosticCodes.UnknownProvider, () => registry.Resolve("LOCAL-MANIFEST"));
Code(IpDiagnosticCodes.DuplicateProvider, () => new DeterministicIpProviderRegistry([provider, provider]));
Code(IpDiagnosticCodes.ProviderUnavailable,
    () => registry.Resolve("fusesoc").Query(new HardwareIpQuery(contract, target, true)));
var query = new HardwareIpQuery(contract, target, true);
var candidates = provider.Query(query);
Check(candidates.Count == 1, "single real local manifest candidate");
Check(provider.Query(query with { Target = target with { Family = "unrelated" } }).Count == 0,
    "no invented candidates for unknown target");
var candidate = candidates.Single();
// Catalog entries returned by Query must be deeply read-only, not mutable
// List<T> instances obtained from deserializing IReadOnlyList<T> fields.
Check(candidate.ProvidedContract.Ports is IList<HwPortContract> p && p.IsReadOnly,
    "catalog port set read-only");
Check(candidate.Qualification!.Manifest.Dependencies is IList<IpDependencyPin> d && d.IsReadOnly,
    "catalog dependency pins read-only");
Check(candidate.Qualification!.Manifest.EvidencePins is IList<HwEvidenceReference> e && e.IsReadOnly,
    "catalog proof pins read-only");
Check(candidate.Dependencies is IList<string> digests && digests.IsReadOnly,
    "catalog candidate digests read-only");
Immutable(() => ((IList<HwPortContract>)candidate.ProvidedContract.Ports)[0] =
    candidate.ProvidedContract.Ports[0] with { Name = "malicious_edit" });
Immutable(() => ((IList<IpDependencyPin>)candidate.Qualification!.Manifest.Dependencies)[0] =
    new IpDependencyPin("malicious", "1.0.0", H('0')));
Immutable(() => ((IList<HwEvidenceReference>)candidate.Qualification!.Manifest.EvidencePins)[0] =
    proof with { Digest = H('1') });
Immutable(() => ((IList<string>)candidate.Dependencies)[0] = H('0'));
Code(IpDiagnosticCodes.InvalidManifest, () => IpLocalManifestCodec.Validate(manifest with
{
    Contract = contract with
    {
        Ports = [new HwPortContract("too_wide", HwPortDirection.Output, new HwBitVectorType(4097))]
    }
}));
var checker = new FailClosedIpCompatibilityChecker(testAuthority);
var accepted = checker.Compare(contract, candidate, target, [proof]);
Check(accepted.Accepted && accepted.Diagnostics.Count == 0, "explicit fixture-authority positive");
Check(!new FailClosedIpCompatibilityChecker().Compare(contract, candidate, target, [proof]).Accepted,
    "no production evidence authority defaults to NO-GO");
Has(new FailClosedIpCompatibilityChecker().Compare(contract, candidate, target, [proof]),
    IpDiagnosticCodes.EvidenceUnverified);
Has(new FailClosedIpCompatibilityChecker(new ThrowingAuthority())
    .Compare(contract, candidate, target, [proof]), IpDiagnosticCodes.EvidenceUnverified);
Has(checker.Compare(contract, candidate, target, []), IpDiagnosticCodes.EvidenceRequired);
Has(checker.Compare(contract, candidate, target, [proof with { Digest = H('1') }]),
    IpDiagnosticCodes.EvidenceMismatch);
Has(checker.Compare(contract with { SemanticId = "incorrect/v1" }, candidate, target, [proof]),
    IpDiagnosticCodes.SemanticMismatch);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "sum"
        ? p with { Type = new HwBitVectorType(17) } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "lhs"
        ? p with { Direction = HwPortDirection.Output } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "lhs"
        ? p with { ClockDomain = "new-domain" } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with { Timing = new HwTimingContract(1, 1) },
    candidate, target, [proof]), IpDiagnosticCodes.TimingMismatch);
Has(checker.Compare(contract with { Timing = new HwTimingContract(0, 2) },
    candidate, target, [proof]), IpDiagnosticCodes.TimingMismatch);
Has(checker.Compare(contract with
{
    Reset = new HwResetContract("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0")
}, candidate, target, [proof]), IpDiagnosticCodes.ResetMismatch);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "lhs"
        ? p with { Kind = HwSignalKind.Channel } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.UnrepresentableHandshake);
Has(checker.Compare(contract with { Kind = HwModuleKind.Clocked },
    candidate, target, [proof]), IpDiagnosticCodes.UnrepresentableClockEdge);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "lhs"
        ? p with { Direction = HwPortDirection.InOut } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "lhs"
        ? p with { Type = p.Type with { FourState = true } } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "lhs"
        ? p with { Type = p.Type with { Signedness = HwSignedness.Mixed } } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with { Ports = [] },
    candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with
{
    Ports = Enumerable.Range(0, 257).Select(i =>
        new HwPortContract("oversized" + i, HwPortDirection.Output, new HwBitVectorType(8))).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "lhs"
        ? p with { ClockDomain = "implicit-clock" } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.UnrepresentableClockEdge);
Has(checker.Compare(contract with
{
    Ports = contract.Ports.Select(p => p.Name == "rhs"
        ? p with { Kind = HwSignalKind.Memory } : p).ToArray()
}, candidate, target, [proof]), IpDiagnosticCodes.UnrepresentableCollision);
Has(checker.Compare(contract with
{
    Memory = new HwMemoryContract(16, 16, 1, 1, 1, HwReadDuringWrite.OldData, "clk", false)
}, candidate, target, [proof]), IpDiagnosticCodes.UnrepresentableCollision);
Has(checker.Compare(contract, candidate with { LicenseSpdx = "UNKNOWN" }, target, [proof]),
    IpDiagnosticCodes.UnknownLicense);
Has(checker.Compare(contract, candidate, target with { Technology = "asic" }, [proof]),
    IpDiagnosticCodes.UnsupportedTarget);
Has(checker.Compare(contract, candidate, target with { ToolchainDigest = H('1') }, [proof]),
    IpDiagnosticCodes.UnsupportedTarget);
Has(checker.Compare(contract, candidate with { SourceDigest = H('1') }, target, [proof]),
    IpDiagnosticCodes.SourceMismatch);
Has(checker.Compare(contract, candidate with { Dependencies = [H('1')] }, target, [proof]),
    IpDiagnosticCodes.DependencyMismatch);
Has(checker.Compare(contract, candidate with { Version = "1.2.4" }, target, [proof]),
    IpDiagnosticCodes.ManifestMismatch);
Has(checker.Compare(contract, candidate with
{
    Qualification = candidate.Qualification! with { ManifestDigest = H('0') }
}, target, [proof]), IpDiagnosticCodes.ManifestMismatch);
Has(checker.Compare(contract, candidate with
{
    Qualification = candidate.Qualification! with
    {
        Manifest = manifest with { Dependencies = null! }
    }
}, target, [proof]), IpDiagnosticCodes.DependencyMismatch);
Has(checker.Compare(contract, candidate with
{
    Qualification = candidate.Qualification! with
    {
        Manifest = manifest with { EvidencePins = null! }
    }
}, target, [proof]), IpDiagnosticCodes.EvidenceMismatch);
Has(checker.Compare(contract with
{
    Ports = [null!]
}, candidate, target, [proof]), IpDiagnosticCodes.PortMismatch);
Has(checker.Compare(contract, candidate, target, [null!]),
    IpDiagnosticCodes.EvidenceMismatch);
Has(checker.Compare(contract, candidate, target, Enumerable.Repeat(proof, 129).ToArray()),
    IpDiagnosticCodes.EvidenceMismatch);

// The old IHardwareIpProvider.Resolve cannot take evidence: it MUST NOT qualify a core.
Code(IpDiagnosticCodes.EvidenceRequired, () => provider.Resolve(candidate, target));
Code(IpDiagnosticCodes.SourceMismatch, () => provider.Qualify(query, candidate, [proof]));
Code(IpDiagnosticCodes.CatalogMismatch, () => provider.Qualify(query,
    candidate with { Qualification = candidate.Qualification! with { ManifestDigest = H('0') } },
    [proof], bundle));
Code(IpDiagnosticCodes.EvidenceRequired, () => provider.Qualify(query, candidate, [], bundle));
Code(IpDiagnosticCodes.EvidenceUnverified,
    () => new LocalManifestIpProvider([json]).Qualify(query, candidate, [proof], bundle));
var resolved = provider.Qualify(query, candidate, [proof], bundle);
var mutatedInputPorts = candidate.ProvidedContract.Ports.Reverse().ToArray();
var reorderedCandidate = candidate with
{
    ProvidedContract = candidate.ProvidedContract with { Ports = mutatedInputPorts }
};
Check(checker.Compare(contract, reorderedCandidate, target, [proof]).Accepted,
    "same named ports remain exact across enumeration order");
var reorderedResult = provider.Qualify(query, reorderedCandidate, [proof], bundle);
Check(ReferenceEquals(reorderedResult.Candidate, candidate) &&
    reorderedResult.LockDigest == resolved.LockDigest,
    "resolve uses frozen catalog snapshot rather than caller-provided port order");
mutatedInputPorts[0] = mutatedInputPorts[0] with { Name = "tampered_after_resolve" };
Check(reorderedResult.Candidate.ProvidedContract.Ports.All(p => p.Name != "tampered_after_resolve"),
    "caller mutation after resolve cannot rewrite a qualified candidate");
Check(resolved.Candidate == candidate && resolved.LockDigest.Length == 64 &&
    resolved.WrapperModule == "adder_top", "qualified, evidence-bound local resolve");
Immutable(() => ((IList<HwEvidenceReference>)resolved.Evidence)[0] = proof with { Digest = H('0') });
Check(provider.Query(query).Count == 1 &&
    provider.Query(query)[0].ProvidedContract.Ports[0].Name == "lhs",
    "rejected mutations cannot poison a registered catalog");
Code(IpDiagnosticCodes.EvidenceRequired, () => IpProviderLockCodec.Create(
    manifest with { EvidencePins = [] }, []));
var locked = IpProviderLockCodec.Create(manifest, [proof]);
Check(IpProviderLockCodec.Digest(locked) == resolved.LockDigest, "reproducible lock digest");
var lockJson = IpProviderLockCodec.CanonicalJson(locked);
var parsedLock = IpProviderLockCodec.Parse(lockJson);
Check(IpProviderLockCodec.CanonicalJson(parsedLock) == lockJson &&
    IpProviderLockCodec.Digest(parsedLock) == resolved.LockDigest,
    "persisted lock parses and replays exact SHA-256");
IpProviderLockCodec.Verify(parsedLock, resolved.LockDigest, manifest, [proof]);
checks++;
Check(parsedLock.Dependencies is IList<IpDependencyPin> ld && ld.IsReadOnly &&
    parsedLock.Evidence is IList<HwEvidenceReference> le && le.IsReadOnly &&
    parsedLock.Provider.DependencyDigests is IList<string> lp && lp.IsReadOnly,
    "parsed provider-lock DTO is deeply read-only");
Code(IpDiagnosticCodes.LockMismatch, () =>
    IpProviderLockCodec.Parse(WithoutField(lockJson, "provider", "licenseSpdx")));
Code(IpDiagnosticCodes.LockMismatch, () =>
    IpProviderLockCodec.Parse(WithoutField(lockJson, "provider", "sourceDigest")));
Code(IpDiagnosticCodes.LockMismatch, () =>
    IpProviderLockCodec.Parse(WithoutField(lockJson, "target", "technology")));
Code(IpDiagnosticCodes.LockMismatch, () =>
    IpProviderLockCodec.Parse(WithoutField(lockJson, "evidence")));
Code(IpDiagnosticCodes.LockMismatch, () =>
    IpProviderLockCodec.Parse(lockJson.Replace("\"schemaVersion\":",
        "\"schemaVersion\":\"cwip.provider-lock/v1\",\"schemaVersion\":")));
Code(IpDiagnosticCodes.LockMismatch, () =>
    IpProviderLockCodec.Parse(lockJson.Replace("\"manifestDigest\":",
        "\"unrecognizedField\":0,\"manifestDigest\":")));
Immutable(() => ((IList<IpDependencyPin>)locked.Dependencies)[0] =
    new IpDependencyPin("malicious", "1.0.0", H('0')));
Immutable(() => ((IList<string>)locked.Provider.DependencyDigests)[0] = H('0'));
Immutable(() => ((IList<HwEvidenceReference>)locked.Evidence)[0] = proof with { Digest = H('0') });
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Digest(locked with
{
    Provider = locked.Provider with { Version = "latest" }
}));
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Digest(locked with
{
    Evidence = [proof with { Level = HwProofLevel.SyntaxOnly }]
}));
Code(IpDiagnosticCodes.EvidenceMismatch, () =>
    IpProviderLockCodec.Create(manifest, [null!]));
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Digest(
    locked with { Dependencies = [null!] }));
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Digest(
    locked with { Evidence = [null!] }));
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.CanonicalJson(null!));
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Digest(
    locked with { Dependencies = Enumerable.Repeat(locked.Dependencies[0], 257).ToArray() }));
var twoDependencyManifest = manifest with
{
    Dependencies = [new IpDependencyPin("fixture-gates", "2.1.0", dependencyDigest),
        new IpDependencyPin("auxiliary", "1.0.0", H('9'))]
};
var twoDependencyLock = IpProviderLockCodec.Create(twoDependencyManifest, [proof]);
Check(IpProviderLockCodec.Digest(twoDependencyLock) ==
    IpProviderLockCodec.Digest(twoDependencyLock with
    {
        Dependencies = twoDependencyLock.Dependencies.Reverse().ToArray()
    }), "canonical lock independent of dependency enumeration order");
IpProviderLockCodec.Verify(locked, resolved.LockDigest, manifest, [proof]);
checks++;
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Verify(
    locked with { Target = locked.Target with { Technology = "different" } },
    resolved.LockDigest, manifest, [proof]));
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Verify(
    locked with { Dependencies = [new IpDependencyPin("fixture-gates", "2.1.0", H('1'))] },
    resolved.LockDigest, manifest, [proof]));
Code(IpDiagnosticCodes.LockMismatch, () => IpProviderLockCodec.Verify(
    locked, H('1'), manifest, [proof]));
for (var i = 0; i < 10; i++)
{
    Check(IpLocalManifestCodec.CanonicalJson(parsed) == json &&
          IpLocalManifestCodec.Digest(parsed) == IpLocalManifestCodec.Digest(manifest) &&
          IpProviderLockCodec.Digest(IpProviderLockCodec.Create(parsed, [proof])) == resolved.LockDigest,
        "deterministic replay " + i);
}
var first = checker.Compare(contract with { Timing = new HwTimingContract(3, 2) },
    candidate with { SourceDigest = H('1') }, target with { Family = "wrong" }, []);
var second = checker.Compare(contract with { Timing = new HwTimingContract(3, 2) },
    candidate with { SourceDigest = H('1') }, target with { Family = "wrong" }, []);
Check(string.Join(",", first.Diagnostics.Select(d => d.Code)) ==
    string.Join(",", second.Diagnostics.Select(d => d.Code)), "stable ordered diagnostics");
var spy = new SpyAuthority();
var spyChecker = new FailClosedIpCompatibilityChecker(spy);
Has(spyChecker.Compare(contract with { SemanticId = "incorrect/v1" },
    candidate, target, [proof]), IpDiagnosticCodes.SemanticMismatch);
Check(spy.Calls == 0, "no external proof call with an invalid functional contract");
Has(spyChecker.Compare(contract, candidate, target, [proof with { Digest = H('1') }]),
    IpDiagnosticCodes.EvidenceMismatch);
Check(spy.Calls == 0, "no external proof call with malformed proof pins");
Console.WriteLine($"P11 local IP metadata + explicit synthetic authority: {checks} checks PASS. " +
    "NOT RTL equivalence, NOT real independent proof, NOT CPU instantiation.");

sealed class FixtureAuthority(HwEvidenceReference pinned) : IHardwareIpEvidenceAuthority
{
    public bool IsVerified(HwEvidenceReference evidence, IpLocalManifest manifest,
        HwTargetDescription target) =>
        evidence == pinned && manifest.EvidencePins.Count == 1 &&
        manifest.EvidencePins[0] == pinned &&
        target.ToolchainDigest == pinned.ToolchainDigest;
}

sealed class ThrowingAuthority : IHardwareIpEvidenceAuthority
{
    public bool IsVerified(HwEvidenceReference evidence, IpLocalManifest manifest,
        HwTargetDescription target) => throw new InvalidOperationException("Verifier unavailable.");
}

sealed class SpyAuthority : IHardwareIpEvidenceAuthority
{
    public int Calls { get; private set; }
    public bool IsVerified(HwEvidenceReference evidence, IpLocalManifest manifest,
        HwTargetDescription target)
    {
        Calls++;
        return true;
    }
}
