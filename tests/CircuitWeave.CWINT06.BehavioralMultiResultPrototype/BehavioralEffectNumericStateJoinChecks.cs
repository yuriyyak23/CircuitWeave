using System.Reflection;
using System.Runtime.Loader;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-derived Add/Convert effects and predecessor-indexed state/value phi comparison.</summary>
internal static class BehavioralEffectNumericStateJoinChecks
{
    private const string Target = "fixture.joined-word";
    private const string SemanticPin = "e55d489e7bcb78d7478960a98217202aa9788297f73fe3ba17d469c8dab077fa";
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    private delegate ushort Step(ref ushort state, byte delta, bool useDelta);

    public static void Run()
    {
        const string fixture = """
            public static class Fixture
            {
                public static ushort Step(ref ushort state, byte delta, bool useDelta)
                {
                    ushort before = state;
                    if (useDelta)
                    {
                        byte low = unchecked((byte)before);
                        int lowInt = unchecked((int)low);
                        int deltaInt = unchecked((int)delta);
                        int sum = unchecked(lowInt + deltaInt);
                        state = unchecked((ushort)sum);
                    }
                    else
                    {
                        state = unchecked((ushort)(state + 1));
                        ushort afterFirst = state;
                        state = unchecked((ushort)(afterFirst + 1));
                    }
                    return state;
                }
            }
            """;
        SyntaxTree tree = CSharpSyntaxTree.ParseText(fixture);
        string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        MetadataReference[] references = paths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = Compile(tree, references, "R47NumericStateJoinFixture");
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Numeric state-join fixture failed to compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Step")
            .OfType<IMethodSymbol>().Single();
        string semanticSha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(method.DeclaringSyntaxReferences.Single().GetSyntax().ToFullString())));
        if (semanticSha != SemanticPin)
            throw new InvalidDataException("Update the pinned numeric state-join source hash: " + semanticSha);
        string? exactSymbol = method.GetDocumentationCommentId();
        Require(exactSymbol is not null && method.Parameters.Length == 3 &&
                method.Parameters[0].RefKind == RefKind.Ref && method.Parameters[0].Type.SpecialType == SpecialType.System_UInt16 &&
                method.Parameters[1].Type.SpecialType == SpecialType.System_Byte &&
                method.Parameters[2].Type.SpecialType == SpecialType.System_Boolean &&
                method.ReturnType.SpecialType == SpecialType.System_UInt16,
            "Numeric state-join source symbol does not match the fixed non-8080 signature.");
        RoslynNumericRefStateJoinBinding binding = new(exactSymbol!, SemanticPin,
            StateParameterOrdinal: 0, DeltaParameterOrdinal: 1, UseDeltaParameterOrdinal: 2, Target);
        RoslynNumericRefStateJoinProjectionResult projection =
            RoslynNumericRefStateJoinProjection.TryBuild(compilation, method, binding);
        Require(projection.Accepted && projection.SemanticSha256 == SemanticPin,
            "Roslyn IOperation/CFG state-join projection refused the exact fixture: " + projection.Refusal);
        BehavioralEffectTransitionPrototype model = projection.Model!;
        BehavioralEffectTransitionPrototypeValidator validator = new();
        BehavioralEffectValidationResult validation = validator.Validate(model);
        Require(validation.Valid, "Projected numeric state join failed typed SSA/effect validation: " + validation.Refusal);
        CheckCrossEdgeRefusals(model, validator);
        CheckCatalogBindings(model);
        BehavioralEffectTransitionPrototype permutedPaths = model with { Paths = model.Paths.Reverse().ToArray() };
        Require(validator.Validate(permutedPaths).Valid,
            "Numeric state join depends on source path enumeration order: " + validator.Validate(permutedPaths).Refusal);

        using MemoryStream pe = new();
        EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Numeric state-join fixture failed to emit: " + string.Join(" | ",
            emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        AssemblyLoadContext loadContext = new("r47-numeric-state-join", isCollectible: true);
        Step? source = null;
        int comparisons = 0;
        try
        {
            using MemoryStream stream = new(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            source = assembly.GetType("Fixture")!.GetMethod("Step")!.CreateDelegate<Step>();
            byte[] deltas = [0, 1, 127, 254, 255];
            foreach (ushort initial in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (byte delta in deltas)
            foreach (bool useDelta in new[] { false, true })
                CheckVector(initial, delta, useDelta);

            BehavioralEffectTransitionPrototype wrongAddOperand = model with
            {
                Paths = model.Paths.Select(path => path.Id == "add-arm"
                    ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute &&
                        compute.Opcode == BehavioralEffectComputeOpcode.AddI32Unchecked
                            ? compute with { OperandValueIds = ["value.low.i32", "value.low.i32"] }
                            : operation).ToArray() }
                    : path).ToArray()
            };
            Require(validator.Validate(wrongAddOperand).Valid,
                "Same-type Add operand mutation should remain an independent-oracle case.");
            BehavioralEffectEvaluation wrongOperandResult = Evaluate(validator, wrongAddOperand, 255, 1, true);
            Require(!Equals(wrongOperandResult.ReturnValue, IndependentExpected(255, 1, true)),
                "Independent oracle failed to detect a type-compatible Add operand mutation across the join.");
        }
        finally { loadContext.Unload(); }

        CheckSourceRefusals(fixture, references, binding);
        Console.WriteLine($"Roslyn-derived non-8080 Convert/Add→CFG state/value join PASS; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; semanticSha256={semanticSha}; " +
            $"comparisons={comparisons}; predecessors=add-arm@v1/increment-arm@v2; joinedVersion=3; " +
            "valueAndStatePhiEdges=exact; source/modelCrossEdgeRefusals=passed; disposition=DiagnosticOnly.");

        void CheckVector(ushort initial, byte delta, bool useDelta)
        {
            ushort sourceState = initial;
            ushort sourceReturn = source!(ref sourceState, delta, useDelta);
            ushort expected = IndependentExpected(initial, delta, useDelta);
            Require(sourceState == expected && sourceReturn == expected,
                "Compiled C# state-join fixture differs from the independent branch formula.");
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model, initial, delta, useDelta);
            BehavioralEffectEvaluation permuted = Evaluate(validator, permutedPaths, initial, delta, useDelta);
            Require(Equals(evaluated.ReturnValue, expected) && Equals(evaluated.State[Target], expected) &&
                    evaluated.StateVersions![Target] == 3 && evaluated.PathId == (useDelta ? "add-arm" : "increment-arm") &&
                    Equals(permuted.ReturnValue, expected) && Equals(permuted.State[Target], expected) &&
                    permuted.StateVersions![Target] == 3,
                "Typed effect evaluator selected a wrong branch value or predecessor state version at the join.");
            Dictionary<string, string> expectedValues = new(StringComparer.Ordinal)
            { ["add-arm"] = "state.add.next", ["increment-arm"] = "state.increment.second" };
            Dictionary<string, int> expectedVersions = new(StringComparer.Ordinal)
            { ["add-arm"] = 1, ["increment-arm"] = 2 };
            Require(model.Join!.ValueArgument.IncomingByPredecessor.All(pair => expectedValues[pair.Key] == pair.Value) &&
                    model.Join.StateArguments.Single().IncomingByPredecessor.All(pair => expectedVersions[pair.Key] == pair.Value) &&
                    model.Join.StateArguments.Single().OutputVersion == 3 &&
                    evaluated.OperationTrace.Contains($"Join:cfg.join:{evaluated.PathId}:{expectedValues[evaluated.PathId]}->state.joined") &&
                    evaluated.OperationTrace.Contains($"StatePhi:{Target}@{expectedVersions[evaluated.PathId]}->3"),
                "Exact predecessor→SSA/state-version join mapping was lost in the evaluator trace.");
            comparisons++;
        }
    }

    private static void CheckCrossEdgeRefusals(BehavioralEffectTransitionPrototype model,
        BehavioralEffectTransitionPrototypeValidator validator)
    {
        BehavioralEffectJoin join = model.Join!;
        string[] predecessorIds = model.Paths.Select(path => path.Id).ToArray();
        void Refuse(BehavioralEffectTransitionPrototype candidate, string reason) =>
            Require(!validator.Validate(candidate).Valid, "Typed state join accepted " + reason + ".");

        Refuse(model with { Join = join with { ValueArgument = join.ValueArgument with
        {
            IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal)
            { [predecessorIds[0]] = join.ValueArgument.IncomingByPredecessor[predecessorIds[1]],
              [predecessorIds[1]] = join.ValueArgument.IncomingByPredecessor[predecessorIds[0]] }
        } } }, "swapped predecessor value-phi inputs");
        Refuse(model with { Join = join with { StateArguments = [join.StateArguments[0] with
        {
            IncomingByPredecessor = new Dictionary<string, int>(StringComparer.Ordinal)
            { [predecessorIds[0]] = join.StateArguments[0].IncomingByPredecessor[predecessorIds[1]],
              [predecessorIds[1]] = join.StateArguments[0].IncomingByPredecessor[predecessorIds[0]] }
        }] } }, "cross-swapped predecessor state versions");
        Refuse(model with { Join = join with { ValueArgument = join.ValueArgument with
        { IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal)
            { [predecessorIds[0]] = join.ValueArgument.IncomingByPredecessor[predecessorIds[0]] } } } }, "missing value-phi edge");
        Refuse(model with { Join = join with { ValueArgument = join.ValueArgument with
        { IncomingByPredecessor = join.ValueArgument.IncomingByPredecessor.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal).Append(new KeyValuePair<string, string>("foreign-predecessor", "state.add.next"))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal) } } }, "extra value-phi edge");
        Refuse(model with { Join = join with { StateArguments = [join.StateArguments[0] with { OutputVersion = 4 }] } },
            "wrong joined state version");
        Refuse(model with { Join = join with { StateArguments = [] } }, "missing state-phi target");
        Refuse(model with { Join = join with { StateArguments = [join.StateArguments[0] with { TargetId = "state.unknown" }] } },
            "wrong state-phi target");
        Refuse(model with { StateTargets = [new BehavioralEffectStateTarget(Target, new("byte", 8, false, false))] },
            "state-phi type mismatch");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "add-arm"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectCompute compute &&
                compute.Opcode == BehavioralEffectComputeOpcode.ZeroExtendU8ToI32
                    ? compute with { Opcode = BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked }
                    : operation).ToArray() } : path).ToArray() }, "wrong Add-arm conversion opcode");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "increment-arm"
            ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write &&
                write.OutputVersion == 2 ? write with { InputVersion = 0 } : operation).ToArray() } : path).ToArray() },
            "stale repeated-write input version");
        Refuse(model with { Paths = model.Paths.Select(path => path.Id == "add-arm"
            ? path with { Operations = path.Operations.Reverse().Select((operation, index) => operation with { Order = index }).ToArray() }
            : path).ToArray() }, "reordered compute/write operations");
    }

    private static void CheckCatalogBindings(BehavioralEffectTransitionPrototype model)
    {
        Dictionary<string, BehavioralEffectValue> values = model.Values.ToDictionary(value => value.Id, StringComparer.Ordinal);
        Dictionary<string, BehavioralEffectStateTarget> targets = model.StateTargets.ToDictionary(target => target.Id, StringComparer.Ordinal);
        foreach (BehavioralEffectOperation operation in model.Prelude.Concat(model.Paths.SelectMany(path => path.Operations)))
        {
            if (operation is BehavioralEffectCompute compute && compute.Opcode != BehavioralEffectComputeOpcode.IncrementU16Unchecked)
                Require(BehavioralEffectComputeBinding.TryCreate(compute, values,
                            out BehavioralEffectComputeBinding? computeBinding, out string? computeRefusal) && computeBinding is not null &&
                        BehavioralEffectOperationCompatibilityChecks.MatchesValueOperationCatalog(compute, values, out computeRefusal),
                    "Add/Convert operation did not resolve through the shared catalog binding: " + computeRefusal);
            if (operation is BehavioralEffectReadState or BehavioralEffectWriteState)
                Require(BehavioralEffectStateOperationBinding.TryCreate(operation, values, targets,
                            out BehavioralEffectStateOperationBinding? stateBinding, out string? stateRefusal) && stateBinding is not null &&
                        BehavioralEffectOperationCompatibilityChecks.MatchesStateOperationCatalog(operation, values, targets, out stateRefusal),
                    "State read/write did not resolve through the shared typed catalog binding: " + stateRefusal);
        }
    }

    private static void CheckSourceRefusals(string fixture, MetadataReference[] references,
        RoslynNumericRefStateJoinBinding binding)
    {
        Refuse(fixture.Replace("if (useDelta)", "if (!useDelta)", StringComparison.Ordinal), "inverted predicate");
        Refuse(fixture.Replace("lowInt + deltaInt", "lowInt + lowInt", StringComparison.Ordinal), "wrong Add operand");
        Refuse(fixture.Replace("state = unchecked((ushort)(afterFirst + 1));", "state = unchecked((ushort)(state + 1));",
            StringComparison.Ordinal), "stale second-write source");

        void Refuse(string source, string scenario)
        {
            CSharpCompilation changed = Compile(CSharpSyntaxTree.ParseText(source), references, "R47StateJoinMutation");
            IMethodSymbol changedMethod = changed.GetTypeByMetadataName("Fixture")!.GetMembers("Step")
                .OfType<IMethodSymbol>().Single();
            RoslynNumericRefStateJoinProjectionResult result =
                RoslynNumericRefStateJoinProjection.TryBuild(changed, changedMethod, binding);
            Require(!result.Accepted, "Roslyn numeric CFG/state join accepted " + scenario + ".");
        }
    }

    private static CSharpCompilation Compile(SyntaxTree tree, MetadataReference[] references, string assemblyName) =>
        CSharpCompilation.Create(assemblyName, [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private static ushort IndependentExpected(ushort initial, byte delta, bool useDelta) => useDelta
        ? unchecked((ushort)((byte)initial + delta))
        : unchecked((ushort)(initial + 2));

    private static BehavioralEffectEvaluation Evaluate(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, ushort initial, byte delta, bool useDelta)
    {
        if (!validator.TryEvaluate(model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initial },
                new Dictionary<string, object>(StringComparer.Ordinal)
                { ["input.delta"] = delta, ["input.useDelta"] = useDelta },
                out BehavioralEffectEvaluation? result, out string? refusal))
            throw new InvalidDataException("Numeric state-join evaluator refused: " + refusal);
        return result!;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
