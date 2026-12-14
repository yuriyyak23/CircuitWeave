using System.Runtime.Loader;
using System.Reflection;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Diagnostic source-callsite projection for one exact non-8080 helper CFG.</summary>
internal static class BehavioralEffectHelperCallCfgChecks
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    public static void Run(Compilation compilation, IMethodSymbol helperMethod,
        IMethodSymbol callerMethod, byte[] callerPe)
    {
        BehavioralHelperBinding helper = BehavioralHelperBinding.Bind(compilation, helperMethod)
            ?? throw new InvalidDataException("Expected the exact total-nonthrowing increment helper binding.");
        const string semanticPin = "6c84e4c713dfab3cba50e35d1d04e2df60f4fff867061655b84673a528ffad3f";
        var binding = new BehavioralEffectHelperCallCfgBinding(
            callerMethod.GetDocumentationCommentId() ?? "",
            semanticPin,
            helper.Symbol,
            helper.SemanticTextSha256,
            CurrentParameterOrdinal: 0,
            EnableParameterOrdinal: 1,
            StateTargetId: "fixture.helper-counter");

        BehavioralEffectHelperCallCfgProjectionResult projection =
            BehavioralEffectHelperCallCfgProjection.TryBuild(compilation, callerMethod, helper, binding);
        if (!projection.Accepted)
        {
            ControlFlowGraph cfg = CreateCfg(compilation, callerMethod);
            string dump = string.Join("\n", cfg.Blocks.Select(block =>
                $"B{block.Ordinal} {block.Kind} cond={block.ConditionKind} branch={block.BranchValue?.Kind}:{block.BranchValue} " +
                $"fall={block.FallThroughSuccessor?.Semantics}->B{block.FallThroughSuccessor?.Destination?.Ordinal} " +
                $"true={block.ConditionalSuccessor?.Semantics}->B{block.ConditionalSuccessor?.Destination?.Ordinal} ops=[{string.Join(",", block.Operations.Select(operation => operation.Kind))}]"));
            throw new InvalidDataException($"Source helper-call CFG projection refused: {projection.Refusal}; hash={BehavioralEffectHelperCallCfgProjection.SemanticHash(callerMethod)}; cfg:\n{dump}");
        }
        Require(projection.SourceSemanticSha256 == semanticPin,
            "Source helper call-site semantic pin changed.");

        BehavioralEffectTransitionPrototype model = projection.Model!;
        var validator = new BehavioralEffectTransitionPrototypeValidator(helper);
        int comparisons = 0;
        string? refusal = null;

        var loadContext = new AssemblyLoadContext("r27-source-helper-call", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(callerPe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Func<ushort, bool, ushort> sourceOracle = assembly.GetType("Fixture")!
                .GetMethod("Tick")!.CreateDelegate<Func<ushort, bool, ushort>>();
            string enableId = model.Values.Single(value => value.Kind == BehavioralEffectValueKind.Input).Id;
            foreach (ushort current in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (bool enable in new[] { false, true })
            {
                ushort sourceExpected = sourceOracle(current, enable);
                ushort independentExpected = enable ? unchecked((ushort)(current + 1)) : current;
                BehavioralEffectEvaluation actual = validator.TryEvaluate(model,
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    { [binding.StateTargetId] = current },
                    new Dictionary<string, object>(StringComparer.Ordinal) { [enableId] = enable },
                    out BehavioralEffectEvaluation? result, out refusal)
                    ? result! : throw new InvalidDataException("Bound source helper-call evaluation refused: " + refusal);
                Require(sourceExpected == independentExpected && Equals(actual.ReturnValue, independentExpected) &&
                    Equals(actual.State[binding.StateTargetId], independentExpected) &&
                    actual.StateVersions![binding.StateTargetId] == (enable ? 1 : 0),
                    "Source helper-call transition differs from compiled C# and independent arithmetic oracles.");
                IReadOnlyList<string> expectedTrace = enable
                    ? ["ReadState:fixture.helper-counter@0",
                       $"Helper:{helper.Symbol}:{BehavioralHelperFault.TotalNonThrowing}",
                       "Compute:IncrementU16Unchecked:call.result",
                       "WriteState:fixture.helper-counter@0->1"]
                    : ["ReadState:fixture.helper-counter@0"];
                Require(actual.OperationTrace.SequenceEqual(expectedTrace),
                    "Source-derived helper call lost the expected ordered state effect trace.");
                comparisons++;
            }
            Require(comparisons == 131072, "Source helper-call oracle did not cover the full ushort domain.");
        }
        finally
        {
            loadContext.Unload();
        }

        CheckRefusals(compilation, callerMethod, helper, binding);
        Console.WriteLine($"Source-derived non-8080 helper-call CFG→state projection PASS; caller={binding.ExactCallerSymbol}; helper={helper.Symbol}; callerSemanticSha256={projection.SourceSemanticSha256}; helperSemanticSha256={helper.SemanticTextSha256}; vectors={comparisons}; stateWrite=0→1; mayThrowAndMutationRefusals=passed; disposition=DiagnosticOnly");
    }

    private static void CheckRefusals(Compilation compilation, IMethodSymbol caller,
        BehavioralHelperBinding helper, BehavioralEffectHelperCallCfgBinding binding)
    {
        Require(!Build(compilation, caller, helper, binding with
            { ExactCallerSymbol = "M:Fixture.Other(System.UInt16,System.Boolean)" }).Accepted,
            "Foreign caller symbol was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { CallerSemanticSha256 = new string('0', 64) }).Accepted,
            "Stale caller semantic pin was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { HelperSymbol = helper.Symbol + ".Other" }).Accepted,
            "Foreign helper symbol was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { HelperSemanticSha256 = new string('0', 64) }).Accepted,
            "Stale helper body pin was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { EnableParameterOrdinal = 0, CurrentParameterOrdinal = 1 }).Accepted,
            "Swapped caller parameter bindings were accepted.");
        Require(!Build(compilation, caller, helper, binding with { StateTargetId = "" }).Accepted,
            "Missing explicit state target was accepted.");

        IMethodSymbol AlternateCaller(string name) => compilation.GetTypeByMetadataName("Fixture")!
            .GetMembers(name).OfType<IMethodSymbol>().Single();
        Require(!Build(compilation, AlternateCaller("TickNested"), helper, binding with
                { ExactCallerSymbol = AlternateCaller("TickNested").GetDocumentationCommentId()! }).Accepted,
            "Nested or repeated helper calls were accepted.");
        Require(!Build(compilation, AlternateCaller("TickMayThrow"), helper, binding with
                { ExactCallerSymbol = AlternateCaller("TickMayThrow").GetDocumentationCommentId()! }).Accepted,
            "A potentially throwing helper invocation was accepted.");
        Require(!Build(compilation, AlternateCaller("TickNegated"), helper, binding with
                { ExactCallerSymbol = AlternateCaller("TickNegated").GetDocumentationCommentId()! }).Accepted,
            "An inverted branch/helper association was accepted.");
        Require(!Build(compilation, AlternateCaller("TickConverted"), helper, binding with
                { ExactCallerSymbol = AlternateCaller("TickConverted").GetDocumentationCommentId()! }).Accepted,
            "A converted helper operand was accepted.");

        IMethodSymbol? mayThrow = compilation.GetTypeByMetadataName("Fixture")!
            .GetMembers("NextMayThrow").OfType<IMethodSymbol>().SingleOrDefault();
        Require(mayThrow is not null && BehavioralHelperBinding.Bind(compilation, mayThrow) is null,
            "MayThrow/unsupported helper body unexpectedly obtained a total binding.");

        BehavioralEffectHelperCallCfgProjectionResult projected = Build(compilation, caller, helper, binding);
        BehavioralEffectTransitionPrototype model = projected.Model!;
        var validator = new BehavioralEffectTransitionPrototypeValidator(helper);
        BehavioralEffectPath active = model.Paths.Single(path => path.Predicates.Single().ExpectedValue);
        BehavioralEffectTransitionPrototype mayThrowCall = model with
        {
            Paths = model.Paths.Select(path => path.Id == active.Id
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralHelperCall item
                    ? item with { Fault = BehavioralHelperFault.MayThrow } : operation).ToArray() }
                : path).ToArray()
        };
        var originalState = new Dictionary<string, object>(StringComparer.Ordinal)
            { [binding.StateTargetId] = (ushort)9 };
        Require(!validator.TryEvaluate(mayThrowCall, originalState,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["enable"] = false },
                out BehavioralEffectEvaluation? result, out string? reason) && result is null &&
            reason?.Contains("fault boundary", StringComparison.Ordinal) == true &&
            Equals(originalState[binding.StateTargetId], (ushort)9),
            "MayThrow helper was not refused at global preflight before state mutation.");

        static BehavioralEffectHelperCallCfgProjectionResult Build(Compilation c, IMethodSymbol m,
            BehavioralHelperBinding h, BehavioralEffectHelperCallCfgBinding b) =>
            BehavioralEffectHelperCallCfgProjection.TryBuild(c, m, h, b);
    }

    private static ControlFlowGraph CreateCfg(Compilation compilation, IMethodSymbol method)
    {
        SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
        if (compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration) is not IMethodBodyOperation body)
            throw new InvalidDataException("Roslyn did not return a method body operation.");
        return ControlFlowGraph.Create(body);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
