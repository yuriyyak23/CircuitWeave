using System.Security.Cryptography;
using System.Text;
using System.Numerics;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Fail-closed rejection of a pinned Golden scalar projection or its lowering.</summary>
public sealed class GoldenAddWordCandidateException(string code, string reason)
    : Exception($"{code}: {reason}")
{
    public string Code { get; } = code;
}

/// <summary>
/// A typed candidate, not a verified binding, lockfile, original Golden assembly,
/// CIRCT success or independently accepted RTL.
/// </summary>
public sealed record GoldenAddWordCandidate(
    HwValidatedDesign ValidatedHwir,
    string OriginalSourceSha256,
    string OriginalGitBlobSha1,
    string ProjectionSourceSha256,
    string OwnedClosureSha256,
    string SelectedSymbolSha256);

/// <summary>
/// Extracts the selected unchanged method ASTs from a fixed, verified Golden Git blob
/// and lowers their actual Roslyn operations. Other methods in the same file depend
/// on CPU-wide symbols and are intentionally NOT claimed to be compiled.
/// This path is a bounded Golden source projection, not a full Golden assembly build.
/// </summary>
public sealed class GoldenAddWordCandidateCompiler
{
    public const string GoldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
    public const string GoldenBlobSha1 = "c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc";
    public const string GoldenPath =
        "HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs";
    public const string GoldenRepository = "https://github.com/yuriyyak23/HybridCPU-v2";
    public const string GoldenType = "YAKSys_Hybrid_CPU.Core.ScalarAluOps";
    public const string ProjectionAssembly = "CircuitWeave.Golden.AddWord.Projection";

    public const string SubWordProjectionAssembly = "CircuitWeave.Golden.SubWord.Projection";
    public const string AddWordImmediateProjectionAssembly = "CircuitWeave.Golden.AddWordImmediate.Projection";
    public const string ShiftLeftWordImmediateProjectionAssembly = "CircuitWeave.Golden.ShiftLeftWordImmediate.Projection";
    public const string ShiftRightLogicalWordImmediateProjectionAssembly = "CircuitWeave.Golden.ShiftRightLogicalWordImmediate.Projection";
    public const string ShiftRightArithmeticWordImmediateProjectionAssembly = "CircuitWeave.Golden.ShiftRightArithmeticWordImmediate.Projection";
    public const string ShiftRightArithmeticWordProjectionAssembly = "CircuitWeave.Golden.ShiftRightArithmeticWord.Projection";
    public const string ShiftRightLogicalWordProjectionAssembly = "CircuitWeave.Golden.ShiftRightLogicalWord.Projection";
    public const string ShiftLeftWordProjectionAssembly = "CircuitWeave.Golden.ShiftLeftWord.Projection";
    public const string DivideWordProjectionAssembly = "CircuitWeave.Golden.DivideWord.Projection";
    public const string DivideUnsignedWordProjectionAssembly = "CircuitWeave.Golden.DivideUnsignedWord.Projection";

    /// <summary>Candidate-only projection of the pinned total signed 32-bit DIVW operation.</summary>
    public GoldenAddWordCandidate CompileDivideWord(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, isDivideWord: true);

    /// <summary>Candidate-only projection of the pinned total unsigned 32-bit DIVUW operation.</summary>
    public GoldenAddWordCandidate CompileDivideUnsignedWord(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, isDivideUnsignedWord: true);

    /// <summary>Candidate-only projection of the pinned signed-immediate word operation.</summary>
    public GoldenAddWordCandidate CompileAddWordImmediate(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, false, true);

    /// <summary>Candidate-only projection of the pinned masked SLLIW operation.</summary>
    public GoldenAddWordCandidate CompileShiftLeftWordImmediate(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, false, false, true);

    /// <summary>Candidate-only projection of the pinned masked SRLIW operation.</summary>
    public GoldenAddWordCandidate CompileShiftRightLogicalWordImmediate(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, false, false, false, true);

    /// <summary>Candidate-only projection of the pinned masked SRAIW operation.</summary>
    public GoldenAddWordCandidate CompileShiftRightArithmeticWordImmediate(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, false, false, false, false, true);

    /// <summary>Candidate-only projection of the pinned masked SRAW operation.</summary>
    public GoldenAddWordCandidate CompileShiftRightArithmeticWord(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, false, false, false, false, false, true);

    /// <summary>Candidate-only projection of the pinned masked SRLW operation.</summary>
    public GoldenAddWordCandidate CompileShiftRightLogicalWord(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, false, false, false, false, false, false, true);

    /// <summary>Candidate-only projection of the pinned masked SLLW operation.</summary>
    public GoldenAddWordCandidate CompileShiftLeftWord(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken,
            metadataReferenceImage, null, false, false, false, false, false, false, false, true);

    public GoldenAddWordCandidate Compile(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, false, cancellationToken, metadataReferenceImage, null);

    /// <summary>Admit the separately bound, pinned SubWord projection as candidate HWIR.</summary>
    public GoldenAddWordCandidate CompileSubWord(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(originalGoldenFile, binding, toolchain, true, cancellationToken, metadataReferenceImage, null);

    /// <summary>Admit the separately bound MultiplyWord projection as candidate HWIR.</summary>
    public GoldenAddWordCandidate CompileMultiplyWord(ReadOnlySpan<byte> source,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain,
        CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(source, binding, toolchain, false, cancellationToken, metadataReferenceImage, null, true);

    /// <summary>Compile exact captured MultiplyWord bytes with base commit as context.</summary>
    public GoldenAddWordCandidate CompileCapturedMultiplyWord(ReadOnlySpan<byte> source,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain, string baseCommit,
        string sourceSha256, CancellationToken cancellationToken = default, byte[]? metadataReferenceImage = null) =>
        CompileCore(source, binding, toolchain, false, cancellationToken, metadataReferenceImage,
            new CapturedWordIdentity(baseCommit, sourceSha256), true);

    /// <summary>Candidate only: bind exact captured working-tree bytes to a base commit, not a claim that the worktree is clean.</summary>
    public GoldenAddWordCandidate CompileCapturedWord(ReadOnlySpan<byte> source,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain, bool isSubWord,
        string baseCommit, string sourceSha256, CancellationToken cancellationToken = default,
        byte[]? metadataReferenceImage = null) =>
        CompileCore(source, binding, toolchain, isSubWord, cancellationToken, metadataReferenceImage,
            new CapturedWordIdentity(baseCommit, sourceSha256));

    private sealed record CapturedWordIdentity(string BaseCommit, string SourceSha256);

    private GoldenAddWordCandidate CompileCore(ReadOnlySpan<byte> originalGoldenFile,
        HardwareBindingEntry binding, HardwareBindingsToolchain toolchain, bool isSubWord,
        CancellationToken cancellationToken, byte[]? metadataReferenceImage, CapturedWordIdentity? captured,
        bool isMultiplyWord = false, bool isImmediateWord = false, bool isShiftImmediate = false,
        bool isLogicalRightShiftImmediate = false, bool isArithmeticRightShiftImmediate = false,
        bool isArithmeticRightShiftWord = false, bool isLogicalRightShiftWord = false,
        bool isShiftLeftWord = false, bool isDivideWord = false, bool isDivideUnsignedWord = false)
    {
        if ((isDivideWord || isDivideUnsignedWord) && (isDivideWord && isDivideUnsignedWord ||
            isSubWord || captured is not null || isMultiplyWord || isImmediateWord ||
            isShiftImmediate || isLogicalRightShiftImmediate || isArithmeticRightShiftImmediate ||
            isArithmeticRightShiftWord || isLogicalRightShiftWord || isShiftLeftWord))
            Refuse("HWG0602", "Word division supports only one exact pinned-source projection.");
        bool isShiftImmediateWord = isShiftImmediate || isLogicalRightShiftImmediate || isArithmeticRightShiftImmediate;
        bool isShiftWord = isShiftImmediateWord || isArithmeticRightShiftWord || isLogicalRightShiftWord || isShiftLeftWord;
        if ((isImmediateWord || isShiftImmediateWord) &&
            (isMultiplyWord || isSubWord || captured is not null ||
             isImmediateWord && isShiftImmediateWord ||
             (isShiftImmediate ? 1 : 0) + (isLogicalRightShiftImmediate ? 1 : 0) +
                (isArithmeticRightShiftImmediate ? 1 : 0) > 1) ||
            isArithmeticRightShiftWord && (isMultiplyWord || isSubWord || captured is not null ||
                isImmediateWord || isShiftImmediateWord || isLogicalRightShiftWord) ||
            isLogicalRightShiftWord && (isMultiplyWord || isSubWord || captured is not null ||
                isImmediateWord || isShiftImmediateWord || isArithmeticRightShiftWord || isShiftLeftWord) ||
            isShiftLeftWord && (isMultiplyWord || isSubWord || captured is not null || isImmediateWord ||
                isShiftImmediateWord || isArithmeticRightShiftWord || isLogicalRightShiftWord))
            Refuse("HWG0602", "Scalar word modes support only their exact pinned-source projections.");
        string rootName = isDivideWord ? "DivideWord" : isDivideUnsignedWord ? "DivideUnsignedWord" : isShiftLeftWord ? "ShiftLeftWord" : isLogicalRightShiftWord ? "ShiftRightLogicalWord" : isArithmeticRightShiftWord ? "ShiftRightArithmeticWord" : isArithmeticRightShiftImmediate ? "ShiftRightArithmeticWordImmediate" : isLogicalRightShiftImmediate ? "ShiftRightLogicalWordImmediate" : isShiftImmediate ? "ShiftLeftWordImmediate" : isImmediateWord ? "AddWordImmediate" : isMultiplyWord ? "MultiplyWord" : isSubWord ? "SubWord" : "AddWord";
        string moduleName = isDivideWord ? "scalar_divw" : isDivideUnsignedWord ? "scalar_divuw" : isShiftLeftWord ? "scalar_sllw" : isLogicalRightShiftWord ? "scalar_srlw" : isArithmeticRightShiftWord ? "scalar_sraw" : isArithmeticRightShiftImmediate ? "scalar_sraiw" : isLogicalRightShiftImmediate ? "scalar_srliw" : isShiftImmediate ? "scalar_slliw" : isImmediateWord ? "scalar_addiw" : isMultiplyWord ? "scalar_mulw" : isSubWord ? "scalar_subw" : "scalar_addw";
        string bindingId = isDivideWord ? "hybridcpu.scalar.divideword.v1" : isDivideUnsignedWord ? "hybridcpu.scalar.divideunsignedword.v1" : isShiftLeftWord ? "hybridcpu.scalar.shiftleftword.v1" : isLogicalRightShiftWord ? "hybridcpu.scalar.shiftrightlogicalword.v1" : isArithmeticRightShiftWord ? "hybridcpu.scalar.shiftrightarithmeticword.v1" : isArithmeticRightShiftImmediate ? "hybridcpu.scalar.shiftrightarithmeticwordimmediate.v1" : isLogicalRightShiftImmediate ? "hybridcpu.scalar.shiftrightlogicalwordimmediate.v1" : isShiftImmediate ? "hybridcpu.scalar.shiftleftwordimmediate.v1" : isImmediateWord ? "hybridcpu.scalar.addwordimmediate.v1" : isMultiplyWord ? "hybridcpu.scalar.multiplyword.v1" : isSubWord ? "hybridcpu.scalar.subword.v1" : "hybridcpu.scalar.addword.v1";
        string semanticId = isDivideWord ? "scalar.divw.signed32.trunc0.divzero-ones.overflow-wrap.signextend.v1" : isDivideUnsignedWord ? "scalar.divuw.unsigned32.divzero-ones.signextend.v1" : isShiftLeftWord ? "scalar.sllw.signextend32.mask5.v1" : isLogicalRightShiftWord ? "scalar.srlw.logical32_signextend.mask5.v1" : isArithmeticRightShiftWord ? "scalar.sraw.arithmetic32_signextend.mask5.v1" : isArithmeticRightShiftImmediate ? "scalar.sraiw.arithmetic32_signextend.mask5.v1" : isLogicalRightShiftImmediate ? "scalar.srliw.logical32_signextend.mask5.v1" : isShiftImmediate ? "scalar.slliw.signextend32.mask5.v1" : isImmediateWord ? "scalar.addiw.signextend32.wrap.v1" : isMultiplyWord ? "scalar.mulw.signextend32.wrap.v1" : isSubWord ? "scalar.subw.signextend32.wrap.v1" : "scalar.addw.signextend32.wrap.v1";
        string projectionAssembly = isDivideWord ? DivideWordProjectionAssembly : isDivideUnsignedWord ? DivideUnsignedWordProjectionAssembly : isShiftLeftWord ? ShiftLeftWordProjectionAssembly : isLogicalRightShiftWord ? ShiftRightLogicalWordProjectionAssembly : isArithmeticRightShiftWord ? ShiftRightArithmeticWordProjectionAssembly : isArithmeticRightShiftImmediate ? ShiftRightArithmeticWordImmediateProjectionAssembly : isLogicalRightShiftImmediate ? ShiftRightLogicalWordImmediateProjectionAssembly : isShiftImmediate ? ShiftLeftWordImmediateProjectionAssembly : isImmediateWord ? AddWordImmediateProjectionAssembly : isMultiplyWord ? (captured is null ? "CircuitWeave.Golden.MultiplyWord.Projection" : "CircuitWeave.Captured.MultiplyWord.Projection") : captured is null ? (isSubWord ? SubWordProjectionAssembly : ProjectionAssembly)
            : (isSubWord ? "CircuitWeave.Captured.SubWord.Projection" : "CircuitWeave.Captured.AddWord.Projection");
        string expectedCommit = captured?.BaseCommit ?? GoldenCommit;
        if (captured is not null && (captured.BaseCommit is not { Length: 40 } ||
            captured.BaseCommit.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')) ||
            captured.SourceSha256 is not { Length: 64 } || captured.SourceSha256.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
            Refuse("HWG0601", "Captured working-tree source identity is invalid.");
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(toolchain);
        cancellationToken.ThrowIfCancellationRequested();
        if (binding.Source is null || binding.Source.ParameterTypes is null ||
            binding.Hardware is null || binding.Implementation is null ||
            binding.Policy is null || binding.Evidence is null)
            Refuse("HWG0602", "The pinned Golden binding has a missing nested contract.");
        if (originalGoldenFile.Length > 8_000_000)
            Refuse("HWG0601", "Original Golden source exceeds the bounded input budget.");

        // Verify *raw* Git blob bytes before decoding/parsing. GitHub source content
        // and declaration names are never trusted merely from a path or selector.
        byte[] sourceBytes = originalGoldenFile.ToArray();
        byte[] header = Encoding.ASCII.GetBytes($"blob {sourceBytes.Length}\0");
        byte[] objectBytes = new byte[header.Length + sourceBytes.Length];
        header.CopyTo(objectBytes, 0);
        sourceBytes.CopyTo(objectBytes, header.Length);
        string actualBlob = Hex(SHA1.HashData(objectBytes));
        if (captured is null ? actualBlob != GoldenBlobSha1 : Hex(SHA256.HashData(sourceBytes)) != captured.SourceSha256)
            Refuse("HWG0601", "Pinned Golden blob or captured working-tree bytes changed.");
        if (binding.BindingId != bindingId ||
            binding.Revision != 1 ||
            binding.Status != HwBindingStatus.Proposed ||
            binding.BlockReason is not null ||
            binding.Source.Repository != GoldenRepository ||
            binding.Source.Commit != expectedCommit ||
            binding.Source.Path != GoldenPath ||
            binding.Source.Type != GoldenType ||
            binding.Source.Member != rootName ||
            binding.Source.MemberKind != "method" ||
            binding.Source.GenericArity != 0 ||
            binding.Source.ReturnType != "System.UInt64" ||
            !binding.Source.ParameterTypes.SequenceEqual(isImmediateWord || isShiftImmediateWord
                ? ["System.UInt64", "System.Int64"]
                : ["System.UInt64", "System.UInt64"], StringComparer.Ordinal) ||
            binding.Hardware.ModuleName != moduleName ||
            binding.Hardware.SemanticId != semanticId ||
            binding.Hardware.Kind != "combinational" ||
            binding.Hardware.ResultWidth != 64 ||
            binding.Hardware.Signedness != "mixed" ||
            binding.Hardware.Overflow != "wrap" ||
            binding.Hardware.LatencyCycles != 0 ||
            binding.Hardware.InitiationInterval != 1 ||
            binding.Hardware.Clock is not null || binding.Hardware.Reset is not null ||
            binding.Implementation.Kind != "extracted" ||
            binding.Implementation.ComponentType is not null ||
            binding.Implementation.ProviderId is not null ||
            binding.Implementation.ProviderVersion is not null ||
            binding.Implementation.ModuleTop is not null ||
            binding.Policy.LanguageProfile != "hwp-scalar-v1" ||
            binding.Policy.Target != "portable" ||
            binding.Policy.RequiredLadder is null ||
            !binding.Policy.RequiredLadder.SequenceEqual(
                ["exact-identity", "golden-vectors", "rtl-simulation", "negative-refusal"],
                StringComparer.Ordinal) ||
            binding.Evidence.Count != 0 ||
            toolchain.HardwareLanguageProfile != "hwp-scalar-v1" ||
            toolchain.Backend != "circt" ||
            string.IsNullOrWhiteSpace(toolchain.SdkPin) ||
            string.IsNullOrWhiteSpace(toolchain.LanguageVersion))
            Refuse("HWG0602", "Binding/profile does not match the pinned Golden scalar candidate.");

        string sourceText;
        try
        {
            sourceText = new UTF8Encoding(false, true).GetString(sourceBytes);
        }
        catch (DecoderFallbackException)
        {
            Refuse("HWG0601", "Golden source is not valid UTF-8.");
            throw new InvalidOperationException("Unreachable typed refusal.");
        }

        CSharpParseOptions parseOptions = new CSharpParseOptions(LanguageVersion.Preview,
            DocumentationMode.Parse, SourceCodeKind.Regular);
        SyntaxTree rawTree = CSharpSyntaxTree.ParseText(sourceText, parseOptions, GoldenPath,
            encoding: Encoding.UTF8, cancellationToken: cancellationToken);
        CompilationUnitSyntax rawRoot = rawTree.GetCompilationUnitRoot(cancellationToken);
        NamespaceDeclarationSyntax? namespaceNode = rawRoot.Members.OfType<NamespaceDeclarationSyntax>()
            .SingleOrDefault(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
        if (namespaceNode is null)
            Refuse("HWG0603", "Pinned Golden namespace not found.");
        ClassDeclarationSyntax? sourceType = namespaceNode!.Members.OfType<ClassDeclarationSyntax>()
            .SingleOrDefault(c => c.Identifier.ValueText == "ScalarAluOps");
        if (sourceType is null)
            Refuse("HWG0603", "Pinned Golden declaring type not found.");

        MethodDeclarationSyntax Select(string name, int count)
        {
            MethodDeclarationSyntax[] matches = sourceType!.Members.OfType<MethodDeclarationSyntax>()
                .Where(m => m.Identifier.ValueText == name &&
                    m.ParameterList.Parameters.Count == count).ToArray();
            if (matches.Length != 1 ||
                matches[0].Body is null && matches[0].ExpressionBody is null)
                Refuse("HWG0603", $"Exactly one executable '{name}' declaration required.");
            return matches[0];
        }
        MethodDeclarationSyntax rootMethod = Select(rootName, 2);
        MethodDeclarationSyntax helperMethod = Select("SignExtendWord", 1);

        // Never modify the method ASTs; only drop unrelated CPU-dependent members.
        // Pinned word shifts own this exact source constant as part of their semantic closure.
        FieldDeclarationSyntax? shiftMask = isShiftWord
            ? sourceType!.Members.OfType<FieldDeclarationSyntax>().SingleOrDefault(f =>
                f.Declaration.Variables.Any(v => v.Identifier.ValueText == "WordShiftAmountMask"))
            : null;
        if (isShiftWord && shiftMask is null)
            Refuse("HWG0603", "Pinned WordShiftAmountMask declaration is missing or ambiguous.");
        MemberDeclarationSyntax[] projectionMembers = isShiftWord
            ? [shiftMask!, rootMethod, helperMethod]
            : [rootMethod, helperMethod];
        ClassDeclarationSyntax projectedClass = sourceType!.WithMembers(
            SyntaxFactory.List<MemberDeclarationSyntax>(projectionMembers));
        NamespaceDeclarationSyntax projectedNamespace = namespaceNode!.WithMembers(
            SyntaxFactory.SingletonList<MemberDeclarationSyntax>(projectedClass));
        CompilationUnitSyntax projectedRoot = rawRoot.WithMembers(
            SyntaxFactory.SingletonList<MemberDeclarationSyntax>(projectedNamespace));
        SyntaxTree projectionTree = CSharpSyntaxTree.Create(projectedRoot, parseOptions,
            GoldenPath, Encoding.UTF8);
        // A corrupt or unreadable reference image is a stable candidate refusal,
        // never an unhandled metadata exception. Do not fall back to an unpinned
        // assembly when the caller supplied an explicit metadata image.
        MetadataReference coreReference;
        try
        {
            byte[] runtimeCoreLibrary = File.ReadAllBytes(typeof(object).Assembly.Location);
            // Snapshot caller-controlled bytes before digest comparison AND Roslyn
            // binding, preventing mutation between the two operations.
            byte[] metadataBytes = metadataReferenceImage is null
                ? runtimeCoreLibrary : (byte[])metadataReferenceImage.Clone();
            if (metadataBytes.Length is < 1 or > 32_000_000)
                Refuse("HWG0604", "Metadata image exceeds the bounded reference budget.");
            if (metadataReferenceImage is not null &&
                !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(metadataBytes), SHA256.HashData(runtimeCoreLibrary)))
                Refuse("HWG0604", "Supplied core-library metadata image differs from the loaded runtime assembly.");
            coreReference = MetadataReference.CreateFromImage(metadataBytes);
        }
        catch (BadImageFormatException)
        {
            Refuse("HWG0604", "Metadata image is not a valid portable assembly.");
            throw new InvalidOperationException("Unreachable typed refusal.");
        }
        catch (ArgumentException)
        {
            Refuse("HWG0604", "Metadata image has invalid portable-assembly bytes.");
            throw new InvalidOperationException("Unreachable typed refusal.");
        }
        catch (IOException)
        {
            Refuse("HWG0604", "Core-library reference image cannot be read.");
            throw new InvalidOperationException("Unreachable typed refusal.");
        }
        catch (UnauthorizedAccessException)
        {
            Refuse("HWG0604", "Core-library reference image access was denied.");
            throw new InvalidOperationException("Unreachable typed refusal.");
        }

        CSharpCompilation compilation = CSharpCompilation.Create(projectionAssembly, [projectionTree],
            [coreReference],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
                allowUnsafe: false, deterministic: true));

        bool compilationErrors;
        try
        {
            compilationErrors = compilation.GetDiagnostics(cancellationToken)
                .Any(d => d.Severity == DiagnosticSeverity.Error);
        }
        catch (BadImageFormatException)
        {
            Refuse("HWG0604", "Malformed metadata reference prevented Roslyn binding.");
            throw new InvalidOperationException("Unreachable typed refusal.");
        }
        if (compilationErrors)
            Refuse("HWG0604", "Exact Golden AST projection does not compile without errors.");

        INamedTypeSymbol? type = compilation.GetTypeByMetadataName(GoldenType);
        IMethodSymbol? add = type?.GetMembers(rootName).OfType<IMethodSymbol>().SingleOrDefault();
        IMethodSymbol? helper = type?.GetMembers("SignExtendWord").OfType<IMethodSymbol>().SingleOrDefault();
        if (add is null || helper is null || add.Parameters.Length != 2 ||
            helper.Parameters.Length != 1 ||
            helper.Parameters[0].Type.SpecialType != SpecialType.System_UInt32 ||
            helper.ReturnType.SpecialType != SpecialType.System_UInt64)
            Refuse("HWG0604", "Exact Golden methods cannot be resolved in projection.");

        string sourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(projectionTree);
        HardwareBindingSource sourceIdentity = binding.Source with
        {
            Assembly = projectionAssembly,
            SourceDigest = sourceDigest
        };
        string symbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
            add!, sourceIdentity, sourceDigest);
        sourceIdentity = sourceIdentity with { SymbolDigest = symbolDigest };
        ExactRoslynMethodResolution selected = new RoslynHardwareSymbolResolver()
            .ResolveWithEvidence(compilation, sourceIdentity);
        if (!SymbolEqualityComparer.Default.Equals(selected.Method, add))
            Refuse("HWG0604", "Exact resolved scalar symbol changed.");

        RoslynOwnedBodyClosure closure = new RoslynOwnedBodyClosureAnalyzer().Analyze(compilation, add!,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [GoldenPath] = sourceDigest
            }, maxMethods: 2, cancellationToken: cancellationToken);
        int expectedClosureMethods = isArithmeticRightShiftImmediate || isArithmeticRightShiftWord ? 1 : 2;
        if (closure.Methods.Count != expectedClosureMethods ||
            !closure.Methods.Any(m => m.Symbol.Contains("." + rootName + "(", StringComparison.Ordinal)) ||
            expectedClosureMethods == 2 &&
                !closure.Methods.Any(m => m.Symbol.Contains(".SignExtendWord(", StringComparison.Ordinal)))
            Refuse("HWG0605", "Owned method dependency closure does not match the selected exact scalar projection.");

        RoslynHardwareBodyInspector inspector = new RoslynHardwareBodyInspector();
        foreach (IMethodSymbol? method in new[] { add!, helper! })
        {
            // The pinned DIVW/DIVUW bodies use pure early-return guards and
            // division, which the generic effect inspector intentionally does not
            // model. Their exact source, symbol, closure and signature are pinned;
            // semantics are represented by dedicated total 32-bit opcodes.
            if ((isDivideWord || isDivideUnsignedWord) && method!.Name == rootName)
                continue;
            MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)method.DeclaringSyntaxReferences.Single()
                .GetSyntax(cancellationToken);
            SemanticModel model = compilation.GetSemanticModel(syntax.SyntaxTree);
            // Roslyn exposes arrow-method semantics as IMethodBodyOperation.ExpressionBody,
            // not necessarily an operation for ArrowExpressionClause.Expression itself.
            IOperation? operation = syntax.Body is not null
                ? model.GetOperation(syntax.Body, cancellationToken)
                : (model.GetOperation(syntax, cancellationToken) as IMethodBodyOperation)?.ExpressionBody;
            if (operation is null)
                Refuse("HWG0605", $"No semantic body for {method.Name}.");
            HardwareAdmissionReport report = inspector.AnalyzeBody(method, operation!, null, binding, cancellationToken);
            if (report.Verdict != HwAdmissionVerdict.Admitted)
                Refuse("HWG0605", $"IOperation effect refusal for {method.Name}: " +
                    string.Join("; ", report.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
        }

        HwSourceOrigin origin = new HwSourceOrigin(GoldenRepository, expectedCommit, GoldenPath,
            projectionAssembly, GoldenType, rootName, symbolDigest, HwSourceRole.Primary);
        BoundedAddWordOperationLowerer lowerer = new BoundedAddWordOperationLowerer(compilation, origin, cancellationToken,
            isImmediateWord || isShiftImmediateWord, isShiftWord,
            isArithmeticRightShiftImmediate || isArithmeticRightShiftWord);
        (IReadOnlyList<HwNode>? nodes, string? finalValue) = isDivideWord
            ? lowerer.LowerPinnedDivideWord(add!)
            : isDivideUnsignedWord ? lowerer.LowerPinnedDivideUnsignedWord(add!)
            : lowerer.Lower(add!);

        HwBitVectorType u64 = new HwBitVectorType(64, HwSignedness.Unsigned);
        HwBitVectorType op2Type = add!.Parameters[1].Type.SpecialType == SpecialType.System_Int64
            ? new HwBitVectorType(64, HwSignedness.Signed) : u64;
        HwPortContract[] ports =
        [
            new("op1", HwPortDirection.Input, u64),
            new("op2", HwPortDirection.Input, op2Type),
            new("result", HwPortDirection.Output, u64)
        ];
        HwHardwareContract contract = new HwHardwareContract(binding.Hardware.SemanticId,
            HwModuleKind.Combinational, ports, new HwTimingContract(0, 1),
            Overflow: HwOverflowMode.Wrap);
        HwModule module = new HwModule(moduleName, moduleName, ports,
            [..nodes, new HwOutputDriveNode("out_driver", "result", finalValue, origin)],
            [], contract, origin);
        HwDesign design = new HwDesign("hwir/v0.1", module.Id, [module],
            new HwToolchainIdentity(toolchain.SdkPin, toolchain.LanguageVersion,
                toolchain.HardwareLanguageProfile, toolchain.Backend,
                RoslynVersion: typeof(CSharpCompilation).Assembly.GetName().Version?.ToString()),
            []);
        HwValidationResult validation = new ScalarCombinationalHardwareIrValidator().Validate(design,
            cancellationToken);
        if (!validation.Accepted || validation.Validated is null)
            Refuse("HWG0606", "Lowered Golden candidate failed typed HWIR semantics: " +
                string.Join("; ", validation.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));

        return new GoldenAddWordCandidate(validation.Validated!,
            Hex(SHA256.HashData(sourceBytes)), actualBlob, sourceDigest,
            closure.CanonicalDigest, symbolDigest);
    }

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    private static void Refuse(string code, string reason) =>
        throw new GoldenAddWordCandidateException(code, reason);
}

/// <summary>
/// Explicitly bounded IOperation→HWIR conversion: locals, owned scalar constants,
/// ordinary static helper invocation, unchecked add/sub/mul, pinned bitwise/masked
/// shifts, exact-width casts, and returns. No CFG scheduling or generalized
/// C# compilation is implied.
/// </summary>
internal sealed class BoundedAddWordOperationLowerer(
    CSharpCompilation compilation, HwSourceOrigin origin,
    CancellationToken cancellationToken, bool allowSignedImmediate = false,
    bool allowShiftImmediate = false, bool allowArithmeticRightShift = false)
{
    private readonly List<HwNode> _nodes = [];
    private readonly HashSet<IMethodSymbol> _active =
        new(SymbolEqualityComparer.Default);
    private int _nextId;

    public (IReadOnlyList<HwNode> Nodes, string Result) Lower(IMethodSymbol root)
    {
        if (root.Parameters.Length != 2 ||
            root.Parameters[0].Type.SpecialType != SpecialType.System_UInt64 ||
            root.Parameters[1].Type.SpecialType != (allowSignedImmediate
                ? SpecialType.System_Int64 : SpecialType.System_UInt64))
            Refuse("HWG0610", allowSignedImmediate
                ? "AddWordImmediate requires UInt64 and Int64 inputs."
                : "Top word operation requires two UInt64 inputs.");
        Dictionary<ISymbol, string> arguments = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default)
        {
            [root.Parameters[0]] = "op1",
            [root.Parameters[1]] = "op2"
        };
        string result = LowerMethod(root, arguments);
        if (_nodes.Count > 64)
            Refuse("HWG0610", "Bounded scalar operation budget exceeded.");
        return (_nodes.ToArray(), result);
    }

    private string LowerMethod(IMethodSymbol method, Dictionary<ISymbol, string> values)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_active.Add(method))
            Refuse("HWG0610", "Recursive helper call is unsupported.");
        MethodDeclarationSyntax declaration = method.DeclaringSyntaxReferences
            .Select(r => r.GetSyntax(cancellationToken))
            .OfType<MethodDeclarationSyntax>().Single();
        SemanticModel model = compilation.GetSemanticModel(declaration.SyntaxTree);
        string result;
        if (declaration.Body is not null)
        {
            IOperation? bodyOperation = model.GetOperation(declaration.Body, cancellationToken);
            if (bodyOperation is not IBlockOperation)
                Refuse("HWG0610", "Expected owned Roslyn block.");
            IBlockOperation block = (IBlockOperation)bodyOperation!;
            bool returned = false;
            result = "";
            foreach (IOperation statement in block.Operations)
            {
                switch (statement)
                {
                    case IVariableDeclarationGroupOperation group when !returned:
                        foreach (IVariableDeclarationOperation d in group.Declarations)
                        foreach (IVariableDeclaratorOperation declarator in d.Declarators)
                        {
                            if (declarator.Initializer is null || values.ContainsKey(declarator.Symbol))
                                Refuse("HWG0610", "Only once-initialized scalar locals are admitted.");
                            values.Add(declarator.Symbol, LowerValue(declarator.Initializer!.Value, values));
                        }
                        break;
                    case IReturnOperation ret when !returned && ret.ReturnedValue is not null:
                        result = LowerValue(ret.ReturnedValue, values);
                        returned = true;
                        break;
                    default:
                        Refuse("HWG0610", $"Unsupported method statement: {statement.Kind}.");
                        break;
                }
            }
            if (!returned)
                Refuse("HWG0610", "All bounded methods must return a scalar.");
        }
        else if (declaration.ExpressionBody is not null)
        {
            IMethodBodyOperation? body = model.GetOperation(declaration, cancellationToken) as IMethodBodyOperation;
            if (body?.ExpressionBody is not IBlockOperation)
                Refuse("HWG0610", "Missing Roslyn expression-bodied method block.");
            IBlockOperation expressionBlock = (IBlockOperation)body!.ExpressionBody!;
            if (expressionBlock.Operations.Length != 1 ||
                expressionBlock.Operations[0] is not IReturnOperation)
                Refuse("HWG0610", "Expression-bodied method needs one explicit semantic return.");
            IReturnOperation ret = (IReturnOperation)expressionBlock.Operations[0];
            if (ret.ReturnedValue is null)
                Refuse("HWG0610", "Expression body has no scalar return value.");
            result = LowerValue(ret.ReturnedValue!, values);
        }
        else
        {
            Refuse("HWG0610", "Missing source-owned method body.");
            throw new InvalidOperationException("Unreachable refusal.");
        }
        _active.Remove(method);
        return result;
    }

    /// <summary>
    /// Lowers only the source-hash-pinned Golden DivideWord declaration. The
    /// `divw32_trunc0` opcode is a total 32-bit contract that includes the
    /// Golden zero-divisor and INT_MIN/-1 cases; this is not general C# division.
    /// </summary>
    public (IReadOnlyList<HwNode> Nodes, string Result) LowerPinnedDivideWord(IMethodSymbol root)
    {
        if (root.Name != "DivideWord" || root.ReturnType.SpecialType != SpecialType.System_UInt64 ||
            root.Parameters.Length != 2 ||
            root.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) ||
            root.DeclaringSyntaxReferences.Length != 1)
            throw new GoldenAddWordCandidateException("HWG0612",
                "The exact pinned DivideWord signature is required for divw32_trunc0.");

        HwBitVectorType u64 = new(64, HwSignedness.Unsigned);
        HwBitVectorType u32 = new(32, HwSignedness.Unsigned);
        HwBitVectorType s32 = new(32, HwSignedness.Signed);
        HwBitVectorType s64 = new(64, HwSignedness.Signed);
        HwNode[] nodes =
        [
            new HwOperationNode("dividend_low32", "trunc", ["op1"], u32, Origin: origin),
            new HwOperationNode("divisor_low32", "trunc", ["op2"], u32, Origin: origin),
            new HwOperationNode("quotient_divw32", "divw32_trunc0",
                ["dividend_low32", "divisor_low32"], u32, Origin: origin),
            new HwOperationNode("quotient_signed32", "bitcast", ["quotient_divw32"], s32, Origin: origin),
            new HwOperationNode("quotient_sign_extended64", "sext", ["quotient_signed32"], s64, Origin: origin),
            new HwOperationNode("quotient_bits64", "bitcast", ["quotient_sign_extended64"], u64, Origin: origin)
        ];
        return (nodes, "quotient_bits64");
    }

    /// <summary>
    /// Lowers only the pinned Golden DivideUnsignedWord declaration. The
    /// `divuw32_divzero_ones` opcode is a total unsigned 32-bit quotient with
    /// the source's all-ones divide-by-zero value; sign extension remains an
    /// explicit source-owned output operation.
    /// </summary>
    public (IReadOnlyList<HwNode> Nodes, string Result) LowerPinnedDivideUnsignedWord(IMethodSymbol root)
    {
        if (root.Name != "DivideUnsignedWord" || root.ReturnType.SpecialType != SpecialType.System_UInt64 ||
            root.Parameters.Length != 2 ||
            root.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) ||
            root.DeclaringSyntaxReferences.Length != 1)
            throw new GoldenAddWordCandidateException("HWG0612",
                "The exact pinned DivideUnsignedWord signature is required for divuw32_divzero_ones.");

        HwBitVectorType u64 = new(64, HwSignedness.Unsigned);
        HwBitVectorType u32 = new(32, HwSignedness.Unsigned);
        HwBitVectorType s32 = new(32, HwSignedness.Signed);
        HwBitVectorType s64 = new(64, HwSignedness.Signed);
        HwNode[] nodes =
        [
            new HwOperationNode("dividend_low32", "trunc", ["op1"], u32, Origin: origin),
            new HwOperationNode("divisor_low32", "trunc", ["op2"], u32, Origin: origin),
            new HwOperationNode("quotient_divuw32", "divuw32_divzero_ones",
                ["dividend_low32", "divisor_low32"], u32, Origin: origin),
            new HwOperationNode("quotient_signed32", "bitcast", ["quotient_divuw32"], s32, Origin: origin),
            new HwOperationNode("quotient_sign_extended64", "sext", ["quotient_signed32"], s64, Origin: origin),
            new HwOperationNode("quotient_bits64", "bitcast", ["quotient_sign_extended64"], u64, Origin: origin)
        ];
        return (nodes, "quotient_bits64");
    }

    private string LowerValue(IOperation operation, Dictionary<ISymbol, string> values)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_nodes.Count >= 64)
            Refuse("HWG0610", "Operation budget exceeded.");

        switch (operation)
        {
            case IParameterReferenceOperation parameter when values.TryGetValue(
                    parameter.Parameter, out string? bound):
                return bound;
            case IOperation constant when constant.ConstantValue.HasValue:
                return EmitConstant(constant.ConstantValue.Value, Type(constant.Type));
            case ILocalReferenceOperation local when values.TryGetValue(local.Local, out string? value):
                return value;
            case IParenthesizedOperation paren:
                return LowerValue(paren.Operand, values);
            case IConversionOperation conversion:
            {
                if (conversion.IsChecked || conversion.Conversion.IsUserDefined ||
                    conversion.OperatorMethod is not null)
                    Refuse("HWG0611", "Checked/user-defined conversions are not admitted.");
                    string input = LowerValue(conversion.Operand, values);
                    HwBitVectorType from = Type(conversion.Operand.Type);
                    HwBitVectorType to = Type(conversion.Type);
                if (from == to) return input;
                string opcode = from.Width == to.Width ? "bitcast" :
                    from.Width > to.Width ? "trunc" :
                    from.Width < to.Width && from.Signedness == HwSignedness.Signed &&
                        to.Signedness == HwSignedness.Signed ? "sext" :
                    from.Width < to.Width && from.Signedness == HwSignedness.Unsigned &&
                        to.Signedness == HwSignedness.Unsigned ? "zext" :
                    throw new GoldenAddWordCandidateException("HWG0611",
                        "Unsupported signedness/width conversion.");
                return Emit(opcode, [input], to);
            }
            case IBinaryOperation binary:
            {
                if (binary.IsChecked || binary.OperatorMethod is not null ||
                    binary.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                        BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.LeftShift or
                        BinaryOperatorKind.RightShift) ||
                    (binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.LeftShift or
                        BinaryOperatorKind.RightShift) && !allowShiftImmediate)
                Refuse("HWG0612", "Only unchecked primitive scalar add/sub/mul and pinned masked word shifts are admitted.");
                    string lhs = LowerValue(binary.LeftOperand, values);
                    string rhs = LowerValue(binary.RightOperand, values);
                    HwBitVectorType resultType = Type(binary.Type);
                if (binary.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift)
                {
                    if (binary.OperatorKind == BinaryOperatorKind.RightShift && allowArithmeticRightShift)
                    {
                        HwBitVectorType i32 = new(32, HwSignedness.Signed);
                        HwBitVectorType u32 = new(32, HwSignedness.Unsigned);
                        if (resultType != i32 || Type(binary.LeftOperand.Type) != i32 ||
                            Type(binary.RightOperand.Type) != i32)
                            Refuse("HWG0612", "Pinned SRAIW requires Int32 data and Int32 masked shift count.");
                        string leftBits = Emit("bitcast", [lhs], u32);
                        string countBits = Emit("bitcast", [rhs], u32);
                        string shiftedBits = Emit("ashr32_mask5", [leftBits, countBits], u32);
                        return Emit("bitcast", [shiftedBits], i32);
                    }
                    if (resultType != new HwBitVectorType(32) ||
                        Type(binary.LeftOperand.Type) != resultType ||
                        Type(binary.RightOperand.Type) != new HwBitVectorType(32, HwSignedness.Signed))
                        Refuse("HWG0612", "The pinned word shift requires uint32 data and Int32 shift count.");
                    rhs = Emit("bitcast", [rhs], new HwBitVectorType(32));
                    return Emit(binary.OperatorKind == BinaryOperatorKind.LeftShift
                        ? "shl32_mask5" : "lshr32_mask5", [lhs, rhs], resultType);
                }
                if (binary.OperatorKind == BinaryOperatorKind.And)
                {
                    if (Type(binary.LeftOperand.Type) != resultType || Type(binary.RightOperand.Type) != resultType)
                        Refuse("HWG0612", "The pinned shift mask requires same-width integral operands.");
                    return Emit("and", [lhs, rhs], resultType);
                }
                if (Type(binary.LeftOperand.Type) != resultType ||
                    Type(binary.RightOperand.Type) != resultType)
                    Refuse("HWG0612", "Binary operand types disagree with result.");
                return Emit(binary.OperatorKind switch { BinaryOperatorKind.Add => "add", BinaryOperatorKind.Subtract => "sub", _ => "mul" },
                    [lhs, rhs], resultType);
            }
            case IInvocationOperation call:
            {
                    IMethodSymbol target = call.TargetMethod;
                if (!target.IsStatic || target.IsVirtual || target.IsGenericMethod ||
                    target.Name != "SignExtendWord" ||
                    !SymbolEqualityComparer.Default.Equals(target.ContainingAssembly,
                        compilation.Assembly) ||
                    call.Arguments.Length != target.Parameters.Length ||
                    target.DeclaringSyntaxReferences.Length != 1)
                    Refuse("HWG0613", "Helper is not exactly the owned static SignExtendWord.");
                    Dictionary<ISymbol, string> args = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
                for (int i = 0; i < call.Arguments.Length; i++)
                    args.Add(target.Parameters[i], LowerValue(call.Arguments[i].Value, values));
                return LowerMethod(target, args);
            }
            default:
                Refuse("HWG0614", $"Unsupported scalar IOperation '{operation.Kind}'.");
                throw new InvalidOperationException("Unreachable refusal.");
        }
    }

    private string Emit(string opcode, IReadOnlyList<string> operands, HwBitVectorType type)
    {
        string id = $"n{_nextId++:D4}";
        _nodes.Add(new HwOperationNode(id, opcode, operands.ToArray(), type,
            HwOverflowMode.Wrap, HwFaultSemantics.None, origin));
        return id;
    }

    private string EmitConstant(object? value, HwBitVectorType type)
    {
        if (!allowShiftImmediate || type.Width is not (32 or 64) || value is null)
            Refuse("HWG0614", "Only pinned shift-mask integer constants are admitted.");
        BigInteger bits;
        try { bits = new BigInteger(Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture)); }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        { Refuse("HWG0614", "Shift-mask constant is not a bounded integer."); throw; }
        BigInteger mask = (BigInteger.One << type.Width) - 1;
        string id = $"n{_nextId++:D4}";
        _nodes.Add(new HwConstantNode(id, type,
            (bits & mask).ToString($"b{type.Width}", System.Globalization.CultureInfo.InvariantCulture), origin));
        return id;
    }

    private static HwBitVectorType Type(ITypeSymbol? symbol) => symbol?.SpecialType switch
    {
        SpecialType.System_UInt32 => new(32, HwSignedness.Unsigned),
        SpecialType.System_Int32 => new(32, HwSignedness.Signed),
        SpecialType.System_UInt64 => new(64, HwSignedness.Unsigned),
        SpecialType.System_Int64 => new(64, HwSignedness.Signed),
        _ => throw new GoldenAddWordCandidateException("HWG0615",
            "Unsupported scalar type/width.")
    };

    private static void Refuse(string code, string reason) =>
        throw new GoldenAddWordCandidateException(code, reason);
}
