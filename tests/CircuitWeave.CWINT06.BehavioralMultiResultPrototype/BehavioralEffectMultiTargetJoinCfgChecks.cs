using System.Reflection;
using System.Runtime.Loader;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-derived two-target state join; fixture-scoped and DiagnosticOnly.</summary>
internal static class BehavioralEffectMultiTargetJoinCfgChecks
{
    private const string SemanticPin = "e721298d3fabb838674b25c9600ee965d7d8350e6f0caa21ad777a93ee09f923";
    private const string CountTarget = "state.count";
    private const string SampleTarget = "state.sample";

    public static void Run(Compilation compilation, IMethodSymbol method, byte[] pe,
        BehavioralFunctionBoundary boundary)
    {
        var methodSyntax = method.DeclaringSyntaxReferences;
        Require(methodSyntax.Length == 1 &&
                SymbolEqualityComparer.Default.Equals(
                    compilation.GetSemanticModel(methodSyntax[0].SyntaxTree).GetDeclaredSymbol(methodSyntax[0].GetSyntax()),
                    method) &&
                boundary.ExactSymbol == method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            "Multi-target state projection method does not belong to the supplied compilation.");
        if (boundary.SemanticTextSha256 != SemanticPin)
            throw new InvalidDataException("Update the pinned two-target fixture source hash: " + boundary.SemanticTextSha256);
        BehavioralEffectMultiTargetJoinCfgBinding binding = new(boundary.ExactSymbol, SemanticPin,
            CountParameterOrdinal: 0, SampleParameterOrdinal: 1,
            ResetValueParameterOrdinal: 2, ClearParameterOrdinal: 3, EnableParameterOrdinal: 4,
            CountResultOrdinal: 0, SampleResultOrdinal: 1,
            CountTarget, SampleTarget, BehavioralEffectAliasDisposition.ProvenDisjoint);
        BehavioralEffectMultiTargetJoinCfgProjectionResult projection =
            BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(boundary, binding);
        if (!projection.Accepted)
            throw new InvalidDataException("Source-derived multi-target state join refused: " + projection.Refusal);

        BehavioralEffectTransitionPrototype model = projection.Model!;
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        Require(validator.Validate(model).Valid, "Projected state join failed typed validation: " +
            validator.Validate(model).Refusal);
        CheckSharedStateOperationBindings(model);
        BehavioralEffectTransitionPrototype pathPermutation = model with { Paths = model.Paths.Reverse().ToArray() };
        Require(validator.Validate(pathPermutation).Valid,
            "State join depends on source path enumeration order: " + validator.Validate(pathPermutation).Refusal);

        Func<ushort, ushort, ushort, bool, bool, (ushort NextCount, ushort NextSample)>? sourceOracle = null;
        var loadContext = new AssemblyLoadContext("r34-source-multitarget-state-join", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            sourceOracle =
                assembly.GetType("Fixture")!.GetMethod("TickStates")!
                    .CreateDelegate<Func<ushort, ushort, ushort, bool, bool, (ushort, ushort)>>();

            foreach (ushort count in new ushort[] { 0, 1, 2, 255, 256, 32767, 65534, 65535 })
            foreach (ushort sample in new ushort[] { 0, 1, 42, 255, 65535 })
            foreach (ushort resetValue in new ushort[] { 0, 1, 32768, 65535 })
            foreach (bool clear in new[] { false, true })
            foreach (bool enable in new[] { false, true })
                CheckVector(count, sample, resetValue, clear, enable);

            var random = new Random(20261214);
            for (int index = 0; index < 512; index++)
                CheckVector((ushort)random.Next(ushort.MaxValue + 1), (ushort)random.Next(ushort.MaxValue + 1),
                    (ushort)random.Next(ushort.MaxValue + 1), random.Next(2) != 0, random.Next(2) != 0);

            BehavioralEffectMultiTargetJoinCfgProjectionResult wrongPin =
                BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(boundary,
                    binding with { SemanticTextSha256 = new string('0', 64) });
            Require(!wrongPin.Accepted, "Stale source semantic pin was accepted.");
            BehavioralEffectMultiTargetJoinCfgProjectionResult swappedOutputs =
                BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(boundary,
                    binding with { CountResultOrdinal = 1, SampleResultOrdinal = 0 });
            Require(!swappedOutputs.Accepted, "Swapped state-result selectors were accepted.");
            BehavioralFunctionBoundary extraPredecessor = boundary with
            {
                Body = boundary.Body with
                {
                    Blocks = [.. boundary.Body.Blocks,
                        new BehavioralFunctionBodyBlock("foreign.predecessor", [],
                            BehavioralTerminatorKind.Return, null, null, null, ["foreign.count", "foreign.sample"])]
                }
            };
            Require(!BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(extraPredecessor, binding).Accepted,
                "Extra CFG return predecessor was accepted.");
            BehavioralFunctionBodyBlock entry = boundary.Body.Blocks.Single(block => block.Id == boundary.Body.EntryBlock);
            string clearReturnId = entry.TrueTarget!;
            BehavioralFunctionBoundary swappedGuard = boundary with
            {
                Body = boundary.Body with
                {
                    Blocks = boundary.Body.Blocks.Select(block => block.Id == entry.Id
                        ? block with { Condition = boundary.Body.Blocks.Single(candidate =>
                            candidate.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch &&
                            candidate.Id != entry.Id).Condition }
                        : block).ToArray()
                }
            };
            Require(!BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(swappedGuard, binding).Accepted,
                "Swapped clear/enable branch binding was accepted.");
            Require(!BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(boundary,
                binding with { TargetAliasDisposition = BehavioralEffectAliasDisposition.Unknown }).Accepted,
                "Unknown target alias disposition was silently promoted to disjoint.");
            BehavioralFunctionBoundary returnWithBranchFields = boundary with
            {
                Body = boundary.Body with
                {
                    Blocks = boundary.Body.Blocks.Select(block => block.Id == clearReturnId
                        ? block with { Condition = "foreign.guard", TrueTarget = entry.Id }
                        : block).ToArray()
                }
            };
            Require(!BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(returnWithBranchFields, binding).Accepted,
                "Return block with stray branch fields was accepted.");
            BehavioralFunctionBoundary conditionalWithReturnValues = boundary with
            {
                Body = boundary.Body with
                {
                    Blocks = boundary.Body.Blocks.Select(block => block.Id == entry.Id
                        ? block with { ReturnValues = ["foreign.value"] }
                        : block).ToArray()
                }
            };
            Require(!BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(conditionalWithReturnValues, binding).Accepted,
                "Conditional block with stray result values was accepted.");

            CheckJoinMutations(validator, model);
            BehavioralEffectTransitionPrototype wrongReturn = model with
                { Join = model.Join! with { ReturnValueId = "state.sample.read" } };
            BehavioralEffectEvaluation wrongReturnResult = Evaluate(validator, wrongReturn,
                count: 5, sample: 9, resetValue: 0, clear: true, enable: false);
            Require(!Equals(wrongReturnResult.ReturnValue, (ushort)0),
                "Independent result oracle failed to detect a substituted joined return selector.");
            CheckSourceMutationRefusal(method, binding);
        }
        finally { loadContext.Unload(); }

        Console.WriteLine($"Source-derived non-8080 multi-target state CFG→SSA join PASS; " +
            $"symbol={binding.ExactSymbol}; semanticSha256={SemanticPin}; comparisons={comparisons}; " +
            "paths=clear/enable/hold; targets=2; valueAndStatePhis=3; pathOrderInvariant=true; " +
            "guard/selector/version/predecessor/mutationRefusals=passed; " +
            "sharedTypedStateOperationBinding=passed; exactReadWriteJoinOrder=passed; disposition=DiagnosticOnly.");

        void CheckVector(ushort count, ushort sample, ushort resetValue, bool clear, bool enable)
        {
            (ushort sourceCount, ushort sourceSample) = sourceOracle!(count, sample, resetValue, clear, enable);
            ushort expectedCount = clear ? resetValue : count;
            ushort expectedSample = clear ? sample : enable ? count : sample;
            Require(sourceCount == expectedCount && sourceSample == expectedSample,
                "Compiled C# method differs from the independent clear/sample/hold transition formula.");

            BehavioralEffectEvaluation evaluated = Evaluate(validator, model, count, sample, resetValue, clear, enable);
            BehavioralEffectEvaluation permuted = Evaluate(validator, pathPermutation, count, sample, resetValue, clear, enable);
            Require(Equals(evaluated.ReturnValue, expectedCount) &&
                    Equals(evaluated.State[CountTarget], expectedCount) &&
                    Equals(evaluated.State[SampleTarget], expectedSample) &&
                    Equals(permuted.ReturnValue, evaluated.ReturnValue) &&
                    Equals(permuted.State[CountTarget], evaluated.State[CountTarget]) &&
                    Equals(permuted.State[SampleTarget], evaluated.State[SampleTarget]) &&
                    evaluated.StateVersions![CountTarget] == 2 && evaluated.StateVersions[SampleTarget] == 2,
                "Projected value/state phi results differ from the source and independent transition oracle.");
            string expectedPath = clear ? "clear" : enable ? "enable" : "hold";
            BehavioralEffectPath path = model.Paths.Single(candidate => candidate.Id == evaluated.PathId);
            Require(path.Predicates.Count == (clear ? 1 : 2) &&
                    path.Predicates.Single(predicate => predicate.BooleanValueId == "input.clear").ExpectedValue == clear &&
                    (clear || path.Predicates.Single(predicate => predicate.BooleanValueId == "input.enable").ExpectedValue == enable) &&
                    evaluated.OperationTrace.Count(operation => operation.StartsWith("WriteState:", StringComparison.Ordinal)) == 2 &&
                    evaluated.OperationTrace.Take(2).SequenceEqual(new[]
                    { $"ReadState:{CountTarget}@0", $"ReadState:{SampleTarget}@0" }) &&
                    evaluated.OperationTrace.Any(operation => operation == $"StatePhi:{CountTarget}@1->2") &&
                    evaluated.OperationTrace.Any(operation => operation == $"StatePhi:{SampleTarget}@1->2"),
                "Source CFG path predicates, ordered state writes or two-target state phi trace were lost.");
            string countValue = clear ? "input.reset" : "state.count.read";
            string sampleValue = clear ? "state.sample.read" : enable ? "state.count.read" : "state.sample.read";
            string[] exactEffects =
            [
                $"ReadState:{CountTarget}@0", $"ReadState:{SampleTarget}@0",
                $"WriteState:{CountTarget}@0->1", $"WriteState:{SampleTarget}@0->1",
                $"Join:state.join:{path.Id}:{countValue}->state.count.joined",
                $"StatePhi:{CountTarget}@1->2", $"StatePhi:{SampleTarget}@1->2"
            ];
            Require(evaluated.OperationTrace.SequenceEqual(exactEffects) &&
                    path.Operations[0] is BehavioralEffectWriteState countWrite &&
                    countWrite.ValueId == countValue && countWrite.TargetId == CountTarget &&
                    path.Operations[1] is BehavioralEffectWriteState sampleWrite &&
                    sampleWrite.ValueId == sampleValue && sampleWrite.TargetId == SampleTarget,
                $"Typed write targets/SSA values/order differ from source branch selectors; path={path.Id}; " +
                $"expected={string.Join('|', exactEffects)}; actual={string.Join('|', evaluated.OperationTrace)}; " +
                $"writeValues={string.Join('|', path.Operations.OfType<BehavioralEffectWriteState>().Select(write => write.ValueId))}; " +
                $"expectedValues={countValue}|{sampleValue}");
            Require(path.Id.Contains(expectedPath, StringComparison.Ordinal),
                "Projected path ID does not retain its exact fixture branch identity.");
            comparisons++;
        }
    }

    private static void CheckSharedStateOperationBindings(BehavioralEffectTransitionPrototype model)
    {
        Dictionary<string, BehavioralEffectValue> values = model.Values.ToDictionary(value => value.Id,
            StringComparer.Ordinal);
        Dictionary<string, BehavioralEffectStateTarget> targets = model.StateTargets.ToDictionary(target => target.Id,
            StringComparer.Ordinal);
        int reads = 0, writes = 0;
        foreach (BehavioralEffectOperation operation in model.Prelude.Concat(model.Paths.SelectMany(path => path.Operations)))
        {
            if (operation is not BehavioralEffectReadState and not BehavioralEffectWriteState) continue;
            Require(BehavioralEffectStateOperationBinding.TryCreate(operation, values, targets,
                        out BehavioralEffectStateOperationBinding? binding, out string? refusal) && binding is not null,
                "Shared typed state-operation binding refused the projected CFG operation: " + refusal);
            Require(BehavioralEffectOperationCompatibilityChecks.MatchesStateOperationCatalog(
                        operation, values, targets, out refusal),
                "Operation catalog disagrees with the shared typed state binding: " + refusal);
            switch (operation)
            {
                case BehavioralEffectReadState read:
                    Require(binding!.Kind == BehavioralEffectStateOperationKind.ReadState &&
                            binding.TargetId == read.TargetId && binding.TargetType == targets[read.TargetId].Type &&
                            binding.ValueId == read.ResultValueId && binding.ValueType == values[read.ResultValueId].Type &&
                            binding.InputVersion == read.StateVersion && binding.OutputVersion is null,
                        "Shared read binding lost its typed target, result SSA value, or state version.");
                    reads++;
                    break;
                case BehavioralEffectWriteState write:
                    Require(binding!.Kind == BehavioralEffectStateOperationKind.WriteState &&
                            binding.TargetId == write.TargetId && binding.TargetType == targets[write.TargetId].Type &&
                            binding.ValueId == write.ValueId && binding.ValueType == values[write.ValueId].Type &&
                            binding.InputVersion == write.InputVersion && binding.OutputVersion == write.OutputVersion,
                        "Shared write binding lost its typed target, input SSA value, or version transition.");
                    writes++;
                    break;
            }
        }
        Require(reads == 2 && writes == 6,
            "Multi-target CFG must bind two state reads and two typed writes on each of three paths.");

        BehavioralEffectTransitionPrototype wrongTarget = model with
        {
            Paths = model.Paths.Select((path, pathIndex) => pathIndex == 0
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                    ? write with { TargetId = "state.unknown" }
                    : operation).ToArray() }
                : path).ToArray()
        };
        Require(!CatalogRowsMatch(wrongTarget),
            "Shared state descriptor/catalog accepted an unknown path target.");

        BehavioralEffectTransitionPrototype wrongTargetType = model with
        {
            StateTargets = model.StateTargets.Select(target => target.Id == CountTarget
                ? target with { Type = new("byte", 8, false, false) }
                : target).ToArray()
        };
        Require(!CatalogRowsMatch(wrongTargetType),
            "Shared state descriptor/catalog accepted a target/value type mismatch.");

        BehavioralEffectTransitionPrototype wrongReadRole = model with
        {
            Values = model.Values.Select(value => value.Id == "state.count.read"
                ? value with { Kind = BehavioralEffectValueKind.Computed }
                : value).ToArray()
        };
        Require(!CatalogRowsMatch(wrongReadRole),
            "Shared state descriptor/catalog accepted a non-read SSA role.");

        bool CatalogRowsMatch(BehavioralEffectTransitionPrototype candidate)
        {
            Dictionary<string, BehavioralEffectValue> candidateValues = candidate.Values.ToDictionary(value => value.Id,
                StringComparer.Ordinal);
            Dictionary<string, BehavioralEffectStateTarget> candidateTargets = candidate.StateTargets.ToDictionary(target => target.Id,
                StringComparer.Ordinal);
            return candidate.Prelude.Concat(candidate.Paths.SelectMany(path => path.Operations))
                .Where(operation => operation is BehavioralEffectReadState or BehavioralEffectWriteState)
                .All(operation => BehavioralEffectOperationCompatibilityChecks.MatchesStateOperationCatalog(
                    operation, candidateValues, candidateTargets, out _));
        }
    }

    private static BehavioralEffectEvaluation Evaluate(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, ushort count, ushort sample, ushort resetValue,
        bool clear, bool enable)
    {
        if (!validator.TryEvaluate(model,
                new Dictionary<string, object>(StringComparer.Ordinal)
                { [CountTarget] = count, [SampleTarget] = sample },
                new Dictionary<string, object>(StringComparer.Ordinal)
                { ["input.reset"] = resetValue, ["input.clear"] = clear, ["input.enable"] = enable },
                out BehavioralEffectEvaluation? result, out string? refusal))
            throw new InvalidDataException("Projected two-target evaluation refused: " + refusal);
        return result!;
    }

    private static void CheckJoinMutations(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        BehavioralEffectJoin join = model.Join!;
        Refuse(model with { Join = join with { StateArguments = [join.StateArguments[0]] } },
            "missing sample state phi");
        Refuse(model with { Join = join with { StateArguments = [join.StateArguments[0],
            join.StateArguments[1] with { OutputVersion = 1 }] } }, "stale state phi version");
        Dictionary<string, int> stale = join.StateArguments[0].IncomingByPredecessor.ToDictionary(
            pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        stale[model.Paths[0].Id] = 0;
        Refuse(model with { Join = join with { StateArguments = [join.StateArguments[0] with
            { IncomingByPredecessor = stale }, join.StateArguments[1]] } }, "stale predecessor version");
        Refuse(model with { Join = join with { ValueArgument = join.ValueArgument with
            { IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal) } } },
            "missing SSA join edge");
        void Refuse(BehavioralEffectTransitionPrototype candidate, string reason)
        {
            BehavioralEffectValidationResult result = validator.Validate(candidate);
            Require(!result.Valid, "Typed state join accepted " + reason + ".");
        }
    }

    private static void CheckSourceMutationRefusal(IMethodSymbol method,
        BehavioralEffectMultiTargetJoinCfgBinding binding)
    {
        SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
        string source = declaration.SyntaxTree.GetText().ToString();
        string changed = source.Replace("if (clear)", "if (!clear)", StringComparison.Ordinal);
        Require(changed != source, "Clear branch mutation source was not found.");
        // A source-tree mutation changes the external semantic pin; rebuilding against the old binding must refuse.
        BehavioralFunctionBoundary changedSource = new(binding.ExactSymbol,
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(changed))),
            [], [], [], new("entry", [], [], BehavioralFunctionEffectStatus.ProvenPure));
        BehavioralEffectMultiTargetJoinCfgProjectionResult result =
            BehavioralEffectMultiTargetJoinCfgProjection.TryBuild(changedSource, binding);
        Require(!result.Accepted, "Changed clear predicate was accepted under the previous pinned source identity.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
