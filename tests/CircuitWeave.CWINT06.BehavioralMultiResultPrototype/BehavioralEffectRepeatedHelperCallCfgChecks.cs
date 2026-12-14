using System.Runtime.Loader;
using System.Reflection;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-call extraction checks for one exact repeated-helper fixture; DiagnosticOnly.</summary>
internal static class BehavioralEffectRepeatedHelperCallCfgChecks
{
    public static void Run(Compilation compilation, IMethodSymbol helperMethod,
        IMethodSymbol callerMethod, byte[] callerPe)
    {
        BehavioralHelperBinding helper = BehavioralHelperBinding.Bind(compilation, helperMethod)
            ?? throw new InvalidDataException("Expected the exact total-nonthrowing increment helper binding.");
        const string semanticPin = "ee74e12407411771db3b8cdf8bd6d82bd5dc1f97c8ed7fb699a72cc495a63701";
        var binding = new BehavioralEffectRepeatedHelperCallCfgBinding(
            callerMethod.GetDocumentationCommentId() ?? "", semanticPin,
            helper.Symbol, helper.SemanticTextSha256, 0, 1, "fixture.repeated-helper-counter");
        BehavioralEffectRepeatedHelperCallCfgProjectionResult projection =
            BehavioralEffectRepeatedHelperCallCfgProjection.TryBuild(compilation, callerMethod, helper, binding);
        if (!projection.Accepted)
            throw new InvalidDataException($"Repeated helper-call projection refused: {projection.Refusal}; " +
                $"hash={BehavioralEffectRepeatedHelperCallCfgProjection.SemanticHash(callerMethod)}");

        BehavioralEffectTransitionPrototype model = projection.Model!;
        var validator = new BehavioralEffectTransitionPrototypeValidator(helper);
        int comparisons = 0;
        string? refusal = null;
        var loadContext = new AssemblyLoadContext("r28-source-repeated-helper-call", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(callerPe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Func<ushort, bool, ushort> sourceOracle = assembly.GetType("Fixture")!
                .GetMethod("TickTwice")!.CreateDelegate<Func<ushort, bool, ushort>>();
            string enableId = model.Values.Single(value => value.Kind == BehavioralEffectValueKind.Input).Id;
            foreach (ushort current in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (bool enable in new[] { false, true })
            {
                ushort sourceExpected = sourceOracle(current, enable);
                ushort independentExpected = enable ? unchecked((ushort)(current + 2)) : current;
                BehavioralEffectEvaluation actual = validator.TryEvaluate(model,
                    new Dictionary<string, object>(StringComparer.Ordinal)
                        { [binding.StateTargetId] = current },
                    new Dictionary<string, object>(StringComparer.Ordinal) { [enableId] = enable },
                    out BehavioralEffectEvaluation? result, out refusal)
                    ? result! : throw new InvalidDataException("Repeated helper-call evaluation refused: " + refusal);
                Require(sourceExpected == independentExpected && Equals(actual.ReturnValue, independentExpected) &&
                    Equals(actual.State[binding.StateTargetId], independentExpected) &&
                    actual.StateVersions![binding.StateTargetId] == (enable ? 2 : 0),
                    "Repeated helper-call transition differs from compiled C# and independent +2 oracle.");
                IReadOnlyList<string> expectedTrace = enable
                    ? ["ReadState:fixture.repeated-helper-counter@0",
                       $"Helper:{helper.Symbol}:{BehavioralHelperFault.TotalNonThrowing}",
                       "Compute:IncrementU16Unchecked:call.first",
                       "WriteState:fixture.repeated-helper-counter@0->1",
                       $"Helper:{helper.Symbol}:{BehavioralHelperFault.TotalNonThrowing}",
                       "Compute:IncrementU16Unchecked:call.second",
                       "WriteState:fixture.repeated-helper-counter@1->2"]
                    : ["ReadState:fixture.repeated-helper-counter@0"];
                Require(actual.OperationTrace.SequenceEqual(expectedTrace),
                    "Repeated source calls lost ordered helper/compute/write effects.");
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        CheckRefusals(compilation, callerMethod, helper, binding, validator);
        Console.WriteLine($"Source-derived repeated helper-call CFG→state projection PASS; caller={binding.ExactCallerSymbol}; " +
            $"helper={helper.Symbol}; callerSemanticSha256={projection.SourceSemanticSha256}; " +
            $"helperSemanticSha256={helper.SemanticTextSha256}; vectors={comparisons}; stateWrites=0→1→2; " +
            "orderedCallAndMutationRefusals=passed; disposition=DiagnosticOnly");
    }

    private static void CheckRefusals(Compilation compilation, IMethodSymbol caller,
        BehavioralHelperBinding helper, BehavioralEffectRepeatedHelperCallCfgBinding binding,
        BehavioralEffectTransitionPrototypeValidator validator)
    {
        Require(!Build(compilation, caller, helper, binding with
            { ExactCallerSymbol = "M:Fixture.Other(System.UInt16,System.Boolean)" }).Accepted,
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
            { CurrentParameterOrdinal = 1, EnableParameterOrdinal = 0 }).Accepted,
            "Swapped parameter bindings were accepted.");
        Require(!Build(compilation, caller, helper, binding with { StateTargetId = "" }).Accepted,
            "Missing explicit state target was accepted.");

        RefuseCaller("TickNested", "nested helper calls");
        RefuseCaller("TickSingle", "missing helper call");
        RefuseCaller("TickDuplicate", "duplicated third helper call");
        RefuseCaller("TickWrongChain", "second call bypassing first result");
        RefuseCaller("TickWrongReturn", "returning first result instead of second");
        RefuseCaller("TickConverted", "converted second-call operand");
        RefuseCaller("TickMayThrow", "potentially throwing helper");
        RefuseCaller("TickInverted", "helper calls assigned to the false enable branch");

        BehavioralEffectTransitionPrototype model = Build(compilation, caller, helper, binding).Model!;
        BehavioralEffectTransitionPrototype mayThrow = model with
        {
            Paths = model.Paths.Select(path => path.Id == "active"
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralHelperCall call
                    ? call with { Fault = BehavioralHelperFault.MayThrow } : operation).ToArray() }
                : path).ToArray()
        };
        var originalState = new Dictionary<string, object>(StringComparer.Ordinal)
            { [binding.StateTargetId] = (ushort)9 };
        Require(!validator.TryEvaluate(mayThrow, originalState,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["enable"] = false },
                out BehavioralEffectEvaluation? result, out string? refusal) && result is null &&
            refusal?.Contains("fault boundary", StringComparison.Ordinal) == true &&
            Equals(originalState[binding.StateTargetId], (ushort)9),
            "MayThrow mutation was not refused at global preflight without state mutation.");

        void RefuseCaller(string name, string reason)
        {
            IMethodSymbol mutated = compilation.GetTypeByMetadataName("Fixture")!
                .GetMembers(name).OfType<IMethodSymbol>().Single();
            var mutationBinding = binding with
            {
                ExactCallerSymbol = mutated.GetDocumentationCommentId()!,
                CallerSemanticSha256 = BehavioralEffectRepeatedHelperCallCfgProjection.SemanticHash(mutated)
            };
            Require(!Build(compilation, mutated, helper, mutationBinding).Accepted,
                $"Mutation accepted: {reason}.");
        }

        static BehavioralEffectRepeatedHelperCallCfgProjectionResult Build(Compilation c, IMethodSymbol m,
            BehavioralHelperBinding h, BehavioralEffectRepeatedHelperCallCfgBinding b) =>
            BehavioralEffectRepeatedHelperCallCfgProjection.TryBuild(c, m, h, b);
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
