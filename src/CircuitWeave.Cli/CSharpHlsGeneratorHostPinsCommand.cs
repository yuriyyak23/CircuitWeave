using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.RoslynSandbox;
using CircuitWeave.RoslynSandbox.Linux;

namespace CircuitWeave.Cli;

/// <summary>Creates canonical content pins for a configured Linux generator host, without running it.</summary>
internal static class CSharpHlsGeneratorHostPinsCommand
{
    private static readonly string[] Options =
    [
        "--runtime-root", "--driver-root", "--bwrap", "--cpu-quota-micros", "--cpu-period-micros",
        "--memory-bytes", "--processes", "--wall-ms", "--max-generated-sources",
        "--max-generated-bytes", "--max-output-bytes", "--output"
    ];

    public static int Run(string[] args)
    {
        if (!OperatingSystem.IsLinux())
            return Refuse("CWHLS3006", "generator-host-pins requires the qualified Linux host.");
        if (args.Length != 2 + Options.Length * 2)
        {
            Console.Error.WriteLine("Usage: csharp-hls generator-host-pins --runtime-root <sdk-root> --driver-root <core-root> --bwrap <absolute-file> --cpu-quota-micros <n> --cpu-period-micros <n> --memory-bytes <n> --processes <n> --wall-ms <n> --max-generated-sources <n> --max-generated-bytes <n> --max-output-bytes <n> --output <new-host-pins.json>");
            return 2;
        }

        try
        {
            Dictionary<string, string> values = new(StringComparer.Ordinal);
            for (int index = 2; index < args.Length; index += 2)
                if (!Options.Contains(args[index], StringComparer.Ordinal) || !values.TryAdd(args[index], args[index + 1]))
                    throw new InvalidDataException("Unknown or duplicate generator-host-pins option.");
            string Absolute(string option)
            {
                string value = values[option];
                if (!Path.IsPathFullyQualified(value) || !string.Equals(Path.GetFullPath(value), value,
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException(option + " must be a canonical absolute path.");
                return value;
            }
            long Number(string option, long minimum, long maximum)
            {
                if (!long.TryParse(values[option], System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out long value) || value < minimum || value > maximum)
                    throw new InvalidDataException(option + " is outside its supported range.");
                return value;
            }

            RoslynSandboxLimits limits = new(
                Number("--cpu-quota-micros", 1_000, 8_000_000),
                Number("--cpu-period-micros", 1_000, 1_000_000),
                Number("--memory-bytes", 16L * 1024 * 1024, 8L * 1024 * 1024 * 1024),
                checked((int)Number("--processes", 1, 4096)),
                checked((int)Number("--wall-ms", 1, 1_800_000)),
                checked((int)Number("--max-generated-sources", 1, 4096)),
                Number("--max-generated-bytes", 1, 256L * 1024 * 1024),
                Number("--max-output-bytes", 1, 16L * 1024 * 1024));
            LinuxRoslynSandboxHostOptions host = new(Absolute("--runtime-root"), Absolute("--driver-root"),
                "CircuitWeave.RoslynSandbox.Linux.dll", Absolute("--bwrap"), "/sys/fs/cgroup",
                Path.GetTempPath(), new("roslyn", new string('0', 64)),
                new("runtime", new string('0', 64)), new("driver", new string('0', 64)));
            (string roslyn, string runtime, string driver) = LinuxRoslynGeneratorSandboxHost.ComputeConfiguredPins(host);
            CSharpHlsGeneratorSandboxHostPinsV1 pins = new(
                CSharpHlsProjectGeneratorSandboxRequestFactoryV1.HostPinsSchema,
                new("roslyn", roslyn), new("runtime", runtime), new("driver", driver), limits);
            byte[] bytes = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.SerializeHostPinsCanonical(pins);
            if (bytes.Length > 64 * 1024) throw new InvalidDataException("Canonical host pins exceed the 64 KiB bound.");
            string outputPath = Absolute("--output");
            string? outputDirectory = Path.GetDirectoryName(outputPath);
            if (outputDirectory is null || !Directory.Exists(outputDirectory) || File.Exists(outputPath) || Directory.Exists(outputPath))
                throw new InvalidDataException("Host-pins output must be a new file in an existing directory.");
            using (FileStream output = new(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       4096, FileOptions.WriteThrough))
            {
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "GeneratorHostPinsCreated",
                code = "CWHLS3007",
                hostPins = outputPath,
                hostPinsSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                roslynSha256 = roslyn,
                runtimeSha256 = runtime,
                driverSha256 = driver,
                execution = "NotRun"
            }));
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or NotSupportedException or OverflowException)
        {
            return Refuse("CWHLS3008", error.Message);
        }
    }

    private static int Refuse(string code, string message)
    {
        Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code, message }));
        return 2;
    }
}
