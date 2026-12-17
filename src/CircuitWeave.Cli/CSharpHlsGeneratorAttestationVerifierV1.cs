using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Cli;

/// <summary>One node-local manifest reconstruction for capture binding and compilation.</summary>
internal static class CSharpHlsGeneratorAttestationVerifierV1
{
    private sealed record Node(CSharpHlsGeneratorInputCaptureV1? Inputs,
        IReadOnlyList<CSharpHlsGeneratedSourceV1>? Outputs, CSharpHlsGeneratorObservationV1? Observation,
        RoslynGeneratorExecutionAttestationV1? Attestation, IReadOnlyList<CSharpHlsSnapshotFileV1> Files);

    private static IEnumerable<Node> Nodes(CSharpHlsSnapshotV1 root, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        yield return new(root.GeneratorInputs, root.GeneratedSources, root.GeneratorObservation,
            root.GeneratorAttestation, root.Sources);
        const int maximum = CircuitWeave.Frontend.Roslyn.RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes;
        int remaining = maximum;
        var pending = new Queue<CSharpHlsProjectNodeSnapshotV1>();
        void Enqueue(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> children)
        {
            if (children.Count > remaining)
                throw new InvalidDataException("Generator receipt graph exceeds the project-node limit.");
            remaining -= children.Count;
            foreach (var child in children) pending.Enqueue(child);
        }
        Enqueue(root.ProjectReferences ?? []);
        while (pending.TryDequeue(out var node))
        {
            token.ThrowIfCancellationRequested();
            if (node is null || node.ProjectReferences is null)
                throw new InvalidDataException("Missing captured project or child list.");
            yield return new(node.GeneratorInputs, node.GeneratedSources, node.GeneratorObservation,
                node.GeneratorAttestation, node.Sources);
            Enqueue(node.ProjectReferences);
        }
    }

    // Mirrors the captured-request writer. A structural check alone cannot authorize execution.
    internal static bool HasExactReceiptCoverage(CSharpHlsSnapshotV1 snapshot, CancellationToken token = default)
    {
        var receipts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return Nodes(snapshot, token).All(node => Covered(node, receipts));
    }

    private static bool Covered(Node node, HashSet<string> receipts)
    {
        bool analyzers = node.Inputs?.Analyzers is { Count: > 0 };
        if (!analyzers && (node.Outputs is { Count: > 0 } || node.Observation is not null)) return false;
        if (analyzers != (node.Attestation is not null)) return false;
        if (node.Attestation is not { } signed) return true;
        return signed.IsolationReceiptSha256 is { Length: 64 } receipt && receipt.All(char.IsAsciiHexDigit) &&
            receipts.Add(receipt) && signed.GeneratedSourceCount == (node.Outputs?.Count ?? 0) &&
            (node.Outputs is { Count: > 0 } ? node.Observation is null :
                node.Observation is { GeneratedSourceCount: 0 });
    }

    // The optional, independently supplied root document never supplies a trust key.
    // The caller must still run HasUnconfirmedAnalyzerOutputs on the complete graph.
    internal static bool MatchesRootDocument(CSharpHlsSnapshotV1 snapshot, ReadOnlySpan<byte> bytes,
        string expectedSha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (snapshot.GeneratorAttestation is not { } signed ||
            !string.Equals(signed.RequestDocumentSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
            return false;
        var request = RoslynGeneratorSandboxRequestJsonV2.Read(bytes, expectedSha256);
        token.ThrowIfCancellationRequested();
        return request.RequestDigest == signed.RequestDigest;
    }

    public static bool HasUnconfirmedAnalyzerOutputs(CSharpHlsSnapshotV1 snapshot,
        CSharpHlsGeneratorAttestationTrustV1? trust, bool pinnedCapture = true, CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (snapshot is null) return true;
            var receipts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            byte[]? key = trust?.PublicKeyPem is { Length: > 0 and <= 16384 } bytes ? bytes.ToArray() : null;
            foreach (var node in Nodes(snapshot, token))
            {
                token.ThrowIfCancellationRequested();
                if (pinnedCapture && !Covered(node, receipts)) return true;
                if (node.Attestation is not { } signed)
                {
                    if (node.Inputs?.Analyzers is { Count: > 0 } && node.Outputs is not { Count: > 0 }) return true;
                    continue;
                }
                if (key is null || trust is not { KeyId.Length: > 0 and <= 128, PublicKeySha256.Length: 64 } ||
                    node.Files is null || node.Outputs is { Count: > CSharpHlsGeneratedSourceManifestV1.MaxSources } ||
                    signed.GeneratedSourceCount != (node.Outputs?.Count ?? 0)) return true;
                var outputs = node.Outputs ?? [];
                if (outputs.Any(row => row is null) || node.Files.Any(row => row is null)) return true;
                var observation = node.Observation;
                if (outputs.Count == 0)
                {
                    if (observation is not { GeneratedSourceCount: 0 }) return true;
                }
                else
                {
                    if (observation is not null) return true;
                    var first = outputs[0];
                    observation = new(first.InputSnapshotSha256, first.SandboxRequestSha256, outputs.Count,
                        first.Evidence, first.Execution);
                }
                if (observation.InputSnapshotSha256 != signed.InputSnapshotSha256 ||
                    observation.SandboxRequestSha256 != signed.RequestDigest) return true;
                var files = node.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
                if (node.Inputs?.Analyzers is not { Count: > 0 } captured) return true;
                var analyzers = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var analyzer in captured)
                {
                    token.ThrowIfCancellationRequested();
                    if (analyzer is null || string.IsNullOrEmpty(analyzer.Path) ||
                        !analyzers.TryAdd(analyzer.Path, analyzer.Sha256)) return true;
                }
                var entries = new List<CSharpHlsGeneratedSourceEntryV1>(outputs.Count);
                foreach (var row in outputs.OrderBy(r => r.Path, StringComparer.Ordinal))
                {
                    token.ThrowIfCancellationRequested();
                    if (row.InputSnapshotSha256 != observation.InputSnapshotSha256 ||
                        row.SandboxRequestSha256 != observation.SandboxRequestSha256 ||
                        row.Evidence != observation.Evidence || row.Execution != observation.Execution ||
                        !files.TryGetValue(row.Path, out var file) || file.Sha256 != row.Sha256 ||
                        file.Base64 is null || !analyzers.TryGetValue(row.AnalyzerPath, out var pin) ||
                        pin != row.AnalyzerSha256) return true;
                    entries.Add(new(row.Path, row.HintName, row.GeneratorTypeIdentity, row.AnalyzerPath,
                        row.AnalyzerSha256, row.Sha256, file.Base64));
                }
                var manifest = new CSharpHlsGeneratedSourceManifestV1(CSharpHlsGeneratedSourceManifestV1.SchemaId,
                    observation.InputSnapshotSha256, observation.SandboxRequestSha256, observation.Evidence,
                    observation.Execution, entries);
                token.ThrowIfCancellationRequested();
                if (!RoslynGeneratorExecutionAttestationV1Codec.VerifyBound(signed, trust.KeyId, key,
                    trust.PublicKeySha256, signed.RequestDocumentSha256, observation.SandboxRequestSha256,
                    observation.InputSnapshotSha256, CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(manifest),
                    entries.Count, DateTimeOffset.UtcNow)) return true;
            }
            return false;
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or
            FormatException or CryptographicException or JsonException)
        {
            return true;
        }
    }
}
