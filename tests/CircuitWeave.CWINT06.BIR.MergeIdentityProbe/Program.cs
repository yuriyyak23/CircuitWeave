using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

const string Source = """
namespace Fixture;
public static class Exact
{
    public static byte Select(bool chooseLeft, byte left, byte right)
    {
        byte v0; byte v1; byte v2; byte v3; byte v4; byte v5; byte v6; byte v7;
        if (chooseLeft)
        {
            v0 = left;  v1 = unchecked((byte)(right + 1)); v2 = unchecked((byte)(left + 2));
            v3 = unchecked((byte)(right + 3)); v4 = unchecked((byte)(left + 4));
            v5 = unchecked((byte)(right + 5)); v6 = unchecked((byte)(left + 6));
            v7 = unchecked((byte)(right + 7));
        }
        else
        {
            v0 = right; v1 = unchecked((byte)(left + 1)); v2 = unchecked((byte)(right + 2));
            v3 = unchecked((byte)(left + 3)); v4 = unchecked((byte)(right + 4));
            v5 = unchecked((byte)(left + 5)); v6 = unchecked((byte)(right + 6));
            v7 = unchecked((byte)(left + 7));
        }
        return unchecked((byte)(v0 + 3 * v1 + 5 * v2 + 7 * v3 +
            9 * v4 + 11 * v5 + 13 * v6 + 15 * v7));
    }
}
""";

string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
Require(sourceSha256 == "99113376b5bba9d77e66fc39eb2fe8d761b3c7ff1cbcd644f80581ac7f213ebc",
    $"The weighted 8-merge source must match its pinned UTF-8 bytes: {sourceSha256}.");
Console.WriteLine($"source-sha256={sourceSha256}");
string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "merge-identity-fixture.cs");
CSharpCompilation compilation = CSharpCompilation.Create("MergeIdentityFixture", [tree],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# fixture must compile: " + string.Join(" | ", errors.Select(e => e.ToString())));
MethodDeclarationSyntax declaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
SemanticModel semanticModel = compilation.GetSemanticModel(tree);
IMethodSymbol method = semanticModel.GetDeclaredSymbol(declaration)!;
Require(method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ==
        "Fixture.Exact.Select(bool, byte, byte)",
    "The fixture must select the exact owned symbol.");

using var oracleStream = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(oracleStream);
Require(emit.Success, "Independent C# source oracle must emit: " +
    string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleStream.ToArray());
MethodInfo oracle = oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod("Select", BindingFlags.Public | BindingFlags.Static,
        binder: null, types: [typeof(bool), typeof(byte), typeof(byte)], modifiers: null)!;

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult legacy = builder.Build(compilation, method);
BehavioralControlFlowIrResult shared = builder.BuildPureAssignmentCfg(compilation, method);
Require(legacy.Accepted, $"Legacy Build must accept this exact 8-merge profile: {legacy.RefusalCode}/{legacy.RefusalReason}");
Require(shared.Accepted, $"Shared CFG must accept this exact 8-merge profile: {shared.RefusalCode}/{shared.RefusalReason}");

static void AssertMergeIdentity(BehavioralScalarControlFlowFunction function, string path)
{
    Require(new BehavioralScalarIrValidator().Validate(function, out string? reason),
        $"{path} output must pass the BIR validator: {reason}");
    Require(function.BlockArguments.Count == 8,
        $"{path} must retain all eight return-live merges, found {function.BlockArguments.Count}.");
    BehavioralBasicBlock conditional = function.Blocks.Single(block =>
        block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch);
    string trueArm = conditional.Terminator.TrueTarget!;
    string falseArm = conditional.Terminator.FalseTarget!;
    Require(trueArm != falseArm, $"{path} conditional must have distinct arm blocks.");
    string[] expectedArms = [trueArm, falseArm];
    Dictionary<string, BehavioralInstruction> definitions = function.Blocks.SelectMany(block => block.Instructions)
        .ToDictionary(instruction => instruction.Result, StringComparer.Ordinal);
    // The merge declaration order is stable with local declaration order in both paths; prove it
    // through each incoming pair and the emitted return expression rather than assuming block IDs.
    Require(function.BlockArguments.All(argument => argument.BlockId ==
            function.Blocks.Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return).Id &&
        argument.IncomingByPredecessor.Count == 2 &&
        argument.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expectedArms)),
        $"{path} every merge must join exactly the two arm predecessors at the return block.");
    foreach (BehavioralBlockArgument merge in function.BlockArguments)
    {
        Require(merge.IncomingByPredecessor[trueArm] != merge.IncomingByPredecessor[falseArm],
            $"{path} each merge must select distinct left/right values across arms.");
        foreach (string incomingId in merge.IncomingByPredecessor.Values)
        {
            Require(definitions.TryGetValue(incomingId, out BehavioralInstruction? definition),
                $"{path} each merge edge must name an exact previously defined SSA value.");
            Require(definition!.Type == merge.Type,
                $"{path} each merge edge must preserve the exact typed byte value.");
        }
    }
    BehavioralBasicBlock trueBlock = function.Blocks.Single(block => block.Id == trueArm);
    BehavioralBasicBlock falseBlock = function.Blocks.Single(block => block.Id == falseArm);
    Require(trueBlock.Terminator.Kind == BehavioralTerminatorKind.Branch &&
            falseBlock.Terminator.Kind == BehavioralTerminatorKind.Branch,
        $"{path} both assignment arms must branch to the common merge.");
}

static ulong Evaluate(BehavioralScalarControlFlowFunction function, ulong[] inputs)
{
    var slots = new Dictionary<string, int>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
    {
        slots.Add(instruction.Result, slots.Count);
    }
    foreach (BehavioralBlockArgument merge in function.BlockArguments)
    {
        slots.Add(merge.Id, slots.Count);
    }
    BigInteger[] values = new BigInteger[slots.Count];
    Dictionary<string, BehavioralBasicBlock> blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
    Dictionary<string, BehavioralBlockArgument[]> mergesByBlock = function.BlockArguments.GroupBy(merge => merge.BlockId)
        .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
    static BigInteger Mask(int width) => (BigInteger.One << width) - BigInteger.One;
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
            BigInteger Operand(int ordinal) => values[slots[instruction.Operands[ordinal]]];
            BigInteger result = instruction.Opcode switch
            {
                BehavioralOpcode.Argument => new BigInteger(inputs[instruction.ArgumentOrdinal!.Value]),
                BehavioralOpcode.Constant => instruction.ConstantBits!.Value,
                BehavioralOpcode.Copy => Operand(0),
                BehavioralOpcode.Convert => instruction.ConversionKind switch
                {
                    BehavioralConversionKind.SignExtend or BehavioralConversionKind.ZeroExtend or
                    BehavioralConversionKind.Truncate or BehavioralConversionKind.Reinterpret => Operand(0),
                    _ => throw new InvalidOperationException("Unknown BIR conversion kind.")
                },
                BehavioralOpcode.Add => Operand(0) + Operand(1),
                BehavioralOpcode.Subtract => Operand(0) - Operand(1),
                BehavioralOpcode.Multiply => Operand(0) * Operand(1),
                _ => throw new InvalidOperationException("Unexpected opcode in weighted merge fixture: " + instruction.Opcode)
            };
            values[slots[instruction.Result]] = result & Mask(instruction.Type.Width);
        }
        switch (block.Terminator)
        {
            case { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target }:
                predecessorId = block.Id; blockId = target; break;
            case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition,
                TrueTarget: { } trueTarget, FalseTarget: { } falseTarget }:
                predecessorId = block.Id;
                blockId = values[slots[condition]].IsZero ? falseTarget : trueTarget;
                break;
            case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } returnValue }:
                return (ulong)(values[slots[returnValue]] & Mask(function.ReturnType.Width));
            default:
                throw new InvalidOperationException("Unsupported CFG terminator.");
        }
    }
    throw new InvalidOperationException("CFG interpreter exceeded the acyclic block bound.");
}

AssertMergeIdentity(legacy.Function!, "legacy Build");
AssertMergeIdentity(shared.Function!, "shared CFG");
BehavioralScalarControlFlowFunction SwapAdjacentMergeInputs(BehavioralScalarControlFlowFunction function, int index)
{
    BehavioralBlockArgument first = function.BlockArguments[index];
    BehavioralBlockArgument second = function.BlockArguments[(index + 1) % function.BlockArguments.Count];
    Dictionary<string, string> firstIncoming = first.IncomingByPredecessor.ToDictionary(pair => pair.Key, pair => pair.Value,
        StringComparer.Ordinal);
    Dictionary<string, string> secondIncoming = second.IncomingByPredecessor.ToDictionary(pair => pair.Key, pair => pair.Value,
        StringComparer.Ordinal);
    foreach (string predecessor in firstIncoming.Keys)
        (firstIncoming[predecessor], secondIncoming[predecessor]) =
            (secondIncoming[predecessor], firstIncoming[predecessor]);
    BehavioralBlockArgument changedFirst = first with { IncomingByPredecessor = firstIncoming };
    BehavioralBlockArgument changedSecond = second with { IncomingByPredecessor = secondIncoming };
    return function with
    {
        BlockArguments = function.BlockArguments.Select(item => item == first ? changedFirst :
            item == second ? changedSecond : item).ToArray()
    };
}
BehavioralScalarControlFlowFunction[] legacyMutations = Enumerable.Range(0, 8)
    .Select(index => SwapAdjacentMergeInputs(legacy.Function!, index)).ToArray();
BehavioralScalarControlFlowFunction[] sharedMutations = Enumerable.Range(0, 8)
    .Select(index => SwapAdjacentMergeInputs(shared.Function!, index)).ToArray();
Require(legacyMutations.All(function => new BehavioralScalarIrValidator().Validate(function, out _)) &&
        sharedMutations.All(function => new BehavioralScalarIrValidator().Validate(function, out _)),
    "Every same-typed merge-edge swap mutation must remain structurally valid.");
int checkedVectors = 0;
bool[] legacyMutationDiverged = new bool[8];
bool[] sharedMutationDiverged = new bool[8];
for (int choose = 0; choose <= 1; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    ulong[] inputs = [(ulong)choose, (ulong)left, (ulong)right];
    byte expected = (byte)oracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    Require(Evaluate(legacy.Function!, inputs) == expected,
        $"Legacy Build diverged at ({choose != 0}, {left}, {right}).");
    Require(Evaluate(shared.Function!, inputs) == expected,
        $"Shared CFG diverged at ({choose != 0}, {left}, {right}).");
    for (int mutation = 0; mutation < 8; mutation++)
    {
        legacyMutationDiverged[mutation] |= Evaluate(legacyMutations[mutation], inputs) != expected;
        sharedMutationDiverged[mutation] |= Evaluate(sharedMutations[mutation], inputs) != expected;
    }
    checkedVectors++;
}
Require(checkedVectors == 131_072, $"Exhaustive matrix must cover 131072 vectors; got {checkedVectors}.");
Require(legacyMutationDiverged.All(value => value) && sharedMutationDiverged.All(value => value),
    "Every structurally valid same-typed merge-identity swap must diverge from the C# oracle.");
ulong[] identitySentinel = [1, 1, 5];
byte identitySentinelExpected = (byte)oracle.Invoke(null, [true, (byte)1, (byte)5])!;
Require(Enumerable.Range(0, 8).All(index =>
        Evaluate(legacyMutations[index], identitySentinel) != identitySentinelExpected &&
        Evaluate(sharedMutations[index], identitySentinel) != identitySentinelExpected),
    "The sentinel (chooseLeft=true,left=1,right=5) must expose all eight adjacent merge-identity swaps in both builders.");
Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; exactSymbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; sourceSha256={sourceSha256}; legacy=accepted; shared=accepted; validatedMerges=8+8; oracleVectors={checkedVectors}; weightedMergeIdentity=PASS; swappedMergeIdentityMutations=8 per path and all detected; sentinel=(true,1,5) exposes all eight.");
