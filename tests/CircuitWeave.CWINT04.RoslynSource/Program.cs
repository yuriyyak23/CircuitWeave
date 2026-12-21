using System.Security.Cryptography;
using System.Text;
using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

// Real Roslyn re-compilation on actual test bytes. NOT Golden repository or RTL proof.
static class Program
{
    private const string PathName = "src/Scalar.cs";
    private const string AssemblyName = "Fixture.ScalarAssembly";
    private const string GitCommit = "0123456789abcdef0123456789abcdef01234567";
    private const string Code = """
        namespace Fixture;
        public static class Scalar
        {
            public static ulong Add(ulong lhs, ulong rhs) { return lhs + rhs; }
            public static ulong Sub(ulong lhs, ulong rhs) { return lhs - rhs; }
            public static ulong Add(ulong lhs) { return lhs; }
        }
        """;

    private static int checks;
    private static void Check(bool b, string description)
    {
        checks++;
        if (!b) throw new Exception("FAIL CWINT04: " + description);
    }

    private static string Sha(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static (CSharpCompilation Compilation, byte[] Pe, byte[] Pdb) Compile(
        byte[] source, byte[] reference)
    {
        string text = new UTF8Encoding(false, true).GetString(source);
        SyntaxTree syntax = CSharpSyntaxTree.ParseText(text,
            new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse,
                SourceCodeKind.Regular), PathName, Encoding.UTF8);
        CSharpCompilation compiled = CSharpCompilation.Create(AssemblyName, [syntax],
            [MetadataReference.CreateFromImage(reference)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
                allowUnsafe: false, deterministic: true,
                nullableContextOptions: NullableContextOptions.Disable));
        using MemoryStream pe = new();
        using MemoryStream pdb = new();
        EmitResult result = compiled.Emit(pe, pdb,
            options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        Check(result.Success, "real Roslyn fixture PE/PDB emit: " +
            string.Join(";", result.Diagnostics.Select(x => x.ToString())));
        return (compiled, pe.ToArray(), pdb.ToArray());
    }

    private static string RoslynVersion =>
        typeof(CSharpCompilation).Assembly.GetName().Version?.ToString()
        ?? throw new Exception("No Roslyn assembly version.");

    private sealed record Fixture(HardwareBindingsManifest Manifest, HwTargetDescription Target,
        byte[] Source, byte[] CoreLibrary, byte[] Pe, byte[] Pdb,
        RoslynIndependentBindingCapture Capture, IReadOnlyList<HardwareBindingEntry> Bindings);

    private static HardwareBindingEntry MakeBinding(CSharpCompilation compilation,
        byte[] source, string name, string module, string bindingId, string profile,
        IReadOnlyDictionary<string, string>? capturedSourcePins = null)
    {
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture.Scalar")!
            .GetMembers(name).OfType<IMethodSymbol>()
            .Single(x => x.Parameters.Length == 2);
        string digest = Sha(source);
        string selectedPath = method.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath;
        HardwareBindingSource selected = new()
        {
            Repository = "https://github.com/fixtures/Synthetic",
            Commit = GitCommit, Path = selectedPath, Assembly = AssemblyName,
            Type = "Fixture.Scalar", Member = name, MemberKind = "method",
            ParameterTypes = ["System.UInt64", "System.UInt64"],
            ReturnType = "System.UInt64", GenericArity = 0,
            SourceDigest = digest
        };
        selected = selected with
        {
            SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
                method, selected, digest)
        };
        Dictionary<string, string> treePins = new(StringComparer.Ordinal)
        {
            [selectedPath] = digest
        };
        if (capturedSourcePins is not null)
            treePins = capturedSourcePins.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        string graph = new RoslynOwnedBodyClosureAnalyzer()
            .Analyze(compilation, method, treePins).CanonicalDigest;
        return new HardwareBindingEntry
        {
            BindingId = bindingId, Revision = 1, Status = HwBindingStatus.Proposed,
            Source = selected,
            Hardware = new HardwareBindingHardware
            {
                ModuleName = module, Kind = "combinational",
                SemanticId = RoslynIndependentBindingSourceVerifier.SemanticPrefix + graph,
                ResultWidth = 64, Signedness = "unsigned", Overflow = "wrap",
                LatencyCycles = 0, InitiationInterval = 1
            },
            Implementation = new HardwareBindingImplementation { Kind = "extracted" },
            Policy = new HardwareBindingPolicy
            {
                LanguageProfile = profile, Target = "portable",
                RequiredLadder =
                ["exact-identity", "golden-vectors", "rtl-simulation", "negative-refusal"]
            },
            Evidence = []
        };
    }

    private static Fixture NewFixture(bool multi = false, string? sourceText = null)
    {
        byte[] source = Encoding.UTF8.GetBytes(sourceText ?? Code);
        byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
        (CSharpCompilation Compilation, byte[] Pe, byte[] Pdb) compiled = Compile(source, core);
        string profile = multi
            ? HardwareBindingLockCodec.MultiBindingProfile : "hwp-scalar-v1";
        HardwareBindingEntry add = MakeBinding(compiled.Compilation, source, "Add",
            "scalar_add", "fixture.scalar.add.v1", profile);
        HardwareBindingEntry sub = MakeBinding(compiled.Compilation, source, "Sub",
            "scalar_sub", "fixture.scalar.sub.v1", profile);
        HardwareBindingsManifest manifest = new()
        {
            GeneratorTargetFramework = "net11.0",
            Toolchain = new HardwareBindingsToolchain
            {
                SdkPin = "11.0.100-rc.2.26504.105", LanguageVersion = "15.0",
                HardwareLanguageProfile = profile, Backend = "circt"
            },
            Bindings = multi ? [add, sub] : [add]
        };
        HwTargetDescription target = new("portable", "generic", "circt",
            ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
        RoslynIndependentBindingCapture capture = new(manifest, target, AssemblyName,
            [new RoslynBindingCapturedFile(PathName, source)],
            [new RoslynBindingCapturedFile("ref/System.Private.CoreLib.dll", core)],
            compiled.Pe, compiled.Pdb, RoslynVersion);
        return new(manifest, target, source, core, compiled.Pe, compiled.Pdb,
            capture, manifest.Bindings);
    }

    private static void Refuse(string code, Action run)
    {
        try { run(); }
        catch (IndependentBindingSourceRefusal ex)
        {
            Check(ex.Code == code, "expected " + code + ", got " + ex.Code + ": " + ex.Message);
            return;
        }
        throw new Exception("Expected refusal " + code);
    }

    private static void LockStale(Action run)
    {
        try { run(); }
        catch (HardwareBindingLockException ex)
        {
            Check(ex.Code == HardwareBindingLockDiagnosticCodes.StaleLock,
                "stale lock should fail with HWB0206");
            return;
        }
        throw new Exception("Expected stale lock.");
    }

    private static void ResolveRefuses(string code, Func<BindingResolutionResult> run)
    {
        BindingResolutionResult result = run();
        Check(result.Verdict == HwAdmissionVerdict.Refused &&
            result.Diagnostics.Any(d => d.Code == code), "P02 must refuse: " + code);
    }

    private static RoslynIndependentBindingCapture Capture(Fixture f,
        HardwareBindingsManifest? manifest = null, byte[]? source = null,
        byte[]? pe = null, byte[]? pdb = null, byte[]? core = null,
        HwTargetDescription? target = null, string? roslynVersion = null)
        => new(manifest ?? f.Manifest, target ?? f.Target, AssemblyName,
            [new RoslynBindingCapturedFile(PathName, source ?? f.Source)],
            [new RoslynBindingCapturedFile("ref/System.Private.CoreLib.dll", core ?? f.CoreLibrary)],
            pe ?? f.Pe, pdb ?? f.Pdb, roslynVersion ?? RoslynVersion);

    // Two independent source roots, a third source-owned helper and full
    // in-memory PE/PDB emission from explicit v2 Csc options. Each root is
    // independently selected, rebound and checked against a v0.3 multi-lock.
    // These are local test compilation bytes, NOT Golden task-time Csc receipts.
    private static void RunV2ProfileMatrix()
    {
        const string subPath = "src/Sub.cs";
        const string helperPath = "src/Helpers.cs";
        byte[] sourceA = Encoding.UTF8.GetBytes("""
            namespace Fixture;
            public static partial class Scalar
            {
            #if FEATURE
                public static ulong Add(ulong lhs, ulong rhs) { return Helpers.Sum(lhs, rhs); }
            #else
                public static ulong Add(ulong lhs, ulong rhs) { return lhs ^ rhs; }
            #endif
            }
            """);
        byte[] sourceB = Encoding.UTF8.GetBytes("""
            namespace Fixture;
            public static partial class Scalar
            {
                public static ulong Sub(ulong lhs, ulong rhs) { return lhs - rhs; }
            }
            """);
        byte[] helperSource = Encoding.UTF8.GetBytes("""
            namespace Fixture;
            public static class Helpers
            {
                public static ulong Sum(ulong lhs, ulong rhs) { return lhs + rhs; }
            }
            """);
        byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
        string[] scalePaths = Enumerable.Range(0, 126)
            .Select(i => $"src/Scale{i:D3}.cs").ToArray();
        byte[][] scaleContents = Enumerable.Range(0, 126)
            .Select(i => Encoding.UTF8.GetBytes(
                $"namespace Fixture; internal static class Scale{i:D3} {{ internal const int Value = {i}; }}"))
            .ToArray();
        string[] sourcePaths = [PathName, subPath, helperPath, .. scalePaths];
        byte[][] contents = [sourceA, sourceB, helperSource, .. scaleContents];
        CSharpParseOptions parse = new(LanguageVersion.Preview, DocumentationMode.Parse,
            SourceCodeKind.Regular, preprocessorSymbols: ["FEATURE"]);
        SyntaxTree[] trees = sourcePaths.Select((p, i) =>
            CSharpSyntaxTree.ParseText(
                new UTF8Encoding(false, true).GetString(contents[i]), parse, p, Encoding.UTF8))
            .ToArray();
        List<RoslynBindingCapturedFile> referenceFiles =
        [new("ref/System.Private.CoreLib.dll", core)];
        for (int i = 0; i < 128; i++)
        {
            string name = $"Fixture.ScaleReference{i:D3}";
            string path = $"ref/ScaleReference{i:D3}.dll";
            byte[] referenceSource = Encoding.UTF8.GetBytes(
                $"namespace ScaleReference{i:D3}; public sealed class Marker {{ }}");
            SyntaxTree referenceTree = CSharpSyntaxTree.ParseText(
                new UTF8Encoding(false, true).GetString(referenceSource),
                new CSharpParseOptions(LanguageVersion.Preview),
                $"src/ScaleReference{i:D3}.cs", Encoding.UTF8);
            CSharpCompilation referenceCompilation = CSharpCompilation.Create(name,
                [referenceTree], [MetadataReference.CreateFromImage(core)],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Release, deterministic: true));
            using MemoryStream referencePe = new();
            EmitResult referenceEmit = referenceCompilation.Emit(referencePe);
            Check(referenceEmit.Success, $"scale metadata reference {i} emits: " +
                string.Join(";", referenceEmit.Diagnostics.Select(d => d.ToString())));
            referenceFiles.Add(new(path, referencePe.ToArray()));
        }
        MetadataReference[] metadata = referenceFiles.Select(reference =>
            MetadataReference.CreateFromImage(ImmutableArray.CreateRange(reference.Bytes.ToArray())))
            .ToArray();
        CSharpCompilation compiled = CSharpCompilation.Create(AssemblyName, trees,
            metadata,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
                allowUnsafe: false, deterministic: true,
                nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream peStream = new();
        using MemoryStream pdbStream = new();
        EmitResult emit = compiled.Emit(peStream, pdbStream,
            options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        Check(emit.Success, "v2 real PE/PDB multi-source Roslyn emission: " +
            string.Join(";", emit.Diagnostics));
        byte[] frozenPe = peStream.ToArray();
        byte[] frozenPdb = pdbStream.ToArray();
        Dictionary<string, string> pins = sourcePaths.Select((p, i) => (p, hash: Sha(contents[i])))
            .ToDictionary(x => x.p, x => x.hash, StringComparer.Ordinal);
        string languageProfile = HardwareBindingLockCodec.MultiBindingProfile;
        HardwareBindingEntry add = MakeBinding(compiled, sourceA, "Add",
            "v2_add", "fixture.v2.add", languageProfile, pins);
        HardwareBindingEntry sub = MakeBinding(compiled, sourceB, "Sub",
            "v2_sub", "fixture.v2.sub", languageProfile, pins);
        HardwareBindingsManifest manifest = new()
        {
            GeneratorTargetFramework = "net11.0",
            Toolchain = new HardwareBindingsToolchain
            {
                SdkPin = "11.0.100-rc.2.26504.105", LanguageVersion = "15.0",
                HardwareLanguageProfile = languageProfile, Backend = "circt"
            },
            Bindings = [add, sub]
        };
        HwTargetDescription target = new("portable", "generic", "circt",
            ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
        List<string> args = new List<string>
        {
            "/target:library", "/out:" + AssemblyName + ".dll", "/langversion:15.0",
            "/optimize+", "/deterministic+", "/unsafe-", "/checked-",
            "/nullable:enable", "/debug:portable", "/define:FEATURE"
        };
        args.AddRange(referenceFiles.Select(reference => "/reference:" + reference.RelativePath));
        args.AddRange(sourcePaths);
        string[] referencePaths = referenceFiles.Select(reference => reference.RelativePath).ToArray();
        RoslynCscProfileV2 profile = new RoslynCscProfileV2(
            RoslynCscProfileV2.SchemaId, "15.0", "enable", false,
            ["FEATURE"], sourcePaths, referencePaths, args,
            [], [], [], manifest.Toolchain.SdkPin,
            Sha(File.ReadAllBytes(typeof(CSharpCompilation).Assembly.Location)));
        RoslynBindingCapturedFile[] capturedSources = sourcePaths
            .Select((path, index) => new RoslynBindingCapturedFile(path, contents[index]))
            .ToArray();
        RoslynBindingCapturedFile[] references = referenceFiles.ToArray();
        RoslynIndependentBindingCapture NewCapture(
            RoslynCscProfileV2? chosen = null,
            HardwareBindingsManifest? m = null,
            byte[]? pe = null, byte[]? pdb = null,
            RoslynBindingCapturedFile[]? sources = null)
            => new(m ?? manifest, target, AssemblyName, sources ?? capturedSources,
                references, pe ?? frozenPe, pdb ?? frozenPdb,
                RoslynVersion, chosen ?? profile);

        RoslynIndependentBindingSourceVerifier verifier = new RoslynIndependentBindingSourceVerifier(NewCapture());
        IndependentBindingSourceVerification a = verifier.Capture(add);
        IndependentBindingSourceVerification b = verifier.Capture(sub);
        Check(a.PrimaryAssembly.Sha256 == Sha(frozenPe) &&
            b.Closure.PrimaryPdbDigest == Sha(frozenPdb),
            "two independent roots re-emit exact PE/PDB from a 129-source/129-reference profile");
        Console.WriteLine($"CW-INT-04 bounded profile: sources={sourcePaths.Length}; references={referencePaths.Length}; roots=2; PE={Sha(frozenPe)}; PDB={Sha(frozenPdb)}");
        Check(a.OwnedBodyReferences.Count == 1 &&
            a.OwnedBodyReferences.Single().Sha256 == Sha(helperSource) &&
            b.OwnedBodyReferences.Count == 0,
            "selected root A owns helper source while root B has independent closure");
        Check(a.Closure.CompilerInputsDigest == b.Closure.CompilerInputsDigest &&
            a.Closure.OwnedBodyGraphDigest != b.Closure.OwnedBodyGraphDigest,
            "same ordered Csc inputs but independent source-owned method graphs");
        HardwareBindingResolver resolver = new HardwareBindingResolver(verifier);
        IReadOnlyList<BindingResolutionResult> resolved = resolver.ResolveAll(manifest,
            new Dictionary<string, HwSourceClosure>(StringComparer.Ordinal)
            {
                [add.BindingId] = a.Closure,
                [sub.BindingId] = b.Closure
            });
        Check(resolved.Count == 2 &&
            resolved.All(x => x.Verdict == HwAdmissionVerdict.Admitted),
            "two v2 profile roots independently admitted under existing P02");
        HardwareBindingsLock locked = new HardwareBindingLockWriter()
            .CreateLock(manifest, resolved, target);
        Check(locked.SchemaVersion == HardwareBindingLockCodec.MultiBindingSchemaVersion,
            "v2 Csc profile remains strict v0.3 multi-lock, no v0.1 downgrade");
        HardwareBindingLockCodec.RequireCurrent(locked, manifest, resolved, target);

        // Misstated observed argv/flags are rejected before compilation.
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with
            {
                CscArguments = [..args, "/warnaserror+"]
            }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { SourcePaths = [PathName, helperPath, subPath] }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { ReferencePaths = referencePaths.Reverse().ToArray() }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { GeneratorPaths = ["generator.dll"] }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { AnalyzerPaths = ["analyzer.dll"] }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { GeneratedSourcePaths = ["generated/G.cs"] }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { CheckOverflow = true }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { LanguageVersion = "14.0" }));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(profile with { SdkPin = "11.0.unpinned" }));

        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(NewCapture(
                profile with { RoslynAssemblySha256 = new string('f', 64) }))
                .Capture(add));

        // Correctly restated but incorrect -define changes the compiled binary.
        List<string> alternateArgs = args.Select(x =>
            x == "/define:FEATURE" ? "/define:OTHER" : x).ToList();
        RoslynCscProfileV2 alternate = profile with
        {
            Defines = ["OTHER"], CscArguments = alternateArgs
        };
        Refuse(IndependentBindingSourceDiagnosticCodes.PePdbMismatch,
            () => new RoslynIndependentBindingSourceVerifier(NewCapture(alternate)).Capture(add));

        byte[] alteredPdb = (byte[])frozenPdb.Clone();
        alteredPdb[^1] ^= 1;
        Refuse(IndependentBindingSourceDiagnosticCodes.PePdbMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                NewCapture(pdb: alteredPdb)).Capture(add));
        byte[] alteredHelper = Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(helperSource).Replace("lhs + rhs", "lhs ^ rhs"));
        RoslynBindingCapturedFile[] alteredHelperSources = capturedSources
            .Select((file, index) => index == 2
                ? new RoslynBindingCapturedFile(helperPath, alteredHelper)
                : file)
            .ToArray();
        Refuse(IndependentBindingSourceDiagnosticCodes.PePdbMismatch,
            () => new RoslynIndependentBindingSourceVerifier(NewCapture(sources:
                alteredHelperSources)).Capture(add));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => NewCapture(sources: [capturedSources[0], capturedSources[1]]));

        HardwareBindingEntry wrongHelper = add with
        {
            Hardware = add.Hardware with
            {
                SemanticId = RoslynIndependentBindingSourceVerifier.SemanticPrefix +
                    new string('0', 64)
            }
        };
        HardwareBindingsManifest wrongHelperManifest = manifest with { Bindings = [wrongHelper, sub] };
        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                NewCapture(m: wrongHelperManifest)).Capture(wrongHelper));
        HardwareBindingEntry wrongPort = add with
        {
            Hardware = add.Hardware with { ResultWidth = 32 }
        };
        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                NewCapture(m: manifest with { Bindings = [wrongPort, sub] }))
                .Capture(wrongPort));
        HardwareBindingEntry wrongClock = add with
        {
            Hardware = add.Hardware with { Clock = "clk" }
        };
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                NewCapture(m: manifest with { Bindings = [wrongClock, sub] }))
                .Capture(wrongClock));
        HardwareBindingEntry wrongTarget = add with
        {
            Policy = add.Policy with { Target = "other" }
        };
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                NewCapture(m: manifest with { Bindings = [wrongTarget, sub] }))
                .Capture(wrongTarget));
        BindingResolutionResult staleRef = resolved[1] with
        {
            OwnedSourceClosure = resolved[1].OwnedSourceClosure! with
            { CompilerInputsDigest = new string('e', 64) }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(locked,
            manifest, [resolved[0], staleRef], target));
        Console.WriteLine("CW-INT-04 v2 explicit options / two-root Roslyn matrix: PASS; " +
            "synthetic source, actual runtime PE/PDB, NOT original Golden.");
    }

    public static void Main()
    {
        Fixture single = NewFixture();
        HardwareBindingEntry add = single.Bindings.Single();
        RoslynIndependentBindingSourceVerifier verifier = new RoslynIndependentBindingSourceVerifier(single.Capture);
        IndependentBindingSourceVerification verified = verifier.Capture(add);
        Check(verified.PrimaryAssembly.Sha256 == Sha(single.Pe) &&
            verified.Closure.PrimaryPdbDigest == Sha(single.Pdb),
            "independent byte-identical portable PE/PDB");
        Check(verified.SourceFile.Sha256 == Sha(single.Source) &&
            verified.MetadataReferences.Single().Sha256 == Sha(single.CoreLibrary),
            "source and metadata parent input bytes");
        Check(verified.Closure.CompilerInputsDigest is { Length: 64 } &&
            verified.Closure.OwnedBodyGraphDigest is { Length: 64 },
            "pinned complete Csc input and source call graph");
        HardwareBindingResolver resolver = new HardwareBindingResolver(verifier);
        BindingResolutionResult resolved = resolver.Resolve(add, verified.Closure);
        Check(resolved.Verdict == HwAdmissionVerdict.Admitted &&
            resolved.ResolvedSource!.SymbolDigest == add.Source.SymbolDigest,
            "actual exact method from independently compiled assembly is admitted under existing P02: " +
            string.Join(", ", resolved.Diagnostics.Select(d => d.Code + " " + d.Message)));
        HardwareBindingsLock locked = new HardwareBindingLockWriter()
            .CreateLock(single.Manifest, [resolved], single.Target);
        Check(locked.SchemaVersion == HardwareBindingLockCodec.SchemaVersion &&
            locked.Bindings.Single().Status == "proposed",
            "legacy scalar snapshot remains proposed and v0.1");
        HardwareBindingLockCodec.RequireCurrent(locked, single.Manifest, [resolved], single.Target);

        // Refusal of forged lock parents and wrong reader-side pins.
        ResolveRefuses(IndependentBindingSourceDiagnosticCodes.UnpinnedCapture,
            () => resolver.Resolve(add, verified.Closure with
            { CompilerInputsDigest = new string('f', 64) }));
        ResolveRefuses(IndependentBindingSourceDiagnosticCodes.UnpinnedCapture,
            () => resolver.Resolve(add, verified.Closure with
            { MetadataOnlyReferenceDigests = [new string('a', 64)] }));
        ResolveRefuses(BindingResolutionDiagnosticCodes.MissingOwnedBody,
            () => resolver.Resolve(add, verified.Closure with
            {
                BodyReferenceDigests = [verified.Closure.PrimaryAssemblyDigest]
            }));

        // PE/PDB are recompiled from pinned source+Csc/metadata bytes: a SHA string
        // or a Bridge fact cannot substitute for a different physical binary.
        byte[] badPe = (byte[])single.Pe.Clone();
        badPe[badPe.Length / 2] ^= 1;
        Refuse(IndependentBindingSourceDiagnosticCodes.PePdbMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, pe: badPe)).Capture(add));
        byte[] badPdb = (byte[])single.Pdb.Clone();
        badPdb[badPdb.Length / 2] ^= 1;
        Refuse(IndependentBindingSourceDiagnosticCodes.PePdbMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, pdb: badPdb)).Capture(add));

        byte[] changedSource = Encoding.UTF8.GetBytes(Code.Replace("lhs + rhs", "lhs ^ rhs"));
        Refuse(IndependentBindingSourceDiagnosticCodes.PePdbMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, source: changedSource)).Capture(add));
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, roslynVersion: "0.0.0.0")).Capture(add));

        // Method with identical member name but wrong declaring assembly/signature
        // is independently rejected instead of resolving by selected ID.
        HardwareBindingEntry forgedAssembly = add with
        {
            Source = add.Source with { Assembly = "Other.Assembly" }
        };
        HardwareBindingsManifest forgedManifest = single.Manifest with { Bindings = [forgedAssembly] };
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: forgedManifest,
                    target: single.Target with
                    {
                        ToolchainDigest = HardwareBindingLockCodec.ComputeToolchainDigest(forgedManifest)
                    })).Capture(forgedAssembly));
        // Even if the caller also changes the manifest, a forged source hash
        // cannot pass the real Roslyn source-tree digest or exact method pin.
        HardwareBindingEntry forgedHash = add with
        {
            Source = add.Source with { SourceDigest = new string('f', 64) }
        };
        HardwareBindingsManifest hashManifest = single.Manifest with { Bindings = [forgedHash] };
        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: hashManifest)).Capture(forgedHash));

        HardwareBindingEntry forgedOverload = add with
        {
            Source = add.Source with { ParameterTypes = ["System.UInt64"] }
        };
        HardwareBindingsManifest overloadManifest = single.Manifest with { Bindings = [forgedOverload] };
        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: overloadManifest)).Capture(forgedOverload));
        HardwareBindingEntry forgedGeneric = add with
        {
            Source = add.Source with { GenericArity = 1 }
        };
        HardwareBindingsManifest genericManifest = single.Manifest with { Bindings = [forgedGeneric] };
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: genericManifest)).Capture(forgedGeneric));

        // A real same-assembly helper call is checked as part of the owned
        // IOperation graph, rather than accepting just the selected ID/body.
        string helperText = Code.Replace("return lhs + rhs;",
            "return SumHelper(lhs, rhs);").Replace(
            "public static ulong Add(ulong lhs) { return lhs; }",
            "private static ulong SumHelper(ulong a, ulong b) { return a + b; }\n" +
            "    public static ulong Add(ulong lhs) { return lhs; }");
        Fixture helperFixture = NewFixture(sourceText: helperText);
        RoslynIndependentBindingSourceVerifier helperVerifier = new RoslynIndependentBindingSourceVerifier(helperFixture.Capture);
        IndependentBindingSourceVerification helperMaterial =
            helperVerifier.Capture(helperFixture.Bindings.Single());
        Check(helperMaterial.Closure.OwnedBodyGraphDigest != verified.Closure.OwnedBodyGraphDigest,
            "owned call edge and helper body changes the full source-derived graph digest");
        Check(new HardwareBindingResolver(helperVerifier)
            .Resolve(helperFixture.Bindings.Single(), helperMaterial.Closure).Verdict ==
            HwAdmissionVerdict.Admitted, "source-owned helper must be independently preflighted");

        // True metadata-only dispatch, even with valid reproduced PE/PDB and
        // a syntactically matching root, is not promoted to an owned body.
        byte[] externalSource = Encoding.UTF8.GetBytes(Code.Replace(
            "return lhs + rhs;", "return System.Convert.ToUInt64(lhs);"));
        (CSharpCompilation Compilation, byte[] Pe, byte[] Pdb) externalCompilation = Compile(externalSource, single.CoreLibrary);
        IMethodSymbol externalMethod = externalCompilation.Compilation
            .GetTypeByMetadataName("Fixture.Scalar")!.GetMembers("Add")
            .OfType<IMethodSymbol>().Single(m => m.Parameters.Length == 2);
        HardwareBindingSource externalIdentity = add.Source with
        {
            SourceDigest = Sha(externalSource)
        };
        externalIdentity = externalIdentity with
        {
            SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
                externalMethod, externalIdentity, Sha(externalSource))
        };
        HardwareBindingEntry externalBinding = add with { Source = externalIdentity };
        HardwareBindingsManifest externalManifest = single.Manifest with
        {
            Bindings = [externalBinding]
        };
        RoslynIndependentBindingCapture externalCapture = new RoslynIndependentBindingCapture(
            externalManifest, single.Target, AssemblyName,
            [new RoslynBindingCapturedFile(PathName, externalSource)],
            [new RoslynBindingCapturedFile("ref/System.Private.CoreLib.dll",
                single.CoreLibrary)], externalCompilation.Pe, externalCompilation.Pdb,
            RoslynVersion);
        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
            () => new RoslynIndependentBindingSourceVerifier(externalCapture)
                .Capture(externalBinding));

        // Caller-owned mutable arrays cannot change frozen captured bytes
        // after the independently configured verifier takes its snapshot.
        byte[] mutableSource = (byte[])single.Source.Clone();
        RoslynIndependentBindingCapture frozenCapture = Capture(single, source: mutableSource);
        mutableSource[0] ^= 1;
        Check(new RoslynIndependentBindingSourceVerifier(frozenCapture)
            .Capture(add).SourceFile.Sha256 == Sha(single.Source),
            "detached input byte snapshot prevents post-construction drift");

        // Metadata-only input can never also be an owned source body.
        Refuse(IndependentBindingSourceDiagnosticCodes.UnpinnedCapture,
            () => new RoslynIndependentBindingCapture(single.Manifest, single.Target,
                AssemblyName,
                [new RoslynBindingCapturedFile(PathName, single.Source),
                 new RoslynBindingCapturedFile("src/forged.cs", single.CoreLibrary)],
                [new RoslynBindingCapturedFile("ref/System.Private.CoreLib.dll", single.CoreLibrary)],
                single.Pe, single.Pdb, RoslynVersion));

        // Unsupported semantic contract or unknown kind cannot inherit hash-only admission.
        HardwareBindingEntry badHardware = add with
        {
            Hardware = add.Hardware with { Kind = "clocked", Clock = "clk", LatencyCycles = 1 }
        };
        HardwareBindingsManifest badManifest = single.Manifest with { Bindings = [badHardware] };
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: badManifest)).Capture(badHardware));

        // The new profile locks the *three* new parent digest fields, while old
        // scalar/v0.1 bytes stay exactly backward compatible.
        Fixture multi = NewFixture(multi: true);
        RoslynIndependentBindingSourceVerifier multiVerifier = new RoslynIndependentBindingSourceVerifier(multi.Capture);
        HardwareBindingResolver multiResolver = new HardwareBindingResolver(multiVerifier);
        Dictionary<string, HwSourceClosure> closures = multi.Bindings.ToDictionary(b => b.BindingId,
            b => multiVerifier.Capture(b).Closure, StringComparer.Ordinal);
        IReadOnlyList<BindingResolutionResult> results = multiResolver.ResolveAll(multi.Manifest, closures);
        Check(results.Count == 2 && results.All(r => r.Verdict == HwAdmissionVerdict.Admitted),
            "both independently recompiled root methods resolve under same P02");
        HardwareBindingsLock multiLock = new HardwareBindingLockWriter()
            .CreateLock(multi.Manifest, results, multi.Target);
        Check(multiLock.SchemaVersion == HardwareBindingLockCodec.MultiBindingSchemaVersion &&
            multiLock.Bindings.Count == 2, "exact two-binding snapshot");
        HardwareBindingLockCodec.RequireCurrent(multiLock, multi.Manifest, results, multi.Target);
        BindingResolutionResult subResolution = results.Single(x =>
            x.Binding.BindingId == multi.Bindings[1].BindingId);
        BindingResolutionResult driftedPdb = subResolution with
        {
            OwnedSourceClosure = subResolution.OwnedSourceClosure! with
            { PrimaryPdbDigest = new string('d', 64) }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, [results[0], driftedPdb], multi.Target));
        BindingResolutionResult driftedCsc = subResolution with
        {
            OwnedSourceClosure = subResolution.OwnedSourceClosure! with
            { CompilerInputsDigest = new string('e', 64) }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, [results[0], driftedCsc], multi.Target));
        BindingResolutionResult driftedGraph = subResolution with
        {
            OwnedSourceClosure = subResolution.OwnedSourceClosure! with
            { OwnedBodyGraphDigest = new string('f', 64) }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, [results[0], driftedGraph], multi.Target));
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, results, multi.Target with
            { Family = "wrong-target-family" }));
        HardwareBindingsManifest sdkChange = multi.Manifest with
        {
            Toolchain = multi.Manifest.Toolchain with { SdkPin = "11.0.999" }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, sdkChange, results,
            multi.Target with
            { ToolchainDigest = HardwareBindingLockCodec.ComputeToolchainDigest(sdkChange) }));
        HardwareBindingsManifest hidden = multi.Manifest with
        {
            Bindings = [..multi.Bindings,
                multi.Bindings[1] with { BindingId = "hidden.binding" }]
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(multiLock,
            hidden, results, multi.Target));

        // No standalone fixture can advance RTL, P02 evidence or Physical signoff.
        using (CancellationTokenSource cts = new CancellationTokenSource())
        {
            cts.Cancel();
            try
            {
                multiVerifier.Capture(multi.Bindings[0], cts.Token);
                throw new Exception("Cancelled verification did not throw");
            }
            catch (OperationCanceledException) { }
        }
        RunV2ProfileMatrix();
        Console.WriteLine("CW-INT-04 Roslyn source re-emission / multi-parent refusal checks: " +
            checks + " checks; NO RTL PROOF or Git commit attestation.");
    }
}
