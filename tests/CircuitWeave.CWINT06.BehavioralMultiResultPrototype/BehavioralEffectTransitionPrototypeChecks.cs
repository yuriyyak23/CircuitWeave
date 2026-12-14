using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Model-level checks only; these do not extract or lower Actual8080 ADC.</summary>
internal static partial class BehavioralEffectTransitionPrototypeChecks
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType Byte = new("byte", 8, false, false);
    private static readonly BehavioralScalarType Int32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    public static void Run(Microsoft.CodeAnalysis.Compilation compilation, Microsoft.CodeAnalysis.IMethodSymbol method)
    {
        BehavioralEffectTransitionPrototype carryModel = CreateCarryShapedModel();
        BehavioralEffectTransitionPrototypeValidator validator = new();
        Accept(validator, carryModel, "Carry-shaped diamond");
        CheckCarryOracle(validator, carryModel);
        CheckMutations(validator, carryModel);
        CheckComputeOrderMutation(validator, carryModel);

        BehavioralEffectTransitionPrototype branchReadModel = CreateBranchLocalReadModel();
        Accept(validator, branchReadModel, "branch-local ReadState");
        CheckBranchLocalReadOracle(validator, branchReadModel);
        CheckBranchLocalReadMutation(validator, branchReadModel);

        var binding = BehavioralHelperBinding.Bind(compilation, method)
            ?? throw new InvalidDataException("Expected a total scalar increment helper.");
        validator = new(binding);
        BehavioralEffectTransitionPrototype counterModel = CreateEnabledCounterModel(binding);
        Accept(validator, counterModel, "non-8080 enabled-counter/clear");
        CheckCounterOracle(validator, counterModel);
        CheckHelperMutations(validator, counterModel);
        CheckCounterJoin(validator, counterModel);
        CheckToggleFsm(validator);
        CheckPackedStateSlices(validator);
        CheckSharedBackingRegion(validator);
        CheckFiniteMemory(validator);
        Console.WriteLine($"Counter helper={binding.Symbol} semanticSha256={binding.SemanticTextSha256} fault=TotalNonThrowing");

        Console.WriteLine("DiagnosticOnly effect-transition prototype PASS; models=carry-shaped,branch-local-read,non8080-counter,non8080-toggle-fsm; stateReadsAndWritesOrdered=true; predicatePartition=true; mutations=passed; actualOpsADC=NotLowered; HWIR=NotRun.");
    }

    private static BehavioralEffectTransitionPrototype CreateCarryShapedModel(bool swapPredicates = false)
    {
        BehavioralEffectValue[] values =
        [
            new("input.a", Byte, BehavioralEffectValueKind.Input),
            new("input.b", Byte, BehavioralEffectValueKind.Input),
            new("sum.promoted", Int32, BehavioralEffectValueKind.Computed),
            new("sum.narrowed", U16, BehavioralEffectValueKind.Computed),
            new("carry.read", Bool, BehavioralEffectValueKind.StateRead),
            new("pc.read", U16, BehavioralEffectValueKind.StateRead),
            new("sum.with-carry", U16, BehavioralEffectValueKind.Computed),
            new("result.with-carry", Byte, BehavioralEffectValueKind.Computed),
            new("result.without-carry", Byte, BehavioralEffectValueKind.Computed),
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
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.IncrementU16Unchecked,
                     "sum.with-carry", ["sum.narrowed"]),
                 new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
                     "result.with-carry", ["sum.with-carry"]),
                 new BehavioralEffectWriteState(2, "fixture.state.carry", 0, 1, "carry.next-true"),
                 new BehavioralEffectWriteState(3, "fixture.state.pc", 0, 1, "pc.next")],
                new Dictionary<string, int>(StringComparer.Ordinal)
                { ["fixture.state.carry"] = 1, ["fixture.state.pc"] = 1 },
                "result.with-carry"),
            new("carry-false-path",
                [new BehavioralEffectPredicate("carry.read", falsePredicate)],
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
                     "result.without-carry", ["sum.narrowed"]),
                 new BehavioralEffectWriteState(1, "fixture.state.carry", 0, 1, "carry.next-false"),
                 new BehavioralEffectWriteState(2, "fixture.state.pc", 0, 1, "pc.next")],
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
            [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.AddU8PromoteToI32,
                 "sum.promoted", ["input.a", "input.b"]),
             new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                 "sum.narrowed", ["sum.promoted"]),
             new BehavioralEffectReadState(2, "fixture.state.carry", 0, "carry.read"),
             new BehavioralEffectReadState(3, "fixture.state.pc", 0, "pc.read")],
            paths,
            Byte);
    }

    private static BehavioralEffectTransitionPrototype CreateEnabledCounterModel(BehavioralHelperBinding binding)
    {
        BehavioralEffectValue[] values =
        [
            new("input.enabled", Bool, BehavioralEffectValueKind.Input),
            new("input.clear", Bool, BehavioralEffectValueKind.Input),
            new("counter.read", U16, BehavioralEffectValueKind.StateRead),
            new("counter.incremented", U16, BehavioralEffectValueKind.Computed),
            new("counter.after", U16, BehavioralEffectValueKind.StateRead),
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
                new("increment", [new("input.clear", false), new("input.enabled", true)],
                    [new BehavioralHelperCall(0, binding.Symbol, binding.SemanticTextSha256,
                         BehavioralHelperFault.TotalNonThrowing, "counter.incremented", ["counter.read"]),
                     new BehavioralEffectWriteState(1, "fixture.counter", 0, 1, "counter.incremented"),
                     new BehavioralEffectReadState(2, "fixture.counter", 1, "counter.after")],
                    new Dictionary<string, int> { ["fixture.counter"] = 1 }, "counter.after"),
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

    private static void CheckToggleFsm(BehavioralEffectTransitionPrototypeValidator validator)
    {
        const string target = "fixture.fsm.enabled";
        BehavioralEffectValue[] values =
        [
            new("input.step", Bool, BehavioralEffectValueKind.Input),
            new("state.current", Bool, BehavioralEffectValueKind.StateRead),
            new("state.inverted", Bool, BehavioralEffectValueKind.Computed)
        ];
        BehavioralEffectPath[] paths =
        [
            new("toggle", [new("input.step", true)],
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.BooleanNot,
                     "state.inverted", ["state.current"]),
                 new BehavioralEffectWriteState(1, target, 0, 1, "state.inverted")],
                new Dictionary<string, int>(StringComparer.Ordinal) { [target] = 1 }, "state.inverted"),
            new("hold", [new("input.step", false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [target] = 0 }, "state.current")
        ];
        BehavioralEffectTransitionPrototype model = new(
            "synthetic.non8080.toggle-fsm.model-only", values,
            [new BehavioralEffectStateTarget(target, Bool)], [],
            [new BehavioralEffectReadState(0, target, 0, "state.current")], paths, Bool);
        Accept(validator, model, "non-8080 toggle FSM");

        foreach (bool initial in new[] { false, true })
        foreach (bool step in new[] { false, true })
        {
            BehavioralEffectEvaluation actual = Evaluate(validator, model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [target] = initial },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["input.step"] = step });
            bool expected = step ? !initial : initial;
            Require(actual.Completed && actual.PathId == (step ? "toggle" : "hold") &&
                    Equals(actual.ReturnValue, expected) && Equals(actual.State[target], expected) &&
                    actual.StateVersions![target] == (step ? 1 : 0),
                "Toggle FSM diverged from the independent next-state oracle.");
        }

        BehavioralEffectTransitionPrototype wrongResultType = model with
        {
            Values = values.Select(value => value.Id == "state.inverted"
                ? value with { Type = Byte } : value).ToArray()
        };
        Refuse(validator, wrongResultType, "BooleanNot result type mutation");
        Console.WriteLine("Non-8080 Boolean toggle FSM PASS; vectors=4; versionedWrite=true; holdVersion=0");
    }

    private static void CheckCarryOracle(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        byte[] boundaryValues = [0, 1, 0x0F, 0x7F, 0x80, 0xFF];
        int comparisons = 0;
        foreach (byte a in boundaryValues)
        foreach (byte b in boundaryValues)
        foreach (bool initialCarry in new[] { false, true })
        {
            ushort initialPc = 0x1234;
            int promotedSum = (int)a + (int)b;
            ushort narrowedSum = unchecked((ushort)promotedSum);
            ushort resultWord = initialCarry ? unchecked((ushort)(narrowedSum + 1)) : narrowedSum;
            byte expectedResult = unchecked((byte)resultWord);
            var inputSsa = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["input.a"] = a,
                ["input.b"] = b,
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
            List<string> trace = evaluated.OperationTrace.ToList();
            int computeIndex = trace.FindIndex(operation =>
                operation.StartsWith("Compute:AddU8PromoteToI32:", StringComparison.Ordinal));
            int carryReadIndex = trace.FindIndex(operation =>
                operation == "ReadState:fixture.state.carry@0");
            int branchComputeIndex = trace.FindIndex(operation =>
                operation.StartsWith(initialCarry ? "Compute:IncrementU16Unchecked:" :
                    "Compute:TruncateU16ToU8Unchecked:", StringComparison.Ordinal));
            int firstWriteIndex = trace.FindIndex(operation =>
                operation.StartsWith("WriteState:", StringComparison.Ordinal));
            Require(computeIndex >= 0 && carryReadIndex > computeIndex &&
                    branchComputeIndex > carryReadIndex && firstWriteIndex > branchComputeIndex,
                "Ordered operation trace did not preserve compute-before-Carry and branch-compute-before-write.");
            comparisons++;
        }
        Require(comparisons == boundaryValues.Length * boundaryValues.Length * 2,
            "Carry-shaped independent boundary grid did not cover all inputs and Carry values.");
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
                ["counter.zero"] = (ushort)0
            };
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model, initial, inputs);
            string path = clear ? (enabled ? "clear-and-enabled" : "clear-and-disabled") :
                enabled ? "increment" : "hold";
            Require(evaluated.PathId == path && Equals(evaluated.ReturnValue, expected) &&
                    Equals(evaluated.State["fixture.counter"], expected),
                "Non-8080 clear/enable model differs from its independent transition oracle.");
            if (!clear && enabled)
                Require(evaluated.OperationTrace is ["ReadState:fixture.counter@0", var helper,
                        "Compute:IncrementU16Unchecked:counter.incremented",
                        "WriteState:fixture.counter@0->1", "ReadState:fixture.counter@1"] &&
                    helper.StartsWith("Helper:", StringComparison.Ordinal), "Invalid helper/readback order.");
            else
                Require(evaluated.OperationTrace.Count == (clear ? 2 : 1) &&
                    !evaluated.OperationTrace.Any(op => op.StartsWith("Helper:", StringComparison.Ordinal)),
                    "Inactive helper was evaluated.");
        }
    }

    private static void CheckHelperMutations(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        var path = model.Paths.Single(p => p.Id == "increment");
        var call = (BehavioralHelperCall)path.Operations[0];
        var read = (BehavioralEffectReadState)path.Operations[2];
        BehavioralEffectTransitionPrototype Change(BehavioralHelperCall helper, BehavioralEffectReadState after) =>
            model with { Paths = model.Paths.Select(p => p != path ? p : p with
                { Operations = [helper, path.Operations[1], after] }).ToArray() };
        Refuse(new(), model, "missing scalar helper binding");
        Refuse(validator, Change(call with { Symbol = call.Symbol + ".other" }, read), "foreign helper");
        Refuse(validator, Change(call with { SemanticTextSha256 = new string('0', 64) }, read), "stale body");
        Refuse(validator, Change(call with { OperandValueIds = ["input.clear"] }, read), "helper input type");
        Refuse(validator, Change(call, read with { StateVersion = 0 }), "read after write at stale version");
        foreach (var fault in new[] { BehavioralHelperFault.Unknown, BehavioralHelperFault.MayThrow })
        {
            var unsafeModel = Change(call with { Fault = fault }, read);
            Refuse(validator, unsafeModel, "unproven helper totality");
            // Refuse the whole model before executing even a path bypassing the call.
            var state = new Dictionary<string, object> { ["fixture.counter"] = (ushort)9 };
            Require(!validator.TryEvaluate(unsafeModel, state, new Dictionary<string, object>
                { ["input.enabled"] = false, ["input.clear"] = true, ["counter.zero"] = (ushort)0 },
                out var result, out var reason) && result is null &&
                reason?.Contains("fault boundary", StringComparison.Ordinal) == true &&
                Equals(state["fixture.counter"], (ushort)9), "Unproven helper escaped preflight.");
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
            ["input.a"] = (byte)1,
            ["input.b"] = (byte)2,
            ["carry.next-true"] = true,
            ["carry.next-false"] = false,
            ["pc.next"] = (ushort)0x1235
        };
        var carryState = new Dictionary<string, object>(StringComparer.Ordinal)
        { ["fixture.state.carry"] = true, ["fixture.state.pc"] = (ushort)0x1234 };
        BehavioralEffectEvaluation swappedResult = Evaluate(validator, swappedPredicate, carryState, carryInputs);
        var original = Evaluate(validator, model, carryState, carryInputs);
        Require(original.PathId == "carry-true-path" && Equals(original.ReturnValue, (byte)4) &&
                Equals(original.State["fixture.state.carry"], true) &&
                swappedResult.PathId == "carry-false-path" && Equals(swappedResult.ReturnValue, (byte)3) &&
                Equals(swappedResult.State["fixture.state.carry"], false),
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
            new BehavioralEffectWriteState(3, "fixture.state.carry", 1, 2, "carry.next-true");
        BehavioralEffectPath duplicateWrite = first with
        {
            Operations = [first.Operations[0], first.Operations[1],
                first.Operations[2], duplicateCarryWrite, first.Operations[3] with { Order = 4 }]
        };
        Refuse(validator, model with { Paths = [duplicateWrite, model.Paths[1]] }, "duplicate state write");

        BehavioralEffectValue[] wrongTypes = model.Values.Select(value => value.Id == "carry.next-true"
            ? value with { Type = Byte } : value).ToArray();
        Refuse(validator, model with { Values = wrongTypes }, "state/value type mismatch");

        BehavioralEffectValue[] wrongComputeType = model.Values.Select(value => value.Id == "sum.promoted"
            ? value with { Type = U16 } : value).ToArray();
        Refuse(validator, model with { Values = wrongComputeType }, "Compute result type mismatch");

        BehavioralEffectOperation[] missingComputeDefinition =
        [
            new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                "sum.narrowed", ["sum.promoted"]),
            new BehavioralEffectReadState(1, "fixture.state.carry", 0, "carry.read"),
            new BehavioralEffectReadState(2, "fixture.state.pc", 0, "pc.read")
        ];
        Refuse(validator, model with { Prelude = missingComputeDefinition }, "Compute use before definition");

        BehavioralEffectAliasProof[] unknownAlias = model.AliasProofs.Select(proof => proof with
        { Disposition = BehavioralEffectAliasDisposition.Unknown }).ToArray();
        Refuse(validator, model with { AliasProofs = unknownAlias }, "unknown alias");
    }

    private static void CheckComputeOrderMutation(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        BehavioralEffectOperation[] reorderedPrelude =
        [
            new BehavioralEffectReadState(0, "fixture.state.carry", 0, "carry.read"),
            new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.AddU8PromoteToI32,
                "sum.promoted", ["input.a", "input.b"]),
            new BehavioralEffectCompute(2, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                "sum.narrowed", ["sum.promoted"]),
            new BehavioralEffectReadState(3, "fixture.state.pc", 0, "pc.read")
        ];
        BehavioralEffectTransitionPrototype reorderedModel = model with { Prelude = reorderedPrelude };
        Accept(validator, reorderedModel, "compute/read order mutation shape");

        BehavioralEffectEvaluation evaluated = Evaluate(validator, reorderedModel,
            new Dictionary<string, object>(StringComparer.Ordinal)
            { ["fixture.state.carry"] = true, ["fixture.state.pc"] = (ushort)0x1234 },
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["input.a"] = (byte)1,
                ["input.b"] = (byte)2,
                ["carry.next-true"] = true,
                ["carry.next-false"] = false,
                ["pc.next"] = (ushort)0x1235
            });
        int computeIndex = evaluated.OperationTrace.ToList().FindIndex(operation =>
            operation.StartsWith("Compute:AddU8PromoteToI32:", StringComparison.Ordinal));
        int carryReadIndex = evaluated.OperationTrace.ToList().FindIndex(operation =>
            operation == "ReadState:fixture.state.carry@0");
        Require(carryReadIndex >= 0 && computeIndex > carryReadIndex,
            "Independent operation-order check failed to detect a Compute/ReadState reorder.");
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
