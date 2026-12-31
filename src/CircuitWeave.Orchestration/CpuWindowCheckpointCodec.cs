using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

internal static class CpuWindowCheckpointCodec
{
    private const int MaximumBytes = 36 * 1024 * 1024;
    private const int MaximumSource = 16 * 1024 * 1024;
    private const int MaximumHardware = 8 * 1024 * 1024;
    private const int MaximumMap = 64 * 1024;
    private const string LegacySchema = "circuitweave.cpu-window-checkpoint/v1";
    private const string MixedSchema = "circuitweave.cpu-window-checkpoint/v2";

    private static string SchemaFor(CpuWindowCheckpoint checkpoint) =>
        checkpoint.Dedicated.Plan.CmaComplement is null ? LegacySchema : MixedSchema;

    private sealed record Payload(string Schema, CpuWindowCheckpoint Checkpoint);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 48,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        IgnoreReadOnlyProperties = true
    };

    private sealed class BoundedStream(CancellationToken token) : MemoryStream
    {
        private void Check(int count)
        {
            token.ThrowIfCancellationRequested();
            if (count < 0 || Position > MaximumBytes - count)
                throw Invalid("CPU window checkpoint exceeds its byte budget.");
        }
        public override void Write(byte[] buffer, int offset, int count)
        {
            Check(count);
            base.Write(buffer, offset, count);
        }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Check(buffer.Length);
            base.Write(buffer);
        }
        public override void WriteByte(byte value)
        {
            Check(1);
            base.WriteByte(value);
        }
    }

    internal static byte[] Encode(CpuWindowCheckpoint checkpoint, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(checkpoint, token);
        using var output = new BoundedStream(token);
        try
        {
            JsonSerializer.Serialize(output, new Payload(SchemaFor(checkpoint), checkpoint), Options);
        }
        catch (JsonException ex) { throw Invalid("Invalid CPU window checkpoint.", ex); }
        catch (NotSupportedException ex) { throw Invalid("Unsupported CPU window checkpoint.", ex); }
        token.ThrowIfCancellationRequested();
        if (output.Length is < 1 or > MaximumBytes) throw Invalid("Invalid CPU window checkpoint size.");
        return Snapshot(output.GetBuffer().AsSpan(0, checked((int)output.Length)), token);
    }

    internal static CpuWindowCheckpoint Decode(ReadOnlyMemory<byte> bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (bytes.Length is < 1 or > MaximumBytes) throw Invalid("Invalid CPU window checkpoint size.");
        byte[] frozen = Snapshot(bytes.Span, token);
        try
        {
            // Bound structural complexity before allocating the object graph.
            var reader = new Utf8JsonReader(frozen, new JsonReaderOptions { MaxDepth = 48 });
            int count = 0;
            while (reader.Read())
            {
                if ((++count & 1023) == 0) token.ThrowIfCancellationRequested();
                if (count > 200_000) throw Invalid("CPU window checkpoint has too many JSON tokens.");
            }
            var payload = JsonSerializer.Deserialize<Payload>(frozen, Options);
            if (payload is null || payload.Schema is not (LegacySchema or MixedSchema) || payload.Checkpoint is null)
                throw Invalid("Invalid CPU window checkpoint schema.");
            Validate(payload.Checkpoint, token);
            if (payload.Schema != SchemaFor(payload.Checkpoint))
                throw Invalid("Checkpoint version differs from the CPU opcode profile.");
            byte[] canonical = Encode(payload.Checkpoint, token);
            if (!Equal(frozen, canonical, token) || !Equal(bytes.Span, frozen, token))
                throw Invalid("CPU window checkpoint is noncanonical or changed during decoding.");
            return Freeze(payload.Checkpoint, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or
            InvalidOperationException or NullReferenceException or OverflowException)
        { throw Invalid("Invalid CPU window checkpoint.", ex); }
    }

    private static CpuWindowCheckpoint Freeze(CpuWindowCheckpoint checkpoint, CancellationToken token)
    {
        CpuWindowRetainedVariant FreezeVariant(CpuWindowRetainedVariant variant)
        {
            var schedules = variant.Plan.Schedules.Select(schedule =>
            {
                token.ThrowIfCancellationRequested();
                return schedule is null ? null : schedule with { Calendar = schedule.Calendar.ToImmutableArray() };
            }).ToImmutableArray();
            return variant with { Plan = variant.Plan with { Schedules = schedules } };
        }
        return checkpoint with { Dedicated = FreezeVariant(checkpoint.Dedicated), Shared = FreezeVariant(checkpoint.Shared) };
    }
    private static void Validate(CpuWindowCheckpoint checkpoint, CancellationToken token)
    {
        if (checkpoint is null || checkpoint.Pins is not { } pins || pins.AttemptId == Guid.Empty ||
            !Digest(pins.RequestSha256) || !Digest(pins.SnapshotSha256) || !Digest(pins.BindingSha256) ||
            !Digest(pins.ExpectationSha256) || !Digest(pins.InitialImageSha256) ||
            !VariantPins(pins.Dedicated) || !VariantPins(pins.Shared) ||
            checkpoint.InitialImage is not { Length: 65536 } || !Bytes(checkpoint.StepSource, MaximumSource) ||
            checkpoint.Frames.IsDefault || checkpoint.Frames.Length is < 2 or > 64)
            throw Invalid("Invalid CPU window checkpoint contents.");
        foreach (var frame in checkpoint.Frames)
        {
            token.ThrowIfCancellationRequested();
            if (frame is null || !Bytes(frame.CanonicalBir, MaximumSource) ||
                frame.EffectMap is { } map && !Bytes(map, MaximumMap))
                throw Invalid("Invalid CPU window retained frame.");
        }
        ValidateVariant(checkpoint.Dedicated, checkpoint.Frames.Length, token);
        ValidateVariant(checkpoint.Shared, checkpoint.Frames.Length, token);
        var a = checkpoint.Dedicated.Plan;
        var b = checkpoint.Shared.Plan;
        bool mixed = a.CmaComplement is not null;
        if (a.CmaComplement != b.CmaComplement || a.Frames.Any(f => f.IsCma()) != mixed ||
            b.Frames.Any(f => f.IsCma()) != mixed)
            throw Invalid("CPU variants require the same opcode and complement profile.");
    }

    private static void ValidateVariant(CpuWindowRetainedVariant variant, int count, CancellationToken token)
    {
        if (variant is null || !Bytes(variant.Hwir, MaximumHardware) || !Bytes(variant.Rtl, MaximumHardware) ||
            variant.Plan is not { } plan || plan.Frames.IsDefault || plan.Frames.Length != count ||
            plan.Schedules.IsDefault || plan.Schedules.Length != count)
            throw Invalid("Invalid CPU window retained variant.");
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var frame = plan.Frames[i];
            if (frame is null || frame.Reads.IsDefault || frame.Reads.Length is < 1 or > 3 ||
                frame.Reads.Any(r => r is null) || (frame.Write is null) != (plan.Schedules[i] is null))
                throw Invalid("Invalid CPU window frame or schedule.");
            if (plan.Schedules[i] is not { } schedule) continue;
            var problem = schedule.Problem;
            if (problem is null || schedule.Certificate is null || schedule.Calendar is null ||
                problem.Operations.IsDefault || problem.Operations.Length != 7 ||
                problem.Dependences.IsDefault || problem.Dependences.Length > 32 ||
                problem.Resources.IsDefault || problem.Resources.Length is < 2 or > 32 ||
                problem.MemoryPorts.IsDefault || problem.MemoryPorts.Length != 1 ||
                schedule.Certificate.Assignments.IsDefault || schedule.Certificate.Assignments.Length != 7 ||
                schedule.Calendar.Count > 7 || problem.Operations.Any(x => x is null) ||
                problem.Dependences.Any(x => x is null) || problem.Resources.Any(x => x is null) ||
                problem.MemoryPorts.Any(x => x is null) || schedule.Certificate.Assignments.Any(x => x is null) ||
                schedule.Calendar.Any(x => x is null))
                throw Invalid("Invalid CPU window schedule shape.");
        }
    }

    private static bool Bytes(byte[]? bytes, int max) => bytes is { Length: > 0 } && bytes.Length <= max;
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static bool VariantPins(CpuWindowVariantPins? pins) => pins is not null &&
        pins.Invocation != Guid.Empty && Digest(pins.HwirSha256) && Digest(pins.RtlSha256);

    private static byte[] Snapshot(ReadOnlySpan<byte> source, CancellationToken token)
    {
        byte[] result = new byte[source.Length];
        for (int i = 0; i < source.Length; i += 65536)
        {
            token.ThrowIfCancellationRequested();
            int length = Math.Min(65536, source.Length - i);
            source.Slice(i, length).CopyTo(result.AsSpan(i, length));
        }
        token.ThrowIfCancellationRequested();
        return result;
    }

    private static bool Equal(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, CancellationToken token)
    {
        if (left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i += 65536)
        {
            token.ThrowIfCancellationRequested();
            int length = Math.Min(65536, left.Length - i);
            if (!left.Slice(i, length).SequenceEqual(right.Slice(i, length))) return false;
        }
        token.ThrowIfCancellationRequested();
        return true;
    }

    private static InvalidDataException Invalid(string reason, Exception? inner = null) => new(reason, inner);
}
