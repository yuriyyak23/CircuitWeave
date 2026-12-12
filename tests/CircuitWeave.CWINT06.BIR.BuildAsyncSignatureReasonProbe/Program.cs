using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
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
                _ => throw new InvalidOperationException("Unexpected opcode in signature positive control: " + instruction.Opcode)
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
                throw new InvalidOperationException("Unexpected CFG terminator in signature positive control.");
        }
    }
    throw new InvalidOperationException("BIR evaluator exceeded its bounded block count.");
}

const string Source = """
namespace Fixture;
public static class Exact
{
    public static byte Choose(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = left;
        else result = right;
        return result;
    }

    public static async System.Threading.Tasks.Task<byte> SelectAsync(bool chooseLeft, byte left, byte right)
    {
        await System.Threading.Tasks.Task.Yield();
        byte result;
        if (chooseLeft) result = left; else result = right;
        return result;
    }
}
""";
const string ExpectedLegacyReason = "Method signature is outside the bounded scalar CFG experiment.";
const string ExpectedSharedReason = "Method signature is outside the bounded pure assignment CFG experiment.";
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

SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "signature-fixture.cs");
MetadataReference[] references = referencePaths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var compilation = CSharpCompilation.Create("BuildAsyncSignatureReasonProbe", [tree], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# source must compile: " + string.Join(" | ", errors.Select(e => e.ToString())));

MethodDeclarationSyntax asyncDeclaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
    .Single(method => method.Identifier.ValueText == "SelectAsync");
SemanticModel semanticModel = compilation.GetSemanticModel(tree);
IMethodSymbol asyncMethod = semanticModel.GetDeclaredSymbol(asyncDeclaration)!;
IMethodSymbol exactAsyncMethod = compilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("SelectAsync").OfType<IMethodSymbol>().Single();
INamedTypeSymbol asyncReturnType = asyncMethod.ReturnType as INamedTypeSymbol
    ?? throw new InvalidOperationException("The async return type must be a named Task<T> type.");
Require(SymbolEqualityComparer.Default.Equals(asyncMethod, exactAsyncMethod) && asyncMethod.IsStatic &&
        asyncMethod.IsAsync && asyncReturnType.OriginalDefinition.ToDisplayString() == "System.Threading.Tasks.Task<TResult>" &&
        asyncReturnType.TypeArguments.Single().SpecialType == SpecialType.System_Byte &&
        asyncMethod.Parameters.Select(parameter => parameter.Type.SpecialType)
            .SequenceEqual([SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte]),
    "The exact owned static async Task<byte> symbol and parameters must match the pinned fixture.");
string exactAsyncSymbol = "Fixture.Exact.SelectAsync(System.Boolean, System.Byte, System.Byte):System.Threading.Tasks.Task<System.Byte>";

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult asyncLegacy = builder.Build(compilation, asyncMethod);
BehavioralControlFlowIrResult asyncShared = builder.BuildPureAssignmentCfg(compilation, asyncMethod);
Require(!asyncLegacy.Accepted && asyncLegacy.Function is null && asyncLegacy.RefusalCode == "BIRCFG0001" &&
        asyncLegacy.RefusalReason == ExpectedLegacyReason,
    $"Legacy Build must refuse the async signature before lowering; got {asyncLegacy.RefusalCode}/{asyncLegacy.RefusalReason}.");
Require(!asyncShared.Accepted && asyncShared.Function is null && asyncShared.RefusalCode == "BIRCFG0001" &&
        asyncShared.RefusalReason == ExpectedSharedReason,
    $"Shared CFG must refuse the async signature before lowering; got {asyncShared.RefusalCode}/{asyncShared.RefusalReason}.");

MethodDeclarationSyntax positiveDeclaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
    .Single(method => method.Identifier.ValueText == "Choose");
IMethodSymbol positiveMethod = semanticModel.GetDeclaredSymbol(positiveDeclaration)!;
BehavioralControlFlowIrResult positiveLegacy = builder.Build(compilation, positiveMethod);
BehavioralControlFlowIrResult positiveShared = builder.BuildPureAssignmentCfg(compilation, positiveMethod);
Require(positiveLegacy.Accepted && positiveShared.Accepted,
    $"The scalar positive control must be accepted by both paths; legacy={positiveLegacy.RefusalCode}/{positiveLegacy.RefusalReason}; shared={positiveShared.RefusalCode}/{positiveShared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(positiveLegacy.Function!, out string? legacyError),
    "Legacy positive control must validate: " + legacyError);
Require(new BehavioralScalarIrValidator().Validate(positiveShared.Function!, out string? sharedError),
    "Shared positive control must validate: " + sharedError);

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
    if (expectedObject is not byte expected) throw new InvalidOperationException("Compiled-C# positive oracle must return byte.");
    ulong actual = Evaluate(positiveShared.Function!, [(ulong)chooseLeft, (ulong)left, (ulong)right]);
    Require(actual == expected,
        $"Positive-control oracle mismatch at ({choose},{left},{right}): {actual}!={expected}.");
    oracleCases++;
}
Require(oracleCases == 131_072, "The positive-control oracle must exhaust bool × byte × byte.");

Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; exactSymbol={exactAsyncSymbol}; async=true; legacy={asyncLegacy.RefusalCode}/{asyncLegacy.RefusalReason}; shared={asyncShared.RefusalCode}/{asyncShared.RefusalReason}; asyncLowered=false; positiveControl=legacy/shared accepted-and-validated; positiveOracleCases={oracleCases}; sourceSha256={sourceSha256}.");
