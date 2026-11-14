// EXT-04: lint and format observations are advisory and never modify input sources.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Backend.Circt.External;

/// <summary>Ruleset must be one of none/default/all. Input pins are mandatory.</summary>
public sealed record HdlQualityRequest(string SourceSetDigest, string RulesetId,
    IReadOnlyList<string> RelativeSourcePaths, bool RequestFormattedOutput)
{
    public HdlAnalysisInput? PinnedInput { get; init; }
}

/// <summary>In-memory format suggestion tied to the original source hash; not a saved file.</summary>
public sealed record HdlFormatCandidate(string RelativeSourcePath, string OriginalSha256,
    string SuggestedSha256, string SuggestedText);

/// <summary>Untrusted lint/format observations; proposed files are never applied automatically.</summary>
public sealed record HdlQualityObservation(IReadOnlyList<HdlAnalysisDiagnostic> Diagnostics,
    IReadOnlyList<string> ProposedOutputFiles, string? ArtifactSetDigest)
{
    public IReadOnlyList<HdlFormatCandidate> Candidates { get; init; } = [];
    public bool Completed { get; init; }
    public string? SourceSetDigest { get; init; }
    public string? LintInvocationDigest { get; init; }
    /// <summary>Domain-separated fingerprint of the approved formatter invocations, if run.</summary>
    public string? FormatInvocationDigest { get; init; }
}

/// <summary>Advisory Verible lint and in-memory format adapter.</summary>
public interface IExternalHdlQualityProvider
{
    Task<HdlQualityObservation> InspectAsync(HdlQualityRequest request, CancellationToken cancellationToken);
}
