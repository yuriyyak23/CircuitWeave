using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsRamTransitionV1(string Schema, string AssemblyName, string SourcePath,
    string SourceSha256, string SymbolSha256, string ClockPort, string ReadDataPort,
    byte[] InitialBytes, string InitialBytesSha256)
{
    internal const string Profile = HwClockedProfiles.BoundedRam1R1W;

    internal static CSharpHlsRamTransitionV1 Decode(byte[] payload, CSharpHlsRequestV2 request,
        PinnedRoslynCandidateInputs inputs)
    {
        if (payload.Length is < 1 or > 16384) throw new InvalidDataException("Invalid RAM contract size.");
        var binding = JsonSerializer.Deserialize<CSharpHlsRamTransitionV1>(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 3,
            AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        }) ?? throw new InvalidDataException("Missing RAM contract.");
        if (binding.Schema != "circuitweave.ram-transition/v1" ||
            string.IsNullOrWhiteSpace(binding.AssemblyName) || string.IsNullOrWhiteSpace(binding.SourcePath) ||
            !Sha(binding.SourceSha256) || !Sha(binding.SymbolSha256) ||
            !inputs.MatchesSourcePin(binding.AssemblyName, binding.SourcePath, binding.SourceSha256) ||
            !Name(binding.ClockPort) || !Name(binding.ReadDataPort) || binding.ClockPort == binding.ReadDataPort ||
            !Name(request.Intent.ModuleName) || request.Intent.ResultWidth != 8 ||
            request.Intent.Signedness != "unsigned" || request.Root.ReturnType != "System.Byte" ||
            binding.InitialBytes is not { Length: >= 2 and <= 4096 } initial ||
            !System.Numerics.BitOperations.IsPow2(initial.Length) ||
            Convert.ToHexStringLower(SHA256.HashData(initial)) != binding.InitialBytesSha256)
            throw new InvalidDataException("RAM geometry, initial image or exact source binding is invalid.");
        return binding;
    }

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
