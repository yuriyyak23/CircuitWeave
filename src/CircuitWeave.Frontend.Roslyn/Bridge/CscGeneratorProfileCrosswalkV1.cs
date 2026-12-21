using System.Collections.Immutable;
using System.Text.Json;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Strictly projects compiler/parse settings relevant to GeneratorDriver from one audited Csc
/// argv. It refuses contradictory or unknown semantic flags. Output options and path identity
/// maps are inventoried separately and are not represented as GeneratorDriver equivalence.
/// </summary>
public static class CscGeneratorProfileCrosswalkV1
{
    public const string Schema = "circuitweave.csc-generator-profile-crosswalk/v1";

    public sealed record Profile(string Schema, string AssemblyName, string OutputKind,
        string OptimizationLevel, bool Deterministic, bool AllowUnsafe, string LanguageVersion,
        string DocumentationMode, string SourceKind, string SourceEncoding, string NullableMode,
        bool CheckOverflow, string[] Defines, string[] Features);
    public sealed record Result(string Schema, string Status, Profile? Profile,
        string[] GeneratorRelevantUnmodeledOptions, string[] PathMapOptions, string[] EmitterOnlyOptions,
        string[] Diagnostics);

    public static Result Derive(CscCandidateInputResolverV1.Result candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Schema != CscCandidateInputResolverV1.Schema || candidate.Status != "CandidateOnly" ||
            candidate.ProjectRole != "primary" || candidate.Execution != "NotEstablished" ||
            candidate.Provenance != "NotEstablished" || candidate.Admission != "NotAdmitted")
            throw new InvalidDataException("Only an audited primary CandidateOnly Csc profile can be crosswalked.");

        string[] options = candidate.CommandTokens.Where(token => token.Kind == "option")
            .OrderBy(token => token.Ordinal).Select(token => token.Token).ToArray();
        string? Option(string prefix) => options.LastOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..];
        bool Has(string value) => options.Any(x => x.Equals(value, StringComparison.OrdinalIgnoreCase));
        ImmutableArray<string>.Builder diagnostics = ImmutableArray.CreateBuilder<string>();
        ImmutableArray<string>.Builder relevant = ImmutableArray.CreateBuilder<string>();
        ImmutableArray<string>.Builder pathMaps = ImmutableArray.CreateBuilder<string>();
        ImmutableArray<string>.Builder emitter = ImmutableArray.CreateBuilder<string>();

        string? target = Option("/target:");
        string? output = Option("/out:");
        if (!string.Equals(target, "library", StringComparison.OrdinalIgnoreCase))
            diagnostics.Add("TargetKindNotLibraryOrMissing");
        string? assemblyName = output is null ? null : Path.GetFileNameWithoutExtension(output.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(assemblyName) || assemblyName.Length > 128 ||
            assemblyName.IndexOfAny(['/', '\\', ':', '\r', '\n', '\0']) >= 0)
            diagnostics.Add("AssemblyNameNotDerivableFromOutOption");

        string? lang = Option("/langversion:");
        if (lang != "15.0") diagnostics.Add("LanguageVersionNotSupportedOrMissing");
        string? nullable = Option("/nullable:");
        if (nullable is not ("enable" or "disable")) diagnostics.Add("NullableModeNotSupportedOrMissing");
        string? define = Option("/define:");
        string[] defines = define is null || define.Length == 0 ? [] : define.Split(';').Order(StringComparer.Ordinal).ToArray();
        if (defines.Length > 128 || defines.Any(x => x.Length is < 1 or > 64 ||
            !(char.IsAsciiLetter(x[0]) || x[0] == '_') ||
            x.Skip(1).Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) ||
            defines.Distinct(StringComparer.Ordinal).Count() != defines.Length)
            diagnostics.Add("DefineSymbolsInvalidOrDuplicated");

        string? featureOption = Option("/features:");
        string[] features = featureOption is null || featureOption.Length == 0 ? [] : featureOption.Split(',').Order(StringComparer.Ordinal).ToArray();
        string[] featureKeys = features.Select(feature =>
        {
            int separator = feature.IndexOf('=');
            return separator > 0 ? feature[..separator] : "\0invalid";
        }).ToArray();
        if (features.Any(feature =>
            {
                int separator = feature.IndexOf('=');
                return separator <= 0 || separator == feature.Length - 1 ||
                    feature[..separator].Any(char.IsWhiteSpace) || feature[..separator].Any(char.IsControl);
            }) || featureKeys.Distinct(StringComparer.Ordinal).Count() != features.Length)
            diagnostics.Add("FeatureOptionsInvalidOrDuplicated");

        string? optimization = Has("/optimize+") ? "release" : Has("/optimize-") ? "debug" : null;
        if (optimization != "release") diagnostics.Add("OptimizationNotSupportedOrMissing");
        bool deterministic = Has("/deterministic+");
        bool allowUnsafe = Has("/unsafe+");
        bool checkOverflow = Has("/checked+");
        if (!deterministic) diagnostics.Add("DeterminismNotEnabled");
        if (allowUnsafe) diagnostics.Add("UnsafeCompilationNotSupported");
        if (checkOverflow) diagnostics.Add("CheckedCompilationNotSupported");

        foreach (string option in options)
        {
            string lower = option.ToLowerInvariant();
            if (lower.StartsWith("/platform:", StringComparison.Ordinal) || lower.StartsWith("/moduleassemblyname:", StringComparison.Ordinal) ||
                lower.StartsWith("/main:", StringComparison.Ordinal))
                relevant.Add(option);
            else if (lower.StartsWith("/langversion:", StringComparison.Ordinal) || lower.StartsWith("/define:", StringComparison.Ordinal) ||
                lower.StartsWith("/nullable:", StringComparison.Ordinal) || lower.StartsWith("/target:", StringComparison.Ordinal) ||
                lower.StartsWith("/out:", StringComparison.Ordinal) || lower.StartsWith("/features:", StringComparison.Ordinal) || lower is "/unsafe-" or "/unsafe+" or "/checked-" or
                    "/checked+" or "/deterministic+" or "/deterministic-" or "/optimize+" or "/optimize-")
                continue;
            else if (lower.StartsWith("/refout:", StringComparison.Ordinal) ||
                lower.StartsWith("/debug", StringComparison.Ordinal) || lower.StartsWith("/filealign:", StringComparison.Ordinal) ||
                lower.StartsWith("/generatedfilesout:", StringComparison.Ordinal) || lower.StartsWith("/warn", StringComparison.Ordinal) ||
                lower.StartsWith("/nowarn:", StringComparison.Ordinal) || lower.StartsWith("/errorreport:", StringComparison.Ordinal) ||
                lower is "/utf8output" or "/fullpaths" or "/nostdlib+" or "/highentropyva+")
                emitter.Add(option);
            else if (lower.StartsWith("/pathmap:", StringComparison.Ordinal))
            {
                if (!ValidPathMap(option[9..])) diagnostics.Add("PathMapMalformedOrUnsafe");
                else pathMaps.Add(option);
            }
            else
                relevant.Add(option);
        }

        if (relevant.Count > 0) diagnostics.Add("GeneratorRelevantOptionsNotModeled");
        Profile? profile = diagnostics.Count == 0
            ? new Profile("circuitweave.roslyn-generator-profile/v3", assemblyName!, "dynamically-linked-library",
                optimization!, deterministic, allowUnsafe, lang!, "parse", "regular", "utf-8",
                nullable!, checkOverflow, defines, features)
            : null;
        return new(Schema, profile is null ? "RefusedIncompleteProfile" : "CandidateProfileDerived",
            profile, relevant.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            pathMaps.ToArray(),
            emitter.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), diagnostics.ToArray());
    }

    private static bool ValidPathMap(string value)
    {
        string[] entries = value.Split(';', StringSplitOptions.None);
        if (entries.Length is < 1 or > 64) return false;
        HashSet<string> prefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string entry in entries)
        {
            int equals = entry.IndexOf('=');
            if (equals <= 0 || equals == entry.Length - 1) return false;
            string from = entry[..equals];
            string to = entry[(equals + 1)..];
            if (from.Length > 4096 || to.Length > 4096 ||
                from.IndexOfAny(['\0', '\r', '\n', ';']) >= 0 ||
                to.IndexOfAny(['\0', '\r', '\n', ';']) >= 0 ||
                !Path.IsPathFullyQualified(from)) return false;
            string canonical;
            try { canonical = Path.GetFullPath(from).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return false; }
            if (!prefixes.Add(canonical)) return false;
        }
        return true;
    }

    public static byte[] Serialize(Profile profile) => JsonSerializer.SerializeToUtf8Bytes(profile);
}
