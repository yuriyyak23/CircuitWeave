using System.Text.Json.Serialization;

namespace CircuitWeave.RoslynSandbox.Linux;

internal sealed record SandboxWireManifest(
    string Schema,
    string RequestDigest,
    string Profile,
    string ProfileSha256,
    SandboxWireInput[] Sources,
    SandboxWireInput[] References,
    SandboxWireInput[] Analyzers,
    SandboxWireInput[] AnalyzerDependencies,
    SandboxWireInput[] AdditionalFiles,
    SandboxWireInput[] AnalyzerConfigs,
    SandboxWireInput[] EmbeddedFiles,
    long MaxGeneratedSourceBytes,
    int MaxGeneratedSourceCount);

internal sealed record SandboxWireInput(string Path, string Sha256, string VirtualPath);

internal sealed record SandboxGeneratorProfile(
    string Schema,
    string AssemblyName,
    string OutputKind,
    string OptimizationLevel,
    bool Deterministic,
    bool AllowUnsafe,
    string LanguageVersion,
    string DocumentationMode,
    string SourceKind,
    string SourceEncoding,
    string NullableMode,
    bool CheckOverflow,
    string[] Defines,
    string[] Features);

internal sealed record SandboxWireGenerated(string HintName, string ContentBase64, string Sha256,
    string GeneratorTypeIdentity, string AnalyzerPath, string AnalyzerSha256);

internal sealed record SandboxWireOutput(
    string Schema,
    string RequestDigest,
    string RoslynPinSha256,
    SandboxWireGenerated[] GeneratedSources);

internal static class SandboxWireSchemas
{
    public const string Manifest = "circuitweave.roslyn-generator-worker-input/v4";
    public const string Profile = "circuitweave.roslyn-generator-profile/v3";
    public const string Output = "circuitweave.roslyn-generator-worker-output/v4";
    public const string OutputPrefix = "CW-ROSLYN-GENERATED:";
}
