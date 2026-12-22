using System.Collections.Immutable;

namespace CircuitWeave.Contracts;

public enum CSharpHlsRunMode { Prototype, Engineering, Qualification }

public enum CSharpHlsEvidenceProfile { Standard, ExtendedLocal, StrictIndependent }

/// <summary>Requested policy for the opt-in v2 SDK entry point.</summary>
public sealed record CSharpHlsRunPolicyRequest(
    CSharpHlsRunMode Mode,
    CSharpHlsEvidenceProfile Profile = CSharpHlsEvidenceProfile.Standard,
    string RequirementsVersion = CSharpHlsRunPolicyRequest.CurrentRequirementsVersion,
    ImmutableArray<string> ProviderIds = default)
{
    public const string CurrentRequirementsVersion = "1";
}

public enum CSharpHlsPolicyRefusal
{
    InvalidPolicyRequest,
    UnsupportedPolicyRequirements,
    PolicyProviderUnavailable,
    AppliedRunAuthorityUnavailable
}

/// <summary>Preflight outcome. Application details belong to an admitted execution receipt.</summary>
public sealed record CSharpHlsRunPolicyAssessment(
    CSharpHlsRunPolicyRequest? Requested,
    CSharpHlsPolicyRefusal Refusal)
{
    public CSharpHlsRunPolicyRequest? Applied => null;
}
