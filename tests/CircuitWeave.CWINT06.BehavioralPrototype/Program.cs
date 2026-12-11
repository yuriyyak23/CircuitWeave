using System.Reflection;
using System.Runtime.Loader;
using System.Numerics;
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

static CSharpCompilation Compile(string source)
{
    string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    return CSharpCompilation.Create("BehavioralFixture", [CSharpSyntaxTree.ParseText(source, path: "fixture.cs")],
        paths.Select(path => MetadataReference.CreateFromFile(path)),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
}

static IMethodSymbol Method(CSharpCompilation compilation, string name) =>
    compilation.GetTypeByMetadataName("Fixture.Exact")!.GetMembers(name).OfType<IMethodSymbol>().Single();

static IMethodSymbol ExactMethod(CSharpCompilation compilation, string name, SpecialType returnType, params SpecialType[] parameterTypes) =>
    compilation.GetTypeByMetadataName("Fixture.Exact")!.GetMembers(name).OfType<IMethodSymbol>()
        .Single(method => method.ReturnType.SpecialType == returnType &&
            method.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(parameterTypes));

static MemoryStream Emit(CSharpCompilation compilation)
{
    var image = new MemoryStream();
    Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# oracle compilation must emit successfully.");
    image.Position = 0;
    return image;
}

static MethodInfo LoadOracle(CSharpCompilation compilation, string name, SpecialType returnType, params SpecialType[] parameterTypes)
{
    using var image = new MemoryStream();
    Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# source oracle must emit: " + string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    Assembly assembly = Assembly.Load(image.ToArray());
    IMethodSymbol symbol = ExactMethod(compilation, name, returnType, parameterTypes);
    Type runtimeType = assembly.GetType("Fixture.Exact", throwOnError: true)!;
    Type RuntimeType(SpecialType type) => type switch
    {
        SpecialType.System_Boolean => typeof(bool),
        SpecialType.System_Byte => typeof(byte),
        SpecialType.System_UInt16 => typeof(ushort),
        SpecialType.System_Int32 => typeof(int),
        SpecialType.System_Int64 => typeof(long),
        _ => throw new InvalidOperationException($"Unsupported runtime oracle signature type {type}.")
    };
    MethodInfo method = runtimeType.GetMethod(name, BindingFlags.Public | BindingFlags.Static,
        binder: null, types: parameterTypes.Select(RuntimeType).ToArray(), modifiers: null)!;
    Require(method.ReturnType == RuntimeType(symbol.ReturnType.SpecialType), "Loaded oracle must match the exact Roslyn return type.");
    return method;
}

static BigInteger Masked(BigInteger value, int width) => value & ((BigInteger.One << width) - BigInteger.One);

static string SourceSha256(string source) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

static BigInteger EvaluateConversion(BehavioralScalarFunction function, object input)
{
    BehavioralInstruction argument = function.Instructions.Single(i => i.Opcode == BehavioralOpcode.Argument);
    BehavioralInstruction conversion = function.Instructions.Single(i => i.Opcode == BehavioralOpcode.Convert);
    Require(conversion.Operands.Single() == argument.Result, "Conversion must consume the exact argument value.");
    BigInteger value = input switch
    {
        sbyte n => n, byte n => n, short n => n, ushort n => n, char n => n,
        int n => n, uint n => n, long n => n, ulong n => n,
        _ => throw new InvalidOperationException("Unsupported test oracle input type.")
    };
    BehavioralScalarType sourceType = function.Parameters[argument.ArgumentOrdinal!.Value];
    BigInteger sourceBits = Masked(value, sourceType.Width);
    BigInteger result = conversion.ConversionKind switch
    {
        BehavioralConversionKind.SignExtend when sourceType.IsSigned &&
            (sourceBits & (BigInteger.One << (sourceType.Width - 1))) != 0 =>
                sourceBits - (BigInteger.One << sourceType.Width),
        BehavioralConversionKind.SignExtend or BehavioralConversionKind.ZeroExtend or
            BehavioralConversionKind.Truncate or BehavioralConversionKind.Reinterpret => sourceBits,
        _ => throw new InvalidOperationException("Unsupported BIR conversion kind.")
    };
    return Masked(result, function.ReturnType.Width);
}

static BigInteger RuntimeBits(object value, int width)
{
    BigInteger number = value switch
    {
        bool n => n ? BigInteger.One : BigInteger.Zero,
        sbyte n => n, byte n => n, short n => n, ushort n => n, char n => n,
        int n => n, uint n => n, long n => n, ulong n => n,
        _ => throw new InvalidOperationException("Unsupported C# oracle result type.")
    };
    return Masked(number, width);
}

static BigInteger SignedBits(BigInteger bits, BehavioralScalarType type)
{
    bits = Masked(bits, type.Width);
    return type.IsSigned && (bits & (BigInteger.One << (type.Width - 1))) != 0
        ? bits - (BigInteger.One << type.Width) : bits;
}

static BigInteger Evaluate(BehavioralScalarFunction function, params object[] inputs)
{
    Require(inputs.Length == function.Parameters.Count, "Evaluator input count must match the captured signature.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Instructions)
    {
        BigInteger Operand(int ordinal) => values[instruction.Operands[ordinal]];
        BigInteger result = instruction.Opcode switch
        {
            BehavioralOpcode.Argument => RuntimeBits(inputs[instruction.ArgumentOrdinal!.Value], instruction.Type.Width),
            BehavioralOpcode.Constant => instruction.ConstantBits!.Value,
            BehavioralOpcode.Copy => Operand(0),
            BehavioralOpcode.Convert => instruction.ConversionKind switch
            {
                BehavioralConversionKind.SignExtend => SignedBits(Operand(0),
                    function.Instructions.Single(value => value.Result == instruction.Operands[0]).Type),
                BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.Truncate or
                    BehavioralConversionKind.Reinterpret => Operand(0),
                _ => throw new InvalidOperationException("Unknown BIR conversion kind.")
            },
            BehavioralOpcode.Add => Operand(0) + Operand(1),
            BehavioralOpcode.Subtract => Operand(0) - Operand(1),
            BehavioralOpcode.Multiply => Operand(0) * Operand(1),
            BehavioralOpcode.ShiftLeft => Operand(0) << (int)(Operand(1) & (instruction.Type.Width - 1)),
            BehavioralOpcode.BitwiseAnd => Operand(0) & Operand(1),
            BehavioralOpcode.BitwiseOr => Operand(0) | Operand(1),
            BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
            BehavioralOpcode.Equal => Operand(0) == Operand(1) ? BigInteger.One : BigInteger.Zero,
            BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? BigInteger.One : BigInteger.Zero,
            BehavioralOpcode.LessThan => Compare(0, 1, (left, right) => left < right),
            BehavioralOpcode.LessThanOrEqual => Compare(0, 1, (left, right) => left <= right),
            BehavioralOpcode.GreaterThan => Compare(0, 1, (left, right) => left > right),
            BehavioralOpcode.GreaterThanOrEqual => Compare(0, 1, (left, right) => left >= right),
            BehavioralOpcode.UnaryPlus => Operand(0),
            BehavioralOpcode.Negate => -Operand(0),
            BehavioralOpcode.OnesComplement => ~Operand(0),
            BehavioralOpcode.LogicalNot => Operand(0).IsZero ? BigInteger.One : BigInteger.Zero,
            BehavioralOpcode.Select => Operand(0).IsZero ? Operand(2) : Operand(1),
            _ => throw new InvalidOperationException($"Unsupported test evaluator opcode {instruction.Opcode}.")
        };
        values.Add(instruction.Result, Masked(result, instruction.Type.Width));

        BigInteger Compare(int leftIndex, int rightIndex, Func<BigInteger, BigInteger, bool> predicate)
        {
            BehavioralScalarType operandType = function.Instructions.Single(value => value.Result == instruction.Operands[leftIndex]).Type;
            BigInteger left = operandType.IsSigned ? SignedBits(Operand(leftIndex), operandType) : Operand(leftIndex);
            BigInteger right = operandType.IsSigned ? SignedBits(Operand(rightIndex), operandType) : Operand(rightIndex);
            return predicate(left, right) ? BigInteger.One : BigInteger.Zero;
        }
    }
    return values[function.ReturnValue];
}

const string Good = """
    namespace Fixture;
    public static class Exact
    {
        public static uint Add(uint left, uint right) => left + right;
        public static bool Less(uint left, uint right) => left < right;
        public static uint Reverse(uint a, uint b) => b - a;
        public static uint UnusedFirst(uint unused, uint used) => used;
        public static uint UnusedLast(uint used, uint unused) => used;
    }
    """;
const string Branch = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft) return left;
            else return right;
        }
    }
    """;
const string BranchJoin = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = unchecked((byte)(left + 1));
            else result = right;
            return result;
        }
    }
    """;
const string BranchJoinReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (!chooseLeft) result = right;
            else result = unchecked((byte)(left + 1));
            return result;
        }
    }
    """;
const string BranchUnsupported = """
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
const string Conditional = """
    namespace Fixture;
    public static class Exact
    {
        public static uint Select(bool chooseLeft, uint left, uint right) => chooseLeft ? left : right;
        public static uint Nested(bool choose, uint a, uint b, uint c) => choose ? a + b : c;
    }
    """;
const string ConditionalWithUnselectedEffects = """
    namespace Fixture;
    public static class Exact
    {
        private static uint Call(uint value) => value;
        public static uint CallInUnselectedArm(uint safe) => false ? Call(safe) : safe;
        public static uint FaultInUnselectedArm(uint safe) => false ? 1u / 0u : safe;
    }
    """;
const string Checked = """
    namespace Fixture;
    public static class Exact
    {
        public static uint Add(uint left, uint right) => checked(left + right);
    }
    """;
const string Overloaded = """
    namespace Fixture;
    public readonly struct Scalar
    {
        public static Scalar operator +(Scalar left, Scalar right) => left;
    }
    public static class Exact { public static Scalar Add(Scalar left, Scalar right) => left + right; }
    """;
const string IntegralConversions = """
    namespace Fixture;
    public static class Exact
    {
        public static byte LowByte(ushort value) => (byte)value;
        public static byte LowSignedByte(int value) => unchecked((byte)value);
        public static uint ZeroExtend(byte value) => (uint)value;
        public static uint CharZeroExtend(char value) => (uint)value;
        public static int SignExtend(sbyte value) => (int)value;
        public static ushort SignedToUnsigned(sbyte value) => (ushort)value;
        public static long UnsignedToSignedWider(uint value) => (long)value;
        public static uint Reinterpret(int value) => unchecked((uint)value);
        public static byte CheckedNarrow(int value) => checked((byte)value);
    }
    """;
const string ShapeExpression = """
    namespace Fixture;
    public static class Exact
    {
        public static int ShapeOne(int left, int right) => (left <= right) ? unchecked(-(left + right)) : (~right);
    }
    """;
const string ShapeParenthesizedLocals = """
    namespace Fixture;
    public static class Exact
    {
        public static int Pick(int first, int second)
        {
            int sum = unchecked(first + second);
            int negated = -sum;
            int inverted = ~second;
            return ((first <= second) ? (negated) : (inverted));
        }
    }
    """;
const string ShapeReassignmentAndOverload = """
    namespace Fixture;
    public static class Exact
    {
        public static int Select(int lhs, int rhs)
        {
            int result = ~rhs;
            result = lhs <= rhs ? unchecked(-(lhs + rhs)) : result;
            return result;
        }
        public static long Select(long lhs, long rhs) => lhs <= rhs ? -(lhs + rhs) : ~rhs;
    }
    """;
const string GetValueSource = """
    namespace Fixture;
    public static class Exact
    {
        private static byte _state;
        private static byte Touch(byte value) { _state = value; return value; }
        public static ushort GetValue(byte hi, byte lo) => unchecked((ushort)((hi << 8) | lo));
        public static ushort GetValue(ushort hi, byte lo) => unchecked((ushort)((hi << 8) | lo));
        public static ushort GetValueRenamed(byte upper, byte lower) => (ushort)((upper << 8) | lower);
        public static ushort GetValueCall(byte hi, byte lo) => (ushort)((Touch(hi) << 8) | lo);
        public static ushort GetValueChecked(byte hi, byte lo) => checked((ushort)((hi << 8) | lo));
        public static int ShiftLeftMask(int value, int count) => value << count;
        public static long ShiftLeftMask(long value, int count) => value << count;
    }
    """;
const string GetValueWrongSignatureSource = """
    namespace Fixture;
    public static class Exact
    {
        public static ushort GetValue(ushort hi, byte lo) => unchecked((ushort)((hi << 8) | lo));
    }
    """;

var builder = new RoslynBehavioralScalarBuilder();
var addCompilation = Compile(Good);
Require(!addCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "Positive fixture must compile.");
var add = builder.Build(addCompilation, Method(addCompilation, "Add"));
Require(add.Accepted && add.Function is { BlockCount: 1, GraphNodeCount: 3 } graph &&
    graph.Parameters.Count == 2 && graph.ReturnType is { Width: 32, IsSigned: false } &&
    graph.Instructions.All(i => !string.IsNullOrEmpty(i.Origin.Path)), $"Pure uint addition must form typed BIR: {add.RefusalCode} {add.RefusalReason}.");
var less = builder.Build(addCompilation, Method(addCompilation, "Less"));
Require(less.Accepted && less.Function!.ReturnType is { IsBoolean: true, Width: 1 }, "Boolean comparison must have i1 result.");
foreach (string name in new[] { "Reverse", "UnusedFirst", "UnusedLast" })
{
    var mapped = builder.Build(addCompilation, Method(addCompilation, name));
    Require(mapped.Accepted && mapped.Function!.Instructions.Where(i => i.Opcode == BehavioralOpcode.Argument)
        .All(i => i.ArgumentOrdinal is >= 0 and < 2), $"Argument identity must retain signature ordinal for {name}.");
    if (name == "Reverse")
        Require(mapped.Function!.Instructions.Single(i => i.Opcode == BehavioralOpcode.Subtract).Operands.Select(id =>
            mapped.Function.Instructions.Single(n => n.Result == id).ArgumentOrdinal).SequenceEqual(new int?[] { 1, 0 }),
            "Reverse argument use order must remain distinct from signature order.");
}

var branchCompilation = Compile(Branch);
var branchSymbol = ExactMethod(branchCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(Branch) == "235db3bcb350586a0de076b64a381568bd0a73c3025db984a9765179e706c063" &&
    branchSymbol.Name == "Choose" && branchSymbol.ContainingType.ToDisplayString() == "Fixture.Exact" &&
    branchSymbol.ReturnType.SpecialType == SpecialType.System_Byte &&
    branchSymbol.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(new[]
        { SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte }),
    $"The statement-if fixture source and exact owned symbol must remain pinned: {SourceSha256(Branch)} / {branchSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.");
var branchRefusal = builder.Build(branchCompilation, branchSymbol);
Require(!branchRefusal.Accepted && branchRefusal.RefusalCode == "BIR0005",
    "Roslyn statement-if lowering remains refused: no CFG adapter is claimed.");
var branchJoinCompilation = Compile(BranchJoin);
var branchJoinSymbol = ExactMethod(branchJoinCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(BranchJoin) == "27eb70e83dc516b53931110ad50767b149cdb4541ab7adaf960641f43f331dbc",
    $"The Roslyn CFG assignment-join fixture bytes must remain pinned: {SourceSha256(BranchJoin)}.");
var branchJoinDeclaration = branchJoinSymbol.DeclaringSyntaxReferences.Single().GetSyntax();
var branchJoinBody = (IMethodBodyOperation)branchJoinCompilation.GetSemanticModel(branchJoinDeclaration.SyntaxTree)
    .GetOperation(branchJoinDeclaration)!;
var roslynCfg = ControlFlowGraph.Create(branchJoinBody);
foreach (BasicBlock block in roslynCfg.Blocks)
    Console.WriteLine($"ROSLYN-CFG {block.Ordinal} {block.Kind} ops=[{string.Join(",", block.Operations.Select(operation => operation.Kind))}] branch={block.BranchValue?.Kind} condition={block.ConditionKind} fall={block.FallThroughSuccessor?.Destination?.Ordinal}:{block.FallThroughSuccessor?.Semantics} cond={block.ConditionalSuccessor?.Destination?.Ordinal}:{block.ConditionalSuccessor?.Semantics}");
var sourceCfgResult = new RoslynBehavioralScalarControlFlowBuilder().Build(branchJoinCompilation, branchJoinSymbol);
Require(sourceCfgResult.Accepted, $"The exact Roslyn CFG assignment-join profile must lower: {sourceCfgResult.RefusalCode} {sourceCfgResult.RefusalReason}.");
Require(sourceCfgResult.Function!.ExactSymbol == branchJoinSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) &&
    sourceCfgResult.Function.SemanticTextSha256 == SourceSha256(BranchJoin),
    "Source-lowered CFG must retain the exact owned symbol and semantic-text digest for its pinned source tree.");
var reorderedCompilation = Compile(BranchJoinReordered);
var reorderedSymbol = ExactMethod(reorderedCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(BranchJoinReordered) == "3fddae3fe7fafba1ca66ca70cc9d4c0b190fe3ee9e52973f31bee730fd38e961",
    $"The reordered equivalent CFG source bytes must remain pinned: {SourceSha256(BranchJoinReordered)}.");
var reorderedCfgResult = new RoslynBehavioralScalarControlFlowBuilder().Build(reorderedCompilation, reorderedSymbol);
Require(reorderedCfgResult.Accepted, $"Equivalent reordered Roslyn CFG must use the same lowering entry point: {reorderedCfgResult.RefusalCode} {reorderedCfgResult.RefusalReason}.");
var unsupportedBranchCompilation = Compile(BranchUnsupported);
Require(SourceSha256(BranchUnsupported) == "d915c876ddfd1f4d5dad700ae0da0079b3387fde8a4d923ec3aae46282eda3e9",
    $"CFG negative source-shape bytes must remain pinned: {SourceSha256(BranchUnsupported)}.");
foreach (string unsupportedName in new[] { "CallInArm", "FaultInArm", "ShortCircuit" })
{
    var unsupportedSymbol = ExactMethod(unsupportedBranchCompilation, unsupportedName, SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
    var unsupportedResult = new RoslynBehavioralScalarControlFlowBuilder().Build(unsupportedBranchCompilation, unsupportedSymbol);
    Require(!unsupportedResult.Accepted && unsupportedResult.RefusalCode == "BIRCFG0001",
        $"CFG effects, partial operations, and short-circuit topology must refuse explicitly: {unsupportedName}.");
}
Require(!new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2).Build(branchJoinCompilation, branchJoinSymbol).Accepted,
    "CFG instruction budgets must fail closed.");
bool cfgCancelled = false;
try { _ = new RoslynBehavioralScalarControlFlowBuilder().Build(branchJoinCompilation, branchJoinSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { cfgCancelled = true; }
Require(cfgCancelled, "Pre-cancelled CFG lowering must stop promptly.");
var branchOracleAssembly = new AssemblyLoadContext("BIR-branch-oracle", isCollectible: true).LoadFromStream(Emit(branchCompilation));
MethodInfo branchOracle = branchOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var branchJoinOracleAssembly = new AssemblyLoadContext("BIR-branch-join-oracle", isCollectible: true).LoadFromStream(Emit(branchJoinCompilation));
MethodInfo branchJoinOracle = branchJoinOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var reorderedOracleAssembly = new AssemblyLoadContext("BIR-reordered-branch-join-oracle", isCollectible: true).LoadFromStream(Emit(reorderedCompilation));
MethodInfo reorderedOracle = reorderedOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var cfg = sourceCfgResult.Function!;
var cfgValidator = new BehavioralScalarIrValidator();
Require(cfgValidator.Validate(cfg, out string? cfgError), $"Source-lowered single-join CFG model must validate: {cfgError}");
BehavioralScalarType boolType = new("bool", 1, false, true), byteType = new("byte", 8, false, false);
BehavioralInstruction inputChoose = new("c", BehavioralOpcode.Argument, [], boolType, null, new("fixture.cs", 0, 1), 0);
BehavioralInstruction inputLeft = new("l", BehavioralOpcode.Argument, [], byteType, null, new("fixture.cs", 0, 1), 1);
BehavioralInstruction inputRight = new("r", BehavioralOpcode.Argument, [], byteType, null, new("fixture.cs", 0, 1), 2);
var mutationCfg = new BehavioralScalarControlFlowFunction(
    branchSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), SourceSha256(Branch), "entry",
    [boolType, byteType, byteType],
    [new("entry", [inputChoose, inputLeft, inputRight], new(BehavioralTerminatorKind.ConditionalBranch, "c", "true", "false", null)),
     new("true", [], new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
     new("false", [], new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
     new("join", [], new(BehavioralTerminatorKind.Return, null, null, null, "m"))],
    [new("m", "join", byteType, new Dictionary<string, string> { ["true"] = "l", ["false"] = "r" })], byteType);
Require(cfgValidator.Validate(mutationCfg, out string? mutationCfgError), $"Manual CFG mutation fixture must validate: {mutationCfgError}");
byte EvaluateCfg(BehavioralScalarControlFlowFunction function, bool chooseLeft, byte left, byte right)
{
    BehavioralBasicBlock entry = function.Blocks.Single(block => block.Id == function.EntryBlock);
    BehavioralScalarType[] parameterTypes = branchJoinSymbol.Parameters
        .Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray();
    BehavioralScalarFunction conditionFunction = new("Fixture.Exact.Choose(bool,byte,byte)", "fixture", parameterTypes,
        new("bool", 1, false, true), entry.Instructions, entry.Terminator.Condition!, 1, entry.Instructions.Count);
    bool condition = !Evaluate(conditionFunction, chooseLeft, left, right).IsZero;
    string selectedBlock = condition ? entry.Terminator.TrueTarget! : entry.Terminator.FalseTarget!;
    BehavioralBasicBlock selected = function.Blocks.Single(block => block.Id == selectedBlock);
    BehavioralTerminator returnTerminator = function.Blocks.Single(block => block.Id == "join").Terminator;
    BehavioralBlockArgument merge = function.BlockArguments.Single(argument => argument.Id == returnTerminator.ReturnValue);
    string returnValue = merge.IncomingByPredecessor[selectedBlock];
    BehavioralScalarFunction path = new("Fixture.Exact.Choose(bool,byte,byte)", "fixture", parameterTypes, function.ReturnType,
        [.. entry.Instructions, .. selected.Instructions], returnValue, 2,
        entry.Instructions.Count + selected.Instructions.Count);
    return (byte)Evaluate(path, chooseLeft, left, right);
}
int cfgOracleCases = 0;
for (int choose = 0; choose <= 1; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    byte expected = (byte)branchJoinOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte modeled = EvaluateCfg(cfg, choose != 0, (byte)left, (byte)right);
    byte reorderedExpected = (byte)reorderedOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte reorderedModeled = EvaluateCfg(reorderedCfgResult.Function!, choose != 0, (byte)left, (byte)right);
    Require(modeled == expected && reorderedExpected == expected && reorderedModeled == reorderedExpected,
        "Both equivalent source CFGs must agree with independent C# oracles for all bool × byte × byte inputs.");
    cfgOracleCases++;
}
Require(cfgOracleCases == 131_072, $"The CFG oracle matrix must cover every bool × byte × byte input; found {cfgOracleCases}.");
var swappedMerge = mutationCfg with { BlockArguments = [mutationCfg.BlockArguments[0] with
    { IncomingByPredecessor = new Dictionary<string, string> { ["true"] = "r", ["false"] = "l" } }] };
Require(cfgValidator.Validate(swappedMerge, out _) &&
    EvaluateCfg(swappedMerge, true, 7, 9) != (byte)branchOracle.Invoke(null, [true, (byte)7, (byte)9])!,
    "Branch-value swap must be observable against the compiled C# oracle.");
Require(!cfgValidator.Validate(cfg with { Blocks = [cfg.Blocks[0] with
        { Terminator = cfg.Blocks[0].Terminator with { TrueTarget = "false" } }, .. cfg.Blocks.Skip(1)] }, out _),
    "CFG edge mutation must refuse.");
Require(!cfgValidator.Validate(cfg with { BlockArguments = [cfg.BlockArguments[0] with
        { IncomingByPredecessor = new Dictionary<string, string> { ["true"] = "l" } }] }, out _),
    "Missing predecessor merge edge must refuse.");
Require(!cfgValidator.Validate(cfg with { BlockArguments = [cfg.BlockArguments[0] with
        { Type = new("ushort", 16, false, false) }] }, out _), "Merge type mutation must refuse.");
Require(!cfgValidator.Validate(cfg with { ExactSymbol = "" }, out _), "CFG must reject a missing exact symbol identity.");
Require(!cfgValidator.Validate(cfg with { SemanticTextSha256 = new string('g', 64) }, out _), "CFG must reject a malformed semantic-text digest.");
var mergeIdentityCollision = cfg with
{
    Blocks = cfg.Blocks.Select(block => block.Id == "join"
        ? block with { Terminator = block.Terminator with { ReturnValue = cfg.Blocks[0].Instructions[1].Result } } : block).ToArray(),
    BlockArguments = [cfg.BlockArguments[0] with { Id = cfg.Blocks[0].Instructions[1].Result }]
};
Require(!cfgValidator.Validate(mergeIdentityCollision, out _), "A merge identity must not collide with an existing SSA value.");
var extraBranchPayload = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "true"
    ? block with { Terminator = block.Terminator with { Condition = "c" } } : block).ToArray() };
Require(!cfgValidator.Validate(extraBranchPayload, out _), "Branch terminators must reject unrelated condition payloads.");
var negativeArgumentOrdinal = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0] with { ArgumentOrdinal = -1 }, .. block.Instructions.Skip(1)] } : block).ToArray() };
Require(!cfgValidator.Validate(negativeArgumentOrdinal, out _), "CFG arguments must reject negative signature ordinals.");
var outOfRangeArgumentOrdinal = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0] with { ArgumentOrdinal = 3 }, .. block.Instructions.Skip(1)] } : block).ToArray() };
Require(!cfgValidator.Validate(outOfRangeArgumentOrdinal, out _), "CFG arguments must reject ordinals outside the function signature.");
var duplicateArgumentOrdinal = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0], block.Instructions[1] with { ArgumentOrdinal = 0 }, .. block.Instructions.Skip(2)] } : block).ToArray() };
Require(!cfgValidator.Validate(duplicateArgumentOrdinal, out _), "CFG arguments must reject duplicate signature ordinals.");
var argumentTypeMismatch = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0] with { Type = byteType }, .. block.Instructions.Skip(1)] } : block).ToArray() };
Require(!cfgValidator.Validate(argumentTypeMismatch, out _), "CFG argument types must match their declared signature slots.");
var nonEntryArgument = cfg with { Blocks = cfg.Blocks.Select(block => block.Id switch
{
    "entry" => block with { Instructions = block.Instructions.Take(block.Instructions.Count - 1).ToArray() },
    "true" => block with { Instructions = [cfg.Blocks[0].Instructions[cfg.Blocks[0].Instructions.Count - 1], .. block.Instructions] },
    _ => block
}).ToArray() };
Require(!cfgValidator.Validate(nonEntryArgument, out _), "CFG arguments must be defined in the entry block.");
Console.WriteLine($"BIR-CFG source-lowering PASS: 2 equivalent CFG source shapes × {cfgOracleCases} bool × byte × byte inputs each; identity/digest/edge/predecessor/type/metadata/signature mutations, effect/fault/short-circuit refusals, budget and cancellation checked.");
Console.WriteLine($"BIR-CFG-SOURCE-SHA256 assignment-join {SourceSha256(BranchJoin)} reordered-join {SourceSha256(BranchJoinReordered)} refusal-corpus {SourceSha256(BranchUnsupported)}");
var conditionalCompilation = Compile(Conditional);
var select = builder.Build(conditionalCompilation, Method(conditionalCompilation, "Select"));
Require(select.Accepted && select.Function!.Instructions.Single(i => i.Opcode == BehavioralOpcode.Select) is
    { Operands.Count: 3, Type.Width: 32 } selectInstruction &&
    select.Function.Instructions.Single(i => i.Result == selectInstruction.Operands[0]).Type is { IsBoolean: true, Width: 1 },
    "Boolean conditional expression must lower to a typed select.");
var nested = builder.Build(conditionalCompilation, Method(conditionalCompilation, "Nested"));
Require(nested.Accepted && nested.Function!.Instructions.Any(i => i.Opcode == BehavioralOpcode.Add) &&
    nested.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.Select),
    "Nested expression branches must be fully represented before select.");
var effectfulConditionalCompilation = Compile(ConditionalWithUnselectedEffects);
Require(!builder.Build(effectfulConditionalCompilation, Method(effectfulConditionalCompilation, "CallInUnselectedArm")).Accepted,
    "A call must refuse the conditional even when its branch is unselected.");
Require(!builder.Build(effectfulConditionalCompilation, Method(effectfulConditionalCompilation, "FaultInUnselectedArm")).Accepted,
    "Potential division-by-zero must refuse the conditional even when its branch is unselected.");
bool cancelled = false;
try { _ = builder.Build(addCompilation, Method(addCompilation, "Less"), new CancellationToken(true)); }
catch (OperationCanceledException) { cancelled = true; }
Require(cancelled, "Pre-cancelled work must stop promptly.");
var checkedCompilation = Compile(Checked);
Require(!builder.Build(checkedCompilation, Method(checkedCompilation, "Add")).Accepted, "Checked arithmetic must refuse.");
var overloadedCompilation = Compile(Overloaded);
Require(!builder.Build(overloadedCompilation, Method(overloadedCompilation, "Add")).Accepted, "Non-scalar overloaded method must refuse.");
Require(!new RoslynBehavioralScalarBuilder(maxInstructions: 2).Build(addCompilation, Method(addCompilation, "Add")).Accepted,
    "Instruction budget must be enforced.");

var conversionCompilation = Compile(IntegralConversions);
Require(!conversionCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
    "Integral conversion oracle fixture must compile.");
var conversionCases = new (string Name, object[] Inputs, Func<object, object> Oracle, BehavioralConversionKind Kind)[]
{
    ("LowByte", new object[] { (ushort)0, (ushort)255, (ushort)256, ushort.MaxValue }, x => unchecked((byte)(ushort)x), BehavioralConversionKind.Truncate),
    ("LowSignedByte", new object[] { int.MinValue, -1, 0, 255, 256, int.MaxValue }, x => unchecked((byte)(int)x), BehavioralConversionKind.Truncate),
    ("ZeroExtend", new object[] { (byte)0, (byte)127, byte.MaxValue }, x => (uint)(byte)x, BehavioralConversionKind.ZeroExtend),
    ("CharZeroExtend", new object[] { char.MinValue, (char)0x7fff, (char)0x8000, char.MaxValue }, x => (uint)(char)x, BehavioralConversionKind.ZeroExtend),
    ("SignExtend", new object[] { sbyte.MinValue, (sbyte)-1, (sbyte)0, sbyte.MaxValue }, x => (int)(sbyte)x, BehavioralConversionKind.SignExtend),
    ("SignedToUnsigned", new object[] { sbyte.MinValue, (sbyte)-1, (sbyte)0, sbyte.MaxValue }, x => unchecked((ushort)(sbyte)x), BehavioralConversionKind.SignExtend),
    ("UnsignedToSignedWider", new object[] { 0u, 0x7fffffffu, 0x80000000u, uint.MaxValue }, x => (long)(uint)x, BehavioralConversionKind.ZeroExtend),
    ("Reinterpret", new object[] { int.MinValue, -1, 0, int.MaxValue }, x => unchecked((uint)(int)x), BehavioralConversionKind.Reinterpret)
};
foreach (var testCase in conversionCases)
{
    var result = builder.Build(conversionCompilation, Method(conversionCompilation, testCase.Name));
    Require(result.Accepted, $"Built-in conversion {testCase.Name} must form BIR: {result.RefusalCode} {result.RefusalReason}.");
    BehavioralScalarFunction function = result.Function!;
    BehavioralInstruction conversion = function.Instructions.Single(i => i.Opcode == BehavioralOpcode.Convert);
    Require(conversion.ConversionKind == testCase.Kind, $"{testCase.Name} must encode {testCase.Kind}.");
    foreach (object input in testCase.Inputs)
        Require(EvaluateConversion(function, input) == RuntimeBits(testCase.Oracle(input), function.ReturnType.Width),
            $"{testCase.Name} must match the independent C# oracle at input {input}.");
    var mutatedInstructions = function.Instructions.Select(i => i.Opcode == BehavioralOpcode.Convert
        ? i with { ConversionKind = i.ConversionKind == BehavioralConversionKind.SignExtend
            ? BehavioralConversionKind.ZeroExtend : BehavioralConversionKind.SignExtend }
        : i).ToArray();
    Require(!new BehavioralScalarIrValidator().Validate(mutatedInstructions, function.ReturnType,
        function.ReturnValue, out _), $"A conversion-kind mutation must refuse for {testCase.Name}.");
}
Require(!builder.Build(conversionCompilation, Method(conversionCompilation, "CheckedNarrow")).Accepted,
    "Checked narrowing conversions must remain outside the experiment profile.");

var sourceShapeSources = new (string Name, string Source, string Sha256)[]
{
    ("ShapeOne", ShapeExpression, "00c0bf137c59b7ff3d22836d83d19fccabcad44e9b8c4b49af92f3f9fd4226d1"),
    ("Pick", ShapeParenthesizedLocals, "1dd96080e6e1b9547c92a3ce2962bd99266552c20adbdcd9eb22f92676efbc60"),
    ("Select", ShapeReassignmentAndOverload, "87e4390b1ede58dc30881c95a6dc0d381826aaec72ade6907919d87e7714ee2f")
};
foreach ((string name, string source, string sha256) in sourceShapeSources)
{
    string actualSha256 = SourceSha256(source);
    Require(StringComparer.Ordinal.Equals(actualSha256, sha256),
        $"Exact source-shape bytes changed for {name}: expected {sha256}, got {actualSha256}.");
    Console.WriteLine($"SOURCE-SHAPE-SHA256 {name} {actualSha256}");
}

var sourceShapes = sourceShapeSources.Select(shape => (shape.Name, Compilation: Compile(shape.Source))).ToArray();
var shapeResults = new List<(string Name, BehavioralScalarFunction Function, MethodInfo Oracle)>();
foreach ((string name, CSharpCompilation compilation) in sourceShapes)
{
    Require(!compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
        $"Equivalent source shape {name} must compile.");
    IMethodSymbol symbol = ExactMethod(compilation, name, SpecialType.System_Int32,
        SpecialType.System_Int32, SpecialType.System_Int32);
    Require(symbol.Parameters.Select(parameter => parameter.Type.SpecialType)
        .SequenceEqual(new[] { SpecialType.System_Int32, SpecialType.System_Int32 }),
        $"Owned overload for {name} must use the exact int32 signature.");
    BehavioralIrResult result = builder.Build(compilation, symbol);
    Require(result.Accepted && result.Function is { BlockCount: 1, ReturnType: { Width: 32, IsSigned: true } },
        $"Equivalent source shape {name} must produce bounded signed scalar BIR: {result.RefusalCode} {result.RefusalReason}.");
    Require(result.Function!.ExactSymbol == symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
        $"The BIR owner identity for renamed/overloaded shape {name} must match the exact Roslyn symbol.");
    shapeResults.Add((name, result.Function!, LoadOracle(compilation, name,
        SpecialType.System_Int32, SpecialType.System_Int32, SpecialType.System_Int32)));
}

var inputPairs = new HashSet<(int Left, int Right)>();
int[] signedBoundaries = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue];
foreach (int left in signedBoundaries)
foreach (int right in signedBoundaries)
    inputPairs.Add((left, right));
var random = new Random(0x4B17);
for (int i = 0; i < 2048; i++)
    inputPairs.Add(((int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1)));

foreach ((string name, BehavioralScalarFunction function, MethodInfo oracle) in shapeResults)
foreach ((int left, int right) in inputPairs)
{
    object expected = oracle.Invoke(null, [left, right])!;
    BigInteger actual = Evaluate(function, left, right);
    object canonicalExpected = shapeResults[0].Oracle.Invoke(null, [left, right])!;
    Require(RuntimeBits(expected, function.ReturnType.Width) == RuntimeBits(canonicalExpected, function.ReturnType.Width),
        $"Equivalent C# source shapes must agree for {name}({left}, {right}).");
    Require(actual == RuntimeBits(expected, function.ReturnType.Width),
        $"The independent bit-vector evaluator must agree with exact C# oracle for {name}({left}, {right}).");
}
Require(inputPairs.Count >= 2100, "The source-shape equivalence corpus must include boundary and seeded inputs.");

var mutationTarget = shapeResults[0].Function;
var addMutation = mutationTarget.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.Add
    ? instruction with { Opcode = BehavioralOpcode.Subtract } : instruction).ToArray();
Require(addMutation.Select((instruction, index) => instruction != mutationTarget.Instructions[index]).Any(changed => changed) &&
    new BehavioralScalarIrValidator().Validate(addMutation, mutationTarget.ReturnType, mutationTarget.ReturnValue, out _) &&
    Evaluate(mutationTarget with { Instructions = addMutation }, 2, 3) != Evaluate(mutationTarget, 2, 3),
    "A type-valid addition-to-subtraction semantic mutation must be exposed by the oracle evaluator.");
var armMutation = mutationTarget.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.Select
    ? instruction with { Operands = [instruction.Operands[0], instruction.Operands[2], instruction.Operands[1]] }
    : instruction).ToArray();
Require(new BehavioralScalarIrValidator().Validate(armMutation, mutationTarget.ReturnType, mutationTarget.ReturnValue, out _) &&
    Evaluate(mutationTarget with { Instructions = armMutation }, 0, 7) != Evaluate(mutationTarget, 0, 7),
    "A type-valid conditional arm swap must be exposed by the oracle evaluator.");
var comparisonMutation = mutationTarget.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.LessThanOrEqual
    ? instruction with { Operands = instruction.Operands.Reverse().ToArray() } : instruction).ToArray();
Require(new BehavioralScalarIrValidator().Validate(comparisonMutation, mutationTarget.ReturnType, mutationTarget.ReturnValue, out _) &&
    Evaluate(mutationTarget with { Instructions = comparisonMutation }, 0, 7) != Evaluate(mutationTarget, 0, 7),
    "A type-valid comparison operand swap must be exposed by the oracle evaluator.");

var forged = new BehavioralInstruction("v0", BehavioralOpcode.Argument, [], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 0, 1), 0);
Require(!new BehavioralScalarIrValidator().Validate([forged], new("global::System.UInt64", 64, false, false), "v0", out _),
    "Validator must reject result/return width mismatch.");
var forgedDescriptor = new BehavioralInstruction("v0", BehavioralOpcode.Argument, [], new("global::System.UInt32", 8, false, false), null, new("fixture.cs", 0, 1), 0);
Require(!new BehavioralScalarIrValidator().Validate([forgedDescriptor], new("global::System.UInt32", 8, false, false), "v0", out _),
    "Validator must reject a CLR type descriptor with a forged bit width.");
var selfCycle = new BehavioralInstruction("v1", BehavioralOpcode.UnaryPlus, ["v1"], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 0, 1));
Require(!new BehavioralScalarIrValidator().Validate([forged, selfCycle], new("global::System.UInt32", 32, false, false), "v1", out _),
    "Validator must reject self-referential instructions.");
var forwardReference = new BehavioralInstruction("v0", BehavioralOpcode.Copy, ["v1"], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 0, 1));
var laterArgument = new BehavioralInstruction("v1", BehavioralOpcode.Argument, [], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 1, 1), 0);
Require(!new BehavioralScalarIrValidator().Validate([forwardReference, laterArgument], new("uint", 32, false, false), "v0", out _),
    "Validator must reject forward references.");

var getValueCompilation = Compile(GetValueSource);
string getValueSourceSha256 = SourceSha256(GetValueSource);
Console.WriteLine($"GETVALUE-SOURCE-SHA256 {getValueSourceSha256}");
Require(getValueSourceSha256 == "dfdfbf57fecc48fa56ac6f3a4fa65b1332301e3910888db9c681c2878c335070",
    $"Pinned GetValue semantic source fixture bytes changed: {getValueSourceSha256}.");
Require(!getValueCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
    "GetValue source-shape fixture must compile: " + string.Join(" | ", getValueCompilation.GetDiagnostics()
        .Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString())));
IMethodSymbol getValueSymbol = ExactMethod(getValueCompilation, "GetValue", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
IMethodSymbol wrongGetValueOverload = ExactMethod(getValueCompilation, "GetValue", SpecialType.System_UInt16,
    SpecialType.System_UInt16, SpecialType.System_Byte);
Require(!SymbolEqualityComparer.Default.Equals(getValueSymbol, wrongGetValueOverload) &&
    getValueSymbol.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(
        new[] { SpecialType.System_Byte, SpecialType.System_Byte }),
    "Exact binder must select GetValue(byte, byte), not its ushort overload.");
var getValueResult = builder.Build(getValueCompilation, getValueSymbol);
IMethodSymbol getValueRenamedSymbol = ExactMethod(getValueCompilation, "GetValueRenamed", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
var getValueRenamedResult = builder.Build(getValueCompilation, getValueRenamedSymbol);
Require(getValueResult.Accepted && getValueRenamedResult.Accepted &&
    getValueResult.Function is { ReturnType: { ClrType: "ushort", Width: 16, IsSigned: false } } &&
    getValueRenamedResult.Function is not null &&
    getValueResult.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.ShiftLeft) &&
    getValueResult.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.BitwiseOr) &&
    getValueResult.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.Convert),
    $"Both byte-pair source shapes must lower through generic typed shift/OR/conversion BIR: {getValueResult.RefusalCode} {getValueResult.RefusalReason}; {getValueRenamedResult.RefusalCode} {getValueRenamedResult.RefusalReason}.");
BehavioralScalarFunction getValueFunction = getValueResult.Function!;
BehavioralScalarFunction getValueRenamedFunction = getValueRenamedResult.Function!;
Require(
    getValueFunction.ExactSymbol != getValueRenamedFunction.ExactSymbol &&
    getValueFunction.ReturnType.IsSigned == false && getValueFunction.ReturnType.Width == 16,
    "The two exact source forms must retain distinct symbols with the same unsigned 16-bit return type.");
MethodInfo getValueOracle = LoadOracle(getValueCompilation, "GetValue", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
MethodInfo getValueRenamedOracle = LoadOracle(getValueCompilation, "GetValueRenamed", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
int getValuePairs = 0;
for (int hi = byte.MinValue; hi <= byte.MaxValue; hi++)
for (int lo = byte.MinValue; lo <= byte.MaxValue; lo++)
{
    byte upper = (byte)hi, lower = (byte)lo;
    BigInteger expected = RuntimeBits(getValueOracle.Invoke(null, [upper, lower])!, 16);
    BigInteger renamedExpected = RuntimeBits(getValueRenamedOracle.Invoke(null, [upper, lower])!, 16);
    BigInteger actual = Evaluate(getValueFunction, upper, lower);
    BigInteger renamedActual = Evaluate(getValueRenamedFunction, upper, lower);
    Require(expected == renamedExpected && actual == expected && renamedActual == renamedExpected,
        $"GetValue BIR/source-shape oracle mismatch for ({hi}, {lo}).");
    getValuePairs++;
}
Require(getValuePairs == 65_536, "GetValue must exhaust the full byte-pair input domain.");
foreach ((SpecialType type, object[] values) in new (SpecialType Type, object[] Values)[]
{
    (SpecialType.System_Int32, [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue]),
    (SpecialType.System_Int64, [long.MinValue, long.MinValue + 1, -2L, -1L, 0L, 1L, 2L, long.MaxValue - 1, long.MaxValue])
})
{
    IMethodSymbol shiftSymbol = ExactMethod(getValueCompilation, "ShiftLeftMask", type,
        type, SpecialType.System_Int32);
    BehavioralIrResult shiftResult = builder.Build(getValueCompilation, shiftSymbol);
    Require(shiftResult.Accepted && shiftResult.Function is not null,
        $"C# shift-mask fixture must lower for {type}: {shiftResult.RefusalCode} {shiftResult.RefusalReason}.");
    MethodInfo shiftOracle = LoadOracle(getValueCompilation, "ShiftLeftMask", type, type, SpecialType.System_Int32);
    int[] counts = [-65, -64, -63, -33, -32, -31, -1, 0, 1, 31, 32, 33, 63, 64, 65];
    foreach (object value in values)
    foreach (int count in counts)
    {
        BigInteger expected = RuntimeBits(shiftOracle.Invoke(null, [value, count])!, shiftResult.Function!.ReturnType.Width);
        BigInteger actual = Evaluate(shiftResult.Function, value, count);
        Require(actual == expected, $"C# masked left shift mismatch for {type} value {value} count {count}.");
    }
}
var getValueValidator = new BehavioralScalarIrValidator();
var invalidShiftSignature = new[]
{
    new BehavioralInstruction("left", BehavioralOpcode.Argument, [], new("int", 32, true, false), null,
        new("fixture.cs", 0, 1), 0),
    new BehavioralInstruction("count", BehavioralOpcode.Argument, [], new("uint", 32, false, false), null,
        new("fixture.cs", 1, 1), 1),
    new BehavioralInstruction("shift", BehavioralOpcode.ShiftLeft, ["left", "count"], new("int", 32, true, false), null,
        new("fixture.cs", 0, 2))
};
Require(!getValueValidator.Validate(invalidShiftSignature,
    new("int", 32, true, false), "shift", out _),
    "A uint shift-count signature outside the int32-count profile must refuse.");
var badShiftCount = getValueFunction.Instructions.Select(i => i.Opcode == BehavioralOpcode.Constant && i.ConstantBits == 8
    ? i with { ConstantBits = 7 } : i).ToArray();
Require(badShiftCount.Where((i, index) => i != getValueFunction.Instructions[index]).Any() &&
    getValueValidator.Validate(badShiftCount, getValueFunction.ReturnType, getValueFunction.ReturnValue, out _) &&
    Evaluate(getValueFunction with { Instructions = badShiftCount }, (byte)1, (byte)0) !=
        Evaluate(getValueFunction, (byte)1, (byte)0),
    "A type-valid shift-count mutation must change the observable result.");
var swappedOperands = getValueFunction.Instructions.Select(i => i.Opcode == BehavioralOpcode.Argument
    ? i with { ArgumentOrdinal = i.ArgumentOrdinal == 0 ? 1 : 0 } : i).ToArray();
Require(getValueValidator.Validate(swappedOperands, getValueFunction.ReturnType, getValueFunction.ReturnValue, out _) &&
    Evaluate(getValueFunction with { Instructions = swappedOperands }, (byte)1, (byte)2) !=
        Evaluate(getValueFunction, (byte)1, (byte)2),
    "A type-valid hi/lo argument swap must change the observable result.");
Require(!builder.Build(getValueCompilation, Method(getValueCompilation, "GetValueCall")).Accepted,
    "A call with a state-mutating helper must refuse.");
Require(!builder.Build(getValueCompilation, Method(getValueCompilation, "GetValueChecked")).Accepted,
    "A checked narrowing conversion must refuse.");
var wrongSignatureCompilation = Compile(GetValueWrongSignatureSource);
IMethodSymbol[] wrongSignatureCandidates = wrongSignatureCompilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("GetValue").OfType<IMethodSymbol>().Where(m =>
        m.ReturnType.SpecialType == SpecialType.System_UInt16 &&
        m.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(
            new[] { SpecialType.System_Byte, SpecialType.System_Byte })).ToArray();
Require(wrongSignatureCandidates.Length == 0,
    "Exact binder must refuse a same-name method with the wrong byte-pair signature.");
Console.WriteLine($"BIR-GetValue PASS: {getValuePairs} byte pairs × 2 alpha-renamed source forms; shift-count/hi-lo mutations, wrong overload, checked/call refusals included; source SHA-256 {SourceSha256(GetValueSource)}.");
Console.WriteLine($"CWINT06 BehavioralPrototype PASS: pure scalar BIR + {shapeResults.Count} equivalent source shapes × {inputPairs.Count} signed pairs + {getValuePairs} GetValue byte pairs, mutations/refusals included; no production admission or HWIR wire change.");
