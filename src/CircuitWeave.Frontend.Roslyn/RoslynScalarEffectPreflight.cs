using CircuitWeave.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Operation-level diagnostic result. Not binding admission or HWIR.</summary>
public sealed record RoslynScalarEffectResult(bool SafeSubset,
    IReadOnlyList<HwDiagnostic> Diagnostics, IReadOnlyList<string> DirectCalls);

/// <summary>
/// Narrow IOperation preflight for pure scalar methods. Refuses all operations
/// lacking an explicit hardware meaning. Full CFG, dependency-body ownership,
/// temporal semantics and RTL equivalence remain separate gates.
/// </summary>
public sealed class RoslynScalarEffectPreflight
{
    public RoslynScalarEffectResult Analyze(IMethodSymbol method, IOperation body,
        CancellationToken cancellationToken = default,
        Func<IMethodSymbol, IMethodSymbol?>? projectSourceResolver = null)
        => AnalyzeCore(method, body, cancellationToken, projectSourceResolver, false);

    internal RoslynScalarEffectResult AnalyzeCore(IMethodSymbol method, IOperation body,
        CancellationToken cancellationToken, Func<IMethodSymbol, IMethodSymbol?>? projectSourceResolver,
        bool requireBehavioralCfg)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(body);
        List<HwDiagnostic> errors = new List<HwDiagnostic>();
        SortedSet<string> calls = new SortedSet<string>(StringComparer.Ordinal);
        void Error(string code, string reason, IOperation? operation = null)
        {
            TextSpan? span = operation?.Syntax.Span;
            errors.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, reason,
                operation?.Syntax.SyntaxTree.FilePath, span?.Start, span?.Length));
        }

        if (!method.IsStatic || method.IsAsync || method.IsGenericMethod ||
            method.IsVirtual || method.IsOverride || method.IsAbstract ||
            !Scalar(method.ReturnType) || method.Parameters.Any(p =>
                p.RefKind != RefKind.None || !Scalar(p.Type)))
            Error("HWR0400", "Only static, non-generic, value-parameter scalar methods are supported.");

        // Expression-bodied helpers (e.g. Golden SignExtendWord) are analyzed
        // only when the operation is exactly the owned method expression, not an
        // arbitrary child expression that could hide effects in sibling nodes.
        bool ownedExpressionBody = method.DeclaringSyntaxReferences.Length == 1 &&
            method.DeclaringSyntaxReferences[0].GetSyntax() is MethodDeclarationSyntax
            {
                ExpressionBody: { Expression: { } expression }
            } &&
            expression.Span == body.Syntax.Span &&
            expression.SyntaxTree == body.Syntax.SyntaxTree;
        IOperation? directReturnedValue = body switch
        {
            IMethodBodyOperation { ExpressionBody: IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } value }] } } => value,
            IMethodBodyOperation { BlockBody: IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } value }] } } => value,
            IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } value }] } => value,
            _ => null
        };
        bool IsDirectPrunedRoot(IBinaryOperation candidate) =>
            ReferenceEquals(directReturnedValue, candidate) ||
            directReturnedValue is IParenthesizedOperation { Operand: { } operand } && ReferenceEquals(operand, candidate);
        RoslynScalarOperationFacts.TryGetEarlyReturnGuardSequence(body, method.ReturnType,
            out IReadOnlyList<(IConditionalOperation Guard, IOperation ReturnValue)>? earlyReturnGuards,
            out _);
        bool guardedWordDivision = RoslynScalarOperationFacts.TryGetGuardedWordDivision(body, method,
            out RoslynScalarOperationFacts.GuardedWordDivisionShape? guardedWordDivisionShape);
        bool guardedSignedInt32Division = RoslynScalarOperationFacts.TryGetGuardedSignedInt32Division(body, method,
            out RoslynScalarOperationFacts.GuardedSignedInt32DivisionShape? guardedSignedInt32DivisionShape);
        bool guardedUnsignedWordDivision = RoslynScalarOperationFacts.TryGetGuardedUnsignedWordDivision(body, method,
            out RoslynScalarOperationFacts.GuardedUnsignedWordDivisionShape? guardedUnsignedWordDivisionShape);
        bool guardedWordRemainder = RoslynScalarOperationFacts.TryGetGuardedWordRemainder(body, method,
            out RoslynScalarOperationFacts.GuardedWordRemainderShape? guardedWordRemainderShape);
        bool guardedUnsignedWordRemainder = RoslynScalarOperationFacts.TryGetGuardedUnsignedWordRemainder(body,
            method, out RoslynScalarOperationFacts.GuardedUnsignedWordRemainderShape? guardedUnsignedWordRemainderShape);
        RoslynScalarOperationFacts.TryGetBoundedScalarForLoop(body, method.ReturnType,
            out _, out _, out IForLoopOperation? boundedForLoop, out _,
            out IIncrementOrDecrementOperation? boundedForIncrement, out _, out _);
        if (boundedForLoop is null)
            RoslynScalarOperationFacts.TryGetBoundedScalarForLoopWithTwoRecurrences(body, method.ReturnType,
                out _, out _, out _, out _, out _, out boundedForLoop, out _, out boundedForIncrement,
                out _, out _, out _);
        bool tupleLocalCopy = RoslynScalarOperationFacts.TryGetScalarTupleLocalCopy(body, method, out RoslynScalarOperationFacts.TupleLocalCopyShape? tupleShape);
        bool IsSingleAssignedLocalConditionalUpdate(IConditionalOperation conditional)
        {
            if (body is not IBlockOperation { Operations.Length: 3 } block ||
                block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
                declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 1 ||
                declarations.Declarations[0].Declarators[0] is not
                    { Initializer.Value: { } initializer } declarator ||
                !ReferenceEquals(block.Operations[1], conditional) || conditional.WhenFalse is not null ||
                !RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition) ||
                !RoslynScalarOperationFacts.TryGetAssignedLocalConditionalUpdate(conditional,
                    out ILocalSymbol? target, out IReadOnlyList<ISimpleAssignmentOperation>? assignments) ||
                !SymbolEqualityComparer.Default.Equals(declarator.Symbol, target) ||
                !SymbolEqualityComparer.Default.Equals(target!.Type, method.ReturnType) ||
                !SymbolEqualityComparer.Default.Equals(initializer.Type, method.ReturnType) ||
                assignments!.Any(assignment =>
                    !SymbolEqualityComparer.Default.Equals(assignment.Value.Type, method.ReturnType)) ||
                block.Operations[2] is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
                !SymbolEqualityComparer.Default.Equals(returned.Local, target) ||
                !SymbolEqualityComparer.Default.Equals(returned.Type, method.ReturnType))
                return false;
            return true;
        }
        HashSet<IConditionalOperation> assignedLocalMergeConditionals = new(ReferenceEqualityComparer.Instance);
        HashSet<IConditionalOperation> twoLocalAssignedBranchMergeConditionals =
            new(ReferenceEqualityComparer.Instance);
        bool IsExactAssignedLocalMergeSequence()
        {
            if (body is not IBlockOperation block || block.Operations.Length is < 3 or > 5 ||
                block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
                declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 1 ||
                block.Operations[^1] is not IReturnOperation { ReturnedValue: { } returned } ||
                !SymbolEqualityComparer.Default.Equals(returned.Type, method.ReturnType)) return false;
            ILocalSymbol target = declarations.Declarations[0].Declarators[0].Symbol;
            if (!SymbolEqualityComparer.Default.Equals(target.Type, method.ReturnType) ||
                declarations.Declarations[0].Declarators[0].Initializer is { Value.Type: { } initType } &&
                !SymbolEqualityComparer.Default.Equals(initType, method.ReturnType) ||
                !RoslynScalarOperationFacts.ReferencesLocal(returned, target)) return false;
            for (int i = 1; i < block.Operations.Length - 1; i++)
            {
                if (block.Operations[i] is not IConditionalOperation conditional ||
                    conditional.WhenFalse is null ||
                    !RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition) ||
                    !RoslynScalarOperationFacts.TryGetAssignedLocalBranchMerge(conditional,
                        out ILocalSymbol? assignedTarget,
                        out IReadOnlyList<ISimpleAssignmentOperation>? whenTrue,
                        out IReadOnlyList<ISimpleAssignmentOperation>? whenFalse) ||
                    !SymbolEqualityComparer.Default.Equals(assignedTarget, target) ||
                    whenTrue!.Any(a => !SymbolEqualityComparer.Default.Equals(a.Value.Type, method.ReturnType)) ||
                    whenFalse!.Any(a => !SymbolEqualityComparer.Default.Equals(a.Value.Type, method.ReturnType)))
                    return false;
                assignedLocalMergeConditionals.Add(conditional);
            }
            return assignedLocalMergeConditionals.Count == block.Operations.Length - 2;
        }
        if (!IsExactAssignedLocalMergeSequence()) assignedLocalMergeConditionals.Clear();
        bool IsExactTwoLocalAssignedBranchMerge()
        {
            if (body is not IBlockOperation { Operations.Length: 3 } block ||
                block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
                declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 2 ||
                declarations.Declarations[0].Declarators.Any(declarator => declarator.Initializer is not null) ||
                declarations.Declarations[0].Declarators.Any(declarator =>
                    !SymbolEqualityComparer.Default.Equals(declarator.Symbol.Type, method.ReturnType)) ||
                block.Operations[1] is not IConditionalOperation conditional ||
                conditional.WhenFalse is null ||
                !RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition) ||
                !RoslynScalarOperationFacts.TryGetTwoLocalAssignedBranchMerges(conditional, out IReadOnlyList<(ILocalSymbol Target, ISimpleAssignmentOperation WhenTrue, ISimpleAssignmentOperation WhenFalse)>? merges) ||
                merges is null ||
                block.Operations[2] is not IReturnOperation { ReturnedValue: { } returned } ||
                !SymbolEqualityComparer.Default.Equals(returned.Type, method.ReturnType))
                return false;

            ILocalSymbol first = declarations.Declarations[0].Declarators[0].Symbol;
            ILocalSymbol second = declarations.Declarations[0].Declarators[1].Symbol;
            if (!merges.Any(merge => SymbolEqualityComparer.Default.Equals(merge.Target, first)) ||
                !merges.Any(merge => SymbolEqualityComparer.Default.Equals(merge.Target, second)) ||
                !RoslynScalarOperationFacts.ReferencesLocal(returned, first) ||
                !RoslynScalarOperationFacts.ReferencesLocal(returned, second))
                return false;

            twoLocalAssignedBranchMergeConditionals.Add(conditional);
            return true;
        }
        if (!IsExactTwoLocalAssignedBranchMerge()) twoLocalAssignedBranchMergeConditionals.Clear();
        HashSet<ISwitchOperation> assignedLocalSwitchMerges = new(ReferenceEqualityComparer.Instance);
        HashSet<IBranchOperation> assignedLocalSwitchBreaks = new(ReferenceEqualityComparer.Instance);
        HashSet<IBranchOperation> admittedCaseTransfers = new(ReferenceEqualityComparer.Instance);
        HashSet<IPatternCaseClauseOperation> scalarCasePatterns = new(ReferenceEqualityComparer.Instance);
        void RegisterConditionalSwitchBreaks(IOperation? operation, ISwitchOperation selection, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth) return;
            if (operation is IBlockOperation lexical)
            {
                if (Behavioral.OwnedScalarExpressions.CaseBreak(lexical, selection) is { } terminal)
                    assignedLocalSwitchBreaks.Add(terminal);
                foreach (var statement in lexical.Operations)
                    RegisterConditionalSwitchBreaks(statement, selection, depth + 1);
                return;
            }
            if (operation is not IConditionalOperation { Syntax: IfStatementSyntax, IsRef: false } condition) return;
            RegisterArm(condition.WhenTrue);
            RegisterArm(condition.WhenFalse);

            void RegisterArm(IOperation? arm)
            {
                if (Behavioral.OwnedScalarExpressions.CaseBreak(arm, selection) is { } branch)
                    assignedLocalSwitchBreaks.Add(branch);
                if (arm is IBlockOperation block)
                {
                    foreach (var statement in block.Operations)
                        RegisterConditionalSwitchBreaks(statement, selection, depth + 1);
                }
                else RegisterConditionalSwitchBreaks(arm, selection, depth + 1);
            }
        }
        bool IsExactAssignedLocalSwitchMerge()
        {
            if (!RoslynScalarOperationFacts.TryGetAssignedLocalSwitchMerge(body, method.ReturnType,
                    out _, out ISwitchOperation? switchOperation, out _,
                    out IReadOnlyList<ISimpleAssignmentOperation>? assignments, out _))
                return false;

            foreach (ISwitchCaseOperation @case in switchOperation!.Cases)
                assignedLocalSwitchBreaks.Add((IBranchOperation)@case.Body[1]);
            assignedLocalSwitchMerges.Add(switchOperation);
            return assignments!.Count == switchOperation.Cases.Length;
        }
        if (!IsExactAssignedLocalSwitchMerge())
        {
            assignedLocalSwitchMerges.Clear();
            assignedLocalSwitchBreaks.Clear();
        }
        if (body is not IBlockOperation and not IMethodBodyOperation && !ownedExpressionBody)
            Error("HWR0401", "Expected an owned block, method body, or exact expression body.");
        HashSet<IOperation> seen = new HashSet<IOperation>(ReferenceEqualityComparer.Instance);
        Dictionary<ILocalSymbol, IArrayCreationOperation> tables = new(SymbolEqualityComparer.Default);
        Dictionary<ILocalSymbol, (IArrayCreationOperation Creation, int MinimumLength)> boundedZeroArrays =
            new(SymbolEqualityComparer.Default);
        HashSet<ILocalSymbol> boundedRectangularArrays = new(SymbolEqualityComparer.Default);
        RoslynScalarOperationFacts.TryGetCheckedLocalArithmeticMerge(body,
            out var checkedMergeBranch, out var checkedMergeUpdates);
        bool IsCheckedMergeUpdate(IOperation update) => checkedMergeUpdates.Any(statement =>
            ReferenceEquals(RoslynScalarOperationFacts.UnwrapCheckedLocalUpdate(statement), update));

        void Visit(IOperation operation)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(operation)) return;
            if (operation.Kind == OperationKind.Invalid)
                Error("HWR0401", $"Invalid Roslyn operation: {operation.Kind}.", operation);
            switch (operation)
            {
                case ILocalFunctionOperation localFunction when requireBehavioralCfg &&
                    ImmediateStaticDelegate.IsOwnedLocalDeclaration(localFunction, body, cancellationToken):
                    // The owned call-closure pass analyzes the declaration body
                    // independently. Its syntax is not executable at this site.
                    return;
                case IMethodBodyOperation:
                case IBlockOperation:
                case IVariableDeclarationGroupOperation:
                case IVariableDeclarationOperation:
                case IVariableInitializerOperation:
                case IReturnOperation:
                case IArgumentOperation:
                case IExpressionStatementOperation:
                case IParenthesizedOperation:
                    break;
                case IBranchOperation branch:
                    if (!assignedLocalSwitchBreaks.Contains(branch) && !admittedCaseTransfers.Contains(branch))
                        Error("HWR0401", "Expected a section or conditional exit targeting the admitted scalar switch.", operation);
                    break;
                case IForLoopOperation loop:
                    if (!ReferenceEquals(loop, boundedForLoop))
                        Error("HWR0410", "Only the exact bounded static for-loop scalar recurrence is supported.", operation);
                    break;
                case ILoopOperation:
                    Error("HWR0410", "Only the exact bounded static for-loop scalar recurrence is supported.", operation);
                    break;
                case IIncrementOrDecrementOperation increment:
                    if (requireBehavioralCfg && increment is
                        { IsChecked: true, Parent: IExpressionStatementOperation or IReturnOperation } &&
                        (RoslynScalarOperationFacts.IsSafeCheckedLocalArithmetic(increment) || IsCheckedMergeUpdate(increment)))
                        break;
                    if (requireBehavioralCfg && increment is
                        {
                            Parent: IExpressionStatementOperation, OperatorMethod: null,
                            IsChecked: false, IsLifted: false,
                            Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } } updatedLocal
                        } && RoslynScalarOperationFacts.IsIntegral(updatedLocal.Type) &&
                        SymbolEqualityComparer.Default.Equals(increment.Type, updatedLocal.Local.Type))
                        break;
                    if (!ReferenceEquals(increment, boundedForIncrement))
                        Error("HWR0410", "Expected a supported standalone integer local update, a proven checked update returned directly, or a proven loop increment.", operation);
                    break;
                case ISwitchExpressionOperation selection when requireBehavioralCfg:
                    if (!Behavioral.BehavioralScalarExpressionLowerer.SupportsScalarSwitch(selection))
                        Error("HWR0409", "Expected one to four pure scalar patterns and a final unguarded discard.", selection);
                    Visit(selection.Value);
                    foreach (var arm in selection.Arms)
                    {
                        if (arm.Guard is { } guard) Visit(guard);
                        Visit(arm.Value);
                    }
                    return;
                case ISwitchExpressionOperation switchExpression:
                    if (!RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitch(switchExpression,
                            method.ReturnType, out _))
                        Error("HWR0409",
                            "Only a scalar switch expression with one to four distinct exact integral constants followed by a final discard, no guards, and exact scalar return types is supported.",
                            operation);
                    break;
                case ISwitchOperation switchStatement:
                    if (requireBehavioralCfg &&
                        Behavioral.OwnedScalarExpressions.SwitchSections(switchStatement, out var caseTransfers) is { } sections)
                    {
                        admittedCaseTransfers.UnionWith(caseTransfers);
                        foreach (var section in sections)
                        {
                            foreach (var label in section.Labels.OfType<IPatternCaseClauseOperation>())
                                scalarCasePatterns.Add(label);
                            foreach (var statement in section.Statements)
                                RegisterConditionalSwitchBreaks(statement, switchStatement, 2);
                            if (section.Exit is IBranchOperation exit) assignedLocalSwitchBreaks.Add(exit);
                        }
                        break;
                    }
                    if (!RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitchStatement(
                            switchStatement, method.ReturnType, out _, out _) &&
                        !assignedLocalSwitchMerges.Contains(switchStatement))
                        Error("HWR0409",
                            requireBehavioralCfg
                                ? "Expected a bounded scalar switch with pure guards and supported section exits, including acyclic terminal case transfers."
                                : "Expected a bounded integral direct-return or single-local switch with a final default.",
                            operation);
                    break;
                case IPatternCaseClauseOperation patternCase when scalarCasePatterns.Contains(patternCase):
                    // SwitchSections validated the constant-only pattern against the selector type.
                    // The guard is executable and must pass the ordinary effect checks.
                    if (patternCase.Guard is { } caseGuard) Visit(caseGuard);
                    return;
                case ISwitchCaseOperation:
                case ICaseClauseOperation:
                case ISwitchExpressionArmOperation:
                case IDiscardPatternOperation:
                    break;
                case IIsPatternOperation match when requireBehavioralCfg:
                    // The pattern tree admits only comparisons against compile-time constants.
                    // Visit the input normally so its effects cannot be hidden by the pattern.
                    if (!Behavioral.BehavioralScalarExpressionLowerer.SupportsScalarPattern(match))
                        Error("HWR0409", "Expected an exact scalar constant or relational pattern without bindings.", match);
                    Visit(match.Value);
                    return;
                case IConstantPatternOperation constantPattern:
                    if (!RoslynScalarOperationFacts.IsIntegral(constantPattern.Value.Type) ||
                        !constantPattern.Value.ConstantValue.HasValue)
                        Error("HWR0409", "Switch constant pattern must be a built-in integral constant.", operation);
                    break;
                case IConditionalOperation conditional:
                    // The owned SSA builder proves joins and all return paths. Visit both
                    // arms below so this exemption never skips checking their effects.
                    if (requireBehavioralCfg && conditional.Syntax is IfStatementSyntax &&
                        conditional.Condition.Type?.SpecialType == SpecialType.System_Boolean)
                        break;
                    bool directIfReturn = conditional.Syntax is IfStatementSyntax &&
                        Scalar(method.ReturnType) &&
                        RoslynScalarOperationFacts.TryGetDirectIfReturnTree(conditional,
                            method.ReturnType, out _, out _);
                    bool scalarConditional = conditional.WhenFalse is not null &&
                        Scalar(conditional.Type) &&
                        SymbolEqualityComparer.Default.Equals(conditional.WhenTrue.Type, conditional.Type) &&
                        SymbolEqualityComparer.Default.Equals(conditional.WhenFalse.Type, conditional.Type);
                    bool assignedLocalMerge = conditional.Syntax is IfStatementSyntax &&
                        (assignedLocalMergeConditionals.Contains(conditional) ||
                         twoLocalAssignedBranchMergeConditionals.Contains(conditional) ||
                         ReferenceEquals(checkedMergeBranch, conditional));
                    bool assignedLocalConditionalUpdate = conditional.Syntax is IfStatementSyntax &&
                        IsSingleAssignedLocalConditionalUpdate(conditional);
                    bool earlyReturn = earlyReturnGuards?.Any(guard =>
                        ReferenceEquals(conditional, guard.Guard)) == true;
                    earlyReturn |= guardedWordDivision &&
                        (ReferenceEquals(conditional, guardedWordDivisionShape!.DivideByZeroGuard) ||
                         ReferenceEquals(conditional, guardedWordDivisionShape.OverflowGuard));
                    earlyReturn |= guardedSignedInt32Division &&
                        (ReferenceEquals(conditional, guardedSignedInt32DivisionShape!.DivideByZeroGuard) ||
                         ReferenceEquals(conditional, guardedSignedInt32DivisionShape.OverflowGuard));
                    earlyReturn |= guardedUnsignedWordDivision &&
                        ReferenceEquals(conditional, guardedUnsignedWordDivisionShape!.DivideByZeroGuard);
                    earlyReturn |= guardedWordRemainder &&
                        (ReferenceEquals(conditional, guardedWordRemainderShape!.RemainderByZeroGuard) ||
                         ReferenceEquals(conditional, guardedWordRemainderShape.OverflowGuard));
                    earlyReturn |= guardedUnsignedWordRemainder &&
                        ReferenceEquals(conditional, guardedUnsignedWordRemainderShape!.RemainderByZeroGuard);
                    if ((conditional.WhenFalse is null && !earlyReturn && !assignedLocalConditionalUpdate) ||
                        (!earlyReturn && !RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition, requireBehavioralCfg)) ||
                        (!directIfReturn && !scalarConditional && !assignedLocalMerge &&
                            !assignedLocalConditionalUpdate && !earlyReturn))
                        Error("HWR0407", "Only scalar conditional expressions or depth-five direct if/else return trees selected by built-in scalar comparisons or pure Boolean selector expressions are supported.", operation);
                    break;
                case IBinaryOperation shortCircuit when
                    shortCircuit.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr:
                    if (!RoslynScalarOperationFacts.IsPureShortCircuitBoolean(shortCircuit, requireBehavioralCfg) &&
                        !(guardedWordDivision && ReferenceEquals(shortCircuit,
                              guardedWordDivisionShape!.OverflowGuard.Condition)) &&
                        !(guardedSignedInt32Division && ReferenceEquals(shortCircuit,
                              guardedSignedInt32DivisionShape!.OverflowGuard.Condition)) &&
                        !(guardedWordRemainder && ReferenceEquals(shortCircuit,
                              guardedWordRemainderShape!.OverflowGuard.Condition)) &&
                        !(RoslynScalarOperationFacts.TryGetPrunedConstantShortCircuit(shortCircuit,
                              out IBinaryOperation pruned, out _) && ReferenceEquals(pruned, shortCircuit) &&
                          IsDirectPrunedRoot(shortCircuit)))
                        Error("HWR0405", "Short-circuit operands must be pure built-in Boolean expressions with supported, non-faulting scalar computations.", operation);
                    break;
                // Only behavioral lowering consumes these immutable bindings. The
                // direct path still rejects allocations and non-scalar locals.
                case IVariableDeclaratorOperation zeroArray when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryLocalBoundedZeroArray(zeroArray, method, cancellationToken,
                        out var zeroCreation, out int minimumLength) &&
                    boundedZeroArrays.TryAdd(zeroArray.Symbol, (zeroCreation, minimumLength)):
                    if (zeroCreation.DimensionSizes.Length != 1)
                        Error("HWR0402", "A bounded zero-array local must have exactly one dimension.", operation);
                    else
                        Visit(zeroCreation.DimensionSizes[0]);
                    return;
                case IVariableDeclaratorOperation rectangularArray when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryLocalBoundedRectangularArray(rectangularArray, method,
                        cancellationToken, out var rectangularCreation) &&
                    boundedRectangularArrays.Add(rectangularArray.Symbol):
                    foreach (IOperation extent in rectangularCreation.DimensionSizes) Visit(extent);
                    return;
                case IVariableDeclaratorOperation table when requireBehavioralCfg &&
                    table.Symbol.Type is IArrayTypeSymbol &&
                    Behavioral.OwnedConstantLookup.TryLocalTable(table, method, cancellationToken, out var creation) &&
                    tables.TryAdd(table.Symbol, creation):
                    return;
                case IPropertyReferenceOperation or IInvocationOperation when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryEmptyArrayQuery(operation, out _):
                    return;
                case IPropertyReferenceOperation or IInvocationOperation when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryBoundedArrayQuery(operation, out var localZeroReceiver, out _) &&
                    localZeroReceiver is ILocalReferenceOperation localZeroArray &&
                    boundedZeroArrays.ContainsKey(localZeroArray.Local):
                    return;
                case IPropertyReferenceOperation or IInvocationOperation when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryBoundedArrayQuery(operation, out var localRectangularReceiver, out _) &&
                    localRectangularReceiver is ILocalReferenceOperation localRectangularArray &&
                    boundedRectangularArrays.Contains(localRectangularArray.Local):
                    return;
                case IArrayElementReferenceOperation localZeroRead when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.Unwrap(localZeroRead.ArrayReference) is ILocalReferenceOperation localZeroReadArray &&
                    boundedZeroArrays.TryGetValue(localZeroReadArray.Local, out var zeroReadBinding) &&
                    Behavioral.OwnedConstantLookup.TryBoundedZeroIndex(localZeroRead, zeroReadBinding.MinimumLength,
                        cancellationToken):
                    foreach (IOperation index in localZeroRead.Indices) Visit(index);
                    return;
                case IArrayElementReferenceOperation localRectangularRead when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.Unwrap(localRectangularRead.ArrayReference) is ILocalReferenceOperation localRectangularReadArray &&
                    boundedRectangularArrays.Contains(localRectangularReadArray.Local):
                    foreach (IOperation index in localRectangularRead.Indices) Visit(index);
                    return;
                case IPropertyReferenceOperation or IInvocationOperation when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryFreshBoundedQuery(operation, cancellationToken,
                        out IOperation freshExtent, out _):
                    Visit(freshExtent);
                    return;
                case IPropertyReferenceOperation or IInvocationOperation when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryFreshBoundedRectangularQuery(operation, cancellationToken,
                        out var freshRectangularExtents, out _, out _):
                    foreach (IOperation extent in freshRectangularExtents) Visit(extent);
                    return;
                case IArrayElementReferenceOperation freshRectangularRead when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryFreshBoundedRectangularRead(freshRectangularRead,
                        cancellationToken, out var freshReadExtents):
                    foreach (IOperation extent in freshReadExtents) Visit(extent);
                    foreach (IOperation index in freshRectangularRead.Indices) Visit(index);
                    return;
                case IArrayElementReferenceOperation freshRead when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryFreshBoundedRead(freshRead, cancellationToken,
                        out IOperation freshReadExtent):
                    Visit(freshReadExtent);
                    foreach (IOperation index in freshRead.Indices) Visit(index);
                    return;
                case IArrayElementReferenceOperation jagged when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryJaggedRead(jagged, tables, cancellationToken, out var rows, out _, out _):
                    Visit(rows.Index);
                    Visit(jagged.Indices[0]);
                    return;
                case IPropertyReferenceOperation or IInvocationOperation when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryRowQuery(operation, tables, cancellationToken, out var selectedRows):
                    Visit(selectedRows.Index);
                    return;
                case IArrayElementReferenceOperation lookup when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryBind(lookup, tables, out _, out _, out _, out _, cancellationToken):
                    foreach (var coordinate in lookup.Indices) Visit(coordinate);
                    return;
                case IPropertyReferenceOperation size when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryBindLength(size, tables, out _):
                case IInvocationOperation dimension when requireBehavioralCfg &&
                    Behavioral.OwnedConstantLookup.TryBindDimension(dimension, tables, out _):
                    return;
                case IVariableDeclaratorOperation variable:
                    if (!(tupleLocalCopy && (SymbolEqualityComparer.Default.Equals(variable.Symbol, tupleShape!.Original) ||
                                              SymbolEqualityComparer.Default.Equals(variable.Symbol, tupleShape.Copy))) && !Scalar(variable.Symbol.Type) ||
                        variable.Symbol.IsConst && !variable.Symbol.HasConstantValue ||
                        variable.Symbol.RefKind != RefKind.None)
                        Error("HWR0402", "Only initialized scalar locals and scalar compile-time constants are supported.", operation);
                    break;
                case ICompoundAssignmentOperation compound when requireBehavioralCfg:
                    if (RoslynScalarOperationFacts.IsSafeCheckedLocalArithmetic(compound)) break;
                    if (IsCheckedMergeUpdate(compound)) break;
                    if (RoslynScalarOperationFacts.IsSafeCheckedConstantCompoundDivisionOrRemainder(compound) &&
                        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false })
                        break;
                    if (RoslynScalarOperationFacts.TryGetSafeCheckedCompoundArithmeticIdentity(compound, out _) &&
                        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false })
                        break;
                    if ((RoslynScalarOperationFacts.IsSafeCheckedBooleanCompoundBitwise(compound) ||
                         RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(compound)) &&
                        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false })
                        break;
                    if (RoslynScalarOperationFacts.IsSafeConstantCompoundDivisionOrRemainder(compound) &&
                        compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None, Local.IsConst: false })
                        break;
                    if (compound.Parent is IExpressionStatementOperation &&
                        compound.Target is ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } } &&
                        (Behavioral.BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(compound) ||
                         Behavioral.BehavioralScalarExpressionLowerer.SupportsSignedPowerOfTwoCompoundDivision(compound) ||
                         Behavioral.BehavioralScalarExpressionLowerer.SupportsCompoundShift(compound) ||
                         Behavioral.BehavioralScalarExpressionLowerer.SupportsNarrowCompoundAssignment(compound)))
                        break;
                    if (compound.Target is not ILocalReferenceOperation { Local.RefKind: RefKind.None } ||
                        compound.OperatorMethod is not null || compound.IsChecked || compound.IsLifted ||
                        !compound.InConversion.IsIdentity || !compound.OutConversion.IsIdentity ||
                        compound.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                            BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) ||
                        !SymbolEqualityComparer.Default.Equals(compound.Target.Type, compound.Value.Type))
                        Error("HWR0402", compound.IsChecked &&
                            compound.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply)
                            ? "Checked arithmetic update requires a supported local type and a contiguous chain from a definition of that local with every result proven to fit storage."
                            : "Expected a supported local update with exact operands or supported integer promotion.", operation);
                    break;
                case ISimpleAssignmentOperation assignment:
                    if (tupleLocalCopy && tupleShape!.Updates.Any(update => ReferenceEquals(assignment.Value, update.AssignmentValue))) break;
                    if (assignment.Target is not ILocalReferenceOperation localTarget ||
                        assignment.IsRef || !Scalar(localTarget.Type) ||
                        !SymbolEqualityComparer.Default.Equals(localTarget.Type, assignment.Value.Type))
                        Error("HWR0402", "Only exact-type assignments to scalar locals are supported.", operation);
                    break;
                case IInvocationOperation invocation:
                    IMethodSymbol exactTarget = null!;
                    bool immediate = requireBehavioralCfg &&
                        (ImmediateStaticDelegate.TryResolve(invocation, out exactTarget) ||
                         ImmediateStaticDelegate.TryResolveDirectLocal(invocation, out exactTarget)) &&
                        SymbolEqualityComparer.Default.Equals(exactTarget.ContainingAssembly, method.ContainingAssembly);
                    IMethodSymbol referencedTarget = immediate ? exactTarget! : invocation.TargetMethod;
                    IMethodSymbol? target = SymbolEqualityComparer.Default.Equals(
                        referencedTarget.ContainingAssembly, method.ContainingAssembly)
                        ? referencedTarget : projectSourceResolver?.Invoke(referencedTarget);
                    if (target is null || target.MethodKind == MethodKind.LocalFunction && !immediate ||
                        !target.IsStatic || target.IsVirtual || target.IsAbstract ||
                        target.IsGenericMethod || target.IsExtern ||
                        target.DeclaringSyntaxReferences.Length != 1 ||
                        !Scalar(target.ReturnType) ||
                        target.Parameters.Any(p => !Scalar(p.Type) || p.RefKind != RefKind.None))
                        Error("HWR0403", "Call is not a single source-owned static scalar method.", operation);
                    else
                        calls.Add(target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                    if (immediate)
                    {
                        foreach (var argument in invocation.Arguments)
                            Visit(argument);
                        return;
                    }
                    break;
                case IConversionOperation conversion:
                    if (tupleLocalCopy && tupleShape!.Updates.Any(update => ReferenceEquals(conversion, update.AssignmentValue))) break;
                    if (requireBehavioralCfg && conversion.Operand is IDefaultValueOperation { Type: null } &&
                        conversion.Conversion.Exists && !conversion.Conversion.IsUserDefined &&
                        conversion.OperatorMethod is null && !conversion.IsChecked && Scalar(conversion.Type))
                        return;
                    bool safeBuiltInConversion = Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                        conversion, out _, out _, out _);
                    if (!conversion.Conversion.Exists || conversion.OperatorMethod is not null ||
                        conversion.Conversion.IsUserDefined ||
                        !conversion.Conversion.IsIdentity && !conversion.Conversion.IsNumeric &&
                        !Behavioral.BehavioralScalarOperationRules.IsImplicitIntegerLiteral(conversion) ||
                        !Scalar(conversion.Operand.Type) || !Scalar(conversion.Type) ||
                        conversion.IsChecked && !safeBuiltInConversion &&
                        !RoslynScalarOperationFacts.IsScalarIdentityConversion(conversion))
                        Error("HWR0404", "Conversion must use supported built-in scalar types. Checked conversion also requires a range that fits the destination.", operation);
                    break;
                case IUnaryOperation unary:
                    if (RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary) ||
                        RoslynScalarOperationFacts.IsSafeCheckedNegation(unary))
                        break;
                    if (RoslynScalarOperationFacts.IsSafeCheckedBooleanNot(unary))
                        break;
                    // Only primitive width-preserving integer unary semantics and
                    // built-in bool negation or same-type unary plus; user-defined
                    // operators have no qualified fault model.
                    bool integerUnary = unary.OperatorKind is (UnaryOperatorKind.Minus or UnaryOperatorKind.BitwiseNegation) &&
                        Word32Or64(unary.Operand.Type);
                    bool sameTypeScalarPlus = unary.OperatorKind == UnaryOperatorKind.Plus &&
                        Scalar(unary.Operand.Type) && Scalar(unary.Type);
                    bool booleanNot = unary.OperatorKind == UnaryOperatorKind.Not &&
                        unary.Operand.Type?.SpecialType == SpecialType.System_Boolean &&
                        unary.Type?.SpecialType == SpecialType.System_Boolean;
                    if ((!integerUnary && !sameTypeScalarPlus && !booleanNot) || unary.OperatorMethod is not null ||
                        unary.IsChecked || unary.IsLifted ||
                        !SymbolEqualityComparer.Default.Equals(unary.Operand.Type, unary.Type))
                        Error("HWR0408", "Unsupported, checked or width-changing unary operation.", operation);
                    break;
                case IBinaryOperation binary:
                    if (RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(binary, out _))
                        break;
                    if (RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(binary, out _))
                        break;
                    if (RoslynScalarOperationFacts.IsSafeConstantDivisionOrRemainder(binary))
                        break;
                    if (RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(binary))
                        break;
                    if (RoslynScalarOperationFacts.TryGetSafeCheckedArithmeticIdentity(binary, out _) ||
                        RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary))
                        break;
                    if (RoslynScalarOperationFacts.IsSafeCheckedBooleanBitwise(binary) ||
                        RoslynScalarOperationFacts.IsSafeCheckedIntegralBitwise(binary))
                        break;
                    if (RoslynScalarOperationFacts.IsSafeCheckedComparison(binary))
                        break;
                    if (Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(binary))
                        break;
                    if (binary.OperatorKind == BinaryOperatorKind.Remainder && guardedWordRemainder &&
                        ReferenceEquals(binary, guardedWordRemainderShape!.Remainder) &&
                        binary.OperatorMethod is null && !binary.IsChecked && !binary.IsLifted &&
                        binary.Type?.SpecialType == SpecialType.System_Int32 &&
                        binary.LeftOperand.Type?.SpecialType == SpecialType.System_Int32 &&
                        binary.RightOperand.Type?.SpecialType == SpecialType.System_Int32)
                        break;
                    if (binary.OperatorKind == BinaryOperatorKind.Remainder && guardedUnsignedWordRemainder &&
                        ReferenceEquals(binary, guardedUnsignedWordRemainderShape!.Remainder) &&
                        binary.OperatorMethod is null && !binary.IsChecked && !binary.IsLifted &&
                        binary.Type?.SpecialType == SpecialType.System_UInt32 &&
                        binary.LeftOperand.Type?.SpecialType == SpecialType.System_UInt32 &&
                        binary.RightOperand.Type?.SpecialType == SpecialType.System_UInt32)
                        break;
                    if (binary.OperatorKind == BinaryOperatorKind.Divide && guardedUnsignedWordDivision &&
                        ReferenceEquals(binary, guardedUnsignedWordDivisionShape!.Division) &&
                        binary.OperatorMethod is null && !binary.IsChecked && !binary.IsLifted &&
                        binary.Type?.SpecialType == SpecialType.System_UInt32 &&
                        binary.LeftOperand.Type?.SpecialType == SpecialType.System_UInt32 &&
                        binary.RightOperand.Type?.SpecialType == SpecialType.System_UInt32)
                        break;
                    if (binary.OperatorKind == BinaryOperatorKind.Divide && guardedWordDivision &&
                        ReferenceEquals(binary, guardedWordDivisionShape!.Division) &&
                        binary.OperatorMethod is null && !binary.IsChecked && !binary.IsLifted &&
                        binary.Type?.SpecialType == SpecialType.System_Int32 &&
                        binary.LeftOperand.Type?.SpecialType == SpecialType.System_Int32 &&
                        binary.RightOperand.Type?.SpecialType == SpecialType.System_Int32)
                        break;
                    if (binary.OperatorKind == BinaryOperatorKind.Divide && guardedSignedInt32Division &&
                        ReferenceEquals(binary, guardedSignedInt32DivisionShape!.Division) &&
                        binary.OperatorMethod is null && !binary.IsChecked && !binary.IsLifted &&
                        binary.Type?.SpecialType == SpecialType.System_Int32 &&
                        binary.LeftOperand.Type?.SpecialType == SpecialType.System_Int32 &&
                        binary.RightOperand.Type?.SpecialType == SpecialType.System_Int32)
                        break;
                    if (binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
                    {
                        if (!RoslynScalarOperationFacts.IsPureShortCircuitBoolean(binary) &&
                            !(guardedWordDivision && ReferenceEquals(binary,
                                  guardedWordDivisionShape!.OverflowGuard.Condition)) &&
                            !(guardedSignedInt32Division && ReferenceEquals(binary,
                                  guardedSignedInt32DivisionShape!.OverflowGuard.Condition)))
                            Error("HWR0405", "Short-circuit operands must be pure built-in Boolean expressions with supported, non-faulting scalar computations.", operation);
                        break;
                    }
                    if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual)
                    {
                        if (binary.OperatorMethod is not null || binary.IsChecked || binary.IsLifted ||
                            binary.Type?.SpecialType != SpecialType.System_Boolean ||
                            !Scalar(binary.LeftOperand.Type) ||
                            !SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.RightOperand.Type))
                            Error("HWR0405", "Only built-in equality or relational comparison between equal-width scalar operands is supported.", operation);
                        break;
                    }
                    bool isShift = binary.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift;
                    bool isSignedUnsignedRightShift = binary.OperatorKind == BinaryOperatorKind.UnsignedRightShift &&
                        binary.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64;
                    bool hasImplicitSmallIntegerPromotion = binary.LeftOperand is IConversionOperation
                        { IsImplicit: true } promoted &&
                        promoted.Operand.Type?.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or
                            SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Char;
                    bool allowedArithmetic = binary.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply
                        or BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr);
                    if (binary.OperatorMethod is not null || binary.IsChecked || binary.IsLifted ||
                        !Scalar(binary.LeftOperand.Type) || !Scalar(binary.RightOperand.Type) ||
                        !Scalar(binary.Type) ||
                        !SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) ||
                        (isShift
                            ? !Word32Or64(binary.Type) ||
                                binary.RightOperand.Type?.SpecialType != SpecialType.System_Int32 ||
                                (binary.OperatorKind == BinaryOperatorKind.UnsignedRightShift &&
                                    (!isSignedUnsignedRightShift || hasImplicitSmallIntegerPromotion))
                            : !allowedArithmetic ||
                                !SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type)))
                        Error("HWR0405", "Unsupported, checked, overloaded or width-changing binary/shift operation.", operation);
                    break;
                case ILocalReferenceOperation local:
                    if (!Scalar(local.Type) && !(tupleLocalCopy &&
                        (SymbolEqualityComparer.Default.Equals(local.Local, tupleShape!.Original) ||
                         SymbolEqualityComparer.Default.Equals(local.Local, tupleShape.Copy))))
                        Error("HWR0402", "Non-scalar local reference.", operation);
                    break;
                case IParameterReferenceOperation parameter:
                    if (!Scalar(parameter.Type))
                        Error("HWR0400", "Non-scalar parameter reference.", operation);
                    break;
                case IFieldReferenceOperation field:
                    // A C# const is substituted by Roslyn as a compile-time value. The
                    // referenced metadata assembly is already byte-pinned by the input
                    // snapshot; admitting it does not create a runtime field read.
                    if (tupleLocalCopy && (ReferenceEquals(field, tupleShape!.ReturnedField) ||
                        tupleShape.Updates.Any(update => update.Replacement is { } replacement &&
                            replacement.Elements.Any(element => ReferenceEquals(element, field))))) break;
                    if (!field.Field.IsConst || !field.Field.IsStatic || !field.Field.HasConstantValue ||
                        field.Instance is not null || !Scalar(field.Type))
                        Error("HWR0407", "Only static compile-time scalar constants are supported.", operation);
                    break;
                case ITupleOperation tuple:
                    if (!tupleLocalCopy || (!ReferenceEquals(tuple, tupleShape!.Initializer) &&
                                             !tupleShape.Updates.Any(update => ReferenceEquals(tuple, update.Replacement))))
                        Error("HWR0402", "Only the exact supported scalar tuple local copy shape is supported.", operation);
                    break;
                case IDefaultValueOperation scalarDefault when requireBehavioralCfg && Scalar(scalarDefault.Type):
                    break;
                case ILiteralOperation literal:
                    if (!Scalar(literal.Type))
                        Error("HWR0406", "Non-scalar literal.", operation);
                    break;
                default:
                    Error("HWR0407", $"Unsupported C# operation '{operation.Kind}'.", operation);
                    break;
            }
            if (operation is IConditionalOperation constantIf &&
                constantIf.Syntax is IfStatementSyntax &&
                constantIf.Condition.ConstantValue is { HasValue: true, Value: bool conditionValue } &&
                constantIf.WhenFalse is not null &&
                RoslynScalarOperationFacts.TryGetDirectIfReturnTree(constantIf, method.ReturnType,
                    out _, out _))
            {
                // A direct if/else return with Roslyn-proven Boolean condition
                // has one unreachable arm. Preflight only the condition and
                // reachable arm, matching frontend lowering and C# semantics.
                Visit(constantIf.Condition);
                Visit(conditionValue ? constantIf.WhenTrue : constantIf.WhenFalse);
                return;
            }
            if (operation is IBinaryOperation constantShortCircuit &&
                RoslynScalarOperationFacts.TryGetPrunedConstantShortCircuit(constantShortCircuit,
                    out IBinaryOperation prunedShortCircuit, out _) &&
                ReferenceEquals(prunedShortCircuit, constantShortCircuit) &&
                IsDirectPrunedRoot(constantShortCircuit))
            {
                // Admission separately proves that Roslyn's CFG places every
                // executable RHS operation only in the unreachable branch.
                Visit(constantShortCircuit.LeftOperand);
                return;
            }
            foreach (IOperation child in operation.ChildOperations)
                Visit(child);
        }
        Visit(body);
        return new(errors.Count == 0, errors.ToArray(), calls.ToArray());
    }

    private static bool Word32Or64(ITypeSymbol? type) =>
        type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32
            or SpecialType.System_Int64 or SpecialType.System_UInt64;

    private static bool Scalar(ITypeSymbol? symbol) =>
        symbol?.SpecialType is SpecialType.System_UInt32 or SpecialType.System_Int32
            or SpecialType.System_UInt64 or SpecialType.System_Int64
            or SpecialType.System_UInt16 or SpecialType.System_Int16
            or SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Char
            or SpecialType.System_Boolean;
}
