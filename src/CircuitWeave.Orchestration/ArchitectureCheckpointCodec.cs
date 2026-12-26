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

    private sealed class BoundedCancellationStream(CancellationToken token) : MemoryStream(0)
    {
        private void CheckWrite(int count)
        {
            token.ThrowIfCancellationRequested();
            if (count < 0 || Position > MaximumBytes - count)
                throw new InvalidDataException("Architecture checkpoint exceeds its byte budget.");
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            CheckWrite(count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            CheckWrite(buffer.Length);
            base.Write(buffer);
        }

        public override void WriteByte(byte value)
        {
            CheckWrite(1);
            base.WriteByte(value);
        }
    }

    internal static byte[] Encode(PreparedHardwareSchedule prepared, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        token.ThrowIfCancellationRequested();
        BehavioralScheduleProjectionV1 projection = SemanticCheckpointCodec.FreezeForWire(prepared.Projection, token);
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
        using BoundedCancellationStream output = new BoundedCancellationStream(token);
        JsonSerializer.Serialize(output, payload, Options);
        token.ThrowIfCancellationRequested();
        if (output.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Architecture checkpoint exceeds its byte budget.");
        byte[] source = output.GetBuffer();
        byte[] bytes = new byte[checked((int)output.Length)];
        for (int offset = 0; offset < bytes.Length; offset += 65536)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(65536, bytes.Length - offset);
            source.AsSpan(offset, count).CopyTo(bytes.AsSpan(offset, count));
        }
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    private static bool BytesEqual(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        CancellationToken token)
    {
        if (left.Length != right.Length) return false;
        const int block = 65536;
        while (!left.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(block, left.Length);
            if (!left[..count].SequenceEqual(right[..count])) return false;
            left = left[count..];
            right = right[count..];
        }
        token.ThrowIfCancellationRequested();
        return true;
    }

    internal static PreparedHardwareSchedule Reopen(byte[] bytes, PreparedHardwareSchedule admitted,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Invalid checkpoint size.");
        // A reference-keyed batch entry can predate mutations of nested plan
        // collections. Re-encode the current composition for every reopen.
        byte[] retained = SemanticCheckpointCodec.SnapshotBytes(bytes, token);
        byte[] current = Encode(admitted, token);
        token.ThrowIfCancellationRequested();
        if (!BytesEqual(retained, current, token))
            throw new InvalidDataException("Architecture checkpoint differs from the admitted BIR composition.");

        // Parse the exact retained snapshot compared above. The caller still
        // owns the original byte array and may mutate it during admission.
        Payload payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(retained, Options)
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
        byte[] roundtrip = Encode(reopened, token);
        token.ThrowIfCancellationRequested();
        if (!BytesEqual(retained, roundtrip, token))
            throw new InvalidDataException("Architecture checkpoint did not reopen losslessly.");
        if (!BytesEqual(bytes, retained, token))
            throw new InvalidDataException("Architecture checkpoint changed during admission.");
        return reopened;
    }
}
