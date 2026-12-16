using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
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
        bool Refuse(string why) { refusal = why; return false; }
        if (graph is null || method is null || memory is null || report is null ||
            !report.Analysis.Accepted || report.ParameterOrdinal != memory.Ordinal ||
            !SymbolEqualityComparer.Default.Equals(method.Parameters.ElementAtOrDefault(memory.Ordinal), memory))
        { Refuse("Memory SSA report is not bound to the selected memory parameter."); return null; }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode? declaration = method.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax syntax || syntax.Body is null)
            { Refuse("A single ordinary method body is required."); return null; }
            ForStatementSyntax[] loops = syntax.Body.DescendantNodes().OfType<ForStatementSyntax>().ToArray();
            if (loops.Length != 1 || loops[0].DescendantNodes().OfType<ForStatementSyntax>().Any())
            { Refuse("Exactly one non-nested for loop is supported."); return null; }
            ForStatementSyntax loop = loops[0];
            // Bounds and the canonical induction update are verified from bound operations in the CFG.
            if (loop.Declaration?.Variables is not [var induction] || induction.Initializer is null ||
                loop.Incrementors.Count != 1 || loop.Condition is null ||
                induction.Initializer.ToString() != "0" || loop.Incrementors[0].ToString() != induction.Identifier.ValueText + "++")
            { Refuse("Loop must initialize one induction local to zero and increment it once."); return null; }
            if (loop.Condition is not BinaryExpressionSyntax condition ||
                condition.Kind() != Microsoft.CodeAnalysis.CSharp.SyntaxKind.LessThanExpression ||
                condition.Left.ToString() != induction.Identifier.ValueText)
            { Refuse("Loop condition must be induction < bound."); return null; }
            int bound;
            if (int.TryParse(condition.Right.ToString(), out int constant) && constant is > 0 and <= 256)
                bound = constant;
            else if (condition.Right is IdentifierNameSyntax)
            {
                // A byte formal is intrinsically bounded; its full range is the conservative trip bound.
                IParameterSymbol? parameter = method.Parameters.FirstOrDefault(p => p.Name == condition.Right.ToString());
                if (parameter?.Type.SpecialType != SpecialType.System_Byte)
                { Refuse("Loop bound must be a positive constant <=256 or a byte formal."); return null; }
                bound = byte.MaxValue;
            }
            else { Refuse("Loop bound is not statically finite in the supported profile."); return null; }

            BasicBlock[] blocks = graph.Blocks.Where(b => b.Kind == BasicBlockKind.Block).OrderBy(b => b.Ordinal).ToArray();
            if (blocks.Length is < 1 or > 64 || graph.Blocks.Any(b => b.Kind is not (BasicBlockKind.Entry or BasicBlockKind.Exit or BasicBlockKind.Block)))
            { Refuse("CFG exceeds the transaction BIR block limit or contains unsupported regions."); return null; }
            var blockSet = blocks.ToHashSet();
            var backEdges = new List<(BasicBlock Source, BasicBlock Target)>();
            foreach (BasicBlock b in blocks)
            foreach (ControlFlowBranch? edge in new[] { b.FallThroughSuccessor, b.ConditionalSuccessor })
                if (edge?.Destination is { } target && blockSet.Contains(target) && target.Ordinal <= b.Ordinal)
                {
                    if (edge.Semantics != ControlFlowBranchSemantics.Regular)
                    { Refuse("Only regular CFG backedges are supported."); return null; }
                    backEdges.Add((b, target));
                }
            if (backEdges.Count != 1)
            { Refuse("CFG must contain exactly one regular loop backedge."); return null; }
            BasicBlock? conditionBlock = blocks.SingleOrDefault(b => b.BranchValue?.Syntax.Span == loop.Condition.Span);
            if (conditionBlock is null || !backEdges.Any(edge => edge.Source.Ordinal >= conditionBlock.Ordinal &&
                edge.Target.Ordinal <= conditionBlock.Ordinal) ||
                !conditionBlock.Predecessors.Any(edge => backEdges.Any(back =>
                    back.Source.Ordinal == edge.Source.Ordinal && back.Target.Ordinal == conditionBlock.Ordinal)))
            { Refuse("The unique CFG backedge is not controlled by the proven induction condition."); return null; }
            var result = ImmutableArray.CreateBuilder<TransactionBlock>(blocks.Length);
            foreach (BasicBlock b in blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int? targetId(ControlFlowBranch? edge) => edge?.Destination is { } d && blockSet.Contains(d) ? d.Ordinal : null;
                if (new[] { b.FallThroughSuccessor, b.ConditionalSuccessor }.Any(e => e is not null &&
                    e!.Semantics != ControlFlowBranchSemantics.Regular && e.Destination?.Kind != BasicBlockKind.Exit))
                { Refuse("Non-regular jumps are unsupported."); return null; }
                bool isReturn = b.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return ||
                    b.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Return;
                result.Add(new(b.Ordinal, b.Operations.ToImmutableArray(), b.BranchValue,
                    b.ConditionKind == ControlFlowConditionKind.WhenTrue ? targetId(b.ConditionalSuccessor) : targetId(b.FallThroughSuccessor),
                    b.ConditionKind == ControlFlowConditionKind.WhenTrue ? targetId(b.FallThroughSuccessor) : targetId(b.ConditionalSuccessor), isReturn));
            }
            int entry = graph.Blocks.SingleOrDefault(b => b.Kind == BasicBlockKind.Entry)?.FallThroughSuccessor?.Destination?.Ordinal ?? -1;
            if (entry < 0 || !blockSet.Any(b => b.Ordinal == entry))
            { Refuse("CFG entry does not target an executable block."); return null; }
            return new(result.MoveToImmutable(), entry, blocks.Length * 2, bound, report);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        { Refuse(ex.Message); return null; }
    }
}
