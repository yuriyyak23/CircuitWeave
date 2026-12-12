using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
const string Source = """
namespace ArmOperationLimitProbe;
public static class Fixture
{
    public static byte SelectPure(bool chooseLeft, byte left, byte right)
    { byte result; if (chooseLeft) result = left; else result = right; return result; }
    public static byte SelectSeventeen(bool chooseLeft, byte left, byte right)
    {
        byte result;
        if (chooseLeft)
        {
            result = left; result = right; result = left; result = right;
            result = left; result = right; result = left; result = right;
            result = left; result = right; result = left; result = right;
            result = left; result = right; result = left; result = right;
            result = left;
        }
        else result = right;
        return result;
    }
}
""";
string sourceHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
string[] refs = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
MetadataReference[] metadata = refs.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var tree = CSharpSyntaxTree.ParseText(Source, path: "arm-operation-limit.cs");
var compilation = CSharpCompilation.Create("ArmOperationLimitProbe", [tree], metadata, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(errors.Length == 0, "Source compilation errors: " + string.Join(" | ", errors.Select(e => e.ToString())));
IMethodSymbol Method(string name) => compilation.GetTypeByMetadataName("ArmOperationLimitProbe.Fixture")!.GetMembers(name).OfType<IMethodSymbol>().Single();
ControlFlowGraph Graph(string name) => ControlFlowGraph.Create((IMethodBodyOperation)compilation.GetSemanticModel(tree).GetOperation(tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name))!);
var candidateGraph = Graph("SelectSeventeen");
var cond = candidateGraph.Blocks.Single(b => b.ConditionalSuccessor is not null);
var trueBlock = cond.ConditionKind == ControlFlowConditionKind.WhenTrue ? cond.ConditionalSuccessor!.Destination! : cond.FallThroughSuccessor!.Destination!;
var falseBlock = ReferenceEquals(trueBlock, cond.ConditionalSuccessor!.Destination) ? cond.FallThroughSuccessor!.Destination! : cond.ConditionalSuccessor.Destination!;
var join = trueBlock.FallThroughSuccessor!.Destination!;
Require(candidateGraph.Blocks.Length == 6 && trueBlock.Operations.Length == 17 && falseBlock.Operations.Length == 1 && ReferenceEquals(falseBlock.FallThroughSuccessor!.Destination, join) && join.BranchValue is ILocalReferenceOperation,
    $"Expected exact six-block direct diamond with 17/1 arm ops; blocks={candidateGraph.Blocks.Length}, arms={trueBlock.Operations.Length}/{falseBlock.Operations.Length}.");
foreach (IOperation op in trueBlock.Operations.Concat(falseBlock.Operations))
    Require(op is IExpressionStatementOperation { Operation: ISimpleAssignmentOperation { Target: ILocalReferenceOperation, Value: IParameterReferenceOperation } }, "Every arm op must be an exact pure local copy.");
var builder = new RoslynBehavioralScalarControlFlowBuilder();
var pureLegacy = builder.Build(compilation, Method("SelectPure")); var pureShared = builder.BuildPureAssignmentCfg(compilation, Method("SelectPure"));
Require(pureLegacy.Accepted && pureShared.Accepted, $"Pure control refused: legacy={pureLegacy.RefusalCode}/{pureLegacy.RefusalReason}, shared={pureShared.RefusalCode}/{pureShared.RefusalReason}.");
var legacy = builder.Build(compilation, Method("SelectSeventeen")); var shared = builder.BuildPureAssignmentCfg(compilation, Method("SelectSeventeen"));
const string expected = "True/false CFG arms must each have one to sixteen operations and a direct edge to the join.";
Require(!legacy.Accepted && legacy.RefusalCode == "BIRCFG0001" && legacy.RefusalReason == expected, $"Expected legacy arm-operation bound refusal, got {legacy.RefusalCode}/{legacy.RefusalReason}.");
Require(shared.Accepted, $"Shared CFG must accept 17 pure copies, got {shared.RefusalCode}/{shared.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(shared.Function!, out string? validationError), "Shared result invalid: " + validationError);
using var image = new MemoryStream(); var emit = compilation.Emit(image); Require(emit.Success, "Oracle emit failed.");
Assembly oracleAssembly = Assembly.Load(image.ToArray()); MethodInfo oracle = oracleAssembly.GetType("ArmOperationLimitProbe.Fixture")!.GetMethod("SelectSeventeen")!;
int checkedCases = 0;
var slots = shared.Function!.Blocks.SelectMany(b => b.Instructions).Select(i => i.Result).Concat(shared.Function.BlockArguments.Select(m => m.Id)).Select((id,n) => (id,n)).ToDictionary(x => x.id, x => x.n, StringComparer.Ordinal);
var values = new ulong[slots.Count];
ulong Eval(bool choose, byte left, byte right)
{
    string id=shared.Function.EntryBlock; string? pred=null;
    for(int steps=0;steps<shared.Function.Blocks.Count;steps++){
      if(pred is not null) foreach(var merge in shared.Function.BlockArguments.Where(x=>x.BlockId==id)) values[slots[merge.Id]]=values[slots[merge.IncomingByPredecessor[pred]]];
      var b=shared.Function.Blocks.Single(x=>x.Id==id);
      foreach(var ins in b.Instructions){ ulong op(int n)=>values[slots[ins.Operands[n]]]; ulong v=ins.Opcode switch {BehavioralOpcode.Argument=>ins.ArgumentOrdinal switch {0=>choose?1UL:0UL,1=>left,2=>right,_=>0UL},BehavioralOpcode.Copy or BehavioralOpcode.Convert=>op(0),_=>throw new InvalidOperationException("unexpected "+ins.Opcode)}; values[slots[ins.Result]]=v & 255; }
      if(b.Terminator.Kind==BehavioralTerminatorKind.ConditionalBranch){pred=id; id=values[slots[b.Terminator.Condition!]]!=0?b.Terminator.TrueTarget!:b.Terminator.FalseTarget!;continue;}
      if(b.Terminator.Kind==BehavioralTerminatorKind.Branch){pred=id;id=b.Terminator.TrueTarget!;continue;}
      if(b.Terminator.Kind==BehavioralTerminatorKind.Return)return values[slots[b.Terminator.ReturnValue!]];
    } throw new InvalidOperationException("Evaluator loop.");
}
for(int c=0;c<2;c++)for(int l=0;l<256;l++)for(int r=0;r<256;r++){
 object expectedValue=oracle.Invoke(null,[c!=0,(byte)l,(byte)r])!; ulong actual=Eval(c!=0,(byte)l,(byte)r);
 Require(actual==Convert.ToByte(expectedValue),$"Oracle mismatch {c},{l},{r}: {actual}/{expectedValue}"); checkedCases++;
}
Console.WriteLine($"RESULT=DiagnosticOnly/NotAdmitted; exactSymbol={Method("SelectSeventeen").ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; cfgBlocks=6; armOps=17/1; legacy=BIRCFG0001/{expected}; shared=accepted-and-validated; oracleCases={checkedCases}; sourceSha256={sourceHash}.");



