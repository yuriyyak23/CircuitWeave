using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Cli;

/// <summary>One pinned imperative method supplies all next values, including conditional holds.</summary>
public sealed record CSharpHlsPackedTransitionV1(string Schema, string ModuleName, string SemanticId,
    string ClockPort, string ResetPort, string ResetBits, string EnablePort,
    PackedStateSelectionV1 Selection, IReadOnlyDictionary<string,string> OutputPorts)
{
    public const string Profile = "hwp-packed-transition-v1";
    public const string ContractSchema = "circuitweave.packed-transition/v1";
    internal static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 12,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<RefKind>(allowIntegerValues: false) }
    };

    internal static CSharpHlsPackedTransitionV1 Decode(byte[] payload, CSharpHlsRequestV2 request,
        PinnedRoslynCandidateInputs inputs)
    {
        if (payload.Length is < 1 or > 65536) throw new InvalidDataException("Invalid packed transition size.");
        var contract = JsonSerializer.Deserialize<CSharpHlsPackedTransitionV1>(payload, Wire)
            ?? throw new InvalidDataException("Empty packed transition.");
        var selection = contract.Selection;
        var root = request.Root;
        var intent = request.Intent;
        static bool Name(string? s) => s is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        var names = new HashSet<string>(StringComparer.Ordinal);
        bool Reserve(string s) => Name(s) && names.Add(s);
        if (contract.Schema != ContractSchema || !Name(contract.ModuleName) ||
            intent.ModuleName != contract.ModuleName || contract.SemanticId != intent.SemanticId ||
            contract.SemanticId.Length > 128 ||
            contract.SemanticId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) ||
            !Reserve(contract.ClockPort) || !Reserve(contract.ResetPort) || !Reserve(contract.EnablePort) ||
            contract.ResetBits is not { Length: > 0 and <= 64 } || contract.ResetBits.Any(c => c is not ('0' or '1')) ||
            selection is not { StateRefKind: RefKind.Ref, Fields.Count: >= 1 and <= 16, PackedWidth: >= 1 and <= 4096 } ||
            contract.OutputPorts is null || contract.OutputPorts.Count != selection.Fields.Count ||
            string.IsNullOrWhiteSpace(selection.AssemblyName) || string.IsNullOrWhiteSpace(selection.SourcePath) ||
            !inputs.MatchesSourcePin(selection.AssemblyName, selection.SourcePath, selection.SourceSha256) ||
            (uint)selection.StateOrdinal >= root.ParameterTypes.Count || root.ReturnType != "System.Void" ||
            intent.ResultWidth != selection.PackedWidth || intent.Signedness != "unsigned")
            throw new InvalidDataException("Packed-state layout, signature, controls or source pin are invalid.");
        var parameters = root.ParameterTypes.ToArray();
        parameters[selection.StateOrdinal] += "@";
        string id = $"M:{root.MetadataType}.{root.Member}({string.Join(",", parameters)})";
        if (selection.MethodDocumentationId != id || id.Length > 2048)
            throw new InvalidDataException("Packed-state method does not match the exact by-reference selector.");
        foreach (var field in selection.Fields)
            if (field is null || !Reserve(field.FieldName) || field.Width != contract.ResetBits.Length ||
                !contract.OutputPorts.TryGetValue(field.FieldName, out var output) || !Reserve(output))
                throw new InvalidDataException("Every packed field needs one distinct output and a matching reset width.");
        return contract;
    }
}

/// <summary>Input to request-from-capture. Parameter types use CLR names without ref markers.</summary>
public sealed record CSharpHlsPackedContextV1(string SchemaVersion, string ProfileId, string Configuration,
    CSharpHlsRootSelectorV1 Root, CSharpHlsTargetV1 Target, CSharpHlsToolchainV1 Toolchain,
    CSharpHlsSourceIdentityV1 SourceIdentity, CSharpHlsPackedTransitionV1 PackedTransition)
{
    internal CSharpHlsSemanticRequestContextV1 ToContext()
    {
        if (ProfileId != CSharpHlsPackedTransitionV1.Profile || PackedTransition?.Selection is null)
            throw new InvalidDataException("Missing packed transition profile or selection.");
        byte[] contract = JsonSerializer.SerializeToUtf8Bytes(PackedTransition, CSharpHlsPackedTransitionV1.Wire);
        return new(SchemaVersion, ProfileId, Configuration, Root,
            new(PackedTransition.ModuleName, PackedTransition.SemanticId, PackedTransition.Selection.PackedWidth,
                "unsigned", "wrap", 1, 1), Target, Toolchain, SourceIdentity,
            Convert.ToHexStringLower(SHA256.HashData(contract)), contract);
    }
}
