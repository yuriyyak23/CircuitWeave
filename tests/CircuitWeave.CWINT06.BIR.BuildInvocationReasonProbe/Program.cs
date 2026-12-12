using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha256(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

static IMethodSymbol ExactMethod(CSharpCompilation compilation, string name)
{
    INamedTypeSymbol type = compilation.GetTypeByMetadataName("Fixture.Exact")
        ?? throw new InvalidOperationException("Exact fixture type is missing.");
    return type.GetMembers(name).OfType<IMethodSymbol>().Single();
}

static CSharpCompilation Compile(string assemblyName, string source, IEnumerable<MetadataReference> references)
{
    var tree = CSharpSyntaxTree.ParseText(source, path: "pinned-fixture.cs");
    return CSharpCompilation.Create(assemblyName, [tree], references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
}

static bool ContainsInvocation(IOperation operation)
{
    var pending = new Stack<IOperation>();
    pending.Push(operation);
    while (pending.TryPop(out IOperation? current))
    {
        if (current is IInvocationOperation) return true;
        foreach (IOperation child in current.ChildOperations) pending.Push(child);
    }
    return false;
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
                _ => throw new InvalidOperationException("Unexpected opcode in invocation-reason control: " + instruction.Opcode)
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
                throw new InvalidOperationException("Unexpected BIR terminator in invocation-reason control.");
        }
    }
    throw new InvalidOperationException("BIR evaluator exceeded its bounded block count.");
}

const string CallSource = """
namespace Fixture;
public static class Exact
{
    private static byte Identity(byte value) => value;
    public static byte CallInArm(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = Identity(left);
        else result = right;
        return result;
    }
    public static byte FaultInArm(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = unchecked((byte)(left / right));
        else result = right;
        return result;
    }
    public static byte ShortCircuit(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft && left > 0) result = left;
        else result = right;
        return result;
    }
}
""";

const string PositiveSource = """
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
}
""";

Require(Sha256(CallSource) == "d915c876ddfd1f4d5dad700ae0da0079b3387fde8a4d923ec3aae46282eda3e9",
    $"CallInArm must use the exact current refusal-matrix source bytes: {Sha256(CallSource)}.");

string tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string
    ?? throw new InvalidOperationException("Trusted platform assemblies are unavailable.");
MetadataReference[] references = tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => MetadataReference.CreateFromFile(path)).ToArray();

CSharpCompilation callCompilation = Compile("BuildInvocationReasonProbe.Call", CallSource, references);
Diagnostic[] callErrors = callCompilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(callErrors.Length == 0, "Pinned CallInArm source must compile: " + string.Join(" | ", callErrors.Select(error => error.ToString())));
IMethodSymbol callSymbol = ExactMethod(callCompilation, "CallInArm");
Require(callSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ==
    "Fixture.Exact.CallInArm(bool, byte, byte)", "CallInArm must resolve to its exact owned symbol.");
var callTree = callCompilation.SyntaxTrees.Single();
var callMethodSyntax = callTree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>()
    .Single(method => method.Identifier.ValueText == "CallInArm");
IOperation callBodyOperation = callCompilation.GetSemanticModel(callTree).GetOperation(callMethodSyntax)
    ?? throw new InvalidOperationException("Roslyn method operation missing.");
ControlFlowGraph callCfg = ControlFlowGraph.Create((IMethodBodyOperation)callBodyOperation);
Require(callCfg.Blocks.Length == 6, $"Pinned CallInArm CFG must have six blocks, got {callCfg.Blocks.Length}.");
int armAssignmentCount = callCfg.Blocks.Count(block => block.Kind == BasicBlockKind.Block &&
    block.Operations.Any(ContainsInvocation));
Require(armAssignmentCount == 1, $"Exactly one arm should contain the invocation; got {armAssignmentCount}.");

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult callLegacy = builder.Build(callCompilation, callSymbol);
BehavioralControlFlowIrResult callShared = builder.BuildPureAssignmentCfg(callCompilation, callSymbol);
const string expectedCallReason = "Unsupported operation kind Invocation.";
Require(!callLegacy.Accepted && callLegacy.RefusalCode == "BIRCFG0001" && callLegacy.RefusalReason == expectedCallReason,
    $"Legacy Build must preserve the exact invocation refusal: {callLegacy.RefusalCode}/{callLegacy.RefusalReason}.");
Require(!callShared.Accepted && callShared.RefusalCode == "BIRCFG0001" && callShared.RefusalReason == expectedCallReason,
    $"Shared CFG must preserve its exact invocation refusal: {callShared.RefusalCode}/{callShared.RefusalReason}.");

CSharpCompilation positiveCompilation = Compile("BuildInvocationReasonProbe.Positive", PositiveSource, references);
Diagnostic[] positiveErrors = positiveCompilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(positiveErrors.Length == 0, "Positive scalar control must compile: " + string.Join(" | ", positiveErrors.Select(error => error.ToString())));
IMethodSymbol positiveSymbol = ExactMethod(positiveCompilation, "Choose");
BehavioralControlFlowIrResult positiveLegacy = builder.Build(positiveCompilation, positiveSymbol);
BehavioralControlFlowIrResult positiveShared = builder.BuildPureAssignmentCfg(positiveCompilation, positiveSymbol);
bool positiveLegacyValidated = positiveLegacy.Function is not null &&
    new BehavioralScalarIrValidator().Validate(positiveLegacy.Function, out _);
bool positiveSharedValidated = positiveShared.Function is not null &&
    new BehavioralScalarIrValidator().Validate(positiveShared.Function, out _);
Require(positiveLegacy.Accepted && positiveShared.Accepted && positiveLegacyValidated && positiveSharedValidated,
    $"Positive control must be accepted and validated by both paths: legacy={positiveLegacy.RefusalCode}/{positiveLegacy.RefusalReason}; shared={positiveShared.RefusalCode}/{positiveShared.RefusalReason}.");

using var image = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = positiveCompilation.Emit(image);
Require(emit.Success, "Independent positive oracle compilation must emit: " + string.Join(" | ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(image.ToArray());
MethodInfo positiveOracle = oracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
int oracleCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    byte expected = (byte)positiveOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    ulong[] inputs = [choose == 0 ? 0UL : 1UL, (byte)left, (byte)right];
    byte oldValue = (byte)Evaluate(positiveLegacy.Function!, inputs);
    byte newValue = (byte)Evaluate(positiveShared.Function!, inputs);
    Require(expected == oldValue && expected == newValue,
        $"Positive oracle mismatch at choose={choose}, left={left}, right={right}: C#={expected}, legacy={oldValue}, shared={newValue}.");
    oracleCases++;
}
Require(oracleCases == 131_072, $"Expected 131072 positive oracle vectors, got {oracleCases}.");

Console.WriteLine("RESULT=DiagnosticOnly/NotAdmitted");
Console.WriteLine($"callSourceSha256={Sha256(CallSource)}");
Console.WriteLine($"callSymbol={callSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; cfgBlocks={callCfg.Blocks.Length}; invocationArmCount={armAssignmentCount}");
Console.WriteLine($"legacy={callLegacy.RefusalCode}/{callLegacy.RefusalReason}");
Console.WriteLine($"shared={callShared.RefusalCode}/{callShared.RefusalReason}");
Console.WriteLine($"positiveSymbol={positiveSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; accepted=true; oracleCases={oracleCases}");
