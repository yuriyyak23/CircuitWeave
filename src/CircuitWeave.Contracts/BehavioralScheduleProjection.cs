namespace CircuitWeave.Contracts;

/// <summary>One typed SSA operation projected for dependence analysis.</summary>
public sealed record BehavioralScheduleOperationV1(
    string OperationId,
    string Signature,
    string ResultValueId,
    IReadOnlyList<string> OperandValueIds);

/// <summary>Immutable pure straight-line BIR projection bound to the exact admitted function.</summary>
public sealed record BehavioralScheduleProjectionV1(
    string ExactSymbol,
    string SymbolDigest,
    string TypedBodyDigest,
    IReadOnlyList<string> InputValueIds,
    IReadOnlyList<BehavioralScheduleOperationV1> Operations,
    string ReturnValueId);
