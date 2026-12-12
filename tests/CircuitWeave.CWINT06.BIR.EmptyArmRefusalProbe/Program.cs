using System.Numerics;
using System.Reflection;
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

const string Source = """
namespace EmptyArmProbe;
public static class Fixture
{
    public static byte Select(bool chooseLeft, byte value)
    {
        byte unused;
        if (chooseLeft) unused = (byte)(value + 1);
        else { }
        return value;
    }
}
""";

string sourceHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Source)));
Console.WriteLine($"source-sha256={sourceHash}");
SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "EmptyArmProbe.cs");
string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
foreach (string referencePath in referencePaths.Order(StringComparer.Ordinal))
{
    var referenceInfo = new FileInfo(referencePath);
    string referenceHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(referencePath)));
    Console.WriteLine($"TPA={referenceInfo.Name}|{referenceInfo.Length}|{referenceHash}|{referencePath}");
}
Console.WriteLine($"TPA-COUNT={referencePaths.Length}");
CSharpCompilation compilation = CSharpCompilation.Create("EmptyArmProbe", [tree],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# source must compile: " + string.Join(" | ", errors.Select(error => error.ToString())));
MethodDeclarationSyntax declaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
SemanticModel semanticModel = compilation.GetSemanticModel(tree);
IMethodSymbol method = semanticModel.GetDeclaredSymbol(declaration)!;
Require(method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ==
        "EmptyArmProbe.Fixture.Select(bool, byte)", "The fixture must bind the exact intended method symbol.");
IMethodBodyOperation body = (IMethodBodyOperation)semanticModel.GetOperation(declaration)!;
ControlFlowGraph cfg = ControlFlowGraph.Create(body);
Console.WriteLine($"cfg-block-count={cfg.Blocks.Length}");
foreach (BasicBlock block in cfg.Blocks)
{
    string operations = string.Join(" | ", block.Operations.Select(operation => operation.Kind + ":" + operation.Syntax.Kind()));
    string branch = block.BranchValue is null ? "<none>" : block.BranchValue.Kind.ToString();
    string fallthrough = block.FallThroughSuccessor is null ? "<none>" : $"{block.FallThroughSuccessor.Semantics}->{block.FallThroughSuccessor.Destination?.Ordinal.ToString() ?? "null"}";
    string conditional = block.ConditionalSuccessor is null ? "<none>" : $"{block.ConditionalSuccessor.Semantics}->{block.ConditionalSuccessor.Destination?.Ordinal.ToString() ?? "null"}";
    Console.WriteLine($"block[{block.Ordinal}] kind={block.Kind} ops={block.Operations.Length} [{operations}] branch={branch} fallthrough={fallthrough} conditional={conditional}");
}
if (cfg.Blocks.Length != 6)
{
    BehavioralControlFlowIrResult shapeLegacy = new RoslynBehavioralScalarControlFlowBuilder().Build(compilation, method);
    BehavioralControlFlowIrResult shapeShared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(compilation, method);
    Console.WriteLine($"SHAPE-RESULT=Legacy={shapeLegacy.RefusalCode}/{shapeLegacy.RefusalReason}; Shared={shapeShared.RefusalCode ?? "Accepted"}/{shapeShared.RefusalReason ?? "<none>"}; intendedArmCountGuard=NotReached");
    Console.WriteLine("RESULT=DiagnosticOnly/NotAdmitted; Roslyn collapsed the empty syntactic arm from the six-block profile; operation-count lower-bound refusal is NotEstablished; no production changes.");
    return;
}
BasicBlock entry = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
BasicBlock exit = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
BasicBlock conditionBlock = entry.FallThroughSuccessor?.Destination!;
Require(conditionBlock.Kind == BasicBlockKind.Block && conditionBlock.Operations.Length == 0 && conditionBlock.BranchValue is not null,
    "The profile's operation-free condition block must be reached.");
BasicBlock whenTrue = conditionBlock.ConditionKind == ControlFlowConditionKind.WhenTrue
    ? conditionBlock.ConditionalSuccessor!.Destination! : conditionBlock.FallThroughSuccessor!.Destination!;
BasicBlock whenFalse = conditionBlock.ConditionKind == ControlFlowConditionKind.WhenTrue
    ? conditionBlock.FallThroughSuccessor!.Destination! : conditionBlock.ConditionalSuccessor!.Destination!;
BasicBlock join = whenTrue.FallThroughSuccessor!.Destination!;
Require(whenTrue.FallThroughSuccessor.Destination == whenFalse.FallThroughSuccessor!.Destination,
    "Both arm edges must reach the same join.");
Require((whenTrue.Operations.Length == 1 && whenFalse.Operations.Length == 0) ||
        (whenFalse.Operations.Length == 1 && whenTrue.Operations.Length == 0),
    $"Expected exactly one empty arm and one one-operation arm; got {whenTrue.Operations.Length}/{whenFalse.Operations.Length}.");
Require(whenTrue.Kind == BasicBlockKind.Block && whenFalse.Kind == BasicBlockKind.Block &&
        whenTrue.BranchValue is null && whenFalse.BranchValue is null &&
        whenTrue.ConditionalSuccessor is null && whenFalse.ConditionalSuccessor is null &&
        whenTrue.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
        whenFalse.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
        join.Operations.Length == 0 && join.BranchValue is IParameterReferenceOperation &&
        join.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return &&
        join.FallThroughSuccessor.Destination == exit,
    "The exact single-condition, one-join, input-parameter return topology was not produced.");
Console.WriteLine($"CFG=6; entryOps={entry.Operations.Length}; conditionOps={conditionBlock.Operations.Length}; trueOps={whenTrue.Operations.Length}; falseOps={whenFalse.Operations.Length}; joinOps={join.Operations.Length}; return=input-parameter");

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult legacy = builder.Build(compilation, method);
const string ExpectedLegacyReason = "True/false CFG arms must each have one to sixteen operations and a direct edge to the join.";
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == ExpectedLegacyReason,
    $"Legacy Build must hit the exact lower-bound refusal, got {legacy.RefusalCode}/{legacy.RefusalReason}.");
BehavioralControlFlowIrResult shared = builder.BuildPureAssignmentCfg(compilation, method);
if (!shared.Accepted)
{
    Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; legacy=BIRCFG0001/{ExpectedLegacyReason}; shared={shared.RefusalCode}/{shared.RefusalReason}; sharedAcceptance=NotEstablished; no production changes.");
    return;
}
Require(new BehavioralScalarIrValidator().Validate(shared.Function!, out string? validationError),
    "Shared output must validate: " + validationError);

using var oracleStream = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(oracleStream);
Require(emitted.Success, "Compiled C# oracle must emit: " +
    string.Join(" | ", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleStream.ToArray());
MethodInfo oracle = oracleAssembly.GetType("EmptyArmProbe.Fixture", throwOnError: true)!
    .GetMethod("Select", BindingFlags.Public | BindingFlags.Static,
        binder: null, types: [typeof(bool), typeof(byte)], modifiers: null)!;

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
        .ToDictionary(group => group.Key, group => group.ToArray());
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
                BehavioralOpcode.Copy or BehavioralOpcode.Convert => Operand(0),
                BehavioralOpcode.Add => unchecked(Operand(0) + Operand(1)),
                BehavioralOpcode.Subtract => unchecked(Operand(0) - Operand(1)),
                BehavioralOpcode.Multiply => unchecked(Operand(0) * Operand(1)),
                _ => throw new InvalidOperationException("Unexpected opcode in empty-arm fixture: " + instruction.Opcode)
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
for (int value = 0; value <= byte.MaxValue; value++)
{
    bool choose = chooseLeft != 0;
    byte expected = (byte)oracle.Invoke(null, [choose, (byte)value])!;
    Require(Evaluate(shared.Function!, [(ulong)chooseLeft, (ulong)value]) == expected,
        $"Shared oracle mismatch at ({choose},{value}).");
    checkedVectors++;
}
Require(checkedVectors == 512, "The positive shared result must check every bool×byte input.");
Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; exactSymbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; legacy=BIRCFG0001/{ExpectedLegacyReason}; shared=accepted+validated; oracleVectors={checkedVectors}; no production changes.");