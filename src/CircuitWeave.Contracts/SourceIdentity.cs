namespace CircuitWeave.Contracts;

/// <summary>Selectors are not sufficient until an owned source/body closure is proven.</summary>
public sealed record HwSourceSymbolIdentity(
    string Repository, string Commit, string Path, string Assembly,
    string DeclaringType, string Member, string MemberKind, IReadOnlyList<string> ParameterTypes,
    string ReturnType, int GenericArity, string? SourceDigest = null, string? SymbolDigest = null);

public sealed record HwToolchainIdentity(
    string SdkVersion, string LanguageVersion, string HardwareLanguageProfile,
    string BackendId, string? RoslynVersion = null, string? CirctVersion = null);

public sealed record HwEvidenceReference(
    string EvidenceId, string Digest, HwProofLevel Level,
    string SourceDigest, string HwirDigest, string RtlDigest, string ToolchainDigest);

public sealed record HwSourceClosure(
    string PrimaryAssemblyDigest,
    IReadOnlyList<string> BodyReferenceDigests,
    IReadOnlyList<string> MetadataOnlyReferenceDigests);
