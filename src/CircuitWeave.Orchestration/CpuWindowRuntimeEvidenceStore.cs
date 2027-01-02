using System.Security.Cryptography;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Orchestration;

/// <summary>Local diagnostic storage for a separately checked CPU runtime receipt.</summary>
public static class CpuWindowRuntimeEvidenceStore
{
    private const int MaximumReceiptBytes = 16 * 1024;

    private static void RequireGraph(CompilerStageGraph actual, CompilerStageGraph expected)
    {
        actual.Validate();
        expected.Validate();
        if (actual.Keys.Length != expected.Keys.Length || actual.Keys.Where((key, index) =>
            key.Step != expected.Keys[index].Step || key.Digest != expected.Keys[index].Digest ||
            !key.Dependencies.SequenceEqual(expected.Keys[index].Dependencies, StringComparer.Ordinal)).Any())
            throw new InvalidDataException("CPU runtime evidence stage lineage differs from the pinned graph.");
    }

    /// <summary>
    /// Binds a caller-checked receipt to the exact retained CPU pair. This stores diagnostic
    /// evidence only; it does not replay the runtime or grant publication authority.
    /// Use the overload with a checked UTC deadline to retain or reopen evidence.
    /// </summary>
    public static (CompilerStageKey Key, string? ManifestSha256) Bind(CompilerStageStore store,
        CpuWindowCheckpointHandle checkpoint, CompilerStageGraph parent, byte[] receiptBytes,
        string receiptSha256, string contextSha256, bool retain, string? openEvidenceManifest,
        CancellationToken token) =>
        Bind(store, checkpoint, parent, receiptBytes, receiptSha256, contextSha256, retain,
            openEvidenceManifest, null, token);

    public static (CompilerStageKey Key, string? ManifestSha256) Bind(CompilerStageStore store,
        CpuWindowCheckpointHandle checkpoint, CompilerStageGraph parent, byte[] receiptBytes,
        string receiptSha256, string contextSha256, bool retain, string? openEvidenceManifest,
        DateTimeOffset? checkedDeadlineUtc, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(checkpoint);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(receiptBytes);
        token.ThrowIfCancellationRequested();
        if ((retain || openEvidenceManifest is not null) && checkedDeadlineUtc is null)
            throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-RECEIPT-CONTEXT",
                "Retaining or reopening local runtime evidence requires a checked UTC deadline.");
        void CheckDeadline()
        {
            token.ThrowIfCancellationRequested();
            if (checkedDeadlineUtc is { } deadline && (deadline.Offset != TimeSpan.Zero || deadline <= DateTimeOffset.UtcNow))
                throw new VerificationRefusal(
                    "FG-CPU-WINDOW-RUNTIME-RECEIPT-EXPIRED", "The receipt context expired before local evidence commit.");
        }
        CheckDeadline();
        if (store.RequireRetainedOwnership || store.HasExternalRetention)
            throw new InvalidDataException("CPU runtime evidence requires a local diagnostic store without Host custody.");
        if (retain && openEvidenceManifest is not null)
            throw new InvalidDataException("Retain and open of CPU runtime evidence are mutually exclusive.");
        if (receiptBytes.Length is < 1 or > MaximumReceiptBytes ||
            !CompilerStageGraph.Digest(receiptSha256) || !CompilerStageGraph.Digest(contextSha256) ||
            !CompilerStageGraph.Digest(checkpoint.ManifestSha256) ||
            openEvidenceManifest is not null && !CompilerStageGraph.Digest(openEvidenceManifest))
            throw new InvalidDataException("CPU runtime evidence requires bounded bytes and canonical SHA-256 pins.");

        // Freeze before hashing so the caller cannot mutate the bytes subsequently retained.
        byte[] receipt = receiptBytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(receipt)) != receiptSha256)
            throw new InvalidDataException("CPU runtime receipt differs from its pinned SHA-256.");

        parent.Validate();
        CompilerStep[] expected = [CompilerStep.Semantic, CompilerStep.Bir, CompilerStep.Architecture,
            CompilerStep.Schedule, CompilerStep.Hwir, CompilerStep.Rtl];
        if (!parent.Keys.Select(key => key.Step).SequenceEqual(expected))
            throw new InvalidDataException("CPU runtime evidence requires the six-stage CPU parent.");

        // Reopen the CPU checkpoint against its independent pins and rebuild its graph.
        _ = CpuWindowCheckpointStore.OpenWithGraph(store, checkpoint.ManifestSha256, checkpoint.Pins,
            out CompilerStageGraph retainedParent, token);
        RequireGraph(retainedParent, parent);
        CompilerStageGraph evidence = parent.Add(CompilerStep.RuntimeEvidence, new
        {
            Contract = "cw.cpu-window-runtime-evidence/v1", checkpoint.ManifestSha256, receiptSha256, contextSha256
        }, CompilerStep.Rtl);
        CompilerStageKey key = evidence.Keys[^1];
        CheckDeadline();
        string? address = retain ? store.Retain(evidence, receipt, token, CheckDeadline) : openEvidenceManifest;
        if (address is not null)
        {
            var reopened = store.Open(address, token);
            RequireGraph(reopened.Graph, evidence);
            if (!reopened.Payload.AsSpan().SequenceEqual(receipt) ||
                Convert.ToHexStringLower(SHA256.HashData(reopened.Payload)) != receiptSha256)
                throw new InvalidDataException("Retained CPU runtime receipt differs from the pinned bytes.");
            CpuWindowCheckpointStore.Recheck(store, address, token);
        }
        CpuWindowCheckpointStore.Recheck(store, checkpoint.ManifestSha256, token);
        CheckDeadline();
        return (key, address);
    }
}
