using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>An explicit, unique combinational driver for an output port.</summary>
public sealed record HwOutputDriveNode(string Id, string OutputPort, string Value,
    HwSourceOrigin? Origin = null) : HwNode(Id, Origin);
