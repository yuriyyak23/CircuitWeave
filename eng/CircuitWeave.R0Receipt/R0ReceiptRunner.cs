using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.R0Receipt;

public static class R0ReceiptRunner
{
    private const string Schema = "circuitweave.ci.r0-receipt/v1";
    private const string Smoke = "tests/CircuitWeave.Architecture.Smoke/CircuitWeave.Architecture.Smoke.csproj";
    private static readonly string[] Native = ["CIRCT", "Verilator/cocotb", "Yosys/SBY", "FPGA target", "ASIC physical signoff"];

    public sealed record ProcessResult(int ExitCode, string Output, byte[] LogBytes);

    public static async Task<ProcessResult> RunCommand(IReadOnlyList<string> argv, string cwd,
        TimeSpan timeout, IReadOnlyDictionary<string, string?>? environment = null,
        CancellationToken cancellationToken = default)
    {
        if (argv.Count == 0 || timeout <= TimeSpan.Zero) throw new ArgumentException("command and positive timeout required");
        var start = new ProcessStartInfo(argv[0]) { WorkingDirectory = cwd, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string arg in argv.Skip(1)) start.ArgumentList.Add(arg);
        if (environment is not null)
            foreach ((string name, string? value) in environment)
                if (value is null) start.Environment.Remove(name); else start.Environment[name] = value;
        if (argv[0].Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.Environment["EnableBridgeHwirCompat"] = "false";
            start.Environment.Remove("BridgeHwirProject");
            start.Environment.Remove("BridgeHwirRevision");
        }

        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start()) return FromBytes(127, Encoding.UTF8.GetBytes("process did not start"));
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode is 2 or 3)
        { return FromBytes(127, Encoding.UTF8.GetBytes(ex.Message)); }
        using var stdout = new MemoryStream();
        using var stderr = new MemoryStream();
        Task outTask = process.StandardOutput.BaseStream.CopyToAsync(stdout, cancellationToken);
        Task errTask = process.StandardError.BaseStream.CopyToAsync(stderr, cancellationToken);
        Task exitTask = process.WaitForExitAsync(cancellationToken);
        Task timer = Task.Delay(timeout, cancellationToken);
        if (await Task.WhenAny(exitTask, timer).ConfigureAwait(false) != exitTask)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            try { await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); } catch { }
            try { await Task.WhenAll(outTask, errTask).ConfigureAwait(false); } catch (OperationCanceledException) { }
            byte[] timed = Join(stdout.ToArray(), stderr.ToArray(), Encoding.UTF8.GetBytes($"\nTIMEOUT ({timeout.TotalSeconds:0}s)"));
            return FromBytes(124, timed);
        }
        await Task.WhenAll(exitTask, outTask, errTask).ConfigureAwait(false);
        return FromBytes(process.ExitCode, Join(stdout.ToArray(), stderr.ToArray()));
    }

    public static async Task<int> RunAsync(string root, string output, string? golden,
        CancellationToken cancellationToken = default)
    {
        root = Path.GetFullPath(root); output = Path.GetFullPath(output);
        golden = golden is null ? null : Path.GetFullPath(golden);
        R0ReceiptPolicy.EnsureWorkspace(root, golden, output);
        Directory.CreateDirectory(output);
        object before = R0ReceiptPolicy.SourceSnapshot(golden);
        string globalPath = Path.Combine(root, "global.json");
        using JsonDocument global = JsonDocument.Parse(await File.ReadAllBytesAsync(globalPath, cancellationToken));
        string sdkPin = global.RootElement.GetProperty("sdk").GetProperty("version").GetString() ??
            throw new InvalidDataException("global.json sdk.version missing");
        ProcessResult commit = await RunCommand(["git", "rev-parse", "--verify", "HEAD"], root,
            TimeSpan.FromSeconds(600), cancellationToken: cancellationToken);
        string? commitSha = commit.ExitCode == 0 ? commit.Output.Trim() : null;
        byte[] globalBytes = await File.ReadAllBytesAsync(globalPath, cancellationToken);
        byte[] packageBytes = ReadOptional(Path.Combine(root, "Directory.Packages.props"));
        byte[] cliBytes = ReadOptional(Path.Combine(root, "src", "CircuitWeave.Cli", "CircuitWeave.Cli.csproj"));
        var commands = new List<object>();
        var report = new Dictionary<string, object?>
        {
            ["schema"] = Schema, ["scope"] = "CW-INT-01/R0 managed build only", ["root"] = root,
            ["commit"] = commitSha,
            ["toolchain"] = new Dictionary<string, object?>
            {
                ["sdkPin"] = sdkPin, ["globalJsonSha256"] = Hash(globalBytes), ["python"] = null,
                ["runner"] = ".NET/C#", ["bridgeCompatMode"] = "CoreOnly/EnableBridgeHwirCompat=false",
                ["packagesSha256"] = packageBytes.Length == 0 ? null : Hash(packageBytes),
                ["cliProjectSha256"] = cliBytes.Length == 0 ? null : Hash(cliBytes)
            },
            ["commands"] = commands,
            ["goldenSource"] = new Dictionary<string, object?> { ["before"] = before },
            ["matrix"] = new Dictionary<string, string> { ["mandatoryManaged"] = "NotRun", ["conditionalCli"] = "NotRun", ["conditionalNative"] = "NotRun", ["documentedNativeNoGo"] = "Blocked" },
            ["native"] = Native.ToDictionary(x => x, _ => (object)new { status = "NotRun", reason = "No approved native executable/signoff invoked by R0" }, StringComparer.Ordinal),
            ["trustLimit"] = "CI exit 0 is not RTL acceptance, independent verification, target observation or physical signoff"
        };
        string status = "NotRun";
        async Task<ProcessResult> Run(IReadOnlyList<string> argv, string group)
        {
            ProcessResult result = await RunCommand(argv, root, TimeSpan.FromSeconds(600), cancellationToken: cancellationToken);
            string logName = commands.Count.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + ".log";
            await File.WriteAllBytesAsync(Path.Combine(output, logName), result.LogBytes, cancellationToken);
            commands.Add(new { argv = argv.ToArray(), group, exitCode = result.ExitCode, log = logName,
                logSha256 = Hash(result.LogBytes), logBytes = result.LogBytes.Length });
            if (result.ExitCode != 0) status = "Failed";
            return result;
        }

        try
        {
            if (commitSha is null) { status = "Blocked"; report["blocker"] = "git HEAD unavailable"; }
            else
            {
                ProcessResult version = await Run(["dotnet", "--version"], "sdk");
                string observed = version.Output.Trim();
                ((Dictionary<string, object?>)report["toolchain"]!)["sdkObserved"] = observed;
                if (version.ExitCode == 127) { status = "NotRun"; report["blocker"] = "dotnet executable unavailable"; }
                else if (version.ExitCode != 0 || observed != sdkPin) { status = "Blocked"; report["blocker"] = $"SDK mismatch: expected {sdkPin}, observed {observed}"; }
                else
                {
                    ProcessResult info = await Run(["dotnet", "--info"], "sdk");
                    if (info.ExitCode != 0) throw new InvalidDataException("dotnet --info failed; no managed qualification");
                    string[][] checks =
                    [
                        ["dotnet", "restore", Smoke],
                        ["dotnet", "build", Smoke, "--no-restore", "-c", "Release"],
                        ["dotnet", "run", "--project", Smoke, "--no-build", "--no-restore", "-c", "Release"]
                    ];
                    status = "Passed";
                    foreach (string[] argv in checks) if ((await Run(argv, "mandatoryManaged")).ExitCode != 0) break;
                    ((Dictionary<string, string>)report["matrix"]!)["mandatoryManaged"] = status;
                    if (status == "Passed")
                    {
                        string[] evalArgv = ["dotnet", "msbuild", "src/CircuitWeave.Cli/CircuitWeave.Cli.csproj",
                            "-getItem:ProjectReference", "-verbosity:quiet", "-property:EnableBridgeHwirCompat=false"];
                        ProcessResult eval = await Run(evalArgv, "conditionalCliPreflight");
                        ((Dictionary<string, object?>)report["toolchain"]!)["projectReferenceEvaluationSha256"] = Hash(eval.LogBytes);
                        if (eval.ExitCode != 0)
                        {
                            ((Dictionary<string, string>)report["matrix"]!)["conditionalCli"] = "Failed";
                            report["cliBlocker"] = "MSBuild ProjectReference evaluation failed (see command log)";
                            status = "Failed";
                        }
                        else
                        {
                            string[] external;
                            try { external = R0ReceiptPolicy.CheckEvaluatedRefs(root, eval.LogBytes); }
                            catch (InvalidDataException ex)
                            {
                                ((Dictionary<string, string>)report["matrix"]!)["conditionalCli"] = "Blocked";
                                report["cliBlocker"] = "MSBuild ProjectReference inventory invalid: " + ex.Message;
                                status = "Blocked"; external = [];
                            }
                            if (status == "Passed" && external.Length != 0)
                            {
                                ((Dictionary<string, string>)report["matrix"]!)["conditionalCli"] = "Blocked";
                                report["cliBlocker"] = "Nonportable or unresolved evaluated ProjectReference(s): " + string.Join("; ", external);
                                status = "Blocked";
                            }
                            else if (status == "Passed")
                            {
                                string[][] conditional =
                                [
                                    ["dotnet", "restore", "CircuitWeave.slnx"],
                                    ["dotnet", "build", "CircuitWeave.slnx", "--no-restore", "-c", "Release"],
                                    ["dotnet", "restore", "tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj"],
                                    ["dotnet", "build", "tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj", "--no-restore", "-c", "Release"],
                                    ["dotnet", "run", "--project", "tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj", "--no-build", "--no-restore", "-c", "Release"]
                                ];
                                foreach (string[] argv in conditional) if ((await Run(argv, "conditionalCli")).ExitCode != 0) break;
                                ((Dictionary<string, string>)report["matrix"]!)["conditionalCli"] = status;
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or OperationCanceledException)
        {
            status = "Failed"; report["blocker"] = "R0 managed preflight/execution failure: " + ex.GetType().Name + ": " + ex.Message;
        }
        object after;
        try { after = R0ReceiptPolicy.SourceSnapshot(golden); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { after = new { status = "Failed", reason = ex.Message }; status = "Failed"; }
        var goldenReport = (Dictionary<string, object?>)report["goldenSource"]!;
        goldenReport["after"] = after;
        if (golden is not null)
        {
            if (!JsonSerializer.SerializeToUtf8Bytes(before).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(after)))
            { status = "Failed"; goldenReport["status"] = "Failed"; goldenReport["reason"] = "Golden C# source bytes changed during R0"; }
            else goldenReport["status"] = "Passed";
        }
        else goldenReport["status"] = "NotRun";
        report["result"] = status;
        report["downstream"] = "Blocked: independent RTL acceptance, native signoff and full Processor CPU";
        byte[] receipt = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllBytesAsync(Path.Combine(output, "receipt.v1.json"), receipt, cancellationToken);
        byte[] checksum = Encoding.UTF8.GetBytes(Hash(receipt) + "  receipt.v1.json\n");
        await File.WriteAllBytesAsync(Path.Combine(output, "receipt.v1.sha256"), checksum, cancellationToken);
        return status == "Passed" ? 0 : 20;
    }

    public static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "audit")
            {
                IReadOnlyList<R0ReceiptPolicy.WorkflowRow> rows = R0ReceiptPolicy.AuditWorkflows(Directory.GetCurrentDirectory());
                Console.WriteLine(JsonSerializer.Serialize(new { status = "Passed", workflowCount = rows.Count, workflows = rows }, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
                return 0;
            }
            if (args.Length > 0 && args[0] == "check-step")
            {
                ValidateOptions(args, ["--step-json"]);
                string path = Required(args, "--step-json");
                using JsonDocument doc = JsonDocument.Parse(await File.ReadAllBytesAsync(path));
                R0ReceiptPolicy.ValidateStepRecord(doc.RootElement);
                Console.WriteLine("CI step evidence validated (not native proof)"); return 0;
            }
            if (args.Length == 0 || args[0] != "run") throw new ArgumentException("Expected action: audit, check-step or run.");
            ValidateOptions(args, ["--root", "--out", "--golden-root"]);
            string root = Path.GetFullPath(Optional(args, "--root") ?? Directory.GetCurrentDirectory());
            string? output = Optional(args, "--out");
            if (output is null) throw new ArgumentException("--out required for run");
            return await RunAsync(root, Path.GetFullPath(output), Optional(args, "--golden-root"));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            Console.Error.WriteLine("CW-INT-01 FAIL CLOSED: " + ex.Message); return 21;
        }
    }

    private static string? Optional(string[] args, string name)
    {
        int i = Array.IndexOf(args, name); return i < 0 ? null : i + 1 < args.Length ? args[i + 1] : throw new ArgumentException("missing value for " + name);
    }
    private static string Required(string[] args, string name) => Optional(args, name) ?? throw new ArgumentException(name + " required");
    private static void ValidateOptions(string[] args, string[] allowed)
    {
        if ((args.Length - 1) % 2 != 0) throw new ArgumentException("Options must be flag/value pairs.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 1; i < args.Length; i += 2)
            if (!allowed.Contains(args[i], StringComparer.Ordinal) || !seen.Add(args[i]) || string.IsNullOrWhiteSpace(args[i + 1]))
                throw new ArgumentException("Unknown, duplicate, or empty option " + args[i]);
    }
    private static byte[] ReadOptional(string path) => File.Exists(path) ? File.ReadAllBytes(path) : [];
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static ProcessResult FromBytes(int exit, byte[] bytes) => new(exit, Encoding.UTF8.GetString(bytes), bytes);
    private static byte[] Join(params byte[][] pieces)
    {
        using var stream = new MemoryStream(); foreach (byte[] piece in pieces) stream.Write(piece); return stream.ToArray();
    }
}
