// SPDX-License-Identifier: GPL-3.0-only
// MCY reports measure test sensitivity, never C# ↔ RTL equivalence.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Verification.External;

/// <summary>Immutable RTL, test-suite, policy and native-tool identities.</summary>
public sealed record ExternalMutationRequest(string RtlSetDigest,
    string TestSuiteDigest, string MutationPolicyDigest)
{
    /// <summary>Pinned upstream source commit, 40 lowercase hexadecimal characters.</summary>
    public string? McySourceRevision { get; init; }
    public string? McyExecutableSha256 { get; init; }
    public string? YosysExecutableSha256 { get; init; }
    public int? Seed { get; init; }
    /// <summary>Digest of raw database/mutations.txt, including byte-exact line endings.</summary>
    public string? MutationSetDigest { get; init; }
    /// <summary>Trusted expected SHA-256 of unfiltered MCY list --details bytes; not self-attested.</summary>
    public string? McyListDetailsDigest { get; init; }
    public string SimulationTestName { get; init; } = "sim";
    public string EquivalenceTestName { get; init; } = "eq";
}

public enum ExternalMutationRunState { NotRun, Blocked, Complete }
public enum ExternalMutationDisposition { Killed, Survived, Inconclusive, Untested, Invalid, Equivalent }

/// <summary>Raw MCY mutation with reported classification; not a Golden verification fact.</summary>
public sealed record ExternalMutationLedgerEntry(
    int Id, string RawCommand, ExternalMutationDisposition Disposition,
    bool ReportedNonEquivalent, IReadOnlyList<string> RawResults)
{
    /// <summary>Exact header tags as captured, including any pending-test markers.</summary>
    public IReadOnlyList<string> RawTags { get; init; } = Array.Empty<string>();
}

/// <summary>Backward-compatible observation. A score exists only for a complete, parsable campaign.</summary>
public sealed record ExternalMutationObservation(int TotalMutations, int DetectedMutations,
    int InconclusiveMutations, string? MutationLedgerDigest)
{
    public ExternalMutationRunState RunState { get; init; } = ExternalMutationRunState.NotRun;
    public int SurvivedMutations { get; init; }
    public int UntestedMutations { get; init; }
    public int InvalidMutations { get; init; }
    public int EquivalentMutations { get; init; }
    public int ReportedNonEquivalentMutations { get; init; }
    /// <summary>100 * killed / (killed + survived), advisory only.</summary>
    public decimal? SensitivityPercent { get; init; }
    public string? RawReportDigest { get; init; }
    /// <summary>Importer-created request fingerprint, not a cryptographic signature.</summary>
    public string? RequestIdentityDigest { get; init; }
    /// <summary>Exact bounded original mutation commands (for integrity replay, not proof).</summary>
    public string? RawMutationLedgerText { get; init; }
    /// <summary>Exact bounded original list --details text (for integrity replay, not proof).</summary>
    public string? RawListDetailsText { get; init; }
    public string? FailureReason { get; init; }
    public IReadOnlyList<ExternalMutationLedgerEntry> RawLedger { get; init; } =
        Array.Empty<ExternalMutationLedgerEntry>();
}

/// <summary>Data-only interface; never launches native EDA tools or accepts proof.</summary>
public interface IExternalMutationCoverageProvider
{
    Task<ExternalMutationObservation> ExecuteAsync(ExternalMutationRequest request,
        CancellationToken cancellationToken);
}
