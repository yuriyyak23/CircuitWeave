using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

internal static class ClockedParityCommand
{
    private sealed record Expectations(string Schema, string ExportSha256, string ModuleName,
        string ClockPort, string Sampling, JsonElement Edges);

    private sealed record Capture(string Schema, string ExportSha256, string ExpectedSha256,
        string ModuleName, string ClockPort, string Sampling, string Backend, string RtlSha256,
        string SimulatorSha256, Guid RunId, int ExitCode, bool Truncated, JsonElement Edges);

    internal static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 16
    };

    internal sealed record Inputs(JsonElement Export, Guid Invocation, HwModule Module, string Clock,
        string Reset, JsonElement Edges, Dictionary<string, int> InputWidths, ClockedParityRegister[] Outputs);

    internal static Inputs Open(byte[] exportBytes, string exportPin, byte[] expectations, CancellationToken token = default)
    {
        JsonElement export = JsonSerializer.Deserialize<JsonElement>(exportBytes, Strict);
        if (FixedPointParity.IsExport(export))
            return FixedPointParity.Open(export, expectations, token);
        return Open(export, ClockedParityExport.Open(export), exportPin, expectations);
    }

    internal static Inputs Open(JsonElement export, HwValidatedDesign design, string exportPin, byte[] expectations)
    {
        var expected = JsonSerializer.Deserialize<Expectations>(expectations, Strict)
            ?? throw new InvalidDataException("Missing clocked expectations.");
        Guid invocation = export.GetProperty("invocation").GetGuid();
        if (invocation == Guid.Empty)
            throw new InvalidDataException("Missing clocked export invocation.");
        var module = design.Design.Modules.Single();
        var registers = module.Nodes.OfType<HwRegisterNode>().ToDictionary(r => r.Id);
        var first = registers.Values.First();
        string clock = first.Clock;
        string reset = first.Reset!.Signal;
        if (expected.Schema != "circuitweave.clocked-expectations/v1" || expected.ExportSha256 != exportPin ||
            expected.ModuleName != module.Name || expected.ClockPort != clock || expected.Sampling != "post-rising")
            throw new InvalidDataException("Expectations differ from the selected export, top or clock.");

        var inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input && p.Name != clock)
            .ToDictionary(p => p.Name, p => p.Type.Width, StringComparer.Ordinal);
        var outputs = module.Nodes.OfType<HwOutputDriveNode>().Select(d =>
        {
            var register = registers[d.Value];
            return new ClockedParityRegister(d.OutputPort, register.Type.Width, register.Reset!.Value, register.Enable!);
        }).ToArray();
        var pair = new Inputs(export, invocation, module, clock, reset, expected.Edges, inputs, outputs);
        if (export.TryGetProperty("liveStep", out var context))
        {
            var plan = ClockedParityExecution.Prepare(pair, exportPin, ExternalSimulationDigests.Sha256(expectations));
            if (plan.PlanSha256 != context.GetProperty("planSha256").GetString())
                throw new InvalidDataException("Independent expectations differ from the exported live Step plan.");
        }
        return pair;
    }

    internal static int Run(string[] args)
    {
        try
        {
            if (args[1] == "reopen-clocked-parity")
                return ClockedParityReceipt.Reopen(args);
            bool prepare = args[1] == "prepare-clocked-parity";
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false,
                prepare ? ["--export", "--expected"] : ["--export", "--expected", "--native", "--circt"],
                prepare ? [] : ["--simulator-sha256"]);
            string exportPin = options["--export-sha256"];
            string expectedPin = options["--expected-sha256"];
            var pair = Open(CpuWindowInspectCommand.ReadPinnedJson(options["--export"], exportPin, 8 * 1024 * 1024, default),
                exportPin, CpuWindowInspectCommand.ReadPinnedJson(options["--expected"], expectedPin, (prepare ? 8 : 16) * 1024 * 1024, default));
            if (prepare)
            {
                Console.WriteLine(JsonSerializer.Serialize(ClockedParityExecution.Prepare(pair, exportPin, expectedPin),
                    JsonSerializerOptions.Web));
                return 0;
            }
            if (FixedPointParity.IsExport(pair.Export))
                throw new InvalidDataException("Fixed-point parity requires an audited paired receipt.");
            string simulator = options["--simulator-sha256"];
            if (!ExternalSimulationDigests.IsSha256(simulator))
                throw new InvalidDataException("Expected a lowercase simulator SHA-256.");
            Capture Observe(string backend, string rtlField)
            {
                var bytes = CpuWindowInspectCommand.ReadPinnedJson(options["--" + backend],
                    options["--" + backend + "-sha256"], 16 * 1024 * 1024, default);
                var capture = JsonSerializer.Deserialize<Capture>(bytes, Strict)
                    ?? throw new InvalidDataException("Missing capture.");
                if (capture.Schema != "circuitweave.clocked-capture/v1" || capture.ExportSha256 != exportPin ||
                    capture.ExpectedSha256 != expectedPin || capture.ModuleName != pair.Module.Name ||
                    capture.ClockPort != pair.Clock || capture.Sampling != "post-rising" || capture.Backend != backend ||
                    capture.RtlSha256 != pair.Export.GetProperty(rtlField).GetString() || capture.SimulatorSha256 != simulator ||
                    capture.RunId == Guid.Empty || capture.ExitCode != 0 || capture.Truncated)
                    throw new InvalidDataException("Incomplete or mismatched " + backend + " capture.");
                return capture;
            }

            var native = Observe("native", "rtlSha256");
            var circt = Observe("circt", "systemVerilogSha256");
            if (native.RunId == circt.RunId)
                throw new InvalidDataException("Expected separate simulator runs.");
            int edgeCount = ClockedParityEdges.Compare(pair.Edges, native.Edges, circt.Edges,
                pair.Clock, pair.Reset, pair.InputWidths, pair.Outputs);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.clocked-parity-inspection/v1", status = "CandidateOnly",
                pair.Invocation, pair.Module.Name, exportSha256 = exportPin, expectedSha256 = expectedPin,
                nativeCaptureSha256 = options["--native-sha256"], circtCaptureSha256 = options["--circt-sha256"],
                nativeRunId = native.RunId, circtRunId = circt.RunId, simulatorSha256 = simulator,
                nativeRtlSha256 = native.RtlSha256, circtRtlSha256 = circt.RtlSha256,
                edgeCount, matchedOutputs = pair.Outputs.Length, observation = "Matched",
                publication = "NotRun", qualification = "NotRun"
            }, JsonSerializerOptions.Web));
            return 0;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or
            JsonException or FormatException or ArgumentException or InvalidOperationException or KeyNotFoundException or
            OverflowException or CirctScalarCandidateException)
        {
            Console.Error.WriteLine("FG14-CLOCKED-PARITY: " + ex.Message);
            return 1;
        }
    }
}
