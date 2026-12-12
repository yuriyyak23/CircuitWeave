using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

const string Source = """
namespace EffectfulPropertyProbe;
public static class Fixture
{
    public static int GetterCalls;

    public static byte Effectful
    {
        get
        {
            GetterCalls++;
            return 0xD3;
        }
    }

    public static byte Select(bool chooseProperty, byte fallback)
    {
        byte result;
        if (chooseProperty) result = Effectful;
        else result = fallback;
        return result;
    }
}
""";

string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
Console.WriteLine($"source-sha256={sourceSha256}");

string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Order(StringComparer.Ordinal)
    .ToArray();
var runtimeReferencePins = referencePaths.Select(path => new
{
    path,
    bytes = new FileInfo(path).Length,
    sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))
}).ToArray();
File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "runtime-reference-pins.json"),
    JsonSerializer.Serialize(runtimeReferencePins, new JsonSerializerOptions { WriteIndented = true }),
    new UTF8Encoding(false));

SyntaxTree tree = CSharpSyntaxTree.ParseText(Source, path: "effectful-property-fixture.cs");
MetadataReference[] references = referencePaths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var compilation = CSharpCompilation.Create("EffectfulPropertyProbe", [tree], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Pinned C# source must compile: " + string.Join(" | ", errors.Select(e => e.ToString())));

MethodDeclarationSyntax declaration = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
    .Single(method => method.Identifier.ValueText == "Select");
IMethodSymbol method = compilation.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;
Require(method.IsStatic && method.DeclaringSyntaxReferences.Length == 1 &&
        method.ReturnType.SpecialType == SpecialType.System_Byte &&
        method.Parameters.Select(p => p.Type.SpecialType)
            .SequenceEqual([SpecialType.System_Boolean, SpecialType.System_Byte]),
    "Exact owned symbol must be static Select(bool, byte): byte.");

IMethodBodyOperation body = (IMethodBodyOperation)compilation.GetSemanticModel(tree).GetOperation(declaration)!;
ControlFlowGraph cfg = ControlFlowGraph.Create(body);
BasicBlock condition = cfg.Blocks.Single(block => block.ConditionalSuccessor is not null);
BasicBlock trueArm = condition.ConditionKind == ControlFlowConditionKind.WhenTrue
    ? condition.ConditionalSuccessor!.Destination!
    : condition.FallThroughSuccessor!.Destination!;
BasicBlock falseArm = ReferenceEquals(trueArm, condition.ConditionalSuccessor!.Destination)
    ? condition.FallThroughSuccessor!.Destination!
    : condition.ConditionalSuccessor.Destination!;
Require(cfg.Blocks.Length == 6 &&
        cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) == 1 &&
        cfg.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) == 1 &&
        condition.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
        condition.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
        trueArm != falseArm && trueArm.Operations.Length == 1 && falseArm.Operations.Length == 1 &&
        trueArm.BranchValue is null && falseArm.BranchValue is null &&
        trueArm.ConditionalSuccessor is null && falseArm.ConditionalSuccessor is null &&
        trueArm.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
        falseArm.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
        ReferenceEquals(trueArm.FallThroughSuccessor.Destination, falseArm.FallThroughSuccessor.Destination),
    $"Expected exact six-block single-diamond CFG with one operation per arm; blocks={cfg.Blocks.Length}, trueOps={trueArm.Operations.Length}, falseOps={falseArm.Operations.Length}.");

static ISimpleAssignmentOperation Assignment(BasicBlock arm)
{
    if (arm.Operations.SingleOrDefault() is IExpressionStatementOperation
        { Operation: ISimpleAssignmentOperation { IsRef: false } assignment })
        return assignment;
    throw new InvalidOperationException("Each arm must contain one simple local assignment.");
}
ISimpleAssignmentOperation trueAssignment = Assignment(trueArm);
ISimpleAssignmentOperation falseAssignment = Assignment(falseArm);
Require(trueAssignment.Target is ILocalReferenceOperation &&
        falseAssignment.Target is ILocalReferenceOperation &&
        trueAssignment.Value is IPropertyReferenceOperation property &&
        property.Instance is null && property.Property.IsStatic &&
        property.Property.GetMethod is { IsStatic: true } &&
        property.Kind.ToString() == "PropertyReference" &&
        falseAssignment.Value is IParameterReferenceOperation,
    "The true arm must read the exact static property and the false arm must copy the fallback parameter.");
Require(trueAssignment.Target!.Type?.SpecialType == SpecialType.System_Byte &&
        trueAssignment.Value.Type?.SpecialType == SpecialType.System_Byte &&
        falseAssignment.Target!.Type?.SpecialType == SpecialType.System_Byte &&
        falseAssignment.Value.Type?.SpecialType == SpecialType.System_Byte,
    "Both arms must be exact-type byte assignments.");

var oracleImage = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(oracleImage);
Require(emit.Success, "Independent C# oracle must emit: " +
    string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());
Type fixtureType = oracleAssembly.GetType("EffectfulPropertyProbe.Fixture", throwOnError: true)!;
FieldInfo callsField = fixtureType.GetField("GetterCalls", BindingFlags.Public | BindingFlags.Static)!;
MethodInfo oracle = fixtureType.GetMethod("Select", BindingFlags.Public | BindingFlags.Static)!;
callsField.SetValue(null, 0);
byte oracleValue = (byte)oracle.Invoke(null, [true, (byte)7])!;
Require(oracleValue == 0xD3 && (int)callsField.GetValue(null)! == 1,
    "Compiled-C# control must invoke the property getter exactly once and observe its value.");

callsField.SetValue(null, 0);
var builder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralControlFlowIrResult legacy = builder.Build(compilation, method);
BehavioralControlFlowIrResult shared = builder.BuildPureAssignmentCfg(compilation, method);
const string expectedReason = "Unsupported operation kind PropertyReference.";
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001",
    $"Legacy Build must refuse the effectful property getter; got {legacy.RefusalCode}/{legacy.RefusalReason}.");
Require(!shared.Accepted && shared.RefusalCode == "BIRCFG0001",
    $"Shared CFG lowering must refuse the effectful property getter; got {shared.RefusalCode}/{shared.RefusalReason}.");
Require((int)callsField.GetValue(null)! == 0,
    "Neither lowering path may execute the compiled-C# property getter.");
Require(legacy.RefusalReason == expectedReason && shared.RefusalReason == expectedReason,
    $"Expected equal exact effect refusal reasons; legacy={legacy.RefusalReason}; shared={shared.RefusalReason}.");

Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; exactSymbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; cfgBlocks={cfg.Blocks.Length}; trueOps={trueArm.Operations.Length}; falseOps={falseArm.Operations.Length}; propertyKind={trueAssignment.Value.Kind}; oracleGetterCalls=1; loweringGetterCalls={(int)callsField.GetValue(null)!}; legacy={legacy.RefusalCode}/{legacy.RefusalReason}; shared={shared.RefusalCode}/{shared.RefusalReason}; sourceSha256={sourceSha256}.");
