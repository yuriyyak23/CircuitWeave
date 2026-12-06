using CircuitWeave.Cli;
using System.Text;
using System.Text.Json.Nodes;

if (args.Length != 1)
    throw new ArgumentException("Supply the directory containing the shared Studio policy fixtures.");
byte[] sessionBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-session-prototype.json"));
byte[] resultBytes = File.ReadAllBytes(Path.Combine(args[0], "csharp-hls-run-policy-v1-result-prototype.json"));
if (!CSharpHlsRunPolicyReaderV1.TryReadSession(sessionBytes, "Prototype", out var session, out _) ||
    !CSharpHlsRunPolicyReaderV1.TryReadResult(resultBytes, session!, out var parsed, out _))
    throw new InvalidOperationException("The shared policy pair was refused.");
if (!CSharpHlsRunPolicyReaderV1.TryResolve(sessionBytes, resultBytes,
        CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype, out var resolution, out _) ||
    resolution!.RequestedMode != CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype ||
    resolution.EffectiveMode != CSharpHlsRunPolicyReaderV1.ValidationMode.Prototype)
    throw new InvalidOperationException("The typed resolver did not preserve the explicitly requested mode.");
if (parsed!.Checks.Count != 1 || parsed.Checks[0].Reason != CSharpHlsRunPolicyReaderV1.DiagnosticReason.Provenance ||
    parsed.Checks[0].Outcome != CSharpHlsRunPolicyReaderV1.CheckOutcome.Warning ||
    parsed.Stages.Count != 1 || parsed.Stages[0].Outcome != CSharpHlsRunPolicyReaderV1.StageOutcome.NotRun)
    throw new InvalidOperationException("Typed check or stage outcomes did not survive parsing.");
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

Console.WriteLine("Core policy reader: shared v1 pair, typed resolution, no-write policy refusals, and strict legacy transport passed.");
