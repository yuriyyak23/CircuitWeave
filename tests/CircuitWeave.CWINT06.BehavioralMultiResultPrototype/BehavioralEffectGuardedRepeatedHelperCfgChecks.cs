using System.Reflection;
using System.Runtime.Loader;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-call extraction checks for one exact short-circuit/two-call fixture; DiagnosticOnly.</summary>
internal static class BehavioralEffectGuardedRepeatedHelperCfgChecks
{
    public static void Run(Compilation compilation, IMethodSymbol helperMethod,
        IMethodSymbol callerMethod, byte[] callerPe)
    {
        BehavioralHelperBinding helper = BehavioralHelperBinding.Bind(compilation, helperMethod)
            ?? throw new InvalidDataException("Expected the exact total-nonthrowing increment helper binding.");
        const string semanticPin = "fd364d5e3cd4f469e9eef8e18985fe890aeba657d5a0a5aa024cce53cd59ee5e";
        var binding = new BehavioralEffectGuardedRepeatedHelperCfgBinding(
            callerMethod.GetDocumentationCommentId() ?? "", semanticPin,
            helper.Symbol, helper.SemanticTextSha256, 0, 1, 2, "fixture.guarded-repeated-counter");
        BehavioralEffectGuardedRepeatedHelperCfgProjectionResult projection =
            BehavioralEffectGuardedRepeatedHelperCfgProjection.TryBuild(compilation, callerMethod, helper, binding);
        if (!projection.Accepted)
            throw new InvalidDataException($"Guarded repeated-helper projection refused: {projection.Refusal}; " +
                $"hash={BehavioralEffectGuardedRepeatedHelperCfgProjection.SemanticHash(callerMethod)}");

        BehavioralEffectTransitionPrototype model = projection.Model!;
        var validator = new BehavioralEffectTransitionPrototypeValidator(helper);
        string stepId = model.Values.Single(value => value.Kind == BehavioralEffectValueKind.Input && value.Id == "step").Id;
        string armedId = model.Values.Single(value => value.Kind == BehavioralEffectValueKind.Input && value.Id == "armed").Id;
        int comparisons = 0;
        string? refusal = null;

        var loadContext = new AssemblyLoadContext("r29-source-guarded-repeated-helper", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(callerPe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Func<ushort, bool, bool, ushort> sourceOracle = assembly.GetType("Fixture")!
                .GetMethod("TickTwiceWhenReady")!.CreateDelegate<Func<ushort, bool, bool, ushort>>();
            foreach (ushort current in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (bool step in new[] { false, true })
            foreach (bool armed in new[] { false, true })
            {
                bool active = step && armed;
                ushort sourceExpected = sourceOracle(current, step, armed);
                ushort independentExpected = active ? unchecked((ushort)(current + 2)) : current;
                BehavioralEffectEvaluation actual = validator.TryEvaluate(model,
                    new Dictionary<string, object>(StringComparer.Ordinal)
                        { [binding.StateTargetId] = current },
                    new Dictionary<string, object>(StringComparer.Ordinal)
                        { [stepId] = step, [armedId] = armed },
                    out BehavioralEffectEvaluation? result, out refusal)
                    ? result! : throw new InvalidDataException("Guarded repeated-helper evaluation refused: " + refusal);
                Require(sourceExpected == independentExpected && Equals(actual.ReturnValue, independentExpected) &&
                    Equals(actual.State[binding.StateTargetId], independentExpected) &&
                    actual.StateVersions![binding.StateTargetId] == (active ? 2 : 0),
                    "Guarded repeated-helper transition differs from compiled C# and independent +2 oracle.");
                string pathId = active ? "step-armed-active" : !step ? "step-hold" : "armed-hold";
                Require(actual.PathId == pathId, "Short-circuit CFG selected the wrong diagnostic effect path.");
                IReadOnlyList<string> expectedTrace = active
                    ? ["ReadState:fixture.guarded-repeated-counter@0",
                       $"Helper:{helper.Symbol}:{BehavioralHelperFault.TotalNonThrowing}",
                       "Compute:IncrementU16Unchecked:call.first",
                       "WriteState:fixture.guarded-repeated-counter@0->1",
                       $"Helper:{helper.Symbol}:{BehavioralHelperFault.TotalNonThrowing}",
                       "Compute:IncrementU16Unchecked:call.second",
                       "WriteState:fixture.guarded-repeated-counter@1->2"]
                    : ["ReadState:fixture.guarded-repeated-counter@0"];
                Require(actual.OperationTrace.SequenceEqual(expectedTrace),
                    "Guarded helper effects lost their exact execution order.");
                comparisons++;
            }
            Require(comparisons == 262144, "Guarded repeated-helper oracle did not cover all inputs.");
        }
        finally { loadContext.Unload(); }

        CheckRefusals(compilation, callerMethod, helper, binding, validator, model);
        Console.WriteLine($"Source-derived guarded repeated helper CFG→state projection PASS; caller={binding.ExactCallerSymbol}; " +
            $"helper={helper.Symbol}; callerSemanticSha256={projection.SourceSemanticSha256}; " +
            $"helperSemanticSha256={helper.SemanticTextSha256}; vectors={comparisons}; stateWrites=0→1→2; " +
            "shortCircuitPaths=3; branch/SSA/faultRefusals=passed; disposition=DiagnosticOnly");
    }

    private static void CheckRefusals(Compilation compilation, IMethodSymbol caller,
        BehavioralHelperBinding helper, BehavioralEffectGuardedRepeatedHelperCfgBinding binding,
        BehavioralEffectTransitionPrototypeValidator validator, BehavioralEffectTransitionPrototype model)
    {
        Require(!Build(compilation, caller, helper, binding with
            { ExactCallerSymbol = "M:Fixture.Other(System.UInt16,System.Boolean,System.Boolean)" }).Accepted,
            "Foreign caller symbol was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { CallerSemanticSha256 = new string('0', 64) }).Accepted,
            "Stale caller source pin was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { HelperSymbol = helper.Symbol + ".Other" }).Accepted,
            "Foreign helper symbol was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { HelperSemanticSha256 = new string('0', 64) }).Accepted,
            "Stale helper body pin was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { StepParameterOrdinal = 2, ArmedParameterOrdinal = 1 }).Accepted,
            "Swapped step/armed bindings were accepted.");
        Require(!Build(compilation, caller, helper, binding with { StateTargetId = "" }).Accepted,
            "Missing explicit state target was accepted.");

        RefuseCaller("TickNested", "nested helper call");
        RefuseCaller("TickSingle", "missing second helper call");
        RefuseCaller("TickExtra", "extra helper call");
        RefuseCaller("TickWrongChain", "second call bypassing first result");
        RefuseCaller("TickWrongReturn", "returning wrong helper result");
        RefuseCaller("TickConverted", "converted helper operand");
        RefuseCaller("TickMayThrow", "potentially throwing helper");
        RefuseCaller("TickInverted", "inverted step/armed path");
        RefuseCaller("TickSwappedGuards", "swapped source guard order");
        RefuseCaller("TickOneGuard", "missing short-circuit armed guard");

        BehavioralEffectTransitionPrototype mayThrow = model with
        {
            Paths = model.Paths.Select(path => path.Id == "step-armed-active"
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralHelperCall call
                    ? call with { Fault = BehavioralHelperFault.MayThrow } : operation).ToArray() }
                : path).ToArray()
        };
        var originalState = new Dictionary<string, object>(StringComparer.Ordinal)
            { [binding.StateTargetId] = (ushort)9 };
        Require(!validator.TryEvaluate(mayThrow, originalState,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["step"] = false, ["armed"] = false },
                out BehavioralEffectEvaluation? result, out string? refusal) && result is null &&
            refusal?.Contains("fault boundary", StringComparison.Ordinal) == true &&
            Equals(originalState[binding.StateTargetId], (ushort)9),
            "MayThrow mutation was not globally refused without changing initial state.");

        void RefuseCaller(string name, string reason)
        {
            IMethodSymbol mutated = compilation.GetTypeByMetadataName("Fixture")!
                .GetMembers(name).OfType<IMethodSymbol>().Single();
            var mutationBinding = binding with
            {
                ExactCallerSymbol = mutated.GetDocumentationCommentId()!,
                CallerSemanticSha256 = BehavioralEffectGuardedRepeatedHelperCfgProjection.SemanticHash(mutated)
            };
            Require(!Build(compilation, mutated, helper, mutationBinding).Accepted,
                $"Mutation accepted: {reason}.");
        }

        static BehavioralEffectGuardedRepeatedHelperCfgProjectionResult Build(Compilation c, IMethodSymbol m,
            BehavioralHelperBinding h, BehavioralEffectGuardedRepeatedHelperCfgBinding b) =>
            BehavioralEffectGuardedRepeatedHelperCfgProjection.TryBuild(c, m, h, b);
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
