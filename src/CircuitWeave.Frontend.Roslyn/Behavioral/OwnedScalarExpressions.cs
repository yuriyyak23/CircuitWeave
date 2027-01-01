using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class OwnedScalarExpressions
{
    internal const int MaxLocalSteps = 16;

    // Keep the entire block so even an unused initializer is visited in source order.
    internal static IOperation? SubstitutionBody(IOperation? body, IMethodSymbol method,
        CancellationToken token = default)
    {
        if (ReturnedValue(body) is { } single)
            return SymbolEqualityComparer.Default.Equals(single.Type, method.ReturnType) ? single : null;
        if (!method.IsStatic || method.ReturnsByRef || method.ReturnsByRefReadonly ||
            body is not IBlockOperation block || block.Operations.IsDefaultOrEmpty ||
            block.Operations.Length > MaxLocalSteps + 1)
            return null;
        HashSet<ILocalSymbol> declared = new(SymbolEqualityComparer.Default);
        int remaining = MaxLocalSteps;
        for (int i = 0; i < block.Operations.Length - 1; i++)
        {
            if (block.Operations[i] is ILocalFunctionOperation localFunction &&
                ImmediateStaticDelegate.IsOwnedLocalDeclaration(localFunction, block, token))
                continue;
            if (block.Operations[i] is IBlockOperation lexical)
            {
                if (IsScopedReturnGuard(lexical))
                    return PlanGuardSequence(block, i, method, declared, ref remaining) is not null ? block : null;
                if (PlanLocalScope(lexical, method, declared, ref remaining) is null) return null;
                continue;
            }
            if (block.Operations[i] is ISwitchOperation selection)
            {
                if (HasSwitchReturn(selection))
                    return PlanGuardSequence(block, i, method, declared, ref remaining) is not null ? block : null;
                if (PlanSwitch(selection, method, declared, ref remaining, 1) is null) return null;
                continue;
            }
            if (block.Operations[i] is IConditionalOperation branch)
            {
                if (IsReturnGuard(branch))
                    return PlanGuardSequence(block, i, method, declared, ref remaining) is not null ? block : null;
                if (PlanChoice(branch, method, ref remaining) is not { } choice ||
                    choice.Targets.Any(local => !declared.Contains(local))) return null;
                continue;
            }
            if (block.Operations[i] is IExpressionStatementOperation statement)
            {
                var target = UpdateTarget(statement.Operation);
                if (--remaining < 0 || target is null || !declared.Contains(target.Local)) return null;
                continue;
            }
            if (!DeclareGroup(block.Operations[i], method, declared, ref remaining, false, token)) return null;
        }
        if (block.Operations[^1] is IReturnOperation { ReturnedValue: { } result })
            return SymbolEqualityComparer.Default.Equals(result.Type, method.ReturnType) ? block : null;
        return (block.Operations[^1] is IConditionalOperation or ISwitchOperation or IBlockOperation) &&
            PlanGuardSequence(block, block.Operations.Length - 1, method, declared, ref remaining) is not null
            ? block : null;
    }

    internal sealed record LocalChoice(IConditionalOperation Branch, IReadOnlyList<ILocalSymbol> Targets,
        IReadOnlyList<LocalStep> Yes, IReadOnlyList<LocalStep> No);
    internal sealed record LocalStep(IOperation Operation, LocalChoice? Nested = null, LocalSwitch? Switch = null,
        IReadOnlyList<LocalStep>? Scope = null);
    internal sealed record SwitchSection(IReadOnlyList<ICaseClauseOperation> Labels, bool HasDefault,
        IOperation Exit, IReadOnlyList<IOperation> Statements);
    internal abstract record SectionPoint(PartialArm Prefix, IOperation Source);
    internal sealed record BreakPoint(PartialArm Prefix, IConditionalOperation Guard, bool OnTrue,
        IReadOnlyList<LocalStep> Taken, IReadOnlyList<LocalStep> Continuing) : SectionPoint(Prefix, Guard);
    internal sealed record NestedBreakPoint(PartialArm Prefix, IConditionalOperation Guard,
        SectionBody Yes, SectionBody No) : SectionPoint(Prefix, Guard);
    internal sealed record ScopedSectionPoint(PartialArm Prefix, IBlockOperation Block,
        SectionBody Body) : SectionPoint(Prefix, Block);
    internal sealed record NestedSwitchPoint(PartialArm Prefix, ISwitchOperation Selection,
        LocalSwitch Plan) : SectionPoint(Prefix, Selection);
    internal sealed record SectionBody(IReadOnlyList<SectionPoint> Breaks, PartialArm Tail,
        bool EndsInBreak = false, IOperation? ReturnedValue = null)
    {
        // A nested point can close every path without a direct break in this body.
        internal bool CanContinue => !EndsInBreak && ReturnedValue is null && Breaks.All(point => point switch
        {
            NestedBreakPoint nested => nested.Yes.CanContinue || nested.No.CanContinue,
            ScopedSectionPoint scoped => scoped.Body.CanContinue,
            NestedSwitchPoint nested => !nested.Plan.IsTerminal,
            _ => true
        });
        internal bool HasBreak => EndsInBreak || Breaks.Any(point => point is BreakPoint ||
            point is NestedBreakPoint nested && (nested.Yes.HasBreak || nested.No.HasBreak) ||
            point is ScopedSectionPoint scoped && scoped.Body.HasBreak);
        internal int Depth => Breaks.Sum(point => point.Prefix.GuardCount + (point switch
        {
            NestedBreakPoint nested => 1 + Math.Max(nested.Yes.Depth, nested.No.Depth),
            ScopedSectionPoint scoped => scoped.Body.Depth,
            NestedSwitchPoint nested => 1 + nested.Plan.ContinuingDepth,
            _ => 1
        })) + Tail.GuardCount;
    }
    internal sealed record LocalSwitch(ISwitchOperation Selection,
        IReadOnlyList<(SwitchSection Section, SectionBody Body)> Arms)
    {
        internal bool IsTerminal => Arms.Any(arm => arm.Section.HasDefault) &&
            Arms.All(arm => !arm.Body.HasBreak && (arm.Section.Exit is IReturnOperation ||
                arm.Section.Exit is IConditionalOperation or IBlockOperation or ISwitchOperation && !arm.Body.CanContinue));
        internal int ContinuingDepth => Arms.Where(arm => arm.Section.Exit is IBranchOperation or IConditionalOperation or IBlockOperation or ISwitchOperation ||
                arm.Body.Breaks.Count != 0)
            .Select(arm => arm.Body.Depth).DefaultIfEmpty().Max();
    }

    internal static IBranchOperation? CaseBreak(IOperation? arm, ISwitchOperation selection)
    {
        var last = arm is IBlockOperation { Operations: [.., var end] } ? end : arm;
        return last is IBranchOperation { BranchKind: BranchKind.Break } branch &&
            SymbolEqualityComparer.Default.Equals(branch.Target, selection.ExitLabel) ? branch : null;
    }

    internal static bool HasSwitchReturn(ISwitchOperation selection) =>
        selection.DescendantsAndSelf().Any(op => op is IReturnOperation);

    internal static IReadOnlyList<SwitchSection>? SwitchSections(ISwitchOperation selection) =>
        SwitchSections(selection, out _);

    internal static IReadOnlyList<SwitchSection>? SwitchSections(ISwitchOperation selection,
        out IReadOnlyList<IBranchOperation> caseTransfers)
    {
        caseTransfers = [];
        if (selection.Syntax is not SwitchStatementSyntax || selection.Cases.Length is < 1 or > 5 ||
            RoslynBehavioralScalarBuilder.ScalarType(selection.Value.Type) is null || !Total(selection.Value))
            return null;
        HashSet<object> constants = [];
        int labelCount = 0;
        bool seenDefault = false;
        List<SwitchSection> sections = [];
        List<IBranchOperation> transfers = [];
        Dictionary<ILabelSymbol, (int Section, bool IsDefault)> targetSections =
            new(SymbolEqualityComparer.Default);
        foreach (var section in selection.Cases)
        {
            if (section.Clauses.IsDefaultOrEmpty || section.Body.IsDefaultOrEmpty) return null;
            List<ICaseClauseOperation> labels = [];
            bool hasDefault = false;
            int sectionIndex = sections.Count;
            foreach (var clause in section.Clauses)
            {
                if (clause is IDefaultCaseClauseOperation)
                {
                    if (seenDefault) return null;
                    seenDefault = hasDefault = true;
                    if (clause.Label is { } defaultLabel &&
                        !targetSections.TryAdd(defaultLabel, (sectionIndex, true))) return null;
                    continue;
                }
                if (++labelCount > 4) return null;
                if (clause is IPatternCaseClauseOperation pattern)
                {
                    if (!BehavioralScalarExpressionLowerer.SupportsGuardedPattern(
                            pattern.Pattern, pattern.Guard, selection.Value.Type)) return null;
                }
                else if (clause is not ISingleValueCaseClauseOperation { Value: var value } ||
                    value.ConstantValue is not { HasValue: true, Value: { } key } ||
                    !SymbolEqualityComparer.Default.Equals(value.Type, selection.Value.Type) ||
                    !constants.Add(key)) return null;
                if (clause is ISingleValueCaseClauseOperation && clause.Label is { } caseLabel &&
                    !targetSections.TryAdd(caseLabel, (sectionIndex, false))) return null;
                labels.Add(clause);
            }
            var body = section.Body is [IBlockOperation block] ? block.Operations : section.Body;
            if (body.IsDefaultOrEmpty || body.Length > MaxLocalSteps + 1) return null;
            var exit = body[^1];
            if (exit is IBranchOperation { BranchKind: BranchKind.GoTo } transfer)
            {
                if (transfer.Syntax is not GotoStatementSyntax goTo ||
                    goTo.Kind() is not (SyntaxKind.GotoCaseStatement or SyntaxKind.GotoDefaultStatement) ||
                    (goTo.Expression is null) != goTo.IsKind(SyntaxKind.GotoDefaultStatement)) return null;
                transfers.Add(transfer);
                sections.Add(new(labels, hasDefault, exit, body.Take(body.Length - 1).ToArray()));
                continue;
            }
            // Both branches may exit, leaving no direct trailing return or break operation.
            if (exit is IConditionalOperation or IBlockOperation or ISwitchOperation && EndsInSectionExit(exit, selection))
            {
                sections.Add(new(labels, hasDefault, exit, body.ToArray()));
                continue;
            }
            if (exit is not IReturnOperation { ReturnedValue: not null } &&
                (exit is not IBranchOperation { BranchKind: BranchKind.Break } branch ||
                 !SymbolEqualityComparer.Default.Equals(branch.Target, selection.ExitLabel))) return null;
            // Both "case n: { ... break; }" and "case n: { ... } break;" close the same frame.
            if (body is [IBlockOperation scope, IBranchOperation])
            {
                if (scope.Operations.Length > MaxLocalSteps) return null;
                sections.Add(new(labels, hasDefault, exit, scope.Operations));
            }
            else sections.Add(new(labels, hasDefault, exit, body.Take(body.Length - 1).ToArray()));
        }
        if (labelCount == 0) return null;
        if (transfers.Count == 0) return sections;

        foreach (var branch in selection.DescendantsAndSelf().OfType<IBranchOperation>())
            if (branch.BranchKind == BranchKind.GoTo && branch.Target is { } target &&
                targetSections.ContainsKey(target) && !transfers.Any(transfer => ReferenceEquals(transfer, branch))) return null;

        SwitchSection?[] resolved = new SwitchSection?[sections.Count];
        byte[] visitState = new byte[sections.Count];
        SwitchSection? Resolve(int index)
        {
            if (visitState[index] == 1) return null;
            if (visitState[index] == 2) return resolved[index];
            visitState[index] = 1;
            SwitchSection current = sections[index];
            if (current.Exit is not IBranchOperation { BranchKind: BranchKind.GoTo } transfer)
            {
                visitState[index] = 2;
                return resolved[index] = current;
            }
            if (transfer.Target is not { } label || !targetSections.TryGetValue(label, out var destination))
                return null;
            bool isDefault = transfer.Syntax.IsKind(SyntaxKind.GotoDefaultStatement);
            if (destination.IsDefault != isDefault) return null;
            int target = destination.Section;
            if (target == index || Resolve(target) is not { } targetSection) return null;
            IOperation[] expanded = current.Statements.Concat(targetSection.Statements).ToArray();
            // Keep declarations out of the concatenated section paths.
            if (expanded.Length > MaxLocalSteps || expanded.Any(statement => statement.DescendantsAndSelf()
                    .Any(operation => operation is IVariableDeclaratorOperation))) return null;
            visitState[index] = 2;
            return resolved[index] = current with { Exit = targetSection.Exit, Statements = expanded };
        }

        for (int index = 0; index < sections.Count; index++)
            if (Resolve(index) is null) return null;
        caseTransfers = transfers;
        return resolved.Select(section => section!).ToArray();
    }

    private static bool EndsInSectionExit(IOperation? operation, ISwitchOperation selection)
    {
        if (operation is IBlockOperation block)
            return !block.Operations.IsDefaultOrEmpty && EndsInSectionExit(block.Operations[^1], selection);
        if (operation is ISwitchOperation nested) return SwitchAlwaysReturns(nested);
        if (operation is IReturnOperation { ReturnedValue: not null }) return true;
        if (operation is IBranchOperation { BranchKind: BranchKind.Break } branch)
            return SymbolEqualityComparer.Default.Equals(branch.Target, selection.ExitLabel);
        return operation is IConditionalOperation { Syntax: IfStatementSyntax, IsRef: false,
            WhenFalse: { } no } choice && EndsInSectionExit(choice.WhenTrue, selection) &&
            EndsInSectionExit(no, selection);
    }

    private static bool EndsInSectionReturn(IOperation? operation)
    {
        if (operation is IBlockOperation block)
            return !block.Operations.IsDefaultOrEmpty && EndsInSectionReturn(block.Operations[^1]);
        if (operation is ISwitchOperation selection) return SwitchAlwaysReturns(selection);
        return operation is IReturnOperation { ReturnedValue: not null } ||
            operation is IConditionalOperation { Syntax: IfStatementSyntax, IsRef: false,
                WhenFalse: { } no } choice && EndsInSectionReturn(choice.WhenTrue) && EndsInSectionReturn(no);
    }

    private static bool SwitchAlwaysReturns(ISwitchOperation selection) =>
        SwitchSections(selection) is { } sections && sections.Any(section => section.HasDefault) &&
        sections.All(section => EndsInSectionReturn(section.Exit)) &&
        !selection.DescendantsAndSelf().Any(op => op is IBranchOperation { BranchKind: BranchKind.Break } branch &&
            SymbolEqualityComparer.Default.Equals(branch.Target, selection.ExitLabel));

    internal static LocalSwitch? PlanSwitch(ISwitchOperation selection, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining, int depth)
    {
        int noReturns = 0;
        return PlanSwitch(selection, owner, declared, ref remaining, ref noReturns, depth, allowReturns: false);
    }

    private static LocalSwitch? PlanSwitch(ISwitchOperation selection, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining, ref int guardsLeft, int depth, bool allowReturns)
    {
        if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --remaining < 0 ||
            SwitchSections(selection) is not { } sections) return null;
        List<(SwitchSection, SectionBody)> arms = [];
        int breaksLeft = RoslynScalarOperationFacts.MaxEarlyReturnGuards;
        foreach (var section in sections)
        {
            if (section.Exit is IReturnOperation result &&
                (!allowReturns || --remaining < 0 || result.ReturnedValue is not { } value ||
                 !SymbolEqualityComparer.Default.Equals(value.Type, owner.ReturnType) || !Total(value))) return null;
            var body = PlanSectionSequence(section.Statements, selection, owner, declared,
                ref remaining, ref guardsLeft, ref breaksLeft, depth + 1, allowReturns, endsInBreak: false);
            if (body is null || section.Exit is IConditionalOperation or IBlockOperation or ISwitchOperation && body.CanContinue) return null;
            arms.Add((section, body));
        }
        return new(selection, arms);
    }

    private static SectionBody? PlanSectionSequence(IReadOnlyList<IOperation> statements,
        ISwitchOperation selection, IMethodSymbol owner, HashSet<ILocalSymbol> declared,
        ref int remaining, ref int guardsLeft, ref int breaksLeft, int depth, bool allowReturns,
        bool endsInBreak, IOperation? returnedValue = null)
    {
        var scope = new HashSet<ILocalSymbol>(declared, SymbolEqualityComparer.Default);
        List<IOperation> pending = [];
        List<SectionPoint> points = [];
        int currentDepth = depth;
        for (int i = 0; i < statements.Count; i++)
        {
            IOperation statement = statements[i];
            if (statement is ISwitchOperation nestedSwitch && HasSwitchReturn(nestedSwitch))
            {
                var prefix = PlanPartialStatements(pending, owner, scope, ref remaining, ref guardsLeft, currentDepth);
                if (prefix is null || (!allowReturns && prefix.Exits.Count != 0)) return null;
                currentDepth += prefix.GuardCount;
                if (!allowReturns || --guardsLeft < 0 || currentDepth + 1 > RoslynScalarOperationFacts.MaxDirectIfReturnDepth ||
                    PlanSwitch(nestedSwitch, owner, scope, ref remaining, ref guardsLeft, currentDepth + 1,
                        allowReturns) is not { } plan) return null;
                points.Add(new NestedSwitchPoint(prefix, nestedSwitch, plan));
                pending.Clear();
                if (plan.IsTerminal)
                {
                    if (i != statements.Count - 1 || endsInBreak || returnedValue is not null) return null;
                    return new(points, new([], [], 0));
                }
                currentDepth += 1 + plan.ContinuingDepth;
                if (currentDepth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth) return null;
                continue;
            }
            if (statement is IBlockOperation block)
            {
                var prefix = PlanPartialStatements(pending, owner, scope, ref remaining, ref guardsLeft, currentDepth);
                if (prefix is null || (!allowReturns && prefix.Exits.Count != 0)) return null;
                currentDepth += prefix.GuardCount;
                // Bound lexical recursion without charging a guard to the continuing path.
                if (currentDepth + 1 > RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --remaining < 0)
                    return null;
                var body = PlanSectionBranch(block, selection, owner, scope, ref remaining, ref guardsLeft,
                    ref breaksLeft, currentDepth + 1, allowReturns);
                if (body is null) return null;
                points.Add(new ScopedSectionPoint(prefix, block, body));
                pending.Clear();
                if (!body.CanContinue)
                {
                    if (i != statements.Count - 1 || endsInBreak || returnedValue is not null) return null;
                    return new(points, new([], [], 0));
                }
                currentDepth += body.Depth;
                if (currentDepth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth) return null;
                continue;
            }
            if (statement is not IConditionalOperation guard ||
                (!ContainsSectionBreak(statement, selection) && !EndsInSectionReturn(statement) &&
                    !ContainsReturningSwitch(statement)))
            {
                pending.Add(statement);
                continue;
            }

            if (guard.Syntax is not IfStatementSyntax || guard.IsRef ||
                guard.Condition.Type?.SpecialType != SpecialType.System_Boolean || !Total(guard.Condition) ||
                --breaksLeft < 0 || --remaining < 0) return null;
            var before = PlanPartialStatements(pending, owner, scope, ref remaining, ref guardsLeft, currentDepth);
            if (before is null || (!allowReturns && before.Exits.Count != 0)) return null;
            currentDepth += before.GuardCount;
            if (currentDepth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth) return null;
            int branchDepth = currentDepth + 1;
            bool onTrue = CaseBreak(guard.WhenTrue, selection) is not null;
            bool onFalse = CaseBreak(guard.WhenFalse, selection) is not null;
            IOperation? opposite = onTrue ? guard.WhenFalse : guard.WhenTrue;
            IOperation? takenSide = onTrue ? guard.WhenTrue : guard.WhenFalse;
            if (onTrue != onFalse && !EndsInSectionExit(opposite, selection) &&
                (opposite is null || (!ContainsSectionBreak(opposite, selection) &&
                    !opposite.DescendantsAndSelf().Any(op => op is IReturnOperation))) &&
                (takenSide is null || !takenSide.DescendantsAndSelf().Any(op => op is IReturnOperation)) &&
                !ContainsNestedSectionBreak(takenSide, selection))
            {
                var taken = PlanBreakSide(onTrue ? guard.WhenTrue : guard.WhenFalse, true, owner, scope,
                    ref remaining, branchDepth);
                var continuing = PlanBreakSide(onTrue ? guard.WhenFalse : guard.WhenTrue, false, owner, scope,
                    ref remaining, branchDepth);
                if (taken is null || continuing is null) return null;
                points.Add(new BreakPoint(before, guard, onTrue, taken, continuing));
                currentDepth = branchDepth;
            }
            else
            {
                var yes = PlanSectionBranch(guard.WhenTrue, selection, owner, scope,
                    ref remaining, ref guardsLeft, ref breaksLeft, branchDepth, allowReturns);
                var no = PlanSectionBranch(guard.WhenFalse, selection, owner, scope,
                    ref remaining, ref guardsLeft, ref breaksLeft, branchDepth, allowReturns);
                if (yes is null || no is null) return null;
                points.Add(new NestedBreakPoint(before, guard, yes, no));
                bool yesContinues = yes.CanContinue;
                bool noContinues = no.CanContinue;
                if (!yesContinues && !noContinues)
                {
                    if (i != statements.Count - 1 || endsInBreak || returnedValue is not null) return null;
                    return new(points, new([], [], 0));
                }
                currentDepth = branchDepth + Math.Max(yesContinues ? yes.Depth : 0,
                    noContinues ? no.Depth : 0);
                if (currentDepth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth) return null;
            }
            pending.Clear();
        }

        var tail = PlanPartialStatements(pending, owner, scope, ref remaining, ref guardsLeft, currentDepth);
        if (tail is null || (!allowReturns && tail.Exits.Count != 0)) return null;
        return new(points, tail, endsInBreak, returnedValue);
    }

    private static SectionBody? PlanSectionBranch(IOperation? branch, ISwitchOperation selection,
        IMethodSymbol owner, HashSet<ILocalSymbol> declared, ref int remaining, ref int guardsLeft,
        ref int breaksLeft, int depth, bool allowReturns)
    {
        if (branch is null) return new([], new([], [], 0));
        if (branch is IBlockOperation block)
        {
            bool terminalBreak = block.Operations.LastOrDefault() is IBranchOperation
                { BranchKind: BranchKind.Break } end &&
                SymbolEqualityComparer.Default.Equals(end.Target, selection.ExitLabel);
            IOperation? returned = null;
            bool terminalReturn = block.Operations.LastOrDefault() is IReturnOperation;
            if (terminalReturn && !TryPlanSectionReturn((IReturnOperation)block.Operations[^1], owner,
                    ref remaining, allowReturns, out returned)) return null;
            return PlanSectionSequence(block.Operations.Take(block.Operations.Length - (terminalBreak || terminalReturn ? 1 : 0)).ToArray(),
                selection, owner, declared, ref remaining, ref guardsLeft, ref breaksLeft, depth,
                allowReturns, terminalBreak, returned);
        }
        if (branch is IBranchOperation { BranchKind: BranchKind.Break } exit &&
            SymbolEqualityComparer.Default.Equals(exit.Target, selection.ExitLabel))
            return new([], new([], [], 0), EndsInBreak: true);
        if (branch is IReturnOperation result)
            return TryPlanSectionReturn(result, owner, ref remaining, allowReturns, out IOperation? value)
                ? new([], new([], [], 0), ReturnedValue: value) : null;
        if (branch is ISwitchOperation nestedSwitch && HasSwitchReturn(nestedSwitch))
            return PlanSectionSequence([nestedSwitch], selection, owner, declared,
                ref remaining, ref guardsLeft, ref breaksLeft, depth, allowReturns, endsInBreak: false);
        if (branch is IConditionalOperation conditional &&
            (ContainsSectionBreak(conditional, selection) || EndsInSectionReturn(conditional) ||
                ContainsReturningSwitch(conditional)))
            return PlanSectionSequence([conditional], selection, owner, declared,
                ref remaining, ref guardsLeft, ref breaksLeft, depth, allowReturns, endsInBreak: false);

        var scope = new HashSet<ILocalSymbol>(declared, SymbolEqualityComparer.Default);
        var tail = PlanPartialArm(branch, owner, scope, ref remaining, ref guardsLeft, depth);
        return tail is null || (!allowReturns && tail.Exits.Count != 0) ? null : new([], tail);
    }

    private static bool TryPlanSectionReturn(IReturnOperation result, IMethodSymbol owner,
        ref int remaining, bool allowReturns, out IOperation? value)
    {
        value = result.ReturnedValue;
        return allowReturns && --remaining >= 0 && value is not null &&
            SymbolEqualityComparer.Default.Equals(value.Type, owner.ReturnType) && Total(value);
    }

    private static bool ContainsSectionBreak(IOperation operation, ISwitchOperation selection)
    {
        if (CaseBreak(operation, selection) is not null) return true;
        return operation switch
        {
            IConditionalOperation { Syntax: IfStatementSyntax } conditional =>
                conditional.WhenTrue is { } yes && ContainsSectionBreak(yes, selection) ||
                conditional.WhenFalse is { } no && ContainsSectionBreak(no, selection),
            IBlockOperation block => block.Operations.Any(child => ContainsSectionBreak(child, selection)),
            _ => false
        };
    }

    private static bool ContainsReturningSwitch(IOperation operation) =>
        operation.DescendantsAndSelf().Any(op => op is ISwitchOperation nested && HasSwitchReturn(nested));

    private static bool ContainsNestedSectionBreak(IOperation? operation, ISwitchOperation selection)
    {
        if (operation is null) return false;
        if (operation is IBlockOperation block)
        {
            int terminalBreak = CaseBreak(block, selection) is null ? 0 : 1;
            return block.Operations.Take(block.Operations.Length - terminalBreak)
                .Any(child => ContainsSectionBreak(child, selection));
        }
        return CaseBreak(operation, selection) is null && ContainsSectionBreak(operation, selection);
    }

    private static List<LocalStep>? PlanBreakSide(IOperation? side, bool endsInBreak, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining, int depth)
    {
        List<LocalStep> steps = [];
        if (side is null) return steps;
        var scope = new HashSet<ILocalSymbol>(declared, SymbolEqualityComparer.Default);
        if (side is IBlockOperation block)
        {
            int count = block.Operations.Length - (endsInBreak ? 1 : 0);
            if (count > remaining) return null;
            for (int i = 0; i < count; i++)
                if (!PlanStep(block.Operations[i], owner, scope, ref remaining, depth, steps)) return null;
        }
        else if (!endsInBreak && !PlanStep(side, owner, scope, ref remaining, depth, steps)) return null;
        return steps;
    }

    private static bool DeclareGroup(IOperation statement, IMethodSymbol method,
        HashSet<ILocalSymbol> declared, ref int budget, bool speculative, CancellationToken token = default)
    {
        if (statement is not IVariableDeclarationGroupOperation
            { Declarations: [{ Initializer: null, Declarators: var variables }] } ||
            variables.IsDefaultOrEmpty || variables.Length > budget) return false;
        budget -= variables.Length;
        foreach (var variable in variables)
        {
            var local = variable.Symbol;
            if (!speculative && local.Type is IArrayTypeSymbol && local.RefKind == RefKind.None &&
                SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, method) &&
                variable.Initializer is { Value: var table } &&
                SymbolEqualityComparer.Default.Equals(table.Type, local.Type) &&
                OwnedConstantLookup.Unwrap(table) is IArrayCreationOperation creation &&
                (OwnedConstantLookup.IsTable(creation) ||
                    OwnedConstantLookup.TryLocalBoundedZeroArray(variable, method, token, out _, out _) ||
                    OwnedConstantLookup.TryLocalBoundedRectangularArray(variable, method, token, out _)))
            {
                // DeclareLocal validates all uses before publishing this binding.
                if (!declared.Add(local)) return false;
                continue;
            }
            if (local.RefKind != RefKind.None || local.IsConst ||
                !SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, method) ||
                RoslynBehavioralScalarBuilder.ScalarType(local.Type) is null ||
                (variable.Initializer is { Value: var initializer } &&
                    (!SymbolEqualityComparer.Default.Equals(initializer.Type, local.Type) ||
                     (speculative && !Total(initializer)))) ||
                !declared.Add(local)) return false;
        }
        return true;
    }

    // Select evaluates both operands. Do not speculate calls, loads or faults.
    internal static bool Total(IOperation value) => Total(value, static _ => false);

    // Callers with a stronger local proof may whitelist specific invocations while
    // retaining every other totality restriction below.
    internal static bool Total(IOperation value, Func<IInvocationOperation, bool> allowInvocation)
    {
        Stack<IOperation> pending = new();
        pending.Push(value);
        while (pending.TryPop(out IOperation? op))
        {
            // This exact query has already proved its receiver and constant axis.
            // Its scalar projection has no memory or call effects to speculate.
            if (OwnedConstantLookup.TryEmptyArrayQuery(op, out _)) continue;
            // A fresh bounded zero array projects to scalars. The extent and
            // index still execute in C# and must themselves be safe to speculate.
            if (op is IPropertyReferenceOperation or IInvocationOperation &&
                OwnedConstantLookup.TryFreshBoundedQuery(op, CancellationToken.None, out var extent, out _))
            {
                pending.Push(extent);
                continue;
            }
            if (op is IPropertyReferenceOperation or IInvocationOperation &&
                OwnedConstantLookup.TryFreshBoundedRectangularQuery(op, CancellationToken.None,
                    out var extents, out _, out _))
            {
                foreach (IOperation dimension in extents.Reverse()) pending.Push(dimension);
                continue;
            }
            if (op is IArrayElementReferenceOperation rectangularRead &&
                OwnedConstantLookup.TryFreshBoundedRectangularRead(rectangularRead, CancellationToken.None,
                    out var rectangularExtents))
            {
                foreach (IOperation index in rectangularRead.Indices.Reverse()) pending.Push(index);
                foreach (IOperation dimension in rectangularExtents.Reverse()) pending.Push(dimension);
                continue;
            }
            if (op is IArrayElementReferenceOperation read &&
                OwnedConstantLookup.TryFreshBoundedRead(read, CancellationToken.None, out var readExtent))
            {
                pending.Push(read.Indices[0]);
                pending.Push(readExtent);
                continue;
            }
            // Fresh initialized tables have no escaping storage. The existing
            // binder proves every coordinate and every initializer word.
            if (op is IArrayElementReferenceOperation tableRead &&
                OwnedConstantLookup.Unwrap(tableRead.ArrayReference) is IArrayCreationOperation &&
                OwnedConstantLookup.TryBind(tableRead, null, out _, out _, out _, out _, CancellationToken.None))
            {
                foreach (var index in tableRead.Indices) pending.Push(index);
                continue;
            }
            // A fresh constant table with a proven row has no speculative load.
            // Still inspect the selector itself for calls, mutations and faults.
            if (op is IPropertyReferenceOperation or IInvocationOperation &&
                OwnedConstantLookup.TryRowQuery(op, null, CancellationToken.None, out var rows))
            {
                pending.Push(rows.Index);
                continue;
            }
            if (op is IInvocationOperation invocation && !allowInvocation(invocation) ||
                op is IPropertyReferenceOperation or IFieldReferenceOperation or
                IArrayElementReferenceOperation or IAssignmentOperation or IIncrementOrDecrementOperation ||
                op is IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder } division &&
                    !RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(division, out _) &&
                    !RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(division, out _) &&
                    !RoslynScalarOperationFacts.IsSafeConstantDivisionOrRemainder(division) &&
                    !RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(division))
                return false;
            foreach (IOperation child in op.ChildOperations) pending.Push(child);
        }
        return true;
    }

    internal static LocalChoice? PlanChoice(IConditionalOperation branch, IMethodSymbol method,
        ref int remaining, int depth = 1)
    {
        if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --remaining < 0 ||
            branch.Syntax is not IfStatementSyntax || branch.IsRef ||
            branch.Condition.Type?.SpecialType != SpecialType.System_Boolean ||
            (depth > 1 && !Total(branch.Condition)))
            return null;
        List<ILocalSymbol> targets = [];
        void Track(ILocalSymbol local)
        {
            if (!targets.Contains(local, SymbolEqualityComparer.Default)) targets.Add(local);
        }
        bool Arm(IOperation? body, ref int budget, out List<LocalStep> updates)
        {
            updates = [];
            if (body is null) return true;
            return ArmSteps(body, new(SymbolEqualityComparer.Default), ref budget, depth, updates);
        }
        bool ArmSteps(IOperation body, HashSet<ILocalSymbol> privateLocals, ref int budget,
            int currentDepth, List<LocalStep> updates)
        {
            if (body is IBlockOperation group && group.Operations.Length > budget) return false;
            IOperation[] statements = body is IBlockOperation block ? block.Operations.ToArray() : [body];
            foreach (var statement in statements)
            {
                if (statement is IBlockOperation lexical)
                {
                    if (currentDepth >= RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --budget < 0)
                        return false;
                    List<LocalStep> scoped = [];
                    if (!ArmSteps(lexical, new(privateLocals, SymbolEqualityComparer.Default),
                        ref budget, currentDepth + 1, scoped)) return false;
                    updates.Add(new(lexical, Scope: scoped));
                    continue;
                }
                if (statement is IVariableDeclarationGroupOperation)
                {
                    if (!DeclareGroup(statement, method, privateLocals, ref budget, true)) return false;
                    updates.Add(new(statement));
                    continue;
                }
                if (statement is IConditionalOperation inner)
                {
                    if (PlanChoice(inner, method, ref budget, currentDepth + 1) is not { } nested) return false;
                    foreach (var symbol in nested.Targets)
                        if (!privateLocals.Contains(symbol)) Track(symbol);
                    updates.Add(new(inner, nested));
                    continue;
                }
                if (--budget < 0 || statement is not IExpressionStatementOperation { Operation: var update } ||
                    UpdateTarget(update) is not { } target ||
                    target.Local.RefKind != RefKind.None || target.Local.IsConst ||
                    (update is IAssignmentOperation assignment && !Total(assignment.Value)))
                    return false;
                if (!privateLocals.Contains(target.Local)) Track(target.Local);
                updates.Add(new(update));
            }
            return true;
        }
        if (!Arm(branch.WhenTrue, ref remaining, out var yes) ||
            !Arm(branch.WhenFalse, ref remaining, out var no))
            return null;
        return new(branch, targets, yes, no);
    }

    internal static ILocalReferenceOperation? UpdateTarget(IOperation operation) => UpdateTarget(operation, out _);

    internal static ILocalReferenceOperation? UpdateTarget(IOperation operation, out bool checkedRangeProof)
    {
        checkedRangeProof = false;
        var target = UpdateTargetWithoutRangeProof(operation);
        if (target is not null) return target;

        // Use the original lexical statement and its local definition. Caller
        // bindings and the emitted SSA value cannot stand in for this proof.
        var checkedTarget = operation switch
        {
            IIncrementOrDecrementOperation { IsChecked: true, Target: ILocalReferenceOperation local } => local,
            ICompoundAssignmentOperation { IsChecked: true, Target: ILocalReferenceOperation local } => local,
            _ => null
        };
        if (checkedTarget is null || !RoslynScalarOperationFacts.IsSafeCheckedLocalArithmetic(operation)) return null;
        checkedRangeProof = true;
        return checkedTarget;
    }

    private static ILocalReferenceOperation? UpdateTargetWithoutRangeProof(IOperation operation) => operation switch
    {
        ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation target } set
            when SymbolEqualityComparer.Default.Equals(target.Type, set.Value.Type) => target,
        IIncrementOrDecrementOperation { Target: ILocalReferenceOperation target,
            OperatorMethod: null, IsChecked: false, IsLifted: false } => target,
        ICompoundAssignmentOperation { Target: ILocalReferenceOperation target,
            OperatorMethod: null, IsLifted: false } update
            when BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(update) ||
                 BehavioralScalarExpressionLowerer.SupportsSignedPowerOfTwoCompoundDivision(update) ||
                 BehavioralScalarExpressionLowerer.SupportsCompoundShift(update) ||
                 BehavioralScalarExpressionLowerer.SupportsSafeConstantCompoundDivisionOrRemainder(update) ||
                 BehavioralScalarExpressionLowerer.SupportsSafeCheckedConstantCompoundDivisionOrRemainder(update) ||
                 BehavioralScalarExpressionLowerer.SupportsSafeCheckedCompoundArithmeticIdentity(update) ||
                 RoslynScalarOperationFacts.IsSafeCheckedBooleanCompoundBitwise(update) ||
                 RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(update) ||
                 BehavioralScalarExpressionLowerer.SupportsNarrowCompoundAssignment(update) ||
                 (!update.IsChecked && update.InConversion.IsIdentity && update.OutConversion.IsIdentity &&
                  SymbolEqualityComparer.Default.Equals(target.Type, update.Value.Type) &&
                  update.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                      BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                      BinaryOperatorKind.ExclusiveOr) => target,
        _ => null
    };

    internal sealed record ReturnTree(IOperation Value, ReturnTree? Yes = null, ReturnTree? No = null,
        IReadOnlyList<LocalStep>? Prefix = null, PartialArm? ContinuingArm = null,
        IReadOnlyList<LocalStep>? AfterBranch = null, PartialJoin? Join = null, SwitchJoin? Switch = null,
        ReturnTree? ScopedReturn = null, ScopedContinuation? ScopedContinuation = null);

    internal sealed record SwitchJoin(LocalSwitch Plan, ReturnTree? Suffix);
    internal sealed record ScopedContinuation(IBlockOperation Block, PartialArm Body,
        ReturnTree Suffix, IReadOnlyList<LocalStep> AfterBlock);

    internal abstract record PartialBranch(IReadOnlyList<LocalStep> Before, IOperation Source);
    internal sealed record PartialExit(IReadOnlyList<LocalStep> Before, IConditionalOperation Guard,
        bool ReturnsOnTrue, ReturnTree Result, PartialArm Continuing) : PartialBranch(Before, Guard);
    internal sealed record NestedJoin(IReadOnlyList<LocalStep> Before, IConditionalOperation Guard,
        PartialArm Left, PartialArm Right) : PartialBranch(Before, Guard);
    internal sealed record PartialSwitch(IReadOnlyList<LocalStep> Before, ISwitchOperation Selection,
        LocalSwitch Plan) : PartialBranch(Before, Selection);
    internal sealed record PartialScope(IReadOnlyList<LocalStep> Before, IBlockOperation Block,
        PartialArm Body) : PartialBranch(Before, Block);
    internal sealed record PartialArm(IReadOnlyList<PartialBranch> Exits, IReadOnlyList<LocalStep> Tail, int GuardCount);
    internal sealed record PartialJoin(PartialArm Left, PartialArm Right, ReturnTree Suffix);

    internal static bool IsReturnGuard(IConditionalOperation branch)
    {
        return branch.Syntax is IfStatementSyntax && !branch.IsRef &&
            branch.DescendantsAndSelf().Any(op => op is IReturnOperation);
    }

    internal static bool IsScopedReturnGuard(IBlockOperation block) =>
        block.DescendantsAndSelf().Any(op => op is IReturnOperation);

    private static bool HasReturnTail(IOperation? arm, int depth = 1)
    {
        var terminal = arm is IBlockOperation { Operations: [.., var last] } ? last : arm;
        if (terminal is IBlockOperation nested)
            return depth < RoslynScalarOperationFacts.MaxDirectIfReturnDepth && HasReturnTail(nested, depth + 1);
        // A single returning child still leaves a path to the common suffix.
        return terminal is IReturnOperation { ReturnedValue: not null } ||
            (terminal is ISwitchOperation selection && SwitchSections(selection) is { } sections &&
             sections.Any(section => section.HasDefault) && sections.All(section => EndsInSectionReturn(section.Exit)) &&
             !selection.DescendantsAndSelf().Any(op => op is IBranchOperation
                 { BranchKind: BranchKind.Break } branch &&
                 SymbolEqualityComparer.Default.Equals(branch.Target, selection.ExitLabel))) ||
            (depth <= RoslynScalarOperationFacts.MaxDirectIfReturnDepth &&
             terminal is IConditionalOperation { WhenFalse: { } other } choice &&
             HasReturnTail(choice.WhenTrue, depth + 1) && HasReturnTail(other, depth + 1));
    }

    // Validate the entire suffix, including paths that rejoin after an inner return.
    internal static ReturnTree? PlanGuardSequence(IBlockOperation block, int index, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining)
    {
        int guardsLeft = RoslynScalarOperationFacts.MaxEarlyReturnGuards;
        return PlanSuffix(block, index, owner, declared, ref remaining, ref guardsLeft, 1);
    }

    // Both arms share the guard and operation budgets. Depth is path-local.
    private static ReturnTree? PlanSuffix(IBlockOperation block, int index, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining, ref int guardsLeft, int depth)
    {
        if (block.Operations[index] is IBlockOperation lexical && IsScopedReturnGuard(lexical))
        {
            if (index == block.Operations.Length - 1)
                return PlanReturn(lexical, owner, declared, ref remaining, ref guardsLeft, depth);
            // Charge the lexical scope as a step. Only its actual guards deepen the continuation.
            if (depth >= RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --remaining < 0)
                return null;
            var body = PlanPartialArm(lexical, owner, declared, ref remaining, ref guardsLeft, depth + 1);
            if (body is null || body.Exits.Count == 0) return null;
            int suffixDepth = depth + body.GuardCount;
            List<LocalStep> after = [];
            index++;
            if (!PlanSteps(block, ref index, owner, declared, ref remaining, suffixDepth, after)) return null;
            var scopedSuffix = PlanSuffix(block, index, owner, declared, ref remaining, ref guardsLeft, suffixDepth);
            return scopedSuffix is null ? null : new ReturnTree(lexical,
                ScopedContinuation: new ScopedContinuation(lexical, body, scopedSuffix, after));
        }
        if (block.Operations[index] is ISwitchOperation selection && HasSwitchReturn(selection))
        {
            if (--guardsLeft < 0 ||
                PlanSwitch(selection, owner, declared, ref remaining, ref guardsLeft, depth, allowReturns: true) is not { } plan)
                return null;
            if (index == block.Operations.Length - 1)
                return plan.IsTerminal ? new ReturnTree(selection, Switch: new SwitchJoin(plan, null)) : null;
            if (plan.IsTerminal) return null;
            List<LocalStep> after = [];
            index++;
            int afterDepth = depth + 1 + plan.ContinuingDepth;
            if (!PlanSteps(block, ref index, owner, declared, ref remaining, afterDepth, after)) return null;
            var next = PlanSuffix(block, index, owner, declared, ref remaining, ref guardsLeft, afterDepth);
            return next is null ? null : new ReturnTree(selection,
                Switch: new SwitchJoin(plan, next with { AfterBranch = after }));
        }
        if (index == block.Operations.Length - 1)
            return PlanReturn(block.Operations[index], owner, declared, ref remaining, ref guardsLeft, depth);
        if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --guardsLeft < 0 || --remaining < 0 ||
            block.Operations[index] is not IConditionalOperation guard || !IsReturnGuard(guard) ||
            guard.Condition.Type?.SpecialType != SpecialType.System_Boolean || !Total(guard.Condition))
            return null;
        bool returnsOnTrue = HasReturnTail(guard.WhenTrue);
        if (!returnsOnTrue && !HasReturnTail(guard.WhenFalse))
        {
            var left = PlanPartialArm(guard.WhenTrue, owner, declared, ref remaining, ref guardsLeft, depth + 1);
            if (left is null) return null;
            var right = PlanPartialArm(guard.WhenFalse, owner, declared, ref remaining, ref guardsLeft, depth + 1);
            if (right is null || (left.Exits.Count == 0 && right.Exits.Count == 0)) return null;
            // The common suffix follows the longer path, not the sum of both arm depths.
            int suffixDepth = depth + 1 + Math.Max(left.GuardCount, right.GuardCount);
            List<LocalStep> shared = [];
            index++;
            if (!PlanSteps(block, ref index, owner, declared, ref remaining, suffixDepth, shared)) return null;
            var tail = PlanSuffix(block, index, owner, declared, ref remaining, ref guardsLeft, suffixDepth);
            if (tail is null) return null;
            return new ReturnTree(guard, Join: new PartialJoin(left, right, tail with { AfterBranch = shared }));
        }
        var returning = returnsOnTrue ? guard.WhenTrue : guard.WhenFalse!;
        var result = PlanReturn(returning, owner, declared, ref remaining, ref guardsLeft, depth + 1);
        if (result is null) return null;
        var continuing = returnsOnTrue ? guard.WhenFalse : guard.WhenTrue;
        var armSteps = PlanPartialArm(continuing, owner, declared, ref remaining, ref guardsLeft, depth + 1);
        if (armSteps is null) return null;
        int nextDepth = depth + 1 + armSteps.GuardCount;
        List<LocalStep> continuation = [];
        index++;
        if (!PlanSteps(block, ref index, owner, declared, ref remaining, nextDepth, continuation)) return null;
        var suffix = PlanSuffix(block, index, owner, declared, ref remaining, ref guardsLeft, nextDepth);
        if (suffix is null) return null;
        suffix = suffix with { ContinuingArm = armSteps, AfterBranch = continuation };
        return returnsOnTrue ? new ReturnTree(guard, result, suffix) : new ReturnTree(guard, suffix, result);
    }

    private static PartialArm? PlanPartialArm(IOperation? body, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining, ref int guardsLeft, int depth)
    {
        if (body is null) return new([], [], 0);
        if (body is IBlockOperation group && group.Operations.Length > remaining) return null;
        IOperation[] statements = body is IBlockOperation block ? block.Operations.ToArray() : [body];
        var scope = new HashSet<ILocalSymbol>(declared, SymbolEqualityComparer.Default);
        return PlanPartialStatements(statements, owner, scope, ref remaining, ref guardsLeft, depth);
    }

    private static PartialArm? PlanPartialStatements(IReadOnlyList<IOperation> statements, IMethodSymbol owner,
        HashSet<ILocalSymbol> scope, ref int remaining, ref int guardsLeft, int depth)
    {
        int entryDepth = depth;
        List<LocalStep> pending = [];
        List<PartialBranch> exits = [];
        foreach (var statement in statements)
        {
            if (statement is IBlockOperation block)
            {
                // Lexical scopes bound recursion but do not add a control-flow guard.
                if (depth + 1 > RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --remaining < 0)
                    return null;
                var body = PlanPartialArm(block, owner, scope, ref remaining, ref guardsLeft, depth + 1);
                if (body is null) return null;
                exits.Add(new PartialScope(pending, block, body));
                pending = [];
                depth += body.GuardCount;
                if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth) return null;
            }
            else if (statement is ISwitchOperation selection && HasSwitchReturn(selection))
            {
                if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --guardsLeft < 0 ||
                    PlanSwitch(selection, owner, scope, ref remaining, ref guardsLeft, depth,
                        allowReturns: true) is not { IsTerminal: false } plan) return null;
                exits.Add(new PartialSwitch(pending, selection, plan));
                pending = [];
                depth += 1 + plan.ContinuingDepth;
                if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth) return null;
            }
            else if (statement is IConditionalOperation inner && IsReturnGuard(inner))
            {
                bool returnsOnTrue = HasReturnTail(inner.WhenTrue);
                bool returnsOnFalse = HasReturnTail(inner.WhenFalse);
                if ((returnsOnTrue && returnsOnFalse) ||
                    depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth ||
                    --guardsLeft < 0 || --remaining < 0 ||
                    inner.Condition.Type?.SpecialType != SpecialType.System_Boolean || !Total(inner.Condition))
                    return null;
                if (!returnsOnTrue && !returnsOnFalse)
                {
                    var left = PlanPartialArm(inner.WhenTrue, owner, scope, ref remaining, ref guardsLeft, depth + 1);
                    if (left is null) return null;
                    var right = PlanPartialArm(inner.WhenFalse, owner, scope, ref remaining, ref guardsLeft, depth + 1);
                    if (right is null || (left.Exits.Count == 0 && right.Exits.Count == 0)) return null;
                    exits.Add(new NestedJoin(pending, inner, left, right));
                    pending = [];
                    depth += 1 + Math.Max(left.GuardCount, right.GuardCount);
                    continue;
                }
                var returning = returnsOnTrue ? inner.WhenTrue : inner.WhenFalse!;
                var exit = PlanReturn(returning, owner, scope, ref remaining, ref guardsLeft, depth + 1);
                if (exit is null) return null;
                var continuing = returnsOnTrue ? inner.WhenFalse : inner.WhenTrue;
                var steps = PlanPartialArm(continuing, owner, scope, ref remaining, ref guardsLeft, depth + 1);
                if (steps is null) return null;
                exits.Add(new PartialExit(pending, inner, returnsOnTrue, exit, steps));
                pending = [];
                depth += 1 + steps.GuardCount;
            }
            else if (!PlanStep(statement, owner, scope, ref remaining, depth, pending)) return null;
        }
        return new(exits, pending, depth - entryDepth);
    }

    private static bool PlanSteps(IBlockOperation block, ref int index, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining, int depth, List<LocalStep> steps)
    {
        for (; index < block.Operations.Length - 1; index++)
        {
            var statement = block.Operations[index];
            if ((statement is IConditionalOperation branch && IsReturnGuard(branch)) ||
                (statement is ISwitchOperation selection && HasSwitchReturn(selection)) ||
                (statement is IBlockOperation lexical && IsScopedReturnGuard(lexical))) break;
            if (!PlanStep(statement, owner, declared, ref remaining, depth, steps)) return false;
        }
        return true;
    }

    private static bool PlanStep(IOperation statement, IMethodSymbol owner, HashSet<ILocalSymbol> declared,
        ref int remaining, int depth, List<LocalStep> steps)
    {
        if (statement is IBlockOperation block)
        {
            if (PlanLocalScope(block, owner, declared, ref remaining, depth) is not { } scope) return false;
            steps.Add(new(block, Scope: scope));
        }
        else if (statement is ISwitchOperation selection)
        {
            if (PlanSwitch(selection, owner, declared, ref remaining, depth) is not { } plan) return false;
            steps.Add(new(selection, Switch: plan));
        }
        else if (statement is IConditionalOperation branch)
        {
            if (PlanChoice(branch, owner, ref remaining, depth) is not { } choice ||
                choice.Targets.Any(local => !declared.Contains(local))) return false;
            steps.Add(new(branch, choice));
        }
        else if (statement is IVariableDeclarationGroupOperation)
        {
            if (!DeclareGroup(statement, owner, declared, ref remaining, true)) return false;
            steps.Add(new(statement));
        }
        else if (statement is IExpressionStatementOperation { Operation: var update } &&
            UpdateTarget(update) is { } target && declared.Contains(target.Local) &&
            (update is not IAssignmentOperation assignment || Total(assignment.Value)) &&
            --remaining >= 0)
            steps.Add(new(update));
        else return false;
        return true;
    }

    internal static IReadOnlyList<LocalStep>? PlanLocalScope(IBlockOperation block, IMethodSymbol owner,
        HashSet<ILocalSymbol> declared, ref int remaining, int depth = 1)
    {
        if (depth >= RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --remaining < 0) return null;
        var scope = new HashSet<ILocalSymbol>(declared, SymbolEqualityComparer.Default);
        List<LocalStep> steps = [];
        foreach (var child in block.Operations)
            if (!PlanStep(child, owner, scope, ref remaining, depth + 1, steps)) return null;
        return steps;
    }

    private static ReturnTree? PlanReturn(IOperation operation, IMethodSymbol owner, HashSet<ILocalSymbol> declared,
        ref int remaining, ref int guardsLeft, int depth)
    {
        // A returning arm may update outer locals, but its final frame cannot reach its sibling.
        if (operation is ISwitchOperation selection)
        {
            if (--guardsLeft < 0 || PlanSwitch(selection, owner, declared, ref remaining, ref guardsLeft, depth,
                    allowReturns: true) is not { IsTerminal: true } plan) return null;
            return new ReturnTree(selection, Switch: new SwitchJoin(plan, null));
        }
        if (operation is IBlockOperation block)
        {
            if (block.Operations.IsDefaultOrEmpty || block.Operations.Length > remaining) return null;
            var scope = new HashSet<ILocalSymbol>(declared, SymbolEqualityComparer.Default);
            List<LocalStep> prefix = [];
            int index = 0;
            if (!PlanSteps(block, ref index, owner, scope, ref remaining, depth, prefix)) return null;
            if (block.Operations[index] is IBlockOperation nested)
            {
                if (depth >= RoslynScalarOperationFacts.MaxDirectIfReturnDepth || --remaining < 0) return null;
                var scoped = PlanReturn(nested, owner, scope, ref remaining, ref guardsLeft, depth + 1);
                return scoped is null ? null : new ReturnTree(block, Prefix: prefix, ScopedReturn: scoped);
            }
            var terminal = PlanSuffix(block, index, owner, scope, ref remaining, ref guardsLeft, depth);
            return terminal is null ? null : terminal with { Prefix = prefix };
        }
        if (--remaining < 0) return null;
        if (operation is IReturnOperation { ReturnedValue: { } value })
            return SymbolEqualityComparer.Default.Equals(value.Type, owner.ReturnType) && Total(value)
                ? new ReturnTree(value) : null;
        if (depth > RoslynScalarOperationFacts.MaxDirectIfReturnDepth ||
            operation is not IConditionalOperation { Syntax: IfStatementSyntax, IsRef: false,
                WhenFalse: { } alternative } branch ||
            branch.Condition.Type?.SpecialType != SpecialType.System_Boolean ||
            !Total(branch.Condition)) return null;
        var yes = PlanReturn(branch.WhenTrue, owner, declared, ref remaining, ref guardsLeft, depth + 1);
        if (yes is null) return null;
        var no = PlanReturn(alternative, owner, declared, ref remaining, ref guardsLeft, depth + 1);
        return no is null ? null : new ReturnTree(branch, yes, no);
    }

    internal static IOperation? ReturnedValue(IOperation? body) => body switch
    {
        IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } value }] } => value,
        IReturnOperation { ReturnedValue: { } value } => value,
        _ => null
    };

    internal static IReadOnlyDictionary<IMethodSymbol, IOperation> Collect(Compilation compilation,
        IOperation root, Func<SyntaxTree, bool> isPinned, CancellationToken token,
        IReadOnlySet<IMethodSymbol>? stateMethods = null,
        Func<IInvocationOperation, bool>? isHandledRootIntrinsic = null)
    {
        const int maxMethods = 32;
        const int maxOperations = 16_384;
        Dictionary<IMethodSymbol, IOperation> helpers = new Dictionary<IMethodSymbol, IOperation>(SymbolEqualityComparer.Default);
        Queue<IOperation> pending = new Queue<IOperation>();
        pending.Enqueue(root);
        int operations = 0;
        while (pending.TryDequeue(out IOperation? body))
        {
            foreach (IOperation operation in WithoutNestedLocalFunctions(body))
            {
                token.ThrowIfCancellationRequested();
                if (++operations > maxOperations)
                    throw new BehavioralExpressionRefusalException("Owned helper operation budget exceeded.");
                if (operation is not IInvocationOperation invocation) continue;
                // Use the same ownership gate as source-closure inventory.
                if (OwnedConstantLookup.IsOwnedDimensionCall(invocation, token)) continue;
                if (ReferenceEquals(body, root) && isHandledRootIntrinsic?.Invoke(invocation) == true) continue;
                bool immediate = ImmediateStaticDelegate.TryResolve(invocation, out var target);
                IMethodSymbol method = immediate ? target : invocation.TargetMethod;
                if (method.MethodKind == MethodKind.LocalFunction && !immediate &&
                    !ImmediateStaticDelegate.TryResolveDirectLocal(invocation, out _))
                    throw new BehavioralExpressionRefusalException("Local helper calls require an immediate owned static delegate.");
                // Stateful helpers are composed by PackedStateSsaBuilder. Their arguments still
                // remain in this traversal, so pure scalar helpers used to compute arguments are
                // discovered normally.
                if (stateMethods?.Contains(method) == true) continue;
                if (helpers.ContainsKey(method)) continue;
                if ((!immediate && invocation.Instance is not null) || !method.IsStatic || method.IsGenericMethod ||
                    method.MethodKind is not (MethodKind.Ordinary or MethodKind.LocalFunction) || method.IsExtern || method.IsAsync ||
                    method.ReturnsByRef || method.ReturnsByRefReadonly ||
                    method.GetAttributes().Concat(method.ContainingType.GetAttributes())
                        .Concat(method.ContainingAssembly.GetAttributes()).Any(a =>
                            a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute") ||
                    RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null ||
                    method.Parameters.Any(p => p.RefKind != RefKind.None ||
                        RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                    !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly) ||
                    method.DeclaringSyntaxReferences is not [var site] || !isPinned(site.SyntaxTree) ||
                    helpers.Count == maxMethods)
                    throw new BehavioralExpressionRefusalException("Expected a bounded source-owned scalar helper.");
                SemanticModel model = compilation.GetSemanticModel(site.SyntaxTree);
                IOperation? helperBody = ImmediateStaticDelegate.GetOwnedBody(model, site.GetSyntax(token), token);
                IOperation? value = SubstitutionBody(helperBody, method, token);
                if (value is null)
                    throw new BehavioralExpressionRefusalException("Expected a scalar helper with typed returns on all paths.");
                if (value is IBlockOperation block &&
                    !new RoslynScalarEffectPreflight().AnalyzeCore(method, block, token, null,
                        requireBehavioralCfg: true).SafeSubset)
                    throw new BehavioralExpressionRefusalException("Unsupported effects in a pinned scalar helper block.");
                helpers.Add(method, value);
                // Include every initializer and update in the pinned call closure and operation budget.
                pending.Enqueue(value);
            }
        }
        return helpers;
    }

    private static IEnumerable<IOperation> WithoutNestedLocalFunctions(IOperation root)
    {
        Stack<IOperation> pending = new();
        pending.Push(root);
        while (pending.TryPop(out IOperation? operation))
        {
            if (operation is ILocalFunctionOperation) continue;
            yield return operation;
            foreach (IOperation child in operation.ChildOperations.Reverse()) pending.Push(child);
        }
    }
}
