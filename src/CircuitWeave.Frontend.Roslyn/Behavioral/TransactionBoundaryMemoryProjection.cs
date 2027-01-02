using System.Collections.Immutable;
using System.Globalization;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed class TransactionBoundaryMemoryProjection
{
    private readonly TransactionFsmBir bir;
    private readonly IReadOnlyDictionary<IInvocationOperation, CopyBounds> copyBounds;
    private readonly SortedDictionary<string, string> pinnedSources;
    private readonly Dictionary<IParameterSymbol, Region> regions = new(SymbolEqualityComparer.Default);
    private readonly List<BehavioralMemoryOperation> operations = [];
    private string? blockId;
    internal TransactionInvocationPath Invocation { get; } = new();

    internal TransactionBoundaryMemoryProjection(TransactionFsmBir bir, SortedDictionary<string, string> pinnedSources,
        IReadOnlyDictionary<IInvocationOperation, CopyBounds> copyBounds)
    {
        this.bir = bir;
        this.copyBounds = copyBounds;
        this.pinnedSources = pinnedSources;
        foreach (TransactionMemoryRegion? region in bir.Regions.OrderBy(r => r.Parameter.Ordinal))
        {
            if (region.Report.Blocks.Any(b => b.Id == $"b{bir.Entry}") ||
                region.Report.Blocks.Count != bir.Blocks.Length)
                throw new InvalidDataException("Transaction memory requires exact executable CFG block identities.");
            regions.Add(region.Parameter, new Region(region));
        }
    }

    internal void Begin(string id)
    {
        if (blockId is not null) throw new InvalidDataException("Overlapping memory projection blocks.");
        blockId = id;
        foreach (Region region in regions.Values)
        {
            if (!region.Blocks.TryGetValue(id, out HwMemoryEffectBlockV1? block))
                throw new InvalidDataException("Memory projection lacks the executable CFG block.");
            region.Block = block;
            region.Cursor = 0;
            region.Version = region.Source.Report.Analysis.EntryVersions[id];
        }
    }

    internal void Read(IOperation element, string index, string result, int order, IParameterSymbol? backing = null,
        string? guard = null, string? hold = null, int? exactOffset = null, int? copyLane = null)
    {
        (Region? region, HwMemorySsaAccessV1? row) = Consume(element, HwMemoryAccessKind.Read, backing, exactOffset,
            copyLane, conditionalCopyAccess: copyLane.HasValue && guard is not null);
        operations.Add(new BehavioralMemoryReadOperation(order, blockId!, region.Id, index,
            region.Numbers[row.VersionBefore], result) { GuardValueId = guard, HoldValueId = hold, Origin = SourceOrigin(element) });
    }

    internal void Write(IOperation element, string index, string value, int order,
        IParameterSymbol? backing = null, string? guard = null, int? exactOffset = null, int? copyLane = null)
    {
        (Region? region, HwMemorySsaAccessV1? row) = Consume(element, HwMemoryAccessKind.Write, backing, exactOffset,
            copyLane, conditionalCopyAccess: copyLane.HasValue && guard is not null);
        operations.Add(new BehavioralMemoryWriteOperation(order, blockId!, region.Id, index,
            region.Numbers[row.VersionBefore], region.Numbers[row.VersionAfter], value) { GuardValueId = guard, Origin = SourceOrigin(element) });
    }

    private BehavioralMemoryOrigin SourceOrigin(IOperation element)
    {
        SyntaxNode syntax = element.Syntax;
        string path = syntax.SyntaxTree.FilePath.Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(path) || syntax.SpanStart < 0 || syntax.Span.Length <= 0 ||
            (long)syntax.SpanStart + syntax.Span.Length > int.MaxValue ||
            !pinnedSources.TryGetValue(path, out string? digest) || digest.Length != 64 ||
            digest.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("Memory operation has an invalid source span.");
        return new BehavioralMemoryOrigin(path, syntax.SpanStart, syntax.Span.Length, digest);
    }

    private (Region Region, HwMemorySsaAccessV1 Row) Consume(IOperation element, HwMemoryAccessKind kind,
        IParameterSymbol? backing, int? exactOffset, int? copyLane, bool conditionalCopyAccess)
    {
        backing ??= ((element as IArrayElementReferenceOperation)?.ArrayReference as IParameterReferenceOperation)?.Parameter;
        if (blockId is null || backing is null ||
            !regions.TryGetValue(backing, out Region? region) || region.Block is not { } block ||
            region.Cursor >= block.Accesses.Count)
            throw new InvalidDataException("Memory operation lacks an exact source binding.");
        int sequence = region.Cursor++;
        HwMemoryAccessV1 access = block.Accesses[sequence];
        if (copyLane is int lane && exactOffset is null)
        {
            if (lane < 0 || lane > sequence || element is not IInvocationOperation call ||
                !copyBounds.TryGetValue(call, out var bounds) || lane >= bounds.Maximum)
                throw new InvalidDataException("Invalid Array.Copy lane.");
            CopyTail? tail = kind == HwMemoryAccessKind.Read ? bounds.Source : bounds.Destination;
            HwMemoryAccessV1 first = block.Accesses[sequence - lane];
            if (tail is { } window && (!conditionalCopyAccess || window.Depth != region.Source.InitialBytes.Length ||
                first.Offset != 0 || first.Length != window.Length(0)))
                throw new InvalidDataException("Array.Copy tail requires a matching guarded bank range.");
            if (first.Id != Invocation.AccessId(region.Source.Report.SymbolDigest!, blockId, sequence - lane, element) ||
                first.Kind != kind || first.ViewId != access.ViewId || access.Length == 0 ||
                access.Length != (tail?.Length(lane) ?? first.Length) || access.Offset < first.Offset ||
                access.Offset - first.Offset != (ulong)lane)
                throw new InvalidDataException("Array.Copy lane differs from its source memory range.");
        }
        string expected = Invocation.AccessId(region.Source.Report.SymbolDigest!, blockId, sequence, element);
        if (access.Kind != kind || access.SequenceOrder != sequence || access.Id != expected ||
            conditionalCopyAccess && !access.IsPossibleRange ||
            exactOffset is int offset && (offset < 0 || access.Offset != (ulong)offset || access.Length != 1) ||
            !region.Rows.TryGetValue(access.Id, out HwMemorySsaAccessV1? row) || row.BlockId != blockId ||
            row.VersionBefore != region.Version || (kind == HwMemoryAccessKind.Read
                ? row.ObservedVersion != region.Version || row.VersionAfter != region.Version
                : row.ObservedVersion is not null || row.VersionAfter == region.Version))
            throw new InvalidDataException("Memory effect does not match the exact source SSA chain.");
        region.Version = row.VersionAfter;
        return (region, row);
    }

    internal void End()
    {
        if (blockId is null || regions.Values.Any(region => region.Block?.Accesses.Count != region.Cursor ||
                region.Source.Report.Analysis.ExitVersions[blockId] != region.Version))
            throw new InvalidDataException("Memory block did not consume its exact source SSA chain.");
        blockId = null;
    }

    internal BehavioralFunctionBoundary Attach(BehavioralFunctionBoundary boundary)
    {
        if (blockId is not null) throw new InvalidDataException("Unfinished memory projection.");
        Region[] ordered = regions.Values.OrderBy(region => region.Source.Parameter.Ordinal).ToArray();
        if (ordered.Any(region => string.IsNullOrWhiteSpace(region.Id) ||
                region.Source.InitialBytes.Length == 0 ||
                region.Blocks.Values.SelectMany(block => block.Accesses)
                    .Any(access => access.Offset > (ulong)region.Source.InitialBytes.Length ||
                        access.Length > (ulong)region.Source.InitialBytes.Length - access.Offset)))
            throw new InvalidDataException("Memory projection lacks one bounded canonical backing image.");
        BehavioralScalarType elementType = RoslynBehavioralScalarBuilder.ScalarType(
            ((IArrayTypeSymbol)ordered[0].Source.Parameter.Type).ElementType)!;
        return boundary with
        {
            MemoryTargets = ordered.Select(region => new BehavioralMemoryRegionTarget(region.Id, region.Id,
                elementType, region.Source.InitialBytes.Length, 0, region.Numbers["mem_v0"])
            {
                InitialElements = region.Source.InitialBytes.ToArray().Select(value => (ulong)value).ToImmutableArray()
            }).ToImmutableArray(),
            // The production RAM frontend admits multiple regions only with explicit disjoint binding.
            MemoryAliasProofs = ordered.SelectMany((left, i) => ordered.Skip(i + 1).Select(right =>
                new BehavioralMemoryAliasProof(left.Id, right.Id, BehavioralMemoryAliasDisposition.ProvenDisjoint)))
                .ToImmutableArray(),
            MemoryOperations = operations.ToImmutableArray(),
            MemoryPhis = ordered.SelectMany(region => region.Source.Report.Analysis.Phis.Select(phi =>
                new BehavioralMemoryPhi(phi.BlockId, region.Id, region.Numbers[phi.Id],
                    phi.IncomingByPredecessor.ToImmutableDictionary(pair => pair.Key,
                        pair => region.Numbers[pair.Value], StringComparer.Ordinal)))).ToImmutableArray(),
            MemoryBlockVersions = ordered.SelectMany(region => bir.Blocks.Select(block =>
            {
                string id = block.Ordinal == bir.Entry ? "entry" : "b" + block.Ordinal.ToString(CultureInfo.InvariantCulture);
                HwMemorySsaAnalysisV1 analysis = region.Source.Report.Analysis;
                return new BehavioralMemoryBlockVersion(id, region.Id,
                    region.Numbers[analysis.EntryVersions[id]], region.Numbers[analysis.ExitVersions[id]]);
            })).ToImmutableArray(),
            MemoryVersionIdentities = ordered.SelectMany(region => region.Numbers.OrderBy(pair => pair.Value)
                .Select(pair => new BehavioralMemoryVersionIdentity(region.Id, pair.Value, pair.Key))).ToImmutableArray()
        };
    }

    // Source memory versions are checked against the original CFG before adding
    // the common exit. Each former return now transfers its own final frame.
    internal static BehavioralFunctionBoundary NormalizeReturns(BehavioralFunctionBoundary boundary, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        BehavioralFunctionBody body = boundary.Body;
        BehavioralFunctionBodyBlock[] returns = body.Blocks
            .Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
        if (returns.Length == 1) return boundary;
        const string exit = "tx_epilogue";
        const string result = "epilogue_result";
        if (returns.Length < 2 || body.Blocks.Count >= 32 || body.Blocks.Any(block => block.Id == exit) ||
            boundary.Results is not [{ Ordinal: 0 } resultType] ||
            boundary.Selectors.Count != returns.Length ||
            returns.Any(block => block.ReturnValues.Count != 1) ||
            boundary.StateCommits.Count != checked(returns.Length * boundary.StateTargets.Count))
            throw new InvalidDataException("Multiple transaction returns exceed the shared epilogue profile.");

        Dictionary<string, BehavioralFunctionResultSelector> selectors = boundary.Selectors
            .ToDictionary(selector => selector.BlockId ?? throw new InvalidDataException("Return lacks a block identity."),
                StringComparer.Ordinal);
        if (returns.Any(block => !selectors.TryGetValue(block.Id, out var selector) ||
            selector.ResultOrdinal != 0 || selector.Value != block.ReturnValues[0]))
            throw new InvalidDataException("Transaction return selector differs from its source block.");

        List<BehavioralBlockArgument> arguments = [.. body.BlockArguments];
        arguments.Add(new(result, exit, resultType.Type, returns.ToImmutableDictionary(
            block => block.Id, block => block.ReturnValues[0], StringComparer.Ordinal)));
        List<BehavioralStateEffects> commits = [];
        for (int i = 0; i < boundary.StateTargets.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            BehavioralStateTarget target = boundary.StateTargets[i];
            BehavioralStateEffects[] writes = boundary.StateCommits.Where(commit => commit.Write.State == target.Id).ToArray();
            if (writes.Length != returns.Length || writes.Any(commit => commit.Target != target ||
                commit.Reads is not [var read] || read.State != target.Id ||
                commit.Write.Type != target.Type || commit.Write.Version != target.NextVersion ||
                commit.Write.Incoming is not [var incoming] || incoming.BlockId is null))
                throw new InvalidDataException("Transaction return has an invalid state commit.");
            var incoming = writes.Select(commit => commit.Write.Incoming[0]).ToDictionary(
                selector => selector.BlockId!, selector => selector.Value, StringComparer.Ordinal);
            if (!incoming.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(returns.Select(block => block.Id)) ||
                writes.Any(commit => commit.Reads[0] != writes[0].Reads[0]))
                throw new InvalidDataException("Transaction return state does not bind each exact predecessor.");
            string value = "epilogue_state_" + i.ToString(CultureInfo.InvariantCulture);
            arguments.Add(new(value, exit, target.Type, incoming.ToImmutableDictionary(StringComparer.Ordinal)));
            commits.Add(new(writes[0].Reads, new(target.Id, target.NextVersion, target.Type,
                [new(i, exit, value)])) { Target = target });
        }

        List<BehavioralMemoryBlockVersion> memoryStates = [.. boundary.MemoryBlockVersions];
        List<BehavioralMemoryPhi> memoryPhis = [.. boundary.MemoryPhis];
        List<BehavioralMemoryVersionIdentity> identities = [.. boundary.MemoryVersionIdentities];
        Dictionary<(string Block, string Target), BehavioralMemoryBlockVersion> states = memoryStates
            .ToDictionary(state => (state.BlockId, state.TargetId));
        foreach (BehavioralMemoryRegionTarget target in boundary.MemoryTargets)
        {
            token.ThrowIfCancellationRequested();
            var incoming = returns.ToImmutableDictionary(block => block.Id, block =>
                states.TryGetValue((block.Id, target.Id), out var state) ? state.ExitVersion :
                    throw new InvalidDataException("Return lacks its exact memory exit version."), StringComparer.Ordinal);
            int version = incoming.Values.First();
            if (incoming.Values.Any(value => value != version))
            {
                version = checked(identities.Where(identity => identity.TargetId == target.Id)
                    .Max(identity => identity.Version) + 1);
                memoryPhis.Add(new(exit, target.Id, version, incoming));
                identities.Add(new(target.Id, version, "mem_phi_" + exit));
            }
            memoryStates.Add(new(exit, target.Id, version, version));
        }

        HashSet<string> returnIds = returns.Select(block => block.Id).ToHashSet(StringComparer.Ordinal);
        BehavioralFunctionBodyBlock[] blocks = body.Blocks.Select(block => returnIds.Contains(block.Id)
            ? block with { TerminatorKind = BehavioralTerminatorKind.Branch, TrueTarget = exit, ReturnValues = [] }
            : block).Append(new(exit, [], BehavioralTerminatorKind.Return, null, null, null, [result])).ToArray();
        return boundary with
        {
            Body = body with { Blocks = Array.AsReadOnly(blocks), BlockArguments = arguments.AsReadOnly() },
            Selectors = [new(0, exit, result)],
            StateCommits = commits.AsReadOnly(),
            MemoryBlockVersions = memoryStates.AsReadOnly(),
            MemoryPhis = memoryPhis.AsReadOnly(),
            MemoryVersionIdentities = identities.AsReadOnly()
        };
    }

    private sealed class Region
    {
        internal Region(TransactionMemoryRegion source)
        {
            Source = source;
            HwMemorySsaAnalysisV1 analysis = source.Report.Analysis;
            Numbers = analysis.EntryVersions.Values.Concat(analysis.ExitVersions.Values)
                .Concat(analysis.Accesses.SelectMany(row => new[] { row.VersionBefore, row.VersionAfter }))
                .Append("mem_v0").Distinct(StringComparer.Ordinal)
                .OrderBy(version => version != "mem_v0").ThenBy(version => version, StringComparer.Ordinal)
                .Select((version, number) => (version, number))
                .ToDictionary(pair => pair.version, pair => pair.number, StringComparer.Ordinal);
            Rows = analysis.Accesses.ToDictionary(row => row.AccessId, StringComparer.Ordinal);
            Blocks = source.Report.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        }
        internal TransactionMemoryRegion Source { get; }
        internal string Id => Source.Report.RegionId!;
        internal Dictionary<string, int> Numbers { get; }
        internal Dictionary<string, HwMemorySsaAccessV1> Rows { get; }
        internal Dictionary<string, HwMemoryEffectBlockV1> Blocks { get; }
        internal HwMemoryEffectBlockV1? Block { get; set; }
        internal int Cursor { get; set; }
        internal string? Version { get; set; }
    }
}
