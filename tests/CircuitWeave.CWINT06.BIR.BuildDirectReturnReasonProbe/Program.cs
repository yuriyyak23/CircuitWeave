using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static ulong Evaluate(BehavioralScalarControlFlowFunction function, ulong[] inputs)
{
    var slots = new Dictionary<string, int>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
        slots.Add(instruction.Result, slots.Count);
    foreach (BehavioralBlockArgument merge in function.BlockArguments)
        slots.Add(merge.Id, slots.Count);
    var values = new ulong[slots.Count];
    Dictionary<string, BehavioralBasicBlock> blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
    Dictionary<string, BehavioralBlockArgument[]> mergesByBlock = function.BlockArguments.GroupBy(merge => merge.BlockId)
        .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
    string blockId = function.EntryBlock;
    string? predecessorId = null;
    for (int step = 0; step < function.Blocks.Count; step++)
    {
        BehavioralBasicBlock block = blocks[blockId];
        if (predecessorId is not null && mergesByBlock.TryGetValue(blockId, out BehavioralBlockArgument[]? merges))
            foreach (BehavioralBlockArgument merge in merges)
                values[slots[merge.Id]] = values[slots[merge.IncomingByPredecessor[predecessorId]]];
        foreach (BehavioralInstruction instruction in block.Instructions)
        {
            ulong Operand(int ordinal) => values[slots[instruction.Operands[ordinal]]];
            ulong value = instruction.Opcode switch
            {
                BehavioralOpcode.Argument => inputs[instruction.ArgumentOrdinal!.Value],
                BehavioralOpcode.Constant => unchecked((ulong)(instruction.ConstantBits!.Value & ((BigInteger.One << instruction.Type.Width) - BigInteger.One))),
                BehavioralOpcode.Copy or BehavioralOpcode.Convert => Operand(0),
                _ => throw new InvalidOperationException("Unexpected opcode in direct-return fixture: " + instruction.Opcode)
            };
            values[slots[instruction.Result]] = instruction.Type.Width == 64
                ? value : value & ((1UL << instruction.Type.Width) - 1);
        }
        switch (block.Terminator)
        {
            case { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target }:
                predecessorId = block.Id;
                blockId = target;
                break;
            case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition,
                TrueTarget: { } trueTarget, FalseTarget: { } falseTarget }:
                predecessorId = block.Id;
                blockId = values[slots[condition]] == 0 ? falseTarget : trueTarget;
                break;
            case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } returnValue }:
                return values[slots[returnValue]];
            default:
                throw new InvalidOperationException("Unexpected CFG terminator in direct-return fixture.");
        }
    }
    throw new InvalidOperationException("BIR evaluator exceeded its bounded block count.");
}

const string Source = "namespace Fixture; public static class Exact { public static byte Choose(bool chooseLeft, byte left, byte right) { if (chooseLeft) return left; else return right; } }";
const string ExpectedLegacyReason = "Roslyn CFG is outside the single-condition, two-arm, one-join profile.";
string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
Console.WriteLine($"source-sha256={sourceSha256}");

string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Order(StringComparer.Ordinal)
    .ToArray();
var runtimeReferencePins = referencePaths.Select(path => new
{
    path,
    bytes = new FileInfo(path).Length,
    sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))
}).ToArray();
File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "runtime-reference-pins.json"),
    JsonSerializer.Serialize(runtimeReferencePins, new JsonSerializerOptions { WriteIndented = true }),
    new UTF8Encoding(false));

SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "direct-return-fixture.cs");
MetadataReference[] references = referencePaths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var compilation = CSharpCompilation.Create("BuildDirectReturnReasonProbe", [tree], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# source must compile: " + string.Join(" | ", errors.Select(e => e.ToString())));

MethodDeclarationSyntax declaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
    .Single(method => method.Identifier.ValueText == "Choose");
SemanticModel semanticModel = compilation.GetSemanticModel(tree);
IMethodSymbol method = semanticModel.GetDeclaredSymbol(declaration)!;
Require(SymbolEqualityComparer.Default.Equals(method,
        compilation.GetTypeByMetadataName("Fixture.Exact")!.GetMembers("Choose").OfType<IMethodSymbol>().Single()) &&
        method.IsStatic && !method.IsGenericMethod && method.ReturnType.SpecialType == SpecialType.System_Byte &&
        method.Parameters.Select(parameter => parameter.Type.SpecialType)
            .SequenceEqual([SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte]),
    "The exact owned method symbol/signature must match the pinned fixture.");

IMethodBodyOperation body = (IMethodBodyOperation)semanticModel.GetOperation(declaration)!;
ControlFlowGraph cfg = ControlFlowGraph.Create(body);
Require(cfg.Blocks.Length == 5 && cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) == 1 &&
        cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) == 1,
    $"The direct-return shape must produce a five-block CFG that reaches the legacy topology guard; blocks={cfg.Blocks.Length}.");
Console.WriteLine($"CFG blocks={cfg.Blocks.Length}; kinds={string.Join(',', cfg.Blocks.Select(block => block.Kind))}; source={Source}");

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult legacy = builder.Build(compilation, method);
BehavioralControlFlowIrResult shared = builder.BuildPureAssignmentCfg(compilation, method);
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == ExpectedLegacyReason,
    $"Legacy Build must preserve the exact direct-return topology refusal; got {legacy.RefusalCode}/{legacy.RefusalReason}.");
Require(shared.Accepted,
    $"Shared CFG must accept the same direct-return form; got {shared.RefusalCode}/{shared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(shared.Function!, out string? validationError),
    "Shared output must validate: " + validationError);

using var oracleImage = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(oracleImage);
Require(emit.Success, "Independent C# oracle must emit: " +
    string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());
MethodInfo oracle = oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod("Choose", BindingFlags.Public | BindingFlags.Static)!;
int oracleCases = 0;
for (int chooseLeft = 0; chooseLeft <= 1; chooseLeft++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool choose = chooseLeft != 0;
    object? expectedObject = oracle.Invoke(null, [choose, (byte)left, (byte)right]);
    if (expectedObject is not byte expected) throw new InvalidOperationException("Compiled-C# oracle must return byte.");
    ulong actual = Evaluate(shared.Function!, [(ulong)chooseLeft, (ulong)left, (ulong)right]);
    Require(actual == expected,
        $"Shared CFG oracle mismatch at ({choose},{left},{right}): {actual}!={expected}.");
    oracleCases++;
}
Require(oracleCases == 131_072, "The direct-return oracle must exhaust bool × byte × byte.");

Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; exactSymbol={method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; cfgBlocks={cfg.Blocks.Length}; legacy={legacy.RefusalCode}/{legacy.RefusalReason}; shared=accepted-and-validated; oracleCases={oracleCases}; sourceSha256={sourceSha256}.");
