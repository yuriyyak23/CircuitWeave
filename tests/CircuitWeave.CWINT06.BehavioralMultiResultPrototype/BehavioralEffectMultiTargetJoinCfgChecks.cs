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
            "guard/selector/version/predecessor/mutationRefusals=passed; disposition=DiagnosticOnly.");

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
            Require(path.Id.Contains(expectedPath, StringComparison.Ordinal),
                "Projected path ID does not retain its exact fixture branch identity.");
            comparisons++;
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
