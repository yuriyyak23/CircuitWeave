using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Classifies the complete ordered Csc argv needed to describe a future emit replay.
/// This is an audit/mapping result only: it never invokes a compiler or grants authority.
/// </summary>
public static class CscReemitProfileAuditV1
{
    public const string Schema = "circuitweave.csc-reemit-profile-audit/v1";

    public sealed record Option(int Ordinal, string RawToken, string Name, string Value, string Category);
    public sealed record Input(int TokenOrdinal, int CoreRowOrdinal, string Role,
        string LogicalPath, long ByteCount, string Sha256);
    public sealed record Profile(string Schema, string Status, string CommandNodeId,
        string CoreIndexSha256, string CoreClosureSha256, string CscClosureProfileSha256,
        ImmutableArray<Option> OrderedOptions, ImmutableArray<Input> OrderedInputs,
        string Execution, string IndependentReplay, bool CompositionAuthorized,
        string Admission, string Scope);
    public enum AuditStatus { CandidateOnly, Refused }
    public sealed record Diagnostic(string Code);
    public sealed record Result(AuditStatus Status, Profile? Profile, ImmutableArray<Diagnostic> Diagnostics);

    private static readonly HashSet<string> ExactFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "/optimize+", "/optimize-", "/deterministic+", "/deterministic-",
        "/unsafe+", "/unsafe-", "/checked+", "/checked-", "/utf8output",
        "/fullpaths", "/nostdlib+", "/highentropyva+", "/warnaserror-"
    };

    // These are the only path/value switches currently modeled. Other Csc switches
    // (including resource, signing, metadata, subsystem, and native output modes) fail closed.
    private static readonly string[] ValueOptions =
    [
        "/out:", "/refout:", "/generatedfilesout:", "/target:", "/langversion:",
        "/nullable:", "/define:", "/features:", "/debug:", "/pathmap:",
        "/filealign:", "/nowarn:", "/errorreport:", "/warn:", "/warnaserror+:",
        "/reference:", "/r:", "/analyzer:", "/analyzerconfig:", "/additionalfile:",
        "/embed:", "/sourcelink:", "/appconfig:"
    ];

    private static readonly HashSet<string> Singletons = new(StringComparer.OrdinalIgnoreCase)
    {
        "/out", "/refout", "/generatedfilesout", "/target", "/langversion", "/nullable",
        "/define", "/features", "/pathmap", "/filealign", "/errorreport", "/warn", "/debug",
        "/sourcelink", "/appconfig"
    };

    public static Result Audit(CscCandidateInputResolverV1.Result candidate,
        CscGeneratorProfileCrosswalkV1.Result generatorCrosswalk)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(generatorCrosswalk);
        ImmutableArray<string>.Builder errors = ImmutableArray.CreateBuilder<string>();
        if (candidate.Schema != CscCandidateInputResolverV1.Schema || candidate.Status != "CandidateOnly" ||
            candidate.ProjectRole != "primary" || candidate.Execution != "NotEstablished" ||
            candidate.Provenance != "NotEstablished" || candidate.Admission != "NotAdmitted")
            errors.Add("CandidateNotPinnedPrimaryCandidateOnly");
        if (generatorCrosswalk.Schema != CscGeneratorProfileCrosswalkV1.Schema ||
            generatorCrosswalk.Status != "CandidateProfileDerived" || generatorCrosswalk.Profile is null ||
            generatorCrosswalk.GeneratorRelevantUnmodeledOptions.Length != 0)
            errors.Add("GeneratorCrosswalkIncomplete");
        if (!IsSha(candidate.CoreIndexSha256) || !IsSha(candidate.CoreClosureSha256) ||
            !IsSha(candidate.CscClosureProfileSha256) || string.IsNullOrWhiteSpace(candidate.CommandNodeId))
            errors.Add("CandidatePinsOrIdentityInvalid");

        ImmutableArray<Option>.Builder options = ImmutableArray.CreateBuilder<Option>();
        HashSet<string> emitterOptionTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ImmutableArray<string>.Builder pathMapOptionTokens = ImmutableArray.CreateBuilder<string>();
        Dictionary<string, string> seenSingletons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        ImmutableArray<Input>.Builder inputs = ImmutableArray.CreateBuilder<Input>();
        HashSet<int> inputOrdinals = new HashSet<int>();
        int expectedOrdinal = 0;
        foreach (CscCandidateInputResolverV1.CommandToken? token in candidate.CommandTokens.OrderBy(x => x.Ordinal))
        {
            if (token.Ordinal != expectedOrdinal++) errors.Add("CommandTokenOrderingInvalid");
            if (token.Kind == "option")
            {
                if (!TryClassify(token.Token, out string name, out string value, out string category))
                {
                    errors.Add("UnknownOrUnmodeledOption:" + token.Ordinal);
                    continue;
                }
                if (category is "reference" or "analyzer" or "analyzer-config" or "additional" or "embedded" or "source-link" or "app-config")
                {
                    errors.Add("FileOperandNotBoundAsInputRow:" + token.Ordinal);
                    continue;
                }
                if (Singletons.Contains(name) && seenSingletons.TryGetValue(name, out string? prior))
                {
                    // The actual captured command uses /debug- followed by /debug:portable;
                    // preserve that ordered pair, while refusing repeated or contradictory values.
                    bool supportedDebugPair = name == "/debug" && prior == "none" && value == "portable";
                    if (!supportedDebugPair) errors.Add("DuplicateOption:" + name);
                    else seenSingletons[name] = "debug-pair-consumed";
                }
                else if (Singletons.Contains(name)) seenSingletons.Add(name, value);
                if (name is "/out" or "/refout" or "/generatedfilesout" && !SafeOutputPath(value))
                    errors.Add("OutputPathUnsafe:" + name);
                if (name == "/pathmap")
                {
                    if (!SafePathMap(value)) errors.Add("PathMapMalformed");
                    else pathMapOptionTokens.Add(token.Token);
                }
                options.Add(new(token.Ordinal, token.Token, name, value, category));
                if (IsEmitterOnly(token.Token)) emitterOptionTokens.Add(token.Token);
                continue;
            }
            if (token.CoreRowOrdinal is not int row || token.Kind is not
                ("source" or "reference" or "analyzer" or "analyzer-config" or "additional" or "embedded" or "source-link" or "app-config"))
            {
                errors.Add("UnexpectedNonOptionToken:" + token.Ordinal);
                continue;
            }
            CscCandidateInputResolverV1.ResolvedInput? resolved = candidate.Inputs.SingleOrDefault(x => x.TokenOrdinal == token.Ordinal && x.CoreRowOrdinal == row);
            if (resolved is null || resolved.TokenKind != token.Kind || resolved.Token != token.Token ||
                resolved.ByteCount < 0 || !IsSha(resolved.Sha256) || resolved.Bytes.Length != resolved.ByteCount ||
                !Convert.ToHexStringLower(SHA256.HashData(resolved.Bytes.AsSpan())).Equals(resolved.Sha256, StringComparison.OrdinalIgnoreCase) ||
                !SafeLogicalPath(resolved.LogicalPath) || !SafeLogicalPath(resolved.SandboxRelativePath) ||
                !SafeInputToken(token.Token, token.Kind) ||
                !inputOrdinals.Add(row))
            {
                errors.Add("InputRowMissingAlteredOrDuplicate:" + token.Ordinal);
                continue;
            }
            inputs.Add(new(token.Ordinal, row, token.Kind, resolved.LogicalPath, resolved.ByteCount, resolved.Sha256.ToLowerInvariant()));
        }
        if (candidate.Inputs.Length != inputs.Count) errors.Add("UnboundOrExtraInputRows");
        HashSet<string> crosswalkEmitter = generatorCrosswalk.EmitterOnlyOptions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!emitterOptionTokens.SetEquals(crosswalkEmitter)) errors.Add("EmitterOptionsDifferFromGeneratorCrosswalk");
        if (!pathMapOptionTokens.SequenceEqual(generatorCrosswalk.PathMapOptions, StringComparer.Ordinal))
            errors.Add("PathMapOptionsDifferFromPathIdentityCrosswalk");
        if (!options.Any(x => x.Name == "/out") || !options.Any(x => x.Name == "/refout") ||
            !options.Any(x => x.Name == "/target") || !options.Any(x => x.Name == "/debug"))
            errors.Add("RequiredEmitOptionsMissing");
        if (errors.Count != 0) return new(AuditStatus.Refused, null,
            errors.Select(code => new Diagnostic(code)).ToImmutableArray());

        Profile profile = new Profile(Schema, "CandidateOnly", candidate.CommandNodeId,
            candidate.CoreIndexSha256, candidate.CoreClosureSha256, candidate.CscClosureProfileSha256,
            options.ToImmutable(), inputs.OrderBy(x => x.TokenOrdinal).ToImmutableArray(),
            "NotRun", "NotRun", false, "NotAdmitted", "MappingOnly");
        return new(AuditStatus.CandidateOnly, profile, []);
    }

    private static bool TryClassify(string token, out string name, out string value, out string category)
    {
        name = value = category = "";
        if (ExactFlags.Contains(token))
        {
            int suffix = token.LastIndexOfAny(['+', '-']);
            name = (suffix < 0 ? token : token[..suffix]).ToLowerInvariant();
            value = suffix < 0 ? "true" : token[(suffix + 1)..]; category = "mode";
            return true;
        }
        if (token.Equals("/debug", StringComparison.OrdinalIgnoreCase) || token.Equals("/debug-", StringComparison.OrdinalIgnoreCase))
        { name = "/debug"; value = token.Equals("/debug", StringComparison.OrdinalIgnoreCase) ? "full" : "none"; category = "pdb"; return true; }
        foreach (string prefix in ValueOptions)
            if (token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                name = prefix[..^1].ToLowerInvariant(); value = token[prefix.Length..];
                category = name switch
                {
                    "/out" or "/refout" or "/generatedfilesout" => "output-path",
                    "/debug" => "pdb", "/pathmap" => "pathmap",
                    "/reference" or "/r" => "reference", "/analyzer" => "analyzer",
                    "/analyzerconfig" => "analyzer-config", "/additionalfile" => "additional",
                    "/embed" => "embedded", "/sourcelink" => "source-link", "/appconfig" => "app-config",
                    _ => "compiler-mode"
                };
                return value.Length > 0;
            }
        if (token.StartsWith("/warnaserror+:", StringComparison.OrdinalIgnoreCase))
        { name = "/warnaserror+"; value = token[14..]; category = "diagnostics"; return value.Length > 0; }
        return false;
    }

    private static bool SafeOutputPath(string path) => path.Length is > 0 and <= 4096 &&
        path.IndexOfAny(['\0', '\r', '\n', '*', '?', '"', '<', '>', '|']) < 0 &&
        !path.Replace('\\', '/').Split('/').Any(x => x == "..") &&
        (!path.Contains(':') || path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '/' or '\\');

    private static bool SafePathMap(string value)
    {
        string[] maps = value.Split(';');
        return maps.Length > 0 && maps.All(x =>
        {
            int eq = x.IndexOf('=');
            return eq > 0 && eq < x.Length - 1 && x.IndexOfAny(['\0', '\r', '\n']) < 0 && !x.Contains("..", StringComparison.Ordinal);
        });
    }

    private static bool SafeLogicalPath(string path) => path.Length is > 0 and <= 4096 &&
        path.IndexOfAny(['\0', '\r', '\n', ':']) < 0 &&
        !path.Replace('\\', '/').StartsWith('/', StringComparison.Ordinal) &&
        !path.Replace('\\', '/').Split('/').Any(x => x is ".." or "");

    private static bool SafeInputToken(string token, string kind)
    {
        string path = token;
        if (kind != "source")
        {
            int colon = token.IndexOf(':');
            if (colon < 2) return false;
            string flag = token[..colon];
            string[] allowed = kind switch
            {
                "reference" => ["/reference", "/r"], "analyzer" => ["/analyzer"],
                "analyzer-config" => ["/analyzerconfig"], "additional" => ["/additionalfile"],
                "embedded" => ["/embed"], "source-link" => ["/sourcelink"], "app-config" => ["/appconfig"],
                _ => []
            };
            if (!allowed.Contains(flag, StringComparer.OrdinalIgnoreCase)) return false;
            path = token[(colon + 1)..];
        }
        // Preserve the captured argv spelling as provenance data. It is not used as a
        // filesystem path here; actual reads are pinned to the separately validated Core
        // logical and sandbox-relative paths above (SDK argv can legitimately contain ..).
        return path.Length is > 0 and <= 4096 && path.IndexOfAny(['\0', '\r', '\n']) < 0;
    }

    private static bool IsEmitterOnly(string token)
    {
        string lower = token.ToLowerInvariant();
        return lower.StartsWith("/refout:", StringComparison.Ordinal) ||
            lower.StartsWith("/debug", StringComparison.Ordinal) ||
            lower.StartsWith("/filealign:", StringComparison.Ordinal) ||
            lower.StartsWith("/generatedfilesout:", StringComparison.Ordinal) ||
            lower.StartsWith("/warn", StringComparison.Ordinal) ||
            lower.StartsWith("/nowarn:", StringComparison.Ordinal) ||
            lower.StartsWith("/errorreport:", StringComparison.Ordinal) ||
            lower is "/utf8output" or "/fullpaths" or "/nostdlib+" or "/highentropyva+";
    }

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
