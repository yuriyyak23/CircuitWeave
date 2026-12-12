using System.Reflection;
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
    "  public static sbyte Select(bool chooseLeft, sbyte left, sbyte right) {\n" +
    "    sbyte result;\n" +
    "    if (chooseLeft) { result = left; result += 1; } else { result = right; }\n" +
    "    return result;\n" +
    "  }\n" +
    "}\n";

string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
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

CSharpCompilation compilation = CSharpCompilation.Create("CompoundAssignmentFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "compound-assignment-fixture.cs")],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
Diagnostic[] errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# fixture must compile: " + string.Join(" | ", errors.Select(error => error.ToString())));

INamedTypeSymbol exactType = compilation.GetTypeByMetadataName("Fixture.Exact")!;
IMethodSymbol method = exactType.GetMembers("Select").OfType<IMethodSymbol>().Single(candidate =>
    candidate.IsStatic && !candidate.IsGenericMethod && candidate.ReturnType.SpecialType == SpecialType.System_SByte &&
    candidate.Parameters.Select(parameter => parameter.Type.SpecialType)
        .SequenceEqual([SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte]));
SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
IMethodBodyOperation body = (IMethodBodyOperation)compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration)!;
ControlFlowGraph cfg = ControlFlowGraph.Create(body);
BasicBlock conditionBlock = cfg.Blocks.Single(block => block.ConditionalSuccessor is not null);
BasicBlock trueArm = conditionBlock.ConditionKind == ControlFlowConditionKind.WhenTrue
    ? conditionBlock.ConditionalSuccessor!.Destination!
    : conditionBlock.FallThroughSuccessor!.Destination!;
IOperation[] compound = trueArm.Operations.Select(operation => operation.ChildOperations.Single())
    .Where(operation => operation is ICompoundAssignmentOperation).ToArray();
Require(cfg.Blocks.Length == 6 && trueArm.Operations.Length == 2 && compound.Length == 1 &&
        compound[0] is ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add, IsChecked: false } &&
        trueArm.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular,
    $"Expected the pinned six-block diamond and one unchecked compound add in the true arm; blocks={cfg.Blocks.Length}, trueArmOps={trueArm.Operations.Length}, compound={compound.Length}.");

var legacy = new RoslynBehavioralScalarControlFlowBuilder().Build(compilation, method);
const string ExpectedLegacyReason = "Each arm operation must be an exact-type pure scalar local assignment.";
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == ExpectedLegacyReason,
    $"Legacy Build must refuse the compound assignment at its simple-assignment guard: {legacy.RefusalCode}/{legacy.RefusalReason}.");

var shared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(compilation, method);
const string ExpectedSharedReason = "CFG statements must be pure scalar local declarations or exact local assignments.";
Require(!shared.Accepted && shared.RefusalCode == "BIRCFG0001" && shared.RefusalReason == ExpectedSharedReason,
    $"Shared CFG must refuse the compound assignment at its statement-operation guard: {shared.RefusalCode}/{shared.RefusalReason}.");

using var image = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
Require(emit.Success, "Independent compiled-C# runtime oracle must emit.");
Assembly oracleAssembly = Assembly.Load(image.ToArray());
MethodInfo oracle = oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod("Select", BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [typeof(bool), typeof(sbyte), typeof(sbyte)], modifiers: null)!;
foreach ((bool ChooseLeft, sbyte Left, sbyte Right, sbyte Expected) sample in new[]
{
    (true, (sbyte)0, (sbyte)5, (sbyte)1),
    (true, (sbyte)126, (sbyte)-4, (sbyte)127),
    (false, (sbyte)-7, (sbyte)-128, (sbyte)-128),
    (false, (sbyte)100, (sbyte)42, (sbyte)42)
})
{
    sbyte actual = (sbyte)oracle.Invoke(null, [sample.ChooseLeft, sample.Left, sample.Right])!;
    Require(actual == sample.Expected, $"Compiled-C# runtime vector mismatch: {sample} -> {actual}.");
}

Console.WriteLine($"BIR compound-assignment refusal PASS: Roslyn operation={compound[0].Kind}; legacy={legacy.RefusalCode}/{legacy.RefusalReason}; shared={shared.RefusalCode}/{shared.RefusalReason}; exact-source-sha256={sourceSha256}; runtime-vectors=4; no lowered equivalence claimed.");
