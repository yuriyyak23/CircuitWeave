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

    internal sealed class BatchEncoding
    {
        private sealed record Entry(PreparedHardwareSchedule Plan, byte[] Bytes);
        private Entry? last;

        // A batch may have several concurrent variants of the same prepared
        // plan. Only those sharing the exact plan wait for its encoding.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PreparedHardwareSchedule, object> gates = new();
        internal byte[] EncodeArchitecture(PreparedHardwareSchedule plan, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Entry? hit = Volatile.Read(ref last);
            if (hit is not null && ReferenceEquals(hit.Plan, plan)) return hit.Bytes;
            lock (gates.GetValue(plan, static _ => new object()))
            {
                token.ThrowIfCancellationRequested();
                hit = Volatile.Read(ref last);
                if (hit is not null && ReferenceEquals(hit.Plan, plan)) return hit.Bytes;
                byte[] encoded = Encode(plan);
                token.ThrowIfCancellationRequested();
                if (encoded.Length <= 16 * 1024 * 1024)
                    Volatile.Write(ref last, new Entry(plan, encoded));
                return encoded;
            }
        }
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
        // Return the original admitted plan without rebuilding it. This comparison
        // does not protect against mutations made after the check.
        return admitted;
    }
}
