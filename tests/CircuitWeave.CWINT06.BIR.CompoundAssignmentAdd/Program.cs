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
    "public readonly struct Meter { public int Value { get; } public Meter(int value) => Value = value; public static Meter operator +(Meter left, Meter right) => new(left.Value + right.Value); }\n" +
    "public static class Exact {\n" +
    "  public static int SignedCompound(int value, int rhs) { int result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static int SignedSimple(int value, int rhs) { int result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static uint UnsignedCompound(uint value, uint rhs) { uint result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static uint UnsignedSimple(uint value, uint rhs) { uint result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static long Signed64Compound(long value, long rhs) { long result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static long Signed64Simple(long value, long rhs) { long result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static ulong Unsigned64Compound(ulong value, ulong rhs) { ulong result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static ulong Unsigned64Simple(ulong value, ulong rhs) { ulong result = value; unchecked { result = result + rhs; } return result; }\n" +
    "  public static int CheckedCompound(int value, int rhs) { int result = value; checked { result += rhs; } return result; }\n" +
    "  public static byte NarrowingCompound(byte value, byte rhs) { byte result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static short PromotedCompound(short value, short rhs) { short result = value; unchecked { result += rhs; } return result; }\n" +
    "  public static int BranchCompound(bool chooseCompound, int value, int rhs) { int result; if (chooseCompound) { result = value; result += rhs; } else { result = value; } return result; }\n" +
    "  public static int OverloadedCompound(int value, int rhs) { Meter total = new(value); total += new Meter(rhs); return total.Value; }\n" +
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

CSharpCompilation compilation = CSharpCompilation.Create("CompoundAssignmentAddFixture",
    [CSharpSyntaxTree.ParseText(Source, path: "compound-assignment-add.cs")],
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

IMethodSymbol FindBranchMethod()
{
    IMethodSymbol symbol = exactType.GetMembers("BranchCompound").OfType<IMethodSymbol>().Single(candidate =>
        candidate.IsStatic && candidate.ReturnType.SpecialType == SpecialType.System_Int32 &&
        candidate.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(
            [SpecialType.System_Boolean, SpecialType.System_Int32, SpecialType.System_Int32]));
    Require(symbol.DeclaringSyntaxReferences.Length == 1, "BranchCompound must have one exact declaration.");
    return symbol;
}

MethodInfo FindOracle(string name, Type parameterType) => oracleAssembly.GetType("Fixture.Exact", throwOnError: true)!
    .GetMethod(name, BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [parameterType, parameterType], modifiers: null)!;

BigInteger Evaluate(BehavioralScalarControlFlowFunction function, object left, object right,
    BehavioralOpcode? overrideOpcode = null)
{
    Require(function.BlockArguments.Count == 0 && function.Blocks.All(block =>
        block.Terminator.Kind is BehavioralTerminatorKind.Branch or BehavioralTerminatorKind.Return),
        "The focused evaluator accepts straight-line CFGs only.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    object[] inputs = [left, right];
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
    {
        BigInteger Operand(int ordinal) => values[instruction.Operands[ordinal]];
        BehavioralOpcode opcode = instruction.Opcode == BehavioralOpcode.Add && overrideOpcode is { } replacement
            ? replacement : instruction.Opcode;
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
            BehavioralOpcode.Subtract => Operand(0) - Operand(1),
            BehavioralOpcode.Copy => Operand(0),
            _ => throw new InvalidOperationException($"Unsupported focused evaluator opcode {instruction.Opcode}.")
        };
        values.Add(instruction.Result, Mask(result, instruction.Type.Width));
    }
    return values[function.Blocks.Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return)
        .Terminator.ReturnValue!];
}

var builder = new RoslynBehavioralScalarControlFlowBuilder();
var accepted = new List<(string Name, SpecialType Return, SpecialType Parameter, Type RuntimeType,
    object[] Vectors)>();
int[] signedBoundary = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue];
uint[] unsignedBoundary = [0, 1, 2, uint.MaxValue - 1, uint.MaxValue];
long[] signed64Boundary = [long.MinValue, long.MinValue + 1, -2, -1, 0, 1, 2, long.MaxValue - 1, long.MaxValue];
ulong[] unsigned64Boundary = [0, 1, 2, ulong.MaxValue - 1, ulong.MaxValue];
accepted.Add(("Signed", SpecialType.System_Int32, SpecialType.System_Int32, typeof(int),
    (from left in signedBoundary from right in signedBoundary select (object)new object[] { left, right }).ToArray()));
accepted.Add(("Unsigned", SpecialType.System_UInt32, SpecialType.System_UInt32, typeof(uint),
    (from left in unsignedBoundary from right in unsignedBoundary select (object)new object[] { left, right }).ToArray()));
accepted.Add(("Signed64", SpecialType.System_Int64, SpecialType.System_Int64, typeof(long),
    (from left in signed64Boundary from right in signed64Boundary select (object)new object[] { left, right }).ToArray()));
accepted.Add(("Unsigned64", SpecialType.System_UInt64, SpecialType.System_UInt64, typeof(ulong),
    (from left in unsigned64Boundary from right in unsigned64Boundary select (object)new object[] { left, right }).ToArray()));
int oracleComparisons = 0;
int mutationDivergences = 0;
foreach (var profile in accepted)
{
    string suffix = profile.Name;
    IMethodSymbol compoundSymbol = FindMethod(suffix + "Compound", profile.Return, profile.Parameter);
    IMethodSymbol simpleSymbol = FindMethod(suffix + "Simple", profile.Return, profile.Parameter);
    var compoundOperation = (IMethodBodyOperation)compilation.GetSemanticModel(
        compoundSymbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
            compoundSymbol.DeclaringSyntaxReferences.Single().GetSyntax())!;
    ICompoundAssignmentOperation operation = compoundOperation.Descendants().OfType<ICompoundAssignmentOperation>().Single();
    Require(operation.OperatorKind == BinaryOperatorKind.Add && operation.OperatorMethod is null && !operation.IsChecked &&
            operation.InConversion.IsIdentity && operation.OutConversion.IsIdentity &&
            SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) &&
            SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type),
        $"{suffix} compound operation must meet the exact built-in unchecked identity-conversion profile.");
    BehavioralControlFlowIrResult compound = builder.BuildPureAssignmentCfg(compilation, compoundSymbol);
    BehavioralControlFlowIrResult simple = builder.BuildPureAssignmentCfg(compilation, simpleSymbol);
    Require(compound.Accepted && simple.Accepted,
        $"{suffix} shared CFG must accept compound and equivalent simple form: compound={compound.RefusalCode}/{compound.RefusalReason}; simple={simple.RefusalCode}/{simple.RefusalReason}.");
    BehavioralControlFlowIrResult legacy = builder.Build(compilation, compoundSymbol);
    Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001",
        $"Legacy Build must remain outside the newly added compound profile ({suffix}).");
    Console.WriteLine($"legacy {suffix}: {legacy.RefusalCode}/{legacy.RefusalReason}");
    MethodInfo oracle = FindOracle(suffix + "Compound", profile.RuntimeType);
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
            _ => throw new InvalidOperationException("Unexpected oracle return type.")
        };
        BigInteger compoundBits = Evaluate(compound.Function!, left, right);
        BigInteger simpleBits = Evaluate(simple.Function!, left, right);
        Require(compoundBits == expectedBits && simpleBits == expectedBits,
            $"{suffix} oracle/equivalence mismatch for ({left}, {right}): compound={compoundBits}, simple={simpleBits}, oracle={expectedBits}.");
        oracleComparisons += 2;
        if (compound.Function!.Blocks.SelectMany(block => block.Instructions).Any(instruction => instruction.Opcode == BehavioralOpcode.Add) &&
            Evaluate(compound.Function!, left, right, BehavioralOpcode.Subtract) != expectedBits)
            mutationDivergences++;
    }
}
Require(oracleComparisons == 424 && mutationDivergences == 166,
    $"Expected broad boundary oracle comparison and semantic mutation divergence; comparisons={oracleComparisons}, mutation={mutationDivergences}.");

IMethodSymbol branchSymbol = FindBranchMethod();
BehavioralControlFlowIrResult branchLegacy = builder.Build(compilation, branchSymbol);
const string LegacyCompoundRefusal = "Each arm operation must be an exact-type pure scalar local assignment.";
Require(!branchLegacy.Accepted && branchLegacy.RefusalCode == "BIRCFG0001" && branchLegacy.RefusalReason == LegacyCompoundRefusal,
    $"Legacy Build must preserve the prior exact compound-assignment refusal profile: {branchLegacy.RefusalCode}/{branchLegacy.RefusalReason}.");
BehavioralControlFlowIrResult branchShared = builder.BuildPureAssignmentCfg(compilation, branchSymbol);
Require(branchShared.Accepted,
    $"The shared CFG must represent the bounded branch compound-add shape without changing legacy Build: {branchShared.RefusalCode}/{branchShared.RefusalReason}.");
Console.WriteLine($"legacy branch refusal preserved: {branchLegacy.RefusalCode}/{branchLegacy.RefusalReason}; shared branch validation=PASS");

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

IOperation FindCompoundOperation(string methodName)
{
    IMethodSymbol symbol = exactType.GetMembers(methodName).OfType<IMethodSymbol>().Single();
    return ((IMethodBodyOperation)compilation.GetSemanticModel(
        symbol.DeclaringSyntaxReferences.Single().SyntaxTree).GetOperation(
            symbol.DeclaringSyntaxReferences.Single().GetSyntax())!).Descendants()
        .OfType<ICompoundAssignmentOperation>().Single();
}

Require(FindCompoundOperation("CheckedCompound") is ICompoundAssignmentOperation { IsChecked: true, OperatorMethod: null },
    "Checked built-in compound operation must be identified precisely.");
RequireRefusal("checked", "CheckedCompound", SpecialType.System_Int32, SpecialType.System_Int32,
    "Only built-in unchecked addition and subtraction compound assignments are supported.");
Require(FindCompoundOperation("NarrowingCompound") is ICompoundAssignmentOperation narrow &&
        (!narrow.InConversion.IsIdentity || !narrow.OutConversion.IsIdentity),
    "byte compound addition must expose numeric promotion/narrowing conversions.");
RequireRefusal("narrowing-byte", "NarrowingCompound", SpecialType.System_Byte, SpecialType.System_Byte,
    "Compound addition requires an exact local scalar type and identity input/output conversions.");
Require(FindCompoundOperation("PromotedCompound") is ICompoundAssignmentOperation promoted &&
        (!promoted.InConversion.IsIdentity || !promoted.OutConversion.IsIdentity),
    "short compound addition must expose numeric promotion/narrowing conversions.");
RequireRefusal("promoted-short", "PromotedCompound", SpecialType.System_Int16, SpecialType.System_Int16,
    "Compound addition requires an exact local scalar type and identity input/output conversions.");
Require(FindCompoundOperation("OverloadedCompound") is ICompoundAssignmentOperation { OperatorMethod: not null },
    "User-defined compound operation must be identified precisely.");
RequireRefusal("overloaded", "OverloadedCompound", SpecialType.System_Int32, SpecialType.System_Int32);

Console.WriteLine($"BIR unchecked compound-add acceptance PASS: sourceSha256={sourceSha256}; oracleComparisons={oracleComparisons}; mutationDivergences={mutationDivergences}; acceptedProfiles=int32/uint32/int64/uint64 identity conversions only; legacy Build refusal preserved; checked/overloaded/promoted/narrowing forms refused; unchecked compound subtraction is covered by the separate CompoundAssignmentArithmetic fixture; DiagnosticOnly/NotAdmitted.");
