using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record RoslynNumericRefStateTransitionBinding(string ExactSymbol, string SemanticSha256,
    int StateParameterOrdinal, int DeltaParameterOrdinal, int EnableParameterOrdinal, string StateTargetId);

internal sealed record RoslynNumericRefStateTransitionProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? SemanticSha256, string? Refusal)
{
    public bool Accepted => Model is not null;
}

/// <summary>Exact-shape diagnostic Roslyn projection for one ordered numeric ref-state transition.</summary>
internal static class RoslynNumericRefStateTransitionProjection
{
    private static readonly BehavioralScalarType U8 = new("byte", 8, false, false);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);
    private static readonly BehavioralScalarType I32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);

    public static RoslynNumericRefStateTransitionProjectionResult TryBuild(Compilation compilation,
        IMethodSymbol method, RoslynNumericRefStateTransitionBinding binding)
    {
        RoslynNumericRefStateTransitionProjectionResult Refuse(string reason, string? hash = null) =>
            new(null, hash, reason);
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(binding);

        if (!method.IsStatic || method.IsGenericMethod || method.IsAsync || method.IsAbstract || method.IsVirtual ||
            method.IsOverride || method.DeclaringSyntaxReferences.Length != 1 || method.Parameters.Length != 3 ||
            method.GetDocumentationCommentId() != binding.ExactSymbol || binding.StateParameterOrdinal != 0 ||
            binding.DeltaParameterOrdinal != 1 || binding.EnableParameterOrdinal != 2 ||
            !ExactIdentity(binding.StateTargetId) ||
            method.Parameters[0].RefKind != RefKind.Ref || method.Parameters[0].Type.SpecialType != SpecialType.System_UInt16 ||
            method.Parameters[1].RefKind != RefKind.None || method.Parameters[1].Type.SpecialType != SpecialType.System_Byte ||
            method.Parameters[2].RefKind != RefKind.None || method.Parameters[2].Type.SpecialType != SpecialType.System_Boolean ||
            method.ReturnType.SpecialType != SpecialType.System_UInt16)
            return Refuse("Method symbol, parameter roles/types, or explicit state binding is outside the exact numeric ref-state profile.");

        if (method.DeclaringSyntaxReferences[0].GetSyntax() is not MethodDeclarationSyntax syntax || syntax.Body is null)
            return Refuse("Only one concrete block-bodied method declaration is supported.");
        string semanticSha = Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(syntax.ToFullString())));
        if (semanticSha != binding.SemanticSha256)
            return Refuse("Exact method source pin differs from the explicit projection binding.", semanticSha);
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return Refuse("Containing compilation has error diagnostics.", semanticSha);

        SemanticModel semantic = compilation.GetSemanticModel(syntax.SyntaxTree);
        if (!SymbolEqualityComparer.Default.Equals(semantic.GetDeclaredSymbol(syntax), method) ||
            semantic.GetOperation(syntax, default) is not IMethodBodyOperation body ||
            body.BlockBody is not { Operations.Length: 3 } block ||
            block.Operations[0] is not IVariableDeclarationGroupOperation beforeGroup ||
            block.Operations[1] is not IConditionalOperation conditional ||
            block.Operations[2] is not IReturnOperation returned ||
            !TryLocal(beforeGroup, "before", U16, out ILocalSymbol? before, out IOperation? beforeInitializer) ||
            !IsParameter(beforeInitializer, method.Parameters[binding.StateParameterOrdinal]) ||
            !IsParameter(conditional.Condition, method.Parameters[binding.EnableParameterOrdinal]) ||
            conditional.WhenFalse is not null || conditional.WhenTrue is not IBlockOperation active ||
            active.Operations.Length != 5 ||
            active.Operations[0] is not IVariableDeclarationGroupOperation lowGroup ||
            active.Operations[1] is not IVariableDeclarationGroupOperation lowIntGroup ||
            active.Operations[2] is not IVariableDeclarationGroupOperation deltaIntGroup ||
            active.Operations[3] is not IVariableDeclarationGroupOperation sumGroup ||
            active.Operations[4] is not IExpressionStatementOperation assignmentStatement ||
            !TryLocal(lowGroup, "low", U8, out ILocalSymbol? low, out IOperation? lowInitializer) ||
            !IsConversion(lowInitializer, before!, U16, U8, BehavioralConversionKind.Truncate) ||
            !TryLocal(lowIntGroup, "lowInt", I32, out ILocalSymbol? lowInt, out IOperation? lowIntInitializer) ||
            !IsConversion(lowIntInitializer, low!, U8, I32, BehavioralConversionKind.ZeroExtend) ||
            !TryLocal(deltaIntGroup, "deltaInt", I32, out ILocalSymbol? deltaInt, out IOperation? deltaInitializer) ||
            !IsConversion(deltaInitializer, method.Parameters[binding.DeltaParameterOrdinal], U8, I32,
                BehavioralConversionKind.ZeroExtend) ||
            !TryLocal(sumGroup, "sum", I32, out ILocalSymbol? sum, out IOperation? sumInitializer) ||
            Strip(sumInitializer) is not IBinaryOperation add || add.OperatorKind != BinaryOperatorKind.Add ||
            add.IsChecked || add.IsLifted || add.OperatorMethod is not null || add.Type?.SpecialType != SpecialType.System_Int32 ||
            !IsLocal(add.LeftOperand, lowInt!) || !IsLocal(add.RightOperand, deltaInt!) ||
            assignmentStatement.Operation is not ISimpleAssignmentOperation assignment ||
            !IsParameter(assignment.Target, method.Parameters[binding.StateParameterOrdinal]) ||
            !IsConversion(assignment.Value, sum!, I32, U16, BehavioralConversionKind.Truncate) ||
            !IsParameter(returned.ReturnedValue, method.Parameters[binding.StateParameterOrdinal]))
            return Refuse("Method body is outside the exact read/guard/truncate/extend/Add/truncate/ref-write/return operation shape.", semanticSha);

        ControlFlowGraph cfg;
        try { cfg = ControlFlowGraph.Create(body); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return Refuse("Roslyn CFG construction failed closed: " + exception.GetType().Name, semanticSha); }
        BasicBlock[] branches = cfg.Blocks.Where(candidate => candidate.BranchValue is not null &&
            candidate.ConditionalSuccessor is not null).ToArray();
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
        bool Reaches(BasicBlock? start, BasicBlock goal)
        {
            if (start is null) return false;
            HashSet<int> visited = [];
            Queue<BasicBlock> pending = new();
            pending.Enqueue(start);
            while (pending.TryDequeue(out BasicBlock? current))
            {
                if (!visited.Add(current.Ordinal)) continue;
                if (current.Ordinal == goal.Ordinal) return true;
                if (current.FallThroughSuccessor?.Destination is { } fallthrough) pending.Enqueue(fallthrough);
                if (current.ConditionalSuccessor?.Destination is { } conditionalSuccessor)
                    pending.Enqueue(conditionalSuccessor);
            }
            return false;
        }
        ISimpleAssignmentOperation[] stateWriteOperations = cfg.Blocks
            .SelectMany(candidate => candidate.Operations).SelectMany(DescendantsAndSelf)
            .OfType<ISimpleAssignmentOperation>()
            .Where(operation => IsParameter(operation.Target, method.Parameters[binding.StateParameterOrdinal]))
            .ToArray();
        BasicBlock[] stateWrites = cfg.Blocks.Where(candidate =>
            candidate.Operations.SelectMany(DescendantsAndSelf).OfType<ISimpleAssignmentOperation>().Any(operation =>
                IsParameter(operation.Target, method.Parameters[binding.StateParameterOrdinal]))).ToArray();
        BasicBlock? branch = branches.SingleOrDefault();
        bool exactBranchEdges = branch is not null && stateWriteOperations.Length == 1 && stateWrites.Length == 1 &&
            Reaches(cfg.Blocks[0], branch) &&
            Reaches(TrueDestination(branch), stateWrites[0]) && !Reaches(FalseDestination(branch), stateWrites[0]);
        string cfgSummary = $"blocks={cfg.Blocks.Length}; conditionBlocks={branches.Length}; " +
            string.Join(";", branches.Select(candidate =>
                $"kind={candidate.ConditionKind},branch={candidate.BranchValue?.Kind}/{candidate.BranchValue?.Type?.ToDisplayString()}," +
                $"conditional={candidate.ConditionalSuccessor?.Destination?.Ordinal}:{candidate.ConditionalSuccessor?.Semantics}," +
                $"fallthrough={candidate.FallThroughSuccessor?.Destination?.Ordinal}:{candidate.FallThroughSuccessor?.Semantics}")) +
            "; all=" + string.Join(";", cfg.Blocks.Select(candidate =>
                $"{candidate.Ordinal}:{candidate.Kind}[{string.Join(',', candidate.Operations.Select(op => op.Kind))}]"));
        if (branches.Length != 1 || branches[0].ConditionKind is not
                (ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse) ||
            branches[0].BranchValue is not IParameterReferenceOperation branchValue ||
            !SymbolEqualityComparer.Default.Equals(branchValue.Parameter, method.Parameters[binding.EnableParameterOrdinal]) ||
            !exactBranchEdges ||
            cfg.Blocks.SelectMany(candidate => candidate.Operations).SelectMany(DescendantsAndSelf)
                .OfType<IInvocationOperation>().Any())
            return Refuse("CFG must contain one direct enable branch and no helper calls: " + cfgSummary, semanticSha);

        BehavioralEffectOperation[] activeOperations =
        [
            new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
                "value.low", ["state.current"]),
            new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
                "value.low.i32", ["value.low"]),
            new BehavioralEffectCompute(2, BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
                "value.delta.i32", ["input.delta"]),
            new BehavioralEffectCompute(3, BehavioralEffectComputeOpcode.AddI32Unchecked, "value.sum.i32",
                ["value.low.i32", "value.delta.i32"]),
            new BehavioralEffectCompute(4, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                "state.next", ["value.sum.i32"]),
            new BehavioralEffectWriteState(5, binding.StateTargetId, 0, 1, "state.next"),
            new BehavioralEffectReadState(6, binding.StateTargetId, 1, "state.after")
        ];
        BehavioralEffectValue[] values =
        [
            new("state.current", U16, BehavioralEffectValueKind.StateRead),
            new("input.delta", U8, BehavioralEffectValueKind.Input),
            new("input.enable", Bool, BehavioralEffectValueKind.Input),
            new("value.low", U8, BehavioralEffectValueKind.Computed),
            new("value.low.i32", I32, BehavioralEffectValueKind.Computed),
            new("value.delta.i32", I32, BehavioralEffectValueKind.Computed),
            new("value.sum.i32", I32, BehavioralEffectValueKind.Computed),
            new("state.next", U16, BehavioralEffectValueKind.Computed),
            new("state.after", U16, BehavioralEffectValueKind.StateRead)
        ];
        BehavioralEffectPath[] paths =
        [
            new("enabled", [new("input.enable", true)], activeOperations,
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 1 }, "state.after"),
            new("hold", [new("input.enable", false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, "state.current")
        ];
        BehavioralEffectTransitionPrototype model = new("diagnostic.roslyn-numeric-ref-state-transition",
            values, [new(binding.StateTargetId, U16)], [],
            [new BehavioralEffectReadState(0, binding.StateTargetId, 0, "state.current")], paths, U16);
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

    private static bool IsConversion(IOperation? operation, ISymbol expectedOperand,
        BehavioralScalarType source, BehavioralScalarType destination, BehavioralConversionKind expectedKind)
    {
        if (Strip(operation) is not IConversionOperation conversion || conversion.IsImplicit || conversion.IsChecked ||
            conversion.Conversion.IsUserDefined || conversion.OperatorMethod is not null ||
            conversion.Operand.Type is null || conversion.Type is null ||
            ScalarType(conversion.Operand.Type) != source || ScalarType(conversion.Type) != destination ||
            !BehavioralScalarOperationRules.IsConversionSignature(source, destination, expectedKind)) return false;
        return expectedOperand switch
        {
            ILocalSymbol local => IsLocal(conversion.Operand, local),
            IParameterSymbol parameter => IsParameter(conversion.Operand, parameter),
            _ => false
        };
    }

    private static BehavioralScalarType? ScalarType(ITypeSymbol type) =>
        RoslynBehavioralScalarBuilder.ScalarType(type);

    private static bool IsLocal(IOperation? operation, ILocalSymbol local) =>
        Strip(operation) is ILocalReferenceOperation reference &&
        SymbolEqualityComparer.Default.Equals(reference.Local, local);

    private static bool IsParameter(IOperation? operation, IParameterSymbol parameter) =>
        Strip(operation) is IParameterReferenceOperation reference &&
        SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter);

    private static IOperation? Strip(IOperation? operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion)
            operation = conversion.Operand;
        return operation;
    }

    private static IEnumerable<IOperation> DescendantsAndSelf(IOperation operation)
    {
        yield return operation;
        foreach (IOperation child in operation.ChildOperations)
            foreach (IOperation descendant in DescendantsAndSelf(child)) yield return descendant;
    }

    private static bool ExactIdentity(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 &&
        !value.Any(char.IsControl);
}
