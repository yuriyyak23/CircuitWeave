using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using CircuitWeave.Cli;

internal static class DeliveryPipeChecks
{
    public static void Child()
    {
        var method = typeof(CSharpHlsProduceCommand).GetMethod("ConsumeDeliveryKey",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        try
        {
            byte[] key = (byte[])method.Invoke(null, null)!;
            Console.Write(Convert.ToHexStringLower(SHA256.HashData(key)));
            CryptographicOperations.ZeroMemory(key);
        }
        catch (TargetInvocationException error) when (error.InnerException is EndOfStreamException or InvalidDataException)
        {
            Environment.ExitCode = 2;
        }
    }

    public static void Run()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        try
        {
            foreach (int length in new[] { 0, 31, 32, 33 })
            {
                var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
                start.ArgumentList.Add(typeof(DeliveryPipeChecks).Assembly.Location);
                start.ArgumentList.Add("--delivery-key-child");
                using var process = Process.Start(start)!;
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                process.StandardInput.BaseStream.Write(length <= 32 ? key.AsSpan(0, length) : [.. key, (byte)0]);
                process.StandardInput.Close();
                process.WaitForExit();
                string output = stdout.GetAwaiter().GetResult(), error = stderr.GetAwaiter().GetResult();
                string expected = length == 32 ? Convert.ToHexStringLower(SHA256.HashData(key)) : "";
                if (process.ExitCode != (length == 32 ? 0 : 2) || output != expected || error.Length != 0)
                    throw new InvalidOperationException("Delivery pipe framing failed at length " + length);
            }
        }
        finally { CryptographicOperations.ZeroMemory(key); }
        var probe = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        probe.ArgumentList.Add(typeof(DeliveryPipeChecks).Assembly.Location);
        probe.ArgumentList.Add("--capability-child");
        using var child = Process.Start(probe)!;
        var probeOut = child.StandardOutput.ReadToEndAsync();
        var probeError = child.StandardError.ReadToEndAsync();
        child.StandardInput.Close();
        child.WaitForExit();
        string advertised = probeOut.GetAwaiter().GetResult(), diagnostic = probeError.GetAwaiter().GetResult();
        bool supported = OperatingSystem.IsLinux();
        if (child.ExitCode != (supported ? 0 : 2) ||
            advertised != (supported ? "CW-COMMITTED/1 pipe-v1 32 private-file/v2 524288\n" : "") || diagnostic.Length != 0)
            throw new InvalidOperationException("Capability discovery returned an unexpected response.");
        Console.WriteLine("Synthetic delivery pipe lengths 0/31/32/33 and EOF PASS");
    }
}
