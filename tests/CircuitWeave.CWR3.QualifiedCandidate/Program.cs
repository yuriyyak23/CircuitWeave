using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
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
static async Task<(int ExitCode, string Output)> RunCliCaptured(string[] args)
{
    TextWriter prior = Console.Out;
    TextWriter priorError = Console.Error;
    using var capture = new StringWriter();
    Console.SetOut(capture);
    Console.SetError(capture);
    try { return (await CircuitWeave.Cli.Program.Main(args), capture.ToString()); }
    finally { Console.SetOut(prior); Console.SetError(priorError); }
}
static string Hash(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

const string SourceFile = "src/Scalar.cs";
const string HelperFile = "src/Hélper.cs";
const string CoreFile = "ref/System.Private.CoreLib.dll";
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
static CSharpCompilation Compile(IReadOnlyList<RoslynBindingCapturedFile> sources,
    IReadOnlyList<RoslynBindingCapturedFile> references, RoslynCscProfileV2? profile)
{
    SyntaxTree[] trees = sources.Select(f => CSharpSyntaxTree.ParseText(
        new UTF8Encoding(false, true).GetString(f.Bytes.Span),
        new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse,
            SourceCodeKind.Regular, preprocessorSymbols: profile?.Defines), f.RelativePath, Encoding.UTF8)).ToArray();
    return CSharpCompilation.Create(AssemblyName, trees,
        references.Select(f => MetadataReference.CreateFromImage(f.Bytes.ToArray())),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
            allowUnsafe: false, deterministic: true,
            nullableContextOptions: profile is null ? NullableContextOptions.Disable : NullableContextOptions.Enable));
}
static Fixture MakeFixture(bool multi = false, bool profiled = false)
{
    byte[] source = Encoding.UTF8.GetBytes(profiled
        ? Source.Replace("return lhs + rhs;", "return Helper.Sum(lhs, rhs);", StringComparison.Ordinal)
        : Source);
    byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
    var primary = new RoslynBindingCapturedFile(SourceFile, source);
    RoslynBindingCapturedFile[] sources = profiled
        ? [primary, new(HelperFile, Encoding.UTF8.GetBytes("""
            namespace Fixture;
            static class Helper
            {
            #if FIXTURE
                public static ulong Sum(ulong a, ulong b) { return a + b; }
            #endif
            }
            """)), new("src/AdditionalCompilerInput.cs", Encoding.UTF8.GetBytes("""
            namespace Fixture;
            internal static class AdditionalCompilerInput
            {
                internal static ulong Preserve(ulong value) => value;
            }
            """))]
        : [primary];
    var coreReference = new RoslynBindingCapturedFile(CoreFile, core);
    RoslynBindingCapturedFile[] references = profiled
        ? [coreReference, new("ref/System.Runtime.dll",
            File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll")))]
        : [coreReference];
    RoslynCscProfileV2? cscProfile = profiled
        ? new(RoslynCscProfileV2.SchemaId, "15.0", "enable", false, ["FIXTURE"],
            sources.Select(f => f.RelativePath).ToArray(), references.Select(f => f.RelativePath).ToArray(),
            ["/target:library", "/out:" + AssemblyName + ".dll", "/langversion:15.0",
                "/optimize+", "/deterministic+", "/unsafe-", "/checked-", "/nullable:enable",
                "/debug:portable", "/define:FIXTURE",
                .. references.Select(f => "/reference:" + f.RelativePath), .. sources.Select(f => f.RelativePath)],
            [], [], [], "11.0.100-rc.2.26504.105",
            Hash(File.ReadAllBytes(typeof(CSharpCompilation).Assembly.Location)))
        : null;
    CSharpCompilation csc = Compile(sources, references, cscProfile);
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
            sources.ToDictionary(f => f.RelativePath, f => Hash(f.Bytes.ToArray()), StringComparer.Ordinal)).CanonicalDigest;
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
            LanguageVersion = "15.0", HardwareLanguageProfile = profile, Backend = "circt-cli"
        },
        Bindings = multi ? [add, sub] : [add]
    };
    HwTargetDescription target = new("portable", "generic", "circt-cli",
        ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
    string roslyn = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
    var captured = new RoslynIndependentBindingCapture(manifest, target, AssemblyName,
        sources, references, pe.ToArray(), pdb.ToArray(), roslyn, cscProfile);
    var verifier = new RoslynIndependentBindingSourceVerifier(captured);
    var resolver = new HardwareBindingResolver(verifier);
    var closures = manifest.Bindings.ToDictionary(x => x.BindingId,
        x => verifier.Capture(x).Closure, StringComparer.Ordinal);
    IReadOnlyList<BindingResolutionResult> resolutions = multi
        ? resolver.ResolveAll(manifest, closures)
        : [resolver.Resolve(add, closures[add.BindingId])];
    Check(resolutions.Count == manifest.Bindings.Count &&
        resolutions.All(x => x.Verdict == HwAdmissionVerdict.Admitted),
        "every selected method/owned graph independently admitted by Roslyn/P02: " +
        string.Join(", ", resolutions.SelectMany(r => r.Diagnostics).Select(d => d.Code + " " + d.Message)));
    HardwareBindingsLock locked = new HardwareBindingLockWriter()
        .CreateLock(manifest, resolutions, target);
    HardwareBindingLockCodec.RequireCurrent(locked, manifest, resolutions, target);
    HwToolchainIdentity pins = new(manifest.Toolchain.SdkPin, "15.0", profile, "circt-cli", roslyn);
    var bounded = cscProfile is null
        ? new PinnedRoslynCandidateInputs(SourceFile, AssemblyName, source, core)
        : new PinnedRoslynCandidateInputs(captured, SourceFile);
    string selector = add.Source.Type + "." + add.Source.Member + "(" +
        string.Join(",", add.Source.ParameterTypes) + "):" + add.Source.ReturnType;
    HardwareCompilationRequest request = new(add, null,
        bounded.CreateRequest(pins, selector), closures[add.BindingId], target,
        new HardwareBackendOptions("circt-cli", "no-approved-native-tool",
            "generic", new Dictionary<string, string>()), "");
    return new(manifest, target, source, core, pe.ToArray(), pdb.ToArray(),
        verifier, bounded, locked, resolutions, request, sources, references, cscProfile);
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
static string[] CliArgs(Fixture f, string parent, string bridge, string sessions,
    int? metadataToken = null, byte[]? indexedPe = null, byte[]? indexedPdb = null,
    bool includeGeneratedSource = false)
{
    foreach (RoslynBindingCapturedFile file in f.Sources.Concat(f.References))
        WriteFile(bridge, file.RelativePath, file.Bytes.ToArray());
    byte[] pe = indexedPe ?? f.Pe;
    byte[] pdb = indexedPdb ?? f.Pdb;
    WriteFile(bridge, "compiler/output.pe", pe);
    WriteFile(bridge, "compiler/output.pdb", pdb);
    if (includeGeneratedSource)
        WriteFile(bridge, "generated/FixtureGenerator/Additional.g.cs",
            Encoding.UTF8.GetBytes("namespace Fixture; internal static class GeneratedMarker { }"));
    (string Path, string Role, byte[] Bytes)[] files =
    [
        .. f.Sources.Select(s => (s.RelativePath,
            s.RelativePath is SourceFile or "src/AdditionalCompilerInput.cs" ? "source" : "owned-body",
            s.Bytes.ToArray())),
        .. f.References.Select(r => (r.RelativePath, "metadata-only", r.Bytes.ToArray())),
        .. (includeGeneratedSource
            ? [("generated/FixtureGenerator/Additional.g.cs", "generated-source",
                Encoding.UTF8.GetBytes("namespace Fixture; internal static class GeneratedMarker { }"))]
            : Array.Empty<(string, string, byte[])>()),
        ("compiler/output.pe", "compiler-pe", pe),
        ("compiler/output.pdb", "compiler-pdb", pdb)
    ];
    var orderedFiles = files.OrderBy(x => x.Path, StringComparer.Ordinal).ToArray();
    var rows = orderedFiles;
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
            MetadataToken = metadataToken, TypeArguments = Array.Empty<string>(),
            MethodArguments = Array.Empty<string>()
        }).ToArray(),
        Chunks = new[]
        {
            new { Path = "segments/0001.jsonl", Sha256 = Hash(chunk).ToUpperInvariant(),
                Bytes = chunk.Length, Rows = files.Length }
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
    string nodeId = "Fixture|Synthetic";
    string workdir = Path.GetFullPath(bridge);
    var closureFiles = orderedFiles.Select((file, ordinal) => new CscClosureProfileV1.FileEntry(
        ordinal, nodeId,
        file.Role switch
        {
            "source" or "owned-body" => "csc-source",
            "generated-source" => "generator-source",
            "metadata-only" => "reference",
            "compiler-pe" => "compiler-pe",
            "compiler-pdb" => "compiler-pdb",
            _ => throw new InvalidOperationException("Unexpected synthetic row role.")
        }, file.Role, file.Path,
        Path.GetFullPath(Path.Combine(bridge, file.Path)), file.Path,
        file.Role switch
        {
            "compiler-pe" => "pe-output",
            "compiler-pdb" => "pdb-output",
            _ => file.Role
        }, file.Bytes.Length, Hash(file.Bytes))).ToArray();
    var commandTokens = new List<CscClosureProfileV1.CommandToken>
    {
        new(0, "/target:library", "option", null),
        new(1, "/deterministic+", "option", null)
    };
    foreach (int ordinal in Enumerable.Range(0, orderedFiles.Length))
    {
        var file = orderedFiles[ordinal];
        if (file.Role == "metadata-only")
            commandTokens.Add(new(commandTokens.Count, "/reference:" + file.Path, "reference", ordinal));
        else if (file.Role is "source" or "owned-body")
            commandTokens.Add(new(commandTokens.Count, file.Path, "source", ordinal));
    }
    string[] argv = commandTokens.Select(token => token.Token).ToArray();
    string compilerSha = Hash(File.ReadAllBytes(typeof(CSharpCompilation).Assembly.Location));
    var closureProfile = new CscClosureProfileV1.Profile(
        CscClosureProfileV1.Schema, "candidate-only", Hash(chunk), Hash(index), Hash(index), Hash(chunk),
        [new(nodeId, "primary", workdir, null,
            Hash(JsonSerializer.SerializeToUtf8Bytes(argv,
                new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })),
            commandTokens.ToArray())],
        closureFiles,
        orderedFiles.Select((file, ordinal) => (file, ordinal))
            .Where(x => x.file.Role == "generated-source")
            .Select(x => new CscClosureProfileV1.GeneratedEntry(nodeId, x.ordinal,
                x.file.Path, x.file.Path, x.file.Bytes.Length, Hash(x.file.Bytes))).ToArray(),
        [new(nodeId, compilerSha, Hash(Encoding.UTF8.GetBytes("synthetic-fixture-project")), null)],
        new("NotEstablished", "NotEstablished", "NotAdmitted"));
    var closureProfileFile = WritePinned(parent, "csc-closure-profile.json",
        JsonSerializer.SerializeToUtf8Bytes(closureProfile));
    string[] cli =
    [
        "pipeline", "qualified-candidate",
        "--request", request.Path, "--request-sha256", request.Sha,
        "--manifest", manifest.Path, "--approved-manifest-sha256", manifest.Sha,
        "--lock", locked.Path, "--lock-sha256", locked.Sha,
        "--index", indexFile.Path, "--index-sha256", indexFile.Sha,
        "--closure-sha256", Hash(chunk),
        "--bridge-workspace", bridge, "--assembly-name", AssemblyName,
        "--binding-id", f.Request.Binding.BindingId, "--sessions-root", sessions,
        "--csc-closure-profile", closureProfileFile.Path,
        "--csc-closure-profile-sha256", closureProfileFile.Sha
    ];
    if (f.CscProfile is null)
        return cli;
    var csc = WritePinned(parent, "csc-profile.json", JsonSerializer.SerializeToUtf8Bytes(f.CscProfile));
    return [.. cli, "--csc-profile", csc.Path, "--csc-profile-sha256", csc.Sha];
}
static string[] Replaced(string[] args, string key, string value)
{
    string[] updated = (string[])args.Clone();
    int pos = Array.IndexOf(updated, key);
    Check(pos >= 0, "test CLI option exists: " + key);
    updated[pos + 1] = value;
    return updated;
}
static string[] WithoutPair(string[] args, string key)
{
    string[] updated = (string[])args.Clone();
    int pos = Array.IndexOf(updated, key);
    Check(pos >= 0 && pos + 1 < updated.Length, "test CLI option pair exists: " + key);
    return [.. updated[..pos], .. updated[(pos + 2)..]];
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
            "real P02/Roslyn/frontend/validator + fixture backend yields candidate only: " +
            string.Join(", ", produced.Diagnostics.Select(d => d.Code + " " + d.Message)));
        HardwareBuildReceipt receipt = HardwareBuildReceiptCodec.Publish(session, "candidate",
            produced.Stages, false, produced.CandidateRtl!.Files);
        Check(receipt.TerminalState == "UnqualifiedCandidate" &&
            Hash(File.ReadAllBytes(receipt.Path)) == receipt.ReceiptSha256 &&
            HardwareBuildReceiptCodec.Publish(session, "candidate",
                produced.Stages, false, produced.CandidateRtl.Files).ReceiptSha256 ==
                receipt.ReceiptSha256, "immutable, exactly repeatable candidate observation");
        // Simulate source drift at the actual publication boundary. The callback
        // observes the private staged bytes, then the live source pin check fails.
        var guardedSession = host.SessionFactory.Create(sessionsRoot,
            single.Request.Source.Toolchain, sourceSha,
            HardwareBindingLockCodec.Sha256(single.Lock), single.Lock.TargetDigest);
        string liveSource = Path.Combine(root, "guarded-source.cs");
        File.WriteAllBytes(liveSource, single.Source);
        string sourcePin = Hash(single.Source);
        bool sawStaged = false, guardRefused = false;
        try
        {
            HardwareBuildReceiptCodec.PublishGuarded(guardedSession, "candidate", produced.Stages,
                false, produced.CandidateRtl.Files, () =>
                {
                    sawStaged = Directory.EnumerateFiles(guardedSession.WorkspaceRoot, ".cw-stage-*.tmp").Any();
                    File.AppendAllText(liveSource, "// drift");
                    if (Hash(File.ReadAllBytes(liveSource)) != sourcePin)
                        throw new InvalidDataException("simulated live source drift");
                });
        }
        catch (InvalidDataException) { guardRefused = true; }
        Check(sawStaged && guardRefused &&
            !Directory.EnumerateFiles(guardedSession.WorkspaceRoot, "stage-*.json").Any() &&
            Directory.EnumerateFiles(guardedSession.WorkspaceRoot, ".cw-stage-*.tmp").Count() == 1 &&
            File.Exists(receipt.Path) && Hash(File.ReadAllBytes(receipt.Path)) == receipt.ReceiptSha256,
            "post-staging source drift publishes no receipt, preserves temp and unrelated session");
        File.WriteAllBytes(liveSource, single.Source);
        HardwareBuildReceipt guardedReceipt = HardwareBuildReceiptCodec.PublishGuarded(
            guardedSession, "candidate", produced.Stages, false, produced.CandidateRtl.Files, () =>
            {
                if (Hash(File.ReadAllBytes(liveSource)) != sourcePin)
                    throw new InvalidDataException("live source drift");
            });
        Check(File.Exists(guardedReceipt.Path), "stable guarded publication succeeds");
        int repeatedGuardChecks = 0;
        HardwareBuildReceipt repeatedReceipt = HardwareBuildReceiptCodec.PublishGuarded(
            guardedSession, "candidate", produced.Stages, false, produced.CandidateRtl.Files, () =>
            {
                repeatedGuardChecks++;
                if (Hash(File.ReadAllBytes(liveSource)) != sourcePin)
                    throw new InvalidDataException("live source drift");
            });
        Check(repeatedGuardChecks == 1 && repeatedReceipt.Path == guardedReceipt.Path &&
            repeatedReceipt.ReceiptSha256 == guardedReceipt.ReceiptSha256,
            "repeated guarded publication revalidates inputs and preserves identical immutable receipt");
        bool retryDriftRefused = false;
        try
        {
            HardwareBuildReceiptCodec.PublishGuarded(guardedSession, "candidate", produced.Stages,
                false, produced.CandidateRtl.Files, () => throw new InvalidDataException("live source drift"));
        }
        catch (InvalidDataException) { retryDriftRefused = true; }
        Check(retryDriftRefused && Hash(File.ReadAllBytes(guardedReceipt.Path)) == guardedReceipt.ReceiptSha256,
            "an existing receipt does not bypass the live-input guard");
        File.WriteAllText(guardedReceipt.Path, "foreign receipt bytes");
        bool mutatedReceiptRefused = false;
        try
        {
            HardwareBuildReceiptCodec.PublishGuarded(guardedSession, "candidate", produced.Stages,
                false, produced.CandidateRtl.Files, () => { });
        }
        catch (InvalidOperationException) { mutatedReceiptRefused = true; }
        Check(mutatedReceiptRefused && File.ReadAllText(guardedReceipt.Path) == "foreign receipt bytes",
            "repeated guarded publication refuses and preserves a mutated existing receipt");
        var replacedSession = host.SessionFactory.Create(sessionsRoot,
            single.Request.Source.Toolchain, sourceSha,
            HardwareBindingLockCodec.Sha256(single.Lock), single.Lock.TargetDigest);
        string? replacedStage = null;
        bool replacementRefused = false;
        try
        {
            HardwareBuildReceiptCodec.PublishGuarded(replacedSession, "candidate", produced.Stages,
                false, produced.CandidateRtl.Files, () =>
                {
                    replacedStage = Directory.EnumerateFiles(replacedSession.WorkspaceRoot, ".cw-stage-*.tmp").Single();
                    File.WriteAllText(replacedStage, "foreign bytes");
                });
        }
        catch (InvalidOperationException) { replacementRefused = true; }
        Check(replacementRefused && replacedStage is not null &&
            File.ReadAllText(replacedStage) == "foreign bytes" &&
            !Directory.EnumerateFiles(replacedSession.WorkspaceRoot, "stage-*.json").Any(),
            "modified temporary receipt refused and left untouched");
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

    string[] cliArgs = CliArgs(single, root, bridgeRoot, sessionsRoot);
    Check(await CircuitWeave.Cli.Program.Main(cliArgs) == 2,
        "production CLI requires approved native backend/tool pins and refuses fabricated RTL");
    Check(Directory.EnumerateFiles(sessionsRoot, "stage-*.json", SearchOption.AllDirectories).Any(),
        "unavailable backend still produces bounded immutable seven-stage Blocked receipt");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(cliArgs, "--approved-manifest-sha256",
        new string('a', 64))) == 2, "no external manifest approval = refusal");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(cliArgs, "--closure-sha256",
        new string('a', 64))) == 2, "stale independently expected source closure refused");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(cliArgs, "--request-sha256",
        new string('a', 64))) == 2, "changed request/backend/target pin refused");
    Check(await CircuitWeave.Cli.Program.Main(Replaced(cliArgs, "--lock-sha256",
        new string('a', 64))) == 2, "stale parent lock pin refused");
    // A fresh user-supplied hash for a mutated request is still NOT permission
    // to change the externally approved target/compiler/backend identity.
    string requestFile = cliArgs[Array.IndexOf(cliArgs, "--request") + 1];
    byte[] originalRequest = File.ReadAllBytes(requestFile);
    byte[] staleTargetRequest = JsonSerializer.SerializeToUtf8Bytes(single.Request with
    {
        Target = single.Target with { Name = "stale-target" }
    });
    File.WriteAllBytes(requestFile, staleTargetRequest);
    Check(await CircuitWeave.Cli.Program.Main(Replaced(cliArgs, "--request-sha256",
        Hash(staleTargetRequest))) == 2, "freshly hashed but unapproved target refused");

    // Correctly rehashed duplicate JSON fields are rejected before DTO construction.
    string duplicateJson = Encoding.UTF8.GetString(originalRequest)
        .Insert(1, "\"Binding\":null,");
    byte[] duplicate = Encoding.UTF8.GetBytes(duplicateJson);
    File.WriteAllBytes(requestFile, duplicate);
    Check(await CircuitWeave.Cli.Program.Main(Replaced(cliArgs, "--request-sha256",
        Hash(duplicate))) == 2, "rehashed duplicate request field refused");
    File.WriteAllBytes(requestFile, originalRequest);
    WriteFile(bridgeRoot, "src/Scalar.cs",
        Encoding.UTF8.GetBytes(Source.Replace("lhs + rhs", "lhs ^ rhs", StringComparison.Ordinal)));
    Check(await CircuitWeave.Cli.Program.Main(cliArgs) == 2,
        "source drift with intact self-hashed Bridge JSON refused");
    WriteFile(bridgeRoot, "src/Scalar.cs", single.Source);
    File.Delete(Path.Combine(bridgeRoot, "compiler", "output.pe"));
    Check(await CircuitWeave.Cli.Program.Main(cliArgs) == 2,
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
    Fixture profiled = MakeFixture(profiled: true);
    var profiledFrontend = new BoundedRoslynHardwareFrontend(profiled.Bounded)
        .Extract(profiled.Request.Source, profiled.Request.Binding);
    Check(profiledFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        profiledFrontend.SourceMaps.Any(origin =>
            origin.Path == HelperFile && origin.Role == HwSourceRole.DependencyBody),
        "cross-file HWIR records the actual owned dependency body origin");
    string v2Bridge = Path.Combine(root, "profiled-bridge");
    string v2Sessions = Path.Combine(root, "profiled-sessions");
    Directory.CreateDirectory(v2Bridge);
    Directory.CreateDirectory(v2Sessions);
    string[] v2Args = CliArgs(profiled, root, v2Bridge, v2Sessions, metadataToken: 0x06000001);
    Check(await CircuitWeave.Cli.Program.Main(WithoutPair(v2Args, "--csc-closure-profile")) == 2 &&
        !Directory.EnumerateFiles(v2Sessions, "stage-*.json", SearchOption.AllDirectories).Any(),
        "missing independent Csc closure sidecar pin blocks composition before stage publication");
    var composed = await RunCliCaptured(v2Args);
    Check(composed.ExitCode == 2, "qualified CLI never grants RTL acceptance");
    using (JsonDocument compositionReceipt = JsonDocument.Parse(composed.Output))
    {
        JsonElement sidecarAudit = compositionReceipt.RootElement.GetProperty("cscClosureProfile");
        Check(sidecarAudit.GetProperty("status").GetString() == "CandidateOnly" &&
            sidecarAudit.GetProperty("coreIndexSha256").GetString() ==
                v2Args[Array.IndexOf(v2Args, "--index-sha256") + 1] &&
            sidecarAudit.GetProperty("execution").GetString() == "NotEstablished" &&
            sidecarAudit.GetProperty("provenance").GetString() == "NotEstablished" &&
            sidecarAudit.GetProperty("admission").GetString() == "NotAdmitted",
            "CW-R3 receipt reports sidecar audit pin and preserves non-admission claims");
    }
    string generatedBridge = Path.Combine(root, "generated-bridge");
    string generatedSessions = Path.Combine(root, "generated-sessions");
    Directory.CreateDirectory(generatedBridge);
    Directory.CreateDirectory(generatedSessions);
    string[] generatedArgs = CliArgs(profiled, root, generatedBridge, generatedSessions,
        metadataToken: 0x06000001, includeGeneratedSource: true);
    var generatedRefusal = await RunCliCaptured(generatedArgs);
    Check(generatedRefusal.ExitCode == 2 &&
        generatedRefusal.Output.Contains("captured GeneratorDriver outputs require the separately pinned generated-source order and compiler re-emission profile", StringComparison.Ordinal) &&
        !Directory.EnumerateFiles(generatedSessions, "stage-*.json", SearchOption.AllDirectories).Any(),
        "staged generated-source role fails closed before CWR3 composition and stage publication: " +
        generatedRefusal.ExitCode + " " + generatedRefusal.Output);
    string stagePath = Directory.EnumerateFiles(v2Sessions, "stage-*.json", SearchOption.AllDirectories).Single();
    using (JsonDocument stageReceipt = JsonDocument.Parse(File.ReadAllBytes(stagePath)))
    {
        JsonElement stages = stageReceipt.RootElement.GetProperty("stages");
        Check(stages[(int)CompilationStage.HardwareIrValidation].GetProperty("status").GetString() == "Completed" &&
            stages[(int)CompilationStage.RtlEmission].GetProperty("status").GetString() == "Refused" &&
            stages[(int)CompilationStage.EvidencePromotion].GetProperty("status").GetString() == "NotRun",
            "pinned Csc v2 cross-file helper and two exact references reach the native backend refusal");
    }
    foreach (RoslynBindingCapturedFile file in profiled.Sources.Concat(profiled.References))
        Console.WriteLine($"CW-R3 v2 fixture {file.RelativePath} sha256={Hash(file.Bytes.ToArray())}");
    Console.WriteLine($"CW-R3 v2 fixture PE sha256={Hash(profiled.Pe)}; PDB sha256={Hash(profiled.Pdb)}");
    foreach (string pin in new[] { "--index-sha256", "--closure-sha256", "--request-sha256",
                 "--approved-manifest-sha256", "--lock-sha256", "--csc-profile-sha256",
                 "--csc-closure-profile-sha256" })
        Console.WriteLine($"CW-R3 v2 fixture {pin} {v2Args[Array.IndexOf(v2Args, pin) + 1]}");
    string closureProfilePath = v2Args[Array.IndexOf(v2Args, "--csc-closure-profile") + 1];
    byte[] closureProfileOriginal = File.ReadAllBytes(closureProfilePath);
    byte[] alteredClosureProfile = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(closureProfileOriginal)
        .Replace("\"Execution\":\"NotEstablished\"", "\"Execution\":\"Observed\"", StringComparison.Ordinal));
    Check(!closureProfileOriginal.AsSpan().SequenceEqual(alteredClosureProfile),
        "synthetic closure sidecar mutation changed the execution claim");
    File.WriteAllBytes(closureProfilePath, alteredClosureProfile);
    Check(await CircuitWeave.Cli.Program.Main(Replaced(v2Args, "--csc-closure-profile-sha256",
            Hash(alteredClosureProfile))) == 2 &&
        Directory.EnumerateFiles(v2Sessions, "stage-*.json", SearchOption.AllDirectories).Count() == 1,
        "freshly rehashed false execution claim is rejected by sidecar reader before composition");
    File.WriteAllBytes(closureProfilePath, closureProfileOriginal);
    JsonObject changedRoleProfile = JsonNode.Parse(closureProfileOriginal)!.AsObject();
    changedRoleProfile["Files"]!.AsArray()[0]!["Role"] = "unselected";
    byte[] unselectedRoleProfile = JsonSerializer.SerializeToUtf8Bytes(changedRoleProfile);
    File.WriteAllBytes(closureProfilePath, unselectedRoleProfile);
    Check(await CircuitWeave.Cli.Program.Main(Replaced(v2Args, "--csc-closure-profile-sha256",
            Hash(unselectedRoleProfile))) == 2 &&
        Directory.EnumerateFiles(v2Sessions, "stage-*.json", SearchOption.AllDirectories).Count() == 1,
        "freshly rehashed unselected compiler input role is refused before composition");
    File.WriteAllBytes(closureProfilePath, closureProfileOriginal);
    string profileFile = v2Args[Array.IndexOf(v2Args, "--csc-profile") + 1];
    RoslynCscProfileV2 reordered = profiled.CscProfile! with
    { SourcePaths = profiled.CscProfile!.SourcePaths.Reverse().ToArray() };
    byte[] staleProfile = JsonSerializer.SerializeToUtf8Bytes(reordered);
    File.WriteAllBytes(profileFile, staleProfile);
    Check(await CircuitWeave.Cli.Program.Main(v2Args) == 2 &&
        await CircuitWeave.Cli.Program.Main(Replaced(v2Args, "--csc-profile-sha256", Hash(staleProfile))) == 2 &&
        Directory.EnumerateFiles(v2Sessions, "stage-*.json", SearchOption.AllDirectories).Count() == 1,
        "altered profile and freshly rehashed reordered Csc inputs create no new staged receipt");
    Check(await CircuitWeave.Cli.Program.Main(CliArgs(profiled, root, v2Bridge, v2Sessions,
        metadataToken: 0x06000002)) == 2, "wrong MethodDef with fresh index pin is refused");
    Check(await CircuitWeave.Cli.Program.Main(CliArgs(profiled, root, v2Bridge, v2Sessions,
        indexedPe: [.. profiled.Pe, 0])) == 2, "altered PE with fresh closure pins is refused");
    Check(await CircuitWeave.Cli.Program.Main(CliArgs(profiled, root, v2Bridge, v2Sessions,
        indexedPdb: [.. profiled.Pdb, 0])) == 2, "altered PDB with fresh closure pins is refused");
    Check(Directory.EnumerateFiles(v2Sessions, "stage-*.json", SearchOption.AllDirectories).Count() == 1,
        "altered MethodDef/PE/PDB create no new staged receipt");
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
    HardwareCompilationRequest Request, IReadOnlyList<RoslynBindingCapturedFile> Sources,
    IReadOnlyList<RoslynBindingCapturedFile> References, RoslynCscProfileV2? CscProfile);

sealed class TestCandidateBackend : IHardwareBackend
{
    public string BackendId => "circt-cli";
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
