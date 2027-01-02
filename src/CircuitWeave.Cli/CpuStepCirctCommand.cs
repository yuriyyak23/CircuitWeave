using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>Inspect, export or cold-open one replayed live Step candidate with a pinned bus profile.</summary>
internal static class CpuStepCirctCommand
{
    private const int MaximumExportBytes = 8 * 1024 * 1024;
    private const string ContextSchema = "circuitweave.live-step-circt-context/v1";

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
            bool export = args[1] == "export-cpu-step-circt";
            bool replay = args[1] == "reopen-cpu-step-parity";
            bool reopen = replay || args[1] == "inspect-cpu-step-circt";
            string[] files = ["--request", "--cpu-input"];
            string[] required = ["--step-bus-plan"];
            if (export || reopen)
                required = [.. required, "--producer-image-sha256", "--producer-source-snapshot-sha256"];
            if (export)
                required = [.. required, "--expected-hwir-sha256", "--expected-mlir-sha256",
                    "--expected-plan-sha256", "--clocked-firtool", "--workspace"];
            if (reopen) files = [.. files, "--export"];
            if (replay)
                files = [.. files, "--expected", "--host-profile", "--receipt"];
            else if (reopen && args.Contains("--expected", StringComparer.Ordinal))
                files = [.. files, "--expected"];
            var optionNames = args.Where((_, i) => i >= 2 && i % 2 == 0).ToHashSet(StringComparer.Ordinal);
            bool withMemory = replay && (optionNames.Contains("--memory-observation") ||
                optionNames.Contains("--memory-observation-sha256"));
            bool withNativeMemory = replay && (optionNames.Contains("--native-memory-observation") ||
                optionNames.Contains("--native-memory-observation-sha256"));
            if (withNativeMemory && !withMemory)
                throw new InvalidDataException("T29-LIVE-STEP-MEMORY: Paired RAM comparison requires both observations.");
            if (withMemory) files = [.. files, "--memory-observation"];
            if (withNativeMemory) files = [.. files, "--native-memory-observation"];
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false, files, required);
            string profile = options["--step-bus-plan"];
            if (reopen && (profile is "parity-reset" or "reset-stale-fetch" or "store-stall" or "early-low-response" or "early-high-response" or "reset-before-store" or "reset-after-store") && !options.ContainsKey("--expected"))
                throw new InvalidDataException("The selected profile requires independently pinned clocked expectations.");
            if (!LiveCpuStepReplay.SupportsBusProfile(profile) ||
                required.Any(key => key.EndsWith("-sha256", StringComparison.Ordinal) &&
                    !ExternalSimulationDigests.IsSha256(options[key])))
                throw new InvalidDataException("Expected a supported live Step profile and lowercase SHA-256 pins.");

            byte[] Read(string key, int limit) =>
                CpuWindowInspectCommand.ReadPinnedJson(options[key], options[key + "-sha256"], limit, token);
            string requestPin = options["--request-sha256"];
            var requestBytes = Read("--request", CSharpHlsRequestReaderV2.MaxRequestBytes);
            var input = CpuWindowRetainCommand.DecodeCpuInput(Read("--cpu-input", CpuWindowRetainCommand.MaximumCpuInputBytes));
            var prepared = CSharpHlsCompileService.PrepareCapturedLiveCpuStep(requestBytes, requestPin, input, profile, token);
            var plan = prepared.BusPlan ?? throw new InvalidDataException("Missing live Step bus plan.");
            var context = new
            {
                schema = ContextSchema, input.AttemptId, profile, cpuInputSha256 = options["--cpu-input-sha256"],
                input.ExpectationSha256, plan.PlanSha256
            };
            string imagePin = options.GetValueOrDefault("--producer-image-sha256", "");
            string sourcePin = options.GetValueOrDefault("--producer-source-snapshot-sha256", "");
            string workspace = "";
            if (export)
            {
                if (!OperatingSystem.IsLinux() || !ClockedParityObservation.CanonicalLinuxPath(options["--clocked-firtool"]) ||
                    options["--clocked-firtool"] == "/" || plan.PlanSha256 != options["--expected-plan-sha256"] ||
                    prepared.HwirSha256 != options["--expected-hwir-sha256"])
                    throw new InvalidDataException("Expected the approved Linux firtool and the inspected Step plan and HWIR.");
                workspace = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--workspace"]);
            }

            if (reopen)
            {
                var document = JsonSerializer.Deserialize<JsonElement>(Read("--export", MaximumExportBytes), ClockedParityCommand.Strict);
                var reopened = ClockedParityExport.Open(document);
                if (document.GetProperty("schema").GetString() != "circuitweave.clocked-circt-sv-result/v2" ||
                    !document.TryGetProperty("liveStep", out var retained) ||
                    !JsonElement.DeepEquals(retained, JsonSerializer.SerializeToElement(context, JsonSerializerOptions.Web)) ||
                    document.GetProperty("requestSha256").GetString() != requestPin ||
                    document.GetProperty("snapshotSha256").GetString() != input.SnapshotSha256 ||
                    document.GetProperty("producerImageSha256").GetString() != imagePin ||
                    document.GetProperty("producerSourceSnapshotSha256").GetString() != sourcePin ||
                    document.GetProperty("firtoolPath").GetString() != prepared.Request.Toolchain.CirctExecutablePath ||
                    document.GetProperty("circtExecutableSha256").GetString() != prepared.Request.Toolchain.CirctExecutableSha256 ||
                    document.GetProperty("invocation").GetGuid() == Guid.Empty ||
                    reopened.CanonicalDigest != prepared.Validation.Validated!.CanonicalDigest ||
                    !document.GetProperty("hwirBytes").GetBytesFromBase64().AsSpan().SequenceEqual(prepared.Hwir) ||
                    !document.GetProperty("nativeRtlBytes").GetBytesFromBase64().AsSpan().SequenceEqual(plan.NativeRtl))
                    throw new InvalidDataException("Audited export differs from the independently reconstructed live Step.");
                string? expectedPin = options.GetValueOrDefault("--expected-sha256");
                var pair = expectedPin is null ? null : ClockedParityCommand.Open(document, reopened,
                    options["--export-sha256"], Read("--expected", 8 * 1024 * 1024));
                if (replay)
                {
                    if (pair is null || expectedPin is null)
                        throw new InvalidDataException("Paired replay requires a pinned expectation table.");
                    var host = ClockedParityReceipt.ReadProfile(Read("--host-profile", ClockedParityReceipt.HostProfileBytes));
                    var observed = ClockedParityReceipt.Read(Read("--receipt", ClockedParityReceipt.MaximumBytes),
                        host, options["--host-profile-sha256"], pair, options["--export-sha256"], expectedPin);
                    var approved = observed.Plan;
                    if (approved.ClockSha256 != plan.ClockSha256 || approved.EdgeCount != plan.EdgeCount ||
                        approved.SampleCount != plan.SampleCount || approved.NativeRtlSha256 != plan.NativeRtlSha256)
                        throw new InvalidDataException("Approved simulation differs from the reconstructed Step clock or RTL.");
                    token.ThrowIfCancellationRequested();
                    var report = JsonSerializer.SerializeToNode(new
                    {
                        schema = "circuitweave.live-step-parity-replay/v1", observed.Status, liveStep = context,
                        requestSha256 = requestPin, input.SnapshotSha256, plan.HwirSha256, observed.Plan,
                        hostProfileSha256 = options["--host-profile-sha256"], receiptSha256 = options["--receipt-sha256"],
                        nativeInvocationSha256 = observed.Native.ToolInvocationSha256,
                        circtInvocationSha256 = observed.Circt.ToolInvocationSha256,
                        observed.MatchedEdges, observation = "Matched", publication = "NotRun", qualification = "NotRun"
                    }, JsonSerializerOptions.Web)!.AsObject();
                    if (withMemory)
                    {
                        var memory = LiveCpuStepMemoryObservation.CheckCirct(observed, plan, input, options, token);
                        report["schema"] = "circuitweave.live-step-parity-replay/v2";
                        report["circtMemoryObservation"] = JsonSerializer.SerializeToNode(memory, JsonSerializerOptions.Web);
                        if (withNativeMemory)
                        {
                            var native = LiveCpuStepMemoryObservation.CheckPairedNative(observed, plan, input, options, token);
                            if ((native.InitialImageSha256, native.FinalImageSha256, native.Reads, native.Writes) !=
                                (memory.InitialImageSha256, memory.FinalImageSha256, memory.Reads, memory.Writes))
                                throw new InvalidDataException("T29-LIVE-STEP-MEMORY: Native and CIRCT RAM outcomes differ.");
                            report["schema"] = "circuitweave.live-step-parity-replay/v3";
                            report["nativeMemoryObservation"] = JsonSerializer.SerializeToNode(native, JsonSerializerOptions.Web);
                            report["memoryParity"] = "Matched";
                            report["memoryParityScope"] = "accepted-events-and-image-hash";
                        }
                    }
                    Console.WriteLine(report.ToJsonString(JsonSerializerOptions.Web));
                    return 0;
                }
                token.ThrowIfCancellationRequested();
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.live-step-circt-inspection/v1", status = "CandidateOnly",
                    liveStep = context, requestSha256 = requestPin, input.SnapshotSha256,
                    exportSha256 = options["--export-sha256"], invocation = document.GetProperty("invocation").GetGuid(),
                    plan.HwirSha256, plan.NativeRtlSha256, plan.EdgeCount, plan.SampleCount,
                    expectedSha256 = expectedPin, plan.ClockSha256, expectations = expectedPin is null ? "NotRun" : "Matched",
                    mlirSha256 = document.GetProperty("mlirSha256").GetString(),
                    circtRtlSha256 = document.GetProperty("systemVerilogSha256").GetString(),
                    verification = "NotRun", publication = "NotRun"
                }, JsonSerializerOptions.Web));
                return 0;
            }

            var (result, candidate) = await CSharpHlsCompileService.CompileLiveCpuStepForCirctAsync(
                prepared, requestPin, input.SnapshotSha256, token).ConfigureAwait(false);
            void Bind(JsonObject output) => output["liveStep"] = JsonSerializer.SerializeToNode(context, JsonSerializerOptions.Web);
            string payload = await CSharpHlsCompileService.ClockedResultAsync(result, candidate, prepared.Request,
                requestPin, input.SnapshotSha256, imagePin, sourcePin, workspace, options,
                export, export, Bind, token).ConfigureAwait(false);
            if (Encoding.UTF8.GetByteCount(payload) > MaximumExportBytes)
                throw new InvalidDataException("Live Step candidate exceeds the clocked export byte limit.");
            token.ThrowIfCancellationRequested();
            Console.WriteLine(payload);
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception ex) when (ex is VerificationRefusal or CirctScalarCandidateException or
            InvalidDataException or IOException or ArgumentException or UnauthorizedAccessException or
            InvalidOperationException or KeyNotFoundException or JsonException or FormatException or OverflowException)
        {
            Console.Error.WriteLine("T29-LIVE-STEP-CIRCT: " + ex.Message);
            return 2;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }
}
