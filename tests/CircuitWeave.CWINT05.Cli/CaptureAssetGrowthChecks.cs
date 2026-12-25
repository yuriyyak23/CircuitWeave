using System.Reflection;
using CircuitWeave.Cli;

internal static class CaptureAssetGrowthChecks
{
    public static void Run()
    {
        var read = typeof(CSharpHlsProjectCaptureV1).GetMethod("ReadExactAsset",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        using var valid = new MemoryStream([1, 2, 3]);
        var bytes = (byte[])read.Invoke(null, [valid, 3L])!;
        if (!bytes.SequenceEqual(new byte[] { 1, 2, 3 }))
            throw new InvalidOperationException("Capture changed exact input.");
        using var grown = new MemoryStream([1, 2, 3, 4]);
        try
        {
            read.Invoke(null, [grown, 3L]);
            throw new InvalidOperationException("Capture accepted growth beyond the declared length.");
        }
        catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { }
        using var truncated = new MemoryStream([1, 2]);
        try
        {
            read.Invoke(null, [truncated, 3L]);
            throw new InvalidOperationException("Capture accepted truncated input.");
        }
        catch (TargetInvocationException e) when (e.InnerException is EndOfStreamException) { }
    }
}
