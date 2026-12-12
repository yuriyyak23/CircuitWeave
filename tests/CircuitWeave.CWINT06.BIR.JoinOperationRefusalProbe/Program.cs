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
            ulong result = instruction.Opcode switch
            {
                BehavioralOpcode.Argument => inputs[instruction.ArgumentOrdinal!.Value],
                BehavioralOpcode.Constant => unchecked((ulong)(instruction.ConstantBits!.Value & ((BigInteger.One << instruction.Type.Width) - BigInteger.One))),
                BehavioralOpcode.Copy or BehavioralOpcode.Convert => Operand(0),
                _ => throw new InvalidOperationException("Unexpected opcode in join-operation fixture: " + instruction.Opcode)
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
                throw new InvalidOperationException("Unexpected CFG terminator in join-operation fixture.");
        }
    }
    throw new InvalidOperationException("BIR evaluator exceeded its bounded block count.");
}

const string Source = """
namespace JoinOperationRefusalProbe;
public static class Fixture
{
#pragma warning disable CS0219
    public static byte SelectPure(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = left;
        else result = right;
        return result;
    }

    public static byte SelectWithJoinLocal(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = left;
        else result = right;
        byte unused = right;
        return result;
    }
#pragma warning restore CS0219
}
""";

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

SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "join-operation-fixture.cs");
MetadataReference[] references = referencePaths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var compilation = CSharpCompilation.Create("JoinOperationRefusalProbe", [tree], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# source must compile: " + string.Join(" | ", errors.Select(e => e.ToString())));

IMethodSymbol ExactMethod(string name) =>
    compilation.GetTypeByMetadataName("JoinOperationRefusalProbe.Fixture")!
        .GetMembers(name).OfType<IMethodSymbol>().Single(method =>
            method.IsStatic && !method.IsGenericMethod &&
            method.ReturnType.SpecialType == SpecialType.System_Byte &&
            method.Parameters.Select(p => p.Type.SpecialType)
                .SequenceEqual([SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte]));

(MethodDeclarationSyntax Declaration, IMethodSymbol Symbol, ControlFlowGraph Graph,
    BasicBlock Condition, BasicBlock TrueArm, BasicBlock FalseArm, BasicBlock Join) Inspect(string name)
{
    MethodDeclarationSyntax declaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
        .Single(method => method.Identifier.ValueText == name);
    IMethodSymbol symbol = compilation.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;
    Require(SymbolEqualityComparer.Default.Equals(symbol, ExactMethod(name)),
        $"Owned exact symbol mismatch for {name}.");
    IMethodBodyOperation body = (IMethodBodyOperation)compilation.GetSemanticModel(tree).GetOperation(declaration)!;
    ControlFlowGraph graph = ControlFlowGraph.Create(body);
    BasicBlock condition = graph.Blocks.Single(block => block.ConditionalSuccessor is not null);
    BasicBlock trueArm = condition.ConditionKind == ControlFlowConditionKind.WhenTrue
        ? condition.ConditionalSuccessor!.Destination!
        : condition.FallThroughSuccessor!.Destination!;
    BasicBlock falseArm = ReferenceEquals(trueArm, condition.ConditionalSuccessor!.Destination)
        ? condition.FallThroughSuccessor!.Destination!
        : condition.ConditionalSuccessor.Destination!;
    BasicBlock join = trueArm.FallThroughSuccessor?.Destination!;
    Require(graph.Blocks.Length == 6 &&
            graph.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) == 1 &&
            graph.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) == 1 &&
            condition.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
            condition.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
            trueArm != falseArm && trueArm.Operations.Length == 1 && falseArm.Operations.Length == 1 &&
            trueArm.BranchValue is null && falseArm.BranchValue is null &&
            trueArm.ConditionalSuccessor is null && falseArm.ConditionalSuccessor is null &&
            trueArm.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
            falseArm.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
            ReferenceEquals(trueArm.FallThroughSuccessor.Destination, join) &&
            ReferenceEquals(falseArm.FallThroughSuccessor.Destination, join) &&
            join.Kind == BasicBlockKind.Block && join.BranchValue is not null &&
            join.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return,
        $"Expected six-block direct diamond for {name}; blocks={graph.Blocks.Length}, armOps={trueArm.Operations.Length}/{falseArm.Operations.Length}, joinOps={join.Operations.Length}.");
    Require(trueArm.Operations[0] is IExpressionStatementOperation
                { Operation: ISimpleAssignmentOperation { Target: ILocalReferenceOperation, Value: IParameterReferenceOperation } } &&
            falseArm.Operations[0] is IExpressionStatementOperation
                { Operation: ISimpleAssignmentOperation { Target: ILocalReferenceOperation, Value: IParameterReferenceOperation } },
        $"Both arms must be one exact local assignment for {name}.");
    return (declaration, symbol, graph, condition, trueArm, falseArm, join);
}

var pure = Inspect("SelectPure");
var candidate = Inspect("SelectWithJoinLocal");
Require(pure.Join.Operations.Length == 0 && pure.Join.BranchValue is ILocalReferenceOperation,
    "The pure control must have no join statements and directly return its merged local.");
IOperation candidateJoinOperation = candidate.Join.Operations.Single();
Console.WriteLine($"CANDIDATE-JOIN-OP kind={candidateJoinOperation.Kind}; syntaxKind={candidateJoinOperation.Syntax.Kind()}; syntax={candidateJoinOperation.Syntax}; operationType={candidateJoinOperation.Type?.ToDisplayString()}; branchValueKind={candidate.Join.BranchValue?.Kind}; branchSyntax={candidate.Join.BranchValue?.Syntax}");
Require(candidate.Join.Operations.Length == 1 && candidate.Join.BranchValue is ILocalReferenceOperation,
    $"Candidate must have one pure join operation before its returned local; actualOps={candidate.Join.Operations.Length}; joinKind={candidateJoinOperation.Kind}; branchKind={candidate.Join.BranchValue?.Kind}.");

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult pureLegacy = builder.Build(compilation, pure.Symbol);
BehavioralControlFlowIrResult pureShared = builder.BuildPureAssignmentCfg(compilation, pure.Symbol);
Require(pureLegacy.Accepted && pureShared.Accepted,
    $"Pure control must be accepted by both paths; legacy={pureLegacy.RefusalCode}/{pureLegacy.RefusalReason}; shared={pureShared.RefusalCode}/{pureShared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(pureLegacy.Function!, out string? pureLegacyError),
    "Pure legacy control must validate: " + pureLegacyError);
Require(new BehavioralScalarIrValidator().Validate(pureShared.Function!, out string? pureSharedError),
    "Pure shared control must validate: " + pureSharedError);

BehavioralControlFlowIrResult candidateLegacy = builder.Build(compilation, candidate.Symbol);
BehavioralControlFlowIrResult candidateShared = builder.BuildPureAssignmentCfg(compilation, candidate.Symbol);
const string expectedLegacyReason = "Join must return a pure scalar expression and flow directly to exit.";
Require(!candidateLegacy.Accepted && candidateLegacy.RefusalCode == "BIRCFG0001" &&
        candidateLegacy.RefusalReason == expectedLegacyReason,
    $"Legacy Build must refuse at the join-operations gate; got {candidateLegacy.RefusalCode}/{candidateLegacy.RefusalReason}.");
Require(candidateShared.Accepted,
    $"Shared CFG must accept the pure join declaration; got {candidateShared.RefusalCode}/{candidateShared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(candidateShared.Function!, out string? sharedValidationError),
    "Shared candidate output must validate: " + sharedValidationError);

using var oracleImage = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(oracleImage);
Require(emit.Success, "Independent C# oracle must emit: " +
    string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());
MethodInfo oracle = oracleAssembly.GetType("JoinOperationRefusalProbe.Fixture", throwOnError: true)!
    .GetMethod("SelectWithJoinLocal", BindingFlags.Public | BindingFlags.Static)!;

int oracleCases = 0;
for (int chooseLeft = 0; chooseLeft <= 1; chooseLeft++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool choose = chooseLeft != 0;
    object? expectedObject = oracle.Invoke(null, [choose, (byte)left, (byte)right]);
    if (expectedObject is not byte expected) throw new InvalidOperationException("Compiled-C# oracle must return byte.");
    ulong actual = Evaluate(candidateShared.Function!, [(ulong)chooseLeft, (ulong)left, (ulong)right]);
    Require(actual == expected, $"Shared CFG oracle mismatch at ({choose},{left},{right}): {actual}!={expected}.");
    oracleCases++;
}
Require(oracleCases == 131_072, "Candidate must exhaust the bool×byte×byte input domain.");

Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; pureControl=legacy/shared accepted; candidateCfgBlocks={candidate.Graph.Blocks.Length}; conditionOps={candidate.Condition.Operations.Length}; armOps={candidate.TrueArm.Operations.Length}/{candidate.FalseArm.Operations.Length}; joinOps={candidate.Join.Operations.Length}; legacy={candidateLegacy.RefusalCode}/{candidateLegacy.RefusalReason}; shared=accepted-and-validated; oracleCases={oracleCases}; sourceSha256={sourceSha256}.");
