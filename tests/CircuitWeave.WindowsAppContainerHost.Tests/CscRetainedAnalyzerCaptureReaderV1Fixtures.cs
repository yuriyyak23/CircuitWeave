using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscRetainedAnalyzerCaptureReaderV1Fixtures
{
    private const string RunId = "fixture-retained-analyzer-run";
    private static readonly byte[] Analyzer = [1, 2, 3, 4];

    public static void Run()
    {
        SuccessfulDiagnosticBundleRemainsNotAdmitted();
        ChangedAnalyzerBytesRefuseWithoutReport();
        PromotedCrosswalkAcceptanceRefuses();
        NestedCrosswalkAcceptanceTypeAndStatusRefuse();
    }

    private static void SuccessfulDiagnosticBundleRemainsNotAdmitted()
    {
        using Fixture fixture = new();
        (int exit, JsonDocument? report, string stdout, string stderr) = fixture.Execute();
        using (report)
        {
            JsonElement root = report?.RootElement ?? throw new InvalidDataException("Valid retained analyzer bundle produced no report: exit=" + exit + " stderr=" + stderr);
            Require(exit == 0 && root.GetProperty("status").GetString() == "PassedDiagnosticOnly", "Valid retained bundle did not pass diagnostically.");
            Require(root.GetProperty("admission").GetString() == "NotAdmitted" && root.GetProperty("crosswalkAccepted").GetBoolean() == false,
                "Diagnostic retained bundle promoted admission or crosswalk acceptance.");
            Require(root.GetProperty("dependencyClosure").GetString() == "NotEvaluated" && !root.GetProperty("sdkClosureComplete").GetBoolean(),
                "Retained analyzer bundle promoted dependency or SDK closure.");
            Require(root.GetProperty("analyzerCount").GetInt32() == 1 && root.GetProperty("cscAnalyzerRowsCoverage").GetString() == "Complete",
                "Exact retained analyzer bytes were not reported.");
        }
        Require(stdout.Contains("admission=NotAdmitted", StringComparison.Ordinal) && stderr.Length == 0, "Reader CLI output is not bounded diagnostic status.");
    }

    private static void ChangedAnalyzerBytesRefuseWithoutReport()
    {
        using Fixture fixture = new();
        string path = Path.Combine(fixture.BundlePath, "analyzer-0000.dll");
        byte[] changed = File.ReadAllBytes(path);
        changed[0] ^= 0xff;
        File.WriteAllBytes(path, changed);
        (int exit, JsonDocument? report, _, string stderr) = fixture.Execute();
        report?.Dispose();
        Require(exit == 2 && report is null && stderr.Contains("Refused", StringComparison.Ordinal), "Changed analyzer bytes were not refused.");
        Require(!File.Exists(fixture.OutputPath), "Changed analyzer bytes published a verification report.");
    }

    private static void PromotedCrosswalkAcceptanceRefuses()
    {
        using Fixture fixture = new(crosswalkAccepted: true);
        (int exit, JsonDocument? report, _, string stderr) = fixture.Execute();
        report?.Dispose();
        Require(exit == 2 && report is null && stderr.Contains("explicit false acceptance", StringComparison.Ordinal), "Accepted crosswalk input was treated as a diagnostic receipt.");
        Require(!File.Exists(fixture.OutputPath), "Promoted crosswalk published a verification report.");
    }

    private static void NestedCrosswalkAcceptanceTypeAndStatusRefuse()
    {
        foreach (Fixture fixture in new[]
        {
            new Fixture(rootAccepted: false, nestedAccepted: "false"),
            new Fixture(rootAccepted: false, nestedAccepted: false, rootStatus: "Accepted"),
            new Fixture(rootAccepted: false, nestedAccepted: false, nestedStatus: "Accepted")
        })
        using (fixture)
        {
            (int exit, JsonDocument? report, _, string stderr) = fixture.Execute();
            report?.Dispose();
            Require(exit == 2 && report is null && stderr.Contains("explicit false acceptance", StringComparison.Ordinal), "Malformed or accepted-like crosswalk was treated as refused.");
            Require(!File.Exists(fixture.OutputPath), "Malformed crosswalk published a verification report.");
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "cw-retained-analyzer-reader-" + Guid.NewGuid().ToString("N"));
        public string BundlePath { get; }
        public string OutputPath { get; }
        private readonly string _receiptSha;

        public Fixture(bool crosswalkAccepted = false, bool rootAccepted = false, object? nestedAccepted = null,
            string rootStatus = "Refused", string nestedStatus = "Refused")
        {
            BundlePath = Path.Combine(_root, "bundle");
            Directory.CreateDirectory(BundlePath);
            OutputPath = Path.Combine(_root, "verification.json");
            byte[] response = System.Text.Encoding.UTF8.GetBytes("/noconfig\n/analyzer:\"C:\\fixture\\Analyzer.dll\"\n");
            byte[] launch = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
            {
                schema = "hybridcpu.csc-launch-probe/v1", record = "launch", targetPathPinMatched = true,
                targetHashPinMatched = true, arguments = new[] { "@C:\\fixture\\csc.rsp" }, responseFilePath = "C:\\fixture\\csc.rsp"
            }) + "\n" + JsonSerializer.Serialize(new
            {
                schema = "hybridcpu.csc-launch-probe/v1", record = "response-snapshot", responseBytes = response.Length,
                responseSha256 = Sha(response), responseCopyPath = "C:\\fixture\\copy.rsp"
            }) + "\n" + JsonSerializer.Serialize(new
            {
                schema = "hybridcpu.csc-launch-probe/v1", record = "result", responseBytes = response.Length,
                responseSha256 = Sha(response), responseCopyPath = "C:\\fixture\\copy.rsp", status = "Exited", childExitCode = 0
            }) + "\n");
            byte[] csc = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-input-capture/v1",
                analyzers = new[] { new { Path = "analyzer/Analyzer.dll", bytes = Analyzer.Length, Sha256 = Sha(Analyzer) } }
            });
            byte[] crosswalk = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-analyzer-crosswalk-observation/v1", runId = RunId,
                projectSha256 = Sha("fixture-project"u8), sdkProjectCaptureSha256 = Sha("fixture-project-capture"u8),
                cscInputsManifestSha256 = Sha(csc), cscArgvSha256 = Sha("fixture-argv"u8), status = crosswalkAccepted ? "Accepted" : rootStatus, accepted = crosswalkAccepted || rootAccepted,
                generatorInputs = new
                {
                    Schema = "hybridcpu.generator-input-crosswalk/v1", Status = crosswalkAccepted ? "Accepted" : nestedStatus, Accepted = crosswalkAccepted ? (object)true : nestedAccepted ?? false,
                    AnalyzerCoverage = "Incomplete",
                    DependencyClosure = "NotEvaluated",
                    Analyzers = new[] { new { CscPath = "analyzer/Analyzer.dll", ByteLength = Analyzer.Length, Sha256 = Sha(Analyzer), Classification = "SourceGenerator", ProjectInputMatched = false, ProjectPath = (string?)null } },
                    Refusals = Array.Empty<string>()
                }
            });
            byte[] runManifest = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-captured-run/v5", runId = RunId,
                cscInputs = new { path = "csc.json", bytes = csc.Length, sha256 = Sha(csc) },
                cscAnalyzerCrosswalk = new { path = "crosswalk.json", bytes = crosswalk.Length, sha256 = Sha(crosswalk) },
                cscLaunchResponse = new { path = "response.rsp", bytes = response.Length, sha256 = Sha(response) },
                cscLaunchObservationLog = new { path = "launch.jsonl", bytes = launch.Length, sha256 = Sha(launch) }
            });
            string[] names = ["input-manifest.json", "run-manifest.json", "csc-input-capture.json", "analyzer-crosswalk.json", "csc-response.rsp", "csc-launch-observation.jsonl"];
            byte[][] content = [[], runManifest, csc, crosswalk, response, launch];
            for (int i = 1; i < names.Length; i++) File.WriteAllBytes(Path.Combine(BundlePath, names[i]), content[i]);
            object Pin(string name, byte[] bytes) => new { path = Path.Combine(_root, name), byteLength = bytes.Length, sha256 = Sha(bytes) };
            byte[] input = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "hybridcpu.csc-analyzer-retained-capture-input/v1", runId = RunId, runDirectory = _root,
                runManifest = Pin("run-manifest.json", runManifest), cscInputs = Pin("csc.json", csc),
                crosswalk = Pin("crosswalk.json", crosswalk), response = Pin("response.rsp", response), launchObservation = Pin("launch.jsonl", launch),
                analyzers = new[] { new { declaredPath = "C:\\fixture\\Analyzer.dll", cscInputPath = "analyzer/Analyzer.dll", retainedRelativePath = "csc-inputs/analyzer/Analyzer.dll", byteLength = Analyzer.Length, sha256 = Sha(Analyzer) } }
            });
            byte[] receipt = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "hybridcpu.hardwarebridge.csc-analyzer-retained-capture/v1", status = "RetainedDiagnosticCaptureComplete",
                qualification = "DiagnosticOnly", runId = RunId, runManifestSha256 = Sha(runManifest), cscInputsSha256 = Sha(csc),
                crosswalkSha256 = Sha(crosswalk), responseSha256 = Sha(response), launchObservationSha256 = Sha(launch),
                crosswalkAcceptance = "Refused", dependencyClosure = "NotEvaluated",
                analyzers = new[] { new { declaredPath = "C:\\fixture\\Analyzer.dll", retainedRelativePath = "csc-inputs/analyzer/Analyzer.dll", byteLength = Analyzer.Length, sha256 = Sha(Analyzer), artifact = "analyzer-0000.dll", artifactSha256 = Sha(Analyzer) } },
                claims = new { cscLaunch = "ObservedInRetainedRun", cscResponseConsumption = "NotEstablished", analyzerExecution = "NotEstablished", generatedSourceBytes = "EvidenceUnavailable", productionAdmission = "NotEstablished" }
            });
            File.WriteAllBytes(Path.Combine(BundlePath, names[0]), input);
            File.WriteAllBytes(Path.Combine(BundlePath, "analyzer-0000.dll"), Analyzer);
            File.WriteAllBytes(Path.Combine(BundlePath, "capture-receipt.json"), receipt);
            _receiptSha = Sha(receipt);
        }

        public (int Exit, JsonDocument? Report, string Stdout, string Stderr) Execute()
        {
            string[] args = ["csharp-hls", "verify-retained-analyzer-capture", "--bundle", BundlePath,
                "--receipt-sha256", _receiptSha, "--output", OutputPath];
            TextWriter originalOut = Console.Out, originalError = Console.Error;
            using StringWriter stdout = new(), stderr = new();
            try
            {
                Console.SetOut(stdout); Console.SetError(stderr);
                int exit = CSharpHlsRetainedAnalyzerCaptureDiagnosticReaderV1.Run(args);
                JsonDocument? report = File.Exists(OutputPath) ? JsonDocument.Parse(File.ReadAllBytes(OutputPath)) : null;
                return (exit, report, stdout.ToString(), stderr.ToString());
            }
            finally { Console.SetOut(originalOut); Console.SetError(originalError); }
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
