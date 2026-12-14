using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsProduceCommand
{
    private static PackedStateSelectionV1? ReadPackedState(Dictionary<string, string> options,
        bool transition, ref StudioSupplementArtifact[] supplements)
    {
        bool supplied = options.TryGetValue("--packed-state", out var path);
        if (!options.TryGetValue("--packed-state-sha256", out var pin) && !supplied) return null;
        if (!transition || path is null || !Path.IsPathFullyQualified(path) || !Digest(pin))
            throw new InvalidDataException("Packed state requires a transition, absolute path and SHA-256 pin.");
        using var stream = File.OpenRead(path);
        if (stream.Length is < 1 or > 65536) throw new InvalidDataException("Invalid packed state contract size.");
        var payload = new byte[(int)stream.Length];
        stream.ReadExactly(payload);
        var hash = Sha(payload);
        if (stream.ReadByte() != -1 || !StringComparer.OrdinalIgnoreCase.Equals(hash, pin))
            throw new InvalidDataException("Packed state contract pin mismatch.");
        var selection = JsonSerializer.Deserialize<PackedStateSelectionV1>(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 4,
            AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        }) ?? throw new InvalidDataException("Empty packed state selection.");
        supplements = [.. supplements, new("packed-state-selection", StudioArtifactKind.CandidateRunProvenance,
            "packed-state-selection.json", payload, hash)];
        return selection;
    }
}
