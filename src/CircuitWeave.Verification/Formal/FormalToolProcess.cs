using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Verification.Formal;

/// <summary>A solver executable registered by an external, trusted authority; never self-pinned.</summary>
public sealed record FormalToolPin(string Id, string Executable, string Sha256, string ExactVersion);

public interface IFormalToolRegistry
{
    FormalToolPin Resolve(string id);
}

public sealed class FixedFormalToolRegistry(FormalToolPin yosys) : IFormalToolRegistry
{
    public FormalToolPin Resolve(string id) => id == "yosys" && yosys.Id == id
        ? yosys : throw new FormalRefusal("HWF0707", "Pinned Yosys SAT solver is not registered.");
}

public sealed class FormalRefusal(string code, string reason) : Exception($"{code}: {reason}")
{
    public string Code { get; } = code;
}

internal sealed record FormalProcessResult(int ExitCode, string Output, string Error);

/// <summary>Bounded real process invocation; no shell, no caller-provided arguments or environment.</summary>
internal static class FormalProcess
{
    private const int MaxCapture = 512 * 1024;

    public static async Task<FormalProcessResult> RunAsync(FormalToolPin pin,
        string workDirectory, string argument, TimeSpan timeout, CancellationToken cancellation)
    {
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(2))
            throw new FormalRefusal("HWF0709", "Tool timeout must be in (0,120] seconds.");

        CheckPin(pin);
        using Process proc = new Process();
        proc.StartInfo = new ProcessStartInfo
        {
            FileName = pin.Executable,
            WorkingDirectory = workDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (argument == "-V") proc.StartInfo.ArgumentList.Add("-V");
        else
        {
            proc.StartInfo.ArgumentList.Add("-s");
            proc.StartInfo.ArgumentList.Add(argument);
        }
        proc.StartInfo.Environment.Clear();
        proc.StartInfo.Environment["PATH"] = "/usr/bin:/bin";
        proc.StartInfo.Environment["LC_ALL"] = "C";
        proc.StartInfo.Environment["HOME"] = workDirectory;
        proc.StartInfo.Environment["TMPDIR"] = workDirectory;

        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        linked.CancelAfter(timeout);
        bool started = false;
        try
        {
            if (!proc.Start())
                throw new FormalRefusal("HWF0707", "Solver process did not start.");
            started = true;

            async Task<string> Capture(StreamReader reader)
            {
                char[] buffer = new char[4096];
                StringBuilder output = new StringBuilder();
                while (true)
                {
                    int n = await reader.ReadAsync(buffer.AsMemory(), linked.Token);
                    if (n == 0) break;
                    if (output.Length + n > MaxCapture)
                        throw new FormalRefusal("HWF0709", "Solver output capture limit exceeded.");
                    output.Append(buffer, 0, n);
                }
                return output.ToString();
            }

            Task<string> standardOutput = Capture(proc.StandardOutput);
            Task<string> standardError = Capture(proc.StandardError);
            await Task.WhenAll(standardOutput, standardError, proc.WaitForExitAsync(linked.Token));
            CheckPin(pin);
            return new FormalProcessResult(proc.ExitCode, standardOutput.Result, standardError.Result);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new FormalRefusal("HWF0709", "Solver exceeded the pinned timeout.");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new FormalRefusal("HWF0707", "Unable to launch solver: " + e.Message);
        }
        finally
        {
            if (started && !proc.HasExited)
            {
                try { proc.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            }
        }
    }

    internal static void CheckPin(FormalToolPin pin)
    {
        if (pin is null || pin.Id != "yosys" ||
            string.IsNullOrWhiteSpace(pin.ExactVersion) ||
            string.IsNullOrWhiteSpace(pin.Executable) ||
            !Path.IsPathFullyQualified(pin.Executable) ||
            pin.Sha256 is not { Length: 64 } ||
            pin.Sha256.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new FormalRefusal("HWF0707", "Tool pin is incomplete or malformed.");
        if (!File.Exists(pin.Executable) || new FileInfo(pin.Executable).LinkTarget is not null ||
            new FileInfo(pin.Executable).Length > 128 * 1024 * 1024)
            throw new FormalRefusal("HWF0707", "Pinned solver is missing or is a symlink.");
        string actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pin.Executable)))
            .ToLowerInvariant();
        if (!string.Equals(actual, pin.Sha256, StringComparison.Ordinal))
            throw new FormalRefusal("HWF0708", "Solver executable SHA-256 differs from the external pin.");
    }
}
