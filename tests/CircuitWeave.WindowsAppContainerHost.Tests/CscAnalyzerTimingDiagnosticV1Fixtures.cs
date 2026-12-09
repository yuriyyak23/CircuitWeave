using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscAnalyzerTimingDiagnosticV1Fixtures
{
    public static int Run(string runManifestPath, string expectedManifestSha256)
    {
        string manifestPath = Path.GetFullPath(runManifestPath);
        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        Require(Sha(manifestBytes) == expectedManifestSha256.ToLowerInvariant(), "external manifest pin mismatch");
        string expectedRunId;
        string expectedTaskId;
        string expectedTotalTime;
        int expectedRowCount;
        using (JsonDocument manifest = JsonDocument.Parse(manifestBytes))
        {
            JsonElement rootElement = manifest.RootElement;
            string manifestSchema = rootElement.GetProperty("schema").GetString() ?? string.Empty;
            expectedRunId = rootElement.GetProperty("runId").GetString() ?? string.Empty;
            if (manifestSchema == "circuitweave.8080-captured-run/v6" &&
                expectedRunId == "20261209T023054043Z-67ec44d672404f529b1bc6d17a716125")
            {
                expectedTaskId = "75";
                expectedTotalTime = "0,321";
                expectedRowCount = 17;
            }
            else if (manifestSchema == "circuitweave.8080-captured-run/v7" &&
                expectedRunId == "20261209T145501122Z-e50224d424e1444cab696eac84738658")
            {
                expectedTaskId = "79";
                expectedTotalTime = "0,361";
                expectedRowCount = 17;
            }
            else if (manifestSchema == "circuitweave.8080-captured-run/v7" &&
                expectedRunId == "20261209T163336031Z-a4311cf255964b2daf7ecf5508ccbc13")
            {
                expectedTaskId = "79";
                expectedTotalTime = "0,303";
                expectedRowCount = 17;
            }
            else
            {
                throw new InvalidOperationException("Fixture accepts only the pinned current v6 and v7 timing runs.");
            }
        }
        string root = Path.Combine(Path.GetTempPath(), "cw-analyzer-timing-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string positiveOutput = Path.Combine(root, "positive.json");
            int positiveExit = Invoke(manifestPath, expectedManifestSha256, positiveOutput);
            Require(positiveExit == 0 && File.Exists(positiveOutput), "real pinned generator timing block refused");
            using (JsonDocument report = JsonDocument.Parse(File.ReadAllBytes(positiveOutput)))
            {
                JsonElement value = report.RootElement;
                Require(value.GetProperty("schema").GetString() == "circuitweave.csharp-hls-analyzer-timing-diagnostic/v1", "schema mismatch");
                Require(value.GetProperty("qualification").GetString() == "CompilerReportedOnly" &&
                    value.GetProperty("admission").GetString() == "NotAdmitted", "report status was promoted");
                Require(value.GetProperty("runId").GetString() == expectedRunId, "wrong exact run");
                Require(value.GetProperty("runManifestSha256").GetString() == expectedManifestSha256.ToLowerInvariant(),
                    "report is not bound to the external manifest pin");
                Require(value.GetProperty("cscTaskId").GetString() == expectedTaskId &&
                    value.GetProperty("totalGeneratorTimeRaw").GetString() == expectedTotalTime,
                    "compiler timing summary mismatch");
                JsonElement rows = value.GetProperty("rows");
                Require(rows.GetArrayLength() == expectedRowCount, "unexpected timing row count");
                Require(rows.EnumerateArray().Any(row => row.GetProperty("Name").GetString() ==
                    "System.Text.Json.SourceGeneration.JsonSourceGenerator"), "JSON generator row missing");
                Require(value.GetProperty("generatorCallbacks").GetString() == "NotEstablished" &&
                    value.GetProperty("acceptedZeroOutput").GetString() == "NotEstablished", "diagnostic rows were treated as callback/output evidence");
            }

            string wrongPinOutput = Path.Combine(root, "wrong-pin.json");
            string wrongPin = (expectedManifestSha256[0] == '0' ? "1" : "0") + expectedManifestSha256[1..];
            int wrongPinExit = Invoke(manifestPath, wrongPin, wrongPinOutput);
            Require(wrongPinExit == 2 && !File.Exists(wrongPinOutput), "wrong external manifest pin was not refused without output");

            string unsupportedManifest = MakeUnsupportedSchemaCopy(manifestPath, Path.Combine(root, "unsupported-run"));
            string unsupportedSha = Sha(File.ReadAllBytes(unsupportedManifest));
            string unsupportedOutput = Path.Combine(root, "unsupported.json");
            int unsupportedExit = Invoke(unsupportedManifest, unsupportedSha, unsupportedOutput);
            Require(unsupportedExit == 2 && !File.Exists(unsupportedOutput), "unknown manifest schema was not refused without output");

            string mutatedManifest = MakeTaskMismatchCopy(manifestPath, Path.Combine(root, "mutated-run"));
            string mutatedSha = Sha(File.ReadAllBytes(mutatedManifest));
            string refusalOutput = Path.Combine(root, "refusal.json");
            TextWriter originalError = Console.Error;
            using StringWriter capturedError = new();
            int refusalExit;
            try
            {
                Console.SetError(capturedError);
                refusalExit = Invoke(mutatedManifest, mutatedSha, refusalOutput);
            }
            finally
            {
                Console.SetError(originalError);
            }
            Require(refusalExit == 2 && !File.Exists(refusalOutput), "row task-ID mutation was not refused without output");
            Require(capturedError.ToString().Contains("Generator timing row task ID differs", StringComparison.Ordinal),
                "malformed row did not reach the intended same-task refusal");
            Console.WriteLine($"PASS analyzer timing v1: exact pinned {expectedRunId} report ({expectedRowCount} rows, TaskId {expectedTaskId}), wrong manifest pin, unknown schema and mutated row TaskId refused; CompilerReportedOnly/NotAdmitted.");
            return 0;
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static int Invoke(string manifestPath, string sha256, string outputPath) =>
        CSharpHlsAnalyzerTimingDiagnosticV1.Run([
            "csharp-hls", "analyzer-timing-diagnostic-v1",
            "--run-manifest", manifestPath,
            "--run-manifest-sha256", sha256,
            "--output", outputPath
        ]);

    private static string MakeTaskMismatchCopy(string manifestPath, string targetRoot)
    {
        JsonObject manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!.AsObject();
        Directory.CreateDirectory(targetRoot);
        CopyArtifact(manifest, "buildLog", Path.GetDirectoryName(manifestPath)!, targetRoot);
        CopyArtifact(manifest, "cscLaunchResponse", Path.GetDirectoryName(manifestPath)!, targetRoot);
        CopyArtifact(manifest, "cscInputs", Path.GetDirectoryName(manifestPath)!, targetRoot);
        CopyArtifact(manifest, "cscLaunchObservation", Path.GetDirectoryName(manifestPath)!, targetRoot);
        CopyArtifact(manifest, "buildReceipt", Path.GetDirectoryName(manifestPath)!, targetRoot);

        JsonObject logPin = manifest["buildLog"]!.AsObject();
        string logPath = Under(targetRoot, logPin["path"]!.GetValue<string>());
        string log = File.ReadAllText(logPath, Encoding.UTF8);
        const string rowName = "System.Text.Json.SourceGeneration.JsonSourceGenerator";
        int rowStart = log.IndexOf(rowName, StringComparison.Ordinal);
        Require(rowStart >= 0, "could not locate generator row to mutate");
        int rowEnd = log.IndexOf('\n', rowStart);
        if (rowEnd < 0) rowEnd = log.Length;
        int taskMarker = log.IndexOf("TaskId:", rowStart, rowEnd - rowStart, StringComparison.Ordinal);
        Require(taskMarker >= 0, "generator row did not have a task ID");
        int taskValueStart = taskMarker + "TaskId:".Length;
        int taskValueEnd = taskValueStart;
        while (taskValueEnd < rowEnd && char.IsAsciiDigit(log[taskValueEnd])) taskValueEnd++;
        Require(taskValueEnd > taskValueStart, "generator row task ID is empty");
        int taskId = int.Parse(log[taskValueStart..taskValueEnd], System.Globalization.CultureInfo.InvariantCulture);
        string changedTaskId = checked(taskId + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        log = log[..taskValueStart] + changedTaskId + log[taskValueEnd..];
        WritePinnedArtifact(manifest, "buildLog", Encoding.UTF8.GetBytes(log), targetRoot);

        JsonObject inputsPin = manifest["cscInputs"]!.AsObject();
        string inputsPath = Under(targetRoot, inputsPin["path"]!.GetValue<string>());
        JsonObject cscInputs = JsonNode.Parse(File.ReadAllBytes(inputsPath))!.AsObject();
        cscInputs["buildLogSha256"] = Hash(logPin, "sha256");
        WritePinnedArtifact(manifest, "cscInputs", JsonSerializer.SerializeToUtf8Bytes(cscInputs), targetRoot);

        JsonObject receiptPin = manifest["buildReceipt"]!.AsObject();
        string receiptPath = Under(targetRoot, receiptPin["path"]!.GetValue<string>());
        JsonObject receipt = JsonNode.Parse(File.ReadAllBytes(receiptPath))!.AsObject();
        receipt["cscLogSha256"] = Hash(logPin, "sha256");
        receipt["cscInputsManifestSha256"] = Hash(inputsPin, "sha256");
        WritePinnedArtifact(manifest, "buildReceipt", JsonSerializer.SerializeToUtf8Bytes(receipt), targetRoot);

        string finalManifest = Path.Combine(targetRoot, "run-manifest.json");
        File.WriteAllBytes(finalManifest, JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions { WriteIndented = true }));
        return finalManifest;
    }

    private static string MakeUnsupportedSchemaCopy(string manifestPath, string targetRoot)
    {
        JsonObject manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!.AsObject();
        manifest["schema"] = "circuitweave.8080-captured-run/v8";
        Directory.CreateDirectory(targetRoot);
        string finalManifest = Path.Combine(targetRoot, "run-manifest.json");
        File.WriteAllBytes(finalManifest, JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions { WriteIndented = true }));
        return finalManifest;
    }

    private static void CopyArtifact(JsonObject manifest, string property, string sourceRoot, string targetRoot)
    {
        JsonObject pin = manifest[property]!.AsObject();
        string relative = pin["path"]!.GetValue<string>();
        string source = Under(sourceRoot, relative);
        string destination = Under(targetRoot, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination);
    }

    private static void WritePinnedArtifact(JsonObject manifest, string property, byte[] bytes, string root)
    {
        JsonObject pin = manifest[property]!.AsObject();
        string path = Under(root, pin["path"]!.GetValue<string>());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        pin["bytes"] = bytes.Length;
        pin["sha256"] = Sha(bytes);
    }

    private static string Under(string root, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Replace('\\', '/').Split('/').Any(piece => piece is "" or "." or ".."))
            throw new InvalidDataException("Fixture artifact path is unsafe.");
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Fixture artifact path escapes its root.");
        return path;
    }

    private static string Hash(JsonObject value, string property) => value[property]!.GetValue<string>();
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
