using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static RoslynScalarEffectResult CheckBody(string declaration, string methodName = "Run")
{
    var source = "namespace Golden { public static class Scalar { " + declaration + " } }";
    var tree = CSharpSyntaxTree.ParseText(source, path: "synthetic/Scalar.cs");
    var compilation = CSharpCompilation.Create("SyntheticGolden", [tree],
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    var syntax = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
        .First(x => x.Identifier.ValueText == methodName);
    var model = compilation.GetSemanticModel(tree);
    var method = (IMethodSymbol)model.GetDeclaredSymbol(syntax)!;
    var body = syntax.Body is not null ? model.GetOperation(syntax.Body)! :
        (model.GetOperation(syntax) as Microsoft.CodeAnalysis.Operations.IMethodBodyOperation)?.ExpressionBody!;
    return new RoslynScalarEffectPreflight().Analyze(method, body);
}
static void Require(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}
static void Refuses(string code, string source)
{
    var result = CheckBody(source);
    Require(!result.SafeSubset && result.Diagnostics.Any(x => x.Code == code),
        $"Expected {code}, got {string.Join(",", result.Diagnostics.Select(x => x.Code))}");
    var again = CheckBody(source);
    Require(result.Diagnostics.Select(x => x.Code).SequenceEqual(again.Diagnostics.Select(x => x.Code)),
        "deterministic diagnostic replay");
}
var goldenShape = """
    public static ulong Run(ulong op1, ulong op2)
    {
        uint sum = unchecked((uint)op1 + (uint)op2);
        return SignExtendWord(sum);
    }
    internal static ulong SignExtendWord(uint word) => unchecked((ulong)(long)(int)word);
    """;
var accepted = CheckBody(goldenShape);
Require(accepted.SafeSubset, string.Join("; ", accepted.Diagnostics.Select(x => x.Message)));
Require(accepted.DirectCalls.Count == 1 &&
    accepted.DirectCalls[0].Contains("SignExtendWord", StringComparison.Ordinal), "exact helper call");
Require(CheckBody(goldenShape).DirectCalls.SequenceEqual(accepted.DirectCalls), "call inventory replay");

var constMask = CheckBody("public const ulong Mask = 31; public static ulong Run(ulong x) { return x & Mask; }");
Require(constMask.SafeSubset, "Source-owned compile-time scalar constants are inert operands.");
Refuses("HWR0407", "public static ulong Run(ulong x) { return x & System.UInt64.MaxValue; }");

Refuses("HWR0403", "public static long Run(long x) { return System.Math.Abs(x); }");
Refuses("HWR0405", "public static uint Run(uint x, uint y) { return checked(x + y); }");
Refuses("HWR0404", "public static ulong Run(ulong x) { return checked((ulong)(long)x); }");
Refuses("HWR0407", "public static ulong Run(ulong x) { var a = new ulong[4]; return x; }");
Refuses("HWR0407", "public static ulong Run(ulong x) { for (int i=0;i<3;i++) {} return x; }");
Refuses("HWR0400", "public static string Run(uint x) { return \"heap string\"; }");
Refuses("HWR0400", "public static async System.Threading.Tasks.Task<ulong> Run(ulong x) { await System.Threading.Tasks.Task.Delay(1); return x; }");
Console.WriteLine("Roslyn IOperation scalar effects smoke PASS (no CFG, Golden identity or RTL proof).");
