using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace CircuitWeave.Contracts;

/// <summary>One typed SSA operation projected for dependence analysis.</summary>
public sealed record BehavioralScheduleOperationV1(
    string OperationId,
    string Signature,
    string ResultValueId,
    IReadOnlyList<string> OperandValueIds)
{
    // Admission evidence comes from the current typed BIR, including on reopen.
    [JsonIgnore]
    public BehavioralScheduleRomImage? RomImage { get; init; }
    [JsonIgnore]
    public HwBitVectorType? ResultType { get; init; }
}

public sealed record BehavioralScheduleRomImage(HwBitVectorType ResultType, ImmutableArray<string> Words);
public sealed record BehavioralScheduleLiteral(HwBitVectorType Type, string Bits);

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
    /// <summary>Exact literal leaves from current BIR admission, keyed by projected SSA ID.</summary>
    [JsonIgnore]
    public ImmutableDictionary<string, BehavioralScheduleLiteral> InputLiterals { get; init; } =
        ImmutableDictionary.Create<string, BehavioralScheduleLiteral>(StringComparer.Ordinal);
    [JsonIgnore]
    public ImmutableDictionary<string, HwBitVectorType> InputArgumentTypes { get; init; } =
        ImmutableDictionary.Create<string, HwBitVectorType>(StringComparer.Ordinal);
    [JsonIgnore]
    public ImmutableArray<HwBitVectorType> ReturnTypes { get; init; } = [];

    public static string OperationPrefix(string symbolDigest, string typedBodyDigest, string behavioralDigest)
    {
        string identity = $"cw-bir-schedule/v1\n{symbolDigest}\n{typedBodyDigest}\n{behavioralDigest}";
        return "op_" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(identity))) + "_";
    }
}
