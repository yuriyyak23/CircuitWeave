using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha256(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

static CSharpCompilation Compile(string assemblyName, IEnumerable<(string Path, string Source)> sources)
{
    string? tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
    if (string.IsNullOrWhiteSpace(tpa)) throw new InvalidOperationException("Trusted platform assemblies are unavailable.");
    MetadataReference[] references = tpa.Split(Path.PathSeparator).Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    SyntaxTree[] trees = sources.Select(source => CSharpSyntaxTree.ParseText(source.Source, path: source.Path)).ToArray();
    return CSharpCompilation.Create(assemblyName, trees, references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
}

static IMethodSymbol ExactMethod(CSharpCompilation compilation, string name)
{
    INamedTypeSymbol type = compilation.GetTypeByMetadataName("Fixture.Exact")
        ?? throw new InvalidOperationException("Exact fixture type is missing.");
    return type.GetMembers(name).OfType<IMethodSymbol>().Single();
}

static ulong Evaluate(BehavioralScalarControlFlowFunction function, ulong[] inputs)
{
    var slots = new Dictionary<string, int>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
        slots.Add(instruction.Result, slots.Count);
    foreach (BehavioralBlockArgument merge in function.BlockArguments)
        slots.Add(merge.Id, slots.Count);
    var values = new ulong[slots.Count];
    var blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
    var merges = function.BlockArguments.GroupBy(merge => merge.BlockId)
        .ToDictionary(group => group.Key, group => group.ToArray());
    string current = function.EntryBlock;
    string? predecessor = null;
    for (int step = 0; step < function.Blocks.Count; step++)
    {
        BehavioralBasicBlock block = blocks[current];
        if (predecessor is not null && merges.TryGetValue(current, out BehavioralBlockArgument[]? arguments))
            foreach (BehavioralBlockArgument argument in arguments)
                values[slots[argument.Id]] = values[slots[argument.IncomingByPredecessor[predecessor]]];
        foreach (BehavioralInstruction instruction in block.Instructions)
        {
            ulong operand = instruction.Operands.Count == 0 ? 0 : values[slots[instruction.Operands[0]]];
            ulong value = instruction.Opcode switch
            {
                BehavioralOpcode.Argument => inputs[instruction.ArgumentOrdinal!.Value],
                BehavioralOpcode.Constant => unchecked((ulong)(instruction.ConstantBits!.Value & ((BigInteger.One << instruction.Type.Width) - BigInteger.One))),
                BehavioralOpcode.Copy or BehavioralOpcode.Convert => operand,
                _ => throw new InvalidOperationException("Unexpected positive-control opcode: " + instruction.Opcode)
            };
            values[slots[instruction.Result]] = instruction.Type.Width == 64 ? value : value & ((1UL << instruction.Type.Width) - 1);
        }
        switch (block.Terminator)
        {
            case { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target }:
                predecessor = block.Id; current = target; break;
            case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition, TrueTarget: { } yes, FalseTarget: { } no }:
                predecessor = block.Id; current = values[slots[condition]] == 0 ? no : yes; break;
            case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } result }:
                return values[slots[result]];
            default:
                throw new InvalidOperationException("Unexpected positive-control terminator.");
        }
    }
    throw new InvalidOperationException("Positive-control BIR exceeded block bound.");
}

const string PartialDeclaration = """
namespace Fixture;
public static partial class Exact
{
    public static partial byte Partial(bool chooseLeft, byte left, byte right);
}
""";
const string PartialImplementation = """
namespace Fixture;
public static partial class Exact
{
    public static partial byte Partial(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = left;
        else result = right;
        return result;
    }
}
""";
const string PositiveSource = """
namespace Fixture;
public static class Exact
{
    public static byte Choose(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft) result = left;
        else result = right;
        return result;
    }
}
""";

Require(Sha256(PartialDeclaration) == "354952e7179e2479af388a524ee4e97661d48a7f9e001ca9a2ab845bdb76a021", "Partial declaration bytes changed: " + Sha256(PartialDeclaration));
Require(Sha256(PartialImplementation) == "17246ee9595236c820ce274d1ac4b2f190628680e693e46d79a1473341de2ac3", "Partial implementation bytes changed: " + Sha256(PartialImplementation));
Require(Sha256(PositiveSource) == "97f2442febe7c56d34e5cde6c8eac0935d50ec5c6a98d0b166e68878ab370c98", "Positive control bytes changed: " + Sha256(PositiveSource));
CSharpCompilation partialCompilation = Compile("BuildPartialSymbolReasonProbe.Partial", [
    ("partial-declaration.cs", PartialDeclaration), ("partial-implementation.cs", PartialImplementation)]);
Diagnostic[] partialErrors = partialCompilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(partialErrors.Length == 0, "Partial fixture must compile: " + string.Join(" | ", partialErrors.Select(error => error.ToString())));
IMethodSymbol partialSymbol = ExactMethod(partialCompilation, "Partial");
IMethodSymbol partialImplementation = partialSymbol.PartialImplementationPart
    ?? throw new InvalidOperationException("Partial definition does not link to an implementation symbol.");
Require(partialSymbol.DeclaringSyntaxReferences.Length == 1 && partialImplementation.DeclaringSyntaxReferences.Length == 1 &&
        SymbolEqualityComparer.Default.Equals(partialImplementation.PartialDefinitionPart, partialSymbol),
    $"Each exact partial method symbol should own one declaration and link to its counterpart; definitionRefs={partialSymbol.DeclaringSyntaxReferences.Length}, implementationRefs={partialImplementation.DeclaringSyntaxReferences.Length}.");
var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult definitionLegacy = builder.Build(partialCompilation, partialSymbol);
BehavioralControlFlowIrResult definitionShared = builder.BuildPureAssignmentCfg(partialCompilation, partialSymbol);
BehavioralControlFlowIrResult implementationLegacy = builder.Build(partialCompilation, partialImplementation);
BehavioralControlFlowIrResult implementationShared = builder.BuildPureAssignmentCfg(partialCompilation, partialImplementation);
Require(implementationLegacy.Accepted && implementationShared.Accepted,
    $"A single-declaration partial implementation should pass the declaration-count guard: legacy={implementationLegacy.RefusalCode}/{implementationLegacy.RefusalReason}; shared={implementationShared.RefusalCode}/{implementationShared.RefusalReason}.");

CSharpCompilation positiveCompilation = Compile("BuildPartialSymbolReasonProbe.Positive", [("positive-control.cs", PositiveSource)]);
Diagnostic[] positiveErrors = positiveCompilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
Require(positiveErrors.Length == 0, "Positive scalar control must compile: " + string.Join(" | ", positiveErrors.Select(error => error.ToString())));
IMethodSymbol positiveSymbol = ExactMethod(positiveCompilation, "Choose");
BehavioralControlFlowIrResult positiveLegacy = builder.Build(positiveCompilation, positiveSymbol);
BehavioralControlFlowIrResult positiveShared = builder.BuildPureAssignmentCfg(positiveCompilation, positiveSymbol);
Require(positiveLegacy.Accepted && positiveLegacy.Function is not null && positiveShared.Accepted && positiveShared.Function is not null,
    $"Positive control must be accepted by both paths: legacy={positiveLegacy.RefusalCode}/{positiveLegacy.RefusalReason}; shared={positiveShared.RefusalCode}/{positiveShared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(positiveLegacy.Function!, out string? legacyError), "Legacy positive control validation failed: " + legacyError);
Require(new BehavioralScalarIrValidator().Validate(positiveShared.Function!, out string? sharedError), "Shared positive control validation failed: " + sharedError);
var oracleContext = new AssemblyLoadContext("BIR-build-partial-positive-oracle", isCollectible: true);
Assembly oracleAssembly = oracleContext.LoadFromStream(new MemoryStream(Emit(positiveCompilation)));
MethodInfo oracle = oracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
int oracleCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    ulong[] inputs = [choose == 0 ? 0UL : 1UL, (byte)left, (byte)right];
    byte expected = (byte)oracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte oldValue = (byte)Evaluate(positiveLegacy.Function!, inputs);
    byte newValue = (byte)Evaluate(positiveShared.Function!, inputs);
    Require(expected == oldValue && expected == newValue,
        $"Positive oracle mismatch at ({choose != 0}, {left}, {right}): C#={expected}, legacy={oldValue}, shared={newValue}.");
    oracleCases++;
}
Require(oracleCases == 131_072, "Expected 131072 positive control vectors, got " + oracleCases);

Console.WriteLine("RESULT=DiagnosticOnly/NotAdmitted");
Console.WriteLine($"partialDeclarationSha256={Sha256(PartialDeclaration)}; partialImplementationSha256={Sha256(PartialImplementation)}");
Console.WriteLine($"partialDefinition={partialSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; definitionRefs={partialSymbol.DeclaringSyntaxReferences.Length}; legacy={definitionLegacy.RefusalCode}/{definitionLegacy.RefusalReason}; shared={definitionShared.RefusalCode}/{definitionShared.RefusalReason}");
Console.WriteLine($"partialImplementation={partialImplementation.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; implementationRefs={partialImplementation.DeclaringSyntaxReferences.Length}; accepted={implementationLegacy.Accepted && implementationShared.Accepted}; legacy={implementationLegacy.RefusalCode}/{implementationLegacy.RefusalReason}; shared={implementationShared.RefusalCode}/{implementationShared.RefusalReason}");
Console.WriteLine($"positiveSymbol={positiveSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; accepted=true; oracleCases={oracleCases}");

static byte[] Emit(CSharpCompilation compilation)
{
    using var stream = new MemoryStream();
    Microsoft.CodeAnalysis.Emit.EmitResult result = compilation.Emit(stream);
    Require(result.Success, "Positive oracle emit failed: " + string.Join(" | ", result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
    return stream.ToArray();
}








