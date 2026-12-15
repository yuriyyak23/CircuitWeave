using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-pinned diagnostic Multiply compute in an ordered typed ref-state transition.</summary>
internal static class BehavioralEffectNumericMultiplyStateTransitionChecks
{
    private const string Target = "fixture.product";
    private const string SemanticPin = "1b21b2609b706bb5c92771ef9dfa80ec7ae391c2d6ce4b5037e665d00584fe63";
    private const string Source = """
        public static class MultiplyFixture
        {
            public static int Step(ref int state, int factor, bool enable)
            {
                int before = state;
                if (enable)
                    state = unchecked(before * factor);
                return state;
            }
        }
        """;

    private static readonly BehavioralScalarType I32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private delegate int Step(ref int state, int factor, bool enable);

    public static void Run()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Source);
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("CwMultiplyStateFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Compiled Multiply source fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("MultiplyFixture")!
            .GetMembers("Step").OfType<IMethodSymbol>().Single();
        SyntaxNode methodSyntax = method.DeclaringSyntaxReferences.Single().GetSyntax();
        string semanticSha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(methodSyntax.ToFullString())));
        Require(SemanticPin.Length == 64 && semanticSha == SemanticPin && method.IsStatic &&
                method.Parameters.Length == 3 && method.Parameters[0].RefKind == RefKind.Ref &&
                method.Parameters[0].Type.SpecialType == SpecialType.System_Int32 &&
                method.Parameters[1].Type.SpecialType == SpecialType.System_Int32 &&
                method.Parameters[2].Type.SpecialType == SpecialType.System_Boolean &&
                method.ReturnType.SpecialType == SpecialType.System_Int32 && IsSupportedSourceShape(methodSyntax),
            $"Source symbol/shape does not match the pinned unchecked Multiply transition: {semanticSha}.");

        BehavioralEffectTransitionPrototype model = CreateModel();
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        BehavioralEffectValidationResult validation = validator.Validate(model);
        Require(validation.Valid, "Typed Multiply state transition refused: " + validation.Refusal);
        var values = model.Values.ToDictionary(value => value.Id, StringComparer.Ordinal);
        Require(BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                model.Paths.Single(path => path.Id == "enabled").Operations[0], values, out string? catalogRefusal),
            "Typed Multiply operation did not match shared wrapping properties: " + catalogRefusal);
        CheckStructuralRefusals(model);
        CheckSourceShapeRefusals();

        using var pe = new MemoryStream();
        Require(compilation.Emit(pe).Success, "Compiled Multiply source fixture failed to emit.");
        var loadContext = new AssemblyLoadContext("multiply-state-oracle", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Step source = assembly.GetType("MultiplyFixture")!.GetMethod("Step")!.CreateDelegate<Step>();
            int[] edgeValues = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue];
            foreach (int initial in edgeValues)
            foreach (int factor in edgeValues)
            foreach (bool enable in new[] { false, true })
                CheckVector(initial, factor, enable);

            var random = new Random(0x71a3);
            for (int index = 0; index < 4096; index++)
                CheckVector(unchecked((int)random.NextInt64()), unchecked((int)random.NextInt64()), index % 2 == 0);

            CheckMutation(3, 2, MutateCompute(model, BehavioralEffectComputeOpcode.AddI32Unchecked,
                ["state.current", "input.factor"]), "Multiply→Add");
            CheckMutation(3, 2, MutateCompute(model, BehavioralEffectComputeOpcode.MultiplyI32Unchecked,
                ["state.current", "state.current"]), "factor replaced by state value");

            void CheckVector(int initial, int factor, bool enable)
            {
                int expected = enable ? unchecked((int)((uint)initial * (uint)factor)) : initial;
                int sourceState = initial;
                int sourceReturn = source(ref sourceState, factor, enable);
                var inputState = new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial };
                if (!validator.TryEvaluate(model, inputState,
                        new Dictionary<string, object>(StringComparer.Ordinal)
                        { ["input.factor"] = factor, ["input.enable"] = enable },
                        out BehavioralEffectEvaluation? result, out string? refusal))
                    throw new InvalidDataException("Typed Multiply evaluation refused: " + refusal);
                string[] expectedTrace = enable
                    ? [$"ReadState:{Target}@0", "Compute:MultiplyI32Unchecked:state.next",
                       $"WriteState:{Target}@0->1", $"ReadState:{Target}@1"]
                    : [$"ReadState:{Target}@0"];
                Require(sourceState == expected && sourceReturn == expected &&
                        Equals(result!.ReturnValue, expected) && Equals(result.State[Target], expected) &&
                        result.StateVersions![Target] == (enable ? 1 : 0) &&
                        result.PathId == (enable ? "enabled" : "hold") &&
                        result.OperationTrace.SequenceEqual(expectedTrace) && Equals(inputState[Target], initial),
                    $"Multiply source/model/oracle mismatch: state={initial}, factor={factor}, enable={enable}.");
                comparisons++;
            }

            void CheckMutation(int initial, int factor, BehavioralEffectTransitionPrototype mutation, string name)
            {
                Require(validator.Validate(mutation).Valid, $"Type-compatible {name} mutation must remain valid.");
                int expected = unchecked((int)((uint)initial * (uint)factor));
                bool accepted = validator.TryEvaluate(mutation,
                    new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial },
                    new Dictionary<string, object>(StringComparer.Ordinal)
                        { ["input.factor"] = factor, ["input.enable"] = true },
                    out BehavioralEffectEvaluation? result, out _);
                Require(accepted && !Equals(result!.ReturnValue, expected),
                    $"Independent oracle did not detect the {name} mutation.");
            }
        }
        finally { loadContext.Unload(); }

        Console.WriteLine($"DiagnosticOnly source-pinned signed Multiply→ref-state transition PASS; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; semanticSha256={semanticSha}; " +
            $"comparisons={comparisons}; edgeGrid=passed; randomVectors=4096; enableHoldPaths=passed; " +
            "typedOrderAndVersions=passed; multiplyMutations=detected; refusals=passed; " +
            "overflowSemantics=unchecked32; disposition=DiagnosticOnly.");
    }

    private static BehavioralEffectTransitionPrototype CreateModel()
    {
        BehavioralEffectValue[] values =
        [
            new("state.current", I32, BehavioralEffectValueKind.StateRead),
            new("input.factor", I32, BehavioralEffectValueKind.Input),
            new("input.enable", Bool, BehavioralEffectValueKind.Input),
            new("state.next", I32, BehavioralEffectValueKind.Computed),
            new("state.after", I32, BehavioralEffectValueKind.StateRead)
        ];
        BehavioralEffectOperation[] enabledOperations =
        [
            new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.MultiplyI32Unchecked,
                "state.next", ["state.current", "input.factor"]),
            new BehavioralEffectWriteState(1, Target, 0, 1, "state.next"),
            new BehavioralEffectReadState(2, Target, 1, "state.after")
        ];
        return new("diagnostic.signed-multiply-ref-state", values, [new(Target, I32)], [],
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
        BinaryExpressionSyntax? multiply = assignment?.Right.DescendantNodesAndSelf()
            .OfType<BinaryExpressionSyntax>().SingleOrDefault();
        CheckedExpressionSyntax? checkedExpression = assignment?.Right.DescendantNodesAndSelf()
            .OfType<CheckedExpressionSyntax>().SingleOrDefault();
        return branch is not null && branch.Condition is IdentifierNameSyntax { Identifier.ValueText: "enable" } &&
            branch.Else is null && branch.Statement is ExpressionStatementSyntax statement &&
            statement.Expression == assignment && assignment?.Kind() == SyntaxKind.SimpleAssignmentExpression &&
            assignment.Right is CheckedExpressionSyntax { Keyword.RawKind: (int)SyntaxKind.UncheckedKeyword } &&
            checkedExpression is not null && checkedExpression.Keyword.IsKind(SyntaxKind.UncheckedKeyword) &&
            multiply is not null && multiply.Kind() == SyntaxKind.MultiplyExpression &&
            multiply.Left.ToString() == "before" && multiply.Right.ToString() == "factor" &&
            returned?.Expression?.ToString() == "state" &&
            !method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any();
    }

    private static void CheckSourceShapeRefusals()
    {
        Require(!IsSupportedSourceShape(ParseMutated("before * factor", "before + factor")),
            "Source shape accepted addition as Multiply.");
        Require(!IsSupportedSourceShape(ParseMutated("unchecked(before * factor)", "checked(before * factor)")),
            "Source shape accepted checked multiplication.");
        Require(!IsSupportedSourceShape(ParseMutated("if (enable)", "if (!enable)")),
            "Source shape accepted inverted path polarity.");
        Require(!IsSupportedSourceShape(ParseMutated("return state;", "return before;")),
            "Source shape accepted stale pre-write return.");
    }

    private static SyntaxNode ParseMutated(string original, string replacement) =>
        CSharpSyntaxTree.ParseText(Source.Replace(original, replacement, StringComparison.Ordinal))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();

    private static void CheckStructuralRefusals(BehavioralEffectTransitionPrototype model)
    {
        Refuse(model with { Values = model.Values.Select(value => value.Id == "input.factor"
            ? value with { Type = new("uint", 32, false, false) } : value).ToArray() }, "Multiply mixed signedness");
        Refuse(model with { Values = model.Values.Select(value => value.Id == "state.next"
            ? value with { Type = new("short", 16, true, false) } : value).ToArray() }, "Multiply result type mismatch");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                ? compute with { OperandValueIds = ["state.current"] } : operation).ToArray() } : path).ToArray() },
            "Multiply arity mismatch");
        Refuse(model with { Prelude = [new BehavioralEffectReadState(0, Target, 1, "state.current")] },
            "stale state read version");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                ? write with { TargetId = "state.unknown" } : operation).ToArray() } : path).ToArray() },
            "unknown state target");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                ? write with { OutputVersion = 2 } : operation).ToArray() } : path).ToArray() }, "skipped state version");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = [path.Operations[1], path.Operations[0], path.Operations[2]] } : path).ToArray() },
            "write before Multiply definition");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                ? compute with { ResultValueId = "state.missing" } : operation).ToArray() } : path).ToArray() },
            "missing Multiply SSA result");
    }

    private static BehavioralEffectTransitionPrototype MutateCompute(BehavioralEffectTransitionPrototype model,
        BehavioralEffectComputeOpcode opcode, IReadOnlyList<string> operands) => model with
    {
        Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                ? compute with { Opcode = opcode, OperandValueIds = operands } : operation).ToArray() } : path).ToArray()
    };

    private static void Refuse(BehavioralEffectTransitionPrototype model, string scenario)
    {
        Require(!new BehavioralEffectTransitionPrototypeValidator().Validate(model).Valid,
            "Typed Multiply transition accepted " + scenario + ".");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
