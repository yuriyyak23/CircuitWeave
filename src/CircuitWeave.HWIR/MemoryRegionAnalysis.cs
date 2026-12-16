using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>One explicit logical memory region with a bounded element extent.</summary>
public sealed record HwMemoryRegionV1(string Id, ulong Extent,
    IReadOnlySet<string>? ProvenDisjointRegionIds = null);

/// <summary>A bounded view whose offset and extent are relative to one declared region.</summary>
public sealed record HwMemoryViewV1(string Id, string RegionId, ulong Offset, ulong Extent);

public enum HwMemoryAliasKind { MustAlias, MayAlias, ProvenDisjoint }
public enum HwMemoryAccessKind { Read, Write }

/// <summary>One source-ordered logical access. SequenceOrder must be supplied by a semantic producer.</summary>
public sealed record HwMemoryAccessV1(string Id, string ViewId, ulong Offset, ulong Length,
    long SequenceOrder, HwMemoryAccessKind Kind)
{
    // A dynamic index can touch any element in the range, not necessarily every element.
    public bool IsPossibleRange { get; init; }
}

public sealed record HwMemoryAccessVersionV1(string AccessId, long VersionBefore,
    long VersionAfter, long? ObservedVersion);

public sealed record HwMemoryRegionAnalysisV1(
    IReadOnlyList<HwMemoryAccessVersionV1> Versions,
    IReadOnlyList<HwDiagnostic> Diagnostics)
{
    public bool Accepted => Diagnostics.Count == 0;
}

/// <summary>One reachable DAG block with explicitly ordered memory effects.</summary>
public sealed record HwMemoryEffectBlockV1(string Id, IReadOnlyList<string> Predecessors,
    IReadOnlyList<string> Successors, IReadOnlyList<HwMemoryAccessV1> Accesses);

public sealed record HwMemoryVersionPhiV1(string Id, string BlockId,
    IReadOnlyDictionary<string, string> IncomingByPredecessor);

public sealed record HwMemorySsaAccessV1(string AccessId, string BlockId,
    string VersionBefore, string VersionAfter, string? ObservedVersion)
{
    public IReadOnlyList<string> ReachingWriteAccessIds { get; init; } = [];
    public IReadOnlyList<string> DependencePredecessorAccessIds { get; init; } = [];
}

public sealed record HwMemorySsaAnalysisV1(
    IReadOnlyList<HwMemoryVersionPhiV1> Phis,
    IReadOnlyList<HwMemorySsaAccessV1> Accesses,
    IReadOnlyDictionary<string, string> EntryVersions,
    IReadOnlyDictionary<string, string> ExitVersions,
    IReadOnlyList<HwDiagnostic> Diagnostics)
{
    public bool Accepted => Diagnostics.Count == 0;
}

/// <summary>
/// Bounded memory-region and view reasoning for explicitly described accesses. It does not
/// infer views, order, address constraints, or hardware memory wiring from port names.
/// </summary>
public static class HwMemoryRegionAnalyzerV1
{
    private const int MaxViews = 128;
    private const int MaxAccesses = 512;

    /// <summary>Classifies two explicitly named dynamic address expressions in declared views.</summary>
    public static HwMemoryAliasKind ClassifySymbolicAddresses(HwMemoryRegionV1 leftRegion,
        HwMemoryViewV1 leftView, string leftAddressIdentity,
        HwMemoryRegionV1 rightRegion, HwMemoryViewV1 rightView, string rightAddressIdentity)
    {
        ArgumentNullException.ThrowIfNull(leftRegion);
        ArgumentNullException.ThrowIfNull(leftView);
        ArgumentNullException.ThrowIfNull(rightRegion);
        ArgumentNullException.ThrowIfNull(rightView);
        if (string.IsNullOrWhiteSpace(leftAddressIdentity) || string.IsNullOrWhiteSpace(rightAddressIdentity) ||
            !ValidView(leftRegion, leftView) || !ValidView(rightRegion, rightView))
            throw new ArgumentException("Symbolic address identities and bounded views are required.");
        if (!StringComparer.Ordinal.Equals(leftRegion.Id, rightRegion.Id))
        {
            bool disjoint = ContainsOrdinal(leftRegion.ProvenDisjointRegionIds, rightRegion.Id) &&
                ContainsOrdinal(rightRegion.ProvenDisjointRegionIds, leftRegion.Id);
            return disjoint ? HwMemoryAliasKind.ProvenDisjoint : HwMemoryAliasKind.MayAlias;
        }
        if (leftRegion.Extent != rightRegion.Extent)
            throw new ArgumentException("One region identity cannot carry conflicting extents.");
        ulong leftEnd = checked(leftView.Offset + leftView.Extent);
        ulong rightEnd = checked(rightView.Offset + rightView.Extent);
        if (leftEnd <= rightView.Offset || rightEnd <= leftView.Offset)
            return HwMemoryAliasKind.ProvenDisjoint;
        return leftView.Id == rightView.Id && leftView.Offset == rightView.Offset &&
            leftView.Extent == rightView.Extent && StringComparer.Ordinal.Equals(leftAddressIdentity, rightAddressIdentity)
            ? HwMemoryAliasKind.MustAlias : HwMemoryAliasKind.MayAlias;
    }

    public static HwMemoryAliasKind ClassifyAlias(HwMemoryRegionV1 leftRegion,
        HwMemoryViewV1 leftView, ulong leftOffset, ulong leftLength,
        HwMemoryRegionV1 rightRegion, HwMemoryViewV1 rightView, ulong rightOffset, ulong rightLength)
    {
        ArgumentNullException.ThrowIfNull(leftRegion);
        ArgumentNullException.ThrowIfNull(leftView);
        ArgumentNullException.ThrowIfNull(rightRegion);
        ArgumentNullException.ThrowIfNull(rightView);
        if (!ValidView(leftRegion, leftView) || !ValidView(rightRegion, rightView) ||
            !ValidRange(leftView.Extent, leftOffset, leftLength) ||
            !ValidRange(rightView.Extent, rightOffset, rightLength) || leftLength == 0 || rightLength == 0)
            throw new ArgumentOutOfRangeException(nameof(leftOffset), "Memory view or access range is invalid or out of bounds.");

        if (!StringComparer.Ordinal.Equals(leftRegion.Id, rightRegion.Id))
        {
            bool disjoint = ContainsOrdinal(leftRegion.ProvenDisjointRegionIds, rightRegion.Id) &&
                ContainsOrdinal(rightRegion.ProvenDisjointRegionIds, leftRegion.Id);
            return disjoint ? HwMemoryAliasKind.ProvenDisjoint : HwMemoryAliasKind.MayAlias;
        }
        if (leftRegion.Extent != rightRegion.Extent)
            throw new ArgumentException("One region identity cannot carry conflicting extents.");

        ulong leftStart = checked(leftView.Offset + leftOffset);
        ulong rightStart = checked(rightView.Offset + rightOffset);
        ulong leftEnd = checked(leftStart + leftLength);
        ulong rightEnd = checked(rightStart + rightLength);
        if (leftStart == rightStart && leftEnd == rightEnd) return HwMemoryAliasKind.MustAlias;
        return leftEnd <= rightStart || rightEnd <= leftStart
            ? HwMemoryAliasKind.ProvenDisjoint
            : HwMemoryAliasKind.MayAlias;
    }

    /// <summary>
    /// Assigns region versions along an explicitly ordered access sequence. Every write
    /// creates a new version. Reads observe the version that precedes them in that sequence.
    /// </summary>
    public static HwMemoryRegionAnalysisV1 AnalyzeOrderedAccesses(HwMemoryRegionV1? region,
        IReadOnlyList<HwMemoryViewV1>? views, IReadOnlyList<HwMemoryAccessV1>? accesses)
    {
        List<HwDiagnostic> diagnostics = [];
        void Refuse(string message) => diagnostics.Add(new("HWMEM0001", HwDiagnosticSeverity.Error, message));
        if (region is null || string.IsNullOrWhiteSpace(region.Id) || region.Extent is 0 or > 1_048_576 ||
            views is null || views.Count is < 1 or > MaxViews || accesses is null || accesses.Count > MaxAccesses)
        {
            Refuse("Memory region, view, or access collection is missing or outside its bound.");
            return new([], diagnostics);
        }

        Dictionary<string, HwMemoryViewV1> byId = new(StringComparer.Ordinal);
        foreach (HwMemoryViewV1? view in views)
        {
            if (view is null || string.IsNullOrWhiteSpace(view.Id) ||
                !StringComparer.Ordinal.Equals(view.RegionId, region.Id) || !ValidView(region, view) ||
                !byId.TryAdd(view.Id, view))
                Refuse("Views must have unique identities and bounded offsets within their declared region.");
        }

        HashSet<string> ids = new(StringComparer.Ordinal);
        HashSet<long> orders = [];
        foreach (HwMemoryAccessV1? access in accesses)
        {
            if (access is null || string.IsNullOrWhiteSpace(access.Id) || !ids.Add(access.Id) ||
                string.IsNullOrWhiteSpace(access.ViewId) || access.SequenceOrder < 0 ||
                !orders.Add(access.SequenceOrder) || !Enum.IsDefined(access.Kind) ||
                !byId.TryGetValue(access.ViewId, out HwMemoryViewV1? view) ||
                !ValidRange(view.Extent, access.Offset, access.Length) || access.Length == 0)
                Refuse("Access identity/order/kind is ambiguous or its view-relative range is out of bounds.");
        }
        if (diagnostics.Count != 0) return new([], diagnostics);

        long version = 0;
        List<HwMemoryAccessVersionV1> rows = new(accesses.Count);
        foreach (HwMemoryAccessV1 access in accesses.OrderBy(access => access.SequenceOrder))
        {
            long before = version;
            long? observed = access.Kind == HwMemoryAccessKind.Read ? version : null;
            if (access.Kind == HwMemoryAccessKind.Write) version = checked(version + 1);
            rows.Add(new(access.Id, before, version, observed));
        }
        return new(rows, diagnostics);
    }

    /// <summary>Builds memory SSA over a bounded acyclic CFG and inserts memory phis at joins.</summary>
    public static HwMemorySsaAnalysisV1 AnalyzeControlFlow(HwMemoryRegionV1? region,
        IReadOnlyList<HwMemoryViewV1>? views, IReadOnlyList<HwMemoryEffectBlockV1>? blocks,
        string? entryBlockId)
    {
        List<HwDiagnostic> diagnostics = [];
        void Refuse(string message) => diagnostics.Add(new("HWMEM0003", HwDiagnosticSeverity.Error, message));
        if (region is null || string.IsNullOrWhiteSpace(region.Id) || region.Extent is 0 or > 1_048_576 ||
            views is null || views.Count is < 1 or > MaxViews || blocks is null || blocks.Count is < 1 or > 64 ||
            string.IsNullOrWhiteSpace(entryBlockId))
        {
            Refuse("Memory SSA requires a bounded region, views, reachable CFG, and explicit entry block.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        Dictionary<string, HwMemoryViewV1> viewMap = new(StringComparer.Ordinal);
        foreach (HwMemoryViewV1? view in views)
            if (view is null || string.IsNullOrWhiteSpace(view.Id) || !ValidView(region, view) ||
                !viewMap.TryAdd(view.Id, view))
                Refuse("Memory SSA views must have unique identities within the declared region.");

        Dictionary<string, HwMemoryEffectBlockV1> blockMap = new(StringComparer.Ordinal);
        foreach (HwMemoryEffectBlockV1? block in blocks)
            if (block is null || string.IsNullOrWhiteSpace(block.Id) || block.Predecessors is null ||
                block.Successors is null || block.Accesses is null || block.Accesses.Count > MaxAccesses ||
                !blockMap.TryAdd(block.Id, block))
                Refuse("Memory SSA blocks must have unique identities and bounded edge/effect collections.");
        if (diagnostics.Count != 0 || !blockMap.ContainsKey(entryBlockId!))
        {
            if (diagnostics.Count == 0) Refuse("Memory SSA entry block is unknown.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        HashSet<string> allAccessIds = new(StringComparer.Ordinal);
        foreach (HwMemoryEffectBlockV1 block in blockMap.Values)
        {
            if (block.Predecessors.Distinct(StringComparer.Ordinal).Count() != block.Predecessors.Count ||
                block.Successors.Distinct(StringComparer.Ordinal).Count() != block.Successors.Count ||
                block.Predecessors.Any(id => string.IsNullOrWhiteSpace(id) || !blockMap.ContainsKey(id)) ||
                block.Successors.Any(id => string.IsNullOrWhiteSpace(id) || !blockMap.ContainsKey(id)) ||
                block.Accesses.Any(access => access is null || string.IsNullOrWhiteSpace(access.Id) ||
                    !allAccessIds.Add(access.Id)))
                Refuse("Memory SSA CFG edges or access identities are malformed or duplicated.");
            if (allAccessIds.Count > MaxAccesses)
                Refuse("Memory SSA access count exceeds its global bound.");
            foreach (string successor in block.Successors)
                if (!string.IsNullOrWhiteSpace(successor) && blockMap.TryGetValue(successor, out HwMemoryEffectBlockV1? successorBlock) &&
                    !successorBlock.Predecessors.Contains(block.Id, StringComparer.Ordinal))
                    Refuse("Memory SSA predecessor/successor maps are asymmetric.");
            foreach (string predecessor in block.Predecessors)
                if (!string.IsNullOrWhiteSpace(predecessor) && blockMap.TryGetValue(predecessor, out HwMemoryEffectBlockV1? predecessorBlock) &&
                    !predecessorBlock.Successors.Contains(block.Id, StringComparer.Ordinal))
                    Refuse("Memory SSA predecessor/successor maps are asymmetric.");
            HashSet<long> localOrders = [];
            foreach (HwMemoryAccessV1? access in block.Accesses)
                if (access is null || access.SequenceOrder < 0 || !localOrders.Add(access.SequenceOrder) ||
                    !Enum.IsDefined(access.Kind) || access.Length == 0 || string.IsNullOrWhiteSpace(access.ViewId) ||
                    !viewMap.TryGetValue(access.ViewId, out HwMemoryViewV1? view) ||
                    !ValidRange(view.Extent, access.Offset, access.Length))
                    Refuse("Memory SSA access order, view, kind, or bounds are ambiguous.");
        }
        if (blockMap[entryBlockId!].Predecessors.Count != 0 ||
            blockMap.Values.Where(block => block.Id != entryBlockId).Any(block => block.Predecessors.Count == 0))
            Refuse("Memory SSA requires one root and no unreachable blocks.");
        if (diagnostics.Count != 0)
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);

        var indegree = blockMap.ToDictionary(pair => pair.Key, pair => pair.Value.Predecessors.Count, StringComparer.Ordinal);
        SortedSet<string> ready = new(StringComparer.Ordinal);
        foreach (var pair in indegree)
            if (pair.Value == 0) ready.Add(pair.Key);
        List<string> order = [];
        while (ready.Count != 0)
        {
            string id = ready.Min!;
            ready.Remove(id);
            order.Add(id);
            foreach (string successor in blockMap[id].Successors.Order(StringComparer.Ordinal))
                if (--indegree[successor] == 0) ready.Add(successor);
        }
        if (order.Count != blockMap.Count || order[0] != entryBlockId)
        {
            Refuse("Memory SSA currently accepts only a reachable acyclic CFG.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        const string initialVersion = "mem_v0";
        var allAccesses = blockMap.Values.SelectMany(block => block.Accesses)
            .ToDictionary(access => access.Id, StringComparer.Ordinal);
        Dictionary<string, string> exits = new(StringComparer.Ordinal);
        Dictionary<string, string> entries = new(StringComparer.Ordinal);
        List<HwMemoryVersionPhiV1> phis = [];
        List<HwMemorySsaAccessV1> resultAccesses = [];
        // Carry explicit reaching definitions independently from the whole-region version
        // chain. A read's byte range can therefore identify writes that may supply its data.
        Dictionary<string, HashSet<string>> reachingWritesByBlock = new(StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> reachingReadsByBlock = new(StringComparer.Ordinal);
        foreach (string blockId in order)
        {
            HwMemoryEffectBlockV1 block = blockMap[blockId];
            string current;
            if (blockId == entryBlockId) current = initialVersion;
            else
            {
                Dictionary<string, string> incoming = block.Predecessors.ToDictionary(id => id,
                    id => exits[id], StringComparer.Ordinal);
                string[] versions = incoming.Values.Distinct(StringComparer.Ordinal).ToArray();
                if (versions.Length == 1) current = versions[0];
                else
                {
                    current = "mem_phi_" + blockId;
                    phis.Add(new(current, blockId,
                        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(incoming)));
                }
            }
            entries.Add(blockId, current);
            HashSet<string> reachingWrites = blockId == entryBlockId
                ? new(StringComparer.Ordinal)
                : blockMap[blockId].Predecessors.SelectMany(id => reachingWritesByBlock[id])
                    .ToHashSet(StringComparer.Ordinal);
            HashSet<string> reachingReads = blockId == entryBlockId
                ? new(StringComparer.Ordinal)
                : block.Predecessors.SelectMany(id => reachingReadsByBlock[id])
                    .ToHashSet(StringComparer.Ordinal);
            // A write can kill a reaching definition only when it dominates every
            // incoming path. Apply coverage at the join, after unioning predecessor sets.
            if (block.Predecessors.Count > 1)
            {
                foreach (HwMemoryAccessV1 overwrite in block.Accesses
                    .OrderBy(access => access.SequenceOrder).Where(access => access.Kind == HwMemoryAccessKind.Write))
                {
                    foreach (string previous in reachingWrites.Where(writeId =>
                        MustOverwrite(overwrite, allAccesses[writeId], viewMap)).ToArray())
                        reachingWrites.Remove(previous);
                    foreach (string previous in reachingReads.Where(readId =>
                        MustOverwrite(overwrite, allAccesses[readId], viewMap)).ToArray())
                        reachingReads.Remove(previous);
                }
            }
            foreach (HwMemoryAccessV1 access in block.Accesses.OrderBy(access => access.SequenceOrder))
            {
                string before = current;
                var dependencies = new HashSet<string>(StringComparer.Ordinal);
                IEnumerable<string> priorEffects = access.Kind == HwMemoryAccessKind.Read
                    ? reachingWrites
                    : reachingWrites.Concat(reachingReads);
                foreach (string priorId in priorEffects)
                {
                    HwMemoryAccessV1 prior = allAccesses[priorId];
                    if (!MayOverlap(access, prior, viewMap)) continue;
                    dependencies.Add(priorId);
                }
                string[] reaching = access.Kind == HwMemoryAccessKind.Read
                    ? dependencies.Order(StringComparer.Ordinal).ToArray()
                    : [];
                string? observed = access.Kind == HwMemoryAccessKind.Read ? before : null;
                if (access.Kind == HwMemoryAccessKind.Write)
                {
                    current = "mem_write_" + access.Id;
                    // This write becomes the newest possible writer. Earlier writes are
                    // removed only when every byte of the old write is definitely covered.
                    foreach (string previous in reachingWrites.Where(writeId => MustOverwrite(access, allAccesses[writeId], viewMap)).ToArray())
                        reachingWrites.Remove(previous);
                    reachingWrites.Add(access.Id);
                    // This write orders after all reaching overlapping reads and writes.
                    // It then kills read dependencies only for ranges it wholly covers.
                    foreach (string previous in reachingReads.Where(readId => MustOverwrite(access, allAccesses[readId], viewMap)).ToArray())
                        reachingReads.Remove(previous);
                }
                else reachingReads.Add(access.Id);
                resultAccesses.Add(new(access.Id, blockId, before, current, observed)
                    {
                        ReachingWriteAccessIds = Array.AsReadOnly(reaching),
                        DependencePredecessorAccessIds = Array.AsReadOnly(dependencies.Order(StringComparer.Ordinal).ToArray())
                    });
            }
            reachingWritesByBlock.Add(blockId, reachingWrites);
            reachingReadsByBlock.Add(blockId, reachingReads);
            exits.Add(blockId, current);
        }
        return new(phis.AsReadOnly(), resultAccesses.AsReadOnly(),
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(entries),
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(exits), diagnostics.AsReadOnly());

        static bool MayOverlap(HwMemoryAccessV1 read, HwMemoryAccessV1 write,
            IReadOnlyDictionary<string, HwMemoryViewV1> views)
        {
            HwMemoryViewV1 a = views[read.ViewId], b = views[write.ViewId];
            ulong startA = a.Offset + read.Offset, startB = b.Offset + write.Offset;
            return a.RegionId == b.RegionId && startA < startB + write.Length && startB < startA + read.Length;
        }

        static bool MustOverwrite(HwMemoryAccessV1 newer, HwMemoryAccessV1 older,
            IReadOnlyDictionary<string, HwMemoryViewV1> views)
        {
            if (newer.IsPossibleRange) return false;
            HwMemoryViewV1 a = views[newer.ViewId], b = views[older.ViewId];
            ulong startA = a.Offset + newer.Offset, startB = b.Offset + older.Offset;
            return a.RegionId == b.RegionId && startA <= startB &&
                startA + newer.Length >= startB + older.Length;
        }
    }

    internal static bool IsPowerOfTwoExtent(int extent) => extent > 0 && (extent & (extent - 1)) == 0;

    private static bool ContainsOrdinal(IReadOnlySet<string>? ids, string id) =>
        ids?.Any(candidate => StringComparer.Ordinal.Equals(candidate, id)) == true;

    private static bool ValidView(HwMemoryRegionV1 region, HwMemoryViewV1 view) =>
        !string.IsNullOrWhiteSpace(region.Id) && !string.IsNullOrWhiteSpace(view.Id) &&
        StringComparer.Ordinal.Equals(view.RegionId, region.Id) &&
        ValidRange(region.Extent, view.Offset, view.Extent) && view.Extent != 0;

    private static bool ValidRange(ulong extent, ulong offset, ulong length) =>
        length <= extent && offset <= extent - length;
}
