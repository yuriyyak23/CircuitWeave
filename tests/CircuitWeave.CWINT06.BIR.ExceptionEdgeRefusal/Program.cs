using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

const string Source = "namespace Fixture;\n" +
    "public static class Exact {\n" +
    "  public static sbyte Select(bool choose, sbyte value) {\n" +
    "    if (choose) return value;\n" +
    "    throw null!;\n" +
    "  }\n" +
    "}\n";

string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
Require(sourceSha256 == "5abcd32d2a89ef2efc8fad6e0cf8a122cb5fdb75dd98300afe7a3df4440e6dce",
    "Pinned source bytes changed.");
Console.WriteLine($"source-sha256={sourceSha256}");

string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
var runtimeReferencePins = referencePaths.Order(StringComparer.Ordinal).Select(path => new
{
    path,
    bytes = new FileInfo(path).Length,
    sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))
}).ToArray();
File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "runtime-reference-pins.json"),
    JsonSerializer.Serialize(runtimeReferencePins, new JsonSerializerOptions { WriteIndented = true }),
    new UTF8Encoding(false));

var compilation = CSharpCompilation.Create("ExceptionEdgeFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "exception-edge-fixture.cs")],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
Diagnostic[] errors = compilation.GetDiagnostics()
    .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# source must compile: " + string.Join(" | ", errors.Select(error => error.ToString())));

IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("Select").OfType<IMethodSymbol>().Single();
Require(method.IsStatic && !method.IsGenericMethod && method.DeclaringSyntaxReferences.Length == 1 &&
        method.ReturnType.SpecialType == SpecialType.System_SByte && method.Parameters.Length == 2 &&
        method.Parameters[0].Type.SpecialType == SpecialType.System_Boolean &&
        method.Parameters[1].Type.SpecialType == SpecialType.System_SByte,
    "Exact owned symbol/signature changed.");
const string ExpectedSymbol = "Fixture.Exact.Select(bool, sbyte)";
string exactSymbol = method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
Require(exactSymbol == ExpectedSymbol, $"Exact symbol changed: {exactSymbol}.");

SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
SemanticModel semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
IMethodBodyOperation body = (IMethodBodyOperation)semanticModel.GetOperation(declaration)!;
ControlFlowGraph cfg = ControlFlowGraph.Create(body);
Require(!declaration.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax>().Any(),
    "Pinned source should have no try/catch/finally region syntax.");

var throwEdges = cfg.Blocks.SelectMany(block => new[]
    {
        (Source: block, Branch: block.FallThroughSuccessor),
        (Source: block, Branch: block.ConditionalSuccessor)
    })
    .Where(pair => pair.Branch?.Semantics == ControlFlowBranchSemantics.Throw)
    .ToArray();
Require(throwEdges.Length == 1 && throwEdges[0].Branch!.Destination is null,
    $"Expected exactly one explicit throw edge with no CFG destination; blocks={cfg.Blocks.Length}, throwEdges={throwEdges.Length}.");
BasicBlock throwBlock = throwEdges[0].Source;
Require(throwBlock.Kind == BasicBlockKind.Block && throwBlock.BranchValue is not null,
    $"The throw edge must originate from the exact throw operation block: kind={throwBlock.Kind}, branchValue={throwBlock.BranchValue?.Kind ?? OperationKind.None}.");
Console.WriteLine($"roslyn-cfg blocks={cfg.Blocks.Length}; exception-region-syntax=none; throw-edge-source={throwBlock.Ordinal}; throw-edge-semantics={throwEdges[0].Branch!.Semantics}; throw-branch-value={throwBlock.BranchValue!.Kind}; exact-symbol={exactSymbol}");

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult legacy = builder.Build(compilation, method);
const string ExpectedLegacyReason = "Roslyn CFG is outside the single-condition, two-arm, one-join profile.";
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == ExpectedLegacyReason,
    $"Legacy Build must refuse at its pinned single-diamond topology guard: {legacy.RefusalCode}/{legacy.RefusalReason}.");

BehavioralControlFlowIrResult shared = builder.BuildPureAssignmentCfg(compilation, method);
const string ExpectedSharedReason = "CFG contains a loop, exception/unsupported edge, effectful branch, or non-scalar return.";
Require(!shared.Accepted && shared.RefusalCode == "BIRCFG0001" && shared.RefusalReason == ExpectedSharedReason,
    $"Shared CFG must refuse the pinned unsupported throw edge: {shared.RefusalCode}/{shared.RefusalReason}.");

Console.WriteLine($"BIR exception-edge refusal PASS: legacy={legacy.RefusalCode}/{legacy.RefusalReason}; shared={shared.RefusalCode}/{shared.RefusalReason}; source-sha256={sourceSha256}; no lowered equivalence claimed.");
