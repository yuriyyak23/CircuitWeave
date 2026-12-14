using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Model-level checks only; these do not extract or lower Actual8080 ADC.</summary>
internal static class BehavioralEffectTransitionPrototypeChecks
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType Byte = new("byte", 8, false, false);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    public static void Run()
    {
        BehavioralEffectTransitionPrototype carryModel = CreateCarryShapedModel();
        BehavioralEffectTransitionPrototypeValidator validator = new();
        Accept(validator, carryModel, "Carry-shaped diamond");
        CheckCarryOracle(validator, carryModel);
        CheckMutations(validator, carryModel);

        BehavioralEffectTransitionPrototype branchReadModel = CreateBranchLocalReadModel();
        Accept(validator, branchReadModel, "branch-local ReadState");
        CheckBranchLocalReadOracle(validator, branchReadModel);
        CheckBranchLocalReadMutation(validator, branchReadModel);

        BehavioralEffectTransitionPrototype counterModel = CreateEnabledCounterModel();
        Accept(validator, counterModel, "non-8080 enabled-counter/clear");
        CheckCounterOracle(validator, counterModel);
    }

    private static BehavioralEffectTransitionPrototype CreateCarryShapedModel(bool swapPredicates = false)
    {
        BehavioralEffectValue[] values =
        [
            new("carry.read", Bool, BehavioralEffectValueKind.StateRead),
            new("pc.read", U16, BehavioralEffectValueKind.StateRead),
            new("result.with-carry", Byte, BehavioralEffectValueKind.ExistingSsa),
            new("result.without-carry", Byte, BehavioralEffectValueKind.ExistingSsa),
            new("carry.next-true", Bool, BehavioralEffectValueKind.ExistingSsa),
            new("carry.next-false", Bool, BehavioralEffectValueKind.ExistingSsa),
            new("pc.next", U16, BehavioralEffectValueKind.ExistingSsa)
        ];
        BehavioralEffectStateTarget[] targets =
        [new("fixture.state.carry", Bool), new("fixture.state.pc", U16)];
        bool truePredicate = !swapPredicates;
        bool falsePredicate = swapPredicates;
        BehavioralEffectPath[] paths =
        [
            new("carry-true-path",
                [new BehavioralEffectPredicate("carry.read", truePredicate)],
                [new BehavioralEffectWriteState(0, "fixture.state.carry", 0, 1, "carry.next-true"),
                 new BehavioralEffectWriteState(1, "fixture.state.pc", 0, 1, "pc.next")],
                new Dictionary<string, int>(StringComparer.Ordinal)
                { ["fixture.state.carry"] = 1, ["fixture.state.pc"] = 1 },
                "result.with-carry"),
            new("carry-false-path",
                [new BehavioralEffectPredicate("carry.read", falsePredicate)],
                [new BehavioralEffectWriteState(0, "fixture.state.carry", 0, 1, "carry.next-false"),
                 new BehavioralEffectWriteState(1, "fixture.state.pc", 0, 1, "pc.next")],
                new Dictionary<string, int>(StringComparer.Ordinal)
                { ["fixture.state.carry"] = 1, ["fixture.state.pc"] = 1 },
                "result.without-carry")
        ];

        return new BehavioralEffectTransitionPrototype(
            "synthetic.carry-shaped-diamond.model-only",
            values,
            targets,
            [new BehavioralEffectAliasProof("fixture.state.carry", "fixture.state.pc",
                BehavioralEffectAliasDisposition.ProvenDisjoint)],
            [new BehavioralEffectReadState(0, "fixture.state.carry", 0, "carry.read"),
             new BehavioralEffectReadState(1, "fixture.state.pc", 0, "pc.read")],
            paths,
            Byte);
    }

    private static BehavioralEffectTransitionPrototype CreateEnabledCounterModel()
    {
        BehavioralEffectValue[] values =
        [
            new("input.enabled", Bool, BehavioralEffectValueKind.Input),
            new("input.clear", Bool, BehavioralEffectValueKind.Input),
            new("counter.read", U16, BehavioralEffectValueKind.StateRead),
            new("counter.incremented", U16, BehavioralEffectValueKind.ExistingSsa),
            new("counter.zero", U16, BehavioralEffectValueKind.ExistingSsa)
        ];
        BehavioralEffectPath MakePath(string id, bool clear, bool enabled,
            string valueId, int returnedVersion, bool write) => new(id,
            [new BehavioralEffectPredicate("input.clear", clear),
             new BehavioralEffectPredicate("input.enabled", enabled)],
            write ? [new BehavioralEffectWriteState(0, "fixture.counter", 0, 1, valueId)] : [],
            new Dictionary<string, int>(StringComparer.Ordinal)
            { ["fixture.counter"] = returnedVersion }, valueId);

        return new BehavioralEffectTransitionPrototype(
            "synthetic.non8080.enabled-counter-clear.model-only",
            values,
            [new BehavioralEffectStateTarget("fixture.counter", U16)],
            [],
            [new BehavioralEffectReadState(0, "fixture.counter", 0, "counter.read")],
            [
                MakePath("clear-and-enabled", true, true, "counter.zero", 1, true),
                MakePath("clear-and-disabled", true, false, "counter.zero", 1, true),
                MakePath("increment", false, true, "counter.incremented", 1, true),
                MakePath("hold", false, false, "counter.read", 0, false)
            ],
            U16);
    }

    private static BehavioralEffectTransitionPrototype CreateBranchLocalReadModel()
    {
        BehavioralEffectValue[] values =
        [
            new("input.condition", Bool, BehavioralEffectValueKind.Input),
            new("true.state.read", Bool, BehavioralEffectValueKind.StateRead),
            new("false.state.read", Bool, BehavioralEffectValueKind.StateRead)
        ];
        const string target = "fixture.state.enabled";
        return new BehavioralEffectTransitionPrototype(
            "synthetic.branch-local-read.model-only",
            values,
            [new BehavioralEffectStateTarget(target, Bool)],
            [],
            [],
            [
                new("condition-true",
                    [new BehavioralEffectPredicate("input.condition", true)],
                    [new BehavioralEffectReadState(0, target, 0, "true.state.read")],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [target] = 0 },
                    "true.state.read"),
                new("condition-false",
                    [new BehavioralEffectPredicate("input.condition", false)],
                    [new BehavioralEffectReadState(0, target, 0, "false.state.read")],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [target] = 0 },
                    "false.state.read")
            ],
            Bool);
    }

    private static void CheckBranchLocalReadOracle(
        BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        foreach (bool condition in new[] { false, true })
        foreach (bool stateValue in new[] { false, true })
        {
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model,
                new Dictionary<string, object>(StringComparer.Ordinal)
                    { ["fixture.state.enabled"] = stateValue },
                new Dictionary<string, object>(StringComparer.Ordinal)
                    { ["input.condition"] = condition });
            Require(evaluated.PathId == (condition ? "condition-true" : "condition-false") &&
                    Equals(evaluated.ReturnValue, stateValue) &&
                    Equals(evaluated.State["fixture.state.enabled"], stateValue),
                "Branch-local ReadState differs from its reference value/state oracle.");
        }
    }

    private static void CheckBranchLocalReadMutation(
        BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        BehavioralEffectPath first = model.Paths[0];
        Refuse(validator, model with
        {
            Paths = [first with
            {
                Operations = [first.Operations[0],
                    new BehavioralEffectReadState(1, "fixture.state.enabled", 0, "true.state.read")]
            }, model.Paths[1]]
        }, "duplicate branch-local ReadState definition");
    }

    private static void CheckCarryOracle(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        foreach (bool initialCarry in new[] { false, true })
        {
            ushort initialPc = 0x1234;
            byte expectedResult = initialCarry ? (byte)0xA5 : (byte)0x39;
            var inputSsa = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["result.with-carry"] = (byte)0xA5,
                ["result.without-carry"] = (byte)0x39,
                ["carry.next-true"] = true,
                ["carry.next-false"] = false,
                ["pc.next"] = unchecked((ushort)(initialPc + 1))
            };
            var initial = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["fixture.state.carry"] = initialCarry,
                ["fixture.state.pc"] = initialPc
            };
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model, initial, inputSsa);
            string expectedPath = initialCarry ? "carry-true-path" : "carry-false-path";
            bool expectedCarry = initialCarry;
            ushort expectedPc = unchecked((ushort)(initialPc + 1));
            Require(evaluated.PathId == expectedPath && Equals(evaluated.ReturnValue, expectedResult) &&
                    Equals(evaluated.State["fixture.state.carry"], expectedCarry) &&
                    Equals(evaluated.State["fixture.state.pc"], expectedPc),
                "Carry-shaped model differs from its independent branch/state oracle.");
        }
    }

    private static void CheckCounterOracle(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        foreach (ushort before in new ushort[] { 0, 7, ushort.MaxValue })
        foreach (bool clear in new[] { false, true })
        foreach (bool enabled in new[] { false, true })
        {
            ushort incremented = unchecked((ushort)(before + 1));
            ushort expected = clear ? (ushort)0 : enabled ? incremented : before;
            var initial = new Dictionary<string, object>(StringComparer.Ordinal)
            { ["fixture.counter"] = before };
            var inputs = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["input.enabled"] = enabled,
                ["input.clear"] = clear,
                ["counter.incremented"] = incremented,
                ["counter.zero"] = (ushort)0
            };
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model, initial, inputs);
            Require(Equals(evaluated.ReturnValue, expected) &&
                    Equals(evaluated.State["fixture.counter"], expected),
                "Non-8080 clear/enable model differs from its independent transition oracle.");
        }
    }

    private static void CheckMutations(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        BehavioralEffectPath[] swappedPaths = model.Paths.Select(path => path with
        {
            Predicates = path.Predicates.Select(predicate => predicate with
                { ExpectedValue = !predicate.ExpectedValue }).ToArray()
        }).ToArray();
        BehavioralEffectTransitionPrototype swappedPredicate = model with { Paths = swappedPaths };
        Accept(validator, swappedPredicate, "swapped-predicate mutation shape");
        var carryInputs = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["result.with-carry"] = (byte)0xA5,
            ["result.without-carry"] = (byte)0x39,
            ["carry.next-true"] = true,
            ["carry.next-false"] = false,
            ["pc.next"] = (ushort)0x1235
        };
        var carryState = new Dictionary<string, object>(StringComparer.Ordinal)
        { ["fixture.state.carry"] = true, ["fixture.state.pc"] = (ushort)0x1234 };
        BehavioralEffectEvaluation swappedResult = Evaluate(validator, swappedPredicate, carryState, carryInputs);
        Require(swappedResult.PathId != "carry-true-path" || !Equals(swappedResult.ReturnValue, (byte)0xA5),
            "Independent oracle did not detect the swapped path-predicate mutation.");

        BehavioralEffectPath first = model.Paths[0];
        Dictionary<string, int> staleReturn = first.ReturnStateVersions.ToDictionary(
            pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        staleReturn["fixture.state.carry"] = 0;
        Refuse(validator, model with
        {
            Paths = [first with { ReturnStateVersions = staleReturn }, model.Paths[1]]
        }, "stale state return version");

        BehavioralEffectPath[] reordered =
        [first with { Operations = first.Operations.Reverse().ToArray() }, model.Paths[1]];
        Refuse(validator, model with { Paths = reordered }, "reordered effects");

        BehavioralEffectPath missingWrite = first with
        {
            Operations = [first.Operations[0]],
            ReturnStateVersions = new Dictionary<string, int>(StringComparer.Ordinal)
            { ["fixture.state.carry"] = 1, ["fixture.state.pc"] = 1 }
        };
        Refuse(validator, model with { Paths = [missingWrite, model.Paths[1]] }, "missing state write");

        BehavioralEffectOperation duplicateCarryWrite =
            new BehavioralEffectWriteState(1, "fixture.state.carry", 1, 2, "carry.next-true");
        BehavioralEffectPath duplicateWrite = first with
        {
            Operations = [first.Operations[0], duplicateCarryWrite,
                first.Operations[1] with { Order = 2 }]
        };
        Refuse(validator, model with { Paths = [duplicateWrite, model.Paths[1]] }, "duplicate state write");

        BehavioralEffectValue[] wrongTypes = model.Values.Select(value => value.Id == "carry.next-true"
            ? value with { Type = Byte } : value).ToArray();
        Refuse(validator, model with { Values = wrongTypes }, "state/value type mismatch");

        BehavioralEffectAliasProof[] unknownAlias = model.AliasProofs.Select(proof => proof with
        { Disposition = BehavioralEffectAliasDisposition.Unknown }).ToArray();
        Refuse(validator, model with { AliasProofs = unknownAlias }, "unknown alias");
    }

    private static BehavioralEffectEvaluation Evaluate(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, IReadOnlyDictionary<string, object> initial,
        IReadOnlyDictionary<string, object> values)
    {
        if (!validator.TryEvaluate(model, initial, values,
                out BehavioralEffectEvaluation? result, out string? refusal) || result is null)
            throw new InvalidDataException($"Expected diagnostic model evaluation; refused: {refusal}");
        return result;
    }

    private static void Accept(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, string name)
    {
        BehavioralEffectValidationResult result = validator.Validate(model);
        Require(result.Valid, $"Expected '{name}' to validate; refused: {result.Refusal}");
    }

    private static void Refuse(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, string name)
    {
        BehavioralEffectValidationResult result = validator.Validate(model);
        Require(!result.Valid, $"Expected '{name}' mutation to refuse.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
