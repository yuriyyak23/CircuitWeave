using System.Security.Cryptography;
using System.Text;
using CircuitWeave.RoslynSandbox;

int assertions = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    assertions++;
    Console.WriteLine("PASS: " + name);
}

string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
RoslynSandboxBlob Blob(string path, string text)
{
    byte[] bytes = Encoding.UTF8.GetBytes(text);
    return new RoslynSandboxBlob(path, bytes, Sha(bytes));
}
RoslynSandboxLimits Limits() => new(50_000, 100_000, 1L << 30, 64, 30_000, 128, 16L << 20, 4L << 20);
RoslynGeneratorSandboxRequest Request(
    RoslynSandboxBlob? profile = null,
    IEnumerable<RoslynSandboxBlob>? sources = null,
    IEnumerable<RoslynSandboxBlob>? references = null,
    IEnumerable<RoslynSandboxBlob>? analyzers = null,
    IEnumerable<RoslynSandboxBlob>? additional = null,
    RoslynSandboxLimits? limits = null,
    IEnumerable<RoslynSandboxBlob>? embeddedFiles = null,
    IEnumerable<RoslynSandboxBlob>? analyzerDependencies = null) => new(
        profile ?? Blob("profile/csc.json", "{}"),
        sources ?? [Blob("sources/a.cs", "class A {}")],
        references ?? [Blob("references/System.Runtime.dll", "reference-bytes")],
        analyzers ?? [Blob("analyzers/generator.dll", "generator-bytes")],
        additional ?? [Blob("additional/input.txt", "additional")],
        new("roslyn", Sha("roslyn"u8)), new("runtime", Sha("runtime"u8)),
        new("driver", Sha("driver"u8)), limits ?? Limits(), embeddedFiles: embeddedFiles,
        analyzerDependencies: analyzerDependencies);

RoslynGeneratorSandboxRequest original = Request();
Check(original.RequestDigest.Length == 64, "request has canonical SHA-256 digest");
byte[] mutable = Encoding.UTF8.GetBytes("class A {}");
RoslynSandboxBlob frozen = new("sources/a.cs", mutable, Sha(mutable));
mutable[0] = 0;
Check(Encoding.UTF8.GetString(frozen.Bytes) == "class A {}", "blob copies input bytes");
byte[] escaped = frozen.Bytes;
escaped[0] = 0;
Check(Encoding.UTF8.GetString(frozen.Bytes) == "class A {}", "blob getter returns a copy");
using (MemoryStream copiedToStream = new MemoryStream())
{
    frozen.WriteTo(copiedToStream);
    Check(Encoding.UTF8.GetString(copiedToStream.ToArray()) == "class A {}", "blob writes frozen bytes without exposing mutable backing storage");
}
byte[] emptyBytes = [];
RoslynSandboxBlob emptySource = new("sources/empty.cs", emptyBytes, Sha(emptyBytes));
RoslynGeneratorSandboxRequest emptySourceRequest = Request(sources: [emptySource]);
Check(emptySource.Length == 0 && emptySource.Bytes.Length == 0 &&
    emptySourceRequest.Sources[0].Sha256 == Sha(ReadOnlySpan<byte>.Empty),
    "zero-byte source remains a pinned input blob");
Check(Request(limits: Limits() with { MaxProcesses = 63 }).RequestDigest != original.RequestDigest,
    "resource limits participate in request digest");
Check(Request(additional: [Blob("additional/changed.txt", "changed")]).RequestDigest != original.RequestDigest,
    "additional file bytes participate in request digest");
Check(Request(embeddedFiles: [Blob("embedded/source.cs", "embedded-one")]).RequestDigest !=
    Request(embeddedFiles: [Blob("embedded/source.cs", "embedded-two")]).RequestDigest,
    "embedded-source payload bytes participate in request digest");
Check(Request(analyzerDependencies: [Blob("analyzer-dependencies/packages/dep.dll", "dependency-one")]).RequestDigest !=
    Request(analyzerDependencies: [Blob("analyzer-dependencies/packages/dep.dll", "dependency-two")]).RequestDigest,
    "analyzer dependency bytes participate in request digest");
RoslynSandboxBlob globalConfig = new("analyzer-configs/build.globalconfig",
    "is_global = true\nbuild_property.FeatureFlag = enabled\n"u8, Sha("is_global = true\nbuild_property.FeatureFlag = enabled\n"u8),
    @"C:\work\obj\Build.globalconfig");
RoslynGeneratorSandboxRequest configured = new(original.Profile, original.Sources, original.References,
    original.Analyzers, original.AdditionalFiles, original.Roslyn, original.Runtime, original.Driver,
    original.Limits, [globalConfig]);
Check(configured.AnalyzerConfigs.Single().VirtualPath == @"C:\work\obj\Build.globalconfig" &&
    configured.RequestDigest != original.RequestDigest,
    "analyzer-config bytes and original virtual path participate in frozen v3 request");
RoslynGeneratorSandboxRequest transportRequest = new(configured.Profile, configured.Sources,
    configured.References, configured.Analyzers, configured.AdditionalFiles, configured.Roslyn,
    configured.Runtime, configured.Driver, configured.Limits, configured.AnalyzerConfigs,
    [Blob("embedded/source.cs", "class Embedded {}")]);
RoslynSandboxBlob dependency = Blob("analyzer-dependencies/packages/dep.dll", "dependency-image");
transportRequest = new(transportRequest.Profile, transportRequest.Sources, transportRequest.References,
    transportRequest.Analyzers, transportRequest.AdditionalFiles, transportRequest.Roslyn, transportRequest.Runtime,
    transportRequest.Driver, transportRequest.Limits, transportRequest.AnalyzerConfigs,
    transportRequest.EmbeddedFiles, [dependency]);
byte[] transportDocument = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(transportRequest);
RoslynGeneratorSandboxRequest decodedTransport = RoslynGeneratorSandboxRequestJsonV2.Read(
    transportDocument, Sha(transportDocument));
Check(decodedTransport.RequestDigest == transportRequest.RequestDigest &&
      decodedTransport.AnalyzerConfigs.Single().VirtualPath == @"C:\work\obj\Build.globalconfig" &&
      decodedTransport.EmbeddedFiles.Single().Sha256 == transportRequest.EmbeddedFiles.Single().Sha256 &&
      decodedTransport.AnalyzerDependencies.Single().Sha256 == dependency.Sha256,
    "canonical request document round-trips every frozen category, original virtual path, limits and request digest");
bool legacyTransportRefusedDependency = false;
try { _ = RoslynGeneratorSandboxRequestJsonV1.SerializeCanonical(transportRequest); }
catch (InvalidOperationException) { legacyTransportRefusedDependency = true; }
Check(legacyTransportRefusedDependency,
    "legacy v1 transport refuses to silently drop analyzer dependency inputs");
RecordingSandboxHost recordingHost = new RecordingSandboxHost();
bool requestReachedHost = false;
try { _ = await recordingHost.ExecuteDocumentAsync(transportDocument, Sha(transportDocument)); }
catch (NotSupportedException) { requestReachedHost = true; }
Check(requestReachedHost && recordingHost.Request?.RequestDigest == transportRequest.RequestDigest,
    "host document adapter must pass only a decoded, digest-verified immutable request to the configured sandbox host");
bool rejectedTamperedTransport = false;
try
{
    System.Text.Json.Nodes.JsonObject tamperedTransport = System.Text.Json.Nodes.JsonNode.Parse(transportDocument)!.AsObject();
    tamperedTransport["requestDigest"] = new string('0', 64);
    byte[] tamperedBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(tamperedTransport);
    _ = RoslynGeneratorSandboxRequestJsonV2.Read(tamperedBytes, Sha(tamperedBytes));
}
catch (InvalidDataException) { rejectedTamperedTransport = true; }
Check(rejectedTamperedTransport,
    "request document must refuse modified content even when a caller supplies a matching outer SHA");
bool rejectedTransportOuterSha = false;
try { _ = RoslynGeneratorSandboxRequestJsonV2.Read(transportDocument, new string('0', 64)); }
catch (InvalidDataException) { rejectedTransportOuterSha = true; }
Check(rejectedTransportOuterSha, "request document must enforce an independent external SHA pin");
Check(Request(sources: [new RoslynSandboxBlob("sources/a.cs", "class A {}"u8, Sha("class A {}"u8), @"C:\work\src\A.cs")]).Sources[0].VirtualPath == @"C:\work\src\A.cs",
    "source virtual path survives request freezing");
Check(Request(profile: Blob("profile/csc.json", "{\"AssemblyName\":\"Fixture.One\"}" )).RequestDigest !=
    Request(profile: Blob("profile/csc.json", "{\"AssemblyName\":\"Fixture.Two\"}" )).RequestDigest,
    "compiler assembly identity participates in frozen request digest");
Check(Request(profile: Blob("profile/csc.json", "{\"Features\":[\"X=one\"]}" )).RequestDigest !=
    Request(profile: Blob("profile/csc.json", "{\"Features\":[\"X=two\"]}" )).RequestDigest,
    "Csc parse feature profile bytes participate in frozen request digest");

Refuse(() => new RoslynSandboxBlob("../outside.cs", "x"u8, Sha("x"u8)), "path traversal refused");
Refuse(() => new RoslynSandboxBlob("sources/a.cs", "x"u8, Sha("y"u8)), "altered input hash refused");
Refuse(() => Request(sources: []), "missing source closure refused");
Refuse(() => Request(references: []), "missing reference closure refused");
Refuse(() => Request(sources: [Blob("references/source.cs", "x")]), "role path mismatch refused");
Refuse(() => Request(analyzerDependencies: [Blob("analyzers/dependency.dll", "x")]), "analyzer dependency role path mismatch refused");
Refuse(() => Request(additional: [Blob("additional/same.txt", "x"), Blob("additional/same.txt", "y")]),
    "duplicate sandbox path refused");
Check(Request(limits: Limits() with { MaxCpuQuotaMicros = 800_000 }).Limits.MaxCpuQuotaMicros == 800_000,
    "eight-core generator budget is accepted and remains request-bound");
Refuse(() => Request(limits: Limits() with { MaxCpuQuotaMicros = 800_001 }), "CPU budget above eight cores is refused");
Refuse(() => Request(limits: Limits() with { MaxCpuQuotaMicros = 1_000_000, MaxCpuPeriodMicros = 100_000 }),
    "CPU budget above the period-scaled eight-core bound is refused");
Refuse(() => Request(limits: Limits() with { MaxOutputBytes = 0 }), "missing output bound refused");
Refuse(() => Request(sources: RepeatOneSource(2049)), "unbounded source enumerator is count-limited");

RoslynSandboxBlob analyzer = original.Analyzers.Single();
RoslynGeneratedSource generated = new("Generated.g.cs", "namespace G;"u8, Sha("namespace G;"u8),
    "Fixture.Generator::Fixture.Generator", analyzer.SandboxRelativePath, analyzer.Sha256);
RoslynGeneratorSandboxResult valid = Result(original, [generated]);
RoslynSandboxValidation validation = RoslynSandboxReceiptVerifier.Validate(original, valid);
Check(validation.StructurallyConsistent && validation.Diagnostics.Contains("ReceiptStructureValidButIssuerAndExecutionUnverified"),
    "receipt only reports structural consistency and keeps trust caveat");
Check(validation.EvidenceLevel == "StructuralOnly" && validation.Execution == "NotEstablished" &&
    validation.Admission == "NotAdmitted",
    "structurally valid worker output has explicit non-authoritative execution/admission state");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [new RoslynGeneratedSource("Generated.g.cs", "namespace G;"u8, Sha("namespace G;"u8),
        "Fixture.Other::Fixture.Generator", analyzer.SandboxRelativePath, Sha("wrong analyzer"u8))])).Refused,
    "generated-source lineage must refer to the exact analyzer bytes in the frozen request");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { NetworkDenied = false })).Refused,
    "network control missing refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { CgroupAttachedBeforeExec = false })).Refused,
    "pre-exec cgroup attestation missing refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { DriverPinSha256 = Sha("wrong"u8) })).Refused,
    "driver pin drift refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { MemoryMaxBytes = original.Limits.MaxMemoryBytes + 1 })).Refused,
    "resource limit exceeding request refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { CgroupHierarchyComplete = false })).Refused,
    "incomplete cgroup hierarchy refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { CgroupHierarchySha256 = "bad" })).Refused,
    "missing/invalid cgroup hierarchy digest refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { HostBudgetAttestationSha256 = "bad" })).Refused,
    "missing/invalid host budget attestation digest refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { EffectiveCpuQuotaMicros = original.Limits.MaxCpuQuotaMicros + 1 })).Refused,
    "effective CPU budget exceeding child/request refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { EffectiveCpuPeriodMicros = 0 })).Refused,
    "invalid effective CPU period refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { EffectiveMemoryMaxBytes = original.Limits.MaxMemoryBytes + 1 })).Refused,
    "effective memory budget exceeding child/request refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { EffectivePidsMax = original.Limits.MaxProcesses + 1 })).Refused,
    "effective PID budget exceeding child/request refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { MemoryCurrentBytes = valid.Receipt.EffectiveMemoryMaxBytes + 1 })).Refused,
    "memory.current above effective ceiling refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { MemoryOomKillEventsAfter = 1 })).Refused,
    "child cgroup OOM-kill event drift refuses receipt");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], receipt: valid.Receipt with { CpuQuotaMicros = long.MaxValue, CpuPeriodMicros = long.MaxValue })).Refused,
    "overflowing CPU receipt values refuse safely");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], timedOut: true)).Refused, "timeout result is not structurally successful");
Check(RoslynSandboxReceiptVerifier.Validate(original,
    Result(original, [generated], requestDigest: Sha("wrong"u8))).Refused, "request digest drift refuses receipt");

Console.WriteLine($"ROSLYN SANDBOX CONTRACT TESTS PASS ({assertions})");

void Refuse(Action action, string name)
{
    try { action(); }
    catch (ArgumentException) { Check(true, name); return; }
    throw new InvalidOperationException("FAIL: " + name);
}

IEnumerable<RoslynSandboxBlob> RepeatOneSource(int count)
{
    RoslynSandboxBlob one = Blob("sources/a.cs", "x");
    for (int i = 0; i < count; i++) yield return one;
}

RoslynGeneratorSandboxResult Result(RoslynGeneratorSandboxRequest request,
    IEnumerable<RoslynGeneratedSource> sources,
    RoslynSandboxIsolationReceipt? receipt = null, bool timedOut = false,
    string? requestDigest = null)
{
    receipt ??= Receipt(request);
    return new RoslynGeneratorSandboxResult(requestDigest ?? request.RequestDigest, 0, timedOut, false,
        Sha("stdout"u8), Sha("stderr"u8), sources, receipt);
}

RoslynSandboxIsolationReceipt Receipt(RoslynGeneratorSandboxRequest request) => new(
    RoslynSandboxReceiptVerifier.ReceiptSchema, request.RequestDigest,
    request.Roslyn.Sha256, request.Runtime.Sha256, request.Driver.Sha256,
    "test-host", "test-kernel", true, true, true, true, true, true,
    true, true, true, true, true, true, true, true, true,
    request.Limits.MaxCpuQuotaMicros, request.Limits.MaxCpuPeriodMicros,
    request.Limits.MaxMemoryBytes, request.Limits.MaxProcesses,
    request.Limits.MaxWallTimeMilliseconds, 100, true, true, true)
{
    CgroupHierarchyComplete = true,
    CgroupHierarchySha256 = Sha("visible-cgroup-chain"u8),
    HostBudgetAttestationSha256 = Sha("trusted-host-budget-attestation"u8),
    EffectiveCpuQuotaMicros = request.Limits.MaxCpuQuotaMicros,
    EffectiveCpuPeriodMicros = request.Limits.MaxCpuPeriodMicros,
    EffectiveMemoryMaxBytes = request.Limits.MaxMemoryBytes,
    EffectivePidsMax = request.Limits.MaxProcesses,
    MemoryCurrentBytes = 100,
    MemoryOomKillEventsBefore = 0,
    MemoryOomKillEventsAfter = 0
};

sealed class RecordingSandboxHost : IRoslynGeneratorSandboxHost
{
    public RoslynGeneratorSandboxRequest? Request { get; private set; }
    public Task<RoslynGeneratorSandboxResult> ExecuteAsync(RoslynGeneratorSandboxRequest request,
        CancellationToken cancellationToken = default)
    {
        Request = request;
        return Task.FromException<RoslynGeneratorSandboxResult>(new NotSupportedException());
    }
}
