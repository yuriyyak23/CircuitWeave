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
    "public readonly struct Meter { public int Value { get; } public Meter(int value) => Value = value; public static Meter operator +(Meter left, Meter right) => new(left.Value + right.Value); public static Meter operator -(Meter left, Meter right) => new(left.Value - right.Value); }\n" +
    "public static class Exact {\n" +
    "  public static int SignedAddCompound(int value, int rhs) { int result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static int SignedAddSimple(int value, int rhs) { int result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static int SignedSubtractCompound(int value, int rhs) { int result = value; unchecked { result -= rhs; } return result; }\n" +
    "  public static int SignedSubtractSimple(int value, int rhs) { int result = value; unchecked { result = result - rhs; } return result; }\n" +
    "  public static uint UnsignedAddCompound(uint value, uint rhs) { uint result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static uint UnsignedAddSimple(uint value, uint rhs) { uint result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static uint UnsignedSubtractCompound(uint value, uint rhs) { uint result = value; unchecked { result -= rhs; } return result; }\n" +
    "  public static uint UnsignedSubtractSimple(uint value, uint rhs) { uint result = value; unchecked { result = result - rhs; } return result; }\n" +
    "  public static long Signed64AddCompound(long value, long rhs) { long result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static long Signed64AddSimple(long value, long rhs) { long result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static long Signed64SubtractCompound(long value, long rhs) { long result = value; unchecked { result -= rhs; } return result; }\n" +
    "  public static long Signed64SubtractSimple(long value, long rhs) { long result = value; unchecked { result = result - rhs; } return result; }\n" +
    "  public static ulong Unsigned64AddCompound(ulong value, ulong rhs) { ulong result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static ulong Unsigned64AddSimple(ulong value, ulong rhs) { ulong result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static ulong Unsigned64SubtractCompound(ulong value, ulong rhs) { ulong result = value; unchecked { result -= rhs; } return result; }\n" +
    "  public static ulong Unsigned64SubtractSimple(ulong value, ulong rhs) { ulong result = value; unchecked { result = result - rhs; } return result; }\n" +
    "  public static int CheckedAdd(int value, int rhs) { int result = value; checked { result += rhs; } return result; }\n" +
    "  public static int CheckedSubtract(int value, int rhs) { int result = value; checked { result -= rhs; } return result; }\n" +
    "  public static byte ByteAdd(byte value, byte rhs) { byte result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static byte ByteSubtract(byte value, byte rhs) { byte result = value; unchecked { result -= rhs; } return result; }\n" +
    "  public static short ShortAdd(short value, short rhs) { short result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static short ShortSubtract(short value, short rhs) { short result = value; unchecked { result -= rhs; } return result; }\n" +
    "  public static char CharAdd(char value, char rhs) { char result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static char CharSubtract(char value, char rhs) { char result = value; unchecked { result -= rhs; } return result; }\n" +
    "  public static int MultiplyCompound(int value, int rhs) { int result = value; unchecked { result *= rhs; } return result; }\n" +
    "  public static int MultiplySimple(int value, int rhs) { int result = value; unchecked { result = result * rhs; } return result; }\n" +
    "  public static int OverloadedAdd(int value, int rhs) { Meter result = new(value); result += new Meter(rhs); return result.Value; }\n" +
    "  public static int OverloadedSubtract(int value, int rhs) { Meter result = new(value); result -= new Meter(rhs); return result.Value; }\n" +
    "  public static int BranchAdd(bool chooseCompound, int value, int rhs) { int result; if (chooseCompound) { result = value; result += rhs; } else { result = value; } return result; }\n" +
    "  public static int BranchSubtract(bool chooseCompound, int value, int rhs) { int result; if (chooseCompound) { result = value; result -= rhs; } else { result = value; } return result; }\n" +
    "  public static int RefAliasCompound(int value, int rhs) { int result = value; ref int alias = ref result; unchecked { alias += rhs; } return result; }\n" +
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

CSharpCompilation compilation = CSharpCompilation.Create("CompoundAssignmentArithmeticFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "compound-assignment-arithmetic.cs")],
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

IMethodSymbol FindBranchMethod(string name)
{
    IMethodSymbol symbol = exactType.GetMembers(name).OfType<IMethodSymbol>().Single(candidate =>
        candidate.IsStatic && candidate.ReturnType.SpecialType == SpecialType.System_Int32 &&
        candidate.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(
            [SpecialType.System_Boolean, SpecialType.System_Int32, SpecialType.System_Int32]));
    Require(symbol.DeclaringSyntaxReferences.Length == 1, $"{name} must have one exact declaration.");
    return symbol;
}

MethodInfo FindOracle(string name, Type parameterType) => oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod(name, BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [parameterType, parameterType], modifiers: null)!;

BigInteger Evaluate(BehavioralScalarControlFlowFunction function, object left, object right, Mutation mutation = Mutation.None)
{
    Require(function.BlockArguments.Count == 0 && function.Blocks.All(block =>
        block.Terminator.Kind is BehavioralTerminatorKind.Branch or BehavioralTerminatorKind.Return),
        "The focused evaluator accepts straight-line CFGs only.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    object[] inputs = [left, right];
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
    {
        BigInteger Operand(int ordinal) => values[instruction.Operands[ordinal]];
        BehavioralOpcode opcode = instruction.Opcode;
        if (mutation == Mutation.ReplaceArithmeticOperator && opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract)
            opcode = opcode == BehavioralOpcode.Add ? BehavioralOpcode.Subtract : BehavioralOpcode.Add;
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
            BehavioralOpcode.Add => Operand(0) + Operand(1),
            BehavioralOpcode.Subtract when mutation == Mutation.ReverseSubtractionOperands => Operand(1) - Operand(0),
            BehavioralOpcode.Subtract => Operand(0) - Operand(1),
            BehavioralOpcode.Multiply => Operand(0) * Operand(1),
            BehavioralOpcode.Copy => Operand(0),
            _ => throw new InvalidOperationException($"Unsupported focused evaluator opcode {instruction.Opcode}.")
        };
        values.Add(instruction.Result, Mask(result, instruction.Type.Width));
    }
    return values[function.Blocks.Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return)
        .Terminator.ReturnValue!];
}

BigInteger EvaluateBranch(BehavioralScalarControlFlowFunction function, object[] inputs, Mutation mutation = Mutation.None)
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
            BehavioralOpcode opcode = instruction.Opcode;
            if (mutation == Mutation.ReplaceArithmeticOperator && opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract)
                opcode = opcode == BehavioralOpcode.Add ? BehavioralOpcode.Subtract : BehavioralOpcode.Add;
            object input = instruction.ArgumentOrdinal is int argumentOrdinal ? inputs[argumentOrdinal] : 0;
            if (mutation == Mutation.FlipBranchValueBit && instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 1)
                input = unchecked((int)((int)input ^ 1));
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
                BehavioralOpcode.Add => Operand(0) + Operand(1),
                BehavioralOpcode.Subtract when mutation == Mutation.ReverseSubtractionOperands => Operand(1) - Operand(0),
                BehavioralOpcode.Subtract => Operand(0) - Operand(1),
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
var profiles = new List<(string TypeName, string OperatorName, BinaryOperatorKind OperatorKind,
    SpecialType SpecialType, Type RuntimeType, object[] Vectors)>();
int[] signedBoundary = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue];
uint[] unsignedBoundary = [0, 1, 2, uint.MaxValue - 1, uint.MaxValue];
long[] signed64Boundary = [long.MinValue, long.MinValue + 1, -2, -1, 0, 1, 2, long.MaxValue - 1, long.MaxValue];
ulong[] unsigned64Boundary = [0, 1, 2, ulong.MaxValue - 1, ulong.MaxValue];
profiles.AddRange([
    ("Signed", "Add", BinaryOperatorKind.Add, SpecialType.System_Int32, typeof(int),
        (from left in signedBoundary from right in signedBoundary select (object)new object[] { left, right }).ToArray()),
    ("Unsigned", "Add", BinaryOperatorKind.Add, SpecialType.System_UInt32, typeof(uint),
        (from left in unsignedBoundary from right in unsignedBoundary select (object)new object[] { left, right }).ToArray()),
    ("Signed64", "Add", BinaryOperatorKind.Add, SpecialType.System_Int64, typeof(long),
        (from left in signed64Boundary from right in signed64Boundary select (object)new object[] { left, right }).ToArray()),
    ("Unsigned64", "Add", BinaryOperatorKind.Add, SpecialType.System_UInt64, typeof(ulong),
        (from left in unsigned64Boundary from right in unsigned64Boundary select (object)new object[] { left, right }).ToArray()),
    ("Signed", "Subtract", BinaryOperatorKind.Subtract, SpecialType.System_Int32, typeof(int),
        (from left in signedBoundary from right in signedBoundary select (object)new object[] { left, right }).ToArray()),
    ("Unsigned", "Subtract", BinaryOperatorKind.Subtract, SpecialType.System_UInt32, typeof(uint),
        (from left in unsignedBoundary from right in unsignedBoundary select (object)new object[] { left, right }).ToArray()),
    ("Signed64", "Subtract", BinaryOperatorKind.Subtract, SpecialType.System_Int64, typeof(long),
        (from left in signed64Boundary from right in signed64Boundary select (object)new object[] { left, right }).ToArray()),
    ("Unsigned64", "Subtract", BinaryOperatorKind.Subtract, SpecialType.System_UInt64, typeof(ulong),
        (from left in unsigned64Boundary from right in unsigned64Boundary select (object)new object[] { left, right }).ToArray())
]);

int oracleComparisons = 0;
int operatorSubstitutionDivergences = 0;
int operandOrderDivergences = 0;
foreach (var profile in profiles)
{
    string compoundName = profile.TypeName + profile.OperatorName + "Compound";
    string simpleName = profile.TypeName + profile.OperatorName + "Simple";
    IMethodSymbol compoundSymbol = FindMethod(compoundName, profile.SpecialType, profile.SpecialType);
    IMethodSymbol simpleSymbol = FindMethod(simpleName, profile.SpecialType, profile.SpecialType);
    IMethodBodyOperation body = (IMethodBodyOperation)compilation.GetSemanticModel(
        compoundSymbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
            compoundSymbol.DeclaringSyntaxReferences.Single().GetSyntax())!;
    ICompoundAssignmentOperation operation = body.Descendants().OfType<ICompoundAssignmentOperation>().Single();
    Require(operation.OperatorKind == profile.OperatorKind && operation.OperatorMethod is null && !operation.IsChecked &&
            operation.InConversion.IsIdentity && operation.OutConversion.IsIdentity &&
            SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) &&
            SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type),
        $"{compoundName} must meet the exact built-in unchecked identity-conversion profile.");
    BehavioralControlFlowIrResult compound = builder.BuildPureAssignmentCfg(compilation, compoundSymbol);
    BehavioralControlFlowIrResult simple = builder.BuildPureAssignmentCfg(compilation, simpleSymbol);
    Require(compound.Accepted && simple.Accepted,
        $"Shared CFG must accept {compoundName} and equivalent {simpleName}: compound={compound.RefusalCode}/{compound.RefusalReason}; simple={simple.RefusalCode}/{simple.RefusalReason}.");
    BehavioralControlFlowIrResult legacy = builder.Build(compilation, compoundSymbol);
    Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001",
        $"Legacy Build must remain outside the new arithmetic profile ({compoundName}).");
    MethodInfo oracle = FindOracle(compoundName, profile.RuntimeType);
    foreach (object[] vector in profile.Vectors)
    {
        object left = vector[0];
        object right = vector[1];
        object runtimeResult = oracle.Invoke(null, [left, right])!;
        BigInteger expectedBits = runtimeResult switch
        {
            int n => Mask(new BigInteger(n), compound.Function!.ReturnType.Width),
            uint n => Mask(new BigInteger(n), compound.Function!.ReturnType.Width),
            long n => Mask(new BigInteger(n), compound.Function!.ReturnType.Width),
            ulong n => Mask(new BigInteger(n), compound.Function!.ReturnType.Width),
            _ => throw new InvalidOperationException("Unexpected C# oracle return type.")
        };
        BigInteger compoundBits = Evaluate(compound.Function!, left, right);
        BigInteger simpleBits = Evaluate(simple.Function!, left, right);
        Require(compoundBits == expectedBits && simpleBits == expectedBits,
            $"{compoundName} oracle/equivalence mismatch for ({left}, {right}): compound={compoundBits}, simple={simpleBits}, oracle={expectedBits}.");
        oracleComparisons += 2;
        if (Evaluate(compound.Function!, left, right, Mutation.ReplaceArithmeticOperator) != expectedBits)
            operatorSubstitutionDivergences++;
        if (profile.OperatorKind == BinaryOperatorKind.Subtract &&
            Evaluate(compound.Function!, left, right, Mutation.ReverseSubtractionOperands) != expectedBits)
            operandOrderDivergences++;
    }
}

IMethodSymbol multiplyCompoundSymbol = FindMethod("MultiplyCompound", SpecialType.System_Int32, SpecialType.System_Int32);
IMethodSymbol multiplySimpleSymbol = FindMethod("MultiplySimple", SpecialType.System_Int32, SpecialType.System_Int32);
ICompoundAssignmentOperation multiplyOperation = (ICompoundAssignmentOperation)FindCompoundOperation("MultiplyCompound");
Require(multiplyOperation.OperatorKind == BinaryOperatorKind.Multiply && multiplyOperation.OperatorMethod is null &&
        !multiplyOperation.IsChecked && multiplyOperation.InConversion.IsIdentity && multiplyOperation.OutConversion.IsIdentity &&
        SymbolEqualityComparer.Default.Equals(multiplyOperation.Target.Type, multiplyOperation.Type) &&
        SymbolEqualityComparer.Default.Equals(multiplyOperation.Value.Type, multiplyOperation.Type),
    "Compound multiply must be a built-in unchecked exact-type identity-conversion operation.");
BehavioralControlFlowIrResult multiplyCompound = builder.BuildPureAssignmentCfg(compilation, multiplyCompoundSymbol);
BehavioralControlFlowIrResult multiplySimple = builder.BuildPureAssignmentCfg(compilation, multiplySimpleSymbol);
Require(multiplyCompound.Accepted && multiplySimple.Accepted &&
        multiplyCompound.Function!.Blocks.SelectMany(block => block.Instructions)
            .Any(instruction => instruction.Opcode == BehavioralOpcode.Multiply),
    $"Shared CFG must lower compound/simple multiply with BehavioralOpcode.Multiply: {multiplyCompound.RefusalCode}/{multiplyCompound.RefusalReason}; {multiplySimple.RefusalCode}/{multiplySimple.RefusalReason}.");
MethodInfo multiplyOracle = FindOracle("MultiplyCompound", typeof(int));
int multiplyOracleComparisons = 0;
foreach (int left in signedBoundary)
foreach (int right in signedBoundary)
{
    object[] vector = [left, right];
    BigInteger expected = Mask(new BigInteger((int)multiplyOracle.Invoke(null, vector)!), 32);
    Require(Evaluate(multiplyCompound.Function!, left, right) == expected &&
            Evaluate(multiplySimple.Function!, left, right) == expected,
        $"Compound/simple int32 multiply must match the unchecked C# oracle for {left} * {right}.");
    multiplyOracleComparisons += 2;
}
Console.WriteLine($"multiply accepted: opcode=Multiply; oracleComparisons={multiplyOracleComparisons}; DiagnosticOnly/NotAdmitted");
Require(oracleComparisons == 848 && operatorSubstitutionDivergences == 332 && operandOrderDivergences == 168,
    $"Expected full boundary oracle and mutation coverage; oracle={oracleComparisons}, operatorMutations={operatorSubstitutionDivergences}, orderMutations={operandOrderDivergences}.");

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

const string UnsupportedCompoundReason = "Only built-in unchecked addition and subtraction compound assignments are supported.";
const string InexactAddReason = "Compound addition requires an exact local scalar type and identity input/output conversions.";
const string InexactSubtractReason = "Compound subtraction requires an exact local scalar type and identity input/output conversions.";
foreach (string name in new[] { "CheckedAdd", "CheckedSubtract" })
{
    Require(FindCompoundOperation(name) is ICompoundAssignmentOperation { IsChecked: true, OperatorMethod: null },
        $"{name} must be an exact checked built-in compound operation.");
    RequireRefusal("checked-" + name, name, SpecialType.System_Int32, SpecialType.System_Int32, UnsupportedCompoundReason);
}
foreach (string name in new[] { "ByteAdd", "ByteSubtract" })
{
    Require(FindCompoundOperation(name) is ICompoundAssignmentOperation op &&
            (!op.InConversion.IsIdentity || !op.OutConversion.IsIdentity), $"{name} must expose byte promotion/narrowing.");
    RequireRefusal("promotion-narrowing-" + name, name, SpecialType.System_Byte, SpecialType.System_Byte,
        name.EndsWith("Add", StringComparison.Ordinal) ? InexactAddReason : InexactSubtractReason);
}
foreach (string name in new[] { "ShortAdd", "ShortSubtract" })
{
    Require(FindCompoundOperation(name) is ICompoundAssignmentOperation op &&
            (!op.InConversion.IsIdentity || !op.OutConversion.IsIdentity), $"{name} must expose short promotion/narrowing.");
    RequireRefusal("promotion-narrowing-" + name, name, SpecialType.System_Int16, SpecialType.System_Int16,
        name.EndsWith("Add", StringComparison.Ordinal) ? InexactAddReason : InexactSubtractReason);
}
foreach (string name in new[] { "CharAdd", "CharSubtract" })
{
    Require(FindCompoundOperation(name) is ICompoundAssignmentOperation op &&
            (!op.InConversion.IsIdentity || !op.OutConversion.IsIdentity), $"{name} must expose char promotion/narrowing.");
    RequireRefusal("promotion-narrowing-" + name, name, SpecialType.System_Char, SpecialType.System_Char,
        name.EndsWith("Add", StringComparison.Ordinal) ? InexactAddReason : InexactSubtractReason);
}
foreach ((string Name, BinaryOperatorKind Kind) overloaded in new[]
{
    ("OverloadedAdd", BinaryOperatorKind.Add), ("OverloadedSubtract", BinaryOperatorKind.Subtract)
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
foreach (string name in new[] { "BranchAdd", "BranchSubtract" })
{
    IMethodSymbol symbol = FindBranchMethod(name);
    BehavioralControlFlowIrResult legacy = builder.Build(compilation, symbol);
    Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == LegacyBranchRefusal,
        $"Legacy Build must keep its exact refusal for {name}: {legacy.RefusalCode}/{legacy.RefusalReason}.");
    BehavioralControlFlowIrResult shared = builder.BuildPureAssignmentCfg(compilation, symbol);
    Require(shared.Accepted, $"Shared CFG must validate {name} without changing legacy behavior: {shared.RefusalCode}/{shared.RefusalReason}.");
    MethodInfo oracle = oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
        .GetMethod(name, BindingFlags.Public | BindingFlags.Static, binder: null,
            types: [typeof(bool), typeof(int), typeof(int)], modifiers: null)!;
    int branchOracleComparisons = 0;
    int operatorMutationDivergences = 0;
    int inputMutationDivergences = 0;
    int branchOperandOrderDivergences = 0;
    foreach (bool chooseCompound in new[] { false, true })
    foreach (int left in signedBoundary)
    foreach (int right in signedBoundary)
    {
        object[] inputs = [chooseCompound, left, right];
        BigInteger expected = Mask(new BigInteger((int)oracle.Invoke(null, inputs)!), 32);
        BigInteger actual = EvaluateBranch(shared.Function!, inputs);
        Require(actual == expected,
            $"Shared {name} CFG diverged from compiled C# for ({chooseCompound}, {left}, {right}): {actual} != {expected}.");
        if (EvaluateBranch(shared.Function!, inputs, Mutation.ReplaceArithmeticOperator) != expected)
            operatorMutationDivergences++;
        if (EvaluateBranch(shared.Function!, inputs, Mutation.FlipBranchValueBit) != expected)
            inputMutationDivergences++;
        if (name == "BranchSubtract" && EvaluateBranch(shared.Function!, inputs, Mutation.ReverseSubtractionOperands) != expected)
            branchOperandOrderDivergences++;
        branchOracleComparisons++;
    }
    Require(branchOracleComparisons == signedBoundary.Length * signedBoundary.Length * 2 &&
            operatorMutationDivergences > 0 && inputMutationDivergences > 0 &&
            (name != "BranchSubtract" || branchOperandOrderDivergences > 0),
        $"Expected {name} branch oracle and semantic mutations; oracle={branchOracleComparisons}, operatorMutation={operatorMutationDivergences}, inputMutation={inputMutationDivergences}, operandOrder={branchOperandOrderDivergences}.");
    Console.WriteLine($"branch {name}: oracleComparisons={branchOracleComparisons}; operatorMutationDivergences={operatorMutationDivergences}; inputMutationDivergences={inputMutationDivergences}; operandOrderDivergences={branchOperandOrderDivergences}; legacy={legacy.RefusalCode}/{legacy.RefusalReason}; shared=PASS");
}

const string RefLocalRefusal = "By-reference local declarations and assignment targets are unsupported.";
IMethodSymbol refAliasSymbol = FindMethod("RefAliasCompound", SpecialType.System_Int32, SpecialType.System_Int32);
IOperation refAliasCompound = FindCompoundOperation("RefAliasCompound");
Require(refAliasCompound is ICompoundAssignmentOperation { Target: ILocalReferenceOperation { Local.RefKind: RefKind.Ref } },
    "Roslyn must identify the compound target as a ref-local alias.");
MethodInfo refAliasOracle = FindOracle("RefAliasCompound", typeof(int));
int refAliasOracleResult = (int)refAliasOracle.Invoke(null, [17, 5])!;
Require(refAliasOracleResult == 22 && refAliasOracleResult != 17,
    $"Compiled C# must demonstrate the alias write updates the original local, got {refAliasOracleResult}.");
BehavioralControlFlowIrResult refAliasResult = builder.BuildPureAssignmentCfg(compilation, refAliasSymbol);
Require(!refAliasResult.Accepted && refAliasResult.RefusalCode == "BIRCFG0001" &&
        refAliasResult.RefusalReason == RefLocalRefusal,
    $"Shared CFG must refuse ref-local aliases explicitly: {refAliasResult.RefusalCode}/{refAliasResult.RefusalReason}.");
Console.WriteLine($"ref-local compound alias: Roslyn RefKind.Ref; C# oracle 17+5 updates original to {refAliasOracleResult}; shared refusal={refAliasResult.RefusalCode}/{refAliasResult.RefusalReason}");

Console.WriteLine($"BIR compound arithmetic acceptance PASS: sourceSha256={sourceSha256}; oracleComparisons={oracleComparisons}; multiplyOracleComparisons={multiplyOracleComparisons}; operatorSubstitutionDivergences={operatorSubstitutionDivergences}; subtractOperandOrderDivergences={operandOrderDivergences}; acceptedProfiles=int32/uint32/int64/uint64 built-in unchecked Add/Subtract plus bounded int32 Multiply with identity conversions; legacy/refusal matrix PASS; DiagnosticOnly/NotAdmitted.");

enum Mutation { None, ReplaceArithmeticOperator, ReverseSubtractionOperands, FlipBranchValueBit }
