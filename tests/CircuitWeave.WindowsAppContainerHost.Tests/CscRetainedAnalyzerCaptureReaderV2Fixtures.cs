using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscRetainedAnalyzerCaptureReaderV2Fixtures
{
    private const string RunId = "fixture-retained-analyzer-v7";
    private const int MaximumAnalyzerBytes = 64 * 1024 * 1024;

    public static void Run()
    {
        SuccessfulV7BundleVerifiesOrderedRowsAndRemainsDiagnosticOnly();
        AcceptedCrosswalkDoesNotPromoteAdmission();
        RefusalMutationsPublishNoReport();
        AnalyzerBoundsAndRowBoundsAreEnforced();
        Console.WriteLine("PASS retained analyzer capture v2: v7 exact pins, metadata/JSONL response linkage, ordered rows, size bounds and refusal mutations; DiagnosticOnly/NotAdmitted with execution NotEstablished.");
    }

    private static void SuccessfulV7BundleVerifiesOrderedRowsAndRemainsDiagnosticOnly()
    {
        using Fixture fixture = new();
        (int exit, JsonDocument? report, string stdout, string stderr) = fixture.Execute();
        using (report)
        {
            JsonElement root = report?.RootElement ?? throw new InvalidDataException("Valid v2 retained bundle produced no report: " + stderr);
            Require(exit == 0 && root.GetProperty("status").GetString() == "PassedDiagnosticOnly", "Valid v7 retained bundle did not pass diagnostically.");
            Require(root.GetProperty("qualification").GetString() == "DiagnosticOnly" && root.GetProperty("admission").GetString() == "NotAdmitted" &&
                root.GetProperty("sdkClosureComplete").GetBoolean() == false, "Diagnostic reader promoted qualification, admission, or SDK closure.");
            Require(root.GetProperty("runId").GetString() == RunId && root.GetProperty("analyzerCount").GetInt32() == 2 &&
                root.GetProperty("cscAnalyzerRowsCoverage").GetString() == "Complete", "Exact v7 run or analyzer rows were not reported.");
            JsonElement rows = root.GetProperty("analyzerRows");
            Require(rows[0].GetProperty("cscInputPath").GetString() == "analyzer/analyzer-0.dll" &&
                rows[1].GetProperty("cscInputPath").GetString() == "analyzer/analyzer-1.dll", "Verified analyzer order changed.");
            JsonElement claims = root.GetProperty("claims");
            Require(claims.GetProperty("cscResponseConsumption").GetString() == "NotEstablished" &&
                claims.GetProperty("analyzerExecution").GetString() == "NotEstablished" &&
                claims.GetProperty("productionAdmission").GetString() == "NotEstablished", "Reader promoted execution or consumption claims.");
            Require(root.GetProperty("launchObservationSha256").GetString() == fixture.MetadataSha &&
                root.GetProperty("launchObservationLogSha256").GetString() == fixture.LogSha, "Metadata and JSONL launch pins were not reported separately.");
        }
        Require(stderr.Length == 0 && stdout.Contains("admission=NotAdmitted", StringComparison.Ordinal), "V2 CLI did not expose bounded diagnostic status.");
    }

    private static void AcceptedCrosswalkDoesNotPromoteAdmission()
    {
        using Fixture fixture = new(new FixtureOptions(AcceptedCrosswalk: true));
        (int exit, JsonDocument? report, _, string stderr) = fixture.Execute();
        using (report)
        {
            JsonElement root = report?.RootElement ?? throw new InvalidDataException("Accepted-crosswalk diagnostic fixture produced no report: " + stderr);
            Require(exit == 0 && root.GetProperty("crosswalkAcceptance").GetString() == "Accepted" &&
                root.GetProperty("crosswalkObservedAccepted").GetBoolean(), "Observed crosswalk state was not preserved diagnostically.");
            Require(root.GetProperty("qualification").GetString() == "DiagnosticOnly" && root.GetProperty("admission").GetString() == "NotAdmitted" &&
                root.GetProperty("sdkClosureComplete").GetBoolean() == false, "An accepted crosswalk promoted bundle admission or closure.");
        }
    }

    private static void RefusalMutationsPublishNoReport()
    {
        Refuses(new FixtureOptions(ExternalReceiptPinIsWrong: true), "wrong external receipt pin refused");
        Refuses(new FixtureOptions(RunSchema: "circuitweave.8080-captured-run/v5"), "v5 run manifest refused on v2 route");
        Refuses(new FixtureOptions(RunCscInputsPinIsWrong: true), "run manifest Csc capture pin mismatch refused");
        Refuses(new FixtureOptions(RunCrosswalkAcceptanceMismatch: true), "run-manifest crosswalk acceptance mismatch refused");
        Refuses(new FixtureOptions(CrosswalkRowsReversed: true), "crosswalk row order mismatch refused");
        Refuses(new FixtureOptions(ResponseRowsReversed: true), "response row order mismatch refused");
        Refuses(new FixtureOptions(LaunchMetadataResponsePinIsWrong: true), "launch metadata response pin mismatch refused");
        Refuses(new FixtureOptions(LaunchLogRowsReversed: true), "launch JSONL record order mismatch refused");
        Refuses(new FixtureOptions(InputAnalyzerRowsReversed: true), "input mapping order mismatch refused");
        Refuses(new FixtureOptions(RetainedPathEscape: true), "retained path escape refused");
        Refuses(new FixtureOptions(ReceiptAdmission: "Admitted"), "promoted receipt admission refused");
        Refuses(new FixtureOptions(ReceiptDependencyClosureMismatch: true), "receipt dependency-closure mismatch refused");
        Refuses(new FixtureOptions(ConsumptionClaim: "Observed"), "promoted consumption claim refused");
        Refuses(new FixtureOptions(OmitLaunchObservationLog: true), "missing v2 JSONL input pin refused");
        Refuses(new FixtureOptions(CscAnalyzerSchema: "circuitweave.8080-csc-input-capture/v0"), "capture schema mutation refused");

        using Fixture changedBytes = new();
        byte[] analyzer = File.ReadAllBytes(Path.Combine(changedBytes.BundlePath, "analyzer-0000.dll"));
        analyzer[0] ^= 0xff;
        File.WriteAllBytes(Path.Combine(changedBytes.BundlePath, "analyzer-0000.dll"), analyzer);
        RequireRefused(changedBytes, "mutated retained analyzer bytes refused");
    }

    private static void AnalyzerBoundsAndRowBoundsAreEnforced()
    {
        Refuses(new FixtureOptions(AnalyzerByteLength: MaximumAnalyzerBytes + 1L), "analyzer per-file bound refused before byte load");
        Refuses(new FixtureOptions(AnalyzerCount: 257), "analyzer row-count bound refused");
    }

    private static void Refuses(FixtureOptions options, string message)
    {
        using Fixture fixture = new(options);
        RequireRefused(fixture, message);
    }

    private static void RequireRefused(Fixture fixture, string message)
    {
        (int exit, JsonDocument? report, _, string stderr) = fixture.Execute();
        report?.Dispose();
        Require(exit == 2 && report is null && stderr.Contains("Refused", StringComparison.Ordinal), message);
        Require(!File.Exists(fixture.OutputPath), "Refused v2 input wrote a report.");
    }

    private sealed record FixtureOptions(
        bool AcceptedCrosswalk = false,
        string RunSchema = "circuitweave.8080-captured-run/v7",
        bool RunCscInputsPinIsWrong = false,
        bool RunCrosswalkAcceptanceMismatch = false,
        bool CrosswalkRowsReversed = false,
        bool ResponseRowsReversed = false,
        bool LaunchMetadataResponsePinIsWrong = false,
        bool LaunchLogRowsReversed = false,
        bool InputAnalyzerRowsReversed = false,
        bool RetainedPathEscape = false,
        string ReceiptAdmission = "NotAdmitted",
        bool ReceiptDependencyClosureMismatch = false,
        string ConsumptionClaim = "NotEstablished",
        bool OmitLaunchObservationLog = false,
        string CscAnalyzerSchema = "circuitweave.8080-csc-input-capture/v1",
        long? AnalyzerByteLength = null,
        int AnalyzerCount = 2,
        bool ExternalReceiptPinIsWrong = false);

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "cw-retained-analyzer-v2-" + Guid.NewGuid().ToString("N"));
        private readonly string _receiptSha;
        public string BundlePath { get; }
        public string OutputPath { get; }
        public string MetadataSha { get; }
        public string LogSha { get; }

        public Fixture(FixtureOptions? options = null)
        {
            options ??= new FixtureOptions();
            BundlePath = Path.Combine(_root, "bundle");
            Directory.CreateDirectory(BundlePath);
            OutputPath = Path.Combine(_root, "verification.json");
            string runDirectory = Path.Combine(_root, "retained-run");
            string[] cscPaths = Enumerable.Range(0, options.AnalyzerCount).Select(i => $"analyzer/analyzer-{i}.dll").ToArray();
            string[] declaredPaths = Enumerable.Range(0, options.AnalyzerCount).Select(i => $"C:\\fixture\\Analyzer-{i}.dll").ToArray();
            byte[][] analyzerBytes = Enumerable.Range(0, options.AnalyzerCount)
                .Select(i => new byte[] { (byte)(i + 1), 0x11, 0x22, 0x33 }).ToArray();
            long[] analyzerLengths = analyzerBytes.Select((bytes, i) => i == 0 && options.AnalyzerByteLength is long length ? length : bytes.LongLength).ToArray();
            string[] analyzerHashes = analyzerBytes.Select(bytes => Sha(bytes)).ToArray();
            string[] responsePaths = options.ResponseRowsReversed ? declaredPaths.Reverse().ToArray() : declaredPaths;
            byte[] response = Encoding.UTF8.GetBytes("/noconfig\n" + string.Join("\n", responsePaths.Select(x => "/analyzer:\"" + x + "\"")) + "\n");

            var cscRows = Enumerable.Range(0, options.AnalyzerCount).Select(i => new
            {
                Path = cscPaths[i], bytes = analyzerLengths[i], Sha256 = analyzerHashes[i]
            }).ToArray();
            byte[] cscBytes = JsonSerializer.SerializeToUtf8Bytes(new { schema = options.CscAnalyzerSchema, analyzers = cscRows });

            int[] crossOrder = options.CrosswalkRowsReversed ? Enumerable.Range(0, options.AnalyzerCount).Reverse().ToArray() : Enumerable.Range(0, options.AnalyzerCount).ToArray();
            string crossStatus = options.AcceptedCrosswalk ? "Accepted" : "Refused";
            byte[] crossBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-analyzer-crosswalk-observation/v1", status = crossStatus,
                accepted = options.AcceptedCrosswalk, runId = RunId, projectSha256 = Sha("fixture-project"u8),
                sdkProjectCaptureSha256 = Sha("fixture-project-capture"u8), cscInputsManifestSha256 = Sha(cscBytes), cscArgvSha256 = Sha("fixture-argv"u8),
                generatorInputs = new
                {
                    Schema = "circuitweave.csc-analyzer-crosswalk/v1", Status = crossStatus, Accepted = options.AcceptedCrosswalk,
                    AnalyzerCoverage = options.AcceptedCrosswalk ? "Complete" : "Incomplete",
                    DependencyClosure = options.AcceptedCrosswalk ? "Complete" : "NotEvaluated",
                    Analyzers = crossOrder.Select(i => new
                    {
                        CscPath = cscPaths[i], ByteLength = analyzerLengths[i], Sha256 = analyzerHashes[i],
                        Classification = "SourceGenerator", ProjectInputMatched = (bool?)false, ProjectPath = (string?)null
                    }).ToArray(),
                    Refusals = options.AcceptedCrosswalk ? Array.Empty<string>() : new[] { "SyntheticDiagnosticOnlyFixture" }
                }
            });

            string responseFilePath = "C:\\fixture\\csc.rsp";
            string responseCopyPath = "C:\\fixture\\stable-csc.rsp";
            object[] launchRows =
            [
                new { schema = "hybridcpu.csc-launch-probe/v1", record = "launch", targetPathPinMatched = true,
                    targetHashPinMatched = true, targetExecutableSha256 = Sha("csc-image"u8), expectedExecutableSha256 = Sha("csc-image"u8),
                    arguments = new[] { "/noconfig", "@" + responseFilePath }, responseFilePath },
                new { schema = "hybridcpu.csc-launch-probe/v1", record = "response-snapshot", responseBytes = response.Length,
                    responseSha256 = Sha(response), responseCopyPath },
                new { schema = "hybridcpu.csc-launch-probe/v1", record = "result", responseBytes = response.Length,
                    responseSha256 = Sha(response), responseCopyPath, status = "Exited", childExitCode = 0 }
            ];
            if (options.LaunchLogRowsReversed) Array.Reverse(launchRows);
            byte[] launchLog = Encoding.UTF8.GetBytes(string.Join("\n", launchRows.Select(row => JsonSerializer.Serialize(row))) + "\n");
            byte[] metadata = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-launch-observation/v1", status = "PinnedLaunchObserved",
                evidenceLimit = "Synthetic fixture only.", targetPath = "staged-sdk/sdk/11.0.100/Roslyn/bincore/csc.exe", targetSha256 = Sha("csc-image"u8),
                argumentsMatchDiagnosticTask = true, childExitCode = 0,
                observationLog = new { path = "csc-launch-observation.jsonl", sha256 = Sha(launchLog), bytes = launchLog.Length },
                response = new { path = "csc-launch-response.rsp", sha256 = options.LaunchMetadataResponsePinIsWrong ? Sha("wrong-response"u8) : Sha(response), bytes = response.Length },
                cscProcessObservation = "DiagnosticOnlyManagedAssemblyLoadsObserved",
                managedAssemblyLoadObservation = new { path = "csc-managed-loads.json", sha256 = Sha("managed-load-observation"u8), bytes = 24, processId = 1234 }
            });
            MetadataSha = Sha(metadata);
            LogSha = Sha(launchLog);

            object CorePin(string path, byte[] bytes, bool wrongSha = false) => new
            {
                path, sha256 = wrongSha ? new string('0', 64) : Sha(bytes), bytes = bytes.LongLength
            };
            byte[] runManifest = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = options.RunSchema, runId = RunId,
                cscInputs = CorePin("csc-inputs/csc-input-capture.json", cscBytes, options.RunCscInputsPinIsWrong),
                cscAnalyzerCrosswalk = new { path = "csc-analyzer-crosswalk-observation.json", sha256 = Sha(crossBytes), bytes = crossBytes.LongLength,
                    status = crossStatus, accepted = options.RunCrosswalkAcceptanceMismatch ? !options.AcceptedCrosswalk : options.AcceptedCrosswalk,
                    dependencyClosure = options.AcceptedCrosswalk ? "Complete" : "NotEvaluated" },
                cscLaunchResponse = CorePin("csc-launch-response.rsp", response),
                cscLaunchObservation = new { path = "csc-launch-observation.json", sha256 = Sha(metadata), bytes = metadata.LongLength,
                    status = "PinnedLaunchObserved", cscProcessObservation = "DiagnosticOnlyManagedAssemblyLoadsObserved" },
                cscLaunchObservationLog = CorePin("csc-launch-observation.jsonl", launchLog)
            });

            object InputPin(string path, byte[] bytes) => new { path = Path.Combine(runDirectory, path), byteLength = bytes.LongLength, sha256 = Sha(bytes) };
            int[] mapOrder = options.InputAnalyzerRowsReversed ? Enumerable.Range(0, options.AnalyzerCount).Reverse().ToArray() : Enumerable.Range(0, options.AnalyzerCount).ToArray();
            object[] analyzerMappings = mapOrder.Select(i => (object)new
            {
                declaredPath = declaredPaths[i], cscInputPath = cscPaths[i],
                retainedRelativePath = options.RetainedPathEscape && i == 0 ? "csc-inputs/../../outside.dll" : "csc-inputs/" + cscPaths[i],
                byteLength = analyzerLengths[i], sha256 = analyzerHashes[i]
            }).ToArray();
            object inputObject = options.OmitLaunchObservationLog
                ? new
                {
                    schema = "hybridcpu.csc-analyzer-retained-capture-input/v2", runId = RunId, runDirectory,
                    runManifest = InputPin("run-manifest.json", runManifest), cscInputs = InputPin("csc-inputs/csc-input-capture.json", cscBytes),
                    crosswalk = InputPin("csc-analyzer-crosswalk-observation.json", crossBytes), response = InputPin("csc-launch-response.rsp", response),
                    launchObservation = InputPin("csc-launch-observation.json", metadata), analyzers = analyzerMappings
                }
                : new
                {
                    schema = "hybridcpu.csc-analyzer-retained-capture-input/v2", runId = RunId, runDirectory,
                    runManifest = InputPin("run-manifest.json", runManifest), cscInputs = InputPin("csc-inputs/csc-input-capture.json", cscBytes),
                    crosswalk = InputPin("csc-analyzer-crosswalk-observation.json", crossBytes), response = InputPin("csc-launch-response.rsp", response),
                    launchObservation = InputPin("csc-launch-observation.json", metadata), launchObservationLog = InputPin("csc-launch-observation.jsonl", launchLog),
                    analyzers = analyzerMappings
                };
            byte[] input = JsonSerializer.SerializeToUtf8Bytes(inputObject);

            object[] receiptRows = Enumerable.Range(0, options.AnalyzerCount).Select(i => (object)new
            {
                declaredPath = declaredPaths[i], retainedRelativePath = "csc-inputs/" + cscPaths[i],
                byteLength = analyzerLengths[i], sha256 = analyzerHashes[i], artifact = $"analyzer-{i:D4}.dll", artifactSha256 = analyzerHashes[i]
            }).ToArray();
            byte[] receipt = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "hybridcpu.hardwarebridge.csc-analyzer-retained-capture/v2", status = "RetainedDiagnosticCaptureComplete",
                qualification = "DiagnosticOnly", admission = options.ReceiptAdmission, runId = RunId,
                runManifestSha256 = Sha(runManifest),
                cscInputsSha256 = Sha(cscBytes), crosswalkSha256 = Sha(crossBytes), responseSha256 = Sha(response),
                launchObservationSha256 = Sha(metadata), launchObservationLogSha256 = Sha(launchLog),
                crosswalkAcceptance = crossStatus,
                dependencyClosure = options.ReceiptDependencyClosureMismatch ? "Complete" : options.AcceptedCrosswalk ? "Complete" : "NotEvaluated",
                analyzers = receiptRows,
                claims = new
                {
                    cscLaunch = "ObservedInRetainedRun", cscResponseConsumption = options.ConsumptionClaim,
                    analyzerExecution = "NotEstablished", generatedSourceBytes = "EvidenceUnavailable", productionAdmission = "NotEstablished"
                }
            });

            File.WriteAllBytes(Path.Combine(BundlePath, "input-manifest.json"), input);
            File.WriteAllBytes(Path.Combine(BundlePath, "capture-receipt.json"), receipt);
            File.WriteAllBytes(Path.Combine(BundlePath, "run-manifest.json"), runManifest);
            File.WriteAllBytes(Path.Combine(BundlePath, "csc-input-capture.json"), cscBytes);
            File.WriteAllBytes(Path.Combine(BundlePath, "analyzer-crosswalk.json"), crossBytes);
            File.WriteAllBytes(Path.Combine(BundlePath, "csc-response.rsp"), response);
            File.WriteAllBytes(Path.Combine(BundlePath, "csc-launch-observation.json"), metadata);
            File.WriteAllBytes(Path.Combine(BundlePath, "csc-launch-observation.jsonl"), launchLog);
            for (int i = 0; i < options.AnalyzerCount; i++)
                File.WriteAllBytes(Path.Combine(BundlePath, $"analyzer-{i:D4}.dll"), analyzerBytes[i]);
            _receiptSha = options.ExternalReceiptPinIsWrong ? new string('0', 64) : Sha(receipt);
        }

        public (int Exit, JsonDocument? Report, string Stdout, string Stderr) Execute()
        {
            string[] args = ["csharp-hls", "verify-retained-analyzer-capture-v2", "--bundle", BundlePath,
                "--receipt-sha256", _receiptSha, "--output", OutputPath];
            TextWriter originalOut = Console.Out, originalError = Console.Error;
            using StringWriter stdout = new(), stderr = new();
            try
            {
                Console.SetOut(stdout);
                Console.SetError(stderr);
                int exit = CSharpHlsRetainedAnalyzerCaptureDiagnosticReaderV2.Run(args);
                JsonDocument? report = File.Exists(OutputPath) ? JsonDocument.Parse(File.ReadAllBytes(OutputPath)) : null;
                return (exit, report, stdout.ToString(), stderr.ToString());
            }
            finally { Console.SetOut(originalOut); Console.SetError(originalError); }
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException("Retained analyzer capture v2: " + message); }
}
