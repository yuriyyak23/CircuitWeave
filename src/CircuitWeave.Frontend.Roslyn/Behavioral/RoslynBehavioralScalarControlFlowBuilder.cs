using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Diagnostic-only Roslyn CFG projection for one bounded scalar if/else assignment join.</summary>
internal sealed class RoslynBehavioralScalarControlFlowBuilder(int maxInstructions = 256, int maxParameters = 16)
{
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
                falseBlock.Kind != BasicBlockKind.Block || trueBlock.Operations.Length != 1 || falseBlock.Operations.Length != 1 ||
                trueBlock.BranchValue is not null || falseBlock.BranchValue is not null ||
                trueBlock.ConditionalSuccessor is not null || falseBlock.ConditionalSuccessor is not null ||
                trueBlock.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                falseBlock.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                trueBlock.FallThroughSuccessor.Destination is not { } trueJoin ||
                falseBlock.FallThroughSuccessor.Destination is not { } falseJoin ||
                !ReferenceEquals(trueJoin, falseJoin))
                return Refuse("True/false CFG arms must each have one operation and one direct edge to the join.");
            BasicBlock join = trueBlock.FallThroughSuccessor.Destination!;
            if (join == entry || join == conditionBlock || join == trueBlock || join == falseBlock ||
                join == exit || join.Kind != BasicBlockKind.Block)
                return Refuse("The common arm successor must be a distinct ordinary join block.");

            if (join.Operations.Length != 0 || join.BranchValue is not ILocalReferenceOperation returnedLocal ||
                join.ConditionalSuccessor is not null ||
                join.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
                !ReferenceEquals(join.FallThroughSuccessor.Destination, exit) || exit.BranchValue is not null ||
                exit.FallThroughSuccessor is not null || exit.ConditionalSuccessor is not null)
                return Refuse("Join must directly return the merged scalar local and flow to exit.");

            if (trueBlock.Operations[0] is not IExpressionStatementOperation
                    { Operation: ISimpleAssignmentOperation trueAssignment } ||
                falseBlock.Operations[0] is not IExpressionStatementOperation
                    { Operation: ISimpleAssignmentOperation falseAssignment } ||
                trueAssignment.IsRef || falseAssignment.IsRef ||
                trueAssignment.Target is not ILocalReferenceOperation trueTarget ||
                falseAssignment.Target is not ILocalReferenceOperation falseTarget ||
                !SymbolEqualityComparer.Default.Equals(trueTarget.Local, falseTarget.Local) ||
                !SymbolEqualityComparer.Default.Equals(trueTarget.Local, returnedLocal.Local) ||
                !SymbolEqualityComparer.Default.Equals(trueTarget.Local.Type, method.ReturnType) ||
                RoslynBehavioralScalarBuilder.ScalarType(trueTarget.Local.Type) != returnType ||
                !SymbolEqualityComparer.Default.Equals(trueTarget.Type, trueAssignment.Value.Type) ||
                !SymbolEqualityComparer.Default.Equals(falseTarget.Type, falseAssignment.Value.Type) ||
                !SymbolEqualityComparer.Default.Equals(trueAssignment.Value.Type, falseAssignment.Value.Type))
                return Refuse("Both arms must assign one exact return-typed scalar local which is returned at the join.");

            // Confirm Roslyn's predecessor set, rather than deriving a merge from syntax arm order.
            int[] joinPredecessors = join.Predecessors.Where(predecessor => predecessor.Source is not null)
                .Select(predecessor => predecessor.Source.Ordinal).Order().ToArray();
            if (!joinPredecessors.SequenceEqual(new[] { trueBlock.Ordinal, falseBlock.Ordinal }.Order()))
                return Refuse("Join predecessor edges are not exactly the two validated arm blocks.");

            var entryInstructions = new List<BehavioralInstruction>();
            var trueInstructions = new List<BehavioralInstruction>();
            var falseInstructions = new List<BehavioralInstruction>();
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

            var expressionLowerer = new BehavioralScalarExpressionLowerer(EmitOperation,
                new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default), arguments, cancellationToken);
            string Lower(IOperation operation) => expressionLowerer.Lower(operation);

            activeBlock = entryInstructions;
            string conditionValue = Lower(condition);
            activeBlock = trueInstructions;
            string trueValue = Lower(trueAssignment.Value);
            activeBlock = falseInstructions;
            string falseValue = Lower(falseAssignment.Value);
            if (allInstructions.Count > maxInstructions) return Refuse("CFG instruction budget exceeded.");
            var function = new BehavioralScalarControlFlowFunction(
                method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticTextSha256, "entry",
                method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray(),
                [new("entry", entryInstructions, new(BehavioralTerminatorKind.ConditionalBranch,
                        conditionValue, "true", "false", null)),
                 new("true", trueInstructions, new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
                 new("false", falseInstructions, new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
                 new("join", [], new(BehavioralTerminatorKind.Return, null, null, null, "merge"))],
                [new("merge", "join", returnType,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["true"] = trueValue, ["false"] = falseValue })],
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

    private sealed class ControlFlowRefusalException(string message) : Exception(message);
}
