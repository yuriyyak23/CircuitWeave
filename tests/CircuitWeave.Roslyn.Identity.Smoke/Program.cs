using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

static void Check(bool condition, string reason)
{
    if (!condition) throw new Exception(reason);
}
static void Refuses(Action action, string code)
{
    try { action(); }
    catch (RoslynHardwareResolutionException ex)
    {
        Check(ex.Code == code, $"Expected {code}, got {ex.Code}: {ex.Message}");
        return;
    }
    throw new Exception($"Expected {code} refusal");
}
static CSharpCompilation Compile(string text, string path = "/isolated/golden/Scalar.cs",
    string assembly = "DemoAssembly")
{
    SyntaxTree tree = CSharpSyntaxTree.ParseText(text, path: path);
    return CSharpCompilation.Create(assembly, [tree],
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
}

string code = """
    namespace Demo
    {
        public static class Scalar
        {
            public static ulong AddWord(ulong a, ulong b) =>
                unchecked((ulong)(int)(uint)(a + b));
            public static ulong AddWord(int a, int b) => (ulong)(uint)(a+b);
        }
    }
    """;
CSharpCompilation compilation = Compile(code);
Check(!compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
    "synthetic C# compilation must be valid");
IMethodSymbol method = compilation.GetTypeByMetadataName("Demo.Scalar")!
    .GetMembers("AddWord").OfType<IMethodSymbol>()
    .Single(m => m.Parameters[0].Type.SpecialType == SpecialType.System_UInt64);
string fingerprint = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(compilation.SyntaxTrees.Single());
HardwareBindingSource source = new HardwareBindingSource
{
    Repository = "https://example.test/golden",
    Commit = new string('a', 40),
    Path = "golden/Scalar.cs",
    Assembly = "DemoAssembly",
    Type = "Demo.Scalar",
    Member = "AddWord",
    MemberKind = "method",
    ParameterTypes = ["System.UInt64", "System.UInt64"],
    ReturnType = "System.UInt64",
    GenericArity = 0,
    SourceDigest = fingerprint
};
source = source with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(method, source, fingerprint)
};
RoslynHardwareSymbolResolver resolver = new RoslynHardwareSymbolResolver();
ExactRoslynMethodResolution selection = resolver.ResolveWithEvidence(compilation, source);
Check(SymbolEqualityComparer.Default.Equals(selection.Method, method), "selected exact overload");
Check(selection.SourceDigest == fingerprint, "tree digest pinned");
Check(selection.SymbolDigest == source.SymbolDigest, "symbol digest pinned");
Check(SymbolEqualityComparer.Default.Equals(resolver.ResolveExactMethod(compilation, source), method),
    "interface method works");
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    ParameterTypes = ["System.Int32", "System.UInt64"]
}), HardwareBindingDiagnosticCodes.SignatureMismatch);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    ReturnType = "System.Int64"
}), HardwareBindingDiagnosticCodes.SignatureMismatch);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    Assembly = "WrongAssembly"
}), HardwareBindingDiagnosticCodes.BodyNotOwned);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    Path = "not-golden/Scalar.cs"
}), HardwareBindingDiagnosticCodes.BodyNotOwned);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    MemberKind = "field"
}), HardwareBindingDiagnosticCodes.SignatureMismatch);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    SourceDigest = new string('f', 64)
}), HardwareBindingDiagnosticCodes.StaleSource);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    SymbolDigest = new string('f', 64)
}), HardwareBindingDiagnosticCodes.StaleSource);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    SourceDigest = null
}), HardwareBindingDiagnosticCodes.StaleSource);
Refuses(() => resolver.ResolveExactMethod(compilation, source with
{
    Commit = "main"
}), HardwareBindingDiagnosticCodes.StaleSource);

// Prototype identity is a separate API: content-addressed at source and symbol level,
// explicitly carries a provenance gap, and remains unacceptable to the strict resolver.
HardwareBindingSource prototypeSource = source with { Commit = "NotEstablished" };
prototypeSource = prototypeSource with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(method,
        prototypeSource, fingerprint)
};
ExactRoslynMethodResolution prototypeSelection =
    resolver.ResolvePrototypeCandidateWithEvidence(compilation, prototypeSource);
Check(SymbolEqualityComparer.Default.Equals(prototypeSelection.Method, method) &&
      prototypeSelection.SourceDigest == fingerprint &&
      prototypeSelection.SymbolDigest == prototypeSource.SymbolDigest,
    "prototype candidate resolves the exact content-pinned method");
Refuses(() => resolver.ResolveWithEvidence(compilation, prototypeSource),
    HardwareBindingDiagnosticCodes.StaleSource);
Refuses(() => resolver.ResolvePrototypeCandidateWithEvidence(compilation,
    prototypeSource with { SourceDigest = new string('f', 64) }),
    HardwareBindingDiagnosticCodes.StaleSource);
Refuses(() => resolver.ResolvePrototypeCandidateWithEvidence(compilation,
    prototypeSource with { SymbolDigest = new string('f', 64) }),
    HardwareBindingDiagnosticCodes.StaleSource);

CSharpCompilation ambiguous = Compile("""
    namespace Demo { public static class Scalar {
      public static ulong AddWord(ulong a, ulong b) => a;
      public static ulong AddWord(ulong a, ulong b) => b;
    } }
    """);
string ambiguousDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    ambiguous.SyntaxTrees.Single());
HardwareBindingSource ambiguousSource = prototypeSource with
{
    SourceDigest = ambiguousDigest,
    SymbolDigest = new string('0', 64)
};
IMethodSymbol ambiguousMethod = ambiguous.GetTypeByMetadataName("Demo.Scalar")!
    .GetMembers("AddWord").OfType<IMethodSymbol>().First();
ambiguousSource = ambiguousSource with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        ambiguousMethod, ambiguousSource, ambiguousDigest)
};
Refuses(() => resolver.ResolvePrototypeCandidateWithEvidence(ambiguous, ambiguousSource),
    HardwareBindingDiagnosticCodes.AmbiguousSymbol);

CSharpCompilation metadataOnly = CSharpCompilation.Create("Consumer", [],
    [MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
     MetadataReference.CreateFromImage(Emit(compilation))],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Refuses(() => resolver.ResolvePrototypeCandidateWithEvidence(metadataOnly, prototypeSource),
    HardwareBindingDiagnosticCodes.BodyNotOwned);

CSharpCompilation changedCompilation = Compile(code.Replace("a + b", "a - b"));
Refuses(() => resolver.ResolveExactMethod(changedCompilation, source),
    HardwareBindingDiagnosticCodes.StaleSource);
CSharpCompilation declarationOnly = Compile("""
    namespace Demo
    {
        public abstract class Scalar
        {
            public abstract ulong AddWord(ulong a, ulong b);
        }
    }
    """);
HardwareBindingSource noBodySource = source with
{
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
        declarationOnly.SyntaxTrees.Single())
};
Refuses(() => resolver.ResolveExactMethod(declarationOnly, noBodySource),
    HardwareBindingDiagnosticCodes.BodyNotOwned);
Console.WriteLine("Roslyn exact-selector G1c smoke PASS (synthetic compilation, NOT owned Golden closure/RTL proof).");

static byte[] Emit(CSharpCompilation compilation)
{
    using MemoryStream stream = new MemoryStream();
    EmitResult result = compilation.Emit(stream);
    if (!result.Success) throw new InvalidDataException("Fixture emit failed.");
    return stream.ToArray();
}
