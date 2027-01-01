using System.Text;
using System.Text.Json;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Bind independently pinned EXT03 observations to both exact guarded RAM RTL plans.</summary>
internal static class GuardedRamRtlInspectCommand
{
    internal const int MaximumPlanBytes = 16 * 1024 * 1024;
    internal const int MaximumRtlBytes = 8 * 1024 * 1024;
    internal const int MaximumCaptureBytes = 16 * 1024 * 1024;

    internal sealed record HostProfile(string Schema, string PlanSha256, string Workspace,
        string IverilogPath, ExternalSimulationToolPin Iverilog, string VvpPath, ExternalSimulationToolPin Vvp);

    private sealed record Simulation(string Top, byte[] RtlBytes, string RtlSha256, string PlanSha256,
        string ClockSha256, string HarnessSha256, string DriverSha256, int SampleCount, ExternalSimulationScenario Scenario);

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool accepted, string reason)
    {
        if (!accepted) throw new InvalidDataException(reason);
    }

    private static bool IsNonRootLinuxPath(string path) =>
        ClockedParityObservation.CanonicalLinuxPath(path) && path != "/";

    internal sealed record Side(Guid Invocation, ExternalSimulationRequest Request);
    internal sealed record Prepared(HostProfile Host, Side Shared, Side Separate);

    internal static Prepared Prepare(string planPath, string planPin, string vectorsPath, string vectorsPin,
        string hostPath, string hostPin, CancellationToken token)
    {
        var host = JsonSerializer.Deserialize<HostProfile>(CpuWindowInspectCommand.ReadPinnedJson(
            hostPath, hostPin, ClockedParityReceipt.HostProfileBytes, token), ClockedParityCommand.Strict)
            ?? throw new InvalidDataException("Missing Host profile.");
        Require(host.Schema == "circuitweave.ram-guarded-rtl-host/v1" && host.PlanSha256 == planPin &&
            IsNonRootLinuxPath(host.Workspace) && IsNonRootLinuxPath(host.IverilogPath) &&
            IsNonRootLinuxPath(host.VvpPath) && host.IverilogPath != host.VvpPath, "Host approval differs from the plan.");
        ClockedParityReceipt.RequireTool(host.Iverilog, "iverilog");
        ClockedParityReceipt.RequireTool(host.Vvp, "vvp");

        var plan = JsonSerializer.Deserialize<JsonElement>(CpuWindowInspectCommand.ReadPinnedJson(
            planPath, planPin, MaximumPlanBytes, token), ClockedParityCommand.Strict);
        Require(plan.GetProperty("schema").GetString() == "circuitweave.ram-guarded-pair-rtl-plan/v1" &&
            plan.GetProperty("status").GetString() == "CandidateOnly" &&
            plan.GetProperty("observationScope").GetString() == "return-valid" &&
            plan.GetProperty("rtlSimulation").GetString() == "NotRun" &&
            plan.GetProperty("publication").GetString() == "NotRun", "Unexpected guarded RAM plan scope.");
        foreach (string pin in new[] { "pinsSha256", "vectorsSha256", "requestSha256",
            "snapshotSha256", "birCheckpointSha256", "birSha256" })
            Require(ExternalSimulationDigests.IsSha256(plan.GetProperty(pin).GetString()), "Invalid plan lineage pin.");

        Require(plan.GetProperty("vectorsSha256").GetString() == vectorsPin, "Plan pins a different vector file.");
        var vectors = GuardedRamTrace.Decode(CpuWindowInspectCommand.ReadPinnedJson(
            vectorsPath, vectorsPin, GuardedRamTrace.MaximumBytes, token), plan.GetProperty("pinsSha256").GetString()!);

        Side Bind(string name)
        {
            token.ThrowIfCancellationRequested();
            var side = plan.GetProperty(name);
            var pin = side.GetProperty("pins");
            Guid invocation = side.GetProperty("invocation").GetGuid();
            var simulation = side.GetProperty("simulation").Deserialize<Simulation>(ClockedParityCommand.Strict)
                ?? throw new InvalidDataException("Missing simulation.");
            var scenario = simulation.Scenario;
            Require(invocation != Guid.Empty &&
                new[] { "architectureCheckpointSha256", "hwirCheckpointSha256", "hwirSha256", "rtlSha256" }.All(
                    key => ExternalSimulationDigests.IsSha256(pin.GetProperty(key).GetString())) &&
                simulation.RtlSha256 == pin.GetProperty("rtlSha256").GetString() &&
                simulation.RtlBytes is { Length: > 0 and <= MaximumRtlBytes } &&
                ExternalSimulationDigests.Sha256(simulation.RtlBytes) == simulation.RtlSha256 &&
                scenario is { Clocked: true, ClockedPair: { ResetPort: "reset", PreEdgeHandshake: false } } &&
                scenario.Vectors is { Count: >= 9 and <= 8191 } &&
                scenario.Vectors.Count == simulation.SampleCount &&
                scenario.Ports is not null &&
                scenario.Ports.Count(p => p is { Direction: ExternalSimulationDirection.Output }) == 2 &&
                scenario.Ports.Any(p => p is { Name: CircuitWeave.Contracts.HwClockedProfiles.ValidOutput,
                    Width: 1, Direction: ExternalSimulationDirection.Output }),
                "Invalid candidate, plan or registered output shape.");
            var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(simulation.Top, scenario);
            Require(simulation.PlanSha256 == ExternalSimulationDigests.PlanSha256(scenario) &&
                simulation.ClockSha256 == ExternalSimulationDigests.ClockSha256(scenario) &&
                simulation.HarnessSha256 == artifacts.HarnessSha256 &&
                simulation.DriverSha256 == artifacts.DriverSha256, "Scenario or generated artifact differs from its pin.");
            CheckSequence(scenario, vectors.Transactions, token);
            string work = host.Workspace + "/" + name;
            Require(IsNonRootLinuxPath(work + "/cw-ext03-00000000000000000000000000000000/cw_ext03_driver.py"), "Host path exceeds the approved Linux path budget.");
            return new(invocation, new ExternalSimulationRequest(simulation.RtlSha256, simulation.PlanSha256,
                simulation.Top, simulation.ClockSha256, [])
            {
                SourcePath = work + "/vectors.json", SourceSha256 = vectorsPin, RtlPath = work + "/candidate.sv",
                WorkingDirectory = work, Scenario = scenario, Iverilog = host.Iverilog, Vvp = host.Vvp
            });
        }

        var shared = Bind("shared");
        var separate = Bind("separate");
        Require(shared.Invocation != separate.Invocation && shared.Request.RtlSetDigest != separate.Request.RtlSetDigest &&
            shared.Request.Scenario!.Ports.SequenceEqual(separate.Request.Scenario!.Ports),
            "Expected two separate candidate identities and a common port interface.");
        return new(host, shared, separate);
    }

    private static void CheckSequence(ExternalSimulationScenario scenario,
        GuardedRamTrace.Transaction[] transactions, CancellationToken token)
    {
        const string validPort = CircuitWeave.Contracts.HwClockedProfiles.ValidOutput;
        var inputs = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Input &&
            p.Name != scenario.ClockedPair!.ClockPort && p.Name != "enable" && p.Name != "reset").ToArray();
        string resultPort = scenario.Ports.Single(p => p.Direction == ExternalSimulationDirection.Output && p.Name != validPort).Name;
        Require(scenario.Ports.Any(p => p is { Name: "enable", Width: 1, Direction: ExternalSimulationDirection.Input }) &&
            transactions.All(t => t.Inputs.Length == inputs.Length), "Launch input arity or enable port differs.");

        int sample = 0;
        var zeros = new ulong[inputs.Length];
        bool Edge(bool reset, bool enable, IReadOnlyList<ulong> arguments, ulong result, bool? expectedValid)
        {
            token.ThrowIfCancellationRequested();
            Require(sample < scenario.Vectors.Count, "Incomplete reset, launch, hold or completion sequence.");
            var edge = scenario.Vectors[sample];
            sample += 2;
            Require(edge.Inputs["reset"] == (reset ? "1" : "0") &&
                edge.Inputs["enable"] == (enable ? "1" : "0"), "Reset or enable differs from the transaction sequence.");
            for (int i = 0; i < inputs.Length; i++)
                Require(Convert.ToUInt64(edge.Inputs[inputs[i].Name], 16) == arguments[i],
                    "RTL stimulus differs from the independent launch or idle inputs.");
            bool valid = edge.ExpectedOutputs[validPort] == "1";
            Require((expectedValid is null || expectedValid == valid) &&
                Convert.ToUInt64(edge.ExpectedOutputs[resultPort], 16) == result,
                "Return or valid differs from the independent transaction.");
            return valid;
        }

        Edge(true, false, zeros, 0, false);
        Edge(false, true, transactions[0].Inputs, 0, false);
        Edge(true, false, zeros, 0, false);
        ulong heldResult = 0;
        foreach (var transaction in transactions)
        {
            Edge(false, true, transaction.Inputs, heldResult, false);
            bool completed;
            do
            {
                Edge(false, false, zeros, heldResult, false);
                Require(sample < scenario.Vectors.Count, "Missing transaction completion.");
                bool completing = scenario.Vectors[sample].ExpectedOutputs[validPort] == "1";
                completed = Edge(false, true, zeros, completing ? transaction.ResultBits : heldResult, null);
            } while (!completed);
            heldResult = transaction.ResultBits;
            Edge(false, false, zeros, heldResult, true);
        }
        Require(sample == scenario.Vectors.Count + 1, "Extra samples follow the last transaction.");
    }

    internal static (int Shared, int Separate) ValidateCaptures(Prepared pair, ExternalSimulationObservation sharedCapture,
        ExternalSimulationObservation separateCapture, CancellationToken token)
    {
        int sharedEdges = ClockedParityObservation.ReplaySingle(pair.Shared.Request, sharedCapture, pair.Host.IverilogPath, pair.Host.VvpPath);
        token.ThrowIfCancellationRequested();
        int separateEdges = ClockedParityObservation.ReplaySingle(pair.Separate.Request, separateCapture, pair.Host.IverilogPath, pair.Host.VvpPath);
        Require(sharedCapture.ToolInvocationSha256 != separateCapture.ToolInvocationSha256 &&
            sharedCapture.Steps.Concat(separateCapture.Steps).Select(s => s.InvocationSha256)
                .Distinct(StringComparer.Ordinal).Count() == 8,
            "Expected two distinct simulator runs.");
        return (sharedEdges, separateEdges);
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
            var token = cancellation.Token;
            bool inspect = args[1] == "inspect-guarded-ram-rtl";
            string[] files = inspect
                ? ["--plan", "--vectors", "--host-profile", "--shared-capture", "--separate-capture"]
                : ["--plan", "--vectors", "--host-profile"];
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false, files, []);
            T Read<T>(string option, int limit) where T : class =>
                JsonSerializer.Deserialize<T>(CpuWindowInspectCommand.ReadPinnedJson(
                    options[option], options[option + "-sha256"], limit, token), ClockedParityCommand.Strict)
                ?? throw new InvalidDataException("Missing " + option + ".");

            string planPin = options["--plan-sha256"];
            string hostPin = options["--host-profile-sha256"];
            var pair = Prepare(options["--plan"], planPin, options["--vectors"], options["--vectors-sha256"],
                options["--host-profile"], hostPin, token);
            var (shared, separate) = (pair.Shared, pair.Separate);
            if (!inspect)
            {
                using var buffer = new BoundedCaptureStream(MaximumPlanBytes, token);
                JsonSerializer.Serialize(buffer, new
                {
                    schema = "circuitweave.ram-guarded-rtl-preparation/v1", status = "CandidateOnly",
                    planSha256 = planPin, hostProfileSha256 = hostPin, observationScope = "return-valid",
                    shared = shared.Request, separate = separate.Request, rtlSimulation = "NotRun"
                }, JsonSerializerOptions.Web);
                token.ThrowIfCancellationRequested();
                Console.WriteLine(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length)));
                return 0;
            }

            var sharedCapture = Read<ExternalSimulationObservation>("--shared-capture", MaximumCaptureBytes);
            var separateCapture = Read<ExternalSimulationObservation>("--separate-capture", MaximumCaptureBytes);
            var (sharedEdges, separateEdges) = ValidateCaptures(pair, sharedCapture, separateCapture, token);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-guarded-rtl-inspection/v1", status = "CandidateOnly",
                planSha256 = planPin, hostProfileSha256 = hostPin, observationScope = "return-valid",
                sharedCaptureSha256 = options["--shared-capture-sha256"],
                separateCaptureSha256 = options["--separate-capture-sha256"],
                shared = new { shared.Invocation, shared.Request.RtlSetDigest, edges = sharedEdges, sharedCapture.ToolInvocationSha256 },
                separate = new { separate.Invocation, separate.Request.RtlSetDigest, edges = separateEdges, separateCapture.ToolInvocationSha256 },
                observation = "Matched", internalWrites = "NotRun", publication = "NotRun", qualification = "NotRun"
            }, JsonSerializerOptions.Web));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or
            FormatException or OverflowException)
        {
            Console.Error.WriteLine("FG14-GUARDED-RTL: " + ex.Message);
            return 1;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }
}
