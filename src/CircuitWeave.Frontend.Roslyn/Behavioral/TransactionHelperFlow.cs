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
        int remaining = 256;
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
                loop.Condition is not IBinaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: BinaryOperatorKind.LessThan, LeftOperand: ILocalReferenceOperation test,
                    RightOperand: var bound } ||
                loop.AtLoopBottom is not [IExpressionStatementOperation { Operation:
                    IIncrementOrDecrementOperation { Kind: OperationKind.Increment, IsChecked: false,
                        OperatorMethod: null, Target: ILocalReferenceOperation step } }] ||
                !SymbolEqualityComparer.Default.Equals(test.Local, init.Symbol) ||
                !SymbolEqualityComparer.Default.Equals(step.Local, init.Symbol))
                throw new InvalidDataException("Expected a bounded int helper induction.");
            // A by-value formal cannot change during the loop. The mask
            // bounds every possible trip count, including zero.
            runtime = !bound.ConstantValue.HasValue;
            int end = bound switch
            {
                { ConstantValue: { HasValue: true, Value: int limit } } => limit,
                IBinaryOperation { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null,
                    IsLifted: false, Type.SpecialType: SpecialType.System_Int32,
                    LeftOperand: IParameterReferenceOperation { Parameter: { RefKind: RefKind.None,
                        Type.SpecialType: SpecialType.System_Int32 } },
                    RightOperand.ConstantValue: { HasValue: true, Value: int mask } }
                    when first == 0 && mask is > 0 and <= 32 => mask,
                _ => throw new InvalidDataException("Unproved helper loop upper bound.")
            };
            if ((long)end - first is < 1 or > 32)
                throw new InvalidDataException("Helper induction exceeds expansion limit.");
            foreach (var op in loop.Body.DescendantsAndSelf())
            {
                if (op is IBranchOperation ||
                    op is ILocalReferenceOperation local &&
                    SymbolEqualityComparer.Default.Equals(local.Local, init.Symbol) &&
                    local.Parent is not (IBinaryOperation or IConversionOperation or
                        IArrayElementReferenceOperation or IArgumentOperation { Parameter.RefKind: RefKind.None }))
                    throw new InvalidDataException("Helper induction must be read-only and single-entry.");
            }
            bindRange?.Invoke(init.Symbol, first, end);
            tripCounts.Add(loop, (end - first, runtime));
            return end - first;
        }

        IEnumerable<IOperation> Flatten(IOperation op)
        {
            token.ThrowIfCancellationRequested();
            if (op is IForLoopOperation loop)
            {
                int nesting = 1;
                for (var parent = loop.Parent; parent is not null; parent = parent.Parent)
                    if (parent is ILoopOperation && ++nesting > 2)
                        throw new InvalidDataException("Helper loop nesting exceeds two levels.");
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
            var ordered = statements.SelectMany(Flatten).Take(remaining + 1).ToArray();
            var steps = ImmutableArray.CreateBuilder<(IOperation, Split?)>();
            bool canFallThrough = true;
            for (int i = 0; i < ordered.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (--remaining < 0) throw new InvalidDataException("Cyclic helper expansion budget exceeded.");
                var op = ordered[i];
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

    internal string AccessId(string symbol, string block, int sequence, IArrayElementReferenceOperation element)
    {
        // Keep the public root-only source report representation stable.
        string origin = path.Length == 0 ? symbol : Site(symbol + "/" + path, element.Syntax);
        return FormattableString.Invariant($"{origin}/{block}/{sequence}/{element.Syntax.SpanStart}");
    }
}
