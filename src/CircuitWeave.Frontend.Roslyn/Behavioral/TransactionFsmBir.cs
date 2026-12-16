using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed record TransactionBlock(int Ordinal, ImmutableArray<IOperation> Operations,
    IOperation? BranchValue, int? OnTrue, int? OnFalse, bool IsReturn);

internal sealed record TransactionFsmBir(ImmutableArray<TransactionBlock> Blocks, int Entry,
    int MaximumEdges, int IterationBound, SourceMemorySsaReportV1 MemorySsa)
{
    internal static TransactionFsmBir? Build(ControlFlowGraph graph, IMethodSymbol method,
        IParameterSymbol memory, SourceMemorySsaReportV1 report, out string? refusal,
        CancellationToken cancellationToken)
    {
        refusal = null;
        if (graph is null || method is null || memory is null || report is null ||
            !report.Analysis.Accepted || report.ParameterOrdinal != memory.Ordinal ||
            !SymbolEqualityComparer.Default.Equals(method.Parameters.ElementAtOrDefault(memory.Ordinal), memory))
        { refusal = "Memory SSA report is not bound to the selected memory parameter."; return null; }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode? declaration = method.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax syntax || syntax.Body is null)
            { refusal = "A single ordinary method body is required."; return null; }
            ForStatementSyntax[] loops = syntax.Body.DescendantNodes().OfType<ForStatementSyntax>().ToArray();
            if (loops.Length != 1 || syntax.Body.DescendantNodes().Any(node => node is WhileStatementSyntax or
                    DoStatementSyntax or ForEachStatementSyntax or ForEachVariableStatementSyntax))
            { refusal = "Exactly one non-nested for loop is supported."; return null; }
            ForStatementSyntax loop = loops[0];
            if (loop.Declaration?.Variables is not [var induction] || induction.Initializer is null ||
                loop.Incrementors.Count != 1 || loop.Condition is null)
            { refusal = "Loop must declare one induction local, initialize it, and increment it once."; return null; }
            if (loop.Condition is not BinaryExpressionSyntax condition ||
                condition.Kind() != SyntaxKind.LessThanExpression ||
                condition.Left.ToString() != induction.Identifier.ValueText)
            { refusal = "Loop condition must be induction < bound."; return null; }
            int bound;
            if (int.TryParse(condition.Right.ToString(), out int constant) && constant is > 0 and <= 256)
                bound = constant;
            else if (condition.Right is IdentifierNameSyntax)
            {
                // A byte formal is intrinsically bounded; its full range is the conservative trip bound.
                IParameterSymbol? parameter = method.Parameters.FirstOrDefault(p => p.Name == condition.Right.ToString());
                if (parameter?.Type.SpecialType != SpecialType.System_Byte)
                { refusal = "Loop bound must be a positive constant <=256 or a byte formal."; return null; }
                bound = byte.MaxValue;
            }
            else { refusal = "Loop bound is not statically finite in the supported profile."; return null; }

            BasicBlock[] blocks = graph.Blocks.Where(b => b.Kind == BasicBlockKind.Block).OrderBy(b => b.Ordinal).ToArray();
            if (blocks.Length is < 1 or > 64 || graph.Blocks.Any(b => b.Kind is not (BasicBlockKind.Entry or BasicBlockKind.Exit or BasicBlockKind.Block)))
            { refusal = "CFG exceeds the transaction BIR block limit or contains unsupported regions."; return null; }
            var blockSet = blocks.ToHashSet();
            var backEdges = new List<(BasicBlock Source, BasicBlock Target)>();
            foreach (BasicBlock b in blocks)
            foreach (ControlFlowBranch? edge in new[] { b.FallThroughSuccessor, b.ConditionalSuccessor })
                if (edge?.Destination is { } target && blockSet.Contains(target) && target.Ordinal <= b.Ordinal)
                {
                    if (edge.Semantics != ControlFlowBranchSemantics.Regular)
                    { refusal = "Only regular CFG backedges are supported."; return null; }
                    backEdges.Add((b, target));
                }
            if (backEdges.Count != 1)
            { refusal = "CFG must contain exactly one regular loop backedge."; return null; }
            BasicBlock? conditionBlock = blocks.SingleOrDefault(b => b.BranchValue is IBinaryOperation
                { OperatorKind: BinaryOperatorKind.LessThan, OperatorMethod: null,
                    LeftOperand: ILocalReferenceOperation inductionReference } &&
                inductionReference.Local.Name == induction.Identifier.ValueText);
            if (conditionBlock is null || !backEdges.Any(edge => edge.Source.Ordinal >= conditionBlock.Ordinal &&
                edge.Target.Ordinal <= conditionBlock.Ordinal) ||
                !conditionBlock.Predecessors.Any(edge => backEdges.Any(back =>
                    back.Source.Ordinal == edge.Source.Ordinal && back.Target.Ordinal == conditionBlock.Ordinal)))
            { refusal = "The unique CFG backedge is not controlled by the proven induction condition."; return null; }
            ILocalSymbol? inductionSymbol = conditionBlock.BranchValue is IBinaryOperation conditionOperation &&
                conditionOperation.LeftOperand is ILocalReferenceOperation left ? left.Local : null;
            bool validBoundOperation = conditionBlock.BranchValue is IBinaryOperation boundOperation &&
                (boundOperation.RightOperand.ConstantValue is { HasValue: true, Value: int actualConstant } && actualConstant == bound ||
                 boundOperation.RightOperand is IParameterReferenceOperation boundParameter &&
                    boundParameter.Parameter.Type.SpecialType == SpecialType.System_Byte &&
                    boundParameter.Parameter.Name == condition.Right.ToString());
            ControlFlowBranch[] preheaders = conditionBlock.Predecessors.Where(p =>
                p.Source.Kind == BasicBlockKind.Block && !backEdges.Any(back =>
                    back.Source.Ordinal == p.Source.Ordinal && back.Target.Ordinal == conditionBlock.Ordinal)).ToArray();
            if (!validBoundOperation || inductionSymbol is null || inductionSymbol.Type.SpecialType != SpecialType.System_Int32 ||
                preheaders.Length != 1 || !preheaders[0].Source.Operations.SelectMany(Flatten)
                    .OfType<IVariableDeclaratorOperation>().Any(d =>
                        SymbolEqualityComparer.Default.Equals(d.Symbol, inductionSymbol) &&
                        d.Initializer?.Value.ConstantValue is { HasValue: true, Value: 0 }))
            { refusal = "Induction local must be an int initialized to constant zero on its preheader."; return null; }
            static IEnumerable<IOperation> Flatten(IOperation operation)
            { yield return operation; foreach (IOperation child in operation.ChildOperations) foreach (IOperation nested in Flatten(child)) yield return nested; }
            if (blocks.Any(b => b.Operations.SelectMany(Flatten).Any(op =>
                op is ISimpleAssignmentOperation assignment && assignment.Target is ILocalReferenceOperation assigned &&
                    SymbolEqualityComparer.Default.Equals(assigned.Local, inductionSymbol) ||
                op is IIncrementOrDecrementOperation inc && inc.Target is ILocalReferenceOperation incremented &&
                    SymbolEqualityComparer.Default.Equals(incremented.Local, inductionSymbol) &&
                    (inc.Kind != OperationKind.Increment || inc.OperatorMethod is not null || b.Ordinal != backEdges[0].Source.Ordinal))))
            { refusal = "Induction local has an unsupported or additional mutation."; return null; }
            if (!backEdges[0].Source.Operations.SelectMany(Flatten).OfType<IIncrementOrDecrementOperation>().Any(inc =>
                inc.Target is ILocalReferenceOperation local && SymbolEqualityComparer.Default.Equals(local.Local, inductionSymbol) &&
                inc.Kind == OperationKind.Increment && inc.OperatorMethod is null))
            { refusal = "The loop latch must perform the built-in induction increment."; return null; }
            var result = ImmutableArray.CreateBuilder<TransactionBlock>(blocks.Length);
            foreach (BasicBlock b in blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int? targetId(ControlFlowBranch? edge) => edge?.Destination is { } d && blockSet.Contains(d) ? d.Ordinal : null;
                if (new[] { b.FallThroughSuccessor, b.ConditionalSuccessor }.Any(e => e is not null &&
                    e!.Semantics != ControlFlowBranchSemantics.Regular && e.Destination?.Kind != BasicBlockKind.Exit))
                { refusal = "Non-regular jumps are unsupported."; return null; }
                bool isReturn = b.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return ||
                    b.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Return;
                result.Add(new(b.Ordinal, b.Operations.ToImmutableArray(), b.BranchValue,
                    b.ConditionKind == ControlFlowConditionKind.WhenTrue ? targetId(b.ConditionalSuccessor) : targetId(b.FallThroughSuccessor),
                    b.ConditionKind == ControlFlowConditionKind.WhenTrue ? targetId(b.FallThroughSuccessor) : targetId(b.ConditionalSuccessor), isReturn));
            }
            int entry = graph.Blocks.SingleOrDefault(b => b.Kind == BasicBlockKind.Entry)?.FallThroughSuccessor?.Destination?.Ordinal ?? -1;
            if (entry < 0 || !blockSet.Any(b => b.Ordinal == entry))
            { refusal = "CFG entry does not target an executable block."; return null; }
            return new(result.MoveToImmutable(), entry, checked(1 + (bound + 1) * blocks.Length), bound, report);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        { refusal = ex.Message; return null; }
    }
}
