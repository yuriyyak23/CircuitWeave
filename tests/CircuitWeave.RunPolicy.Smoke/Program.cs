using CircuitWeave.Cli;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

if (args.Length != 1)
    throw new ArgumentException("Supply the directory containing the shared Studio policy fixtures.");
byte[] sessionBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json"));
byte[] resultBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-result-prototype.json"));
if (Convert.ToHexStringLower(SHA256.HashData(sessionBytes)) !=
        "d18a92dffef149c9d9ded9d57abf98c4f1ad7719d387cb6f6a2e05556e30e840" ||
    Convert.ToHexStringLower(SHA256.HashData(resultBytes)) !=
        "8a5ae75e6b6561d8190b96cce980078e4154e76b2e6b98f45533816ac62f3932")
    throw new InvalidOperationException("The shared Core/Studio/HB run-policy v1 fixture bytes drifted.");
if (!CSharpHlsRunPolicyReaderV1.TryReadSession(sessionBytes, "Prototype", out var session, out _) ||
    !CSharpHlsRunPolicyReaderV1.TryReadResult(resultBytes, session!, out var parsed, out _))
    throw new InvalidOperationException("The shared policy pair was refused.");
var sharedRefusalVectors = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["result-snapshot-mismatch.json"] = "814df7033c354a75bab062d1bfaa2cdb324795762cd513686588ef872232463c",
    ["result-producer-mismatch.json"] = "31133095b08f81796912b8273743c3b847839670defe477b6ef9dbc65207e1e7",
    ["result-effective-mode-mismatch.json"] = "106f7eb637357a5e7d4ed82983b0de11c0b9fb84d56925f165095d51c1f720dd",
    ["result-unknown-version.json"] = "f80b50c95b46d22f921040c3cc81b3abcf17483810acbbba1353ff16c270c90c",
    ["result-duplicate-member.json"] = "6a15c358bdbb68c179e40818a4a79454161384f0abc4a65774827a258785c422",
    ["result-status-promotion.json"] = "71cbcc853aca9927cc15a3890d832d9ba5c57068e7c7cd3956c6b75b1c3aad17",
    ["result-unknown-field.json"] = "47696a2be1173664d83383de8b3f6a13be403f9545c1d029dac1ee9df6c5727a"
};
foreach ((string fileName, string expectedSha256) in sharedRefusalVectors)
{
    byte[] refusalBytes = File.ReadAllBytes(Path.Combine(args[0], "compat-negative", fileName));
    if (Convert.ToHexStringLower(SHA256.HashData(refusalBytes)) != expectedSha256)
        throw new InvalidOperationException($"Shared refusal vector {fileName} changed; all readers must consume identical bytes.");
    if (CSharpHlsRunPolicyReaderV1.TryReadResult(refusalBytes, session!, out _, out _))
        throw new InvalidOperationException($"The Core reader accepted shared refusal vector {fileName}.");
}
var sharedSessionRefusalVectors = new (string FileName, int ExpectedLength, string ExpectedSha256)[]
{
    ("session-unknown-version.json", 277, "858264875946a6894dfa308d847ae6ab81973dfb57e6bebd6f7410017343b477"),
    ("session-duplicate-run-id.json", 302, "2be3f3d600f69f7b1f1ff8458ab8c4e531d915a345a8ebb634f8e932c6d26e07"),
    ("session-unknown-field.json", 292, "9288c51f020bd4968581eb7cae87107c675a5ffe6cfd0e236cfc7530a243ab3b"),
    ("session-mode-mismatch.json", 277, "6bd468be3cdb9c7436a26057cd6e73f0214657459b68b74f6e88ab8c4ee87509"),
    ("session-malformed-snapshot-digest.json", 275, "0293e517f95c2ac78c2079839145c4e8528a72e66e544868024794e0ac1f1394")
};
foreach ((string fileName, int expectedLength, string expectedSha256) in sharedSessionRefusalVectors)
{
    byte[] refusalBytes = File.ReadAllBytes(Path.Combine(args[0], "compat-negative", fileName));
    if (refusalBytes.Length != expectedLength || Convert.ToHexStringLower(SHA256.HashData(refusalBytes)) != expectedSha256)
        throw new InvalidOperationException($"Shared session refusal vector {fileName} changed; all readers must consume identical bytes.");
    if (CSharpHlsRunPolicyReaderV1.TryReadSession(refusalBytes, "Prototype", out _, out _))
        throw new InvalidOperationException($"The Core reader accepted shared session refusal vector {fileName}.");
}
var sharedBoundaryVectors = new (string FileName, string ExpectedSha256, int ExpectedLength,
    bool IsSession, bool ExpectedAccepted)[]
{
    ("session-minus-one.json", "5b80ab3afb21c658bf2e887ad4e8a47982fcd414caa2c06c54899dec277943c5", 65_535, true, true),
    ("session-limit.json", "98b3e95f55c5b0386bdf4e36c8b1679f829168f042ce9398cef363a239599836", 65_536, true, true),
    ("session-plus-one.json", "e561a13ba174dc57edd2605b697f48ca5bc74b3852307a10d4fe8862e673eaa8", 65_537, true, false),
    ("result-minus-one.json", "1a95329fa47e1c942fb5c567db5cba6809e20f808c2a6a2ae0b79f0f3abaffe5", 65_535, false, true),
    ("result-limit.json", "84a9b9b4f337abd28612e7f10016bfbda5c4ba169b13100e89762053b189af9f", 65_536, false, true),
    ("result-plus-one.json", "3f9a68d71c35b890c1eedc53be7f14a1dce9b941c20069f6ae7177800a32d2c6", 65_537, false, false)
};
foreach ((string fileName, string expectedSha256, int expectedLength, bool isSession, bool expectedAccepted)
    in sharedBoundaryVectors)
{
    byte[] bytes = File.ReadAllBytes(Path.Combine(args[0], "compat-boundary", fileName));
    if (bytes.Length != expectedLength || Convert.ToHexStringLower(SHA256.HashData(bytes)) != expectedSha256)
        throw new InvalidOperationException($"Shared limit-boundary vector {fileName} has drifted.");
    bool accepted = isSession
        ? CSharpHlsRunPolicyReaderV1.TryReadSession(bytes, "Prototype", out _, out _)
        : CSharpHlsRunPolicyReaderV1.TryReadResult(bytes, session!, out _, out _);
    if (accepted != expectedAccepted)
        throw new InvalidOperationException($"Core reader boundary result differs for {fileName}.");
}
if (!CSharpHlsRunPolicyReaderV1.TryResolve(sessionBytes, resultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, out var resolution, out _) ||
    resolution!.RequestedMode != CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype ||
    resolution.EffectiveMode != CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype)
    throw new InvalidOperationException("The typed resolver did not preserve the explicitly requested mode.");
if (parsed!.Checks.Count != 1 || parsed.Checks[0].Reason != CSharpHlsRunPolicyReaderV1.DiagnosticReason.Provenance ||
    parsed.Checks[0].Outcome != CSharpHlsRunPolicyReaderV1.CheckOutcome.Warning ||
    parsed.Stages.Count != 1 || parsed.Stages[0].Outcome != CSharpHlsRunPolicyReaderV1.StageOutcome.NotRun)
    throw new InvalidOperationException("Typed check or stage outcomes did not survive parsing.");

byte[] engineeringSessionBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-session-engineering.json"));
byte[] engineeringResultBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-result-engineering.json"));
byte[] qualificationSessionBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-session-qualification.json"));
byte[] qualificationResultBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-result-qualification.json"));
var fixturePins = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["csharp-hls-run-policy-v1-session-engineering.json"] = "ff10abccc6d3d21cacd507382fb77fc22d99a4331808a0bac49d92dc62942998",
    ["csharp-hls-run-policy-v1-result-engineering.json"] = "babbb5775403d4f1cd9b37ae3e0b4c0f9305d6cb243fc9b0e644e30f27c4015c",
    ["csharp-hls-run-policy-v1-session-qualification.json"] = "9ee59db3305d6640c89e4e4ec75f48337bd3a5fb95fbe719e13bc0e32f7cc9ec",
    ["csharp-hls-run-policy-v1-result-qualification.json"] = "c7805a69ad3a3b2dd3511ed420628467ecb3e03198c83d3225e37e8dff063a0e"
};
foreach ((string fileName, string expectedSha256) in fixturePins)
{
    byte[] bytes = File.ReadAllBytes(Path.Combine(args[0], fileName));
    if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != expectedSha256)
        throw new InvalidOperationException($"The pinned {fileName} fixture bytes drifted.");
}
if (!CSharpHlsRunPolicyReaderV1.TryResolve(engineeringSessionBytes, engineeringResultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Engineering, out var engineeringResolution, out _) ||
    engineeringResolution!.EffectiveMode != CSharpHlsRunPolicyReaderV1.ValidationMode.Engineering ||
    engineeringResolution.Result.Disposition != "CandidateOnly" ||
    engineeringResolution.Result.Checks.Count != 1 ||
    engineeringResolution.Result.Checks[0].Reason != CSharpHlsRunPolicyReaderV1.DiagnosticReason.Provenance ||
    engineeringResolution.Result.Checks[0].Outcome != CSharpHlsRunPolicyReaderV1.CheckOutcome.Warning)
    throw new InvalidOperationException("The pinned Engineering pair must accept its provenance warning without promotion.");
if (CSharpHlsRunPolicyReaderV1.TryResolve(engineeringSessionBytes, engineeringResultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Qualification, out _, out var engineeringModeRefusal) ||
    engineeringModeRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.SessionModeMismatch)
    throw new InvalidOperationException("The Engineering pair was not refused for an explicit Qualification request.");
if (!CSharpHlsRunPolicyReaderV1.TryResolve(qualificationSessionBytes, qualificationResultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Qualification, out var qualificationResolution, out _) ||
    qualificationResolution!.EffectiveMode != CSharpHlsRunPolicyReaderV1.ValidationMode.Qualification ||
    qualificationResolution.Result.Disposition != "CandidateOnly" ||
    qualificationResolution.Result.Checks.Count != 1 ||
    qualificationResolution.Result.Checks[0].Outcome != CSharpHlsRunPolicyReaderV1.CheckOutcome.Refused ||
    qualificationResolution.Result.Checks.Any(check => check.Outcome == CSharpHlsRunPolicyReaderV1.CheckOutcome.Warning))
    throw new InvalidOperationException("Qualification refusal must remain CandidateOnly and contain no warning.");
var qualificationWarningMutation = JsonNode.Parse(Encoding.UTF8.GetString(qualificationResultBytes))!.AsObject();
qualificationWarningMutation["checks"]![0]!["outcome"] = "Warning";
if (CSharpHlsRunPolicyReaderV1.TryResolve(qualificationSessionBytes,
        Encoding.UTF8.GetBytes(qualificationWarningMutation.ToJsonString()),
        CSharpHlsRunPolicyReaderV1.ValidationMode.Qualification, out _, out _))
    throw new InvalidOperationException("Qualification mode accepted a warning mutation.");
var qualificationPromotionMutation = JsonNode.Parse(Encoding.UTF8.GetString(qualificationResultBytes))!.AsObject();
qualificationPromotionMutation["disposition"] = "Refused";
if (CSharpHlsRunPolicyReaderV1.TryResolve(qualificationSessionBytes,
        Encoding.UTF8.GetBytes(qualificationPromotionMutation.ToJsonString()),
        CSharpHlsRunPolicyReaderV1.ValidationMode.Qualification, out _, out var qualificationPromotionRefusal) ||
    qualificationPromotionRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.AdmissionPromotion)
    throw new InvalidOperationException("A typed Qualification refusal check must not promote the top-level disposition.");
if (CSharpHlsRunPolicyReaderV1.TryResolve(qualificationSessionBytes, qualificationResultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Engineering, out _, out var qualificationModeRefusal) ||
    qualificationModeRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.SessionModeMismatch)
    throw new InvalidOperationException("The Qualification pair was not refused for an explicit Engineering request.");

if (!CSharpHlsCurrentProcessIsolationV1.IsCapabilityFreeAppContainer(true, 0) ||
    CSharpHlsCurrentProcessIsolationV1.IsCapabilityFreeAppContainer(false, 0) ||
    CSharpHlsCurrentProcessIsolationV1.IsCapabilityFreeAppContainer(true, 1) ||
    CSharpHlsCurrentProcessIsolationV1.IsCapabilityFreeAppContainer(true, -1))
    throw new InvalidOperationException("Only an AppContainer token with a well-formed empty capability list may establish Prototype isolation.");
var currentIsolation = CSharpHlsCurrentProcessIsolationV1.Inspect();
if (!OperatingSystem.IsWindows() && currentIsolation.Status != "NotEstablished" ||
    currentIsolation.Status == "AppContainerCapabilityFree" &&
    !CSharpHlsCurrentProcessIsolationV1.IsCapabilityFreeAppContainer(currentIsolation.IsAppContainer,
        currentIsolation.CapabilityCount ?? -1))
    throw new InvalidOperationException("Current-process isolation evidence is inconsistent.");
const string requestPin = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
const string producerImagePin = "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789";
const string producerSourcePin = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";
string requestRunId = CSharpHlsRunPolicyReaderV1.RunIdForRequest(requestPin);
string producerId = CSharpHlsRunPolicyReaderV1.ProducerIdForPins(producerImagePin, producerSourcePin);
var boundSession = session! with { RunId = requestRunId, ProducerId = producerId,
    SnapshotSha256 = requestPin, SemanticProfile = "scalar-static-root-v1" };
if (!CSharpHlsRunPolicyReaderV1.MatchesRequest(boundSession, requestPin, requestPin,
        producerId, "scalar-static-root-v1") ||
    CSharpHlsRunPolicyReaderV1.MatchesRequest(boundSession, "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff",
        requestPin, producerId, "scalar-static-root-v1") ||
    CSharpHlsRunPolicyReaderV1.MatchesRequest(boundSession, requestPin, requestPin,
        "substituted-producer", "scalar-static-root-v1"))
    throw new InvalidOperationException("The policy session did not bind exact request, producer, snapshot and semantic profile identities.");
byte[] generatedResult = CSharpHlsRunPolicyReaderV1.CreateResultBytes(boundSession,
    [ ("typed-semantics", CSharpHlsRunPolicyReaderV1.DiagnosticReason.Semantic,
        CSharpHlsRunPolicyReaderV1.CheckOutcome.Passed),
      ("independent-provenance", CSharpHlsRunPolicyReaderV1.DiagnosticReason.Provenance,
        CSharpHlsRunPolicyReaderV1.CheckOutcome.Warning),
      ("process-isolation", CSharpHlsRunPolicyReaderV1.DiagnosticReason.Isolation,
        CSharpHlsRunPolicyReaderV1.CheckOutcome.NotRun) ],
    [("rtl-emission", CSharpHlsRunPolicyReaderV1.StageOutcome.NotRun)]);
if (!CSharpHlsRunPolicyReaderV1.TryReadResult(generatedResult, boundSession, out var generatedView, out _) ||
    generatedView!.EffectiveMode != "Prototype" || generatedView.Disposition != "CandidateOnly" ||
    generatedView.Checks.Single(c => c.Id == "process-isolation").Outcome != CSharpHlsRunPolicyReaderV1.CheckOutcome.NotRun)
    throw new InvalidOperationException("Generated result did not preserve candidate-only Prototype status and honest unrun checks.");
byte[] boundSessionBytes = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
{
    schemaVersion = "circuitweave.csharp-hls-run-policy/v1", runId = boundSession.RunId,
    requestedMode = boundSession.RequestedMode, snapshotSha256 = boundSession.SnapshotSha256,
    producerId = boundSession.ProducerId, semanticProfile = boundSession.SemanticProfile
}));
if (!CSharpHlsRunPolicyReaderV1.TryResolveBound(boundSessionBytes, generatedResult,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, requestPin, requestPin, producerId,
        "scalar-static-root-v1", out _, out _) ||
    CSharpHlsRunPolicyReaderV1.TryResolveBound(boundSessionBytes, generatedResult,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, requestPin, requestPin, producerId,
        "substituted-profile", out _, out _))
    throw new InvalidOperationException("Bound policy resolution accepted an identity substitution or refused the exact request binding.");
if (CSharpHlsRunPolicyReaderV1.TryReadSession(sessionBytes, "Engineering", out _, out _))
    throw new InvalidOperationException("A mismatched mode was accepted.");
if (CSharpHlsRunPolicyReaderV1.TryResolve(sessionBytes, resultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Engineering, out _, out var modeRefusal) ||
    modeRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.SessionModeMismatch)
    throw new InvalidOperationException("The typed resolver did not report the session mode mismatch.");
if (CSharpHlsRunPolicyReaderV1.TryResolve(sessionBytes, resultBytes, (CSharpHlsRunPolicyReaderV1.ValidationMode)99,
        out _, out var invalidModeRefusal) || invalidModeRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.InvalidRequestedMode)
    throw new InvalidOperationException("The typed resolver accepted an undefined requested mode.");
if (CSharpHlsRunPolicyReaderV1.TryResolve("{}"u8, resultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, out _, out var invalidSessionRefusal) ||
    invalidSessionRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.InvalidSessionEnvelope)
    throw new InvalidOperationException("The typed resolver did not identify an invalid session envelope.");
var unknownVersionResult = JsonNode.Parse(Encoding.UTF8.GetString(resultBytes))!.AsObject();
unknownVersionResult["schemaVersion"] = "circuitweave.csharp-hls-run-policy/v999";
if (CSharpHlsRunPolicyReaderV1.TryResolve(sessionBytes, Encoding.UTF8.GetBytes(unknownVersionResult.ToJsonString()),
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, out _, out var invalidResultRefusal) ||
    invalidResultRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.InvalidResultEnvelope)
    throw new InvalidOperationException("The typed resolver did not identify an incompatible result envelope.");
string duplicate = Encoding.UTF8.GetString(sessionBytes).Replace("\"runId\":", "\"runId\":\"duplicate\",\"runId\":");
if (CSharpHlsRunPolicyReaderV1.TryReadSession(Encoding.UTF8.GetBytes(duplicate), "Prototype", out _, out _))
    throw new InvalidOperationException("A duplicate member was accepted.");

void RefuseResult(string label, Action<JsonObject> mutate)
{
    var document = JsonNode.Parse(resultBytes)!.AsObject();
    mutate(document);
    if (CSharpHlsRunPolicyReaderV1.TryReadResult(Encoding.UTF8.GetBytes(document.ToJsonString()), session!, out _, out _))
        throw new InvalidOperationException($"The reader accepted {label}.");
}

RefuseResult("an unknown version", result => result["schemaVersion"] = "v999");
RefuseResult("an effective mode substitution", result => result["effectiveMode"] = "Engineering");
RefuseResult("a different run", result => result["runId"] = "other");
RefuseResult("a status promotion", result => result["disposition"] = "Verified");
RefuseResult("a mandatory unknown field", result => result["unexpected"] = true);
RefuseResult("an integrity warning", result => result["checks"] = JsonNode.Parse("""[{"id":"integrity","reason":"Integrity","outcome":"Warning"}]"""));
RefuseResult("duplicate stage identifiers", result => result["stageResults"] = JsonNode.Parse("""[{"id":"rtl","outcome":"Passed"},{"id":"rtl","outcome":"NotRun"}]"""));
RefuseResult("an unknown stage outcome", result => result["stageResults"] = JsonNode.Parse("""[{"id":"rtl","outcome":"Unknown"}]"""));
RefuseResult("a numeric diagnostic reason", result => result["checks"] = JsonNode.Parse("""[{"id":"source","reason":"5","outcome":"Passed"}]"""));
RefuseResult("an undefined numeric check outcome", result => result["checks"] = JsonNode.Parse("""[{"id":"source","reason":"Semantic","outcome":"99"}]"""));
RefuseResult("a case variant diagnostic reason", result => result["checks"] = JsonNode.Parse("""[{"id":"source","reason":"semantic","outcome":"Passed"}]"""));
RefuseResult("a numeric stage outcome", result => result["stageResults"] = JsonNode.Parse("""[{"id":"rtl","outcome":"1"}]"""));
var promotedResult = JsonNode.Parse(Encoding.UTF8.GetString(resultBytes))!.AsObject();
promotedResult["disposition"] = "Verified";
if (CSharpHlsRunPolicyReaderV1.TryResolve(sessionBytes, Encoding.UTF8.GetBytes(promotedResult.ToJsonString()),
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, out _, out var promotionRefusal) ||
    promotionRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.AdmissionPromotion)
    throw new InvalidOperationException("The typed resolver did not identify attempted admission.");
var otherRunResult = JsonNode.Parse(Encoding.UTF8.GetString(resultBytes))!.AsObject();
otherRunResult["runId"] = "other";
if (CSharpHlsRunPolicyReaderV1.TryResolve(sessionBytes, Encoding.UTF8.GetBytes(otherRunResult.ToJsonString()),
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, out _, out var runRefusal) ||
    runRefusal != CSharpHlsRunPolicyReaderV1.PolicyRefusal.ResultSessionMismatch)
    throw new InvalidOperationException("The typed resolver did not identify a result session mismatch.");
if (CSharpHlsRunPolicyReaderV1.TryReadSession(new byte[1024 * 1024 + 1], "Prototype", out _, out _))
    throw new InvalidOperationException("An oversized policy session was accepted.");

// Shared limits are inclusive and apply identically to the Core reader.
byte[] limitedSession = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
{
    schemaVersion = "circuitweave.csharp-hls-run-policy/v1", runId = new string('r', 256),
    requestedMode = "Prototype", snapshotSha256 = requestPin, producerId = new string('p', 256),
    semanticProfile = new string('s', 256)
}));
if (limitedSession.Length > 64 * 1024 ||
    !CSharpHlsRunPolicyReaderV1.TryReadSession(limitedSession, "Prototype", out _, out _))
    throw new InvalidOperationException("A session at the shared byte/string limits was refused.");
byte[] exactByteLimitSession = PadJsonTo(sessionBytes, 64 * 1024);
if (!CSharpHlsRunPolicyReaderV1.TryReadSession(exactByteLimitSession, "Prototype", out _, out _))
    throw new InvalidOperationException("A session at exactly 64 KiB was refused.");
if (CSharpHlsRunPolicyReaderV1.TryReadSession(PadJsonTo(sessionBytes, 64 * 1024 + 1), "Prototype", out _, out _))
    throw new InvalidOperationException("A session at 64 KiB plus one byte was accepted.");
byte[] exactByteLimitResult = PadJsonTo(resultBytes, 64 * 1024);
if (!CSharpHlsRunPolicyReaderV1.TryReadResult(exactByteLimitResult, session!, out _, out _))
    throw new InvalidOperationException("A result at exactly 64 KiB was refused.");
if (CSharpHlsRunPolicyReaderV1.TryReadResult(PadJsonTo(resultBytes, 64 * 1024 + 1), session!, out _, out _))
    throw new InvalidOperationException("A result at 64 KiB plus one byte was accepted.");
byte[] oversizedStringSession = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
{
    schemaVersion = "circuitweave.csharp-hls-run-policy/v1", runId = new string('r', 257),
    requestedMode = "Prototype", snapshotSha256 = requestPin, producerId = "producer", semanticProfile = "profile"
}));
if (CSharpHlsRunPolicyReaderV1.TryReadSession(oversizedStringSession, "Prototype", out _, out _))
    throw new InvalidOperationException("A string longer than 256 characters was accepted.");
if (CSharpHlsRunPolicyReaderV1.TryReadSession("   "u8, "Prototype", out _, out _))
    throw new InvalidOperationException("A whitespace-only payload was accepted.");
string deepSession = Encoding.UTF8.GetString(sessionBytes).Replace("}", ",\"nested\":[[[[[[[[0]]]]]]]]}", StringComparison.Ordinal);
if (CSharpHlsRunPolicyReaderV1.TryReadSession(Encoding.UTF8.GetBytes(deepSession), "Prototype", out _, out _))
    throw new InvalidOperationException("A payload exceeding JSON depth 8 was accepted.");
var atRowLimits = JsonNode.Parse(Encoding.UTF8.GetString(resultBytes))!.AsObject();
atRowLimits["checks"] = new JsonArray(Enumerable.Range(0, 128).Select(i =>
    (JsonNode?)new JsonObject { ["id"] = $"c{i}", ["reason"] = "Semantic", ["outcome"] = "Passed" }).ToArray());
atRowLimits["stageResults"] = new JsonArray(Enumerable.Range(0, 128).Select(i =>
    (JsonNode?)new JsonObject { ["id"] = $"s{i}", ["outcome"] = "Passed" }).ToArray());
if (!CSharpHlsRunPolicyReaderV1.TryReadResult(Encoding.UTF8.GetBytes(atRowLimits.ToJsonString()), session!, out _, out _))
    throw new InvalidOperationException("A result at the 128-check/128-stage limits was refused.");
var overRowLimits = JsonNode.Parse(atRowLimits.ToJsonString())!.AsObject();
overRowLimits["checks"]!.AsArray().Add(new JsonObject { ["id"] = "overflow", ["reason"] = "Semantic", ["outcome"] = "Passed" });
if (CSharpHlsRunPolicyReaderV1.TryReadResult(Encoding.UTF8.GetBytes(overRowLimits.ToJsonString()), session!, out _, out _))
    throw new InvalidOperationException("A result with more than 128 checks was accepted.");
var qualificationSession = session! with { RequestedMode = "Qualification" };
byte[] qualificationResult = CSharpHlsRunPolicyReaderV1.CreateResultBytes(qualificationSession,
    [("qualification", CSharpHlsRunPolicyReaderV1.DiagnosticReason.Qualification,
        CSharpHlsRunPolicyReaderV1.CheckOutcome.Passed)], []);
var qualificationWarning = JsonNode.Parse(Encoding.UTF8.GetString(qualificationResult))!.AsObject();
qualificationWarning["checks"]![0]!["outcome"] = "Warning";
if (CSharpHlsRunPolicyReaderV1.TryReadResult(Encoding.UTF8.GetBytes(qualificationWarning.ToJsonString()),
        qualificationSession, out _, out _))
    throw new InvalidOperationException("Qualification mode accepted a warning outcome.");

string transportRoot = Path.Combine(Path.GetTempPath(), "cw-policy-transport-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(transportRoot);
try
{
    string workspace = Path.Combine(transportRoot, "workspace");
    Directory.CreateDirectory(workspace);
    string priorPublication = Path.Combine(workspace, "manifest.json");
    byte[] priorPublicationBytes = "prior-publication"u8.ToArray();
    File.WriteAllBytes(priorPublication, priorPublicationBytes);
    string resultPath = Path.Combine(transportRoot, "result.json");
    byte[] priorResultBytes = "prior-result"u8.ToArray();
    File.WriteAllBytes(resultPath, priorResultBytes);
    foreach (string mode in new[] { "Prototype", "Engineering", "Qualification" })
    {
        using var capturedError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        TextWriter originalError = Console.Error;
        int exitCode;
        try
        {
            Console.SetError(capturedError);
            exitCode = await CircuitWeave.Cli.Program.Main([
                "csharp-hls", "produce", "--request", Path.Combine(transportRoot, "missing-request.json"),
                "--request-sha256", new string('a', 64), "--workspace", workspace,
                "--validation-mode", mode, "--run-policy-session", Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json"),
                "--run-policy-result", resultPath]);
        }
        finally { Console.SetError(originalError); }

        if (exitCode != 2 || !capturedError.ToString().Contains("CWHLS2010", StringComparison.Ordinal) ||
            mode == "Prototype" && !capturedError.ToString().Contains("verifiable isolation receipt bound to this producer execution", StringComparison.Ordinal) ||
            !File.ReadAllBytes(resultPath).SequenceEqual(priorResultBytes) ||
            !File.ReadAllBytes(priorPublication).SequenceEqual(priorPublicationBytes) ||
            Directory.EnumerateFileSystemEntries(workspace).Count() != 1)
            throw new InvalidOperationException($"The {mode} policy transport must fail closed before reading the request or changing publication state.");
    }

    // A session pin can be valid by itself and still belong to another accepted state.
    // This exercises the cross-pair authority boundary while checking both last-good files.
    string engineeringSessionPath = Path.Combine(args[0], "csharp-hls-run-policy-v1-session-engineering.json");
    using (var capturedError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture))
    {
        TextWriter originalError = Console.Error;
        int exitCode;
        try
        {
            Console.SetError(capturedError);
            exitCode = await CircuitWeave.Cli.Program.Main([
                "csharp-hls", "produce", "--request", Path.Combine(transportRoot, "missing-request.json"),
                "--request-sha256", new string('a', 64), "--workspace", workspace,
                "--validation-mode", "Prototype", "--run-policy-session", engineeringSessionPath,
                "--run-policy-result", resultPath]);
        }
        finally { Console.SetError(originalError); }
        if (exitCode != 2 || !capturedError.ToString().Contains("CWHLS2010", StringComparison.Ordinal) ||
            !File.ReadAllBytes(resultPath).SequenceEqual(priorResultBytes) ||
            !File.ReadAllBytes(priorPublication).SequenceEqual(priorPublicationBytes) ||
            Directory.EnumerateFileSystemEntries(workspace).Count() != 1)
            throw new InvalidOperationException("A mismatched policy authority must refuse without replacing the accepted result or publication.");
    }

    // Every partial policy tuple and every unrecognized mode must fail before request access.
    foreach (string[] incompletePolicyArgs in new[]
    {
        new[] { "--validation-mode", "Prototype" },
        new[] { "--run-policy-session", Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json") },
        new[] { "--run-policy-result", resultPath },
        new[] { "--validation-mode", "Prototype", "--run-policy-session", Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json") },
        new[] { "--validation-mode", "Prototype", "--run-policy-result", resultPath },
        new[] { "--run-policy-session", Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json"), "--run-policy-result", resultPath },
        new[] { "--validation-mode", "prototype", "--run-policy-session", Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json"), "--run-policy-result", resultPath },
        new[] { "--validation-mode", "Engineering", "--run-policy-session", Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json"), "--run-policy-result", resultPath }
    })
    {
        var call = new[]
        {
            "csharp-hls", "produce", "--request", Path.Combine(transportRoot, "missing-request.json"),
            "--request-sha256", new string('a', 64), "--workspace", workspace
        }.Concat(incompletePolicyArgs).ToArray();
        TextWriter originalError = Console.Error;
        int exitCode;
        try
        {
            using var capturedError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            Console.SetError(capturedError);
            exitCode = await CircuitWeave.Cli.Program.Main(call);
            if (exitCode != 2 || !capturedError.ToString().Contains("CWHLS2010", StringComparison.Ordinal) ||
                !File.ReadAllBytes(resultPath).SequenceEqual(priorResultBytes) ||
                !File.ReadAllBytes(priorPublication).SequenceEqual(priorPublicationBytes) ||
                Directory.EnumerateFileSystemEntries(workspace).Count() != 1)
                throw new InvalidOperationException("Incomplete, unsupported, or unknown policy arguments must refuse without reading the request or changing publication state.");
        }
        finally { Console.SetError(originalError); }
    }

    // The pre-policy legacy CLI route remains intact and reaches its established input failure.
    using (var capturedError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture))
    {
        TextWriter originalError = Console.Error;
        int exitCode;
        try
        {
            Console.SetError(capturedError);
            exitCode = await CircuitWeave.Cli.Program.Main([
                "csharp-hls", "produce", "--request", Path.Combine(transportRoot, "missing-request.json"),
                "--request-sha256", new string('a', 64), "--workspace", workspace]);
        }
        finally { Console.SetError(originalError); }
        if (exitCode != 2 || !capturedError.ToString().Contains("CWHLS2003", StringComparison.Ordinal) ||
            !File.ReadAllBytes(resultPath).SequenceEqual(priorResultBytes) ||
            !File.ReadAllBytes(priorPublication).SequenceEqual(priorPublicationBytes))
            throw new InvalidOperationException("The legacy route must retain its established refusal code and preserve prior publication state.");
    }
}
finally { Directory.Delete(transportRoot, recursive: true); }

Console.WriteLine("Core policy reader: shared v1 pair, seven shared result and five shared session refusal vectors, six shared limit-boundary vectors, common byte/depth/string/row bounds, typed resolution, no-write policy refusals, and strict legacy transport passed.");

static byte[] PadJsonTo(byte[] bytes, int length)
{
    if (bytes.Length > length) throw new ArgumentOutOfRangeException(nameof(length));
    int originalLength = bytes.Length;
    Array.Resize(ref bytes, length);
    Array.Fill(bytes, (byte)' ', originalLength, length - originalLength);
    return bytes;
}
