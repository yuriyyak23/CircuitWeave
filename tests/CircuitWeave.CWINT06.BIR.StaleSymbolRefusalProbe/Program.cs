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
namespace StaleSymbolProbe;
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

SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "StaleSymbolProbe.cs");
MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
CSharpCompilation compilationA = CSharpCompilation.Create("StaleSymbolProbe_A", [tree], references, options);
CSharpCompilation compilationB = CSharpCompilation.Create("StaleSymbolProbe_B", [tree], references, options);

Diagnostic[] errorsA = compilationA.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Diagnostic[] errorsB = compilationB.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(errorsA.Length == 0 && errorsB.Length == 0,
    "Both compilations over the same source must be valid: " + string.Join(" | ", errorsA.Concat(errorsB)));

MethodDeclarationSyntax declaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
IMethodSymbol methodA = compilationA.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;
IMethodSymbol methodB = compilationB.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;
Require(ReferenceEquals(methodA.DeclaringSyntaxReferences.Single().GetSyntax().SyntaxTree, tree) &&
        ReferenceEquals(methodB.DeclaringSyntaxReferences.Single().GetSyntax().SyntaxTree, tree),
    "Both symbols must refer to the identical SyntaxTree object.");
Require(!SymbolEqualityComparer.Default.Equals(methodA, methodB) &&
        methodA.ContainingAssembly.Identity != methodB.ContainingAssembly.Identity,
    "The two symbols must differ because their compilation assembly identities differ.");
Require(methodA.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ==
        "StaleSymbolProbe.Fixture.Select(bool, byte, byte)" &&
        methodB.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ==
        "StaleSymbolProbe.Fixture.Select(bool, byte, byte)",
    "Both symbols must have the same source signature; only compilation ownership differs.");

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult legacyCurrent = builder.Build(compilationA, methodA);
BehavioralControlFlowIrResult sharedCurrent = builder.BuildPureAssignmentCfg(compilationA, methodA);
Require(legacyCurrent.Accepted && sharedCurrent.Accepted,
    $"Same-compilation control must be accepted by both paths; legacy={legacyCurrent.RefusalCode}/{legacyCurrent.RefusalReason}; shared={sharedCurrent.RefusalCode}/{sharedCurrent.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(legacyCurrent.Function!, out string? legacyError),
    "Legacy control output must validate: " + legacyError);
Require(new BehavioralScalarIrValidator().Validate(sharedCurrent.Function!, out string? sharedError),
    "Shared control output must validate: " + sharedError);

const string expectedRefusal = "Declaration does not resolve to the exact supplied method symbol.";
BehavioralControlFlowIrResult legacyStale = builder.Build(compilationB, methodA);
BehavioralControlFlowIrResult sharedStale = builder.BuildPureAssignmentCfg(compilationB, methodA);
Require(!legacyStale.Accepted && legacyStale.RefusalCode == "BIRCFG0001" && legacyStale.RefusalReason == expectedRefusal,
    $"Legacy path must retain its exact stale-symbol refusal; got {legacyStale.RefusalCode}/{legacyStale.RefusalReason}.");
Require(!sharedStale.Accepted && sharedStale.RefusalCode == "BIRCFG0001" && sharedStale.RefusalReason == expectedRefusal,
    $"Shared path must retain its exact stale-symbol refusal; got {sharedStale.RefusalCode}/{sharedStale.RefusalReason}.");

using var oracleStream = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilationA.Emit(oracleStream);
Require(emit.Success, "Independent C# oracle must compile: " +
    string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleStream.ToArray());
MethodInfo oracle = oracleAssembly.GetType("StaleSymbolProbe.Fixture", throwOnError: true)!
    .GetMethod("Select", BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [typeof(bool), typeof(byte), typeof(byte)], modifiers: null)!;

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
                _ => throw new InvalidOperationException("Unexpected opcode in stale-symbol control fixture: " + instruction.Opcode)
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
                throw new InvalidOperationException("Unexpected CFG terminator in stale-symbol control fixture.");
        }
    }
    throw new InvalidOperationException("BIR evaluator exceeded its bounded block count.");
}

int checkedVectors = 0;
for (int chooseLeft = 0; chooseLeft <= 1; chooseLeft++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool choose = chooseLeft != 0;
    byte expected = (byte)oracle.Invoke(null, [choose, (byte)left, (byte)right])!;
    ulong[] inputs = [(ulong)chooseLeft, (ulong)left, (ulong)right];
    Require(Evaluate(legacyCurrent.Function!, inputs) == expected, $"Legacy control oracle mismatch at ({choose},{left},{right}).");
    Require(Evaluate(sharedCurrent.Function!, inputs) == expected, $"Shared control oracle mismatch at ({choose},{left},{right}).");
    checkedVectors++;
}
Require(checkedVectors == 131_072, "Control must exhaust the bool×byte×byte input domain.");

Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; sameTree=true; sameSourceSignature=true; assemblyIdentitiesDiffer=true; currentSymbolsDistinct=true; legacyControl=accepted; sharedControl=accepted; legacyStale=BIRCFG0001/{expectedRefusal}; sharedStale=BIRCFG0001/{expectedRefusal}; oracleVectors={checkedVectors}.");
