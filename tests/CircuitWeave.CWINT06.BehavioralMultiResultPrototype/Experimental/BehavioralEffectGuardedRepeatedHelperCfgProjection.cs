using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record BehavioralEffectGuardedRepeatedHelperCfgBinding(
    string ExactCallerSymbol,
    string CallerSemanticSha256,
    string HelperSymbol,
    string HelperSemanticSha256,
    int CurrentParameterOrdinal,
    int StepParameterOrdinal,
    int ArmedParameterOrdinal,
    string StateTargetId);

internal sealed record BehavioralEffectGuardedRepeatedHelperCfgProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? SourceSemanticSha256, string? Refusal)
{
    public bool Accepted => Model is not null;
}

/// <summary>
/// Diagnostic-only projector for one pinned short-circuit CFG with two sequential direct calls
/// to the already bound total/nonthrowing ushort helper.
/// </summary>
internal static class BehavioralEffectGuardedRepeatedHelperCfgProjection
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    public static BehavioralEffectGuardedRepeatedHelperCfgProjectionResult TryBuild(Compilation compilation,
        IMethodSymbol caller, BehavioralHelperBinding helper, BehavioralEffectGuardedRepeatedHelperCfgBinding binding)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(binding);
        BehavioralEffectGuardedRepeatedHelperCfgProjectionResult Refuse(string reason, string? hash = null) =>
            new(null, hash, reason);

        if (!caller.IsStatic || caller.IsGenericMethod || caller.IsAsync || caller.IsAbstract || caller.IsVirtual ||
            caller.IsOverride || caller.DeclaringSyntaxReferences.Length != 1 || caller.Parameters.Length != 3 ||
            caller.Parameters.Any(parameter => parameter.RefKind != RefKind.None) ||
            RoslynBehavioralScalarBuilder.ScalarType(caller.ReturnType) != U16 ||
            RoslynBehavioralScalarBuilder.ScalarType(caller.Parameters[0].Type) != U16 ||
            RoslynBehavioralScalarBuilder.ScalarType(caller.Parameters[1].Type) != Bool ||
            RoslynBehavioralScalarBuilder.ScalarType(caller.Parameters[2].Type) != Bool)
            return Refuse("Caller signature is outside the pinned ushort(ushort,bool,bool) helper profile.");
        if (binding.CurrentParameterOrdinal != 0 || binding.StepParameterOrdinal != 1 ||
            binding.ArmedParameterOrdinal != 2 || string.IsNullOrWhiteSpace(binding.StateTargetId) ||
            string.IsNullOrWhiteSpace(binding.HelperSymbol) || string.IsNullOrWhiteSpace(binding.HelperSemanticSha256))
            return Refuse("Explicit current/step/armed/helper/state-target binding is incomplete.");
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
        if (cfg.Blocks.Length != 6 || entries.Length != 1 || exits.Length != 1 || conditions.Length != 2)
            return Refuse("Guarded repeated-call projection requires exactly entry, two conditions, active, hold and exit blocks.", semanticHash);

        BasicBlock entry = entries[0], exit = exits[0];
        if (entry.Operations.Length != 0 || entry.BranchValue is not null ||
            entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
            entry.FallThroughSuccessor.Destination is not { } entryDestination)
            return Refuse("Entry must lead directly to the short-circuit step test.", semanticHash);

        BasicBlock[] stepTests = conditions.Where(block => block.BranchValue is IParameterReferenceOperation parameter &&
            SymbolEqualityComparer.Default.Equals(parameter.Parameter, caller.Parameters[binding.StepParameterOrdinal])).ToArray();
        BasicBlock[] armedTests = conditions.Where(block => block.BranchValue is IParameterReferenceOperation parameter &&
            SymbolEqualityComparer.Default.Equals(parameter.Parameter, caller.Parameters[binding.ArmedParameterOrdinal])).ToArray();
        if (stepTests.Length != 1 || armedTests.Length != 1 || stepTests[0] == armedTests[0] ||
            !ReferenceEquals(entryDestination, stepTests[0]))
            return Refuse("CFG must test the explicitly bound step parameter first and armed parameter second.", semanticHash);

        BasicBlock stepTest = stepTests[0], armedTest = armedTests[0];
        if (!IsEmptyCondition(stepTest) || !IsEmptyCondition(armedTest))
            return Refuse("Short-circuit guard blocks may contain only their directly bound parameter test.", semanticHash);

        BasicBlock? TrueDestination(BasicBlock block) => block.ConditionKind switch
        {
            ControlFlowConditionKind.WhenTrue => block.ConditionalSuccessor?.Destination,
            ControlFlowConditionKind.WhenFalse => block.FallThroughSuccessor?.Destination,
            _ => null
        };
        BasicBlock? FalseDestination(BasicBlock block) => block.ConditionKind switch
        {
            ControlFlowConditionKind.WhenTrue => block.FallThroughSuccessor?.Destination,
            ControlFlowConditionKind.WhenFalse => block.ConditionalSuccessor?.Destination,
            _ => null
        };

        BasicBlock? armedOnStep = TrueDestination(stepTest);
        BasicBlock? holdOnStep = FalseDestination(stepTest);
        BasicBlock? active = TrueDestination(armedTest);
        BasicBlock? holdOnArmed = FalseDestination(armedTest);
        if (armedOnStep is null || holdOnStep is null || active is null || holdOnArmed is null ||
            !ReferenceEquals(armedOnStep, armedTest) || !ReferenceEquals(holdOnStep, holdOnArmed) ||
            ReferenceEquals(active, holdOnStep) || active == entry || active == stepTest || active == armedTest || active == exit ||
            holdOnStep == entry || holdOnStep == stepTest || holdOnStep == armedTest || holdOnStep == exit)
            return Refuse("Step false and armed false must share hold; only step true/armed true reaches the active block.", semanticHash);

        BasicBlock hold = holdOnStep;
        if (active.Operations.Length != 2 || hold.Operations.Length != 0 ||
            active.ConditionalSuccessor is not null || hold.ConditionalSuccessor is not null ||
            active.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
            hold.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Return ||
            !ReferenceEquals(active.FallThroughSuccessor.Destination, exit) ||
            !ReferenceEquals(hold.FallThroughSuccessor.Destination, exit) || exit.Operations.Length != 0 ||
            exit.BranchValue is not null || exit.FallThroughSuccessor is not null || exit.ConditionalSuccessor is not null)
            return Refuse("Active and hold paths must directly return to the exit with no extra operations.", semanticHash);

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
            return Refuse("Active path must return the second local helper result; hold must return current state.", semanticHash);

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
            return Refuse("Bound calls must form direct SSA dataflow Next(current), then Next(firstResult).", semanticHash);

        IInvocationOperation[] calls = cfg.Blocks.SelectMany(OperationsAndBranchValues)
            .SelectMany(DescendantsAndSelf).OfType<IInvocationOperation>().ToArray();
        if (calls.Length != 2 || !ReferenceEquals(calls[0], firstCall) || !ReferenceEquals(calls[1], secondCall))
            return Refuse("Caller CFG must contain exactly two bound calls in source execution order.", semanticHash);

        const string currentId = "current.read";
        const string firstResultId = "call.first";
        const string secondResultId = "call.second";
        BehavioralEffectPath[] paths =
        [
            new("step-armed-active", [new("step", true), new("armed", true)],
                [new BehavioralHelperCall(0, helper.Symbol, helper.SemanticTextSha256,
                     BehavioralHelperFault.TotalNonThrowing, firstResultId, [currentId]),
                 new BehavioralEffectWriteState(1, binding.StateTargetId, 0, 1, firstResultId),
                 new BehavioralHelperCall(2, helper.Symbol, helper.SemanticTextSha256,
                     BehavioralHelperFault.TotalNonThrowing, secondResultId, [firstResultId]),
                 new BehavioralEffectWriteState(3, binding.StateTargetId, 1, 2, secondResultId)],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 2 }, secondResultId),
            new("step-hold", [new("step", false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, currentId),
            new("armed-hold", [new("step", true), new("armed", false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, currentId)
        ];
        BehavioralEffectTransitionPrototype model = new("diagnostic.source-guarded-repeated-helper-transition",
            [new("step", Bool, BehavioralEffectValueKind.Input),
             new("armed", Bool, BehavioralEffectValueKind.Input),
             new(currentId, U16, BehavioralEffectValueKind.StateRead),
             new(firstResultId, U16, BehavioralEffectValueKind.Computed),
             new(secondResultId, U16, BehavioralEffectValueKind.Computed)],
            [new(binding.StateTargetId, U16)], [],
            [new BehavioralEffectReadState(0, binding.StateTargetId, 0, currentId)], paths, U16);
        return new(model, semanticHash, null);

        static bool IsEmptyCondition(BasicBlock block) => block.Operations.Length == 0 &&
            block.ConditionKind is ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse &&
            block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
            block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular;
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
