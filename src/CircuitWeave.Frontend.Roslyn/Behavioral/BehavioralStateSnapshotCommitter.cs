using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed record BehavioralStateSnapshotValue(BehavioralScalarType Type, int Version, ulong Bits);

internal sealed record BehavioralStateSnapshotWrite(string State, int InputVersion, int OutputVersion,
    BehavioralScalarType Type, ulong Bits);

internal sealed record BehavioralStateResultValue(int Ordinal, BehavioralScalarType Type, ulong Bits);

internal sealed record BehavioralStateSnapshotEvaluationResult(bool Accepted, string? RefusalReason,
    string? ReturnBlockId, IReadOnlyList<BehavioralStateResultValue>? Results);

internal sealed record BehavioralStateSnapshotCommitResult(
    ImmutableDictionary<string, BehavioralStateSnapshotValue> Snapshot, string? Refusal)
{
    public bool Accepted => Refusal is null;
}

/// <summary>
/// Applies a bounded edge commit against one immutable pre-edge snapshot.
/// This diagnostic primitive does not define clocks, reset/enable priority, or fault recovery.
/// </summary>
internal static class BehavioralStateSnapshotCommitter
{
    /// <summary>
    /// Commits the selected return values of an already bound typed BIR state transition.
    /// This is a diagnostic transaction adapter; it assigns no clock or timing semantics.
    /// </summary>
    public static BehavioralStateSnapshotCommitResult TryCommitReturn(
        BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot,
        string returnBlockId,
        IReadOnlyList<BehavioralStateResultValue> results)
    {
        BehavioralStateSnapshotCommitResult Refuse(string reason) => new(
            ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal),
            reason);

        if (function is null || snapshot is null || string.IsNullOrWhiteSpace(returnBlockId) || results is null ||
            function.Results is null || function.StateCommits is null || function.Body?.Blocks is null ||
            function.Body.Blocks.Count == 0 || !BehavioralStateTransitionEventProjector.Project(function).Accepted)
            return Refuse("A validated typed state boundary, snapshot, return block, and result set are required.");

        BehavioralFunctionBodyBlock? returnBlock = function.Body.Blocks.SingleOrDefault(block =>
            StringComparer.Ordinal.Equals(block.Id, returnBlockId));
        if (returnBlock is null || returnBlock.TerminatorKind != BehavioralTerminatorKind.Return ||
            results.Count != function.Results.Count)
            return Refuse("The selected block must be a return site with the complete typed result set.");

        var valuesByOrdinal = new Dictionary<int, BehavioralStateResultValue>();
        foreach (BehavioralStateResultValue? result in results)
            if (result is null || result.Ordinal < 0 || result.Type is null ||
                result.Ordinal >= function.Results.Count || result.Type != function.Results[result.Ordinal].Type ||
                !FitsWidth(result.Bits, result.Type.Width) || !valuesByOrdinal.TryAdd(result.Ordinal, result))
                return Refuse("A selected return result has an invalid ordinal, type, width, or duplicate identity.");
        if (!valuesByOrdinal.Keys.Order().SequenceEqual(Enumerable.Range(0, function.Results.Count)))
            return Refuse("The selected return result ordinals are incomplete.");

        var writes = new List<BehavioralStateSnapshotWrite>(function.StateCommits.Count);
        foreach (BehavioralStateEffects? effects in function.StateCommits)
        {
            if (effects?.Target is not { } target || effects.Reads is null || effects.Write?.Incoming is null ||
                target.CurrentVersion == int.MaxValue || effects.Write.Version != target.CurrentVersion + 1)
                return Refuse("A typed state target or its next version is invalid.");
            foreach (BehavioralReadState read in effects.Reads)
                if (!snapshot.TryGetValue(read.State, out BehavioralStateSnapshotValue? readValue) ||
                    readValue is null || readValue.Type != read.Type || readValue.Version != read.Version)
                    return Refuse("A BIR state read does not match the typed pre-transition snapshot.");
            BehavioralFunctionResultSelector[] selected = effects.Write.Incoming.Where(selector =>
                selector is not null && (selector.BlockId == returnBlock.Id ||
                    selector.BlockId is null && function.Body.Blocks.Count == 1)).ToArray();
            if (selected.Length != 1 || !valuesByOrdinal.TryGetValue(selected[0].ResultOrdinal,
                    out BehavioralStateResultValue? value) || selected[0].Value != returnBlock.ReturnValues
                    .ElementAtOrDefault(selected[0].ResultOrdinal) || value.Type != target.Type ||
                effects.Write.State != target.Id || effects.Write.Type != target.Type)
                return Refuse("A return selector does not match the selected typed result and state target.");
            writes.Add(new(target.Id, target.CurrentVersion, target.CurrentVersion + 1, target.Type, value.Bits));
        }

        if (writes.Count != function.StateCommits.Count)
            return Refuse("The selected return did not produce every declared state write.");
        return TryCommit(snapshot, writes);
    }

    public static BehavioralStateSnapshotCommitResult TryCommit(
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot,
        IReadOnlyList<BehavioralStateSnapshotWrite> writes)
    {
        BehavioralStateSnapshotCommitResult Refuse(string reason) => new(
            ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal),
            reason);

        if (snapshot is null || writes is null)
            return Refuse("Snapshot and write collections are required.");

        if (snapshot.Count is < 1 or > 16 || writes.Count > 16)
            return Refuse("A snapshot commit must contain one to sixteen states and no more than sixteen writes.");

        var current = ImmutableDictionary.CreateBuilder<string, BehavioralStateSnapshotValue>(StringComparer.Ordinal);
        foreach ((string? id, BehavioralStateSnapshotValue? value) in snapshot)
        {
            if (string.IsNullOrWhiteSpace(id) || value is null || value.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(value.Type) || value.Version < 0 ||
                !FitsWidth(value.Bits, value.Type.Width) || !current.TryAdd(id, value))
                return Refuse("The pre-edge snapshot contains a malformed or duplicate typed state value.");
        }

        ImmutableDictionary<string, BehavioralStateSnapshotValue> preEdge = current.ToImmutable();
        var next = preEdge.ToBuilder();
        HashSet<string> written = new(StringComparer.Ordinal);
        foreach (BehavioralStateSnapshotWrite? write in writes)
        {
            if (write is null || string.IsNullOrWhiteSpace(write.State) || write.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(write.Type) || !written.Add(write.State) ||
                !preEdge.TryGetValue(write.State, out BehavioralStateSnapshotValue? before) ||
                before.Version != write.InputVersion || before.Version == int.MaxValue ||
                write.OutputVersion != before.Version + 1 || write.Type != before.Type ||
                !FitsWidth(write.Bits, write.Type.Width))
                return Refuse("A state write does not match the pre-edge target identity, type, version, or width.");

            next[write.State] = new(write.Type, write.OutputVersion, write.Bits);
        }

        return new(next.ToImmutable(), null);
    }

    private static bool FitsWidth(ulong bits, int width) => width is > 0 and <= 64 &&
        (width == 64 || bits < (1UL << width));
}
