using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

// STRUCTURAL-ONLY fixtures. These are not Golden steps, a simulator, or an RTL proof.
var reviewer = new HwSequentialIntentPreflight();
var one = new HwBitVectorType(1);
var byteType = new HwBitVectorType(8);
var address = new HwBitVectorType(4);
var origin = new HwSourceOrigin("synthetic-fixture", new string('a', 40), "fixture.cs",
    "fixtures", "FakeCounter", "Step", new string('b', 64), HwSourceRole.Primary);
var reset = new HwResetContract("rst", HwResetKind.Synchronous,
    HwResetPolarity.ActiveHigh, "00000000");
HwPortContract[] counterPorts =
[
    new("clk", HwPortDirection.Input, one, HwSignalKind.Clock, "clk"),
    new("rst", HwPortDirection.Input, one, HwSignalKind.Reset, "clk"),
    new("en", HwPortDirection.Input, one),
    new("din", HwPortDirection.Input, byteType),
    new("out", HwPortDirection.Output, byteType)
];
HwNode[] counterNodes =
[
    new HwRegisterNode("q", byteType, "clk", "din", "en", reset, origin,
        HwRegisterEnablePolicy.ResetDominatesHold),
    new HwOutputDriveNode("drive", "out", "q", origin)
];
var counterModule = new HwModule("counter", "counter", counterPorts, counterNodes, [],
    new HwHardwareContract("fixture.counter.v1", HwModuleKind.Clocked,
        counterPorts, new HwTimingContract(1, 1, "clk"), reset),
    origin, ClockDomains: [new HwClockDomain("clk", HwClockEdge.Rising, "rst")]);
HwDesign MakeDesign(HwModule module) => new("hwir/v0.1", module.Id, [module],
    new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-sync-enable-v1", "candidate"), []);
string Pin(HwDesign d) => new CanonicalHwirSerializer().ComputeSha256(d);
var goldenHash = new string('c', 64); // an IDENTIFIER ONLY, deliberately unverified
var counterDesign = MakeDesign(counterModule);
var counterIntent = new HwSequentialIntentV1(
    HwSequentialIntentPreflight.ContractVersion, Pin(counterDesign), goldenHash,
    [new HwSequentialClockIntent("counter", "clk", HwClockEdge.Rising, reset, "en", null)],
    [], []);
int checks = 0;
void Check(bool condition, string detail)
{
    if (!condition) throw new Exception(detail);
    checks++;
}
void Expect(HwDesign d, HwSequentialIntentV1 intent, HwSequentialIntentStatus status,
    string diagnostic)
{
    var result = reviewer.Inspect(d, intent);
    Check(result.Status == status && !result.CanEmitOrAcceptRtl &&
        result.Diagnostics.Any(x => x.Code == diagnostic),
        $"{diagnostic}: expected {status}, got {result.Status}: " +
        string.Join("; ", result.Diagnostics.Select(x => x.Code + " " + x.Message)));
}
HwSequentialIntentV1 RePin(HwDesign d, HwSequentialIntentV1 intent) =>
    intent with { CanonicalHwirSha256 = Pin(d) };

// A synthetic register demonstrates deterministic structural inspection only.
Expect(counterDesign, counterIntent, HwSequentialIntentStatus.Blocked, "CW-INT13-017");
Expect(counterDesign, counterIntent with { Version = "cw-sequential-intent/v2" },
    HwSequentialIntentStatus.Refused, "CW-INT13-001");
Expect(counterDesign, counterIntent with { GoldenSourceSha256 = "source HEAD only" },
    HwSequentialIntentStatus.Refused, "CW-INT13-001");
Expect(counterDesign, counterIntent with { CanonicalHwirSha256 = new string('0', 64) },
    HwSequentialIntentStatus.Refused, "CW-INT13-004");

var wrongEdgeModule = counterModule with
{
    ClockDomains = [new HwClockDomain("clk", HwClockEdge.Falling, "rst")]
};
var wrongEdgeDesign = MakeDesign(wrongEdgeModule);
Expect(wrongEdgeDesign, RePin(wrongEdgeDesign, counterIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-007");
var wrongPolarity = reset with { Polarity = HwResetPolarity.ActiveLow };
Expect(counterDesign, counterIntent with
{
    Clocks = [counterIntent.Clocks[0] with { Reset = wrongPolarity }]
}, HwSequentialIntentStatus.Refused, "CW-INT13-008");
var wrongResetKind = reset with { Kind = HwResetKind.Asynchronous };
Expect(counterDesign, counterIntent with
{
    Clocks = [counterIntent.Clocks[0] with { Reset = wrongResetKind }]
}, HwSequentialIntentStatus.Refused, "CW-INT13-008");
var noEnableModule = counterModule with
{
    Nodes = [new HwRegisterNode("q", byteType, "clk", "din", null, reset, origin),
        counterNodes[1]]
};
var noEnableDesign = MakeDesign(noEnableModule);
Expect(noEnableDesign, RePin(noEnableDesign, counterIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-011");
Expect(counterDesign, counterIntent with
{
    Clocks = [counterIntent.Clocks[0] with { StallPort = "en" }]
}, HwSequentialIntentStatus.Refused, "CW-INT13-010");

// RAM geometry and collision are deliberately external. There is NO RAM implementation here.
HwPortContract[] memoryPorts =
[
    new("clk", HwPortDirection.Input, one, HwSignalKind.Clock, "clk"),
    new("raddr", HwPortDirection.Input, address),
    new("rdata", HwPortDirection.Output, byteType),
    new("ren", HwPortDirection.Input, one),
    new("waddr", HwPortDirection.Input, address),
    new("wdata", HwPortDirection.Input, byteType),
    new("wen", HwPortDirection.Input, one)
];
var ram = new HwMemoryContract(16, 8, 1, 1, 1,
    HwReadDuringWrite.OldData, "clk", false);
var memModule = new HwModule("ram_slice", "ram_slice", memoryPorts,
    [new HwMemoryNode("mem", ram, origin)], [],
    new HwHardwareContract("fixture.ram.v1", HwModuleKind.Clocked, memoryPorts,
        new HwTimingContract(1, 1, "clk"), Memory: ram),
    origin, ClockDomains: [new HwClockDomain("clk", HwClockEdge.Rising, null)]);
var memDesign = MakeDesign(memModule);
var memBinding = new HwSequentialMemoryIntent("ram_slice", "mem", "raddr",
    "rdata", "ren", "waddr", "wdata", "wen");
var memIntent = new HwSequentialIntentV1(HwSequentialIntentPreflight.ContractVersion,
    Pin(memDesign), goldenHash,
    [new HwSequentialClockIntent("ram_slice", "clk", HwClockEdge.Rising, null, null, null)],
    [memBinding], []);
Expect(memDesign, memIntent, HwSequentialIntentStatus.Blocked, "CW-INT13-017");
Expect(memDesign, memIntent with { Memories = [] },
    HwSequentialIntentStatus.Refused, "CW-INT13-012");
Expect(memDesign, memIntent with { Memories = [memBinding with { WriteAddressPort = "raddr" }] },
    HwSequentialIntentStatus.Refused, "CW-INT13-013");
var wrongLatency = MakeDesign(memModule with
{
    Nodes = [new HwMemoryNode("mem", ram with { ReadLatency = 0 }, origin)]
});
Expect(wrongLatency, RePin(wrongLatency, memIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-013");
var undefinedCollision = MakeDesign(memModule with
{
    Nodes = [new HwMemoryNode("mem",
        ram with { ReadDuringWrite = HwReadDuringWrite.Undefined }, origin)]
});
Expect(undefinedCollision, RePin(undefinedCollision, memIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-013");

// Without a memory-read-result node, a direct write-data bypass to the
// read-data output must never be mistaken for a RAM data path.
var fakeRam = MakeDesign(memModule with
{
    Nodes = [memModule.Nodes[0],
        new HwOutputDriveNode("fake_memory_data", "rdata", "wdata", origin)]
});
Expect(fakeRam, RePin(fakeRam, memIntent), HwSequentialIntentStatus.Refused, "CW-INT13-021");
var mismatchedMemory = MakeDesign(memModule with
{
    Contract = memModule.Contract! with
    {
        Memory = ram with { ReadLatency = 2 }
    }
});
Expect(mismatchedMemory, RePin(mismatchedMemory, memIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-019");
var portMismatch = MakeDesign(counterModule with
{
    Contract = counterModule.Contract! with { Ports = counterPorts.Skip(1).ToArray() }
});
Expect(portMismatch, RePin(portMismatch, counterIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-018");
var missingOrigin = MakeDesign(counterModule with { Origin = null });
Expect(missingOrigin, RePin(missingOrigin, counterIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-023");
var illegalNext = MakeDesign(counterModule with
{
    Nodes = [counterNodes[0] is HwRegisterNode q ? q with { NextValue = "out" } : counterNodes[0],
        counterNodes[1]]
});
Expect(illegalNext, RePin(illegalNext, counterIntent),
    HwSequentialIntentStatus.Refused, "CW-INT13-011");

// One canonical design may contain a combinational wrapper and a clocked child.
// Width matching alone is insufficient: the child clock and reset must remain
// actual parent clock/reset inputs, not arbitrary data wires.
HwPortContract[] wrapperPorts =
[
    .. counterPorts,
    new("rogue_clk", HwPortDirection.Input, one),
    new("rogue_rst", HwPortDirection.Input, one)
];
var instanceConnections = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["clk"] = "clk", ["rst"] = "rst", ["en"] = "en",
    ["din"] = "din", ["out"] = "out"
};
var childInstance = new HwInstanceNode("u_counter", "counter", instanceConnections,
    new Dictionary<string, string>(), Origin: origin);
var wrapper = new HwModule("wrapper", "wrapper", wrapperPorts, [],
    [childInstance], new HwHardwareContract("fixture.wrapper.v1",
        HwModuleKind.Combinational, wrapperPorts, new HwTimingContract(0, 1)), origin);
HwDesign Hierarchy(HwModule top) => new("hwir/v0.1", top.Id,
    [top, counterModule], new HwToolchainIdentity("11.0.100", "15.0",
        "hwp-components-structural-v1", "none"), []);
HwSequentialIntentV1 HierarchyIntent(HwDesign graph) => counterIntent with
{
    CanonicalHwirSha256 = Pin(graph)
};
var completeHierarchy = Hierarchy(wrapper);
Expect(completeHierarchy, HierarchyIntent(completeHierarchy),
    HwSequentialIntentStatus.Blocked, "CW-INT13-017");
HwDesign Rewire(string childPort, string parentSignal)
{
    var altered = new Dictionary<string, string>(instanceConnections, StringComparer.Ordinal)
    {
        [childPort] = parentSignal
    };
    return Hierarchy(wrapper with
    {
        Instances = [childInstance with { PortConnections = altered }]
    });
}
var wrongClockMapping = Rewire("clk", "rogue_clk");
Expect(wrongClockMapping, HierarchyIntent(wrongClockMapping),
    HwSequentialIntentStatus.Refused, "CW-INT13-020");
var wrongResetMapping = Rewire("rst", "rogue_rst");
Expect(wrongResetMapping, HierarchyIntent(wrongResetMapping),
    HwSequentialIntentStatus.Refused, "CW-INT13-020");
var outputToInput = Rewire("out", "din");
Expect(outputToInput, HierarchyIntent(outputToInput),
    HwSequentialIntentStatus.Refused, "CW-INT13-020");
var duplicateDrivers = Hierarchy(wrapper with
{
    Instances = [childInstance, childInstance with { Id = "u_counter_again" }]
});
Expect(duplicateDrivers, HierarchyIntent(duplicateDrivers),
    HwSequentialIntentStatus.Refused, "CW-INT13-020");

// Channel contract makes backpressure semantics explicit, not proven.
HwPortContract[] channelPorts =
[
    new("clk", HwPortDirection.Input, one, HwSignalKind.Clock, "clk"),
    new("valid", HwPortDirection.Output, one),
    new("ready", HwPortDirection.Input, one),
    new("payload", HwPortDirection.Output, byteType),
    new("payload_source", HwPortDirection.Input, byteType),
    new("valid_source", HwPortDirection.Input, one)
];
var channelModule = new HwModule("pipe", "pipe", channelPorts,
    [new HwChannelNode("handshake", byteType, "valid", "ready", "clk", origin),
     new HwOutputDriveNode("drive_data", "payload", "payload_source", origin),
     new HwOutputDriveNode("drive_valid", "valid", "valid_source", origin)], [],
    new HwHardwareContract("fixture.pipe.v1", HwModuleKind.Clocked, channelPorts,
        new HwTimingContract(1, 1, "clk")),
    origin, ClockDomains: [new HwClockDomain("clk", HwClockEdge.Rising, null)]);
var channelDesign = MakeDesign(channelModule);
var channelBinding = new HwSequentialChannelIntent("pipe", "handshake",
    "payload", "valid", "ready", true);
var channelIntent = new HwSequentialIntentV1(
    HwSequentialIntentPreflight.ContractVersion, Pin(channelDesign), goldenHash,
    [new HwSequentialClockIntent("pipe", "clk", HwClockEdge.Rising, null, null, null)],
    [], [channelBinding]);
Expect(channelDesign, channelIntent, HwSequentialIntentStatus.Blocked, "CW-INT13-017");
Expect(channelDesign, channelIntent with
{
    Channels = [channelBinding with { HoldPayloadWhileStalled = false }]
}, HwSequentialIntentStatus.Refused, "CW-INT13-015");

var shape = new HwSequentialCpuIntent(4, 8, 6,
    "unresolved", "unqualified", "unqualified");
Expect(counterDesign, counterIntent with { Cpu = shape },
    HwSequentialIntentStatus.Blocked, "CW-INT13-017");
Expect(counterDesign, counterIntent with
{
    Cpu = shape with { Rank4Disposition = "owner" }
}, HwSequentialIntentStatus.Refused, "CW-INT13-016");
Expect(counterDesign, counterIntent with
{
    Cpu = shape with { HardPinnedLane = 5 }
}, HwSequentialIntentStatus.Refused, "CW-INT13-016");
Expect(counterDesign, counterIntent with
{
    Cpu = shape with { StoreReplayStatus = "verified" }
}, HwSequentialIntentStatus.Refused, "CW-INT13-016");
Expect(counterDesign, counterIntent with
{
    Cpu = shape with { TrapRetireStatus = "verified" }
}, HwSequentialIntentStatus.Refused, "CW-INT13-016");

using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try
    {
        reviewer.Inspect(counterDesign, counterIntent, cancelled.Token);
        throw new Exception("Cancellation ignored");
    }
    catch (OperationCanceledException) { checks++; }
}
Console.WriteLine($"CW-INT-13 structural fixture assertions: {checks}. " +
    "All outcomes Blocked or Refused. Golden/native RTL comparison: NotRun.");
