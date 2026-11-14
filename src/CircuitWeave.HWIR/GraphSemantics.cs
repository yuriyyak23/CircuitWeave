using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

public sealed record HwClockDomain(string Name, HwClockEdge Edge, string? ResetName);
public sealed record HwStateTransition(string RegisterId, string NextExpression, string? Enable);
public sealed record HwFsmState(string Id, bool Initial);
public sealed record HwFsmTransition(string From, string To, string Condition, int Priority);
public sealed record HwStateMachine(string Id, string ClockDomain,
    IReadOnlyList<HwFsmState> States, IReadOnlyList<HwFsmTransition> Transitions);
public sealed record HwProtocolContract(string Name, bool Backpressure,
    string Ordering, int MinimumLatency, int MaximumLatency);
public sealed record HwArchitecturalTags(string? SlotClass, int? Lane, int? ContextId,
    bool? HardPinned, string? RetireEffect, string? MatrixStreamClass);
