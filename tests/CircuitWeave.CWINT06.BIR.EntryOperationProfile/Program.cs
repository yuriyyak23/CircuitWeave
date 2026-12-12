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
    "    sbyte carried = left;\n" +
    "    sbyte result;\n" +
    "    if (chooseLeft) result = carried; else result = right;\n" +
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
Console.WriteLine($"roslyn-version={typeof(CSharpCompilation).Assembly.GetName().Version}; runtime-references={runtimeReferencePins.Length}");
CSharpCompilation compilation = CSharpCompilation.Create("EntryOperationFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "entry-operation-fixture.cs")],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Pinned source fixture must compile without errors.");

IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("Select").OfType<IMethodSymbol>().Single();
SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
IMethodBodyOperation body = (IMethodBodyOperation)compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration)!;
ControlFlowGraph cfg = ControlFlowGraph.Create(body);
BasicBlock entry = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
BasicBlock first = entry.FallThroughSuccessor!.Destination!;
BasicBlock conditionBlock = cfg.Blocks.Single(block => block.ConditionalSuccessor is not null);
Require(cfg.Blocks.Length == 6 && first.Kind == BasicBlockKind.Block && first.Ordinal == conditionBlock.Ordinal &&
        first.Operations.Length > 0 && conditionBlock.BranchValue is not null &&
        cfg.Blocks.Count(block => block.ConditionalSuccessor is not null) == 1,
    $"Fixture must put a pure-local operation in the sole condition block with six blocks; blocks={cfg.Blocks.Length}, firstOps={first.Operations.Length}, conditionOps={conditionBlock.Operations.Length}.");

var legacy = new RoslynBehavioralScalarControlFlowBuilder().Build(compilation, method);
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" &&
        legacy.RefusalReason == "Roslyn condition block does not match the bounded conditional branch profile.",
    $"Legacy Build must preserve the exact condition-preflight refusal for the pre-if operation: {legacy.RefusalCode}/{legacy.RefusalReason}.");

var shared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(compilation, method);
Require(shared.Accepted && shared.Function is not null,
    $"Shared CFG must accept the pinned pre-if local initializer: {shared.RefusalCode}/{shared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(shared.Function!, out string? validationError),
    $"Shared CFG must pass BIR validation: {validationError}.");

using var image = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
Require(emit.Success, "Independent compiled-C# oracle must emit: " +
    string.Join(" | ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(image.ToArray());
MethodInfo oracle = oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod("Select", BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [typeof(bool), typeof(sbyte), typeof(sbyte)], modifiers: null)!;

var slots = new Dictionary<string, int>(StringComparer.Ordinal);
var types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
foreach (BehavioralInstruction instruction in shared.Function!.Blocks.SelectMany(block => block.Instructions))
{
    slots.Add(instruction.Result, slots.Count);
    types.Add(instruction.Result, instruction.Type);
}
foreach (BehavioralBlockArgument merge in shared.Function.BlockArguments)
{
    slots.Add(merge.Id, slots.Count);
    types.Add(merge.Id, merge.Type);
}
var values = new ulong[slots.Count];
var blocks = shared.Function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
var mergesByBlock = shared.Function.BlockArguments.GroupBy(merge => merge.BlockId)
    .ToDictionary(group => group.Key, group => group.ToArray());
static ulong Mask(int width) => width == 64 ? ulong.MaxValue : (1UL << width) - 1;

ulong Evaluate(bool chooseLeft, sbyte left, sbyte right)
{
    Array.Clear(values);
    string blockId = shared.Function.EntryBlock;
    string? predecessorId = null;
    ulong[] inputs = [chooseLeft ? 1UL : 0UL, unchecked((byte)left), unchecked((byte)right)];
    for (int step = 0; step < shared.Function.Blocks.Count; step++)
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
                BehavioralOpcode.Constant => unchecked((ulong)(instruction.ConstantBits!.Value &
                    (System.Numerics.BigInteger)Mask(instruction.Type.Width))),
                BehavioralOpcode.Convert => instruction.ConversionKind switch
                {
                    BehavioralConversionKind.SignExtend => unchecked((ulong)(sbyte)(byte)Operand(0)),
                    BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.Truncate or
                        BehavioralConversionKind.Reinterpret => Operand(0),
                    _ => throw new InvalidOperationException("Unknown CFG conversion.")
                },
                _ => throw new InvalidOperationException("Unexpected opcode in pre-if fixture: " + instruction.Opcode)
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
                blockId = values[slots[condition]] != 0 ? trueTarget : falseTarget;
                break;
            case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } returnValue }:
                return values[slots[returnValue]] & Mask(shared.Function.ReturnType.Width);
            default:
                throw new InvalidOperationException("Unsupported CFG terminator.");
        }
    }
    throw new InvalidOperationException("Shared CFG exceeded the acyclic block bound.");
}

int oracleCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
{
    sbyte l = (sbyte)left, r = (sbyte)right;
    sbyte expected = (sbyte)oracle.Invoke(null, [choose != 0, l, r])!;
    sbyte actual = unchecked((sbyte)(byte)Evaluate(choose != 0, l, r));
    Require(actual == expected,
        $"Independent oracle mismatch choose={choose} left={l} right={r}: expected={expected}, shared={actual}.");
    oracleCases++;
}
Require(oracleCases == 131_072, $"Expected all 131072 bool×sbyte×sbyte vectors; saw {oracleCases}.");
Console.WriteLine($"BIR-CFG entry-operation boundary PASS: legacy={legacy.RefusalCode} exact topology guard; shared CFG validated; {oracleCases} independent C# oracle vectors; source-sha256={sourceSha256}.");
