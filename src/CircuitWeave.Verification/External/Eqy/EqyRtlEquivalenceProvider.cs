// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Verification.External.Eqy;

/// <summary>Trusted out-of-band port contract; never derived by matching RTL strings.</summary>
public sealed record EqyPort(string Name, int Width, bool IsOutput);

/// <summary>
/// Snapshot copies both port collections. RTL/config are immutable strings, not mutable paths.
/// Sequential/clock/reset and arbitrary EQY script configurations are intentionally out of scope.
/// </summary>
public sealed class EqyRtlSnapshot
{
    public EqyRtlSnapshot(string referenceRtl, string candidateRtl, string top,
        IEnumerable<EqyPort> referencePorts, IEnumerable<EqyPort> candidatePorts,
        string? referenceClock = null, string? candidateClock = null,
        string? referenceReset = null, string? candidateReset = null)
    {
        ReferenceRtl = referenceRtl;
        CandidateRtl = candidateRtl;
        Top = top;
        ReferencePorts = Array.AsReadOnly(referencePorts?.ToArray() ?? []);
        CandidatePorts = Array.AsReadOnly(candidatePorts?.ToArray() ?? []);
        ReferenceClock = referenceClock;
        CandidateClock = candidateClock;
        ReferenceReset = referenceReset;
        CandidateReset = candidateReset;
    }

    public string ReferenceRtl { get; }
    public string CandidateRtl { get; }
    public string Top { get; }
    public IReadOnlyList<EqyPort> ReferencePorts { get; }
    public IReadOnlyList<EqyPort> CandidatePorts { get; }
    public string? ReferenceClock { get; }
    public string? CandidateClock { get; }
    public string? ReferenceReset { get; }
    public string? CandidateReset { get; }
}

/// <summary>Externally reviewed native EQY and Yosys pins (not inferred from binaries).</summary>
public sealed record EqyApprovedPins(string EqyVersion, string EqySha256,
    string YosysVersion, string YosysSha256);

/// <summary>A fixed-script, content-addressed job; filename aliases are gold.v and gate.v.</summary>
public sealed record EqyExecutionJob(string ReferenceRtl, string CandidateRtl,
    string Configuration, string JobDigest);

/// <summary>
/// Capture supplied by an independently authorized, isolated runner. It MUST account for
/// EQY's Yosys/make/strategy subprocess tree, file closure, resource and network policies.
/// No default process launcher exists in Verification.
/// </summary>
public sealed record EqyExecutionCapture(string JobDigest, int ExitCode,
    string EqyVersion, string EqySha256, string YosysVersion, string YosysSha256,
    bool TimedOut, bool Truncated, IReadOnlyDictionary<string, string> Artifacts);

public interface IIsolatedEqyRunner
{
    Task<EqyExecutionCapture> ExecuteAsync(EqyExecutionJob job, CancellationToken cancellationToken);
}

public static class EqyIdentity
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // Replacement-fallback UTF-8 allows different malformed UTF-16 strings to
    // hash identically. Reject lone surrogate code units instead.
    public static string Sha256(string content) =>
        Convert.ToHexString(SHA256.HashData(StrictUtf8.GetBytes(content))).ToLowerInvariant();

    public static int Utf8Length(string content) => StrictUtf8.GetByteCount(content);

    public static bool IsValidUtf8(string? content)
    {
        if (content is null) return false;
        try { _ = StrictUtf8.GetByteCount(content); return true; }
        catch (EncoderFallbackException) { return false; }
    }

    public static bool IsSha(string? digest) =>
        digest is { Length: 64 } && digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static string JobDigest(string reference, string candidate, string config,
        string assumptions, EqyApprovedPins pins) =>
        Sha256(string.Join("\n", ["cw-eqy-job/v1",
            Sha256(reference), Sha256(candidate), Sha256(config), assumptions,
            pins.EqyVersion, pins.EqySha256, pins.YosysVersion, pins.YosysSha256]));
}

/// <summary>Safe, deterministic EQY output ingestion, never a verification gate.</summary>
public sealed class EqyRtlEquivalenceProvider : IExternalRtlEquivalenceProvider
{
    public const string NoAssumptionsSha256 =
        "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private static readonly Regex Identifier = new(
        @"\A[A-Za-z_][A-Za-z_0-9]{0,63}\z", RegexOptions.CultureInvariant);
    private readonly EqyRtlSnapshot _snapshot;
    private readonly EqyApprovedPins? _pins;
    private readonly IIsolatedEqyRunner? _runner;

    public EqyRtlEquivalenceProvider(EqyRtlSnapshot snapshot, EqyApprovedPins? pins,
        IIsolatedEqyRunner? runner)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _pins = pins;
        _runner = runner;
    }

    /// <summary>Only generated, fixed instructions; no project-owned EQY/Yosys scripts.</summary>
    public static string GenerateConfiguration(string top)
    {
        if (top is null || !Identifier.IsMatch(top))
            throw new ArgumentException("Invalid top identifier.", nameof(top));
        return "[options]\nsplitnets on\n\n[gold]\nread_verilog -sv gold.v\nprep -top " +
            top + "\n\n[gate]\nread_verilog -sv gate.v\nprep -top " +
            top + "\n\n[strategy simple]\nuse sat\ndepth 5\n";
    }

    public async Task<ExternalRtlEquivalenceObservation> CompareAsync(
        ExternalRtlEquivalenceRequest request, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Refused("CW-EQY-CANCEL");
        if (request is null)
            return Refused("CW-EQY-REQUEST");
        if (!ValidScope(_snapshot))
            return Refused("CW-EQY-SCOPE");
        string config = GenerateConfiguration(_snapshot.Top);
        if (!EqyIdentity.IsSha(request.ReferenceRtlDigest) ||
            !EqyIdentity.IsSha(request.CandidateRtlDigest) ||
            !EqyIdentity.IsSha(request.MatchConfigurationDigest) ||
            request.ReferenceRtlDigest != EqyIdentity.Sha256(_snapshot.ReferenceRtl) ||
            request.CandidateRtlDigest != EqyIdentity.Sha256(_snapshot.CandidateRtl) ||
            request.MatchConfigurationDigest != EqyIdentity.Sha256(config) ||
            request.AssumptionsDigest != NoAssumptionsSha256)
            return Refused("CW-EQY-IDENTITY");

        if (_pins is null || !EqyIdentity.IsSha(_pins.EqySha256) ||
            !EqyIdentity.IsSha(_pins.YosysSha256) ||
            !ValidVersion(_pins.EqyVersion) ||
            !ValidVersion(_pins.YosysVersion) || _runner is null)
            return Refused("CW-EQY-NO-RUNNER");

        EqyExecutionJob job = new EqyExecutionJob(_snapshot.ReferenceRtl, _snapshot.CandidateRtl,
            config, EqyIdentity.JobDigest(_snapshot.ReferenceRtl, _snapshot.CandidateRtl,
                config, request.AssumptionsDigest, _pins));

        try
        {
            EqyExecutionCapture? capture = await _runner.ExecuteAsync(job, cancellationToken).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
                return Refused("CW-EQY-CANCEL");
            if (capture is null || capture.JobDigest != job.JobDigest ||
                capture.EqySha256 != _pins.EqySha256 ||
                capture.YosysSha256 != _pins.YosysSha256 ||
                capture.EqyVersion != _pins.EqyVersion ||
                capture.YosysVersion != _pins.YosysVersion)
                return Refused("CW-EQY-TOOL-PIN");

            ExternalRtlEquivalenceObservation result = EqyReportParser.Read(capture, _snapshot.Top, _snapshot.ReferencePorts);
            return result with
            {
                ReferenceRtlDigest = request.ReferenceRtlDigest,
                CandidateRtlDigest = request.CandidateRtlDigest,
                MatchConfigurationDigest = request.MatchConfigurationDigest,
                AssumptionsDigest = request.AssumptionsDigest,
                EqyExecutableSha256 = _pins.EqySha256,
                YosysExecutableSha256 = _pins.YosysSha256,
                EqyVersion = _pins.EqyVersion,
                YosysVersion = _pins.YosysVersion,
                ExitCode = capture.ExitCode,
                JobDigest = job.JobDigest
            };
        }
        catch (OperationCanceledException) { return Refused("CW-EQY-CANCEL"); }
        catch (TimeoutException) { return Refused("CW-EQY-TIMEOUT"); }
        catch (Exception) { return Refused("CW-EQY-EXECUTION"); }
    }

    private static bool ValidScope(EqyRtlSnapshot s)
    {
        if (s.ReferenceClock is not null || s.CandidateClock is not null ||
            s.ReferenceReset is not null || s.CandidateReset is not null ||
            s.Top is null || !Identifier.IsMatch(s.Top) ||
            s.ReferenceRtl is null || s.CandidateRtl is null ||
            !EqyIdentity.IsValidUtf8(s.ReferenceRtl) ||
            !EqyIdentity.IsValidUtf8(s.CandidateRtl) ||
            EqyIdentity.Utf8Length(s.ReferenceRtl) is 0 or > 1_048_576 ||
            EqyIdentity.Utf8Length(s.CandidateRtl) is 0 or > 1_048_576 ||
            s.ReferencePorts.Count is 0 or > 64 || s.CandidatePorts.Count != s.ReferencePorts.Count)
            return false;
        if (s.ReferencePorts.Any(p => p is null || p.Name is null) ||
            s.CandidatePorts.Any(p => p is null || p.Name is null))
            return false;
        EqyPort[] gold = s.ReferencePorts.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        EqyPort[] gate = s.CandidatePorts.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        if (!gold.SequenceEqual(gate) || !gold.Any(p => p.IsOutput) ||
            !gold.Any(p => !p.IsOutput) ||
            gold.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != gold.Length)
            return false;
        return gold.All(p => p is not null && p.Name is not null &&
            Identifier.IsMatch(p.Name) && p.Width is >= 1 and <= 128);
    }

    private static bool ValidVersion(string? version) =>
        version is { Length: > 0 and <= 256 } &&
        !string.IsNullOrWhiteSpace(version) &&
        !version.Any(char.IsControl) && EqyIdentity.IsValidUtf8(version);

    private static ExternalRtlEquivalenceObservation Refused(string code) =>
        new("REFUSED", null, null, null) { DiagnosticCode = code };
}
