using System.Security.Cryptography;
using System.Text;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One independently compiled and source-pinned node in a bounded project graph.</summary>
public sealed record RoslynProjectCompilationNode(Compilation Compilation,
    IReadOnlyDictionary<string, string> PinnedTrees, string ProjectId = "",
    ReadOnlyMemory<byte>? MetadataImage = null);

/// <summary>A source-owned method body qualified by the assembly that owns its compilation.</summary>
public sealed record RoslynProjectOwnedMethodBody(string AssemblyIdentity, string Symbol,
    string SourcePath, string SourceDigest, string BodyDigest, IReadOnlyList<string> Calls);

public sealed record RoslynProjectOwnedBodyClosure(
    IReadOnlyList<RoslynProjectOwnedMethodBody> Methods, string CanonicalDigest);

/// <summary>
/// Walks a call closure across separate compilations. Calls are rebound by documentation
/// declaration ID into the compilation whose assembly identity matches the referenced symbol;
/// project source is never flattened into the caller's assembly.
/// </summary>
public sealed class RoslynProjectGraphOwnedClosureAnalyzer
{
    public const int MaxProjectNodes = 64;
    public const int MaxSourceTrees = 2048;

    public RoslynProjectOwnedBodyClosure Analyze(Compilation rootCompilation, IMethodSymbol root,
        IReadOnlyList<RoslynProjectCompilationNode> nodes, int maxMethods = 128,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rootCompilation);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(nodes);
        if (maxMethods is < 1 or > 4096)
            Refuse(RoslynOwnedClosureDiagnosticCodes.MethodBudget, "Method budget must be between 1 and 4096.");
        if (nodes.Count is < 1 or > MaxProjectNodes ||
            nodes.Sum(node => node?.Compilation?.SyntaxTrees.Count() ?? MaxSourceTrees + 1) > MaxSourceTrees)
            Refuse(RoslynOwnedClosureDiagnosticCodes.UnpinnedSource,
                $"Project graph must contain 1–{MaxProjectNodes} nodes and at most {MaxSourceTrees} source trees.");

        Dictionary<string, RoslynProjectCompilationNode> byAssembly = new(StringComparer.Ordinal);
        foreach (RoslynProjectCompilationNode node in nodes)
        {
            if (node?.Compilation is null || node.PinnedTrees is null ||
                !byAssembly.TryAdd(node.Compilation.Assembly.Identity.ToString(), node))
                Refuse(RoslynOwnedClosureDiagnosticCodes.UnpinnedSource,
                    "Project graph contains a missing or duplicate assembly compilation node.");
            foreach ((string path, string digest) in node.PinnedTrees)
                if (!SafeSourcePath(path) || digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit) ||
                    node.Compilation.SyntaxTrees.Count(tree => tree.FilePath.Replace('\\', '/') == path) != 1)
                    Refuse(RoslynOwnedClosureDiagnosticCodes.UnpinnedSource,
                        "Project graph source pins must uniquely name normalized relative paths and SHA-256 values.");
        }
        if (!byAssembly.ContainsKey(rootCompilation.Assembly.Identity.ToString()))
            Refuse(RoslynOwnedClosureDiagnosticCodes.UnpinnedSource,
                "Root compilation is absent from the pinned project graph.");

        Dictionary<IMethodSymbol, RoslynProjectOwnedMethodBody> visited =
            new(SymbolEqualityComparer.Default);
        HashSet<string> active = new(StringComparer.Ordinal);

        void Walk(IMethodSymbol referencedMethod)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IMethodSymbol referenced = referencedMethod.OriginalDefinition;
            string assemblyIdentity = referenced.ContainingAssembly.Identity.ToString();
            if (!byAssembly.TryGetValue(assemblyIdentity, out RoslynProjectCompilationNode? node))
                Refuse(RoslynOwnedClosureDiagnosticCodes.ExternalCall,
                    $"Method assembly is not a pinned project graph node: {assemblyIdentity}::{Signature(referenced)}");
            Compilation compilation = node.Compilation;
            string declarationId = DocumentationCommentId.CreateDeclarationId(referenced) ?? "";
            IMethodSymbol[] declarations = declarationId.Length == 0 ? [] :
                DocumentationCommentId.GetSymbolsForDeclarationId(declarationId, compilation).OfType<IMethodSymbol>()
                    .Where(candidate => SymbolEqualityComparer.Default.Equals(candidate.ContainingAssembly,
                        compilation.Assembly) && Signature(candidate.OriginalDefinition) == Signature(referenced))
                    .Select(candidate => candidate.OriginalDefinition)
                    .Distinct<IMethodSymbol>(SymbolEqualityComparer.Default).ToArray();
            if (declarations.Length != 1)
                Refuse(RoslynOwnedClosureDiagnosticCodes.MissingBody,
                    $"Project graph node does not uniquely resolve source body {assemblyIdentity}::{Signature(referenced)}");
            IMethodSymbol method = declarations[0];
            string identity = assemblyIdentity + "::" + Signature(method);
            if (active.Contains(identity))
                Refuse(RoslynOwnedClosureDiagnosticCodes.RecursiveCall, "Recursive project graph call: " + identity);
            if (visited.ContainsKey(method)) return;
            if (visited.Count + active.Count >= maxMethods)
                Refuse(RoslynOwnedClosureDiagnosticCodes.MethodBudget, "Project graph closure exceeds the bounded method budget.");
            if (method.MethodKind != MethodKind.Ordinary || method.IsAbstract || method.IsVirtual ||
                method.IsOverride || method.IsGenericMethod || method.ContainingType.IsGenericType || method.IsExtern)
                Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                    "Project graph method uses unsupported dispatch or specialization: " + identity);
            MethodDeclarationSyntax[] syntax = method.DeclaringSyntaxReferences.Select(r => r.GetSyntax(cancellationToken))
                .OfType<MethodDeclarationSyntax>().ToArray();
            if (syntax.Length != 1 || syntax[0].Body is null && syntax[0].ExpressionBody is null)
                Refuse(RoslynOwnedClosureDiagnosticCodes.MissingBody,
                    "Exactly one source-owned executable declaration is required: " + identity);
            MethodDeclarationSyntax declaration = syntax[0];
            SyntaxTree tree = declaration.SyntaxTree;
            string path = tree.FilePath.Replace('\\', '/');
            string sourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(tree);
            if (!compilation.SyntaxTrees.Contains(tree) || !node.PinnedTrees.TryGetValue(path, out string? pinned) ||
                !string.Equals(sourceDigest, pinned, StringComparison.Ordinal))
                Refuse(RoslynOwnedClosureDiagnosticCodes.UnpinnedSource,
                    "Missing or stale project graph source pin: " + assemblyIdentity + ":" + path);
            if (compilation.GetDiagnostics(cancellationToken).Any(d => d.Severity == DiagnosticSeverity.Error))
                Refuse(RoslynOwnedClosureDiagnosticCodes.CompilationErrors,
                    "A pinned project graph compilation contains errors: " + assemblyIdentity);

            active.Add(identity);
            SemanticModel model = compilation.GetSemanticModel(tree);
            SortedSet<string> calls = new(StringComparer.Ordinal);
            SyntaxNode body = (SyntaxNode?)declaration.Body ?? declaration.ExpressionBody!;
            foreach (InvocationExpressionSyntax invocation in body.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()
                .OrderBy(x => x.SpanStart))
            {
                SymbolInfo info = model.GetSymbolInfo(invocation, cancellationToken);
                if (info.Symbol is not IMethodSymbol || info.CandidateReason != CandidateReason.None)
                    Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                        "Project graph invocation has no unique statically bound method: " + invocation);
                IMethodSymbol target = (IMethodSymbol)info.Symbol!;
                if (Behavioral.OwnedConstantLookup.IsOwnedDimensionCall(model, invocation, cancellationToken)) continue;
                if (target.MethodKind == MethodKind.DelegateInvoke || target.IsVirtual || target.IsAbstract ||
                    target.IsOverride || target.IsGenericMethod)
                    Refuse(RoslynOwnedClosureDiagnosticCodes.DynamicDispatch,
                        "Project graph invocation uses unsupported dispatch: " + invocation);
                calls.Add(target.ContainingAssembly.Identity + "::" + Signature(target.OriginalDefinition));
                Walk(target);
            }
            active.Remove(identity);
            string bodyDigest = Sha(Encoding.UTF8.GetBytes(body.ToFullString()));
            visited.Add(method, new(assemblyIdentity, Signature(method), path, sourceDigest, bodyDigest, calls.ToArray()));
        }

        Walk(root);
        RoslynProjectOwnedMethodBody[] ordered = visited.Values.OrderBy(m => m.AssemblyIdentity, StringComparer.Ordinal)
            .ThenBy(m => m.Symbol, StringComparer.Ordinal).ToArray();
        StringBuilder canonical = new("CircuitWeave/roslyn-project-owned-call-closure/v1\n");
        foreach (RoslynProjectOwnedMethodBody method in ordered)
        {
            canonical.Append(method.AssemblyIdentity).Append('\n').Append(method.Symbol).Append('\n')
                .Append(method.SourcePath).Append('\n').Append(method.SourceDigest).Append('\n')
                .Append(method.BodyDigest).Append('\n');
            foreach (string call in method.Calls) canonical.Append("call:").Append(call).Append('\n');
        }
        return new(ordered, Sha(Encoding.UTF8.GetBytes(canonical.ToString())));
    }

    private static string Signature(IMethodSymbol method) =>
        method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            .Replace("global::", "", StringComparison.Ordinal) + "." + method.MetadataName + "(" +
        string.Join(",", method.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))) +
        "):" + RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType);

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool SafeSourcePath(string path) => !string.IsNullOrWhiteSpace(path) &&
        path.Length <= 4096 && !path.StartsWith('/') && !path.Contains(':') && !path.Contains('\\') &&
        path.Split('/').All(part => part is not ("" or "." or ".."));
    [DoesNotReturn]
    private static void Refuse(string code, string message) => throw new RoslynOwnedClosureException(code, message);
}
