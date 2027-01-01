using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>
/// Opt-in, versioned, fully enumerated Csc argument subset. Each member is an
/// observed/captured input, NEVER an independently trusted Bridge assertion.
/// Unknown command-line switches, generators, analyzers, or source origins are
/// refused rather than interpreted using Roslyn defaults.
/// </summary>
public sealed record RoslynCscProfileV2(
    string Schema, string LanguageVersion, string NullableMode, bool CheckOverflow,
    IReadOnlyList<string> Defines, IReadOnlyList<string> SourcePaths,
    IReadOnlyList<string> ReferencePaths, IReadOnlyList<string> CscArguments,
    IReadOnlyList<string> AnalyzerPaths, IReadOnlyList<string> GeneratorPaths,
    IReadOnlyList<string> GeneratedSourcePaths, string SdkPin,
    string RoslynAssemblySha256)
{
    public const string SchemaId = "circuitweave.roslyn-csc-reemit-profile/v2";

    internal RoslynCscProfileV2 Freeze()
    {
        if (Defines is null || SourcePaths is null || ReferencePaths is null ||
            CscArguments is null || AnalyzerPaths is null || GeneratorPaths is null ||
            GeneratedSourcePaths is null ||
            Defines.Count > 16 || SourcePaths.Count is < 1 or > 2048 ||
            ReferencePaths.Count is < 1 or > 2048 ||
            CscArguments.Count is < 10 or > 4096 ||
            AnalyzerPaths.Count > 0 || GeneratorPaths.Count > 0 ||
            GeneratedSourcePaths.Count > 0 ||
            CscArguments.Any(a => a is null || a.Length is < 1 or > 2048 ||
                a.IndexOfAny(['\r', '\n', '\0']) >= 0) ||
            CscArguments.Sum(a => (long)a.Length) > 128 * 1024)
            Reject("Missing, unsupported or unbounded Csc input inventory.");
        return this with
        {
            Defines = Defines.ToArray(),
            SourcePaths = SourcePaths.ToArray(),
            ReferencePaths = ReferencePaths.ToArray(),
            CscArguments = CscArguments.ToArray(),
            AnalyzerPaths = AnalyzerPaths.ToArray(),
            GeneratorPaths = GeneratorPaths.ToArray(),
            GeneratedSourcePaths = GeneratedSourcePaths.ToArray()
        };
    }

    internal void RequireSupported(string assemblyName, string sdk,
        IReadOnlyList<RoslynBindingCapturedFile> sources,
        IReadOnlyList<RoslynBindingCapturedFile> references)
    {
        // Deliberately narrow, separately versioned subset, not a general
        // replacement for true task-time Csc observation or SDK provenance.
        if (Schema != SchemaId || LanguageVersion != "15.0" ||
            NullableMode is not ("enable" or "disable") || CheckOverflow ||
            !string.Equals(SdkPin, sdk, StringComparison.Ordinal) ||
            !RoslynHardwareSymbolFingerprint.IsSha256(RoslynAssemblySha256) ||
            AnalyzerPaths.Count != 0 || GeneratorPaths.Count != 0 ||
            GeneratedSourcePaths.Count != 0 ||
            Defines.Count > 16 ||
            Defines.Any(d => d is null || d.Length is < 1 or > 64 ||
                !(char.IsAsciiLetter(d[0]) || d[0] == '_') ||
                d.Skip(1).Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) ||
            !Defines.SequenceEqual(Defines.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            Defines.Distinct(StringComparer.Ordinal).Count() != Defines.Count ||
            !SourcePaths.SequenceEqual(sources.Select(s => s.RelativePath), StringComparer.Ordinal) ||
            !ReferencePaths.SequenceEqual(references.Select(r => r.RelativePath), StringComparer.Ordinal))
            Reject("Unsupported/missing compiler profile, paths, generator stage or SDK identity.");

        List<string> exact = new List<string>
        {
            "/target:library", "/out:" + assemblyName + ".dll",
            "/langversion:15.0", "/optimize+", "/deterministic+", "/unsafe-",
            CheckOverflow ? "/checked+" : "/checked-",
            "/nullable:" + NullableMode, "/debug:portable"
        };
        if (Defines.Count != 0)
            exact.Add("/define:" + string.Join(";", Defines));
        exact.AddRange(ReferencePaths.Select(r => "/reference:" + r));
        exact.AddRange(SourcePaths);
        if (!CscArguments.SequenceEqual(exact, StringComparer.Ordinal))
            Reject("Csc argv is missing, reordered or contains an unsupported switch.");
    }

    private static void Reject(string reason) =>
        throw new IndependentBindingSourceRefusal(
            IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch, reason);
}

/// <summary>An immutable, already-captured input; this is NOT a Bridge source claim or Git proof.</summary>
public sealed record RoslynBindingCapturedFile(string RelativePath, ReadOnlyMemory<byte> Bytes);

/// <summary>
/// Bounded bytes for one exact, source-owned scalar method and its independently captured
/// Csc source/reference set. No file system I/O, dynamic plugin loading, or Golden writes.
/// The caller must authenticate its read-only capture against the repository Git tree
/// independently: the commit string in the binding is NOT an attestation.
/// </summary>
public sealed class RoslynIndependentBindingCapture
{
    internal readonly RoslynBindingCapturedFile[] Sources;
    internal readonly RoslynBindingCapturedFile[] Metadata;
    internal readonly byte[] Pe;
    internal readonly byte[] Pdb;
    internal readonly HardwareBindingsManifest Manifest;
    internal readonly HwTargetDescription Target;
    internal readonly string RoslynVersion;
    internal readonly RoslynCscProfileV2? CscProfile;

    public RoslynIndependentBindingCapture(
        HardwareBindingsManifest manifest, HwTargetDescription target, string assemblyName,
        IReadOnlyList<RoslynBindingCapturedFile> sources,
        IReadOnlyList<RoslynBindingCapturedFile> metadataReferences,
        ReadOnlyMemory<byte> compiledPe, ReadOnlyMemory<byte> portablePdb, string roslynVersion,
        RoslynCscProfileV2? cscProfile = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(metadataReferences);
        // A strict canonical round-trip prevents mutable caller-owned manifest lists from
        // changing while this verifier is evaluating independent input bytes.
        Manifest = HardwareManifestCodec.Parse(HardwareManifestCodec.CanonicalJson(manifest));
        Target = target with { };
        AssemblyName = assemblyName;
        RoslynVersion = roslynVersion;
        CscProfile = cscProfile?.Freeze();
        Sources = sources.Select(f => new RoslynBindingCapturedFile(f.RelativePath, f.Bytes.ToArray())).ToArray();
        Metadata = metadataReferences.Select(f =>
            new RoslynBindingCapturedFile(f.RelativePath, f.Bytes.ToArray())).ToArray();
        Pe = compiledPe.ToArray();
        Pdb = portablePdb.ToArray();

        if (string.IsNullOrWhiteSpace(assemblyName) || assemblyName.Length > 128 ||
            Sources.Length is < 1 or > 2048 || Metadata.Length is < 1 or > 2048 ||
            Pe.Length is < 1 or > 256 * 1024 * 1024 ||
            Pdb.Length is < 1 or > 32 * 1024 * 1024 ||
            Sources.Sum(f => (long)f.Bytes.Length) > 16 * 1024 * 1024 ||
            Metadata.Sum(f => (long)f.Bytes.Length) > 128 * 1024 * 1024 ||
            Sources.Any(f => f.Bytes.Length is < 1 or > 4 * 1024 * 1024 ||
                !SafePath(f.RelativePath) || HasBom(f.Bytes.Span)) ||
            Metadata.Any(f => f.Bytes.Length is < 1 or > 32 * 1024 * 1024 ||
                !SafePath(f.RelativePath)) ||
            Sources.Concat(Metadata).Select(f => f.RelativePath)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != Sources.Length + Metadata.Length ||
            Sources.Select(f => BindingResolutionDigests.Sha256(f.Bytes.Span))
                .Distinct(StringComparer.Ordinal).Count() != Sources.Length ||
            Metadata.Select(f => BindingResolutionDigests.Sha256(f.Bytes.Span))
                .Distinct(StringComparer.Ordinal).Count() != Metadata.Length ||
            Metadata.Any(m => Sources.Any(s => s.Bytes.Span.SequenceEqual(m.Bytes.Span))))
            Refuse(IndependentBindingSourceDiagnosticCodes.UnpinnedCapture,
                "Missing, duplicated, aliased or unbounded source, metadata, PE or PDB bytes.");

        try
        {
            foreach (RoslynBindingCapturedFile f in Sources)
                _ = new UTF8Encoding(false, true).GetString(f.Bytes.Span);
        }
        catch (DecoderFallbackException)
        {
            Refuse(IndependentBindingSourceDiagnosticCodes.UnpinnedCapture,
                "Source input is not strict, BOM-free UTF-8.");
        }
        CscProfile?.RequireSupported(AssemblyName, Manifest.Toolchain.SdkPin, Sources, Metadata);
    }

    public string AssemblyName { get; }

    private static bool HasBom(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;

    private static bool SafePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        path.Length <= 1024 && path.IsNormalized(NormalizationForm.FormC) &&
        !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(s => s is not ("" or "." or ".."));

    private static void Refuse(string code, string reason) =>
        throw new IndependentBindingSourceRefusal(code, reason);
}

/// <summary>
/// Production implementation of the existing P02 source SPI for a narrow, explicitly
/// pinned CSharp15/Release/deterministic/unchecked/DLL/portable-PDB scalar subset.
/// Recompiles actual captured source+metadata bytes and compares the complete PE/PDB;
/// derives method, body, owned call graph and scalar port contract from Roslyn, never
/// from selected ID or Bridge facts. This is not a Golden Git-commit attestor,
/// a general Csc/MSBuild evaluator, RTL authority or additional resolver.
/// </summary>
public sealed class RoslynIndependentBindingSourceVerifier(
    RoslynIndependentBindingCapture capture) : IIndependentBindingSourceVerifier
{
    public const string SemanticPrefix = "roslyn-scalar-owned-graph-sha256:";
    private const string LegacyCscProfile = "CSharp15;DLL;Release;Deterministic;Safe;Unchecked;NullableDisable;PortablePdb";

    public IndependentBindingSourceVerification? Verify(
        HardwareBindingEntry binding, HwSourceClosure requestedClosure,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestedClosure);
        IndependentBindingSourceVerification derived = Capture(binding, cancellationToken);
        HwSourceClosure actual = derived.Closure;
        if (actual.PrimaryAssemblyDigest != requestedClosure.PrimaryAssemblyDigest ||
            actual.PrimaryPdbDigest != requestedClosure.PrimaryPdbDigest ||
            actual.CompilerInputsDigest != requestedClosure.CompilerInputsDigest ||
            actual.OwnedBodyGraphDigest != requestedClosure.OwnedBodyGraphDigest ||
            !Same(actual.BodyReferenceDigests, requestedClosure.BodyReferenceDigests) ||
            !Same(actual.MetadataOnlyReferenceDigests, requestedClosure.MetadataOnlyReferenceDigests))
            Refuse(IndependentBindingSourceDiagnosticCodes.UnpinnedCapture,
                "Requested PE/PDB/Csc/graph/body/metadata parent does not match independently reproduced input.");
        return derived;
    }

    /// <summary>
    /// Re-derives a fresh closure from captured bytes. This method is only a
    /// material construction step; a caller must still run the P02 resolver,
    /// lock replay and independent evidence gates.
    /// </summary>
    public IndependentBindingSourceVerification Capture(
        HardwareBindingEntry binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();
        HardwareBindingsManifest manifest = capture.Manifest;
        HwTargetDescription target = capture.Target;
        if (binding.Source is null || binding.Hardware is null ||
            binding.Policy is null || binding.Implementation is null ||
            binding.Source.ParameterTypes is null ||
            !manifest.Bindings.Any(b => b.BindingId == binding.BindingId &&
                HardwareManifestCodec.CanonicalJson(manifest with { Bindings = [b] }) ==
                HardwareManifestCodec.CanonicalJson(manifest with { Bindings = [binding] })) ||
            binding.Source.Assembly != capture.AssemblyName ||
            binding.Policy.LanguageProfile != manifest.Toolchain.HardwareLanguageProfile ||
            binding.Policy.LanguageProfile is not
                ("hwp-scalar-v1" or HardwareBindingLockCodec.MultiBindingProfile) ||
            manifest.Toolchain.LanguageVersion != "15.0" ||
            string.IsNullOrWhiteSpace(manifest.Toolchain.SdkPin) ||
            manifest.Toolchain.Backend != target.Backend ||
            target.Name != binding.Policy.Target ||
            target.ToolchainDigest != HardwareBindingLockCodec.ComputeToolchainDigest(manifest) ||
            capture.RoslynVersion != typeof(CSharpCompilation).Assembly.GetName().Version?.ToString() ||
            binding.Source.GenericArity != 0 || binding.Source.MemberKind != "method" ||
            binding.Hardware.Kind != "combinational" ||
            binding.Hardware.Clock is not null || binding.Hardware.Reset is not null ||
            binding.Hardware.Overflow != "wrap" ||
            binding.Hardware.LatencyCycles != 0 ||
            binding.Hardware.InitiationInterval != 1 ||
            binding.Implementation.Kind != "extracted" ||
            binding.Implementation.ProviderId is not null ||
            binding.Implementation.ProviderVersion is not null)
            Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
                "Manifest/target/Csc/Roslyn/profile/assembly/semantic intent is not the approved deterministic scalar subset.");

        try
        {
            RoslynCscProfileV2? profile = capture.CscProfile;
            CSharpCompilation compilation = Compile(capture, cancellationToken);
            if (compilation.GetDiagnostics(cancellationToken)
                .Any(d => d.Severity == DiagnosticSeverity.Error))
                Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
                    "Reconstructed compiler input has errors; no partial metadata method admission.");

            using MemoryStream pe = new();
            using MemoryStream pdb = new();
            EmitResult emit = compilation.Emit(pe, pdb,
                options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb),
                cancellationToken: cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!emit.Success || emit.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
                Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
                    "Exact deterministic Csc re-emission failed.");
            byte[] reemittedPe = pe.ToArray();
            byte[] reemittedPdb = pdb.ToArray();
            if (!reemittedPe.AsSpan().SequenceEqual(capture.Pe) ||
                !reemittedPdb.AsSpan().SequenceEqual(capture.Pdb))
                Refuse(IndependentBindingSourceDiagnosticCodes.PePdbMismatch,
                    "PE or portable PDB differs from independently reconstructed compiler output.");

            ExactRoslynMethodResolution exact = new RoslynHardwareSymbolResolver()
                .ResolveWithEvidence(compilation, binding.Source);
            if (exact.SourcePath != binding.Source.Path)
                Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                    "Method belongs to a different source path from the captured primary source.");
            Dictionary<string, string> pins = capture.Sources.ToDictionary(f => f.RelativePath,
                f => BindingResolutionDigests.Sha256(f.Bytes.Span), StringComparer.Ordinal);
            RoslynOwnedBodyClosure graph = new RoslynOwnedBodyClosureAnalyzer()
                .Analyze(compilation, exact.Method, pins, cancellationToken: cancellationToken);
            if (binding.Hardware.SemanticId != SemanticPrefix + graph.CanonicalDigest)
                Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                    "Explicit semantic ID does not bind the re-derived method and helper call graph.");
            // Each separate source document in this bounded capture must actually
            // own a method in the selected call graph; unknown extra roots are refused.
            HashSet<string> graphPaths = graph.Methods.Select(m => m.SourcePath)
                .ToHashSet(StringComparer.Ordinal);
            if (profile is null && capture.Sources.Any(f => !graphPaths.Contains(f.RelativePath)))
                Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                    "A captured dependency source is not owned by this executable call closure.");

            // Walk each selected source-owned method's FULL IOperation; accepted
            // syntax-only hashes are never mistaken for scalar semantic admission.
            HashSet<IMethodSymbol> visited = new(SymbolEqualityComparer.Default);
            bool needsBehavioralBoundary = false;
            void Visit(IMethodSymbol method)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IMethodSymbol original = method.OriginalDefinition;
                if (!visited.Add(original)) return;
                if (original.MethodKind is not (MethodKind.Ordinary or MethodKind.LocalFunction))
                    Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                        "Only ordinary methods and their immediate static local-function helpers are in the captured graph.");
                SyntaxNode syntax = original.DeclaringSyntaxReferences
                    .Select(r => r.GetSyntax(cancellationToken))
                    .Where(node => original.MethodKind == MethodKind.Ordinary
                        ? node is MethodDeclarationSyntax
                        : node is LocalFunctionStatementSyntax)
                    .Single();
                SemanticModel model = compilation.GetSemanticModel(syntax.SyntaxTree);
                IOperation? block = ImmediateStaticDelegate.GetOwnedBody(model, syntax, cancellationToken);
                if (block is null)
                    Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                        "Missing owned block or implicit expression-body return.");
                if (SymbolEqualityComparer.Default.Equals(original, exact.Method) &&
                    RoslynHardwareBodyInspector.RequiresSourceSwitch(block, original))
                    needsBehavioralBoundary = true;
                else if (!new RoslynScalarEffectPreflight().Analyze(original, block,
                        cancellationToken).SafeSubset)
                {
                    // A helper cannot be admitted in isolation. Verify its complete
                    // linear body and then the entire substituted root below.
                    if (!SymbolEqualityComparer.Default.Equals(original, exact.Method))
                    {
                        var substitution = Behavioral.OwnedScalarExpressions.SubstitutionBody(block, original, cancellationToken);
                        if (substitution is null ||
                            !new RoslynScalarEffectPreflight().AnalyzeCore(original, block,
                                cancellationToken, null, requireBehavioralCfg: true).SafeSubset)
                            Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                                "Expected a supported scalar helper with typed returns on all paths.");
                    }
                    needsBehavioralBoundary = true;
                }
                SyntaxNode body = syntax switch
                {
                    MethodDeclarationSyntax ordinary => (SyntaxNode?)ordinary.Body ?? ordinary.ExpressionBody!,
                    LocalFunctionStatementSyntax local => (SyntaxNode?)local.Body ?? local.ExpressionBody!.Expression,
                    _ => throw new InvalidDataException("Unsupported owned declaration syntax.")
                };
                foreach (InvocationExpressionSyntax invocation in RoslynOwnedBodyClosureAnalyzer.OwnedInvocations(body))
                {
                    if (Behavioral.OwnedConstantLookup.IsOwnedDimensionCall(model, invocation, cancellationToken)) continue;
                    IMethodSymbol? called = model.GetSymbolInfo(invocation, cancellationToken).Symbol as IMethodSymbol;
                    if (called is null)
                        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                            "Unresolved method call in source-owned graph.");
                    bool resolvedImmediate = false;
                    if (called.MethodKind == MethodKind.DelegateInvoke)
                    {
                        if (model.GetOperation(invocation, cancellationToken) is IInvocationOperation delegateCall &&
                            ImmediateStaticDelegate.TryResolve(delegateCall, out IMethodSymbol target) &&
                            SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, compilation.Assembly))
                        {
                            resolvedImmediate = true;
                            called = target;
                            needsBehavioralBoundary = true;
                        }
                        else
                            Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                                "Delegate call is not an admitted same-compilation immediate static target.");
                    }
                    if (called.MethodKind == MethodKind.LocalFunction && !resolvedImmediate &&
                        model.GetOperation(invocation, cancellationToken) is IInvocationOperation directCall &&
                        ImmediateStaticDelegate.TryResolveDirectLocal(directCall, out var directTarget) &&
                        SymbolEqualityComparer.Default.Equals(directTarget, called))
                    {
                        resolvedImmediate = true;
                        needsBehavioralBoundary = true;
                    }
                    if (called.MethodKind == MethodKind.LocalFunction && !resolvedImmediate)
                        Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                            "The local call lacks an exact capture-free static target.");
                    Visit(called.OriginalDefinition);
                }
            }
            if (exact.Method.MethodKind != MethodKind.Ordinary)
                Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                    "The admitted binding root must remain an ordinary method.");
            Visit(exact.Method);

            MethodDeclarationSyntax rootSyntax = exact.Method.DeclaringSyntaxReferences
                .Select(r => r.GetSyntax(cancellationToken))
                .OfType<MethodDeclarationSyntax>().Single();
            if (needsBehavioralBoundary)
            {
                var rootModel = compilation.GetSemanticModel(rootSyntax.SyntaxTree);
                var root = ImmediateStaticDelegate.GetOwnedBody(rootModel, rootSyntax, cancellationToken);
                if (root is null)
                    Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                        "Missing complete root for behavioral admission.");
                var report = new RoslynHardwareBodyInspector().AnalyzeOwnedBody(
                    exact.Method, root, null, binding, null, cancellationToken, out var boundary);
                if (report.Verdict != HwAdmissionVerdict.Admitted || boundary is null)
                    Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                        "The captured graph requires a validated behavioral CFG and typed boundary.");
            }
            SyntaxNode bodySyntax = (SyntaxNode?)rootSyntax.Body ?? rootSyntax.ExpressionBody!;
            byte[] primaryBody = Encoding.UTF8.GetBytes(bodySyntax.ToFullString());
            RoslynBindingCapturedFile source = capture.Sources.Single(f => f.RelativePath == exact.SourcePath);
            if (primaryBody.Length is < 1 or > 4 * 1024 * 1024 ||
                source.Bytes.Span.IndexOf(primaryBody) < 0)
                Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                    "Primary executable method bytes are absent from the captured source file.");

            (int outWidth, HwSignedness outSignedness) = Scalar(exact.Method.ReturnType);
            if (outWidth < 1 ||
                binding.Hardware.ResultWidth != outWidth ||
                binding.Hardware.Signedness != outSignedness.ToString().ToLowerInvariant())
                Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                    "Scalar return type/signedness does not justify the manifest port contract.");
            List<HwPortContract> ports = new();
            foreach (IParameterSymbol parameter in exact.Method.Parameters)
            {
                (int width, HwSignedness sign) = Scalar(parameter.Type);
                if (width < 1 || parameter.RefKind != RefKind.None ||
                    string.IsNullOrWhiteSpace(parameter.Name) || parameter.Name == "result")
                    Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                        "Unsupported source-derived scalar parameter or port name.");
                ports.Add(new HwPortContract(parameter.Name, HwPortDirection.Input,
                    new HwBitVectorType(width, sign)));
            }
            if (ports.Count == 0)
                Refuse(IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch,
                    "The scalar contract requires at least one input parameter.");
            ports.Add(new HwPortContract("result", HwPortDirection.Output,
                new HwBitVectorType(outWidth, outSignedness)));
            HwHardwareContract contract = new(binding.Hardware.SemanticId, HwModuleKind.Combinational,
                ports, new HwTimingContract(0, 1), Overflow: HwOverflowMode.Wrap);

            RoslynBindingCapturedFile[] owned = capture.Sources
                .Where(f => f.RelativePath != exact.SourcePath && graphPaths.Contains(f.RelativePath))
                .OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToArray();
            RoslynBindingCapturedFile[] metadata = capture.Metadata
                .OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToArray();
            string primaryPeDigest = Hash(reemittedPe);
            string primaryPdbDigest = Hash(reemittedPdb);
            string inputDigest = ComputeCompilerInputsDigest(capture, primaryPeDigest,
                primaryPdbDigest);
            HwSourceClosure closure = new(primaryPeDigest,
                owned.Select(f => Hash(f.Bytes.Span)).ToArray(),
                metadata.Select(f => Hash(f.Bytes.Span)).ToArray(),
                primaryPdbDigest, inputDigest, graph.CanonicalDigest);
            HwSourceSymbolIdentity symbol = new(
                binding.Source.Repository, binding.Source.Commit, exact.SourcePath,
                exact.Method.ContainingAssembly.Name,
                exact.Method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                    .Replace("global::", "", StringComparison.Ordinal),
                exact.Method.Name, "method",
                exact.Method.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
                    .ToArray(), RoslynHardwareSymbolFingerprint.CanonicalType(exact.Method.ReturnType),
                exact.Method.Arity, exact.SourceDigest, exact.SymbolDigest);
            return new IndependentBindingSourceVerification(symbol, contract, closure,
                target with { }, BindingResolutionDigests.Target(target),
                binding.Policy.LanguageProfile, target.ToolchainDigest!,
                BindingResolutionDigests.SemanticContract(contract),
                new VerifiedBindingArtifact(Hash(source.Bytes.Span), source.Bytes.ToArray()),
                new VerifiedBindingArtifact(primaryPeDigest, reemittedPe),
                new VerifiedBindingArtifact(Hash(primaryBody), primaryBody),
                owned.Select(f => new VerifiedBindingArtifact(Hash(f.Bytes.Span), f.Bytes.ToArray())).ToArray(),
                metadata.Select(f => new VerifiedBindingArtifact(Hash(f.Bytes.Span), f.Bytes.ToArray())).ToArray(),
                "CircuitWeave/Core/Roslyn-reemit-memory/v1",
                "circuitweave-independent-roslyn-scalar-source-v1");
        }
        catch (IndependentBindingSourceRefusal) { throw; }
        catch (RoslynHardwareResolutionException ex)
        {
            throw new IndependentBindingSourceRefusal(
                IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch, ex.Message);
        }
        catch (RoslynOwnedClosureException ex)
        {
            throw new IndependentBindingSourceRefusal(
                IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch, ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new IndependentBindingSourceRefusal(
                IndependentBindingSourceDiagnosticCodes.UnpinnedCapture,
                "The bounded independent Csc capture cannot be qualified (" + ex.GetType().Name + ").");
        }
    }

    private static (int Width, HwSignedness Sign) Scalar(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_Boolean => (1, HwSignedness.Unsigned),
        SpecialType.System_Byte => (8, HwSignedness.Unsigned),
        SpecialType.System_SByte => (8, HwSignedness.Signed),
        SpecialType.System_UInt16 => (16, HwSignedness.Unsigned),
        SpecialType.System_Int16 => (16, HwSignedness.Signed),
        SpecialType.System_UInt32 => (32, HwSignedness.Unsigned),
        SpecialType.System_Int32 => (32, HwSignedness.Signed),
        SpecialType.System_UInt64 => (64, HwSignedness.Unsigned),
        SpecialType.System_Int64 => (64, HwSignedness.Signed),
        _ => (0, HwSignedness.Mixed)
    };

    private static bool Same(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a is not null && b is not null && a.Count == b.Count &&
        a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal));

    internal static CSharpCompilation Compile(RoslynIndependentBindingCapture capture,
        CancellationToken cancellationToken)
    {
        RoslynCscProfileV2? profile = capture.CscProfile;
        if (profile is not null)
        {
            // Read ONLY the Roslyn binary already loaded by this Core process.
            // A version string or a Bridge-supplied SHA alone is not an SDK pin.
            string location = typeof(CSharpCompilation).Assembly.Location;
            if (string.IsNullOrWhiteSpace(location) || !File.Exists(location) ||
                new FileInfo(location).Length is < 1 or > 64 * 1024 * 1024 ||
                Hash(File.ReadAllBytes(location)) != profile.RoslynAssemblySha256)
                Refuse(IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch,
                    "Loaded Roslyn compiler image differs from the frozen profile.");
        }
        // All sources are parsed as exactly the captured UTF-8 bytes. Never
        // reconstruct a body from a Bridge method name or a metadata-only ref.
        CSharpParseOptions parse = new(LanguageVersion.Preview, DocumentationMode.Parse,
            SourceCodeKind.Regular, preprocessorSymbols: profile?.Defines);
        IEnumerable<RoslynBindingCapturedFile> sourceOrder = profile is null
            ? capture.Sources.OrderBy(x => x.RelativePath, StringComparer.Ordinal)
            : capture.Sources;
        IEnumerable<RoslynBindingCapturedFile> referenceOrder = profile is null
            ? capture.Metadata.OrderBy(x => x.RelativePath, StringComparer.Ordinal)
            : capture.Metadata;
        SyntaxTree[] trees = sourceOrder
            .Select(f => CSharpSyntaxTree.ParseText(
                new UTF8Encoding(false, true).GetString(f.Bytes.Span),
                parse, f.RelativePath, Encoding.UTF8, cancellationToken)).ToArray();
        MetadataReference[] refs = referenceOrder
            .Select(f => MetadataReference.CreateFromImage(f.Bytes.ToArray())).ToArray();
        return CSharpCompilation.Create(capture.AssemblyName, trees,
            refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release,
                checkOverflow: profile?.CheckOverflow ?? false,
                allowUnsafe: false, deterministic: true,
                nullableContextOptions: profile?.NullableMode == "enable"
                    ? NullableContextOptions.Enable : NullableContextOptions.Disable));
    }

    internal static string ComputeCompilerInputsDigest(RoslynIndependentBindingCapture data,
        string peDigest, string pdbDigest)
    {
        RoslynCscProfileV2? profile = data.CscProfile;
        StringBuilder builder = new(profile is null
            ? "CircuitWeave/independent-csc-source-closure/v1\\n"
            : "CircuitWeave/independent-csc-source-closure/v2\\n");
        builder.Append(data.AssemblyName).Append('\n')
            .Append(profile is null ? LegacyCscProfile : JsonSerializer.Serialize(profile))
            .Append('\n')
            .Append(data.Manifest.Toolchain.SdkPin).Append('\n')
            .Append(data.Manifest.Toolchain.LanguageVersion).Append('\n')
            .Append(data.Manifest.Toolchain.HardwareLanguageProfile).Append('\n')
            .Append(data.Manifest.Toolchain.Backend).Append('\n')
            .Append(data.RoslynVersion).Append('\n');
        IEnumerable<RoslynBindingCapturedFile> orderedSources = profile is null
            ? data.Sources.OrderBy(x => x.RelativePath, StringComparer.Ordinal) : data.Sources;
        IEnumerable<RoslynBindingCapturedFile> orderedMetadata = profile is null
            ? data.Metadata.OrderBy(x => x.RelativePath, StringComparer.Ordinal) : data.Metadata;
        foreach (RoslynBindingCapturedFile source in orderedSources)
            builder.Append("source:").Append(source.RelativePath).Append(':')
                .Append(Hash(source.Bytes.Span)).Append('\n');
        foreach (RoslynBindingCapturedFile reference in orderedMetadata)
            builder.Append("metadata:").Append(reference.RelativePath).Append(':')
                .Append(Hash(reference.Bytes.Span)).Append('\n');
        builder.Append("PE:").Append(peDigest).Append('\n')
            .Append("PDB:").Append(pdbDigest).Append('\n');
        return Hash(Encoding.UTF8.GetBytes(builder.ToString()));
    }

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        BindingResolutionDigests.Sha256(bytes);

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Refuse(string code, string reason) =>
        throw new IndependentBindingSourceRefusal(code, reason);
}
