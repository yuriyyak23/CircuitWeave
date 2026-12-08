using System.Text;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
if (args.Length != 1 || !Path.IsPathFullyQualified(args[0]) || Directory.Exists(args[0])) throw new ArgumentException("Expected new absolute output directory.");
var bit = new HwBitVectorType(1); var data = new HwBitVectorType(8);
var origin = new HwSourceOrigin("synthetic", new string('a',40), "fixture.cs", "fixture", "Fixture", "Register", new string('b',64), HwSourceRole.Primary);
var reset = new HwResetContract("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "10100101");
HwPortContract[] ports = [new("clk", HwPortDirection.Input, bit, HwSignalKind.Clock, "clk"), new("rst", HwPortDirection.Input, bit, HwSignalKind.Reset, "clk"),
    new("en", HwPortDirection.Input, bit), new("din", HwPortDirection.Input, data), new("qout", HwPortDirection.Output, data)];
var contract = new HwHardwareContract("synthetic.enabled-register.v1", HwModuleKind.Clocked, ports, new HwTimingContract(1,1,"clk"), reset);
HwNode[] nodes = [new HwRegisterNode("q", data, "clk", "din", "en", reset, origin, HwRegisterEnablePolicy.ResetDominatesHold), new HwOutputDriveNode("drive", "qout", "q", origin)];
var module = new HwModule("enabled_register", "enabled_register", ports, nodes, [], contract, origin, ClockDomains:[new HwClockDomain("clk", HwClockEdge.Rising, "rst")]);
var design = new HwDesign("hwir/v0.1", "enabled_register", [module], new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-sync-enable-v1", "candidate"), []);
var validator = new FailClosedHardwareIrValidator(); var admitted = validator.Validate(design);
if (!admitted.Accepted || admitted.Validated is null) throw new Exception("Valid register refused: " + string.Join("; ", admitted.Diagnostics));
var emitter = new ClockedRegisterSystemVerilogEmitter(); var rtl = emitter.Emit(admitted.Validated);
try { emitter.Emit(admitted.Validated with { CanonicalDigest = new string('0',64) }); throw new Exception("Stale digest accepted."); }
catch (InvalidDataException) { }
var noPolicy = design with { Modules = [module with { Nodes = [new HwRegisterNode("q",data,"clk","din","en",reset,origin),nodes[1]] }] };
if (validator.Validate(noPolicy).Accepted) throw new Exception("Missing enable policy accepted.");
var countType = new HwBitVectorType(64);
HwPortContract[] countPorts = [new("step_clk", HwPortDirection.Input, bit, HwSignalKind.Clock, "step_clk"),
    new("advance", HwPortDirection.Input, bit), new("count_out", HwPortDirection.Output, countType)];
var countContract = new HwHardwareContract("source-initialized-event-counter.v1", HwModuleKind.Clocked, countPorts,
    new HwTimingContract(1, 1, "step_clk"));
HwNode[] countNodes = [new HwConstantNode("one", countType, new string('0', 63) + "1", origin),
    new HwOperationNode("count_next", "add", ["count_q", "one"], countType, Origin: origin),
    new HwRegisterNode("count_q", countType, "step_clk", "count_next", "advance", null, origin,
        EnablePolicy: null, InitialValue: new string('0', 64)),
    new HwOutputDriveNode("count_drive", "count_out", "count_q", origin)];
var countModule = new HwModule("source_event_counter", "source_event_counter", countPorts, countNodes, [], countContract,
    origin, ClockDomains: [new HwClockDomain("step_clk", HwClockEdge.Rising, null)]);
var countDesign = new HwDesign("hwir/v0.1", countModule.Id, [countModule],
    new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-init-enable-v1", "candidate"), []);
var countAdmission = validator.Validate(countDesign);
if (!countAdmission.Accepted || countAdmission.Validated is null)
    throw new Exception("Explicit resetless initialized counter refused: " + string.Join("; ", countAdmission.Diagnostics));
string countRtl = emitter.Emit(countAdmission.Validated);
if (!countRtl.Contains("initial count_q = 64'h0;", StringComparison.Ordinal) ||
    !countRtl.Contains("always_ff @(posedge step_clk) if (advance)", StringComparison.Ordinal) ||
    countRtl.Contains("rst", StringComparison.Ordinal))
    throw new Exception("Resetless source initialization/enable semantics were not emitted explicitly.");
var countWithoutInit = countDesign with { Modules = [countModule with
    { Nodes = [..countNodes.Take(2), countNodes[2] is HwRegisterNode q ? q with { InitialValue = null } : countNodes[2], countNodes[3]] }] };
if (validator.Validate(countWithoutInit).Accepted) throw new Exception("Resetless register without initial value was accepted.");
Directory.CreateDirectory(args[0]); File.WriteAllText(Path.Combine(args[0], "enabled.sv"), rtl, new UTF8Encoding(false));
File.WriteAllText(Path.Combine(args[0], "source-initialized-counter.sv"), countRtl, new UTF8Encoding(false));
using var writer = new StreamWriter(Path.Combine(args[0], "vectors.txt"), false, new UTF8Encoding(false));
var rng = new Random(74413); byte state = 0; var count = 0;
void Emit(bool rst, bool en, byte input) { state = rst ? (byte)0xa5 : en ? input : state; writer.WriteLine($"{(rst ? 1 : 0)} {(en ? 1 : 0)} {input:x2} {state:x2}"); count++; }
Emit(true,false,0); Emit(false,false,255); Emit(false,true,17); Emit(true,true,99); Emit(false,false,1);
for (var i=0; i<8192; i++) Emit(rng.Next(8)==0, rng.Next(2)==0, (byte)rng.Next(256));
using var countWriter = new StreamWriter(Path.Combine(args[0], "counter-vectors.txt"), false, new UTF8Encoding(false));
ulong countState = 0;
int countVectorCount = 0;
void EmitCounter(bool advance)
{
    if (advance) countState = unchecked(countState + 1UL);
    countWriter.WriteLine($"{(advance ? 1 : 0)} {countState:x16}");
    countVectorCount++;
}
// First cycle is a hold to check both the declared initial value and disabled-edge behavior.
EmitCounter(false);
EmitCounter(true);
EmitCounter(false);
EmitCounter(true);
EmitCounter(true);
EmitCounter(false);
Console.WriteLine($"Candidate emitted; {count} enabled-register and {countVectorCount} initialized-counter reference cycles; no HybridCPU temporal claim.");
