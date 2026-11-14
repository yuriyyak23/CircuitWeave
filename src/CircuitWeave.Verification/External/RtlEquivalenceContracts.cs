// SPDX-License-Identifier: GPL-3.0-only
// RTL <-> RTL only: external observations are not independent verification authority.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Verification.External;

/// <summary>Exact digest identities supplied by an independent artifact owner.</summary>
public sealed record ExternalRtlEquivalenceRequest(string ReferenceRtlDigest, string CandidateRtlDigest,
    string MatchConfigurationDigest, string AssumptionsDigest);

/// <summary>Observed EQY partition status, not a qualified verification disposition.</summary>
public sealed record ExternalRtlPartitionObservation(string Partition, string StrategyStatus);

/// <summary>
/// Untrusted EQY comparison. RawVerdict is EQUIVALENT, INEQUIVALENT, INCONCLUSIVE or REFUSED.
/// No value here promotes RTL or proves the originating C# source.
/// </summary>
public sealed record ExternalRtlEquivalenceObservation(string RawVerdict,
    string? UnmatchedPointsDigest, string? CounterexampleDigest, string? RunArtifactDigest)
{
    public string? ReferenceRtlDigest { get; init; }
    public string? CandidateRtlDigest { get; init; }
    public string? MatchConfigurationDigest { get; init; }
    public string? AssumptionsDigest { get; init; }
    public string? EqyExecutableSha256 { get; init; }
    public string? YosysExecutableSha256 { get; init; }
    public string? EqyVersion { get; init; }
    public string? YosysVersion { get; init; }
    public string? JobDigest { get; init; }
    public int? ExitCode { get; init; }
    public string? DiagnosticCode { get; init; }
    public IReadOnlyList<ExternalRtlPartitionObservation> Partitions { get; init; } =
        Array.Empty<ExternalRtlPartitionObservation>();
    public IReadOnlyList<string> UnmatchedPoints { get; init; } = Array.Empty<string>();
    public bool Qualified => false;
}

public interface IExternalRtlEquivalenceProvider
{
    Task<ExternalRtlEquivalenceObservation> CompareAsync(ExternalRtlEquivalenceRequest request,
        CancellationToken cancellationToken);
}
