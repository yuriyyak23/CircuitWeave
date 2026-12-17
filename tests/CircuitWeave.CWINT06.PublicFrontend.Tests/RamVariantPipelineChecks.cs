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
                public static byte Step(byte[] state, byte[] data, byte count)
                {
                    byte result = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int address = (i & 6) | (i & 1);
                        if ((i & 1) == 0)
                            result = unchecked((byte)(state[address] * 3 + data[address]));
                        else
                            result = unchecked((byte)(data[address] * 5 + state[address]));
                        state[address] = result;
                    }
                    return result;
                }
            }
            """;
        static string Pin(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        var bytes = Encoding.UTF8.GetBytes(source);
        var metadata = new[] { typeof(object).Assembly.Location, typeof(System.Runtime.GCSettings).Assembly.Location }
            .Distinct().Select((path, i) =>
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
            work, _ => throw new InvalidOperationException("Unexpected backend."));
        var dir = Directory.CreateTempSubdirectory("cw-ram-");
        try
        {
            var store = new CompilerStageStore(dir.FullName);
            var common = await compiler.CompileMemoryBirAsync(request, store, stopAfter: CompilerStep.Bir);
            if (common.BirCheckpointSha256 is not { } pin)
                throw new Exception(string.Join(" / ", common.Validation.Diagnostics.Select(d => d.Message)));
            int scans = 0;
            var reopened = new CompilerStageStore(dir.FullName) { WorkspaceCheckpoints = _ => { scans++; return [pin]; } };
            var discovered = await compiler.CompileMemoryBirAsync(request, reopened, stopAfter: CompilerStep.Bir);
            if (discovered.BirCheckpointSha256 != pin || scans != 1) throw new Exception("BIR discovery failed.");
            var rows = await compiler.CompileRamVariantsAsync(request, reopened, pin, search: new(1, 2, 1, 2));
            if (rows.Length < 4 || rows.Any(r => r.BirCheckpointSha256 != pin) || scans != 1)
                throw new Exception("Explicit variants failed to share a single checkpoint.");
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
                    var failed = await compiler.CompileAsync(new ClockedCompilationRequest(restored.Validation, true));
                    if (failed.Outcome != CompilerOutcome.BackendFailed ||
                        failed.OpenPartialHwir(Pin(bytes), Pin(bytes)).CanonicalDigest != design.CanonicalDigest)
                        throw new Exception("Backend failure lost its validated HWIR.");
                }
                if (execution.Logical.Result != 42 || !execution.Logical.Banks.Values.Any(b => b.Elements.SequenceEqual(data)) ||
                    !execution.Logical.Banks.Values.Any(b => b.Writes == 10 && b.Elements[0] == 255 && b.Elements[1] == 42))
                    throw new Exception("Unexpected memory trace.");
            }
        }
        finally { dir.Delete(true); }
    }
}
