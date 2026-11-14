// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

internal static class Program
{
    private static int failures;
    private static int passes;
    private static int skips;
    private const string IverilogVersion = "iverilog fixture v1\n";
    private const string VvpVersion = "vvp fixture v1\n";
    private static readonly string IverilogSha = new('a', 64);
    private static readonly string VvpSha = new('b', 64);

    private static async Task<int> Main(string[] args)
    {
        var root = Path.Combine(Path.GetTempPath(), "cw-ext03-tests-" +
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if (args.Contains("--real", StringComparer.Ordinal))
            {
                if (!OperatingSystem.IsLinux())
                {
                    failures++;
                    Console.Error.WriteLine("NOT RUN: native EXT03 requires the supported Linux host; --real did not execute.");
                }
                else await RealCases(root);
            }
            else
            {
                if (OperatingSystem.IsLinux()) await UnitCases(root);
                else
                {
                    await UnsupportedHostCases(root);
                    skips += 35;
                    Console.WriteLine("SKIP: 35 Linux-only simulation fixtures; the provider deliberately refuses non-Linux hosts before path/tool/vector validation.");
                }
                Console.WriteLine("NOT RUN: native Icarus/VVP/cocotb (unit-only, no approved pins).");
            }
            Console.WriteLine($"EXT03 unit/real assertions: PASS={passes}, FAIL={failures}, SKIP={skips}");
            return failures == 0 ? 0 : 1;
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { Console.Error.WriteLine("WARN: fixture cleanup failed."); }
        }
    }

    private static async Task UnsupportedHostCases(string root)
    {
        await Check("unsupported host refuses before transport or artifact creation", async () =>
        {
            var scenario = Wrap();
            var request = Fixture(root, "unsupported-host", WrapRtl, scenario);
            var transport = new RefuseUnexpectedTransport();
            var result = await new IcarusVectorSimulationProvider(transport)
                .SimulateAsync(request, CancellationToken.None);
            Expect(result, ExternalSimulationStatus.Blocked, "CWEXT03-HOST");
            if (transport.Calls != 0 || result.Steps.Count != 0 || result.ArtifactDirectory is not null ||
                Directory.GetDirectories(request.WorkingDirectory).Length != 0)
                throw new Exception("Unsupported host invoked transport or created run artifacts.");
        });
        await Check("null request fails closed before host qualification", async () =>
        {
            var transport = new RefuseUnexpectedTransport();
            Expect(await new IcarusVectorSimulationProvider(transport)
                .SimulateAsync(null!, CancellationToken.None), ExternalSimulationStatus.Blocked, "CWEXT03-REQUEST");
            if (transport.Calls != 0) throw new Exception("Null request invoked transport.");
        });
        await Check("cancelled request fails closed before host qualification", async () =>
        {
            var transport = new RefuseUnexpectedTransport();
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Expect(await new IcarusVectorSimulationProvider(transport)
                .SimulateAsync(Fixture(root, "unsupported-cancel", WrapRtl, Wrap()), cancellation.Token),
                ExternalSimulationStatus.Blocked, "CWEXT03-CANCELLED");
            if (transport.Calls != 0) throw new Exception("Cancelled request invoked transport.");
        });
    }

    private sealed class RefuseUnexpectedTransport : IExternalSimulationTransport
    {
        public int Calls { get; private set; }
        public Task<ExternalSimulationToolResult> ExecuteAsync(ExternalSimulationToolCommand command, CancellationToken token)
        {
            Calls++;
            throw new Exception("Transport must not execute on an unsupported host.");
        }
    }

    private static async Task UnitCases(string root)
    {
        var wrap = Wrap();
        var clock = Clock();
        await Check("correct wrap32 observation (exit0 + compared vectors)", async () =>
        {
            var observation = await RunFake(root, "wrap", WrapRtl, wrap);
            Expect(observation, ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED");
            if (observation.Samples.Count != wrap.Vectors.Count ||
                observation.Steps.Count != 4 ||
                observation.VectorSha256 != ExternalSimulationDigests.PlanSha256(wrap) ||
                observation.CocotbDriverSha256 !=
                    ExternalSimulationDigests.Text(CocotbScenarioDriver.Source) ||
                observation.Steps.Any(s => s.Arguments.Count == 0 ||
                    !ExternalSimulationDigests.IsSha256(s.InvocationSha256)) ||
                observation.ArtifactDirectory is null ||
                HashFile(Path.Combine(observation.ArtifactDirectory, "cw_ext03_plan.json")) !=
                    observation.VectorSha256 ||
                !File.ReadAllText(Path.Combine(observation.ArtifactDirectory, "cw_ext03_tb.sv"))
                    .StartsWith("`timescale 1ns/1ps\n", StringComparison.Ordinal))
                throw new Exception("Missing comparison samples or provenance.");
        });
        await Check("independent 32->64 sign extension vectors", async () =>
            Expect(await RunFake(root, "signextend", SignRtl, SignExtend()),
                ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED"));
        await Check("wrong RTL exit0 is not a PASS", async () =>
            Expect(await RunFake(root, "wrong-output", WrongWrapRtl, wrap,
                trace: "CWEXT03|0|00000001\nCWEXT03|1|80000000\nCWEXT03|2|fffffffe\n"),
                ExternalSimulationStatus.Mismatched, "CWEXT03-MISMATCH"));
        await Check("clock/reset good trace", async () =>
            Expect(await RunFake(root, "reset-good", ResetRtl, clock),
                ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED"));
        await Check("wrong reset exit0 is mismatch", async () =>
            Expect(await RunFake(root, "reset-bad", WrongResetRtl, clock,
                trace: "CWEXT03|0|00000001\nCWEXT03|1|00000000\nCWEXT03|2|00000001\n"),
                ExternalSimulationStatus.Mismatched, "CWEXT03-MISMATCH"));
        await Check("X fail closed", async () =>
            Expect(await RunFake(root, "unknown-x", WrapRtl, wrap,
                trace: "CWEXT03|0|xxxxxxxx\nCWEXT03|1|80000000\nCWEXT03|2|fffffffe\n"),
                ExternalSimulationStatus.Blocked, "CWEXT03-UNKNOWN"));
        await Check("Z fail closed", async () =>
            Expect(await RunFake(root, "unknown-z", WrapRtl, wrap,
                trace: "CWEXT03|0|zzzzzzzz\nCWEXT03|1|80000000\nCWEXT03|2|fffffffe\n"),
                ExternalSimulationStatus.Blocked, "CWEXT03-UNKNOWN"));
        await Check("missing sample fails closed", async () =>
            Expect(await RunFake(root, "missing", WrapRtl, wrap,
                trace: "CWEXT03|0|00000000\n"),
                ExternalSimulationStatus.Blocked, "CWEXT03-TRACE"));
        await Check("duplicate sample fails closed", async () =>
            Expect(await RunFake(root, "duplicate", WrapRtl, wrap,
                trace: "CWEXT03|0|00000000\nCWEXT03|0|80000000\nCWEXT03|2|fffffffe\n"),
                ExternalSimulationStatus.Blocked, "CWEXT03-TRACE"));
        await Check("unexpected stdout fails closed", async () =>
            Expect(await RunFake(root, "spoof", WrapRtl, wrap,
                trace: "unexpected\n" + GoodTrace(wrap)),
                ExternalSimulationStatus.Blocked, "CWEXT03-TRACE"));
        await Check("valid VCD announcement and structurally valid waveform", async () =>
        {
            var result = await RunFake(root, "vcd-notice", WrapRtl, wrap,
                trace: "VCD info: dumpfile trace.vcd opened for output.\n" + GoodTrace(wrap),
                waveform: true);
            Expect(result, ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED");
            if (!ExternalSimulationDigests.IsSha256(result.WaveformSha256))
                throw new Exception("Valid optional waveform must retain its digest.");
        });
        await Check("unrequested VCD notice fails closed", async () =>
            Expect(await RunFake(root, "notice-spoof", WrapRtl, wrap,
                trace: "VCD info: dumpfile trace.vcd opened for output.\n" + GoodTrace(wrap)),
                ExternalSimulationStatus.Blocked, "CWEXT03-TRACE"));
        await Check("forged VCD markers without a signal declaration fail closed", async () =>
            Expect(await RunFake(root, "forged-wave", WrapRtl, wrap,
                mode: FakeMode.ForgedWaveform, waveform: true),
                ExternalSimulationStatus.Blocked, "CWEXT03-WAVEFORM"));
        await Check("clock reset must precede a non-reset positive edge", async () =>
        {
            var reversed = clock with { Vectors = [clock.Vectors[2], clock.Vectors[1], clock.Vectors[0]] };
            Expect(await RunFake(root, "wrong-clock-order", ResetRtl, reversed),
                ExternalSimulationStatus.Blocked, "CWEXT03-CLOCK");
        });
        await Check("clock drive follows reset and data in generated harness", async () =>
        {
            var result = await RunFake(root, "clock-order", ResetRtl, clock);
            Expect(result, ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED");
            var harness = File.ReadAllText(Path.Combine(result.ArtifactDirectory!, "cw_ext03_tb.sv"));
            var reset = harness.IndexOf(" rst = 1'h1;", StringComparison.Ordinal);
            var rise = harness.IndexOf(" clk = 1'h1;", StringComparison.Ordinal);
            if (reset < 0 || rise < reset) throw new Exception("Clock was driven before reset.");
        });
        await Check("transport-side cancellation fails closed", async () =>
            Expect(await RunFake(root, "transport-cancel", WrapRtl, wrap,
                mode: FakeMode.TransportCancel),
                ExternalSimulationStatus.Blocked, "CWEXT03-TRANSPORT-CANCEL"));
        await Check("oversized stdout is Blocked and marked truncated", async () =>
        {
            var result = await RunFake(root, "overlarge-stdout", WrapRtl, wrap,
                mode: FakeMode.OversizedStdout);
            Expect(result, ExternalSimulationStatus.Blocked, "CWEXT03-OUTPUT");
            if (!result.Truncated) throw new Exception("Oversized stdout was not marked truncated.");
        });
        await Check("truncated output fails closed", async () =>
            Expect(await RunFake(root, "truncated", WrapRtl, wrap,
                mode: FakeMode.Truncated),
                ExternalSimulationStatus.Blocked, "CWEXT03-TRUNCATED"));
        await Check("compiler stdout warning fails closed", async () =>
            Expect(await RunFake(root, "compile-stdout", WrapRtl, wrap,
                mode: FakeMode.CompileDiagnostic),
                ExternalSimulationStatus.Blocked, "CWEXT03-COMPILE-DIAGNOSTIC"));
        await Check("runtime stderr warning fails closed", async () =>
            Expect(await RunFake(root, "runtime-stderr", WrapRtl, wrap,
                mode: FakeMode.RuntimeDiagnostic),
                ExternalSimulationStatus.Blocked, "CWEXT03-RUNTIME-DIAGNOSTIC"));
        await Check("compile nonzero fails closed", async () =>
            Expect(await RunFake(root, "compile-error", WrapRtl, wrap,
                mode: FakeMode.CompileError),
                ExternalSimulationStatus.Blocked, "CWEXT03-TOOL-EXIT"));
        await Check("timeout fails closed", async () =>
            Expect(await RunFake(root, "timeout", WrapRtl, wrap,
                mode: FakeMode.Timeout),
                ExternalSimulationStatus.Blocked, "CWEXT03-TIMEOUT"));
        await Check("bad VCD fails closed", async () =>
            Expect(await RunFake(root, "bad-wave", WrapRtl, wrap,
                mode: FakeMode.BadWaveform, waveform: true),
                ExternalSimulationStatus.Blocked, "CWEXT03-WAVEFORM"));
        await Check("wrong version transcript fails closed", async () =>
            Expect(await RunFake(root, "version", WrapRtl, wrap,
                mode: FakeMode.BadVersion),
                ExternalSimulationStatus.Blocked, "CWEXT03-VERSION"));
        await Check("wrong declared version label fails closed", async () =>
        {
            var fixture = Fixture(root, "version-label", WrapRtl, wrap) with {
                Iverilog = new ExternalSimulationToolPin("iverilog", IverilogSha,
                    "not-in-transcript", ExternalSimulationDigests.Text(IverilogVersion + "\n"))
            };
            Expect(await new IcarusVectorSimulationProvider(
                new FakeTransport(wrap, FakeMode.Good, null))
                .SimulateAsync(fixture, CancellationToken.None),
                ExternalSimulationStatus.Blocked, "CWEXT03-VERSION");
        });
        await Check("wrong runtime SHA fails closed", async () =>
            Expect(await RunFake(root, "binary", WrapRtl, wrap,
                mode: FakeMode.BadPin),
                ExternalSimulationStatus.Blocked, "CWEXT03-TOOL-PIN"));
        await Check("mutated generated cocotb plan fails closed", async () =>
            Expect(await RunFake(root, "plan-mutation", WrapRtl, wrap,
                mode: FakeMode.MutatePlan),
                ExternalSimulationStatus.Blocked, "CWEXT03-STALE"));
        await Check("unbounded RTL identifier fails before native execution", async () =>
        {
            var scenario = wrap with {
                Ports = [wrap.Ports[0] with { Name = new string('x', 65) },
                    wrap.Ports[1], wrap.Ports[2]]
            };
            var fixture = Fixture(root, "long-identifier", WrapRtl, scenario);
            Expect(await new IcarusVectorSimulationProvider(
                new FakeTransport(scenario, FakeMode.Good, null))
                .SimulateAsync(fixture, CancellationToken.None),
                ExternalSimulationStatus.Blocked, "CWEXT03-PORTS");
        });
        await Check("mutated copied RTL fails closed", async () =>
            Expect(await RunFake(root, "mutation", WrapRtl, wrap,
                mode: FakeMode.MutateRtl),
                ExternalSimulationStatus.Blocked, "CWEXT03-STALE"));
        await Check("cancellation after native execution is still Blocked", async () =>
        {
            using var cts = new CancellationTokenSource();
            var fixture = Fixture(root, "late-cancel", WrapRtl, wrap);
            var inner = new FakeTransport(wrap, FakeMode.Good, null);
            var result = await new IcarusVectorSimulationProvider(
                new CancelAfterExecutionTransport(inner, cts))
                .SimulateAsync(fixture, cts.Token);
            Expect(result, ExternalSimulationStatus.Blocked, "CWEXT03-CANCELLED");
        });
        await Check("cancelled execution fails closed", async () =>
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var fixture = Fixture(root, "cancellation", WrapRtl, wrap);
            var result = await new IcarusVectorSimulationProvider(
                new FakeTransport(wrap, FakeMode.Good, null))
                .SimulateAsync(fixture, cts.Token);
            Expect(result, ExternalSimulationStatus.Blocked, "CWEXT03-CANCELLED");
        });
        await Check("stale source digest fails closed", async () =>
        {
            var fixture = Fixture(root, "source", WrapRtl, wrap);
            File.AppendAllText(fixture.SourcePath, "tampered");
            var result = await new IcarusVectorSimulationProvider(
                new FakeTransport(wrap, FakeMode.Good, null))
                .SimulateAsync(fixture, CancellationToken.None);
            Expect(result, ExternalSimulationStatus.Blocked, "CWEXT03-STALE");
        });
        await Check("symlinked source ancestor is refused", async () =>
        {
            var fixture = Fixture(root, "source-symlink-target", WrapRtl, wrap);
            var alias = Path.Combine(root, "source-symlink-alias");
            Directory.CreateSymbolicLink(alias, Path.GetDirectoryName(fixture.SourcePath)!);
            fixture = fixture with { SourcePath = Path.Combine(alias, "golden.cs") };
            Expect(await new IcarusVectorSimulationProvider(
                new FakeTransport(wrap, FakeMode.Good, null))
                .SimulateAsync(fixture, CancellationToken.None),
                ExternalSimulationStatus.Blocked, "CWEXT03-PATH");
        });
        await Check("unsupported waveform format fails closed", async () =>
        {
            var fixture = Fixture(root, "fst", WrapRtl, wrap) with {
                RequestedWaveformFormats = ["fst"]
            };
            var result = await new IcarusVectorSimulationProvider(
                new FakeTransport(wrap, FakeMode.Good, null))
                .SimulateAsync(fixture, CancellationToken.None);
            Expect(result, ExternalSimulationStatus.Blocked, "CWEXT03-WAVEFORM");
        });
        await Check("clock contract cannot be silently changed", async () =>
        {
            var fixture = Fixture(root, "clock-digest", ResetRtl, clock) with {
                TimingContractDigest = new string('0', 64)
            };
            var result = await new IcarusVectorSimulationProvider(
                new FakeTransport(clock, FakeMode.Good, null))
                .SimulateAsync(fixture, CancellationToken.None);
            Expect(result, ExternalSimulationStatus.Blocked, "CWEXT03-PLAN");
        });
    }

    private static async Task RealCases(string root)
    {
        static string Required(string key) =>
            Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
                ? value : throw new InvalidOperationException("NOT RUN: missing " + key);
        try
        {
            var compilerPath = Required("CW_EXT03_IVERILOG_PATH");
            var runtimePath = Required("CW_EXT03_VVP_PATH");
            var compilerSha = Required("CW_EXT03_IVERILOG_SHA256");
            var runtimeSha = Required("CW_EXT03_VVP_SHA256");
            var compilerVersion = Required("CW_EXT03_IVERILOG_VERSION");
            var runtimeVersion = Required("CW_EXT03_VVP_VERSION");
            var compilerTranscript = Required("CW_EXT03_IVERILOG_VERSION_TRANSCRIPT_SHA256");
            var runtimeTranscript = Required("CW_EXT03_VVP_VERSION_TRANSCRIPT_SHA256");
            var bridge = new PinnedProcessToolBridge([
                new PinnedTool("iverilog", compilerPath, compilerSha),
                new PinnedTool("vvp", runtimePath, runtimeSha)
            ], new ToolBridgeSecurityOptions { MaximumTimeout = TimeSpan.FromSeconds(30) });
            var transport = new BridgeTransport(bridge);
            var pins = (new ExternalSimulationToolPin("iverilog", compilerSha, compilerVersion,
                    compilerTranscript),
                new ExternalSimulationToolPin("vvp", runtimeSha, runtimeVersion, runtimeTranscript));
            async Task<ExternalSimulationObservation> Real(string id,
                string rtl, ExternalSimulationScenario scenario, bool waveform = false)
            {
                var request = Fixture(root, id, rtl, scenario) with {
                    Iverilog = pins.Item1, Vvp = pins.Item2,
                    RequestedWaveformFormats = waveform ? ["vcd"] : []
                };
                var result = await new IcarusVectorSimulationProvider(
                    transport, TimeSpan.FromSeconds(30))
                    .SimulateAsync(request, CancellationToken.None);
                foreach (var step in result.Steps)
                    Console.WriteLine($"  {step.Stage}: tool={step.ToolId} sha={step.BinarySha256} exit={step.ExitCode} argv={string.Join(" ", step.Arguments)}");
                Console.WriteLine($"  source={result.SourceSha256} rtl={result.RtlSha256} vectors={result.VectorSha256} clock={result.ClockSha256} bytecode={result.BytecodeSha256} status={result.Status}/{result.DiagnosticCode}");
                return result;
            }
            await Check("real Icarus 32-bit wrap", async () =>
                Expect(await Real("real-wrap", WrapRtl, Wrap()),
                    ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED"));
            await Check("real Icarus wrong output rejected", async () =>
                Expect(await Real("real-wrong", WrongWrapRtl, Wrap()),
                    ExternalSimulationStatus.Mismatched, "CWEXT03-MISMATCH"));
            await Check("real Icarus sign extend", async () =>
                Expect(await Real("real-sign", SignRtl, SignExtend()),
                    ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED"));
            await Check("real Icarus clock/reset", async () =>
                Expect(await Real("real-reset", ResetRtl, Clock()),
                    ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED"));
            await Check("real Icarus wrong reset rejected", async () =>
                Expect(await Real("real-wrong-reset", WrongResetRtl, Clock()),
                    ExternalSimulationStatus.Mismatched, "CWEXT03-MISMATCH"));
            await Check("real Icarus unresolved X rejects despite zero exit", async () =>
                Expect(await Real("real-x", UnknownRtl, Wrap()),
                    ExternalSimulationStatus.Blocked, "CWEXT03-UNKNOWN"));
            await Check("real Icarus unresolved Z rejects despite zero exit", async () =>
                Expect(await Real("real-z", HighImpedanceRtl, Wrap()),
                    ExternalSimulationStatus.Blocked, "CWEXT03-UNKNOWN"));
            await Check("real Icarus VCD annotation and signal output", async () =>
            {
                var waveform = await Real("real-waveform", WrapRtl, Wrap(), waveform: true);
                Expect(waveform, ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED");
                if (!ExternalSimulationDigests.IsSha256(waveform.WaveformSha256))
                    throw new Exception("Missing expected VCD hash.");
            });
        }
        catch (InvalidOperationException error) when (error.Message.StartsWith("NOT RUN:", StringComparison.Ordinal))
        {
            failures++;
            Console.Error.WriteLine(error.Message);
        }
    }

    private static async Task<ExternalSimulationObservation> RunFake(string root, string id,
        string rtl, ExternalSimulationScenario scenario, string? trace = null,
        FakeMode mode = FakeMode.Good, bool waveform = false)
    {
        var fixture = Fixture(root, id, rtl, scenario) with {
            RequestedWaveformFormats = waveform ? ["vcd"] : []
        };
        return await new IcarusVectorSimulationProvider(new FakeTransport(scenario, mode, trace))
            .SimulateAsync(fixture, CancellationToken.None);
    }

    private static ExternalSimulationRequest Fixture(string root, string id, string rtl,
        ExternalSimulationScenario scenario)
    {
        var dir = Path.Combine(root, id);
        Directory.CreateDirectory(dir);
        var source = Path.Combine(dir, "golden.cs");
        var candidate = Path.Combine(dir, "candidate.sv");
        File.WriteAllText(source, "// Reference oracle intentionally separate from RTL\n");
        File.WriteAllText(candidate, rtl);
        return new ExternalSimulationRequest(HashFile(candidate),
            ExternalSimulationDigests.PlanSha256(scenario), "dut",
            ExternalSimulationDigests.ClockSha256(scenario), [])
        {
            SourcePath = source, SourceSha256 = HashFile(source),
            RtlPath = candidate, WorkingDirectory = dir,
            Scenario = scenario,
            Iverilog = new ExternalSimulationToolPin("iverilog", IverilogSha, "fixture v1",
                ExternalSimulationDigests.Text(IverilogVersion + "\n")),
            Vvp = new ExternalSimulationToolPin("vvp", VvpSha, "fixture v1",
                ExternalSimulationDigests.Text(VvpVersion + "\n"))
        };
    }

    private static string HashFile(string path) =>
        ExternalSimulationDigests.Sha256(File.ReadAllBytes(path));

    private static ExternalSimulationScenario Wrap() =>
        new([new("a", 32, ExternalSimulationDirection.Input),
             new("b", 32, ExternalSimulationDirection.Input),
             new("y", 32, ExternalSimulationDirection.Output)],
            new[] { (uint.MaxValue, 1u), (0x7fffffffu, 1u), (uint.MaxValue, uint.MaxValue) }
                .Select(x => new ExternalSimulationVector(
                    new Dictionary<string,string> { ["a"] = Hex(x.Item1), ["b"] = Hex(x.Item2) },
                    new Dictionary<string,string> { ["y"] = Hex(unchecked(x.Item1 + x.Item2)) }))
                .ToArray(), false, "none;sample=1ns");

    private static ExternalSimulationScenario SignExtend() =>
        new([new("a", 32, ExternalSimulationDirection.Input),
             new("b", 32, ExternalSimulationDirection.Input),
             new("y", 64, ExternalSimulationDirection.Output)],
            new[] { (0x7fffffffu, 1u), (uint.MaxValue, 0u), (0x80000000u, 1u) }
                .Select(x => {
                    var sum = unchecked(x.Item1 + x.Item2);
                    var extended = unchecked((ulong)(long)(int)sum);
                    return new ExternalSimulationVector(
                        new Dictionary<string,string> { ["a"] = Hex(x.Item1), ["b"] = Hex(x.Item2) },
                        new Dictionary<string,string> { ["y"] = extended.ToString("x16") });
                }).ToArray(), false, "none;sample=1ns");

    private static ExternalSimulationScenario Clock() =>
        new([new("clk", 1, ExternalSimulationDirection.Input),
             new("rst", 1, ExternalSimulationDirection.Input),
             new("a", 32, ExternalSimulationDirection.Input),
             new("y", 32, ExternalSimulationDirection.Output)],
            [
                new(new Dictionary<string,string> {["clk"]="1",["rst"]="1",["a"]="00000000"},
                    new Dictionary<string,string> {["y"]="00000000"}),
                new(new Dictionary<string,string> {["clk"]="0",["rst"]="0",["a"]="00000001"},
                    new Dictionary<string,string> {["y"]="00000000"}),
                new(new Dictionary<string,string> {["clk"]="1",["rst"]="0",["a"]="00000001"},
                    new Dictionary<string,string> {["y"]="00000001"})
            ], true, "posedge-clk;active-high-synchronous-reset;sample=1ns");

    private static string Hex(uint value) => value.ToString("x8");

    private static string GoodTrace(ExternalSimulationScenario scenario)
    {
        var output = scenario.Ports.Single(p => p.Direction == ExternalSimulationDirection.Output);
        return string.Concat(scenario.Vectors.Select((v, i) =>
            $"CWEXT03|{i}|{v.ExpectedOutputs[output.Name]}\n"));
    }

    private const string WrapRtl =
        "module dut(input [31:0] a,b, output [31:0] y); assign y = a + b; endmodule\n";
    private const string WrongWrapRtl =
        "module dut(input [31:0] a,b, output [31:0] y); assign y = a - b; endmodule\n";
    private const string UnknownRtl =
        "module dut(input [31:0] a,b, output [31:0] y); assign y = 32'hxxxxxxxx; endmodule\n";
    private const string HighImpedanceRtl =
        "module dut(input [31:0] a,b, output [31:0] y); assign y = 32'hzzzzzzzz; endmodule\n";
    private const string SignRtl =
        "module dut(input [31:0] a,b, output [63:0] y); wire signed [31:0] s = a + b; assign y = {{32{s[31]}}, s}; endmodule\n";
    private const string ResetRtl =
        "module dut(input clk,rst, input [31:0] a, output reg [31:0] y); always @(posedge clk) if (rst) y <= 32'h0; else y <= a; endmodule\n";
    private const string WrongResetRtl =
        "module dut(input clk,rst, input [31:0] a, output reg [31:0] y); always @(posedge clk) if (rst) y <= 32'h1; else y <= a; endmodule\n";

    private enum FakeMode { Good, CompileError, Truncated, Timeout, BadVersion, BadPin,
        MutateRtl, MutatePlan, BadWaveform, ForgedWaveform, TransportCancel, OversizedStdout,
        CompileDiagnostic, RuntimeDiagnostic }

    private sealed class FakeTransport(
        ExternalSimulationScenario scenario, FakeMode mode, string? trace)
        : IExternalSimulationTransport
    {
        public Task<ExternalSimulationToolResult> ExecuteAsync(
            ExternalSimulationToolCommand cmd, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var version = cmd.Arguments.SequenceEqual(["-V"]);
            var compiler = cmd.ToolId == "iverilog";
            if (!version && !compiler && mode == FakeMode.Timeout)
                throw new TimeoutException("simulated timeout");
            if (!version && !compiler && mode == FakeMode.TransportCancel)
                throw new OperationCanceledException("simulated transport-side cancel");
            var stdout = version ? (compiler ? IverilogVersion : VvpVersion)
                : compiler ? "" : trace ?? GoodTrace(scenario);
            if (!version && !compiler && mode == FakeMode.OversizedStdout)
                stdout = new string('a', 262_145);
            if (!version && compiler && mode == FakeMode.CompileDiagnostic)
                stdout = "warning: implicit width truncation\n";
            var exit = !version && compiler && mode == FakeMode.CompileError ? 2 : 0;
            if (!version && compiler)
            {
                var outputIndex = Array.IndexOf(cmd.Arguments.ToArray(), "-o");
                File.WriteAllText(cmd.Arguments[outputIndex + 1], "fake bytecode");
                if (mode == FakeMode.MutateRtl)
                    File.AppendAllText(Path.Combine(cmd.WorkingDirectory, "candidate.sv"), "tampered");
                if (mode == FakeMode.MutatePlan)
                    File.AppendAllText(Path.Combine(cmd.WorkingDirectory,
                        "cw_ext03_plan.json"), "tampered");
            }
            if (!version && !compiler && mode == FakeMode.BadWaveform)
                File.WriteAllText(Path.Combine(cmd.WorkingDirectory, "trace.vcd"), "invalid VCD");
            if (!version && !compiler && mode == FakeMode.ForgedWaveform)
                File.WriteAllText(Path.Combine(cmd.WorkingDirectory, "trace.vcd"),
                    "$timescale 1ns $end\n$scope module cw_ext03_tb $end\n" +
                    "$enddefinitions $end\n#0\n$dumpvars\n$end\n");
            if (!version && !compiler && mode == FakeMode.Good &&
                File.Exists(Path.Combine(cmd.WorkingDirectory, "cw_ext03_tb.sv")) &&
                File.ReadAllText(Path.Combine(cmd.WorkingDirectory, "cw_ext03_tb.sv"))
                    .Contains("$dumpfile", StringComparison.Ordinal))
                File.WriteAllText(Path.Combine(cmd.WorkingDirectory, "trace.vcd"),
                    GoodWaveform(scenario));
            if (mode == FakeMode.BadVersion && version && compiler) stdout += "unexpected";
            var sha = compiler ? IverilogSha : VvpSha;
            if (mode == FakeMode.BadPin && !version && !compiler) sha = new string('c', 64);
            return Task.FromResult(new ExternalSimulationToolResult(cmd.ToolId, sha, exit,
                stdout, !version && !compiler && mode == FakeMode.RuntimeDiagnostic
                    ? "warning: simulation diagnostic\n" : "",
                mode == FakeMode.Truncated && !version && !compiler,
                ExternalSimulationDigests.Text(cmd.ToolId + string.Join("|", cmd.Arguments))));
        }
    }

    private static string GoodWaveform(ExternalSimulationScenario scenario)
    {
        var output = scenario.Ports.Single(p => p.Direction == ExternalSimulationDirection.Output);
        return "$date\n fixture\n$end\n$version\n test\n$end\n" +
            "$timescale\n 1ns\n$end\n$scope module cw_ext03_tb $end\n" +
            "$var wire " + output.Width + " ! " + output.Name +
            " [" + (output.Width - 1) + ":0] $end\n" +
            "$upscope $end\n$enddefinitions $end\n#0\n$dumpvars\nb0 !\n$end\n#1\n";
    }

    private sealed class CancelAfterExecutionTransport(
        IExternalSimulationTransport inner, CancellationTokenSource cancellation)
        : IExternalSimulationTransport
    {
        public async Task<ExternalSimulationToolResult> ExecuteAsync(
            ExternalSimulationToolCommand command, CancellationToken ct)
        {
            var result = await inner.ExecuteAsync(command, ct);
            if (command.ToolId == "vvp" && command.Arguments.Count > 0 &&
                command.Arguments[0] == "-n")
                cancellation.Cancel();
            return result;
        }
    }

    private sealed class BridgeTransport(IHardwareToolBridge bridge) : IExternalSimulationTransport
    {
        public async Task<ExternalSimulationToolResult> ExecuteAsync(
            ExternalSimulationToolCommand command, CancellationToken ct)
        {
            var result = await bridge.InvokeAsync(new ToolInvocation(
                command.ToolId, command.Arguments, command.WorkingDirectory, command.Timeout), ct);
            return new ExternalSimulationToolResult(result.ToolId, result.ExecutableSha256,
                result.ExitCode, result.StandardOutput, result.StandardError,
                result.OutputTruncated, result.Audit?.DeterministicDigest ?? "");
        }
    }

    private static async Task Check(string name, Func<Task> test)
    {
        try { await test(); passes++; Console.WriteLine("PASS " + name); }
        catch (Exception e)
        {
            failures++;
            Console.Error.WriteLine("FAIL " + name + ": " + e);
        }
    }

    private static void Expect(ExternalSimulationObservation actual,
        ExternalSimulationStatus status, string diagnostic)
    {
        if (actual.Status != status || actual.DiagnosticCode != diagnostic)
            throw new Exception($"Expected {status}/{diagnostic}; got {actual.Status}/{actual.DiagnosticCode}: {actual.FailureReason}");
    }
}
