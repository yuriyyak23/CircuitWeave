using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Reflection;

if (args.Contains("--child-environment", StringComparer.Ordinal))
{
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        enableBridge = Environment.GetEnvironmentVariable("EnableBridgeHwirCompat"),
        bridgeProject = Environment.GetEnvironmentVariable("BridgeHwirProject"),
        bridgeRevision = Environment.GetEnvironmentVariable("BridgeHwirRevision")
    }));
    return;
}
if (args.Contains("--child-sleep", StringComparer.Ordinal))
{
    await Task.Delay(TimeSpan.FromSeconds(15));
    return;
}

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL " + name);
    checks++;
    Console.WriteLine("PASS " + name);
}

bool Refuses(Action action)
{
    try { action(); return false; }
    catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
    { return true; }
}

string tempRoot = Path.Combine(Path.GetTempPath(), "cw-r0-receipt-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempRoot);
try
{
    string workflowsRoot = Path.Combine(tempRoot, "workflow-root");
    Directory.CreateDirectory(Path.Combine(workflowsRoot, ".github", "workflows"));
    string validWorkflow = "# jobs: decoy comment must not become the job-map header\non:\n  push:\n    branches: [master]\n  pull_request:\n    paths:\n      - src/**\njobs: # real top-level job map\n  probe:\n    runs-on: windows-latest\n    steps:\n      - run: dotnet --version\n";
    foreach (string name in new[] { "net11-scaffold.yml", "cw-int-01-baseline.yml" })
        File.WriteAllText(Path.Combine(workflowsRoot, ".github", "workflows", name), validWorkflow, new UTF8Encoding(false));
    object workflowAudit = CircuitWeave.R0Receipt.R0ReceiptPolicy.AuditWorkflows(workflowsRoot);
    string workflowJson = JsonSerializer.Serialize(workflowAudit);
    Check(workflowJson.Contains("net11-scaffold.yml", StringComparison.Ordinal) &&
        workflowJson.Contains("cw-int-01-baseline.yml", StringComparison.Ordinal),
        "workflow audit reports both mandatory workflow files and ignores decoy jobs comment");
    string scaffoldWorkflow = Path.Combine(workflowsRoot, ".github", "workflows", "net11-scaffold.yml");
    File.WriteAllText(scaffoldWorkflow, validWorkflow.Replace("jobs: # real top-level job map\n  probe:\n    runs-on: windows-latest\n    steps:\n      - run: dotnet --version\n", "jobs:\n", StringComparison.Ordinal), new UTF8Encoding(false));
    Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.AuditWorkflows(workflowsRoot)),
        "workflow audit rejects empty top-level jobs map");
    File.WriteAllText(scaffoldWorkflow, validWorkflow.Replace("jobs: # real top-level job map\n  probe:\n    runs-on: windows-latest\n    steps:\n      - run: dotnet --version\n", "", StringComparison.Ordinal), new UTF8Encoding(false));
    Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.AuditWorkflows(workflowsRoot)),
        "workflow audit rejects missing jobs despite decoy comment");
    File.WriteAllText(scaffoldWorkflow, validWorkflow, new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(workflowsRoot, ".github", "workflows", "net11-scaffold.yml"),
        validWorkflow.Replace("[master]", "[main]", StringComparison.Ordinal), new UTF8Encoding(false));
    Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.AuditWorkflows(workflowsRoot)),
        "workflow audit rejects main-only push policy");

    using (JsonDocument goodStep = JsonDocument.Parse("""{"status":"Passed","stepsExecuted":1,"commands":[{"exitCode":0}],"nativeStatus":"NotRun"}"""))
        CircuitWeave.R0Receipt.R0ReceiptPolicy.ValidateStepRecord(goodStep.RootElement);
    Check(true, "step validator accepts executed all-zero command receipt");
    foreach (string bad in new[]
    {
        "{\"status\":\"Passed\",\"stepsExecuted\":0,\"commands\":[{\"exitCode\":0}]}",
        "{\"status\":\"Passed\",\"stepsExecuted\":1,\"commands\":[]}",
        "{\"status\":\"Passed\",\"stepsExecuted\":1,\"commands\":[{\"exitCode\":9}]}",
        "{\"status\":\"NotRun\",\"nativeStatus\":\"Passed\"}"
    })
    {
        using JsonDocument badStep = JsonDocument.Parse(bad);
        Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.ValidateStepRecord(badStep.RootElement)),
            "step validator rejects false-green record " + (checks + 1));
    }

    string core = Path.Combine(tempRoot, "core"), golden = Path.Combine(tempRoot, "golden");
    string output = Path.Combine(tempRoot, "reports");
    Directory.CreateDirectory(core);
    Directory.CreateDirectory(golden);
    Directory.CreateDirectory(output);
    File.WriteAllBytes(Path.Combine(golden, "Processor.cs"), "class Processor {}\r\n"u8.ToArray());
    File.WriteAllBytes(Path.Combine(golden, "model.bin"), [1, 2, 3, 4]);
    CircuitWeave.R0Receipt.R0ReceiptPolicy.EnsureWorkspace(core, golden, output);
    Check(true, "workspace guard accepts disjoint Core, Golden, and report roots");
    Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.EnsureWorkspace(core, golden, Path.Combine(core, "reports"))),
        "workspace guard rejects report output nested in Core");
    Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.EnsureWorkspace(core, golden, Path.Combine(golden, "reports"))),
        "workspace guard rejects report output nested in Golden");

    object snapshotBefore = CircuitWeave.R0Receipt.R0ReceiptPolicy.SourceSnapshot(golden);
    string snapshotTextBefore = JsonSerializer.Serialize(snapshotBefore);
    File.WriteAllBytes(Path.Combine(golden, "Processor.cs"), "class Processor { }\r\n"u8.ToArray());
    object snapshotAfter = CircuitWeave.R0Receipt.R0ReceiptPolicy.SourceSnapshot(golden);
    string snapshotTextAfter = JsonSerializer.Serialize(snapshotAfter);
    Check(snapshotTextBefore != snapshotTextAfter, "Golden source snapshot changes when exact C# bytes change");
    File.WriteAllBytes(Path.Combine(golden, "model.bin"), [4, 3, 2, 1]);
    object allFilesChanged = CircuitWeave.R0Receipt.R0ReceiptPolicy.SourceSnapshot(golden);
    Check(JsonSerializer.Serialize(allFilesChanged) != snapshotTextAfter,
        "Golden worktree snapshot also binds non-C# input bytes");

    string cli = Path.Combine(core, "src", "CircuitWeave.Cli");
    string bindings = Path.Combine(core, "src", "CircuitWeave.Bindings");
    Directory.CreateDirectory(cli);
    Directory.CreateDirectory(bindings);
    File.WriteAllText(Path.Combine(bindings, "CircuitWeave.Bindings.csproj"), "<Project />");
    byte[] refs = """{"Items":{"ProjectReference":[{"Identity":"../CircuitWeave.Bindings/CircuitWeave.Bindings.csproj"}]}}"""u8.ToArray();
    string[] refsResult = CircuitWeave.R0Receipt.R0ReceiptPolicy.CheckEvaluatedRefs(core, refs);
    Check(refsResult.Length == 0,
        "evaluated MSBuild inventory accepts existing in-Core project reference");
    foreach (byte[] malformed in new byte[][]
    {
        [], "not-json"u8.ToArray(), "{}"u8.ToArray(),
        """{"Items":{}}"""u8.ToArray(),
        """{"Items":{"ProjectReference":null}}"""u8.ToArray(),
        """{"Items":{"ProjectReference":[{"Identity":"$(BridgeHwirProject)"}]}}"""u8.ToArray()
    })
        Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.CheckEvaluatedRefs(core, malformed)),
            "evaluated MSBuild inventory rejects malformed reference input");
    string[] outsideRefs = CircuitWeave.R0Receipt.R0ReceiptPolicy.CheckEvaluatedRefs(core,
        """{"Items":{"ProjectReference":[{"Identity":"../../../outside.csproj"}]}}"""u8.ToArray());
    Check(outsideRefs.Length == 1 && outsideRefs[0] == "../../../outside.csproj",
        "evaluated MSBuild inventory reports outside-Core reference as invalid");

    string symlink = Path.Combine(golden, "Linked.cs");
    try
    {
        File.CreateSymbolicLink(symlink, Path.Combine(golden, "Processor.cs"));
        Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.SourceSnapshot(golden)),
            "Golden snapshot refuses symbolic-linked input");
        File.Delete(symlink);
        string linkedProject = Path.Combine(core, "src", "linked.csproj");
        File.CreateSymbolicLink(linkedProject, Path.Combine(bindings, "CircuitWeave.Bindings.csproj"));
        string[] symlinkRefs = CircuitWeave.R0Receipt.R0ReceiptPolicy.CheckEvaluatedRefs(core,
            """{"Items":{"ProjectReference":[{"Identity":"../linked.csproj"}]}}"""u8.ToArray());
        Check(symlinkRefs.SequenceEqual(["symlinked ProjectReference: ../linked.csproj"]),
            "evaluated MSBuild inventory reports symlinked reference component");
        File.Delete(linkedProject);
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
    {
        if (OperatingSystem.IsWindows())
        {
            string goldenJunction = Path.Combine(golden, "LinkedDirectory");
            if (CreateJunction(goldenJunction, bindings))
            {
                Check(Refuses(() => CircuitWeave.R0Receipt.R0ReceiptPolicy.SourceSnapshot(golden)),
                    "Golden snapshot refuses directory junction input");
                Directory.Delete(goldenJunction);
                string referenceJunction = Path.Combine(core, "src", "linked");
                if (CreateJunction(referenceJunction, bindings))
                {
                    string[] junctionRefs = CircuitWeave.R0Receipt.R0ReceiptPolicy.CheckEvaluatedRefs(core,
                        """{"Items":{"ProjectReference":[{"Identity":"../linked/CircuitWeave.Bindings.csproj"}]}}"""u8.ToArray());
                    Check(junctionRefs.SequenceEqual(["symlinked ProjectReference: ../linked/CircuitWeave.Bindings.csproj"]),
                        "evaluated MSBuild inventory reports junction reference component");
                    Directory.Delete(referenceJunction);
                }
                else Console.WriteLine("SKIP reference junction creation unavailable");
            }
            else Console.WriteLine("SKIP reparse-point checks unavailable: " + ex.GetType().Name);
        }
        else Console.WriteLine("SKIP symlink checks unavailable: " + ex.GetType().Name);
    }

    string executable = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";
    string[] command = OperatingSystem.IsWindows()
        ? [executable, "/d", "/c", "echo r0-negative & exit /b 13"]
        : [executable, "-c", "printf r0-negative; exit 13"];
    CircuitWeave.R0Receipt.R0ReceiptRunner.ProcessResult commandResult = await
        CircuitWeave.R0Receipt.R0ReceiptRunner.RunCommand(command, tempRoot, TimeSpan.FromSeconds(15),
            new Dictionary<string, string?>(StringComparer.Ordinal));
    int exitCode = commandResult.ExitCode;
    byte[] logBytes = commandResult.LogBytes;
    string combined = commandResult.Output;
    Check(exitCode == 13 && combined.Contains("r0-negative", StringComparison.Ordinal) &&
        Encoding.UTF8.GetString(logBytes).Contains("r0-negative", StringComparison.Ordinal),
        "command runner preserves nonzero exit and exact combined output bytes");
    Check(Convert.ToHexString(SHA256.HashData(logBytes)).Length == 64,
        "command output log bytes are SHA-256 hashable for the receipt");

    string testAssembly = Assembly.GetExecutingAssembly().Location;
    CircuitWeave.R0Receipt.R0ReceiptRunner.ProcessResult cleanEnvironment = await
        CircuitWeave.R0Receipt.R0ReceiptRunner.RunCommand(
            ["dotnet", testAssembly, "--child-environment"], tempRoot, TimeSpan.FromSeconds(15),
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["EnableBridgeHwirCompat"] = "true",
                ["BridgeHwirProject"] = Path.Combine(tempRoot, "untrusted.csproj"),
                ["BridgeHwirRevision"] = new string('f', 40)
            });
    using JsonDocument env = JsonDocument.Parse(cleanEnvironment.Output);
    Check(cleanEnvironment.ExitCode == 0 && env.RootElement.GetProperty("enableBridge").GetString() == "false" &&
        env.RootElement.GetProperty("bridgeProject").ValueKind == JsonValueKind.Null &&
        env.RootElement.GetProperty("bridgeRevision").ValueKind == JsonValueKind.Null,
        "dotnet child cannot inherit ambient Bridge compatibility opt-in or pins");

    string[] slowCommand = ["dotnet", testAssembly, "--child-sleep"];
    CircuitWeave.R0Receipt.R0ReceiptRunner.ProcessResult timeoutResult = await
        CircuitWeave.R0Receipt.R0ReceiptRunner.RunCommand(slowCommand, tempRoot, TimeSpan.FromSeconds(1));
    Check(timeoutResult.ExitCode == 124 && timeoutResult.Output.Contains("TIMEOUT (1s)", StringComparison.Ordinal),
        "command timeout kills child tree and reports the configured timeout duration");

    Console.WriteLine($"R0 RECEIPT TESTS PASS checks={checks}");
}

finally
{
    try { Directory.Delete(tempRoot, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}

static bool CreateJunction(string path, string target)
{
    try
    {
        var start = new ProcessStartInfo("cmd.exe")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(path);
        start.ArgumentList.Add(target);
        using Process process = Process.Start(start)!;
        _ = process.StandardOutput.ReadToEnd();
        _ = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(path);
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
    { return false; }
}
