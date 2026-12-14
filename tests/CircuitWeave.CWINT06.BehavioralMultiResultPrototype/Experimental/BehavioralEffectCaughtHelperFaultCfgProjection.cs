using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record BehavioralEffectCaughtHelperFaultCfgBinding(
    string ExactCallerSymbol,
    string CallerSemanticSha256,
    string HelperSymbol,
    string HelperSemanticSha256,
    string StateTargetId);

internal sealed record BehavioralEffectCaughtHelperFaultCfgProjection(
    string CallerSemanticSha256,
    string HelperSemanticSha256,
    int EntryBlock,
    int GuardBlock,
    int PreCallWriteBlock,
    int CallBlock,
    int CatchBlock,
    int PostCallWriteBlock,
    int SuccessReturnBlock,
    int ExitBlock,
    string CatchExceptionType,
    string HelperFaultPredicate,
    string StateTargetId,
    BehavioralEffectCaughtFaultTransition Transition);

internal enum BehavioralEffectCaughtFaultOpcode
{
    ReadState,
    Increment,
    WriteState,
    HelperCall,
    CatchFault,
    ReturnState
}

internal sealed record BehavioralEffectCaughtFaultOperation(int Order,
    BehavioralEffectCaughtFaultOpcode Opcode, BehavioralScalarType Type,
    string? TargetId = null, int? InputVersion = null, int? OutputVersion = null,
    string? InputValueId = null, string? ResultValueId = null,
    string? HelperSymbol = null, string? HelperSemanticSha256 = null,
    string? ExceptionType = null);

internal sealed record BehavioralEffectCaughtFaultPath(string Id, bool Step, bool? HelperInputZero,
    IReadOnlyList<BehavioralEffectCaughtFaultOperation> Operations, int ReturnStateVersion,
    string ReturnValueId);

internal sealed record BehavioralEffectCaughtFaultTransition(string ModelId,
    BehavioralEffectStateTarget StateTarget, string HelperSymbol, string HelperSemanticSha256,
    IReadOnlyList<BehavioralEffectCaughtFaultPath> Paths);

internal sealed record BehavioralEffectCaughtHelperFaultCfgProjectionResult(
    BehavioralEffectCaughtHelperFaultCfgProjection? Projection,
    string? Refusal)
{
    public bool Accepted => Projection is not null;
}

/// <summary>
/// Fixture-scoped recognition of one exact helper fault caught after a prior state assignment.
/// Roslyn does not expose a call-specific exceptional CFG edge; the edge is admitted here only
/// by jointly pinning the helper's exact throw predicate and the caller's single-call try/catch.
/// This remains a test-only diagnostic projection, not a Core exception or BIR contract.
/// </summary>
internal static class BehavioralEffectCaughtHelperFaultCfgProjector
{
    private const string ExpectedFaultType = "System.InvalidOperationException";

    public static BehavioralEffectCaughtHelperFaultCfgProjectionResult TryBuild(
        Compilation compilation, IMethodSymbol caller, IMethodSymbol helper,
        BehavioralEffectCaughtHelperFaultCfgBinding binding)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(binding);

        BehavioralEffectCaughtHelperFaultCfgProjectionResult Refuse(string reason) => new(null, reason);

        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return Refuse("Compilation contains errors.");
        if (compilation.SyntaxTrees.Count() != 1)
            return Refuse("This diagnostic fixture requires one exact source tree and no unpinned module initializer sources.");
        if (!IsU16(caller.ReturnType) || !caller.IsStatic || caller.IsGenericMethod || caller.IsAsync ||
            caller.IsAbstract || caller.IsVirtual || caller.IsOverride || caller.Parameters.Length != 2 ||
            caller.Parameters[0].RefKind != RefKind.None || caller.Parameters[1].RefKind != RefKind.None ||
            !IsU16(caller.Parameters[0].Type) || caller.Parameters[1].Type.SpecialType != SpecialType.System_Boolean ||
            caller.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Caller is outside the static ushort(ushort,bool) profile.");
        if (!helper.IsStatic || helper.IsGenericMethod || helper.Parameters.Length != 1 ||
            helper.Parameters[0].RefKind != RefKind.None || !IsU16(helper.Parameters[0].Type) ||
            !IsU16(helper.ReturnType) || helper.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Helper is outside the static ushort(ushort) profile.");
        if (!SymbolEqualityComparer.Default.Equals(caller.ContainingType, helper.ContainingType) ||
            HasTypeInitializationEffects(caller.ContainingType))
            return Refuse("Caller/helper type must be shared and have no fields or explicit static constructor.");

        string callerSymbol = caller.GetDocumentationCommentId() ?? string.Empty;
        string helperSymbol = helper.GetDocumentationCommentId() ?? string.Empty;
        string callerHash = SemanticHash(caller);
        string helperHash = SemanticHash(helper);
        if (callerSymbol != binding.ExactCallerSymbol || callerHash != binding.CallerSemanticSha256 ||
            helperSymbol != binding.HelperSymbol || helperHash != binding.HelperSemanticSha256 ||
            string.IsNullOrWhiteSpace(binding.StateTargetId))
            return Refuse("Exact caller/helper symbol, source pin, or state target does not match the binding.");

        if (!HasExactThrowOnZeroHelper(compilation, helper))
            return Refuse("Helper body is not the exact pinned throw-on-zero followed by unchecked increment shape.");

        SyntaxNode callerSyntax = caller.DeclaringSyntaxReferences[0].GetSyntax();
        if (compilation.GetSemanticModel(callerSyntax.SyntaxTree).GetOperation(callerSyntax) is not IMethodBodyOperation body)
            return Refuse("Roslyn did not produce the bound caller body operation.");
        ControlFlowGraph cfg;
        try { cfg = ControlFlowGraph.Create(body); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return Refuse("CFG construction failed closed: " + exception.GetType().Name); }

        if (cfg.Blocks.Length != 8 || cfg.Root.Kind != ControlFlowRegionKind.Root)
            return Refuse("Caller CFG is not the exact eight-block caught-helper-fault profile.");
        BasicBlock[] entries = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Entry).ToArray();
        BasicBlock[] exits = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Exit).ToArray();
        if (entries.Length != 1 || exits.Length != 1) return Refuse("CFG entry/exit is ambiguous.");
        BasicBlock entry = entries[0], exit = exits[0];
        BasicBlock[] guards = cfg.Blocks.Where(block => block.BranchValue is IParameterReferenceOperation parameter &&
            SymbolEqualityComparer.Default.Equals(parameter.Parameter, caller.Parameters[1])).ToArray();
        if (guards.Length != 1) return Refuse("The directly bound step guard is missing or ambiguous.");
        BasicBlock guard = guards[0];
        if (entry.Ordinal != 0 || guard.Ordinal != 1 || exit.Ordinal != 7 ||
            entry.Operations.Length != 0 || entry.BranchValue is not null ||
            entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            !ReferenceEquals(entry.FallThroughSuccessor.Destination, guard))
            return Refuse("The directly bound step guard is missing or ambiguous.");
        BasicBlock[] callBlocks = cfg.Blocks.Where(block => block.Operations.SelectMany(DescendantsAndSelf)
            .OfType<IInvocationOperation>().Any()).ToArray();
        if (callBlocks.Length != 1 || callBlocks[0].Operations.Length != 1 ||
            callBlocks[0].Operations[0] is not IExpressionStatementOperation callStatement ||
            callStatement.Operation is not ISimpleAssignmentOperation callAssignment ||
            callAssignment.Target is not ILocalReferenceOperation callTarget ||
            callAssignment.Value is not IInvocationOperation invocation ||
            !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod, helper) || invocation.IsVirtual ||
            invocation.Instance is not null || invocation.Arguments.Length != 1 ||
            invocation.Arguments[0].Value is not ILocalReferenceOperation callInput ||
            !SymbolEqualityComparer.Default.Equals(callInput.Local, callTarget.Local))
            return Refuse("Try body must contain exactly one direct, bound helper assignment.");
        BasicBlock call = callBlocks[0];

        ControlFlowRegion[] catches = Walk(cfg.Root).Where(region => region.Kind == ControlFlowRegionKind.Catch).ToArray();
        ControlFlowRegion[] tries = Walk(cfg.Root).Where(region => region.Kind == ControlFlowRegionKind.Try).ToArray();
        ControlFlowRegion[] regions = Walk(cfg.Root).ToArray();
        if (regions.Length != 5 || !regions.Select(region => region.Kind).SequenceEqual(
                [ControlFlowRegionKind.Root, ControlFlowRegionKind.LocalLifetime,
                 ControlFlowRegionKind.TryAndCatch, ControlFlowRegionKind.Try, ControlFlowRegionKind.Catch]) ||
            regions[1].FirstBlockOrdinal != 1 || regions[1].LastBlockOrdinal != 6 ||
            regions[2].FirstBlockOrdinal != 3 || regions[2].LastBlockOrdinal != 4 ||
            catches.Length != 1 || tries.Length != 1 || Walk(cfg.Root).Any(region =>
                region.Kind is ControlFlowRegionKind.Filter or ControlFlowRegionKind.Finally or
                    ControlFlowRegionKind.FilterAndHandler or ControlFlowRegionKind.TryAndFinally) ||
            catches[0].ExceptionType?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) != "global::" + ExpectedFaultType ||
            tries[0].FirstBlockOrdinal != 3 || tries[0].LastBlockOrdinal != 3 || call.Ordinal != 3 ||
            catches[0].FirstBlockOrdinal != 4 || catches[0].LastBlockOrdinal != 4)
            return Refuse("Require one exact InvalidOperationException catch, one-call try, and no filter/finally.");

        int catchOrdinal = catches[0].FirstBlockOrdinal;
        BasicBlock catchBlock = cfg.Blocks[catchOrdinal];
        if (catchBlock.Kind != BasicBlockKind.Block || catchBlock.Operations.Length != 0 ||
            catchBlock.BranchValue is not ILocalReferenceOperation caughtReturn ||
            !SymbolEqualityComparer.Default.Equals(caughtReturn.Local, callTarget.Local) ||
            catchBlock.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
            !ReferenceEquals(catchBlock.FallThroughSuccessor.Destination, exit))
            return Refuse("Catch must directly return the state local after the helper fault.");

        if (guard.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            guard.FallThroughSuccessor?.Destination is not { } enabledStart ||
            guard.ConditionalSuccessor?.Destination is not { } disabledReturn)
            return Refuse("Guard branch orientation or destinations are unsupported.");
        BasicBlock[] stateAssignments = cfg.Blocks.Where(block => block.Operations.SelectMany(DescendantsAndSelf)
            .OfType<ISimpleAssignmentOperation>().Any(assignment => assignment.Target is ILocalReferenceOperation local &&
                SymbolEqualityComparer.Default.Equals(local.Local, callTarget.Local))).ToArray();
        if (stateAssignments.Length != 4 || stateAssignments[0].Ordinal != guard.Ordinal ||
            stateAssignments[1].Ordinal != enabledStart.Ordinal || stateAssignments[2].Ordinal != call.Ordinal ||
            stateAssignments[3].Ordinal != 5 || catchBlock.Ordinal != 4 ||
            stateAssignments[3].FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            guard.Operations.Length != 1 || guard.Operations[0] is not ISimpleAssignmentOperation declaration ||
            declaration.Target is not ILocalReferenceOperation declaredLocal ||
            !SymbolEqualityComparer.Default.Equals(declaredLocal.Local, callTarget.Local) ||
            declaration.Value is not IParameterReferenceOperation initialValue ||
            !SymbolEqualityComparer.Default.Equals(initialValue.Parameter, caller.Parameters[0]))
            return Refuse("State local must initialize from current and have exactly three ordered enabled-path writes.");
        BasicBlock preWrite = stateAssignments[1], postWrite = stateAssignments[3];
        if (preWrite.Operations.Length != 1 || postWrite.Operations.Length != 1 ||
            preWrite.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            !ReferenceEquals(preWrite.FallThroughSuccessor.Destination, call) ||
            !ReferenceEquals(call.FallThroughSuccessor?.Destination, postWrite) ||
            postWrite.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            postWrite.FallThroughSuccessor.Destination is not { } successReturn ||
            successReturn.BranchValue is not ILocalReferenceOperation successfulValue ||
            !SymbolEqualityComparer.Default.Equals(successfulValue.Local, callTarget.Local) ||
            successReturn.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
            !ReferenceEquals(successReturn.FallThroughSuccessor.Destination, exit) ||
            successReturn.Ordinal != 6 || successReturn.Operations.Length != 0 ||
            successReturn.ConditionalSuccessor is not null || successReturn.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
            successReturn.BranchValue is not ILocalReferenceOperation ||
            exit.Ordinal != 7 || exit.Operations.Length != 0 || exit.BranchValue is not null ||
            exit.ConditionalSuccessor is not null || exit.FallThroughSuccessor is not null ||
            !ReferenceEquals(disabledReturn, successReturn))
            return Refuse("Normal and disabled paths must return the final state; call path order is ambiguous.");

        if (!IsUncheckedIncrement(preWrite.Operations[0], callTarget.Local, callTarget.Local) ||
            !IsUncheckedIncrement(postWrite.Operations[0], callTarget.Local, callTarget.Local))
        {
            return Refuse("Pre-call and post-call writes must be the exact ordered unchecked increments.");
        }

        // Roslyn 5.12 does not expose an invocation-specific exceptional successor. We therefore
        // bind the exception path only for this one-call try whose helper body is proven above.
        // Reject any additional call anywhere in the caller, even outside the try region.
        if (cfg.Blocks.SelectMany(OperationsAndBranchValues).SelectMany(DescendantsAndSelf)
            .OfType<IInvocationOperation>().Count() != 1)
            return Refuse("Caller contains an unbound or additional invocation.");

        string catchTypeName = catches[0].ExceptionType!.ToDisplayString();
        BehavioralEffectCaughtFaultTransition transition = BuildTransition(binding.StateTargetId,
            helperSymbol, helperHash, catchTypeName);
        return new(new(callerHash, helperHash, entry.Ordinal, guard.Ordinal, preWrite.Ordinal, call.Ordinal,
            catchBlock.Ordinal, postWrite.Ordinal, successReturn.Ordinal, exit.Ordinal,
            catchTypeName, "helper input == 0", binding.StateTargetId, transition), null);
    }

    private static BehavioralEffectCaughtFaultTransition BuildTransition(string targetId,
        string helperSymbol, string helperHash, string exceptionType)
    {
        BehavioralScalarType u16 = new("ushort", 16, false, false);
        BehavioralEffectCaughtFaultOperation Read(int order) => new(order, BehavioralEffectCaughtFaultOpcode.ReadState,
            u16, targetId, InputVersion: 0, ResultValueId: "state.v0");
        BehavioralEffectCaughtFaultOperation Increment(int order, string input, string result) =>
            new(order, BehavioralEffectCaughtFaultOpcode.Increment, u16, InputValueId: input, ResultValueId: result);
        BehavioralEffectCaughtFaultOperation Write(int order, int inputVersion, int outputVersion, string value) =>
            new(order, BehavioralEffectCaughtFaultOpcode.WriteState, u16, targetId,
                inputVersion, outputVersion, InputValueId: value);
        BehavioralEffectCaughtFaultOperation Call(int order) => new(order,
            BehavioralEffectCaughtFaultOpcode.HelperCall, u16, InputValueId: "pre.helper",
            ResultValueId: "helper.result", HelperSymbol: helperSymbol,
            HelperSemanticSha256: helperHash, ExceptionType: exceptionType);
        BehavioralEffectCaughtFaultPath hold = new("step-hold", false, null,
            [Read(0), new(1, BehavioralEffectCaughtFaultOpcode.ReturnState, u16, targetId,
                InputVersion: 0, ResultValueId: "state.v0")], 0, "state.v0");
        BehavioralEffectCaughtFaultPath caught = new("step-helper-fault", true, true,
            [Read(0), Increment(1, "state.v0", "pre.helper"), Write(2, 0, 1, "pre.helper"), Call(3),
             new(4, BehavioralEffectCaughtFaultOpcode.CatchFault, u16, targetId,
                 InputVersion: 1, OutputVersion: 1, InputValueId: "pre.helper",
                 HelperSymbol: helperSymbol, HelperSemanticSha256: helperHash, ExceptionType: exceptionType),
             new(5, BehavioralEffectCaughtFaultOpcode.ReturnState, u16, targetId,
                 InputVersion: 1, ResultValueId: "pre.helper")], 1, "pre.helper");
        BehavioralEffectCaughtFaultPath success = new("step-helper-success", true, false,
            [Read(0), Increment(1, "state.v0", "pre.helper"), Write(2, 0, 1, "pre.helper"), Call(3),
             Write(4, 1, 2, "helper.result"), Increment(5, "helper.result", "post.helper"),
             Write(6, 2, 3, "post.helper"),
             new(7, BehavioralEffectCaughtFaultOpcode.ReturnState, u16, targetId,
                 InputVersion: 3, ResultValueId: "post.helper")], 3, "post.helper");
        return new("diagnostic.caught-helper-fault-transition", new(targetId, u16),
            helperSymbol, helperHash, [hold, caught, success]);
    }

    public static string SemanticHash(IMethodSymbol method) => Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes(method.DeclaringSyntaxReferences.Single().GetSyntax().SyntaxTree.GetText().ToString())));

    private static bool HasExactThrowOnZeroHelper(Compilation compilation, IMethodSymbol helper)
    {
        SyntaxNode syntax = helper.DeclaringSyntaxReferences[0].GetSyntax();
        if (syntax is not MethodDeclarationSyntax { Body.Statements: [IfStatementSyntax fault, ReturnStatementSyntax result] } ||
            fault.Else is not null || fault.Statement is not ThrowStatementSyntax { Expression: ObjectCreationExpressionSyntax creationSyntax } ||
            creationSyntax.ArgumentList?.Arguments.Count != 0 || result.Expression is null)
            return false;
        SemanticModel semanticModel = compilation.GetSemanticModel(syntax.SyntaxTree);
        if (semanticModel.GetOperation(creationSyntax) is not IObjectCreationOperation creation ||
            creation.Constructor?.ContainingType.ToDisplayString() != ExpectedFaultType || creation.Arguments.Length != 0)
            return false;
        IParameterSymbol parameter = helper.Parameters[0];
        if (semanticModel.GetOperation(fault.Condition) is not IBinaryOperation condition ||
            condition.OperatorKind != BinaryOperatorKind.Equals ||
            !(IsParameter(condition.LeftOperand, parameter) && IsZero(condition.RightOperand) ||
              IsParameter(condition.RightOperand, parameter) && IsZero(condition.LeftOperand)))
        {
            return false;
        }
        if (result.Expression is not CheckedExpressionSyntax checkedReturn ||
            !checkedReturn.IsKind(SyntaxKind.UncheckedExpression) ||
            semanticModel.GetOperation(checkedReturn.Expression) is not IConversionOperation narrowing ||
            narrowing.Type?.SpecialType != SpecialType.System_UInt16 || narrowing.IsImplicit ||
            narrowing.Operand is not IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, IsChecked: false } add ||
            add.RightOperand.ConstantValue is not { HasValue: true, Value: 1 } ||
            !IsParameter(add.LeftOperand, parameter))
            return false;
        return true;
    }

    private static bool HasTypeInitializationEffects(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers().Any(member => member is IFieldSymbol { IsConst: false } ||
                    member is IMethodSymbol { MethodKind: MethodKind.StaticConstructor }))
                return true;
        }
        return false;
    }

    private static bool IsParameter(IOperation operation, IParameterSymbol parameter) =>
        operation is IParameterReferenceOperation reference &&
            SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter) ||
        operation is IConversionOperation { IsImplicit: true } conversion && IsParameter(conversion.Operand, parameter) ||
        operation is IParenthesizedOperation parenthesized && IsParameter(parenthesized.Operand, parameter);

    private static bool IsZero(IOperation operation) =>
        operation.ConstantValue is { HasValue: true, Value: 0 };

    private static bool IsUncheckedIncrement(IOperation operation, ILocalSymbol target, ISymbol input)
    {
        if (operation is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } ||
            assignment.Target is not ILocalReferenceOperation targetReference ||
            !SymbolEqualityComparer.Default.Equals(targetReference.Local, target) ||
            assignment.Value is not IConversionOperation conversion || conversion.IsImplicit ||
            conversion.Type?.SpecialType != SpecialType.System_UInt16)
            return false;
        IOperation addRoot = conversion.Operand;
        while (addRoot is IParenthesizedOperation parenthesized) addRoot = parenthesized.Operand;
        while (addRoot is IConversionOperation { IsImplicit: true } transparent) addRoot = transparent.Operand;
        if (addRoot is not IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, IsChecked: false } add ||
            add.RightOperand.ConstantValue is not { HasValue: true, Value: 1 })
            return false;
        return IsLocal(add.LeftOperand, input);
    }

    private static bool IsLocal(IOperation operation, ISymbol local) =>
        operation is ILocalReferenceOperation reference && SymbolEqualityComparer.Default.Equals(reference.Local, local) ||
        operation is IConversionOperation { IsImplicit: true } conversion && IsLocal(conversion.Operand, local) ||
        operation is IParenthesizedOperation parenthesized && IsLocal(parenthesized.Operand, local);

    private static bool IsU16(ITypeSymbol type) => type.SpecialType == SpecialType.System_UInt16;

    private static IEnumerable<ControlFlowRegion> Walk(ControlFlowRegion region)
    {
        yield return region;
        foreach (ControlFlowRegion child in region.NestedRegions)
            foreach (ControlFlowRegion nested in Walk(child)) yield return nested;
    }

    private static IEnumerable<IOperation> OperationsAndBranchValues(BasicBlock block)
    {
        foreach (IOperation operation in block.Operations) yield return operation;
        if (block.BranchValue is { } branchValue) yield return branchValue;
    }

    private static IEnumerable<IOperation> DescendantsAndSelf(IOperation operation)
    {
        yield return operation;
        foreach (IOperation child in operation.ChildOperations)
            foreach (IOperation nested in DescendantsAndSelf(child)) yield return nested;
    }
}
