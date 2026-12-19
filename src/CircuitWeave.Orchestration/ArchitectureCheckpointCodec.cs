using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

internal static class ArchitectureCheckpointCodec
{
    private const int MaximumBytes = 48 * 1024 * 1024;
    private const string Schema = "circuitweave.architecture-checkpoint/v1";
    private sealed record Payload(string Schema, CheckpointDesign Design,
        BehavioralScheduleProjectionV1 Projection, ScheduleProblemInput Problem,
        string[] Names, Dictionary<string, string> Resets,
        ScheduledRootBinding[] Roots, ConditionalUnitBinding[] ConditionalUnits);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 48, AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static byte[] Encode(PreparedHardwareSchedule prepared)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        var projection = prepared.Projection with
        {
            InputArgumentOrdinals = prepared.Projection.InputArgumentOrdinals.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(StringComparer.Ordinal)
        };
        var payload = new Payload(Schema, CheckpointDesign.Capture(prepared.Design), projection, prepared.Problem,
            [.. prepared.Names.Order(StringComparer.Ordinal)],
            prepared.Resets.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal), [.. prepared.Roots],
            [.. prepared.ConditionalUnits]);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Options);
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Architecture checkpoint exceeds its byte budget.");
        return bytes;
    }

    internal static PreparedHardwareSchedule Reopen(byte[] bytes, PreparedHardwareSchedule admitted, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Invalid checkpoint size.");
        // Equality to the canonical encoding of the independently composed
        // problem checks both lineage and encoding before deserializing.
        if (!bytes.AsSpan().SequenceEqual(Encode(admitted)))
            throw new InvalidDataException("Architecture checkpoint differs from the admitted BIR composition.");
        token.ThrowIfCancellationRequested();
        var p = JsonSerializer.Deserialize<Payload>(bytes, Options)
            ?? throw new InvalidDataException("Missing architecture checkpoint.");
        if (p.Schema != Schema || p.Design is null ||
            p.Projection?.Operations is null || p.Problem is null || p.Names is null || p.Resets is null ||
            p.Roots is null || p.ConditionalUnits is null)
            throw new InvalidDataException("Malformed or noncanonical architecture checkpoint.");
        var design = p.Design.Open();
        if (p.Problem.Operations.IsDefault || p.Problem.Dependences.IsDefault || p.Problem.Resources.IsDefault ||
            p.Problem.Operations.Any(x => x is null) || p.Problem.Dependences.Any(x => x is null) ||
            p.Problem.Resources.Any(x => x is null) || p.Names.Distinct(StringComparer.Ordinal).Count() != p.Names.Length ||
            p.Roots.Length is < 1 or > 16 || p.Roots.Any(x => x is null) ||
            p.ConditionalUnits.Any(x => x is null))
            throw new InvalidDataException("Invalid architecture checkpoint schedule data.");
        token.ThrowIfCancellationRequested();
        return new(design, p.Projection, p.Problem, p.Names.ToImmutableHashSet(StringComparer.Ordinal),
            p.Resets.ToImmutableDictionary(StringComparer.Ordinal), [.. p.Roots])
        { ConditionalUnits = [.. p.ConditionalUnits] };
    }
}