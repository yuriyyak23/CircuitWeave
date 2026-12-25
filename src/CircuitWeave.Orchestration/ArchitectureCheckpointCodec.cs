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
        BehavioralScheduleProjectionV1 projection = prepared.Projection with
        {
            InputArgumentOrdinals = prepared.Projection.InputArgumentOrdinals.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(StringComparer.Ordinal)
        };
        Payload payload = new Payload(Schema, CheckpointDesign.Capture(prepared.Design), projection, prepared.Problem,
            [.. prepared.Names.Order(StringComparer.Ordinal)],
            prepared.Resets.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal), [.. prepared.Roots],
            [.. prepared.ConditionalUnits]);
        if (projection.Operations is null || payload.Problem.Operations.IsDefault ||
            payload.Problem.Dependences.IsDefault || payload.Problem.Resources.IsDefault ||
            payload.Problem.Operations.Any(x => x is null) || payload.Problem.Dependences.Any(x => x is null) ||
            payload.Problem.Resources.Any(x => x is null) || payload.Roots.Length is < 1 or > 16 ||
            payload.Roots.Any(x => x is null) || payload.ConditionalUnits.Any(x => x is null) ||
            payload.Names.Distinct(StringComparer.Ordinal).Count() != payload.Names.Length)
            throw new InvalidDataException("Invalid architecture checkpoint schedule data.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Options);
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Architecture checkpoint exceeds its byte budget.");
        return bytes;
    }

    internal static PreparedHardwareSchedule Reopen(byte[] bytes, PreparedHardwareSchedule admitted,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Invalid checkpoint size.");
        // A reference-keyed batch entry can predate mutations of nested plan
        // collections. Re-encode the current composition for every reopen.
        byte[] current = Encode(admitted);
        token.ThrowIfCancellationRequested();
        if (!bytes.AsSpan().SequenceEqual(current))
            throw new InvalidDataException("Architecture checkpoint differs from the admitted BIR composition.");

        // Reopen from the retained document so later consumers do not continue
        // reading nested collections owned by the mutable admitted composition.
        Payload payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(bytes, Options)
                ?? throw new InvalidDataException("Missing architecture checkpoint payload.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid architecture checkpoint payload.", exception);
        }
        token.ThrowIfCancellationRequested();
        if (payload.Schema != Schema || payload.Design is null || payload.Projection is null ||
            payload.Problem is null || payload.Names is null || payload.Resets is null ||
            payload.Roots is null || payload.ConditionalUnits is null ||
            payload.Projection.InputValueIds is null || payload.Projection.Operations is null ||
            payload.Projection.ReturnValueIds is null || payload.Projection.InputArgumentOrdinals is null ||
            payload.Projection.Operations.Any(operation => operation is null || operation.OperandValueIds is null) ||
            payload.Roots.Any(root => root is null || root.Inputs is null))
            throw new InvalidDataException("Invalid architecture checkpoint contents.");

        BehavioralScheduleProjectionV1 projection = payload.Projection with
        {
            InputValueIds = payload.Projection.InputValueIds.ToImmutableArray(),
            Operations = payload.Projection.Operations.Select(operation => operation with
                { OperandValueIds = operation.OperandValueIds.ToImmutableArray() }).ToImmutableArray(),
            ReturnValueIds = payload.Projection.ReturnValueIds.ToImmutableArray(),
            InputArgumentOrdinals = payload.Projection.InputArgumentOrdinals.ToImmutableDictionary(StringComparer.Ordinal)
        };
        PreparedHardwareSchedule reopened = new PreparedHardwareSchedule(payload.Design.Open(),
            projection, payload.Problem, payload.Names.ToImmutableHashSet(StringComparer.Ordinal),
            payload.Resets.ToImmutableDictionary(StringComparer.Ordinal),
            payload.Roots.Select(root => root with { Inputs = root.Inputs.ToImmutableArray() }).ToImmutableArray())
        {
            ConditionalUnits = payload.ConditionalUnits.ToImmutableArray()
        };
        token.ThrowIfCancellationRequested();
        byte[] roundtrip = Encode(reopened);
        token.ThrowIfCancellationRequested();
        if (!bytes.AsSpan().SequenceEqual(roundtrip))
            throw new InvalidDataException("Architecture checkpoint did not reopen losslessly.");
        return reopened;
    }
}
