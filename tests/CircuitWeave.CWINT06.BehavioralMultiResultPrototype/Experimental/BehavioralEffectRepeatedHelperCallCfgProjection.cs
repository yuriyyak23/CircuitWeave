using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record BehavioralEffectRepeatedHelperCallCfgBinding(
    string ExactCallerSymbol,
    string CallerSemanticSha256,
    string HelperSymbol,
    string HelperSemanticSha256,
    int CurrentParameterOrdinal,
    int EnableParameterOrdinal,
    string StateTargetId);

internal sealed record BehavioralEffectRepeatedHelperCallCfgProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? SourceSemanticSha256, string? Refusal)
{
    public bool Accepted => Model is not null;
}

/// <summary>Diagnostic projection for one pinned source shape with two ordered direct helper calls.</summary>
internal static class BehavioralEffectRepeatedHelperCallCfgProjection
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    public static BehavioralEffectRepeatedHelperCallCfgProjectionResult TryBuild(Compilation compilation,
        IMethodSymbol caller, BehavioralHelperBinding helper, BehavioralEffectRepeatedHelperCallCfgBinding binding)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(binding);
        BehavioralEffectRepeatedHelperCallCfgProjectionResult Refuse(string reason, string? hash = null) =>
            new(null, hash, reason);

        if (!caller.IsStatic || caller.IsGenericMethod || caller.IsAsync || caller.IsAbstract || caller.IsVirtual ||
            caller.IsOverride || caller.DeclaringSyntaxReferences.Length != 1 || caller.Parameters.Length != 2 ||
            caller.Parameters.Any(parameter => parameter.RefKind != RefKind.None) ||
            RoslynBehavioralScalarBuilder.ScalarType(caller.ReturnType) != U16 ||
            RoslynBehavioralScalarBuilder.ScalarType(caller.Parameters[0].Type) != U16 ||
            RoslynBehavioralScalarBuilder.ScalarType(caller.Parameters[1].Type) != Bool)
            return Refuse("Caller signature is outside the pinned ushort(ushort,bool) repeated-helper profile.");
        if (binding.CurrentParameterOrdinal != 0 || binding.EnableParameterOrdinal != 1 ||
            string.IsNullOrWhiteSpace(binding.StateTargetId) || string.IsNullOrWhiteSpace(binding.HelperSymbol) ||
            string.IsNullOrWhiteSpace(binding.HelperSemanticSha256))
            return Refuse("Explicit parameter, helper and state-target binding is incomplete.");
        if (helper.Symbol != binding.HelperSymbol || helper.SemanticTextSha256 != binding.HelperSemanticSha256)
            return Refuse("Pinned helper symbol/body does not match the closed helper binding.");

        SyntaxNode declaration = caller.DeclaringSyntaxReferences[0].GetSyntax();
        string semanticHash = SemanticHash(caller);
        if (caller.GetDocumentationCommentId() != binding.ExactCallerSymbol ||
            semanticHash != binding.CallerSemanticSha256)
            return Refuse("Exact caller symbol or source semantic pin differs from the explicit binding.", semanticHash);
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return Refuse("Caller compilation has error diagnostics.", semanticHash);
        if (compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration) is not IMethodBodyOperation body)
            return Refuse("Roslyn did not provide the exact caller method-body operation.", semanticHash);

        ControlFlowGraph cfg;
        try { cfg = ControlFlowGraph.Create(body); }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        { return Refuse("Roslyn CFG construction failed closed: " + exception.GetType().Name, semanticHash); }

        BasicBlock[] entries = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Entry).ToArray();
        BasicBlock[] exits = cfg.Blocks.Where(block => block.Kind == BasicBlockKind.Exit).ToArray();
        BasicBlock[] conditions = cfg.Blocks.Where(block => block.BranchValue is not null &&
            block.ConditionalSuccessor is not null).ToArray();
        if (cfg.Blocks.Length != 5 || entries.Length != 1 || exits.Length != 1 || conditions.Length != 1)
            return Refuse("Repeated-helper projection requires exactly entry, condition, active, hold and exit blocks.", semanticHash);

        BasicBlock entry = entries[0], exit = exits[0], condition = conditions[0];
        if (entry.Operations.Length != 0 || entry.BranchValue is not null ||
            entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            !ReferenceEquals(entry.FallThroughSuccessor.Destination, condition) || condition.Operations.Length != 0 ||
            condition.BranchValue is not IParameterReferenceOperation guard ||
            !SymbolEqualityComparer.Default.Equals(guard.Parameter, caller.Parameters[binding.EnableParameterOrdinal]) ||
            condition.ConditionKind is not ControlFlowConditionKind.WhenTrue and not ControlFlowConditionKind.WhenFalse ||
            condition.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            condition.ConditionalSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            condition.FallThroughSuccessor.Destination is not { } fallthrough ||
            condition.ConditionalSuccessor.Destination is not { } conditional)
            return Refuse("Caller condition must branch directly on the explicitly bound enable parameter.", semanticHash);

        BasicBlock active = condition.ConditionKind == ControlFlowConditionKind.WhenTrue ? conditional : fallthrough;
        BasicBlock hold = condition.ConditionKind == ControlFlowConditionKind.WhenTrue ? fallthrough : conditional;
        if (ReferenceEquals(active, hold) || active == entry || active == condition || active == exit ||
            hold == entry || hold == condition || hold == exit || active.ConditionalSuccessor is not null ||
            hold.ConditionalSuccessor is not null || active.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
            hold.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
            !ReferenceEquals(active.FallThroughSuccessor.Destination, exit) ||
            !ReferenceEquals(hold.FallThroughSuccessor.Destination, exit) || exit.Operations.Length != 0 ||
            exit.BranchValue is not null || exit.FallThroughSuccessor is not null || exit.ConditionalSuccessor is not null ||
            active.Operations.Length != 2 || hold.Operations.Length != 0)
            return Refuse("Active and hold arms must be direct two-local-call and state-return paths to exit.", semanticHash);

        if (active.Operations[0] is not ISimpleAssignmentOperation firstAssignment ||
            firstAssignment.Target is not ILocalReferenceOperation firstTarget ||
            firstAssignment.Value is not IInvocationOperation firstCall ||
            active.Operations[1] is not ISimpleAssignmentOperation secondAssignment ||
            secondAssignment.Target is not ILocalReferenceOperation secondTarget ||
            secondAssignment.Value is not IInvocationOperation secondCall ||
            firstTarget.Local.Type.SpecialType != SpecialType.System_UInt16 ||
            secondTarget.Local.Type.SpecialType != SpecialType.System_UInt16 ||
            firstTarget.Local.RefKind != RefKind.None || secondTarget.Local.RefKind != RefKind.None ||
            active.BranchValue is not ILocalReferenceOperation returned ||
            !SymbolEqualityComparer.Default.Equals(returned.Local, secondTarget.Local) ||
            hold.BranchValue is not IParameterReferenceOperation heldValue ||
            !SymbolEqualityComparer.Default.Equals(heldValue.Parameter, caller.Parameters[binding.CurrentParameterOrdinal]))
            return Refuse("Active arm must return the second helper result and hold arm the current state directly.", semanticHash);

        bool IsBoundCall(IInvocationOperation call) => call.TargetMethod.GetDocumentationCommentId() == helper.Symbol &&
            call.TargetMethod.IsStatic && !call.IsVirtual && call.Instance is null && call.Arguments.Length == 1 &&
            call.Type?.SpecialType == SpecialType.System_UInt16 &&
            call.TargetMethod.ReturnType.SpecialType == SpecialType.System_UInt16 &&
            call.TargetMethod.Parameters.Length == 1 && call.TargetMethod.Parameters[0].RefKind == RefKind.None &&
            call.TargetMethod.Parameters[0].Type.SpecialType == SpecialType.System_UInt16 &&
            call.Arguments[0].ArgumentKind == ArgumentKind.Explicit &&
            call.Arguments[0].Parameter is { Ordinal: 0, RefKind: RefKind.None };
        if (!IsBoundCall(firstCall) || !IsBoundCall(secondCall) ||
            firstCall.Arguments[0].Value is not IParameterReferenceOperation firstInput ||
            !SymbolEqualityComparer.Default.Equals(firstInput.Parameter, caller.Parameters[binding.CurrentParameterOrdinal]) ||
            secondCall.Arguments[0].Value is not ILocalReferenceOperation secondInput ||
            !SymbolEqualityComparer.Default.Equals(secondInput.Local, firstTarget.Local))
            return Refuse("Calls must form exact direct dataflow: Next(current), then Next(firstResult).", semanticHash);

        IInvocationOperation[] calls = cfg.Blocks.SelectMany(OperationsAndBranchValues)
            .SelectMany(DescendantsAndSelf).OfType<IInvocationOperation>().ToArray();
        if (calls.Length != 2 || !ReferenceEquals(calls[0], firstCall) || !ReferenceEquals(calls[1], secondCall))
            return Refuse("Caller CFG must contain exactly the two bound helper calls in source execution order.", semanticHash);

        const string stateReadId = "current.read";
        const string firstResultId = "call.first";
        const string secondResultId = "call.second";
        BehavioralEffectPath[] paths =
        [
            new("active", [new("enable", true)],
                [new BehavioralHelperCall(0, helper.Symbol, helper.SemanticTextSha256,
                     BehavioralHelperFault.TotalNonThrowing, firstResultId, [stateReadId]),
                 new BehavioralEffectWriteState(1, binding.StateTargetId, 0, 1, firstResultId),
                 new BehavioralHelperCall(2, helper.Symbol, helper.SemanticTextSha256,
                     BehavioralHelperFault.TotalNonThrowing, secondResultId, [firstResultId]),
                 new BehavioralEffectWriteState(3, binding.StateTargetId, 1, 2, secondResultId)],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 2 }, secondResultId),
            new("hold", [new("enable", false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, stateReadId)
        ];
        BehavioralEffectTransitionPrototype model = new("diagnostic.source-repeated-helper-call-state-transition",
            [new("enable", Bool, BehavioralEffectValueKind.Input),
             new(stateReadId, U16, BehavioralEffectValueKind.StateRead),
             new(firstResultId, U16, BehavioralEffectValueKind.Computed),
             new(secondResultId, U16, BehavioralEffectValueKind.Computed)],
            [new(binding.StateTargetId, U16)], [],
            [new BehavioralEffectReadState(0, binding.StateTargetId, 0, stateReadId)], paths, U16);
        return new(model, semanticHash, null);
    }

    public static string SemanticHash(IMethodSymbol method)
    {
        SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(declaration.SyntaxTree.GetText().ToString())));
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
            foreach (IOperation descendant in DescendantsAndSelf(child)) yield return descendant;
    }
}
