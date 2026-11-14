using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Namespace traversal is deliberately independent of the syntax traversal used by the inventory.
internal static class InventoryCompleteness
{
    internal static bool IsSourceTypeSyntax(SyntaxNode node) =>
        node is TypeDeclarationSyntax or EnumDeclarationSyntax or DelegateDeclarationSyntax;

    internal static string Identity(INamedTypeSymbol symbol) =>
        symbol.ContainingAssembly.Identity + "|" + (symbol.GetDocumentationCommentId() ?? symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));

    internal static INamedTypeSymbol[] SourceTypes(CSharpCompilation compilation)
    {
        var result = new List<INamedTypeSymbol>();
        void VisitType(INamedTypeSymbol symbol)
        {
            if (symbol.TypeKind is TypeKind.Class or TypeKind.Struct or TypeKind.Interface or TypeKind.Enum or TypeKind.Delegate &&
                !symbol.IsImplicitlyDeclared && symbol.DeclaringSyntaxReferences.Length != 0)
                result.Add(symbol);
            foreach (var nested in symbol.GetTypeMembers()) VisitType(nested);
        }
        void VisitNamespace(INamespaceSymbol space)
        {
            foreach (var symbol in space.GetTypeMembers()) VisitType(symbol);
            foreach (var child in space.GetNamespaceMembers()) VisitNamespace(child);
        }
        VisitNamespace(compilation.Assembly.GlobalNamespace);
        return result.OrderBy(Identity, StringComparer.Ordinal).ToArray();
    }

    internal static object Check(IEnumerable<CSharpCompilation> compilations,
        IReadOnlyDictionary<INamedTypeSymbol, List<SyntaxNode>> observed)
    {
        var expected = compilations.SelectMany(SourceTypes).ToArray();
        var expectedSet = expected.ToHashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        var actualSet = observed.Keys.ToHashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        var missing = expectedSet.Except(actualSet, SymbolEqualityComparer.Default).Cast<INamedTypeSymbol>().Select(Identity).Order(StringComparer.Ordinal).ToArray();
        var unexpected = actualSet.Except(expectedSet, SymbolEqualityComparer.Default).Cast<INamedTypeSymbol>().Select(Identity).Order(StringComparer.Ordinal).ToArray();
        var mismatches = expected.Where(symbol => observed.TryGetValue(symbol, out var declarations) &&
            (declarations.Count != symbol.DeclaringSyntaxReferences.Length ||
             !symbol.DeclaringSyntaxReferences.All(reference => declarations.Any(declaration =>
                 declaration.SyntaxTree == reference.SyntaxTree && declaration.Span == reference.Span))))
            .Select(Identity).Order(StringComparer.Ordinal).ToArray();
        if (missing.Length != 0 || unexpected.Length != 0 || mismatches.Length != 0)
            throw new InvalidDataException("Inventory does not cover compilation symbols/partial declarations: " + string.Join(", ", missing.Concat(unexpected).Concat(mismatches)));
        return new { method = "assembly-namespace-and-nested-symbol-traversal", scope = "active source-declared named types (class, struct, interface, enum, delegate) in replayed compilations; not proof of compiler-equivalent inputs",
            expectedTypeCount = expected.Length, observedTypeCount = observed.Count,
            expectedDeclarationCount = expected.Sum(symbol => symbol.DeclaringSyntaxReferences.Length),
            observedDeclarationCount = observed.Values.Sum(declarations => declarations.Count),
            missing, unexpected, declarationMismatches = mismatches, complete = true };
    }

    internal static void SelfTest()
    {
        var parse = new CSharpParseOptions(preprocessorSymbols: ["ACTIVE"]);
        var first = CSharpSyntaxTree.ParseText("namespace N; partial struct Processor { public class Nested {} } record Record(int X); enum Mode { One } delegate void Callback(int value);\n#if ACTIVE\nclass Enabled {}\n#else\nclass Disabled {}\n#endif", parse, "first.cs");
        var second = CSharpSyntaxTree.ParseText("namespace N; partial struct Processor { public struct Other {} } record struct Value(int X);", parse, "second.cs");
        var generated = CSharpSyntaxTree.ParseText("namespace N; partial struct Processor { public class GeneratedNested {} }", parse, "generator.g.cs");
        var compilation = CSharpCompilation.Create("Fixture", [first, second, generated]);
        var observed = new Dictionary<INamedTypeSymbol, List<SyntaxNode>>(SymbolEqualityComparer.Default);
        foreach (var tree in compilation.SyntaxTrees)
        foreach (var declaration in tree.GetRoot().DescendantNodes().Where(IsSourceTypeSyntax))
        {
            var symbol = (INamedTypeSymbol)compilation.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;
            if (!observed.TryGetValue(symbol, out var declarations)) observed.Add(symbol, declarations = []);
            declarations.Add(declaration);
        }
        Check([compilation], observed);
        if (observed.Count != 9 || !observed.Keys.Any(symbol => symbol.TypeKind == TypeKind.Enum && symbol.Name == "Mode") ||
            !observed.Keys.Any(symbol => symbol.TypeKind == TypeKind.Delegate && symbol.Name == "Callback") ||
            SourceTypes(compilation).Any(symbol => symbol.Name == "Disabled")) throw new Exception("Active/nested/record/enum/delegate inventory failed.");
        var processor = observed.Keys.Single(symbol => symbol.Name == "Processor");
        if (observed[processor].Count != 3) throw new Exception("Partial merge failed.");
        observed[processor].RemoveAt(2);
        ExpectRefusal(() => Check([compilation], observed), "missing partial");
        observed.Remove(processor);
        ExpectRefusal(() => Check([compilation], observed), "missing symbol");
        Console.WriteLine("Inventory completeness: active defines, nested classes/structs, records, enums, delegates, generated partial merge and missing-symbol/partial refusals passed.");
    }

    private static void ExpectRefusal(Action action, string scenario)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Inventory accepted " + scenario);
    }
}
