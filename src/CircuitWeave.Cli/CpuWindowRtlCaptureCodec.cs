using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

internal static class CpuWindowRtlCaptureCodec
{
    internal const int MaximumBytes = 24 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 32
    };

    internal static byte[] Encode(CpuWindowRtlCapture capture, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture);
        token.ThrowIfCancellationRequested();
        try
        {
            using var output = new BoundedMemoryStream(MaximumBytes, token);
            JsonSerializer.Serialize(output, capture, Options);
            token.ThrowIfCancellationRequested();
            return output.ToArray();
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or
            ArgumentException or IOException)
        {
            throw new InvalidDataException("The CPU RTL capture could not be encoded within its strict byte bound.", exception);
        }
    }

    internal static CpuWindowRtlCapture Decode(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (bytes.IsEmpty || bytes.Length > MaximumBytes)
            throw new InvalidDataException("The CPU RTL capture is empty or exceeds its byte bound.");
        try
        {
            CpuWindowRtlCapture capture = JsonSerializer.Deserialize<CpuWindowRtlCapture>(bytes, Options) ??
                throw new InvalidDataException("Expected one CPU RTL capture object.");
            token.ThrowIfCancellationRequested();
            return capture;
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidDataException) { throw; }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or
            ArgumentException or OverflowException)
        {
            throw new InvalidDataException("The CPU RTL capture is not valid strict PascalCase JSON.", exception);
        }
    }

    private sealed class BoundedMemoryStream(int maximumBytes, CancellationToken token) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            EnsureCapacityFor(count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            EnsureCapacityFor(buffer.Length);
            base.Write(buffer);
        }

        public override void WriteByte(byte value)
        {
            EnsureCapacityFor(1);
            base.WriteByte(value);
        }

        private void EnsureCapacityFor(int count)
        {
            token.ThrowIfCancellationRequested();
            if (count < 0 || count > maximumBytes - Length)
                throw new InvalidDataException("The encoded CPU RTL capture exceeds its byte bound.");
        }
    }
}
