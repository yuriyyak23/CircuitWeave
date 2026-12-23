using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;

internal static class Sem1ConditionalHelperChecks
{
    public static void Run()
    {
        foreach (bool useWhile in new[] { false, true })
        foreach (bool alias in new[] { false, true })
        foreach (int memoryMode in new[] { 0, 1, 2 })
        foreach (int effectOrder in new[] { 0, 1, 2 })
        {
            bool memoryAlias = memoryMode != 0;
            bool grouped = memoryMode == 2;
            const string increment = "state[address] = unchecked((byte)(state[address] + 1)); ";
            string body = (effectOrder == 1 ? increment : "") + """
                if ((i & 1) == 0) {
                    first.Update(state[address], 3, data[address]);
                    result = first.Value;
                } else {
                    second.Update(data[address], 5, state[address]);
                    result = second.Value;
                }
                state[address] = result;
                """ + (effectOrder == 2 ? increment : "");
            string loop = useWhile
                ? "int i = 0; while (i < count) { int address = (i & 6) | (i & 1); " + body + " i++; }"
                : "for (int i = 0; i < count; i++) { int address = (i & 6) | (i & 1); " + body + " }";
            string source = """
                public static class MemoryFixture {
                    private sealed class Accumulator {
                        public byte Value;
                        public void Update(byte input, int factor, byte delta) {
                            Value = unchecked((byte)(Value + input * factor + delta));
                        }
                    }
                    public static byte Step(byte[] state, byte[] data, byte count) {
                        var first = new Accumulator();
                        var second =
                """ + (alias ? " first; " : " new Accumulator(); ") + """
                        byte result = 0;
                """ + loop + " return result; } }";
            if (grouped)
                source = source.Replace("byte[] data, byte count", "byte[] data, byte[] other, byte count", StringComparison.Ordinal)
                    .Replace("second.Update(data[address]", "second.Update(other[address]", StringComparison.Ordinal);
            byte[] bytes = Encoding.UTF8.GetBytes(source);
            static string Pin(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
            byte[] reference = File.ReadAllBytes(typeof(object).Assembly.Location);
            var inputs = new PinnedRoslynCandidateInputs("MemoryFixture.cs", "MemoryFixture",
                [("MemoryFixture.cs", bytes, Pin(bytes))], [("refs/core.dll", reference, Pin(reference))]);
            var binding = inputs.DescribeSource("diagnostic-fixture", "0123456789abcdef0123456789abcdef01234567",
                "MemoryFixture", "Step", grouped ? ["byte[]", "byte[]", "byte[]", "System.Byte"] : ["byte[]", "byte[]", "System.Byte"], "System.Byte");
            byte[] state = [255, 2, 3, 4, 5, 6, 7, 8], data = [2, 4, 6, 8, 10, 12, 14, 16];
            byte[] originalState = state.ToArray(), originalData = data.ToArray();
            var request = new HardwareMemoryBirRequest(binding, "ram", "ram-step", "clk", "read_data", state,
                grouped ? new Dictionary<int, ReadOnlyMemory<byte>> { [2] = data } :
                    memoryAlias ? new Dictionary<int, ReadOnlyMemory<byte>>() : new Dictionary<int, ReadOnlyMemory<byte>> { [1] = data },
                grouped ? HardwareMemoryAliasing.ExplicitGroups : memoryAlias ? HardwareMemoryAliasing.AllSameStorage : HardwareMemoryAliasing.Disjoint,
                new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0"))
            { MemoryBackings = grouped ? ImmutableSortedDictionary<int, int>.Empty.Add(0, 0).Add(1, 0).Add(2, 2) : null };
            IPersistentHardwareMemoryFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
            var extracted = frontend.ExtractMemoryBir(request, CancellationToken.None);
            if (!extracted.Validation.Accepted || extracted.Bir is null)
                throw new InvalidOperationException($"SEM1 {(useWhile ? "while" : "for")} alias={alias} helper extraction: " +
                    string.Join(" | ", extracted.Validation.Diagnostics.Select(d => d.Message)));
            var plan = frontend.OpenTransactionPlan(request, extracted.Bir, CancellationToken.None)
                ?? throw new InvalidOperationException("Missing SEM1 transaction plan.");
            if (plan.ReferenceState?.BankLayouts.Length != (memoryMode == 1 ? 1 : 2))
                throw new InvalidOperationException($"SEM1 memory alias={memoryAlias} did not retain the expected physical banks.");
            var dir = Directory.CreateTempSubdirectory("cw-sem1-helper-");
            try
            {
            using var work = new BoundedManagedWorkScheduler(1);
            var compiler = new HardwareCompiler(Pin(bytes), Pin(bytes), new BoundedRoslynHardwareFrontend(inputs),
                work, new CircuitWeave.Backend.Circt.ClockedRegisterSystemVerilogEmitter().Emit);
            var compiled = compiler.CompileRamAsync(request, false, new CompilerStageStore(dir.FullName), requireFsm: true).GetAwaiter().GetResult().Result;
            // Exercise the full byte-sized iteration domain as well as short paths. This
            // catches wraparound and late-iteration alias/effect ordering regressions.
            foreach (byte count in new byte[] { 0, 1, 2, 5, 10, byte.MaxValue })
            {
                var expected = state.ToArray();
                byte[] sums = [0, 0];
                byte result = 0;
                for (int i = 0; i < count; i++)
                {
                    int address = (i & 6) | (i & 1);
                    if (effectOrder == 1) expected[address] = unchecked((byte)(expected[address] + 1));
                    byte datum = memoryAlias ? expected[address] : data[address];
                    int term = (i & 1) == 0 ? expected[address] * 3 + datum : (grouped ? data[address] : datum) * 5 + expected[address];
                    int slot = alias ? 0 : i & 1;
                    result = sums[slot] = unchecked((byte)(sums[slot] + term));
                    expected[address] = result;
                    if (effectOrder == 2) expected[address] = unchecked((byte)(expected[address] + 1));
                }
                var execution = plan.ReferenceState!.RisingEdge(true, false, [count]);
                execution = execution.RisingEdge(false, true, [count]);
                for (int edge = 0; !execution.OutValid && edge <= execution.MaximumEnabledEdges; edge++)
                {
                    var held = execution.RisingEdge(false, false, []);
                    if (!ReferenceEquals(held, execution)) throw new InvalidOperationException("SEM1 stall advanced execution.");
                    execution = execution.RisingEdge(false, true, [count]);
                }
                if (!execution.OutValid || execution.Result != result ||
                    !execution.Banks.Values.Any(bank => bank.Elements.SequenceEqual(expected)) ||
                    memoryMode != 1 && !execution.Banks.Values.Any(bank => bank.Elements.SequenceEqual(data)))
                    throw new InvalidOperationException($"SEM1 {(useWhile ? "while" : "for")} alias={alias} helper mismatch for count={count}; " +
                        $"valid={execution.OutValid}, result={execution.Result}/{result}, expected=[{string.Join(',', expected)}], " +
                        $"banks=[{string.Join(";", execution.Banks.Values.Select(b => string.Join(',', b.Elements)))}].");
                var trace = new RamHwirTrace(compiled);
                trace.RisingEdge(true, false, []);
                trace.RisingEdge(false, true, [count]);
                for (int edge = 0; !trace.Reference.Logical.OutValid && edge <= trace.Reference.MaximumEnabledEdges; edge++)
                {
                    var held = trace.Reference;
                    trace.RisingEdge(false, false, []);
                    if (!ReferenceEquals(held, trace.Reference)) throw new InvalidOperationException("SEM1 HWIR stall advanced execution.");
                    trace.RisingEdge(false, true, [count]);
                }
                var logical = trace.Reference.Logical;
                if (!logical.OutValid || logical.Result != result ||
                    !logical.Banks.Values.Any(bank => bank.Elements.SequenceEqual(expected)) ||
                    memoryMode != 1 && !logical.Banks.Values.Any(bank => bank.Elements.SequenceEqual(data)))
                    throw new InvalidOperationException($"SEM1 {(useWhile ? "while" : "for")} alias={alias} HWIR mismatch for count={count}.");

                // Reset the same physical trace after completion, then reset again
                // in flight. Both resets must restore the original bank image.
                trace.RisingEdge(true, false, []);
                if (trace.Reference.Phase != 0 || trace.Reference.EnabledEdges != 0 ||
                    !trace.Reference.Logical.Banks.Values.Any(bank => bank.Elements.SequenceEqual(state)))
                    throw new InvalidOperationException("SEM1 HWIR reset did not restore the initial bank.");
                trace.RisingEdge(false, true, [count]);
                trace.RisingEdge(true, true, []); // Reset dominates enable.
                if (trace.Reference.Phase != 0 || trace.Reference.EnabledEdges != 0)
                    throw new InvalidOperationException("SEM1 in-flight HWIR reset did not clear execution.");
                trace.RisingEdge(false, true, [count]);
                for (int edge = 0; !trace.Reference.Logical.OutValid && edge <= trace.Reference.MaximumEnabledEdges; edge++)
                    trace.RisingEdge(false, true, [count]);
                var repeated = trace.Reference.Logical;
                if (!repeated.OutValid || repeated.Result != result ||
                    !repeated.Banks.Values.Any(bank => bank.Elements.SequenceEqual(expected)) ||
                    memoryMode != 1 && !repeated.Banks.Values.Any(bank => bank.Elements.SequenceEqual(data)))
                    throw new InvalidOperationException("SEM1 HWIR reset/replay differs from the oracle.");

                var replay = execution.RisingEdge(true, false, []);
                replay = replay.RisingEdge(false, true, [count]);
                for (int edge = 0; !replay.OutValid && edge <= replay.MaximumEnabledEdges; edge++)
                    replay = replay.RisingEdge(false, true, [count]);
                if (!replay.OutValid || replay.Result != result ||
                    !replay.Banks.Values.Any(bank => bank.Elements.SequenceEqual(expected)) ||
                    memoryMode != 1 && !replay.Banks.Values.Any(bank => bank.Elements.SequenceEqual(data)))
                    throw new InvalidOperationException($"SEM1 {(useWhile ? "while" : "for")} alias={alias} reset replay mismatch for count={count}.");
                if (!state.SequenceEqual(originalState) || !data.SequenceEqual(originalData))
                    throw new InvalidOperationException("SEM1 execution mutated caller-owned input arrays.");
            }
            }
            finally { dir.Delete(true); }
        }
        Console.WriteLine("SEM1 conditional receiver and RAM alias/disjoint for/while and count boundaries PASS");
    }
}
