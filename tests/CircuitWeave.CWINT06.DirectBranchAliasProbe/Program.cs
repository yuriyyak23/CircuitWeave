using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using CircuitWeave.Frontend.Roslyn.Behavioral;

const string source = """
namespace AliasProbe;
public static class Fixture
{
    public static byte Choose(bool condition, byte value)
    {
        if (condition) return value;
        return value;
    }
}
""";

var tree = CSharpSyntaxTree.ParseText(source, path: "AliasProbe.cs");
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
    .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
var compilation = CSharpCompilation.Create("AliasProbe", [tree], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
var methodSyntax = tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>().Single();
var method = compilation.GetSemanticModel(tree).GetDeclaredSymbol(methodSyntax)!;
var body = (IMethodBodyOperation)compilation.GetSemanticModel(tree).GetOperation(methodSyntax)!;
var cfg = ControlFlowGraph.Create(body);
Console.WriteLine($"source-sha256={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(source))).ToLowerInvariant()}");
foreach (var block in cfg.Blocks)
{
    static string Target(ControlFlowBranch? branch) => branch is null ? "<null>" : $"{branch.Semantics}:{branch.Destination?.Ordinal.ToString() ?? "<null>"}";
    Console.WriteLine($"block={block.Ordinal};kind={block.Kind};condition={block.ConditionKind};ops={block.Operations.Length};fall={Target(block.FallThroughSuccessor)};conditional={Target(block.ConditionalSuccessor)}");
}
var conditionBlocks = cfg.Blocks.Where(block => block.BranchValue is not null &&
    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
    block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular).ToArray();
var alias = conditionBlocks.Any(block => block.FallThroughSuccessor!.Destination is { } fall &&
    ReferenceEquals(fall, block.ConditionalSuccessor!.Destination));
var legacy = new RoslynBehavioralScalarControlFlowBuilder().BuildDirectBranchReturns(compilation, method);
var shared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(compilation, method);
Console.WriteLine($"alias-case-observed={alias}");
Console.WriteLine($"legacy={legacy.RefusalCode ?? "accepted"}|{legacy.RefusalReason ?? ""}");
Console.WriteLine($"shared={shared.RefusalCode ?? "accepted"}|{shared.RefusalReason ?? ""}");
if (alias)
{
    if (legacy.Accepted || legacy.RefusalCode != "BIRCFG0001" ||
        legacy.RefusalReason != "Conditional branch targets or predicate type are outside the scalar DAG profile.")
        throw new InvalidOperationException("Observed aliased-target guard did not preserve the exact legacy refusal.");
}
else
{
    Console.WriteLine("RESULT=NotEstablished; C# Roslyn CFG did not naturally expose a conditional with aliased regular successors for this exact source.");
}
