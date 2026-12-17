using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>One structured statement order for source Memory SSA and executable SSA.
/// Each split has one continuation in its parent block. A return has no successor.</summary>
internal sealed class TransactionHelperFlow
{
    internal sealed record Split(IConditionalOperation Branch, TransactionHelperFlow TruePath,
        TransactionHelperFlow FalsePath);

    internal ImmutableArray<(IOperation Statement, Split? Fork)> Steps { get; }
    internal bool CanFallThrough { get; }
    private TransactionHelperFlow(ImmutableArray<(IOperation, Split?)> steps, bool canFallThrough)
    {
        Steps = steps;
        CanFallThrough = canFallThrough;
    }


    internal static IEnumerable<IArgumentOperation> Actuals(IInvocationOperation call) =>
        call.Arguments.OrderBy(a => a.Syntax.SpanStart);

    internal static TransactionHelperFlow Build(IBlockOperation body, CancellationToken token)
    {
        // No individual invocation can exceed the existing caller expansion budget.
        int remaining = 256;
        IEnumerable<IOperation> Flatten(IOperation op)
        {
            token.ThrowIfCancellationRequested();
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
            var ordered = statements.SelectMany(Flatten).ToArray();
            var steps = ImmutableArray.CreateBuilder<(IOperation, Split?)>();
            bool canFallThrough = true;
            for (int i = 0; i < ordered.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (--remaining < 0) throw new InvalidDataException("Cyclic helper expansion budget exceeded.");
                var op = ordered[i];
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
