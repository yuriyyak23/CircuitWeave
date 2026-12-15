using System.Reflection;
using System.Runtime.Loader;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralEffectFaultingHelperStateTransitionChecks
{
    private const string Target = "fixture.helper-fault-state";
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);

    internal const string Source = """
        public static class FaultFixture
        {
            public static ushort MaybeFail(ushort value)
            {
                if (value == 0) throw new System.InvalidOperationException();
                return unchecked((ushort)(value + 1));
            }
            public static ushort Step(ref ushort state, bool enable)
            {
                if (enable) state = MaybeFail(state);
                return state;
            }
        }
        """;

    public static void Run(Compilation compilation, IMethodSymbol helper, IMethodSymbol caller, byte[] pe)
    {
        string semanticHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(compilation.SyntaxTrees.Single().GetText().ToString())));
        if (semanticHash != "f6f3fc485949cf205e43cd76a94c1b8b76e8c92d674f91a17083d30768dafd57")
            throw new InvalidDataException("Faulting helper fixture source pin changed: " + semanticHash);

        BehavioralHelperBinding binding = BehavioralHelperBinding.BindThrowOnZeroIncrement(compilation, helper)
            ?? throw new InvalidDataException("Exact throw-on-zero helper binding refused.");
        if (caller.GetDocumentationCommentId() != "M:FaultFixture.Step(System.UInt16@,System.Boolean)")
            throw new InvalidDataException("Caller method identity changed.");
        VerifyCallSite(compilation, helper, caller);

        BehavioralEffectTransitionPrototype model = CreateModel(helper, binding);
        BehavioralEffectTransitionPrototypeValidator validator = new(binding);
        int comparisons = 0;
        int helperFaults = 0;
        var loadContext = new AssemblyLoadContext("r105-faulting-helper-state", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(pe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Step sourceOracle = assembly.GetType("FaultFixture")!.GetMethod("Step")!
                .CreateDelegate<Step>();
            for (int raw = 0; raw <= ushort.MaxValue; raw++)
            foreach (bool enable in new[] { false, true })
            {
                ushort initial = (ushort)raw;
                ushort sourceState = initial;
                ushort? sourceReturn = null;
                Exception? sourceException = null;
                try { sourceReturn = sourceOracle(ref sourceState, enable); }
                catch (Exception exception) { sourceException = exception; }

                var inputSnapshot = new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial };
                bool accepted = validator.TryEvaluateWithMemory(model, inputSnapshot,
                    new Dictionary<string, IReadOnlyList<object>>(StringComparer.Ordinal),
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["input.enable"] = enable },
                    out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                    out string? refusal);

                bool shouldFault = enable && initial == 0;
                if (shouldFault)
                {
                    helperFaults++;
                    Require(sourceException?.GetType().FullName == "System.InvalidOperationException" &&
                            sourceState == initial && sourceReturn is null,
                        "Compiled helper fault did not preserve the ref state and suppress return.");
                    Require(!accepted && fault == BehavioralEffectFault.ForHelper(
                                "System.InvalidOperationException", "state.next", binding.Symbol) &&
                            result is { Completed: false, ReturnValue: null } &&
                            Equals(result.State[Target], initial) && result.StateVersions![Target] == 0 &&
                            Equals(inputSnapshot[Target], initial) && refusal is null &&
                            result.OperationTrace.SequenceEqual(new[]
                            {
                                $"ReadState:{Target}@0",
                                $"Helper:{binding.Symbol}:{BehavioralHelperFault.MayThrow}",
                                $"HelperFault:{binding.Symbol}:state.next:System.InvalidOperationException",
                                $"Fault:System.InvalidOperationException:Helper:{binding.Symbol}:state.next"
                            }),
                        "Helper fault boundary did not stop before WriteState or preserve the snapshot.");
                }
                else
                {
                    ushort expected = enable ? unchecked((ushort)(initial + 1)) : initial;
                    Require(sourceException is null && sourceReturn == expected && sourceState == expected,
                        "Compiled C# differs from independent wrapping increment oracle.");
                    string[] trace = enable
                        ? [$"ReadState:{Target}@0", $"Helper:{binding.Symbol}:{BehavioralHelperFault.MayThrow}",
                           "Compute:IncrementU16FaultOnZero:state.next", $"WriteState:{Target}@0->1",
                           $"ReadState:{Target}@1"]
                        : [$"ReadState:{Target}@0"];
                    Require(accepted && fault is null && result is { Completed: true } &&
                            Equals(result.ReturnValue, expected) && Equals(result.State[Target], expected) &&
                            result.StateVersions![Target] == (enable ? 1 : 0) &&
                            result.OperationTrace.SequenceEqual(trace) && Equals(inputSnapshot[Target], initial),
                        "Source, independent oracle and typed helper transition disagree: " + refusal);
                }
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        CheckRefusals(compilation, helper, model, binding, validator);
        Console.WriteLine($"DiagnosticOnly source-pinned faulting helper→typed ref-state boundary PASS; helper={binding.Symbol}; sourceSha256={semanticHash}; helperSha256={binding.SemanticTextSha256}; comparisons={comparisons}; helperFaults={helperFaults}; preWriteSnapshotAndVersionPreserved=true; noPostFaultWrite=true; faultClassMutationsRefused=true; disposition=DiagnosticOnly.");
    }

    private static BehavioralEffectTransitionPrototype CreateModel(IMethodSymbol helper,
        BehavioralHelperBinding binding)
    {
        BehavioralEffectValue[] values =
        [
            new("state.v0", U16, BehavioralEffectValueKind.StateRead),
            new("input.enable", Bool, BehavioralEffectValueKind.Input),
            new("state.next", U16, BehavioralEffectValueKind.Computed),
            new("state.v1", U16, BehavioralEffectValueKind.StateRead)
        ];
        BehavioralEffectOperation[] enabled =
        [
            new BehavioralHelperCall(0, helper.GetDocumentationCommentId()!, binding.SemanticTextSha256,
                BehavioralHelperFault.MayThrow, "state.next", ["state.v0"]),
            new BehavioralEffectWriteState(1, Target, 0, 1, "state.next"),
            new BehavioralEffectReadState(2, Target, 1, "state.v1")
        ];
        return new("diagnostic.faulting-helper-ref-state", values, [new(Target, U16)], [],
            [new BehavioralEffectReadState(0, Target, 0, "state.v0")],
            [
                new("enabled", [new("input.enable", true)], enabled,
                    new Dictionary<string, int>(StringComparer.Ordinal) { [Target] = 1 }, "state.v1"),
                new("hold", [new("input.enable", false)], [],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [Target] = 0 }, "state.v0")
            ], U16);
    }

    private static void VerifyCallSite(Compilation compilation, IMethodSymbol helper, IMethodSymbol caller)
    {
        SyntaxNode syntax = caller.DeclaringSyntaxReferences.Single().GetSyntax();
        SemanticModel semanticModel = compilation.GetSemanticModel(syntax.SyntaxTree);
        IInvocationOperation[] calls = syntax.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>()
            .Select(node => semanticModel.GetOperation(node)).OfType<IInvocationOperation>().ToArray();
        Require(calls.Length == 1 && SymbolEqualityComparer.Default.Equals(calls[0].TargetMethod, helper) &&
                calls[0].Arguments.Length == 1 && calls[0].Arguments[0].Value is IParameterReferenceOperation,
            "Pinned caller must contain exactly one direct invocation of the bound helper on the ref state.");
    }

    private static void CheckRefusals(Compilation compilation, IMethodSymbol helper,
        BehavioralEffectTransitionPrototype model, BehavioralHelperBinding binding,
        BehavioralEffectTransitionPrototypeValidator validator)
    {
        Require(BehavioralHelperBinding.Bind(compilation, helper) is null,
            "The throwing helper must not enter the total-nonthrowing helper profile.");
        SyntaxTree tree = compilation.SyntaxTrees.Single();
        foreach ((string oldText, string newText) mutation in new[]
        {
            ("value == 0", "value == 1"),
            ("System.InvalidOperationException", "System.ArgumentException"),
            ("value + 1", "value + 2"),
            ("public static class FaultFixture", "public class Base { public static int Initialized = 1; }\npublic class FaultFixture : Base")
        })
        {
            string source = tree.GetText().ToString().Replace(mutation.oldText, mutation.newText,
                StringComparison.Ordinal);
            SyntaxTree changedTree = CSharpSyntaxTree.ParseText(source, (CSharpParseOptions)tree.Options,
                tree.FilePath, tree.Encoding);
            Compilation changed = compilation.ReplaceSyntaxTree(tree, changedTree);
            IMethodSymbol changedHelper = changed.GetTypeByMetadataName("FaultFixture")!
                .GetMembers("MaybeFail").OfType<IMethodSymbol>().Single();
            Require(BehavioralHelperBinding.BindThrowOnZeroIncrement(changed, changedHelper) is null,
                $"Mutated helper behavior '{mutation.oldText}' was accepted.");
        }

        BehavioralEffectPath enabled = model.Paths.Single(path => path.Id == "enabled");
        BehavioralHelperCall original = (BehavioralHelperCall)enabled.Operations[0];
        BehavioralEffectTransitionPrototype helperBypass = model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with
                {
                    Operations = [new BehavioralEffectCompute(0,
                        BehavioralEffectComputeOpcode.IncrementU16FaultOnZero, "state.next", ["state.v0"]),
                        .. path.Operations.Skip(1)]
                }
                : path).ToArray()
        };
        Require(!validator.Validate(helperBypass).Valid,
            "Faulting helper opcode was accepted without its pinned helper call boundary.");

        foreach (BehavioralHelperCall mutation in new[]
        {
            original with { Fault = BehavioralHelperFault.TotalNonThrowing },
            original with { Fault = BehavioralHelperFault.Unknown },
            original with { Symbol = original.Symbol + ".Foreign" },
            original with { SemanticTextSha256 = new string('0', 64) }
        })
        {
            BehavioralEffectTransitionPrototype changed = model with
            {
                Paths = model.Paths.Select(path => path.Id == "enabled"
                    ? path with { Operations = [mutation, .. path.Operations.Skip(1)] } : path).ToArray()
            };
            Require(!validator.Validate(changed).Valid,
                "A helper fault-class, identity or source-pin mutation was admitted.");
        }
    }

    private delegate ushort Step(ref ushort state, bool enable);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
