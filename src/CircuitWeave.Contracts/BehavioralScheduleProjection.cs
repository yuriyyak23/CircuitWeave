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
    string ReturnValueId)
{
    public required string BehavioralDigest { get; init; }
    public IReadOnlyList<string> ReturnValueIds { get; init; } = [ReturnValueId];
    /// <summary>Maps argument SSA identities to the exact ordered formal parameter ordinal.</summary>
    public IReadOnlyDictionary<string, int> InputArgumentOrdinals { get; init; } =
        System.Collections.Immutable.ImmutableDictionary<string, int>.Empty;

    public static string OperationPrefix(string symbolDigest, string typedBodyDigest, string behavioralDigest)
    {
        string identity = $"cw-bir-schedule/v1\n{symbolDigest}\n{typedBodyDigest}\n{behavioralDigest}";
        return "op_" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(identity))) + "_";
    }
}
