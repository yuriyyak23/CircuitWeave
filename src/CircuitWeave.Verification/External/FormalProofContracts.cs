// SBY/SMT property proof candidate data; only existing independent ladder may decide acceptance.
// External provider API remains raw observation only. Never map SBY PASS directly to Verified.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Verification.External;

/// <summary>Digests bind exact RTL, property, assumptions and target snapshots, not source equivalence.</summary>
public sealed record ExternalFormalRequest(string RtlSetDigest, string PropertySetDigest,
    string AssumptionsDigest, string TargetDigest, string ProofMode)
{
    /// <summary>Optional EXT05 immutable source data; absent means fail-closed refusal.</summary>
    public SbyFormalMaterial? Sby { get; init; }
}

/// <summary>Result kind is deliberately not VerificationDisposition; PASS is untrusted tool output.</summary>
public enum ExternalFormalOutcome
{
    Blocked, RawPass, PropertyFail, CoverUnreached, Unknown, Timeout,
    IncompleteCoverage, MissingProperty, MissingWitness, ToolError
}

/// <summary>Untrusted raw solver observation; never independent verifier evidence.</summary>
public sealed record ExternalFormalObservation(string RawVerdict, string? WitnessArtifactDigest,
    string? LogDigest, string? EngineVersion, string? InvocationDigest)
{
    public ExternalFormalOutcome Outcome { get; init; } = ExternalFormalOutcome.Blocked;
    public string DiagnosticCode { get; init; } = "HWE0500";
    public string? Reason { get; init; }
    public string? RtlSetDigest { get; init; }
    public string? PropertySetDigest { get; init; }
    public string? AssumptionsDigest { get; init; }
    public string? TargetDigest { get; init; }
    public string? Top { get; init; }
    public string? Clock { get; init; }
    public string? Reset { get; init; }
    public string? Engine { get; init; }
    public string? Solver { get; init; }
    public string? ProofMode { get; init; }
    public int? Depth { get; init; }
    public int? ExitCode { get; init; }
    public bool PropertyInventoryMatched { get; init; }
    public IReadOnlyList<string> ExpectedPropertyIds { get; init; } = [];
    public IReadOnlyList<string> ObservedPropertyIds { get; init; } = [];
    public IReadOnlyDictionary<string, string> ArtifactSha256 { get; init; } =
        new Dictionary<string, string>();
    public IReadOnlyList<SbyExecutablePin> ToolPins { get; init; } = [];
    /// <summary>Always false: only an independently reviewed gate can attest completeness.</summary>
    public bool IndependentlyQualified { get; init; }
}

/// <summary>No executable is resolved from PATH. Dependency pins need an external approved runner.</summary>
public sealed record SbyExecutablePin(string ToolId, string AbsolutePath,
    string Sha256, string ExactVersion);

/// <summary>
/// Versioned, exact immutable text inputs for a single SBY task. The property/assumption
/// files are pre-reviewed Verilog formal sources, not a new SV parser or verification authority.
/// </summary>
public sealed record SbyFormalMaterial(
    string Top, string? Clock, string? Reset, int Depth,
    string Engine, string Solver,
    string RtlSource, string PropertySource, string AssumptionSource,
    IReadOnlyList<string> PropertyIds, IReadOnlyList<SbyExecutablePin> ToolPins);

/// <summary>Prepared data-only job; an out-of-process, approved runner owns native execution.</summary>
public sealed record SbyPreparedJob(
    string Configuration, string RtlSource, string PropertySource, string AssumptionSource,
    IReadOnlyList<string> Arguments, IReadOnlyList<SbyExecutablePin> ToolPins,
    string InvocationDigest, string ArtifactSetDigest, string JobDirectory)
{
    /// <summary>Frozen property inventory from the same prepared invocation.</summary>
    public IReadOnlyList<string> ExpectedPropertyIds { get; init; } = [];
}

/// <summary>
/// Captured actual SBY output from an externally approved, bounded runner.
/// Captured paths are relative to a fresh single-task directory; no inherited artifacts.
/// </summary>
public sealed record SbyCapturedRun(int ExitCode, string StandardOutput, string StandardError,
    bool TimedOut, bool OutputTruncated, IReadOnlyDictionary<string, string> Artifacts,
    IReadOnlyList<string> ObservedPropertyIds, string InvocationDigest,
    IReadOnlyList<SbyExecutablePin> ObservedToolPins);

/// <summary>
/// Not a subprocess API. A caller must provide a qualified tool execution boundary that
/// accounts for SBY's child Yosys and solver binaries, permissions and their exact pins.
/// </summary>
public interface ISbyApprovedRunner
{
    Task<SbyCapturedRun> RunAsync(SbyPreparedJob job, CancellationToken cancellationToken);
}

public interface IExternalPropertyCheckProvider
{
    Task<ExternalFormalObservation> CheckAsync(ExternalFormalRequest request,
        CancellationToken cancellationToken);
}
