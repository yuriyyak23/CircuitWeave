using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings.Resolution;

public static class BindingResolutionDiagnosticCodes
{
    public const string MissingVerifier = "HWB0301";
    public const string MissingOwnedBody = "HWB0302";
    public const string IdentityMismatch = "HWB0303";
    public const string StaleSource = "HWB0304";
    public const string ContractMismatch = "HWB0305";
    public const string TargetMismatch = "HWB0306";
    public const string UnqualifiedProvider = "HWB0307";
    public const string UnsupportedProfile = "HWB0308";
    public const string VerifierFailure = "HWB0309";
    public const string InvalidBinding = "HWB0310";
}

internal static class BindingResolutionRules
{
    private const int MaxSourceBytes = 4 * 1024 * 1024;
    private const int MaxAssemblyBytes = 256 * 1024 * 1024;
    private const int MaxBodyBytes = 4 * 1024 * 1024;
    private const int MaxOwnedReferenceBytes = 16 * 1024 * 1024;
    private const int MaxMetadataReferenceBytes = 32 * 1024 * 1024;

    public static BindingResolutionResult Resolve(
        HardwareBindingEntry binding, HwSourceClosure closure,
        IIndependentBindingSourceVerifier? verifier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();

        if (verifier is null)
            return Refuse(binding, BindingResolutionDiagnosticCodes.MissingVerifier,
                "An independent source/body/assembly verifier is not configured.");
        if (binding.Source is null || binding.Hardware is null ||
            binding.Implementation is null || binding.Policy is null ||
            binding.Source.ParameterTypes is null || binding.Policy.RequiredLadder is null ||
            binding.Evidence is null || binding.Evidence.Any(x => x is null) ||
            string.IsNullOrWhiteSpace(binding.BindingId) || binding.Revision < 1 ||
            binding.Source.ParameterTypes.Count > 64 ||
            binding.Policy.RequiredLadder.Count > 32 || binding.Evidence.Count > 32)
            return Refuse(binding, BindingResolutionDiagnosticCodes.InvalidBinding,
                "Incomplete or malformed v0.2 binding DTO.");
        // Never allow the external verifier or later caller mutations to alter checked inputs.
        binding = FreezeBinding(binding);
        if (binding.Status == HwBindingStatus.Blocked ||
            binding.Source.MemberKind != "method" || binding.Hardware.Kind != "combinational" ||
            binding.Implementation.Kind != "extracted" ||
            (binding.Policy.LanguageProfile != CircuitWeaveContractVersions.HardwareProfileScalar &&
             binding.Policy.LanguageProfile != HardwareBindingLockCodec.MultiBindingProfile))
            return Refuse(binding, BindingResolutionDiagnosticCodes.UnsupportedProfile,
                "Only source-owned extracted scalar combinational methods in hwp-scalar-v1 or hwp-scalar-multi-v1 are supported.");
        if (!string.IsNullOrEmpty(binding.Implementation.ProviderId) ||
            !string.IsNullOrEmpty(binding.Implementation.ProviderVersion))
            return Refuse(binding, BindingResolutionDiagnosticCodes.UnqualifiedProvider,
                "v0.2 has no independently pinned provider implementation digest; external IP requires INT-02.");
        if (!ValidClosure(closure) ||
            (binding.Policy.LanguageProfile == HardwareBindingLockCodec.MultiBindingProfile &&
             !CompleteCompilerParents(closure)))
            return Refuse(binding, BindingResolutionDiagnosticCodes.MissingOwnedBody,
                "Independent primary assembly, optional or multi-required PDB/Csc/graph and disjoint owned/metadata parents are mandatory.");
        HwSourceClosure ownedClosure = FreezeClosure(closure);

        IndependentBindingSourceVerification? verified;
        try
        {
            verified = verifier.Verify(binding, FreezeClosure(ownedClosure), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (IndependentBindingSourceRefusal ex)
        {
            return Refuse(binding,
                ex.Code is IndependentBindingSourceDiagnosticCodes.UnpinnedCapture or
                    IndependentBindingSourceDiagnosticCodes.PePdbMismatch or
                    IndependentBindingSourceDiagnosticCodes.OwnedGraphMismatch or
                    IndependentBindingSourceDiagnosticCodes.CscOptionsMismatch
                    ? ex.Code : BindingResolutionDiagnosticCodes.VerifierFailure,
                "Independent source verification refused: " + ex.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Refuse(binding, BindingResolutionDiagnosticCodes.VerifierFailure,
                "Independent source verifier failed (" + ex.GetType().Name + ").");
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (verified is null || verified.Source is null || verified.Contract is null ||
            verified.Closure is null || verified.Target is null ||
            string.IsNullOrWhiteSpace(verified.Origin) ||
            string.IsNullOrWhiteSpace(verified.VerifierId))
            return Refuse(binding, BindingResolutionDiagnosticCodes.MissingVerifier,
                "Source verifier did not return complete provenance and typed contract.");

        if (verified.ProviderId is not null || verified.ProviderVersion is not null ||
            verified.Provider is not null)
            return Refuse(binding, BindingResolutionDiagnosticCodes.UnqualifiedProvider,
                "Injected verification includes provider metadata without a v0.2 provider digest pin.");

        if (verified.Source.ParameterTypes is null)
            return Refuse(binding, BindingResolutionDiagnosticCodes.IdentityMismatch,
                "External source verification returned a null method signature.");
        if (verified.Contract.Ports is null)
            return Refuse(binding, BindingResolutionDiagnosticCodes.ContractMismatch,
                "External typed contract omitted the port list.");
        if (!ValidClosure(verified.Closure) ||
            verified.OwnedBodyReferences is null || verified.MetadataReferences is null ||
            verified.OwnedBodyReferences.Count != ownedClosure.BodyReferenceDigests.Count ||
            verified.MetadataReferences.Count != ownedClosure.MetadataOnlyReferenceDigests.Count ||
            verified.OwnedBodyReferences.Any(a => !Within(a, MaxOwnedReferenceBytes)) ||
            verified.MetadataReferences.Any(a => !Within(a, MaxMetadataReferenceBytes)))
            return Refuse(binding, BindingResolutionDiagnosticCodes.MissingOwnedBody,
                "External body/metadata closure contains missing or unbounded raw bytes.");

        if (!Within(verified.SourceFile, MaxSourceBytes) ||
            !Within(verified.PrimaryAssembly, MaxAssemblyBytes) ||
            !Within(verified.PrimaryBody, MaxBodyBytes))
            return Refuse(binding, BindingResolutionDiagnosticCodes.StaleSource,
                "Source, assembly or owned primary body exceeds the bounded raw-byte budget.");

        // Detach every verifier-owned raw buffer before hashing or checking method ownership.
        verified = verified with
        {
            Source = FreezeSymbol(verified.Source),
            Contract = FreezeContract(verified.Contract),
            Closure = FreezeClosure(verified.Closure),
            SourceFile = FreezeArtifact(verified.SourceFile),
            PrimaryAssembly = FreezeArtifact(verified.PrimaryAssembly),
            PrimaryBody = FreezeArtifact(verified.PrimaryBody),
            OwnedBodyReferences = Array.AsReadOnly(
                verified.OwnedBodyReferences.Select(FreezeArtifact).ToArray()),
            MetadataReferences = Array.AsReadOnly(
                verified.MetadataReferences.Select(FreezeArtifact).ToArray())
        };

        HwSourceSymbolIdentity actual = verified.Source;
        HardwareBindingSource declared = binding.Source;
        if (string.IsNullOrWhiteSpace(declared.Repository) ||
            !ValidCommit(declared.Commit) || !ValidPath(declared.Path) ||
            string.IsNullOrWhiteSpace(declared.Type) ||
            string.IsNullOrWhiteSpace(declared.Member) ||
            string.IsNullOrWhiteSpace(declared.ReturnType) ||
            declared.GenericArity != 0 ||
            declared.ParameterTypes is null ||
            declared.ParameterTypes.Any(string.IsNullOrWhiteSpace) ||
            string.IsNullOrWhiteSpace(declared.Assembly) ||
            string.IsNullOrWhiteSpace(actual.Assembly) ||
            !BindingResolutionDigests.IsSha256(declared.SourceDigest) ||
            !BindingResolutionDigests.IsSha256(declared.SymbolDigest) ||
            actual.Repository != declared.Repository || actual.Commit != declared.Commit ||
            actual.Path != declared.Path || actual.Assembly != declared.Assembly ||
            actual.DeclaringType != declared.Type || actual.Member != declared.Member ||
            actual.MemberKind != declared.MemberKind || actual.GenericArity != declared.GenericArity ||
            actual.ReturnType != declared.ReturnType ||
            actual.ParameterTypes is null || declared.ParameterTypes is null ||
            !actual.ParameterTypes.SequenceEqual(declared.ParameterTypes, StringComparer.Ordinal))
            return Refuse(binding, BindingResolutionDiagnosticCodes.IdentityMismatch,
                "Exact repository/commit/path/assembly/type/member/parameter/return/arity identity differs.");

        if (!Within(verified.SourceFile, MaxSourceBytes) ||
            !Within(verified.PrimaryAssembly, MaxAssemblyBytes) ||
            !Within(verified.PrimaryBody, MaxBodyBytes))
            return Refuse(binding, BindingResolutionDiagnosticCodes.StaleSource,
                "Source, assembly or owned primary body exceeds the bounded raw-byte budget.");
        if (!BindingResolutionDigests.Matches(verified.SourceFile) ||
            !BindingResolutionDigests.Matches(verified.PrimaryAssembly) ||
            !BindingResolutionDigests.Matches(verified.PrimaryBody) ||
            actual.SourceDigest != declared.SourceDigest ||
            actual.SymbolDigest != declared.SymbolDigest ||
            actual.SourceDigest != verified.SourceFile.Sha256 ||
            actual.SymbolDigest != BindingResolutionDigests.ExactMethodSymbol(actual))
            return Refuse(binding, BindingResolutionDiagnosticCodes.StaleSource,
                "Owned source bytes or independently supplied symbol/source SHA-256 is stale.");

        // A body selector alone is insufficient. Require actual owned body bytes within the
        // pinned source file; the injected verifier remains responsible for semantic ownership.
        if (verified.SourceFile.Bytes.Span.IndexOf(verified.PrimaryBody.Bytes.Span) < 0 ||
            !ValidClosure(verified.Closure) ||
            verified.Closure.PrimaryAssemblyDigest != ownedClosure.PrimaryAssemblyDigest ||
            verified.PrimaryAssembly.Sha256 != ownedClosure.PrimaryAssemblyDigest ||
            !SameDigests(verified.Closure.BodyReferenceDigests, ownedClosure.BodyReferenceDigests) ||
            !SameDigests(verified.Closure.MetadataOnlyReferenceDigests, ownedClosure.MetadataOnlyReferenceDigests) ||
            verified.Closure.PrimaryPdbDigest != ownedClosure.PrimaryPdbDigest ||
            verified.Closure.CompilerInputsDigest != ownedClosure.CompilerInputsDigest ||
            verified.Closure.OwnedBodyGraphDigest != ownedClosure.OwnedBodyGraphDigest ||
            !MatchArtifacts(verified.OwnedBodyReferences, ownedClosure.BodyReferenceDigests, MaxOwnedReferenceBytes) ||
            !MatchArtifacts(verified.MetadataReferences, ownedClosure.MetadataOnlyReferenceDigests, MaxMetadataReferenceBytes))
            return Refuse(binding, BindingResolutionDiagnosticCodes.MissingOwnedBody,
                "Missing or mismatched owned method body, compiled assembly or reference closure bytes.");

        if (verified.LanguageProfile != binding.Policy.LanguageProfile ||
            string.IsNullOrWhiteSpace(binding.Policy.Target) ||
            string.IsNullOrWhiteSpace(verified.Target.Name) ||
            verified.Target.Name != binding.Policy.Target ||
            string.IsNullOrWhiteSpace(verified.Target.Family) ||
            string.IsNullOrWhiteSpace(verified.Target.Backend) ||
            !BindingResolutionDigests.IsSha256(verified.ToolchainDigest) ||
            verified.Target.ToolchainDigest != verified.ToolchainDigest ||
            !BindingResolutionDigests.IsSha256(verified.TargetDigest) ||
            verified.TargetDigest != BindingResolutionDigests.Target(verified.Target))
            return Refuse(binding, BindingResolutionDiagnosticCodes.TargetMismatch,
                "Target, language profile, backend or toolchain is not pinned to exact digest.");

        if (!ContractMatches(binding, verified.Contract) ||
            !BindingResolutionDigests.IsSha256(verified.SemanticContractDigest) ||
            verified.SemanticContractDigest != BindingResolutionDigests.SemanticContract(verified.Contract))
            return Refuse(binding, BindingResolutionDiagnosticCodes.ContractMismatch,
                "Typed ports, scalar timing, signedness, overflow, faults or semantic digest disagree.");

        return new BindingResolutionResult(HwAdmissionVerdict.Admitted,
            binding, FreezeSymbol(actual), FreezeContract(verified.Contract), [], ownedClosure);
    }

    private static bool ContractMatches(HardwareBindingEntry entry, HwHardwareContract contract)
    {
        HardwareBindingHardware binding = entry.Hardware;
        // v0.2 has no complete ports/faults DTO. Admit only a bounded integer scalar
        // shape whose method-signature widths and explicit scalar pins are checkable.
        if (binding.ResultWidth is not int resultWidth || resultWidth < 1 ||
            string.IsNullOrWhiteSpace(binding.Signedness) ||
            string.IsNullOrWhiteSpace(binding.Overflow) ||
            binding.LatencyCycles != 0 || binding.InitiationInterval != 1 ||
            entry.Source.ParameterTypes is null)
            return false;
        if (contract.Kind != HwModuleKind.Combinational || binding.Kind != "combinational" ||
            string.IsNullOrWhiteSpace(binding.ModuleName) ||
            string.IsNullOrWhiteSpace(binding.SemanticId) ||
            contract.SemanticId != binding.SemanticId ||
            contract.Ports is null || contract.Ports.Count == 0 ||
            contract.Timing is null || contract.Timing.LatencyCycles != 0 ||
            contract.Timing.InitiationInterval != 1 ||
            contract.Timing.ClockDomain is not null ||
            contract.Reset is not null || contract.Memory is not null ||
            contract.Faults != HwFaultSemantics.None ||
            contract.Overflow == HwOverflowMode.CheckedTrap ||
            contract.Ports.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name) ||
                p.Type is null || p.Type.Width < 1 || p.Type.FourState ||
                p.Kind != HwSignalKind.Data || p.ClockDomain is not null ||
                p.Direction == HwPortDirection.InOut) ||
            contract.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != contract.Ports.Count ||
            !contract.Ports.Any(p => p.Direction == HwPortDirection.Input) ||
            !contract.Ports.Any(p => p.Direction == HwPortDirection.Output) ||
            binding.Clock is not null || binding.Reset is not null)
            return false;

        int?[] expectedInputs = entry.Source.ParameterTypes.Select(ScalarWidth).ToArray();
        int[] actualInputs = contract.Ports.Where(p => p.Direction == HwPortDirection.Input)
            .Select(p => p.Type.Width).Order().ToArray();
        if (expectedInputs.Any(x => x is null) ||
            expectedInputs.Length != actualInputs.Length ||
            !expectedInputs.Select(x => x!.Value).Order()
                .SequenceEqual(actualInputs))
            return false;

        int? outputWidth = ScalarWidth(entry.Source.ReturnType);
        HwPortContract[] outputs = contract.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray();
        if (outputWidth is null || outputs.Length != 1 ||
            outputs[0].Type.Width != outputWidth.Value ||
            outputs[0].Type.Width != resultWidth)
            return false;
        if (binding.Overflow is not null)
        {
            string desired = binding.Overflow == "checked" ? "CheckedTrap" : binding.Overflow;
            if (!Enum.TryParse<HwOverflowMode>(desired, true, out HwOverflowMode parsed) ||
                parsed != contract.Overflow) return false;
        }
        if (binding.Signedness is not null)
        {
            if (!Enum.TryParse<HwSignedness>(binding.Signedness, true, out HwSignedness signed) ||
                !contract.Ports.Any(p => p.Direction == HwPortDirection.Output &&
                    (binding.ResultWidth is null || p.Type.Width == binding.ResultWidth) &&
                    p.Type.Signedness == signed)) return false;
        }
        return true;
    }

    private static int? ScalarWidth(string? type) => type switch
    {
        "System.Boolean" => 1,
        "System.Byte" or "System.SByte" => 8,
        "System.UInt16" or "System.Int16" or "System.Char" => 16,
        "System.UInt32" or "System.Int32" => 32,
        "System.UInt64" or "System.Int64" => 64,
        _ => null
    };

    private static VerifiedBindingArtifact FreezeArtifact(VerifiedBindingArtifact artifact) =>
        artifact with { Bytes = artifact.Bytes.ToArray() };

    private static HwSourceClosure FreezeClosure(HwSourceClosure closure) =>
        closure with
        {
            BodyReferenceDigests = Array.AsReadOnly(closure.BodyReferenceDigests.ToArray()),
            MetadataOnlyReferenceDigests = Array.AsReadOnly(closure.MetadataOnlyReferenceDigests.ToArray())
        };

    private static HwSourceSymbolIdentity FreezeSymbol(HwSourceSymbolIdentity source) =>
        source with { ParameterTypes = Array.AsReadOnly(source.ParameterTypes.ToArray()) };

    private static HwHardwareContract FreezeContract(HwHardwareContract contract) =>
        contract with { Ports = Array.AsReadOnly(contract.Ports.ToArray()) };

    internal static HardwareBindingEntry FreezeBinding(HardwareBindingEntry binding) =>
        binding with
        {
            Source = binding.Source with
            {
                ParameterTypes = Array.AsReadOnly(binding.Source.ParameterTypes.ToArray())
            },
            Hardware = binding.Hardware with { },
            Implementation = binding.Implementation with { },
            Policy = binding.Policy with
            {
                RequiredLadder = Array.AsReadOnly(binding.Policy.RequiredLadder.ToArray())
            },
            Evidence = Array.AsReadOnly(binding.Evidence.Select(x => x with { }).ToArray())
        };

    private static bool ValidCommit(string? commit) =>
        commit is { Length: 40 } &&
        commit.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool ValidPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !path.StartsWith('/') &&
        !path.Contains('\\') &&
        path.Split('/').All(segment => segment is not ("" or "." or ".."));

    private static bool Within(VerifiedBindingArtifact? artifact, int maximumBytes) =>
        artifact is not null && !artifact.Bytes.IsEmpty &&
        artifact.Bytes.Length <= maximumBytes;

    private static bool MatchArtifacts(
        IReadOnlyList<VerifiedBindingArtifact>? artifacts, IReadOnlyList<string> expected, int maximumBytes)
    {
        return artifacts is not null && artifacts.Count == expected.Count &&
            artifacts.All(a => Within(a, maximumBytes) &&
                BindingResolutionDigests.Matches(a)) &&
            SameDigests(artifacts.Select(a => a.Sha256).ToArray(), expected);
    }

    private static bool SameDigests(IReadOnlyList<string>? first, IReadOnlyList<string>? second) =>
        first is not null && second is not null && first.Count == second.Count &&
        first.Order(StringComparer.Ordinal).SequenceEqual(second.Order(StringComparer.Ordinal),
            StringComparer.Ordinal);

    private static bool ValidClosure(HwSourceClosure? closure) =>
        closure is not null &&
        BindingResolutionDigests.IsSha256(closure.PrimaryAssemblyDigest) &&
        (closure.PrimaryPdbDigest is null || BindingResolutionDigests.IsSha256(closure.PrimaryPdbDigest)) &&
        (closure.CompilerInputsDigest is null || BindingResolutionDigests.IsSha256(closure.CompilerInputsDigest)) &&
        (closure.OwnedBodyGraphDigest is null || BindingResolutionDigests.IsSha256(closure.OwnedBodyGraphDigest)) &&
        closure.BodyReferenceDigests is not null &&
        closure.MetadataOnlyReferenceDigests is not null &&
        closure.BodyReferenceDigests.Count <= 256 &&
        closure.MetadataOnlyReferenceDigests.Count <= 256 &&
        closure.BodyReferenceDigests.All(BindingResolutionDigests.IsSha256) &&
        closure.MetadataOnlyReferenceDigests.All(BindingResolutionDigests.IsSha256) &&
        closure.BodyReferenceDigests.Distinct(StringComparer.Ordinal).Count() ==
            closure.BodyReferenceDigests.Count &&
        !closure.BodyReferenceDigests.Contains(closure.PrimaryAssemblyDigest,
            StringComparer.Ordinal) &&
        !closure.MetadataOnlyReferenceDigests.Contains(closure.PrimaryAssemblyDigest,
            StringComparer.Ordinal) &&
        closure.MetadataOnlyReferenceDigests.Distinct(StringComparer.Ordinal).Count() ==
            closure.MetadataOnlyReferenceDigests.Count &&
        !closure.BodyReferenceDigests.Intersect(closure.MetadataOnlyReferenceDigests,
            StringComparer.Ordinal).Any();

    private static bool CompleteCompilerParents(HwSourceClosure closure) =>
        BindingResolutionDigests.IsSha256(closure.PrimaryPdbDigest) &&
        BindingResolutionDigests.IsSha256(closure.CompilerInputsDigest) &&
        BindingResolutionDigests.IsSha256(closure.OwnedBodyGraphDigest);

    private static BindingResolutionResult Refuse(HardwareBindingEntry binding, string code,
        string message) => new(HwAdmissionVerdict.Refused, binding, null, null,
            [new HwDiagnostic(code, HwDiagnosticSeverity.Error, message)]);
}
