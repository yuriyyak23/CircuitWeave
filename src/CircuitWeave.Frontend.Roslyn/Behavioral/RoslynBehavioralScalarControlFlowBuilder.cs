using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Builds bounded acyclic value SSA from an owned Roslyn method.</summary>
internal sealed class RoslynBehavioralScalarControlFlowBuilder(int maxInstructions = 256, int maxParameters = 16)
{
    public BehavioralControlFlowIrResult BuildDirectBranchReturns(Compilation compilation, IMethodSymbol method,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        BehavioralControlFlowIrResult Refuse(string reason) =>
            BehavioralControlFlowIrResult.Refuse("BIRCFG0001", reason);
        if (maxInstructions is < 1 or > 4096 || maxParameters is < 0 or > 64 ||
            method.IsStatic is false || method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.Parameters.Length > maxParameters ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is not { } returnType ||
            method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Method signature is outside the bounded scalar direct-return CFG experiment.");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax methodSyntax ||
                !SymbolEqualityComparer.Default.Equals(
                    compilation.GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(methodSyntax, cancellationToken), method))
                return Refuse("Declaration does not resolve to the exact supplied method symbol.");
            SemanticModel semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
            if (semanticModel.GetOperation(methodSyntax, cancellationToken) is not IMethodBodyOperation body)
                return Refuse("Roslyn did not provide the exact method-body operation.");
            ControlFlowGraph cfg = ControlFlowGraph.Create(body, cancellationToken);
            if (cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) != 1 ||
                cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) != 1)
                return Refuse("Roslyn CFG must have exactly one synthetic entry and exit block.");

            BasicBlock entry = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
            BasicBlock exit = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
            if (cfg.Blocks.Any(block => block.Kind is not BasicBlockKind.Entry and not BasicBlockKind.Exit and not BasicBlockKind.Block) ||
                entry.Predecessors.Length != 0 || entry.Operations.Length != 0 || entry.BranchValue is not null ||
                entry.ConditionKind != ControlFlowConditionKind.None ||
                entry.ConditionalSuccessor is not null || entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                entry.FallThroughSuccessor.Destination is not { } firstBlock || ReferenceEquals(firstBlock, exit) ||
                firstBlock.Kind != BasicBlockKind.Block || firstBlock.Predecessors.Length != 1 ||
                !ReferenceEquals(firstBlock.Predecessors[0].Source, entry) ||
                exit.Operations.Length != 0 || exit.BranchValue is not null || exit.FallThroughSuccessor is not null ||
                exit.ConditionalSuccessor is not null)
                return Refuse("Roslyn entry/exit topology is outside the pure branch-return profile.");

            BasicBlock[] sourceBlocks = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block)
                .OrderBy(block => block.Ordinal).ToArray();
            if (sourceBlocks.Length is < 1 or > 64 || !sourceBlocks.Contains(firstBlock))
                return Refuse("Roslyn CFG exceeds the 64-block pure branch-return budget.");

            Dictionary<BasicBlock, string> sourceIds = new Dictionary<BasicBlock, string>();
            foreach (BasicBlock block in sourceBlocks)
                sourceIds.Add(block, ReferenceEquals(block, firstBlock)
                    ? "entry"
                    : "b" + block.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));

            Dictionary<BasicBlock, (BehavioralTerminatorKind Kind, BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value)> plans = new Dictionary<BasicBlock,
                (BehavioralTerminatorKind Kind, BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value)>();
            Dictionary<BasicBlock, List<BasicBlock>> expectedPredecessors = sourceBlocks.ToDictionary(block => block, _ => new List<BasicBlock>());
            List<BasicBlock> returnBlocks = new List<BasicBlock>();
            int edgeCount = 0;
            foreach (BasicBlock block in sourceBlocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (block.Operations.Length != 0)
                    return Refuse("Only empty-operation Roslyn CFG blocks are supported by the pure branch-return profile.");

                if (block.BranchValue is not null &&
                    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                    block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                    block.FallThroughSuccessor.Destination is { } fallthrough &&
                    block.ConditionalSuccessor.Destination is { } conditional &&
                    block.ConditionKind is ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse)
                {
                    if (ReferenceEquals(fallthrough, conditional) ||
                        !sourceIds.ContainsKey(fallthrough) || !sourceIds.ContainsKey(conditional) ||
                        RoslynBehavioralScalarBuilder.ScalarType(block.BranchValue.Type) is not { IsBoolean: true, Width: 1 })
                        return Refuse("Conditional branch targets or predicate type are outside the scalar DAG profile.");

                    BasicBlock trueTarget = block.ConditionKind == ControlFlowConditionKind.WhenTrue ? conditional : fallthrough;
                    BasicBlock falseTarget = block.ConditionKind == ControlFlowConditionKind.WhenTrue ? fallthrough : conditional;
                    plans.Add(block, (BehavioralTerminatorKind.ConditionalBranch, trueTarget, falseTarget, block.BranchValue));
                    expectedPredecessors[trueTarget].Add(block);
                    expectedPredecessors[falseTarget].Add(block);
                    edgeCount += 2;
                }
                else if (block.BranchValue is not null && block.ConditionKind == ControlFlowConditionKind.None &&
                    block.ConditionalSuccessor is null &&
                    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return &&
                    ReferenceEquals(block.FallThroughSuccessor.Destination, exit) &&
                    RoslynBehavioralScalarBuilder.ScalarType(block.BranchValue.Type) == returnType)
                {
                    plans.Add(block, (BehavioralTerminatorKind.Return, null, null, block.BranchValue));
                    returnBlocks.Add(block);
                    edgeCount++;
                }
                else if (block.BranchValue is null && block.ConditionKind == ControlFlowConditionKind.None &&
                    block.ConditionalSuccessor is null &&
                    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                    block.FallThroughSuccessor.Destination is { } destination && sourceIds.ContainsKey(destination))
                {
                    plans.Add(block, (BehavioralTerminatorKind.Branch, destination, null, null));
                    expectedPredecessors[destination].Add(block);
                    edgeCount++;
                }
                else
                    return Refuse("CFG block has operations, unsupported edges, effects, or a non-return terminal shape.");
            }
            if (edgeCount > 128 || returnBlocks.Count == 0)
                return Refuse("Pure branch-return CFG exceeds 128 edges or has no terminal return.");

            if (firstBlock.Predecessors.Length != 1 ||
                !ReferenceEquals(firstBlock.Predecessors[0].Source, entry))
                return Refuse("Roslyn Entry must be the sole predecessor of the folded BIR entry block.");
            foreach (BasicBlock block in sourceBlocks)
            {
                if (block.Predecessors.Any(predecessor => predecessor.Source is null))
                    return Refuse("Roslyn predecessor set contains an edge without a source block.");
                BasicBlock[] actual = block.Predecessors.Select(predecessor => predecessor.Source!)
                    .Where(source => !ReferenceEquals(source, entry)).OrderBy(source => source.Ordinal).ToArray();
                BasicBlock[] expected = expectedPredecessors[block].OrderBy(source => source.Ordinal).ToArray();
                if (block == firstBlock && actual.Length != 0 || !actual.SequenceEqual(expected))
                    return Refuse("Roslyn predecessor sets do not exactly match the supported branch-return graph.");
            }
            if (exit.Predecessors.Any(predecessor => predecessor.Source is null))
                return Refuse("Roslyn Exit predecessor set contains an edge without a source block.");
            BasicBlock[] actualExitPredecessors = exit.Predecessors.Select(predecessor => predecessor.Source!)
                .OrderBy(source => source.Ordinal).ToArray();
            if (exit.Predecessors.Length != returnBlocks.Count ||
                !actualExitPredecessors.SequenceEqual(returnBlocks.OrderBy(source => source.Ordinal)))
                return Refuse("Roslyn Exit predecessors must be exactly the terminal direct-return blocks.");

            // Fold Roslyn Entry's sole regular edge into the BIR entry, then prove the
            // remaining pure graph is reachable and acyclic before lowering any values.
            HashSet<BasicBlock> reachable = new HashSet<BasicBlock>();
            HashSet<BasicBlock> active = new HashSet<BasicBlock>();
            HashSet<BasicBlock> visited = new HashSet<BasicBlock>();
            bool Visit(BasicBlock block)
            {
                if (!active.Add(block)) return false;
                if (!visited.Add(block))
                {
                    active.Remove(block);
                    return true;
                }
                reachable.Add(block);
                (BehavioralTerminatorKind Kind, BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value) plan = plans[block];
                if (plan.Kind == BehavioralTerminatorKind.Branch && plan.TrueTarget is { } branchTarget && !Visit(branchTarget))
                    return false;
                if (plan.Kind == BehavioralTerminatorKind.ConditionalBranch &&
                    (plan.TrueTarget is not { } trueTarget || !Visit(trueTarget) ||
                     plan.FalseTarget is not { } falseTarget || !Visit(falseTarget)))
                    return false;
                active.Remove(block);
                return true;
            }
            if (!Visit(firstBlock) || reachable.Count != sourceBlocks.Length)
                return Refuse("Pure branch-return CFG must be fully reachable and acyclic.");
            return BuildPureAssignmentCfg(compilation, method, cancellationToken);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException exception) { return Refuse(exception.Message); }
        catch (ControlFlowRefusalException exception) { return Refuse(exception.Message); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return BehavioralControlFlowIrResult.Refuse("BIRCFG0002", "Unexpected CFG lowering failure was rejected."); }
    }

    /// <summary>
    /// Lowers one bounded nested conditional with three assignment leaves and a
    /// return-live local merge. This remains an internal diagnostic profile.
    /// </summary>
    public BehavioralControlFlowIrResult BuildNestedAssignmentJoin(Compilation compilation, IMethodSymbol method,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        BehavioralControlFlowIrResult Refuse(string reason) =>
            BehavioralControlFlowIrResult.Refuse("BIRCFG0001", reason);
        if (maxInstructions is < 1 or > 4096 || maxParameters is < 0 or > 64 ||
            method.IsStatic is false || method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.Parameters.Length > maxParameters ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is not { } returnType ||
            method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Method signature is outside the nested assignment-join diagnostic profile.");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax methodSyntax ||
                !SymbolEqualityComparer.Default.Equals(
                    compilation.GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(methodSyntax, cancellationToken), method))
                return Refuse("Declaration does not resolve to the exact supplied method symbol.");
            SemanticModel semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
            if (semanticModel.GetOperation(methodSyntax, cancellationToken) is not IMethodBodyOperation body)
                return Refuse("Roslyn did not provide the exact method-body operation.");
            ControlFlowGraph cfg = ControlFlowGraph.Create(body, cancellationToken);
            if (cfg.Blocks.Length != 8 || cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) != 1 ||
                cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) != 1)
                return Refuse("Roslyn CFG is outside the exact three-leaf nested assignment-join profile.");

            BasicBlock entry = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
            BasicBlock exit = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
            BasicBlock[] sourceBlocks = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block)
                .OrderBy(block => block.Ordinal).ToArray();
            if (sourceBlocks.Length != 6 || cfg.Blocks.Any(block => block.Kind is not BasicBlockKind.Entry and not BasicBlockKind.Exit and not BasicBlockKind.Block) ||
                entry.Operations.Length != 0 || entry.BranchValue is not null ||
                entry.ConditionKind != ControlFlowConditionKind.None || entry.ConditionalSuccessor is not null ||
                entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                entry.FallThroughSuccessor.Destination is not { Kind: BasicBlockKind.Block } first ||
                exit.Operations.Length != 0 || exit.BranchValue is not null ||
                exit.FallThroughSuccessor is not null || exit.ConditionalSuccessor is not null)
                return Refuse("Roslyn entry/exit or source-block topology is outside the bounded profile.");

            bool IsConditional(BasicBlock block) => block.BranchValue is not null &&
                block.ConditionKind is (ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse) &&
                block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                block.ConditionalSuccessor.Destination is { Kind: BasicBlockKind.Block } &&
                block.FallThroughSuccessor.Destination is { Kind: BasicBlockKind.Block };
            bool IsReturn(BasicBlock block) => block.Operations.Length == 0 && block.BranchValue is not null &&
                block.ConditionKind == ControlFlowConditionKind.None && block.ConditionalSuccessor is null &&
                block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return &&
                ReferenceEquals(block.FallThroughSuccessor.Destination, exit);
            BasicBlock[] conditions = sourceBlocks.Where(IsConditional).ToArray();
            BasicBlock[] returns = sourceBlocks.Where(IsReturn).ToArray();
            if (conditions.Length != 2 || returns.Length != 1 || !conditions.Contains(first))
                return Refuse("CFG must contain exactly two pure condition blocks and one direct return join.");
            BasicBlock root = first;
            BasicBlock nested = conditions.SingleOrDefault(block => !ReferenceEquals(block, root))!;
            BasicBlock join = returns[0];
            if (nested is null || root == nested || root == join || nested == join ||
                root.Operations.Length != 0 || nested.Operations.Length != 0 ||
                RoslynBehavioralScalarBuilder.ScalarType(root.BranchValue!.Type) is not { IsBoolean: true, Width: 1 } ||
                RoslynBehavioralScalarBuilder.ScalarType(nested.BranchValue!.Type) is not { IsBoolean: true, Width: 1 } ||
                join.Operations.Length != 0 || join.BranchValue is not ILocalReferenceOperation returnedLocal ||
                !SymbolEqualityComparer.Default.Equals(returnedLocal.Local.Type, method.ReturnType) ||
                RoslynBehavioralScalarBuilder.ScalarType(returnedLocal.Local.Type) != returnType)
                return Refuse("Nested predicates and the return join must be pure scalar operations over one returned local.");

            static (BasicBlock True, BasicBlock False) Targets(BasicBlock block)
            {
                BasicBlock fallthrough = block.FallThroughSuccessor!.Destination!;
                BasicBlock conditional = block.ConditionalSuccessor!.Destination!;
                return block.ConditionKind == ControlFlowConditionKind.WhenTrue
                    ? (conditional, fallthrough) : (fallthrough, conditional);
            }
            (BasicBlock True, BasicBlock False) rootTargets = Targets(root);
            BasicBlock[] rootChildren = [rootTargets.True, rootTargets.False];
            if (rootChildren.Distinct().Count() != 2 || rootChildren.Any(child => !sourceBlocks.Contains(child)) ||
                rootChildren.Count(child => ReferenceEquals(child, nested)) != 1)
                return Refuse("The entry condition must select one direct assignment leaf and one nested condition.");
            BasicBlock directLeaf = rootChildren.Single(child => !ReferenceEquals(child, nested));
            (BasicBlock True, BasicBlock False) nestedTargets = Targets(nested);
            BasicBlock[] leaves = [directLeaf, nestedTargets.True, nestedTargets.False];
            if (leaves.Distinct().Count() != 3 || leaves.Any(leaf => !sourceBlocks.Contains(leaf) ||
                leaf == root || leaf == nested || leaf == join))
                return Refuse("Nested condition must lead to two distinct assignment leaves.");

            ILocalSymbol? mergedLocal = null;
            Dictionary<BasicBlock, ISimpleAssignmentOperation> assignments = new Dictionary<BasicBlock, ISimpleAssignmentOperation>();
            foreach (BasicBlock leaf in leaves)
            {
                if (leaf.Kind != BasicBlockKind.Block || leaf.Operations.Length != 1 || leaf.BranchValue is not null ||
                    leaf.ConditionKind != ControlFlowConditionKind.None || leaf.ConditionalSuccessor is not null ||
                    leaf.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                    !ReferenceEquals(leaf.FallThroughSuccessor.Destination, join) ||
                    leaf.Operations[0] is not IExpressionStatementOperation
                        { Operation: ISimpleAssignmentOperation { IsRef: false } assignment } ||
                    assignment.Target is not ILocalReferenceOperation target ||
                    !SymbolEqualityComparer.Default.Equals(target.Type, assignment.Value.Type) ||
                    RoslynBehavioralScalarBuilder.ScalarType(target.Local.Type) is null ||
                    !SymbolEqualityComparer.Default.Equals(target.Local.Type, method.ReturnType))
                    return Refuse("Every path must end in one exact-type pure assignment to the returned scalar local.");
                mergedLocal ??= target.Local;
                if (!SymbolEqualityComparer.Default.Equals(mergedLocal, target.Local))
                    return Refuse("All three leaves must assign the same exact local before the common return.");
                assignments.Add(leaf, assignment);
            }
            if (!SymbolEqualityComparer.Default.Equals(returnedLocal.Local, mergedLocal))
                return Refuse("The common return must use the exact local assigned on all three paths.");

            Dictionary<BasicBlock, HashSet<BasicBlock>> expectedPredecessors = sourceBlocks.ToDictionary(block => block, _ => new HashSet<BasicBlock>());
            expectedPredecessors[root].Add(entry);
            expectedPredecessors[nested].Add(root);
            foreach (BasicBlock leaf in leaves)
                expectedPredecessors[leaf].Add(ReferenceEquals(leaf, directLeaf) ? root : nested);
            foreach (BasicBlock leaf in leaves) expectedPredecessors[join].Add(leaf);
            foreach (BasicBlock block in sourceBlocks)
            {
                BasicBlock[] actual = block.Predecessors.Select(predecessor => predecessor.Source)
                    .Where(source => source is not null).Cast<BasicBlock>().ToArray();
                if (actual.Length != block.Predecessors.Length || actual.Distinct().Count() != actual.Length ||
                    !actual.ToHashSet().SetEquals(expectedPredecessors[block]))
                    return Refuse("Roslyn CFG predecessor sets do not match the exact nested three-leaf join.");
            }
            if (exit.Predecessors.Length != 1 || !ReferenceEquals(exit.Predecessors[0].Source, join))
                return Refuse("The common join must be the sole return edge to Roslyn Exit.");

            HashSet<BasicBlock> reachable = new HashSet<BasicBlock>();
            HashSet<BasicBlock> active = new HashSet<BasicBlock>();
            bool Visit(BasicBlock block)
            {
                if (!active.Add(block)) return false;
                if (!reachable.Add(block)) { active.Remove(block); return true; }
                IEnumerable<BasicBlock> successors = block == root ? [rootTargets.True, rootTargets.False] :
                    block == nested ? [nestedTargets.True, nestedTargets.False] :
                    leaves.Contains(block) ? [join] : [];
                foreach (BasicBlock successor in successors)
                    if (!Visit(successor)) return false;
                active.Remove(block);
                return true;
            }
            if (!Visit(root) || reachable.Count != sourceBlocks.Length)
                return Refuse("Nested assignment-join CFG must be fully reachable and acyclic.");

            return BuildPureAssignmentCfg(compilation, method, cancellationToken);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException exception) { return Refuse(exception.Message); }
        catch (ControlFlowRefusalException exception) { return Refuse(exception.Message); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return BehavioralControlFlowIrResult.Refuse("BIRCFG0002", "Unexpected CFG lowering failure was rejected."); }
    }

    public BehavioralControlFlowIrResult Build(Compilation compilation, IMethodSymbol method,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        BehavioralControlFlowIrResult Refuse(string reason) =>
            BehavioralControlFlowIrResult.Refuse("BIRCFG0001", reason);
        if (maxInstructions is < 1 or > 4096 || maxParameters is < 0 or > 64 ||
            method.IsStatic is false || method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.Parameters.Length > maxParameters ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is not { } returnType ||
            method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Method signature is outside the bounded scalar CFG experiment.");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax methodSyntax ||
                !SymbolEqualityComparer.Default.Equals(
                    compilation.GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(methodSyntax, cancellationToken), method))
                return Refuse("Declaration does not resolve to the exact supplied method symbol.");
            SemanticModel semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
            if (semanticModel.GetOperation(methodSyntax, cancellationToken) is not IMethodBodyOperation body)
                return Refuse("Roslyn did not provide the exact method-body operation.");
            ControlFlowGraph cfg = ControlFlowGraph.Create(body, cancellationToken);
            if (cfg.Blocks.Length != 6 || cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) != 1 ||
                cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) != 1)
                return Refuse("Roslyn CFG is outside the single-condition, two-arm, one-join profile.");

            BasicBlock entry = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
            BasicBlock exit = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
            string semanticText = declaration.SyntaxTree.GetText(cancellationToken).ToString();
            string semanticTextSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(semanticText)));
            if (entry.Operations.Length != 0 || entry.BranchValue is not null ||
                entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                entry.FallThroughSuccessor.Destination is not { } conditionBlock || ReferenceEquals(conditionBlock, exit) ||
                conditionBlock.Kind != BasicBlockKind.Block || conditionBlock.Operations.Length != 0 ||
                conditionBlock.BranchValue is not { } condition ||
                conditionBlock.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                conditionBlock.ConditionalSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                conditionBlock.FallThroughSuccessor.Destination is not { } fallthrough ||
                conditionBlock.ConditionalSuccessor.Destination is not { } conditional ||
                conditionBlock.ConditionKind is not ControlFlowConditionKind.WhenTrue and not ControlFlowConditionKind.WhenFalse)
                return Refuse("Roslyn condition block does not match the bounded conditional branch profile.");

            BasicBlock trueBlock = conditionBlock.ConditionKind == ControlFlowConditionKind.WhenTrue ? conditional : fallthrough;
            BasicBlock falseBlock = conditionBlock.ConditionKind == ControlFlowConditionKind.WhenTrue ? fallthrough : conditional;
            if (trueBlock == falseBlock || trueBlock == entry || falseBlock == entry ||
                trueBlock == conditionBlock || falseBlock == conditionBlock ||
                trueBlock == exit || falseBlock == exit || trueBlock.Kind != BasicBlockKind.Block ||
                falseBlock.Kind != BasicBlockKind.Block || trueBlock.Operations.Length is < 1 or > 16 ||
                falseBlock.Operations.Length is < 1 or > 16 ||
                trueBlock.BranchValue is not null || falseBlock.BranchValue is not null ||
                trueBlock.ConditionalSuccessor is not null || falseBlock.ConditionalSuccessor is not null ||
                trueBlock.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                falseBlock.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                trueBlock.FallThroughSuccessor.Destination is not { } trueJoin ||
                falseBlock.FallThroughSuccessor.Destination is not { } falseJoin ||
                !ReferenceEquals(trueJoin, falseJoin))
                return Refuse("True/false CFG arms must each have one to sixteen operations and a direct edge to the join.");
            BasicBlock join = trueBlock.FallThroughSuccessor.Destination!;
            if (join == entry || join == conditionBlock || join == trueBlock || join == falseBlock ||
                join == exit || join.Kind != BasicBlockKind.Block)
                return Refuse("The common arm successor must be a distinct ordinary join block.");

            if (join.Operations.Length != 0 || join.BranchValue is not { } returnOperation ||
                join.ConditionalSuccessor is not null ||
                join.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
                !ReferenceEquals(join.FallThroughSuccessor.Destination, exit) || exit.BranchValue is not null ||
                exit.FallThroughSuccessor is not null || exit.ConditionalSuccessor is not null)
                return Refuse("Join must return a pure scalar expression and flow directly to exit.");

            ISimpleAssignmentOperation[] ReadAssignments(BasicBlock block)
            {
                List<ISimpleAssignmentOperation> result = new List<ISimpleAssignmentOperation>();
                foreach (IOperation operation in block.Operations)
                {
                    if (operation is not IExpressionStatementOperation
                        { Operation: ISimpleAssignmentOperation { IsRef: false } assignment } ||
                        assignment.Target is not ILocalReferenceOperation target ||
                        !SymbolEqualityComparer.Default.Equals(target.Type, assignment.Value.Type) ||
                        RoslynBehavioralScalarBuilder.ScalarType(target.Local.Type) is null)
                        throw new ControlFlowRefusalException("Each arm operation must be an exact-type pure scalar local assignment.");
                    result.Add(assignment);
                }
                return result.ToArray();
            }

            ISimpleAssignmentOperation[] trueAssignments = ReadAssignments(trueBlock);
            ISimpleAssignmentOperation[] falseAssignments = ReadAssignments(falseBlock);
            HashSet<ILocalSymbol> referencedLocals = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
            Stack<IOperation> pending = new Stack<IOperation>();
            pending.Push(returnOperation);
            while (pending.TryPop(out IOperation? operation))
            {
                if (operation is ILocalReferenceOperation localReference) referencedLocals.Add(localReference.Local);
                foreach (IOperation child in operation.ChildOperations) pending.Push(child);
            }
            ILocalSymbol[] mergedLocals = referencedLocals
                .OrderBy(local => local.DeclaringSyntaxReferences.FirstOrDefault()?.Span.Start ?? int.MaxValue).ToArray();
            if (mergedLocals.Length is < 1 or > 8 ||
                mergedLocals.Any(local => RoslynBehavioralScalarBuilder.ScalarType(local.Type) is null))
                return Refuse("Join return must reference one to eight exact-type scalar locals.");
            if (mergedLocals.Length == 1 &&
                (returnOperation is not ILocalReferenceOperation returnedLocal ||
                 !SymbolEqualityComparer.Default.Equals(mergedLocals[0], returnedLocal.Local) ||
                 !SymbolEqualityComparer.Default.Equals(mergedLocals[0].Type, method.ReturnType) ||
                 RoslynBehavioralScalarBuilder.ScalarType(mergedLocals[0].Type) != returnType))
                return Refuse("The one-local compatibility form must directly return its exact merged local.");

            // Confirm Roslyn's predecessor set, rather than deriving a merge from syntax arm order.
            int[] joinPredecessors = join.Predecessors.Where(predecessor => predecessor.Source is not null)
                .Select(predecessor => predecessor.Source.Ordinal).Order().ToArray();
            if (!joinPredecessors.SequenceEqual(new[] { trueBlock.Ordinal, falseBlock.Ordinal }.Order()))
                return Refuse("Join predecessor edges are not exactly the two validated arm blocks.");

            static HashSet<ILocalSymbol> AssignedLocals(IEnumerable<ISimpleAssignmentOperation> assignments)
            {
                HashSet<ILocalSymbol> assigned = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
                foreach (ISimpleAssignmentOperation assignment in assignments)
                    assigned.Add(((ILocalReferenceOperation)assignment.Target).Local);
                return assigned;
            }

            HashSet<ILocalSymbol> trueAssignedLocals = AssignedLocals(trueAssignments);
            HashSet<ILocalSymbol> falseAssignedLocals = AssignedLocals(falseAssignments);
            if (mergedLocals.Any(local => !trueAssignedLocals.Contains(local) || !falseAssignedLocals.Contains(local)))
                return Refuse("Every return local must be definitely assigned on both arm exits.");

            // Keep the fixed-diamond signature, topology, assignment, and merge-arity guards above;
            // share typed CFG construction only after this legacy profile has accepted the shape.
            BehavioralControlFlowIrResult shared = BuildPureAssignmentCfg(compilation, method, cancellationToken);
            if (!shared.Accepted)
            {
                if (shared.RefusalCode == "BIRCFG0001" &&
                    shared.RefusalReason == "A join requires every predecessor to carry the same definitely-assigned local set.")
                    return Refuse("Every return local must be definitely assigned on both arm exits.");
                return shared;
            }
            if (shared.Function is not { } sharedFunction || sharedFunction.Blocks.Count != 4)
                return Refuse("Shared CFG result did not preserve the fixed-diamond block profile.");

            BehavioralBasicBlock sharedEntry = sharedFunction.Blocks.SingleOrDefault(block =>
                block.Id == sharedFunction.EntryBlock)!;
            if (sharedEntry?.Terminator is not { Kind: BehavioralTerminatorKind.ConditionalBranch,
                    TrueTarget: { } sharedTrueId, FalseTarget: { } sharedFalseId } || sharedTrueId == sharedFalseId)
                return Refuse("Shared CFG result did not preserve one conditional fixed-diamond entry.");
            BehavioralBasicBlock sharedTrue = sharedFunction.Blocks.SingleOrDefault(block => block.Id == sharedTrueId)!;
            BehavioralBasicBlock sharedFalse = sharedFunction.Blocks.SingleOrDefault(block => block.Id == sharedFalseId)!;
            if (sharedTrue?.Terminator is not { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } trueJoinId } ||
                sharedFalse?.Terminator is not { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } falseJoinId } ||
                trueJoinId != falseJoinId || sharedFunction.Blocks.All(block => block.Id != trueJoinId))
                return Refuse("Shared CFG result did not preserve a single common fixed-diamond join.");

            BehavioralBasicBlock sharedJoin = sharedFunction.Blocks.Single(block => block.Id == trueJoinId);
            string returnValue = sharedJoin.Terminator.ReturnValue!;
            HashSet<string> liveValues = new HashSet<string>(StringComparer.Ordinal) { returnValue };
            foreach (BehavioralInstruction instruction in sharedJoin.Instructions.Reverse())
                if (liveValues.Contains(instruction.Result))
                    foreach (string operand in instruction.Operands) liveValues.Add(operand);
            BehavioralBlockArgument[] liveSharedArguments = sharedFunction.BlockArguments
                .Where(argument => liveValues.Contains(argument.Id)).ToArray();
            if (liveSharedArguments.Length > mergedLocals.Length)
                return Refuse("Shared CFG result did not preserve the fixed-diamond live-merge profile.");

            Dictionary<string, string> compatibilityIds = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [sharedEntry.Id] = "entry",
                [sharedTrue.Id] = "true",
                [sharedFalse.Id] = "false",
                [trueJoinId] = "join"
            };
            string? RenameTarget(string? blockId) => blockId is null ? null : compatibilityIds[blockId];
            BehavioralBasicBlock[] compatibilityBlocks = sharedFunction.Blocks.Select(block => block with
            {
                Id = compatibilityIds[block.Id],
                Terminator = block.Terminator with
                {
                    TrueTarget = RenameTarget(block.Terminator.TrueTarget),
                    FalseTarget = RenameTarget(block.Terminator.FalseTarget)
                }
            }).ToArray();
            BehavioralBlockArgument[] compatibilityArguments = liveSharedArguments.Select(argument =>
                argument with
                {
                    BlockId = compatibilityIds[argument.BlockId],
                    IncomingByPredecessor = argument.IncomingByPredecessor.ToDictionary(
                        pair => compatibilityIds[pair.Key], pair => pair.Value, StringComparer.Ordinal)
                }).ToArray();
            BehavioralScalarControlFlowFunction compatibilityFunction = sharedFunction with
            {
                EntryBlock = "entry",
                Blocks = compatibilityBlocks,
                BlockArguments = compatibilityArguments
            };
            if (!new BehavioralScalarIrValidator(maxInstructions).Validate(compatibilityFunction, out string? compatibilityError))
                return Refuse(compatibilityError ?? "Shared CFG result failed fixed-diamond compatibility validation.");
            return new(compatibilityFunction, null, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException exception) { return Refuse(exception.Message); }
        catch (ControlFlowRefusalException exception) { return Refuse(exception.Message); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return BehavioralControlFlowIrResult.Refuse("BIRCFG0002", "Unexpected CFG lowering failure was rejected."); }
    }

    /// <summary>
    /// Diagnostic-only lowering for a bounded, finite Roslyn CFG. Unlike <see cref="Build"/>,
    /// this path does not prescribe a single diamond topology: it projects each ordinary CFG
    /// block, propagates current local values in topological order, and creates a typed block
    /// argument only when multiple predecessor states carry different values for a local.
    /// </summary>
    public BehavioralControlFlowIrResult BuildPureAssignmentCfg(Compilation compilation, IMethodSymbol method,
        CancellationToken cancellationToken = default)
    {
        BehavioralFunctionBoundaryBuildResult built = BuildPureAssignmentCfgCore(compilation, method,
            allowMultiResult: false, cancellationToken);
        if (!built.Accepted)
            return BehavioralControlFlowIrResult.Refuse(built.RefusalCode ?? "BIRCFG0001",
                built.RefusalReason ?? "Shared CFG lowering refused the function.");

        BehavioralFunctionBoundary boundary = built.Boundary!;
        if (boundary.Results.Count != 1)
            return BehavioralControlFlowIrResult.Refuse("BIRCFG0001",
                "Scalar CFG adapter requires exactly one result.");
        BehavioralBasicBlock[] blocks = boundary.Body.Blocks.Select(block =>
        {
            string? returnValue = block.TerminatorKind == BehavioralTerminatorKind.Return
                ? block.ReturnValues.SingleOrDefault() : null;
            return new BehavioralBasicBlock(block.Id, block.Instructions,
                new BehavioralTerminator(block.TerminatorKind, block.Condition, block.TrueTarget,
                    block.FalseTarget, returnValue));
        }).ToArray();
        if (blocks.Any(block => block.Terminator.Kind == BehavioralTerminatorKind.Return &&
                string.IsNullOrWhiteSpace(block.Terminator.ReturnValue)))
            return BehavioralControlFlowIrResult.Refuse("BIRCFG0001",
                "Scalar CFG adapter requires one value at each return site.");
        BehavioralScalarControlFlowFunction function = new BehavioralScalarControlFlowFunction(boundary.ExactSymbol,
            boundary.SemanticTextSha256, boundary.Body.EntryBlock,
            boundary.Parameters.Select(parameter => parameter.Type).ToArray(), blocks,
            boundary.Body.BlockArguments, boundary.Results[0].Type);
        if (!new BehavioralScalarIrValidator(maxInstructions).Validate(function, out string? validationError))
            return BehavioralControlFlowIrResult.Refuse("BIRCFG0001",
                validationError ?? "Generic bounded CFG validator refused the graph.");
        return new(function, null, null);
    }

    /// <summary>
    /// Diagnostic-only multi-result CFG lowering through the same topology, state-join, and
    /// instruction-lowering path as the scalar CFG API. The result is a common function boundary;
    /// this does not establish a production multi-result source contract.
    /// </summary>
    public BehavioralFunctionBoundaryBuildResult BuildPureMultiResultAssignmentCfg(Compilation compilation,
        IMethodSymbol method, CancellationToken cancellationToken = default) =>
        BuildPureAssignmentCfgCore(compilation, method, allowMultiResult: true, cancellationToken);

    internal BehavioralFunctionBoundaryBuildResult BuildPureAssignmentCfgCore(Compilation compilation,
        IMethodSymbol method, bool allowMultiResult, CancellationToken cancellationToken,
        ControlFlowGraph? ownedGraph = null,
        IReadOnlyDictionary<IMethodSymbol, IOperation>? ownedExpressions = null)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        BehavioralFunctionBoundaryBuildResult Refuse(string reason) =>
            BehavioralFunctionBoundaryBuildResult.Refuse("BIRCFG0001", reason);
        CfgReturnProfile returnProfile = CfgReturnProfile.Create(method, allowMultiResult);
        // Even calls returning an argument can expand a branching call tree without emitting instructions.
        int remainingExpansions = maxInstructions;
        void ChargeExpansion()
        {
            if (--remainingExpansions < 0)
                throw new BehavioralExpressionRefusalException("Owned helper expansion exceeded the function budget.");
        }
        if (maxInstructions is < 1 or > 4096 || maxParameters is < 0 or > 64 ||
            method.IsStatic is false || method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.Parameters.Length > maxParameters ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            !returnProfile.IsSignatureSupported ||
            method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Method signature is outside the bounded pure assignment CFG experiment.");

        bool IsSupportedReturnValue(IOperation operation) =>
            returnProfile.TryGetValues(operation, out _, out _);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax methodSyntax)
                return Refuse("Declaration does not resolve to the exact supplied method symbol.");
            SemanticModel symbolSemanticModel;
            try { symbolSemanticModel = compilation.GetSemanticModel(declaration.SyntaxTree); }
            catch (ArgumentException) when (allowMultiResult)
            { return Refuse("Declaration does not resolve to the exact supplied method symbol."); }
            if (!SymbolEqualityComparer.Default.Equals(
                    symbolSemanticModel.GetDeclaredSymbol(methodSyntax, cancellationToken), method))
                return Refuse("Declaration does not resolve to the exact supplied method symbol.");
            SemanticModel semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
            if (semanticModel.GetOperation(methodSyntax, cancellationToken) is not IMethodBodyOperation body)
                return Refuse("Roslyn did not provide the exact method-body operation.");
            if (ownedGraph is not null && (ownedGraph.OriginalOperation.SemanticModel?.Compilation != compilation ||
                ownedGraph.OriginalOperation.Syntax.SyntaxTree != declaration.SyntaxTree ||
                ownedGraph.OriginalOperation.Syntax.Span != declaration.Span))
                return Refuse("CFG ownership differs from the selected method.");
            ControlFlowGraph cfg = ownedGraph ?? ControlFlowGraph.Create(body, cancellationToken);
            if (cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) != 1 ||
                cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) != 1 ||
                cfg.Blocks.Any(block => block.Kind is not BasicBlockKind.Entry and not BasicBlockKind.Exit and not BasicBlockKind.Block))
                return Refuse("Roslyn CFG must contain only one entry, one exit, and ordinary blocks.");

            BasicBlock entry = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
            BasicBlock exit = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
            BasicBlock[] sourceBlocks = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block)
                .OrderBy(block => block.Ordinal).ToArray();
            if (sourceBlocks.Length is < 1 or > 64 || entry.Operations.Length != 0 || entry.BranchValue is not null ||
                entry.ConditionKind != ControlFlowConditionKind.None || entry.ConditionalSuccessor is not null ||
                entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                entry.FallThroughSuccessor.Destination is not { Kind: BasicBlockKind.Block } firstBlock ||
                exit.Operations.Length != 0 || exit.BranchValue is not null || exit.FallThroughSuccessor is not null ||
                exit.ConditionalSuccessor is not null)
                return Refuse("Roslyn entry/exit topology or 64-block budget is outside the bounded profile.");

            HashSet<BasicBlock> sourceSet = sourceBlocks.ToHashSet();
            if (!sourceSet.Contains(firstBlock))
                return Refuse("Roslyn entry must lead to an ordinary source block.");
            Dictionary<BasicBlock, (BehavioralTerminatorKind Kind, BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value)> plans = new Dictionary<BasicBlock, (BehavioralTerminatorKind Kind,
                BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value)>();
            Dictionary<BasicBlock, HashSet<BasicBlock>> expectedPredecessors = sourceBlocks.ToDictionary(block => block, _ => new HashSet<BasicBlock>());
            HashSet<BasicBlock> expectedExitPredecessors = new HashSet<BasicBlock>();
            int edgeCount = 0;
            foreach (BasicBlock block in sourceBlocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (block.BranchValue is not null &&
                    block.ConditionKind is ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse &&
                    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                    block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                    block.FallThroughSuccessor.Destination is { Kind: BasicBlockKind.Block } fallthrough &&
                    block.ConditionalSuccessor.Destination is { Kind: BasicBlockKind.Block } conditional &&
                    !ReferenceEquals(fallthrough, conditional) && sourceSet.Contains(fallthrough) && sourceSet.Contains(conditional) &&
                    RoslynBehavioralScalarBuilder.ScalarType(block.BranchValue.Type) is { IsBoolean: true, Width: 1 })
                {
                    BasicBlock trueTarget = block.ConditionKind == ControlFlowConditionKind.WhenTrue ? conditional : fallthrough;
                    BasicBlock falseTarget = block.ConditionKind == ControlFlowConditionKind.WhenTrue ? fallthrough : conditional;
                    plans.Add(block, (BehavioralTerminatorKind.ConditionalBranch, trueTarget, falseTarget, block.BranchValue));
                    expectedPredecessors[trueTarget].Add(block);
                    expectedPredecessors[falseTarget].Add(block);
                    edgeCount += 2;
                }
                else if (block.BranchValue is not null && block.ConditionKind == ControlFlowConditionKind.None &&
                    block.ConditionalSuccessor is null && block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return &&
                    ReferenceEquals(block.FallThroughSuccessor.Destination, exit) &&
                    IsSupportedReturnValue(block.BranchValue))
                {
                    plans.Add(block, (BehavioralTerminatorKind.Return, null, null, block.BranchValue));
                    expectedExitPredecessors.Add(block);
                    edgeCount++;
                }
                else if (block.BranchValue is null && block.ConditionKind == ControlFlowConditionKind.None &&
                    block.ConditionalSuccessor is null && block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
                    block.FallThroughSuccessor.Destination is { Kind: BasicBlockKind.Block } destination && sourceSet.Contains(destination))
                {
                    plans.Add(block, (BehavioralTerminatorKind.Branch, destination, null, null));
                    expectedPredecessors[destination].Add(block);
                    edgeCount++;
                }
                else
                    return Refuse(allowMultiResult
                        ? "CFG contains a loop, exception/unsupported edge, effectful branch, or unsupported tuple return."
                        : "CFG contains a loop, exception/unsupported edge, effectful branch, or non-scalar return.");
            }
            if (edgeCount > 128 || expectedExitPredecessors.Count == 0)
                return Refuse(allowMultiResult
                    ? "CFG exceeds 128 edges or has no direct multi-result return."
                    : "CFG exceeds 128 edges or has no direct scalar return.");
            if (expectedPredecessors[firstBlock].Count != 0)
                return Refuse("The first ordinary block may only be reached from Roslyn Entry.");

            foreach (BasicBlock block in sourceBlocks)
            {
                BasicBlock[] actual = block.Predecessors.Select(predecessor => predecessor.Source)
                    .Where(source => source is not null && !ReferenceEquals(source, entry)).Cast<BasicBlock>()
                    .OrderBy(source => source.Ordinal).ToArray();
                BasicBlock[] expected = expectedPredecessors[block].OrderBy(source => source.Ordinal).ToArray();
                int entryEdges = block.Predecessors.Count(predecessor => ReferenceEquals(predecessor.Source, entry));
                if (block.Predecessors.Any(predecessor => predecessor.Source is null) || actual.Length != expected.Length ||
                    actual.Distinct().Count() != actual.Length || !actual.SequenceEqual(expected) ||
                    entryEdges != (ReferenceEquals(block, firstBlock) ? 1 : 0))
                    return Refuse("Roslyn predecessor sets do not exactly match the supported CFG edges.");
            }
            if (exit.Predecessors.Any(predecessor => predecessor.Source is null) ||
                !exit.Predecessors.Select(predecessor => predecessor.Source).Cast<BasicBlock>()
                    .OrderBy(block => block.Ordinal).SequenceEqual(expectedExitPredecessors.OrderBy(block => block.Ordinal)))
                return Refuse(allowMultiResult
                    ? "Roslyn exit predecessors do not exactly match direct multi-result return blocks."
                    : "Roslyn exit predecessors do not exactly match direct scalar return blocks.");

            // Prove the source CFG is a reachable DAG before constructing SSA values.
            Dictionary<BasicBlock, int> pendingPredecessors = sourceBlocks.ToDictionary(block => block, block => expectedPredecessors[block].Count);
            SortedSet<BasicBlock> ready = new SortedSet<BasicBlock>(Comparer<BasicBlock>.Create((left, right) =>
            {
                return left.Ordinal.CompareTo(right.Ordinal);
            }));
            pendingPredecessors[firstBlock] = 0;
            foreach (BasicBlock block in sourceBlocks)
                if (pendingPredecessors[block] == 0) ready.Add(block);
            List<BasicBlock> topological = new List<BasicBlock>(sourceBlocks.Length);
            while (ready.Count != 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BasicBlock block = ready.Min!;
                ready.Remove(block);
                topological.Add(block);
                (BehavioralTerminatorKind Kind, BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value) plan = plans[block];
                IEnumerable<BasicBlock> targets = plan.Kind switch
                {
                    BehavioralTerminatorKind.Branch => [plan.TrueTarget!],
                    BehavioralTerminatorKind.ConditionalBranch => [plan.TrueTarget!, plan.FalseTarget!],
                    _ => []
                };
                foreach (BasicBlock target in targets)
                    if (--pendingPredecessors[target] == 0) ready.Add(target);
            }
            if (topological.Count != sourceBlocks.Length || topological[0] != firstBlock)
                return Refuse("CFG must be fully reachable and acyclic; backedges are outside this profile.");
            HashSet<BasicBlock> canReachReturn = new HashSet<BasicBlock>(expectedExitPredecessors);
            foreach (BasicBlock block in topological.AsEnumerable().Reverse())
                if (plans[block].Kind != BehavioralTerminatorKind.Return &&
                    (plans[block].TrueTarget is { } firstTarget && canReachReturn.Contains(firstTarget) ||
                     plans[block].FalseTarget is { } secondTarget && canReachReturn.Contains(secondTarget)))
                    canReachReturn.Add(block);
            if (canReachReturn.Count != sourceBlocks.Length)
                return Refuse("Every reachable CFG block must lead to a direct return.");

            Dictionary<BasicBlock, string> ids = sourceBlocks.ToDictionary(block => block, block => ReferenceEquals(block, firstBlock)
                ? "entry" : "b" + block.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
            string semanticText = declaration.SyntaxTree.GetText(cancellationToken).ToString();
            string semanticTextSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(semanticText)));
            Dictionary<BasicBlock, List<BehavioralInstruction>> instructionsByBlock = sourceBlocks.ToDictionary(block => block, _ => new List<BehavioralInstruction>());
            List<BehavioralBlockArgument> blockArguments = new List<BehavioralBlockArgument>();
            List<BehavioralInstruction> allInstructions = new List<BehavioralInstruction>();
            Dictionary<IParameterSymbol, string> parameterValues = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            BasicBlock activeSourceBlock = firstBlock;
            int nextIdentity = 0;
            HashSet<string> reservedPorts = method.Parameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            string ValueId(string prefix, int ordinal)
            {
                string id = prefix + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                while (reservedPorts.Contains(id)) id = "_" + id;
                return id;
            }
            BehavioralOrigin Origin(SyntaxNode syntax) => new(syntax.SyntaxTree.FilePath ?? "", syntax.SpanStart, syntax.Span.Length);
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                SyntaxNode syntax, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null)
            {
                if (allInstructions.Count >= maxInstructions)
                    throw new ControlFlowRefusalException("CFG instruction budget exceeded.");
                string id = ValueId("v", nextIdentity++);
                BehavioralInstruction instruction = new BehavioralInstruction(id, opcode, operands, type, constant, Origin(syntax),
                    argumentOrdinal, conversionKind);
                instructionsByBlock[activeSourceBlock].Add(instruction);
                allInstructions.Add(instruction);
                return id;
            }
            string EmitOperation(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null) =>
                Emit(opcode, operands, type, operation.Syntax, constant, argumentOrdinal, conversionKind);
            string EmitRom(string address, BehavioralScalarType type, IOperation operation,
                ImmutableArray<BigInteger> words)
            {
                string value = Emit(BehavioralOpcode.RomRead, [address], type, operation.Syntax);
                BehavioralInstruction instruction = allInstructions[^1] with { RomWords = words };
                allInstructions[^1] = instruction;
                instructionsByBlock[activeSourceBlock][^1] = instruction;
                return value;
            }

            foreach (IParameterSymbol parameter in method.Parameters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not SyntaxNode parameterSyntax ||
                    RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is not { } type)
                    return Refuse("Exact parameter syntax or scalar type is unavailable.");
                parameterValues.Add(parameter, Emit(BehavioralOpcode.Argument, [], type, parameterSyntax,
                    argumentOrdinal: parameter.Ordinal));
            }

            Dictionary<BasicBlock, Dictionary<ILocalSymbol, string>> valuesAtExit = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, string>>();
            Dictionary<BasicBlock, Dictionary<ILocalSymbol, IArrayCreationOperation>> tablesAtExit = [];
            Dictionary<BasicBlock, Dictionary<ILocalSymbol, (string Extent, int MinimumLength)>> boundedArraysAtExit = [];
            Dictionary<BasicBlock, Dictionary<ILocalSymbol, ImmutableArray<string>>> rectangularArraysAtExit = [];
            Dictionary<ILocalSymbol, IVariableDeclaratorOperation> tableDeclarations = new(SymbolEqualityComparer.Default);
            if (!allowMultiResult)
                foreach (var variable in cfg.OriginalOperation.DescendantsAndSelf().OfType<IVariableDeclaratorOperation>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (variable.Symbol.Type is IArrayTypeSymbol &&
                        (tableDeclarations.Count >= 16 || !tableDeclarations.TryAdd(variable.Symbol, variable)))
                        return Refuse("Expected at most 16 distinct local table declarations.");
                }
            Dictionary<BasicBlock, Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>> capturesAtExit = new Dictionary<BasicBlock,
                Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>>();
            Dictionary<BasicBlock, Dictionary<CaptureId, ImmediateStaticDelegate.CapturedReceiver>> delegateReceiversAtExit = [];
            Dictionary<BasicBlock, BehavioralTerminator> terminatorsByBlock = new Dictionary<BasicBlock, BehavioralTerminator>();
            Dictionary<BasicBlock, string[]> returnValuesByBlock = new Dictionary<BasicBlock, string[]>();
            foreach (BasicBlock block in topological)
            {
                cancellationToken.ThrowIfCancellationRequested();
                activeSourceBlock = block;
                Dictionary<ILocalSymbol, string> current = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
                Dictionary<CaptureId, (string Value, BehavioralScalarType Type)> currentCaptures = new Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>();
                BasicBlock[] predecessors = expectedPredecessors[block].OrderBy(source => source.Ordinal).ToArray();
                if (!ReferenceEquals(block, firstBlock))
                {
                    if (predecessors.Length == 0)
                        return Refuse("A reachable non-entry block unexpectedly has no predecessor.");
                    if (predecessors.Length == 1)
                    {
                        foreach (KeyValuePair<ILocalSymbol, string> pair in valuesAtExit[predecessors[0]]) current.Add(pair.Key, pair.Value);
                        foreach (KeyValuePair<CaptureId, (string Value, BehavioralScalarType Type)> pair in capturesAtExit[predecessors[0]]) currentCaptures.Add(pair.Key, pair.Value);
                    }
                    else
                    {
                        Dictionary<ILocalSymbol, string> firstValues = valuesAtExit[predecessors[0]];
                        // Branch-local declarations need not escape the branch. A later read
                        // must resolve in this intersection or expression lowering refuses it.
                        ILocalSymbol[] locals = firstValues.Keys.Where(local =>
                            predecessors.All(p => valuesAtExit[p].ContainsKey(local)))
                            .OrderBy(local => local.Name, StringComparer.Ordinal)
                            .ThenBy(local => local.Locations.FirstOrDefault()?.SourceSpan.Start).ToArray();
                        foreach (ILocalSymbol local in locals)
                        {
                            string[] incomingValues = predecessors.Select(predecessor => valuesAtExit[predecessor][local]).ToArray();
                            if (incomingValues.All(value => StringComparer.Ordinal.Equals(value, incomingValues[0])))
                            {
                                current.Add(local, incomingValues[0]);
                                continue;
                            }
                            if (RoslynBehavioralScalarBuilder.ScalarType(local.Type) is not { } type ||
                                !SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, method))
                                return Refuse("A merged local must be an exact method-owned scalar value.");
                            string id = ValueId("merge", blockArguments.Count);
                            Dictionary<string, string> incoming = new Dictionary<string, string>(StringComparer.Ordinal);
                            for (int index = 0; index < predecessors.Length; index++)
                                incoming.Add(ids[predecessors[index]], incomingValues[index]);
                            BehavioralBlockArgument argument = new BehavioralBlockArgument(id, ids[block], type, incoming);
                            blockArguments.Add(argument);
                            if (blockArguments.Count > maxInstructions)
                                return Refuse("CFG block-argument budget exceeded.");
                            current.Add(local, id);
                        }

                        // Flow-capture IDs are Roslyn-owned temporary slots. Join only slots that
                        // have a typed definition on every incoming predecessor; a later reference
                        // to any other slot fails closed in the shared expression lowerer.
                        HashSet<CaptureId> commonCaptureIds = capturesAtExit[predecessors[0]].Keys.ToHashSet();
                        foreach (BasicBlock predecessor in predecessors.Skip(1))
                            commonCaptureIds.IntersectWith(capturesAtExit[predecessor].Keys);
                        foreach (CaptureId captureId in commonCaptureIds.OrderBy(id => id.ToString(), StringComparer.Ordinal))
                        {
                            if (currentCaptures.Count >= 64)
                                return Refuse("CFG flow-capture state exceeds the 64-capture cap.");
                            (string Value, BehavioralScalarType Type)[] incomingCaptures = predecessors
                                .Select(predecessor => capturesAtExit[predecessor][captureId]).ToArray();
                            if (incomingCaptures.Skip(1).Any(value => value.Type != incomingCaptures[0].Type))
                                return Refuse("A flow-capture join must preserve one exact scalar type across every predecessor.");
                            if (incomingCaptures.All(value => StringComparer.Ordinal.Equals(value.Value, incomingCaptures[0].Value)))
                            {
                                currentCaptures.Add(captureId, incomingCaptures[0]);
                                continue;
                            }
                            string id = ValueId("merge", blockArguments.Count);
                            Dictionary<string, string> incoming = new Dictionary<string, string>(StringComparer.Ordinal);
                            for (int index = 0; index < predecessors.Length; index++)
                                incoming.Add(ids[predecessors[index]], incomingCaptures[index].Value);
                            blockArguments.Add(new BehavioralBlockArgument(id, ids[block],
                                incomingCaptures[0].Type, incoming));
                            if (blockArguments.Count > maxInstructions)
                                return Refuse("CFG block-argument budget exceeded.");
                            currentCaptures.Add(captureId, (id, incomingCaptures[0].Type));
                        }
                    }
                }

                // A table has no scalar phi. A binding survives only when the
                // identical declaration reaches every incoming edge.
                Dictionary<ILocalSymbol, IArrayCreationOperation> tables = new(SymbolEqualityComparer.Default);
                if (predecessors.Length != 0)
                    foreach (var pair in tablesAtExit[predecessors[0]])
                        if (predecessors.All(p => tablesAtExit[p].TryGetValue(pair.Key, out var other) &&
                            ReferenceEquals(other, pair.Value)))
                            tables.Add(pair.Key, pair.Value);
                // A captured extent can be reused only when the same SSA definition
                // reaches the join through every predecessor.
                Dictionary<ILocalSymbol, (string Extent, int MinimumLength)> boundedArrays = new(SymbolEqualityComparer.Default);
                if (predecessors.Length != 0)
                    foreach (var pair in boundedArraysAtExit[predecessors[0]])
                        if (predecessors.All(p => boundedArraysAtExit[p].TryGetValue(pair.Key, out var other) &&
                            other == pair.Value))
                            boundedArrays.Add(pair.Key, pair.Value);
                Dictionary<ILocalSymbol, ImmutableArray<string>> rectangularArrays = new(SymbolEqualityComparer.Default);
                if (predecessors.Length != 0)
                    foreach (var pair in rectangularArraysAtExit[predecessors[0]])
                        if (predecessors.All(p => rectangularArraysAtExit[p].TryGetValue(pair.Key, out var other) &&
                            other == pair.Value))
                            rectangularArrays.Add(pair.Key, pair.Value);
                // A captured method group has no runtime value or phi. Keep
                // only the very same definition along every incoming edge.
                Dictionary<CaptureId, ImmediateStaticDelegate.CapturedReceiver> delegateReceivers = [];
                if (predecessors.Length != 0)
                    foreach (var pair in delegateReceiversAtExit[predecessors[0]])
                        if (predecessors.All(p => delegateReceiversAtExit[p].TryGetValue(pair.Key, out var other) &&
                            ReferenceEquals(other, pair.Value)))
                            delegateReceivers.Add(pair.Key, pair.Value);
                if (delegateReceivers.Count + currentCaptures.Count > 64 ||
                    delegateReceivers.Keys.Any(currentCaptures.ContainsKey))
                    return Refuse("CFG flow-capture join must preserve distinct receiver and scalar definitions within the 64-capture cap.");
                var lowerer = new BehavioralScalarExpressionLowerer(EmitOperation,
                    current, parameterValues, cancellationToken,
                    currentCaptures, ownedExpressions, chargeExpansion: ChargeExpansion, emitRom: EmitRom,
                    constantTables: tables, boundedZeroArrays: boundedArrays, sourceModel: semanticModel,
                    boundedRectangularArrays: rectangularArrays, delegateReceivers: delegateReceivers);
                string Lower(IOperation operation) => lowerer.Lower(operation);
                bool HasIncomingRangeProof(IOperation update, ImmutableArray<IOperation> operations, int updatePosition)
                {
                    IOperation? targetOperation = update switch
                    {
                        ICompoundAssignmentOperation compound => compound.Target,
                        IIncrementOrDecrementOperation increment => increment.Target,
                        _ => null
                    };
                    if (predecessors is not [var first, var second] ||
                        SingleAssignment(first) is not { } left ||
                        SingleAssignment(second) is not { } right ||
                        targetOperation is not ILocalReferenceOperation target ||
                        !current.ContainsKey(target.Local))
                        return false;
                    // The single assignment in each predecessor supplies the
                    // value used above to assemble the local's SSA inputs.
                    return RoslynScalarOperationFacts.IsSafeCheckedLocalArithmeticAtMerge(
                        update, left, right, operations, updatePosition);

                    static ISimpleAssignmentOperation? SingleAssignment(BasicBlock predecessor) =>
                        predecessor is { BranchValue: null, ConditionalSuccessor: null, Operations: [var operation] }
                            ? (operation as IExpressionStatementOperation)?.Operation as ISimpleAssignmentOperation
                                ?? operation as ISimpleAssignmentOperation
                            : null;
                }
                for (int position = 0; position < block.Operations.Length; position++)
                {
                    IOperation operation = block.Operations[position];
                    cancellationToken.ThrowIfCancellationRequested();
                    if (operation is IFlowCaptureOperation flowCapture)
                    {
                        if (!allowMultiResult && flowCapture.Value.Type?.TypeKind == TypeKind.Delegate)
                        {
                            if (delegateReceivers.Count + currentCaptures.Count >= 64 ||
                                currentCaptures.ContainsKey(flowCapture.Id) ||
                                !ImmediateStaticDelegate.TryCaptureReceiver(flowCapture.Value, semanticModel, cancellationToken, out var receiver) ||
                                !delegateReceivers.TryAdd(flowCapture.Id, receiver))
                                return Refuse("A captured delegate must be the exact receiver of one immediate static invocation.");
                            continue;
                        }
                        if (delegateReceivers.ContainsKey(flowCapture.Id))
                            return Refuse("A scalar capture cannot overwrite an immediate delegate receiver.");
                        if (flowCapture.Value.Type is null ||
                            RoslynBehavioralScalarBuilder.ScalarType(flowCapture.Value.Type) is not { } captureType)
                            return Refuse("Flow-capture definition must have one exact built-in scalar type.");
                        if (flowCapture.Type is { } captureOperationType &&
                            (RoslynBehavioralScalarBuilder.ScalarType(captureOperationType) is not { } operationType ||
                             operationType != captureType))
                            return Refuse("Flow-capture operation type must match its exact scalar value type.");
                        if (!currentCaptures.ContainsKey(flowCapture.Id) &&
                            currentCaptures.Count + delegateReceivers.Count >= 64)
                            return Refuse("CFG flow-capture state exceeds the 64-capture cap.");
                        currentCaptures[flowCapture.Id] = (Lower(flowCapture.Value), captureType);
                        continue;
                    }
                    if (operation is IVariableDeclarationGroupOperation declarationGroup)
                    {
                        foreach (IVariableDeclaratorOperation declarator in declarationGroup.Declarations.SelectMany(declaration => declaration.Declarators))
                        {
                            ILocalSymbol local = declarator.Symbol;
                            if (local.RefKind != RefKind.None)
                                return Refuse("By-reference local declarations and assignment targets are unsupported.");
                            if (!SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, method) || local.IsConst ||
                                RoslynBehavioralScalarBuilder.ScalarType(local.Type) is null)
                                return Refuse("Only method-owned scalar local declarations are supported.");
                            if (declarator.Initializer is { } initializer)
                            {
                                if (initializer.Value.Type is null || !SymbolEqualityComparer.Default.Equals(initializer.Value.Type, local.Type))
                                    return Refuse("Local initializer must have the exact declared scalar type.");
                                current[local] = Lower(initializer.Value);
                            }
                        }
                        continue;
                    }
                    IIncrementOrDecrementOperation? increment = operation switch
                    {
                        IExpressionStatementOperation { Operation: IIncrementOrDecrementOperation value } => value,
                        _ => null
                    };
                    if (increment is not null)
                    {
                        bool checkedRangeProof = increment.IsChecked &&
                            (RoslynScalarOperationFacts.IsSafeCheckedLocalArithmetic(
                                increment, block.Operations, position) ||
                             HasIncomingRangeProof(increment, block.Operations, position));
                        lowerer.LowerLocalIncrement(increment, checkedRangeProof);
                        continue;
                    }
                    ICompoundAssignmentOperation? compoundAssignment = operation switch
                    {
                        IExpressionStatementOperation { Operation: ICompoundAssignmentOperation value } => value,
                        ICompoundAssignmentOperation value => value,
                        _ => null
                    };
                    if (compoundAssignment is not null)
                    {
                        bool checkedRangeProof = RoslynScalarOperationFacts.IsSafeCheckedLocalArithmetic(
                            compoundAssignment, block.Operations, position) ||
                            HasIncomingRangeProof(compoundAssignment, block.Operations, position);
                        if (BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(compoundAssignment))
                        {
                            lowerer.LowerLocalUnsignedPowerOfTwoCompoundDivision(compoundAssignment);
                            continue;
                        }
                        if (BehavioralScalarExpressionLowerer.SupportsSignedPowerOfTwoCompoundDivision(compoundAssignment, checkedRangeProof))
                        {
                            lowerer.LowerLocalSignedPowerOfTwoCompoundDivision(compoundAssignment, checkedRangeProof);
                            continue;
                        }
                        if (BehavioralScalarExpressionLowerer.SupportsCompoundShift(compoundAssignment, checkedRangeProof))
                        {
                            lowerer.LowerLocalShift(compoundAssignment, checkedRangeProof);
                            continue;
                        }
                        if (BehavioralScalarExpressionLowerer.SupportsSafeConstantCompoundDivisionOrRemainder(compoundAssignment))
                        {
                            lowerer.LowerLocalSafeConstantCompoundDivisionOrRemainder(compoundAssignment);
                            continue;
                        }
                        if (BehavioralScalarExpressionLowerer.SupportsSafeCheckedCompoundArithmeticIdentity(compoundAssignment))
                        {
                            lowerer.LowerLocalSafeCheckedCompoundArithmeticIdentity(compoundAssignment);
                            continue;
                        }
                        if (BehavioralScalarExpressionLowerer.SupportsSafeCheckedConstantCompoundDivisionOrRemainder(compoundAssignment))
                        {
                            lowerer.LowerLocalSafeCheckedConstantCompoundDivisionOrRemainder(compoundAssignment);
                            continue;
                        }
                        if (BehavioralScalarExpressionLowerer.SupportsNarrowCompoundAssignment(compoundAssignment, checkedRangeProof))
                        {
                            lowerer.LowerLocalNarrowCompoundAssignment(compoundAssignment, checkedRangeProof);
                            continue;
                        }
                        bool isArithmetic = compoundAssignment.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract;
                        bool isMultiply = compoundAssignment.OperatorKind == BinaryOperatorKind.Multiply;
                        bool isBitwise = compoundAssignment.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr;
                        if ((!isArithmetic && !isMultiply && !isBitwise) || compoundAssignment.OperatorMethod is not null)
                            return Refuse("Only built-in unchecked addition and subtraction compound assignments are supported.");
                        bool safeCheckedBitwise = isBitwise &&
                            RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(compoundAssignment);
                        if (isBitwise && compoundAssignment.IsChecked && !safeCheckedBitwise)
                            return Refuse("Checked bitwise compound assignment requires an exact built-in integral operation.");
                        if (compoundAssignment.IsChecked && !checkedRangeProof && !safeCheckedBitwise)
                            return Refuse("Checked local update requires all incoming values and intermediate results to fit storage.");
                        if (compoundAssignment.Target is not ILocalReferenceOperation compoundTarget)
                            return Refuse("Compound arithmetic target must be an exact method-owned scalar local.");
                        if (compoundTarget.Local.RefKind != RefKind.None)
                            return Refuse("By-reference local declarations and assignment targets are unsupported.");
                        if (compoundAssignment.Target.Type is null || compoundAssignment.Value.Type is null ||
                            compoundAssignment.Type is null ||
                            !SymbolEqualityComparer.Default.Equals(compoundTarget.Type, compoundAssignment.Type) ||
                            !SymbolEqualityComparer.Default.Equals(compoundTarget.Local.Type, compoundAssignment.Type) ||
                            !SymbolEqualityComparer.Default.Equals(compoundAssignment.Value.Type, compoundAssignment.Type) ||
                            (isMultiply && !compoundAssignment.IsChecked && !SymbolEqualityComparer.Default.Equals(
                                semanticModel.GetTypeInfo(compoundAssignment.Value.Syntax, cancellationToken).Type,
                                compoundAssignment.Target.Type)) ||
                            !compoundAssignment.InConversion.IsIdentity || !compoundAssignment.OutConversion.IsIdentity ||
                            compoundTarget.Local.IsConst ||
                            !SymbolEqualityComparer.Default.Equals(compoundTarget.Local.ContainingSymbol, method))
                        {
                            string compoundName = compoundAssignment.OperatorKind switch
                            {
                                BinaryOperatorKind.Add => "Compound addition",
                                BinaryOperatorKind.Subtract => "Compound subtraction",
                                BinaryOperatorKind.Multiply => "Compound multiplication",
                                BinaryOperatorKind.And => "Compound bitwise AND",
                                BinaryOperatorKind.Or => "Compound bitwise OR",
                                _ => "Compound bitwise XOR"
                            };
                            return Refuse($"{compoundName} requires an exact local scalar type and identity input/output conversions.");
                        }
                        if (RoslynBehavioralScalarBuilder.ScalarType(compoundTarget.Local.Type) is not { } compoundType || compoundType.IsBoolean)
                        {
                            string typeName = compoundAssignment.OperatorKind switch
                            {
                                BinaryOperatorKind.Add => "Compound addition",
                                BinaryOperatorKind.Subtract => "Compound subtraction",
                                BinaryOperatorKind.Multiply => "Compound multiplication",
                                BinaryOperatorKind.And => "Compound bitwise AND",
                                BinaryOperatorKind.Or => "Compound bitwise OR",
                                _ => "Compound bitwise XOR"
                            };
                            return Refuse($"{typeName} requires a non-boolean scalar type.");
                        }
                        if (isMultiply && compoundTarget.Local.Type.SpecialType is not (
                                SpecialType.System_Int32 or SpecialType.System_UInt32 or
                                SpecialType.System_Int64 or SpecialType.System_UInt64))
                            return Refuse("Compound multiplication requires an exact int32, uint32, int64, or uint64 local.");
                        if (!current.TryGetValue(compoundTarget.Local, out string? priorValue))
                            return Refuse("Compound assignment local must be definitely assigned before use.");
                        string rightValue = Lower(compoundAssignment.Value);
                        if (!BehavioralScalarOperationRules.TryGetBinaryOpcode(compoundAssignment.OperatorKind, out BehavioralOpcode opcode) ||
                            !BehavioralScalarOperationRules.HasValidSignature(opcode, [compoundType, compoundType], compoundType))
                            return Refuse("Compound assignment lacks a typed scalar operation.");
                        current[compoundTarget.Local] = EmitOperation(opcode,
                            [priorValue, rightValue], compoundType, compoundAssignment);
                        continue;
                    }
                    ISimpleAssignmentOperation? assignment = operation switch
                    {
                        IExpressionStatementOperation { Operation: ISimpleAssignmentOperation value } => value,
                        ISimpleAssignmentOperation value => value,
                        _ => null
                    };
                    if (assignment is { IsRef: false, Target: ILocalReferenceOperation
                        { IsDeclaration: true, Type: IArrayTypeSymbol } tableTarget })
                    {
                        if (!tableDeclarations.TryGetValue(tableTarget.Local, out var declarationSite) ||
                            OwnedConstantLookup.Unwrap(assignment.Value) is not IArrayCreationOperation allocated)
                            return Refuse("Expected an exact source array at its CFG declaration.");
                        bool SameAllocation(IArrayCreationOperation source) =>
                            allocated.Syntax.SyntaxTree == source.Syntax.SyntaxTree &&
                            allocated.Syntax.Span == source.Syntax.Span &&
                            SymbolEqualityComparer.Default.Equals(allocated.Type, source.Type);

                        if (OwnedConstantLookup.TryLocalBoundedZeroArray(declarationSite, method, cancellationToken,
                            out var zeroArray, out int minimumLength))
                        {
                            if (!SameAllocation(zeroArray) || allocated.DimensionSizes is not [var extent] ||
                                boundedArrays.ContainsKey(tableTarget.Local))
                                return Refuse("Bounded array declaration differs from the admitted source allocation.");
                            boundedArrays.Add(tableTarget.Local, (Lower(extent), minimumLength));
                        }
                        else if (OwnedConstantLookup.TryLocalBoundedRectangularArray(declarationSite, method,
                            cancellationToken, out var rectangularArray))
                        {
                            if (!SameAllocation(rectangularArray) ||
                                allocated.DimensionSizes.Length != rectangularArray.DimensionSizes.Length ||
                                rectangularArrays.ContainsKey(tableTarget.Local))
                                return Refuse("Rectangular array declaration differs from the admitted source allocation.");
                            rectangularArrays.Add(tableTarget.Local, lowerer.LowerRectangularExtents(allocated.DimensionSizes));
                        }
                        else if (!OwnedConstantLookup.TryLocalTable(declarationSite, method, cancellationToken, out var sourceTable) ||
                            !SameAllocation(sourceTable) || !tables.TryAdd(tableTarget.Local, sourceTable))
                            return Refuse("Expected one exact immutable source table at its CFG declaration.");
                        continue;
                    }
                    if (assignment?.Target is ILocalReferenceOperation simpleTarget &&
                        simpleTarget.Local.RefKind != RefKind.None)
                        return Refuse("By-reference local declarations and assignment targets are unsupported.");
                    if (assignment is { IsRef: false } && assignment.Target is ILocalReferenceOperation target &&
                        target.Local.RefKind == RefKind.None &&
                        SymbolEqualityComparer.Default.Equals(target.Type, assignment.Value.Type) &&
                        SymbolEqualityComparer.Default.Equals(target.Local.Type, assignment.Value.Type) &&
                        !target.Local.IsConst &&
                        SymbolEqualityComparer.Default.Equals(target.Local.ContainingSymbol, method) &&
                        RoslynBehavioralScalarBuilder.ScalarType(target.Local.Type) is not null)
                    {
                        current[target.Local] = Lower(assignment.Value);
                        continue;
                    }
                    return Refuse(allowMultiResult
                        ? "CFG statements must be pure scalar local declarations or exact local assignments; observed " +
                            operation.Kind + "/" + operation.GetType().Name + " at " + operation.Syntax + "."
                        : "CFG statements must be pure scalar local declarations or exact local assignments.");
                }
                (BehavioralTerminatorKind Kind, BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value) plan = plans[block];
                string? condition = plan.Kind == BehavioralTerminatorKind.ConditionalBranch ? Lower(plan.Value!) : null;
                string[] returnValues = [];
                if (plan.Kind == BehavioralTerminatorKind.Return)
                {
                    if (allowMultiResult)
                    {
                        if (!returnProfile.TryGetValues(plan.Value!, out IOperation[] values,
                                out CfgReturnValueFailure failure))
                            return Refuse(CfgReturnProfile.RefusalReason(failure));
                        returnValues = values.Select(Lower).ToArray();
                    }
                    else if (plan.Value is IIncrementOrDecrementOperation { IsChecked: true } returnedUpdate)
                    {
                        var operations = block.Operations.Add(returnedUpdate);
                        int position = operations.Length - 1;
                        if (!RoslynScalarOperationFacts.IsSafeCheckedLocalArithmetic(returnedUpdate, operations, position) &&
                            !HasIncomingRangeProof(returnedUpdate, operations, position))
                            return Refuse("Returned checked increment or decrement requires a proven local range.");
                        returnValues = [lowerer.LowerCheckedReturnIncrement(returnedUpdate)];
                    }
                    else
                        returnValues = [Lower(plan.Value!)];
                    returnValuesByBlock.Add(block, returnValues);
                }
                string? returnValue = !allowMultiResult && returnValues.Length == 1 ? returnValues[0] : null;
                terminatorsByBlock.Add(block, plan.Kind switch
                {
                    BehavioralTerminatorKind.ConditionalBranch => new(BehavioralTerminatorKind.ConditionalBranch,
                        condition, ids[plan.TrueTarget!], ids[plan.FalseTarget!], null),
                    BehavioralTerminatorKind.Branch => new(BehavioralTerminatorKind.Branch, null,
                        ids[plan.TrueTarget!], null, null),
                    _ => new(BehavioralTerminatorKind.Return, null, null, null, returnValue)
                });
                if (current.Count > 64)
                    return Refuse("CFG live-local state exceeds the 64-local cap.");
                if (currentCaptures.Count > 64)
                    return Refuse("CFG flow-capture state exceeds the 64-capture cap.");
                valuesAtExit.Add(block, current);
                tablesAtExit.Add(block, tables);
                boundedArraysAtExit.Add(block, boundedArrays);
                rectangularArraysAtExit.Add(block, rectangularArrays);
                capturesAtExit.Add(block, currentCaptures);
                delegateReceiversAtExit.Add(block, delegateReceivers);
            }

            BehavioralFunctionBodyBlock[] bodyBlocks = topological.Select(block =>
            {
                BehavioralTerminator terminator = terminatorsByBlock[block];
                return new BehavioralFunctionBodyBlock(ids[block], instructionsByBlock[block],
                    terminator.Kind, terminator.Condition, terminator.TrueTarget, terminator.FalseTarget,
                    returnValuesByBlock.TryGetValue(block, out string[]? returnValues) ? returnValues : []);
            }).ToArray();
            BehavioralFunctionResultSelector[] selectors = bodyBlocks.Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return)
                .SelectMany(block => block.ReturnValues.Select((value, ordinal) =>
                    new BehavioralFunctionResultSelector(ordinal, bodyBlocks.Length == 1 ? null : block.Id, value))).ToArray();
            BehavioralFunctionBoundary boundary = new BehavioralFunctionBoundary(
                method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticTextSha256,
                method.Parameters.Select((parameter, ordinal) => new BehavioralFunctionParameter(ordinal,
                    RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!)).ToArray(),
                returnProfile.Results, selectors,
                new BehavioralFunctionBody("entry", bodyBlocks, blockArguments,
                    BehavioralFunctionEffectStatus.ProvenPure));
            return new(boundary, null, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException exception) { return Refuse(exception.Message); }
        catch (ControlFlowRefusalException exception) { return Refuse(exception.Message); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return BehavioralFunctionBoundaryBuildResult.Refuse("BIRCFG0002", "Unexpected generic CFG lowering failure was rejected."); }
    }

    private enum CfgReturnValueFailure { None, Unsupported, TupleShape, TupleElementType }

    /// <summary>
    /// Owns the ordered return signature and the matching return-value checks shared by the
    /// scalar and named-tuple CFG profiles. This is a lowering helper, not a second BIR model.
    /// </summary>
    private sealed class CfgReturnProfile
    {
        private readonly bool _allowMultiResult;
        private readonly INamedTypeSymbol? _tupleReturn;
        private readonly BehavioralScalarType? _scalarReturn;

        private CfgReturnProfile(bool allowMultiResult, INamedTypeSymbol? tupleReturn,
            BehavioralScalarType? scalarReturn, BehavioralFunctionResult[] results)
        {
            _allowMultiResult = allowMultiResult;
            _tupleReturn = tupleReturn;
            _scalarReturn = scalarReturn;
            Results = results;
        }

        public BehavioralFunctionResult[] Results { get; }
        public bool IsSignatureSupported => !_allowMultiResult
            ? _scalarReturn is not null
            : _tupleReturn is not null && _tupleReturn.TupleElements.Length is >= 2 and <= 16 &&
              !_tupleReturn.TupleElements.Any(element => string.IsNullOrWhiteSpace(element.Name) ||
                  RoslynBehavioralScalarBuilder.ScalarType(element.Type) is null) &&
              _tupleReturn.TupleElements.Select(element => element.Name).Distinct(StringComparer.Ordinal).Count() ==
              _tupleReturn.TupleElements.Length;

        public static CfgReturnProfile Create(IMethodSymbol method, bool allowMultiResult)
        {
            INamedTypeSymbol? tupleReturn = allowMultiResult ? method.ReturnType as INamedTypeSymbol : null;
            tupleReturn = tupleReturn is { IsTupleType: true } ? tupleReturn : null;
            BehavioralScalarType? scalarReturn = RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType);
            BehavioralFunctionResult[] results = allowMultiResult && tupleReturn is not null
                ? tupleReturn.TupleElements.Select((element, ordinal) => new BehavioralFunctionResult(ordinal,
                    element.Name, RoslynBehavioralScalarBuilder.ScalarType(element.Type)!)).ToArray()
                : scalarReturn is not null ? [new BehavioralFunctionResult(0, "return", scalarReturn)] : [];
            return new(allowMultiResult, tupleReturn, scalarReturn, results);
        }

        public bool TryGetValues(IOperation operation, out IOperation[] values,
            out CfgReturnValueFailure failure)
        {
            while (operation is IConversionOperation { Conversion.IsIdentity: true, OperatorMethod: null } identity)
                operation = identity.Operand;

            if (!_allowMultiResult)
            {
                values = _scalarReturn is not null &&
                    RoslynBehavioralScalarBuilder.ScalarType(operation.Type) == _scalarReturn ? [operation] : [];
                failure = values.Length == 1 ? CfgReturnValueFailure.None : CfgReturnValueFailure.Unsupported;
                return failure == CfgReturnValueFailure.None;
            }

            if (_tupleReturn is null || operation is not ITupleOperation tupleOperation ||
                tupleOperation.Elements.Length != Results.Length)
            {
                values = [];
                failure = CfgReturnValueFailure.TupleShape;
                return false;
            }
            if (tupleOperation.Elements.Select((element, ordinal) =>
                    RoslynBehavioralScalarBuilder.ScalarType(element.Type) != Results[ordinal].Type).Any(mismatch => mismatch))
            {
                values = [];
                failure = CfgReturnValueFailure.TupleElementType;
                return false;
            }

            values = tupleOperation.Elements.ToArray();
            failure = CfgReturnValueFailure.None;
            return true;
        }

        public static string RefusalReason(CfgReturnValueFailure failure) => failure switch
        {
            CfgReturnValueFailure.TupleShape =>
                "Tuple return must expose the exact declared ordered scalar results at every return site.",
            CfgReturnValueFailure.TupleElementType =>
                "Tuple return element type differs from its declared result ordinal.",
            _ => "Tuple return must expose the exact declared ordered scalar results at every return site."
        };
    }

    private sealed class ControlFlowRefusalException(string message) : Exception(message);
}
