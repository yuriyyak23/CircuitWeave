using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Contracts;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Cli;

/// <summary>One pinned imperative method supplies all next values, including conditional holds.</summary>
public sealed record CSharpHlsPackedTransitionV1(string Schema, string ModuleName, string SemanticId,
    string ClockPort, string ResetPort, string? ResetBits, string EnablePort,
    PackedStateSelectionV1 Selection, IReadOnlyDictionary<string, string> OutputPorts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string, HwPackedRegisterControl>? RegisterControls = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReturnPort = null)
{
    public const string Profile = "hwp-packed-transition-v1";
    public const string ContractSchema = "circuitweave.packed-transition/v1";
    public const string ObjectStateSchema = "circuitweave.packed-transition/v3";
    public const string ElaborationSchema = "circuitweave.packed-elaboration/v1";
    internal static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 12,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<RefKind>(allowIntegerValues: false) }
    };

    /// <summary>Serialize the companion with the same wire contract as request-from-capture.</summary>
    public byte[] SerializeCanonical() => JsonSerializer.SerializeToUtf8Bytes(this, Wire);

    internal static CSharpHlsPackedTransitionV1 Decode(byte[] payload, CSharpHlsRequestV2 request,
        PinnedRoslynCandidateInputs inputs)
    {
        if (payload.Length is < 1 or > 65536) throw new InvalidDataException("Invalid packed transition size.");
        CSharpHlsPackedTransitionV1 contract = JsonSerializer.Deserialize<CSharpHlsPackedTransitionV1>(payload, Wire)
            ?? throw new InvalidDataException("Empty packed transition.");
        return Validate(contract, request, inputs);
    }

    // Only the Local v2 binding represents Ref as a JSON number. Keep the
    // general request wire format strict and retain the original bytes for SHA.
    internal static CSharpHlsPackedTransitionV1 DecodeLocal(byte[] payload, CSharpHlsRequestV2 request,
        PinnedRoslynCandidateInputs inputs, JsonSerializerOptions bindingOptions)
    {
        if (payload.Length is < 1 or > 65536) throw new InvalidDataException("Invalid packed transition size.");
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions
        {
            MaxDepth = 12, AllowDuplicateProperties = false
        });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("selection", out var selected) || selected.ValueKind != JsonValueKind.Object ||
            !selected.TryGetProperty("stateRefKind", out var kind) || kind.ValueKind != JsonValueKind.Number)
            return Decode(payload, request, inputs);

        if (!kind.TryGetInt32(out int value) || value != (int)RefKind.Ref ||
            !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.String ||
            schema.GetString() != "circuitweave.packed-transition/v2")
            throw new InvalidDataException("Invalid Local packed reference kind or schema.");

        var contract = root.Deserialize<CSharpHlsPackedTransitionV1>(bindingOptions)
            ?? throw new InvalidDataException("Empty Local packed transition.");
        if (!JsonElement.DeepEquals(root, JsonSerializer.SerializeToElement(contract, bindingOptions)))
            throw new InvalidDataException("Local packed companion differs from its binding shape.");
        return Validate(contract, request, inputs);
    }

    private static CSharpHlsPackedTransitionV1 Validate(CSharpHlsPackedTransitionV1 contract,
        CSharpHlsRequestV2 request, PinnedRoslynCandidateInputs inputs)
    {
        PackedStateSelectionV1 selection = contract.Selection;
        CSharpHlsRootSelectorV1 root = request.Root;
        CSharpHlsIntentV1 intent = request.Intent;
        static bool Name(string? s) => s is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        bool Reserve(string s) => Name(s) && names.Add(s);
        bool objectState = contract.Schema == ObjectStateSchema;
        if (contract.Schema is not (ContractSchema or "circuitweave.packed-transition/v2" or ObjectStateSchema) || !Name(contract.ModuleName) ||
            intent.ModuleName != contract.ModuleName || contract.SemanticId is not { Length: > 0 and <= 128 } ||
            contract.SemanticId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) ||
            contract.SemanticId != intent.SemanticId ||
            contract.SemanticId.Length > 128 ||
            contract.SemanticId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) ||
            !Reserve(contract.ClockPort) || !Reserve(contract.ResetPort) || !Reserve(contract.EnablePort) ||
            (contract.Schema == ContractSchema
                ? contract.RegisterControls is not null || !Bits(contract.ResetBits)
                : contract.RegisterControls is null || contract.ResetBits is not null) ||
            selection is not { Fields.Count: >= 1 and <= 16, PackedWidth: >= 1 and <= 4096 } ||
            selection.StateRefKind != (objectState ? RefKind.None : RefKind.Ref) ||
            selection.ReceiverDomain != (objectState ? PackedStateSelectionV1.NonNullSelectedPaths : null) ||
            contract.OutputPorts is null || contract.OutputPorts.Count != selection.Fields.Count ||
            string.IsNullOrWhiteSpace(selection.AssemblyName) || string.IsNullOrWhiteSpace(selection.SourcePath) ||
            !inputs.MatchesSourcePin(selection.AssemblyName, selection.SourcePath, selection.SourceSha256) ||
            root.GenericArity != 0 || root.ParameterTypes.Count > 16 ||
            (uint)selection.StateOrdinal >= root.ParameterTypes.Count ||
            (root.ReturnType == "System.Void" ? contract.ReturnPort is not null :
                !objectState || contract.ReturnPort is null || !Reserve(contract.ReturnPort)) ||
            intent.ResultWidth != selection.PackedWidth || intent.Signedness != "unsigned" ||
            intent.Overflow != "wrap" || intent.LatencyCycles != 1 || intent.InitiationInterval != 1)
            throw new InvalidDataException("Packed-state layout, signature, controls or source pin are invalid.");
        string[] parameters = root.ParameterTypes.ToArray();
        if (!objectState) parameters[selection.StateOrdinal] += "@";
        string id = $"M:{root.MetadataType}.{root.Member}({string.Join(",", parameters)})";
        if (selection.MethodDocumentationId != id || id.Length > 2048)
            throw new InvalidDataException("Packed-state method does not match its exact parameter signature.");
        HashSet<string> enables = new HashSet<string>(StringComparer.Ordinal) { contract.EnablePort };
        bool[] occupied = new bool[selection.PackedWidth];
        foreach (PackedStateSliceV1? field in selection.Fields)
        {
            if (field is null || string.IsNullOrEmpty(field.FieldName) ||
                field.Width is < 1 or > 64 || field.LeastSignificantBit < 0 ||
                field.LeastSignificantBit > occupied.Length - field.Width ||
                !field.FieldName.Split('.').All(Name) || !Reserve(field.PhysicalName) ||
                !contract.OutputPorts.TryGetValue(field.FieldName, out string? output) || !Reserve(output))
                throw new InvalidDataException("Every packed field needs one distinct output.");
            Span<bool> slice = occupied.AsSpan(field.LeastSignificantBit, field.Width);
            if (slice.Contains(true)) throw new InvalidDataException("Packed state fields overlap.");
            slice.Fill(true);
            if (contract.RegisterControls is null)
            {
                if (field.Width != contract.ResetBits!.Length)
                    throw new InvalidDataException("Shared reset bits must match each field width.");
            }
            else if (!contract.RegisterControls.TryGetValue(field.FieldName, out HwPackedRegisterControl? control) ||
                     control is null || !Bits(control.ResetBits) || field.Width != control.ResetBits.Length ||
                     (control.EnablePort is { } signal && enables.Add(signal) && !Reserve(signal)))
                throw new InvalidDataException("Each register requires reset bits of its exact width and an optional enable name.");
        }
        if (contract.RegisterControls is not null && contract.RegisterControls.Count != selection.Fields.Count)
            throw new InvalidDataException("Unexpected register controls.");
        return contract;

        static bool Bits(string? value) => value is { Length: > 0 and <= 64 } &&
            value.All(c => c is '0' or '1');
    }
}

/// <summary>Input to request-from-capture. Parameter types use CLR names without ref markers.</summary>
public sealed record CSharpHlsPackedContextV1(string SchemaVersion, string ProfileId, string Configuration,
    CSharpHlsRootSelectorV1 Root, CSharpHlsTargetV1 Target, CSharpHlsToolchainV1 Toolchain,
    CSharpHlsSourceIdentityV1 SourceIdentity, CSharpHlsPackedTransitionV1 PackedTransition)
{
    internal CSharpHlsSemanticRequestContextV1 ToContext()
    {
        bool elaboration = PackedTransition?.Schema == CSharpHlsPackedTransitionV1.ElaborationSchema;
        if (ProfileId != CSharpHlsPackedTransitionV1.Profile || PackedTransition?.Selection is null ||
            elaboration && (PackedTransition.Selection.PackedWidth != 0 || PackedTransition.Selection.Fields is not { Count: 0 } ||
                PackedTransition.ResetBits is not "0" && PackedTransition.RegisterControls is null ||
                PackedTransition.OutputPorts is null || PackedTransition.OutputPorts.Count > 16))
            throw new InvalidDataException("Missing packed transition profile or selection.");
        byte[] contract = PackedTransition.SerializeCanonical();
        return new(SchemaVersion, ProfileId, Configuration, Root,
            new(PackedTransition.ModuleName, PackedTransition.SemanticId, PackedTransition.Selection.PackedWidth,
                "unsigned", "wrap", 1, 1), Target, Toolchain, SourceIdentity,
            Convert.ToHexStringLower(SHA256.HashData(contract)), contract);
    }
}
