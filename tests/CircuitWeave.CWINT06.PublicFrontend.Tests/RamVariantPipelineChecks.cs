using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;

internal static class RamVariantPipelineChecks
{
    public static async Task Run()
    {
        const string source = """
            public static class MemoryFixture
            {
                private sealed class Accumulator
                {
                    public byte Value;
                    public void Update(byte input, int factor, byte delta)
                    {
                        Value = unchecked((byte)(Value + input * factor + delta));
                    }
                }

                public static byte Step(byte[] state, byte[] data, byte count)
                {
                    var first = new Accumulator();
                    var second = new Accumulator();
                    byte result = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int address = (i & 6) | (i & 1);
                        if ((i & 1) == 0)
                        {
                            first.Update(state[address], 3, data[address]);
                            result = first.Value;
                        }
                        else
                        {
                            second.Update(data[address], 5, state[address]);
                            result = second.Value;
                        }
                        state[address] = result;
                    }
                    return result;
                }
            }
            """;
        static string Pin(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        var bytes = Encoding.UTF8.GetBytes(source);
        var metadata = new[] { typeof(object).Assembly.Location }
            .Select((path, i) =>
            {
                var reference = File.ReadAllBytes(path);
                return ($"refs/{i}.dll", reference, Pin(reference));
            }).ToArray();
        var inputs = new PinnedRoslynCandidateInputs("MemoryFixture.cs", "MemoryFixture",
            [("MemoryFixture.cs", bytes, Pin(bytes))], metadata);
        var binding = inputs.DescribeSource("diagnostic-fixture", "0123456789abcdef0123456789abcdef01234567",
            "MemoryFixture", "Step", ["byte[]", "byte[]", "System.Byte"], "System.Byte");
        byte[] state = [255, 2, 3, 4, 5, 6, 7, 8], data = [2, 4, 6, 8, 10, 12, 14, 16];
        var request = new HardwareMemoryBirRequest(binding, "ram", "ram-step", "clk", "read_data", state,
            new Dictionary<int, ReadOnlyMemory<byte>> { [1] = data }, HardwareMemoryAliasing.Disjoint,
            new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0"));
        using var work = new BoundedManagedWorkScheduler(1);
        var compiler = new HardwareCompiler(Pin(bytes), Pin(bytes), new BoundedRoslynHardwareFrontend(inputs),
            work, new CircuitWeave.Backend.Circt.ClockedRegisterSystemVerilogEmitter().Emit);
        var failing = new HardwareCompiler(Pin(bytes), Pin(bytes), new BoundedRoslynHardwareFrontend(inputs),
            work, _ => throw new InvalidOperationException("Unexpected backend."));
        var dir = Directory.CreateTempSubdirectory("cw-ram-");
        try
        {
            var store = new CompilerStageStore(dir.FullName);
            try
            {
                await compiler.CompileMemoryBirAsync(request with { MemoryAliasing = HardwareMemoryAliasing.Unspecified },
                    store, stopAfter: CompilerStep.Bir);
                throw new Exception("Unproven disjointness accepted.");
            }
            catch (InvalidDataException) { }
            var common = await compiler.CompileMemoryBirAsync(request, store, stopAfter: CompilerStep.Bir);
            if (common.BirCheckpointSha256 is not { } pin)
                throw new Exception(string.Join(" / ", common.Validation.Diagnostics.Select(d => d.Message)));
            try
            {
                await failing.CompileRamVariantsAsync(request, store, pin, emitRtl: true);
                throw new Exception("Failed variant unexpectedly completed.");
            }
            catch (RamVariantBackendException e)
            {
                var partial = e.Failure.OpenPartialHwir(Pin(bytes), Pin(bytes));
                var recovered = await compiler.CompileMemoryBirAsync(request, store, e.HwirCheckpoint);
                if (e.BirCheckpoint != pin || e.Selection != "dedicated" ||
                    e.ArchitectureCheckpoint != recovered.ArchitectureCheckpointSha256 ||
                    partial.CanonicalDigest != recovered.Validation.Validated?.CanonicalDigest)
                    throw new Exception("Partial stage lineage mismatch.");
            }
            int scans = 0;
            var reopened = new CompilerStageStore(dir.FullName) { WorkspaceCheckpoints = _ => { scans++; return [pin]; } };
            var discovered = await compiler.CompileMemoryBirAsync(request, reopened, stopAfter: CompilerStep.Bir);
            if (discovered.BirCheckpointSha256 != pin || scans != 1) throw new Exception("BIR discovery failed.");
            var rows = await compiler.CompileRamVariantsAsync(request, reopened, pin, emitRtl: true, search: new(1, 2, 1, 2));
            if (rows.Length < 4 || rows.Any(r => r.BirCheckpointSha256 != pin || r.RtlSha256 is null) || scans != 1)
                throw new Exception("Explicit variants failed to share a single checkpoint.");
            if (rows.Select(r => r.HwirSha256).Distinct().Count() < 3)
                throw new Exception("Expected distinct dedicated, shared and split-product datapaths.");
            Console.WriteLine("RAM candidate RTL: " + string.Join(" / ", rows.Select(r => r.Selection)));
            var expected = state.ToArray();
            byte[] sums = [0, 0];
            for (int i = 0; i < 10; i++)
            {
                int address = i & 7;
                int term = i % 2 == 0 ? expected[address] * 3 + data[address] : data[address] * 5 + expected[address];
                expected[address] = sums[i % 2] = unchecked((byte)(sums[i % 2] + term));
            }
            foreach (var row in rows)
            {
                var restored = await compiler.CompileMemoryBirAsync(request, reopened, row.HwirCheckpointSha256,
                    temporalUnit: row.Metrics.SharedOpcode);
                if (restored.Validation.Validated is not { } design || Pin(new CanonicalHwirSerializer().Serialize(design)) != row.HwirSha256)
                    throw new Exception("Changed design after resume.");
                var trace = new RamHwirTrace(row.Candidate!);
                trace.RisingEdge(false, true, [10]);
                trace.RisingEdge(true, false, []);
                do
                {
                    trace.RisingEdge(false, false, []);
                    trace.RisingEdge(false, true, [10]);
                } while (!trace.Reference.Logical.OutValid);
                var execution = trace.Reference;
                if (execution.RisingEdge(false, false, []) != execution) throw new Exception("Stall advanced execution.");
                if (row.Selection == "dedicated")
                {
                    var failed = await failing.CompileAsync(new ClockedCompilationRequest(restored.Validation, true));
                    if (failed.Outcome != CompilerOutcome.BackendFailed ||
                        failed.OpenPartialHwir(Pin(bytes), Pin(bytes)).CanonicalDigest != design.CanonicalDigest)
                        throw new Exception("Backend failure lost its validated HWIR.");
                }
                if (execution.Logical.Result != sums[1] || !execution.Logical.Banks.Values.Any(b => b.Elements.SequenceEqual(data)) ||
                    !execution.Logical.Banks.Values.Any(b => b.Writes == 10 && b.Elements.SequenceEqual(expected)))
                    throw new Exception("Unexpected memory trace.");
            }
        }
        finally { dir.Delete(true); }
    }
}
