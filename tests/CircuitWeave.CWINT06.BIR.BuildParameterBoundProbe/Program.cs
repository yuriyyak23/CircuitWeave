using System.Numerics;
using System.Reflection;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

const string Source = """
namespace ParameterBoundProbe;
public static class Fixture
{
    public static byte Select(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = left;
        else result = right;
        return result;
    }
}
""";

string sourceHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Source)));
Console.WriteLine($"source-sha256={sourceHash}");
SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "ParameterBoundProbe.cs");
string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
CSharpCompilation compilation = CSharpCompilation.Create("ParameterBoundProbe", [tree],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# source must compile: " + string.Join(" | ", errors.Select(error => error.ToString())));
MethodDeclarationSyntax declaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
SemanticModel semanticModel = compilation.GetSemanticModel(tree);
IMethodSymbol method = semanticModel.GetDeclaredSymbol(declaration)!;
Require(method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ==
        "ParameterBoundProbe.Fixture.Select(bool, byte, byte)",
    "The fixture must bind the exact intended method symbol.");

var overBound = new RoslynBehavioralScalarControlFlowBuilder(maxParameters: 2);
BehavioralControlFlowIrResult legacyRefusal = overBound.Build(compilation, method);
BehavioralControlFlowIrResult sharedRefusal = overBound.BuildPureAssignmentCfg(compilation, method);
const string expectedLegacyRefusal = "Method signature is outside the bounded scalar CFG experiment.";
const string expectedSharedRefusal = "Method signature is outside the bounded pure assignment CFG experiment.";
Require(!legacyRefusal.Accepted && legacyRefusal.RefusalCode == "BIRCFG0001" && legacyRefusal.RefusalReason == expectedLegacyRefusal,
    $"Legacy Build must retain its exact configured-parameter-bound refusal; got {legacyRefusal.RefusalCode}/{legacyRefusal.RefusalReason}.");
Require(!sharedRefusal.Accepted && sharedRefusal.RefusalCode == "BIRCFG0001" && sharedRefusal.RefusalReason == expectedSharedRefusal,
    $"Shared CFG must retain its exact configured-parameter-bound refusal; got {sharedRefusal.RefusalCode}/{sharedRefusal.RefusalReason}.");

var atBound = new RoslynBehavioralScalarControlFlowBuilder(maxParameters: 3);
BehavioralControlFlowIrResult legacy = atBound.Build(compilation, method);
BehavioralControlFlowIrResult shared = atBound.BuildPureAssignmentCfg(compilation, method);
Require(legacy.Accepted && shared.Accepted,
    $"Both paths must accept at the exact configured boundary; legacy={legacy.RefusalCode}/{legacy.RefusalReason}, shared={shared.RefusalCode}/{shared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(legacy.Function!, out string? legacyError),
    "Legacy output must validate: " + legacyError);
Require(new BehavioralScalarIrValidator().Validate(shared.Function!, out string? sharedError),
    "Shared output must validate: " + sharedError);

using var oracleStream = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(oracleStream);
Require(emitted.Success, "Compiled C# oracle must emit: " +
    string.Join(" | ", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleStream.ToArray());
MethodInfo oracle = oracleAssembly.GetType("ParameterBoundProbe.Fixture", throwOnError: true)!
    .GetMethod("Select", BindingFlags.Public | BindingFlags.Static,
        binder: null, types: [typeof(bool), typeof(byte), typeof(byte)], modifiers: null)!;

static ulong Evaluate(BehavioralScalarControlFlowFunction function, ulong[] inputs)
{
    Require(inputs.Length == function.Parameters.Count, "Evaluator input arity must match signature.");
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
            ulong result = instruction.Opcode switch
            {
                BehavioralOpcode.Argument => inputs[instruction.ArgumentOrdinal!.Value],
                BehavioralOpcode.Constant => unchecked((ulong)(instruction.ConstantBits!.Value & ((BigInteger.One << instruction.Type.Width) - BigInteger.One))),
                BehavioralOpcode.Copy => Operand(0),
                BehavioralOpcode.Convert => Operand(0),
                BehavioralOpcode.Add => unchecked(Operand(0) + Operand(1)),
                BehavioralOpcode.Subtract => unchecked(Operand(0) - Operand(1)),
                BehavioralOpcode.Multiply => unchecked(Operand(0) * Operand(1)),
                _ => throw new InvalidOperationException("Unexpected opcode in simple parameter-bound fixture: " + instruction.Opcode)
            };
            values[slots[instruction.Result]] = instruction.Type.Width == 64
                ? result : result & ((1UL << instruction.Type.Width) - 1);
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
                throw new InvalidOperationException("Unexpected CFG terminator in simple fixture.");
        }
    }
    throw new InvalidOperationException("CFG evaluator exceeded its bounded block count.");
}

int checkedVectors = 0;
for (int chooseLeft = 0; chooseLeft <= 1; chooseLeft++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool choose = chooseLeft != 0;
    byte expected = (byte)oracle.Invoke(null, [choose, (byte)left, (byte)right])!;
    ulong[] inputs = [(ulong)chooseLeft, (ulong)left, (ulong)right];
    Require(Evaluate(legacy.Function!, inputs) == expected, $"Legacy oracle mismatch at ({choose},{left},{right}).");
    Require(Evaluate(shared.Function!, inputs) == expected, $"Shared oracle mismatch at ({choose},{left},{right}).");
    checkedVectors++;
}
Require(checkedVectors == 131_072, "The exact-bound positive must check every bool×byte×byte input.");
Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; exactSymbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; maxParameters=2 legacyRefusal=BIRCFG0001/{expectedLegacyRefusal}; sharedRefusal=BIRCFG0001/{expectedSharedRefusal}; maxParameters=3 legacy=accepted shared=accepted; oracleVectors={checkedVectors}.");
