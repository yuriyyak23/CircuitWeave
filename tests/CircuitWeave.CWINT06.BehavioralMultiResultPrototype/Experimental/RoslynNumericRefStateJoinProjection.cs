using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record RoslynNumericRefStateJoinBinding(string ExactSymbol, string SemanticSha256,
    int StateParameterOrdinal, int DeltaParameterOrdinal, int UseDeltaParameterOrdinal, string StateTargetId);

internal sealed record RoslynNumericRefStateJoinProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? SemanticSha256, string? Refusal)
{
    public bool Accepted => Model is not null;
}

/// <summary>Exact-shape, diagnostic Roslyn projection of typed numeric effects across a state/value join.</summary>
internal static class RoslynNumericRefStateJoinProjection
{
    private static readonly BehavioralScalarType U8 = new("byte", 8, false, false);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);
    private static readonly BehavioralScalarType I32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);

    public static RoslynNumericRefStateJoinProjectionResult TryBuild(Compilation compilation,
        IMethodSymbol method, RoslynNumericRefStateJoinBinding binding)
    {
        RoslynNumericRefStateJoinProjectionResult Refuse(string reason, string? hash = null) => new(null, hash, reason);
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(binding);

        if (!method.IsStatic || method.IsGenericMethod || method.IsAsync || method.IsAbstract || method.IsVirtual ||
            method.IsOverride || method.DeclaringSyntaxReferences.Length != 1 || method.Parameters.Length != 3 ||
            method.GetDocumentationCommentId() != binding.ExactSymbol || binding.StateParameterOrdinal != 0 ||
            binding.DeltaParameterOrdinal != 1 || binding.UseDeltaParameterOrdinal != 2 ||
            !ExactIdentity(binding.StateTargetId) ||
            method.Parameters[0].RefKind != RefKind.Ref || method.Parameters[0].Type.SpecialType != SpecialType.System_UInt16 ||
            method.Parameters[1].RefKind != RefKind.None || method.Parameters[1].Type.SpecialType != SpecialType.System_Byte ||
            method.Parameters[2].RefKind != RefKind.None || method.Parameters[2].Type.SpecialType != SpecialType.System_Boolean ||
            method.ReturnType.SpecialType != SpecialType.System_UInt16)
            return Refuse("Method symbol, parameter roles/types, or explicit state target is outside the numeric state-join profile.");

        if (method.DeclaringSyntaxReferences[0].GetSyntax() is not MethodDeclarationSyntax syntax || syntax.Body is null)
            return Refuse("Only one concrete block-bodied method declaration is supported.");
        string semanticSha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(syntax.ToFullString())));
        if (semanticSha != binding.SemanticSha256)
            return Refuse("Exact method source pin differs from the explicit projection binding.", semanticSha);
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return Refuse("Containing compilation has error diagnostics.", semanticSha);

        SemanticModel semantic = compilation.GetSemanticModel(syntax.SyntaxTree);
        string operationSummary = semantic.GetOperation(syntax, default) is IMethodBodyOperation diagnosticBody &&
            diagnosticBody.BlockBody is { } diagnosticBlock
                ? string.Join(" | ", diagnosticBlock.Operations.Select(Describe))
                : "<no block body operation>";
        if (!SymbolEqualityComparer.Default.Equals(semantic.GetDeclaredSymbol(syntax), method) ||
            semantic.GetOperation(syntax, default) is not IMethodBodyOperation body ||
            body.BlockBody is not { Operations.Length: 3 } block ||
            block.Operations[0] is not IVariableDeclarationGroupOperation beforeGroup ||
            block.Operations[1] is not IConditionalOperation conditional ||
            block.Operations[2] is not IReturnOperation returned)
            return Refuse("Method body must contain one pre-read, one conditional and one return: " + operationSummary, semanticSha);
        if (!TryLocal(beforeGroup, "before", U16, out ILocalSymbol? before, out IOperation? beforeInitializer) ||
            !IsParameter(beforeInitializer, method.Parameters[binding.StateParameterOrdinal]) ||
            !IsParameter(conditional.Condition, method.Parameters[binding.UseDeltaParameterOrdinal]) ||
            conditional.WhenTrue is not IBlockOperation addBlock || conditional.WhenFalse is not IBlockOperation incrementBlock)
            return Refuse("Pre-read or direct Boolean conditional failed exact symbol binding: " + operationSummary, semanticSha);
        if (addBlock.Operations.Length != 5 || incrementBlock.Operations.Length != 3 ||
            addBlock.Operations[0] is not IVariableDeclarationGroupOperation lowGroup ||
            addBlock.Operations[1] is not IVariableDeclarationGroupOperation lowIntGroup ||
            addBlock.Operations[2] is not IVariableDeclarationGroupOperation deltaIntGroup ||
            addBlock.Operations[3] is not IVariableDeclarationGroupOperation sumGroup ||
            addBlock.Operations[4] is not IExpressionStatementOperation addAssignmentStatement ||
            incrementBlock.Operations[0] is not IExpressionStatementOperation firstIncrementStatement ||
            incrementBlock.Operations[1] is not IVariableDeclarationGroupOperation afterFirstGroup ||
            incrementBlock.Operations[2] is not IExpressionStatementOperation secondIncrementStatement)
            return Refuse("Conditional arms have unsupported operation counts or ordering: " + operationSummary, semanticSha);
        if (!TryLocal(lowGroup, "low", U8, out ILocalSymbol? low, out IOperation? lowInitializer) ||
            !IsConversion(lowInitializer, before!, U16, U8, BehavioralConversionKind.Truncate) ||
            !TryLocal(lowIntGroup, "lowInt", I32, out ILocalSymbol? lowInt, out IOperation? lowIntInitializer) ||
            !IsConversion(lowIntInitializer, low!, U8, I32, BehavioralConversionKind.ZeroExtend) ||
            !TryLocal(deltaIntGroup, "deltaInt", I32, out ILocalSymbol? deltaInt, out IOperation? deltaInitializer) ||
            !IsConversion(deltaInitializer, method.Parameters[binding.DeltaParameterOrdinal], U8, I32,
                BehavioralConversionKind.ZeroExtend) ||
            !TryLocal(sumGroup, "sum", I32, out ILocalSymbol? sum, out IOperation? sumInitializer) ||
            Strip(sumInitializer) is not IBinaryOperation add || add.OperatorKind != BinaryOperatorKind.Add || add.IsChecked ||
            add.IsLifted || add.OperatorMethod is not null || add.Type?.SpecialType != SpecialType.System_Int32 ||
            !IsLocal(add.LeftOperand, lowInt!) || !IsLocal(add.RightOperand, deltaInt!) ||
            addAssignmentStatement.Operation is not ISimpleAssignmentOperation addAssignment ||
            !IsParameter(addAssignment.Target, method.Parameters[binding.StateParameterOrdinal]) ||
            !IsConversion(addAssignment.Value, sum!, I32, U16, BehavioralConversionKind.Truncate))
            return Refuse("Add/Convert active arm did not bind to its exact typed source operations: " + operationSummary, semanticSha);
        if (firstIncrementStatement.Operation is not ISimpleAssignmentOperation firstIncrement ||
            !IsParameter(firstIncrement.Target, method.Parameters[binding.StateParameterOrdinal]) ||
            !IsIncrement(firstIncrement.Value, method.Parameters[binding.StateParameterOrdinal]))
            return Refuse("First increment/write is not an unchecked ushort increment of state@v0: " +
                DescribeIncrement(firstIncrementStatement.Operation) + "; " + operationSummary, semanticSha);
        if (!TryLocal(afterFirstGroup, "afterFirst", U16, out ILocalSymbol? afterFirst, out IOperation? afterFirstInitializer) ||
            !IsParameter(afterFirstInitializer, method.Parameters[binding.StateParameterOrdinal]) ||
            secondIncrementStatement.Operation is not ISimpleAssignmentOperation secondIncrement ||
            !IsParameter(secondIncrement.Target, method.Parameters[binding.StateParameterOrdinal]) ||
            !IsIncrement(secondIncrement.Value, afterFirst!))
            return Refuse("Second increment/write is not bound to the explicit post-write state read: " + operationSummary, semanticSha);
        if (!IsParameter(returned.ReturnedValue, method.Parameters[binding.StateParameterOrdinal]))
            return Refuse("Return must select the ref-state value after the CFG join: " + operationSummary, semanticSha);

        ControlFlowGraph cfg;
        try { cfg = ControlFlowGraph.Create(body); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return Refuse("Roslyn CFG construction failed closed: " + exception.GetType().Name, semanticSha); }
        BasicBlock[] branches = cfg.Blocks.Where(candidate => candidate.BranchValue is not null &&
            candidate.ConditionalSuccessor is not null).ToArray();
        if (branches.Length != 1 || branches[0].ConditionKind is not
                (ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse) ||
            branches[0].BranchValue is not IParameterReferenceOperation branchValue ||
            !SymbolEqualityComparer.Default.Equals(branchValue.Parameter, method.Parameters[binding.UseDeltaParameterOrdinal]) ||
            cfg.Blocks.SelectMany(candidate => candidate.Operations).SelectMany(DescendantsAndSelf)
                .OfType<IInvocationOperation>().Any())
            return Refuse("CFG must contain one direct useDelta branch and no helper calls.", semanticSha);

        BasicBlock? TrueDestination(BasicBlock candidate) => candidate.ConditionKind switch
        {
            ControlFlowConditionKind.WhenTrue => candidate.ConditionalSuccessor?.Destination,
            ControlFlowConditionKind.WhenFalse => candidate.FallThroughSuccessor?.Destination,
            _ => null
        };
        BasicBlock? FalseDestination(BasicBlock candidate) => candidate.ConditionKind switch
        {
            ControlFlowConditionKind.WhenTrue => candidate.FallThroughSuccessor?.Destination,
            ControlFlowConditionKind.WhenFalse => candidate.ConditionalSuccessor?.Destination,
            _ => null
        };
        HashSet<int> Reachable(BasicBlock? start)
        {
            HashSet<int> visited = [];
            if (start is null) return visited;
            Queue<BasicBlock> pending = new();
            pending.Enqueue(start);
            while (pending.TryDequeue(out BasicBlock? current))
            {
                if (!visited.Add(current.Ordinal)) continue;
                if (current.FallThroughSuccessor?.Destination is { } fallthrough) pending.Enqueue(fallthrough);
                if (current.ConditionalSuccessor?.Destination is { } conditionalSuccessor) pending.Enqueue(conditionalSuccessor);
            }
            return visited;
        }
        ISimpleAssignmentOperation[] cfgWrites = cfg.Blocks.SelectMany(candidate => candidate.Operations)
            .SelectMany(DescendantsAndSelf).OfType<ISimpleAssignmentOperation>()
            .Where(operation => IsParameter(operation.Target, method.Parameters[binding.StateParameterOrdinal])).ToArray();
        BasicBlock? BlockFor(ISimpleAssignmentOperation assignment) => cfg.Blocks.SingleOrDefault(candidate =>
            candidate.Operations.SelectMany(DescendantsAndSelf).OfType<ISimpleAssignmentOperation>()
                .Any(operation => operation.Syntax.Span == assignment.Syntax.Span));
        BasicBlock[] writeBlocks = [BlockFor(addAssignment)!, BlockFor(firstIncrement)!, BlockFor(secondIncrement)!];
        if (cfgWrites.Length != 3 || writeBlocks.Any(candidate => candidate is null))
            return Refuse("CFG must contain exactly three bound assignments to the explicit ref state target.", semanticSha);
        BasicBlock addWriteBlock = writeBlocks[0];
        BasicBlock firstIncrementWriteBlock = writeBlocks[1];
        BasicBlock secondIncrementWriteBlock = writeBlocks[2];
        BasicBlock branch = branches[0];
        HashSet<int> fromEntry = Reachable(cfg.Blocks[0]);
        HashSet<int> fromTrue = Reachable(TrueDestination(branch));
        HashSet<int> fromFalse = Reachable(FalseDestination(branch));
        BasicBlock[] mergeBlocks = cfg.Blocks.Where(candidate => candidate.Predecessors.Length == 2 &&
            candidate.Predecessors.Any(predecessor => predecessor.Source.Ordinal == addWriteBlock.Ordinal) &&
            candidate.Predecessors.Any(predecessor => predecessor.Source.Ordinal == secondIncrementWriteBlock.Ordinal)).ToArray();
        bool exactMergeEdges = mergeBlocks.Length == 1 &&
            mergeBlocks[0].Predecessors.Select(predecessor => predecessor.Source.Ordinal).ToHashSet()
                .SetEquals([addWriteBlock.Ordinal, secondIncrementWriteBlock.Ordinal]);
        bool cfgPathsMatch = fromEntry.Contains(branch.Ordinal) && fromTrue.Contains(addWriteBlock.Ordinal) &&
            !fromTrue.Contains(firstIncrementWriteBlock.Ordinal) && !fromTrue.Contains(secondIncrementWriteBlock.Ordinal) &&
            fromFalse.Contains(firstIncrementWriteBlock.Ordinal) && fromFalse.Contains(secondIncrementWriteBlock.Ordinal) &&
            !fromFalse.Contains(addWriteBlock.Ordinal) &&
            Enumerable.Range(0, cfg.Blocks.Length).All(ordinal => fromEntry.Contains(ordinal)) && exactMergeEdges;
        if (!cfgPathsMatch)
            return Refuse("CFG predecessor edges do not map uniquely to the pinned Add and repeated-write arms, or " +
                "the two final state writes are not the exact predecessors of one merge block.", semanticSha);

        BehavioralEffectOperation[] addOperations =
        [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
             "value.low", ["state.current"]),
         new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
             "value.low.i32", ["value.low"]),
         new BehavioralEffectCompute(2, BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
             "value.delta.i32", ["input.delta"]),
         new BehavioralEffectCompute(3, BehavioralEffectComputeOpcode.AddI32Unchecked,
             "value.sum.i32", ["value.low.i32", "value.delta.i32"]),
         new BehavioralEffectCompute(4, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
             "state.add.next", ["value.sum.i32"]),
         new BehavioralEffectWriteState(5, binding.StateTargetId, 0, 1, "state.add.next")];
        BehavioralEffectOperation[] incrementOperations =
        [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.IncrementU16Unchecked,
             "state.increment.first", ["state.current"]),
         new BehavioralEffectWriteState(1, binding.StateTargetId, 0, 1, "state.increment.first"),
         new BehavioralEffectReadState(2, binding.StateTargetId, 1, "state.after.first"),
         new BehavioralEffectCompute(3, BehavioralEffectComputeOpcode.IncrementU16Unchecked,
             "state.increment.second", ["state.after.first"]),
         new BehavioralEffectWriteState(4, binding.StateTargetId, 1, 2, "state.increment.second")];
        BehavioralEffectPath[] paths =
        [new("add-arm", [new("input.useDelta", true)], addOperations,
             new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 1 }, "state.add.next"),
         new("increment-arm", [new("input.useDelta", false)], incrementOperations,
             new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 2 }, "state.increment.second")];
        BehavioralBlockArgument joinedValue = new("state.joined", "cfg.join", U16,
            paths.ToDictionary(path => path.Id, path => path.ReturnValueId, StringComparer.Ordinal));
        BehavioralEffectStateArgument statePhi = new(binding.StateTargetId, 3,
            paths.ToDictionary(path => path.Id, path => path.ReturnStateVersions[binding.StateTargetId], StringComparer.Ordinal));
        BehavioralEffectJoin join = new(joinedValue, [statePhi], [],
            new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 3 }, joinedValue.Id);
        BehavioralEffectValue[] values =
        [new("state.current", U16, BehavioralEffectValueKind.StateRead),
         new("input.delta", U8, BehavioralEffectValueKind.Input),
         new("input.useDelta", Bool, BehavioralEffectValueKind.Input),
         new("value.low", U8, BehavioralEffectValueKind.Computed),
         new("value.low.i32", I32, BehavioralEffectValueKind.Computed),
         new("value.delta.i32", I32, BehavioralEffectValueKind.Computed),
         new("value.sum.i32", I32, BehavioralEffectValueKind.Computed),
         new("state.add.next", U16, BehavioralEffectValueKind.Computed),
         new("state.increment.first", U16, BehavioralEffectValueKind.Computed),
         new("state.after.first", U16, BehavioralEffectValueKind.StateRead),
         new("state.increment.second", U16, BehavioralEffectValueKind.Computed),
         new(joinedValue.Id, U16, BehavioralEffectValueKind.BlockArgument)];
        BehavioralEffectTransitionPrototype model = new("diagnostic.roslyn-numeric-ref-state-join",
            values, [new(binding.StateTargetId, U16)], [],
            [new BehavioralEffectReadState(0, binding.StateTargetId, 0, "state.current")], paths, U16, join);
        return new(model, semanticSha, null);
    }

    private static bool TryLocal(IVariableDeclarationGroupOperation group, string expectedName,
        BehavioralScalarType expectedType, out ILocalSymbol? local, out IOperation? initializer)
    {
        local = null;
        initializer = null;
        if (group.Declarations.Length != 1 || group.Declarations[0].Declarators.Length != 1) return false;
        IVariableDeclaratorOperation declarator = group.Declarations[0].Declarators[0];
        if (declarator.Symbol.Name != expectedName || ScalarType(declarator.Symbol.Type) != expectedType ||
            declarator.Initializer?.Value is not { } value) return false;
        local = declarator.Symbol;
        initializer = value;
        return true;
    }

    private static bool IsIncrement(IOperation? operation, ISymbol operand)
    {
        if (Strip(operation) is not IConversionOperation conversion || conversion.IsImplicit || conversion.IsChecked ||
            conversion.Conversion.IsUserDefined || conversion.OperatorMethod is not null ||
            conversion.Type?.SpecialType != SpecialType.System_UInt16 ||
            Strip(conversion.Operand) is not IBinaryOperation add || add.OperatorKind != BinaryOperatorKind.Add ||
            add.IsChecked || add.IsLifted || add.OperatorMethod is not null ||
            add.Type?.SpecialType != SpecialType.System_Int32 || !IsIncrementOperand(add.LeftOperand, operand) ||
            Strip(add.RightOperand) is not ILiteralOperation literal || literal.ConstantValue.Value is not int one || one != 1)
            return false;
        return IsIncrementOperand(add.LeftOperand, operand);
    }

    private static bool IsIncrementOperand(IOperation? operation, ISymbol operand)
    {
        operation = Strip(operation);
        if (operation is IConversionOperation promotion && promotion.IsImplicit && !promotion.IsChecked &&
            !promotion.Conversion.IsUserDefined && promotion.OperatorMethod is null &&
            promotion.Operand.Type is { } sourceType && ScalarType(sourceType) == U16 &&
            promotion.Type is { } resultType && ScalarType(resultType) == I32)
            operation = Strip(promotion.Operand);
        return IsSymbolReference(operation, operand);
    }

    private static bool IsConversion(IOperation? operation, ISymbol operand,
        BehavioralScalarType source, BehavioralScalarType destination, BehavioralConversionKind kind)
    {
        if (Strip(operation) is not IConversionOperation conversion || conversion.IsImplicit || conversion.IsChecked ||
            conversion.Conversion.IsUserDefined || conversion.OperatorMethod is not null ||
            conversion.Operand.Type is null || conversion.Type is null || ScalarType(conversion.Operand.Type) != source ||
            ScalarType(conversion.Type) != destination ||
            !BehavioralScalarOperationRules.IsConversionSignature(source, destination, kind)) return false;
        return IsSymbolReference(conversion.Operand, operand);
    }

    private static bool IsSymbolReference(IOperation? operation, ISymbol symbol) => symbol switch
    {
        ILocalSymbol local => IsLocal(operation, local),
        IParameterSymbol parameter => IsParameter(operation, parameter),
        _ => false
    };

    private static bool IsParameter(IOperation? operation, IParameterSymbol parameter) =>
        Strip(operation) is IParameterReferenceOperation reference &&
        SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter);

    private static bool IsLocal(IOperation? operation, ILocalSymbol local) =>
        Strip(operation) is ILocalReferenceOperation reference && SymbolEqualityComparer.Default.Equals(reference.Local, local);

    private static IOperation? Strip(IOperation? operation)
    {
        while (operation is IParenthesizedOperation parenthesized) operation = parenthesized.Operand;
        return operation;
    }

    private static IEnumerable<IOperation> DescendantsAndSelf(IOperation root)
    {
        yield return root;
        foreach (IOperation child in root.ChildOperations)
        foreach (IOperation descendant in DescendantsAndSelf(child)) yield return descendant;
    }

    private static string Describe(IOperation operation) =>
        $"{operation.Kind}/{operation.Type?.ToDisplayString()}[{operation.Syntax.RawKind}]" +
        (operation.ChildOperations.Any()
            ? "(" + string.Join(",", operation.ChildOperations.Select(Describe)) + ")"
            : "");

    private static string DescribeIncrement(IOperation operation)
    {
        ISimpleAssignmentOperation? assignment = operation as ISimpleAssignmentOperation;
        IConversionOperation? conversion = Strip(assignment?.Value) as IConversionOperation;
        IBinaryOperation? binary = Strip(conversion?.Operand) as IBinaryOperation;
        IConversionOperation? promotion = Strip(binary?.LeftOperand) as IConversionOperation;
        return $"assign={assignment is not null}; outer={conversion?.IsImplicit}/{conversion?.IsChecked}/" +
               $"{conversion?.Operand.Type?.SpecialType}->{conversion?.Type?.SpecialType}; " +
               $"binary={binary?.OperatorKind}/{binary?.IsChecked}/{binary?.Type?.SpecialType}; " +
               $"promotion={promotion?.IsImplicit}/{promotion?.IsChecked}/" +
               $"{promotion?.Operand.Type?.SpecialType}->{promotion?.Type?.SpecialType}; " +
               $"right={Describe(binary?.RightOperand ?? operation)}";
    }

    private static BehavioralScalarType? ScalarType(ITypeSymbol? type) => type?.SpecialType switch
    {
        SpecialType.System_Byte => U8,
        SpecialType.System_UInt16 => U16,
        SpecialType.System_Int32 => I32,
        SpecialType.System_Boolean => Bool,
        _ => null
    };

    private static bool ExactIdentity(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 &&
        !value.Any(char.IsControl);
}
