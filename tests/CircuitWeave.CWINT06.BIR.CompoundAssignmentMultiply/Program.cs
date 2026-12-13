using System.Buffers.Binary;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

const string Source = "namespace Fixture;\n" +
    "public readonly struct Product { public int Value { get; } public Product(int value) => Value = value; public static Product operator *(Product left, Product right) => new(left.Value * right.Value); }\n" +
    "public static class Exact {\n" +
    "  public static int SignedCompound(int lhs, int rhs) { int value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static int SignedSimple(int lhs, int rhs) { int value = lhs; unchecked { value = value * rhs; } return value; }\n" +
    "  public static uint UnsignedCompound(uint lhs, uint rhs) { uint value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static uint UnsignedSimple(uint lhs, uint rhs) { uint value = lhs; unchecked { value = value * rhs; } return value; }\n" +
    "  public static long Signed64Compound(long lhs, long rhs) { long value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static long Signed64Simple(long lhs, long rhs) { long value = lhs; unchecked { value = value * rhs; } return value; }\n" +
    "  public static ulong Unsigned64Compound(ulong lhs, ulong rhs) { ulong value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static ulong Unsigned64Simple(ulong lhs, ulong rhs) { ulong value = lhs; unchecked { value = value * rhs; } return value; }\n" +
    "  public static long ExplicitCastCompound(long lhs, int rhs) { long value = lhs; unchecked { value *= (long)rhs; } return value; }\n" +
    "  public static long ExplicitCastSimple(long lhs, int rhs) { long value = lhs; unchecked { value = value * (long)rhs; } return value; }\n" +
    "  public static int CheckedCompound(int lhs, int rhs) { int value = lhs; checked { value *= rhs; } return value; }\n" +
    "  public static byte ByteCompound(byte lhs, byte rhs) { byte value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static sbyte SByteCompound(sbyte lhs, sbyte rhs) { sbyte value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static short ShortCompound(short lhs, short rhs) { short value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static ushort UShortCompound(ushort lhs, ushort rhs) { ushort value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static char CharCompound(char lhs, char rhs) { char value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static long MixedWidthCompound(long lhs, int rhs) { long value = lhs; unchecked { value *= rhs; } return value; }\n" +
    "  public static int OverloadedCompound(int lhs, int rhs) { Product value = new(lhs); value *= new Product(rhs); return value.Value; }\n" +
    "  public static int RefAliasCompound(int lhs, int rhs) { int value = lhs; ref int alias = ref value; unchecked { alias *= rhs; } return value; }\n" +
    "  public static int BranchCompound(bool choose, int lhs, int rhs) { int value; if (choose) { value = lhs; value *= rhs; } else { value = lhs; } return value; }\n" +
    "  public static int BranchCheckedCompound(bool choose, int lhs, int rhs) { int value; if (choose) { value = lhs; checked { value *= rhs; } } else { value = lhs; } return value; }\n" +
    "}\n";

string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
Require(sourceSha256 == "afaf74e6f7750eec817c14930c1a2a2053a695546d77d487322bfee1b0e1e571",
    $"Exact compound-multiply C# fixture bytes must be pinned: {sourceSha256}.");
string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
var runtimeReferencePins = referencePaths.Order(StringComparer.Ordinal).Select(path => new
{
    path,
    bytes = new FileInfo(path).Length,
    sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))
}).ToArray();
File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "runtime-reference-pins.json"),
    JsonSerializer.Serialize(runtimeReferencePins, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

CSharpCompilation compilation = CSharpCompilation.Create("CompoundAssignmentMultiplyFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "compound-assignment-multiply.cs")],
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

IMethodSymbol FindMethod(string name, SpecialType returnType, params SpecialType[] parameterTypes)
{
    IMethodSymbol symbol = exactType.GetMembers(name).OfType<IMethodSymbol>().Single(candidate =>
        candidate.IsStatic && !candidate.IsGenericMethod && candidate.ReturnType.SpecialType == returnType &&
        candidate.Parameters.Length == parameterTypes.Length &&
        candidate.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(parameterTypes));
    Require(symbol.DeclaringSyntaxReferences.Length == 1, $"{name} must have one exact declaration.");
    return symbol;
}

MethodInfo FindOracle(string name, params Type[] parameterTypes) => oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod(name, BindingFlags.Public | BindingFlags.Static, binder: null, types: parameterTypes, modifiers: null)!;

static object[] BuildVectors<T>(T[] boundaries, int seed, Func<byte[], T> read)
{
    var vectors = new List<object[]>();
    foreach (T lhs in boundaries)
        foreach (T rhs in boundaries)
            vectors.Add([lhs!, rhs!]);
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

static BigInteger ToBits(object value, int width) => value switch
{
    int number => Mask(new BigInteger(number), width),
    uint number => Mask(new BigInteger(number), width),
    long number => Mask(new BigInteger(number), width),
    ulong number => Mask(new BigInteger(number), width),
    bool flag => flag ? BigInteger.One : BigInteger.Zero,
    _ => throw new InvalidOperationException($"Unsupported test input type {value.GetType()}.")
};

static BigInteger MutateInput(object value, int width) => Mask(ToBits(value, width) ^ BigInteger.One, width);

BigInteger Evaluate(BehavioralScalarControlFlowFunction function, object[] inputs,
    BehavioralOpcode? substitution = null, bool flipFirstArgument = false)
{
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    var instructionsByResult = function.Blocks.SelectMany(block => block.Instructions)
        .ToDictionary(instruction => instruction.Result, StringComparer.Ordinal);
    string blockId = function.EntryBlock;
    string? predecessor = null;
    for (int hops = 0; hops < 64; hops++)
    {
        BehavioralBasicBlock block = function.Blocks.Single(candidate => candidate.Id == blockId);
        foreach (BehavioralBlockArgument argument in function.BlockArguments.Where(argument => argument.BlockId == blockId))
        {
            if (predecessor is null || !argument.IncomingByPredecessor.TryGetValue(predecessor, out string? incoming))
                throw new InvalidOperationException($"Block argument {argument.Id} has no input from predecessor {predecessor ?? "<entry>"}.");
            values[argument.Id] = values[incoming];
        }
        foreach (BehavioralInstruction instruction in block.Instructions)
        {
            BigInteger Operand(int ordinal) => values[instruction.Operands[ordinal]];
            BehavioralOpcode opcode = instruction.Opcode == BehavioralOpcode.Multiply && substitution is not null
                ? substitution.Value : instruction.Opcode;
            BigInteger result = opcode switch
            {
                BehavioralOpcode.Argument => flipFirstArgument && instruction.ArgumentOrdinal == 0
                    ? MutateInput(inputs[instruction.ArgumentOrdinal!.Value], instruction.Type.Width)
                    : ToBits(inputs[instruction.ArgumentOrdinal!.Value], instruction.Type.Width),
                BehavioralOpcode.Constant => instruction.ConstantBits!.Value,
                BehavioralOpcode.Copy => Operand(0),
                BehavioralOpcode.Multiply => Operand(0) * Operand(1),
                BehavioralOpcode.Add => Operand(0) + Operand(1),
                BehavioralOpcode.Subtract => Operand(0) - Operand(1),
                BehavioralOpcode.Convert => ConvertValue(instruction, Operand(0), instructionsByResult),
                BehavioralOpcode.Equal => Operand(0) == Operand(1) ? BigInteger.One : BigInteger.Zero,
                BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? BigInteger.One : BigInteger.Zero,
                _ => throw new InvalidOperationException($"Unsupported focused evaluator opcode {instruction.Opcode}.")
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
            _ => throw new InvalidOperationException($"Unsupported terminator {terminator.Kind}.")
        };
        predecessor = blockId;
        blockId = nextBlock;
    }
    throw new InvalidOperationException("CFG execution exceeded the bounded hop count.");
}

static BigInteger ConvertValue(BehavioralInstruction instruction, BigInteger value,
    IReadOnlyDictionary<string, BehavioralInstruction> instructionsByResult)
{
    int sourceWidth = instructionsByResult[instruction.Operands[0]].Type.Width;
    return instruction.ConversionKind switch
    {
        BehavioralConversionKind.SignExtend when (value & (BigInteger.One << (sourceWidth - 1))) != BigInteger.Zero =>
            Mask(value - (BigInteger.One << sourceWidth), instruction.Type.Width),
        BehavioralConversionKind.SignExtend or BehavioralConversionKind.ZeroExtend or
            BehavioralConversionKind.Truncate or BehavioralConversionKind.Reinterpret => Mask(value, instruction.Type.Width),
        _ => throw new InvalidOperationException($"Unsupported conversion kind {instruction.ConversionKind}.")
    };
}

var builder = new RoslynBehavioralScalarControlFlowBuilder();
int[] signedBoundary = [0, -1, int.MinValue, int.MaxValue, unchecked((int)0xAAAAAAAA), 0x55555555, 1, -2];
uint[] unsignedBoundary = [0U, uint.MaxValue, 0x80000000U, 0xAAAAAAAAU, 0x55555555U, 1U, 2U, uint.MaxValue - 1];
long[] signed64Boundary = [0L, -1L, long.MinValue, long.MaxValue, unchecked((long)0xAAAAAAAAAAAAAAAAUL), 0x5555555555555555L, 1L, -2L];
ulong[] unsigned64Boundary = [0UL, ulong.MaxValue, 0x8000000000000000UL, 0xAAAAAAAAAAAAAAAAUL, 0x5555555555555555UL, 1UL, 2UL, ulong.MaxValue - 1];
var profiles = new (string Name, SpecialType Type, Type RuntimeType, int Width, object[] Vectors)[]
{
    ("Signed", SpecialType.System_Int32, typeof(int), 32, BuildVectors(signedBoundary, 81032, bytes => BinaryPrimitives.ReadInt32LittleEndian(bytes))),
    ("Unsigned", SpecialType.System_UInt32, typeof(uint), 32, BuildVectors(unsignedBoundary, 81032, bytes => BinaryPrimitives.ReadUInt32LittleEndian(bytes))),
    ("Signed64", SpecialType.System_Int64, typeof(long), 64, BuildVectors(signed64Boundary, 81064, bytes => BinaryPrimitives.ReadInt64LittleEndian(bytes))),
    ("Unsigned64", SpecialType.System_UInt64, typeof(ulong), 64, BuildVectors(unsigned64Boundary, 81064, bytes => BinaryPrimitives.ReadUInt64LittleEndian(bytes)))
};

int oracleComparisons = 0;
int commutativityChecks = 0;
int addMutationDivergences = 0;
int subtractMutationDivergences = 0;
int inputMutationDivergences = 0;
foreach (var profile in profiles)
{
    IMethodSymbol compoundSymbol = FindMethod(profile.Name + "Compound", profile.Type, profile.Type, profile.Type);
    IMethodSymbol simpleSymbol = FindMethod(profile.Name + "Simple", profile.Type, profile.Type, profile.Type);
    ICompoundAssignmentOperation compoundOperation = ((IMethodBodyOperation)compilation.GetSemanticModel(
        compoundSymbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
            compoundSymbol.DeclaringSyntaxReferences.Single().GetSyntax())!).Descendants()
        .OfType<ICompoundAssignmentOperation>().Single();
    Require(compoundOperation.OperatorKind == BinaryOperatorKind.Multiply && compoundOperation.OperatorMethod is null &&
            !compoundOperation.IsChecked && compoundOperation.InConversion.IsIdentity && compoundOperation.OutConversion.IsIdentity &&
            compoundOperation.Target.Type?.SpecialType == profile.Type && compoundOperation.Value.Type?.SpecialType == profile.Type,
        $"{profile.Name} compound multiply must have exact built-in unchecked Roslyn metadata.");
    BehavioralControlFlowIrResult compound = builder.BuildPureAssignmentCfg(compilation, compoundSymbol);
    BehavioralControlFlowIrResult simple = builder.BuildPureAssignmentCfg(compilation, simpleSymbol);
    Require(compound.Accepted && simple.Accepted,
        $"Shared CFG must accept compound/simple {profile.Name} multiply: compound={compound.RefusalCode}/{compound.RefusalReason}; simple={simple.RefusalCode}/{simple.RefusalReason}.");
    BehavioralInstruction multiply = compound.Function!.Blocks.SelectMany(block => block.Instructions)
        .Single(instruction => instruction.Opcode == BehavioralOpcode.Multiply);
    Require(multiply.Type.Width == profile.Width && multiply.Type.IsSigned == (profile.Type is SpecialType.System_Int32 or SpecialType.System_Int64),
        $"{profile.Name} compound lowering must preserve exact width and signedness.");
    MethodInfo oracle = FindOracle(profile.Name + "Compound", profile.RuntimeType, profile.RuntimeType);
    foreach (object[] vector in profile.Vectors)
    {
        object lhs = vector[0], rhs = vector[1];
        BigInteger expected = ToBits(oracle.Invoke(null, [lhs, rhs])!, profile.Width);
        BigInteger compoundBits = Evaluate(compound.Function, [lhs, rhs]);
        BigInteger simpleBits = Evaluate(simple.Function!, [lhs, rhs]);
        Require(compoundBits == expected && simpleBits == expected,
            $"{profile.Name} multiply oracle/equivalence mismatch ({lhs}, {rhs}): compound={compoundBits}, simple={simpleBits}, oracle={expected}.");
        BigInteger swappedExpected = ToBits(oracle.Invoke(null, [rhs, lhs])!, profile.Width);
        Require(Evaluate(compound.Function, [rhs, lhs]) == expected && swappedExpected == expected,
            $"{profile.Name} multiplication commutativity mismatch ({lhs}, {rhs}).");
        commutativityChecks++;
        if (Evaluate(compound.Function, [lhs, rhs], BehavioralOpcode.Add) != expected) addMutationDivergences++;
        if (Evaluate(compound.Function, [lhs, rhs], BehavioralOpcode.Subtract) != expected) subtractMutationDivergences++;
        if (Evaluate(compound.Function, [lhs, rhs], flipFirstArgument: true) != expected) inputMutationDivergences++;
        oracleComparisons += 2;
    }
}
Require(oracleComparisons == 2560 && commutativityChecks == 1280 && addMutationDivergences > 0 &&
        subtractMutationDivergences > 0 && inputMutationDivergences > 0,
    $"Expected full-width arithmetic oracle/mutation coverage; oracle={oracleComparisons}, commutativity={commutativityChecks}, addMutation={addMutationDivergences}, subtractMutation={subtractMutationDivergences}, inputMutation={inputMutationDivergences}.");

IMethodSymbol explicitCompoundSymbol = FindMethod("ExplicitCastCompound", SpecialType.System_Int64,
    SpecialType.System_Int64, SpecialType.System_Int32);
IMethodSymbol explicitSimpleSymbol = FindMethod("ExplicitCastSimple", SpecialType.System_Int64,
    SpecialType.System_Int64, SpecialType.System_Int32);
ICompoundAssignmentOperation explicitCompoundOperation = ((IMethodBodyOperation)compilation.GetSemanticModel(
    explicitCompoundSymbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
        explicitCompoundSymbol.DeclaringSyntaxReferences.Single().GetSyntax())!).Descendants()
    .OfType<ICompoundAssignmentOperation>().Single();
Require(explicitCompoundOperation.OperatorKind == BinaryOperatorKind.Multiply &&
        explicitCompoundOperation.OperatorMethod is null && !explicitCompoundOperation.IsChecked &&
        explicitCompoundOperation.Value.Type?.SpecialType == SpecialType.System_Int64 &&
        compilation.GetSemanticModel(explicitCompoundOperation.Syntax.SyntaxTree)
            .GetTypeInfo(explicitCompoundOperation.Value.Syntax).Type?.SpecialType == SpecialType.System_Int64,
    "Explicitly cast compound RHS must be typed as int64 before multiplication.");
BehavioralControlFlowIrResult explicitCompound = builder.BuildPureAssignmentCfg(compilation, explicitCompoundSymbol);
BehavioralControlFlowIrResult explicitSimple = builder.BuildPureAssignmentCfg(compilation, explicitSimpleSymbol);
Require(explicitCompound.Accepted && explicitSimple.Accepted &&
        explicitCompound.Function!.Blocks.SelectMany(block => block.Instructions)
            .Any(instruction => instruction.Opcode == BehavioralOpcode.Multiply) &&
        explicitCompound.Function.Blocks.SelectMany(block => block.Instructions)
            .Any(instruction => instruction.Opcode == BehavioralOpcode.Convert &&
                                instruction.ConversionKind == BehavioralConversionKind.SignExtend),
    $"Exact explicit int32-to-int64 RHS cast must lower through sign extension and multiply: compound={explicitCompound.RefusalCode}/{explicitCompound.RefusalReason}; simple={explicitSimple.RefusalCode}/{explicitSimple.RefusalReason}.");
var explicitVectors = new List<object[]>();
foreach (long lhs in signed64Boundary)
    foreach (int rhs in signedBoundary)
        explicitVectors.Add([lhs, rhs]);
var explicitRandom = new Random(81065);
for (int i = 0; i < 64; i++)
{
    byte[] leftBytes = new byte[8];
    byte[] rightBytes = new byte[4];
    explicitRandom.NextBytes(leftBytes);
    explicitRandom.NextBytes(rightBytes);
    explicitVectors.Add([BinaryPrimitives.ReadInt64LittleEndian(leftBytes), BinaryPrimitives.ReadInt32LittleEndian(rightBytes)]);
}
MethodInfo explicitOracle = FindOracle("ExplicitCastCompound", typeof(long), typeof(int));
int explicitCastOracleComparisons = 0;
foreach (object[] vector in explicitVectors)
{
    long lhs = (long)vector[0];
    int rhs = (int)vector[1];
    BigInteger expected = ToBits(explicitOracle.Invoke(null, [lhs, rhs])!, 64);
    Require(Evaluate(explicitCompound.Function!, [lhs, rhs]) == expected &&
            Evaluate(explicitSimple.Function!, [lhs, rhs]) == expected,
        $"Explicit cast compound/simple C# oracle mismatch ({lhs}, {rhs}).");
    explicitCastOracleComparisons += 2;
}
Require(explicitCastOracleComparisons == 256, "Expected explicit-cast oracle coverage across boundary and seeded vectors.");

IMethodSymbol FindAny(string name) => exactType.GetMembers(name).OfType<IMethodSymbol>().Single();
void RequireRefusal(string name, string methodName, string reason)
{
    BehavioralControlFlowIrResult refused = builder.BuildPureAssignmentCfg(compilation, FindAny(methodName));
    Require(!refused.Accepted && refused.RefusalCode == "BIRCFG0001" && refused.RefusalReason == reason,
        $"{name} must refuse exactly: {refused.RefusalCode}/{refused.RefusalReason}; expected {reason}.");
    Console.WriteLine($"refusal {name}: {refused.RefusalCode}/{refused.RefusalReason}");
}

ICompoundAssignmentOperation FindCompoundOperation(string methodName)
{
    IMethodSymbol symbol = FindAny(methodName);
    return ((IMethodBodyOperation)compilation.GetSemanticModel(symbol.DeclaringSyntaxReferences.Single().SyntaxTree)
        .GetOperation(symbol.DeclaringSyntaxReferences.Single().GetSyntax())!).Descendants()
        .OfType<ICompoundAssignmentOperation>().Single();
}

const string CheckedReason = "Checked compound multiplication is unsupported.";
ICompoundAssignmentOperation checkedOperation = ((IMethodBodyOperation)compilation.GetSemanticModel(
    FindAny("CheckedCompound").DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
        FindAny("CheckedCompound").DeclaringSyntaxReferences.Single().GetSyntax())!).Descendants()
    .OfType<ICompoundAssignmentOperation>().Single();
Require(checkedOperation.OperatorKind == BinaryOperatorKind.Multiply && checkedOperation.OperatorMethod is null && checkedOperation.IsChecked,
    "Checked multiply must be a built-in IsChecked Roslyn compound operation.");
RequireRefusal("checked-multiply", "CheckedCompound", CheckedReason);
ICompoundAssignmentOperation branchCheckedOperation = FindCompoundOperation("BranchCheckedCompound");
Require(branchCheckedOperation.OperatorKind == BinaryOperatorKind.Multiply &&
        branchCheckedOperation.OperatorMethod is null && branchCheckedOperation.IsChecked,
    "Branch checked multiply must be a built-in IsChecked Roslyn compound operation.");
RequireRefusal("branch-checked-multiply", "BranchCheckedCompound", CheckedReason);
Console.WriteLine("branch checked-multiply refusal: Roslyn built-in IsChecked multiplication; no checked runtime semantics claimed.");
ICompoundAssignmentOperation mixedOperation = FindCompoundOperation("MixedWidthCompound");
Require(mixedOperation.Value is IConversionOperation mixedConversion && !mixedConversion.Conversion.IsIdentity &&
        mixedConversion.Type?.SpecialType == SpecialType.System_Int64 &&
        compilation.GetSemanticModel(mixedOperation.Syntax.SyntaxTree).GetTypeInfo(mixedConversion.Syntax).Type?.SpecialType == SpecialType.System_Int32,
    "Mixed-width multiplication must pin the non-identity int32-to-int64 Roslyn conversion and source syntax type.");
RequireRefusal("byte-promotion", "ByteCompound", "Compound multiplication requires an exact local scalar type and identity input/output conversions.");
RequireRefusal("sbyte-promotion", "SByteCompound", "Compound multiplication requires an exact local scalar type and identity input/output conversions.");
RequireRefusal("short-promotion", "ShortCompound", "Compound multiplication requires an exact local scalar type and identity input/output conversions.");
RequireRefusal("ushort-promotion", "UShortCompound", "Compound multiplication requires an exact local scalar type and identity input/output conversions.");
RequireRefusal("char-promotion", "CharCompound", "Compound multiplication requires an exact local scalar type and identity input/output conversions.");
RequireRefusal("mixed-width", "MixedWidthCompound", "Compound multiplication requires an exact local scalar type and identity input/output conversions.");
RequireRefusal("overloaded-multiply", "OverloadedCompound", "CFG statements must be pure scalar local declarations or exact local assignments.");
RequireRefusal("ref-local-alias", "RefAliasCompound", "By-reference local declarations and assignment targets are unsupported.");

IMethodSymbol branchSymbol = FindAny("BranchCompound");
BehavioralControlFlowIrResult branch = builder.BuildPureAssignmentCfg(compilation, branchSymbol);
Require(branch.Accepted, $"Shared CFG should accept bounded branch compound multiply: {branch.RefusalCode}/{branch.RefusalReason}.");
BehavioralControlFlowIrResult legacy = builder.Build(compilation, branchSymbol);
const string LegacyBranchRefusal = "Each arm operation must be an exact-type pure scalar local assignment.";
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == LegacyBranchRefusal,
    $"Legacy Build must retain its exact branch refusal: {legacy.RefusalCode}/{legacy.RefusalReason}.");
MethodInfo branchOracle = FindOracle("BranchCompound", typeof(bool), typeof(int), typeof(int));
int branchOracleComparisons = 0;
foreach (bool choose in new[] { false, true })
foreach (int lhs in signedBoundary)
foreach (int rhs in signedBoundary)
{
    int expected = (int)branchOracle.Invoke(null, [choose, lhs, rhs])!;
    BigInteger actual = Evaluate(branch.Function!, [choose, lhs, rhs]);
    Require(actual == ToBits(expected, 32), $"Branch compound multiply oracle mismatch ({choose}, {lhs}, {rhs}): {actual} != {expected}.");
    branchOracleComparisons++;
}
Require(branchOracleComparisons == 128, "Expected branch oracle across both conditions and boundary Cartesian product.");

Console.WriteLine($"BIR compound multiply acceptance PASS: sourceSha256={sourceSha256}; oracleComparisons={oracleComparisons}; branchOracleComparisons={branchOracleComparisons}; explicitCastOracleComparisons={explicitCastOracleComparisons}; commutativityChecks={commutativityChecks}; addMutationDivergences={addMutationDivergences}; subtractMutationDivergences={subtractMutationDivergences}; inputMutationDivergences={inputMutationDivergences}; checked/promotion/mixed/overload/ref-local refusal matrix PASS; legacy refusal exact; DiagnosticOnly/NotAdmitted.");
