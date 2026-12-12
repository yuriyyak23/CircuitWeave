using System.Reflection;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

const string Source = """
    namespace Fixture;
    public static class Exact
    {
        public static int SelectBoth(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first;
            sbyte second;
            if (chooseLeft) { first = left; second = right; }
            else { first = right; second = left; }
            return first - second;
        }

        public static int SelectBothReordered(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first;
            sbyte second;
            if (!chooseLeft) { second = left; first = right; }
            else { second = right; first = left; }
            return first - second;
        }
    }
    """;

const string RefusalSource = """
    namespace Fixture;
    public static class Exact
    {
        private static sbyte Identity(sbyte value) => value;

        public static int Missing(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = left; second = right; }
            else { second = left; }
            return first - second;
        }

        public static int CallInArm(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = Identity(left); second = right; }
            else { first = right; second = left; }
            return first - second;
        }

        public static int FaultInArm(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = (sbyte)(left / right); second = right; }
            else { first = right; second = left; }
            return first - second;
        }

        public static int CheckedInArm(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = checked((sbyte)(left + right)); second = right; }
            else { first = right; second = left; }
            return first - second;
        }

        public static int Loop(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            for (int i = 0; i < 1; i++) { }
            if (chooseLeft) { first = left; second = right; }
            else { first = right; second = left; }
            return first - second;
        }
    }
    """;

string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
Require(sourceSha256 == "3bc4c75ec209f0b168da64256d3d166755e69db7648d868f95f041f4f25baba0",
    $"The paired two-local source must match its pinned fixture bytes: {sourceSha256}.");

string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
CSharpCompilation compilation = CSharpCompilation.Create("MultiLocalFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "two-local-fixture.cs")],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
CSharpCompilation refusalCompilation = CSharpCompilation.Create("MultiLocalRefusalFixture",
    [CSharpSyntaxTree.ParseText(RefusalSource, path: "two-local-refusal-fixture.cs")],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));

IMethodSymbol MethodIn(CSharpCompilation target, string name) => target.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers(name).OfType<IMethodSymbol>().Single();
IMethodSymbol Method(string name) => MethodIn(compilation, name);

using var oracleImage = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult oracleEmit = compilation.Emit(oracleImage);
Require(oracleEmit.Success, "Independent C# source oracle must emit: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());
MethodInfo Oracle(string name) => oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
        binder: null, types: [typeof(bool), typeof(sbyte), typeof(sbyte)], modifiers: null)!;

static long SignExtend32(ulong value) => (long)(int)(uint)value;

static bool HasTwoMergeJoin(BehavioralScalarControlFlowFunction function)
{
    if (function.Blocks.Count != 4 || function.Blocks.Count(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) != 1 ||
        function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) != 2 ||
        function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) != 1 ||
        function.BlockArguments.Count != 2)
        return false;
    string returnBlockId = function.Blocks.Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return).Id;
    string[] branchIds = function.Blocks.Where(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch)
        .Select(block => block.Id).Order(StringComparer.Ordinal).ToArray();
    BehavioralBasicBlock returnBlock = function.Blocks.Single(block => block.Id == returnBlockId);
    return function.BlockArguments.All(argument => argument.BlockId == returnBlockId &&
        argument.IncomingByPredecessor.Count == 2 &&
        argument.IncomingByPredecessor.Keys.Order(StringComparer.Ordinal).SequenceEqual(branchIds, StringComparer.Ordinal)) &&
        returnBlock.Instructions.Any(instruction => instruction.Opcode == BehavioralOpcode.Subtract && instruction.Operands.Count == 2) &&
        function.BlockArguments.All(argument => returnBlock.Instructions.Any(instruction =>
            instruction.Operands.Contains(argument.Id, StringComparer.Ordinal)));
}

static Func<ulong[], ulong> CompileFastPureAssignmentCfg(BehavioralScalarControlFlowFunction function)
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
        .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
    static ulong Mask(int width) => width == 64 ? ulong.MaxValue : (1UL << width) - 1;
    static long Signed(ulong bits, int width)
    {
        if (width == 64) return unchecked((long)bits);
        ulong mask = Mask(width), sign = 1UL << (width - 1);
        return (bits & sign) == 0 ? (long)(bits & mask) : unchecked((long)(bits | ~mask));
    }
    return inputs =>
    {
        if (inputs.Length != function.Parameters.Count)
            throw new InvalidOperationException("Fast CFG evaluator input count must match the captured signature.");
        Array.Clear(values);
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
                    BehavioralOpcode.Convert => instruction.ConversionKind switch
                    {
                        BehavioralConversionKind.SignExtend => unchecked((ulong)Signed(
                            Operand(0), types[instruction.Operands[0]].Width)),
                        BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.Truncate or
                            BehavioralConversionKind.Reinterpret => Operand(0),
                        _ => throw new InvalidOperationException("Unknown CFG conversion.")
                    },
                    BehavioralOpcode.Add => unchecked(Operand(0) + Operand(1)),
                    BehavioralOpcode.Subtract => unchecked(Operand(0) - Operand(1)),
                    BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
                    BehavioralOpcode.LogicalNot => Operand(0) == 0 ? 1UL : 0UL,
                    _ => throw new InvalidOperationException("Unsupported CFG opcode: " + instruction.Opcode)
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
                    return values[slots[returnValue]] & Mask(function.ReturnType.Width);
                default:
                    throw new InvalidOperationException("Unsupported CFG terminator.");
            }
        }
        throw new InvalidOperationException("Fast CFG evaluator exceeded the acyclic block bound.");
    };
}

var legacy = new RoslynBehavioralScalarControlFlowBuilder();
var shared = new RoslynBehavioralScalarControlFlowBuilder();
var paired = new List<(string Name, IMethodSymbol Symbol, MethodInfo Oracle)>();
foreach (string name in new[] { "SelectBoth", "SelectBothReordered" })
{
    IMethodSymbol symbol = Method(name);
    BehavioralControlFlowIrResult oldResult = legacy.Build(compilation, symbol);
    BehavioralControlFlowIrResult newResult = shared.BuildPureAssignmentCfg(compilation, symbol);
    Require(oldResult.Accepted && newResult.Accepted,
        $"Both CFG paths must accept {name}: old={oldResult.RefusalCode} {oldResult.RefusalReason}; shared={newResult.RefusalCode} {newResult.RefusalReason}.");
    if (oldResult.Function is not null && newResult.Function is not null)
    {
    }
    Require(oldResult.Function is not null && newResult.Function is not null &&
        oldResult.Function.ExactSymbol == newResult.Function.ExactSymbol &&
        oldResult.Function.SemanticTextSha256 == newResult.Function.SemanticTextSha256 &&
        oldResult.Function.Parameters.SequenceEqual(newResult.Function.Parameters) &&
        oldResult.Function.ReturnType == newResult.Function.ReturnType &&
        HasTwoMergeJoin(oldResult.Function) && HasTwoMergeJoin(newResult.Function) &&
        new BehavioralScalarIrValidator().Validate(oldResult.Function, out _) &&
        new BehavioralScalarIrValidator().Validate(newResult.Function, out _),
        $"Both paths must preserve exact symbol/signature, two merge locals, predecessor mapping and validation for {name}.");
    paired.Add((name, symbol, Oracle(name)));
}

long oracleCases = 0;
foreach ((string name, IMethodSymbol _, MethodInfo oracle) in paired)
{
    BehavioralControlFlowIrResult oldResult = legacy.Build(compilation, Method(name));
    BehavioralControlFlowIrResult newResult = shared.BuildPureAssignmentCfg(compilation, Method(name));
    var oldEvaluator = CompileFastPureAssignmentCfg(oldResult.Function!);
    var newEvaluator = CompileFastPureAssignmentCfg(newResult.Function!);
    for (int choose = 0; choose < 2; choose++)
    for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
    for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
    {
        sbyte l = (sbyte)left, r = (sbyte)right;
        ulong[] inputs = [unchecked((ulong)choose), unchecked((byte)l), unchecked((byte)r)];
        int expected = (int)oracle.Invoke(null, [(bool)(choose != 0), l, r])!;
        long oldActual = SignExtend32(oldEvaluator(inputs));
        long newActual = SignExtend32(newEvaluator(inputs));
        Require(oldActual == expected && newActual == expected && oldActual == newActual,
            $"Oracle mismatch {name} choose={choose} left={l} right={r}: expected={expected} old={oldActual} shared={newActual}.");
        oracleCases++;
    }
}
Require(oracleCases == 262_144, $"Expected 262144 exhaustive oracle cases; observed {oracleCases}.");

var refusalMethods = new[] { "Missing", "CallInArm", "FaultInArm", "CheckedInArm", "Loop" };
var matchedCodes = new HashSet<string>(StringComparer.Ordinal);
foreach (string name in refusalMethods)
{
    IMethodSymbol symbol = MethodIn(refusalCompilation, name);
    BehavioralControlFlowIrResult oldResult = legacy.Build(refusalCompilation, symbol);
    BehavioralControlFlowIrResult newResult = shared.BuildPureAssignmentCfg(refusalCompilation, symbol);
    Require(!oldResult.Accepted && !newResult.Accepted && oldResult.RefusalCode == "BIRCFG0001" &&
        newResult.RefusalCode == oldResult.RefusalCode,
        $"Legacy and shared refusal must match for {name}: old={oldResult.RefusalCode}, shared={newResult.RefusalCode}.");
    matchedCodes.Add(oldResult.RefusalCode!);
}

var budgetLegacy = new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2);
var budgetShared = new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2);
BehavioralControlFlowIrResult oldBudget = budgetLegacy.Build(compilation, Method("SelectBoth"));
BehavioralControlFlowIrResult newBudget = budgetShared.BuildPureAssignmentCfg(compilation, Method("SelectBoth"));
Require(!oldBudget.Accepted && !newBudget.Accepted && oldBudget.RefusalCode == "BIRCFG0001" &&
    newBudget.RefusalCode == oldBudget.RefusalCode, "Both paths must preserve the instruction-budget refusal.");
matchedCodes.Add(oldBudget.RefusalCode!);

bool oldCancelled = false, newCancelled = false;
try { _ = legacy.Build(compilation, Method("SelectBoth"), new CancellationToken(true)); }
catch (OperationCanceledException) { oldCancelled = true; }
try { _ = shared.BuildPureAssignmentCfg(compilation, Method("SelectBoth"), new CancellationToken(true)); }
catch (OperationCanceledException) { newCancelled = true; }
Require(oldCancelled && newCancelled, "Both paths must propagate pre-cancellation.");

Console.WriteLine($"BIR-CFG legacy/shared multi-local join PASS: {paired.Count} exact source forms × 131072 exhaustive bool×sbyte×sbyte oracle vectors each ({oracleCases} total); five matching refusals + budget, cancellation, exact 2-merge CFG topology and validator acceptance; source SHA-256 {sourceSha256}; refusal codes {string.Join(',', matchedCodes.Order(StringComparer.Ordinal))}.");
