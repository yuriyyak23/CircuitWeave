using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Diagnostic-only Roslyn CFG projections for bounded pure scalar branches.</summary>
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

            var sourceIds = new Dictionary<BasicBlock, string>();
            foreach (BasicBlock block in sourceBlocks)
                sourceIds.Add(block, ReferenceEquals(block, firstBlock)
                    ? "entry"
                    : "b" + block.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));

            string semanticText = declaration.SyntaxTree.GetText(cancellationToken).ToString();
            string semanticTextSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(semanticText)));
            var plans = new Dictionary<BasicBlock,
                (BehavioralTerminatorKind Kind, BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value)>();
            var expectedPredecessors = sourceBlocks.ToDictionary(block => block, _ => new List<BasicBlock>());
            var returnBlocks = new List<BasicBlock>();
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
            var reachable = new HashSet<BasicBlock>();
            var active = new HashSet<BasicBlock>();
            var visited = new HashSet<BasicBlock>();
            bool Visit(BasicBlock block)
            {
                if (!active.Add(block)) return false;
                if (!visited.Add(block))
                {
                    active.Remove(block);
                    return true;
                }
                reachable.Add(block);
                var plan = plans[block];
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

            var instructionsByBlock = sourceBlocks.ToDictionary(block => block, _ => new List<BehavioralInstruction>());
            var allInstructions = new List<BehavioralInstruction>();
            var arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            List<BehavioralInstruction> activeBlock = instructionsByBlock[firstBlock];
            int nextIdentity = 0;
            BehavioralOrigin Origin(SyntaxNode syntax) => new(declaration.SyntaxTree.FilePath ?? "", syntax.SpanStart, syntax.Span.Length);
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                SyntaxNode syntax, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null)
            {
                if (allInstructions.Count >= maxInstructions)
                    throw new ControlFlowRefusalException("CFG instruction budget exceeded.");
                string id = "v" + nextIdentity++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var instruction = new BehavioralInstruction(id, opcode, operands, type, constant, Origin(syntax),
                    argumentOrdinal, conversionKind);
                activeBlock.Add(instruction);
                allInstructions.Add(instruction);
                return id;
            }
            string EmitOperation(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null) =>
                Emit(opcode, operands, type, operation.Syntax, constant, argumentOrdinal, conversionKind);

            foreach (IParameterSymbol parameter in method.Parameters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not SyntaxNode parameterSyntax ||
                    RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is not { } type)
                    return Refuse("Exact parameter syntax or scalar type is unavailable.");
                string argument = Emit(BehavioralOpcode.Argument, [], type, parameterSyntax, argumentOrdinal: parameter.Ordinal);
                arguments.Add(parameter, argument);
            }

            var expressionLowerer = new BehavioralScalarExpressionLowerer(EmitOperation,
                new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default), arguments, cancellationToken);
            string Lower(IOperation operation) => expressionLowerer.Lower(operation);

            var loweredValues = new Dictionary<BasicBlock, string>();
            foreach (BasicBlock block in sourceBlocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                activeBlock = instructionsByBlock[block];
                if (plans[block].Value is { } valueOperation)
                    loweredValues.Add(block, Lower(valueOperation));
            }

            string Id(BasicBlock block) => sourceIds[block];
            var function = new BehavioralScalarControlFlowFunction(
                method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticTextSha256, "entry",
                method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray(),
                sourceBlocks.Select(block =>
                {
                    var plan = plans[block];
                    BehavioralTerminator terminator = plan.Kind switch
                    {
                        BehavioralTerminatorKind.Branch => new(plan.Kind, null, Id(plan.TrueTarget!), null, null),
                        BehavioralTerminatorKind.ConditionalBranch => new(plan.Kind, loweredValues[block],
                            Id(plan.TrueTarget!), Id(plan.FalseTarget!), null),
                        BehavioralTerminatorKind.Return => new(plan.Kind, null, null, null, loweredValues[block]),
                        _ => throw new ControlFlowRefusalException("Unsupported branch-return terminator.")
                    };
                    return new BehavioralBasicBlock(Id(block), instructionsByBlock[block], terminator);
                }).ToArray(),
                [], returnType);
            if (!new BehavioralScalarIrValidator(maxInstructions).Validate(function, out string? validationError))
                return Refuse(validationError ?? "Direct-return CFG BIR validator refused the graph.");
            return new(function, null, null);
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
            var rootTargets = Targets(root);
            BasicBlock[] rootChildren = [rootTargets.True, rootTargets.False];
            if (rootChildren.Distinct().Count() != 2 || rootChildren.Any(child => !sourceBlocks.Contains(child)) ||
                rootChildren.Count(child => ReferenceEquals(child, nested)) != 1)
                return Refuse("The entry condition must select one direct assignment leaf and one nested condition.");
            BasicBlock directLeaf = rootChildren.Single(child => !ReferenceEquals(child, nested));
            var nestedTargets = Targets(nested);
            BasicBlock[] leaves = [directLeaf, nestedTargets.True, nestedTargets.False];
            if (leaves.Distinct().Count() != 3 || leaves.Any(leaf => !sourceBlocks.Contains(leaf) ||
                leaf == root || leaf == nested || leaf == join))
                return Refuse("Nested condition must lead to two distinct assignment leaves.");

            ILocalSymbol? mergedLocal = null;
            var assignments = new Dictionary<BasicBlock, ISimpleAssignmentOperation>();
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

            var expectedPredecessors = sourceBlocks.ToDictionary(block => block, _ => new HashSet<BasicBlock>());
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

            var reachable = new HashSet<BasicBlock>();
            var active = new HashSet<BasicBlock>();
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

            string semanticText = declaration.SyntaxTree.GetText(cancellationToken).ToString();
            string semanticTextSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(semanticText)));
            var instructionsByBlock = sourceBlocks.ToDictionary(block => block, _ => new List<BehavioralInstruction>());
            var allInstructions = new List<BehavioralInstruction>();
            var arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            List<BehavioralInstruction> activeBlock = instructionsByBlock[root];
            int nextIdentity = 0;
            BehavioralOrigin Origin(SyntaxNode syntax) => new(declaration.SyntaxTree.FilePath ?? "", syntax.SpanStart, syntax.Span.Length);
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                SyntaxNode syntax, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null)
            {
                if (allInstructions.Count >= maxInstructions)
                    throw new ControlFlowRefusalException("CFG instruction budget exceeded.");
                string id = "v" + nextIdentity++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var instruction = new BehavioralInstruction(id, opcode, operands, type, constant, Origin(syntax),
                    argumentOrdinal, conversionKind);
                activeBlock.Add(instruction);
                allInstructions.Add(instruction);
                return id;
            }
            string EmitOperation(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null) =>
                Emit(opcode, operands, type, operation.Syntax, constant, argumentOrdinal, conversionKind);
            foreach (IParameterSymbol parameter in method.Parameters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not SyntaxNode parameterSyntax ||
                    RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is not { } type)
                    return Refuse("Exact parameter syntax or scalar type is unavailable.");
                arguments.Add(parameter, Emit(BehavioralOpcode.Argument, [], type, parameterSyntax,
                    argumentOrdinal: parameter.Ordinal));
            }
            string Lower(IOperation operation) => new BehavioralScalarExpressionLowerer(EmitOperation,
                new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default), arguments, cancellationToken).Lower(operation);
            activeBlock = instructionsByBlock[root];
            string rootCondition = Lower(root.BranchValue!);
            activeBlock = instructionsByBlock[nested];
            string nestedCondition = Lower(nested.BranchValue!);
            var incoming = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (BasicBlock leaf in leaves)
            {
                cancellationToken.ThrowIfCancellationRequested();
                activeBlock = instructionsByBlock[leaf];
                incoming.Add(leaf == directLeaf ? "direct" : leaf == nestedTargets.True ? "nestedTrue" : "nestedFalse",
                    Lower(assignments[leaf].Value));
            }

            string Id(BasicBlock block) => ReferenceEquals(block, root) ? "entry" :
                ReferenceEquals(block, nested) ? "nested" : ReferenceEquals(block, join) ? "join" :
                ReferenceEquals(block, directLeaf) ? "direct" : ReferenceEquals(block, nestedTargets.True) ? "nestedTrue" : "nestedFalse";
            var blockArgument = new BehavioralBlockArgument("merge", "join",
                RoslynBehavioralScalarBuilder.ScalarType(mergedLocal!.Type)!, incoming);
            var function = new BehavioralScalarControlFlowFunction(
                method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticTextSha256, "entry",
                method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray(),
                sourceBlocks.Select(block =>
                {
                    var instructions = instructionsByBlock[block];
                    BehavioralTerminator terminator = ReferenceEquals(block, root)
                        ? new(BehavioralTerminatorKind.ConditionalBranch, rootCondition,
                            Id(rootTargets.True), Id(rootTargets.False), null)
                        : ReferenceEquals(block, nested)
                            ? new(BehavioralTerminatorKind.ConditionalBranch, nestedCondition,
                                Id(nestedTargets.True), Id(nestedTargets.False), null)
                            : ReferenceEquals(block, join)
                                ? new(BehavioralTerminatorKind.Return, null, null, null, "merge")
                                : new(BehavioralTerminatorKind.Branch, null, "join", null, null);
                    return new BehavioralBasicBlock(Id(block), instructions, terminator);
                }).ToArray(), [blockArgument], returnType);
            if (!new BehavioralScalarIrValidator(maxInstructions).Validate(function, out string? validationError))
                return Refuse(validationError ?? "Nested assignment-join BIR validator refused the graph.");
            return new(function, null, null);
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
                var result = new List<ISimpleAssignmentOperation>();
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
            var referencedLocals = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
            var pending = new Stack<IOperation>();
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

            var entryInstructions = new List<BehavioralInstruction>();
            var trueInstructions = new List<BehavioralInstruction>();
            var falseInstructions = new List<BehavioralInstruction>();
            var joinInstructions = new List<BehavioralInstruction>();
            var allInstructions = new List<BehavioralInstruction>();
            var arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            List<BehavioralInstruction> activeBlock = entryInstructions;
            int nextIdentity = 0;
            BehavioralOrigin Origin(SyntaxNode syntax) => new(declaration.SyntaxTree.FilePath ?? "", syntax.SpanStart, syntax.Span.Length);
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                SyntaxNode syntax, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null)
            {
                if (allInstructions.Count >= maxInstructions)
                    throw new ControlFlowRefusalException("CFG instruction budget exceeded.");
                string id = "v" + nextIdentity++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var instruction = new BehavioralInstruction(id, opcode, operands, type, constant, Origin(syntax),
                    argumentOrdinal, conversionKind);
                activeBlock.Add(instruction);
                allInstructions.Add(instruction);
                return id;
            }
            string EmitOperation(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null) =>
                Emit(opcode, operands, type, operation.Syntax, constant, argumentOrdinal, conversionKind);

            // Parameters dominate all blocks. Emit them once in signature order, including unused values.
            foreach (IParameterSymbol parameter in method.Parameters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not SyntaxNode parameterSyntax ||
                    RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is not { } type)
                    return Refuse("Exact parameter syntax or scalar type is unavailable.");
                string argument = Emit(BehavioralOpcode.Argument, [], type, parameterSyntax, argumentOrdinal: parameter.Ordinal);
                arguments.Add(parameter, argument);
            }

            activeBlock = entryInstructions;
            string conditionValue = new BehavioralScalarExpressionLowerer(EmitOperation,
                new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default), arguments, cancellationToken).Lower(condition);
            var trueValues = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            activeBlock = trueInstructions;
            foreach (ISimpleAssignmentOperation assignment in trueAssignments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ILocalSymbol local = ((ILocalReferenceOperation)assignment.Target).Local;
                trueValues[local] = new BehavioralScalarExpressionLowerer(EmitOperation, trueValues, arguments, cancellationToken).Lower(assignment.Value);
            }
            var falseValues = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            activeBlock = falseInstructions;
            foreach (ISimpleAssignmentOperation assignment in falseAssignments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ILocalSymbol local = ((ILocalReferenceOperation)assignment.Target).Local;
                falseValues[local] = new BehavioralScalarExpressionLowerer(EmitOperation, falseValues, arguments, cancellationToken).Lower(assignment.Value);
            }
            if (mergedLocals.Any(local => !trueValues.ContainsKey(local) || !falseValues.ContainsKey(local)))
                return Refuse("Every return local must be definitely assigned on both arm exits.");
            var blockArguments = new List<BehavioralBlockArgument>();
            var joinLocalValues = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            for (int ordinal = 0; ordinal < mergedLocals.Length; ordinal++)
            {
                ILocalSymbol local = mergedLocals[ordinal];
                if (RoslynBehavioralScalarBuilder.ScalarType(local.Type) is not { } type)
                    return Refuse("Merged local type is outside the canonical scalar profile.");
                string id = mergedLocals.Length == 1 ? "merge" :
                    "merge" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                blockArguments.Add(new(id, "join", type,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["true"] = trueValues[local], ["false"] = falseValues[local]
                    }));
                joinLocalValues.Add(local, id);
            }
            activeBlock = joinInstructions;
            var joinExpressionLowerer = new BehavioralScalarExpressionLowerer(EmitOperation,
                joinLocalValues, arguments, cancellationToken);
            string returnValue = joinExpressionLowerer.Lower(returnOperation);
            if (allInstructions.Count > maxInstructions) return Refuse("CFG instruction budget exceeded.");
            var function = new BehavioralScalarControlFlowFunction(
                method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticTextSha256, "entry",
                method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray(),
                [new("entry", entryInstructions, new(BehavioralTerminatorKind.ConditionalBranch,
                        conditionValue, "true", "false", null)),
                 new("true", trueInstructions, new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
                 new("false", falseInstructions, new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
                 new("join", joinInstructions, new(BehavioralTerminatorKind.Return, null, null, null, returnValue))],
                blockArguments,
                returnType);
            if (!new BehavioralScalarIrValidator(maxInstructions).Validate(function, out string? validationError))
                return Refuse(validationError ?? "CFG BIR validator refused the graph.");
            return new(function, null, null);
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
            return Refuse("Method signature is outside the bounded pure assignment CFG experiment.");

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

            var sourceSet = sourceBlocks.ToHashSet();
            if (!sourceSet.Contains(firstBlock))
                return Refuse("Roslyn entry must lead to an ordinary source block.");
            var plans = new Dictionary<BasicBlock, (BehavioralTerminatorKind Kind,
                BasicBlock? TrueTarget, BasicBlock? FalseTarget, IOperation? Value)>();
            var expectedPredecessors = sourceBlocks.ToDictionary(block => block, _ => new HashSet<BasicBlock>());
            var expectedExitPredecessors = new HashSet<BasicBlock>();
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
                    RoslynBehavioralScalarBuilder.ScalarType(block.BranchValue.Type) == returnType)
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
                    return Refuse("CFG contains a loop, exception/unsupported edge, effectful branch, or non-scalar return.");
            }
            if (edgeCount > 128 || expectedExitPredecessors.Count == 0)
                return Refuse("CFG exceeds 128 edges or has no direct scalar return.");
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
                return Refuse("Roslyn exit predecessors do not exactly match direct scalar return blocks.");

            // Prove the source CFG is a reachable DAG before constructing SSA values.
            var pendingPredecessors = sourceBlocks.ToDictionary(block => block, block => expectedPredecessors[block].Count);
            var ready = new SortedSet<BasicBlock>(Comparer<BasicBlock>.Create((left, right) =>
            {
                return left.Ordinal.CompareTo(right.Ordinal);
            }));
            pendingPredecessors[firstBlock] = 0;
            foreach (BasicBlock block in sourceBlocks)
                if (pendingPredecessors[block] == 0) ready.Add(block);
            var topological = new List<BasicBlock>(sourceBlocks.Length);
            while (ready.Count != 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BasicBlock block = ready.Min!;
                ready.Remove(block);
                topological.Add(block);
                var plan = plans[block];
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
            var canReachReturn = new HashSet<BasicBlock>(expectedExitPredecessors);
            foreach (BasicBlock block in topological.AsEnumerable().Reverse())
                if (plans[block].Kind != BehavioralTerminatorKind.Return &&
                    (plans[block].TrueTarget is { } firstTarget && canReachReturn.Contains(firstTarget) ||
                     plans[block].FalseTarget is { } secondTarget && canReachReturn.Contains(secondTarget)))
                    canReachReturn.Add(block);
            if (canReachReturn.Count != sourceBlocks.Length)
                return Refuse("Every reachable CFG block must lead to a direct return.");

            var ids = sourceBlocks.ToDictionary(block => block, block => ReferenceEquals(block, firstBlock)
                ? "entry" : "b" + block.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
            string semanticText = declaration.SyntaxTree.GetText(cancellationToken).ToString();
            string semanticTextSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(semanticText)));
            var instructionsByBlock = sourceBlocks.ToDictionary(block => block, _ => new List<BehavioralInstruction>());
            var blockArguments = new List<BehavioralBlockArgument>();
            var allInstructions = new List<BehavioralInstruction>();
            var parameterValues = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            BasicBlock activeSourceBlock = firstBlock;
            int nextIdentity = 0;
            BehavioralOrigin Origin(SyntaxNode syntax) => new(declaration.SyntaxTree.FilePath ?? "", syntax.SpanStart, syntax.Span.Length);
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                SyntaxNode syntax, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null)
            {
                if (allInstructions.Count >= maxInstructions)
                    throw new ControlFlowRefusalException("CFG instruction budget exceeded.");
                string id = "v" + nextIdentity++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var instruction = new BehavioralInstruction(id, opcode, operands, type, constant, Origin(syntax),
                    argumentOrdinal, conversionKind);
                instructionsByBlock[activeSourceBlock].Add(instruction);
                allInstructions.Add(instruction);
                return id;
            }
            string EmitOperation(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null) =>
                Emit(opcode, operands, type, operation.Syntax, constant, argumentOrdinal, conversionKind);

            foreach (IParameterSymbol parameter in method.Parameters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not SyntaxNode parameterSyntax ||
                    RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is not { } type)
                    return Refuse("Exact parameter syntax or scalar type is unavailable.");
                parameterValues.Add(parameter, Emit(BehavioralOpcode.Argument, [], type, parameterSyntax,
                    argumentOrdinal: parameter.Ordinal));
            }

            var valuesAtExit = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, string>>();
            var terminatorsByBlock = new Dictionary<BasicBlock, BehavioralTerminator>();
            foreach (BasicBlock block in topological)
            {
                cancellationToken.ThrowIfCancellationRequested();
                activeSourceBlock = block;
                var current = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
                BasicBlock[] predecessors = expectedPredecessors[block].OrderBy(source => source.Ordinal).ToArray();
                if (!ReferenceEquals(block, firstBlock))
                {
                    if (predecessors.Length == 0)
                        return Refuse("A reachable non-entry block unexpectedly has no predecessor.");
                    if (predecessors.Length == 1)
                        foreach (var pair in valuesAtExit[predecessors[0]]) current.Add(pair.Key, pair.Value);
                    else
                    {
                        Dictionary<ILocalSymbol, string> firstValues = valuesAtExit[predecessors[0]];
                        ILocalSymbol[] locals = firstValues.Keys.OrderBy(local => local.Name, StringComparer.Ordinal).ToArray();
                        if (predecessors.Skip(1).Any(predecessor =>
                            !valuesAtExit[predecessor].Keys.ToHashSet(SymbolEqualityComparer.Default).SetEquals(locals)))
                            return Refuse("A join requires every predecessor to carry the same definitely-assigned local set.");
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
                            string id = "merge" + blockArguments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            var incoming = new Dictionary<string, string>(StringComparer.Ordinal);
                            for (int index = 0; index < predecessors.Length; index++)
                                incoming.Add(ids[predecessors[index]], incomingValues[index]);
                            var argument = new BehavioralBlockArgument(id, ids[block], type, incoming);
                            blockArguments.Add(argument);
                            if (blockArguments.Count > maxInstructions)
                                return Refuse("CFG block-argument budget exceeded.");
                            current.Add(local, id);
                        }
                    }
                }

                string Lower(IOperation operation) => new BehavioralScalarExpressionLowerer(EmitOperation,
                    current, parameterValues, cancellationToken).Lower(operation);
                foreach (IOperation operation in block.Operations)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (operation is IVariableDeclarationGroupOperation declarationGroup)
                    {
                        foreach (IVariableDeclaratorOperation declarator in declarationGroup.Declarations.SelectMany(declaration => declaration.Declarators))
                        {
                            ILocalSymbol local = declarator.Symbol;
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
                    ISimpleAssignmentOperation? assignment = operation switch
                    {
                        IExpressionStatementOperation { Operation: ISimpleAssignmentOperation value } => value,
                        ISimpleAssignmentOperation value => value,
                        _ => null
                    };
                    if (assignment is { IsRef: false } && assignment.Target is ILocalReferenceOperation target &&
                        SymbolEqualityComparer.Default.Equals(target.Type, assignment.Value.Type) &&
                        SymbolEqualityComparer.Default.Equals(target.Local.Type, assignment.Value.Type) &&
                        !target.Local.IsConst &&
                        SymbolEqualityComparer.Default.Equals(target.Local.ContainingSymbol, method) &&
                        RoslynBehavioralScalarBuilder.ScalarType(target.Local.Type) is not null)
                    {
                        current[target.Local] = Lower(assignment.Value);
                        continue;
                    }
                    return Refuse("CFG statements must be pure scalar local declarations or exact local assignments.");
                }
                var plan = plans[block];
                string? condition = plan.Kind == BehavioralTerminatorKind.ConditionalBranch ? Lower(plan.Value!) : null;
                string? returnValue = plan.Kind == BehavioralTerminatorKind.Return ? Lower(plan.Value!) : null;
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
                valuesAtExit.Add(block, current);
            }

            var function = new BehavioralScalarControlFlowFunction(
                method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticTextSha256, "entry",
                method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray(),
                topological.Select(block =>
                {
                    return new BehavioralBasicBlock(ids[block], instructionsByBlock[block], terminatorsByBlock[block]);
                }).ToArray(), blockArguments, returnType);
            if (!new BehavioralScalarIrValidator(maxInstructions).Validate(function, out string? validationError))
                return Refuse(validationError ?? "Generic bounded CFG validator refused the graph.");
            return new(function, null, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException exception) { return Refuse(exception.Message); }
        catch (ControlFlowRefusalException exception) { return Refuse(exception.Message); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return BehavioralControlFlowIrResult.Refuse("BIRCFG0002", "Unexpected generic CFG lowering failure was rejected."); }
    }

    private sealed class ControlFlowRefusalException(string message) : Exception(message);
}
