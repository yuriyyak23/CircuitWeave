using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception("P03: " + message);
}
var source = new HwSourceOrigin("repo",new string('a',40),"src/Unit.cs","Asm","Type","Member",
    new string('b',64),HwSourceRole.Primary);
var s8 = new HwBitVectorType(8,HwSignedness.Signed);
var u8 = new HwBitVectorType(8);
var u1 = new HwBitVectorType(1);
var ports = new[]
{
    new HwPortContract("lhs",HwPortDirection.Input,s8),
    new HwPortContract("rhs",HwPortDirection.Input,s8),
    new HwPortContract("out",HwPortDirection.Output,s8)
};
var nodes = new HwNode[]
{
    new HwOperationNode("sum","add",["lhs","rhs"],s8,Origin:source),
    new HwOutputDriveNode("drive","out","sum",source)
};
var contract = new HwHardwareContract("p03.add",HwModuleKind.Combinational,
    ports,new HwTimingContract(0,1));
var module = new HwModule("top","top",ports,nodes,[],contract,source,
    new Dictionary<string,string>());
var tool = new HwToolchainIdentity("11.0.100-rc.2","15.0","hwp-scalar-v1","test");
var design = new HwDesign("hwir/v0.1","top",[module],tool,[]);
var validator = new FailClosedHardwareIrValidator();
var codec = new CanonicalHwirSerializer();

HwValidatedDesign Admit(HwDesign candidate)
{
    var result = validator.Validate(candidate);
    Check(result.Accepted && result.Validated is not null,
        "expected admission: " + string.Join(",",result.Diagnostics.Select(x=>x.Code+" "+x.Message)));
    return result.Validated!;
}
void Refuse(HwDesign candidate,string code)
{
    var result = validator.Validate(candidate);
    Check(!result.Accepted && result.Validated is null &&
        result.Diagnostics.Any(x=>x.Code==code),
        "expected "+code+", got: "+string.Join(",",result.Diagnostics.Select(x=>x.Code+" "+x.Message)));
    var again = validator.Validate(candidate);
    Check(result.Diagnostics.SequenceEqual(again.Diagnostics),"diagnostics replay deterministic");
}
void BadJson(byte[] bytes,string code)
{
    try { codec.Deserialize(bytes); throw new Exception("unexpectedly parsed invalid JSON"); }
    catch (HwCanonicalException ex) { Check(ex.Code==code,"expected "+code+" got "+ex.Code); }
}
HwDesign With(HwModule m) => design with {Modules=[m]};
var accepted = Admit(design);
var bytes = codec.Serialize(accepted);
Check(bytes.SequenceEqual(codec.Serialize(accepted)),"byte replay identical");
Check(codec.ComputeSha256(design)==accepted.CanonicalDigest,"digest contract matches bytes");
var parsed = codec.Deserialize(bytes);
Check(codec.Serialize(Admit(parsed)).SequenceEqual(bytes),"read/write byte roundtrip");
Check(codec.ComputeSha256(parsed)==accepted.CanonicalDigest,"roundtrip digest");
Check(parsed.Modules[0].Ports[0].Type.Signedness==HwSignedness.Signed,"signed port preserved");
Check(parsed.Modules[0].Nodes.OfType<HwOperationNode>().Single().ResultType.Width==8,"width preserved");
Check(parsed.Modules[0].Origin==source,"provenance preserved");
Check(!Encoding.UTF8.GetString(bytes).Contains("\"line\"", StringComparison.Ordinal), "legacy origin omits absent coordinates");
var locatedOrigin = source with { Line = 12, Column = 4 };
var located = With(module with { Origin = locatedOrigin, Nodes = [
    new HwOperationNode("sum", "add", ["lhs", "rhs"], s8, Origin: locatedOrigin),
    new HwOutputDriveNode("drive", "out", "sum", locatedOrigin)] });
var locatedBytes = codec.Serialize(Admit(located));
Check(codec.Deserialize(locatedBytes).Modules[0].Origin is { Line: 12, Column: 4 }, "coordinate provenance roundtrips");
Refuse(With(module with { Origin = source with { Line = 12 } }), "HWI0301");
Refuse(With(module with { Origin = source with { Line = 0, Column = 1 } }), "HWI0301");

var reversed = With(module with
{
    Ports=ports.Reverse().ToArray(), Nodes=nodes.Reverse().ToArray(),
    Contract=contract with { Ports=ports.Reverse().ToArray() },
    ArchitecturalTags=new Dictionary<string,string>()
});
Check(codec.Serialize(Admit(reversed)).SequenceEqual(bytes),"safe node/port permutations canonical");
BadJson(Encoding.UTF8.GetBytes("{"),"HWI0400");
var json = Encoding.UTF8.GetString(bytes);
BadJson(Encoding.UTF8.GetBytes(json.Replace("\"kind\":\"op\"","\"kind\":\"nonsense\"",StringComparison.Ordinal)),
    "HWI0402");
BadJson(Encoding.UTF8.GetBytes(json.Replace("\"domain\":","\"unrecognized\":true,\"domain\":",StringComparison.Ordinal)),
    "HWI0400");
BadJson(Encoding.UTF8.GetBytes(json.Replace("\"domain\":","\"domain\":\"CircuitWeave/HWIR/canonical/v1\",\"domain\":",StringComparison.Ordinal)),
    "HWI0400");
BadJson(Encoding.UTF8.GetBytes(json.Replace("\"schemaVersion\":\"hwir/v0.1\"",
    "\"schemaVersion\":\"hwir/v0.2\"",StringComparison.Ordinal)),"HWI0401");
BadJson(Encoding.UTF8.GetBytes(json + " "),"HWI0403");
try
{
    codec.Serialize(accepted with { CanonicalDigest = new string('0',64) });
    throw new Exception("stale digest was accepted");
}
catch (HwCanonicalException e) { Check(e.Code=="HWI0404","stale digest code"); }

Refuse(With(module with {Nodes=[..nodes,new HwOutputDriveNode("other","out","sum")]}),"HWI0303");
Refuse(With(module with {Nodes=[new HwOperationNode("sum","shl",["lhs","rhs"],s8),nodes[1]]}),"HWI0302");
Refuse(With(module with {Nodes=[new HwOperationNode("sum","shl64_mask6",["lhs","rhs"],s8),nodes[1]]}),"HWI0302");
Refuse(With(module with {Nodes=[new HwOperationNode("sum","add",["lhs","rhs"],s8,
    HwOverflowMode.Saturate),nodes[1]]}),"HWI0302");
Refuse(With(module with {Nodes=[new HwOperationNode("sum","add",["lhs","sum"],s8),nodes[1]]}),"HWI0109");
Refuse(With(module with {Ports=[ports[0] with { Type=u8 },ports[1],ports[2]],
    Contract=contract with {Ports=[ports[0] with { Type=u8 },ports[1],ports[2]]}}),"HWI0302");
Refuse(With(module with {Nodes=[new HwConstantNode("x",new HwBitVectorType(8,FourState:true),"0000000x"),
    ..nodes]}),"HWI0308");
Refuse(With(module with {Nodes=[new HwMemoryNode("ram",
    new HwMemoryContract(16,8,2,2,1,HwReadDuringWrite.Undefined,"clk",false)),..nodes]}),"HWI0306");
Refuse(With(module with {Origin=null}),"HWI0301");
Refuse(With(module with {Nodes=Enumerable.Repeat<HwNode>(nodes[0],2049).ToArray()}),"HWI0300");
Refuse(design with { TopModule = "absent" },"HWI0101");
Refuse(design with { Evidence=[new HwEvidenceReference("proof",new string('a',64),
    HwProofLevel.Functional,"s","h","r","t")] },"HWI0300");

// Explicit, unparameterized comb hierarchy with child output wired directly
// to the parent output port; no guessed internal net or implicit driver.
var child = module with {Id="child",Name="child"};
var parent = module with { Nodes=[],Instances=[new HwInstanceNode("i","child",
    new Dictionary<string,string>{{"lhs","lhs"},{"rhs","rhs"},{"out","out"}},
    new Dictionary<string,string>(),Origin:source)] };
var hierarchy = design with
{
    Toolchain=tool with {HardwareLanguageProfile="hwp-hwir-comb-v1"},
    Modules=[parent,child]
};
var hierarchicalBytes = codec.Serialize(Admit(hierarchy));
var hierarchyRoundtrip = codec.Deserialize(hierarchicalBytes);
Check(hierarchyRoundtrip.Modules.Single(m=>m.Id=="top").Instances.Single().ModuleReference=="child",
    "instance identity preserved");
Check(codec.Serialize(Admit(hierarchy with {Modules=[child,parent]}))
    .SequenceEqual(hierarchicalBytes),"hierarchy module ordering canonical");
var differentlyInserted = new HwInstanceNode("i","child",
    new Dictionary<string,string>{{"out","out"},{"rhs","rhs"},{"lhs","lhs"}},
    new Dictionary<string,string>(),Origin:source);
Check(codec.Serialize(Admit(hierarchy with {Modules=[parent with {Instances=[differentlyInserted]},child]}))
    .SequenceEqual(hierarchicalBytes),"instance port-map ordering canonical");
Refuse(hierarchy with {Modules=[parent with { Instances=[parent.Instances[0] with
    { ModuleReference="missing" }] },child]},"HWI0108");
Refuse(hierarchy with {Modules=[parent with {Instances=[parent.Instances[0] with
    { ModuleReference="top" }] },child]},"HWI0109");

// Explicit child-output wires make a typed combinational choice possible.
// This is a structural fixture, not a claim about HybridCPU scheduling or RTL.
var selectPorts = new[] { ports[0], ports[1], new HwPortContract("sel", HwPortDirection.Input, u1), ports[2] };
var selectContract = contract with { SemanticId = "p03.wired-choice", Ports = selectPorts };
var first = new HwInstanceNode("first", "child", new Dictionary<string,string>
    { ["lhs"] = "lhs", ["rhs"] = "rhs", ["out"] = "wireA" }, new Dictionary<string,string>(), Origin: source);
var second = new HwInstanceNode("second", "child", new Dictionary<string,string>
    { ["lhs"] = "lhs", ["rhs"] = "rhs", ["out"] = "wireB" }, new Dictionary<string,string>(), Origin: source);
var wiredParent = parent with { Ports = selectPorts, Contract = selectContract,
    Nodes = [new HwWireNode("wireA", s8, source), new HwWireNode("wireB", s8, source),
        new HwMuxNode("choice", "sel", "wireA", "wireB", s8, source), new HwOutputDriveNode("drive", "out", "choice", source)],
    Instances = [first, second] };
var wired = hierarchy with { Modules = [wiredParent, child] };
var wiredBytes = codec.Serialize(Admit(wired));
var wiredRead = codec.Deserialize(wiredBytes);
Check(wiredRead.Modules.Single(m => m.Id == "top").Nodes.OfType<HwWireNode>().Count() == 2 &&
    codec.Serialize(Admit(wiredRead)).SequenceEqual(wiredBytes), "internal wires have canonical roundtrip");
Refuse(wired with { Modules = [wiredParent with { Instances = [first] }, child] }, "HWI0303");
var duplicateDriver = first with { Id = "third" };
Refuse(wired with { Modules = [wiredParent with { Instances = [first, second, duplicateDriver] }, child] }, "HWI0303");
var feedback = first with { PortConnections = new Dictionary<string,string> { ["lhs"] = "wireA", ["rhs"] = "rhs", ["out"] = "wireA" } };
Refuse(wired with { Modules = [wiredParent with { Instances = [feedback, second] }, child] }, "HWI0109");
Refuse(wired with { Modules = [wiredParent with { Nodes = [new HwWireNode("wireA", u8, source), ..wiredParent.Nodes.Skip(1)] }, child] }, "HWI0102");
Refuse(wired with { Toolchain = tool, Modules = [wiredParent, child] }, "HWI0300");
var dependentSecond = second with { PortConnections = new Dictionary<string,string> { ["lhs"] = "wireA", ["rhs"] = "rhs", ["out"] = "wireB" } };
var dependentFirst = first with { PortConnections = new Dictionary<string,string> { ["lhs"] = "wireB", ["rhs"] = "rhs", ["out"] = "wireA" } };
Refuse(wired with { Modules = [wiredParent with { Instances = [dependentFirst, dependentSecond] }, child] }, "HWI0109");
var equalityParent = wiredParent with { Nodes = [new HwWireNode("wireA", s8, source), new HwWireNode("wireB", s8, source),
    new HwOperationNode("equal", "eq", ["lhs", "rhs"], u1, Origin: source),
    new HwMuxNode("choice", "equal", "wireA", "wireB", s8, source), new HwOutputDriveNode("drive", "out", "choice", source)] };
Admit(wired with { Modules = [equalityParent, child] });
Refuse(wired with { Modules = [equalityParent with { Nodes = [..equalityParent.Nodes.Where(n => n.Id != "equal"),
    new HwOperationNode("equal", "eq", ["lhs", "sel"], u1, Origin: source)] }, child] }, "HWI0302");
Refuse(wired with { Modules = [equalityParent with { Nodes = [..equalityParent.Nodes.Where(n => n.Id != "equal"),
    new HwOperationNode("equal", "eq", ["lhs", "rhs"], s8, Origin: source)] }, child] }, "HWI0102");

// Narrow clocked contract: one rising edge and synchronous active-high reset.
var clock = new HwPortContract("clk",HwPortDirection.Input,u1,HwSignalKind.Clock,"clk");
var resetPort = new HwPortContract("rst",HwPortDirection.Input,u1,HwSignalKind.Reset,"clk");
var dataIn = new HwPortContract("din",HwPortDirection.Input,u8);
var dataOut = new HwPortContract("qout",HwPortDirection.Output,u8);
var regReset = new HwResetContract("rst",HwResetKind.Synchronous,HwResetPolarity.ActiveHigh,"00000000");
var sequentialPorts = new[]{ clock,resetPort,dataIn,dataOut };
var sequentialContract = new HwHardwareContract("p03.sync",HwModuleKind.Clocked,
    sequentialPorts,new HwTimingContract(1,1,"clk"),regReset);
var sequentialNodes = new HwNode[]
{
    new HwRegisterNode("q",u8,"clk","din",null,regReset,source),
    new HwOutputDriveNode("qdrive","qout","q",source)
};
var sequential = new HwModule("seq","seq",sequentialPorts,sequentialNodes,[],
    sequentialContract,source,ClockDomains:[new HwClockDomain("clk",HwClockEdge.Rising,"rst")]);
var sequentialDesign = design with
{
    TopModule="seq",
    Toolchain=tool with {HardwareLanguageProfile="hwp-clocked-sync-v1"},
    Modules=[sequential]
};
var clkBytes = codec.Serialize(Admit(sequentialDesign));
var seqRead = codec.Deserialize(clkBytes).Modules.Single();
Check(seqRead.ClockDomains!.Single().Edge==HwClockEdge.Rising,"explicit clock edge roundtrip");
Check(seqRead.Nodes.OfType<HwRegisterNode>().Single().Reset==regReset,"register reset roundtrip");
Refuse(sequentialDesign with { Modules=[sequential with
    { ClockDomains=[new HwClockDomain("clk",HwClockEdge.Falling,"rst")] }] },"HWI0304");
Refuse(sequentialDesign with { Modules=[sequential with
{
    Nodes=[sequentialNodes[0],new HwOutputDriveNode("qdrive","qout","din",source)]
}] },"HWI0304");
Refuse(sequentialDesign with { Modules=[sequential with
    { Nodes=[new HwRegisterNode("q",u8,"clk","din",null,
        regReset with {Polarity=HwResetPolarity.ActiveLow},source),sequentialNodes[1]] }] },"HWI0304");
Refuse(sequentialDesign with { Modules=[sequential with
    { Nodes=[new HwRegisterNode("q",u8,"clk","din","din",regReset,source),sequentialNodes[1]] }] },"HWI0107");
Refuse(sequentialDesign with { Modules=[sequential with
    { Contract=sequentialContract with {Reset=regReset with {Kind=HwResetKind.Asynchronous}} }] },"HWI0304");
Refuse(sequentialDesign with {Modules=[sequential with
    {Nodes=[new HwRegisterNode("q",u8,"missing","din",null,regReset,source),sequentialNodes[1]]}]},
    "HWI0107");
for(var n=0;n<50;n++)
{
    Check(codec.Serialize(Admit(design)).SequenceEqual(bytes),"deterministic scalar replay "+n);
    Check(codec.Serialize(Admit(sequentialDesign)).SequenceEqual(clkBytes),"deterministic clock replay "+n);
}
// Post-merge adversarial records must fail closed, never throw NullReferenceException.
void PreflightRefuse(HwDesign candidate, string code)
{
    var preflight = new HardwareIrStructuralPreflight().Check(candidate);
    Check(!preflight.WellFormed && preflight.Diagnostics.Any(d => d.Code == code),
        "preflight " + code + " expected");
    Refuse(candidate, code);
}
PreflightRefuse(With(module with { Ports = [null!, ..ports] }), "HWI0102");
PreflightRefuse(With(module with
{
    Contract = contract with { Ports=[null!, ..ports] }
}), "HWI0102");
PreflightRefuse(sequentialDesign with
{
    Modules = [sequential with
    {
        Nodes = [new HwRegisterNode("q",u8,"clk",null!,null,regReset,source),sequentialNodes[1]]
    }]
}, "HWI0107");
PreflightRefuse(With(module with
{
    Nodes = [..nodes, new HwConstantNode("nullType",null!,"00000000")]
}), "HWI0103");
PreflightRefuse(With(module with
{
    Nodes = [..nodes, new HwOperationNode("nullOperands","add",null!,s8)]
}), "HWI0105");
PreflightRefuse(With(module with
{
    Nodes = [..nodes, new HwMuxNode("nullCondition",null!,"lhs","rhs",s8)]
}), "HWI0105");
PreflightRefuse(hierarchy with
{
    Modules = [parent,child with { Ports = [null!, ..child.Ports] }]
}, "HWI0102");
PreflightRefuse(hierarchy with
{
    Modules = [parent with { Instances = [parent.Instances[0] with
    {
        PortConnections = new Dictionary<string,string>
        {
            ["lhs"] = null!, ["rhs"] = "rhs", ["out"] = "out"
        }
    }] },child]
}, "HWI0108");

void RefuseHash(HwDesign candidate, string code)
{
    try
    {
        _ = codec.ComputeSha256(candidate);
        throw new Exception("unexpectedly hashed ambiguous candidate");
    }
    catch (HwCanonicalException e) { Check(e.Code == code, "expected hash code "+code+" got "+e.Code); }
}
RefuseHash(With(module with { Contract = contract with
{
    Ports = [null!, ..ports]
} }), "HWI0400");
RefuseHash(With(module with { Nodes = [..nodes,
    new HwConstantNode("badType",null!,"0")] }), "HWI0400");
RefuseHash(With(module with { Nodes = [..nodes,
    new HwOperationNode("badOperands","add",null!,s8)] }), "HWI0400");
RefuseHash(With(module with { Nodes = [..nodes,new UnrecognizedP03Node("unknown")] }), "HWI0402");
RefuseHash(design with { Modules = [module,module] }, "HWI0405");
RefuseHash(With(module with { Ports = [ports[0], ..ports] }), "HWI0405");
RefuseHash(With(module with { Nodes = [nodes[0], ..nodes] }), "HWI0405");
RefuseHash(With(module with
{
    Nodes = [..nodes,new HwOutputDriveNode("out","out","sum",source)]
}), "HWI0405");
var proofReference = new HwEvidenceReference("ev", new string('c',64),
    HwProofLevel.Functional, new string('d',64),new string('e',64),
    new string('f',64),new string('1',64));
RefuseHash(design with { Evidence=[proofReference, proofReference] }, "HWI0405");
var claimedOnly = design with { Evidence=[proofReference] };
var claimedHash = codec.ComputeSha256(claimedOnly);
var preservedClaims = codec.Deserialize(codec.Serialize(new HwValidatedDesign(claimedOnly,claimedHash,[])));
Check(preservedClaims.Evidence.SequenceEqual(claimedOnly.Evidence),"codec preserves evidence identity without endorsing it");
Refuse(claimedOnly,"HWI0300");

// Reset-over-enable priority is missing from hwir/v0.1, so even a correctly
// typed one-bit enable is refused until an explicit versioned temporal policy exists.
var oneBitEnable = new HwPortContract("en",HwPortDirection.Input,u1);
var withEnablePorts = sequentialPorts.Append(oneBitEnable).ToArray();
var enabled = sequential with
{
    Ports = withEnablePorts,
    Contract = sequentialContract with {Ports = withEnablePorts},
    Nodes = [new HwRegisterNode("q",u8,"clk","din","en",regReset,source),sequentialNodes[1]]
};
Refuse(sequentialDesign with {Modules=[enabled]}, "HWI0304");
var enableProfile = sequentialDesign with { Toolchain = tool with { HardwareLanguageProfile = "hwp-clocked-sync-enable-v1" },
    Modules = [enabled with { Nodes = [new HwRegisterNode("q",u8,"clk","din","en",regReset,source,HwRegisterEnablePolicy.ResetDominatesHold),sequentialNodes[1]] }] };
var enableBytes = codec.Serialize(Admit(enableProfile));
var enableDecoded = codec.Deserialize(enableBytes);
Check(enableDecoded.Modules.Single().Nodes.OfType<HwRegisterNode>().Single().EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold,
    "explicit reset-dominates-enable policy survives canonical roundtrip");
Check(codec.Serialize(Admit(enableDecoded)).SequenceEqual(enableBytes), "enabled policy deterministic roundtrip");
Refuse(enableProfile with { Modules = [enabled] }, "HWI0304");
Refuse(sequentialDesign with { Modules = [enableProfile.Modules.Single()] }, "HWI0304");
Refuse(enableProfile with { Modules = [enabled with { Nodes = [new HwRegisterNode("q",u8,"clk","din",null,regReset,source,HwRegisterEnablePolicy.ResetDominatesHold),sequentialNodes[1]] }] }, "HWI0304");


var combWithFakeClock = ports.Select(p => p.Name == "lhs" ?
    p with {ClockDomain="unqualified"} : p).ToArray();
Refuse(With(module with
{
    Ports=combWithFakeClock, Contract=contract with {Ports=combWithFakeClock}
}),"HWI0304");
var sequentialWrongDomain = sequentialPorts.Select(p => p.Name=="din" ?
    p with {ClockDomain="other"} : p).ToArray();
Refuse(sequentialDesign with {Modules=[sequential with
{
    Ports=sequentialWrongDomain,
    Contract=sequentialContract with {Ports=sequentialWrongDomain}
}]},"HWI0304");

Console.WriteLine("P03 post-merge adversarial guards PASS: null records, identity aliases, evidence and timing refusal.");

Console.WriteLine("P03 canonical + bounded semantics PASS: scalar, hierarchy, clocked, JSON mutation and 50x deterministic replay (NO equivalence).");

// Unknown in-memory subclasses are never accepted by the canonical discriminator.
sealed record UnrecognizedP03Node(string NodeId) : HwNode(NodeId, null);
