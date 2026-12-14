using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static partial class BehavioralEffectTransitionPrototypeChecks
{
    private static void CheckSharedBackingRegion(BehavioralEffectTransitionPrototypeValidator validator)
    {
        BehavioralEffectTransitionPrototype mustAlias = RegionModel(2, 2,
            BehavioralEffectAliasDisposition.MustAlias);
        Accept(validator, mustAlias, "exact must-alias backing projections");
        int comparisons = 0;
        foreach (bool initial in new[] { false, true })
        foreach (bool replacement in new[] { false, true })
        {
            var result = Evaluate(validator, mustAlias,
                new Dictionary<string, object> { ["region.a"] = initial, ["region.b"] = initial },
                new Dictionary<string, object> { ["input.next"] = replacement });
            Require(Equals(result.ReturnValue, replacement) &&
                Equals(result.State["region.a"], replacement) && Equals(result.State["region.b"], replacement) &&
                result.OperationTrace.SequenceEqual(new[]
                {
                    "WriteState:region.a@0->1", "ReadState:region.b@1"
                }), "Write through one must-alias view was not visible through the other at the shared version.");
            comparisons++;
        }

        BehavioralEffectTransitionPrototype disjoint = RegionModel(2, 3,
            BehavioralEffectAliasDisposition.ProvenDisjoint);
        Accept(validator, disjoint, "disjoint backing projections");
        foreach (bool first in new[] { false, true })
        foreach (bool second in new[] { false, true })
        foreach (bool replacement in new[] { false, true })
        {
            var result = Evaluate(validator, disjoint,
                new Dictionary<string, object> { ["region.a"] = first, ["region.b"] = second },
                new Dictionary<string, object> { ["input.next"] = replacement });
            Require(Equals(result.ReturnValue, second) &&
                Equals(result.State["region.a"], replacement) && Equals(result.State["region.b"], second),
                "Write to one disjoint backing projection damaged its neighbor.");
            comparisons++;
        }

        Refuse(validator, mustAlias with { AliasProofs =
            [new("region.a", "region.b", BehavioralEffectAliasDisposition.ProvenDisjoint)] },
            "overlapping shared-region views falsely declared disjoint");
        Refuse(validator, mustAlias with { AliasProofs =
            [new("region.a", "region.b", BehavioralEffectAliasDisposition.Unknown)] },
            "unknown shared-region alias");
        var staleViewRead = mustAlias.Paths[0] with
        {
            Operations = [mustAlias.Paths[0].Operations[0],
                ((BehavioralEffectReadState)mustAlias.Paths[0].Operations[1]) with { StateVersion = 0 }]
        };
        Refuse(validator, mustAlias with { Paths = [staleViewRead] },
            "stale shared-region version through alias view");

        BehavioralEffectTransitionPrototype separatedKey = mustAlias with
        {
            ModelName = "synthetic.region-key-namespace-collision",
            StateTargets =
            [
                new("region.a", Bool),
                new("region.b", Bool, "target:region.a", 0, 1)
            ],
            AliasProofs = [new("region.a", "region.b",
                BehavioralEffectAliasDisposition.ProvenDisjoint)],
            Paths = [mustAlias.Paths[0] with
            {
                Id = "single",
                Operations = [new BehavioralEffectWriteState(0, "region.a", 0, 1, "input.next"),
                    new BehavioralEffectReadState(1, "region.b", 0, "state.read")],
                ReturnStateVersions = new Dictionary<string, int>
                    { ["region.a"] = 1, ["region.b"] = 0 }
            }]
        };
        Accept(validator, separatedKey, "storage key namespace collision refusal parity");
        var collisionResult = Evaluate(validator, separatedKey,
            new Dictionary<string, object> { ["region.a"] = false, ["region.b"] = true },
            new Dictionary<string, object> { ["input.next"] = true });
        Require(Equals(collisionResult.ReturnValue, true) &&
            Equals(collisionResult.State["region.a"], true) &&
            Equals(collisionResult.State["region.b"], true),
            "Namespaced backing identities merged an unrelated target with a region.");

        var mismatchedInitial = new Dictionary<string, object> { ["region.a"] = false, ["region.b"] = true };
        Require(!validator.TryEvaluate(mustAlias, mismatchedInitial,
                new Dictionary<string, object> { ["input.next"] = true }, out var refused, out _) &&
            refused is null && Equals(mismatchedInitial["region.a"], false) &&
            Equals(mismatchedInitial["region.b"], true),
            "Conflicting must-alias initial projections were accepted or mutated.");

        Console.WriteLine($"DiagnosticOnly shared backing regions PASS comparisons={comparisons} " +
            "mustAlias=write-visible disjoint=preserved overlap=refused");
    }

    private static BehavioralEffectTransitionPrototype RegionModel(int leftOffset, int rightOffset,
        BehavioralEffectAliasDisposition disposition)
    {
        bool mustAlias = disposition == BehavioralEffectAliasDisposition.MustAlias;
        return new BehavioralEffectTransitionPrototype(
            $"synthetic.shared-region.{disposition}.{leftOffset}.{rightOffset}",
            [
                new("input.next", Bool, BehavioralEffectValueKind.Input),
                new("state.read", Bool, BehavioralEffectValueKind.StateRead)
            ],
            [
                new("region.a", Bool, "shared.word", leftOffset, 1),
                new("region.b", Bool, "shared.word", rightOffset, 1)
            ],
            [new("region.a", "region.b", disposition)],
            [],
            [new("single", [],
                [new BehavioralEffectWriteState(0, "region.a", 0, 1, "input.next"),
                 new BehavioralEffectReadState(1, "region.b", 1, "state.read")],
                new Dictionary<string, int> { ["region.a"] = 1, ["region.b"] = 1 }, "state.read")],
            Bool);
    }
}
