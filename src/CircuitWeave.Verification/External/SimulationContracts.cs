// SPDX-License-Identifier: GPL-3.0-only
// Raw observations only; no verification/evidence promotion or native process execution here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Verification.External;

/// <summary>Explicit one-RTL-file simulator envelope; independently supplied reference vectors.</summary>
public sealed record ExternalSimulationRequest(string RtlSetDigest, string TestPlanDigest,
    string TopModule, string? TimingContractDigest, IReadOnlyList<string> RequestedWaveformFormats)
{
    /// <summary>Caller-approved trusted source snapshot; hashed immediately before execution.</summary>
    public string SourcePath { get; init; } = "";
    public string SourceSha256 { get; init; } = "";
    /// <summary>One trusted, immutable RTL candidate, never an arbitrary workspace filelist.</summary>
    public string RtlPath { get; init; } = "";
    /// <summary>Dedicated trusted writable directory; not an opened project directory.</summary>
    public string WorkingDirectory { get; init; } = "";
    public ExternalSimulationScenario? Scenario { get; init; }
    public ExternalSimulationToolPin? Iverilog { get; init; }
    public ExternalSimulationToolPin? Vvp { get; init; }
}

/// <summary>
/// Unqualified simulator observation. Matched means only that these vectors matched;
/// it does not assert any authority, equivalence, Verified, or VerificationEvidence.
/// </summary>
public sealed record ExternalSimulationObservation(int? ExitCode, bool Truncated,
    string? WaveformSha256, string? TestReportSha256, string? CoverageSha256,
    string? ToolInvocationSha256)
{
    public ExternalSimulationStatus Status { get; init; } = ExternalSimulationStatus.Blocked;
    public string DiagnosticCode { get; init; } = "CWEXT03-BLOCKED";
    public string? FailureReason { get; init; }
    public string SourceSha256 { get; init; } = "";
    public string RtlSha256 { get; init; } = "";
    public string VectorSha256 { get; init; } = "";
    public string ClockSha256 { get; init; } = "";
    public string HarnessSha256 { get; init; } = "";
    public string CocotbDriverSha256 { get; init; } = "";
    public string? BytecodeSha256 { get; init; }
    public string? ArtifactDirectory { get; init; }
    public IReadOnlyList<ExternalSimulationStepObservation> Steps { get; init; } =
        Array.Empty<ExternalSimulationStepObservation>();
    public IReadOnlyList<ExternalSimulationSample> Samples { get; init; } =
        Array.Empty<ExternalSimulationSample>();
}

/// <summary>Never derives from or implements the independent evidence authority.</summary>
public interface IExternalSimulationProvider
{
    Task<ExternalSimulationObservation> SimulateAsync(ExternalSimulationRequest request,
        CancellationToken cancellationToken);
}
