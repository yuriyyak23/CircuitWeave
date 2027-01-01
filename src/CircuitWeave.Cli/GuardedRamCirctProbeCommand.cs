using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Reopen a native write probe and emit the same observer on both CIRCT designs.</summary>
internal static class GuardedRamCirctProbeCommand
{
    internal static async Task<int> RunAsync(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            var token = cancellation.Token;
            bool export = args[1] == "export-guarded-ram-circt-probe";
            bool inspect = args[1] == "inspect-guarded-ram-circt-probe";
            string[] files = ["--plan", "--vectors", "--host-profile", "--report", "--pair-pins"];
            if (export || inspect) files = [.. files, "--probe", "--request"];
            if (inspect) files = [.. files, "--sv-export"];
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false, files,
                export || inspect ? ["--clocked-firtool", "--workspace"] : []);
            var prepared = Prepare(options, token);
            byte[] result = inspect
                ? GuardedRamCirctProbeExport.Inspect(options, prepared, token).Bytes
                : export
                ? await GuardedRamCirctProbeExport.ExportAsync(options, prepared, token).ConfigureAwait(false)
                : prepared.Bytes;
            token.ThrowIfCancellationRequested();
            Console.WriteLine(Encoding.UTF8.GetString(result));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or
            FormatException or OverflowException or CirctScalarCandidateException)
        {
            Console.Error.WriteLine("FG14-GUARDED-CIRCT-PROBE: " + ex.Message);
            return 1;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    internal sealed record Side([property: JsonIgnore] HwValidatedDesign Design, string Top, string HwirSha256,
        string NativeRtlSha256, string NativeProbeRtlSha256, string UninstrumentedMlirSha256,
        string MlirText, string MlirSha256, string PlanSha256, string ClockSha256, string HarnessSha256, string DriverSha256);

    internal sealed record Prepared(byte[] Bytes, string RequestSha256, string SnapshotSha256, int Bank, int Cells,
        Side Shared, Side Separate, GuardedRamRtlInspectCommand.Prepared Native);

    internal static Prepared Prepare(IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        string Pin(string key) => options[key + "-sha256"];
        byte[] Read(string key, int limit) => CpuWindowInspectCommand.ReadPinnedJson(options[key], Pin(key), limit, token);
        int maximum = GuardedRamRtlInspectCommand.MaximumPlanBytes;
        var observed = GuardedRamRtlInspectCommand.Prepare(options["--plan"], Pin("--plan"), options["--vectors"], Pin("--vectors"),
            options["--host-profile"], Pin("--host-profile"), token);
        if (!observed.WriteProbe) throw new InvalidDataException("Expected a pinned native write probe plan.");
        var report = GuardedRamCirctInspectCommand.OpenReport(Read("--report", maximum), Read("--pair-pins", 32 * 1024),
            Pin("--pair-pins"), Pin("--vectors"), token);
        var plan = JsonSerializer.Deserialize<JsonElement>(Read("--plan", maximum), ClockedParityCommand.Strict);
        if (plan.GetProperty("pinsSha256").GetString() != Pin("--pair-pins") ||
            plan.GetProperty("requestSha256").GetString() != report.RequestSha256 ||
            plan.GetProperty("snapshotSha256").GetString() != report.SnapshotSha256 ||
            plan.GetProperty("birCheckpointSha256").GetString() != report.BirCheckpointSha256 ||
            plan.GetProperty("birSha256").GetString() != report.BirSha256)
            throw new InvalidDataException("Native probe and CIRCT MLIR report refer to different inputs.");

        int bank = plan.GetProperty("probeBank").GetInt32(), cells = plan.GetProperty("probeCells").GetInt32();
        var lowerer = new CirctMlirLowerer();
        var backend = new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>());
        Side Lower(string name, GuardedRamCirctInspectCommand.Side inspected, GuardedRamRtlInspectCommand.Side native)
        {
            var pins = plan.GetProperty(name).GetProperty("pins");
            if (pins.GetProperty("hwirSha256").GetString() != inspected.Hwir ||
                pins.GetProperty("rtlSha256").GetString() != inspected.Rtl ||
                pins.GetProperty("architectureCheckpointSha256").GetString() != inspected.Architecture ||
                pins.GetProperty("hwirCheckpointSha256").GetString() != inspected.HwirCheckpoint)
                throw new InvalidDataException("Native write probe differs from the reopened physical side.");
            var design = inspected.Design;
            var scenario = native.Request.Scenario!;
            var abi = inspected.Ports.Select(p => new ExternalSimulationPort(p.Name, p.Type.Width,
                p.Direction == CircuitWeave.Contracts.HwPortDirection.Input
                    ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output));
            if (!scenario.Ports.Take(inspected.Ports.Count).SequenceEqual(abi))
                throw new InvalidDataException("Native write probe port order differs from the reopened physical side.");
            var mlir = lowerer.LowerGuardedRamProbeToMlir(design, backend, bank, cells, token, observed.StateProbe, observed.IntentProbe);
            string top = design.Design.Modules.Single().Name;
            var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(top, scenario);
            return new(design, top, inspected.Hwir, inspected.Rtl, native.Request.RtlSetDigest, inspected.MlirSha,
                mlir.Text, mlir.ContentDigest, native.Request.TestPlanDigest, native.Request.TimingContractDigest,
                artifacts.HarnessSha256, artifacts.DriverSha256);
        }

        var shared = Lower("shared", report.Shared, observed.Shared);
        var separate = Lower("separate", report.Separate, observed.Separate);
        using var buffer = new BoundedCaptureStream(maximum, token);
        JsonSerializer.Serialize(buffer, new
        {
            schema = "circuitweave.ram-guarded-circt-probe-mlir/v1", status = "CandidateOnly",
            planSha256 = Pin("--plan"), mlirReportSha256 = Pin("--report"), pairPinsSha256 = Pin("--pair-pins"),
            vectorsSha256 = Pin("--vectors"), hostProfileSha256 = Pin("--host-profile"),
            report.RequestSha256, report.SnapshotSha256, report.BirCheckpointSha256, report.BirSha256,
            probeBank = bank, probeCells = cells, observationScope = observed.ObservationScope,
            shared = shared,
            separate = separate,
            circtSv = "NotRun", rtlSimulation = "NotRun", publication = "NotRun"
        }, JsonSerializerOptions.Web);
        return new(buffer.ToArray(), report.RequestSha256, report.SnapshotSha256, bank, cells, shared, separate, observed);
    }
}
