namespace CircuitWeave.Cli;

public sealed record CSharpHlsNuGetBuildAssetPinV1(
    string PackageId,
    string PackageVersion,
    string ArchiveSha256,
    string ArchiveSha512,
    string PropsSha256,
    string TargetsSha256);

public sealed record CSharpHlsNuGetBuildPropertyV1(string Name, string Value);

/// <summary>
/// Attests the exact no-added-input profile for the pinned Microsoft.CodeAnalysis.Analyzers
/// buildTransitive targets. Any target-selected config, resource or unmodeled property value
/// remains unsupported and must be refused during capture.
/// </summary>
public sealed record CSharpHlsNuGetBuildEffectProfileV1(
    string Schema,
    string ProfileId,
    IReadOnlyList<CSharpHlsNuGetBuildAssetPinV1> Packages,
    IReadOnlyList<CSharpHlsNuGetBuildPropertyV1> RuleVersionProperties,
    string TreatWarningsAsErrors,
    string SkipGlobalAnalyzerConfigForPackage,
    string SkipAddAllResxFilesAsAdditionalFiles,
    int EmbeddedResourceCount,
    string Status,
    IReadOnlyList<string> AddedAnalyzerConfigPaths,
    IReadOnlyList<string> AddedAdditionalFilePaths);

public static class CSharpHlsNuGetBuildEffectProfileCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-nuget-build-effects/v1";
    public const string ProfileId = "microsoft-codeanalysis-analyzers-no-added-inputs-v1";
    public const string Status = "NoAdditionalInputs";

    public static readonly string[] RuleVersionPropertyNames =
    [
        "MicrosoftCodeAnalysisAnalyzersRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersCorrectnessRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersLibraryRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCompatibilityRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCorrectnessRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDesignRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDocumentationRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisLocalizationRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisPerformanceRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisReleaseTrackingRulesVersion"
    ];

    private static readonly IReadOnlyDictionary<string, (string ArchiveSha256, string ArchiveSha512,
        string PropsSha256, string TargetsSha256)> KnownPackages = new Dictionary<string,
        (string ArchiveSha256, string ArchiveSha512, string PropsSha256, string TargetsSha256)>(StringComparer.Ordinal)
    {
        ["5.9.0"] = (
            "3a1ff7ec1de65781d47c9c60742f7163a4e9ce9c09c701cd8202ded9a20d4995",
            "ktyaB3RA4bupvge2hEB02C8aezUvLXT/JXC5Mn4O7iFGRsp4d2+em4Vt/l+rl1GGB018oZZ3uv9xJjNXqzRFwQ==",
            "d25190a84a35458f89cf84cec195300b240062949de184bcee55fb17991b4f23",
            "235e78ad1fc681ae0d8fe9da3e748a66339914c7be31a6aa39e86e51d22747ba"),
        ["5.9.0-1.26328.17"] = (
            "a7ef4c9b2cf403bf54e4b52eb8fb89e946a286894f148ecbe7515d81c7b0f612",
            "i6S7Z6J2u5NSiyrjyeCyFB8QiJykwMMbtf8wupHIsVkybOW48Rc7XZO7jDXl8FhyKcW0PkD9k4CCXW6Q2WUW8w==",
            "d25190a84a35458f89cf84cec195300b240062949de184bcee55fb17991b4f23",
            "235e78ad1fc681ae0d8fe9da3e748a66339914c7be31a6aa39e86e51d22747ba")
    };

    public static CSharpHlsNuGetBuildAssetPinV1 Pin(string packageVersion)
    {
        if (!KnownPackages.TryGetValue(packageVersion, out (string ArchiveSha256, string ArchiveSha512, string PropsSha256, string TargetsSha256) known))
            throw new InvalidDataException("Microsoft.CodeAnalysis.Analyzers build assets are outside the exact pinned no-added-input profile: " + packageVersion);
        return new("Microsoft.CodeAnalysis.Analyzers", packageVersion, known.ArchiveSha256,
            known.ArchiveSha512, known.PropsSha256, known.TargetsSha256);
    }

    public static void Validate(CSharpHlsNuGetBuildEffectProfileV1 profile)
    {
        if (profile is null || profile.Schema != Schema || profile.ProfileId != ProfileId ||
            profile.Status != Status || profile.Packages is null || profile.Packages.Count != 1 ||
            profile.Packages.Any(package => package is null ||
                package.PackageId != "Microsoft.CodeAnalysis.Analyzers" ||
                !KnownPackages.TryGetValue(package.PackageVersion, out (string ArchiveSha256, string ArchiveSha512, string PropsSha256, string TargetsSha256) known) ||
                package.ArchiveSha256 != known.ArchiveSha256 || package.ArchiveSha512 != known.ArchiveSha512 ||
                package.PropsSha256 != known.PropsSha256 || package.TargetsSha256 != known.TargetsSha256) ||
            profile.Packages.Select(package => package.PackageVersion).Distinct(StringComparer.Ordinal).Count() != profile.Packages.Count ||
            profile.RuleVersionProperties is null || profile.RuleVersionProperties.Count != RuleVersionPropertyNames.Length ||
            !profile.RuleVersionProperties.Select(property => property?.Name).SequenceEqual(RuleVersionPropertyNames, StringComparer.Ordinal) ||
            profile.RuleVersionProperties.Any(property => property is null || property.Value.Length != 0) ||
            profile.TreatWarningsAsErrors != "false" || profile.SkipGlobalAnalyzerConfigForPackage.Length != 0 ||
            profile.SkipAddAllResxFilesAsAdditionalFiles.Length != 0 || profile.EmbeddedResourceCount != 0 ||
            profile.AddedAnalyzerConfigPaths is null || profile.AddedAnalyzerConfigPaths.Count != 0 ||
            profile.AddedAdditionalFilePaths is null || profile.AddedAdditionalFilePaths.Count != 0)
            throw new InvalidDataException("NuGet build-effect profile does not prove the exact pinned no-added-input case.");
    }
}
