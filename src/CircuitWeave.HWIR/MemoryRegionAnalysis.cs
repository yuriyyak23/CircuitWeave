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
    long SequenceOrder, HwMemoryAccessKind Kind);

public sealed record HwMemoryAccessVersionV1(string AccessId, long VersionBefore,
    long VersionAfter, long? ObservedVersion);

public sealed record HwMemoryRegionAnalysisV1(
    IReadOnlyList<HwMemoryAccessVersionV1> Versions,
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
            bool disjoint = leftRegion.ProvenDisjointRegionIds?.Contains(rightRegion.Id) == true &&
                rightRegion.ProvenDisjointRegionIds?.Contains(leftRegion.Id) == true;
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
            bool disjoint = leftRegion.ProvenDisjointRegionIds?.Contains(rightRegion.Id) == true &&
                rightRegion.ProvenDisjointRegionIds?.Contains(leftRegion.Id) == true;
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

    internal static bool IsPowerOfTwoExtent(int extent) => extent > 0 && (extent & (extent - 1)) == 0;

    private static bool ValidView(HwMemoryRegionV1 region, HwMemoryViewV1 view) =>
        !string.IsNullOrWhiteSpace(region.Id) && !string.IsNullOrWhiteSpace(view.Id) &&
        StringComparer.Ordinal.Equals(view.RegionId, region.Id) &&
        ValidRange(region.Extent, view.Offset, view.Extent) && view.Extent != 0;

    private static bool ValidRange(ulong extent, ulong offset, ulong length) =>
        length <= extent && offset <= extent - length;
}
