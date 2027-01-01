using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Cold-reopen both pinned guarded RAM designs and regenerate native SV and CIRCT MLIR.</summary>
internal static class GuardedRamCirctInspectCommand
{
    private const int MaximumReportBytes = 16 * 1024 * 1024;
    private const int MaximumArtifactBytes = 8 * 1024 * 1024;

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException(reason);
    }

    private static string Text(JsonElement element, string name, int maximum = 4096)
    {
        string? value = element.GetProperty(name).GetString();
        Require(value is { Length: > 0 } && Encoding.UTF8.GetByteCount(value) <= maximum, "Invalid " + name + ".");
        return value;
    }

    private static string Digest(JsonElement element, string name)
    {
        string value = Text(element, name, 64);
        Require(ExternalSimulationDigests.IsSha256(value), "Invalid " + name + ".");
        return value;
    }

    private static byte[] Bytes(JsonElement element, string name)
    {
        byte[] value = element.GetProperty(name).GetBytesFromBase64();
        Require(value.Length is > 0 and <= MaximumArtifactBytes, "Invalid " + name + " size.");
        return value;
    }

    private static void Unique(JsonElement element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                Require(names.Add(property.Name), "Duplicate report property.");
                Unique(property.Value, token);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) Unique(item, token);
    }

    internal sealed record Side(Guid Invocation, string Architecture, string HwirCheckpoint,
        string Hwir, string Rtl, string MlirSha, string MlirText, IReadOnlyList<HwPortContract> Ports, HwValidatedDesign Design);
    internal sealed record Prepared(string RequestSha256, string SnapshotSha256, string BirCheckpointSha256, string BirSha256,
        Side Shared, Side Separate);

    internal static void ValidateSvBundle(JsonElement bundle, Prepared report, string mlirReportSha256,
        string pairPin, string vectorsPin, CancellationToken token)
    {
        Unique(bundle, token);
        Require(ExternalSimulationDigests.IsSha256(mlirReportSha256) &&
            ExternalSimulationDigests.IsSha256(pairPin) && ExternalSimulationDigests.IsSha256(vectorsPin),
            "Invalid guarded bundle context.");
        string[] fields = ["schema", "status", "mlirReportSha256", "pinsSha256", "vectorsSha256",
            "requestSha256", "snapshotSha256", "producerImageSha256", "producerSourceSnapshotSha256",
            "shared", "separate", "rtlSimulation", "publication"];
        Require(bundle.ValueKind == JsonValueKind.Object &&
            bundle.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(fields) &&
            Text(bundle, "schema") == "circuitweave.ram-guarded-pair-circt-sv/v1" &&
            Text(bundle, "status") == "CandidateOnly" && Text(bundle, "rtlSimulation") == "NotRun" &&
            Text(bundle, "publication") == "NotRun" && Digest(bundle, "mlirReportSha256") == mlirReportSha256 &&
            Digest(bundle, "pinsSha256") == pairPin && Digest(bundle, "vectorsSha256") == vectorsPin &&
            Digest(bundle, "requestSha256") == report.RequestSha256 &&
            Digest(bundle, "snapshotSha256") == report.SnapshotSha256, "Guarded SV bundle scope or lineage differs.");
        string image = Digest(bundle, "producerImageSha256");
        string source = Digest(bundle, "producerSourceSnapshotSha256");

        (string Directory, string Tool, Guid Invocation) Open(string name, Side side)
        {
            token.ThrowIfCancellationRequested();
            var export = bundle.GetProperty(name);
            var context = export.GetProperty("guardedRam");
            string[] contextFields = ["schema", "side", "mlirReportSha256", "pairPinsSha256", "vectorsSha256"];
            Require(context.ValueKind == JsonValueKind.Object &&
                context.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(contextFields) &&
                Text(context, "schema") == "circuitweave.ram-guarded-circt-context/v1" &&
                Text(context, "side") == name && Digest(context, "mlirReportSha256") == mlirReportSha256 &&
                Digest(context, "pairPinsSha256") == pairPin && Digest(context, "vectorsSha256") == vectorsPin &&
                Text(export, "schema") == "circuitweave.clocked-circt-sv-result/v2" &&
                Digest(export, "requestSha256") == report.RequestSha256 &&
                Digest(export, "snapshotSha256") == report.SnapshotSha256 &&
                Digest(export, "producerImageSha256") == image &&
                Digest(export, "producerSourceSnapshotSha256") == source &&
                Digest(export, "hwirSha256") == side.Hwir && Digest(export, "rtlSha256") == side.Rtl &&
                Digest(export, "mlirSha256") == side.MlirSha && Text(export, "mlirText", MaximumArtifactBytes) == side.MlirText,
                "Guarded SV side differs from its reopened MLIR report.");
            _ = ClockedParityExport.Open(export);
            token.ThrowIfCancellationRequested();
            Guid invocation = export.GetProperty("invocation").GetGuid();
            Require(invocation != Guid.Empty, "Missing guarded export invocation.");
            return (Text(export, "firtoolWorkingDirectory"), Text(export, "firtoolPath"), invocation);
        }

        var shared = Open("shared", report.Shared);
        var separate = Open("separate", report.Separate);
        Require(shared.Directory != separate.Directory && shared.Invocation != separate.Invocation && shared.Tool == separate.Tool,
            "Expected distinct export invocations and working directories using the same qualified firtool path.");
    }

    internal static Prepared OpenReport(byte[] reportBytes, byte[] pairPinsBytes, string pairPin, string vectorsPin,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Require(reportBytes.Length is > 0 and <= MaximumReportBytes &&
            pairPinsBytes.Length is > 0 and <= 32 * 1024 &&
            ExternalSimulationDigests.IsSha256(pairPin) && ExternalSimulationDigests.IsSha256(vectorsPin) &&
            ExternalSimulationDigests.Sha256(pairPinsBytes) == pairPin, "Invalid report or pair bytes.");
            var pair = JsonSerializer.Deserialize<JsonElement>(pairPinsBytes, ClockedParityCommand.Strict);
            Unique(pair, token);
            Require(Text(pair, "schema") == "circuitweave.ram-guarded-pair-pins/v1", "Unexpected pair pins schema.");
            var report = JsonSerializer.Deserialize<JsonElement>(reportBytes, ClockedParityCommand.Strict);
            Unique(report, token);
            Require(Text(report, "schema") == "circuitweave.ram-guarded-pair-circt-mlir/v1" &&
                Text(report, "status") == "CandidateOnly" && Text(report, "circtSv") == "NotRun" &&
                Text(report, "rtlSimulation") == "NotRun" && Text(report, "publication") == "NotRun" &&
                Digest(report, "pinsSha256") == pairPin && Digest(report, "vectorsSha256") == vectorsPin,
                "Unexpected guarded CIRCT report or input pins.");
            foreach (string pin in new[] { "requestSha256", "snapshotSha256", "birCheckpointSha256", "birSha256" })
                Require(Digest(report, pin) == Digest(pair, pin), "Report differs from independently pinned " + pin + ".");

            Side Open(string name)
            {
                token.ThrowIfCancellationRequested();
                var side = report.GetProperty(name);
                var pins = side.GetProperty("pins");
                var pairSide = pair.GetProperty(name);
                foreach (string key in new[] { "architectureCheckpointSha256", "hwirCheckpointSha256", "hwirSha256", "rtlSha256" })
                    Require(Digest(pins, key) == Digest(pairSide, key), "Physical side differs from independently pinned " + key + ".");
                Guid invocation = side.GetProperty("invocation").GetGuid();
                string architecture = Digest(pins, "architectureCheckpointSha256");
                string hwirCheckpoint = Digest(pins, "hwirCheckpointSha256");
                string hwirSha = Digest(pins, "hwirSha256"), rtlSha = Digest(pins, "rtlSha256");
                byte[] hwir = Bytes(side, "hwirBytes"), rtl = Bytes(side, "nativeRtlBytes");
                Require(invocation != Guid.Empty && ExternalSimulationDigests.Sha256(hwir) == hwirSha &&
                    ExternalSimulationDigests.Sha256(rtl) == rtlSha, "Physical side pins differ.");
                var codec = new CanonicalHwirSerializer();
                HwDesign design = codec.Deserialize(hwir);
                HwValidationResult check = new FailClosedHardwareIrValidator().Validate(design, token);
                Require(check.Accepted && check.Validated is not null &&
                    design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm &&
                    design.Modules is [var module] && module.Contract is not null,
                    "Expected a validated transaction FSM module.");
                HwValidatedDesign validated = check.Validated!;
                Require(validated.CanonicalDigest == Digest(side, "canonicalDigest") &&
                    codec.Serialize(validated).AsSpan().SequenceEqual(hwir), "Canonical HWIR differs.");
                HwModule original = design.Modules.Single();
                var remaining = original.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
                var order = side.GetProperty("portOrder");
                Require(order.ValueKind == JsonValueKind.Array && order.GetArrayLength() == remaining.Count,
                    "Invalid native port order.");
                List<HwPortContract> ports = [];
                foreach (var entry in order.EnumerateArray())
                {
                    string? port = entry.GetString();
                    Require(port is not null && remaining.Remove(port, out _), "Unknown or duplicate port.");
                    ports.Add(original.Ports.Single(p => p.Name == port));
                }
                Require(remaining.Count == 0, "Incomplete native port order.");
                HwModule reordered = original with { Ports = ports, Contract = original.Contract! with { Ports = ports } };
                validated = validated with { Design = design with { Modules = [reordered] } };
                byte[] native = Encoding.UTF8.GetBytes(new ClockedRegisterSystemVerilogEmitter()
                    .Emit(validated).ReplaceLineEndings("\n"));
                Require(native.AsSpan().SequenceEqual(rtl), "Recomputed native SV differs.");
                HardwareMlirModule mlir = new CirctMlirLowerer().LowerToMlir(validated,
                    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()), token);
                string text = Text(side, "mlirText", MaximumArtifactBytes);
                string mlirSha = Digest(side, "mlirSha256");
                Require(ExternalSimulationDigests.Sha256(Encoding.UTF8.GetBytes(text)) == mlirSha &&
                    mlir.Text == text && mlir.ContentDigest == mlirSha, "Recomputed MLIR differs.");
                return new(invocation, architecture, hwirCheckpoint, hwirSha, rtlSha, mlirSha, text, ports, validated);
            }

        var shared = Open("shared");
        var separate = Open("separate");
        Require(shared.Invocation != separate.Invocation && shared.Architecture != separate.Architecture &&
            shared.HwirCheckpoint != separate.HwirCheckpoint && shared.Hwir != separate.Hwir &&
            shared.Rtl != separate.Rtl && shared.MlirSha != separate.MlirSha, "Physical sides must differ.");
        token.ThrowIfCancellationRequested();
            return new(Digest(report, "requestSha256"), Digest(report, "snapshotSha256"), 
                Digest(report, "birCheckpointSha256"), Digest(report, "birSha256"), shared, separate);
    }

    internal static int Run(string[] args)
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
            CancellationToken token = cancellation.Token;
            bool svExport = args.Contains("--sv-export", StringComparer.Ordinal) ||
                args.Contains("--sv-export-sha256", StringComparer.Ordinal);
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false,
                svExport ? ["--report", "--pair-pins", "--sv-export"] : ["--report", "--pair-pins"], ["--vectors-sha256"]);
            string pairPin = options["--pair-pins-sha256"], vectorsPin = options["--vectors-sha256"];
            Require(ExternalSimulationDigests.IsSha256(pairPin) && ExternalSimulationDigests.IsSha256(vectorsPin),
                "Invalid independent pair or vector pin.");
            byte[] reportBytes = CpuWindowInspectCommand.ReadPinnedJson(
                options["--report"], options["--report-sha256"], MaximumReportBytes, token);
            byte[] pairPinsBytes = CpuWindowInspectCommand.ReadPinnedJson(
                options["--pair-pins"], pairPin, 32 * 1024, token);
            Prepared prepared = OpenReport(reportBytes, pairPinsBytes, pairPin, vectorsPin, token);
            if (svExport)
            {
                var bundle = JsonSerializer.Deserialize<JsonElement>(CpuWindowInspectCommand.ReadPinnedJson(
                    options["--sv-export"], options["--sv-export-sha256"], MaximumReportBytes, token), ClockedParityCommand.Strict);
                ValidateSvBundle(bundle, prepared, options["--report-sha256"], pairPin, vectorsPin, token);
            }
            token.ThrowIfCancellationRequested();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-guarded-pair-circt-mlir-inspection/v1",
                status = "CandidateOnly", reportSha256 = options["--report-sha256"],
                pinsSha256 = pairPin, vectorsSha256 = vectorsPin,
                nativeRtl = "Matched", mlir = "Matched", circtSv = svExport ? "Audited" : "NotRun",
                rtlSimulation = "NotRun", publication = "NotRun"
            }, JsonSerializerOptions.Web));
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
            Console.Error.WriteLine("FG14-GUARDED-CIRCT: " + ex.Message);
            return 1;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }
}
