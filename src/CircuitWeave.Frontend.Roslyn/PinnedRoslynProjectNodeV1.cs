using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using CircuitWeave.Contracts;

namespace CircuitWeave.Frontend.Roslyn;

public sealed record PinnedRoslynProjectFileV1(string Path, byte[] Bytes, string Sha256);
public sealed record PinnedRoslynGeneratedSourceV1(string Path, string HintName,
    string GeneratorTypeIdentity, string AnalyzerPath, string AnalyzerSha256, string Sha256,
    string InputSnapshotSha256, string SandboxRequestSha256, string Evidence, string Execution);
public sealed record PinnedRoslynGeneratorObservationV1(string InputSnapshotSha256,
    string SandboxRequestSha256, int GeneratedSourceCount, string Evidence, string Execution);
public sealed record PinnedRoslynProjectGraphCompilationV1(CSharpCompilation Root,
    IReadOnlyList<RoslynProjectCompilationNode> Nodes);

/// <summary>Exact source/compiler inputs for one distinct project assembly in a project-reference graph.</summary>
public sealed class PinnedRoslynProjectNodeV1
{
    public PinnedRoslynProjectNodeV1(string projectId, string assemblyName,
        IReadOnlyList<PinnedRoslynProjectFileV1> sources,
        IReadOnlyList<PinnedRoslynProjectFileV1> metadataReferences,
        IEnumerable<string>? defines = null,
        IReadOnlyList<PinnedRoslynProjectNodeV1>? projectReferences = null,
        string? projectSha256 = null, string targetFramework = "unspecified",
        string configuration = "ExplicitFilesOnly",
        IReadOnlyList<PinnedRoslynGeneratedSourceV1>? generatedSources = null,
        string? generatorInputsSha256 = null, string compileItemMode = "SdkDefaults",
        PinnedRoslynGeneratorObservationV1? generatorObservation = null,
        string nullableMode = "disable", string implicitUsingsMode = "disable",
        string? languageVersion = null, string? outputType = null,
        IReadOnlyList<string>? globalPropertiesToRemove = null,
        CSharpHlsFrameworkReferenceProfileV1? frameworkReferenceProfile = null,
        IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? globalPropertiesToAdd = null)
    {
        ProjectId = projectId;
        AssemblyName = assemblyName;
        Defines = Array.AsReadOnly((defines ?? []).Order(StringComparer.Ordinal).ToArray());
        FrozenSources = Freeze(sources, source: true);
        FrozenMetadataReferences = Freeze(metadataReferences, source: false);
        ProjectReferences = Array.AsReadOnly((projectReferences ?? []).ToArray());
        GeneratedSources = Array.AsReadOnly(ValidateGeneratedSources(generatedSources ?? [], FrozenSources));
        GeneratorInputsSha256 = generatorInputsSha256?.ToLowerInvariant();
        GeneratorObservation = ValidateObservation(generatorObservation, GeneratedSources, GeneratorInputsSha256);
        ProjectSha256 = projectSha256?.ToLowerInvariant();
        TargetFramework = targetFramework;
        Configuration = configuration;
        CompileItemMode = compileItemMode;
        NullableMode = nullableMode;
        ImplicitUsingsMode = implicitUsingsMode;
        LanguageVersion = languageVersion;
        OutputType = outputType;
        GlobalPropertiesToRemove = globalPropertiesToRemove is null ? null : Array.AsReadOnly(globalPropertiesToRemove.ToArray());
        FrameworkReferenceProfile = frameworkReferenceProfile;
        GlobalPropertiesToAdd = globalPropertiesToAdd is null ? null : Array.AsReadOnly(globalPropertiesToAdd.ToArray());
        if (!SafeId(ProjectId) || string.IsNullOrWhiteSpace(AssemblyName) || AssemblyName.Length > 128 ||
            FrozenSources.Count is < 1 or > 2048 || FrozenMetadataReferences.Count is < 1 or > 2048 ||
            FrozenSources.Sum(f => (long)f.Bytes.Length) > 16 * 1024 * 1024 ||
            FrozenMetadataReferences.Sum(f => (long)f.Bytes.Length) > 128 * 1024 * 1024 ||
            ProjectReferences.Count > 64 || Defines.Count > 32 ||
            (ProjectSha256 is not null && !IsDigest(ProjectSha256)) ||
            (GeneratorInputsSha256 is not null && !IsDigest(GeneratorInputsSha256)) ||
            TargetFramework is not ("unspecified" or "net10.0" or "net11.0" or "netstandard2.0") ||
            CompileItemMode is not ("ExplicitIncludes" or "SdkDefaults") ||
            NullableMode is not ("disable" or "enable") ||
            ImplicitUsingsMode is not ("disable" or "enable") ||
            LanguageVersion is not (null or "13.0" or "15.0") ||
            OutputType is not (null or "Library" or "Exe") ||
            (GlobalPropertiesToRemove is not null &&
             (GlobalPropertiesToRemove.Count > 32 ||
              !GlobalPropertiesToRemove.SequenceEqual(GlobalPropertiesToRemove.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
              GlobalPropertiesToRemove.Distinct(StringComparer.OrdinalIgnoreCase).Count() != GlobalPropertiesToRemove.Count ||
              GlobalPropertiesToRemove.Any(value => !IsMsBuildPropertyIdentifier(value)))) ||
            (GlobalPropertiesToAdd is not null &&
             !CSharpHlsProjectGlobalPropertyContractV1.IsValid(GlobalPropertiesToAdd)) ||
            (TargetFramework == "netstandard2.0") != (FrameworkReferenceProfile is not null) ||
            Configuration is not ("ExplicitFilesOnly" or "Debug" or "Release") ||
            (TargetFramework != "unspecified" && (ProjectSha256 is null || Configuration == "ExplicitFilesOnly")) ||
            Defines.Any(d => !SyntaxFacts.IsValidIdentifier(d)) || Defines.Distinct(StringComparer.Ordinal).Count() != Defines.Count ||
            FrozenSources.Concat(FrozenMetadataReferences).Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() !=
                FrozenSources.Count + FrozenMetadataReferences.Count)
            throw new ArgumentException("Project graph node violates identity, input count or byte bounds.");
    }

    public string ProjectId { get; }
    public string AssemblyName { get; }
    public IReadOnlyList<string> Defines { get; }
    internal IReadOnlyList<PinnedRoslynProjectFileV1> FrozenSources { get; }
    internal IReadOnlyList<PinnedRoslynProjectFileV1> FrozenMetadataReferences { get; }
    public IReadOnlyList<PinnedRoslynProjectFileV1> Sources => CopyFiles(FrozenSources);
    public IReadOnlyList<PinnedRoslynProjectFileV1> MetadataReferences => CopyFiles(FrozenMetadataReferences);

    private static PinnedRoslynProjectFileV1[] CopyFiles(IReadOnlyList<PinnedRoslynProjectFileV1> files) =>
        files.Select(f => f with { Bytes = (byte[])f.Bytes.Clone() }).ToArray();
    public IReadOnlyList<PinnedRoslynProjectNodeV1> ProjectReferences { get; }
    public IReadOnlyList<PinnedRoslynGeneratedSourceV1> GeneratedSources { get; }
    public string? GeneratorInputsSha256 { get; }
    public string? ProjectSha256 { get; }
    public string TargetFramework { get; }
    public string Configuration { get; }
    public string CompileItemMode { get; }
    public string NullableMode { get; }
    public string ImplicitUsingsMode { get; }
    public string? LanguageVersion { get; }
    public string? OutputType { get; }
    public IReadOnlyList<string>? GlobalPropertiesToRemove { get; }
    public CSharpHlsFrameworkReferenceProfileV1? FrameworkReferenceProfile { get; }
    public IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? GlobalPropertiesToAdd { get; }

    private static bool IsMsBuildPropertyIdentifier(string? value) =>
        value is { Length: > 0 and <= 128 } &&
        (IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(character => IsAsciiLetter(character) || character is >= '0' and <= '9' || character == '_');

    private static bool IsAsciiLetter(char value) => value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
    public PinnedRoslynGeneratorObservationV1? GeneratorObservation { get; }

    public static PinnedRoslynGeneratorObservationV1? ValidateObservation(
        PinnedRoslynGeneratorObservationV1? observation,
        IReadOnlyList<PinnedRoslynGeneratedSourceV1> generatedSources, string? generatorInputsSha256)
    {
        if (observation is null) return null;
        if (generatorInputsSha256 is null || !IsDigest(observation.InputSnapshotSha256) ||
            !IsDigest(observation.SandboxRequestSha256) || observation.GeneratedSourceCount != generatedSources.Count ||
            observation.GeneratedSourceCount != 0 || observation.Evidence != "StructuralOnly" ||
            observation.Execution != "NotEstablished")
            throw new ArgumentException("Zero-output generator observation must bind its compiler inputs, request and evidence state.");
        return observation with
        {
            InputSnapshotSha256 = observation.InputSnapshotSha256.ToLowerInvariant(),
            SandboxRequestSha256 = observation.SandboxRequestSha256.ToLowerInvariant()
        };
    }

    private static PinnedRoslynProjectFileV1[] Freeze(IReadOnlyList<PinnedRoslynProjectFileV1> files, bool source)
    {
        ArgumentNullException.ThrowIfNull(files);
        return files.Select(file =>
        {
            if (file is null || !SafePath(file.Path) || file.Bytes is null || file.Bytes.Length is < 1 ||
                file.Bytes.Length > (source ? 4 : 32) * 1024 * 1024)
                throw new ArgumentException("Project graph file path, size or SHA pin is invalid.");
            byte[] bytes = (byte[])file.Bytes.Clone();
            if (!Digest(file.Sha256, bytes))
                throw new ArgumentException("Frozen project file does not match its SHA-256 pin.");
            if (source) _ = PinnedRoslynCandidateInputs.DecodeUtf8Source(bytes);
            return new PinnedRoslynProjectFileV1(file.Path, bytes, file.Sha256.ToLowerInvariant());
        }).ToArray();
    }

    internal static PinnedRoslynGeneratedSourceV1[] ValidateGeneratedSources(
        IReadOnlyList<PinnedRoslynGeneratedSourceV1> generatedSources,
        IReadOnlyList<PinnedRoslynProjectFileV1> sources)
    {
        if (generatedSources.Count > 2048) throw new ArgumentException("Generated source count exceeds its cap.");
        Dictionary<string, string> sourceHashes = sources.ToDictionary(file => file.Path, file => file.Sha256,
            StringComparer.OrdinalIgnoreCase);
        string? previous = null;
        foreach (PinnedRoslynGeneratedSourceV1 generated in generatedSources)
        {
            if (generated is null || !SafePath(generated.Path) ||
                !generated.Path.StartsWith("generated/", StringComparison.Ordinal) ||
                generated.HintName.Length is < 1 or > 1024 || generated.HintName.Any(char.IsControl) ||
                generated.GeneratorTypeIdentity.Length is < 1 or > 1024 || generated.GeneratorTypeIdentity.Any(char.IsControl) ||
                !SafePath(generated.AnalyzerPath) || !IsDigest(generated.AnalyzerSha256) || !IsDigest(generated.Sha256) ||
                !IsDigest(generated.InputSnapshotSha256) || !IsDigest(generated.SandboxRequestSha256) ||
                generated.Evidence != "StructuralOnly" || generated.Execution != "NotEstablished" ||
                !sourceHashes.TryGetValue(generated.Path, out string? sourceSha) || sourceSha != generated.Sha256 ||
                (previous is not null && StringComparer.Ordinal.Compare(previous, generated.Path) >= 0))
                throw new ArgumentException("Generated source lineage must be sorted and bind a captured source path and SHA.");
            previous = generated.Path;
        }
        return generatedSources.ToArray();
    }

    private static bool SafePath(string path) => !string.IsNullOrWhiteSpace(path) && path.Length <= 4096 &&
        path.IsNormalized(NormalizationForm.FormC) && !path.StartsWith('/') && !path.Contains('\\') &&
        !path.Contains(':') && path.Split('/').All(part => part is not ("" or "." or ".."));
    private static bool SafeId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 128 &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static bool IsDigest(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static bool Digest(string expected, byte[] bytes) => expected is { Length: 64 } &&
        expected.All(Uri.IsHexDigit) && Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected, StringComparison.OrdinalIgnoreCase);
}
