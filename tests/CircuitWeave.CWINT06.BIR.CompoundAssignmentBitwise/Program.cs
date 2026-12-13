using System.Buffers.Binary;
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

const string Source = "namespace Fixture;\n" +
    "public readonly struct MaskWord { public int Value { get; } public MaskWord(int value) => Value = value; public static MaskWord operator &(MaskWord left, MaskWord right) => new(left.Value & right.Value); public static MaskWord operator |(MaskWord left, MaskWord right) => new(left.Value | right.Value); public static MaskWord operator ^(MaskWord left, MaskWord right) => new(left.Value ^ right.Value); }\n" +
    "public static class Exact {\n" +
    "  public static int SignedAndCompound(int value, int rhs) { int result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static int SignedAndSimple(int value, int rhs) { int result = value; unchecked { result = result & rhs; } return result; }\n" +
    "  public static int SignedOrCompound(int value, int rhs) { int result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static int SignedOrSimple(int value, int rhs) { int result = value; unchecked { result = result | rhs; } return result; }\n" +
    "  public static int SignedXorCompound(int value, int rhs) { int result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static int SignedXorSimple(int value, int rhs) { int result = value; unchecked { result = result ^ rhs; } return result; }\n" +
    "  public static uint UnsignedAndCompound(uint value, uint rhs) { uint result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static uint UnsignedAndSimple(uint value, uint rhs) { uint result = value; unchecked { result = result & rhs; } return result; }\n" +
    "  public static uint UnsignedOrCompound(uint value, uint rhs) { uint result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static uint UnsignedOrSimple(uint value, uint rhs) { uint result = value; unchecked { result = result | rhs; } return result; }\n" +
    "  public static uint UnsignedXorCompound(uint value, uint rhs) { uint result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static uint UnsignedXorSimple(uint value, uint rhs) { uint result = value; unchecked { result = result ^ rhs; } return result; }\n" +
    "  public static long Signed64AndCompound(long value, long rhs) { long result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static long Signed64AndSimple(long value, long rhs) { long result = value; unchecked { result = result & rhs; } return result; }\n" +
    "  public static long Signed64OrCompound(long value, long rhs) { long result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static long Signed64OrSimple(long value, long rhs) { long result = value; unchecked { result = result | rhs; } return result; }\n" +
    "  public static long Signed64XorCompound(long value, long rhs) { long result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static long Signed64XorSimple(long value, long rhs) { long result = value; unchecked { result = result ^ rhs; } return result; }\n" +
    "  public static ulong Unsigned64AndCompound(ulong value, ulong rhs) { ulong result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static ulong Unsigned64AndSimple(ulong value, ulong rhs) { ulong result = value; unchecked { result = result & rhs; } return result; }\n" +
    "  public static ulong Unsigned64OrCompound(ulong value, ulong rhs) { ulong result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static ulong Unsigned64OrSimple(ulong value, ulong rhs) { ulong result = value; unchecked { result = result | rhs; } return result; }\n" +
    "  public static ulong Unsigned64XorCompound(ulong value, ulong rhs) { ulong result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static ulong Unsigned64XorSimple(ulong value, ulong rhs) { ulong result = value; unchecked { result = result ^ rhs; } return result; }\n" +
    "  public static int CheckedAndCompound(int value, int rhs) { int result = value; checked { result &= rhs; } return result; }\n" +
    "  public static int CheckedAndSimple(int value, int rhs) { int result = value; checked { result = result & rhs; } return result; }\n" +
    "  public static bool BoolAndCompound(bool value, bool rhs) { bool result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static bool BoolOrCompound(bool value, bool rhs) { bool result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static bool BoolXorCompound(bool value, bool rhs) { bool result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static byte ByteAndCompound(byte value, byte rhs) { byte result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static byte ByteOrCompound(byte value, byte rhs) { byte result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static byte ByteXorCompound(byte value, byte rhs) { byte result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static sbyte SByteAndCompound(sbyte value, sbyte rhs) { sbyte result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static sbyte SByteOrCompound(sbyte value, sbyte rhs) { sbyte result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static sbyte SByteXorCompound(sbyte value, sbyte rhs) { sbyte result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static short ShortAndCompound(short value, short rhs) { short result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static short ShortOrCompound(short value, short rhs) { short result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static short ShortXorCompound(short value, short rhs) { short result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static ushort UShortAndCompound(ushort value, ushort rhs) { ushort result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static ushort UShortOrCompound(ushort value, ushort rhs) { ushort result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static ushort UShortXorCompound(ushort value, ushort rhs) { ushort result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static char CharAndCompound(char value, char rhs) { char result = value; unchecked { result &= rhs; } return result; }\n" +
    "  public static char CharOrCompound(char value, char rhs) { char result = value; unchecked { result |= rhs; } return result; }\n" +
    "  public static char CharXorCompound(char value, char rhs) { char result = value; unchecked { result ^= rhs; } return result; }\n" +
    "  public static int MultiplyCompound(int value, int rhs) { int result = value; unchecked { result *= rhs; } return result; }\n" +
    "  public static int MultiplySimple(int value, int rhs) { int result = value; unchecked { result = result * rhs; } return result; }\n" +
    "  public static int OverloadedAnd(int value, int rhs) { MaskWord result = new(value); result &= new MaskWord(rhs); return result.Value; }\n" +
    "  public static int OverloadedOr(int value, int rhs) { MaskWord result = new(value); result |= new MaskWord(rhs); return result.Value; }\n" +
    "  public static int OverloadedXor(int value, int rhs) { MaskWord result = new(value); result ^= new MaskWord(rhs); return result.Value; }\n" +
    "  public static int BranchAnd(bool chooseCompound, int value, int rhs) { int result; if (chooseCompound) { result = value; result &= rhs; } else { result = value; } return result; }\n" +
    "  public static int BranchOr(bool chooseCompound, int value, int rhs) { int result; if (chooseCompound) { result = value; result |= rhs; } else { result = value; } return result; }\n" +
    "  public static int BranchXor(bool chooseCompound, int value, int rhs) { int result; if (chooseCompound) { result = value; result ^= rhs; } else { result = value; } return result; }\n" +
    "  public static int RefAliasCompound(int value, int rhs) { int result = value; ref int alias = ref result; unchecked { alias &= rhs; } return result; }\n" +
    "}\n";

string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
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

CSharpCompilation compilation = CSharpCompilation.Create("CompoundAssignmentBitwiseFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "compound-assignment-bitwise.cs")],
    referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
Diagnostic[] errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# fixture must compile: " + string.Join(" | ", errors.Select(error => error.ToString())));

using var image = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
Require(emit.Success, "Independent compiled-C# runtime oracle must emit.");
Assembly oracleAssembly = Assembly.Load(image.ToArray());
INamedTypeSymbol exactType = compilation.GetTypeByMetadataName("Fixture.Exact")!;

static BigInteger Mask(BigInteger value, int width) => value & ((BigInteger.One << width) - BigInteger.One);

IMethodSymbol FindMethod(string name, SpecialType returnType, SpecialType parameterType)
{
    IMethodSymbol symbol = exactType.GetMembers(name).OfType<IMethodSymbol>().Single(candidate =>
        candidate.IsStatic && !candidate.IsGenericMethod && candidate.ReturnType.SpecialType == returnType &&
        candidate.Parameters.Length == 2 && candidate.Parameters.All(parameter => parameter.Type.SpecialType == parameterType));
    Require(symbol.DeclaringSyntaxReferences.Length == 1, $"{name} must have one exact declaration.");
    return symbol;
}

MethodInfo FindOracle(string name, Type parameterType) => oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod(name, BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [parameterType, parameterType], modifiers: null)!;

static object[] BuildVectors<T>(T[] boundaries, int seed, Func<byte[], T> read)
{
    var vectors = new List<object[]>();
    foreach (T left in boundaries)
        foreach (T right in boundaries)
            vectors.Add([left!, right!]);
    var random = new Random(seed);
    for (int i = 0; i < 256; i++)
    {
        byte[] leftBytes = new byte[8];
        byte[] rightBytes = new byte[8];
        random.NextBytes(leftBytes);
        random.NextBytes(rightBytes);
        vectors.Add([read(leftBytes)!, read(rightBytes)!]);
    }
    return vectors.ToArray();
}

object FlipLowBit(object value) => value switch
{
    int n => unchecked(n ^ 1),
    uint n => n ^ 1U,
    long n => unchecked(n ^ 1L),
    ulong n => n ^ 1UL,
    _ => throw new InvalidOperationException("Unsupported mutation input type.")
};

BigInteger Evaluate(BehavioralScalarControlFlowFunction function, object left, object right,
    BehavioralOpcode? substitution = null, bool flipLeftBit = false)
{
    Require(function.BlockArguments.Count == 0 && function.Blocks.All(block =>
        block.Terminator.Kind is BehavioralTerminatorKind.Branch or BehavioralTerminatorKind.Return),
        "The focused evaluator accepts straight-line CFGs only.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    object[] inputs = [flipLeftBit ? FlipLowBit(left) : left, right];
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
    {
        BigInteger Operand(int ordinal) => values[instruction.Operands[ordinal]];
        BehavioralOpcode opcode = instruction.Opcode == BehavioralOpcode.BitwiseAnd && substitution == BehavioralOpcode.BitwiseOr
            ? BehavioralOpcode.BitwiseOr
            : instruction.Opcode == BehavioralOpcode.BitwiseOr && substitution == BehavioralOpcode.BitwiseXor
                ? BehavioralOpcode.BitwiseXor
                : instruction.Opcode == BehavioralOpcode.BitwiseXor && substitution == BehavioralOpcode.BitwiseAnd
                    ? BehavioralOpcode.BitwiseAnd : instruction.Opcode;
        BigInteger result = opcode switch
        {
            BehavioralOpcode.Argument => inputs[instruction.ArgumentOrdinal!.Value] switch
            {
                int n => Mask(new BigInteger(n), instruction.Type.Width),
                uint n => Mask(new BigInteger(n), instruction.Type.Width),
                long n => Mask(new BigInteger(n), instruction.Type.Width),
                ulong n => Mask(new BigInteger(n), instruction.Type.Width),
                _ => throw new InvalidOperationException("Unsupported focused evaluator input type.")
            },
            BehavioralOpcode.BitwiseAnd => Operand(0) & Operand(1),
            BehavioralOpcode.BitwiseOr => Operand(0) | Operand(1),
            BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
            BehavioralOpcode.Multiply => Operand(0) * Operand(1),
            BehavioralOpcode.Copy => Operand(0),
            _ => throw new InvalidOperationException($"Unsupported focused evaluator opcode {instruction.Opcode}.")
        };
        values.Add(instruction.Result, Mask(result, instruction.Type.Width));
    }
    return values[function.Blocks.Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return)
        .Terminator.ReturnValue!];
}

BigInteger EvaluateBranch(BehavioralScalarControlFlowFunction function, object[] inputs,
    BehavioralOpcode? substitution = null, bool flipValueBit = false)
{
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    string blockId = function.EntryBlock;
    string? predecessor = null;
    for (int hops = 0; hops < 64; hops++)
    {
        BehavioralBasicBlock block = function.Blocks.Single(candidate => candidate.Id == blockId);
        foreach (BehavioralBlockArgument argument in function.BlockArguments.Where(argument => argument.BlockId == blockId))
        {
            if (predecessor is null || !argument.IncomingByPredecessor.TryGetValue(predecessor, out string? incoming))
                throw new InvalidOperationException($"Branch block argument {argument.Id} has no input from {predecessor ?? "<entry>"}.");
            values[argument.Id] = values[incoming];
        }
        foreach (BehavioralInstruction instruction in block.Instructions)
        {
            BigInteger Operand(int ordinal) => values[instruction.Operands[ordinal]];
            BehavioralOpcode opcode = substitution is not null ? instruction.Opcode switch
            {
                BehavioralOpcode.BitwiseAnd => substitution == BehavioralOpcode.BitwiseOr
                    ? BehavioralOpcode.BitwiseOr : instruction.Opcode,
                BehavioralOpcode.BitwiseOr => substitution == BehavioralOpcode.BitwiseXor
                    ? BehavioralOpcode.BitwiseXor : instruction.Opcode,
                BehavioralOpcode.BitwiseXor => substitution == BehavioralOpcode.BitwiseAnd
                    ? BehavioralOpcode.BitwiseAnd : instruction.Opcode,
                _ => instruction.Opcode
            } : instruction.Opcode;
            object input = instruction.ArgumentOrdinal is int argumentOrdinal ? inputs[argumentOrdinal] : 0;
            if (flipValueBit && instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 1)
                input = FlipLowBit(input);
            BigInteger result = opcode switch
            {
                BehavioralOpcode.Argument => input switch
                {
                    bool flag => flag ? BigInteger.One : BigInteger.Zero,
                    int number => Mask(new BigInteger(number), instruction.Type.Width),
                    _ => throw new InvalidOperationException($"Unsupported branch evaluator input type {input.GetType()}.")
                },
                BehavioralOpcode.Constant => instruction.ConstantBits!.Value,
                BehavioralOpcode.Copy => Operand(0),
                BehavioralOpcode.BitwiseAnd => Operand(0) & Operand(1),
                BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
                BehavioralOpcode.BitwiseOr => Operand(0) | Operand(1),
                _ => throw new InvalidOperationException($"Unsupported branch evaluator opcode {instruction.Opcode}.")
            };
            values[instruction.Result] = Mask(result, instruction.Type.Width);
        }

        BehavioralTerminator terminator = block.Terminator;
        if (terminator.Kind == BehavioralTerminatorKind.Return)
            return values[terminator.ReturnValue!];
        string nextBlock = terminator.Kind switch
        {
            BehavioralTerminatorKind.Branch => terminator.TrueTarget!,
            BehavioralTerminatorKind.ConditionalBranch => values[terminator.Condition!] != BigInteger.Zero
                ? terminator.TrueTarget! : terminator.FalseTarget!,
            _ => throw new InvalidOperationException($"Unsupported branch evaluator terminator {terminator.Kind}.")
        };
        predecessor = blockId;
        blockId = nextBlock;
    }
    throw new InvalidOperationException("Branch evaluator exceeded the bounded hop count.");
}

var builder = new RoslynBehavioralScalarControlFlowBuilder();
int[] signedBoundary = [0, -1, int.MinValue, int.MaxValue, unchecked((int)0xAAAAAAAA), 0x55555555, 1, -2];
uint[] unsignedBoundary = [0U, uint.MaxValue, 0x80000000U, 0xAAAAAAAAU, 0x55555555U, 1U, 2U, uint.MaxValue - 1];
long[] signed64Boundary = [0L, -1L, long.MinValue, long.MaxValue, unchecked((long)0xAAAAAAAAAAAAAAAAUL), 0x5555555555555555L, 1L, -2L];
ulong[] unsigned64Boundary = [0UL, ulong.MaxValue, 0x8000000000000000UL, 0xAAAAAAAAAAAAAAAAUL, 0x5555555555555555UL, 1UL, 2UL, ulong.MaxValue - 1];
var scalarProfiles = new (string Name, SpecialType SpecialType, Type RuntimeType, object[] Vectors)[]
{
    ("Signed", SpecialType.System_Int32, typeof(int), BuildVectors(signedBoundary, 81032, bytes => BinaryPrimitives.ReadInt32LittleEndian(bytes))),
    ("Unsigned", SpecialType.System_UInt32, typeof(uint), BuildVectors(unsignedBoundary, 81032, bytes => BinaryPrimitives.ReadUInt32LittleEndian(bytes))),
    ("Signed64", SpecialType.System_Int64, typeof(long), BuildVectors(signed64Boundary, 81064, bytes => BinaryPrimitives.ReadInt64LittleEndian(bytes))),
    ("Unsigned64", SpecialType.System_UInt64, typeof(ulong), BuildVectors(unsigned64Boundary, 81064, bytes => BinaryPrimitives.ReadUInt64LittleEndian(bytes)))
};
var operators = new (string Name, BinaryOperatorKind Kind, BehavioralOpcode Opcode, BehavioralOpcode Mutation)[]
{
    ("And", BinaryOperatorKind.And, BehavioralOpcode.BitwiseAnd, BehavioralOpcode.BitwiseOr),
    ("Or", BinaryOperatorKind.Or, BehavioralOpcode.BitwiseOr, BehavioralOpcode.BitwiseXor),
    ("Xor", BinaryOperatorKind.ExclusiveOr, BehavioralOpcode.BitwiseXor, BehavioralOpcode.BitwiseAnd)
};
int oracleComparisons = 0;
int commutativityChecks = 0;
int operatorMutationDivergences = 0;
int oneBitCorruptionDivergences = 0;
foreach (var scalar in scalarProfiles)
foreach (var op in operators)
{
    string compoundName = scalar.Name + op.Name + "Compound";
    string simpleName = scalar.Name + op.Name + "Simple";
    IMethodSymbol compoundSymbol = FindMethod(compoundName, scalar.SpecialType, scalar.SpecialType);
    IMethodSymbol simpleSymbol = FindMethod(simpleName, scalar.SpecialType, scalar.SpecialType);
    IMethodBodyOperation body = (IMethodBodyOperation)compilation.GetSemanticModel(
        compoundSymbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
            compoundSymbol.DeclaringSyntaxReferences.Single().GetSyntax())!;
    ICompoundAssignmentOperation operation = body.Descendants().OfType<ICompoundAssignmentOperation>().Single();
    Require(operation.OperatorKind == op.Kind && operation.OperatorMethod is null && !operation.IsChecked &&
            operation.InConversion.IsIdentity && operation.OutConversion.IsIdentity &&
            SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) &&
            SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type),
        $"{compoundName} must meet the exact built-in unchecked identity-conversion profile.");
    BehavioralControlFlowIrResult compound = builder.BuildPureAssignmentCfg(compilation, compoundSymbol);
    BehavioralControlFlowIrResult simple = builder.BuildPureAssignmentCfg(compilation, simpleSymbol);
    Require(compound.Accepted && simple.Accepted,
        $"Shared CFG must accept {compoundName} and equivalent {simpleName}: compound={compound.RefusalCode}/{compound.RefusalReason}; simple={simple.RefusalCode}/{simple.RefusalReason}.");
    Require(compound.Function!.Blocks.SelectMany(block => block.Instructions).Any(instruction => instruction.Opcode == op.Opcode),
        $"{compoundName} must lower to {op.Opcode}.");
    MethodInfo oracle = FindOracle(compoundName, scalar.RuntimeType);
    foreach (object[] vector in scalar.Vectors)
    {
        object left = vector[0];
        object right = vector[1];
        object runtimeResult = oracle.Invoke(null, [left, right])!;
        BigInteger expectedBits = runtimeResult switch
        {
            int n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            uint n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            long n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            ulong n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            _ => throw new InvalidOperationException("Unexpected C# oracle return type.")
        };
        BigInteger compoundBits = Evaluate(compound.Function, left, right);
        BigInteger simpleBits = Evaluate(simple.Function!, left, right);
        Require(compoundBits == expectedBits && simpleBits == expectedBits,
            $"{compoundName} oracle/equivalence mismatch for ({left}, {right}): compound={compoundBits}, simple={simpleBits}, oracle={expectedBits}.");
        object swappedOracle = oracle.Invoke(null, [right, left])!;
        BigInteger swappedExpected = swappedOracle switch
        {
            int n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            uint n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            long n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            ulong n => Mask(new BigInteger(n), compound.Function.ReturnType.Width),
            _ => throw new InvalidOperationException("Unexpected swapped C# oracle return type.")
        };
        Require(Evaluate(compound.Function, right, left) == compoundBits && swappedExpected == expectedBits,
            $"{compoundName} bitwise commutativity failed for ({left}, {right}).");
        commutativityChecks++;
        if (Evaluate(compound.Function, left, right, substitution: op.Mutation) != expectedBits)
            operatorMutationDivergences++;
        if (Evaluate(compound.Function, left, right, flipLeftBit: true) != expectedBits)
            oneBitCorruptionDivergences++;
        oracleComparisons += 2;
    }
}
Require(oracleComparisons == 7680 && commutativityChecks == 3840 &&
        operatorMutationDivergences > 0 && oneBitCorruptionDivergences > 0,
    $"Expected full boundary/seeded oracle, commutativity and semantic mutation coverage; oracle={oracleComparisons}, commutativity={commutativityChecks}, operatorMutation={operatorMutationDivergences}, bitCorruption={oneBitCorruptionDivergences}.");

IOperation FindCompoundOperation(string methodName)
{
    IMethodSymbol symbol = exactType.GetMembers(methodName).OfType<IMethodSymbol>().Single();
    return ((IMethodBodyOperation)compilation.GetSemanticModel(
        symbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
            symbol.DeclaringSyntaxReferences.Single().GetSyntax())!).Descendants()
        .OfType<ICompoundAssignmentOperation>().Single();
}

void RequireRefusal(string name, string methodName, SpecialType returnType, SpecialType parameterType,
    string? exactReason = null)
{
    IMethodSymbol symbol = FindMethod(methodName, returnType, parameterType);
    BehavioralControlFlowIrResult result = builder.BuildPureAssignmentCfg(compilation, symbol);
    Require(!result.Accepted && result.RefusalCode == "BIRCFG0001" &&
            (exactReason is null || result.RefusalReason == exactReason),
        $"{name} must be refused as BIRCFG0001: {result.RefusalCode}/{result.RefusalReason}.");
    Console.WriteLine($"refusal {name}: {result.RefusalCode}/{result.RefusalReason}");
}

IOperation checkedOperation = FindCompoundOperation("CheckedAndCompound");
Require(checkedOperation is ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsChecked: false } &&
        checkedOperation.Syntax.AncestorsAndSelf().Any(node =>
            node is CheckedStatementSyntax checkedStatement && checkedStatement.Keyword.IsKind(SyntaxKind.CheckedKeyword) ||
            node is CheckedExpressionSyntax checkedExpression && checkedExpression.Keyword.IsKind(SyntaxKind.CheckedKeyword)),
    $"Roslyn bitwise compound metadata/context must be pinned: IsChecked=false within checked syntax; observed {checkedOperation}.");
IMethodSymbol checkedCompoundSymbol = FindMethod("CheckedAndCompound", SpecialType.System_Int32, SpecialType.System_Int32);
IMethodSymbol checkedSimpleSymbol = FindMethod("CheckedAndSimple", SpecialType.System_Int32, SpecialType.System_Int32);
IMethodBodyOperation checkedSimpleBody = (IMethodBodyOperation)compilation.GetSemanticModel(
    checkedSimpleSymbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
        checkedSimpleSymbol.DeclaringSyntaxReferences.Single().GetSyntax())!;
Require(checkedSimpleBody.Descendants().OfType<IBinaryOperation>().Single() is
        { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsChecked: false },
    "Roslyn simple bitwise operator must also retain IsChecked=false within checked syntax.");
BehavioralControlFlowIrResult checkedCompound = builder.BuildPureAssignmentCfg(compilation, checkedCompoundSymbol);
BehavioralControlFlowIrResult checkedSimple = builder.BuildPureAssignmentCfg(compilation, checkedSimpleSymbol);
Require(checkedCompound.Accepted && checkedSimple.Accepted,
    $"Bitwise operations inside checked syntax must be accepted because their semantics are unchanged: compound={checkedCompound.RefusalCode}/{checkedCompound.RefusalReason}; simple={checkedSimple.RefusalCode}/{checkedSimple.RefusalReason}.");
MethodInfo checkedOracle = FindOracle("CheckedAndCompound", typeof(int));
int checkedContextComparisons = 0;
foreach (object[] vector in scalarProfiles.Single(scalar => scalar.Name == "Signed").Vectors)
{
    object left = vector[0];
    object right = vector[1];
    int expected = (int)checkedOracle.Invoke(null, [left, right])!;
    Require(Evaluate(checkedCompound.Function!, left, right) == Mask(new BigInteger(expected), 32) &&
            Evaluate(checkedSimple.Function!, left, right) == Mask(new BigInteger(expected), 32),
        $"Checked-context bitwise C# oracle mismatch for ({left}, {right}).");
    checkedContextComparisons += 2;
}

const string BooleanTypeReason = "Compound bitwise AND requires a non-boolean scalar type.";
foreach (string name in new[] { "BoolAndCompound", "BoolOrCompound", "BoolXorCompound" })
{
    ICompoundAssignmentOperation op = (ICompoundAssignmentOperation)FindCompoundOperation(name);
    Require(op.OperatorMethod is null && op.InConversion.IsIdentity && op.OutConversion.IsIdentity && op.Type?.SpecialType == SpecialType.System_Boolean,
        $"{name} must be a built-in boolean compound form; validator support remains excluded.");
    string expectedReason = name switch
    {
        "BoolAndCompound" => BooleanTypeReason,
        "BoolOrCompound" => "Compound bitwise OR requires a non-boolean scalar type.",
        _ => "Compound bitwise XOR requires a non-boolean scalar type."
    };
    RequireRefusal("boolean-unsupported-" + name, name, SpecialType.System_Boolean, SpecialType.System_Boolean, expectedReason);
}

foreach ((string Prefix, SpecialType Type) smallType in new[]
{
    ("Byte", SpecialType.System_Byte), ("SByte", SpecialType.System_SByte),
    ("Short", SpecialType.System_Int16), ("UShort", SpecialType.System_UInt16), ("Char", SpecialType.System_Char)
})
foreach (var op in operators)
{
    string name = smallType.Prefix + op.Name + "Compound";
    ICompoundAssignmentOperation compound = (ICompoundAssignmentOperation)FindCompoundOperation(name);
    Require(compound.OperatorKind == op.Kind && compound.OperatorMethod is null &&
            (!compound.InConversion.IsIdentity || !compound.OutConversion.IsIdentity),
        $"{name} must expose scalar promotion/narrowing and refuse the exact identity profile.");
    string typeText = op.Kind switch
    {
        BinaryOperatorKind.And => "AND",
        BinaryOperatorKind.Or => "OR",
        _ => "XOR"
    };
    RequireRefusal("promotion-narrowing-" + name, name, smallType.Type, smallType.Type,
        $"Compound bitwise {typeText} requires an exact local scalar type and identity input/output conversions.");
}

IMethodSymbol multiplySymbol = FindMethod("MultiplyCompound", SpecialType.System_Int32, SpecialType.System_Int32);
IMethodSymbol multiplySimpleSymbol = FindMethod("MultiplySimple", SpecialType.System_Int32, SpecialType.System_Int32);
Require(FindCompoundOperation("MultiplyCompound") is ICompoundAssignmentOperation
        { OperatorKind: BinaryOperatorKind.Multiply, OperatorMethod: null, IsChecked: false,
          InConversion.IsIdentity: true, OutConversion.IsIdentity: true },
    "Multiply must expose the exact built-in unchecked compound profile.");
BehavioralControlFlowIrResult multiplyCompound = builder.BuildPureAssignmentCfg(compilation, multiplySymbol);
BehavioralControlFlowIrResult multiplySimple = builder.BuildPureAssignmentCfg(compilation, multiplySimpleSymbol);
Require(multiplyCompound.Accepted && multiplySimple.Accepted &&
        multiplyCompound.Function!.Blocks.SelectMany(block => block.Instructions)
            .Any(instruction => instruction.Opcode == BehavioralOpcode.Multiply),
    $"Shared CFG must lower built-in int `*=` to Multiply: compound={multiplyCompound.RefusalCode}/{multiplyCompound.RefusalReason}; simple={multiplySimple.RefusalCode}/{multiplySimple.RefusalReason}.");
MethodInfo multiplyOracle = FindOracle("MultiplyCompound", typeof(int));
MethodInfo multiplySimpleOracle = FindOracle("MultiplySimple", typeof(int));
object[][] multiplyVectors =
[
    [int.MaxValue, 2], [int.MinValue, -1], [unchecked((int)0xAAAAAAAA), unchecked((int)0x55555555)],
    [-13, 7], [0, int.MinValue], [unchecked((int)0x12345678), unchecked((int)0x76543210)]
];
int multiplyOracleComparisons = 0;
foreach (object[] vector in multiplyVectors)
{
    object left = vector[0];
    object right = vector[1];
    BigInteger expected = Mask(new BigInteger((int)multiplyOracle.Invoke(null, [left, right])!), 32);
    BigInteger simpleExpected = Mask(new BigInteger((int)multiplySimpleOracle.Invoke(null, [left, right])!), 32);
    Require(Evaluate(multiplyCompound.Function!, left, right) == expected &&
            Evaluate(multiplySimple.Function!, left, right) == simpleExpected && simpleExpected == expected,
        $"Compound Multiply cross-slice oracle mismatch for ({left}, {right}).");
    multiplyOracleComparisons += 2;
}
Console.WriteLine($"cross-slice compound Multiply PASS: oracleComparisons={multiplyOracleComparisons}; accepted opcode=Multiply; DiagnosticOnly/NotAdmitted.");
foreach ((string Name, BinaryOperatorKind Kind) overloaded in new[]
{
    ("OverloadedAnd", BinaryOperatorKind.And), ("OverloadedOr", BinaryOperatorKind.Or), ("OverloadedXor", BinaryOperatorKind.ExclusiveOr)
})
{
    Require(FindCompoundOperation(overloaded.Name) is ICompoundAssignmentOperation op &&
            op.OperatorKind == overloaded.Kind && op.OperatorMethod is not null,
        $"{overloaded.Name} must be recognized as user-defined.");
    IMethodSymbol symbol = exactType.GetMembers(overloaded.Name).OfType<IMethodSymbol>().Single();
    BehavioralControlFlowIrResult result = builder.BuildPureAssignmentCfg(compilation, symbol);
    Require(!result.Accepted && result.RefusalCode == "BIRCFG0001",
        $"{overloaded.Name} must refuse outside the supported scalar profile: {result.RefusalCode}/{result.RefusalReason}.");
    Console.WriteLine($"refusal {overloaded.Name}: {result.RefusalCode}/{result.RefusalReason}");
}

const string LegacyBranchRefusal = "Each arm operation must be an exact-type pure scalar local assignment.";
foreach ((string Name, BehavioralOpcode Opcode, BehavioralOpcode Mutation) branchProfile in new[]
{
    ("BranchAnd", BehavioralOpcode.BitwiseAnd, BehavioralOpcode.BitwiseOr),
    ("BranchOr", BehavioralOpcode.BitwiseOr, BehavioralOpcode.BitwiseXor),
    ("BranchXor", BehavioralOpcode.BitwiseXor, BehavioralOpcode.BitwiseAnd)
})
{
    IMethodSymbol branchSymbol = exactType.GetMembers(branchProfile.Name).OfType<IMethodSymbol>().Single();
    Require(FindCompoundOperation(branchProfile.Name) is ICompoundAssignmentOperation compoundOperation &&
            (compoundOperation.OperatorKind switch
            {
                BinaryOperatorKind.And => branchProfile.Opcode == BehavioralOpcode.BitwiseAnd,
                BinaryOperatorKind.Or => branchProfile.Opcode == BehavioralOpcode.BitwiseOr,
                BinaryOperatorKind.ExclusiveOr => branchProfile.Opcode == BehavioralOpcode.BitwiseXor,
                _ => false
            }) && compoundOperation.OperatorMethod is null && !compoundOperation.IsChecked &&
            compoundOperation.InConversion.IsIdentity && compoundOperation.OutConversion.IsIdentity,
        $"{branchProfile.Name} must be a built-in unchecked exact-type compound operation.");
    BehavioralControlFlowIrResult legacy = builder.Build(compilation, branchSymbol);
    Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == LegacyBranchRefusal,
        $"Legacy Build must preserve its exact refusal for {branchProfile.Name}: {legacy.RefusalCode}/{legacy.RefusalReason}.");
    BehavioralControlFlowIrResult sharedBranch = builder.BuildPureAssignmentCfg(compilation, branchSymbol);
    Require(sharedBranch.Accepted, $"Shared CFG must validate {branchProfile.Name}: {sharedBranch.RefusalCode}/{sharedBranch.RefusalReason}.");
    Require(sharedBranch.Function!.Blocks.SelectMany(block => block.Instructions)
            .Any(instruction => instruction.Opcode == branchProfile.Opcode),
        $"Shared {branchProfile.Name} CFG must contain {branchProfile.Opcode}.");
    MethodInfo branchOracle = oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
        .GetMethod(branchProfile.Name, BindingFlags.Public | BindingFlags.Static, binder: null,
            types: [typeof(bool), typeof(int), typeof(int)], modifiers: null)!;
    int branchOracleComparisons = 0;
    int branchMutationDivergences = 0;
    int branchInputMutationDivergences = 0;
    foreach (bool chooseCompound in new[] { false, true })
    foreach (int left in signedBoundary)
    foreach (int right in signedBoundary)
    {
        object[] inputs = [chooseCompound, left, right];
        BigInteger expected = Mask(new BigInteger((int)branchOracle.Invoke(null, inputs)!), 32);
        BigInteger actual = EvaluateBranch(sharedBranch.Function!, inputs);
        Require(actual == expected,
            $"Shared {branchProfile.Name} CFG must match compiled C# for ({chooseCompound}, {left}, {right}): {actual} != {expected}.");
        if (EvaluateBranch(sharedBranch.Function!, inputs, substitution: branchProfile.Mutation) != expected)
            branchMutationDivergences++;
        if (EvaluateBranch(sharedBranch.Function!, inputs, flipValueBit: true) != expected)
            branchInputMutationDivergences++;
        branchOracleComparisons++;
    }
    Require(branchOracleComparisons == signedBoundary.Length * signedBoundary.Length * 2 &&
            branchMutationDivergences > 0 && branchInputMutationDivergences > 0,
        $"Expected {branchProfile.Name} oracle and semantic mutations; oracle={branchOracleComparisons}, operatorMutation={branchMutationDivergences}, inputMutation={branchInputMutationDivergences}.");
    Console.WriteLine($"{branchProfile.Name} shared-CFG oracle PASS: comparisons={branchOracleComparisons}; operatorMutationDivergences={branchMutationDivergences}; inputMutationDivergences={branchInputMutationDivergences}; legacy={legacy.RefusalCode}/{legacy.RefusalReason}; DiagnosticOnly/NotAdmitted.");
}

IOperation refAliasCompound = FindCompoundOperation("RefAliasCompound");
Require(refAliasCompound is ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.And, Target: ILocalReferenceOperation { Local.RefKind: RefKind.Ref } },
    "Roslyn must identify the bitwise target as a ref-local alias.");
MethodInfo refAliasOracle = FindOracle("RefAliasCompound", typeof(int));
int refAliasResult = (int)refAliasOracle.Invoke(null, [0xA5, 0x0F])!;
Require(refAliasResult == 0x05 && refAliasResult != 0xA5,
    $"Compiled C# must demonstrate the ref alias updates the original local, got {refAliasResult}.");
IMethodSymbol refAliasSymbol = FindMethod("RefAliasCompound", SpecialType.System_Int32, SpecialType.System_Int32);
const string RefLocalRefusal = "By-reference local declarations and assignment targets are unsupported.";
BehavioralControlFlowIrResult refAliasRefusal = builder.BuildPureAssignmentCfg(compilation, refAliasSymbol);
Require(!refAliasRefusal.Accepted && refAliasRefusal.RefusalCode == "BIRCFG0001" && refAliasRefusal.RefusalReason == RefLocalRefusal,
    $"Shared CFG must refuse ref-local aliases explicitly: {refAliasRefusal.RefusalCode}/{refAliasRefusal.RefusalReason}.");

Console.WriteLine($"BIR compound bitwise acceptance PASS: sourceSha256={sourceSha256}; oracleComparisons={oracleComparisons}; checkedContextOracleComparisons={checkedContextComparisons}; commutativityChecks={commutativityChecks}; operatorMutationDivergences={operatorMutationDivergences}; oneBitCorruptionDivergences={oneBitCorruptionDivergences}; explicitCheckedSyntaxRoslynIsChecked={((ICompoundAssignmentOperation)checkedOperation).IsChecked} and accepted with unchanged bitwise semantics; bool/promotion/overload/multiply/ref-local refusal matrix PASS; DiagnosticOnly/NotAdmitted.");
