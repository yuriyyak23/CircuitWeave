using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsRamTransitionV1(string Schema, string AssemblyName, string SourcePath,
    string SourceSha256, string SymbolSha256, string ClockPort, string ReadDataPort,
    byte[] InitialBytes, string InitialBytesSha256,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CSharpHlsRamImageV1>? AdditionalImages = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? MemoryAliasing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CircuitWeave.Frontend.RamReceiverImage>? Receivers = null)
{
    internal const string Profile = HwClockedProfiles.BoundedRam1R1W;

    internal static CSharpHlsRamTransitionV1 Decode(byte[] payload, CSharpHlsRequestV2 request,
        PinnedRoslynCandidateInputs inputs)
    {
        if (payload.Length is < 1 or > 16384) throw new InvalidDataException("Invalid RAM contract size.");
        CSharpHlsRamTransitionV1 binding = JsonSerializer.Deserialize<CSharpHlsRamTransitionV1>(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 4,
            AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        }) ?? throw new InvalidDataException("Missing RAM contract.");
        bool stateful = binding.Schema == "circuitweave.ram-transition/v2";
        if (stateful ? binding.Receivers is not { Count: > 0 and <= 16 } images ||
                images.Any(image => image is null || !Name(image.StorageId) || image.StorageId.Length > 64 ||
                    (uint)image.ParameterOrdinal >= request.Root.ParameterTypes.Count ||
                    image.Fields is not { Count: > 0 and <= 16 } || image.Fields.Keys.Any(k => !Name(k))) ||
                !images.Select(i => i.ParameterOrdinal).SequenceEqual(images.Select(i => i.ParameterOrdinal).Distinct().Order())
            : binding.Schema != "circuitweave.ram-transition/v1" || binding.Receivers is not null)
            throw new InvalidDataException("Invalid RAM receiver image contract.");
        if (
            string.IsNullOrWhiteSpace(binding.AssemblyName) || string.IsNullOrWhiteSpace(binding.SourcePath) ||
            !Sha(binding.SourceSha256) || !Sha(binding.SymbolSha256) ||
            !inputs.MatchesSourcePin(binding.AssemblyName, binding.SourcePath, binding.SourceSha256) ||
            !Name(binding.ClockPort) || !Name(binding.ReadDataPort) || binding.ClockPort == binding.ReadDataPort ||
            !Name(request.Intent.ModuleName) ||
            !(request.Intent.ResultWidth == 8 && request.Intent.Signedness == "unsigned" && request.Root.ReturnType == "System.Byte" ||
              stateful && request.Intent.ResultWidth == 32 && request.Intent.Signedness == "signed" && request.Root.ReturnType == "System.Int32") ||
            binding.InitialBytes is not { Length: >= 2 and <= 4096 } initial ||
            !System.Numerics.BitOperations.IsPow2(initial.Length) ||
            Convert.ToHexStringLower(SHA256.HashData(initial)) != binding.InitialBytesSha256)
            throw new InvalidDataException("RAM geometry, initial image or exact source binding is invalid.");
        if (binding.AdditionalImages is { } extra)
        {
            if (binding.MemoryAliasing != "disjoint")
                throw new InvalidDataException("Multi-region RAM requires explicit disjoint memory aliasing.");
            int[] byteArrayOrdinals = request.Root.ParameterTypes.Select((type, ordinal) => (type, ordinal))
                .Where(row => row.type is "System.Byte[]" or "byte[]")
                .Select(row => row.ordinal).ToArray();
            if (extra.Count is < 1 or > 3 || byteArrayOrdinals.Length is < 2 or > 4 ||
                initial.Length is < 2 or > 16 || extra.Any(image => image is null ||
                    image.ParameterOrdinal < 0 || image.ParameterOrdinal >= request.Root.ParameterTypes.Count ||
                    !byteArrayOrdinals.Contains(image.ParameterOrdinal) ||
                    image.InitialBytes is not { Length: >= 2 and <= 16 } bytes ||
                    !System.Numerics.BitOperations.IsPow2(bytes.Length) ||
                    !Sha(image.InitialBytesSha256) ||
                    Convert.ToHexStringLower(SHA256.HashData(bytes)) != image.InitialBytesSha256) ||
                extra.Select(image => image.ParameterOrdinal).Distinct().Count() != extra.Count ||
                extra.Any(image => image.ParameterOrdinal == byteArrayOrdinals[0]) ||
                !extra.Select(image => image.ParameterOrdinal).Append(byteArrayOrdinals[0])
                    .Order().SequenceEqual(byteArrayOrdinals))
                throw new InvalidDataException("RAM companion must pin one bounded initial image for each exact byte-array formal.");
        }
        else if (binding.MemoryAliasing is not null)
        {
            throw new InvalidDataException("Memory aliasing policy is only valid for multi-region RAM.");
        }
        return binding;
    }

    internal IReadOnlyDictionary<int, ReadOnlyMemory<byte>> AdditionalImagesByOrdinal() =>
        (AdditionalImages ?? []).ToDictionary(image => image.ParameterOrdinal,
            image => (ReadOnlyMemory<byte>)image.InitialBytes);

    internal HardwareBindingSource ToSource(CSharpHlsRequestV2 request) => new()
    {
        Repository = request.SourceIdentity.Repository, Commit = request.SourceIdentity.Commit,
        Path = SourcePath, Assembly = AssemblyName, SourceDigest = SourceSha256, SymbolDigest = SymbolSha256,
        Type = request.Root.MetadataType, Member = request.Root.Member, MemberKind = "method",
        ParameterTypes = request.Root.ParameterTypes, ReturnType = request.Root.ReturnType,
        GenericArity = request.Root.GenericArity
    };

    private static bool Sha(string? pin) => pin is { Length: 64 } &&
        pin.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool Name(string? value) => value is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
}

internal sealed record CSharpHlsRamImageV1(int ParameterOrdinal, byte[] InitialBytes,
    string InitialBytesSha256);

internal sealed record CSharpHlsRamContextV1(string SchemaVersion, string ProfileId, string Configuration,
    CSharpHlsRootSelectorV1 Root, CSharpHlsIntentV1 Intent, CSharpHlsTargetV1 Target,
    CSharpHlsToolchainV1 Toolchain, CSharpHlsSourceIdentityV1 SourceIdentity, CSharpHlsRamTransitionV1 RamTransition)
{
    internal CSharpHlsSemanticRequestContextV1 ToContext(JsonSerializerOptions options)
    {
        if (ProfileId != CSharpHlsRamTransitionV1.Profile || RamTransition is null)
            throw new InvalidDataException("Missing explicit RAM profile or transition contract.");
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(RamTransition, options);
        return new(SchemaVersion, ProfileId, Configuration, Root, Intent, Target, Toolchain, SourceIdentity,
            Convert.ToHexStringLower(SHA256.HashData(payload)), payload);
    }
}
