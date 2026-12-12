using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha256(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

const string comparisonFixture = "namespace Fixture;\n" +
    "public static class Exact {\n" +
    "  public static bool LongEqual(long left, long right) => left == right;\n" +
    "  public static bool LongNotEqual(long left, long right) => left != right;\n" +
    "  public static bool LongLess(long left, long right) => left < right;\n" +
    "  public static bool LongLessEqual(long left, long right) => left <= right;\n" +
    "  public static bool LongGreater(long left, long right) => left > right;\n" +
    "  public static bool LongGreaterEqual(long left, long right) => left >= right;\n" +
    "  public static bool ULongEqual(ulong left, ulong right) => left == right;\n" +
    "  public static bool ULongNotEqual(ulong left, ulong right) => left != right;\n" +
    "  public static bool ULongLess(ulong left, ulong right) => left < right;\n" +
    "  public static bool ULongLessEqual(ulong left, ulong right) => left <= right;\n" +
    "  public static bool ULongGreater(ulong left, ulong right) => left > right;\n" +
    "  public static bool ULongGreaterEqual(ulong left, ulong right) => left >= right;\n" +
    "}\n";

Require(Sha256(comparisonFixture) == "e6560b3cff73d24941c54ff16f1083d33902989a0c164d60f05b6e0922a46cae",
    $"Pinned scalar comparison fixture bytes changed: {Sha256(comparisonFixture)}.");

static CSharpCompilation Compile(string source, string assemblyName)
{
    string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    return CSharpCompilation.Create(assemblyName,
        [CSharpSyntaxTree.ParseText(source, path: "comparison-fixture.cs")],
        paths.Select(path => MetadataReference.CreateFromFile(path)),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
}

static IEnumerable<IOperation> DescendantsAndSelf(IOperation root)
{
    var pending = new Stack<IOperation>();
    pending.Push(root);
    while (pending.TryPop(out IOperation? operation))
    {
        yield return operation;
        foreach (IOperation child in operation.ChildOperations.Reverse()) pending.Push(child);
    }
}

static IMethodSymbol ExactMethod(CSharpCompilation compilation, string name, SpecialType operandType)
{
    INamedTypeSymbol exact = compilation.GetTypeByMetadataName("Fixture.Exact")!;
    return exact.GetMembers(name).OfType<IMethodSymbol>().Single(method =>
        method.ReturnType.SpecialType == SpecialType.System_Boolean &&
        method.Parameters.Select(parameter => parameter.Type.SpecialType)
            .SequenceEqual(new[] { operandType, operandType }));
}

static MethodInfo LoadOracle(CSharpCompilation compilation, string name, SpecialType operandType)
{
    using var image = new MemoryStream();
    Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
    Require(emitted.Success, "Independent comparison oracle must compile: " +
        string.Join(" | ", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
    Assembly assembly = Assembly.Load(image.ToArray());
    Type runtimeType = assembly.GetType("Fixture.Exact", throwOnError: true)!;
    Type operandRuntimeType = operandType switch
    {
        SpecialType.System_Int64 => typeof(long),
        SpecialType.System_UInt64 => typeof(ulong),
        _ => throw new InvalidOperationException("Unsupported oracle operand type.")
    };
    return runtimeType.GetMethod(name, BindingFlags.Public | BindingFlags.Static, binder: null,
        types: [operandRuntimeType, operandRuntimeType], modifiers: null)!;
}

static ulong Bits(object value) => value switch
{
    long number => unchecked((ulong)number),
    ulong number => number,
    _ => throw new InvalidOperationException("Expected Int64 or UInt64 comparison input.")
};

static bool Evaluate(BehavioralScalarFunction function, object left, object right)
{
    var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
    Dictionary<string, BehavioralScalarType> types = function.Instructions
        .ToDictionary(instruction => instruction.Result, instruction => instruction.Type, StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Instructions)
    {
        ulong Operand(int index) => values[instruction.Operands[index]];
        ulong value = instruction.Opcode switch
        {
            BehavioralOpcode.Argument when instruction.ArgumentOrdinal == 0 => Bits(left),
            BehavioralOpcode.Argument when instruction.ArgumentOrdinal == 1 => Bits(right),
            BehavioralOpcode.Equal => Operand(0) == Operand(1) ? 1UL : 0UL,
            BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? 1UL : 0UL,
            BehavioralOpcode.LessThan => Compare(Operand(0), Operand(1), types[instruction.Operands[0]]) < 0 ? 1UL : 0UL,
            BehavioralOpcode.LessThanOrEqual => Compare(Operand(0), Operand(1), types[instruction.Operands[0]]) <= 0 ? 1UL : 0UL,
            BehavioralOpcode.GreaterThan => Compare(Operand(0), Operand(1), types[instruction.Operands[0]]) > 0 ? 1UL : 0UL,
            BehavioralOpcode.GreaterThanOrEqual => Compare(Operand(0), Operand(1), types[instruction.Operands[0]]) >= 0 ? 1UL : 0UL,
            _ => throw new InvalidOperationException($"Unexpected opcode in comparison fixture: {instruction.Opcode}.")
        };
        values.Add(instruction.Result, value);
    }
    return values[function.ReturnValue] != 0;
}

static int Compare(ulong left, ulong right, BehavioralScalarType operandType) => operandType.IsSigned
    ? unchecked((long)left).CompareTo(unchecked((long)right))
    : left.CompareTo(right);

var compilation = Compile(comparisonFixture, "Int64ComparisonFixture");
Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "The oracle fixture must compile without errors.");

var signedBoundaries = new long[]
{
    long.MinValue, long.MinValue + 1, long.MinValue / 2, -2, -1, 0, 1, 2,
    long.MaxValue - 1, long.MaxValue
};
var unsignedBoundaries = new ulong[]
{
    0, 1, 2, 0x7fff_ffff_ffff_fffe, 0x7fff_ffff_ffff_ffff, 0x8000_0000_0000_0000,
    0x8000_0000_0000_0001, ulong.MaxValue - 1, ulong.MaxValue - 2, ulong.MaxValue
};

static ulong Next(ref ulong state)
{
    state ^= state >> 12;
    state ^= state << 25;
    state ^= state >> 27;
    return state * 0x2545F4914F6CDD1DUL;
}

const int RandomVectorCount = 2048;
var signedPairs = new List<(long Left, long Right)>(signedBoundaries.Length * signedBoundaries.Length + RandomVectorCount);
foreach (long left in signedBoundaries)
foreach (long right in signedBoundaries)
    signedPairs.Add((left, right));
ulong signedState = 0x9E3779B97F4A7C15UL;
for (int index = 0; index < RandomVectorCount; index++)
    signedPairs.Add((unchecked((long)Next(ref signedState)), unchecked((long)Next(ref signedState))));

var unsignedPairs = new List<(ulong Left, ulong Right)>(unsignedBoundaries.Length * unsignedBoundaries.Length + RandomVectorCount);
foreach (ulong left in unsignedBoundaries)
foreach (ulong right in unsignedBoundaries)
    unsignedPairs.Add((left, right));
ulong unsignedState = 0xD1B54A32D192ED03UL;
for (int index = 0; index < RandomVectorCount; index++)
    unsignedPairs.Add((Next(ref unsignedState), Next(ref unsignedState)));

var operations = new (string Name, BehavioralOpcode Opcode)[]
{
    ("Equal", BehavioralOpcode.Equal),
    ("NotEqual", BehavioralOpcode.NotEqual),
    ("Less", BehavioralOpcode.LessThan),
    ("LessEqual", BehavioralOpcode.LessThanOrEqual),
    ("Greater", BehavioralOpcode.GreaterThan),
    ("GreaterEqual", BehavioralOpcode.GreaterThanOrEqual)
};
var builder = new RoslynBehavioralScalarBuilder();
var validator = new BehavioralScalarIrValidator();
int comparisonCases = 0;
BehavioralScalarFunction? unsignedGreaterFunction = null;

foreach ((string prefix, SpecialType operandType, IReadOnlyList<(object Left, object Right)> pairs) in new[]
{
    ("Long", SpecialType.System_Int64,
        (IReadOnlyList<(object Left, object Right)>)signedPairs.Select(pair => ((object)pair.Left, (object)pair.Right)).ToArray()),
    ("ULong", SpecialType.System_UInt64,
        (IReadOnlyList<(object Left, object Right)>)unsignedPairs.Select(pair => ((object)pair.Left, (object)pair.Right)).ToArray())
})
{
    foreach ((string operationName, BehavioralOpcode expectedOpcode) in operations)
    {
        string methodName = prefix + operationName;
        IMethodSymbol symbol = ExactMethod(compilation, methodName, operandType);
        BehavioralIrResult result = builder.Build(compilation, symbol);
        Require(result.Accepted, $"{methodName} must lower as a diagnostic built-in comparison: {result.RefusalCode} {result.RefusalReason}.");
        BehavioralScalarFunction function = result.Function!;
        bool signed = operandType == SpecialType.System_Int64;
        int[] argumentOrdinals = function.Instructions.Where(instruction => instruction.Opcode == BehavioralOpcode.Argument)
            .Select(instruction => instruction.ArgumentOrdinal!.Value).Order().ToArray();
        Require(function.Parameters.Count == 2 &&
                function.Parameters.All(type => type.Width == 64 && type.IsSigned == signed && !type.IsBoolean) &&
                function.ReturnType is { Width: 1, IsBoolean: true, IsSigned: false } &&
                function.Instructions.Count == 3 && argumentOrdinals.SequenceEqual(new[] { 0, 1 }) &&
                function.Instructions.Count(instruction => instruction.Opcode == expectedOpcode) == 1,
            $"{methodName} must retain exact 64-bit {(signed ? "signed" : "unsigned")} operands and a Boolean/i1 result.");
        Require(validator.Validate(function.Instructions, function.ReturnType, function.ReturnValue, out string? reason),
            $"{methodName} exact typed IR must validate: {reason}.");
        MethodInfo oracle = LoadOracle(compilation, methodName, operandType);
        foreach ((object left, object right) in pairs)
        {
            bool expected = (bool)oracle.Invoke(null, [left, right])!;
            bool actual = Evaluate(function, left, right);
            Require(actual == expected,
                $"{methodName} mismatch at left={left}, right={right}: BIR={actual}, C#={expected}.");
            comparisonCases++;
        }
        if (methodName == "ULongGreater") unsignedGreaterFunction = function;
    }
}

Require(signedPairs.Count == 2_148 && unsignedPairs.Count == 2_148 && comparisonCases == 25_776,
    $"Expected 10×10 boundary pairs plus 2,048 seeded pairs per operand type and all 12 operations; observed {signedPairs.Count}/{unsignedPairs.Count}/{comparisonCases}.");

BehavioralScalarFunction originalUnsignedGreater = unsignedGreaterFunction!;
BehavioralScalarType signedLongType = new("long", 64, true, false);
BehavioralScalarFunction signednessMutation = originalUnsignedGreater with
{
    Parameters = [signedLongType, signedLongType],
    Instructions = originalUnsignedGreater.Instructions.Select(instruction =>
        instruction.Opcode == BehavioralOpcode.Argument ? instruction with { Type = signedLongType } : instruction).ToArray()
};
Require(validator.Validate(signednessMutation.Instructions, signednessMutation.ReturnType,
        signednessMutation.ReturnValue, out string? mutationReason),
    $"Signedness mutation should remain structurally valid to test semantic sensitivity: {mutationReason}.");
ulong highBit = 0x8000_0000_0000_0000UL;
Require(Evaluate(originalUnsignedGreater, highBit, 1UL) && !Evaluate(signednessMutation, highBit, 1UL),
    "Changing a structurally valid UInt64 greater-than graph to signed Int64 comparison must expose a high-bit semantic mismatch.");

BehavioralInstruction comparisonInstruction = originalUnsignedGreater.Instructions
    .Single(instruction => instruction.Opcode == BehavioralOpcode.GreaterThan);
BehavioralScalarFunction wrongComparisonResultType = originalUnsignedGreater with
{
    ReturnType = signedLongType,
    Instructions = originalUnsignedGreater.Instructions.Select(instruction =>
        instruction.Result == comparisonInstruction.Result ? instruction with { Type = signedLongType } : instruction).ToArray()
};
Require(!validator.Validate(wrongComparisonResultType.Instructions, wrongComparisonResultType.ReturnType,
        wrongComparisonResultType.ReturnValue, out _),
    "Validator must reject a comparison whose result is forged as a non-Boolean scalar.");

const string mixedWidthSource = "namespace Fixture; public static class Exact { " +
    "public static bool Mixed(ulong left, long right) => left < right; }";
var mixedCompilation = Compile(mixedWidthSource, "MixedWidthComparisonFixture");
IMethodSymbol mixedSymbol = mixedCompilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("Mixed").OfType<IMethodSymbol>().Single();
BehavioralIrResult mixedResult = builder.Build(mixedCompilation, mixedSymbol);
string mixedErrors = string.Join(" | ", mixedCompilation.GetDiagnostics()
    .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
    .Select(diagnostic => diagnostic.Id + ":" + diagnostic.GetMessage()));
Require(mixedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Id is "CS0019" or "CS0034") && !mixedResult.Accepted,
    $"A non-promotable mixed UInt64/Int64 comparison must remain refused: diagnostics={mixedErrors}; result={mixedResult.RefusalCode}/{mixedResult.RefusalReason}.");

const string overloadedSource = "namespace Fixture; public readonly struct Wrapped { " +
    "public static bool operator <(Wrapped left, Wrapped right) => false; " +
    "public static bool operator >(Wrapped left, Wrapped right) => true; } " +
    "public static class Exact { public static bool Overloaded(Wrapped left, Wrapped right) => left < right; }";
var overloadedCompilation = Compile(overloadedSource, "OverloadedComparisonFixture");
IMethodSymbol overloadedSymbol = overloadedCompilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("Overloaded").OfType<IMethodSymbol>().Single();
var overloadedSyntax = (Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax)overloadedSymbol.DeclaringSyntaxReferences.Single().GetSyntax();
var overloadedBody = (IMethodBodyOperation)overloadedCompilation.GetSemanticModel(overloadedSyntax.SyntaxTree)
    .GetOperation(overloadedSyntax)!;
var overloadedBinary = DescendantsAndSelf(overloadedBody).OfType<IBinaryOperation>().Single();
Require(overloadedBinary.OperatorMethod is not null && !builder.Build(overloadedCompilation, overloadedSymbol).Accepted,
    "A user-defined comparison operator and its non-scalar signature must be refused.");
int emittedInstructions = 0;
var lowerer = new BehavioralScalarExpressionLowerer((_, _, _, _, _, _, _) =>
    "v" + emittedInstructions++,
    new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default),
    new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default),
    CancellationToken.None);
bool overloadedRefused = false;
try { _ = lowerer.Lower(overloadedBinary); }
catch (BehavioralExpressionRefusalException) { overloadedRefused = true; }
Require(overloadedRefused && emittedInstructions == 0,
    "The shared expression lowerer must refuse the overloaded operator before emitting scalar instructions.");

Console.WriteLine($"BIR Int64 comparisons PASS: 6 built-in operators × signed long and unsigned ulong; {comparisonCases} exhaustive-boundary + deterministic oracle cases; high-bit signedness mutation detected; invalid result type, mixed-width, and overloaded-operator refusals checked. Status=DiagnosticOnly/NotAdmitted.");

