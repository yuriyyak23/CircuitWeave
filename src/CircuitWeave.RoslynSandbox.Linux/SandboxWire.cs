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
    SandboxWireInput[] AdditionalFiles,
    long MaxGeneratedSourceBytes,
    int MaxGeneratedSourceCount);

internal sealed record SandboxWireInput(string Path, string Sha256);

internal sealed record SandboxGeneratorProfile(
    string Schema,
    string LanguageVersion,
    string NullableMode,
    bool CheckOverflow,
    string[] Defines);

internal sealed record SandboxWireGenerated(string HintName, string ContentBase64, string Sha256);

internal sealed record SandboxWireOutput(
    string Schema,
    string RequestDigest,
    string RoslynPinSha256,
    SandboxWireGenerated[] GeneratedSources);

internal static class SandboxWireSchemas
{
    public const string Manifest = "circuitweave.roslyn-generator-worker-input/v1";
    public const string Profile = "circuitweave.roslyn-generator-profile/v1";
    public const string Output = "circuitweave.roslyn-generator-worker-output/v1";
    public const string OutputPrefix = "CW-ROSLYN-GENERATED:";
}
