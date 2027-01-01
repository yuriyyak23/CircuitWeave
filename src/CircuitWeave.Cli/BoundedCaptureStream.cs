namespace CircuitWeave.Cli;

internal sealed class BoundedCaptureStream(int maximumBytes, CancellationToken token) : MemoryStream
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
            throw new InvalidDataException("Encoded capture exceeds its byte bound.");
    }
}
