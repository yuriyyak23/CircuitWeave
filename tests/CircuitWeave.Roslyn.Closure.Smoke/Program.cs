using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static void Check(bool ok, string reason)
{
    if (!ok) throw new Exception(reason);
}
static void Refuses(Action action, string code)
{
    try { action(); }
    catch (RoslynOwnedClosureException ex)
    {
        Check(ex.Code == code, $"Expected {code}, got {ex.Code}: {ex.Message}");
        return;
    }
    throw new Exception("Expected refusal: " + code);
}
static CSharpCompilation Compile(string text, string path = "/owned/Scalar.cs")
{
    return CSharpCompilation.Create("OwnedCompilation",
        [CSharpSyntaxTree.ParseText(text, path: path)],
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
}
static IMethodSymbol Method(CSharpCompilation compilation, string type, string name) =>
    compilation.GetTypeByMetadataName(type)!.GetMembers(name).OfType<IMethodSymbol>().Single();

string goldenShape = """
    namespace Demo
    {
        public static class Scalar
        {
            public static ulong AddWord(ulong a, ulong b)
            {
                uint sum = unchecked((uint)a + (uint)b);
                return SignExtendWord(sum);
            }
            internal static ulong SignExtendWord(uint word) =>
                unchecked((ulong)(long)(int)word);
        }
    }
    """;
CSharpCompilation compilation = Compile(goldenShape);
SyntaxTree tree = compilation.SyntaxTrees.Single();
string digest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(tree);
Dictionary<string, string> pins = new Dictionary<string,string>(StringComparer.Ordinal)
{
    ["/owned/Scalar.cs"] = digest
};
IMethodSymbol root = Method(compilation, "Demo.Scalar", "AddWord");
RoslynOwnedBodyClosureAnalyzer analyzer = new RoslynOwnedBodyClosureAnalyzer();
RoslynOwnedBodyClosure result = analyzer.Analyze(compilation, root, pins);
Check(result.Methods.Count == 2, "AddWord and SignExtendWord helper closure");
Check(result.Methods.Single(x => x.Symbol.Contains("AddWord", StringComparison.Ordinal)).Calls
    .Single().Contains("SignExtendWord", StringComparison.Ordinal), "helper edge");
Check(result.Methods.All(x => x.SourceDigest == digest), "all source identities pinned");
Check(result.CanonicalDigest == analyzer.Analyze(compilation, root, pins).CanonicalDigest,
    "same input has same closure digest");
Check(result.CanonicalDigest.Length == 64, "closure digest shape");

Refuses(() => analyzer.Analyze(compilation, root,
    new Dictionary<string,string>()), RoslynOwnedClosureDiagnosticCodes.UnpinnedSource);
Refuses(() => analyzer.Analyze(compilation, root, new Dictionary<string,string>
    { ["/owned/Scalar.cs"] = new string('f', 64) }),
    RoslynOwnedClosureDiagnosticCodes.UnpinnedSource);
Refuses(() => analyzer.Analyze(compilation, root, pins, maxMethods: 1),
    RoslynOwnedClosureDiagnosticCodes.MethodBudget);

CSharpCompilation changed = Compile(goldenShape.Replace("(uint)a + (uint)b", "(uint)a - (uint)b"));
Refuses(() => analyzer.Analyze(changed, Method(changed, "Demo.Scalar", "AddWord"), pins),
    RoslynOwnedClosureDiagnosticCodes.UnpinnedSource);

string externalCode = """
    namespace Demo
    {
        public static class Scalar
        {
            public static long Compute(long x) => System.Math.Abs(x);
        }
    }
    """;
CSharpCompilation external = Compile(externalCode);
Refuses(() => analyzer.Analyze(external, Method(external,"Demo.Scalar","Compute"),
    new Dictionary<string,string>
    {
        ["/owned/Scalar.cs"] = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(external.SyntaxTrees.Single())
    }), RoslynOwnedClosureDiagnosticCodes.ExternalCall);

string recursiveCode = """
    namespace Demo
    {
        public static class Scalar
        {
            public static ulong Loop(ulong x) => Loop(x);
        }
    }
    """;
CSharpCompilation recursive = Compile(recursiveCode);
Refuses(() => analyzer.Analyze(recursive, Method(recursive,"Demo.Scalar","Loop"),
    new Dictionary<string,string>
    {
        ["/owned/Scalar.cs"] = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(recursive.SyntaxTrees.Single())
    }), RoslynOwnedClosureDiagnosticCodes.RecursiveCall);

string virtualCode = """
    namespace Demo
    {
        public class Scalar
        {
            public virtual ulong Run(ulong x) => x;
        }
    }
    """;
CSharpCompilation virt = Compile(virtualCode);
Refuses(() => analyzer.Analyze(virt, Method(virt,"Demo.Scalar","Run"),
    new Dictionary<string,string>
    {
        ["/owned/Scalar.cs"] = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(virt.SyntaxTrees.Single())
    }), RoslynOwnedClosureDiagnosticCodes.DynamicDispatch);

string missingCode = """
    namespace Demo
    {
        public abstract class Scalar
        {
            public abstract ulong Run(ulong x);
        }
    }
    """;
CSharpCompilation missing = Compile(missingCode);
Refuses(() => analyzer.Analyze(missing, Method(missing,"Demo.Scalar","Run"),
    new Dictionary<string,string>
    {
        ["/owned/Scalar.cs"] = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(missing.SyntaxTrees.Single())
    }), RoslynOwnedClosureDiagnosticCodes.DynamicDispatch);

CSharpCompilation badCompile = Compile("namespace Demo { public class Broken { public static int Run( => 1; } }");
Refuses(() => analyzer.Analyze(badCompile, root, pins),
    RoslynOwnedClosureDiagnosticCodes.CompilationErrors);
Console.WriteLine("Roslyn owned call-closure smoke PASS (synthetic body inventory only, no HWIR or RTL proof).");
