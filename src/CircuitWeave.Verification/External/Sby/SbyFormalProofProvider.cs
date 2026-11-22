using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Verification.External.Sby;

/// <summary>
/// Data-only SBY adapter. It never starts a process or claims qualified proof.
/// The injected approved runner must enforce ToolBridge-style security for SBY AND
/// its Yosys/solver children; no local shell, PATH resolution or auto-execution.
/// </summary>
public sealed class SbyFormalProofProvider(ISbyApprovedRunner? runner)
    : IExternalPropertyCheckProvider
{
    private const int MaxSourceBytes = 1_048_576;
    private const int MaxLogCharacters = 524_288;
    private const string JobDirectory = "cw-ext05";
    private static readonly Regex Identifier = new(
        @"\A[A-Za-z_][A-Za-z0-9_]{0,79}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Done = new(
        @"(?m)^[^\r\n]*\bDONE \((PASS|FAIL|UNKNOWN|TIMEOUT|ERROR|CANCELLED), rc=([0-9]+)\)[ \t]*\r?$",
        RegexOptions.CultureInvariant);
    // Upstream sbysrc/sby.py writes "STATUS EXIT_CODE CPU_TIME", not a bare status word.
    // Explicitly setting "expect PASS" in the generated config fixes PASS => exit 0.
    private static readonly Regex Status = new(
        @"\A(?<verdict>PASS|FAIL|UNKNOWN|TIMEOUT|ERROR|CANCELLED) (?<rc>0|[1-9][0-9]*) (?<time>[0-9]+(?:\.[0-9]+)?)\r?\n?\z",
        RegexOptions.CultureInvariant);

    public async Task<ExternalFormalObservation> CheckAsync(
        ExternalFormalRequest request, CancellationToken cancellationToken)
    {
        SbyPreparedJob job;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            job = Prepare(request);
        }
        catch (OperationCanceledException)
        {
            return Refusal("HWE0511", "Cancelled before submission.", request);
        }
        catch (SbyRefusal e)
        {
            return Refusal(e.Code, e.Message, request);
        }

        if (runner is null)
            return Refusal("HWE0509",
                "No externally approved runner (including pinned SBY child processes).",
                request, job);

        try
        {
            SbyCapturedRun captured = await runner.RunAsync(job, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return Interpret(request, job, captured);
        }
        catch (OperationCanceledException)
        {
            return Refusal("HWE0511", "Approved runner was cancelled.", request, job);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return Refusal("HWE0512", "Approved runner refused or failed: " +
                e.GetType().Name, request, job);
        }
    }

    /// <summary>Pure construction of an exact single-task SBY job, not an execution permit.</summary>
    public static SbyPreparedJob Prepare(ExternalFormalRequest request)
    {
        if (request is null || request.Sby is null)
            throw new SbyRefusal("HWE0500", "Explicit SBY material is required.");
        SbyFormalMaterial s = request.Sby;
        if (request.ProofMode is not ("bmc" or "prove" or "cover") ||
            s.Depth is < 1 or > 256)
            throw new SbyRefusal("HWE0501", "Only bmc, prove or cover with depth 1..256.");
        if (!ValidId(s.Top) || !ValidId(s.Clock) || !ValidId(s.Reset))
            throw new SbyRefusal("HWE0502", "Explicit top/clock/reset identifiers required. Use 'none' for absent clock/reset.");
        if (s.Clock != "none" || s.Reset != "none")
            throw new SbyRefusal("HWE0524",
                "Clocked/reset formal scope needs an independently reviewed temporal model; current adapter supports 'none' only.");
        // Freeze caller-owned collection before validating or hashing; no post-run re-read
        // of mutable property IDs may override the prepared proof scope.
        string[] propertyIds = s.PropertyIds?.ToArray() ?? [];
        if (propertyIds.Length is < 1 or > 32 ||
            propertyIds.Any(p => !ValidId(p)) ||
            propertyIds.Distinct(StringComparer.Ordinal).Count() != propertyIds.Length)
            throw new SbyRefusal("HWE0503", "Nonempty unique property IDs required.");
        string engine = s.Engine + " " + s.Solver;
        if (!(s.Engine == "smtbmc" && s.Solver is ("z3" or "bitwuzla")) &&
            !(request.ProofMode == "prove" && engine == "abc pdr"))
            throw new SbyRefusal("HWE0504", "Unreviewed engine/solver/mode combination.");
        SbyExecutablePin[] pins = CheckPins(s.ToolPins, s.Engine, s.Solver);
        CheckText(s.RtlSource, "RTL");
        CheckText(s.PropertySource, "property");
        CheckText(s.AssumptionSource, "assumption");
        // Only a lexical preflight: excludes comments but does NOT establish elaborated
        // assertion count, non-vacuity or independent semantic coverage.
        string uncommented = Regex.Replace(s.PropertySource,
            @"//[^\r\n]*|/\*[\s\S]*?\*/", "", RegexOptions.CultureInvariant);
        int count = Regex.Matches(uncommented,
            request.ProofMode == "cover" ? @"\bcover\s*\(" : @"\bassert\s*\(",
            RegexOptions.CultureInvariant).Count;
        if (count < propertyIds.Length)
            throw new SbyRefusal("HWE0505",
                "Property input has fewer explicit assert/cover tokens than declared IDs.");
        if (!Sha(s.RtlSource).Equals(request.RtlSetDigest, StringComparison.Ordinal) ||
            !Sha(s.PropertySource).Equals(request.PropertySetDigest, StringComparison.Ordinal) ||
            !Sha(s.AssumptionSource).Equals(request.AssumptionsDigest, StringComparison.Ordinal) ||
            !IsSha(request.TargetDigest))
            throw new SbyRefusal("HWE0506", "Stale RTL, property, assumption or target digest.");

        // SBY itself performs nested tool launches. This fixed, non-shell script does
        // not make a native run safe: caller-supplied approved runner must constrain children.
        string config = "[options]\nmode " + request.ProofMode + "\nexpect PASS\ndepth " +
            s.Depth.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            "\ntimeout 60\n\n[engines]\n" + engine +
            "\n\n[script]\nread -formal -sv design.sv properties.sv assumptions.sv\n" +
            "prep -top " + s.Top + "\n\n[files]\ndesign.sv\nproperties.sv\nassumptions.sv\n";
        // Upstream SBY launches children by interpolating executable names into its
        // internal command strings. Override the known Yosys/engine child paths
        // explicitly; the approved runner must still pin the SMT solver lookup.
        Dictionary<string, string> executables = pins.ToDictionary(p => p.ToolId, p => p.AbsolutePath,
            StringComparer.Ordinal);
        ReadOnlyCollection<string> arguments = Array.AsReadOnly(s.Engine == "abc"
            ? new[] { "-d", JobDirectory, "--yosys", executables["yosys"],
                "--abc", executables["abc"], "job.sby" }
            : new[] { "-d", JobDirectory, "--yosys", executables["yosys"],
                "--smtbmc", executables["yosys-smtbmc"], "job.sby" });
        ReadOnlyCollection<SbyExecutablePin> stablePins = Array.AsReadOnly(pins);
        string artifactSet = Sha("job.sby\0" + Sha(config) + "\n" +
            "design.sv\0" + request.RtlSetDigest + "\n" +
            "properties.sv\0" + request.PropertySetDigest + "\n" +
            "assumptions.sv\0" + request.AssumptionsDigest + "\n");
        string invocation = Sha("cw-ext05/sby-raw-v1\n" + artifactSet + "\n" +
            request.TargetDigest + "\n" + request.ProofMode + "\n" +
            s.Top + "\n" + s.Clock + "\n" + s.Reset + "\n" + engine + "\n" +
            s.Depth + "\n" + JsonSerializer.Serialize(propertyIds) + "\n" +
            JsonSerializer.Serialize(stablePins) + "\n" + JsonSerializer.Serialize(arguments));
        return new SbyPreparedJob(config, s.RtlSource, s.PropertySource,
            s.AssumptionSource, arguments, stablePins, invocation, artifactSet,
            JobDirectory)
        {
            ExpectedPropertyIds = Array.AsReadOnly(propertyIds)
        };
    }

    /// <summary>Only raw SBY status is classified. No outcome sets Verified.</summary>
    public static ExternalFormalObservation Interpret(ExternalFormalRequest request,
        SbyPreparedJob job, SbyCapturedRun run)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(job);
        // The approved runner can be asynchronous. A mutable request changed between
        // Prepare and Interpret must not be accepted against an old invocation.
        SbyPreparedJob expected;
        try { expected = Prepare(request); }
        catch (SbyRefusal)
        {
            return Refusal("HWE0513", "Formal request changed after preparation.", request, job);
        }
        if (!SameJob(expected, job))
            return Refusal("HWE0513", "Prepared job differs from current immutable material.", request, job);
        if (run is null || run.Artifacts is null || run.ObservedPropertyIds is null ||
            run.ObservedToolPins is null)
            return Refusal("HWE0512", "Missing captured-run metadata.", request, job);
        if (run.InvocationDigest != job.InvocationDigest ||
            !PinsEqual(job.ToolPins, run.ObservedToolPins))
            return Refusal("HWE0513", "Invocation or child-tool pins differ.", request, job);
        if (run.StandardOutput is null || run.StandardError is null ||
            run.StandardOutput.Length > MaxLogCharacters ||
            run.StandardError.Length > MaxLogCharacters || run.OutputTruncated ||
            run.Artifacts.Count is < 2 or > 32 ||
            run.Artifacts.Any(a => !ValidArtifactPath(a.Key) || a.Value is null ||
                a.Value.Length > MaxLogCharacters) ||
            run.Artifacts.Sum(a => (long)a.Value.Length) > 2_097_152)
            return Refusal("HWE0514", "Missing, malformed, truncated or oversized artifacts.", request, job);
        if (run.TimedOut)
            return Build(request, job, run, ExternalFormalOutcome.Timeout,
                "TIMEOUT", "HWE0515", "Runner deadline exceeded.");
        if (!run.Artifacts.TryGetValue(JobDirectory + "/status", out string? statusText) ||
            !run.Artifacts.TryGetValue(JobDirectory + "/logfile.txt", out string? log))
            return Refusal("HWE0516", "Missing SBY status/log.", request, job);
        Match status = Status.Match(statusText);
        MatchCollection matches = Done.Matches(log);
        if (!status.Success || matches.Count != 1 ||
            !int.TryParse(status.Groups["rc"].Value, out int statusRc) ||
            !int.TryParse(matches[0].Groups[2].Value, out int logRc))
            return Refusal("HWE0516", "Malformed SBY status or terminal DONE line.", request, job);
        string verdict = status.Groups["verdict"].Value;
        if (matches[0].Groups[1].Value != verdict ||
            statusRc != run.ExitCode || logRc != run.ExitCode)
            return Refusal("HWE0516", "SBY status/log/exit disagree.", request, job);

        // Do not accept 'expect fail' options that rewrite the SBY exit status.
        int requiredExit = verdict switch
        {
            "PASS" => 0, "FAIL" => 2, "UNKNOWN" => 4,
            "TIMEOUT" => 8, "ERROR" => 16, "CANCELLED" => 32, _ => -1
        };
        if (run.ExitCode != requiredExit)
            return Refusal("HWE0516", "Unexpected status/exit mapping.", request, job);

        IReadOnlyList<string> properties = job.ExpectedPropertyIds;
        if (run.ObservedPropertyIds.Count != properties.Count ||
            run.ObservedPropertyIds.Distinct(StringComparer.Ordinal).Count() != properties.Count ||
            run.ObservedPropertyIds.Any(p => !properties.Contains(p, StringComparer.Ordinal)))
            return Build(request, job, run, ExternalFormalOutcome.IncompleteCoverage,
                verdict, "HWE0517", "Property inventory incomplete or conflicting.");

        if (verdict == "PASS" && request.ProofMode == "cover" &&
            !HasWitness(run.Artifacts, JobDirectory + "/engine_0/trace0.vcd"))
            return Build(request, job, run, ExternalFormalOutcome.MissingWitness,
                verdict, "HWE0518", "Cover PASS requires a nonempty witness.");
        if (verdict == "FAIL" && request.ProofMode != "cover" &&
            !HasWitness(run.Artifacts, JobDirectory + "/engine_0/trace.vcd"))
            return Build(request, job, run, ExternalFormalOutcome.MissingWitness,
                verdict, "HWE0518", "Assertion FAIL requires a nonempty counterexample.");

        ExternalFormalOutcome outcome = verdict switch
        {
            "PASS" => ExternalFormalOutcome.RawPass,
            "FAIL" when request.ProofMode == "cover" => ExternalFormalOutcome.CoverUnreached,
            "FAIL" => ExternalFormalOutcome.PropertyFail,
            "UNKNOWN" => ExternalFormalOutcome.Unknown,
            "TIMEOUT" => ExternalFormalOutcome.Timeout,
            "CANCELLED" => ExternalFormalOutcome.Blocked,
            _ => ExternalFormalOutcome.ToolError
        };
        string code = outcome switch
        {
            ExternalFormalOutcome.RawPass => "HWE0500",
            ExternalFormalOutcome.PropertyFail => "HWE0520",
            ExternalFormalOutcome.CoverUnreached => "HWE0521",
            ExternalFormalOutcome.Unknown => "HWE0522",
            ExternalFormalOutcome.Timeout => "HWE0515",
            ExternalFormalOutcome.Blocked => "HWE0511",
            _ => "HWE0523"
        };
        return Build(request, job, run, outcome, verdict, code, null);
    }

    private static ExternalFormalObservation Build(ExternalFormalRequest req,
        SbyPreparedJob job, SbyCapturedRun run, ExternalFormalOutcome outcome,
        string verdict, string diagnostic, string? reason)
    {
        ReadOnlyDictionary<string, string> digests = new ReadOnlyDictionary<string, string>(run.Artifacts
            .OrderBy(a => a.Key, StringComparer.Ordinal)
            .ToDictionary(a => a.Key, a => Sha(a.Value), StringComparer.Ordinal));
        string witnessPath = req.ProofMode == "cover" && verdict == "PASS"
            ? JobDirectory + "/engine_0/trace0.vcd"
            : JobDirectory + "/engine_0/trace.vcd";
        digests.TryGetValue(witnessPath, out string? witness);
        digests.TryGetValue(JobDirectory + "/logfile.txt", out string? log);
        SbyFormalMaterial s = req.Sby!;
        return new ExternalFormalObservation(verdict, witness, log,
            job.ToolPins.Single(x => x.ToolId == (s.Engine == "abc" ? "abc" : "yosys-smtbmc")).ExactVersion,
            job.InvocationDigest)
        {
            Outcome = outcome, DiagnosticCode = diagnostic, Reason = reason,
            RtlSetDigest = req.RtlSetDigest, PropertySetDigest = req.PropertySetDigest,
            AssumptionsDigest = req.AssumptionsDigest, TargetDigest = req.TargetDigest,
            Top = s.Top, Clock = s.Clock, Reset = s.Reset,
            Engine = s.Engine, Solver = s.Solver, ProofMode = req.ProofMode,
            Depth = s.Depth, ExitCode = run.ExitCode,
            ExpectedPropertyIds = Array.AsReadOnly(job.ExpectedPropertyIds.ToArray()),
            ObservedPropertyIds = Array.AsReadOnly(run.ObservedPropertyIds.ToArray()),
            PropertyInventoryMatched = outcome != ExternalFormalOutcome.IncompleteCoverage,
            ArtifactSha256 = digests,
            ToolPins = Array.AsReadOnly(job.ToolPins.ToArray()),
            IndependentlyQualified = false
        };
    }

    private static ExternalFormalObservation Refusal(string code, string reason,
        ExternalFormalRequest? request = null, SbyPreparedJob? job = null) =>
        new("BLOCKED", null, null, null, job?.InvocationDigest)
        {
            Outcome = code == "HWE0505" ? ExternalFormalOutcome.MissingProperty :
                ExternalFormalOutcome.Blocked, DiagnosticCode = code,
            Reason = reason, RtlSetDigest = request?.RtlSetDigest,
            PropertySetDigest = request?.PropertySetDigest,
            AssumptionsDigest = request?.AssumptionsDigest,
            TargetDigest = request?.TargetDigest, IndependentlyQualified = false
        };

    private static bool HasWitness(IReadOnlyDictionary<string, string> files, string name) =>
        files.TryGetValue(name, out string? content) && content.Length >= 16 &&
        content.Contains("$enddefinitions", StringComparison.Ordinal);

    private static bool ValidArtifactPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 160 ||
            path.Contains('\\') || path.Contains('\0') || path.StartsWith('/') ||
            path.Split('/').Any(p => p is "" or "." or "..") ||
            !path.StartsWith(JobDirectory + "/", StringComparison.Ordinal))
            return false;
        return path.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
            or >= '0' and <= '9' or '_' or '-' or '.' or '/');
    }

    private static SbyExecutablePin[] CheckPins(IReadOnlyList<SbyExecutablePin>? input,
        string engine, string solver)
    {
        // SBY's Yosys/ABC/SMTBMC children must not silently escape the pin set.
        // This is a minimum inventory; the approved runner must verify ALL spawned children.
        string[] ids = engine == "abc" ? new[] { "sby", "yosys", "abc" } :
            new[] { "sby", "yosys", "yosys-smtbmc", solver };
        if (input is null || input.Count != ids.Length ||
            input.Any(p => p is null || !ids.Contains(p.ToolId, StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(p.ExactVersion) ||
                p.ExactVersion.Length > 128 ||
                p.ExactVersion.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(p.AbsolutePath) ||
                !SafeExecutablePath(p.AbsolutePath) || !IsSha(p.Sha256)) ||
            input.Select(x => x.ToolId).Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new SbyRefusal("HWE0507", "Every SBY/Yosys/solver binary requires a path, version, SHA-256 pin.");
        // Pin validation of live binaries and every SBY child process is owned by
        // the approved native runner/ToolBridge, not by this data-only provider.
        return input.OrderBy(p => p.ToolId, StringComparer.Ordinal).ToArray();
    }

    private static bool SameJob(SbyPreparedJob expected, SbyPreparedJob actual) =>
        expected.Configuration == actual.Configuration &&
        expected.RtlSource == actual.RtlSource &&
        expected.PropertySource == actual.PropertySource &&
        expected.AssumptionSource == actual.AssumptionSource &&
        expected.InvocationDigest == actual.InvocationDigest &&
        expected.ArtifactSetDigest == actual.ArtifactSetDigest &&
        expected.JobDirectory == actual.JobDirectory &&
        actual.Arguments is not null &&
        expected.Arguments.SequenceEqual(actual.Arguments) &&
        actual.ToolPins is not null && PinsEqual(expected.ToolPins, actual.ToolPins) &&
        actual.ExpectedPropertyIds is not null &&
        expected.ExpectedPropertyIds.SequenceEqual(actual.ExpectedPropertyIds);

    // SBY currently composes an internal shell command for engine children.
    // Only simple canonical POSIX paths are safe to pass into that surface.
    // Non-POSIX native use must be separately reviewed, never assumed supported.
    // These pins name executables in the approved runner's POSIX environment.
    // The managed host only parses this portable data contract.
    private static bool SafeExecutablePath(string? path) =>
        path is { Length: > 1 and <= 512 } &&
        path.StartsWith("/", StringComparison.Ordinal) &&
        path.Split('/').Skip(1).All(segment =>
            segment.Length is > 0 and <= 96 && segment is not ("." or "..") &&
            segment.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
                or >= '0' and <= '9' or '_' or '-' or '+' or '.'));

    private static bool PinsEqual(IReadOnlyList<SbyExecutablePin> a,
        IReadOnlyList<SbyExecutablePin> b) =>
        a.Count == b.Count && a.OrderBy(x => x.ToolId, StringComparer.Ordinal)
            .SequenceEqual(b.OrderBy(x => x.ToolId, StringComparer.Ordinal));

    private static void CheckText(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Contains('\0') ||
            Encoding.UTF8.GetByteCount(value) > MaxSourceBytes)
            throw new SbyRefusal("HWE0508", label + " source is empty or exceeds bounded UTF-8 budget.");
    }

    private static bool ValidId(string? text) =>
        text is not null && Identifier.IsMatch(text);
    private static bool IsSha(string? hex) =>
        hex is { Length: 64 } && hex.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static string Sha(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}

/// <summary>Validation refused before any native process could be launched.</summary>
public sealed class SbyRefusal(string code, string reason) : Exception(reason)
{
    public string Code { get; } = code;
}

/// <summary>
/// Descriptive input to existing IIndependentStageAttestationGate, not evidence.
/// Nothing here calls that gate, signs authority results, or marks a binding accepted.
/// </summary>
public static class SbyLadderReview
{
    public static (ExternalEvidenceSubmission Submission, VerificationRequirement Requirement)
        Describe(ExternalFormalObservation observation, string sourceDigest,
            string hwirDigest)
    {
        if (observation is null || observation.Outcome != ExternalFormalOutcome.RawPass ||
            !observation.PropertyInventoryMatched || observation.IndependentlyQualified ||
            !ImmutableVerificationEvidence.IsSha256(sourceDigest) ||
            !ImmutableVerificationEvidence.IsSha256(hwirDigest) ||
            !ImmutableVerificationEvidence.IsSha256(observation.RtlSetDigest) ||
            !ImmutableVerificationEvidence.IsSha256(observation.TargetDigest) ||
            !ImmutableVerificationEvidence.IsSha256(observation.InvocationDigest) ||
            !ImmutableVerificationEvidence.IsSha256(observation.LogDigest) ||
            observation.ExpectedPropertyIds.Count == 0)
            throw new SbyRefusal("HWE0530", "Raw SBY review package is missing pinned inputs/coverage.");

        string scope = ImmutableVerificationEvidence.HashText(
            "cw-ext05/scope-v1\n" + observation.Top + "\n" +
            observation.Clock + "\n" + observation.Reset + "\n" +
            observation.ProofMode + "\n" + observation.Depth + "\n" +
            observation.Engine + "\n" + observation.Solver + "\n" +
            observation.PropertySetDigest + "\n" + observation.AssumptionsDigest + "\n" +
            observation.RtlSetDigest + "\n" + observation.InvocationDigest + "\n" +
            observation.TargetDigest + "\n" +
            JsonSerializer.Serialize(observation.ExpectedPropertyIds) + "\n" +
            JsonSerializer.Serialize(observation.ToolPins));
        string? bound = observation.ProofMode == "bmc"
            ? "bmc:" + observation.Depth : observation.ProofMode;
        return (
            new ExternalEvidenceSubmission("cw-ext05/sby-raw-v1",
                observation.InvocationDigest!, sourceDigest, hwirDigest,
                observation.RtlSetDigest!,
                Array.AsReadOnly(observation.ArtifactSha256
                    .OrderBy(x => x.Key, StringComparer.Ordinal)
                    .Select(x => x.Value).ToArray()), scope),
            new VerificationRequirement(VerificationStage.BoundedFormal, true,
                bound, scope));
    }
}
