using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings.Resolution;

public static class BindingEvidenceDiagnosticCodes
{
    public const string MissingIndependentVerifier = "HWB0401";
    public const string InvalidLockOrBinding = "HWB0402";
    public const string DuplicateOrMissingEvidence = "HWB0403";
    public const string MissingLadderStage = "HWB0404";
    public const string StaleEvidence = "HWB0405";
    public const string InvalidPayload = "HWB0406";
    public const string MissingProvenance = "HWB0407";
    public const string IndependentVerificationFailed = "HWB0408";
    public const string ReaderOrVerifierFailure = "HWB0409";
    public const string UnsupportedLadderStage = "HWB0410";
}

internal static class BindingEvidenceRules
{
    // Bounded ingestion: check lengths before cloning untrusted reader-owned buffers.
    // These limits do not replace independent reader-side streaming/resource limits.
    private const int MaxEvidenceRecords = 32;
    private const int MaxDeterministicInputs = 128;
    private const int MaxPayloadBytes = 8 * 1024 * 1024;
    private const int MaxSourceBytes = 4 * 1024 * 1024;
    private const int MaxHwirOrRtlBytes = 32 * 1024 * 1024;
    private const int MaxToolBytes = 256 * 1024 * 1024;
    private const int MaxSnapshotBytes = 4 * 1024 * 1024;

    private static readonly IReadOnlyDictionary<string, HwProofLevel> Stages =
        new Dictionary<string, HwProofLevel>(StringComparer.Ordinal)
        {
            ["exact-identity"] = HwProofLevel.SyntaxOnly,
            ["golden-vectors"] = HwProofLevel.Functional,
            ["rtl-simulation"] = HwProofLevel.Functional,
            ["negative-refusal"] = HwProofLevel.SyntaxOnly,
            ["state-transition-contract"] = HwProofLevel.CycleAccurate,
            ["cycle-differential"] = HwProofLevel.CycleAccurate,
            ["formal-equivalence"] = HwProofLevel.Functional,
            ["architectural-retire"] = HwProofLevel.Architectural,
            // Explicit P06 v2 stage spellings. Legacy v0.2 labels remain supported;
            // mixing the profiles cannot reduce the mandatory independent ladder.
            ["SourceIdentity"] = HwProofLevel.SyntaxOnly,
            ["HardwareAdmission"] = HwProofLevel.SyntaxOnly,
            ["CanonicalHwir"] = HwProofLevel.SyntaxOnly,
            ["GoldenVectors"] = HwProofLevel.Functional,
            ["RtlSimulation"] = HwProofLevel.Functional,
            ["BoundedFormal"] = HwProofLevel.Functional,
            ["RtlEquivalence"] = HwProofLevel.Functional,
            ["CycleEquivalence"] = HwProofLevel.CycleAccurate,
            ["RetireTraceEquivalence"] = HwProofLevel.Architectural,
            ["Synthesis"] = HwProofLevel.Functional,
            ["TimingAndArea"] = HwProofLevel.Functional
        };

    private static readonly string[] P06Mandatory =
    [
        "SourceIdentity", "HardwareAdmission", "CanonicalHwir", "GoldenVectors",
        "RtlSimulation", "BoundedFormal", "RtlEquivalence"
    ];

    public static BindingEvidenceGateResult Evaluate(
        HardwareBindingEntry binding, HardwareBindingsLock bindingLock,
        IReadOnlyList<HwEvidenceReference> evidence,
        IBindingEvidenceArtifactReader? reader, IIndependentBindingEvidenceVerifier? verifier)
    {
        if (binding is null)
            return Refuse(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
                "Binding DTO is missing.");
        if (reader is null || verifier is null || ReferenceEquals(reader, verifier))
            return Refuse(BindingEvidenceDiagnosticCodes.MissingIndependentVerifier,
                "Independent artifact reader and distinct independent verifier are required.");

        if (bindingLock is null || evidence is null ||
            binding.Source is null || binding.Hardware is null ||
            binding.Implementation is null || binding.Policy is null ||
            binding.Status == HwBindingStatus.Blocked ||
            binding.Hardware.Kind != "combinational" ||
            binding.Implementation.Kind != "extracted" ||
            binding.Policy.LanguageProfile != CircuitWeaveContractVersions.HardwareProfileScalar ||
            !string.IsNullOrWhiteSpace(binding.Implementation.ProviderId) ||
            !string.IsNullOrWhiteSpace(binding.Implementation.ProviderVersion) ||
            !BindingResolutionDigests.IsSha256(binding.Source.SourceDigest) ||
            !BindingResolutionDigests.IsSha256(binding.Source.SymbolDigest) ||
            binding.Policy.RequiredLadder is null || binding.Policy.RequiredLadder.Count == 0 ||
            binding.Policy.RequiredLadder.Count > MaxEvidenceRecords ||
            binding.Source.ParameterTypes is null ||
            binding.Source.ParameterTypes.Count > 64 ||
            binding.Evidence is null ||
            binding.Evidence.Count > MaxEvidenceRecords ||
            binding.Evidence.Any(x => x is null) ||
            evidence.Count > MaxEvidenceRecords ||
            evidence.Any(x => x is null) ||
            bindingLock.Bindings is null ||
            bindingLock.Bindings.Count > 4096 ||
            bindingLock.Bindings.Any(x => x is null))
            return Refuse(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
                "Binding status, source pins, profile or lock are incomplete.");

        // Freeze all mutable caller collections before computing a lock digest or
        // invoking any untrusted reader/verifier callback.
        binding = BindingResolutionRules.FreezeBinding(binding);
        bindingLock = bindingLock with
        {
            Bindings = Array.AsReadOnly(bindingLock.Bindings
                .Select(x => x with { }).ToArray())
        };
        evidence = Array.AsReadOnly(evidence.ToArray());

        string lockDigest;
        LockedBinding? locked;
        try
        {
            lockDigest = HardwareBindingLockCodec.Sha256(bindingLock);
            locked = bindingLock.Bindings.SingleOrDefault(b => b.BindingId == binding.BindingId);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Refuse(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
                "Lock validation failed (" + ex.GetType().Name + ").");
        }
        if (locked is null || locked.SourceSymbolDigest != binding.Source.SymbolDigest ||
            locked.ImplementationDigest != BindingResolutionDigests.Implementation(binding.Implementation) ||
            locked.Status != binding.Status.ToString().ToLowerInvariant() ||
            !BindingResolutionDigests.IsSha256(locked.SemanticContractDigest) ||
            !BindingResolutionDigests.IsSha256(bindingLock.ManifestDigest) ||
            !BindingResolutionDigests.IsSha256(bindingLock.TargetDigest) ||
            !BindingResolutionDigests.IsSha256(bindingLock.ToolchainDigest))
            return Refuse(BindingEvidenceDiagnosticCodes.InvalidLockOrBinding,
                "Binding is not the exact source/implementation snapshot named in the lock.");

        IReadOnlyList<string> required = binding.Policy.RequiredLadder;
        if (required.Distinct(StringComparer.Ordinal).Count() != required.Count ||
            required.Any(stage => string.IsNullOrWhiteSpace(stage) ||
                !Stages.ContainsKey(stage)))
            return Refuse(BindingEvidenceDiagnosticCodes.UnsupportedLadderStage,
                "Required ladder contains duplicate or unrecognized stage; INT-05 qualification required.");
        // Both profiles are recognized, but an unchecked mixed-profile set is
        // not a route around negative refusal or the formal/EQY P06 obligations.
        bool p06Profile = required.Any(stage => P06Mandatory.Contains(stage, StringComparer.Ordinal));
        bool legacyProfile = required.Any(stage => stage is
            "exact-identity" or "golden-vectors" or "rtl-simulation" or "negative-refusal");
        if (p06Profile && legacyProfile)
            return Refuse(BindingEvidenceDiagnosticCodes.UnsupportedLadderStage,
                "Mixed legacy/P06 stage names are not an accepted evidence profile.");
        string[] mandatory = p06Profile ? P06Mandatory :
            ["exact-identity", "golden-vectors", "rtl-simulation", "negative-refusal"];
        if (mandatory.Any(stage => !required.Contains(stage, StringComparer.Ordinal)))
            return Refuse(BindingEvidenceDiagnosticCodes.MissingLadderStage,
                "Scalar evidence profile omits a mandatory independent verification stage.");

        if (evidence.Count != required.Count || binding.Evidence is null ||
            binding.Evidence.Count != evidence.Count ||
            binding.Evidence.Any(x => x is null ||
                string.IsNullOrWhiteSpace(x.EvidenceId)) ||
            evidence.Any(x => x is null ||
                string.IsNullOrWhiteSpace(x.EvidenceId) ||
                !Enum.IsDefined(x.Level)) ||
            evidence.Select(x => x.EvidenceId).Distinct(StringComparer.Ordinal).Count() != evidence.Count ||
            binding.Evidence.Select(x => x.EvidenceId)
                .Distinct(StringComparer.Ordinal).Count() != binding.Evidence.Count)
            return Refuse(BindingEvidenceDiagnosticCodes.DuplicateOrMissingEvidence,
                "Exactly one independently verified reference per mandatory stage is required.");

        HashSet<string> stagesSeen = new HashSet<string>(StringComparer.Ordinal);
        foreach (HwEvidenceReference? reference in evidence.OrderBy(x => x.EvidenceId, StringComparer.Ordinal))
        {
            HardwareBindingEvidence? declared = binding.Evidence.SingleOrDefault(x => x.EvidenceId == reference.EvidenceId);
            if (declared is null || declared.Digest != reference.Digest ||
                !LevelMatches(declared.Level, reference.Level) ||
                !BindingResolutionDigests.IsSha256(reference.Digest) ||
                !BindingResolutionDigests.IsSha256(reference.SourceDigest) ||
                !BindingResolutionDigests.IsSha256(reference.HwirDigest) ||
                !BindingResolutionDigests.IsSha256(reference.RtlDigest) ||
                !BindingResolutionDigests.IsSha256(reference.ToolchainDigest))
                return Refuse(BindingEvidenceDiagnosticCodes.StaleEvidence,
                    "Evidence reference does not match manifest evidence identity and SHA-256 pins.");

            IndependentBindingEvidence? packet;
            try { packet = reader.Read(reference); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return Refuse(BindingEvidenceDiagnosticCodes.ReaderOrVerifierFailure,
                    "Artifact reader failed (" + ex.GetType().Name + ").");
            }

            if (packet is null)
                return Refuse(BindingEvidenceDiagnosticCodes.InvalidPayload,
                    "Evidence reader returned no immutable artifact bytes.");
            if (!Within(packet.Payload, MaxPayloadBytes) ||
                !Within(packet.SourceFile, MaxSourceBytes) ||
                !Within(packet.HwirArtifact, MaxHwirOrRtlBytes) ||
                !Within(packet.RtlArtifact, MaxHwirOrRtlBytes) ||
                !Within(packet.ToolBinary, MaxToolBytes) ||
                !Within(packet.CanonicalManifestBytes, MaxSnapshotBytes) ||
                !Within(packet.CanonicalLockBytes, MaxSnapshotBytes) ||
                packet.DeterministicInputs is null ||
                packet.DeterministicInputs.Count > MaxDeterministicInputs)
                return Refuse(BindingEvidenceDiagnosticCodes.InvalidPayload,
                    "Evidence exceeds bounded artifact/input budgets or contains missing raw bytes.");
            // Freeze all reader-owned byte buffers before hashing and invoking an authority.
            packet = packet with
            {
                Payload = packet.Payload.ToArray(),
                CanonicalManifestBytes = packet.CanonicalManifestBytes.ToArray(),
                CanonicalLockBytes = packet.CanonicalLockBytes.ToArray(),
                SourceFile = Copy(packet.SourceFile),
                HwirArtifact = Copy(packet.HwirArtifact),
                RtlArtifact = Copy(packet.RtlArtifact),
                ToolBinary = Copy(packet.ToolBinary),
                DeterministicInputs = Array.AsReadOnly(packet.DeterministicInputs
                    .Select(x => x is null ? null! : x with { }).ToArray())
            };
            if (packet.EvidenceId != reference.EvidenceId ||
                string.IsNullOrWhiteSpace(packet.Stage) ||
                !Stages.TryGetValue(packet.Stage, out HwProofLevel minimum) ||
                !required.Contains(packet.Stage, StringComparer.Ordinal))
                return Refuse(BindingEvidenceDiagnosticCodes.MissingLadderStage,
                    "Evidence stage is missing or was not required by the binding.");
            if (!stagesSeen.Add(packet.Stage))
                return Refuse(BindingEvidenceDiagnosticCodes.DuplicateOrMissingEvidence,
                    "A mandatory evidence stage appears more than once.");
            if (reference.Level < minimum)
                return Refuse(BindingEvidenceDiagnosticCodes.MissingLadderStage,
                    "Proof level is below the required independent ladder stage.");

            if (!BindingResolutionDigests.IsSha256(packet.PayloadDigest) ||
                packet.Payload.IsEmpty || packet.PayloadDigest != reference.Digest ||
                packet.PayloadDigest != BindingResolutionDigests.Sha256(packet.Payload.Span) ||
                packet.PayloadPath != "evidence/sha256/" + packet.PayloadDigest)
                return Refuse(BindingEvidenceDiagnosticCodes.InvalidPayload,
                    "Raw evidence bytes or immutable content-addressed path do not match the SHA-256.");

            if (!BindingResolutionDigests.Matches(packet.SourceFile) ||
                !BindingResolutionDigests.Matches(packet.HwirArtifact) ||
                !BindingResolutionDigests.Matches(packet.RtlArtifact) ||
                !BindingResolutionDigests.Matches(packet.ToolBinary) ||
                packet.SourceFile.Sha256 != reference.SourceDigest ||
                packet.HwirArtifact.Sha256 != reference.HwirDigest ||
                packet.RtlArtifact.Sha256 != reference.RtlDigest ||
                packet.ToolBinary.Sha256 != packet.ToolDigest)
                return Refuse(BindingEvidenceDiagnosticCodes.InvalidPayload,
                    "Source/HWIR/RTL/executable tool bytes fail their independent SHA-256 pins.");

            if (!SnapshotMatches(packet, binding, bindingLock, lockDigest))
                return Refuse(BindingEvidenceDiagnosticCodes.StaleEvidence,
                    "Manifest/lock/target bytes or binding policy do not match the pinned snapshot.");

            if (string.IsNullOrWhiteSpace(packet.Origin) ||
                string.IsNullOrWhiteSpace(packet.ToolId) ||
                string.IsNullOrWhiteSpace(packet.ToolVersion) ||
                !BindingResolutionDigests.IsSha256(packet.ToolDigest))
                return Refuse(BindingEvidenceDiagnosticCodes.MissingProvenance,
                    "Evidence origin, exact tool version and binary digest are mandatory.");

            if (packet.BindingId != binding.BindingId ||
                packet.ManifestDigest != bindingLock.ManifestDigest ||
                packet.LockDigest != lockDigest ||
                packet.TargetDigest != bindingLock.TargetDigest ||
                packet.SourceDigest != reference.SourceDigest ||
                packet.SourceDigest != binding.Source.SourceDigest ||
                packet.SourceSymbolDigest != locked.SourceSymbolDigest ||
                packet.SemanticContractDigest != locked.SemanticContractDigest ||
                packet.ImplementationDigest != locked.ImplementationDigest ||
                packet.HwirDigest != reference.HwirDigest ||
                packet.RtlDigest != reference.RtlDigest ||
                packet.ToolchainDigest != reference.ToolchainDigest ||
                packet.ToolchainDigest != bindingLock.ToolchainDigest ||
                !InputsMatch(packet, reference, bindingLock, locked, lockDigest))
                return Refuse(BindingEvidenceDiagnosticCodes.StaleEvidence,
                    "Source/HWIR/RTL/tool/target/lock/semantic inputs changed or were omitted.");

            IndependentEvidenceReceipt? receipt;
            try { receipt = verifier.Verify(binding, bindingLock, reference, packet); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return Refuse(BindingEvidenceDiagnosticCodes.ReaderOrVerifierFailure,
                    "Independent verifier failed (" + ex.GetType().Name + ").");
            }
            if (receipt is null || !receipt.Passed ||
                string.IsNullOrWhiteSpace(receipt.VerifierId) ||
                string.IsNullOrWhiteSpace(receipt.VerifierOrigin) ||
                receipt.VerifierId == packet.ToolId ||
                receipt.VerifierOrigin == packet.Origin ||
                receipt.EvidenceId != packet.EvidenceId ||
                receipt.Stage != packet.Stage ||
                receipt.PayloadDigest != packet.PayloadDigest ||
                receipt.LockDigest != packet.LockDigest ||
                receipt.TargetDigest != packet.TargetDigest ||
                receipt.ToolDigest != packet.ToolDigest ||
                receipt.ToolVersion != packet.ToolVersion)
                return Refuse(BindingEvidenceDiagnosticCodes.IndependentVerificationFailed,
                    "Independent verifier rejected or did not attest the exact evidence bytes and provenance.");
        }

        if (!required.All(stagesSeen.Contains))
            return Refuse(BindingEvidenceDiagnosticCodes.MissingLadderStage,
                "One or more mandatory independently verified stages were skipped.");

        // This only establishes linked evidence references; it does NOT promote candidate RTL
        // to accepted RTL, claim formal equivalence, or issue a signature.
        return new BindingEvidenceGateResult(HwAdmissionVerdict.Admitted, []);
    }

    private static bool Within(ReadOnlyMemory<byte> bytes, int limit) =>
        bytes.Length > 0 && bytes.Length <= limit;

    private static bool Within(VerifiedBindingArtifact? artifact, int limit) =>
        artifact is not null && Within(artifact.Bytes, limit);

    private static VerifiedBindingArtifact Copy(VerifiedBindingArtifact value) =>
        value is null ? new VerifiedBindingArtifact("", ReadOnlyMemory<byte>.Empty) :
        value with { Bytes = value.Bytes.ToArray() };

    private static bool SnapshotMatches(IndependentBindingEvidence packet,
        HardwareBindingEntry binding, HardwareBindingsLock bindingLock, string lockDigest)
    {
        if (packet.Target is null || packet.Target.Name != binding.Policy.Target ||
            packet.Target.ToolchainDigest != bindingLock.ToolchainDigest ||
            BindingResolutionDigests.Target(packet.Target) != bindingLock.TargetDigest ||
            packet.CanonicalManifestBytes.IsEmpty || packet.CanonicalLockBytes.IsEmpty ||
            packet.CanonicalManifestBytes.Length > MaxSnapshotBytes ||
            packet.CanonicalLockBytes.Length > MaxSnapshotBytes)
            return false;
        try
        {
            string manifestJson = new UTF8Encoding(false, true).GetString(
                packet.CanonicalManifestBytes.Span);
            string lockJson = new UTF8Encoding(false, true).GetString(packet.CanonicalLockBytes.Span);
            if (manifestJson != HardwareManifestCodec.CanonicalJson(
                    HardwareManifestCodec.Parse(manifestJson)) ||
                lockJson != HardwareBindingLockCodec.CanonicalJson(bindingLock) ||
                BindingResolutionDigests.Sha256(packet.CanonicalLockBytes.Span) != lockDigest)
                return false;

            HardwareBindingsManifest manifest = HardwareManifestCodec.Parse(manifestJson);
            if (HardwareManifestCodec.Sha256(manifest) != bindingLock.ManifestDigest ||
                HardwareBindingLockCodec.ComputeToolchainDigest(manifest) !=
                    bindingLock.ToolchainDigest ||
                manifest.Toolchain.HardwareLanguageProfile != binding.Policy.LanguageProfile ||
                manifest.Toolchain.Backend != packet.Target.Backend)
                return false;
            HardwareBindingEntry? declared = manifest.Bindings.SingleOrDefault(x => x.BindingId == binding.BindingId);
            return declared is not null &&
                JsonSerializer.Serialize(declared) == JsonSerializer.Serialize(binding);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    private static bool InputsMatch(IndependentBindingEvidence packet,
        HwEvidenceReference reference, HardwareBindingsLock bindingLock,
        LockedBinding locked, string lockDigest)
    {
        if (packet.DeterministicInputs is null ||
            packet.DeterministicInputs.Any(i => i is null || string.IsNullOrWhiteSpace(i.Name) ||
                !BindingResolutionDigests.IsSha256(i.Sha256)) ||
            packet.DeterministicInputs.Select(i => i.Name)
                .Distinct(StringComparer.Ordinal).Count() != packet.DeterministicInputs.Count ||
            !packet.DeterministicInputs.Select(i => i.Name)
                .SequenceEqual(packet.DeterministicInputs.Select(i => i.Name)
                    .Order(StringComparer.Ordinal), StringComparer.Ordinal))
            return false;

        Dictionary<string, string> values = packet.DeterministicInputs.ToDictionary(i => i.Name, i => i.Sha256,
            StringComparer.Ordinal);
        Dictionary<string, string> anchors = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["source"] = reference.SourceDigest,
            ["source-symbol"] = locked.SourceSymbolDigest,
            ["hwir"] = reference.HwirDigest,
            ["rtl"] = reference.RtlDigest,
            ["toolchain"] = bindingLock.ToolchainDigest,
            ["tool"] = packet.ToolDigest,
            ["target"] = bindingLock.TargetDigest,
            ["lock"] = lockDigest,
            ["manifest"] = bindingLock.ManifestDigest,
            ["semantic-contract"] = locked.SemanticContractDigest,
            ["implementation"] = locked.ImplementationDigest
        };
        return anchors.All(item => values.TryGetValue(item.Key, out string? actual) &&
            actual == item.Value);
    }

    private static bool LevelMatches(string declared, HwProofLevel level) =>
        declared == level.ToString().ToLowerInvariant() ||
        declared == level.ToString() ||
        (level == HwProofLevel.SyntaxOnly && declared == "syntax-only") ||
        (level == HwProofLevel.CycleAccurate && declared == "cycle-accurate");

    private static BindingEvidenceGateResult Refuse(string code, string message) =>
        new(HwAdmissionVerdict.Refused,
            [new HwDiagnostic(code, HwDiagnosticSeverity.Error, message)]);
}
