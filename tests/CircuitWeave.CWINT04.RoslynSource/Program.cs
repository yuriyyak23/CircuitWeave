using System.Security.Cryptography;
using System.Text;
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
            new CSharpParseOptions(LanguageVersion.CSharp15, DocumentationMode.Parse,
                SourceCodeKind.Regular), PathName, Encoding.UTF8);
        CSharpCompilation compiled = CSharpCompilation.Create(AssemblyName, [syntax],
            [MetadataReference.CreateFromImage(reference)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
                allowUnsafe: false, deterministic: true,
                nullableContextOptions: NullableContextOptions.Disable));
        using MemoryStream pe = new();
        using MemoryStream pdb = new();
        var result = compiled.Emit(pe, pdb,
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
        byte[] source, string name, string module, string bindingId, string profile)
    {
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture.Scalar")!
            .GetMembers(name).OfType<IMethodSymbol>()
            .Single(x => x.Parameters.Length == 2);
        string digest = Sha(source);
        HardwareBindingSource selected = new()
        {
            Repository = "https://github.com/fixtures/Synthetic",
            Commit = GitCommit, Path = PathName, Assembly = AssemblyName,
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
            [PathName] = digest
        };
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
        var compiled = Compile(source, core);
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

    public static void Main()
    {
        Fixture single = NewFixture();
        HardwareBindingEntry add = single.Bindings.Single();
        var verifier = new RoslynIndependentBindingSourceVerifier(single.Capture);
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
        var resolver = new HardwareBindingResolver(verifier);
        BindingResolutionResult resolved = resolver.Resolve(add, verified.Closure);
        Check(resolved.Verdict == HwAdmissionVerdict.Admitted &&
            resolved.ResolvedSource!.SymbolDigest == add.Source.SymbolDigest,
            "actual exact method from independently compiled assembly is admitted under existing P02");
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
        var forgedAssembly = add with
        {
            Source = add.Source with { Assembly = "Other.Assembly" }
        };
        var forgedManifest = single.Manifest with { Bindings = [forgedAssembly] };
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: forgedManifest,
                    target: single.Target with
                    {
                        ToolchainDigest = HardwareBindingLockCodec.ComputeToolchainDigest(forgedManifest)
                    })).Capture(forgedAssembly));
        // Even if the caller also changes the manifest, a forged source hash
        // cannot pass the real Roslyn source-tree digest or exact method pin.
        var forgedHash = add with
        {
            Source = add.Source with { SourceDigest = new string('f', 64) }
        };
        var hashManifest = single.Manifest with { Bindings = [forgedHash] };
        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: hashManifest)).Capture(forgedHash));

        var forgedOverload = add with
        {
            Source = add.Source with { ParameterTypes = ["System.UInt64"] }
        };
        var overloadManifest = single.Manifest with { Bindings = [forgedOverload] };
        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: overloadManifest)).Capture(forgedOverload));
        var forgedGeneric = add with
        {
            Source = add.Source with { GenericArity = 1 }
        };
        var genericManifest = single.Manifest with { Bindings = [forgedGeneric] };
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
        var helperVerifier = new RoslynIndependentBindingSourceVerifier(helperFixture.Capture);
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
        var externalCompilation = Compile(externalSource, single.CoreLibrary);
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
        var externalCapture = new RoslynIndependentBindingCapture(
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
        var frozenCapture = Capture(single, source: mutableSource);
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
        var badHardware = add with
        {
            Hardware = add.Hardware with { Kind = "clocked", Clock = "clk", LatencyCycles = 1 }
        };
        var badManifest = single.Manifest with { Bindings = [badHardware] };
        Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
            () => new RoslynIndependentBindingSourceVerifier(
                Capture(single, manifest: badManifest)).Capture(badHardware));

        // The new profile locks the *three* new parent digest fields, while old
        // scalar/v0.1 bytes stay exactly backward compatible.
        Fixture multi = NewFixture(multi: true);
        var multiVerifier = new RoslynIndependentBindingSourceVerifier(multi.Capture);
        var multiResolver = new HardwareBindingResolver(multiVerifier);
        var closures = multi.Bindings.ToDictionary(b => b.BindingId,
            b => multiVerifier.Capture(b).Closure, StringComparer.Ordinal);
        var results = multiResolver.ResolveAll(multi.Manifest, closures);
        Check(results.Count == 2 && results.All(r => r.Verdict == HwAdmissionVerdict.Admitted),
            "both independently recompiled root methods resolve under same P02");
        HardwareBindingsLock multiLock = new HardwareBindingLockWriter()
            .CreateLock(multi.Manifest, results, multi.Target);
        Check(multiLock.SchemaVersion == HardwareBindingLockCodec.MultiBindingSchemaVersion &&
            multiLock.Bindings.Count == 2, "exact two-binding snapshot");
        HardwareBindingLockCodec.RequireCurrent(multiLock, multi.Manifest, results, multi.Target);
        BindingResolutionResult subResolution = results.Single(x =>
            x.Binding.BindingId == multi.Bindings[1].BindingId);
        var driftedPdb = subResolution with
        {
            OwnedSourceClosure = subResolution.OwnedSourceClosure! with
            { PrimaryPdbDigest = new string('d', 64) }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, [results[0], driftedPdb], multi.Target));
        var driftedCsc = subResolution with
        {
            OwnedSourceClosure = subResolution.OwnedSourceClosure! with
            { CompilerInputsDigest = new string('e', 64) }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, [results[0], driftedCsc], multi.Target));
        var driftedGraph = subResolution with
        {
            OwnedSourceClosure = subResolution.OwnedSourceClosure! with
            { OwnedBodyGraphDigest = new string('f', 64) }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, [results[0], driftedGraph], multi.Target));
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, multi.Manifest, results, multi.Target with
            { Family = "wrong-target-family" }));
        var sdkChange = multi.Manifest with
        {
            Toolchain = multi.Manifest.Toolchain with { SdkPin = "11.0.999" }
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(
            multiLock, sdkChange, results,
            multi.Target with
            { ToolchainDigest = HardwareBindingLockCodec.ComputeToolchainDigest(sdkChange) }));
        var hidden = multi.Manifest with
        {
            Bindings = [..multi.Bindings,
                multi.Bindings[1] with { BindingId = "hidden.binding" }]
        };
        LockStale(() => HardwareBindingLockCodec.RequireCurrent(multiLock,
            hidden, results, multi.Target));

        // No standalone fixture can advance RTL, P02 evidence or Physical signoff.
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            try
            {
                multiVerifier.Capture(multi.Bindings[0], cts.Token);
                throw new Exception("Cancelled verification did not throw");
            }
            catch (OperationCanceledException) { }
        }
        Console.WriteLine("CW-INT-04 Roslyn source re-emission / multi-parent refusal checks: " +
            checks + " checks; NO RTL PROOF or Git commit attestation.");
    }
}
