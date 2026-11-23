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
    RoslynSandboxLimits? limits = null) => new(
        profile ?? Blob("profile/csc.json", "{}"),
        sources ?? [Blob("sources/a.cs", "class A {}")],
        references ?? [Blob("references/System.Runtime.dll", "reference-bytes")],
        analyzers ?? [Blob("analyzers/generator.dll", "generator-bytes")],
        additional ?? [Blob("additional/input.txt", "additional")],
        new("roslyn", Sha("roslyn"u8)), new("runtime", Sha("runtime"u8)),
        new("driver", Sha("driver"u8)), limits ?? Limits());

RoslynGeneratorSandboxRequest original = Request();
Check(original.RequestDigest.Length == 64, "request has canonical SHA-256 digest");
byte[] mutable = Encoding.UTF8.GetBytes("class A {}");
RoslynSandboxBlob frozen = new("sources/a.cs", mutable, Sha(mutable));
mutable[0] = 0;
Check(Encoding.UTF8.GetString(frozen.Bytes) == "class A {}", "blob copies input bytes");
byte[] escaped = frozen.Bytes;
escaped[0] = 0;
Check(Encoding.UTF8.GetString(frozen.Bytes) == "class A {}", "blob getter returns a copy");
Check(Request(limits: Limits() with { MaxProcesses = 63 }).RequestDigest != original.RequestDigest,
    "resource limits participate in request digest");
Check(Request(additional: [Blob("additional/changed.txt", "changed")]).RequestDigest != original.RequestDigest,
    "additional file bytes participate in request digest");

Refuse(() => new RoslynSandboxBlob("../outside.cs", "x"u8, Sha("x"u8)), "path traversal refused");
Refuse(() => new RoslynSandboxBlob("sources/a.cs", "x"u8, Sha("y"u8)), "altered input hash refused");
Refuse(() => Request(sources: []), "missing source closure refused");
Refuse(() => Request(references: []), "missing reference closure refused");
Refuse(() => Request(sources: [Blob("references/source.cs", "x")]), "role path mismatch refused");
Refuse(() => Request(additional: [Blob("additional/same.txt", "x"), Blob("additional/same.txt", "y")]),
    "duplicate sandbox path refused");
Refuse(() => Request(limits: Limits() with { MaxCpuQuotaMicros = 100_001 }), "invalid CPU bound refused");
Refuse(() => Request(limits: Limits() with { MaxOutputBytes = 0 }), "missing output bound refused");
Refuse(() => Request(sources: RepeatOneSource(2049)), "unbounded source enumerator is count-limited");

RoslynGeneratedSource generated = new("Generated.g.cs", "namespace G;"u8, Sha("namespace G;"u8));
RoslynGeneratorSandboxResult valid = Result(original, [generated]);
RoslynSandboxValidation validation = RoslynSandboxReceiptVerifier.Validate(original, valid);
Check(validation.StructurallyConsistent && validation.Diagnostics.Contains("ReceiptStructureValidButIssuerAndExecutionUnverified"),
    "receipt only reports structural consistency and keeps trust caveat");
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
    request.Limits.MaxWallTimeMilliseconds, 100, true, true, true);
