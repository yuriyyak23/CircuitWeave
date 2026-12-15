using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-pinned diagnostic Subtract compute in an ordered typed ref-state transition.</summary>
internal static class BehavioralEffectNumericSubtractStateTransitionChecks
{
    private const string Target = "fixture.signed";
    private const string SemanticPin = "46f8c60547a00408f8ad8ed048da72c0f9010f8eb26be3c409725d7958f391c7";
    private const string Source = """
        public static class SubtractFixture
        {
            public static int Step(ref int state, int delta, bool enable)
            {
                int before = state;
                if (enable)
                    state = unchecked(before - delta);
                return state;
            }
        }
        """;

    private static readonly BehavioralScalarType I32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private delegate int Step(ref int state, int delta, bool enable);

    public static void Run()
    {
        const string modelName = "diagnostic.signed-subtract-ref-state";
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Source);
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("CwSubtractStateFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Compiled subtract source fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("SubtractFixture")!
            .GetMembers("Step").OfType<IMethodSymbol>().Single();
        SyntaxNode methodSyntax = method.DeclaringSyntaxReferences.Single().GetSyntax();
        string semanticSha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(methodSyntax.ToFullString())));
        Require(method.IsStatic && method.Parameters.Length == 3 && method.Parameters[0].RefKind == RefKind.Ref &&
                semanticSha == SemanticPin &&
                method.Parameters[0].Type.SpecialType == SpecialType.System_Int32 &&
                method.Parameters[1].Type.SpecialType == SpecialType.System_Int32 &&
                method.Parameters[2].Type.SpecialType == SpecialType.System_Boolean &&
                method.ReturnType.SpecialType == SpecialType.System_Int32 &&
                IsSupportedSourceShape(methodSyntax),
            "Source symbol/shape does not match the bounded unchecked Subtract transition fixture.");

        BehavioralEffectTransitionPrototype model = CreateModel(modelName);
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        BehavioralEffectValidationResult validation = validator.Validate(model);
        Require(validation.Valid, "Typed Subtract state transition refused: " + validation.Refusal);
        var values = model.Values.ToDictionary(value => value.Id, StringComparer.Ordinal);
        Require(BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                model.Paths.Single(path => path.Id == "enabled").Operations[0], values, out string? catalogRefusal),
            "Typed Subtract operation did not match shared static properties: " + catalogRefusal);
        CheckStructuralRefusals(model, validator);
        CheckSourceShapeRefusals();

        using var pe = new MemoryStream();
        Require(compilation.Emit(pe).Success, "Compiled Subtract source fixture failed to emit.");
        var loadContext = new AssemblyLoadContext("subtract-state-oracle", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Step source = assembly.GetType("SubtractFixture")!.GetMethod("Step")!.CreateDelegate<Step>();
            int[] edgeValues = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue];
            foreach (int initial in edgeValues)
            foreach (int delta in edgeValues)
            foreach (bool enable in new[] { false, true })
                CheckVector(initial, delta, enable);

            var random = new Random(0x51b7);
            for (int index = 0; index < 4096; index++)
                CheckVector(unchecked((int)random.NextInt64()), unchecked((int)random.NextInt64()), index % 2 == 0);

            void CheckVector(int initial, int delta, bool enable)
            {
                int expected = enable ? unchecked((int)((uint)initial - (uint)delta)) : initial;
                int sourceState = initial;
                int sourceReturn = source(ref sourceState, delta, enable);
                var inputState = new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial };
                if (!validator.TryEvaluate(model, inputState,
                        new Dictionary<string, object>(StringComparer.Ordinal)
                        { ["input.delta"] = delta, ["input.enable"] = enable },
                        out BehavioralEffectEvaluation? result, out string? refusal))
                    throw new InvalidDataException("Typed Subtract evaluation refused: " + refusal);
                string[] expectedTrace = enable
                    ? [$"ReadState:{Target}@0", "Compute:SubtractI32Unchecked:state.next",
                       $"WriteState:{Target}@0->1", $"ReadState:{Target}@1"]
                    : [$"ReadState:{Target}@0"];
                Require(sourceState == expected && sourceReturn == expected &&
                        Equals(result!.ReturnValue, expected) && Equals(result.State[Target], expected) &&
                        result.StateVersions![Target] == (enable ? 1 : 0) &&
                        result.PathId == (enable ? "enabled" : "hold") &&
                        result.OperationTrace.SequenceEqual(expectedTrace) && Equals(inputState[Target], initial),
                    $"Subtract source/model/oracle mismatch: state={initial}, delta={delta}, enable={enable}.");
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        CheckTypeCompatibleMutations(model, validator);
        Console.WriteLine($"DiagnosticOnly source-pinned signed Subtract→ref-state transition PASS; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; semanticSha256={semanticSha}; " +
            $"comparisons={comparisons}; edgeGrid=passed; randomVectors=4096; enableHoldPaths=passed; " +
            "typedOrderAndVersions=passed; subtractMutationOracle=detected; refusals=passed; " +
            "overflowSemantics=unchecked32; disposition=DiagnosticOnly.");
    }

    private static BehavioralEffectTransitionPrototype CreateModel(string modelName)
    {
        BehavioralEffectValue[] values =
        [
            new("state.current", I32, BehavioralEffectValueKind.StateRead),
            new("input.delta", I32, BehavioralEffectValueKind.Input),
            new("input.enable", Bool, BehavioralEffectValueKind.Input),
            new("state.next", I32, BehavioralEffectValueKind.Computed),
            new("state.after", I32, BehavioralEffectValueKind.StateRead)
        ];
        BehavioralEffectOperation[] enabledOperations =
        [
            new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.SubtractI32Unchecked,
                "state.next", ["state.current", "input.delta"]),
            new BehavioralEffectWriteState(1, Target, 0, 1, "state.next"),
            new BehavioralEffectReadState(2, Target, 1, "state.after")
        ];
        return new(modelName, values, [new(Target, I32)], [],
            [new BehavioralEffectReadState(0, Target, 0, "state.current")],
            [
                new("enabled", [new("input.enable", true)], enabledOperations,
                    new Dictionary<string, int>(StringComparer.Ordinal) { [Target] = 1 }, "state.after"),
                new("hold", [new("input.enable", false)], [],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [Target] = 0 }, "state.current")
            ], I32);
    }

    private static bool IsSupportedSourceShape(SyntaxNode method)
    {
        IfStatementSyntax? branch = method.DescendantNodes().OfType<IfStatementSyntax>().SingleOrDefault();
        AssignmentExpressionSyntax? assignment = method.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .SingleOrDefault(candidate => candidate.Left.ToString() == "state");
        ReturnStatementSyntax? returned = method.DescendantNodes().OfType<ReturnStatementSyntax>().SingleOrDefault();
        BinaryExpressionSyntax? subtract = assignment?.Right.DescendantNodesAndSelf()
            .OfType<BinaryExpressionSyntax>().SingleOrDefault();
        CheckedExpressionSyntax? checkedExpression = assignment?.Right.DescendantNodesAndSelf()
            .OfType<CheckedExpressionSyntax>().SingleOrDefault();
        return branch is not null && branch.Condition is IdentifierNameSyntax { Identifier.ValueText: "enable" } &&
            branch.Else is null && branch.Statement is ExpressionStatementSyntax statement &&
            statement.Expression == assignment && assignment?.Kind() == SyntaxKind.SimpleAssignmentExpression &&
            assignment.Right is CheckedExpressionSyntax { Keyword.RawKind: (int)SyntaxKind.UncheckedKeyword } &&
            checkedExpression is not null && checkedExpression.Keyword.IsKind(SyntaxKind.UncheckedKeyword) &&
            subtract is not null && subtract.Kind() == SyntaxKind.SubtractExpression &&
            subtract.Left.ToString() == "before" &&
            subtract.Right.ToString() == "delta" && returned?.Expression?.ToString() == "state" &&
            !method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any();
    }

    private static void CheckSourceShapeRefusals()
    {
        Require(!IsSupportedSourceShape(ParseMutated("before - delta", "before + delta")),
            "Source shape accepted addition as Subtract.");
        Require(!IsSupportedSourceShape(ParseMutated("unchecked(before - delta)", "checked(before - delta)")),
            "Source shape accepted checked subtraction.");
        Require(!IsSupportedSourceShape(ParseMutated("if (enable)", "if (!enable)")),
            "Source shape accepted inverted path polarity.");
        Require(!IsSupportedSourceShape(ParseMutated("before - delta", "delta - before")),
            "Source shape accepted swapped subtraction operands.");
        Require(!IsSupportedSourceShape(ParseMutated("return state;", "return before;")),
            "Source shape accepted stale pre-write return.");
    }

    private static SyntaxNode ParseMutated(string original, string replacement) =>
        CSharpSyntaxTree.ParseText(Source.Replace(original, replacement, StringComparison.Ordinal))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();

    private static void CheckStructuralRefusals(BehavioralEffectTransitionPrototype model,
        BehavioralEffectTransitionPrototypeValidator validator)
    {
        Refuse(model with
        {
            Values = model.Values.Select(value => value.Id == "input.delta"
                ? value with { Type = new("uint", 32, false, false) } : value).ToArray()
        }, "Subtract mixed signedness");
        Refuse(model with
        {
            Values = model.Values.Select(value => value.Id == "state.next"
                ? value with { Type = new("short", 16, true, false) } : value).ToArray()
        }, "Subtract result type mismatch");
        Refuse(model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                    ? compute with { OperandValueIds = ["state.current"] } : operation).ToArray() } : path).ToArray()
        }, "Subtract arity mismatch");
        Refuse(model with
        {
            Prelude = [new BehavioralEffectReadState(0, Target, 1, "state.current")]
        }, "stale state read version");
        Refuse(model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                    ? write with { TargetId = "state.unknown" } : operation).ToArray() } : path).ToArray()
        }, "unknown state target");
        Refuse(model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                    ? write with { OutputVersion = 2 } : operation).ToArray() } : path).ToArray()
        }, "skipped state version");
        Refuse(model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = [path.Operations[1], path.Operations[0], path.Operations[2]] } : path).ToArray()
        }, "write before Subtract definition");
        Refuse(model with
        {
            Paths = model.Paths.Select(path => path.Id == "enabled"
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                    ? compute with { ResultValueId = "state.missing" } : operation).ToArray() } : path).ToArray()
        }, "missing Subtract SSA result");
    }

    private static void CheckTypeCompatibleMutations(BehavioralEffectTransitionPrototype model,
        BehavioralEffectTransitionPrototypeValidator validator)
    {
        BehavioralEffectTransitionPrototype addMutation = MutateCompute(model,
            BehavioralEffectComputeOpcode.AddI32Unchecked, reverseOperands: false);
        Require(validator.Validate(addMutation).Valid,
            "Type-compatible Add mutation should remain structurally valid for the independent oracle.");
        Require(!Evaluate(addMutation, validator, 3, 1, true, out _),
            "Independent oracle failed to detect Subtract→Add mutation.");

        BehavioralEffectTransitionPrototype swapMutation = MutateCompute(model,
            BehavioralEffectComputeOpcode.SubtractI32Unchecked, reverseOperands: true);
        Require(validator.Validate(swapMutation).Valid,
            "Same-type Subtract operand swap should remain structurally valid for the independent oracle.");
        Require(!Evaluate(swapMutation, validator, 3, 1, true, out _),
            "Independent oracle failed to detect swapped Subtract operands.");
    }

    private static BehavioralEffectTransitionPrototype MutateCompute(BehavioralEffectTransitionPrototype model,
        BehavioralEffectComputeOpcode opcode, bool reverseOperands) => model with
    {
        Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                ? compute with
                {
                    Opcode = opcode,
                    OperandValueIds = reverseOperands ? compute.OperandValueIds.Reverse().ToArray() : compute.OperandValueIds
                } : operation).ToArray() } : path).ToArray()
    };

    private static bool Evaluate(BehavioralEffectTransitionPrototype model,
        BehavioralEffectTransitionPrototypeValidator validator, int initial, int delta, bool enable,
        out BehavioralEffectEvaluation? result)
    {
        bool accepted = validator.TryEvaluate(model,
            new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial },
            new Dictionary<string, object>(StringComparer.Ordinal)
                { ["input.delta"] = delta, ["input.enable"] = enable }, out result, out _);
        int expected = enable ? unchecked((int)((uint)initial - (uint)delta)) : initial;
        return accepted && Equals(result!.ReturnValue, expected) && Equals(result.State[Target], expected);
    }

    private static void Refuse(BehavioralEffectTransitionPrototype model, string scenario)
    {
        Require(!new BehavioralEffectTransitionPrototypeValidator().Validate(model).Valid,
            "Typed Subtract transition accepted " + scenario + ".");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
