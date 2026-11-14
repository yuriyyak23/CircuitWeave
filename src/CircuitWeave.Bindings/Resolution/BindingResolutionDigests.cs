using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings.Resolution;

/// <summary>
/// Compatible with the canonical v0.2 lock domains. Keep isolated from the P01-owned codec.
/// INT-02 must replace duplicated canonicalization with a shared versioned API.
/// </summary>
public static class BindingResolutionDigests
{
    private static readonly JsonSerializerOptions Options = MakeOptions();

    public static string Target(HwTargetDescription target) => Hash("target", target);
    public static string SemanticContract(HwHardwareContract contract) =>
        Hash("semantic-contract", contract with
        {
            Ports = contract.Ports.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray()
        });
    public static string Implementation(HardwareBindingImplementation implementation) =>
        Hash("implementation", implementation);

    /// <summary>v0.2 Roslyn exact-method fingerprint without a Roslyn project reference.</summary>
    public static string ExactMethodSymbol(HwSourceSymbolIdentity symbol)
    {
        var signature = new
        {
            symbol.Repository,
            symbol.Commit,
            symbol.Path,
            symbol.Assembly,
            Type = symbol.DeclaringType,
            symbol.Member,
            symbol.MemberKind,
            symbol.ParameterTypes,
            symbol.ReturnType,
            symbol.GenericArity,
            symbol.SourceDigest
        };
        return Sha256(Encoding.UTF8.GetBytes("CircuitWeave/roslyn-exact-symbol/v1\n" +
            JsonSerializer.Serialize(signature)));
    }

    public static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(x => x is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static bool Matches(VerifiedBindingArtifact? artifact) =>
        artifact is not null && !artifact.Bytes.IsEmpty &&
        IsSha256(artifact.Sha256) &&
        artifact.Sha256 == Sha256(artifact.Bytes.Span);

    private static string Hash<T>(string domain, T value) =>
        Sha256(Encoding.UTF8.GetBytes("CircuitWeave/" + domain + "/v1\n" +
            Canonical(JsonSerializer.SerializeToElement(value, Options))));

    private static string Canonical(JsonElement value)
    {
        using MemoryStream output = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(output))
            WriteCanonical(writer, value);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty entry in value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(entry.Name);
                    WriteCanonical(writer, entry.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in value.EnumerateArray())
                    WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static JsonSerializerOptions MakeOptions()
    {
        JsonSerializerOptions options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
