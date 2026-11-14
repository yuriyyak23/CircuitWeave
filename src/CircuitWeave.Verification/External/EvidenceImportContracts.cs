// Boundary between raw external reports and the existing independent verification ladder.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Verification.External;

/// <summary>Raw artifacts presented for evidence review; cannot assert Verified or Passed.</summary>
public sealed record ExternalEvidenceSubmission(string ProducerId, string ToolInvocationDigest,
    string SourceDigest, string HwirDigest, string RtlDigest,
    IReadOnlyList<string> ArtifactDigests, string VerificationScopeId);

/// <summary>Future read-only assembly of candidate evidence inputs for the existing verification authority.</summary>
public interface IExternalEvidenceSubmissionBuilder
{
    ExternalEvidenceSubmission Describe(string sourceDigest, string hwirDigest, string rtlDigest,
        IReadOnlyList<string> artifactDigests, string scopeId);
}
