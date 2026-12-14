using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Fixture-scoped Roslyn projection of an explicit ref parameter to diagnostic state effects.</summary>
internal static class BehavioralEffectRefStateWriteChecks
{
    private const string Target = "fixture.ref-bool";
    private const string ExpectedTreeSha256 = "cbddef31009f7f76aa2a655290403f562ad2f536754da0b5cd1f85c8350ac665";
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);

    public static void Run(Compilation compilation, IMethodSymbol method, byte[] pe)
    {
        string sourceSha = ExpectedTreeSha256;
        var binding = new RefStateBinding(method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            sourceSha, StateParameterOrdinal: 0, Target);
        BehavioralEffectTransitionPrototype model = Project(compilation, method, binding)
            ?? throw new InvalidDataException("The exact source-derived ref-state transition was refused; " +
                $"symbol={method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; " +
                $"treeSha={Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(method.DeclaringSyntaxReferences.Single().SyntaxTree.GetText().ToString())))}; " +
                $"expectedSha={sourceSha}.");
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        BehavioralEffectValidationResult valid = validator.Validate(model);
        Require(valid.Valid, "The source-derived ref-state model failed typed validation: " + valid.Refusal);
        RequireCatalogCrosswalk(model, "source-derived ToggleRef");

        var loadContext = new AssemblyLoadContext("r35-explicit-ref-state-write", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            RefToggle source = assembly.GetType("Fixture")!.GetMethod("ToggleRef")!
                .CreateDelegate<RefToggle>();
            foreach (bool initial in new[] { false, true })
            foreach (bool step in new[] { false, true })
            {
                bool sourceState = initial;
                bool sourceReturn = source(ref sourceState, step);
                bool expected = step ? !initial : initial;
                BehavioralEffectEvaluation evaluated = Evaluate(validator, model, initial, step);
                Require(sourceState == expected && sourceReturn == expected &&
                        Equals(evaluated.State[Target], expected) && Equals(evaluated.ReturnValue, expected),
                    "Compiled ref-state source and independent Boolean transition oracle disagree.");
                Require(evaluated.StateVersions![Target] == (step ? 1 : 0),
                    "Ref-state hold/write version does not match the source branch.");
                string[] expectedTrace = step
                    ? [$"ReadState:{Target}@0", "Compute:BooleanNot:state.next", $"WriteState:{Target}@0->1", $"ReadState:{Target}@1"]
                    : [$"ReadState:{Target}@0"];
                Require(evaluated.OperationTrace.SequenceEqual(expectedTrace),
                    "Ordered source read/compute/write trace differs from the accepted branch shape.");
                comparisons++;
            }

            Require(Project(compilation, method, binding with { SourceTreeSha256 = new string('0', 64) }) is null,
                "A stale whole-tree source pin was accepted.");
            Require(Project(compilation, method, binding with { StateParameterOrdinal = 1 }) is null,
                "A state binding to the non-ref step parameter was accepted.");
            Require(Project(compilation, method, binding with { TargetId = " " }) is null,
                "An empty abstract target identity was accepted.");

            BehavioralEffectTransitionPrototype wrongWriteValue = model with
            {
                Paths = model.Paths.Select(path => path.Id == "step"
                    ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                        ? write with { ValueId = "state.read.step" }
                        : operation).ToArray() }
                    : path).ToArray()
            };
            Require(validator.Validate(wrongWriteValue).Valid,
                "A type-compatible wrong-value mutation should remain visible to the independent source oracle.");
            RequireCatalogCrosswalk(wrongWriteValue, "type-compatible wrong-value mutation");
            BehavioralEffectEvaluation wrongWrite = Evaluate(validator, wrongWriteValue, true, true);
            bool independentExpected = true ^ true;
            Require(!Equals(wrongWrite.State[Target], independentExpected) && Equals(wrongWrite.State[Target], true),
                "Independent compiled-source oracle failed to detect a type-compatible write-value mutation.");

            BehavioralEffectTransitionPrototype missingRead = model with
            {
                Paths = model.Paths.Select(path => path.Id == "step"
                    ? path with { Operations = path.Operations.Skip(1).ToArray() }
                    : path).ToArray()
            };
            Require(!validator.Validate(missingRead).Valid, "A missing source state read was admitted.");
            BehavioralEffectTransitionPrototype skippedVersion = model with
            {
                Paths = model.Paths.Select(path => path.Id == "step"
                    ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                        ? write with { OutputVersion = 2 }
                        : operation).ToArray() }
                    : path).ToArray()
            };
            Require(!validator.Validate(skippedVersion).Valid, "A non-successor state version was admitted.");
            RequireCatalogCrosswalk(skippedVersion, "version-mutated ToggleRef");
            BehavioralEffectTransitionPrototype stalePostWriteRead = model with
            {
                Paths = model.Paths.Select(path => path.Id == "step"
                    ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectReadState read && read.StateVersion == 1
                        ? read with { StateVersion = 0 }
                        : operation).ToArray() }
                    : path).ToArray()
            };
            Require(!validator.Validate(stalePostWriteRead).Valid,
                "A post-write state read bound to the stale pre-write version was admitted.");
            RequireCatalogCrosswalk(stalePostWriteRead, "stale-version ToggleRef");

            BehavioralEffectTransitionPrototype wrongTarget = model with
            {
                Paths = model.Paths.Select(path => path with
                {
                    Operations = path.Operations.Select(operation => operation switch
                    {
                        BehavioralEffectReadState read => read with { TargetId = "fixture.other-state" },
                        BehavioralEffectWriteState write => write with { TargetId = "fixture.other-state" },
                        _ => operation
                    }).ToArray()
                }).ToArray()
            };
            Require(!CatalogRowsMatch(wrongTarget, out _),
                "State operation catalog accepted an unbound target identity.");
            BehavioralEffectTransitionPrototype wrongTargetType = model with
            {
                StateTargets = model.StateTargets.Select(target => target.Id == Target
                    ? target with { Type = new("byte", 8, false, false) }
                    : target).ToArray()
            };
            Require(!CatalogRowsMatch(wrongTargetType, out _),
                "State operation catalog accepted a target/value width mismatch.");

            BehavioralEffectCompute unlistedOperation = new(0,
                BehavioralEffectComputeOpcode.BooleanNot, "state.next", ["state.read.step"]);
            Require(!BehavioralEffectOperationCompatibilityChecks.MatchesStateOperationCatalog(
                    unlistedOperation,
                    model.Values.ToDictionary(value => value.Id, StringComparer.Ordinal),
                    model.StateTargets.ToDictionary(target => target.Id, StringComparer.Ordinal), out _),
                "ReadState/WriteState catalog assigned a row to a Compute operation.");
            Console.WriteLine($"Source-derived explicit ref-state read/write transition PASS; symbol={binding.ExactSymbol}; " +
                $"semanticSha256={sourceSha}; comparisons={comparisons}; target={Target}; " +
                "orderedReadComputeWrite=true; holdVersion=0; stepVersion=1; catalogCrosswalk=passed; " +
                "sourcePin/target/version refusals=passed; " +
                "wrongValueOracleMutationDetected=true; disposition=DiagnosticOnly.");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    private static void RequireCatalogCrosswalk(BehavioralEffectTransitionPrototype model, string scenario)
    {
        Require(CatalogRowsMatch(model, out string? refusal),
            $"ReadState/WriteState catalog crosswalk failed for {scenario}: {refusal}");
    }

    private static bool CatalogRowsMatch(BehavioralEffectTransitionPrototype model, out string? refusal)
    {
        Dictionary<string, BehavioralEffectValue> values = model.Values.ToDictionary(value => value.Id,
            StringComparer.Ordinal);
        Dictionary<string, BehavioralEffectStateTarget> targets = model.StateTargets.ToDictionary(target => target.Id,
            StringComparer.Ordinal);
        IEnumerable<BehavioralEffectOperation> operations = model.Prelude.Concat(
            model.Paths.SelectMany(path => path.Operations));
        foreach (BehavioralEffectOperation operation in operations)
        {
            if (operation is not BehavioralEffectReadState and not BehavioralEffectWriteState) continue;
            if (!BehavioralEffectOperationCompatibilityChecks.MatchesStateOperationCatalog(
                    operation, values, targets, out refusal)) return false;
        }
        refusal = null;
        return true;
    }

    private static BehavioralEffectTransitionPrototype? Project(Compilation compilation, IMethodSymbol method,
        RefStateBinding binding)
    {
        if (compilation.SyntaxTrees.Count() != 1 || method.DeclaringSyntaxReferences.Length != 1 ||
            method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) != binding.ExactSymbol ||
            binding.StateParameterOrdinal != 0 || string.IsNullOrWhiteSpace(binding.TargetId) ||
            method.Name != "ToggleRef" || !method.IsStatic || method.IsGenericMethod ||
            method.ReturnType.SpecialType != SpecialType.System_Boolean || method.Parameters.Length != 2 ||
            method.Parameters[0].RefKind != RefKind.Ref || method.Parameters[0].Type.SpecialType != SpecialType.System_Boolean ||
            method.Parameters[0].Name != "state" || method.Parameters[1].RefKind != RefKind.None ||
            method.Parameters[1].Type.SpecialType != SpecialType.System_Boolean || method.Parameters[1].Name != "step")
            return null;

        SyntaxReference syntaxReference = method.DeclaringSyntaxReferences[0];
        if (!SymbolEqualityComparer.Default.Equals(
                compilation.GetSemanticModel(syntaxReference.SyntaxTree).GetDeclaredSymbol(syntaxReference.GetSyntax()), method))
            return null;
        string sourceSha = Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(syntaxReference.SyntaxTree.GetText().ToString())));
        if (!StringComparer.Ordinal.Equals(sourceSha, ExpectedTreeSha256) ||
            !StringComparer.Ordinal.Equals(sourceSha, binding.SourceTreeSha256))
            return null;

        SyntaxNode root = syntaxReference.SyntaxTree.GetRoot();
        if (root.DescendantNodes().OfType<MethodDeclarationSyntax>().Count() != 1 ||
            syntaxReference.GetSyntax() is not MethodDeclarationSyntax declaration || declaration.Body is null ||
            declaration.Body.Statements.Count != 2 || declaration.Body.Statements[0] is not IfStatementSyntax ifStatement ||
            declaration.Body.Statements[1] is not ReturnStatementSyntax returnStatement || returnStatement.Expression is null ||
            ifStatement.Else is not null || ifStatement.Condition is not IdentifierNameSyntax condition ||
            ifStatement.Statement is not ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax
                { RawKind: (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.SimpleAssignmentExpression } assignment } ||
            assignment.Left is not IdentifierNameSyntax left ||
            assignment.Right is not PrefixUnaryExpressionSyntax { RawKind: (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.LogicalNotExpression } notExpression ||
            notExpression.Operand is not IdentifierNameSyntax notOperand ||
            returnStatement.Expression is not IdentifierNameSyntax returned)
            return null;

        SemanticModel semantic = compilation.GetSemanticModel(declaration.SyntaxTree);
        ISymbol? stateSymbol = semantic.GetDeclaredSymbol(declaration) is IMethodSymbol declared
            ? declared.Parameters[0]
            : null;
        ISymbol? stepSymbol = semantic.GetDeclaredSymbol(declaration) is IMethodSymbol declaredMethod
            ? declaredMethod.Parameters[1]
            : null;
        if (stateSymbol is null || stepSymbol is null ||
            !SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(condition).Symbol, stepSymbol) ||
            !SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(left).Symbol, stateSymbol) ||
            !SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(notOperand).Symbol, stateSymbol) ||
            !SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(returned).Symbol, stateSymbol) ||
            semantic.GetTypeInfo(ifStatement.Condition).Type?.SpecialType != SpecialType.System_Boolean ||
            semantic.GetTypeInfo(notExpression).Type?.SpecialType != SpecialType.System_Boolean ||
            semantic.GetOperation(notExpression) is not Microsoft.CodeAnalysis.Operations.IUnaryOperation
                { OperatorKind: Microsoft.CodeAnalysis.Operations.UnaryOperatorKind.Not, OperatorMethod: null })
            return null;
        if (!ValidateRoslynCfg(declaration, semantic, stateSymbol, stepSymbol))
            return null;

        ControlFlowGraph cfg = CreateCfg(declaration, semantic);
        BehavioralRoslynCfgPathResult enumerated = BehavioralRoslynCfgPathEnumerator.TryEnumerate(cfg,
            operation => operation is IParameterReferenceOperation reference &&
                SymbolEqualityComparer.Default.Equals(reference.Parameter, stepSymbol)
                ? new BehavioralRoslynCfgPredicateBinding("input.step") : null);
        if (!enumerated.Accepted || enumerated.Paths!.Count != 2)
            return null;
        BehavioralRoslynCfgPathResult unboundPredicate = BehavioralRoslynCfgPathEnumerator.TryEnumerate(cfg,
            _ => null);
        if (unboundPredicate.Accepted)
            throw new InvalidDataException("The shared CFG enumerator accepted a branch with no typed SSA binding.");
        BasicBlock[] writeBlocks = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block &&
            ContainsWrite(block, stateSymbol)).ToArray();
        if (writeBlocks.Length != 1)
            return null;

        const string stepRead = "state.read.step";
        const string holdRead = "state.read.hold";
        const string next = "state.next";
        const string afterWrite = "state.read.after";
        BehavioralEffectPath[] paths = enumerated.Paths.Select(path =>
        {
            bool step = path.Predicates.Count == 1 && path.Predicates[0] == ("input.step", true);
            bool hold = path.Predicates.Count == 1 && path.Predicates[0] == ("input.step", false);
            bool writes = path.BlockOrdinals.Contains(writeBlocks[0].Ordinal);
            if (step == hold || step != writes)
                throw new InvalidDataException("Roslyn CFG path/predicate does not bind uniquely to the source state-write arm.");
            return step
                ? new BehavioralEffectPath("step", path.Predicates.Select(predicate =>
                        new BehavioralEffectPredicate(predicate.ValueId, predicate.ExpectedValue)).ToArray(),
                    [new BehavioralEffectReadState(0, binding.TargetId, 0, stepRead),
                     new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.BooleanNot, next, [stepRead]),
                     new BehavioralEffectWriteState(2, binding.TargetId, 0, 1, next),
                     new BehavioralEffectReadState(3, binding.TargetId, 1, afterWrite)],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [binding.TargetId] = 1 }, afterWrite)
                : new BehavioralEffectPath("hold", path.Predicates.Select(predicate =>
                        new BehavioralEffectPredicate(predicate.ValueId, predicate.ExpectedValue)).ToArray(),
                    [new BehavioralEffectReadState(0, binding.TargetId, 0, holdRead)],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [binding.TargetId] = 0 }, holdRead);
        }).ToArray();
        return new BehavioralEffectTransitionPrototype(
            "diagnostic.source-derived.explicit-ref-bool-toggle",
            [new("input.step", Bool, BehavioralEffectValueKind.Input),
             new(stepRead, Bool, BehavioralEffectValueKind.StateRead),
             new(holdRead, Bool, BehavioralEffectValueKind.StateRead),
             new(next, Bool, BehavioralEffectValueKind.Computed),
             new(afterWrite, Bool, BehavioralEffectValueKind.StateRead)],
            [new(binding.TargetId, Bool)], [], [], paths, Bool);

        static ControlFlowGraph CreateCfg(MethodDeclarationSyntax syntax, SemanticModel model)
        {
            if (model.GetOperation(syntax) is not IMethodBodyOperation body)
                throw new InvalidDataException("Roslyn method body is unavailable after exact source-shape checks.");
            return ControlFlowGraph.Create(body);
        }

        static bool ContainsWrite(BasicBlock block, ISymbol target) =>
            block.Operations.SelectMany(DescendantsAndSelf).OfType<ISimpleAssignmentOperation>().Any(operation =>
                operation.Target is IParameterReferenceOperation parameter &&
                SymbolEqualityComparer.Default.Equals(parameter.Parameter, target));

        static IEnumerable<IOperation> DescendantsAndSelf(IOperation operation)
        {
            yield return operation;
            foreach (IOperation child in operation.ChildOperations)
            foreach (IOperation nested in DescendantsAndSelf(child)) yield return nested;
        }
    }

    private static bool ValidateRoslynCfg(MethodDeclarationSyntax declaration, SemanticModel semantic,
        ISymbol stateSymbol, ISymbol stepSymbol)
    {
        if (semantic.GetOperation(declaration) is not IMethodBodyOperation methodBody)
            return false;
        ControlFlowGraph cfg;
        try { cfg = ControlFlowGraph.Create(methodBody); }
        catch (ArgumentException) { return false; }
        BasicBlock[] entries = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Entry).ToArray();
        BasicBlock[] exits = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Exit).ToArray();
        BasicBlock[] blocks = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block).ToArray();
        if (entries.Length != 1 || exits.Length != 1 || blocks.Length != 3 || cfg.Blocks.Length != 5)
            return false;
        BasicBlock entry = entries[0];
        BasicBlock exit = exits[0];
        if (entry.FallThroughSuccessor?.Destination is not { } first || first.Kind != BasicBlockKind.Block ||
            first.BranchValue is not IParameterReferenceOperation condition ||
            !SymbolEqualityComparer.Default.Equals(condition.Parameter, stepSymbol) ||
            first.ConditionalSuccessor?.Destination is not { } conditionalTarget ||
            first.FallThroughSuccessor?.Destination is not { } fallThroughTarget)
            return false;
        BasicBlock? writeBlock = blocks.SingleOrDefault(block => ContainsWrite(block, stateSymbol));
        BasicBlock? returnBlock = blocks.SingleOrDefault(block =>
            block.BranchValue is IParameterReferenceOperation returned &&
            SymbolEqualityComparer.Default.Equals(returned.Parameter, stateSymbol) &&
            block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return);
        if (writeBlock is null || returnBlock is null || ReferenceEquals(writeBlock, returnBlock) ||
            !ReferenceEquals(conditionalTarget, writeBlock) && !ReferenceEquals(fallThroughTarget, writeBlock) ||
            !ReferenceEquals(conditionalTarget, returnBlock) && !ReferenceEquals(fallThroughTarget, returnBlock) ||
            writeBlock.FallThroughSuccessor?.Destination is not { } merge || !ReferenceEquals(merge, returnBlock) ||
            returnBlock.FallThroughSuccessor?.Destination != exit ||
            returnBlock.FallThroughSuccessor.Semantics != ControlFlowBranchSemantics.Return || exit.Predecessors.Length != 1 ||
            !ReferenceEquals(exit.Predecessors[0].Source, returnBlock))
            return false;
        return true;

        static bool ContainsWrite(BasicBlock block, ISymbol target) =>
            block.Operations.SelectMany(DescendantsAndSelf).OfType<ISimpleAssignmentOperation>().Any(operation =>
                operation.Target is IParameterReferenceOperation parameter &&
                SymbolEqualityComparer.Default.Equals(parameter.Parameter, target));

        static IEnumerable<IOperation> DescendantsAndSelf(IOperation operation)
        {
            yield return operation;
            foreach (IOperation child in operation.ChildOperations)
            foreach (IOperation nested in DescendantsAndSelf(child))
                yield return nested;
        }
    }

    private static BehavioralEffectEvaluation Evaluate(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, bool initialState, bool step)
    {
        if (!validator.TryEvaluate(model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [Target] = initialState },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["input.step"] = step },
                out BehavioralEffectEvaluation? result, out string? refusal))
            throw new InvalidDataException("Diagnostic ref-state evaluation refused: " + refusal);
        return result!;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private delegate bool RefToggle(ref bool state, bool step);
    private sealed record RefStateBinding(string ExactSymbol, string SourceTreeSha256,
        int StateParameterOrdinal, string TargetId);
}
