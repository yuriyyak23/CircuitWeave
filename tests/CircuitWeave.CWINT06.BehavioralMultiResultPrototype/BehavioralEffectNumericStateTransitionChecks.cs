using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Diagnostic typed Convert/Add→state path with compiled non-8080 source comparison.</summary>
internal static class BehavioralEffectNumericStateTransitionChecks
{
    private const string Target = "fixture.word";
    private const string SemanticPin = "0fbb4b005e08fd7ebec249c0b604eb6582a63fa96f786cbcb53ac3874a357206";
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    private delegate ushort Step(ref ushort state, byte delta, bool enable);

    public static void Run()
    {
        const string fixture = """
            public static class Fixture
            {
                public static ushort Step(ref ushort state, byte delta, bool enable)
                {
                    ushort before = state;
                    if (enable)
                    {
                        byte low = unchecked((byte)before);
                        int lowInt = unchecked((int)low);
                        int deltaInt = unchecked((int)delta);
                        int sum = unchecked(lowInt + deltaInt);
                        state = unchecked((ushort)sum);
                    }
                    return state;
                }
            }
            """;
        SyntaxTree tree = CSharpSyntaxTree.ParseText(fixture);
        string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        MetadataReference[] references = paths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("R45NumericStateFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Numeric state fixture failed to compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Step")
            .OfType<IMethodSymbol>().Single();
        string semanticSha = Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(method.DeclaringSyntaxReferences.Single().GetSyntax().ToFullString())));
        Require(semanticSha == SemanticPin && method.IsStatic && method.Parameters.Length == 3 &&
                method.Parameters[0].RefKind == RefKind.Ref &&
                method.Parameters[0].Type.SpecialType == SpecialType.System_UInt16 &&
                method.Parameters[1].Type.SpecialType == SpecialType.System_Byte &&
                method.Parameters[2].Type.SpecialType == SpecialType.System_Boolean &&
                method.ReturnType.SpecialType == SpecialType.System_UInt16,
            "Numeric state source symbol does not match the exact ref-state fixture contract.");

        RoslynNumericRefStateTransitionBinding binding = new(method.GetDocumentationCommentId()!, SemanticPin,
            StateParameterOrdinal: 0, DeltaParameterOrdinal: 1, EnableParameterOrdinal: 2, Target);
        RoslynNumericRefStateTransitionProjectionResult projection =
            RoslynNumericRefStateTransitionProjection.TryBuild(compilation, method, binding);
        Require(projection.Accepted && projection.SemanticSha256 == SemanticPin,
            "Roslyn source/CFG projection refused the exact numeric state fixture: " + projection.Refusal);
        BehavioralEffectTransitionPrototype model = projection.Model!;
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        BehavioralEffectValidationResult valid = validator.Validate(model);
        Require(valid.Valid, "Typed numeric state transition refused: " + valid.Refusal);
        CheckOperationCatalog(model);
        CheckRefusals(model, validator);
        CheckSourceProjectionRefusals(fixture, references, binding);

        using var pe = new MemoryStream();
        EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Numeric state fixture failed to emit: " + string.Join(" | ",
            emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        var loadContext = new AssemblyLoadContext("r45-numeric-state-transition", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Step source = assembly.GetType("Fixture")!.GetMethod("Step")!.CreateDelegate<Step>();
            byte[] deltas = [0, 1, 127, 254, 255];
            foreach (ushort initial in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (byte delta in deltas)
            foreach (bool enable in new[] { false, true })
            {
                ushort sourceState = initial;
                ushort sourceReturn = source(ref sourceState, delta, enable);
                ushort expected = enable ? unchecked((ushort)((byte)initial + delta)) : initial;
                Require(sourceState == expected && sourceReturn == expected,
                    "Compiled ref-state source differs from the independent truncate/extend/add/truncate formula.");
                if (!validator.TryEvaluate(model,
                        new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial },
                        new Dictionary<string, object>(StringComparer.Ordinal)
                        { ["input.delta"] = delta, ["input.enable"] = enable },
                        out BehavioralEffectEvaluation? result, out string? refusal))
                    throw new InvalidDataException("Typed numeric state evaluation refused: " + refusal);
                Require(Equals(result!.ReturnValue, expected) && Equals(result.State[Target], expected) &&
                        result.StateVersions![Target] == (enable ? 1 : 0) &&
                        result.PathId == (enable ? "enabled" : "hold"),
                    "Typed numeric state result, selected branch, or state version differs from the oracle.");
                string[] expectedTrace = enable
                    ? ["ReadState:fixture.word@0", "Compute:TruncateU16ToU8Unchecked:value.low",
                       "Compute:ZeroExtendU8ToI32:value.low.i32", "Compute:ZeroExtendU8ToI32:value.delta.i32",
                       "Compute:AddI32Unchecked:value.sum.i32", "Compute:TruncateI32ToU16Unchecked:state.next",
                       "WriteState:fixture.word@0->1", "ReadState:fixture.word@1"]
                    : ["ReadState:fixture.word@0"];
                Require(result.OperationTrace.SequenceEqual(expectedTrace),
                    "Numeric Compute/ReadState/WriteState order differs from the bound source expression.");
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        Console.WriteLine($"Roslyn-derived source-compiled non-8080 Convert/Add→state transition PASS; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"semanticSha256={semanticSha}; comparisons={comparisons}; enabled=truncate/zeroExtend/add/truncate/write/read; " +
            "holdVersion=0; activeVersion=1; boundedIntSum=0..510; typedCatalog=Add,Convert,ReadState,WriteState; " +
            "sourceAndModelMutationRefusals=passed; disposition=DiagnosticOnly.");
    }

    private static void CheckSourceProjectionRefusals(string fixture, MetadataReference[] references,
        RoslynNumericRefStateTransitionBinding binding)
    {
        Refuse(fixture.Replace("if (enable)", "if (!enable)", StringComparison.Ordinal), "inverted predicate");
        Refuse(fixture.Replace("return state;", "return before;", StringComparison.Ordinal), "stale state return");
        Refuse(fixture.Replace("lowInt + deltaInt", "lowInt + lowInt", StringComparison.Ordinal),
            "changed Add operand binding");

        void Refuse(string source, string scenario)
        {
            var tree = CSharpSyntaxTree.ParseText(source);
            CSharpCompilation compilation = CSharpCompilation.Create("R46NumericStateMutation", [tree], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Step")
                .OfType<IMethodSymbol>().Single();
            RoslynNumericRefStateTransitionProjectionResult result =
                RoslynNumericRefStateTransitionProjection.TryBuild(compilation, method, binding);
            Require(!result.Accepted, "Roslyn numeric state projection accepted " + scenario + ".");
        }
    }

    private static void CheckOperationCatalog(BehavioralEffectTransitionPrototype model)
    {
        Dictionary<string, BehavioralEffectValue> values = model.Values.ToDictionary(value => value.Id,
            StringComparer.Ordinal);
        Dictionary<string, BehavioralEffectStateTarget> targets = model.StateTargets.ToDictionary(target => target.Id,
            StringComparer.Ordinal);
        foreach (BehavioralEffectOperation operation in model.Prelude.Concat(model.Paths.SelectMany(path => path.Operations)))
        {
            bool accepted = operation switch
            {
                BehavioralEffectCompute => BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                    operation, values, out _),
                BehavioralEffectReadState or BehavioralEffectWriteState =>
                    BehavioralEffectOperationCompatibilityChecks.MatchesStateOperationCatalog(
                        operation, values, targets, out _),
                _ => false
            };
            Require(accepted, "Typed transition operation did not resolve through its shared static catalog row.");
        }
        Require(!BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.BooleanNot, "bad", ["input.enable"]),
                values, out _),
            "BooleanNot was incorrectly admitted under the initial Add/Convert catalog rows.");
        Require(!BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.AddI32Unchecked,
                    "value.sum.i32", ["value.low.i32", "missing.operand"]), values, out _) &&
                !BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                    new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.AddI32Unchecked,
                        "missing.result", ["value.low.i32", "value.delta.i32"]), values, out _) &&
                !BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                    new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.AddI32Unchecked,
                        "value.sum.i32", ["value.low.i32", "input.delta"]), values, out _),
            "Typed Add catalog binding accepted a missing operand/result identity or mixed operand types.");
    }

    private static void CheckRefusals(BehavioralEffectTransitionPrototype model,
        BehavioralEffectTransitionPrototypeValidator validator)
    {
        Refuse(model with { Values = model.Values.Select(value => value.Id == "value.low.i32"
            ? value with { Type = U16 } : value).ToArray() }, "wrong conversion result type");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute &&
                compute.Opcode == BehavioralEffectComputeOpcode.AddI32Unchecked
                    ? compute with { OperandValueIds = ["value.low.i32", "input.delta"] }
                    : operation).ToArray() } : path).ToArray() }, "mixed typed Add operands");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute &&
                compute.Opcode == BehavioralEffectComputeOpcode.ZeroExtendU8ToI32
                    ? compute with { Opcode = BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked }
                    : operation).ToArray() } : path).ToArray() }, "wrong conversion signature/kind");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                ? write with { InputVersion = 1 } : operation).ToArray() } : path).ToArray() }, "stale state write version");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                ? write with { TargetId = "state.other" } : operation).ToArray() } : path).ToArray() }, "unknown state target");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Reverse().Select((operation, index) => operation with { Order = index }).ToArray() }
            : path).ToArray() }, "reordered effects/use-before-definition");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Predicates = [new("input.enable", false)] } : path).ToArray() }, "overlapping path predicate");

        BehavioralEffectTransitionPrototype sameTypeWrongOperand = model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute &&
                    compute.Opcode == BehavioralEffectComputeOpcode.AddI32Unchecked
                        ? compute with { OperandValueIds = ["value.low.i32", "value.low.i32"] }
                        : operation).ToArray() }
                : path).ToArray()
        };
        Require(validator.Validate(sameTypeWrongOperand).Valid,
            "Same-type arithmetic operand mutation must remain a semantic oracle case.");
        BehavioralEffectEvaluation mutation = Evaluate(validator, sameTypeWrongOperand, 256, 1, true);
        Require(!Equals(mutation.ReturnValue, (ushort)1),
            "Independent numeric-state oracle failed to detect a type-compatible Add operand mutation.");

        void Refuse(BehavioralEffectTransitionPrototype candidate, string reason) =>
            Require(!validator.Validate(candidate).Valid, "Typed numeric state transition accepted " + reason + ".");
    }

    private static BehavioralEffectEvaluation Evaluate(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, ushort initial, byte delta, bool enable)
    {
        if (!validator.TryEvaluate(model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial },
                new Dictionary<string, object>(StringComparer.Ordinal)
                { ["input.delta"] = delta, ["input.enable"] = enable },
                out BehavioralEffectEvaluation? result, out string? refusal))
            throw new InvalidDataException("Numeric state transition evaluation refused: " + refusal);
        return result!;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
