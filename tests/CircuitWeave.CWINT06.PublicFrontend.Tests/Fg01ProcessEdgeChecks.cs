using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

internal static class Fg01ProcessEdgeChecks
{
    public static void Run()
    {
        CheckMultiRootAliasFacts();
        const string source = """
            class Memory {}
            class Cpu
            {
                int ProcessOp(Memory memory, Memory other, Cpu cpu)
                {
                    Ops.STA(memory, this);
                    Ops.STA(memory, cpu);
                    Ops.STA(other, this);
                    return 0;
                }
            }
            static class Ops { public static void STA(Memory memory, Cpu cpu) {} }
            """;
        var tree = CSharpSyntaxTree.ParseText(source);
        var compilation = CSharpCompilation.Create("ProcessEdgeFixture", [tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Process edge fixture did not compile.");
        var process = compilation.GetTypeByMetadataName("Cpu")!.GetMembers("ProcessOp")
            .OfType<IMethodSymbol>().Single();
        var model = compilation.GetSemanticModel(tree);
        var calls = tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Select(node => model.GetOperation(node) as IInvocationOperation
                ?? throw new InvalidOperationException("Missing typed invocation.")).ToArray();
        CoreObjectIdentityAnalyzer.RequireProcessEdge(process, calls[0]);
        foreach (var call in calls.Skip(1))
        {
            try
            {
                CoreObjectIdentityAnalyzer.RequireProcessEdge(process, call);
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("CWID025", StringComparison.Ordinal))
            {
                continue;
            }
            throw new InvalidOperationException("Foreign ProcessOp receiver or memory accepted.");
        }
        foreach (var variant in new[]
        {
            ("class Cpu { int ProcessOp(Memory m) { Ops.STA(ref m, this); return 0; } }",
             "static class Ops { public static void STA(ref Memory m, Cpu c) {} }", false, RefKind.Ref),
            ("class Cpu { int ProcessOp(Memory m, Cpu c) { Ops.STA(m, ref c); return 0; } }",
             "static class Ops { public static void STA(Memory m, ref Cpu c) {} }", false, RefKind.Ref),
            ("struct Cpu { int ProcessOp(Memory m) { Ops.STA(m, this); return 0; } }",
             "static class Ops { public static void STA(Memory m, Cpu c) {} }", false, RefKind.None),
            ("class Cpu { static int ProcessOp(Memory m, Cpu c) { Ops.STA(m, c); return 0; } }",
             "static class Ops { public static void STA(Memory m, Cpu c) {} }", true, RefKind.None)
        })
        {
            var variantTree = CSharpSyntaxTree.ParseText("class Memory {} " + variant.Item1 + variant.Item2);
            var variantCompilation = CSharpCompilation.Create("Variant", [variantTree],
                [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            if (variantCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new InvalidOperationException("Invalid variant.");
            var method = variantCompilation.GetTypeByMetadataName("Cpu")!.GetMembers("ProcessOp")
                .OfType<IMethodSymbol>().Single();
            var syntax = variantTree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
            var operation = (IInvocationOperation)variantCompilation.GetSemanticModel(variantTree).GetOperation(syntax)!;
            if (method.IsStatic != variant.Item3 ||
                (variant.Item4 == RefKind.Ref && !operation.Arguments.Any(a => a.Parameter?.RefKind == RefKind.Ref)))
                throw new InvalidOperationException("Unexpected variant binding.");
            try { CoreObjectIdentityAnalyzer.RequireProcessEdge(method, operation); }
            catch (InvalidDataException ex) when (ex.Message.Contains("CWID025", StringComparison.Ordinal) &&
                ex.Message.Contains(operation.Syntax.Span.ToString(), StringComparison.Ordinal)) { continue; }
            throw new InvalidOperationException("Invalid variant accepted.");
        }
        Console.WriteLine("Isolated CWID025 receiver and memory checks PASS.");
    }

    private static void CheckMultiRootAliasFacts()
    {
        const string source = "class Cpu {} class Memory {} static class Roots { static void Pair(Cpu first, Cpu second, Memory shared) {} }";
        var tree = CSharpSyntaxTree.ParseText(source);
        var compilation = CSharpCompilation.Create("MultiRootIdentityFixture", [tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Multi-root identity fixture did not compile.");
        var pair = compilation.GetTypeByMetadataName("Roots")!.GetMembers("Pair").OfType<IMethodSymbol>().Single();
        var facts = CoreObjectIdentityAnalyzer.Analyze(compilation, pair);
        var cpus = facts.Objects.Where(item => item.Kind == CoreObjectKind.Cpu).ToArray();
        var memories = facts.Objects.Where(item => item.Kind == CoreObjectKind.Memory).ToArray();
        if (!facts.Accepted || cpus.Length != 2 || memories.Length != 1 ||
            facts.Compare(cpus[0].Id, cpus[1].Id) != CoreAliasRelation.MayAlias ||
            facts.Compare(memories[0].Id, memories[0].Id) != CoreAliasRelation.MustAlias)
            throw new InvalidOperationException("Multi-root alias facts differ from conservative formal identity rules.");
        Console.WriteLine("FG01 multi-root alias facts PASS (formal identities only).");
    }
}
