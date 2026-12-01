using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Cli;

/// <summary>Verifies signed zero-output observations before semantic request creation admits them.</summary>
internal static class CSharpHlsGeneratorAttestationVerifierV1
{
    private const int MaximumPublicKeyBytes = 16 * 1024;

    /// <summary>
    /// Returns true when every analyzer-bearing compilation either has captured generated source bytes
    /// or has an externally trusted, signed observation that produced exactly zero sources.
    /// </summary>
    public static bool HasUnconfirmedAnalyzerOutputs(CSharpHlsSnapshotV1 snapshot,
        CSharpHlsGeneratorAttestationTrustV1? trust)
    {
        if (snapshot is null) return true;
        if (RequiresZeroOutputConfirmation(snapshot.GeneratorInputs, snapshot.GeneratedSources))
        {
            if (!VerifyZeroOutput(snapshot.GeneratorObservation, snapshot.GeneratorAttestation,
                    snapshot.GeneratedSources, trust))
                return true;
        }

        return (snapshot.ProjectReferences ?? []).Any(node => node is null ||
            HasUnconfirmedAnalyzerOutputs(node, trust));
    }

    private static bool HasUnconfirmedAnalyzerOutputs(CSharpHlsProjectNodeSnapshotV1 node,
        CSharpHlsGeneratorAttestationTrustV1? trust)
    {
        if (RequiresZeroOutputConfirmation(node.GeneratorInputs, node.GeneratedSources) &&
            !VerifyZeroOutput(node.GeneratorObservation, node.GeneratorAttestation,
                node.GeneratedSources, trust))
            return true;

        return (node.ProjectReferences ?? []).Any(child => child is null ||
            HasUnconfirmedAnalyzerOutputs(child, trust));
    }

    private static bool RequiresZeroOutputConfirmation(CSharpHlsGeneratorInputCaptureV1? inputs,
        IReadOnlyList<CSharpHlsGeneratedSourceV1>? generatedSources) =>
        inputs?.Analyzers is { Count: > 0 } && generatedSources is not { Count: > 0 };

    private static bool VerifyZeroOutput(CSharpHlsGeneratorObservationV1? observation,
        RoslynGeneratorExecutionAttestationV1? attestation,
        IReadOnlyList<CSharpHlsGeneratedSourceV1>? generatedSources,
        CSharpHlsGeneratorAttestationTrustV1? trust)
    {
        if (observation is not { GeneratedSourceCount: 0 } || generatedSources is { Count: > 0 } ||
            attestation is null || trust is null || trust.PublicKeyPem is not { Length: > 0 and <= MaximumPublicKeyBytes } ||
            trust.KeyId is not { Length: > 0 and <= 128 } || !IsSha256(trust.PublicKeySha256) ||
            !IsSha256(observation.InputSnapshotSha256) || !IsSha256(observation.SandboxRequestSha256) ||
            !IsSha256(attestation.RequestDocumentSha256))
            return false;

        try
        {
            // Zero output has no generated-source payload rows. Keep the signed evidence state and
            // both observer digests exactly as captured; serialization enforces canonical field order.
            CSharpHlsGeneratedSourceManifestV1 manifest = new(
                CSharpHlsGeneratedSourceManifestV1.SchemaId,
                observation.InputSnapshotSha256,
                observation.SandboxRequestSha256,
                observation.Evidence,
                observation.Execution,
                []);
            byte[] manifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(manifest);
            byte[] publicKeyPem = trust.PublicKeyPem.ToArray();
            return RoslynGeneratorExecutionAttestationV1Codec.VerifyBound(attestation,
                trust.KeyId, publicKeyPem, trust.PublicKeySha256,
                attestation.RequestDocumentSha256, observation.SandboxRequestSha256,
                observation.InputSnapshotSha256, manifestBytes, expectedGeneratedSourceCount: 0,
                now: DateTimeOffset.UtcNow);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or
            FormatException or CryptographicException or JsonException)
        {
            return false;
        }
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
