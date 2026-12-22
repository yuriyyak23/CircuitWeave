using System.Collections.ObjectModel;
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

/// <summary>One reachable CFG block with explicitly ordered memory effects.</summary>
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

    /// <summary>Builds bounded memory SSA over a CFG and inserts merge and loop-carried phis.</summary>
    public static HwMemorySsaAnalysisV1 AnalyzeControlFlow(HwMemoryRegionV1? region,
        IReadOnlyList<HwMemoryViewV1>? views, IReadOnlyList<HwMemoryEffectBlockV1>? blocks,
        string? entryBlockId) => AnalyzeControlFlow(region, views, blocks, entryBlockId, default);

    /// <summary>Builds memory SSA and observes cancellation during control-flow and effect analysis.</summary>
    public static HwMemorySsaAnalysisV1 AnalyzeControlFlow(HwMemoryRegionV1? region,
        IReadOnlyList<HwMemoryViewV1>? views, IReadOnlyList<HwMemoryEffectBlockV1>? blocks,
        string? entryBlockId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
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
        int remainingAccesses = MaxAccesses;
        foreach (HwMemoryEffectBlockV1? block in blocks)
        {
            token.ThrowIfCancellationRequested();
            if (block is null || string.IsNullOrWhiteSpace(block.Id) || block.Predecessors is null ||
                block.Successors is null || block.Accesses is null ||
                block.Predecessors.Count > blocks.Count || block.Successors.Count > blocks.Count ||
                !blockMap.TryAdd(block.Id, block))
            {
                Refuse("Memory SSA blocks must have unique identities and bounded edge/effect collections.");
                continue;
            }
            if (block.Accesses.Count > remainingAccesses)
            {
                Refuse("Memory SSA access count exceeds its global bound.");
                break;
            }
            remainingAccesses -= block.Accesses.Count;
        }
        if (diagnostics.Count != 0 || !blockMap.ContainsKey(entryBlockId!))
        {
            if (diagnostics.Count == 0) Refuse("Memory SSA entry block is unknown.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        HashSet<string> allAccessIds = new(StringComparer.Ordinal);
        foreach (HwMemoryEffectBlockV1 block in blockMap.Values)
        {
            token.ThrowIfCancellationRequested();
            if (block.Predecessors.Distinct(StringComparer.Ordinal).Count() != block.Predecessors.Count ||
                block.Successors.Distinct(StringComparer.Ordinal).Count() != block.Successors.Count ||
                block.Predecessors.Any(id => string.IsNullOrWhiteSpace(id) || !blockMap.ContainsKey(id)) ||
                block.Successors.Any(id => string.IsNullOrWhiteSpace(id) || !blockMap.ContainsKey(id)) ||
                block.Accesses.Any(access => access is null || string.IsNullOrWhiteSpace(access.Id) ||
                    !allAccessIds.Add(access.Id)))
                Refuse("Memory SSA CFG edges or access identities are malformed or duplicated.");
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

        // First compute reachability from the declared entry. This prevents an unreachable
        // disconnected cycle from being mistaken for a supported loop and guarantees that
        // every predecessor used below has a defined data-flow state.
        HashSet<string> reachable = new(StringComparer.Ordinal);
        Queue<string> pending = new();
        reachable.Add(entryBlockId!);
        pending.Enqueue(entryBlockId!);
        while (pending.Count != 0)
        {
            string id = pending.Dequeue();
            foreach (string successor in blockMap[id].Successors)
                if (reachable.Add(successor)) pending.Enqueue(successor);
        }
        if (reachable.Count != blockMap.Count)
        {
            Refuse("Memory SSA requires every CFG block to be reachable from the explicit entry.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        // The graph models effects rather than terminators. A path must be able
        // to leave the region, even when it can take a runtime-dependent loop.
        HashSet<string> canExit = blockMap.Values.Where(block => block.Successors.Count == 0)
            .Select(block => block.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string terminal in canExit) pending.Enqueue(terminal);
        while (pending.Count != 0)
            foreach (string predecessor in blockMap[pending.Dequeue()].Predecessors)
                if (canExit.Add(predecessor)) pending.Enqueue(predecessor);
        if (canExit.Count != blockMap.Count)
        {
            Refuse("Memory SSA requires an exit path from every reachable block.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        HashSet<(string Latch, string Header)> backEdges = FindBackEdges(blockMap, entryBlockId!, token);
        HashSet<string> loopHeaders = backEdges.Select(edge => edge.Header).ToHashSet(StringComparer.Ordinal);
        Dictionary<string, int> indegree = blockMap.ToDictionary(pair => pair.Key, pair =>
            pair.Value.Predecessors.Count(pred => !backEdges.Contains((pred, pair.Key))), StringComparer.Ordinal);
        SortedSet<string> ready = new SortedSet<string>(StringComparer.Ordinal) { entryBlockId! };
        List<string> order = new List<string>();
        while (ready.Count != 0)
        {
            string id = ready.Min!;
            ready.Remove(id);
            order.Add(id);
            foreach (string successor in blockMap[id].Successors)
                if (!backEdges.Contains((id, successor)) && --indegree[successor] == 0) ready.Add(successor);
        }
        if (order.Count != blockMap.Count)
        {
            Refuse("Memory SSA requires a reducible CFG with a reachable exit.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        const string initialVersion = "mem_v0";
        Dictionary<string, HwMemoryAccessV1> allAccesses = blockMap.Values.SelectMany(block => block.Accesses)
            .ToDictionary(access => access.Id, StringComparer.Ordinal);
        // Bind versions in forward order. A loop header owns its phi before any
        // latch is processed. Fill incoming versions from actual exits afterwards.
        Dictionary<string, string> entries = new(StringComparer.Ordinal);
        Dictionary<string, string> exits = new(StringComparer.Ordinal);
        Dictionary<string, HwMemoryAccessV1[]> orderedAccesses = blockMap.ToDictionary(pair => pair.Key,
            pair => pair.Value.Accesses.OrderBy(access => access.SequenceOrder).ToArray(), StringComparer.Ordinal);
        foreach (string id in order)
        {
            string version = id == entryBlockId ? initialVersion : loopHeaders.Contains(id) ? "mem_phi_" + id :
                JoinVersions(blockMap[id], exits, "mem_phi_" + id);
            entries.Add(id, version);
            HwMemoryAccessV1? last = orderedAccesses[id].LastOrDefault(access => access.Kind == HwMemoryAccessKind.Write);
            exits.Add(id, last is null ? version : "mem_write_" + last.Id);
        }
        List<HwMemoryVersionPhiV1> phis = [];
        List<HwMemorySsaAccessV1> resultAccesses = [];
        // Carry explicit reaching definitions independently from the whole-region version
        // chain. A read's byte range can therefore identify writes that may supply its data.
        Dictionary<string, HashSet<string>> reachingWritesByBlock = blockMap.Keys.ToDictionary(
            id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> reachingReadsByBlock = blockMap.Keys.ToDictionary(
            id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        // A fact that survives kills reaches every successor along a simple
        // path in at most |blocks| passes, plus one pass to detect stability.
        int iterationLimit = blockMap.Count + 1;
        bool converged = false;
        for (int iteration = 0; iteration < iterationLimit; iteration++)
        {
            bool changed = false;
            foreach (string blockId in order)
            {
                token.ThrowIfCancellationRequested();
                HwMemoryEffectBlockV1 block = blockMap[blockId];
                HashSet<string> writes = blockId == entryBlockId
                    ? new(StringComparer.Ordinal)
                    : block.Predecessors.SelectMany(id => reachingWritesByBlock[id]).ToHashSet(StringComparer.Ordinal);
                HashSet<string> reads = blockId == entryBlockId
                    ? new(StringComparer.Ordinal)
                    : block.Predecessors.SelectMany(id => reachingReadsByBlock[id]).ToHashSet(StringComparer.Ordinal);
                foreach (HwMemoryAccessV1 access in orderedAccesses[blockId])
                {
                    token.ThrowIfCancellationRequested();
                    if (access.Kind == HwMemoryAccessKind.Write)
                    {
                        if (!access.IsPossibleRange)
                        {
                            string[] killedWrites = writes.Where(id => MustOverwrite(access, allAccesses[id], viewMap)).ToArray();
                            string[] killedReads = reads.Where(id => MustOverwrite(access, allAccesses[id], viewMap)).ToArray();
                            writes.ExceptWith(killedWrites);
                            reads.ExceptWith(killedReads);
                        }
                        writes.Add(access.Id);
                    }
                    else reads.Add(access.Id);
                }

                if (!reachingWritesByBlock[blockId].SetEquals(writes)) { reachingWritesByBlock[blockId] = writes; changed = true; }
                if (!reachingReadsByBlock[blockId].SetEquals(reads)) { reachingReadsByBlock[blockId] = reads; changed = true; }
            }
            if (!changed) { converged = true; break; }
        }
        if (!converged)
        {
            Refuse("Memory SSA loop data-flow did not converge within its bounded iteration limit.");
            return new([], [], new Dictionary<string, string>(), new Dictionary<string, string>(), diagnostics);
        }

        foreach (string blockId in order.Where(id => id != entryBlockId &&
                     (loopHeaders.Contains(id) || blockMap[id].Predecessors.Select(p => exits[p]).Distinct(StringComparer.Ordinal).Skip(1).Any())))
        {
            Dictionary<string, string> incoming = blockMap[blockId].Predecessors.ToDictionary(id => id,
                id => exits[id], StringComparer.Ordinal);
            string phiId = entries[blockId];
            phis.Add(new(phiId, blockId,
                new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(incoming)));
        }

        foreach (string blockId in order)
        {
            token.ThrowIfCancellationRequested();
            HwMemoryEffectBlockV1 block = blockMap[blockId];
            string current = entries[blockId];
            HashSet<string> reachingWrites = blockId == entryBlockId
                ? new(StringComparer.Ordinal)
                : blockMap[blockId].Predecessors.SelectMany(id => reachingWritesByBlock[id])
                    .ToHashSet(StringComparer.Ordinal);
            HashSet<string> reachingReads = blockId == entryBlockId
                ? new(StringComparer.Ordinal)
                : block.Predecessors.SelectMany(id => reachingReadsByBlock[id])
                    .ToHashSet(StringComparer.Ordinal);
            // A join keeps all incoming effects until the covering write itself has
            // consumed its WAR/WAW dependencies. Earlier reads still need their RAW edges.
            foreach (HwMemoryAccessV1 access in orderedAccesses[blockId])
            {
                token.ThrowIfCancellationRequested();
                string before = current;
                HashSet<string> dependencies = new HashSet<string>(StringComparer.Ordinal);
                IEnumerable<string> priorEffects = access.Kind == HwMemoryAccessKind.Read
                    ? reachingWrites
                    : reachingWrites.Concat(reachingReads);
                foreach (string priorId in priorEffects)
                {
                    HwMemoryAccessV1 prior = allAccesses[priorId];
                    if (!MayOverlap(access, prior, viewMap)) continue;
                    dependencies.Add(priorId);
                }
                ReadOnlyCollection<string> predecessors = Array.AsReadOnly(dependencies.Order(StringComparer.Ordinal).ToArray());
                string? observed = access.Kind == HwMemoryAccessKind.Read ? before : null;
                if (access.Kind == HwMemoryAccessKind.Write)
                {
                    current = "mem_write_" + access.Id;
                    // Only overlapping predecessors can be killed. Preserve their edges on
                    // this write while pruning the frontier seen by subsequent operations.
                    if (!access.IsPossibleRange)
                        foreach (string id in predecessors)
                        {
                            HwMemoryAccessV1 prior = allAccesses[id];
                            if (!MustOverwrite(access, prior, viewMap)) continue;
                            (prior.Kind == HwMemoryAccessKind.Write ? reachingWrites : reachingReads).Remove(id);
                        }
                    reachingWrites.Add(access.Id);
                }
                else reachingReads.Add(access.Id);
                resultAccesses.Add(new(access.Id, blockId, before, current, observed)
                    {
                        ReachingWriteAccessIds = access.Kind == HwMemoryAccessKind.Read ? predecessors : Array.Empty<string>(),
                        DependencePredecessorAccessIds = predecessors
                    });
            }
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

        static string JoinVersions(HwMemoryEffectBlockV1 block, IReadOnlyDictionary<string, string> exits,
            string fallback)
        {
            string[] versions = block.Predecessors.Select(id => exits[id]).Distinct(StringComparer.Ordinal).ToArray();
            return versions.Length == 1 ? versions[0] : fallback;
        }

        static HashSet<(string Latch, string Header)> FindBackEdges(
            IReadOnlyDictionary<string, HwMemoryEffectBlockV1> graph, string entry, CancellationToken token)
        {
            // A back edge is an edge to a node that dominates its source. Dominators are
            // computed by bounded set intersection on this deliberately small CFG.
            string[] nodes = graph.Keys.ToArray();
            Dictionary<string, HashSet<string>> dom = nodes.ToDictionary(id => id,
                id => id == entry ? new HashSet<string>([entry], StringComparer.Ordinal) : new HashSet<string>(nodes, StringComparer.Ordinal), StringComparer.Ordinal);
            bool changed;
            do
            {
                changed = false;
                foreach (string id in nodes.Where(id => id != entry))
                {
                    token.ThrowIfCancellationRequested();
                    HashSet<string> next = graph[id].Predecessors.Select(p => dom[p].AsEnumerable())
                        .Aggregate((a, b) => a.Intersect(b, StringComparer.Ordinal)).ToHashSet(StringComparer.Ordinal);
                    next.Add(id);
                    if (!dom[id].SetEquals(next)) { dom[id] = next; changed = true; }
                }
            } while (changed);
            HashSet<(string Latch, string Header)> backEdges = [];
            foreach (KeyValuePair<string, HwMemoryEffectBlockV1> pair in graph)
                foreach (string successor in pair.Value.Successors)
                    if (dom[pair.Key].Contains(successor)) backEdges.Add((pair.Key, successor));
            return backEdges;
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
