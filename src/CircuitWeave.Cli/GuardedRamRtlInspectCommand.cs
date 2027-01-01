using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;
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
        string ClockSha256, string HarnessSha256, string DriverSha256, int SampleCount, ExternalSimulationScenario Scenario,
        int? NativeRtlBytesLength = null);

    private sealed record WriteProbe(int Bank, int Cells);

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool accepted, string reason)
    {
        if (!accepted) throw new InvalidDataException(reason);
    }

    private static bool IsNonRootLinuxPath(string path) =>
        ClockedParityObservation.CanonicalLinuxPath(path) && path != "/";

    internal sealed record Side(Guid Invocation, ExternalSimulationRequest Request, byte[]? ResetBank = null);
    internal sealed record Prepared(HostProfile Host, Side Shared, Side Separate, bool WriteProbe = false, int? Bank = null,
        bool StateProbe = false, bool IntentProbe = false)
    {
        internal string ObservationScope => IntentProbe ? "return-valid-write-intent-state-probe" :
            StateProbe ? "return-valid-write-state-probe" : WriteProbe ? "return-valid-write-probe" : "return-valid";
    }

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
        string? schema = plan.GetProperty("schema").GetString();
        bool intentProbe = schema == "circuitweave.ram-guarded-pair-write-probe-plan/v3";
        bool stateProbe = intentProbe || schema == "circuitweave.ram-guarded-pair-write-probe-plan/v2";
        bool writeProbe = stateProbe || schema == "circuitweave.ram-guarded-pair-write-probe-plan/v1";
        WriteProbe? probe = null;
        if (writeProbe)
        {
            int bank = plan.GetProperty("probeBank").GetInt32(), cells = plan.GetProperty("probeCells").GetInt32();
            Require(bank >= 0 && cells is >= 1 and <= 16, "Invalid guarded write probe bounds.");
            probe = new(bank, cells);
        }
        Require((writeProbe || schema == "circuitweave.ram-guarded-pair-rtl-plan/v1") &&
            plan.GetProperty("status").GetString() == "CandidateOnly" &&
            plan.GetProperty("observationScope").GetString() == (intentProbe ? "return-valid-write-intent-state-probe" : stateProbe ? "return-valid-write-state-probe" : writeProbe ? "return-valid-write-probe" : "return-valid") &&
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
                simulation.RtlBytes is { Length: > 0 and <= MaximumRtlBytes } &&
                ExternalSimulationDigests.Sha256(simulation.RtlBytes) == simulation.RtlSha256 &&
                scenario is { Clocked: true, ClockedPair: { ResetPort: "reset", PreEdgeHandshake: false } } &&
                scenario.Vectors is { Count: >= 9 and <= 8191 } &&
                scenario.Vectors.Count == simulation.SampleCount &&
                scenario.Ports is { } ports && ports.All(p => p is not null) &&
                scenario.Ports.Count(p => p is { Direction: ExternalSimulationDirection.Output }) ==
                    2 + (probe is null ? 0 : (probe.Cells + 5) / 6) + (intentProbe ? 1 : 0) &&
                scenario.Ports.Any(p => p is { Name: CircuitWeave.Contracts.HwClockedProfiles.ValidOutput,
                    Width: 1, Direction: ExternalSimulationDirection.Output }),
                "Invalid candidate, plan or registered output shape.");
            string nativeSha = pin.GetProperty("rtlSha256").GetString()!;
            byte[]? resetBank = null;
            if (probe is null)
                Require(simulation.NativeRtlBytesLength is null && simulation.RtlSha256 == nativeSha, "Native RTL differs.");
            else
            {
                Require(simulation.Top == "cw_guarded_ram_probe" &&
                    simulation.NativeRtlBytesLength is int length && length > 0 && length < simulation.RtlBytes.Length,
                    "Invalid probe wrapper or native RTL length.");
                int nativeLength = simulation.NativeRtlBytesLength!.Value;
                Require(Convert.ToHexStringLower(SHA256.HashData(simulation.RtlBytes.AsSpan(0, nativeLength))) == nativeSha,
                    "Probe wrapper does not retain the pinned native RTL.");
                for (int chunk = 0; chunk < (probe.Cells + 5) / 6; chunk++)
                    Require(scenario.Ports.Any(p => p.Direction == ExternalSimulationDirection.Output &&
                        p.Name == GuardedRamWriteProbe.PortName(chunk) && p.Width == 10 * Math.Min(6, probe.Cells - 6 * chunk)),
                        "Invalid write probe port.");
                byte[] hwir = side.GetProperty("hwirBytes").GetBytesFromBase64();
                Require(hwir.Length is > 0 and <= MaximumRtlBytes &&
                    ExternalSimulationDigests.Sha256(hwir) == pin.GetProperty("hwirSha256").GetString(),
                    "Probe HWIR differs from its side pin.");
                var codec = new CanonicalHwirSerializer();
                HwDesign design = codec.Deserialize(hwir);
                HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(design, token);
                Require(validation.Accepted && validation.Validated is { TransactionFsm: { } timing } &&
                    timing.ClockPort == scenario.ClockedPair!.ClockPort && timing.EnablePort == "enable" &&
                    codec.Serialize(validation.Validated).AsSpan().SequenceEqual(hwir) &&
                    design.Modules is [var original] && original.Contract is not null,
                    "Probe HWIR is not a canonical single validated module.");
                HwModule module = design.Modules.Single();
                var byName = module.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
                var probeNames = Enumerable.Range(0, (probe.Cells + 5) / 6)
                    .Select(GuardedRamWriteProbe.PortName).ToHashSet(StringComparer.Ordinal);
                if (intentProbe)
                {
                    Require(scenario.Ports.Any(p => p is { Name: "cw_write_intent", Width: 14, Direction: ExternalSimulationDirection.Output }),
                        "Invalid pre-edge write intent port.");
                    probeNames.Add("cw_write_intent");
                }
                List<CircuitWeave.Contracts.HwPortContract> ordered = [];
                foreach (var port in scenario.Ports.Where(p => !probeNames.Contains(p.Name)))
                {
                    Require(byName.Remove(port.Name, out var nativePort), "Unknown or repeated native port.");
                    Require(nativePort.Type.Width == port.Width && nativePort.Direction ==
                        (port.Direction == ExternalSimulationDirection.Input
                            ? CircuitWeave.Contracts.HwPortDirection.Input : CircuitWeave.Contracts.HwPortDirection.Output),
                        "Native port width or direction differs.");
                    ordered.Add(nativePort);
                }
                Require(byName.Count == 0, "Incomplete native port interface.");
                HwModule reordered = module with { Ports = ordered, Contract = module.Contract! with { Ports = ordered } };
                HwValidatedDesign validated = validation.Validated! with { Design = design with { Modules = [reordered] } };
                byte[] native = Encoding.UTF8.GetBytes(new ClockedRegisterSystemVerilogEmitter().Emit(validated).ReplaceLineEndings("\n"));
                Require(native.AsSpan().SequenceEqual(simulation.RtlBytes.AsSpan(0, nativeLength)) &&
                    GuardedRamWriteProbe.Create(reordered, native, probe.Bank, probe.Cells, stateProbe, intentProbe).Rtl.AsSpan()
                        .SequenceEqual(simulation.RtlBytes),
                    "Rebuilt native RTL or write-probe wrapper differs.");
                var registers = module.Nodes.OfType<HwRegisterNode>().ToDictionary(r => r.Id, StringComparer.Ordinal);
                resetBank = new byte[probe.Cells];
                for (int cell = 0; cell < resetBank.Length; cell++)
                {
                    string id = FormattableString.Invariant($"cw_mem_{probe.Bank}_{cell}");
                    resetBank[cell] = Convert.ToByte(registers[id].Reset!.Value, 2);
                }
            }
            var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(simulation.Top, scenario);
            Require(simulation.PlanSha256 == ExternalSimulationDigests.PlanSha256(scenario) &&
                simulation.ClockSha256 == ExternalSimulationDigests.ClockSha256(scenario) &&
                simulation.HarnessSha256 == artifacts.HarnessSha256 &&
                simulation.DriverSha256 == artifacts.DriverSha256, "Scenario or generated artifact differs from its pin.");
            CheckSequence(scenario, vectors.Transactions, probe, token, stateProbe ? resetBank : null, intentProbe);
            string work = host.Workspace + "/" + name;
            Require(IsNonRootLinuxPath(work + "/cw-ext03-00000000000000000000000000000000/cw_ext03_driver.py"), "Host path exceeds the approved Linux path budget.");
            return new(invocation, new ExternalSimulationRequest(simulation.RtlSha256, simulation.PlanSha256,
                simulation.Top, simulation.ClockSha256, [])
            {
                SourcePath = work + "/vectors.json", SourceSha256 = vectorsPin, RtlPath = work + "/candidate.sv",
                WorkingDirectory = work, Scenario = scenario, Iverilog = host.Iverilog, Vvp = host.Vvp
            }, resetBank);
        }

        var shared = Bind("shared");
        var separate = Bind("separate");
        Require(shared.Invocation != separate.Invocation && shared.Request.RtlSetDigest != separate.Request.RtlSetDigest &&
            shared.Request.Scenario!.Ports.SequenceEqual(separate.Request.Scenario!.Ports),
            "Expected two separate candidate identities and a common port interface.");
        if (stateProbe) Require(shared.ResetBank!.AsSpan().SequenceEqual(separate.ResetBank), "Probe reset banks differ.");
        return new(host, shared, separate, writeProbe, probe?.Bank, stateProbe, intentProbe);
    }

    private static void CheckSequence(ExternalSimulationScenario scenario,
        GuardedRamTrace.Transaction[] transactions, WriteProbe? probe, CancellationToken token, byte[]? resetBank, bool intentProbe)
    {
        const string validPort = CircuitWeave.Contracts.HwClockedProfiles.ValidOutput;
        var inputs = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Input &&
            p.Name != scenario.ClockedPair!.ClockPort && p.Name != "enable" && p.Name != "reset").ToArray();
        var probeNames = Enumerable.Range(0, probe is null ? 0 : (probe.Cells + 5) / 6)
            .Select(GuardedRamWriteProbe.PortName).ToHashSet(StringComparer.Ordinal);
        if (intentProbe) probeNames.Add("cw_write_intent");
        var resultPorts = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Output &&
            p.Name != validPort && !probeNames.Contains(p.Name)).ToArray();
        if (resultPorts is not [var result])
            throw new InvalidDataException("Expected one native result port alongside valid and the generated write probes.");
        string resultPort = result.Name;
        Require(scenario.Ports.Any(p => p is { Name: "enable", Width: 1, Direction: ExternalSimulationDirection.Input }) &&
            transactions.All(t => t.Inputs.Length == inputs.Length), "Launch input arity or enable port differs.");

        int sample = 0;
        var zeros = new ulong[inputs.Length];
        Queue<GuardedRamTrace.Store> pending = new();
        int observedWrites = 0;
        byte[]? state = resetBank?.ToArray();
        bool Edge(bool reset, bool enable, IReadOnlyList<ulong> arguments, ulong result, bool? expectedValid,
            bool allowWrite = false)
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
            if (probe is not null)
            {
                var events = DecodeWriteProbe(edge.ExpectedOutputs, probe.Cells, state is not null);
                if (state is not null && reset) resetBank!.CopyTo(state, 0);
                Require(events.Count <= 1, "Duplicate or simultaneous guarded writes on the selected bank.");
                if (intentProbe)
                {
                    ulong actual = Convert.ToUInt64(edge.ExpectedOutputs["cw_write_intent"], 16);
                    ulong expectedIntent = events.Count == 0 ? 0 : 4096UL | ((ulong)events[0].Cell << 8) | (uint)events[0].Data;
                    Require(actual == expectedIntent, "Registered pre-edge write intent differs from the accepted event and Q.");
                }
                if (events.Count != 0)
                {
                    Require(allowWrite && pending.Count != 0, "Unexpected guarded write event.");
                    var expected = pending.Dequeue();
                    Require(events[0].Cell == expected.Address && events[0].Data == expected.Data,
                        "Guarded write event differs from the independent store.");
                    if (state is not null) state[expected.Address] = (byte)expected.Data;
                    observedWrites++;
                }
                if (state is not null)
                    for (int cell = 0; cell < state.Length; cell++)
                    {
                        ulong packed = Convert.ToUInt64(edge.ExpectedOutputs[GuardedRamWriteProbe.PortName(cell / 6)], 16);
                        Require(((packed >> (10 * (cell % 6))) & 255) == state[cell], "Post-edge bank state differs.");
                    }
            }
            return valid;
        }

        Edge(true, false, zeros, 0, false);
        Edge(false, true, transactions[0].Inputs, 0, false);
        Edge(true, false, zeros, 0, false);
        ulong heldResult = 0;
        foreach (var transaction in transactions)
        {
            if (probe is not null)
            {
                var groups = transaction.Writes.Where(w => w.Bank == probe.Bank).GroupBy(w => w.Step).ToArray();
                Require(groups.All(g => g.Key > 0 && g.Count() == 1) &&
                    groups.Select(g => g.Key).SequenceEqual(groups.Select(g => g.Key).Order()),
                    "Selected-bank writes must be source-ordered with one store per step.");
                foreach (var group in groups)
                {
                    var store = group.Single();
                    Require(store.Address >= 0 && store.Address < probe.Cells && store.Data is >= 0 and <= 255,
                        "Selected-bank write exceeds the probe range.");
                    pending.Enqueue(store);
                }
            }
            Edge(false, true, transaction.Inputs, heldResult, false);
            bool completed;
            do
            {
                Edge(false, false, zeros, heldResult, false);
                Require(sample < scenario.Vectors.Count, "Missing transaction completion.");
                bool completing = scenario.Vectors[sample].ExpectedOutputs[validPort] == "1";
                completed = Edge(false, true, zeros, completing ? transaction.ResultBits : heldResult, null, allowWrite: true);
            } while (!completed);
            Require(pending.Count == 0, "Missing selected-bank write event before completion.");
            heldResult = transaction.ResultBits;
            Edge(false, false, zeros, heldResult, true);
        }
        if (probe is not null) Require(observedWrites > 0, "The write probe did not observe a selected-bank store.");
        Require(sample == scenario.Vectors.Count + 1, "Extra samples follow the last transaction.");
    }

    // Each registered ten-bit cell field contains data [7:0], event [8]
    // and duplicate [9]. Zero is the only encoding for an inactive cell.
    internal static List<(int Cell, int Data)> DecodeWriteProbe(
        IReadOnlyDictionary<string, string> outputs, int cells, bool stateProbe = false)
    {
        var events = new List<(int Cell, int Data)>();
        for (int chunk = 0; chunk < (cells + 5) / 6; chunk++)
        {
            int count = Math.Min(6, cells - 6 * chunk);
            ulong packed = Convert.ToUInt64(outputs[GuardedRamWriteProbe.PortName(chunk)], 16);
            Require((packed >> (10 * count)) == 0, "Write probe exceeds the declared width.");
            for (int i = 0; i < count; i++)
            {
                int field = (int)((packed >> (10 * i)) & 1023);
                Require((field & 512) == 0, "Duplicate write probe event.");
                if ((field & 256) == 0) Require(stateProbe || field == 0, "Inactive write probe contains data.");
                else events.Add((6 * chunk + i, field & 255));
            }
        }
        return events;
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
                  planSha256 = planPin, hostProfileSha256 = hostPin, observationScope = pair.ObservationScope,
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
            var report = JsonSerializer.SerializeToNode(new
            {
                schema = "circuitweave.ram-guarded-rtl-inspection/v1", status = "CandidateOnly",
                planSha256 = planPin, hostProfileSha256 = hostPin, observationScope = pair.ObservationScope,
                sharedCaptureSha256 = options["--shared-capture-sha256"],
                separateCaptureSha256 = options["--separate-capture-sha256"],
                shared = new { shared.Invocation, shared.Request.RtlSetDigest, edges = sharedEdges, sharedCapture.ToolInvocationSha256 },
                separate = new { separate.Invocation, separate.Request.RtlSetDigest, edges = separateEdges, separateCapture.ToolInvocationSha256 },
                observation = "Matched", internalWrites = pair.WriteProbe ? "Matched" : "NotRun",
                publication = "NotRun", qualification = "NotRun"
            }, JsonSerializerOptions.Web)!.AsObject();
            if (pair.StateProbe)
            {
                report["schema"] = pair.IntentProbe ? "circuitweave.ram-guarded-rtl-inspection/v3" : "circuitweave.ram-guarded-rtl-inspection/v2";
                report["capturedBankState"] = JsonSerializer.SerializeToNode(new
                {
                    shared = GuardedRamCapturedState.Describe(pair, shared.Request, sharedCapture, token),
                    separate = GuardedRamCapturedState.Describe(pair, separate.Request, separateCapture, token)
                }, JsonSerializerOptions.Web);
            }
            token.ThrowIfCancellationRequested();
            Console.WriteLine(report.ToJsonString(JsonSerializerOptions.Web));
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
