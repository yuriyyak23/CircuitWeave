using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static partial class BehavioralEffectTransitionPrototypeChecks
{
    private static void CheckPackedStateSlices(BehavioralEffectTransitionPrototypeValidator validator)
    {
        Require(BehavioralEffectTransitionPrototypeValidator.TryNextVersion(int.MaxValue - 1,
                out int highestNextVersion) && highestNextVersion == int.MaxValue &&
            !BehavioralEffectTransitionPrototypeValidator.TryNextVersion(int.MaxValue, out _) &&
            !BehavioralEffectTransitionPrototypeValidator.TryNextVersion(-1, out _),
            "State version successor accepted overflow or a negative input.");

        int comparisons = 0;
        for (int width = 1; width <= 4; width++)
        for (int offset = 0; offset + width <= 8; offset++)
        {
            var fieldType = width == 1 ? Bool : Byte;
            var model = MakeModel(width, offset, fieldType);
            Accept(validator, model, $"packed PSW slice {offset}+{width}");
            int limit = 1 << width;
            for (int original = 0; original <= byte.MaxValue; original++)
            for (int field = 0; field < limit; field++)
            {
                object supplied = width == 1 ? field != 0 : (byte)field;
                var inputs = new Dictionary<string, object> { ["input.field"] = supplied };
                var initial = new Dictionary<string, object> { ["fixture.psw"] = (byte)original };
                var result = Evaluate(validator, model, initial, inputs);
                int expectedBits = original;
                for (int bitIndex = 0; bitIndex < width; bitIndex++)
                {
                    int absoluteBit = offset + bitIndex;
                    bool set = ((field >> bitIndex) & 1) != 0;
                    expectedBits = set
                        ? expectedBits | (1 << absoluteBit)
                        : expectedBits & ~(1 << absoluteBit);
                }
                byte expected = (byte)expectedBits;
                Require(result.PathId == "single-path" && Equals(result.ReturnValue, expected) &&
                    Equals(result.State["fixture.psw"], expected) &&
                    result.OperationTrace.SequenceEqual(new[]
                    {
                        $"ReadBits:fixture.psw[{offset}:{width}]@0",
                        $"WriteBits:fixture.psw[{offset}:{width}]@0->1",
                        "ReadState:fixture.psw@1"
                    }), "Packed state update failed to preserve residual bits or exact effect order.");
                comparisons++;
            }
        }

        var bitModel = MakeModel(1, 3, Bool);
        var path = bitModel.Paths[0];
        Refuse(validator, bitModel with { Paths = [path with { Operations =
            [new BehavioralEffectReadBits(0, "fixture.psw", 0, 0, 9, "field.read"),
             path.Operations[1], path.Operations[2]] }] }, "out-of-range slice");
        Refuse(validator, bitModel with { Paths = [path with { Operations =
            [new BehavioralEffectReadBits(0, "fixture.psw", 0, 7, 2, "field.read"),
             path.Operations[1], path.Operations[2]] }] }, "cross-byte slice");
        Refuse(validator, bitModel with { Paths = [path with { Operations =
            [path.Operations[0], new BehavioralEffectWriteBits(1, "fixture.psw", 1, 2, 3, 1, "input.field"),
             path.Operations[2]] }] }, "stale field write");
        foreach (int hostileOffset in new[] { int.MaxValue, int.MinValue })
            Refuse(validator, bitModel with { Paths = [path with { Operations =
                [new BehavioralEffectReadBits(0, "fixture.psw", 0, hostileOffset, 1, "field.read"),
                 path.Operations[1], path.Operations[2]] }] }, "overflowing slice offset");
        Refuse(validator, bitModel with { StateTargets =
            [new("fixture.psw", Byte, "fixture.psw.root", int.MaxValue, 8)] },
            "overflowing region offset");

        var wrongReadModifyWrite = bitModel with { Paths = [path with { Operations =
            [path.Operations[0],
             new BehavioralEffectWriteBits(1, "fixture.psw", 0, 1, 3, 1, "field.read"),
             path.Operations[2]] }] };
        Accept(validator, wrongReadModifyWrite, "well-typed stale field value mutation");
        var expectedAfterSet = Evaluate(validator, bitModel,
            new Dictionary<string, object> { ["fixture.psw"] = (byte)0x02 },
            new Dictionary<string, object> { ["input.field"] = true });
        var mutatedAfterSet = Evaluate(validator, wrongReadModifyWrite,
            new Dictionary<string, object> { ["fixture.psw"] = (byte)0x02 },
            new Dictionary<string, object> { ["input.field"] = true });
        Require(Equals(expectedAfterSet.ReturnValue, (byte)0x0A) &&
            Equals(mutatedAfterSet.ReturnValue, (byte)0x02),
            "Independent oracle did not detect the stale field-value mutation.");
        var wrongType = MakeModel(2, 2, Bool);
        Refuse(validator, wrongType, "multi-bitModel Boolean width");
        var twoBits = MakeModel(2, 2, Byte);
        var invalidField = new Dictionary<string, object> { ["input.field"] = (byte)4 };
        var unchanged = new Dictionary<string, object> { ["fixture.psw"] = (byte)0xA5 };
        Require(!validator.TryEvaluate(twoBits, unchanged, invalidField, out var invalidResult, out _) &&
            invalidResult is null && Equals(unchanged["fixture.psw"], (byte)0xA5),
            "Out-of-range field value was accepted or leaked a partial state change.");
        var overlap = MakeModel(1, 3, Bool) with
        {
            StateTargets =
            [
                new("fixture.psw", Byte, "fixture.psw.all", 0, 8),
                new("fixture.psw.flag", Bool, "fixture.psw.all", 3, 1)
            ],
            AliasProofs = [new("fixture.psw", "fixture.psw.flag",
                BehavioralEffectAliasDisposition.ProvenDisjoint)]
        };
        Refuse(validator, overlap, "overlapping packed state target alias");
        var disjointSameStorage = overlap with
        {
            StateTargets =
            [
                new("fixture.psw", Byte, "fixture.psw.all", 0, 8),
                new("fixture.psw.flag", Bool, "fixture.psw.all", 0, 1)
            ]
        };
        Refuse(validator, disjointSameStorage, "disjoint projections without shared backing semantics");
        Refuse(validator, bitModel with { AliasProofs = [new("fixture.psw", "missing",
            BehavioralEffectAliasDisposition.ProvenDisjoint)] }, "foreign alias proof target");

        Console.WriteLine($"DiagnosticOnly packed state slices PASS comparisons={comparisons} widths=1..4 " +
            "residualBitsPreserved=true alias=overlap-refused mutations=passed");
    }

    private static BehavioralEffectTransitionPrototype MakeModel(int width, int offset,
        BehavioralScalarType fieldType)
    {
        BehavioralEffectValue[] values =
        [
            new("input.field", fieldType, BehavioralEffectValueKind.Input),
            new("field.read", fieldType, BehavioralEffectValueKind.StateRead),
            new("state.final", Byte, BehavioralEffectValueKind.StateRead)
        ];
        return new BehavioralEffectTransitionPrototype(
            $"synthetic.psw.slice-{offset}-{width}.model-only",
            values,
            [new BehavioralEffectStateTarget("fixture.psw", Byte, "fixture.psw.root", 0, 8)],
            [],
            [],
            [new BehavioralEffectPath("single-path", [],
                [
                    new BehavioralEffectReadBits(0, "fixture.psw", 0, offset, width, "field.read"),
                    new BehavioralEffectWriteBits(1, "fixture.psw", 0, 1, offset, width, "input.field"),
                    new BehavioralEffectReadState(2, "fixture.psw", 1, "state.final")
                ],
                new Dictionary<string, int> { ["fixture.psw"] = 1 }, "state.final")],
            Byte);
    }
}


