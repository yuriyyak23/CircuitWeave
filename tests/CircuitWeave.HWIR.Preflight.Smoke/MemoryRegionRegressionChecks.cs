using CircuitWeave.HWIR;

internal static class MemoryRegionRegressionChecks
{
    public static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        var left = new HwMemoryRegionV1("A", 8, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "b" });
        var right = new HwMemoryRegionV1("B", 8, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a" });
        var lv = new HwMemoryViewV1("av", "A", 0, 8);
        var rv = new HwMemoryViewV1("bv", "B", 0, 8);
        Check(HwMemoryRegionAnalyzerV1.ClassifyAlias(left, lv, 0, 1, right, rv, 0, 1) == HwMemoryAliasKind.MayAlias,
            "Disjoint region evidence must match ordinal identities.");
        Check(HwMemoryRegionAnalyzerV1.ClassifySymbolicAddresses(left, lv, "x", right, rv, "x") == HwMemoryAliasKind.MayAlias,
            "Symbolic disjoint evidence must match ordinal identities.");
        left = left with { ProvenDisjointRegionIds = new HashSet<string>(StringComparer.Ordinal) { "B" } };
        right = right with { ProvenDisjointRegionIds = new HashSet<string>(StringComparer.Ordinal) { "A" } };
        Check(HwMemoryRegionAnalyzerV1.ClassifyAlias(left, lv, 0, 1, right, rv, 0, 1) == HwMemoryAliasKind.ProvenDisjoint,
            "Mutual ordinal evidence proves disjointness.");

        var write = new HwMemoryAccessV1("write", "av", 0, 1, 0, HwMemoryAccessKind.Write);
        var read = new HwMemoryAccessV1("read", "av", 0, 1, 0, HwMemoryAccessKind.Read);
        HwMemoryEffectBlockV1[] blocks =
        [
            new("entry", [], ["yes", "no"], []),
            new("yes", ["entry"], ["join"], [write]),
            new("no", ["entry"], ["join"], []),
            new("join", ["yes", "no"], [], [read])
        ];
        var ssa = HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(left, [lv], blocks, "entry");
        Check(ssa.Accepted && ssa.Phis.Count == 1 && ssa.Accesses.Single(a => a.AccessId == "read").ObservedVersion == ssa.Phis[0].Id,
            "A read after a conditional write observes the memory phi.");
        var badView = blocks.ToArray();
        badView[3] = badView[3] with { Accesses = [read with { ViewId = null! }] };
        Check(!HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(left, [lv], badView, "entry").Accepted,
            "Null view identity must be refused.");
        var badEdge = blocks.ToArray();
        badEdge[0] = badEdge[0] with { Successors = [null!] };
        Check(!HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(left, [lv], badEdge, "entry").Accepted,
            "Null CFG edge identity must be refused.");
    }
}
