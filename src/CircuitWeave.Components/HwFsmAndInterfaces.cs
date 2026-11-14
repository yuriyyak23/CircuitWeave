using CircuitWeave.Contracts;

namespace CircuitWeave.Components;

public interface IHardwareComponentLibrary
{
    IReadOnlyList<Type> DiscoverComponents();
}

public sealed record HwConnection(string SourcePort, string SinkPort, string? ClockDomain = null);
public sealed record HwParameter(string Name, string Value);
public sealed record HwFsm(string Name, string ClockDomain, IReadOnlyList<HwFsmState> States);
public sealed record HwFsmState(string Name, bool IsInitial, IReadOnlyList<HwFsmEdge> Edges);
public sealed record HwFsmEdge(string Target, string ConditionId, int Priority);

public interface IHardwareCombinationalBlock
{
    string Name { get; }
    IReadOnlyList<HwPortContract> Ports { get; }
}

public interface IHardwareSequentialBlock : IHardwareCombinationalBlock
{
    string ClockDomain { get; }
    HwResetContract Reset { get; }
}
