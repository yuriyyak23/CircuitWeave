using System.Reflection;
using System.Numerics;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-pinned diagnostic signed Divide with explicit terminal fault outcomes.</summary>
internal static class BehavioralEffectNumericDivideFaultTransitionChecks
{
    private const string Target = "fixture.quotient";
    private const string SemanticPin = "0cbbb706a6fa6ff46a5b5ac15591a4dbf15c6508514b17d5a6f41ab7efd14cf2";
    private const string Source = """
        public static class DivideFixture
        {
            public static int Step(ref int state, int divisor, bool enable)
            {
                int before = state;
                if (enable)
                    state = before / divisor;
                return state;
            }

            public static int Quotient(int dividend, int divisor) => dividend / divisor;
        }
        """;

    private static readonly BehavioralScalarType I32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private delegate int Step(ref int state, int divisor, bool enable);

    public static void Run()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Source);
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("CwDivideFaultStateFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Compiled Divide source fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("DivideFixture")!
            .GetMembers("Step").OfType<IMethodSymbol>().Single();
        SyntaxNode methodSyntax = method.DeclaringSyntaxReferences.Single().GetSyntax();
        string semanticSha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(methodSyntax.ToFullString())));
        Require(SemanticPin.Length == 64 && semanticSha == SemanticPin && method.IsStatic &&
                method.Parameters.Length == 3 && method.Parameters[0].RefKind == RefKind.Ref &&
                method.Parameters[0].Type.SpecialType == SpecialType.System_Int32 &&
                method.Parameters[1].Type.SpecialType == SpecialType.System_Int32 &&
                method.Parameters[2].Type.SpecialType == SpecialType.System_Boolean &&
                method.ReturnType.SpecialType == SpecialType.System_Int32 &&
                IsSupportedSourceShape(methodSyntax),
            $"Source symbol/shape does not match the pinned signed Divide transition: {semanticSha}.");
        CheckRoslynSourceDivideRefusal(compilation);

        BehavioralEffectTransitionPrototype model = CreateModel();
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        BehavioralEffectValidationResult validation = validator.Validate(model);
        Require(validation.Valid, "Typed Divide transition refused: " + validation.Refusal);
        var values = model.Values.ToDictionary(value => value.Id, StringComparer.Ordinal);
        Require(BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(
                model.Paths.Single(path => path.Id == "enabled").Operations[0], values, out string? catalogRefusal),
            "Typed Divide did not match its explicit faulting operation properties: " + catalogRefusal);
        CheckStructuralRefusals(model);
        CheckSourceShapeRefusals();

        using var pe = new MemoryStream();
        Require(compilation.Emit(pe).Success, "Compiled Divide source fixture failed to emit.");
        var loadContext = new AssemblyLoadContext("divide-fault-state-oracle", isCollectible: true);
        int comparisons = 0;
        int divideByZeroFaults = 0;
        int overflowFaults = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Step source = assembly.GetType("DivideFixture")!.GetMethod("Step")!.CreateDelegate<Step>();
            int[] dividends = [int.MinValue, int.MinValue + 1, -7, -3, -1, 0, 1, 3, 7, int.MaxValue];
            int[] divisors = [-3, -2, -1, 0, 1, 2, 3];
            foreach (int dividend in dividends)
            foreach (int divisor in divisors)
            foreach (bool enable in new[] { false, true })
                CheckVector(dividend, divisor, enable);

            var random = new Random(0x5d1d1e);
            for (int index = 0; index < 4096; index++)
                CheckVector(unchecked((int)random.NextInt64()), unchecked((int)random.NextInt64()), index % 2 == 0);

            CheckMutation(7, 3, MutateCompute(model, BehavioralEffectComputeOpcode.MultiplyI32Unchecked,
                ["state.current", "input.divisor"]), "Divide→Multiply");
            CheckMutation(7, 3, MutateCompute(model, BehavioralEffectComputeOpcode.AddI32Unchecked,
                ["state.current", "input.divisor"]), "Divide→Add");

            void CheckVector(int dividend, int divisor, bool enable)
            {
                int initialSourceState = dividend;
                Exception? sourceException = null;
                int sourceReturn = 0;
                try { sourceReturn = source(ref initialSourceState, divisor, enable); }
                catch (Exception exception) { sourceException = exception; }

                BigInteger quotient = divisor == 0 ? BigInteger.Zero : (BigInteger)dividend / divisor;
                string? expectedFault = !enable ? null
                    : divisor == 0 ? "System.DivideByZeroException"
                    : quotient < int.MinValue || quotient > int.MaxValue ? "System.OverflowException"
                    : null;
                int expected = enable && expectedFault is null
                    ? (int)quotient : dividend;
                var inputState = new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = dividend };
                bool accepted = validator.TryEvaluateWithMemory(model, inputState,
                    new Dictionary<string, IReadOnlyList<object>>(StringComparer.Ordinal),
                    new Dictionary<string, object>(StringComparer.Ordinal)
                        { ["input.divisor"] = divisor, ["input.enable"] = enable },
                    out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                    out string? refusal);

                if (expectedFault is not null)
                {
                    Require(sourceException?.GetType().FullName == expectedFault && initialSourceState == dividend,
                        $"Compiled C# Divide fault mismatch: dividend={dividend}, divisor={divisor}.");
                    Require(!accepted && fault == BehavioralEffectFault.ForCompute(expectedFault, "state.quotient") &&
                            result is { Completed: false, ReturnValue: null } &&
                            Equals(result.State[Target], dividend) && result.StateVersions![Target] == 0 &&
                            result.OperationTrace.SequenceEqual(new[]
                            {
                                $"ReadState:{Target}@0",
                                $"ComputeFault:DivideI32:state.quotient:{expectedFault}",
                                $"Fault:{expectedFault}:Compute:state.quotient"
                            }) && Equals(inputState[Target], dividend) && refusal is null,
                        $"Divide fault boundary/snapshot mismatch: dividend={dividend}, divisor={divisor}.");
                    if (expectedFault == "System.DivideByZeroException") divideByZeroFaults++;
                    else overflowFaults++;
                }
                else
                {
                    Require(sourceException is null && initialSourceState == expected && sourceReturn == expected,
                        $"Compiled C# Divide value mismatch: dividend={dividend}, divisor={divisor}, enable={enable}.");
                    string[] expectedTrace = enable
                        ? [$"ReadState:{Target}@0", "Compute:DivideI32:state.quotient",
                           $"WriteState:{Target}@0->1", $"ReadState:{Target}@1"]
                        : [$"ReadState:{Target}@0"];
                    Require(accepted && fault is null && result!.Completed && Equals(result.ReturnValue, expected) &&
                            Equals(result.State[Target], expected) && result.StateVersions![Target] == (enable ? 1 : 0) &&
                            result.PathId == (enable ? "enabled" : "hold") &&
                            result.OperationTrace.SequenceEqual(expectedTrace) && Equals(inputState[Target], dividend),
                        $"Divide source/model/oracle mismatch: dividend={dividend}, divisor={divisor}, enable={enable}; {refusal}");
                }
                comparisons++;
            }

            void CheckMutation(int dividend, int divisor, BehavioralEffectTransitionPrototype mutation, string name)
            {
                Require(validator.Validate(mutation).Valid, $"Type-compatible {name} mutation must remain valid.");
                bool accepted = validator.TryEvaluateWithMemory(mutation,
                    new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = dividend },
                    new Dictionary<string, IReadOnlyList<object>>(StringComparer.Ordinal),
                    new Dictionary<string, object>(StringComparer.Ordinal)
                        { ["input.divisor"] = divisor, ["input.enable"] = true },
                    out BehavioralEffectEvaluation? result, out _, out _);
                int independentExpected = (int)((BigInteger)dividend / divisor);
                Require(accepted && result!.ReturnValue is int value && value != independentExpected,
                    $"Independent oracle did not detect the {name} mutation.");
            }
        }
        finally { loadContext.Unload(); }

        Console.WriteLine($"DiagnosticOnly source-pinned signed Divide→ref-state with explicit fault boundary PASS; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; semanticSha256={semanticSha}; " +
            $"comparisons={comparisons}; divideByZeroFaults={divideByZeroFaults}; overflowFaults={overflowFaults}; " +
            "signedTruncationTowardZero=passed; enableHoldPaths=passed; typedOrderAndVersions=passed; " +
            "faultSnapshotAndNoWrite=passed; divideMutations=detected; refusals=passed; disposition=DiagnosticOnly.");
    }

    private static BehavioralEffectTransitionPrototype CreateModel()
    {
        BehavioralEffectValue[] values =
        [
            new("state.current", I32, BehavioralEffectValueKind.StateRead),
            new("input.divisor", I32, BehavioralEffectValueKind.Input),
            new("input.enable", Bool, BehavioralEffectValueKind.Input),
            new("state.quotient", I32, BehavioralEffectValueKind.Computed),
            new("state.after", I32, BehavioralEffectValueKind.StateRead)
        ];
        BehavioralEffectOperation[] enabledOperations =
        [
            new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.DivideI32,
                "state.quotient", ["state.current", "input.divisor"]),
            new BehavioralEffectWriteState(1, Target, 0, 1, "state.quotient"),
            new BehavioralEffectReadState(2, Target, 1, "state.after")
        ];
        return new("diagnostic.signed-divide-ref-state-fault-boundary", values, [new(Target, I32)], [],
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
        BinaryExpressionSyntax? divide = assignment?.Right.DescendantNodesAndSelf()
            .OfType<BinaryExpressionSyntax>().SingleOrDefault();
        return branch is not null && branch.Condition is IdentifierNameSyntax { Identifier.ValueText: "enable" } &&
            branch.Else is null && branch.Statement is ExpressionStatementSyntax statement &&
            statement.Expression == assignment && assignment?.Kind() == SyntaxKind.SimpleAssignmentExpression &&
            divide is not null && divide.Kind() == SyntaxKind.DivideExpression &&
            divide.Left.ToString() == "before" && divide.Right.ToString() == "divisor" &&
            returned?.Expression?.ToString() == "state" &&
            !method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any();
    }

    private static void CheckSourceShapeRefusals()
    {
        Require(!IsSupportedSourceShape(ParseMutated("before / divisor", "before * divisor")),
            "Source shape accepted multiplication as Divide.");
        Require(!IsSupportedSourceShape(ParseMutated("if (enable)", "if (!enable)")),
            "Source shape accepted inverted path polarity.");
        Require(!IsSupportedSourceShape(ParseMutated("return state;", "return before;")),
            "Source shape accepted stale pre-write return.");
    }

    private static void CheckRoslynSourceDivideRefusal(Compilation compilation)
    {
        IMethodSymbol sourceDivide = compilation.GetTypeByMetadataName("DivideFixture")!
            .GetMembers("Quotient").OfType<IMethodSymbol>().Single();
        BehavioralIrResult refusal = new RoslynBehavioralScalarBuilder().Build(compilation, sourceDivide);
        Require(!refusal.Accepted && refusal.RefusalCode == "BIR0005",
            "Roslyn scalar source builder must keep source Divide outside this unmaterialized fault profile.");
    }

    private static SyntaxNode ParseMutated(string original, string replacement) =>
        CSharpSyntaxTree.ParseText(Source.Replace(original, replacement, StringComparison.Ordinal))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == "Step");

    private static void CheckStructuralRefusals(BehavioralEffectTransitionPrototype model)
    {
        Refuse(model with { Values = model.Values.Select(value => value.Id == "input.divisor"
            ? value with { Type = new("uint", 32, false, false) } : value).ToArray() },
            "Divide mixed signedness");
        Refuse(model with { Values = model.Values.Select(value => value.Id == "state.quotient"
            ? value with { Type = new("long", 64, true, false) } : value).ToArray() },
            "Divide result type mismatch");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                ? compute with { OperandValueIds = ["state.current"] } : operation).ToArray() } : path).ToArray() },
            "Divide arity mismatch");
        Refuse(model with { Prelude = [new BehavioralEffectReadState(0, Target, 1, "state.current")] },
            "stale state read version");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = [path.Operations[1], path.Operations[0], path.Operations[2]] } : path).ToArray() },
            "write before Divide definition");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "enabled"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute
                ? compute with { ResultValueId = "state.missing" } : operation).ToArray() } : path).ToArray() },
            "missing Divide SSA result");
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
            "Typed Divide transition accepted " + scenario + ".");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
