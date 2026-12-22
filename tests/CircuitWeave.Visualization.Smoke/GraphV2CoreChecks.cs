using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;

internal static class GraphV2CoreChecks
{
public static void Run()
{
static void CheckV2(bool condition, string message)
{
    if (!condition) throw new Exception("Graph v2 Core producer: " + message);
}

static void RefusesV2(Action action, string message)
{
    try { action(); }
    catch (StudioVisualizationException) { return; }
    throw new Exception("Expected Graph v2 refusal: " + message);
}

HwDesign seed = StudioDemoDesign.Create();
HwBitVectorType u8 = new(8);
HwBitVectorType bit = new(1);
HwPortContract[] childPorts =
[
    new("data", HwPortDirection.Input, u8),
    new("clock", HwPortDirection.Input, bit, HwSignalKind.Clock),
    new("reset", HwPortDirection.Input, bit, HwSignalKind.Reset),
    new("result", HwPortDirection.Output, u8)
];
HwModule child = new("child-v2", "child-v2", childPorts,
    [new HwOutputDriveNode("drive", "result", "data")], []);
HwPortContract[] topPorts =
[
    new("dataA", HwPortDirection.Input, u8),
    new("dataB", HwPortDirection.Input, u8),
    new("clock", HwPortDirection.Input, bit, HwSignalKind.Clock),
    new("reset", HwPortDirection.Input, bit, HwSignalKind.Reset),
    new("resultA", HwPortDirection.Output, u8),
    new("resultB", HwPortDirection.Output, u8)
];
HwModule top = new("top-v2", "top-v2", topPorts, [],
[
    new("first", "child-v2", new Dictionary<string, string>
    { ["data"] = "dataA", ["clock"] = "clock", ["reset"] = "reset", ["result"] = "resultA" }, new Dictionary<string, string>()),
    new("second", "child-v2", new Dictionary<string, string>
    { ["data"] = "dataB", ["clock"] = "clock", ["reset"] = "reset", ["result"] = "resultB" }, new Dictionary<string, string>())
]);
HwDesign design = seed with { TopModule = "top-v2", Modules = [top, child] };
string pin = new CanonicalHwirSerializer().ComputeArtifactSha256(design);
StudioExportOptions graphV2 = new("synthetic-graph-v2", "Synthetic Graph v2")
{
    IncludeStructuralGraph = true,
    StructuralGraphFormat = StudioVisualizationSchemas.GraphV2,
    StructuralGraphCanonicalHwirSha256 = pin
};
StudioArtifactBundleExporter exporter = new();
StudioExportBundle exported = exporter.Export(design, graphV2);
CheckV2(exported.Graph.SchemaVersion == StudioVisualizationSchemas.GraphV2, "v2 schema emitted");
CheckV2(exported.Graph.Hierarchy is { Instances.Count: 3, PortBindings.Count: 8 }, "two child occurrences and all bindings emitted");
var childRows = exported.Graph.Hierarchy!.PortBindings.Where(row => row.InstancePathId != exported.Graph.Hierarchy.TopInstancePathId).ToArray();
CheckV2(childRows.Length == 8 && childRows.Select(row => row.InstancePathId).Distinct().Count() == 2,
    "each child occurrence has its own typed port bindings");
CheckV2(childRows.All(row => row.Disposition == "Bound" && row.Width is 1 or 8),
    "parent/child bindings preserve width and status");
CheckV2(childRows.Count(row => row.PortId == "clock" && row.SignalKind == "Clock") == 2 &&
    childRows.Count(row => row.PortId == "reset" && row.SignalKind == "Reset") == 2,
    "clock and reset kinds are retained for both occurrences");

StudioExportOptions graphV1 = graphV2 with { StructuralGraphFormat = StudioVisualizationSchemas.Graph,
    StructuralGraphCanonicalHwirSha256 = null };
StudioExportBundle legacy = exporter.Export(design, graphV1);
CheckV2(legacy.Graph.SchemaVersion == StudioVisualizationSchemas.Graph && legacy.Graph.Hierarchy is null,
    "Graph v1 compatibility remains unchanged");

HwModule wrongClockParent = top with { Ports = topPorts.Select(port => port.Name == "clock"
    ? port with { Kind = HwSignalKind.Data } : port).ToArray() };
HwDesign wrongClock = design with { Modules = [wrongClockParent, child] };
string wrongClockPin = new CanonicalHwirSerializer().ComputeArtifactSha256(wrongClock);
RefusesV2(() => exporter.Export(wrongClock, graphV2 with { StructuralGraphCanonicalHwirSha256 = wrongClockPin }),
    "parent data cannot bind to child clock");

HwModule wrongChannelParent = top with { Ports = topPorts.Select(port => port.Name == "dataA"
    ? port with { Kind = HwSignalKind.Clock } : port).ToArray() };
foreach (HwSignalKind childKind in new[] { HwSignalKind.Data, HwSignalKind.Channel, HwSignalKind.Memory })
{
    HwModule incompatibleChild = child with { Ports = childPorts.Select(port => port.Name == "data"
        ? port with { Kind = childKind } : port).ToArray() };
    HwDesign wrongSignalKind = design with { Modules = [wrongChannelParent, incompatibleChild] };
    string wrongSignalKindPin = new CanonicalHwirSerializer().ComputeArtifactSha256(wrongSignalKind);
    RefusesV2(() => exporter.Export(wrongSignalKind,
        graphV2 with { StructuralGraphCanonicalHwirSha256 = wrongSignalKindPin }),
        $"parent clock cannot bind to child {childKind}");
}

RefusesV2(() => exporter.Export(design, graphV2 with { StructuralGraphCanonicalHwirSha256 = new string('0', 64) }),
    "canonical HWIR pin mismatch is rejected");
}
}
