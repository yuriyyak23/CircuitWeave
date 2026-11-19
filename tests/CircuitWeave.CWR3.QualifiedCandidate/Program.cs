using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Bridge;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

static void Check(bool ok, string why)
{
    if (!ok) throw new InvalidOperationException("CW-R3 fixture: " + why);
}
static string Hash(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

const string SourceFile = "src/Scalar.cs";
const string AssemblyName = "Fixture.ScalarAssembly";
const string GitCommit = "0123456789abcdef0123456789abcdef01234567";
const string Source = """
    namespace Fixture;
    public static class Scalar
    {
        public static ulong Add(ulong lhs, ulong rhs) { return lhs + rhs; }
        public static ulong Sub(ulong lhs, ulong rhs) { return lhs - rhs; }
    }
    """;
static CSharpCompilation Compile(byte[] source, byte[] core)
{
    SyntaxTree tree = CSharpSyntaxTree.ParseText(new UTF8Encoding(false, true).GetString(source),
        new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse,
            SourceCodeKind.Regular), SourceFile, Encoding.UTF8);
    return CSharpCompilation.Create(AssemblyName, [tree],
        [MetadataReference.CreateFromImage(core)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
            allowUnsafe: false, deterministic: true,
            nullableContextOptions: NullableContextOptions.Disable));
}
static Fixture MakeFixture(bool multi = false)
{
    byte[] source = Encoding.UTF8.GetBytes(Source);
    byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
    CSharpCompilation csc = Compile(source, core);
    using MemoryStream pe = new();
    using MemoryStream pdb = new();
    var emit = csc.Emit(pe, pdb,
        options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
    Check(emit.Success, "real test-only Csc PE/PDB emission: " +
        string.Join("; ", emit.Diagnostics.Select(x => x.ToString())));
    string profile = multi ? HardwareBindingLockCodec.MultiBindingProfile : "hwp-scalar-v1";
    HardwareBindingEntry Binding(string name, string module, string id)
    {
        var method = csc.GetTypeByMetadataName("Fixture.Scalar")!.GetMembers(name)
            .OfType<IMethodSymbol>().Single();
        var identity = new HardwareBindingSource
        {
            Repository = "https://github.com/fixtures/Synthetic",
            Commit = GitCommit, Path = SourceFile, Assembly = AssemblyName,
            Type = "Fixture.Scalar", Member = name, MemberKind = "method",
            ParameterTypes = ["System.UInt64", "System.UInt64"], ReturnType = "System.UInt64",
            SourceDigest = Hash(source)
        };
        identity = identity with
        {
            SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(method,
                identity, identity.SourceDigest!)
        };
        string graph = new RoslynOwnedBodyClosureAnalyzer().Analyze(csc, method,
            new Dictionary<string, string> { [SourceFile] = Hash(source) }).CanonicalDigest;
        return new HardwareBindingEntry
        {
            BindingId = id, Revision = 1, Status = HwBindingStatus.Proposed,
            Source = identity,
            Hardware = new HardwareBindingHardware
            {
                ModuleName = module, Kind = "combinational", ResultWidth = 64,
                Signedness = "unsigned", Overflow = "wrap",
                LatencyCycles = 0, InitiationInterval = 1,
                SemanticId = RoslynIndependentBindingSourceVerifier.SemanticPrefix + graph
            },
            Implementation = new HardwareBindingImplementation { Kind = "extracted" },
            Policy = new HardwareBindingPolicy
            {
                LanguageProfile = profile, Target = "portable",
                RequiredLadder = ["exact-identity", "golden-vectors", "rtl-simulation", "negative-refusal"]
            },
            Evidence = []
        };
    }
    var add = Binding("Add", "scalar_add", "fixture.scalar.add.v1");
    var sub = Binding("Sub", "scalar_sub", "fixture.scalar.sub.v1");
    HardwareBindingsManifest manifest = new()
    {
        GeneratorTargetFramework = "net11.0",
        Toolchain = new HardwareBindingsToolchain
        {
            SdkPin = "11.0.100-rc.2.26504.105",
            LanguageVersion = "15.0", HardwareLanguageProfile = profile, Backend = "circt"
        },
        Bindings = multi ? [add, sub] : [add]
    };
    HwTargetDescription target = new("portable", "generic", "circt",
        ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
    string roslyn = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
    var captured = new RoslynIndependentBindingCapture(manifest, target, AssemblyName,
        [new RoslynBindingCapturedFile(SourceFile, source)],
        [new RoslynBindingCapturedFile("ref/System.Private.CoreLib.dll", core)],
        pe.ToArray(), pdb.ToArray(), roslyn);
    var verifier = new RoslynIndependentBindingSourceVerifier(captured);
    var resolver = new HardwareBindingResolver(verifier);
    var closures = manifest.Bindings.ToDictionary(x => x.BindingId,
        x => verifier.Capture(x).Closure, StringComparer.Ordinal);
    IReadOnlyList<BindingResolutionResult> resolutions = multi
        ? resolver.ResolveAll(manifest, closures)
        : [resolver.Resolve(add, closures[add.BindingId])];
    Check(resolutions.Count == manifest.Bindings.Count &&
        resolutions.All(x => x.Verdict == HwAdmissionVerdict.Admitted),
        "every selected method/owned graph independently admitted by Roslyn/P02");
    HardwareBindingsLock locked = new HardwareBindingLockWriter()
        .CreateLock(manifest, resolutions, target);
    HardwareBindingLockCodec.RequireCurrent(locked, manifest, resolutions, target);
    HwToolchainIdentity pins = new(manifest.Toolchain.SdkPin, "15.0", profile, "circt", roslyn);
    var bounded = new PinnedRoslynCandidateInputs(SourceFile, AssemblyName, source, core);
    string selector = add.Source.Type + "." + add.Source.Member + "(" +
        string.Join(",", add.Source.ParameterTypes) + "):" + add.Source.ReturnType;
    HardwareCompilationRequest request = new(add, null,
        bounded.CreateRequest(pins, selector), closures[add.BindingId], target,
        new HardwareBackendOptions("circt", "no-approved-native-tool",
            "generic", new Dictionary<string, string>()), "");
    return new(manifest, target, source, core, pe.ToArray(), pdb.ToArray(),
        verifier, bounded, locked, resolutions, request);
}
static void WriteFile(string root, string relative, byte[] content)
{
    string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllBytes(path, content);
}
static (string Path, string Sha) WritePinned(string parent, string name, byte[] bytes)
{
    string path = Path.Combine(parent, name);
    File.WriteAllBytes(path, bytes);
    return (path, Hash(bytes));
}
static string[] CliArgs(Fixture f, string parent, string bridge, string sessions)
{
    WriteFile(bridge, "src/Scalar.cs", f.Source);
    WriteFile(bridge, "ref/System.Private.CoreLib.dll", f.Core);
    WriteFile(bridge, "compiler/output.pe", f.Pe);
    WriteFile(bridge, "compiler/output.pdb", f.Pdb);
    var rows = new (string Path, string Role, byte[] Bytes)[]
    {
        ("src/Scalar.cs", "source", f.Source),
        ("ref/System.Private.CoreLib.dll", "metadata-only", f.Core),
        ("compiler/output.pe", "compiler-pe", f.Pe),
        ("compiler/output.pdb", "compiler-pdb", f.Pdb)
    }.OrderBy(x => x.Path, StringComparer.Ordinal).ToArray();
    byte[] chunk = Encoding.UTF8.GetBytes(string.Concat(rows.Select(x =>
        JsonSerializer.Serialize(new
        {
            x.Path, x.Role, Sha256 = Hash(x.Bytes).ToUpperInvariant(),
            Bytes = x.Bytes.Length
        }) + "\n")));
    WriteFile(bridge, "segments/0001.jsonl", chunk);
    byte[] index = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV2.Schema,
        Roots = f.Manifest.Bindings.Select(b => new
        {
            TypeName = b.Source.Type, MethodName = b.Source.Member,
            MetadataToken = (int?)null, TypeArguments = Array.Empty<string>(),
            MethodArguments = Array.Empty<string>()
        }).ToArray(),
        Chunks = new[]
        {
            new { Path = "segments/0001.jsonl", Sha256 = Hash(chunk).ToUpperInvariant(),
                Bytes = chunk.Length, Rows = rows.Length }
        },
        ClosureSha256 = Hash(chunk).ToUpperInvariant()
    });
    var request = WritePinned(parent, "request.json",
        JsonSerializer.SerializeToUtf8Bytes(f.Request));
    var manifest = WritePinned(parent, "approved-manifest.json",
        Encoding.UTF8.GetBytes(HardwareManifestCodec.CanonicalJson(f.Manifest)));
    var locked = WritePinned(parent, "lock.json",
        Encoding.UTF8.GetBytes(HardwareBindingLockCodec.CanonicalJson(f.Lock)));
    var indexFile = WritePinned(parent, "bridge-index.json", index);
    return
    [
        "pipeline", "qualified-candidate",
        "--request", request.Path, "--request-sha256", request.Sha,
        "--manifest", manifest.Path, "--approved-manifest-sha256", manifest.Sha,
        "--lock", locked.Path, "--lock-sha256", locked.Sha,
        "--index", indexFile.Path, "--index-sha256", indexFile.Sha,
        "--closure-sha256", Hash(chunk),
        "--bridge-workspace", bridge, "--assembly-name", AssemblyName,
        "--binding-id", f.Request.Binding.BindingId, "--sessions-root", sessions
    ];
}
static string[] Replaced(string[] args, string key, string value)
{
    string[] updated = (string[])args.Clone();
    int pos = Array.IndexOf(updated, key);
    Check(pos >= 0, "test CLI option exists: " + key);
    updated[pos + 1] = value;
    return updated;
}

string root = Path.Combine(Path.GetTempPath(), "cw-r3-" + Guid.NewGuid().ToString("N"));
string bridgeRoot = Path.Combine(root, "bridge");
string sessionsRoot = Path.Combine(root, "sessions");
Directory.CreateDirectory(bridgeRoot);
Directory.CreateDirectory(sessionsRoot);
try
{
    Fixture single = MakeFixture();
    Check(single.Lock.SchemaVersion == HardwareBindingLockCodec.SchemaVersion,
        "legacy singleton lock schema unchanged");
    var deniedWithoutVerifier = new HardwareBindingResolver()
        .Resolve(single.Request.Binding, single.Resolutions[0].OwnedSourceClosure!);
    Check(deniedWithoutVerifier.Verdict == HwAdmissionVerdict.Refused,
        "original P02 resolver missing authority refuses");

    // A deliberately fake backend tests Coordinator *candidate semantics*, not CIRCT.
    using (var host = ProductionCompilerComposition.CreateQualified(
        single.Bounded, single.Verifier, new TestCandidateBackend()))
    {
        string sourceSha = single.Request.Source.SourceInputsDigest!;
        var session = host.SessionFactory.Create(sessionsRoot,
            single.Request.Source.Toolchain, sourceSha,
            HardwareBindingLockCodec.Sha256(single.Lock), single.Lock.TargetDigest);
        HardwareCompilationRequest input = single.Request with
        {
            BindingLock = single.Lock, Manifest = single.Manifest,
            Session = session, VerificationWorkspace = session.WorkspaceRoot
        };
        HardwareCandidateResearchResult produced = await host.Coordinator.ResearchCandidateAsync(input);
        Check(produced.Status == HardwareCandidateStatus.Candidate &&
            produced.CandidateRtl?.Accepted == true &&
            produced.Stages[(int)CompilationStage.RtlEmission].Status == CompilationStageStatus.Completed &&
            produced.Stages[(int)CompilationStage.EvidencePromotion].Status == CompilationStageStatus.NotRun,
            "real P02/Roslyn/frontend/validator + fixture backend yields candidate only");
        HardwareBuildReceipt receipt = HardwareBuildReceiptCodec.Publish(session, "candidate",
            produced.Stages, false, produced.CandidateRtl.Files);
        Check(receipt.TerminalState == "UnqualifiedCandidate" &&
            Hash(File.ReadAllBytes(receipt.Path)) == receipt.ReceiptSha256 &&
            HardwareBuildReceiptCodec.Publish(session, "candidate",
                produced.Stages, false, produced.CandidateRtl.Files).ReceiptSha256 ==
                receipt.ReceiptSha256, "immutable, exactly repeatable candidate observation");
        var accepted = await host.Coordinator.CompileAsync(input);
        Check(!accepted.Accepted && accepted.CandidateRtl is null &&
            accepted.Stages[(int)CompilationStage.BindingAuthorization].Status ==
                CompilationStageStatus.Refused,
            "fake Accepted backend never bypasses Verified/P06/P02");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        bool canceled = false;
        try { await host.Coordinator.ResearchCandidateAsync(input, cancel.Token); }
        catch (OperationCanceledException) { canceled = true; }
        Check(canceled, "cancellation never creates receipt/evidence");
    }

    string[] args = CliArgs(single, root, bridgeRoot, sessionsRoot);
    Check(await CircuitWeave.Cli.Program.Main(args) == 2,
        "production CLI requires approved native backend/tool pins and refuses fabricated RTL");
    Check(Directory.EnumerateFiles(sessionsRoot, "stage-*.json", SearchOption.AllDirectories).Any(),
        "unavailable backend still produces bounded immutable seven-stage Blocked receipt");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(args, "--approved-manifest-sha256",
        new string('a', 64))) == 2, "no external manifest approval = refusal");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(args, "--closure-sha256",
        new string('a', 64))) == 2, "stale independently expected source closure refused");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(args, "--request-sha256",
        new string('a', 64))) == 2, "changed request/backend/target pin refused");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(args, "--lock-sha256",
        new string('a', 64))) == 2, "stale parent lock pin refused");
    // A fresh user-supplied hash for a mutated request is still NOT permission
    // to change the externally approved target/compiler/backend identity.
    string requestFile = args[Array.IndexOf(args, "--request") + 1];
    byte[] originalRequest = File.ReadAllBytes(requestFile);
    byte[] staleTargetRequest = JsonSerializer.SerializeToUtf8Bytes(single.Request with
    {
        Target = single.Target with { Name = "stale-target" }
    });
    File.WriteAllBytes(requestFile, staleTargetRequest);
    Check(await CircuitWeave.Cli.Program.Main(Replaced(args, "--request-sha256",
        Hash(staleTargetRequest))) == 2, "freshly hashed but unapproved target refused");

    // Correctly rehashed duplicate JSON fields are rejected before DTO construction.
    string duplicateJson = Encoding.UTF8.GetString(originalRequest)
        .Insert(1, "\\\"Binding\\\":null,");
    byte[] duplicate = Encoding.UTF8.GetBytes(duplicateJson);
    File.WriteAllBytes(requestFile, duplicate);
    Check(await CircuitWeave.Cli.Program.Main(Replaced(args, "--request-sha256",
        Hash(duplicate))) == 2, "rehashed duplicate request field refused");
    File.WriteAllBytes(requestFile, originalRequest);
    WriteFile(bridgeRoot, "src/Scalar.cs",
        Encoding.UTF8.GetBytes(Source.Replace("lhs + rhs", "lhs ^ rhs", StringComparison.Ordinal)));
    Check(await CircuitWeave.Cli.Program.Main(args) == 2,
        "source drift with intact self-hashed Bridge JSON refused");
    WriteFile(bridgeRoot, "src/Scalar.cs", single.Source);
    File.Delete(Path.Combine(bridgeRoot, "compiler", "output.pe"));
    Check(await CircuitWeave.Cli.Program.Main(args) == 2,
        "missing compiled PE cannot be replaced by Bridge Candidate status");

    Fixture multi = MakeFixture(multi: true);
    Check(multi.Lock.SchemaVersion == HardwareBindingLockCodec.MultiBindingSchemaVersion &&
        multi.Lock.Bindings.Count == 2, "v0.3 lock includes every parent independently");
    HardwareBindingLockCodec.RequireCurrent(multi.Lock, multi.Manifest,
        multi.Resolutions, multi.Target);
    bool stale = false;
    try
    {
        var changed = multi.Resolutions.ToArray();
        changed[1] = changed[1] with { OwnedSourceClosure = changed[1].OwnedSourceClosure! with
        { OwnedBodyGraphDigest = new string('a', 64) } };
        HardwareBindingLockCodec.RequireCurrent(multi.Lock, multi.Manifest, changed, multi.Target);
    }
    catch (HardwareBindingLockException ex)
    {
        stale = ex.Code == HardwareBindingLockDiagnosticCodes.StaleLock;
    }
    Check(stale, "changing second parent's graph invalidates entire v0.3 lock");
    var forged = multi.Target with { Name = "stale-target" };
    stale = false;
    try { HardwareBindingLockCodec.RequireCurrent(multi.Lock, multi.Manifest,
        multi.Resolutions, forged); }
    catch (HardwareBindingLockException) { stale = true; }
    Check(stale, "target drift invalidates complete v0.3 lock");
    string multibridge = Path.Combine(root, "multi-bridge");
    Directory.CreateDirectory(multibridge);
    string[] multiArgs = CliArgs(multi, root, multibridge, sessionsRoot);
    Check(await CircuitWeave.Cli.Program.Main(multiArgs) == 2,
        "multi-lock fully revalidated, unqualified frontend/native emission remains Blocked");
    Console.WriteLine("CW-R3: real Roslyn PE/PDB + P02 multi-lock + Core CLI staged receipt fixture checks completed");
    Console.WriteLine("native CIRCT/Golden attestation/P06 acceptance: NotRun (fixture backend is synthetic)");
}
finally
{
    Directory.Delete(root, recursive: true); // Test-owned isolated workspace only.
}

sealed record Fixture(HardwareBindingsManifest Manifest, HwTargetDescription Target,
    byte[] Source, byte[] Core, byte[] Pe, byte[] Pdb,
    RoslynIndependentBindingSourceVerifier Verifier, PinnedRoslynCandidateInputs Bounded,
    HardwareBindingsLock Lock, IReadOnlyList<BindingResolutionResult> Resolutions,
    HardwareCompilationRequest Request);

sealed class TestCandidateBackend : IHardwareBackend
{
    public string BackendId => "circt";
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string text = "module synthetic_only(input logic a, output logic b); assign b = a; endmodule\n";
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
            .ToLowerInvariant();
        return Task.FromResult(new HardwareBackendResult(true,
            [new RtlSourceFile("candidate/synthetic_only.sv", text, hash)], [], null));
    }
}
