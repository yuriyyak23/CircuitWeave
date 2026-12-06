using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Joins successful exact Roslyn extraction evidence to the prototype binding.</summary>
public static class PrototypeCandidateBindingFactoryV2
{
    /// <summary>
    /// Create a CandidateOnly binding from a successful Roslyn extraction. Snapshot
    /// and request digests must be computed from the actual captured byte artifacts.
    /// </summary>
    public static PrototypeCandidateBindingV2 Create(PrototypeRoslynCandidateResult result,
        string sourceSnapshotSha256, string requestSha256, string producerIdentity,
        ReadOnlySpan<byte> sourceBytes)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Status != "CandidateOnly" || result.SourceRevision != "NotEstablished" ||
            result.ProvenanceGaps is null ||
            !result.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal) ||
            result.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
            result.Extraction.CandidateDesign is not { } design ||
            result.Extraction.Admission.Symbol is not { } identity ||
            result.Extraction.Admission.TypedBodyDigest is not { } candidateDigest)
            throw Refuse("A successful prototype Roslyn extraction with an explicit commit gap is required.");

        // Roslyn hashes decoded syntax text while the binding separately preserves
        // raw snapshot bytes (which may include a UTF-8 BOM).
        string decodedSource = System.Text.Encoding.UTF8.GetString(sourceBytes);
        if (decodedSource.Length > 0 && decodedSource[0] == '\uFEFF') decodedSource = decodedSource[1..];
        string decodedSourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
            Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(decodedSource, path: identity.Path));
        if (identity.Commit != "NotEstablished" || identity.SourceDigest != decodedSourceDigest)
            throw Refuse("Captured raw source bytes do not match the selected Roslyn source digest.");

        HwPrototypeValidationResult validation = new FailClosedHardwareIrValidator()
            .ValidatePrototypeCandidate(design);
        if (!validation.Accepted || validation.Validated is not { } candidate ||
            candidate.CandidateDesignDigest != candidateDigest)
            throw Refuse("Extracted candidate design no longer matches its prototype validation digest.");

        string signature = identity.Member + "(" + string.Join(",", identity.ParameterTypes) + "):" + identity.ReturnType;
        return PrototypeCandidateBindingV2Codec.Create(candidate, sourceSnapshotSha256,
            requestSha256, producerIdentity, identity.Path.Replace('\\', '/'),
            identity.DeclaringType, signature, sourceBytes, identity.SymbolDigest ?? "");
    }

    private static HwCanonicalException Refuse(string message) => new("HWI0411", message);
}
