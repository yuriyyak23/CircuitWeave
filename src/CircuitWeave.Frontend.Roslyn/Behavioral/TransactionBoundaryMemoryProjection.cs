using System.Collections.Immutable;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Projects the already accepted source Memory SSA report into the existing typed
/// BehavioralFunctionBoundary. Each source access is consumed at its exact Roslyn
/// operation, block, kind, order, and SSA version chain.
/// </summary>
internal sealed class TransactionBoundaryMemoryProjection
{
    private readonly TransactionFsmBir bir;
    private readonly List<BehavioralMemoryRegionTarget> targets = [];
    private readonly List<BehavioralMemoryAliasProof> aliasProofs = [];
    private readonly List<BehavioralMemoryPhi> phis = [];
    private readonly List<BehavioralMemoryOperation> operations = [];
    private readonly List<BehavioralMemoryBlockVersion> blockVersions = [];
    private readonly Dictionary<(int ParameterOrdinal, string SourceVersion), int> typedVersions = [];
    private readonly Dictionary<int, ImmutableDictionary<string, int>> phiIncomingSourceVersions = [];
    private int activeBlockOrdinal = -1;
    private string? activeBlockId;
    private string? activeSourceBlockId;
    private string? currentVersion;
    private int effectCursor;

    internal TransactionBoundaryMemoryProjection(TransactionFsmBir bir)
    {
        this.bir = bir ?? throw new ArgumentNullException(nameof(bir));
        if (bir.Regions.IsDefaultOrEmpty)
            throw new InvalidDataException("Transaction memory projection requires admitted regions.");

        foreach (TransactionMemoryRegion region in bir.Regions.OrderBy(item => item.Parameter.Ordinal))
        {
            SourceMemorySsaReportV1 report = region.Report;
            HwMemoryEffectBlockV1 entry = report.Blocks.Single(block => block.Id == "entry");
            _ = entry;
            var target = new BehavioralMemoryRegionTarget(report.RegionId!, report.RegionId!,
                new BehavioralScalarType("byte", 8, false, false), region.InitialBytes.Length, 0, 0)
            {
                InitialElements = region.InitialBytes.ToArray().Select(value => (ulong)value).ToImmutableArray()
            };
            targets.Add(target);
            foreach (string version in report.Analysis.EntryVersions.Values
                         .Concat(report.Analysis.ExitVersions.Values)
                         .Concat(report.Analysis.Phis.Select(phi => phi.Id))
                         .Concat(report.Analysis.Accesses.SelectMany(access => new[] { access.VersionBefore, access.VersionAfter }))
                         .Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
                Version(region.Parameter.Ordinal, version);

            // The source report establishes independent logical identities only. Distinct
            // parameters can still refer to the same CLR array, so keep aliasing conservative.
            aliasProofs.AddRange(targets.Take(targets.Count - 1).Select(previous =>
                new BehavioralMemoryAliasProof(previous.Id, target.Id, BehavioralMemoryAliasDisposition.MayAlias)));
        }

        foreach (TransactionMemoryRegion region in bir.Regions.OrderBy(item => item.Parameter.Ordinal))
        {
            var report = region.Report;
            foreach (HwMemoryVersionPhiV1 phi in report.Analysis.Phis.OrderBy(item => item.BlockId, StringComparer.Ordinal))
            {
                var incoming = phi.IncomingByPredecessor.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .ToImmutableDictionary(pair => SourceBlockId(region, pair.Key),
                        pair => Version(region.Parameter.Ordinal, pair.Value), StringComparer.Ordinal);
                int output = Version(region.Parameter.Ordinal, phi.Id);
                string targetId = report.RegionId!;
                phis.Add(new BehavioralMemoryPhi(SourceBlockId(region, phi.BlockId), targetId, output, incoming));
                phiIncomingSourceVersions[region.Parameter.Ordinal] = phi.IncomingByPredecessor
                    .ToImmutableDictionary(pair => SourceBlockId(region, pair.Key), pair => pair.Value, StringComparer.Ordinal);
            }
            foreach (var pair in report.Analysis.EntryVersions.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                blockVersions.Add(new(SourceBlockId(region, pair.Key), report.RegionId!,
                    Version(region.Parameter.Ordinal, pair.Value), Version(region.Parameter.Ordinal,
                        report.Analysis.ExitVersions[pair.Key])));
        }
    }

    internal void Begin(string blockId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blockId);
        if (activeBlockId is not null)
            throw new InvalidOperationException("The preceding transaction memory block was not ended.");
        if (!TryOrdinal(blockId, out int ordinal) || !bir.Blocks.Any(block => block.Ordinal == ordinal))
            throw new InvalidDataException("Transaction memory projection block is not an executable BIR block.");
        activeBlockOrdinal = ordinal;
        activeBlockId = blockId;
        effectCursor = 0;
        var blockSources = bir.Regions.Select(region => SourceBlockId(region, blockId)).Distinct(StringComparer.Ordinal).ToArray();
        if (blockSources.Length != 1)
            throw new InvalidDataException("Memory reports disagree on source CFG block identity.");
        activeSourceBlockId = blockSources[0];
        string[] entries = bir.Regions.Select(region => region.Report.Analysis.EntryVersions[activeSourceBlockId]).Distinct(StringComparer.Ordinal).ToArray();
        // `currentVersion` is reset per region immediately before consuming that region's access.
        currentVersion = entries.Length == 1 ? entries[0] : null;
    }

    internal void Read(IArrayElementReferenceOperation element, string indexId, string resultId, int order)
    {
        Consume(element, indexId, order, HwMemoryAccessKind.Read, valueId: null, resultId);
    }

    internal void Write(IArrayElementReferenceOperation element, string indexId, string valueId, int order)
    {
        Consume(element, indexId, order, HwMemoryAccessKind.Write, valueId, resultId: null);
    }

    internal void End()
    {
        if (activeBlockId is null || activeSourceBlockId is null)
            throw new InvalidOperationException("No transaction memory block is active.");
        foreach (TransactionMemoryRegion region in bir.Regions)
        {
            HwMemoryEffectBlockV1 block = region.Report.Blocks.Single(item => item.Id == activeSourceBlockId);
            int consumed = operations.Count(operation => operation.BlockId == activeBlockId && operation.TargetId == region.Report.RegionId);
            if (consumed != block.Accesses.Count)
                throw new InvalidDataException("Executable block did not consume every exact source memory effect.");
            string exit = region.Report.Analysis.ExitVersions[activeSourceBlockId];
            if (!StringComparer.Ordinal.Equals(exit, region.Report.Analysis.Accesses
                    .Where(access => access.BlockId == activeSourceBlockId)
                    .OrderBy(access => block.Accesses.Single(item => item.Id == access.AccessId).SequenceOrder)
                    .Select(access => access.VersionAfter).LastOrDefault() ??
                    region.Report.Analysis.EntryVersions[activeSourceBlockId]))
                throw new InvalidDataException("Projected memory effects do not terminate at the exact source block exit version.");
            if (operations.Where(operation => operation.BlockId == activeBlockId && operation.TargetId == region.Report.RegionId)
                .Select(operation => operation.InputVersion).FirstOrDefault() is int firstVersion && block.Accesses.Count != 0 &&
                firstVersion != Version(region.Parameter.Ordinal, region.Report.Analysis.EntryVersions[activeSourceBlockId]))
                throw new InvalidDataException("Projected memory access chain does not begin at the exact block entry version.");
        }
        activeBlockId = activeSourceBlockId = null;
        activeBlockOrdinal = -1;
        currentVersion = null;
    }

    internal BehavioralFunctionBoundary Attach(BehavioralFunctionBoundary boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        if (activeBlockId is not null)
            throw new InvalidOperationException("Cannot attach an unfinished memory block projection.");
        if (targets.Count != bir.Regions.Length || operations.Count != bir.Regions.Sum(region => region.Report.Analysis.Accesses.Count))
            throw new InvalidDataException("Transaction memory projection is incomplete.");
        return boundary with
        {
            MemoryTargets = targets.AsReadOnly(),
            MemoryAliasProofs = aliasProofs.AsReadOnly(),
            MemoryPhis = phis.AsReadOnly(),
            MemoryOperations = operations.OrderBy(operation => operation.Order)
                .ThenBy(operation => operation.BlockId, StringComparer.Ordinal).ToArray(),
            MemoryBlockVersions = blockVersions.AsReadOnly()
        };
    }

    private void Consume(IArrayElementReferenceOperation element, string indexId, int order,
        HwMemoryAccessKind kind, string? valueId, string? resultId)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (activeBlockId is null || activeSourceBlockId is null)
            throw new InvalidOperationException("Begin must be called before projecting a memory effect.");
        if (element.ArrayReference is not IParameterReferenceOperation parameterReference || element.Indices.Length != 1)
            throw new InvalidDataException("Transaction memory effect must reference one exact array formal and one index.");
        TransactionMemoryRegion region = bir.Regions.SingleOrDefault(item =>
            SymbolEqualityComparer.Default.Equals(item.Parameter, parameterReference.Parameter)) ??
            throw new InvalidDataException("Transaction memory effect does not bind an admitted region parameter.");
        string sourceBlock = SourceBlockId(region, activeBlockId);
        if (!StringComparer.Ordinal.Equals(sourceBlock, activeSourceBlockId))
            throw new InvalidDataException("Memory region source block identity differs from the active CFG block.");
        HwMemoryEffectBlockV1 block = region.Report.Blocks.Single(item => item.Id == sourceBlock);
        if (effectCursor >= block.Accesses.Count)
            throw new InvalidDataException("Executable memory effect is absent from the exact source report.");
        HwMemoryAccessV1 access = block.Accesses[effectCursor++];
        string expectedIdSuffix = "/" + element.Syntax.SpanStart.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (access.Kind != kind || access.SequenceOrder != order || !access.Id.EndsWith(expectedIdSuffix, StringComparison.Ordinal))
            throw new InvalidDataException("Executable memory effect differs in identity, kind, source order, or source span.");
        HwMemorySsaAccessV1 binding = region.Report.Analysis.Accesses.Single(item => item.AccessId == access.Id);
        string? before = currentVersion;
        if (before is null || !StringComparer.Ordinal.Equals(before, binding.VersionBefore) ||
            binding.BlockId != sourceBlock ||
            (kind == HwMemoryAccessKind.Read
                ? binding.ObservedVersion != before || binding.VersionAfter != before || string.IsNullOrWhiteSpace(resultId)
                : binding.ObservedVersion is not null || binding.VersionAfter == before || string.IsNullOrWhiteSpace(valueId)))
            throw new InvalidDataException("Executable memory access differs from its exact Memory SSA version binding.");
        int input = Version(region.Parameter.Ordinal, binding.VersionBefore);
        if (kind == HwMemoryAccessKind.Read)
            operations.Add(new BehavioralMemoryReadOperation(order, activeBlockId, region.Report.RegionId!,
                indexId, input, resultId!));
        else
            operations.Add(new BehavioralMemoryWriteOperation(order, activeBlockId, region.Report.RegionId!,
                indexId, input, Version(region.Parameter.Ordinal, binding.VersionAfter), valueId!));
        currentVersion = binding.VersionAfter;
    }

    private int Version(int parameterOrdinal, string sourceVersion)
    {
        var key = (parameterOrdinal, sourceVersion);
        if (typedVersions.TryGetValue(key, out int found)) return found;
        int next = typedVersions.Keys.Where(item => item.ParameterOrdinal == parameterOrdinal)
            .Select(item => typedVersions[item]).DefaultIfEmpty(-1).Max() + 1;
        typedVersions.Add(key, next);
        return next;
    }

    private string SourceBlockId(TransactionMemoryRegion region, string id)
    {
        string candidate = id;
        if (TryOrdinal(id, out int ordinal))
            candidate = "b" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool explicitEntry = region.Report.Blocks.Any(block => block.Id == "b" + bir.Entry.ToString(
            System.Globalization.CultureInfo.InvariantCulture));
        if (!explicitEntry && TryOrdinal(candidate, out int candidateOrdinal) && candidateOrdinal == bir.Entry &&
            !region.Report.Blocks.Any(block => block.Id == candidate))
            candidate = "entry";
        if (candidate == "entry" && explicitEntry)
            candidate = "b" + bir.Entry.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!region.Report.Blocks.Any(block => block.Id == candidate))
            throw new InvalidDataException("BIR block identity does not exist in the accepted memory report.");
        return candidate;
    }

    private static bool TryOrdinal(string id, out int ordinal)
    {
        if (id.StartsWith("b", StringComparison.Ordinal) &&
            int.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out ordinal)) return true;
        ordinal = -1;
        return false;
    }
}
