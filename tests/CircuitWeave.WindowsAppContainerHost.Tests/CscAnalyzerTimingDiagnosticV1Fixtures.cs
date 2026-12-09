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
                Require(value.GetProperty("runId").GetString() == "20261209T023054043Z-67ec44d672404f529b1bc6d17a716125", "wrong exact run");
                Require(value.GetProperty("cscTaskId").GetString() == "75" &&
                    value.GetProperty("totalGeneratorTimeRaw").GetString() == "0,321", "compiler timing summary mismatch");
                JsonElement rows = value.GetProperty("rows");
                Require(rows.GetArrayLength() == 17, "unexpected timing row count");
                Require(rows.EnumerateArray().Any(row => row.GetProperty("Name").GetString() ==
                    "System.Text.Json.SourceGeneration.JsonSourceGenerator"), "JSON generator row missing");
                Require(value.GetProperty("generatorCallbacks").GetString() == "NotEstablished" &&
                    value.GetProperty("acceptedZeroOutput").GetString() == "NotEstablished", "diagnostic rows were treated as callback/output evidence");
            }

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
            Console.WriteLine("PASS analyzer timing v1: exact pinned 8080 report (17 rows, TaskId 75) and mutated row TaskId refusal; CompilerReportedOnly/NotAdmitted.");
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
        int taskId = log.IndexOf("TaskId:75", rowStart, rowEnd - rowStart, StringComparison.Ordinal);
        Require(taskId >= 0, "generator row did not have the expected task ID");
        log = log[..taskId] + "TaskId:76" + log[(taskId + "TaskId:75".Length)..];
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
