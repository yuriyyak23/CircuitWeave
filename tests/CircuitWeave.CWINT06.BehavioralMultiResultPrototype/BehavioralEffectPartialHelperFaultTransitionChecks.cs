using System.Reflection;
using System.Runtime.Loader;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralEffectPartialHelperFaultTransitionChecks
{
    private const string Target = "fixture.partial-helper-state";
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);

    internal const string Source = """
        public static class PartialFaultFixture
        {
            public static ushort MaybeFail(ushort value)
            {
                if (value == 0) throw new System.InvalidOperationException();
                return unchecked((ushort)(value + 1));
            }
            public static ushort Step(ref ushort state, bool enable)
            {
                if (enable)
                {
                    state = unchecked((ushort)(state + 1));
                    state = MaybeFail(state);
                }
                return state;
            }
        }
        """;

    public static void Run(Compilation compilation, IMethodSymbol helper, IMethodSymbol caller, byte[] pe)
    {
        string sourceHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(compilation.SyntaxTrees.Single().GetText().ToString())));
        if (sourceHash != "a813cb6f6b0e7487dcf99bbc05a32b26f43890af20719422daa971c2c31d5486")
            throw new InvalidDataException("Partial-helper-fault source pin changed: " + sourceHash);
        if (caller.GetDocumentationCommentId() !=
            "M:PartialFaultFixture.Step(System.UInt16@,System.Boolean)")
            throw new InvalidDataException("Partial-write helper caller symbol changed.");

        BehavioralHelperBinding binding = BehavioralHelperBinding.BindThrowOnZeroIncrement(compilation, helper)
            ?? throw new InvalidDataException("Exact faulting-helper binding refused.");
        VerifyCallSite(compilation, helper, caller);
        BehavioralEffectTransitionPrototype model = CreateModel(helper, binding);
        BehavioralEffectTransitionPrototypeValidator validator = new(binding);

        var loadContext = new AssemblyLoadContext("r106-partial-helper-fault", isCollectible: true);
        int comparisons = 0;
        int partialFaults = 0;
        try
        {
            using var stream = new MemoryStream(pe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Step sourceOracle = assembly.GetType("PartialFaultFixture")!.GetMethod("Step")!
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

                ushort preCallValue = unchecked((ushort)(initial + 1));
                bool expectedFault = enable && preCallValue == 0;
                ushort expectedState = !enable ? initial : expectedFault
                    ? preCallValue : unchecked((ushort)(preCallValue + 1));
                var inputSnapshot = new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial };
                bool accepted = validator.TryEvaluateWithMemory(model, inputSnapshot,
                    new Dictionary<string, IReadOnlyList<object>>(StringComparer.Ordinal),
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["input.enable"] = enable },
                    out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                    out string? refusal);

                if (expectedFault)
                {
                    partialFaults++;
                    Require(sourceException?.GetType().FullName == "System.InvalidOperationException" &&
                            sourceState == expectedState && sourceReturn is null,
                        "Compiled C# did not retain the pre-helper ref write on fault.");
                    Require(!accepted && fault == BehavioralEffectFault.ForHelper(
                                "System.InvalidOperationException", "state.after-helper", binding.Symbol) &&
                            result is { Completed: false, ReturnValue: null, PathId: "enabled" } &&
                            Equals(result.State[Target], expectedState) && result.StateVersions![Target] == 1 &&
                            Equals(inputSnapshot[Target], initial) && refusal is null &&
                            result.OperationTrace.SequenceEqual(new[]
                            {
                                $"ReadState:{Target}@0",
                                "Compute:IncrementU16Unchecked:state.before-helper",
                                $"WriteState:{Target}@0->1",
                                $"Helper:{binding.Symbol}:{BehavioralHelperFault.MayThrow}",
                                $"HelperFault:{binding.Symbol}:state.after-helper:System.InvalidOperationException",
                                $"Fault:System.InvalidOperationException:Helper:{binding.Symbol}:state.after-helper"
                            }),
                        "Typed fault snapshot lost the earlier write or executed an operation after the helper fault. " +
                        $"accepted={accepted}; fault={fault}; refusal={refusal}; state={(result is null ? "<none>" : result.State[Target])}; " +
                        $"version={(result is null ? "<none>" : result.StateVersions![Target].ToString())}; " +
                        $"trace={(result is null ? "<none>" : string.Join("|", result.OperationTrace))}");
                }
                else
                {
                    Require(sourceException is null && sourceReturn == expectedState && sourceState == expectedState,
                        "Compiled partial-write source differs from the independent modulo-u16 oracle.");
                    string[] expectedTrace = enable
                        ? [$"ReadState:{Target}@0", "Compute:IncrementU16Unchecked:state.before-helper",
                           $"WriteState:{Target}@0->1", $"Helper:{binding.Symbol}:{BehavioralHelperFault.MayThrow}",
                           "Compute:IncrementU16FaultOnZero:state.after-helper", $"WriteState:{Target}@1->2",
                           $"ReadState:{Target}@2"]
                        : [$"ReadState:{Target}@0"];
                    Require(accepted && fault is null && result is { Completed: true } &&
                            Equals(result.ReturnValue, expectedState) && Equals(result.State[Target], expectedState) &&
                            result.StateVersions![Target] == (enable ? 2 : 0) &&
                            result.OperationTrace.SequenceEqual(expectedTrace) && Equals(inputSnapshot[Target], initial),
                        "Source, independent oracle and partial-write transition disagree: " + refusal);
                }
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        CheckRefusals(model, validator, binding);
        Console.WriteLine($"DiagnosticOnly source-pinned partial-write→faulting-helper transition PASS; caller={caller.GetDocumentationCommentId()}; sourceSha256={sourceHash}; helperSha256={binding.SemanticTextSha256}; comparisons={comparisons}; partialFaults={partialFaults}; preFaultWriteRetained=true; postFaultWriteSuppressed=true; inputSnapshotPreserved=true; mutationRefusals=passed; disposition=DiagnosticOnly.");
    }

    private static BehavioralEffectTransitionPrototype CreateModel(IMethodSymbol helper,
        BehavioralHelperBinding binding)
    {
        BehavioralEffectValue[] values =
        [
            new("state.v0", U16, BehavioralEffectValueKind.StateRead),
            new("input.enable", Bool, BehavioralEffectValueKind.Input),
            new("state.before-helper", U16, BehavioralEffectValueKind.Computed),
            new("state.after-helper", U16, BehavioralEffectValueKind.Computed),
            new("state.v2", U16, BehavioralEffectValueKind.StateRead)
        ];
        BehavioralEffectOperation[] enabled =
        [
            new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.IncrementU16Unchecked,
                "state.before-helper", ["state.v0"]),
            new BehavioralEffectWriteState(1, Target, 0, 1, "state.before-helper"),
            new BehavioralHelperCall(2, helper.GetDocumentationCommentId()!, binding.SemanticTextSha256,
                BehavioralHelperFault.MayThrow, "state.after-helper", ["state.before-helper"]),
            new BehavioralEffectWriteState(3, Target, 1, 2, "state.after-helper"),
            new BehavioralEffectReadState(4, Target, 2, "state.v2")
        ];
        return new("diagnostic.partial-write-faulting-helper-ref-state", values, [new(Target, U16)], [],
            [new BehavioralEffectReadState(0, Target, 0, "state.v0")],
            [
                new("enabled", [new("input.enable", true)], enabled,
                    new Dictionary<string, int>(StringComparer.Ordinal) { [Target] = 2 }, "state.v2"),
                new("hold", [new("input.enable", false)], [],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [Target] = 0 }, "state.v0")
            ], U16);
    }

    private static void VerifyCallSite(Compilation compilation, IMethodSymbol helper, IMethodSymbol caller)
    {
        SyntaxNode syntax = caller.DeclaringSyntaxReferences.Single().GetSyntax();
        SemanticModel semanticModel = compilation.GetSemanticModel(syntax.SyntaxTree);
        IInvocationOperation[] calls = syntax.DescendantNodes()
            .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>()
            .Select(node => semanticModel.GetOperation(node)).OfType<IInvocationOperation>().ToArray();
        Require(calls.Length == 1 && SymbolEqualityComparer.Default.Equals(calls[0].TargetMethod, helper) &&
                calls[0].Arguments.Length == 1 &&
                calls[0].Arguments[0].Value is IParameterReferenceOperation,
            "Pinned caller must contain exactly one direct call of the pinned helper on the ref state.");
    }

    private static void CheckRefusals(BehavioralEffectTransitionPrototype model,
        BehavioralEffectTransitionPrototypeValidator validator, BehavioralHelperBinding binding)
    {
        BehavioralEffectPath enabled = model.Paths.Single(path => path.Id == "enabled");
        BehavioralEffectTransitionPrototype badOrder = model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = [.. path.Operations.Take(1),
                    path.Operations[1] with { Order = 9 }, .. path.Operations.Skip(2)] }
                : path).ToArray()
        };
        Require(!validator.Validate(badOrder).Valid,
            "Non-contiguous effect order around the faulting helper was accepted.");

        BehavioralEffectTransitionPrototype directOpcode = model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = [new BehavioralEffectCompute(0,
                    BehavioralEffectComputeOpcode.IncrementU16FaultOnZero, "state.after-helper",
                    ["state.before-helper"]), .. path.Operations.Skip(1)] }
                : path).ToArray()
        };
        Require(!validator.Validate(directOpcode).Valid,
            "Faulting helper opcode was accepted without pinned helper identity/fault class.");

        BehavioralHelperCall helperCall = (BehavioralHelperCall)enabled.Operations[2];
        BehavioralEffectTransitionPrototype wrongFault = model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = [.. path.Operations.Take(2),
                    helperCall with { Fault = BehavioralHelperFault.TotalNonThrowing }, .. path.Operations.Skip(3)] }
                : path).ToArray()
        };
        Require(!validator.Validate(wrongFault).Valid && binding.Resolve(helperCall with
                    { SemanticTextSha256 = new string('0', 64) }) is null,
            "Wrong helper fault class or stale source pin was accepted.");
    }

    private delegate ushort Step(ref ushort state, bool enable);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
