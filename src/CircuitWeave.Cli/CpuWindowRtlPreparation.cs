using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    internal static int PrepareRtl(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            var token = cancellation.Token;
            var options = PinnedFileOptions(args, true, [], "--profile");
            var profile = CpuWindowRtlProfiles.Parse(options["--profile"]);
            var pins = ReadPins(options["--pins"], options["--pins-sha256"], token);
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            var store = new CompilerStageStore(root);
            string manifest = options["--manifest-sha256"];
            var snapshot = CSharpHlsCompileService.OpenScheduledCpuWindowCheckpoint(store, manifest, pins, token);
            string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(snapshot.StepSource.AsSpan()));
            byte[] image = snapshot.InitialImage.ToArray();

            long materialBytes = 0;
            object Prepare(CpuWindowVariantSnapshot variant, CpuWindowVariantPins side)
            {
                token.ThrowIfCancellationRequested();
                var scenario = CpuWindowRtlProfiles.Build(profile, variant.Plan, image, pins.ExpectationSha256, token);
                if (scenario.Vectors.Count is < 1 or > 32768)
                    throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PREPARATION", "Scenario exceeds its vector budget.");
                string material = ExternalSimulationDigests.Plan(scenario);
                materialBytes += Encoding.UTF8.GetByteCount(material);
                if (materialBytes > 64L * 1024 * 1024)
                    throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PREPARATION", "Canonical plans exceed their combined byte budget.");
                using var document = JsonDocument.Parse(material);
                return new
                {
                    invocation = side.Invocation, hwirSha256 = side.HwirSha256, rtlSha256 = side.RtlSha256,
                    canonicalPlan = document.RootElement.Clone(),
                    testPlanDigest = ExternalSimulationDigests.Text(material),
                    timingContractDigest = ExternalSimulationDigests.ClockSha256(scenario),
                    clockContractText = scenario.ClockContractText, vectorCount = scenario.Vectors.Count
                };
            }

            var report = new
            {
                schemaVersion = "cw.cpu-window-rtl-preparation/v1",
                status = "ReviewOnly", disposition = "PreviewOnly", profile = options["--profile"],
                manifestSha256 = manifest, pinsSha256 = options["--pins-sha256"],
                attemptId = pins.AttemptId, requestSha256 = pins.RequestSha256,
                snapshotSha256 = pins.SnapshotSha256, bindingSha256 = pins.BindingSha256,
                expectationSha256 = pins.ExpectationSha256, sourceSha256,
                topModule = "cw_cpu_window", requestedWaveformFormats = Array.Empty<string>(),
                dedicated = Prepare(snapshot.Dedicated, pins.Dedicated),
                shared = Prepare(snapshot.Shared, pins.Shared),
                approval = "Pending", execution = "NotRun", qualification = "NotRun"
            };
            string json = JsonSerializer.Serialize(report);
            if (Encoding.UTF8.GetByteCount(json) > 64 * 1024 * 1024)
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PREPARATION", "Combined preparation exceeds its byte budget.");
            CpuWindowCheckpointStore.Recheck(store, manifest, token);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(json);
            return 0;
        }
        catch (VerificationRefusal refusal)
        {
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or
            UnauthorizedAccessException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            var refusal = new VerificationRefusal("FG-CPU-WINDOW-RTL-PREPARATION", "Invalid preparation input: " + ex.Message);
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }
    }
}
