using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Frontend.Roslyn.Bridge;

int checks = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException("FAIL " + label);
    checks++;
}

CscGeneratorProfileCrosswalkV1.Result crosswalk = new CscGeneratorProfileCrosswalkV1.Result(
    CscGeneratorProfileCrosswalkV1.Schema, "CandidateProfileDerived",
    new("v3", "Synthetic", "dynamically-linked-library", "release", true, false,
        "15.0", "parse", "regular", "utf-8", "enable", false, [], []), [], [],
    ["/refout:obj/Synthetic.ref.dll", "/debug:portable"], []);

CscCandidateInputResolverV1.Result Make(string[] optionTokens, bool alterHash = false,
    bool omitResolved = false, bool badOrder = false, bool unsafeSource = false)
{
    byte[] bytes = "synthetic source"u8.ToArray();
    string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
    List<CscCandidateInputResolverV1.CommandToken> tokens = new List<CscCandidateInputResolverV1.CommandToken>();
    List<CscCandidateInputResolverV1.ResolvedInput> rows = new List<CscCandidateInputResolverV1.ResolvedInput>();
    int ordinal = 0;
    foreach (string option in optionTokens)
        tokens.Add(new(ordinal++, option, "option", null));
    tokens.Add(new(ordinal, unsafeSource ? "../escape.cs" : "Synthetic.cs", "source", 0));
    if (!omitResolved)
        rows.Add(new(ordinal, 0, "source", unsafeSource ? "../escape.cs" : "Synthetic.cs", "source",
            unsafeSource ? "../escape.cs" : "Synthetic.cs", "Synthetic.cs",
            unsafeSource ? "../escape.cs" : "sources/0", bytes.Length,
            alterHash ? new string('0', 64) : sha, ImmutableArray.CreateRange(bytes)));
    return new(CscCandidateInputResolverV1.Schema, "CandidateOnly", "primary-node", "primary",
        new string('a', 64), new string('b', 64), new string('c', 64), rows.ToImmutableArray(), [],
        (badOrder ? tokens.Select((x, i) => x with { Ordinal = i + 1 }).ToImmutableArray() : tokens.ToImmutableArray()),
        "NotEstablished", "NotEstablished", "NotAdmitted");
}

string[] Baseline(string extra = "")
{
    List<string> values = new List<string> { "/out:obj/Synthetic.dll", "/refout:obj/Synthetic.ref.dll",
        "/target:library", "/debug:portable" };
    if (extra.Length != 0) values.Add(extra);
    return values.ToArray();
}

CscCandidateInputResolverV1.Result WithEmbedded(bool alterHash = false, bool omitRow = false)
{
    CscCandidateInputResolverV1.Result candidate = Make(Baseline());
    byte[] bytes = "embedded"u8.ToArray();
    string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
    CscCandidateInputResolverV1.CommandToken token = new CscCandidateInputResolverV1.CommandToken(candidate.CommandTokens.Length,
        "/embed:Embedded.cs", "embedded", 1);
    ImmutableArray<CscCandidateInputResolverV1.CommandToken> command = candidate.CommandTokens.Add(token);
    ImmutableArray<CscCandidateInputResolverV1.ResolvedInput> inputs = candidate.Inputs;
    if (!omitRow)
        inputs = inputs.Add(new(token.Ordinal, 1, "embedded", token.Token, "metadata-only", "Embedded.cs",
            "Embedded.cs", "embedded/1", bytes.Length, alterHash ? new string('0', 64) : sha,
            ImmutableArray.CreateRange(bytes)));
    return candidate with { CommandTokens = command, Inputs = inputs };
}

CscReemitProfileAuditV1.Result ok = CscReemitProfileAuditV1.Audit(Make(Baseline()), crosswalk);
Check(ok.Status == CscReemitProfileAuditV1.AuditStatus.CandidateOnly && ok.Profile is { Execution: "NotRun", IndependentReplay: "NotRun",
    CompositionAuthorized: false, Admission: "NotAdmitted", Scope: "MappingOnly" }, "success remains non-authorizing mapping");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/refout:obj/other.ref.dll")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "duplicate refout refused");
Check(CscReemitProfileAuditV1.Audit(Make(["/out:obj/Synthetic.dll", "/target:library", "/debug:portable"]), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "missing refout refused");
Check(CscReemitProfileAuditV1.Audit(Make(["/out:obj/Synthetic.dll", "/refout:obj/Synthetic.ref.dll", "/target:library"]), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "missing debug refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/refout:obj/../altered.dll")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "altered unsafe refout refused");
Check(CscReemitProfileAuditV1.Audit(Make(["/out:obj/Synthetic.dll", "/refout:obj/other.ref.dll",
    "/target:library", "/debug:portable"]), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused,
    "changed valid refout differs from the supplied crosswalk");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/debug:portable")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "duplicate debug refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/pathmap:src=../../mapped")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "unsafe pathmap refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/pathmap:src=")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "altered empty pathmap refused");
string validPathMap = "/pathmap:" + Path.GetFullPath("sources") + "=/_/sources";
CscGeneratorProfileCrosswalkV1.Result pathMapCrosswalk = crosswalk with { PathMapOptions = [validPathMap] };
CscReemitProfileAuditV1.Result validPathMapAudit = CscReemitProfileAuditV1.Audit(Make(Baseline(validPathMap)), pathMapCrosswalk);
Check(validPathMapAudit.Status == CscReemitProfileAuditV1.AuditStatus.CandidateOnly &&
    validPathMapAudit.Profile!.OrderedOptions.Single(option => option.Name == "/pathmap").RawToken == validPathMap,
    "valid ordered path map is bound and preserved as path identity");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline(validPathMap)), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused,
    "unbound valid path map refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline(validPathMap)),
    pathMapCrosswalk with { PathMapOptions = [validPathMap + ";D:\\other=/_/other"] }).Status == CscReemitProfileAuditV1.AuditStatus.Refused,
    "altered path map refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline(validPathMap + ";" + validPathMap)),
    pathMapCrosswalk with { PathMapOptions = [validPathMap, validPathMap] }).Status == CscReemitProfileAuditV1.AuditStatus.Refused,
    "duplicate path map singleton refused");
CscGeneratorProfileCrosswalkV1.Result debugPairCrosswalk = crosswalk with { EmitterOnlyOptions = ["/refout:obj/Synthetic.ref.dll", "/debug-", "/debug:portable"] };
Check(CscReemitProfileAuditV1.Audit(Make(["/out:obj/Synthetic.dll", "/refout:obj/Synthetic.ref.dll",
    "/target:library", "/debug-", "/debug:portable"]), debugPairCrosswalk).Status == CscReemitProfileAuditV1.AuditStatus.CandidateOnly,
    "ordered captured debug-none then portable is represented");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/embed:missing.txt")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "unbound embedded row refused");
Check(CscReemitProfileAuditV1.Audit(WithEmbedded(omitRow: true), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "missing embedded input row refused");
Check(CscReemitProfileAuditV1.Audit(WithEmbedded(alterHash: true), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "altered embedded input hash refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline(), alterHash: true), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "altered input hash refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline(), omitResolved: true), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "missing input row refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline(), badOrder: true), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "token order alteration refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline(), unsafeSource: true), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "unsafe input path refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/mystery-emitsomething")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "unknown option refused");
Check(CscReemitProfileAuditV1.Audit(Make(Baseline("/out:../escape.dll")), crosswalk).Status == CscReemitProfileAuditV1.AuditStatus.Refused, "unsafe output path refused");
Console.WriteLine($"PASS {checks} Csc re-emission profile audit checks; synthetic mapping only.");
