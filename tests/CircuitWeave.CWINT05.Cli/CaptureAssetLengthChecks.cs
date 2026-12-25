using System.Reflection;
using CircuitWeave.Cli;

internal static class CaptureAssetLengthChecks
{
    public static void Run()
    {
        var read = typeof(CSharpHlsProjectCaptureV1).GetMethod("ReadExactAsset",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        byte[] Read(byte[] data, long length)
        {
            using var stream = new MemoryStream(data, writable: false);
            return (byte[])read.Invoke(null, [stream, length])!;
        }

        byte[] bytes = [1, 2, 3];
        if (!Read(bytes, bytes.Length).SequenceEqual(bytes) || Read([], 0).Length != 0)
            throw new InvalidOperationException("Exact capture asset changed bytes.");
        try
        {
            Read(bytes, 2);
            throw new InvalidOperationException("Capture accepted bytes beyond the declared length.");
        }
        catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { }
        try
        {
            Read(bytes, 4);
            throw new InvalidOperationException("Capture accepted a truncated asset.");
        }
        catch (TargetInvocationException e) when (e.InnerException is EndOfStreamException) { }
    }
}
