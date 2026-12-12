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

static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

const string Source = "namespace Fixture;\n" +
    "public static class Exact {\n" +
    "  public static sbyte Choose(bool chooseLeft, sbyte left, sbyte right) {\n" +
    "    sbyte result;\n" +
    "    if (chooseLeft) { result = right; result = left; }\n" +
    "    else { result = right; }\n" +
    "    return result;\n" +
    "  }\n" +
    "}\n";

string sourceSha256 = Hash(Source);
Require(sourceSha256 == "4cf3a8a936781dd27912581fd6c7afade4566bdcabed6d9537fc67a7989875c6", $"Pinned repeated-write fixture bytes changed: {sourceSha256}.");
Console.WriteLine($"source-sha256={sourceSha256}");

string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
CSharpCompilation compilation = CSharpCompilation.Create("RepeatedArmWriteFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "repeated-arm-write-fixture.cs")],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Pinned repeated-write fixture must compile without errors.");

IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("Choose").OfType<IMethodSymbol>().Single();
Require(method.IsStatic && !method.IsGenericMethod && method.Parameters.Length == 3 &&
        method.Parameters[0].Type.SpecialType == SpecialType.System_Boolean &&
        method.Parameters[1].Type.SpecialType == SpecialType.System_SByte &&
        method.Parameters[2].Type.SpecialType == SpecialType.System_SByte &&
        method.ReturnType.SpecialType == SpecialType.System_SByte,
    "Exact owned method symbol/signature changed.");

SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
ControlFlowGraph cfg = ControlFlowGraph.Create((Microsoft.CodeAnalysis.Operations.IMethodBodyOperation)
    compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration)!);
Require(cfg.Blocks.Length == 6 && cfg.Blocks.Count(block => block.ConditionalSuccessor is not null) == 1,
    $"Expected the pinned six-block single-diamond graph, got {cfg.Blocks.Length} blocks.");
BasicBlock trueArm = cfg.Blocks.Single(block => block.Kind == BasicBlockKind.Block &&
    block.Operations.Count(operation => operation.Kind == Microsoft.CodeAnalysis.OperationKind.ExpressionStatement) == 2);
ISimpleAssignmentOperation[] writes = trueArm.Operations
    .OfType<IExpressionStatementOperation>()
    .Select(operation => operation.Operation)
    .OfType<ISimpleAssignmentOperation>()
    .ToArray();
Require(writes.Length == 2 &&
        writes[0].Target is ILocalReferenceOperation firstTarget &&
        writes[1].Target is ILocalReferenceOperation secondTarget &&
        SymbolEqualityComparer.Default.Equals(firstTarget.Local, secondTarget.Local) &&
        writes[0].Value is IParameterReferenceOperation firstValue &&
        SymbolEqualityComparer.Default.Equals(firstValue.Parameter, method.Parameters[2]) &&
        writes[1].Value is IParameterReferenceOperation secondValue &&
        SymbolEqualityComparer.Default.Equals(secondValue.Parameter, method.Parameters[1]),
    "The true arm must perform two source-ordered assignments to the same exact local: right then left.");

var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult legacy = builder.Build(compilation, method);
BehavioralControlFlowIrResult shared = builder.BuildPureAssignmentCfg(compilation, method);
Require(legacy.Accepted && legacy.Function is not null,
    $"Legacy Build unexpectedly refused repeated arm write: {legacy.RefusalCode}/{legacy.RefusalReason}.");
Require(shared.Accepted && shared.Function is not null,
    $"Shared CFG unexpectedly refused repeated arm write: {shared.RefusalCode}/{shared.RefusalReason}.");
BehavioralScalarControlFlowFunction legacyFunction = legacy.Function!;
BehavioralScalarControlFlowFunction sharedFunction = shared.Function!;
Require(legacyFunction.ExactSymbol == sharedFunction.ExactSymbol &&
        legacyFunction.ExactSymbol == method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) &&
        legacyFunction.Parameters.SequenceEqual(sharedFunction.Parameters) &&
        legacyFunction.ReturnType == sharedFunction.ReturnType &&
        legacyFunction.Blocks.Count == 4 && sharedFunction.Blocks.Count == 4 &&
        legacyFunction.BlockArguments.Count == 1 && sharedFunction.BlockArguments.Count == 1,
    "The two accepted results must have the exact same method/signature and a four-block one-merge diamond shape.");
Require(new BehavioralScalarIrValidator().Validate(legacyFunction, out string? legacyError),
    $"Legacy function failed scalar validation: {legacyError}");
Require(new BehavioralScalarIrValidator().Validate(sharedFunction, out string? sharedError),
    $"Shared CFG failed scalar validation: {sharedError}");

static void CheckMergeProfile(BehavioralScalarControlFlowFunction function, string label)
{
    BehavioralBasicBlock condition = function.Blocks.Single(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch);
    string trueTarget = condition.Terminator.TrueTarget!;
    string falseTarget = condition.Terminator.FalseTarget!;
    BehavioralBasicBlock trueArm = function.Blocks.Single(block => block.Id == trueTarget);
    BehavioralBasicBlock falseArm = function.Blocks.Single(block => block.Id == falseTarget);
    string joinTarget = trueArm.Terminator.TrueTarget!;
    Require(trueArm.Terminator.Kind == BehavioralTerminatorKind.Branch &&
            falseArm.Terminator.Kind == BehavioralTerminatorKind.Branch &&
            falseArm.Terminator.TrueTarget == joinTarget,
        $"{label} must have two arm edges into one join.");
    BehavioralBlockArgument merge = function.BlockArguments.Single();
    Require(merge.BlockId == joinTarget && merge.IncomingByPredecessor.Count == 2 &&
            merge.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal)
                .SetEquals([trueArm.Id, falseArm.Id]),
        $"{label} merge predecessor keys must match the exact two arm blocks.");
    Require(function.Blocks.Single(block => block.Id == joinTarget).Terminator.Kind == BehavioralTerminatorKind.Return,
        $"{label} join must return directly.");
}
CheckMergeProfile(legacyFunction, "legacy");
CheckMergeProfile(sharedFunction, "shared");

using var oracleImage = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(oracleImage);
Require(emit.Success, "Independent compiled-C# oracle must emit: " +
    string.Join(" | ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());
MethodInfo oracle = oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod("Choose", BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [typeof(bool), typeof(sbyte), typeof(sbyte)], modifiers: null)!;

static Func<bool, sbyte, sbyte, sbyte> MakeEvaluator(BehavioralScalarControlFlowFunction function)
{
    var slots = new Dictionary<string, int>(StringComparer.Ordinal);
    var types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
    {
        slots.Add(instruction.Result, slots.Count);
        types.Add(instruction.Result, instruction.Type);
    }
    foreach (BehavioralBlockArgument merge in function.BlockArguments)
    {
        slots.Add(merge.Id, slots.Count);
        types.Add(merge.Id, merge.Type);
    }
    var values = new ulong[slots.Count];
    var blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
    var mergesByBlock = function.BlockArguments.GroupBy(merge => merge.BlockId)
        .ToDictionary(group => group.Key, group => group.ToArray());
    static ulong Mask(int width) => width == 64 ? ulong.MaxValue : (1UL << width) - 1;
    static long Signed(ulong bits, int width)
    {
        if (width == 64) return unchecked((long)bits);
        ulong mask = Mask(width), sign = 1UL << (width - 1);
        return (bits & sign) == 0 ? (long)(bits & mask) : unchecked((long)(bits | ~mask));
    }
    return (chooseLeft, left, right) =>
    {
        Array.Clear(values);
        ulong[] inputs = [chooseLeft ? 1UL : 0UL, unchecked((byte)left), unchecked((byte)right)];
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
                    BehavioralOpcode.Constant => unchecked((ulong)(instruction.ConstantBits!.Value &
                        (BigInteger)Mask(instruction.Type.Width))),
                    BehavioralOpcode.Copy => Operand(0),
                    BehavioralOpcode.Convert => instruction.ConversionKind switch
                    {
                        BehavioralConversionKind.SignExtend => unchecked((ulong)Signed(
                            Operand(0), types[instruction.Operands[0]].Width)),
                        BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.Truncate or
                            BehavioralConversionKind.Reinterpret => Operand(0),
                        _ => throw new InvalidOperationException("Unknown CFG conversion.")
                    },
                    _ => throw new InvalidOperationException($"Unsupported repeated-write opcode: {instruction.Opcode}.")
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
                    return unchecked((sbyte)values[slots[returnValue]]);
                default:
                    throw new InvalidOperationException("Unexpected terminator in repeated-write evaluator.");
            }
        }
        throw new InvalidOperationException("Repeated-write CFG exceeded the block bound.");
    };
}

Func<bool, sbyte, sbyte, sbyte> legacyEvaluate = MakeEvaluator(legacyFunction);
Func<bool, sbyte, sbyte, sbyte> sharedEvaluate = MakeEvaluator(sharedFunction);
int cases = 0;
for (int choose = 0; choose < 2; choose++)
for (int leftBits = sbyte.MinValue; leftBits <= sbyte.MaxValue; leftBits++)
for (int rightBits = sbyte.MinValue; rightBits <= sbyte.MaxValue; rightBits++)
{
    bool branch = choose != 0;
    sbyte left = (sbyte)leftBits, right = (sbyte)rightBits;
    sbyte expected = (sbyte)oracle.Invoke(null, [branch, left, right])!;
    sbyte legacyValue = legacyEvaluate(branch, left, right);
    sbyte sharedValue = sharedEvaluate(branch, left, right);
    Require(legacyValue == expected && sharedValue == expected,
        $"Repeated-write mismatch choose={branch} left={left} right={right}: oracle={expected}, legacy={legacyValue}, shared={sharedValue}.");
    cases++;
}
Require(cases == 131_072, $"Expected exhaustive bool×sbyte×sbyte coverage, got {cases}.");
Console.WriteLine($"BIR repeated-arm-write pair PASS: six-block Roslyn source CFG; exact typed signature, validated four-block one-merge result on both paths; last write preserved on {cases} independent C# oracle vectors; source-sha256={sourceSha256}.");