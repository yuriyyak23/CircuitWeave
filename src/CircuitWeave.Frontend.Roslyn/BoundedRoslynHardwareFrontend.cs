using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Prototype-only extraction. Provenance gaps are data, and this result is never a lock.</summary>
public sealed record PrototypeRoslynCandidateResult(string Status, string SourceRevision,
    IReadOnlyList<string> ProvenanceGaps, HardwareFrontendResult Extraction,
    IReadOnlyList<HwDiagnostic> Diagnostics)
{
    internal static PrototypeRoslynCandidateResult Refused(string code, string message)
    {
        HardwareFrontendResult extraction = new(
            new HardwareAdmissionReport(HwAdmissionVerdict.Refused,
                [new HwDiagnostic(code, HwDiagnosticSeverity.Error, message)], null, "hwp-scalar-v1"),
            null, []);
        return new("Refused", "NotEstablished", ["git-commit"], extraction,
            extraction.Admission.Diagnostics);
    }
}

public sealed record PinnedRoslynTypeDeclarationV1(string Symbol, string Kind,
    string RelativePath, int StartLine, int StartColumn, string AssemblyName = "");
public sealed record PinnedRoslynMethodDeclarationV1(string ContainingType, string MemberId,
    string RelativePath, int StartLine, int StartColumn, string Kind, string Accessibility, bool IsStatic,
    string AssemblyName = "")
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Microsoft.CodeAnalysis.Text.TextSpan DeclarationSpan { get; init; }
}

/// <summary>
/// Immutable compiler input byte snapshot for the bounded candidate-only semantic frontend.
/// This is NOT an independent P02/CW-INT-04 source verifier or a HardwareBridge sidecar reader.
/// The caller must independently qualify all compiler/assembly provenance before acceptance.
/// </summary>
public sealed class PinnedRoslynCandidateInputs
{
    /// <summary>Decodes captured UTF-8 bytes, treating an initial BOM as an encoding signature.</summary>
    public static string DecodeUtf8Source(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
            bytes = bytes[3..];
        return new UTF8Encoding(false, true).GetString(bytes);
    }

    private readonly byte[] _source;
    private readonly byte[] _coreLibrary;
    private readonly string[] _defines;
    private readonly RoslynIndependentBindingCapture? _profiledCapture;
    private readonly string? _profileDigest;
    private readonly RoslynBindingCapturedFile[]? _explicitSources;
    private readonly RoslynBindingCapturedFile[]? _explicitMetadata;
    private readonly string _configuration = "ExplicitFilesOnly";
    private readonly string _targetFramework = "unspecified";
    private readonly string? _projectSha256;
    private readonly string _captureCoverage = "ExplicitFilesOnly";
    private readonly string? _compileItemMode;
    private readonly IReadOnlyList<PinnedRoslynProjectNodeV1> _projectReferences = [];
    private readonly IReadOnlyList<PinnedRoslynGeneratedSourceV1> _generatedSources = [];
    private readonly string? _generatorInputsDigest;
    private readonly PinnedRoslynGeneratorObservationV1? _generatorObservation;
    private readonly string _nullableMode = "disable";
    private readonly string _implicitUsingsMode = "disable";
    private readonly string? _languageVersion;
    private readonly string? _outputType;
    private readonly SemaphoreSlim _compileGate = new(1, 1);
    private CSharpCompilation? _compiledRoot;
    private PinnedRoslynProjectGraphCompilationV1? _compiledGraph;

    public PinnedRoslynCandidateInputs(RoslynIndependentBindingCapture capture, string primarySourcePath)
    {
        ArgumentNullException.ThrowIfNull(capture);
        if (capture.CscProfile is null)
            throw new ArgumentException("An explicit Csc v2 profile is required.", nameof(capture));
        RoslynBindingCapturedFile primary = capture.Sources.Single(f => f.RelativePath == primarySourcePath);
        _profiledCapture = capture;
        _profileDigest = RoslynIndependentBindingSourceVerifier.ComputeCompilerInputsDigest(capture,
            Hash(capture.Pe), Hash(capture.Pdb));
        _source = primary.Bytes.ToArray();
        _coreLibrary = [];
        _defines = [];
        SourcePath = primary.RelativePath;
        AssemblyName = capture.AssemblyName;
        SourceByteSha256 = Hash(_source);
        CoreLibrarySha256 = "";
    }

    public PinnedRoslynCandidateInputs(string sourcePath, string assemblyName,
        byte[] sourceBytes, byte[] coreLibraryImage, IEnumerable<string>? defines = null)
    {
        ArgumentNullException.ThrowIfNull(sourceBytes);
        ArgumentNullException.ThrowIfNull(coreLibraryImage);
        if (string.IsNullOrWhiteSpace(sourcePath) || sourcePath.StartsWith('/') ||
            sourcePath.Contains('\\') || sourcePath.Split('/').Any(s => s is "" or "." or "..") ||
            string.IsNullOrWhiteSpace(assemblyName) || assemblyName.Length > 256)
            throw new ArgumentException("An unambiguous relative source path and assembly are required.");
        _source = (byte[])sourceBytes.Clone();
        _coreLibrary = (byte[])coreLibraryImage.Clone();
        _defines = (defines ?? []).ToArray();
        if (_source.Length is < 1 or > 8_000_000 ||
            _coreLibrary.Length is < 1 or > 32_000_000 ||
            _defines.Length > 32 || _defines.Any(d => !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(d)) ||
            !_defines.SequenceEqual(_defines.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal) ||
            _defines.Distinct(StringComparer.Ordinal).Count() != _defines.Length)
            throw new ArgumentException("Source/reference/defines budget or canonical encoding violated.");
        // Strict UTF-8: never silently replace malformed bytes before semantic binding.
        _ = DecodeUtf8Source(_source);
        SourcePath = sourcePath;
        AssemblyName = assemblyName;
        SourceByteSha256 = Hash(_source);
        CoreLibrarySha256 = Hash(_coreLibrary);
    }

    /// <summary>Exact explicit compiler inputs; this does not claim MSBuild project coverage or independent qualification.</summary>
    public PinnedRoslynCandidateInputs(string primarySourcePath, string assemblyName,
        IReadOnlyList<(string Path, byte[] Bytes, string Sha256)> sources,
        IReadOnlyList<(string Path, byte[] Bytes, string Sha256)> metadataReferences,
        IEnumerable<string>? defines = null, string configuration = "ExplicitFilesOnly",
        string targetFramework = "unspecified", string? projectSha256 = null,
        string captureCoverage = "ExplicitFilesOnly", string? compileItemMode = null,
        IReadOnlyList<PinnedRoslynProjectNodeV1>? projectReferences = null,
        IReadOnlyList<PinnedRoslynGeneratedSourceV1>? generatedSources = null,
        string? generatorInputsDigest = null,
        PinnedRoslynGeneratorObservationV1? generatorObservation = null,
        string nullableMode = "disable", string implicitUsingsMode = "disable",
        string? languageVersion = null, string? outputType = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(metadataReferences);
        static bool Safe(string p) => !string.IsNullOrWhiteSpace(p) && p.Length <= 1024 &&
            p.IsNormalized(NormalizationForm.FormC) && !p.StartsWith('/') &&
            !p.Contains('\\') && !p.Contains(':') &&
            p.Split('/').All(x => x is not ("" or "." or ".."));
        static RoslynBindingCapturedFile[] Freeze(IReadOnlyList<(string Path, byte[] Bytes, string Sha256)> rows, int maxBytes) =>
            rows.Select(r =>
            {
                if (!Safe(r.Path) || r.Bytes is null || r.Bytes.Length < 1 || r.Bytes.Length > maxBytes)
                    throw new ArgumentException("Invalid path or byte limit in explicit capture.");
                byte[] bytes = (byte[])r.Bytes.Clone();
                if (r.Sha256 != Hash(bytes))
                    throw new ArgumentException("SHA-256 pin mismatch in explicit capture.");
                return new RoslynBindingCapturedFile(r.Path, bytes);
            }).ToArray();
        if (string.IsNullOrWhiteSpace(assemblyName) || assemblyName.Length > 128 ||
            sources.Count is < 1 or > 2048 || metadataReferences.Count is < 1 or > 2048)
            throw new ArgumentException("Invalid assembly or explicit capture count.");
        _explicitSources = Freeze(sources, 4 * 1024 * 1024);
        _explicitMetadata = Freeze(metadataReferences, 32 * 1024 * 1024);
        if (_explicitSources.Sum(f => (long)f.Bytes.Length) > 16 * 1024 * 1024 ||
            _explicitMetadata.Sum(f => (long)f.Bytes.Length) > 128 * 1024 * 1024 ||
            _explicitSources.Concat(_explicitMetadata).Select(f => f.RelativePath)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != sources.Count + metadataReferences.Count)
            throw new ArgumentException("Duplicate path or explicit capture byte budget exceeded.");
        foreach (RoslynBindingCapturedFile f in _explicitSources)
        {
            ReadOnlySpan<byte> bytes = f.Bytes.Span;
            _ = DecodeUtf8Source(bytes);
        }
        _defines = (defines ?? []).ToArray();
        if (configuration is not ("ExplicitFilesOnly" or "Debug" or "Release") ||
            targetFramework is not ("unspecified" or "net10.0" or "net11.0") ||
            (projectSha256 is not null && projectSha256 is not { Length: 64 }) ||
            (projectSha256 is not null && projectSha256.Any(c => !Uri.IsHexDigit(c))) ||
            (targetFramework != "unspecified" && projectSha256 is null) ||
            captureCoverage is not ("ExplicitFilesOnly" or "ProjectEvaluated") ||
            (captureCoverage == "ExplicitFilesOnly" && (projectSha256 is not null || compileItemMode is not null)) ||
            (captureCoverage == "ProjectEvaluated" && (targetFramework == "unspecified" ||
                compileItemMode is not ("ExplicitIncludes" or "SdkDefaults"))) ||
            nullableMode is not ("disable" or "enable") ||
            implicitUsingsMode is not ("disable" or "enable") ||
            languageVersion is not (null or "13.0" or "15.0") ||
            outputType is not (null or "Library" or "Exe") ||
            (generatorInputsDigest is not null && (generatorInputsDigest.Length != 64 || generatorInputsDigest.Any(c => !Uri.IsHexDigit(c)))) )
            throw new ArgumentException("Compilation configuration identity is invalid or incomplete.");
        _configuration = configuration;
        _targetFramework = targetFramework;
        _projectSha256 = projectSha256?.ToLowerInvariant();
        _captureCoverage = captureCoverage;
        _compileItemMode = compileItemMode;
        _nullableMode = nullableMode;
        _implicitUsingsMode = implicitUsingsMode;
        _languageVersion = languageVersion;
        _outputType = outputType;
        _projectReferences = projectReferences?.ToArray() ?? [];
        _generatedSources = ValidateGeneratedSources(generatedSources ?? [], _explicitSources);
        _generatorInputsDigest = generatorInputsDigest?.ToLowerInvariant();
        _generatorObservation = PinnedRoslynProjectNodeV1.ValidateObservation(
            generatorObservation, _generatedSources, _generatorInputsDigest);
        ValidateProjectGraph(_projectReferences, assemblyName);
        if (_defines.Length > 32 || _defines.Any(d => !SyntaxFacts.IsValidIdentifier(d)) ||
            !_defines.SequenceEqual(_defines.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal) ||
            _defines.Distinct(StringComparer.Ordinal).Count() != _defines.Length)
            throw new ArgumentException("Defines must be unique, sorted identifiers.");
        RoslynBindingCapturedFile primary = _explicitSources.SingleOrDefault(f => f.RelativePath == primarySourcePath)
            ?? throw new ArgumentException("Primary source must be present in the explicit capture.");
        _source = primary.Bytes.ToArray();
        _coreLibrary = [];
        SourcePath = primarySourcePath;
        AssemblyName = assemblyName;
        SourceByteSha256 = Hash(_source);
        CoreLibrarySha256 = "";
    }

    public string SourcePath { get; }
    public string AssemblyName { get; }
    public bool HasProjectReferences => _projectReferences.Count > 0;
    public string SourceByteSha256 { get; }
    public string CoreLibrarySha256 { get; }
    public string? OutputType => _outputType;

    public string ComputeInputsDigest(HwToolchainIdentity toolchain)
        => ComputeInputsDigest(toolchain, validateProjectNodes: true);

    private string ComputeInputsDigest(HwToolchainIdentity toolchain, bool validateProjectNodes)
    {
        string digest = ComputeLegacyInputsDigest(toolchain, validateProjectNodes);
        if (_languageVersion is not null)
            digest = Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-compiler-inputs/project-language-version/v1",
                BaseInputsSha256 = digest,
                LanguageVersion = _languageVersion,
                ProjectGraph = _projectReferences.Select(ProjectLanguageVersionDigestShape)
            })));
        if (_outputType is null) return digest;
        return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
        {
            Schema = "CircuitWeave/roslyn-compiler-inputs/project-output-type/v1",
            BaseInputsSha256 = digest,
            OutputType = _outputType,
            ProjectGraph = _projectReferences.Select(ProjectOutputTypeDigestShape)
        })));
    }

    private string ComputeLegacyInputsDigest(HwToolchainIdentity toolchain, bool validateProjectNodes)
    {
        ArgumentNullException.ThrowIfNull(toolchain);
        if (validateProjectNodes)
            ValidateProjectNodeGeneratedSources(toolchain, _projectReferences);
        if (_explicitSources is not null && _generatorObservation is not null)
        {
            PinnedRoslynCandidateInputs preGeneratorInputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
                _explicitSources.Select(file => (file.RelativePath, file.Bytes.ToArray(), Hash(file.Bytes.ToArray()))).ToArray(),
                _explicitMetadata!.Select(file => (file.RelativePath, file.Bytes.ToArray(), Hash(file.Bytes.ToArray()))).ToArray(),
                _defines, _configuration, _targetFramework, _projectSha256, _captureCoverage,
                _compileItemMode, _projectReferences, generatorInputsDigest: _generatorInputsDigest,
                nullableMode: _nullableMode, implicitUsingsMode: _implicitUsingsMode,
                languageVersion: _languageVersion, outputType: _outputType);
            string inputSnapshotSha256 = preGeneratorInputs.ComputeInputsDigest(toolchain, validateProjectNodes: false);
            if (_generatorObservation.InputSnapshotSha256 != inputSnapshotSha256)
                throw new InvalidDataException("Zero-output generator observation input digest does not match the captured compiler snapshot.");
            return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-compiler-inputs/v6", InputSnapshotSha256 = inputSnapshotSha256,
                SourcePath, AssemblyName,
                Sources = _explicitSources.Select(file => new { file.RelativePath, Sha256 = Hash(file.Bytes.ToArray()) }),
                Metadata = _explicitMetadata!.Select(file => new { file.RelativePath, Sha256 = Hash(file.Bytes.ToArray()) }),
                Defines = _defines, Configuration = _configuration, TargetFramework = _targetFramework,
                ProjectSha256 = _projectSha256, CaptureCoverage = _captureCoverage, CompileItemMode = _compileItemMode,
                ProjectGraph = _projectReferences.Select(ProjectNodeDigestShape),
                GeneratedSources = GeneratedDigestShape(_generatedSources),
                GeneratorInputsSha256 = _generatorInputsDigest, GeneratorObservation = _generatorObservation,
                CompilerOptions = CompilerOptionsFor(_configuration, _nullableMode, _implicitUsingsMode), Toolchain = toolchain
            })));
        }
        if (_explicitSources is not null && _generatorInputsDigest is not null && _generatedSources.Count > 0)
        {
            HashSet<string> generatedPaths = _generatedSources.Select(row => row.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            (string RelativePath, byte[], string)[] inputSources = _explicitSources.Where(file => !generatedPaths.Contains(file.RelativePath))
                .Select(file => (file.RelativePath, file.Bytes.ToArray(), Hash(file.Bytes.ToArray()))).ToArray();
            PinnedRoslynCandidateInputs baseInputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName, inputSources,
                _explicitMetadata!.Select(file => (file.RelativePath, file.Bytes.ToArray(), Hash(file.Bytes.ToArray()))).ToArray(),
                _defines, _configuration, _targetFramework, _projectSha256, _captureCoverage,
                _compileItemMode, _projectReferences, generatorInputsDigest: _generatorInputsDigest,
                nullableMode: _nullableMode, implicitUsingsMode: _implicitUsingsMode,
                languageVersion: _languageVersion, outputType: _outputType);
            string inputSnapshotSha256 = baseInputs.ComputeInputsDigest(toolchain, validateProjectNodes: false);
            if (_generatedSources.Any(row => row.InputSnapshotSha256 != inputSnapshotSha256))
                throw new InvalidDataException("Generated-source observer input snapshot SHA does not match the captured pre-generator compiler inputs.");
            return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-compiler-inputs/v5", InputSnapshotSha256 = inputSnapshotSha256,
                SourcePath, AssemblyName,
                Sources = _explicitSources.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Metadata = _explicitMetadata!.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Defines = _defines, Configuration = _configuration, TargetFramework = _targetFramework,
                ProjectSha256 = _projectSha256, CaptureCoverage = _captureCoverage, CompileItemMode = _compileItemMode,
                ProjectGraph = _projectReferences.Select(ProjectNodeDigestShape),
                GeneratedSources = GeneratedDigestShape(_generatedSources), GeneratorInputsSha256 = _generatorInputsDigest,
                CompilerOptions = CompilerOptionsFor(_configuration, _nullableMode, _implicitUsingsMode), Toolchain = toolchain
            })));
        }
        if (_explicitSources is not null && _generatedSources.Count > 0)
        {
            HashSet<string> generatedPaths = _generatedSources.Select(row => row.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            (string RelativePath, byte[], string)[] inputSources = _explicitSources.Where(file => !generatedPaths.Contains(file.RelativePath))
                .Select(file => (file.RelativePath, file.Bytes.ToArray(), Hash(file.Bytes.ToArray()))).ToArray();
            PinnedRoslynCandidateInputs baseInputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
                inputSources, _explicitMetadata!.Select(file =>
                    (file.RelativePath, file.Bytes.ToArray(), Hash(file.Bytes.ToArray()))).ToArray(),
                _defines, _configuration, _targetFramework, _projectSha256, _captureCoverage,
                _compileItemMode, _projectReferences,
                nullableMode: _nullableMode, implicitUsingsMode: _implicitUsingsMode,
                languageVersion: _languageVersion, outputType: _outputType);
            string inputSnapshotSha256 = baseInputs.ComputeInputsDigest(toolchain, validateProjectNodes: false);
            if (_generatedSources.Any(row => row.InputSnapshotSha256 != inputSnapshotSha256))
                throw new InvalidDataException("Generated-source observer input snapshot SHA does not match the captured pre-generator compiler inputs.");
            return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-compiler-inputs/v4", InputSnapshotSha256 = inputSnapshotSha256,
                SourcePath, AssemblyName,
                Sources = _explicitSources.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Metadata = _explicitMetadata!.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Defines = _defines, Configuration = _configuration, TargetFramework = _targetFramework,
                ProjectSha256 = _projectSha256, CaptureCoverage = _captureCoverage, CompileItemMode = _compileItemMode,
                ProjectGraph = _projectReferences.Select(ProjectNodeDigestShape),
                GeneratedSources = GeneratedDigestShape(_generatedSources),
                CompilerOptions = CompilerOptionsFor(_configuration, _nullableMode, _implicitUsingsMode), Toolchain = toolchain
            })));
        }
        if (_explicitSources is not null && _generatorInputsDigest is not null)
            return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-compiler-inputs/v4", SourcePath, AssemblyName,
                Sources = _explicitSources.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Metadata = _explicitMetadata!.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Defines = _defines, Configuration = _configuration, TargetFramework = _targetFramework,
                ProjectSha256 = _projectSha256, CaptureCoverage = _captureCoverage, CompileItemMode = _compileItemMode,
                ProjectGraph = _projectReferences.Select(ProjectNodeDigestShape), GeneratorInputsSha256 = _generatorInputsDigest,
                CompilerOptions = CompilerOptionsFor(_configuration, _nullableMode, _implicitUsingsMode), Toolchain = toolchain
            })));
        if (_explicitSources is not null)
            return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-compiler-inputs/v3", SourcePath, AssemblyName,
                Sources = _explicitSources.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Metadata = _explicitMetadata!.Select(f => new { f.RelativePath, Sha256 = Hash(f.Bytes.ToArray()) }),
                Defines = _defines, Configuration = _configuration, TargetFramework = _targetFramework,
                ProjectSha256 = _projectSha256, CaptureCoverage = _captureCoverage, CompileItemMode = _compileItemMode,
                ProjectGraph = _projectReferences.Select(ProjectNodeDigestShape),
                CompilerOptions = CompilerOptionsFor(_configuration, _nullableMode, _implicitUsingsMode), Toolchain = toolchain
            })));
        if (_profileDigest is not null)
            return Hash(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
            {
                Schema = "CircuitWeave/roslyn-bounded-candidate-inputs/v2",
                SourcePath, AssemblyName, CompilerInputsDigest = _profileDigest, Toolchain = toolchain
            })));
        return Hash(Encoding.UTF8.GetBytes(string.Join("\n", new[]
        {
            "CircuitWeave/roslyn-bounded-candidate-inputs/v1",
            SourcePath, AssemblyName, SourceByteSha256, CoreLibrarySha256,
            "Csc:" + CompilerOptionsFor(_configuration, _nullableMode, _implicitUsingsMode),
            string.Join(",", _defines), toolchain.SdkVersion, toolchain.LanguageVersion,
            toolchain.RoslynVersion ?? "", toolchain.HardwareLanguageProfile, toolchain.BackendId, ""
        })));
    }

    private static void ValidateProjectNodeGeneratedSources(HwToolchainIdentity toolchain,
        IReadOnlyList<PinnedRoslynProjectNodeV1> nodes)
    {
        foreach (PinnedRoslynProjectNodeV1 node in nodes)
        {
            ValidateProjectNodeGeneratedSources(toolchain, node.ProjectReferences);
            if (node.GeneratedSources.Count == 0 && node.GeneratorObservation is null) continue;
            HashSet<string> generatedPaths = node.GeneratedSources.Select(row => row.Path)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            PinnedRoslynProjectFileV1[] originalSources = node.FrozenSources.Where(file => !generatedPaths.Contains(file.Path)).ToArray();
            if (originalSources.Length == 0)
                throw new InvalidDataException("Observed project node has no original compiler source.");
            PinnedRoslynCandidateInputs preGenerator = new(originalSources[0].Path, node.AssemblyName,
                originalSources.Select(file => (file.Path, file.Bytes, file.Sha256)).ToArray(),
                node.FrozenMetadataReferences.Select(file => (file.Path, file.Bytes, file.Sha256)).ToArray(),
                node.Defines, node.Configuration, node.TargetFramework, node.ProjectSha256,
                "ProjectEvaluated", node.CompileItemMode,
                node.ProjectReferences.Count == 0 ? null : node.ProjectReferences.ToArray(),
                generatorInputsDigest: node.GeneratorInputsSha256,
                nullableMode: node.NullableMode, implicitUsingsMode: node.ImplicitUsingsMode,
                languageVersion: node.LanguageVersion, outputType: node.OutputType);
            string expected = preGenerator.ComputeInputsDigest(toolchain, validateProjectNodes: false);
            if (node.GeneratedSources.Any(row => row.InputSnapshotSha256 != expected))
                throw new InvalidDataException("Generated-source observer input snapshot SHA does not match its owning project node: " + node.ProjectId);
            if (node.GeneratorObservation is { } observation && observation.InputSnapshotSha256 != expected)
                throw new InvalidDataException("Zero-output generator observation input snapshot SHA does not match its owning project node: " + node.ProjectId);
        }
    }

    private static object GeneratedDigestShape(IReadOnlyList<PinnedRoslynGeneratedSourceV1> generatedSources) =>
        generatedSources.Select(row => new { row.Path, row.HintName, row.GeneratorTypeIdentity,
            row.AnalyzerPath, row.AnalyzerSha256, row.Sha256, row.InputSnapshotSha256,
            row.SandboxRequestSha256, row.Evidence, row.Execution }).ToArray();

    private static object ProjectNodeDigestShape(PinnedRoslynProjectNodeV1 node)
    {
        object shape = ProjectNodeDigestBaseShape(node);
        shape = node.NullableMode == "disable" && node.ImplicitUsingsMode == "disable"
            ? shape
            : new { NullableMode = node.NullableMode, ImplicitUsingsMode = node.ImplicitUsingsMode, Node = shape };
        if (node.GlobalPropertiesToRemove is not null)
            shape = new
            {
                Schema = "CircuitWeave/roslyn-project-reference-edge-properties/v1",
                GlobalPropertiesToRemove = node.GlobalPropertiesToRemove,
                Node = shape
            };
        if (node.GlobalPropertiesToAdd is not null)
            shape = new
            {
                Schema = "CircuitWeave/roslyn-project-reference-incoming-global-properties/v1",
                GlobalPropertiesToAdd = node.GlobalPropertiesToAdd.Select(property =>
                    new { property.Name, property.Value }).ToArray(),
                Node = shape
            };
        return node.FrameworkReferenceProfile is null ? shape : new
        {
            Schema = "CircuitWeave/roslyn-framework-reference-profile/v1",
            FrameworkReferenceProfile = node.FrameworkReferenceProfile,
            Node = shape
        };
    }

    private static object ProjectLanguageVersionDigestShape(PinnedRoslynProjectNodeV1 node) => new
    {
        node.ProjectId,
        node.LanguageVersion,
        ProjectReferences = node.ProjectReferences.Select(ProjectLanguageVersionDigestShape)
    };

    private static object ProjectOutputTypeDigestShape(PinnedRoslynProjectNodeV1 node) => new
    {
        node.ProjectId,
        node.OutputType,
        ProjectReferences = node.ProjectReferences.Select(ProjectOutputTypeDigestShape)
    };

    private static object ProjectNodeDigestBaseShape(PinnedRoslynProjectNodeV1 node)
    {
        if (node.GeneratorObservation is { } observation)
            return new
            {
                node.ProjectId, node.AssemblyName, node.ProjectSha256, node.TargetFramework, node.Configuration,
                node.CompileItemMode, node.Defines,
                Sources = node.FrozenSources.Select(file => new { file.Path, file.Sha256 }),
                MetadataReferences = node.FrozenMetadataReferences.Select(file => new { file.Path, file.Sha256 }),
                ProjectReferences = node.ProjectReferences.Select(ProjectNodeDigestShape),
                GeneratedSources = GeneratedDigestShape(node.GeneratedSources),
                node.GeneratorInputsSha256, GeneratorObservation = observation
            };
        if (node.GeneratedSources.Count == 0 && node.GeneratorInputsSha256 is null)
            return new
            {
                node.ProjectId, node.AssemblyName, node.ProjectSha256, node.TargetFramework, node.Configuration,
                node.Defines,
                Sources = node.FrozenSources.Select(file => new { file.Path, file.Sha256 }),
                MetadataReferences = node.FrozenMetadataReferences.Select(file => new { file.Path, file.Sha256 }),
                ProjectReferences = node.ProjectReferences.Select(ProjectNodeDigestShape)
            };
        if (node.GeneratedSources.Count == 0)
            return new
            {
                node.ProjectId, node.AssemblyName, node.ProjectSha256, node.TargetFramework, node.Configuration,
                node.Defines,
                Sources = node.FrozenSources.Select(file => new { file.Path, file.Sha256 }),
                MetadataReferences = node.FrozenMetadataReferences.Select(file => new { file.Path, file.Sha256 }),
                ProjectReferences = node.ProjectReferences.Select(ProjectNodeDigestShape),
                node.GeneratorInputsSha256
            };
        if (node.GeneratorInputsSha256 is null)
            return new
            {
                node.ProjectId, node.AssemblyName, node.ProjectSha256, node.TargetFramework, node.Configuration,
                node.Defines,
                Sources = node.FrozenSources.Select(file => new { file.Path, file.Sha256 }),
                MetadataReferences = node.FrozenMetadataReferences.Select(file => new { file.Path, file.Sha256 }),
                ProjectReferences = node.ProjectReferences.Select(ProjectNodeDigestShape),
                GeneratedSources = GeneratedDigestShape(node.GeneratedSources)
            };
        return new
        {
            node.ProjectId, node.AssemblyName, node.ProjectSha256, node.TargetFramework, node.Configuration,
            node.CompileItemMode,
            node.Defines,
            Sources = node.FrozenSources.Select(file => new { file.Path, file.Sha256 }),
            MetadataReferences = node.FrozenMetadataReferences.Select(file => new { file.Path, file.Sha256 }),
            ProjectReferences = node.ProjectReferences.Select(ProjectNodeDigestShape),
            GeneratedSources = GeneratedDigestShape(node.GeneratedSources),
            node.GeneratorInputsSha256
        };
    }

    private static PinnedRoslynGeneratedSourceV1[] ValidateGeneratedSources(
        IReadOnlyList<PinnedRoslynGeneratedSourceV1> generatedSources,
        IReadOnlyList<RoslynBindingCapturedFile>? sources)
    {
        if (generatedSources.Count > 2048) throw new ArgumentException("Generated source count exceeds its cap.");
        Dictionary<string, string> sourceHashes = (sources ?? []).ToDictionary(file => file.RelativePath,
            file => Hash(file.Bytes.ToArray()), StringComparer.OrdinalIgnoreCase);
        string? previous = null;
        foreach (PinnedRoslynGeneratedSourceV1 generated in generatedSources)
        {
            if (generated is null || string.IsNullOrWhiteSpace(generated.Path) ||
                !generated.Path.StartsWith("generated/", StringComparison.Ordinal) ||
                generated.Path.Contains('\\') || generated.Path.Contains(':') || generated.Path.Split('/')
                    .Any(part => part is ("" or "." or "..")) ||
                generated.HintName.Length is < 1 or > 1024 || generated.HintName.Any(char.IsControl) ||
                generated.GeneratorTypeIdentity.Length is < 1 or > 1024 || generated.GeneratorTypeIdentity.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(generated.AnalyzerPath) || generated.AnalyzerPath.Contains('\\') ||
                generated.AnalyzerPath.Contains(':') || generated.AnalyzerPath.Split('/').Any(part => part is ("" or "." or "..")) ||
                generated.AnalyzerSha256.Length != 64 || generated.Sha256.Length != 64 ||
                generated.InputSnapshotSha256.Length != 64 || generated.SandboxRequestSha256.Length != 64 ||
                generated.Evidence != "StructuralOnly" || generated.Execution != "NotEstablished" ||
                !sourceHashes.TryGetValue(generated.Path, out string? sourceSha) || sourceSha != generated.Sha256 ||
                (previous is not null && StringComparer.Ordinal.Compare(previous, generated.Path) >= 0))
                throw new ArgumentException("Generated source lineage must be sorted and bind a captured source path and SHA.");
            previous = generated.Path;
        }
        return generatedSources.ToArray();
    }

    public HardwareSourceRequest CreateRequest(HwToolchainIdentity toolchain,
        string exactRootSelector) => new(
            _profiledCapture?.Sources.Select(f => f.RelativePath).ToArray() ?? _explicitSources?.Select(f => f.RelativePath).ToArray() ?? [SourcePath],
            [exactRootSelector],
            (_profiledCapture?.Metadata ?? _explicitMetadata)?.Select(f => "sha256:" +
                Convert.ToHexString(SHA256.HashData(f.Bytes.Span)).ToLowerInvariant()).ToArray() ??
                ["sha256:" + CoreLibrarySha256],
            [exactRootSelector], toolchain, ComputeInputsDigest(toolchain));

    public bool MatchesSourcePin(string assemblyName, string path, string sha256) =>
        SourceAssemblyPins().TryGetValue(path, out string? owner) && owner == assemblyName &&
        SourcePins().TryGetValue(path, out string? pin) &&
        string.Equals(pin, sha256, StringComparison.OrdinalIgnoreCase);

    internal Dictionary<string, string> SourcePins()
    {
        Dictionary<string, string> pins = (_profiledCapture?.Sources ?? _explicitSources)?.ToDictionary(f => f.RelativePath,
            f => Convert.ToHexString(SHA256.HashData(f.Bytes.Span)).ToLowerInvariant(),
            StringComparer.Ordinal) ?? new(StringComparer.Ordinal) { [SourcePath] = SourceByteSha256 };
        AddProjectSourcePins(_projectReferences, pins, null);
        return pins;
    }

    internal System.Collections.Immutable.ImmutableArray<StepMemorySourceFilePin> SourceFilePins()
    {
        var result = System.Collections.Immutable.ImmutableArray.CreateBuilder<StepMemorySourceFilePin>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        void Add(string path, ReadOnlySpan<byte> bytes, string expected)
        {
            if (string.IsNullOrEmpty(path) || path.Contains('\\') || path.Contains('\0') ||
                path.Split('/').Any(part => part is "" or "." or "..") || !paths.Add(path) ||
                bytes.Length > 4 * 1024 * 1024 || ++total > 2048)
                throw new InvalidDataException("Invalid or duplicate source snapshot path or count.");
            string hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (!string.Equals(hash, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Source snapshot digest mismatch.");
            result.Add(new(path, System.Collections.Immutable.ImmutableArray.CreateRange(bytes.ToArray()), hash));
        }
        var root = _profiledCapture?.Sources ?? _explicitSources;
        if (root is null) Add(SourcePath, _source, SourceByteSha256);
        else foreach (var source in root) Add(source.RelativePath, source.Bytes.Span, Convert.ToHexStringLower(SHA256.HashData(source.Bytes.Span)));
        void Visit(IReadOnlyList<PinnedRoslynProjectNodeV1> nodes)
        {
            foreach (var node in nodes)
            {
                foreach (var source in node.FrozenSources) Add("project/" + node.ProjectId + "/" + source.Path, source.Bytes, source.Sha256);
                Visit(node.ProjectReferences);
            }
        }
        Visit(_projectReferences);
        if (result.Sum(item => (long)item.Bytes.Length) > 16 * 1024 * 1024)
            throw new InvalidDataException("Source snapshot exceeds the byte limit.");
        var expectedPins = SourcePins();
        if (result.Count != expectedPins.Count || result.Any(item => !expectedPins.TryGetValue(item.Path, out var sha) ||
                !string.Equals(sha, item.Sha256, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Source snapshot does not match source pins.");
        return result.ToImmutable();
    }

    internal Dictionary<string, string> SourceAssemblyPins()
    {
        Dictionary<string, string> assemblies = (_profiledCapture?.Sources ?? _explicitSources)?.ToDictionary(f => f.RelativePath,
            _ => AssemblyName, StringComparer.Ordinal) ?? new(StringComparer.Ordinal) { [SourcePath] = AssemblyName };
        AddProjectSourcePins(_projectReferences, null, assemblies);
        return assemblies;
    }

    private static void AddProjectSourcePins(IReadOnlyList<PinnedRoslynProjectNodeV1> nodes,
        Dictionary<string, string>? hashes, Dictionary<string, string>? assemblies)
    {
        foreach (PinnedRoslynProjectNodeV1 node in nodes)
        {
            string prefix = "project/" + node.ProjectId + "/";
            foreach (PinnedRoslynProjectFileV1 source in node.FrozenSources)
            {
                string path = prefix + source.Path;
                if (hashes is not null && !hashes.TryAdd(path, source.Sha256))
                    throw new ArgumentException("Project graph source path aliases another captured source: " + path);
                if (assemblies is not null && !assemblies.TryAdd(path, node.AssemblyName))
                    throw new ArgumentException("Project graph source path aliases another captured source: " + path);
            }
            AddProjectSourcePins(node.ProjectReferences, hashes, assemblies);
        }
    }

    internal Dictionary<string, string> SourceTreePins() =>
        (_profiledCapture?.Sources ?? _explicitSources)?.ToDictionary(f => f.RelativePath,
            f => SemanticSourceDigest(f.Bytes.Span), StringComparer.Ordinal) ??
        new(StringComparer.Ordinal) { [SourcePath] = SemanticSourceDigest(_source) };

    private static string SemanticSourceDigest(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(DecodeUtf8Source(bytes)))).ToLowerInvariant();

    internal bool MatchesSdk(string sdk) =>
        _profiledCapture?.CscProfile?.SdkPin is not string pinned || pinned == sdk;

    internal bool MetadataMatchesLegacyRuntime() => _profiledCapture is not null || _explicitSources is not null ||
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(File.ReadAllBytes(typeof(object).Assembly.Location)),
            Convert.FromHexString(CoreLibrarySha256));

    /// <summary>Only a test/authoring convenience. This derived hash is NOT source qualification.</summary>
    public HardwareBindingSource DescribeSource(string repository, string commit,
        string type, string member, IReadOnlyList<string> parameters, string returnType)
    {
        CSharpCompilation compilation = Compile();
        return DescribeSource(compilation, AssemblyName, SourcePath, repository, commit,
            type, member, parameters, returnType);
    }

    internal HardwareBindingSource DescribeSource(CSharpCompilation compilation, string assemblyName,
        string sourcePath, string repository, string commit, string type, string member,
        IReadOnlyList<string> parameters, string returnType)
    {
        HardwareBindingSource identity = new HardwareBindingSource
        {
            Repository = repository, Commit = commit, Path = sourcePath, Assembly = assemblyName,
            Type = type, Member = member, MemberKind = "method",
            ParameterTypes = parameters, ReturnType = returnType,
            GenericArity = 0
        };
        IMethodSymbol[] methods = compilation.GetTypeByMetadataName(type)?
            .GetMembers(member).OfType<IMethodSymbol>().Where(m =>
                m.DeclaringSyntaxReferences is [var declaration] &&
                m.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
                    .SequenceEqual(parameters, StringComparer.Ordinal) &&
                RoslynHardwareSymbolFingerprint.CanonicalType(m.ReturnType) == returnType).Take(2).ToArray() ?? [];
        if (methods.Length != 1 || compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new ArgumentException("Requested method is not a uniquely compilable source-owned symbol.");
        IMethodSymbol method = methods[0];
        identity = identity with { Path = method.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath };
        string textHash = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
            method.DeclaringSyntaxReferences.Single().SyntaxTree);
        return identity with
        {
            SourceDigest = textHash,
            SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(method, identity, textHash)
        };
    }

    internal CSharpCompilation Compile(CancellationToken cancellationToken = default) =>
        HasProjectReferences ? GetCompiledGraph(cancellationToken).Root :
            GetOrCompile(ref _compiledRoot, CompileRoot, cancellationToken);

    // Per immutable input set. A cancelled waiter leaves the owner running, and
    // a failed owner never caches its exception or a partially built graph.
    private T GetOrCompile<T>(ref T? slot, Func<CancellationToken, T> build, CancellationToken token)
        where T : class
    {
        token.ThrowIfCancellationRequested();
        if (Volatile.Read(ref slot) is { } cached) return cached;
        _compileGate.Wait(token);
        try
        {
            token.ThrowIfCancellationRequested();
            if (slot is { } completed) return completed;
            T result = build(token);
            token.ThrowIfCancellationRequested();
            Volatile.Write(ref slot, result);
            return result;
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private CSharpCompilation CompileRoot(CancellationToken cancellationToken)
    {
        if (_profiledCapture is not null)
            return RoslynIndependentBindingSourceVerifier.Compile(_profiledCapture, cancellationToken);
        if (_explicitSources is not null)
        {
            CSharpParseOptions options = new(ToRoslynLanguageVersion(_languageVersion), DocumentationMode.Parse,
                SourceCodeKind.Regular, preprocessorSymbols: _defines);
            IEnumerable<SyntaxTree> trees = _explicitSources.Select(f => CSharpSyntaxTree.ParseText(
                DecodeUtf8Source(f.Bytes.Span), options, f.RelativePath, Encoding.UTF8, cancellationToken));
            IEnumerable<PortableExecutableReference> references = _explicitMetadata!.Select(f => MetadataReference.CreateFromImage(f.Bytes.ToArray()));
            return CSharpCompilation.Create(AssemblyName, trees, references,
                new CSharpCompilationOptions(ToRoslynOutputKind(_outputType),
                    optimizationLevel: OptimizationFor(_configuration), checkOverflow: false,
                    allowUnsafe: false, deterministic: true,
                    nullableContextOptions: NullableOptions(_nullableMode)));
        }
        string text = DecodeUtf8Source(_source);
        CSharpParseOptions parse = new(ToRoslynLanguageVersion(_languageVersion),
            DocumentationMode.Parse, SourceCodeKind.Regular, preprocessorSymbols: _defines);
        SyntaxTree tree = CSharpSyntaxTree.ParseText(text, parse, SourcePath, Encoding.UTF8, cancellationToken);
        return CSharpCompilation.Create(AssemblyName, [tree],
            [MetadataReference.CreateFromImage(_coreLibrary)],
            new CSharpCompilationOptions(ToRoslynOutputKind(_outputType),
                optimizationLevel: OptimizationLevel.Release, checkOverflow: false,
                allowUnsafe: false, deterministic: true,
                nullableContextOptions: NullableOptions(_nullableMode)));
    }

    internal IReadOnlyList<RoslynProjectCompilationNode> CompileSourceNodes(CancellationToken cancellationToken = default)
    {
        if (HasProjectReferences) return GetCompiledGraph(cancellationToken).Nodes;
        CSharpCompilation compilation = Compile(cancellationToken);
        return [new(compilation, SourcePins())];
    }

    /// <summary>Resolves an exact source-owned binding in the cached compiler snapshot.</summary>
    public string ResolveMethodDocumentationId(HardwareBindingSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var owners = CompileSourceNodes(cancellationToken).Where(node =>
            node.Compilation.AssemblyName == source.Assembly && node.PinnedTrees.ContainsKey(source.Path)).Take(2).ToArray();
        if (owners is not [var owner])
            throw new InvalidDataException("Expected one captured source owner for the exact method.");
        var resolved = new RoslynHardwareSymbolResolver().ResolveWithEvidence(owner.Compilation, source);
        cancellationToken.ThrowIfCancellationRequested();
        return resolved.Method.GetDocumentationCommentId()
            ?? throw new InvalidDataException("Exact method documentation identity is missing.");
    }

    public PinnedRoslynProjectGraphCompilationV1 CompileProjectGraph(CancellationToken cancellationToken = default)
    {
        // Never expose mutable dictionaries or buffers belonging to the cached graph.
        PinnedRoslynProjectGraphCompilationV1 graph = GetCompiledGraph(cancellationToken);
        return new(graph.Root, graph.Nodes.Select(node => node with
        {
            PinnedTrees = new Dictionary<string, string>(node.PinnedTrees, StringComparer.Ordinal),
            MetadataImage = node.MetadataImage is { } image ? new ReadOnlyMemory<byte>(image.ToArray()) : null
        }).ToArray());
    }

    internal PinnedRoslynProjectGraphCompilationV1 GetCompiledGraph(CancellationToken cancellationToken = default) =>
        GetOrCompile(ref _compiledGraph, BuildProjectGraph, cancellationToken);

    private PinnedRoslynProjectGraphCompilationV1 BuildProjectGraph(CancellationToken cancellationToken)
    {
        if (_explicitSources is null || _explicitMetadata is null)
            throw new InvalidOperationException("Project graph compilation requires explicit immutable source and metadata inputs.");
        Dictionary<PinnedRoslynProjectNodeV1, (CSharpCompilation Compilation, byte[] Image)> compiled = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        List<RoslynProjectCompilationNode> nodes = [];
        long outputBytes = 0;
        int nodeCount = 0;

        byte[] BuildNode(PinnedRoslynProjectNodeV1 node, HashSet<PinnedRoslynProjectNodeV1> active)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (compiled.TryGetValue(node, out (CSharpCompilation Compilation, byte[] Image) cached)) return cached.Image;
            if (!active.Add(node) || !ids.Add(node.ProjectId) || ++nodeCount > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes)
                throw new ArgumentException("Project graph contains a cycle, duplicate project ID or too many nodes.");
            List<MetadataReference> references = node.FrozenMetadataReferences
                .Select(file => (MetadataReference)MetadataReference.CreateFromImage(file.Bytes)).ToList();
            foreach (PinnedRoslynProjectNodeV1 dependency in node.ProjectReferences)
                references.Add(MetadataReference.CreateFromImage(BuildNode(dependency, active)));
            string projectPrefix = "project/" + node.ProjectId + "/";
            CSharpParseOptions parse = new(ToRoslynLanguageVersion(node.LanguageVersion), DocumentationMode.Parse,
                SourceCodeKind.Regular, preprocessorSymbols: node.Defines);
            SyntaxTree[] trees = node.FrozenSources.Select(file => CSharpSyntaxTree.ParseText(
                DecodeUtf8Source(file.Bytes), parse, projectPrefix + file.Path, Encoding.UTF8, cancellationToken)).ToArray();
            CSharpCompilation compilation = CSharpCompilation.Create(node.AssemblyName, trees, references,
                new CSharpCompilationOptions(ToRoslynOutputKind(node.OutputType),
                    optimizationLevel: OptimizationFor(node.Configuration), checkOverflow: false,
                    allowUnsafe: false, deterministic: true,
                    nullableContextOptions: NullableOptions(node.NullableMode)));
            Diagnostic[] nodeErrors = compilation.GetDiagnostics(cancellationToken)
                .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            if (nodeErrors.Length > 0)
                throw new BoundedRoslynCandidateException("HWR0617", "Pinned referenced project compilation contains errors: " +
                    node.ProjectId + " (" + string.Join(",", nodeErrors.Select(d => d.Id).Distinct(StringComparer.Ordinal)) + ")");
            using MemoryStream image = new();
            if (!compilation.Emit(image, cancellationToken: cancellationToken).Success)
                throw new BoundedRoslynCandidateException("HWR0617", "Pinned referenced project could not emit a deterministic metadata image: " + node.ProjectId);
            byte[] bytes = image.ToArray();
            outputBytes += bytes.Length;
            if (bytes.Length is < 1 or > 32 * 1024 * 1024 || outputBytes > 128 * 1024 * 1024)
                throw new ArgumentException("Project graph metadata output exceeds its bounded byte budget.");
            Dictionary<string, string> pins = node.FrozenSources.ToDictionary(file => projectPrefix + file.Path,
                file => SemanticSourceDigest(file.Bytes), StringComparer.Ordinal);
            nodes.Add(new(compilation, pins, node.ProjectId, (byte[])bytes.Clone()));
            compiled.Add(node, (compilation, bytes));
            active.Remove(node);
            return bytes;
        }

        HashSet<PinnedRoslynProjectNodeV1> active = new(ReferenceEqualityComparer.Instance);
        List<MetadataReference> rootReferences = _explicitMetadata!
            .Select(file => (MetadataReference)MetadataReference.CreateFromImage(file.Bytes.ToArray())).ToList();
        foreach (PinnedRoslynProjectNodeV1 node in _projectReferences)
            rootReferences.Add(MetadataReference.CreateFromImage(BuildNode(node, active)));
        CSharpParseOptions rootParse = new(ToRoslynLanguageVersion(_languageVersion), DocumentationMode.Parse,
            SourceCodeKind.Regular, preprocessorSymbols: _defines);
        SyntaxTree[] rootTrees = _explicitSources!.Select(file => CSharpSyntaxTree.ParseText(
            DecodeUtf8Source(file.Bytes.Span), rootParse, file.RelativePath, Encoding.UTF8, cancellationToken)).ToArray();
        CSharpCompilation root = CSharpCompilation.Create(AssemblyName, rootTrees, rootReferences,
            new CSharpCompilationOptions(ToRoslynOutputKind(_outputType),
                optimizationLevel: OptimizationFor(_configuration), checkOverflow: false,
                allowUnsafe: false, deterministic: true,
                nullableContextOptions: NullableOptions(_nullableMode)));
        nodes.Add(new(root, _explicitSources.ToDictionary(file => file.RelativePath,
            file => Hash(file.Bytes.ToArray()), StringComparer.Ordinal), "$root"));
        Diagnostic[] rootErrors = root.GetDiagnostics(cancellationToken)
            .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (rootErrors.Length > 0)
            throw new BoundedRoslynCandidateException("HWR0603", "Pinned project graph root compilation has diagnostics (" +
                string.Join(",", rootErrors.Select(d => d.Id).Distinct(StringComparer.Ordinal)) + ").");
        using (MemoryStream rootImage = new())
            if (!root.Emit(rootImage, cancellationToken: cancellationToken).Success)
                throw new BoundedRoslynCandidateException("HWR0603", "Pinned project graph root could not emit its selected output type.");
        return new(root, nodes);
    }

    private static void ValidateProjectGraph(IReadOnlyList<PinnedRoslynProjectNodeV1> references, string rootAssembly)
    {
        HashSet<string> ids = new(StringComparer.Ordinal);
        HashSet<string> assemblies = new(StringComparer.Ordinal);
        long sourceBytes = 0;
        long metadataBytes = 0;
        int sourceCount = 0;
        int nodeCount = 0;
        void Visit(PinnedRoslynProjectNodeV1 node, int depth)
        {
            if (depth > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes ||
                ++nodeCount > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes ||
                node is null || !ids.Add(node.ProjectId) || node.AssemblyName == rootAssembly || !assemblies.Add(node.AssemblyName))
                throw new ArgumentException("Project graph has duplicate node identity or assembly name.");
            sourceCount += node.FrozenSources.Count;
            sourceBytes += node.FrozenSources.Sum(file => (long)file.Bytes.Length);
            metadataBytes += node.FrozenMetadataReferences.Sum(file => (long)file.Bytes.Length);
            if (sourceCount > 2048 || sourceBytes > 16 * 1024 * 1024 || metadataBytes > 128 * 1024 * 1024)
                throw new ArgumentException("Project graph source/reference bounds exceeded.");
            foreach (PinnedRoslynProjectNodeV1 dependency in node.ProjectReferences) Visit(dependency, depth + 1);
        }
        foreach (PinnedRoslynProjectNodeV1 node in references) Visit(node, 1);
    }

    /// <summary>Returns bounded source type locations for an unqualified Studio inventory; no member semantics are asserted.</summary>
    public IReadOnlyList<PinnedRoslynTypeDeclarationV1> GetSourceTypeDeclarations(
        CancellationToken cancellationToken = default)
    {
        List<PinnedRoslynTypeDeclarationV1> declarations = [];
        foreach (RoslynProjectCompilationNode sourceNode in CompileSourceNodes(cancellationToken))
        {
            CSharpCompilation compilation = (CSharpCompilation)sourceNode.Compilation;
            foreach (SyntaxTree tree in compilation.SyntaxTrees)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SemanticModel model = compilation.GetSemanticModel(tree);
                foreach (MemberDeclarationSyntax syntax in tree.GetRoot(cancellationToken)
                    .DescendantNodes().OfType<MemberDeclarationSyntax>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    INamedTypeSymbol? type = syntax switch
                    {
                        BaseTypeDeclarationSyntax declaration => model.GetDeclaredSymbol(declaration, cancellationToken),
                        DelegateDeclarationSyntax declaration => model.GetDeclaredSymbol(declaration, cancellationToken),
                        _ => null
                    };
                    if (type is null || !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly))
                        continue;
                    SyntaxToken identifier = syntax switch
                    {
                        BaseTypeDeclarationSyntax declaration => declaration.Identifier,
                        DelegateDeclarationSyntax declaration => declaration.Identifier,
                        _ => default
                    };
                    FileLinePositionSpan location = identifier.GetLocation().GetLineSpan();
                    declarations.Add(new(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        type.TypeKind.ToString().ToLowerInvariant(), tree.FilePath,
                        location.StartLinePosition.Line + 1, location.StartLinePosition.Character + 1,
                        compilation.AssemblyName));
                    if (declarations.Count > 100_000)
                        throw new InvalidDataException("Source type inventory exceeds 100,000 declarations.");
                }
            }
        }
        return declarations.OrderBy(d => d.Symbol, StringComparer.Ordinal)
            .ThenBy(d => d.RelativePath, StringComparer.Ordinal).ThenBy(d => d.StartLine)
            .ThenBy(d => d.StartColumn).ToArray();
    }

    /// <summary>Returns exact declared method identities and identifier locations for bounded source navigation.</summary>
    public IReadOnlyList<PinnedRoslynMethodDeclarationV1> GetSourceMethodDeclarations(
        CancellationToken cancellationToken = default) => GetSourceMethodDeclarations(false, cancellationToken);

    public IReadOnlyList<PinnedRoslynMethodDeclarationV1> GetSourceMethodDeclarations(
        bool includePropertyAccessors, CancellationToken cancellationToken = default)
    {
        List<PinnedRoslynMethodDeclarationV1> methods = [];
        foreach (RoslynProjectCompilationNode sourceNode in CompileSourceNodes(cancellationToken))
        {
            CSharpCompilation compilation = (CSharpCompilation)sourceNode.Compilation;
            foreach (SyntaxTree tree in compilation.SyntaxTrees)
            {
                SemanticModel model = compilation.GetSemanticModel(tree);
                foreach (SyntaxNode syntax in tree.GetRoot(cancellationToken).DescendantNodes())
                {
                    SyntaxToken identifier;
                    if (syntax is MethodDeclarationSyntax ordinary) identifier = ordinary.Identifier;
                    else if (includePropertyAccessors && syntax is AccessorDeclarationSyntax accessor &&
                        accessor.Parent?.Parent is PropertyDeclarationSyntax &&
                        accessor.Keyword.ValueText is "get" or "set" &&
                        (accessor.Body is not null || accessor.ExpressionBody is not null))
                        identifier = accessor.Keyword;
                    else continue;
                    cancellationToken.ThrowIfCancellationRequested();
                    if (model.GetDeclaredSymbol(syntax, cancellationToken) is not IMethodSymbol method ||
                        !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly)) continue;
                    string? memberId = method.GetDocumentationCommentId();
                    if (memberId is null || !memberId.StartsWith("M:", StringComparison.Ordinal)) continue;
                    FileLinePositionSpan location = identifier.GetLocation().GetLineSpan();
                    methods.Add(new(method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), memberId,
                        tree.FilePath, location.StartLinePosition.Line + 1, location.StartLinePosition.Character + 1,
                        "method", method.DeclaredAccessibility.ToString().ToLowerInvariant(), method.IsStatic,
                        compilation.AssemblyName) { DeclarationSpan = syntax.Span });
                    if (methods.Count > 100_000) throw new InvalidDataException("Source method inventory exceeds 100,000 declarations.");
                }
            }
        }
        return methods.OrderBy(m => m.ContainingType, StringComparer.Ordinal).ThenBy(m => m.MemberId, StringComparer.Ordinal)
            .ThenBy(m => m.RelativePath, StringComparer.Ordinal).ThenBy(m => m.StartLine).ToArray();
    }

    private static OptimizationLevel OptimizationFor(string configuration) => configuration switch
    {
        "Debug" => OptimizationLevel.Debug,
        "Release" or "ExplicitFilesOnly" => OptimizationLevel.Release,
        _ => throw new InvalidDataException("Unsupported captured compilation configuration.")
    };

    private static NullableContextOptions NullableOptions(string nullableMode) => nullableMode switch
    {
        "disable" => NullableContextOptions.Disable,
        "enable" => NullableContextOptions.Enable,
        _ => throw new InvalidDataException("Unsupported captured nullable mode.")
    };

    private static LanguageVersion ToRoslynLanguageVersion(string? languageVersion) => languageVersion switch
    {
        null or "15.0" => LanguageVersion.Preview,
        "13.0" => LanguageVersion.CSharp13,
        _ => throw new InvalidDataException("Unsupported captured C# language version.")
    };

    private static OutputKind ToRoslynOutputKind(string? outputType) => outputType switch
    {
        null or "Library" => OutputKind.DynamicallyLinkedLibrary,
        "Exe" => OutputKind.ConsoleApplication,
        _ => throw new InvalidDataException("Unsupported captured project output type.")
    };

    private static string CompilerOptionsFor(string configuration,
        string nullableMode = "disable", string implicitUsingsMode = "disable") =>
        (OptimizationFor(configuration) == OptimizationLevel.Debug ? "Debug" : "Release") +
        ";deterministic;safe;unchecked;DLL;CSharp15-preview" +
        (nullableMode == "disable" && implicitUsingsMode == "disable"
            ? ""
            : ";nullable=" + nullableMode + ";implicitUsings=" + implicitUsingsMode);

    internal byte[] CoreImage() => (byte[])_coreLibrary.Clone();
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

public sealed class BoundedRoslynCandidateException(string code, string message,
    string? sourcePath = null, int? start = null, int? length = null)
    : Exception(code + ": " + message)
{
    public string Code { get; } = code;
    public string? SourcePath { get; } = sourcePath;
    public int? Start { get; } = start;
    public int? Length { get; } = length;
}

/// <summary>
/// Exact-symbol scalar extraction through bounded SSA and canonical HWIR.
/// Does not read source paths, invoke BridgeHwir compilers, or grant verification authority.
/// hwp-scalar-v1 remains the deliberately narrow admitted HWIR profile.
/// </summary>
public sealed partial class BoundedRoslynHardwareFrontend(PinnedRoslynCandidateInputs inputs) :
    IHardwareFrontend, IHardwareMemoryFrontend, IHardwareSchedulingFrontend
{
    private readonly byte[]? retainedScalarBir;
    private readonly string? retainedScalarInputsSha256;

    /// <summary>Use a scalar BIR checkpoint selected by the owning Host for these exact inputs.</summary>
    public BoundedRoslynHardwareFrontend(PinnedRoslynCandidateInputs inputs, ReadOnlySpan<byte> checkpoint,
        string checkpointSha256, string semanticInputsSha256) : this(inputs)
    {
        if (checkpoint.Length is < 2 or > 16 * 1024 * 1024)
            throw new InvalidDataException("Scalar BIR checkpoint exceeds bounds.");
        retainedScalarInputsSha256 = semanticInputsSha256;
        retainedScalarBir = checkpoint.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(retainedScalarBir)) != checkpointSha256)
            throw new InvalidDataException("Scalar BIR checkpoint differs from its pin.");
    }

    public HardwareFrontendResult Extract(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default) =>
        ExtractCore(request, binding, allowPrototypeProvenanceGap: false, cancellationToken, out _);

    /// <summary>
    /// Explicit local P path. It can return only a typed CandidateOnly result and records
    /// missing repository provenance; it does not change the strict IHardwareFrontend path.
    /// </summary>
    public PrototypeRoslynCandidateResult ExtractPrototypeCandidate(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default)
    {
        if (binding?.Source?.Commit != "NotEstablished")
            return PrototypeRoslynCandidateResult.Refused("HWR0619",
                "Prototype candidate must explicitly declare Commit=NotEstablished.");
        HardwareFrontendResult result = ExtractCore(request, binding,
            allowPrototypeProvenanceGap: true, cancellationToken, out _);
        return result.Admission.Verdict == HwAdmissionVerdict.Admitted && result.CandidateDesign is not null
            ? new("CandidateOnly", "NotEstablished", ["git-commit"], result, [])
            : new("Refused", "NotEstablished", ["git-commit"], result, result.Admission.Diagnostics);
    }

    private HardwareFrontendResult ExtractCore(HardwareSourceRequest request,
        HardwareBindingEntry binding, bool allowPrototypeProvenanceGap,
        CancellationToken cancellationToken, out BehavioralFunctionBoundary? admittedFunction)
    {
        admittedFunction = null;
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();
        string[] closureSourcePaths = [];
        HardwareFrontendResult Refuse(string code, string message,
            string? sourcePath = null, int? start = null, int? length = null) =>
            new(new HardwareAdmissionReport(HwAdmissionVerdict.Refused,
                [new HwDiagnostic(code, HwDiagnosticSeverity.Error, message, sourcePath, start, length)],
                null, binding.Policy?.LanguageProfile ?? ""), null, [], closureSourcePaths);

        if (binding.Source is null || binding.Hardware is null ||
            binding.Policy is null || binding.Implementation is null || binding.Evidence is null ||
            request.Toolchain is null || request.SourcePaths is null ||
            request.OwnedBodyReferences is null || request.MetadataOnlyReferences is null ||
            request.RootSelectors is null)
            return Refuse("HWR0600", "Missing request or binding fields.");
        HardwareBindingSource source = binding.Source;
        string selector = source.Type + "." + source.Member + "(" +
            string.Join(",", source.ParameterTypes ?? []) + "):" + source.ReturnType;
        HwToolchainIdentity toolchain = request.Toolchain;
        HardwareSourceRequest expected = inputs.CreateRequest(toolchain, selector);
        Dictionary<string, string> sourceAssemblies = inputs.SourceAssemblyPins();
        if (toolchain.HardwareLanguageProfile != "hwp-scalar-v1" ||
            binding.Policy.LanguageProfile != "hwp-scalar-v1" ||
            toolchain.LanguageVersion != "15.0" ||
            string.IsNullOrWhiteSpace(toolchain.SdkVersion) ||
            !inputs.MatchesSdk(toolchain.SdkVersion) ||
            toolchain.RoslynVersion != typeof(CSharpCompilation).Assembly.GetName().Version?.ToString() ||
            !request.SourcePaths.SequenceEqual(expected.SourcePaths) ||
            !request.OwnedBodyReferences.SequenceEqual(expected.OwnedBodyReferences) ||
            !request.RootSelectors.SequenceEqual(expected.RootSelectors) ||
            !request.MetadataOnlyReferences.SequenceEqual(expected.MetadataOnlyReferences) ||
            request.SourceInputsDigest != expected.SourceInputsDigest ||
            source.Assembly is null || !sourceAssemblies.TryGetValue(source.Path, out string? capturedAssembly) ||
            source.Assembly != capturedAssembly || !inputs.SourcePins().ContainsKey(source.Path) ||
            binding.Hardware.Kind != "combinational" ||
            binding.Hardware.Clock is not null || binding.Hardware.Reset is not null ||
            binding.Hardware.Overflow is not null and not "wrap" ||
            binding.Hardware.LatencyCycles is not null and not 0 ||
            binding.Hardware.InitiationInterval is not null and not 1)
            return Refuse("HWR0601", "Pinned Csc/source/request/profile/contract identity disagrees.");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!inputs.MetadataMatchesLegacyRuntime())
                throw new BoundedRoslynCandidateException("HWR0602", "Metadata image is not the loaded core library.");
            PinnedRoslynProjectGraphCompilationV1? projectGraph = inputs.HasProjectReferences
                ? inputs.GetCompiledGraph(cancellationToken) : null;
            CSharpCompilation compilation = projectGraph is null
                ? inputs.Compile(cancellationToken)
                : projectGraph.Nodes.SingleOrDefault(node => node.Compilation.AssemblyName == source.Assembly &&
                    node.PinnedTrees.ContainsKey(source.Path))?.Compilation as CSharpCompilation ??
                    throw new BoundedRoslynCandidateException("HWR0601",
                        "Bound source assembly/path does not identify one pinned project compilation.", source.Path);
            if (compilation.GetDiagnostics(cancellationToken)
                .Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new BoundedRoslynCandidateException("HWR0603", "Pinned Csc compilation has diagnostics.");
            RoslynHardwareSymbolResolver symbolResolver = new();
            ExactRoslynMethodResolution exact = allowPrototypeProvenanceGap
                ? symbolResolver.ResolvePrototypeCandidateWithEvidence(compilation, source)
                : symbolResolver.ResolveWithEvidence(compilation, source);
            IMethodSymbol method = exact.Method;
            SyntaxTree tree = method.DeclaringSyntaxReferences.Single().SyntaxTree;
            Dictionary<string, string> pins = inputs.SourceTreePins();
            RoslynProjectOwnedBodyClosure? projectClosure = projectGraph is null ? null :
                new RoslynProjectGraphOwnedClosureAnalyzer().Analyze(compilation, method, projectGraph.Nodes,
                    maxMethods: 16, cancellationToken: cancellationToken);
            RoslynOwnedBodyClosure? closure = projectGraph is null
                ? new RoslynOwnedBodyClosureAnalyzer().Analyze(compilation, method, pins,
                    maxMethods: 16, cancellationToken: cancellationToken) : null;
            closureSourcePaths = (projectClosure?.Methods.Select(m => m.SourcePath) ??
                closure!.Methods.Select(m => m.SourcePath.Replace('\\', '/')))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            MethodDeclarationSyntax declaration = (MethodDeclarationSyntax)method.DeclaringSyntaxReferences
                .Single().GetSyntax(cancellationToken);
            SemanticModel model = compilation.GetSemanticModel(tree);
            IOperation? body = declaration.Body is not null
                ? model.GetOperation(declaration.Body, cancellationToken)
                : (model.GetOperation(declaration, cancellationToken) as IMethodBodyOperation)?.ExpressionBody;
            if (body is null)
                throw new BoundedRoslynCandidateException("HWR0604", "No owned IOperation method body.");
            BehavioralFunctionBoundary? checkpoint = null;
            if (retainedScalarBir is not null)
            {
                if (allowPrototypeProvenanceGap || projectGraph is not null || !request.RetainBehavioralBoundary ||
                    request.SourceInputsDigest != retainedScalarInputsSha256 ||
                    request.SourceInputsDigest != inputs.ComputeInputsDigest(request.Toolchain))
                    return Refuse("HWR0606", "Scalar checkpoint requires exact Local scalar inputs.");
                string exactSymbol = RoslynHardwareBodyInspector.ScalarExportSymbol(method);
                string sourceSha = Convert.ToHexStringLower(SHA256.HashData(
                    Encoding.UTF8.GetBytes(tree.GetText(cancellationToken).ToString())));
                checkpoint = MemoryBoundaryCheckpointCodec.Decode(retainedScalarBir, cancellationToken, exactSymbol, sourceSha);
                if (checkpoint is not { Body.EffectStatus: BehavioralFunctionEffectStatus.ProvenPure,
                    StateCommits.Count: 0, StateTargets.Count: 0, MemoryTargets.Count: 0, MemoryOperations.Count: 0 })
                    return Refuse("HWR0606", "Retained scalar BIR must be pure.");
            }
            HardwareAdmissionReport report = new RoslynHardwareBodyInspector()
                .AnalyzeOwnedBody(method, body, null, binding, projectGraph?.Nodes, cancellationToken,
                    out BehavioralFunctionBoundary? function, checkpoint);
            if (report.Verdict != HwAdmissionVerdict.Admitted)
                return new(report, null, [], closureSourcePaths);

            HwBitVectorType resultType = ScalarType(method.ReturnType);
            HwPortContract[] ports = method.Parameters.Select(p =>
                new HwPortContract(p.Name, HwPortDirection.Input, ScalarType(p.Type)))
                .Append(new HwPortContract("result", HwPortDirection.Output, resultType)).ToArray();
            if (ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != ports.Length ||
                ports.Length > 17 ||
                binding.Hardware.ResultWidth is { } w && w != resultType.Width ||
                binding.Hardware.Signedness is { } s &&
                    s != (resultType.Signedness == HwSignedness.Signed ? "signed" : "unsigned") ||
                string.IsNullOrWhiteSpace(binding.Hardware.SemanticId) ||
                string.IsNullOrWhiteSpace(binding.Hardware.ModuleName))
                throw new BoundedRoslynCandidateException("HWR0605", "Module/port contract is not exactly scalar.");
            HwSourceOrigin origin = SourceOrigin(source, method, exact.SymbolDigest,
                declaration.GetLocation().GetLineSpan().StartLinePosition);
            HwDesign design;
            byte[]? boundaryBytes = null;
            byte[]? replayHwirBytes = null;
            if (function is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                function = function with { ExactSymbol = RoslynHardwareBodyInspector.ScalarExportSymbol(method) };
                string driver = "out_driver";
                while (ports.Any(p => p.Name == driver)) driver += "_";
                Dictionary<IMethodSymbol, HwSourceOrigin> origins = new Dictionary<IMethodSymbol, HwSourceOrigin>(SymbolEqualityComparer.Default)
                    { [method] = origin };
                HwSourceOrigin ResolveOrigin(BehavioralOrigin location)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    SyntaxTree ownerTree = location.Path == tree.FilePath ? tree :
                        compilation.SyntaxTrees.Single(t => t.FilePath == location.Path);
                    TextSpan span = new Microsoft.CodeAnalysis.Text.TextSpan(location.Start, location.Length);
                    LinePosition position = ownerTree.GetLineSpan(span, cancellationToken).StartLinePosition;
                    IMethodSymbol owner = ownerTree == tree && declaration.Span.Contains(span) ? method :
                        compilation.GetSemanticModel(ownerTree).GetEnclosingSymbol(location.Start, cancellationToken)
                            as IMethodSymbol ?? throw new BoundedRoslynCandidateException("HWR0604",
                                "Inlined scalar operation has no source-owned method.");
                    if (!origins.TryGetValue(owner, out HwSourceOrigin? ownerOrigin))
                    {
                        ownerOrigin = BoundedScalarOperationLowerer.MethodOrigin(source, owner,
                            ownerTree, position, span);
                        origins.Add(owner, ownerOrigin);
                    }
                    return ownerOrigin with { Line = position.Line + 1, Column = position.Character + 1,
                        SpanStart = span.Start, SpanLength = span.Length };
                }
                (HwDesign? Design, string? Refusal) MaterializeScalar(BehavioralFunctionBoundary boundary)
                {
                    var meanings = new Dictionary<string, BehavioralHwirOperationMeaning>(StringComparer.Ordinal);
                    foreach (var instruction in boundary.Body.Blocks.SelectMany(block => block.Instructions))
                    {
                        if (!BehavioralScalarOperationRules.TryGetProperties(instruction.Opcode, out var properties) ||
                            properties is not { Effects: BehavioralScalarEffectKind.None,
                                Faults: BehavioralScalarFaultSemantics.None, HasImplementedHwirMaterialization: true } ||
                            properties.OperandCount != instruction.Operands.Count)
                            return (null, $"Unsupported combinational operation {instruction.Opcode}.");
                        if (instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
                            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
                            meanings.Add(instruction.Result, new(HwOverflowMode.Wrap, HwFaultSemantics.None));
                    }
                    var options = new BehavioralFunctionHwirMaterializationOptions(
                        binding.Hardware.ModuleName, binding.Hardware.ModuleName, binding.Hardware.SemanticId,
                        method.Parameters.Select(p => p.Name).ToArray(),
                        [new(0, "return", "result", driver, resultType, false)], new(0, 1),
                        HwOverflowMode.Wrap, HwFaultSemantics.None, meanings, origin, toolchain, [],
                        ResolveOrigin: ResolveOrigin);
                    var materialized = BehavioralFunctionHwirMaterializer.Materialize(boundary, options);
                    return (materialized.Design, materialized.Refusal);
                }
                var materialized = MaterializeScalar(function);
                if (materialized.Design is null)
                    return Refuse("HWR0606", "BIR materialization refused: " + materialized.Refusal);
                design = materialized.Design;
                if (request.RetainBehavioralBoundary && !allowPrototypeProvenanceGap)
                {
                    boundaryBytes = retainedScalarBir ?? MemoryBoundaryCheckpointCodec.Encode(function, cancellationToken);
                    var restored = MemoryBoundaryCheckpointCodec.Decode(boundaryBytes, cancellationToken,
                        function.ExactSymbol, function.SemanticTextSha256);
                    var replay = MaterializeScalar(restored);
                    if (replay.Design is null || new FailClosedHardwareIrValidator().Validate(replay.Design, cancellationToken)
                        is not { Accepted: true, Validated: { } replayValidated })
                        return Refuse("HWR0606", "Retained scalar BIR replay failed HWIR validation.");
                    replayHwirBytes = new CanonicalHwirSerializer().Serialize(replayValidated);
                }
            }
            else
            {
                BoundedScalarOperationLowerer lowerer = new(compilation, source, cancellationToken, projectGraph?.Nodes);
                (IReadOnlyList<HwNode> nodes, string value) = lowerer.Lower(method);
                HwHardwareContract contract = new(binding.Hardware.SemanticId,
                    HwModuleKind.Combinational, ports, new HwTimingContract(0, 1));
                HwModule legacyModule = new(binding.Hardware.ModuleName, binding.Hardware.ModuleName,
                    ports, [.. nodes, new HwOutputDriveNode("out_driver", "result", value, origin)],
                    [], contract, origin);
                design = new("hwir/v0.1", legacyModule.Id, [legacyModule], toolchain, []);
            }
            HwModule module = design.Modules.Single();
            FailClosedHardwareIrValidator validator = new();
            bool accepted;
            string? validatedDigest;
            IReadOnlyList<HwDiagnostic> validationDiagnostics;
            if (allowPrototypeProvenanceGap)
            {
                HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design, cancellationToken);
                accepted = validation.Accepted;
                validatedDigest = validation.Validated?.CandidateDesignDigest;
                validationDiagnostics = validation.Diagnostics;
            }
            else
            {
                HwValidationResult validation = validator.Validate(design, cancellationToken);
                if (replayHwirBytes is not null && (validation.Validated is not { } original ||
                    !replayHwirBytes.AsSpan().SequenceEqual(new CanonicalHwirSerializer().Serialize(original))))
                    return Refuse("HWR0606", "Retained scalar BIR replay produced different canonical HWIR bytes.");
                accepted = validation.Accepted;
                validatedDigest = validation.Validated?.CanonicalDigest;
                validationDiagnostics = validation.Diagnostics;
            }
            if (!accepted || validatedDigest is null)
                throw new BoundedRoslynCandidateException("HWR0606", "HWIR semantic validation refused: " +
                    string.Join("; ", validationDiagnostics.Select(d => d.Code + ": " + d.Message)));
            HwSourceSymbolIdentity identity = new(source.Repository, source.Commit, source.Path,
                source.Assembly ?? inputs.AssemblyName, source.Type, source.Member, source.MemberKind,
                source.ParameterTypes, source.ReturnType, source.GenericArity,
                exact.SourceDigest, exact.SymbolDigest);
            HardwareAdmissionReport admitted = new(HwAdmissionVerdict.Admitted, [],
                identity, binding.Policy.LanguageProfile, validatedDigest);
            // Source-node line and column live on node.Origin; these mappings are advisory.
            HwSourceOrigin[] maps = module.Nodes.Where(n => n.Origin is not null)
                .Select(n => n.Origin!).Prepend(origin).Distinct().ToArray();
            _ = projectClosure?.CanonicalDigest ?? closure!.CanonicalDigest; // Necessary closure preflight, not independent evidence.
            admittedFunction = function;
            bool pureScalarBir = function is
            {
                Body.EffectStatus: BehavioralFunctionEffectStatus.ProvenPure,
                StateCommits.Count: 0, StateTargets.Count: 0,
                MemoryTargets.Count: 0, MemoryOperations.Count: 0
            };
            return new(admitted, design, maps, closureSourcePaths)
            {
                MaterializedPureScalarBir = pureScalarBir,
                BehavioralBoundaryBytes = pureScalarBir && boundaryBytes is not null
                    ? System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(boundaryBytes) : []
            };
        }
        catch (BoundedRoslynCandidateException ex) { return Refuse(ex.Code, ex.Message, ex.SourcePath, ex.Start, ex.Length); }
        catch (RoslynHardwareResolutionException ex) { return Refuse(ex.Code, ex.Message); }
        catch (RoslynOwnedClosureException ex) { return Refuse(ex.Code, ex.Message); }
        catch (IndependentBindingSourceRefusal ex) { return Refuse(ex.Code, ex.Message); }
        catch (BadImageFormatException ex) { return Refuse("HWR0602", ex.Message); }
        catch (IOException ex) { return Refuse("HWR0602", ex.Message); }
        catch (UnauthorizedAccessException ex) { return Refuse("HWR0602", ex.Message); }
        catch (ArgumentException ex) { return Refuse("HWR0603", ex.Message); }
    }

    internal static HwSourceOrigin SourceOrigin(HardwareBindingSource source, IMethodSymbol method,
        string symbolDigest, Microsoft.CodeAnalysis.Text.LinePosition location,
        HwSourceRole role = HwSourceRole.Primary, int? spanStart = null, int? spanLength = null)
    {
        Microsoft.CodeAnalysis.Text.TextSpan declarationSpan = method.DeclaringSyntaxReferences.Single().Span;
        return new(source.Repository, source.Commit, source.Path, source.Assembly!,
            source.Type, method.Name, symbolDigest, role,
            location.Line + 1, location.Character + 1,
            spanStart ?? declarationSpan.Start, spanLength ?? declarationSpan.Length);
    }

    internal static HwBitVectorType ScalarType(ITypeSymbol? type) => type?.SpecialType switch
    {
        SpecialType.System_SByte => new(8, HwSignedness.Signed),
        SpecialType.System_Byte => new(8),
        SpecialType.System_Int16 => new(16, HwSignedness.Signed),
        SpecialType.System_UInt16 => new(16),
        SpecialType.System_Int32 => new(32, HwSignedness.Signed),
        SpecialType.System_UInt32 => new(32),
        SpecialType.System_Int64 => new(64, HwSignedness.Signed),
        SpecialType.System_UInt64 => new(64),
        SpecialType.System_Char => new(16),
        SpecialType.System_Boolean => new(1),
        _ => throw new BoundedRoslynCandidateException("HWR0607", "Unsupported C# type.")
    };

}

internal sealed class BoundedScalarOperationLowerer
{
    private const int DefaultNodeBudget = 64;
    private const int BoundedLoopNodeBudget = 256;
    private readonly CSharpCompilation compilation;
    private readonly HardwareBindingSource source;
    private readonly CancellationToken cancellationToken;
    private readonly Dictionary<string, CSharpCompilation> _compilations;
    private readonly List<HwNode> _nodes = [];
    private readonly HashSet<IMethodSymbol> _active = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IBinaryOperation> _guardedWordDivisions =
        new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IBinaryOperation> _guardedSignedInt32Divisions =
        new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IBinaryOperation> _guardedUnsignedWordDivisions =
        new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IBinaryOperation> _guardedWordRemainders =
        new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IBinaryOperation> _guardedUnsignedWordRemainders =
        new(ReferenceEqualityComparer.Instance);
    private int _serial;
    private int _nodeBudget = DefaultNodeBudget;

    public BoundedScalarOperationLowerer(CSharpCompilation compilation, HardwareBindingSource source,
        CancellationToken cancellationToken, IReadOnlyList<RoslynProjectCompilationNode>? projectGraph = null)
    {
        this.compilation = compilation;
        this.source = source;
        this.cancellationToken = cancellationToken;
        _compilations = (projectGraph ?? [new RoslynProjectCompilationNode(compilation,
            new Dictionary<string, string>())]).ToDictionary(
                node => node.Compilation.Assembly.Identity.ToString(), node => (CSharpCompilation)node.Compilation,
                StringComparer.Ordinal);
    }

    public (IReadOnlyList<HwNode>, string) Lower(IMethodSymbol root)
    {
        Dictionary<ISymbol, string> parameters = new(SymbolEqualityComparer.Default);
        foreach (IParameterSymbol p in root.Parameters) parameters.Add(p, p.Name);
        string result = Method(root, parameters);
        return (_nodes.ToArray(), result);
    }

    private string Method(IMethodSymbol method, Dictionary<ISymbol, string> values)
    {
        cancellationToken.ThrowIfCancellationRequested();
        method = ResolveSourceMethod(method);
        if (!_active.Add(method) || _active.Count > 16)
            throw new BoundedRoslynCandidateException("HWR0608", "Recursive/oversized source call graph.");
        try
        {
            MethodDeclarationSyntax declaration = method.DeclaringSyntaxReferences
                .Select(x => x.GetSyntax(cancellationToken)).OfType<MethodDeclarationSyntax>().Single();
            SemanticModel model = _compilations[method.ContainingAssembly.Identity.ToString()]
                .GetSemanticModel(declaration.SyntaxTree);
            IOperation? body = declaration.Body is not null
                ? model.GetOperation(declaration.Body, cancellationToken)
                : (model.GetOperation(declaration, cancellationToken) as IMethodBodyOperation)?.ExpressionBody;
            if (body is not IBlockOperation block)
                throw new BoundedRoslynCandidateException("HWR0609", "Not a straight-line semantic block.");
            if (RoslynScalarOperationFacts.TryGetGuardedWordRemainder(body, method, out RoslynScalarOperationFacts.GuardedWordRemainderShape? wordRemainder))
            {
                string dividend = Value(wordRemainder!.DividendDeclaration.Initializer!.Value, values, method);
                string divisor = Value(wordRemainder.DivisorDeclaration.Initializer!.Value, values, method);
                values[wordRemainder.DividendDeclaration.Symbol] = dividend;
                values[wordRemainder.DivisorDeclaration.Symbol] = divisor;
                if (!_guardedWordRemainders.Add(wordRemainder.Remainder))
                    throw new BoundedRoslynCandidateException("HWR0609",
                        "Guarded word remainder operation was already active.");
                try
                {
                    values[wordRemainder.RemainderDeclaration.Symbol] = Value(wordRemainder.Remainder,
                        values, method);
                    string result = Value(wordRemainder.FinalReturn.ReturnedValue!, values, method);
                    (IConditionalOperation Guard, IReturnOperation Return)[] guards =
                    [
                        (wordRemainder.RemainderByZeroGuard, wordRemainder.RemainderByZeroReturn),
                        (wordRemainder.OverflowGuard, wordRemainder.OverflowReturn)
                    ];
                    for (int index = guards.Length - 1; index >= 0; index--)
                    {
                        string selector = Value(guards[index].Guard.Condition, values, method);
                        string branchResult = Value(guards[index].Return.ReturnedValue!, values, method);
                        result = Emit("mux", [selector, branchResult, result],
                            BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method,
                            guards[index].Guard);
                    }
                    return result;
                }
                finally { _guardedWordRemainders.Remove(wordRemainder.Remainder); }
            }
            if (RoslynScalarOperationFacts.TryGetGuardedUnsignedWordRemainder(body, method,
                    out RoslynScalarOperationFacts.GuardedUnsignedWordRemainderShape? unsignedWordRemainder))
            {
                string dividend = Value(unsignedWordRemainder!.DividendDeclaration.Initializer!.Value,
                    values, method);
                string divisor = Value(unsignedWordRemainder.DivisorDeclaration.Initializer!.Value,
                    values, method);
                values[unsignedWordRemainder.DividendDeclaration.Symbol] = dividend;
                values[unsignedWordRemainder.DivisorDeclaration.Symbol] = divisor;
                if (!_guardedUnsignedWordRemainders.Add(unsignedWordRemainder.Remainder))
                    throw new BoundedRoslynCandidateException("HWR0609",
                        "Guarded unsigned word remainder operation was already active.");
                try
                {
                    values[unsignedWordRemainder.RemainderDeclaration.Symbol] =
                        Value(unsignedWordRemainder.Remainder, values, method);
                    string result = Value(unsignedWordRemainder.FinalReturn.ReturnedValue!, values, method);
                    string selector = Value(unsignedWordRemainder.RemainderByZeroGuard.Condition,
                        values, method);
                    string zeroResult = Value(unsignedWordRemainder.RemainderByZeroReturn.ReturnedValue!,
                        values, method);
                    return Emit("mux", [selector, zeroResult, result],
                        BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method,
                        unsignedWordRemainder.RemainderByZeroGuard);
                }
                finally { _guardedUnsignedWordRemainders.Remove(unsignedWordRemainder.Remainder); }
            }
            if (RoslynScalarOperationFacts.TryGetGuardedWordDivision(body, method, out RoslynScalarOperationFacts.GuardedWordDivisionShape? wordDivision))
            {
                string dividend = Value(wordDivision!.DividendDeclaration.Initializer!.Value, values, method);
                string divisor = Value(wordDivision.DivisorDeclaration.Initializer!.Value, values, method);
                values[wordDivision.DividendDeclaration.Symbol] = dividend;
                values[wordDivision.DivisorDeclaration.Symbol] = divisor;
                if (!_guardedWordDivisions.Add(wordDivision.Division))
                    throw new BoundedRoslynCandidateException("HWR0609", "Guarded word division operation was already active.");
                try
                {
                    values[wordDivision.QuotientDeclaration.Symbol] = Value(wordDivision.Division, values, method);
                    string result = Value(wordDivision.FinalReturn.ReturnedValue!, values, method);
                    (IConditionalOperation Guard, IReturnOperation Return)[] guards =
                    [
                        (wordDivision.DivideByZeroGuard, wordDivision.DivideByZeroReturn),
                        (wordDivision.OverflowGuard, wordDivision.OverflowReturn)
                    ];
                    for (int index = guards.Length - 1; index >= 0; index--)
                    {
                        string selector = Value(guards[index].Guard.Condition, values, method);
                        string branchResult = Value(guards[index].Return.ReturnedValue!, values, method);
                        result = Emit("mux", [selector, branchResult, result],
                            BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method,
                            guards[index].Guard);
                    }
                    return result;
                }
                finally { _guardedWordDivisions.Remove(wordDivision.Division); }
            }
            if (RoslynScalarOperationFacts.TryGetGuardedSignedInt32Division(body, method,
                    out RoslynScalarOperationFacts.GuardedSignedInt32DivisionShape? signedInt32Division))
            {
                if (!_guardedSignedInt32Divisions.Add(signedInt32Division!.Division))
                    throw new BoundedRoslynCandidateException("HWR0609",
                        "Guarded signed int32 division operation was already active.");
                try
                {
                    string result = Value(signedInt32Division.Division, values, method);
                    (IConditionalOperation Guard, IReturnOperation Return)[] guards =
                    [
                        (signedInt32Division.DivideByZeroGuard, signedInt32Division.DivideByZeroReturn),
                        (signedInt32Division.OverflowGuard, signedInt32Division.OverflowReturn)
                    ];
                    for (int index = guards.Length - 1; index >= 0; index--)
                    {
                        string selector = Value(guards[index].Guard.Condition, values, method);
                        string branchResult = Value(guards[index].Return.ReturnedValue!, values, method);
                        result = Emit("mux", [selector, branchResult, result],
                            BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method,
                            guards[index].Guard);
                    }
                    return result;
                }
                finally { _guardedSignedInt32Divisions.Remove(signedInt32Division.Division); }
            }
            if (RoslynScalarOperationFacts.TryGetGuardedUnsignedWordDivision(body, method,
                    out RoslynScalarOperationFacts.GuardedUnsignedWordDivisionShape? unsignedWordDivision))
            {
                string dividend = Value(unsignedWordDivision!.DividendDeclaration.Initializer!.Value, values, method);
                string divisor = Value(unsignedWordDivision.DivisorDeclaration.Initializer!.Value, values, method);
                values[unsignedWordDivision.DividendDeclaration.Symbol] = dividend;
                values[unsignedWordDivision.DivisorDeclaration.Symbol] = divisor;
                if (!_guardedUnsignedWordDivisions.Add(unsignedWordDivision.Division))
                    throw new BoundedRoslynCandidateException("HWR0609",
                        "Guarded unsigned word division operation was already active.");
                try
                {
                    values[unsignedWordDivision.QuotientDeclaration.Symbol] =
                        Value(unsignedWordDivision.Division, values, method);
                    string result = Value(unsignedWordDivision.FinalReturn.ReturnedValue!, values, method);
                    string selector = Value(unsignedWordDivision.DivideByZeroGuard.Condition, values, method);
                    string zeroResult = Value(unsignedWordDivision.DivideByZeroReturn.ReturnedValue!, values, method);
                    return Emit("mux", [selector, zeroResult, result],
                        BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method,
                        unsignedWordDivision.DivideByZeroGuard);
                }
                finally { _guardedUnsignedWordDivisions.Remove(unsignedWordDivision.Division); }
            }
            if (RoslynScalarOperationFacts.TryGetScalarTupleLocalCopy(body, method, out RoslynScalarOperationFacts.TupleLocalCopyShape? tupleShape))
            {
                string first = Value(tupleShape!.Initializer.Elements[0], values, method);
                string second = Value(tupleShape.Initializer.Elements[1], values, method);
                values[tupleShape.Original] = first;
                values[tupleShape.Copy] = first;
                // Preserve both scalarized components as independent local bindings.
                Dictionary<ISymbol, string> tupleSecond = new Dictionary<ISymbol, string>(values, SymbolEqualityComparer.Default);
                tupleSecond[tupleShape.Original] = second;
                tupleSecond[tupleShape.Copy] = second;
                // Tuple assignment evaluates both lanes before changing the selected local.
                // Each dictionary is a snapshot of one old scalar lane, including
                // the independent value-copy binding.
                string ReplacementLane(IOperation element)
                {
                    if (element is IFieldReferenceOperation { Instance: ILocalReferenceOperation local } field)
                    {
                        Dictionary<ISymbol, string> lane = field.Field.Name == "Item1" ? values : tupleSecond;
                        if (lane.TryGetValue(local.Local, out string? previous)) return previous;
                        throw new BoundedRoslynCandidateException("HWR0609", "Missing proven tuple lane snapshot.");
                    }
                    return Value(element, values, method);
                }
                foreach (var tupleUpdate in tupleShape.Updates)
                {
                    var (replacementFirst, replacementSecond) = tupleUpdate.Replacement is { } literal
                        ? (ReplacementLane(literal.Elements[0]), ReplacementLane(literal.Elements[1]))
                        : CopyLanes(((ILocalReferenceOperation)tupleUpdate.AssignmentValue).Local);
                    values[tupleUpdate.Target] = replacementFirst;
                    tupleSecond[tupleUpdate.Target] = replacementSecond;
                }
                var returnedLocal = ((ILocalReferenceOperation)tupleShape.ReturnedField.Instance!).Local;
                return tupleShape.ReturnedField.Field.Name == "Item1" ? values[returnedLocal] : tupleSecond[returnedLocal];

                (string First, string Second) CopyLanes(ILocalSymbol source) => (values[source], tupleSecond[source]);
            }
            if (RoslynScalarOperationFacts.TryGetBoundedScalarForLoop(body, method.ReturnType,
                    out ILocalSymbol? accumulator, out IOperation? accumulatorInitializer,
                    out IForLoopOperation? boundedForLoop, out ILocalSymbol? induction,
                out IIncrementOrDecrementOperation? loopIncrement,
                out ISimpleAssignmentOperation? update, out int iterationCount))
            {
                _nodeBudget = BoundedLoopNodeBudget;
                values[accumulator!] = Value(accumulatorInitializer!, values, method);
                HwBitVectorType inductionType = BoundedRoslynHardwareFrontend.ScalarType(induction!.Type);
                for (int iteration = 0; iteration < iterationCount; iteration++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int inductionValue = loopIncrement!.Kind == OperationKind.Decrement
                        ? iterationCount - iteration : iteration;
                    Dictionary<ISymbol, string> iterationValues = new Dictionary<ISymbol, string>(values, SymbolEqualityComparer.Default)
                    {
                        [induction] = Constant(inductionValue, inductionType, method, boundedForLoop!)
                    };
                    values[accumulator!] = Value(update!.Value, iterationValues, method);
                }
                return values[accumulator!];
            }
            if (RoslynScalarOperationFacts.TryGetBoundedScalarForLoopWithTwoRecurrences(body, method.ReturnType,
                    out ILocalSymbol? firstAccumulator, out IOperation? firstInitializer,
                    out ILocalSymbol? secondAccumulator, out IOperation? secondInitializer,
                    out IOperation? returnedValue,
                    out IForLoopOperation? twoRecurrenceLoop, out ILocalSymbol? twoRecurrenceInduction,
                    out IIncrementOrDecrementOperation? twoRecurrenceIncrement,
                    out ISimpleAssignmentOperation? firstUpdate, out ISimpleAssignmentOperation? secondUpdate,
                    out int twoRecurrenceCount))
            {
                _nodeBudget = BoundedLoopNodeBudget;
                values[firstAccumulator!] = Value(firstInitializer!, values, method);
                values[secondAccumulator!] = Value(secondInitializer!, values, method);
                HwBitVectorType inductionType = BoundedRoslynHardwareFrontend.ScalarType(
                    twoRecurrenceInduction!.Type);
                for (int iteration = 0; iteration < twoRecurrenceCount; iteration++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int inductionValue = twoRecurrenceIncrement!.Kind == OperationKind.Decrement
                        ? twoRecurrenceCount - iteration : iteration;
                    Dictionary<ISymbol, string> iterationValues = new Dictionary<ISymbol, string>(values, SymbolEqualityComparer.Default)
                    {
                        [twoRecurrenceInduction] = Constant(inductionValue, inductionType, method, twoRecurrenceLoop!)
                    };
                    string firstNext = Value(firstUpdate!.Value, iterationValues, method);
                    values[firstAccumulator!] = firstNext;
                    iterationValues[firstAccumulator!] = firstNext;
                    string secondNext = Value(secondUpdate!.Value, iterationValues, method);
                    values[secondAccumulator!] = secondNext;
                }
                if (returnedValue is ILocalReferenceOperation returnedLocal &&
                    values.TryGetValue(returnedLocal.Local, out string? returnedLocalValue))
                    return returnedLocalValue;
                return Value(returnedValue!, values, method);
            }
            if (RoslynScalarOperationFacts.TryGetEarlyReturnGuardSequence(body, method.ReturnType,
                    out IReadOnlyList<(IConditionalOperation Guard, IOperation ReturnValue)>? earlyGuards,
                    out IOperation? fallthroughValue))
            {
                string result = Value(fallthroughValue!, values, method);
                for (int i = earlyGuards!.Count - 1; i >= 0; i--)
                {
                    (IConditionalOperation guard, IOperation returnValue) = earlyGuards[i];
                    string selector = Value(guard.Condition, values, method);
                    string whenTrue = Value(returnValue, values, method);
                    result = Emit("mux", [selector, whenTrue, result],
                        BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method, guard);
                }
                return result;
            }
            string? returned = null;
            ISymbol? mergeLocal = null;
            string? mergeValue = null;
            int assignedBranchMergeCount = 0;
            HashSet<ISymbol> uninitializedLocals = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            int straightLineReassignmentCount = 0;
            foreach (IOperation statement in block.Operations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch (statement)
                {
                    case IVariableDeclarationGroupOperation declarations when returned is null:
                        foreach (IVariableDeclaratorOperation variable in
                            declarations.Declarations.SelectMany(x => x.Declarators))
                        {
                            if (values.ContainsKey(variable.Symbol) || uninitializedLocals.Contains(variable.Symbol))
                                throw new BoundedRoslynCandidateException("HWR0609", "Reassigned local.");
                            if (variable.Initializer is null) uninitializedLocals.Add(variable.Symbol);
                            else values.Add(variable.Symbol, Value(variable.Initializer.Value, values, method));
                        }
                        break;
                    case IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment }
                        when returned is null:
                    {
                        // Bounded SSA renaming: initialized scalar locals may be rebound
                        // in a straight-line block. The symbol map holds the current HW
                        // value, so later reads resolve to the newest emitted expression.
                        if (mergeLocal is not null || uninitializedLocals.Count != 0 ||
                            straightLineReassignmentCount >= 32 || assignment.IsRef ||
                            assignment.Target is not ILocalReferenceOperation localTarget ||
                            localTarget.Local.RefKind != RefKind.None || localTarget.Local.IsConst ||
                            !values.ContainsKey(localTarget.Local) ||
                            !SymbolEqualityComparer.Default.Equals(localTarget.Local.Type, localTarget.Type) ||
                            !SymbolEqualityComparer.Default.Equals(localTarget.Type, assignment.Value.Type) ||
                            assignment.Value.Type is null)
                            throw new BoundedRoslynCandidateException("HWR0609",
                                "Only initialized exact-type scalar-local reassignment is supported in a bounded straight-line block.");

                        _ = BoundedRoslynHardwareFrontend.ScalarType(localTarget.Local.Type);
                        values[localTarget.Local] = Value(assignment.Value, values, method);
                        straightLineReassignmentCount++;
                        break;
                    }
                    case ISwitchOperation switchStatement when returned is null:
                    {
                        if (RoslynScalarOperationFacts.TryGetAssignedLocalSwitchMerge(body, method.ReturnType,
                                out _, out ISwitchOperation? assignedSwitch,
                                out ILocalSymbol? assignedTarget,
                                out IReadOnlyList<ISimpleAssignmentOperation>? assignedValues,
                                out _) && ReferenceEquals(assignedSwitch, switchStatement))
                        {
                            if (mergeLocal is not null || mergeValue is not null ||
                                !uninitializedLocals.SetEquals([assignedTarget!]) ||
                                values.ContainsKey(assignedTarget!) || block.Operations.Length != 3)
                                throw new BoundedRoslynCandidateException("HWR0609",
                                    "Only one exact uninitialized scalar local may be assigned once by each bounded switch arm before its return.",
                                    switchStatement.Syntax.SyntaxTree.FilePath, switchStatement.Syntax.SpanStart,
                                    switchStatement.Syntax.Span.Length);

                            string assignedSelector = Value(switchStatement.Value, values, method);
                            string assignedFallback = Value(assignedValues![^1].Value, values, method);
                            for (int i = assignedValues.Count - 2; i >= 0; i--)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                ISingleValueCaseClauseOperation clause =
                                    (ISingleValueCaseClauseOperation)switchStatement.Cases[i].Clauses[0];
                                string constant = Value(clause.Value, values, method);
                                string condition = Emit("eq", [assignedSelector, constant], new HwBitVectorType(1), method,
                                    clause);
                                string caseValue = Value(assignedValues[i].Value, values, method);
                                assignedFallback = Emit("mux", [condition, caseValue, assignedFallback],
                                    BoundedRoslynHardwareFrontend.ScalarType(assignedTarget!.Type), method,
                                    switchStatement);
                            }
                            mergeLocal = assignedTarget;
                            mergeValue = assignedFallback;
                            uninitializedLocals.Remove(assignedTarget!);
                            break;
                        }

                        if (!RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitchStatement(
                                switchStatement, method.ReturnType, out ISwitchOperation admittedSwitch,
                                out int constantCaseCount) || !ReferenceEquals(admittedSwitch, switchStatement))
                            throw new BoundedRoslynCandidateException("HWR0609",
                                "Only an unguarded integral switch statement with one to four distinct exact-type scalar direct-return cases and one final default is supported.",
                                switchStatement.Syntax.SyntaxTree.FilePath, switchStatement.Syntax.SpanStart,
                                switchStatement.Syntax.Span.Length);

                        string selector = Value(admittedSwitch.Value, values, method);
                        IReturnOperation defaultReturn = (IReturnOperation)admittedSwitch.Cases[^1].Body[0];
                        string fallback = Value(defaultReturn.ReturnedValue!, values, method);
                        for (int i = constantCaseCount - 1; i >= 0; i--)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            ISingleValueCaseClauseOperation clause =
                                (ISingleValueCaseClauseOperation)admittedSwitch.Cases[i].Clauses[0];
                            IReturnOperation caseReturn = (IReturnOperation)admittedSwitch.Cases[i].Body[0];
                            string constant = Value(clause.Value, values, method);
                            string condition = Emit("eq", [selector, constant], new HwBitVectorType(1), method,
                                clause);
                            string caseValue = Value(caseReturn.ReturnedValue!, values, method);
                            fallback = Emit("mux", [condition, caseValue, fallback],
                                BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method,
                                admittedSwitch);
                        }
                        returned = fallback;
                        break;
                    }
                    case IReturnOperation ret when returned is null && ret.ReturnedValue is not null:
                        if (mergeLocal is not null && mergeValue is not null &&
                            SymbolEqualityComparer.Default.Equals(ret.ReturnedValue.Type, method.ReturnType) &&
                            RoslynScalarOperationFacts.ReferencesLocal(ret.ReturnedValue, (ILocalSymbol)mergeLocal))
                        {
                            Dictionary<ISymbol, string> mergedValues = new(values, SymbolEqualityComparer.Default)
                            {
                                [mergeLocal] = mergeValue
                            };
                            returned = Value(ret.ReturnedValue, mergedValues, method);
                        }
                        else if (mergeLocal is null && uninitializedLocals.Count == 0)
                            returned = Value(ret.ReturnedValue, values, method);
                        break;
                    case IConditionalOperation conditional when returned is null:
                    {
                        if (conditional.WhenFalse is not null &&
                            RoslynScalarOperationFacts.TryGetTwoLocalAssignedBranchMerges(conditional,
                                out IReadOnlyList<(ILocalSymbol Target, ISimpleAssignmentOperation WhenTrue,
                                    ISimpleAssignmentOperation WhenFalse)>? twoLocalMerges))
                        {
                            bool exactShape = block.Operations.Length == 3 &&
                                block.Operations[0] is IVariableDeclarationGroupOperation
                                    { Declarations.Length: 1 } twoLocalDeclarations &&
                                twoLocalDeclarations.Declarations[0].Declarators.Length == 2 &&
                                twoLocalDeclarations.Declarations[0].Declarators.All(declarator =>
                                    declarator.Initializer is null) &&
                                ReferenceEquals(block.Operations[1], conditional) &&
                                block.Operations[2] is IReturnOperation
                                    { ReturnedValue: { } finalTwoLocalReturn } &&
                                SymbolEqualityComparer.Default.Equals(finalTwoLocalReturn.Type, method.ReturnType) &&
                                twoLocalMerges is { Count: 2 } &&
                                uninitializedLocals.SetEquals(twoLocalMerges.Select(merge => merge.Target)) &&
                                twoLocalMerges.All(merge =>
                                    !values.ContainsKey(merge.Target) &&
                                    SymbolEqualityComparer.Default.Equals(merge.Target.Type, method.ReturnType) &&
                                    RoslynScalarOperationFacts.ReferencesLocal(finalTwoLocalReturn, merge.Target));
                            if (!exactShape)
                                throw new BoundedRoslynCandidateException("HWR0609",
                                    "Two-local branch merges require exactly two uninitialized return-type scalar locals, one assignment to each in both arms, and a final return that reads both.",
                                    conditional.Syntax.SyntaxTree.FilePath, conditional.Syntax.SpanStart,
                                    conditional.Syntax.Span.Length);

                            string twoLocalSelector = Value(conditional.Condition, values, method);
                            foreach ((ILocalSymbol Target, ISimpleAssignmentOperation WhenTrue, ISimpleAssignmentOperation WhenFalse) merge in twoLocalMerges!)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                string trueValue = Value(merge.WhenTrue.Value, values, method);
                                string falseValue = Value(merge.WhenFalse.Value, values, method);
                                values.Add(merge.Target, Emit("mux", [twoLocalSelector, trueValue, falseValue],
                                    BoundedRoslynHardwareFrontend.ScalarType(merge.Target.Type), method, conditional));
                                uninitializedLocals.Remove(merge.Target);
                            }
                            break;
                        }

                        if (conditional.WhenFalse is null &&
                            RoslynScalarOperationFacts.TryGetAssignedLocalConditionalUpdate(conditional,
                                out ILocalSymbol? updateTarget,
                                out IReadOnlyList<ISimpleAssignmentOperation>? updateAssignments))
                        {
                            if (mergeLocal is not null || uninitializedLocals.Count != 0 ||
                                !values.TryGetValue(updateTarget!, out string? previousValue) ||
                                !SymbolEqualityComparer.Default.Equals(updateTarget!.Type, method.ReturnType) ||
                                block.Operations.Length != 3 ||
                                block.Operations[2] is not IReturnOperation
                                    { ReturnedValue: ILocalReferenceOperation finalLocal } ||
                                !SymbolEqualityComparer.Default.Equals(finalLocal.Local, updateTarget))
                                throw new BoundedRoslynCandidateException("HWR0609",
                                    "Only one initialized exact-type local may be updated by one bounded conditional assignment sequence before its direct return.");

                            string selector = Value(conditional.Condition, values, method);
                            string updatedValue = LowerAssignedLocalBranch(updateAssignments!, updateTarget!, values, method);
                            mergeValue = Emit("mux", [selector, updatedValue, previousValue],
                                BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method, conditional);
                            mergeLocal = updateTarget;
                            break;
                        }
                        if (conditional.WhenFalse is not null &&
                            RoslynScalarOperationFacts.TryGetAssignedLocalBranchMerge(conditional,
                                out ILocalSymbol? target,
                                out IReadOnlyList<ISimpleAssignmentOperation>? trueAssignments,
                                out IReadOnlyList<ISimpleAssignmentOperation>? falseAssignments))
                        {
                            bool uninitializedMerge = uninitializedLocals.SetEquals([target!]) &&
                                !values.ContainsKey(target!);
                            bool initializedMerge = uninitializedLocals.Count == 0 &&
                                values.ContainsKey(target!);
                            bool firstMerge = assignedBranchMergeCount == 0 && mergeLocal is null &&
                                mergeValue is null && (uninitializedMerge || initializedMerge);
                            bool laterMerge = assignedBranchMergeCount is 1 or 2 && mergeLocal is not null &&
                                mergeValue is not null && uninitializedLocals.Count == 0 &&
                                SymbolEqualityComparer.Default.Equals(mergeLocal, target) &&
                                block.Operations.Length is 4 or 5 &&
                                block.Operations.Length >= assignedBranchMergeCount + 3;
                            if ((!firstMerge && !laterMerge) ||
                                !SymbolEqualityComparer.Default.Equals(target!.Type, method.ReturnType) ||
                                block.Operations.LastOrDefault() is not IReturnOperation { ReturnedValue: { } finalValue } ||
                                !SymbolEqualityComparer.Default.Equals(finalValue.Type, method.ReturnType) ||
                                !RoslynScalarOperationFacts.ReferencesLocal(finalValue, target))
                                throw new BoundedRoslynCandidateException("HWR0609", "Only one to three sequential merges of the same assigned local used by the final exact-type scalar return are supported.");
                            Dictionary<ISymbol, string> incomingValues = new(values, SymbolEqualityComparer.Default);
                            if (laterMerge)
                                incomingValues[target!] = mergeValue!;
                            string selector = Value(conditional.Condition, incomingValues, method);
                            string whenTrue = LowerAssignedLocalBranch(trueAssignments!, target!, incomingValues, method);
                            string whenFalse = LowerAssignedLocalBranch(falseAssignments!, target!, incomingValues, method);
                            mergeValue = Emit("mux", [selector, whenTrue, whenFalse],
                                BoundedRoslynHardwareFrontend.ScalarType(method.ReturnType), method, conditional);
                            mergeLocal = target;
                            uninitializedLocals.Clear();
                            assignedBranchMergeCount++;
                            break;
                        }
                        if (!RoslynScalarOperationFacts.TryGetDirectIfReturnTree(conditional,
                                method.ReturnType, out _, out _))
                            throw new BoundedRoslynCandidateException("HWR0609",
                                "Only depth-five scalar if/else trees with one direct return per leaf are supported.",
                                conditional.Syntax.SyntaxTree.FilePath, conditional.Syntax.SpanStart,
                                conditional.Syntax.Span.Length);

                        returned = LowerDirectIfReturnTree(conditional, values, method);
                        break;
                    }
                    default:
                        throw new BoundedRoslynCandidateException("HWR0609",
                            "No branches, assignments, EH or post-return statements: " + statement.Kind);
                }
            }
            return returned ?? throw new BoundedRoslynCandidateException("HWR0609", "Missing scalar return.");
        }
        finally { _active.Remove(method); }
    }

    private string LowerAssignedLocalBranch(IReadOnlyList<ISimpleAssignmentOperation> assignments,
        ILocalSymbol target, Dictionary<ISymbol, string> incomingValues, IMethodSymbol owner)
    {
        Dictionary<ISymbol, string> branchValues = new(incomingValues, SymbolEqualityComparer.Default);
        foreach (ISimpleAssignmentOperation assignment in assignments)
        {
            if (assignment.Target is not ILocalReferenceOperation localTarget ||
                !SymbolEqualityComparer.Default.Equals(localTarget.Local, target))
                throw new BoundedRoslynCandidateException("HWR0609",
                    "Assigned-local branch changed its proven target during lowering.");
            branchValues[target] = Value(assignment.Value, branchValues, owner);
        }
        return branchValues.TryGetValue(target, out string? value)
            ? value
            : throw new BoundedRoslynCandidateException("HWR0609",
                "Assigned-local branch did not produce its target value.");
    }

    private string LowerDirectIfReturnTree(IConditionalOperation conditional,
        Dictionary<ISymbol, string> values, IMethodSymbol owner)
    {
        IOperation? whenTrue = RoslynScalarOperationFacts.SingleIfBranchStatement(conditional.WhenTrue);
        IOperation? whenFalse = conditional.WhenFalse is null ? null :
            RoslynScalarOperationFacts.SingleIfBranchStatement(conditional.WhenFalse);
        if (conditional.WhenFalse is null || whenTrue is null || whenFalse is null)
            throw new BoundedRoslynCandidateException("HWR0609", "Malformed direct if/else return tree.");
        if (conditional.Condition.ConstantValue is { HasValue: true, Value: bool constantCondition })
        {
            // Roslyn's semantic constant is the proof that one branch is
            // unreachable. Do not lower it: dead code may contain operations
            // outside this candidate profile and cannot affect C# execution.
            return LowerDirectIfReturnBranch(constantCondition ? whenTrue : whenFalse, values, owner);
        }
        string selector = Value(conditional.Condition, values, owner);
        string trueResult = LowerDirectIfReturnBranch(whenTrue, values, owner);
        string falseResult = LowerDirectIfReturnBranch(whenFalse, values, owner);
        return Emit("mux", [selector, trueResult, falseResult],
            BoundedRoslynHardwareFrontend.ScalarType(owner.ReturnType), owner, conditional);
    }

    private string LowerDirectIfReturnBranch(IOperation branch,
        Dictionary<ISymbol, string> values, IMethodSymbol owner) => branch switch
    {
        IReturnOperation { ReturnedValue: { } value } => Value(value, values, owner),
        IConditionalOperation nested => LowerDirectIfReturnTree(nested, values, owner),
        _ => throw new BoundedRoslynCandidateException("HWR0609",
            "Direct if/else branch is not a nested conditional or scalar return.",
            branch.Syntax.SyntaxTree.FilePath, branch.Syntax.SpanStart, branch.Syntax.Span.Length)
    };

    private string Value(IOperation op, Dictionary<ISymbol, string> values, IMethodSymbol owner)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_nodes.Count >= _nodeBudget)
            throw new BoundedRoslynCandidateException("HWR0610", $"HWIR {_nodeBudget}-node budget exceeded.");
        if (RoslynScalarOperationFacts.TryGetPrunedConstantShortCircuit(op,
                out IBinaryOperation prunedShortCircuit, out bool shortCircuitResult) &&
            ReferenceEquals(prunedShortCircuit, op))
            return Constant(shortCircuitResult, BoundedRoslynHardwareFrontend.ScalarType(op.Type), owner, op);
        switch (op)
        {
            case ISwitchExpressionOperation switchExpression when
                RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitch(switchExpression,
                    owner.ReturnType, out ISwitchExpressionOperation admittedSwitch):
            {
                string selector = Value(admittedSwitch.Value, values, owner);
                int constantCount = RoslynScalarOperationFacts.IntegralConstantArmCount(admittedSwitch);
                string fallback = Value(admittedSwitch.Arms[constantCount].Value, values, owner);
                for (int i = constantCount - 1; i >= 0; i--)
                {
                    IConstantPatternOperation constantPattern = (IConstantPatternOperation)admittedSwitch.Arms[i].Pattern;
                    string constant = Value(constantPattern.Value, values, owner);
                    string condition = Emit("eq", [selector, constant], new HwBitVectorType(1), owner,
                        constantPattern);
                    string armValue = Value(admittedSwitch.Arms[i].Value, values, owner);
                    fallback = Emit("mux", [condition, armValue, fallback],
                        BoundedRoslynHardwareFrontend.ScalarType(admittedSwitch.Type), owner, admittedSwitch);
                }
                return fallback;
            }
            case IConditionalOperation conditional when conditional.WhenFalse is not null &&
                RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition) &&
                SymbolEqualityComparer.Default.Equals(conditional.WhenTrue.Type, conditional.Type) &&
                SymbolEqualityComparer.Default.Equals(conditional.WhenFalse.Type, conditional.Type):
            {
                if (conditional.Condition is not IBinaryOperation equality ||
                    equality.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr or
                        BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
                {
                    string selector = Value(conditional.Condition, values, owner);
                    string bitwiseTrue = Value(conditional.WhenTrue, values, owner);
                    string bitwiseFalse = Value(conditional.WhenFalse, values, owner);
                    return Emit("mux", [selector, bitwiseTrue, bitwiseFalse],
                        BoundedRoslynHardwareFrontend.ScalarType(conditional.Type), owner, op);
                }
                bool reverseOperands = equality.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual;
                bool invertComparison = equality.OperatorKind is BinaryOperatorKind.NotEquals or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual;
                IOperation compareLeft = reverseOperands
                    ? equality.RightOperand : equality.LeftOperand;
                IOperation compareRight = reverseOperands
                    ? equality.LeftOperand : equality.RightOperand;
                string left = Value(compareLeft, values, owner);
                string right = Value(compareRight, values, owner);
                HwBitVectorType compareType = BoundedRoslynHardwareFrontend.ScalarType(equality.LeftOperand.Type);
                string compareOpcode = equality.OperatorKind switch
                {
                    BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals => "eq",
                    BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual when compareType.Signedness == HwSignedness.Signed => "lt_signed",
                    BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual => "lt_unsigned",
                    _ => throw new BoundedRoslynCandidateException("HWR0616", "Unsupported conditional comparison.")
                };
                string condition = Emit(compareOpcode, [left, right], new HwBitVectorType(1), owner, equality);
                if (invertComparison)
                    condition = Emit("not", [condition], new HwBitVectorType(1), owner, equality);
                string whenTrue = Value(conditional.WhenTrue, values, owner);
                string whenFalse = Value(conditional.WhenFalse, values, owner);
                return Emit("mux", [condition, whenTrue, whenFalse],
                    BoundedRoslynHardwareFrontend.ScalarType(conditional.Type), owner, op);
            }
            case IParameterReferenceOperation p when values.TryGetValue(p.Parameter, out string? parameterValue):
                return parameterValue;
            case ILocalReferenceOperation l when values.TryGetValue(l.Local, out string? localValue):
                return localValue;
            case IParenthesizedOperation parenthesis:
                return Value(parenthesis.Operand, values, owner);
            case IBinaryOperation unitDivision when
                RoslynScalarOperationFacts.IsSafeConstantDivisionOrRemainder(unitDivision) ||
                RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(unitDivision):
            {
                string dividend = Value(unitDivision.LeftOperand, values, owner);
                if (unitDivision.OperatorKind == BinaryOperatorKind.Divide) return dividend;
                HwBitVectorType type = BoundedRoslynHardwareFrontend.ScalarType(unitDivision.Type);
                return Emit("and", [dividend, Constant(0, type, owner, unitDivision.RightOperand)],
                    type, owner, unitDivision);
            }
            case IBinaryOperation division when
                RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(division, out int exponent):
            {
                HwBitVectorType bits = BoundedRoslynHardwareFrontend.ScalarType(division.Type);
                string dividend = Value(division.LeftOperand, values, owner);
                bool quotient = division.OperatorKind == BinaryOperatorKind.Divide;
                string rhs = Constant(quotient ? (ulong)exponent : (1UL << exponent) - 1,
                    bits, owner, division.RightOperand);
                string opcode = quotient ? (bits.Width == 32 ? "lshr32_mask5" : "lshr64_mask6") : "and";
                return Emit(opcode, [dividend, rhs], bits, owner, division);
            }
            case IBinaryOperation division when
                RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(division, out int signedExponent):
            {
                HwBitVectorType signed = BoundedRoslynHardwareFrontend.ScalarType(division.Type);
                HwBitVectorType bits = new(signed.Width, HwSignedness.Unsigned);
                string dividend = Value(division.LeftOperand, values, owner);
                bool negative = RoslynScalarOperationFacts.IsNegativeSignedDivisor(division.RightOperand);
                string Negate(string value) => Emit("sub",
                    [Constant(0, signed, owner, division.RightOperand), value], signed, owner, division);
                string Shift(string value, int count, bool left)
                {
                    string valueBits = Emit("bitcast", [value], bits, owner, division);
                    string countBits = Constant((ulong)count, bits, owner, division.RightOperand);
                    string opcode = left ? (signed.Width == 32 ? "shl32_mask5" : "shl64_mask6") :
                        (signed.Width == 32 ? "ashr32_mask5" : "ashr64_mask6");
                    string shifted = Emit(opcode, [valueBits, countBits], bits, owner, division);
                    return Emit("bitcast", [shifted], signed, owner, division);
                }
                if (signed.Width == 32 && RoslynScalarOperationFacts.HasNonnegativeInt32Mask(division.LeftOperand))
                {
                    if (division.OperatorKind == BinaryOperatorKind.Divide)
                    {
                        string maskedQuotient = Shift(dividend, signedExponent, false);
                        return negative ? Negate(maskedQuotient) : maskedQuotient;
                    }
                    return Emit("and", [dividend, Constant((1UL << signedExponent) - 1, signed, owner, division.RightOperand)],
                        signed, owner, division);
                }
                string sign = Shift(dividend, signed.Width - 1, false);
                string mask = Constant((1UL << signedExponent) - 1, signed, owner, division.RightOperand);
                string bias = Emit("and", [sign, mask], signed, owner, division);
                string adjusted = Emit("add", [dividend, bias], signed, owner, division);
                string quotient = Shift(adjusted, signedExponent, false);
                if (division.OperatorKind == BinaryOperatorKind.Divide) return negative ? Negate(quotient) : quotient;
                return Emit("sub", [dividend, Shift(quotient, signedExponent, true)], signed, owner, division);
            }
            case IBinaryOperation binary when binary.OperatorKind == BinaryOperatorKind.Divide &&
                (_guardedWordDivisions.Contains(binary) || _guardedSignedInt32Divisions.Contains(binary)) &&
                !binary.IsChecked && !binary.IsLifted &&
                binary.OperatorMethod is null &&
                binary.Type?.SpecialType == SpecialType.System_Int32 &&
                binary.LeftOperand.Type?.SpecialType == SpecialType.System_Int32 &&
                binary.RightOperand.Type?.SpecialType == SpecialType.System_Int32:
            {
                string left = Value(binary.LeftOperand, values, owner);
                string right = Value(binary.RightOperand, values, owner);
                HwBitVectorType u32 = new(32);
                HwBitVectorType s32 = new(32, HwSignedness.Signed);
                left = Emit("bitcast", [left], u32, owner, binary.LeftOperand);
                right = Emit("bitcast", [right], u32, owner, binary.RightOperand);
                string quotient = Emit("divw32_trunc0", [left, right], u32, owner, binary);
                return Emit("bitcast", [quotient], s32, owner, binary);
            }
            case IBinaryOperation binary when binary.OperatorKind == BinaryOperatorKind.Divide &&
                _guardedUnsignedWordDivisions.Contains(binary) && !binary.IsChecked && !binary.IsLifted &&
                binary.OperatorMethod is null &&
                binary.Type?.SpecialType == SpecialType.System_UInt32 &&
                binary.LeftOperand.Type?.SpecialType == SpecialType.System_UInt32 &&
                binary.RightOperand.Type?.SpecialType == SpecialType.System_UInt32:
            {
                string left = Value(binary.LeftOperand, values, owner);
                string right = Value(binary.RightOperand, values, owner);
                return Emit("divuw32_divzero_ones", [left, right], new HwBitVectorType(32), owner, binary);
            }
            case IBinaryOperation binary when binary.OperatorKind == BinaryOperatorKind.Remainder &&
                _guardedWordRemainders.Contains(binary) && !binary.IsChecked && !binary.IsLifted &&
                binary.OperatorMethod is null &&
                binary.Type?.SpecialType == SpecialType.System_Int32 &&
                binary.LeftOperand.Type?.SpecialType == SpecialType.System_Int32 &&
                binary.RightOperand.Type?.SpecialType == SpecialType.System_Int32:
            {
                string left = Value(binary.LeftOperand, values, owner);
                string right = Value(binary.RightOperand, values, owner);
                HwBitVectorType u32 = new(32);
                HwBitVectorType s32 = new(32, HwSignedness.Signed);
                string leftBits = Emit("bitcast", [left], u32, owner, binary.LeftOperand);
                string rightBits = Emit("bitcast", [right], u32, owner, binary.RightOperand);
                string quotientBits = Emit("divw32_trunc0", [leftBits, rightBits], u32, owner, binary);
                string quotient = Emit("bitcast", [quotientBits], s32, owner, binary);
                string product = Emit("mul", [quotient, right], s32, owner, binary);
                return Emit("sub", [left, product], s32, owner, binary);
            }
            case IBinaryOperation binary when binary.OperatorKind == BinaryOperatorKind.Remainder &&
                _guardedUnsignedWordRemainders.Contains(binary) && !binary.IsChecked && !binary.IsLifted &&
                binary.OperatorMethod is null &&
                binary.Type?.SpecialType == SpecialType.System_UInt32 &&
                binary.LeftOperand.Type?.SpecialType == SpecialType.System_UInt32 &&
                binary.RightOperand.Type?.SpecialType == SpecialType.System_UInt32:
            {
                string left = Value(binary.LeftOperand, values, owner);
                string right = Value(binary.RightOperand, values, owner);
                HwBitVectorType u32 = new(32);
                string quotient = Emit("divuw32_divzero_ones", [left, right], u32, owner, binary);
                string product = Emit("mul", [quotient, right], u32, owner, binary);
                return Emit("sub", [left, product], u32, owner, binary);
            }
            case ILiteralOperation literal when literal.ConstantValue.HasValue:
                return Constant(literal.ConstantValue.Value, BoundedRoslynHardwareFrontend.ScalarType(literal.Type), owner, op);
            case IConversionOperation conversion when
                conversion.Conversion.Exists && !conversion.Conversion.IsUserDefined &&
                conversion.OperatorMethod is null &&
                (!conversion.IsChecked || RoslynScalarOperationFacts.IsScalarIdentityConversion(conversion) ||
                 Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out _, out _, out _)):
            {
                string value = Value(conversion.Operand, values, owner);
                HwBitVectorType from = BoundedRoslynHardwareFrontend.ScalarType(conversion.Operand.Type);
                HwBitVectorType to = BoundedRoslynHardwareFrontend.ScalarType(conversion.Type);
                if (from == to) return value;
                if (from.Width != to.Width)
                {
                    HwBitVectorType intermediate = new(to.Width, from.Signedness);
                    value = Emit(from.Width < to.Width ?
                        (from.Signedness == HwSignedness.Signed ? "sext" : "zext") : "trunc",
                        [value], intermediate, owner, op);
                    from = intermediate;
                }
                return from == to ? value : Emit("bitcast", [value], to, owner, op);
            }
            case IUnaryOperation unary when !unary.IsLifted &&
                (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary) ||
                    RoslynScalarOperationFacts.IsSafeCheckedBooleanNot(unary)) &&
                unary.OperatorKind == UnaryOperatorKind.Plus &&
                unary.OperatorMethod is null:
            {
                HwBitVectorType resultType = BoundedRoslynHardwareFrontend.ScalarType(unary.Type);
                if (BoundedRoslynHardwareFrontend.ScalarType(unary.Operand.Type) != resultType)
                    throw new BoundedRoslynCandidateException("HWR0614",
                        "Unary plus numeric promotion does not have exact-width scalar semantics.");
                return Value(unary.Operand, values, owner);
            }
            case IUnaryOperation unary when !unary.IsLifted &&
                (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary) ||
                    RoslynScalarOperationFacts.IsSafeCheckedNegation(unary) ||
                    RoslynScalarOperationFacts.IsSafeCheckedBooleanNot(unary)) &&
                unary.OperatorMethod is null &&
                unary.OperatorKind is (UnaryOperatorKind.BitwiseNegation or UnaryOperatorKind.Minus or UnaryOperatorKind.Not):
            {
                HwBitVectorType resultType = BoundedRoslynHardwareFrontend.ScalarType(unary.Type);
                if (unary.OperatorKind == UnaryOperatorKind.Not &&
                    resultType == new HwBitVectorType(1) &&
                    BoundedRoslynHardwareFrontend.ScalarType(unary.Operand.Type) == resultType)
                {
                    string booleanOperand = Value(unary.Operand, values, owner);
                    return Emit("not", [booleanOperand], resultType, owner, op);
                }
                if (resultType.Width is not (32 or 64) ||
                    BoundedRoslynHardwareFrontend.ScalarType(unary.Operand.Type) != resultType)
                    throw new BoundedRoslynCandidateException("HWR0614",
                        "Unary type/promotion does not have qualified integer HWIR semantics.");
                string operand = Value(unary.Operand, values, owner);
                if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation)
                    return Emit("not", [operand], resultType, owner, op);
                string zero = Constant(0, resultType, owner, op);
                return Emit("sub", [zero, operand], resultType, owner, op);
            }
            case IBinaryOperation shift when
                shift.OperatorMethod is null && !shift.IsLifted &&
                shift.OperatorKind is (BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift):
            {
                HwBitVectorType resultType = BoundedRoslynHardwareFrontend.ScalarType(shift.Type);
                bool hasImplicitSmallIntegerPromotion = shift.LeftOperand is IConversionOperation
                    { IsImplicit: true } promoted &&
                    promoted.Operand.Type?.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or
                        SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Char;
                if (resultType.Width is not (32 or 64) ||
                    BoundedRoslynHardwareFrontend.ScalarType(shift.LeftOperand.Type) != resultType ||
                    shift.RightOperand.Type?.SpecialType != SpecialType.System_Int32 ||
                    (shift.OperatorKind == BinaryOperatorKind.UnsignedRightShift &&
                        (resultType.Signedness != HwSignedness.Signed || hasImplicitSmallIntegerPromotion)))
                    throw new BoundedRoslynCandidateException("HWR0615",
                        "Only built-in Int32 shift counts and 32/64-bit exact-width operands are allowed; unsigned right shift is admitted only for signed Int32/Int64 operands.");

                // HWIR's qualified shift operations take unsigned bit patterns.
                // C# shift counts are Int32 and use low five/six bits (including
                // negative counts). Sign-extend count for 64 bits BEFORE bitcast,
                // then bitcast signed data for the operation without losing bits.
                HwBitVectorType bitsType = new(resultType.Width, HwSignedness.Unsigned);
                string left = Value(shift.LeftOperand, values, owner);
                if (resultType.Signedness == HwSignedness.Signed)
                    left = Emit("bitcast", [left], bitsType, owner, shift.LeftOperand);
                string right = Value(shift.RightOperand, values, owner);
                if (resultType.Width == 64)
                    right = Emit("sext", [right], new HwBitVectorType(64, HwSignedness.Signed),
                        owner, shift.RightOperand);
                right = Emit("bitcast", [right], bitsType, owner, shift.RightOperand);
                string opcode = shift.OperatorKind switch
                {
                    BinaryOperatorKind.LeftShift => resultType.Width == 32 ? "shl32_mask5" : "shl64_mask6",
                    BinaryOperatorKind.UnsignedRightShift => resultType.Width == 32 ? "lshr32_mask5" : "lshr64_mask6",
                    BinaryOperatorKind.RightShift when resultType.Signedness == HwSignedness.Signed =>
                        resultType.Width == 32 ? "ashr32_mask5" : "ashr64_mask6",
                    BinaryOperatorKind.RightShift => resultType.Width == 32 ? "lshr32_mask5" : "lshr64_mask6",
                    _ => throw new BoundedRoslynCandidateException("HWR0615", "Unsupported built-in shift operator.")
                };
                string result = Emit(opcode, [left, right], bitsType, owner, op);
                return resultType == bitsType ? result :
                    Emit("bitcast", [result], resultType, owner, op);
            }
            case IBinaryOperation binary when !binary.IsLifted &&
                (!binary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedComparison(binary)) &&
                binary.OperatorMethod is null &&
                binary.OperatorKind is (BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual) &&
                binary.Type?.SpecialType == SpecialType.System_Boolean &&
                (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals ||
                    binary.LeftOperand.Type?.SpecialType != SpecialType.System_Boolean) &&
                SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.RightOperand.Type):
            {
                bool reverseOperands = binary.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual;
                bool invertComparison = binary.OperatorKind is BinaryOperatorKind.NotEquals or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual;
                IOperation compareLeft = reverseOperands
                    ? binary.RightOperand : binary.LeftOperand;
                IOperation compareRight = reverseOperands
                    ? binary.LeftOperand : binary.RightOperand;
                string left = Value(compareLeft, values, owner);
                string right = Value(compareRight, values, owner);
                HwBitVectorType compareType = BoundedRoslynHardwareFrontend.ScalarType(binary.LeftOperand.Type);
                string opcode = binary.OperatorKind switch
                {
                    BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals => "eq",
                    BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual when compareType.Signedness == HwSignedness.Signed => "lt_signed",
                    BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual => "lt_unsigned",
                    _ => throw new BoundedRoslynCandidateException("HWR0616", "Unsupported comparison.")
                };
                string result = Emit(opcode, [left, right], new HwBitVectorType(1), owner, op);
                return invertComparison ? Emit("not", [result], new HwBitVectorType(1), owner, op) : result;
            }
            case IBinaryOperation binary when !binary.IsLifted &&
                (!binary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedBooleanBitwise(binary) ||
                    RoslynScalarOperationFacts.IsSafeCheckedIntegralBitwise(binary) ||
                    RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary)) &&
                binary.OperatorMethod is null &&
                binary.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                    BinaryOperatorKind.Multiply or BinaryOperatorKind.And or
                    BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr or
                    BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr) &&
                (binary.OperatorKind is not (BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr) ||
                    RoslynScalarOperationFacts.IsPureShortCircuitBoolean(binary)):
            {
                HwBitVectorType type = BoundedRoslynHardwareFrontend.ScalarType(binary.Type);
                if (BoundedRoslynHardwareFrontend.ScalarType(binary.LeftOperand.Type) != type ||
                    BoundedRoslynHardwareFrontend.ScalarType(binary.RightOperand.Type) != type)
                    throw new BoundedRoslynCandidateException("HWR0611", "Binary type/promotion mismatch.");
                string left = Value(binary.LeftOperand, values, owner);
                string right = Value(binary.RightOperand, values, owner);
                string opcode = binary.OperatorKind switch
                {
                    BinaryOperatorKind.Add => "add",
                    BinaryOperatorKind.Subtract => "sub",
                    BinaryOperatorKind.Multiply => "mul",
                    BinaryOperatorKind.And => "and",
                    BinaryOperatorKind.Or => "or",
                    BinaryOperatorKind.ConditionalAnd => "and",
                    BinaryOperatorKind.ConditionalOr => "or",
                    _ => "xor"
                };
                return Emit(opcode, [left, right], type, owner, op);
            }
            case IInvocationOperation call when call.Instance is null &&
                call.TargetMethod.IsStatic && !call.TargetMethod.IsVirtual &&
                !call.TargetMethod.IsGenericMethod && !call.TargetMethod.IsExtern &&
                _compilations.ContainsKey(call.TargetMethod.ContainingAssembly.Identity.ToString()) &&
                call.Arguments.Length == call.TargetMethod.Parameters.Length:
            {
                IMethodSymbol target = ResolveSourceMethod(call.TargetMethod);
                Dictionary<ISymbol, string> args = new(SymbolEqualityComparer.Default);
                foreach (IArgumentOperation arg in call.Arguments)
                {
                    if (arg.ArgumentKind != ArgumentKind.Explicit || arg.Parameter is null ||
                        arg.Parameter.Ordinal >= target.Parameters.Length || args.ContainsKey(target.Parameters[arg.Parameter.Ordinal]))
                        throw new BoundedRoslynCandidateException("HWR0612", "Nonexplicit/ambiguous argument.");
                    args.Add(target.Parameters[arg.Parameter.Ordinal], Value(arg.Value, values, owner));
                }
                return Method(target, args);
            }
            case IFieldReferenceOperation field when field.Instance is null &&
                field.Field.IsConst && field.Field.IsStatic && field.Field.HasConstantValue &&
                field.Type is not null:
                return Constant(field.Field.ConstantValue, BoundedRoslynHardwareFrontend.ScalarType(field.Type), owner, op);
            default:
                throw new BoundedRoslynCandidateException("HWR0613",
                    "Unsupported scalar IOperation: " + op.Kind, op.Syntax.SyntaxTree.FilePath,
                    op.Syntax.SpanStart, op.Syntax.Span.Length);
        }
    }

    private string Constant(object? value, HwBitVectorType type, IMethodSymbol owner, IOperation op)
    {
        if (_nodes.Count >= _nodeBudget)
            throw new BoundedRoslynCandidateException("HWR0610", $"HWIR {_nodeBudget}-node budget exceeded.");
        BigInteger bits = value switch
        {
            byte v => v, sbyte v => v, short v => v, ushort v => v,
            int v => v, uint v => v, long v => v, ulong v => v,
            // C# char is one UTF-16 code unit. The scalar profile maps it to unsigned 16-bit;
            // do not normalize surrogate code units or reinterpret Unicode scalar values.
            char v => (ushort)v,
            bool v => v ? BigInteger.One : BigInteger.Zero,
            _ => throw new BoundedRoslynCandidateException("HWR0613", "Noninteger constant.")
        };
        BigInteger mask = (BigInteger.One << type.Width) - 1;
        bits &= mask;
        char[] chars = new char[type.Width];
        for (int i = type.Width - 1; i >= 0; i--)
        {
            chars[i] = (bits & BigInteger.One) == BigInteger.One ? '1' : '0';
            bits >>= 1;
        }
        string id = NextId();
        _nodes.Add(new HwConstantNode(id, type, new string(chars), Origin(owner, op)));
        return id;
    }

    private string Emit(string opcode, IReadOnlyList<string> operands, HwBitVectorType type,
        IMethodSymbol owner, IOperation operation)
    {
        if (_nodes.Count >= _nodeBudget)
            throw new BoundedRoslynCandidateException("HWR0610", $"HWIR {_nodeBudget}-node budget exceeded.");
        string id = NextId();
        _nodes.Add(new HwOperationNode(id, opcode, operands.ToArray(), type,
            HwOverflowMode.Wrap, HwFaultSemantics.None, Origin(owner, operation)));
        return id;
    }

    private string NextId() => "n" + (_serial++).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    private HwSourceOrigin Origin(IMethodSymbol owner, IOperation operation) =>
        MethodOrigin(source, owner, operation.Syntax.SyntaxTree,
            operation.Syntax.GetLocation().GetLineSpan().StartLinePosition, operation.Syntax.Span);

    internal static HwSourceOrigin MethodOrigin(HardwareBindingSource source, IMethodSymbol owner,
        SyntaxTree tree, Microsoft.CodeAnalysis.Text.LinePosition position, Microsoft.CodeAnalysis.Text.TextSpan span)
    {
        HardwareBindingSource identity = source with
        {
            Path = tree.FilePath,
            Assembly = owner.ContainingAssembly.Name,
            Type = owner.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                .Replace("global::", "", StringComparison.Ordinal),
            Member = owner.Name,
            ParameterTypes = owner.Parameters.Select(p =>
                RoslynHardwareSymbolFingerprint.CanonicalType(p.Type)).ToArray(),
            ReturnType = RoslynHardwareSymbolFingerprint.CanonicalType(owner.ReturnType)
        };
        string digest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
            owner, identity, RoslynHardwareSymbolFingerprint.ComputeSourceDigest(owner.Locations[0].SourceTree!));
        HwSourceRole role = identity.Path == source.Path && identity.Type == source.Type &&
            identity.Member == source.Member && digest == source.SymbolDigest
            ? HwSourceRole.Primary : HwSourceRole.DependencyBody;
        return BoundedRoslynHardwareFrontend.SourceOrigin(identity, owner, digest,
            position, role, span.Start, span.Length);
    }

    private IMethodSymbol ResolveSourceMethod(IMethodSymbol referenced)
    {
        string assemblyIdentity = referenced.ContainingAssembly.Identity.ToString();
        if (!_compilations.TryGetValue(assemblyIdentity, out CSharpCompilation? ownerCompilation))
            throw new BoundedRoslynCandidateException("HWR0618", "Called method assembly is absent from pinned project graph: " + assemblyIdentity);
        if (SymbolEqualityComparer.Default.Equals(referenced.ContainingAssembly, ownerCompilation.Assembly) &&
            referenced.DeclaringSyntaxReferences.Length == 1)
            return referenced.OriginalDefinition;
        string? declarationId = DocumentationCommentId.CreateDeclarationId(referenced.OriginalDefinition);
        IMethodSymbol[] matches = declarationId is null ? [] :
            DocumentationCommentId.GetSymbolsForDeclarationId(declarationId, ownerCompilation)
                .OfType<IMethodSymbol>().Where(candidate => candidate.ContainingAssembly.Identity.ToString() == assemblyIdentity &&
                    candidate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ==
                    referenced.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
                .Select(candidate => candidate.OriginalDefinition)
                .Distinct<IMethodSymbol>(SymbolEqualityComparer.Default).ToArray();
        return matches.Length == 1 ? matches[0] : throw new BoundedRoslynCandidateException("HWR0618",
            "Call did not resolve to one pinned project source method: " + referenced.ToDisplayString());
    }
}
