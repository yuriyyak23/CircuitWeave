using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using emu8080.Core;
using Microsoft.CodeAnalysis.CSharp;

const string DiagnosticStatus = "DiagnosticOnly/NotAdmitted";
string? rootArg = GetArg(args, "--source-snapshot-root");
if (rootArg is null) return Fail("Missing --source-snapshot-root");
string root = Path.GetFullPath(rootArg);
string manifestPath = Path.Combine(root, "source-snapshot-manifest.json");
byte[] manifestBytes = File.ReadAllBytes(manifestPath);
CircuitWeave.CWINT06.Actual8080AdcPrototype.RoslynAdcCfgProbe.VerifyManifest(manifestBytes);
byte[] mutatedManifest = [.. manifestBytes, (byte)' '];
bool rejectedManifestMutation = false;
try { CircuitWeave.CWINT06.Actual8080AdcPrototype.RoslynAdcCfgProbe.VerifyManifest(mutatedManifest); }
catch (InvalidOperationException) { rejectedManifestMutation = true; }
if (!rejectedManifestMutation) return Fail("Manifest mutation was accepted");
using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
JsonElement manifest = manifestDoc.RootElement;
var sourcePins = manifest.GetProperty("files").EnumerateArray().ToArray();
foreach (JsonElement pin in sourcePins)
{
    string rel = pin.GetProperty("path").GetString()!;
    string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
    string relative = Path.GetRelativePath(root, full);
    if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative)) return Fail("Manifest path escaped snapshot root");
    string cursor=root;
    foreach(string component in relative.Split(Path.DirectorySeparatorChar))
    {
        cursor=Path.Combine(cursor,component);
        if((File.GetAttributes(cursor)&FileAttributes.ReparsePoint)!=0) return Fail($"Snapshot contains a reparse point: {relative}");
    }
    byte[] bytes = File.ReadAllBytes(full);
    string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    if (bytes.LongLength != pin.GetProperty("byteLength").GetInt64() || digest != pin.GetProperty("sha256").GetString())
        return Fail($"Snapshot pin mismatch: {rel}");
}
string opsPath = Path.Combine(root, "inputs", "emu8080.Core", "Ops.cs");
string opsText = File.ReadAllText(opsPath);
if (!CheckSourceOrder(opsText)) return Fail("Static Ops ADC source-order audit failed");
string cfgReport = CircuitWeave.CWINT06.Actual8080AdcPrototype.RoslynAdcCfgProbe.CreateReport(root);
byte[] cfgReportBytes = System.Text.Encoding.UTF8.GetBytes(cfgReport);
string cfgReportPath = Path.Combine(AppContext.BaseDirectory, "actual-adc-roslyn-cfg-diagnostic.json");
File.WriteAllBytes(cfgReportPath, cfgReportBytes);
string cfgReportSha256 = Convert.ToHexString(SHA256.HashData(cfgReportBytes)).ToLowerInvariant();
Console.WriteLine($"Roslyn ADC CFG diagnostic PASS; bytes={cfgReportBytes.Length}; sha256={cfgReportSha256}; path={Path.GetFileName(cfgReportPath)}; sourceBinding=ExactOwnedSymbolWithinPinnedFixture; alphaRenameMutation=Refused; referenceClosure=Incomplete; actualCsc=NotObserved; U2=NotRun; BIR=NotRun");
string helperReordered = opsText.Replace(
    "cpu.Registers.Flags.CalcSZPC(result);\n            cpu.Registers.ProgramCounter++;",
    "cpu.Registers.ProgramCounter++;\n            cpu.Registers.Flags.CalcSZPC(result);", StringComparison.Ordinal);
string aciReordered = opsText.Replace("cpu.Registers.Flags.CalcSZPC(sum);\n            cpu.Registers.A = (byte)(sum & 0xFF);", "cpu.Registers.A = (byte)(sum & 0xFF);\n            cpu.Registers.Flags.CalcSZPC(sum);", StringComparison.Ordinal);
if (helperReordered == opsText || aciReordered == opsText || CheckSourceOrder(helperReordered) || CheckSourceOrder(aciReordered)) return Fail("Source-order mutation guard failed");
if (CircuitWeave.CWINT06.Actual8080AdcPrototype.RoslynAdcCfgProbe.OrderedEffectContractAcceptsMutation(
        root, "inputs/emu8080.Core/Ops.cs", helperReordered, out _))
    return Fail("Roslyn ordered-effect trace accepted a CalcSZPC/ProgramCounter reordering mutation");
string flagsPath = Path.Combine(root, "inputs", "emu8080.Core", "Flags.cs");
string flagsText = File.ReadAllText(flagsPath);
string flagsCallReordered = flagsText.Replace(
    "this.CalcZeroFlag(val);\n            this.CalcSignFlag(val);",
    "this.CalcSignFlag(val);\n            this.CalcZeroFlag(val);", StringComparison.Ordinal);
if (flagsCallReordered == flagsText ||
    CircuitWeave.CWINT06.Actual8080AdcPrototype.RoslynAdcCfgProbe.OrderedEffectContractAcceptsMutation(
        root, "inputs/emu8080.Core/Flags.cs", flagsCallReordered, out _))
    return Fail("Roslyn ordered-effect trace accepted a CalcSZPC flag-call reorder mutation");

var registers = new Registers();
var cpu = new Cpu(registers, new Bus(), Microsoft.Extensions.Logging.Abstractions.NullLogger<Cpu>.Instance);
Memory memory = Memory.Load(Array.Empty<byte>());
var wrappers = new (string Name, Func<Memory, Cpu, int> Invoke, Action<byte> SetOperand, int PcDelta, int Cycles)[]
{
    ("ADC_B", Ops.ADC_B, x => registers.B=x, 1, 4),
    ("ADC_C", Ops.ADC_C, x => registers.C=x, 1, 4),
    ("ADC_E", Ops.ADC_E, x => registers.E=x, 1, 4),
    ("ADC_H", Ops.ADC_H, x => registers.H=x, 1, 4),
    ("ADC_L", Ops.ADC_L, x => registers.L=x, 1, 4),
    ("ACI", Ops.ACI, x => memory[0x1001]=x, 2, 7),
};
long total = 0;
foreach (var wrapper in wrappers)
{
    for (int a=0; a<256; a++) for (int b=0; b<256; b++) for (int carry=0; carry<2; carry++)
    {
        registers.A=(byte)a; wrapper.SetOperand((byte)b); registers.ProgramCounter=0x1000;
        registers.B=(byte)(wrapper.Name=="ADC_B" ? b : 0x31); registers.C=(byte)(wrapper.Name=="ADC_C" ? b : 0x42);
        registers.E=(byte)(wrapper.Name=="ADC_E" ? b : 0x53); registers.H=(byte)(wrapper.Name=="ADC_H" ? b : 0x64);
        registers.L=(byte)(wrapper.Name=="ADC_L" ? b : 0x75); registers.StackPointer=0x4567;
        registers.D=0x86; if(wrapper.Name=="ADC_H") registers.L=0x75; if(wrapper.Name=="ADC_L") registers.H=0x64;
        registers.Flags.PSW=0xFE; registers.Flags.Carry=carry!=0;
        byte expectedUnchangedFlags=(byte)(registers.Flags.PSW & ~(Flags.SignFlag|Flags.ZeroFlag|Flags.AuxCarryFlag|Flags.ParityFlag|Flags.CarryFlag));
        int cycles=wrapper.Invoke(memory,cpu);
        Check(wrapper.Name,a,b,carry,registers.A,registers,cycles,wrapper.Cycles,wrapper.PcDelta,0x1000+wrapper.PcDelta,0x4567,expectedUnchangedFlags);
        if(wrapper.Name=="ACI" && memory[0x1001]!=(byte)b) return Fail("ACI mutated immediate operand memory");
        if(registers.B!=(byte)(wrapper.Name=="ADC_B"?b:0x31) || registers.C!=(byte)(wrapper.Name=="ADC_C"?b:0x42) || registers.D!=0x86 || registers.E!=(byte)(wrapper.Name=="ADC_E"?b:0x53) || registers.H!=(byte)(wrapper.Name=="ADC_H"?b:0x64) || registers.L!=(byte)(wrapper.Name=="ADC_L"?b:0x75)) return Fail($"{wrapper.Name} mutated a non-target register");
        total++;
    }
}
// ADC_M is its own memory access route: vary the same full space, but report separately.
for (int a=0; a<256; a++) for (int b=0; b<256; b++) for (int carry=0; carry<2; carry++)
{
    registers.A=(byte)a; registers.B=0x31; registers.C=0x42; registers.D=0x53; registers.E=0x64; registers.HL=0x2000;
    registers.StackPointer=0x4567; memory[0x2000]=(byte)b;
    registers.ProgramCounter=0x3000; registers.Flags.PSW=0xFE; registers.Flags.Carry=carry!=0;
    byte expectedUnchangedFlags=(byte)(registers.Flags.PSW & ~(Flags.SignFlag|Flags.ZeroFlag|Flags.AuxCarryFlag|Flags.ParityFlag|Flags.CarryFlag));
    int cycles=Ops.ADC_M(memory,cpu);
    Check("ADC_M",a,b,carry,registers.A,registers,cycles,7,1,0x3001,0x4567,expectedUnchangedFlags);
    if(memory[0x2000]!=(byte)b || registers.B!=0x31 || registers.C!=0x42 || registers.D!=0x53 || registers.E!=0x64 || registers.HL!=0x2000) return Fail("ADC_M mutated unrelated registers or memory source");
    total++;
}
Console.WriteLine($"status={DiagnosticStatus}; snapshotFiles={sourcePins.Length}; nonMemoryVectors={6*131072}; adcMVectors=131072; totalVectors={total}; sourceOrder=StaticSyntaxAuditAndMutationGuardOnly; orderedEffectIntent=RoslynCfgBlockLocalTrace; callAndWriteReorderMutations=Refused; orderedEffectProof=NotEstablished; typedEffectLowering=NotImplemented; compilerInputBinding=NotEstablished; sourceToBinary=NotRun; U2=NotRun; BIR=NotRun; actualOpsAdc=DiagnosticOnly");
return 0;

static void Check(string name,int a,int b,int carry,byte actual,Registers regs,int cycles,int expectedCycles,int pcDelta,int expectedPc,ushort expectedSp,byte expectedReservedFlags)
{
    int sum=a+b+carry; byte result=(byte)sum;
    bool ac=(a&15)+(b&15)+carry>15;
    bool cy=sum>255, z=result==0, s=(result&0x80)!=0, p=(BitOperations.PopCount((uint)result)&1)==0;
    byte expectedFlags=(byte)(expectedReservedFlags | (cy?Flags.CarryFlag:0) | (ac?Flags.AuxCarryFlag:0) | (z?Flags.ZeroFlag:0) | (s?Flags.SignFlag:0) | (p?Flags.ParityFlag:0));
    if(actual!=result || regs.ProgramCounter!=expectedPc || regs.StackPointer!=expectedSp || cycles!=expectedCycles || regs.Flags.PSW!=expectedFlags)
        throw new InvalidOperationException($"{name} mismatch A={a:X2} operand={b:X2} carry={carry}: got A={actual:X2} flags={regs.Flags.PSW:X2} PC={regs.ProgramCounter:X4} SP={regs.StackPointer:X4} cycles={cycles}; expected A={result:X2} flags={expectedFlags:X2} PC={expectedPc:X4} SP={expectedSp:X4} cycles={expectedCycles} (delta {pcDelta})");
}

static bool CheckSourceOrder(string source)
{
    var tree=CSharpSyntaxTree.ParseText(source);
    var root=tree.GetRoot();
    var methods=root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>().ToArray();
    var adc=methods.SingleOrDefault(m=>m.Identifier.ValueText=="ADC");
    var aci=methods.SingleOrDefault(m=>m.Identifier.ValueText=="ACI");
    if(adc?.Body is null || aci?.Body is null) return false;
    string body=adc.Body.ToString();
    int carry=body.IndexOf("Flags.Carry",StringComparison.Ordinal), aux=body.IndexOf("CalcAuxCarryFlag",StringComparison.Ordinal), szpc=body.IndexOf("CalcSZPC",StringComparison.Ordinal), pc=body.IndexOf("ProgramCounter++",StringComparison.Ordinal), ret=body.LastIndexOf("return (byte",StringComparison.Ordinal);
    int aciCarry=aci.Body.ToString().IndexOf("Flags.Carry",StringComparison.Ordinal), aciAux=aci.Body.ToString().IndexOf("CalcAuxCarryFlag",StringComparison.Ordinal), aciSzpc=aci.Body.ToString().IndexOf("CalcSZPC",StringComparison.Ordinal), aciWrite=aci.Body.ToString().IndexOf("Registers.A =",StringComparison.Ordinal), aciPc=aci.Body.ToString().IndexOf("ProgramCounter += 2",StringComparison.Ordinal), aciRet=aci.Body.ToString().LastIndexOf("return 7",StringComparison.Ordinal);
    return carry>=0 && carry<aux && aux<szpc && szpc<pc && pc<ret && aciCarry>=0 && aciCarry<aciAux && aciAux<aciSzpc && aciSzpc<aciWrite && aciWrite<aciPc && aciPc<aciRet;
}

static string? GetArg(string[] args,string name)
{ for(int i=0;i<args.Length-1;i++) if(args[i]==name) return args[i+1]; return null; }
static int Fail(string message) { Console.Error.WriteLine($"status={DiagnosticStatus}; failure={message}"); return 1; }
