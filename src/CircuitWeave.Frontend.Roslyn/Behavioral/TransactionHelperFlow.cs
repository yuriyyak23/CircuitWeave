using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>One structured statement order for source Memory SSA and executable SSA.
/// Each split has one continuation in its parent block. A return has no successor.</summary>
internal sealed class TransactionHelperFlow
{
    internal sealed record Split(IOperation Branch, TransactionHelperFlow TruePath,
        TransactionHelperFlow FalsePath);

    private ImmutableArray<(IOperation Statement, Split? Fork)> Steps { get; }
    internal bool CanFallThrough { get; }
    // A value projection can reject an otherwise well-formed graph when a
    // non-void helper has a reachable fallthrough path. Keep this invariant
    // beside the shared graph so memory and scalar admission agree.
    internal bool HasInvalidFallthrough(bool returnsVoid) => !returnsVoid && CanFallThrough;
    private TransactionHelperFlow(ImmutableArray<(IOperation, Split?)> steps, bool canFallThrough)
    {
        Steps = steps;
        CanFallThrough = canFallThrough;
    }


    // Only this walker owns the successor relation. A split visits each arm
    // up to its join. The join is outside both arms, even after a partial exit.
    // The scalar projection carries the retired mask across that edge. The
    // Memory SSA projection only needs the ordered, reachable effect sites.
    internal T Project<T>(T fallthrough, int depth,
        Func<IOperation, int, T> leaf,
        Func<IOperation, int, Func<T>, Func<T>, T> split,
        Func<T, bool> stop, CancellationToken token, Func<T, bool>? partial = null,
        Func<IOperation, T, Func<T>, T>? resume = null)
    {
        T Walk(TransactionHelperFlow graph, int level, int start)
        {
            for (int i = start; i < graph.Steps.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var (op, fork) = graph.Steps[i];
                T result = fork is null ? leaf(op, level) :
                    split(fork.Branch, level, () => Walk(fork.TruePath, level + 1, 0),
                        () => Walk(fork.FalsePath, level + 1, 0));
                if (op is IReturnOperation || stop(result) || i + 1 == graph.Steps.Length) return result;
                if (partial?.Invoke(result) == true && resume is not null)
                {
                    int successor = i + 1;
                    return resume(op, result, () => Walk(graph, level, successor));
                }
            }
            return fallthrough;
        }
        return Walk(this, depth, 0);
    }

    internal static IOperation Predicate(IOperation branch) =>
        branch is IConditionalOperation conditional ? conditional.Condition : branch;

    internal sealed record CallEdge(TransactionHelperFlow Body, ImmutableArray<IArgumentOperation> Arguments);

    internal static IEnumerable<IArgumentOperation> Actuals(IInvocationOperation call) =>
        call.Arguments.OrderBy(a => a.Syntax.SpanStart);

    internal static TransactionHelperFlow Build(IBlockOperation body, CancellationToken token,
        Action<ILocalSymbol, int, int>? bindRange = null)
    {
        // No individual invocation can exceed the existing caller expansion budget.
        const int expansionBudget = 256;
        int remaining = expansionBudget;
        var boundWhiles = new HashSet<IWhileLoopOperation>(ReferenceEqualityComparer.Instance);
        // A nested loop may compare directly against a read-only enclosing
        // counter. Its envelope sizes the guarded plan, never the actual trip count.
        var ranges = new Dictionary<ILocalSymbol, (ILoopOperation Owner, int Min, int Max)>(
            SymbolEqualityComparer.Default);
        void Register(ILoopOperation loop, ILocalSymbol counter, int lower, int exclusive)
        {
            ranges.Add(counter, (loop, lower, exclusive - 1));
            bindRange?.Invoke(counter, lower, exclusive);
        }
        int? OuterLimit(IOperation bound, bool descending)
        {
            if (bound is not ILocalReferenceOperation local ||
                !ranges.TryGetValue(local.Local, out var range)) return null;
            for (var parent = bound.Parent; parent is not null; parent = parent.Parent)
                if (ReferenceEquals(parent, range.Owner.Body))
                    return descending ? range.Min : range.Max;
            return null;
        }
        var tripCounts = new Dictionary<IForLoopOperation, (int Trips, bool Runtime)>(ReferenceEqualityComparer.Instance);
        // Expand only a proved induction variable. Both projections see the
        // same declaration, body and increment sites in source evaluation order.
        int TripCount(IForLoopOperation loop, out bool runtime)
        {
            if (tripCounts.TryGetValue(loop, out var cached))
            {
                runtime = cached.Runtime;
                return cached.Trips;
            }
            if (loop.Before is not [IVariableDeclarationGroupOperation { Declarations:
                    [{ Declarators: [var init] }] }] ||
                init.Symbol is not { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 } ||
                init.Initializer?.Value.ConstantValue is not { HasValue: true, Value: int first } ||
                loop.Condition is not IBinaryOperation { OperatorMethod: null, IsLifted: false } condition ||
                loop.AtLoopBottom is not [IExpressionStatementOperation { Operation: var advance }])
                throw new InvalidDataException("Expected a bounded int helper induction.");
            int stride = advance switch
            {
                IIncrementOrDecrementOperation { Kind: OperationKind.Increment,
                    OperatorMethod: null, Target: ILocalReferenceOperation step }
                    when SymbolEqualityComparer.Default.Equals(step.Local, init.Symbol) => 1,
                IIncrementOrDecrementOperation { Kind: OperationKind.Decrement,
                    OperatorMethod: null, Target: ILocalReferenceOperation step }
                    when SymbolEqualityComparer.Default.Equals(step.Local, init.Symbol) => -1,
                ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation counter,
                    Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Subtract, OperatorMethod: null,
                        IsLifted: false, Type.SpecialType: SpecialType.System_Int32,
                        LeftOperand: ILocalReferenceOperation operand,
                        RightOperand.ConstantValue: { HasValue: true, Value: int amount } } }
                    when amount > 0 && SymbolEqualityComparer.Default.Equals(counter.Local, init.Symbol) &&
                        SymbolEqualityComparer.Default.Equals(operand.Local, init.Symbol) => -amount,
                ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation counter,
                    Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, OperatorMethod: null,
                        IsLifted: false, Type.SpecialType: SpecialType.System_Int32,
                        LeftOperand: ILocalReferenceOperation operand,
                        RightOperand.ConstantValue: { HasValue: true, Value: int amount } } }
                    when amount > 0 && SymbolEqualityComparer.Default.Equals(counter.Local, init.Symbol) &&
                        SymbolEqualityComparer.Default.Equals(operand.Local, init.Symbol) => amount,
                ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation counter,
                    Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, OperatorMethod: null,
                        IsLifted: false, Type.SpecialType: SpecialType.System_Int32,
                        RightOperand: ILocalReferenceOperation operand,
                        LeftOperand.ConstantValue: { HasValue: true, Value: int amount } } }
                    when amount > 0 && SymbolEqualityComparer.Default.Equals(counter.Local, init.Symbol) &&
                        SymbolEqualityComparer.Default.Equals(operand.Local, init.Symbol) => amount,
                ICompoundAssignmentOperation { Target: ILocalReferenceOperation counter,
                    Value.ConstantValue: { HasValue: true, Value: int amount } } update
                    when amount > 0 && SymbolEqualityComparer.Default.Equals(counter.Local, init.Symbol) &&
                        TransactionBoundaryProjector.LocalUpdate(update) == BehavioralOpcode.Add => amount,
                ICompoundAssignmentOperation { Target: ILocalReferenceOperation counter,
                    Value.ConstantValue: { HasValue: true, Value: int amount } } update
                    when amount > 0 && SymbolEqualityComparer.Default.Equals(counter.Local, init.Symbol) &&
                        TransactionBoundaryProjector.LocalUpdate(update) == BehavioralOpcode.Subtract => -amount,
                _ => throw new InvalidDataException("Expected a nonzero constant helper stride.")
            };
            bool inclusive;
            IOperation bound;
            bool descending = stride < 0;
            if (condition.LeftOperand is ILocalReferenceOperation test &&
                SymbolEqualityComparer.Default.Equals(test.Local, init.Symbol) &&
                (descending ? condition.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual :
                    condition.OperatorKind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual))
            {
                inclusive = condition.OperatorKind is BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual;
                bound = condition.RightOperand;
            }
            else if (condition.RightOperand is ILocalReferenceOperation reversedTest &&
                SymbolEqualityComparer.Default.Equals(reversedTest.Local, init.Symbol) &&
                (descending ? condition.OperatorKind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual :
                    condition.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual))
            {
                inclusive = condition.OperatorKind is BinaryOperatorKind.GreaterThanOrEqual or BinaryOperatorKind.LessThanOrEqual;
                bound = condition.LeftOperand;
            }
            else throw new InvalidDataException("Expected a bounded int helper induction.");
            // A promoted or masked formal bounds the trip count only while its value is
            // invariant across iterations. By-value parameters can be assigned.
            runtime = !bound.ConstantValue.HasValue;
            // A nonnegative mask proves [0, mask] for every signed input.
            // Use the extremum that maximizes trips, including nonzero starts.
            // The synthetic latch also runs on inactive paths, so prove its
            // final value representable even for the longest possible run.
            int end = bound switch
            {
                { ConstantValue: { HasValue: true, Value: int limit } } => limit,
                _ when OuterLimit(bound, descending) is int outer => outer,
                _ when TransactionFsmBir.FormalRange(bound) is { } range => descending ? range.Minimum : range.Maximum,
                _ => throw new InvalidDataException("Unproved helper loop upper bound.")
            };
            // Count in the direction of travel. The last latch executes even
            // when the next comparison is false, and must not wrap back in.
            long distance = (descending ? (long)first - end : (long)end - first) + (inclusive ? 1 : 0);
            long magnitude = Math.Abs((long)stride);
            long trips = distance <= 0 ? 0 : (distance + magnitude - 1) / magnitude;
            long exit = first + trips * stride;
            // Each trip costs at least its latch. Plan charges all body,
            // predicate and nested expansion sites against the same budget.
            if (exit is < int.MinValue or > int.MaxValue)
                throw new InvalidDataException("Helper latch can overflow Int32.");
            if (trips >= expansionBudget)
                throw new InvalidDataException("Helper induction exceeds expansion limit.");
            // The receiver binder expects an ascending half-open interval.
            long last = exit - stride;
            long upper = Math.Max(first, last) + 1;
            if (trips > 0 && upper > int.MaxValue)
                throw new InvalidDataException("Helper induction has no representable exclusive upper bound.");
            static bool ReadOnlyUse(IOperation value) => value.Parent switch
            {
                IBinaryOperation or IUnaryOperation or IConversionOperation or IArrayElementReferenceOperation => true,
                IArgumentOperation { Parameter.RefKind: RefKind.None } => true,
                ISimpleAssignmentOperation { IsRef: false } assignment => ReferenceEquals(assignment.Value, value),
                IVariableInitializerOperation { Parent: IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None } } => true,
                _ => false
            };
            var boundParameter = runtime && bound is not ILocalReferenceOperation
                ? bound.DescendantsAndSelf().OfType<IParameterReferenceOperation>().Single().Parameter
                : null;
            foreach (var op in loop.Body.DescendantsAndSelf())
            {
                token.ThrowIfCancellationRequested();
                if (runtime && op is IParameterReferenceOperation parameter &&
                    SymbolEqualityComparer.Default.Equals(boundParameter, parameter.Parameter) &&
                    !ReadOnlyUse(parameter))
                    throw new InvalidDataException("Helper loop bound must remain invariant.");
                if (op is IBranchOperation ||
                    op is ILocalReferenceOperation local &&
                    SymbolEqualityComparer.Default.Equals(local.Local, init.Symbol) &&
                    !ReadOnlyUse(local))
                    throw new InvalidDataException("Helper induction must be read-only and single-entry.");
            }
            if (trips > 0) Register(loop, init.Symbol, (int)Math.Min(first, last), (int)upper);
            tripCounts.Add(loop, ((int)trips, runtime));
            return (int)trips;
        }

        IEnumerable<IOperation> Flatten(IOperation op)
        {
            token.ThrowIfCancellationRequested();
            if (op is IWhileLoopOperation loopWhile)
            {
                // Preserve the initializer and latch. Runtime trips are predicated
                // through the same joins as ordinary conditional helper effects.
                int nesting = 1;
                for (var parent = loopWhile.Parent; parent is not null; parent = parent.Parent)
                    if (parent is ILoopOperation && ++nesting > 64)
                        throw new InvalidDataException("Helper loop nesting exceeds the control depth budget.");
                if (!loopWhile.ConditionIsTop || loopWhile.ConditionIsUntil ||
                    loopWhile.Condition is not IBinaryOperation { OperatorMethod: null, IsLifted: false,
                        LeftOperand: ILocalReferenceOperation counter,
                        RightOperand: var bound } condition ||
                    counter.Local is not { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 } local ||
                    loopWhile.Parent is not IBlockOperation parentBlock)
                    throw new InvalidDataException("Expected a bounded pre-test helper loop.");
                var siblings = parentBlock.Operations;
                int position = -1;
                for (int j = 0; j < siblings.Length; j++)
                    if (ReferenceEquals(siblings[j], loopWhile)) { position = j; break; }
                if (position <= 0 || siblings[position - 1] is not IVariableDeclarationGroupOperation
                    { Declarations: [{ Declarators: [{ } init] }] } ||
                    !SymbolEqualityComparer.Default.Equals(init.Symbol, local) ||
                    init.Initializer?.Value.ConstantValue is not { HasValue: true, Value: int first })
                    throw new InvalidDataException("While induction requires an adjacent local initializer.");
                var bodyOps = loopWhile.Body is IBlockOperation block
                    ? block.Operations : ImmutableArray.Create(loopWhile.Body);
                if (bodyOps.IsEmpty) throw new InvalidDataException("Missing while latch.");
                var latch = bodyOps[^1] is IExpressionStatementOperation statement ? statement.Operation : bodyOps[^1];
                int stride = TransactionFsmBir.SignedStride(latch, local);
                bool ascending = condition.OperatorKind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual;
                bool descending = condition.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual;
                if (!(ascending && stride > 0 || descending && stride < 0))
                    throw new InvalidDataException("While latch must advance towards the proved bound.");
                bool inclusive = condition.OperatorKind is BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual;
                bool runtimeBound = !bound.ConstantValue.HasValue;
                int limit = bound switch
                {
                    { ConstantValue: { HasValue: true, Value: int value } } => value,
                    _ when OuterLimit(bound, descending) is int outer => outer,
                    _ when TransactionFsmBir.FormalRange(bound) is { } range => ascending ? range.Maximum : range.Minimum,
                    _ => throw new InvalidDataException("Unproved while limit.")
                };
                // A while local can outlive the loop. Never apply the body's
                // induction range to an address using the final counter.
                if (body.DescendantsAndSelf().OfType<ILocalReferenceOperation>().Any(use =>
                    SymbolEqualityComparer.Default.Equals(use.Local, local) &&
                    !loopWhile.Syntax.Span.Contains(use.Syntax.Span)))
                    throw new InvalidDataException("While counter escapes its proved range.");
                if (runtimeBound && bound is not ILocalReferenceOperation)
                {
                    var parameter = bound.DescendantsAndSelf().OfType<IParameterReferenceOperation>().Single().Parameter;
                    if (loopWhile.Body.DescendantsAndSelf().OfType<IParameterReferenceOperation>().Any(use =>
                        SymbolEqualityComparer.Default.Equals(use.Parameter, parameter) &&
                        use.Parent is not (IBinaryOperation or IConversionOperation or IArrayElementReferenceOperation
                            or IArgumentOperation { Parameter.RefKind: RefKind.None })))
                        throw new InvalidDataException("While limit is not invariant.");
                }
                long distance = (ascending ? (long)limit - first : (long)first - limit) + (inclusive ? 1 : 0);
                long magnitude = Math.Abs((long)stride);
                long trips = distance <= 0 ? 0 : (distance + magnitude - 1) / magnitude;
                long exit = first + trips * stride;
                if (trips >= expansionBudget || exit is < int.MinValue or > int.MaxValue)
                    throw new InvalidDataException("While induction exceeds the expansion or integer bound.");
                for (int j = 0; j < bodyOps.Length - 1; j++)
                    foreach (var use in bodyOps[j].DescendantsAndSelf().OfType<ILocalReferenceOperation>())
                        if (SymbolEqualityComparer.Default.Equals(use.Local, local) &&
                            use.Parent is not (IBinaryOperation or IUnaryOperation or IConversionOperation or
                                IArrayElementReferenceOperation) &&
                            use.Parent is not IArgumentOperation { Parameter.RefKind: RefKind.None })
                            throw new InvalidDataException("While induction escapes or is modified in the body.");
                if (trips > 0 && boundWhiles.Add(loopWhile))
                {
                    long last = exit - stride;
                    long upper = Math.Max(first, last) + 1;
                    if (upper > int.MaxValue) throw new InvalidDataException("While induction range exceeds Int32.");
                    Register(loopWhile, local, (int)Math.Min(first, last), (int)upper);
                }
                for (long j = 0; j < trips; j++)
                {
                    if (runtimeBound) yield return loopWhile;
                    else foreach (var item in Flatten(loopWhile.Body)) yield return item;
                }
                yield break;
            }
            if (op is IForLoopOperation loop)
            {
                int nesting = 1;
                for (var parent = loop.Parent; parent is not null; parent = parent.Parent)
                    if (parent is ILoopOperation && ++nesting > 64)
                        throw new InvalidDataException("Helper loop nesting exceeds the control depth budget.");
                int trips = TripCount(loop, out bool runtime);
                foreach (var init in Flatten(loop.Before[0])) yield return init;
                for (int i = 0; i < trips; i++)
                {
                    if (runtime) yield return loop;
                    else foreach (var item in Flatten(loop.Body)) yield return item;
                    foreach (var item in Flatten(loop.AtLoopBottom[0])) yield return item;
                }
                yield break;
            }
            if (op is IBlockOperation or IVariableDeclarationGroupOperation or IVariableDeclarationOperation)
            {
                foreach (var child in op.ChildOperations)
                foreach (var item in Flatten(child)) yield return item;
            }
            else yield return op is IExpressionStatementOperation expr ? expr.Operation : op;
        }

        TransactionHelperFlow Plan(IEnumerable<IOperation> statements, int depth)
        {
            if (depth > 64) throw new InvalidDataException("Transaction helper control exceeds the nesting limit.");
            var steps = ImmutableArray.CreateBuilder<(IOperation, Split?)>();
            bool canFallThrough = true;
            foreach (var op in statements.SelectMany(Flatten))
            {
                token.ThrowIfCancellationRequested();
                if (--remaining < 0) throw new InvalidDataException("Cyclic helper expansion budget exceeded.");
                if (op is IWhileLoopOperation guarded)
                {
                    steps.Add((op, new Split(guarded.Condition!, Plan([guarded.Body], depth + 1),
                        Plan([], depth + 1))));
                    continue;
                }
                if (op is IForLoopOperation iteration)
                {
                    // Reuse the ordinary split/phi and retired-path machinery.
                    // The synthetic counter advances outside the guard and
                    // has no uses after this loop.
                    steps.Add((op, new Split(iteration.Condition!, Plan([iteration.Body], depth + 1),
                        Plan([], depth + 1))));
                    continue;
                }
                // Control transfers must be represented by the shared successor model.
                // Treating an unknown statement as an effect leaf would lose its edges.
                if (op is ILoopOperation or ISwitchOperation or IBranchOperation or ITryOperation or
                    IThrowOperation or IUsingOperation or ILockOperation or ILabeledOperation or
                    ILocalFunctionOperation || op.Kind is OperationKind.YieldReturn or OperationKind.YieldBreak)
                    throw new InvalidDataException("Unsupported transaction helper control transfer.");
                if (op is IConditionalOperation { WhenTrue: { } yes } branch)
                {
                    var left = Plan([yes], depth + 1);
                    var right = Plan(branch.WhenFalse is { } no ? [no] : [], depth + 1);
                    steps.Add((op, new Split(branch, left, right)));
                    canFallThrough = left.CanFallThrough || right.CanFallThrough;
                    if (!canFallThrough) break;
                }
                else
                {
                    steps.Add((op, null));
                    if (op is IReturnOperation) { canFallThrough = false; break; }
                }
            }
            return new(steps.ToImmutable(), canFallThrough);
        }
        return Plan(body.Operations, 0);
    }
}

/// <summary>Caller actuals execute in the enclosing path. Only the body enters
/// the call site. The block-local ordinal identifies the effect within the projection.</summary>
internal sealed class TransactionInvocationPath
{
    private string path = string.Empty;

    internal IDisposable Enter(IInvocationOperation call)
    {
        var frame = new Frame(this, path);
        path = Site(path, call.Syntax);
        return frame;
    }

    private sealed class Frame(TransactionInvocationPath owner, string previous) : IDisposable
    {
        public void Dispose() => owner.path = previous;
    }

    private static string Site(string parent, SyntaxNode syntax)
    {
        string file = syntax.SyntaxTree.FilePath.Replace('\\', '/');
        string site = FormattableString.Invariant($"{parent}/{file.Length}:{file}/{syntax.SpanStart}/{syntax.Span.Length}");
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(site)));
    }

    internal static bool MatchesWrite(string source, string block, int sequence)
    {
        // AccessId binds either the root symbol or its nested invocation path.
        // Retained SSA can verify the site shape and the exact per-bank ordinal
        // without recovering Roslyn objects or claiming fresh source evidence.
        var parts = source.Split('/', 4);
        return parts.Length == 4 && parts[0].Length == "mem_write_".Length + 64 &&
            parts[0].StartsWith("mem_write_", StringComparison.Ordinal) &&
            parts[0]["mem_write_".Length..].All(char.IsAsciiHexDigit) &&
            parts[1] == block && parts[2] == sequence.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
            int.TryParse(parts[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                out var spanStart) && parts[3] == spanStart.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    internal string AccessId(string symbol, string block, int sequence, IOperation element)
    {
        // Keep the public root-only source report representation stable.
        string origin = path.Length == 0 ? symbol : Site(symbol + "/" + path, element.Syntax);
        return FormattableString.Invariant($"{origin}/{block}/{sequence}/{element.Syntax.SpanStart}");
    }
}
