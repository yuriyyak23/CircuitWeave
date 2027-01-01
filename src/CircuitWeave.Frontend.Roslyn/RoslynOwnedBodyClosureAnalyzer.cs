using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.CSharp;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Stable refusal codes for the bounded owned-method call-graph preflight.</summary>
public static class RoslynOwnedClosureDiagnosticCodes
{
    public const string MissingBody = "HWC0301";
    public const string UnpinnedSource = "HWC0302";
    public const string ExternalCall = "HWC0303";
    public const string RecursiveCall = "HWC0304";
    public const string MethodBudget = "HWC0305";
    public const string DynamicDispatch = "HWC0306";
    public const string CompilationErrors = "HWC0307";
}

/// <summary>A diagnostic refusal, never a partial closure treated as complete.</summary>
public sealed class RoslynOwnedClosureException(string code, string message)
    : Exception($"{code}: {message}")
{
    public string Code { get; } = code;
}

/// <summary>One source-owned method body, including its exact syntax fingerprint.</summary>
public sealed record RoslynOwnedMethodBody(string Symbol, string SourcePath,
    string SourceDigest, string BodyDigest, IReadOnlyList<string> Calls);

/// <summary>
/// Immutable bounded call-graph inventory. Does not represent a signed PE/assembly
/// digest, Roslyn effect analysis, or independent source provenance.
/// </summary>
public sealed record RoslynOwnedBodyClosure(IReadOnlyList<RoslynOwnedMethodBody> Methods,
    string CanonicalDigest);

/// <summary>
/// Refuses references whose method bodies are absent or not pinned within this
/// compilation. This is a necessary, not sufficient, hardware-admission step.
/// </summary>
public sealed class RoslynOwnedBodyClosureAnalyzer
{
    public RoslynOwnedBodyClosure Analyze(Compilation compilation, IMethodSymbol root,
        IReadOnlyDictionary<string, string> pinnedTrees, int maxMethods = 128,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(pinnedTrees);
        if (maxMethods < 1 || maxMethods > 4096)
            Refuse(RoslynOwnedClosureDiagnosticCodes.MethodBudget, "Method budget must be between 1 and 4096.");

        if (compilation.GetDiagnostics(cancellationToken)
            .Any(d => d.Severity == DiagnosticSeverity.Error))
            Refuse(RoslynOwnedClosureDiagnosticCodes.CompilationErrors,
                "Compilation contains errors; resolving an incomplete call graph is forbidden.");

        Dictionary<IMethodSymbol, RoslynOwnedMethodBody> visited = new Dictionary<IMethodSymbol, RoslynOwnedMethodBody>(SymbolEqualityComparer.Default);
        HashSet<IMethodSymbol> active = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        HashSet<SyntaxTree> treeSet = compilation.SyntaxTrees.ToHashSet();
        HashSet<IMethodSymbol> immediateLocalTargets = new(SymbolEqualityComparer.Default);

        void Walk(IMethodSymbol method)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IMethodSymbol original = method.OriginalDefinition;
            if (SymbolEqualityComparer.Default.Equals(original, root.OriginalDefinition) &&
                original.MethodKind != MethodKind.Ordinary)
                Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                    "The call-closure root must remain an ordinary method.");
            if (active.Contains(original))
                Refuse(RoslynOwnedClosureDiagnosticCodes.RecursiveCall,
                    $"Recursive call graph: {Signature(original)}");
            if (visited.ContainsKey(original))
                return;
            if (visited.Count + active.Count >= maxMethods)
                Refuse(RoslynOwnedClosureDiagnosticCodes.MethodBudget,
                    "Method closure exceeds the bounded method budget.");
            if (!SymbolEqualityComparer.Default.Equals(original.ContainingAssembly, compilation.Assembly))
                Refuse(RoslynOwnedClosureDiagnosticCodes.ExternalCall,
                    $"Method is not source-owned by the primary compilation: {Signature(original)}");
            if (original.MethodKind is not (MethodKind.Ordinary or MethodKind.LocalFunction) || original.IsAbstract ||
                original.IsVirtual || original.IsOverride || original.IsGenericMethod ||
                original.ContainingType.IsGenericType || original.IsExtern)
                Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                    $"Method dispatch or specialization cannot be proven static: {Signature(original)}");

            SyntaxNode[] declarations = original.DeclaringSyntaxReferences
                .Select(r => r.GetSyntax(cancellationToken))
                .Where(syntax => original.MethodKind == MethodKind.Ordinary
                    ? syntax is MethodDeclarationSyntax
                    : syntax is LocalFunctionStatementSyntax)
                .ToArray();
            if (declarations.Length != 1 ||
                original.MethodKind == MethodKind.Ordinary && declarations[0] is MethodDeclarationSyntax ordinary &&
                    ordinary.Body is null && ordinary.ExpressionBody is null ||
                original.MethodKind == MethodKind.LocalFunction && declarations[0] is LocalFunctionStatementSyntax localFunction &&
                    (!localFunction.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                     localFunction.Body is null && localFunction.ExpressionBody is null))
                Refuse(RoslynOwnedClosureDiagnosticCodes.MissingBody,
                    $"Exactly one source-owned executable declaration is required: {Signature(original)}");

            SyntaxNode declaration = declarations[0];
            if (original.MethodKind == MethodKind.LocalFunction &&
                !immediateLocalTargets.Contains(original))
                Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                    "A local function is admitted only as an immediate static delegate target.");
            SyntaxTree tree = declaration.SyntaxTree;
            if (!treeSet.Contains(tree))
                Refuse(RoslynOwnedClosureDiagnosticCodes.UnpinnedSource,
                    "Declaration is outside the provided compilation.");
            string path = tree.FilePath.Replace('\\', '/');
            string treeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(tree);
            if (!pinnedTrees.TryGetValue(path, out string? pinned) || !string.Equals(treeDigest, pinned,
                StringComparison.Ordinal))
                Refuse(RoslynOwnedClosureDiagnosticCodes.UnpinnedSource,
                    $"Missing or stale pinned source-tree digest for {path}.");

            active.Add(original);
            SemanticModel model = compilation.GetSemanticModel(tree);
            SortedSet<string> calls = new SortedSet<string>(StringComparer.Ordinal);
            IOperation? bodyOperation = ImmediateStaticDelegate.GetOwnedBody(model, declaration, cancellationToken);
            if (bodyOperation is null)
                Refuse(RoslynOwnedClosureDiagnosticCodes.MissingBody,
                    $"Owned declaration has no validated semantic body: {Signature(original)}");
            SyntaxNode body = declaration switch
            {
                MethodDeclarationSyntax ordinaryMethod => (SyntaxNode?)ordinaryMethod.Body ?? ordinaryMethod.ExpressionBody!,
                LocalFunctionStatementSyntax local => (SyntaxNode?)local.Body ?? local.ExpressionBody!.Expression,
                _ => throw new InvalidOperationException("Unsupported owned declaration syntax.")
            };
            foreach (InvocationExpressionSyntax? invocation in OwnedInvocations(body)
                .OrderBy(x => x.SpanStart))
            {
                cancellationToken.ThrowIfCancellationRequested();
                SymbolInfo info = model.GetSymbolInfo(invocation, cancellationToken);
                if (info.Symbol is not IMethodSymbol || info.CandidateReason != CandidateReason.None)
                    Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                        $"Invocation has no unique compile-time method: {invocation}");
                IMethodSymbol target = (IMethodSymbol)info.Symbol!;
                if (Behavioral.OwnedConstantLookup.IsOwnedDimensionCall(model, invocation, cancellationToken)) continue;
                bool resolvedImmediate = false;
                if (target.MethodKind == MethodKind.DelegateInvoke &&
                    model.GetOperation(invocation, cancellationToken) is IInvocationOperation delegateCall &&
                    ImmediateStaticDelegate.TryResolve(delegateCall, out IMethodSymbol exactTarget) &&
                    SymbolEqualityComparer.Default.Equals(exactTarget.ContainingAssembly, compilation.Assembly))
                {
                    resolvedImmediate = true;
                    if (exactTarget.MethodKind == MethodKind.LocalFunction)
                        immediateLocalTargets.Add(exactTarget.OriginalDefinition);
                    target = exactTarget;
                }
                if (target.MethodKind == MethodKind.LocalFunction &&
                    model.GetOperation(invocation, cancellationToken) is IInvocationOperation directCall &&
                    ImmediateStaticDelegate.TryResolveDirectLocal(directCall, out var directTarget) &&
                    SymbolEqualityComparer.Default.Equals(directTarget, target))
                {
                    resolvedImmediate = true;
                    immediateLocalTargets.Add(directTarget.OriginalDefinition);
                }
                if (target.MethodKind == MethodKind.LocalFunction && !resolvedImmediate)
                    Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                        "The local call lacks an exact capture-free static target.");
                if (target.MethodKind == MethodKind.DelegateInvoke || target.IsVirtual ||
                    target.IsAbstract || target.IsOverride || target.IsGenericMethod)
                    Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                        $"Invocation uses unsupported dispatch: {invocation}");
                calls.Add(Signature(target.OriginalDefinition));
                Walk(target);
            }
            active.Remove(original);

            string signature = Signature(original);
            string bodyHash = Digest(Encoding.UTF8.GetBytes(body.ToFullString()));
            visited.Add(original, new RoslynOwnedMethodBody(signature, path, treeDigest,
                bodyHash, calls.ToArray()));
        }

        Walk(root);
        RoslynOwnedMethodBody[] methods = visited.Values.OrderBy(x => x.Symbol, StringComparer.Ordinal).ToArray();
        StringBuilder sb = new StringBuilder("CircuitWeave/roslyn-owned-call-closure/v1\n");
        foreach (RoslynOwnedMethodBody? method in methods)
        {
            sb.Append(method.Symbol).Append('\n').Append(method.SourcePath).Append('\n')
                .Append(method.SourceDigest).Append('\n').Append(method.BodyDigest).Append('\n');
            foreach (string callee in method.Calls)
                sb.Append("call:").Append(callee).Append('\n');
        }
        return new RoslynOwnedBodyClosure(methods, Digest(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static string Signature(IMethodSymbol method)
    {
        string prefix = method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            .Replace("global::", "", StringComparison.Ordinal) + ".";
        if (method.MethodKind != MethodKind.LocalFunction)
            return prefix + method.MetadataName + "(" +
                string.Join(",", method.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))) +
                "):" + RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType);

        IMethodSymbol? owner = method.ContainingSymbol as IMethodSymbol;
        if (owner?.MethodKind != MethodKind.Ordinary)
            Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                "Nested local-function owners are outside the immediate static profile.");
        SyntaxNode declaration = method.DeclaringSyntaxReferences.Select(site => site.GetSyntax())
            .OfType<LocalFunctionStatementSyntax>().Single();
        return Signature(owner) + "/local@" + declaration.SpanStart.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" +
            method.MetadataName + "(" + string.Join(",", method.Parameters.Select(p =>
                RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))) + "):" +
            RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType);
    }

    internal static IEnumerable<InvocationExpressionSyntax> OwnedInvocations(SyntaxNode body) =>
        body.DescendantNodesAndSelf(descendIntoChildren: node => node is not LocalFunctionStatementSyntax)
            .OfType<InvocationExpressionSyntax>();

    private static string Digest(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Refuse(string code, string message) =>
        throw new RoslynOwnedClosureException(code, message);
}
