using System.Security.Cryptography;
using System.Collections.Immutable;
using System.Text;
using System.Reflection;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;

internal static class RamVariantPipelineChecks
{
    public static async Task Run(bool replayOnly = false)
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
        IPersistentHardwareMemoryFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
        HardwareMemoryBirResult extracted = frontend.ExtractMemoryBir(request, CancellationToken.None);
        if (!extracted.Validation.Accepted || extracted.Bir is null)
            throw new InvalidOperationException("Synthetic RAM BIR extraction failed.");
        HardwareRamFsmPlan transaction = frontend.OpenTransactionPlan(request, extracted.Bir, CancellationToken.None)
            ?? throw new InvalidOperationException("Synthetic RAM transaction plan is missing.");
        var allocated = transaction.Allocate(null, null, false, CancellationToken.None);
        if (transaction.ReferenceState is null || transaction.ReferenceState.BirSha256 != extracted.BirSha256 ||
            allocated.BirSha256 != extracted.BirSha256)
            throw new InvalidOperationException("RAM transaction and allocation do not bind the exact BIR.");
        CheckWritebackProjectionEntry(transaction.ReferenceState, allocated);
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
            // Reopen the same synthetic checkpoint through a separate store instance.
            var replayStore = new CompilerStageStore(dir.FullName);
            var replayed = await compiler.CompileMemoryBirAsync(request, replayStore, pin, stopAfter: CompilerStep.Bir);
            if (replayed.BirCheckpointSha256 != pin)
                throw new Exception("BIR replay changed the checkpoint address.");

            // A canceled variant search must not publish additional stage checkpoints.
            using (var cancellation = new CancellationTokenSource())
            {
                long writes = replayStore.Metrics.LocalWrites;
                cancellation.Cancel();
                try
                {
                    await compiler.ExploreRamStructureAsync(request, replayStore, pin,
                        token: cancellation.Token, search: new(1, 2, 1, 2));
                    throw new Exception("Canceled RAM structural search completed.");
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                if (replayStore.Metrics.LocalWrites != writes)
                    throw new Exception("Canceled RAM structural search wrote a checkpoint.");
            }

            var movedSnapshot = new HardwareCompiler(Pin(bytes), Pin([0]), new BoundedRoslynHardwareFrontend(inputs),
                work, _ => throw new InvalidOperationException("Replay unexpectedly reached the backend."));
            long writesBeforeStaleReplay = replayStore.Metrics.LocalWrites;
            try
            {
                await movedSnapshot.CompileMemoryBirAsync(request, replayStore, pin, stopAfter: CompilerStep.Bir);
                throw new Exception("A BIR checkpoint from another snapshot was accepted.");
            }
            catch (InvalidDataException ex) when (Equals(ex.Data["reasonCode"], "incompatibleMemoryCheckpoint")) { }
            if (replayStore.Metrics.LocalWrites != writesBeforeStaleReplay)
                throw new Exception("A refused replay wrote to the checkpoint store.");
            await CheckRetainedOwnership(compiler, request, dir.FullName, pin);
            if (replayOnly)
            {
                Console.WriteLine("SEM2 RAM BIR snapshot replay and R1 retained ownership PASS");
                return;
            }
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

    public static async Task CheckStraightLineProjection()
    {
        CheckLatchWriteProjection();
        const string source = """
            public static class StraightRam
            {
                public static byte Step(byte[] state, byte[] data, byte count)
                {
                    byte result = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int address = i & 3;
                        result = unchecked((byte)(state[address] + data[address]));
                        state[address] = result;
                    }
                    return result;
                }
            }
            """;
        static string Pin(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        byte[] bytes = Encoding.UTF8.GetBytes(source);
        byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
        var inputs = new PinnedRoslynCandidateInputs("StraightRam.cs", "StraightRam",
            [("StraightRam.cs", bytes, Pin(bytes))], [("refs/0.dll", core, Pin(core))]);
        var binding = inputs.DescribeSource("synthetic-straight-ram", "0123456789abcdef0123456789abcdef01234567",
            "StraightRam", "Step", ["byte[]", "byte[]", "System.Byte"], "System.Byte");
        var request = new HardwareMemoryBirRequest(binding, "ram", "ram-step", "clk", "read_data",
            new byte[] { 1, 2, 3, 4 }, new Dictionary<int, ReadOnlyMemory<byte>> { [1] = new byte[] { 4, 3, 2, 1 } },
            HardwareMemoryAliasing.Disjoint, new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0"));
        IPersistentHardwareMemoryFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
        var extracted = frontend.ExtractMemoryBir(request, CancellationToken.None);
        if (!extracted.Validation.Accepted || extracted.Bir is null)
            throw new InvalidOperationException("Straight-line synthetic RAM BIR extraction failed: " +
                string.Join(" | ", extracted.Validation.Diagnostics.Select(d => d.Code + ": " + d.Message)));
        var transaction = frontend.OpenTransactionPlan(request, extracted.Bir, CancellationToken.None)
            ?? throw new InvalidOperationException("Straight-line synthetic RAM transaction missing.");
        var allocation = transaction.Allocate(null, null, false, CancellationToken.None);
        var schedule = typeof(HardwareCompiler).Assembly.GetType("CircuitWeave.Orchestration.RamWritebackSchedule")!;
        var interval = schedule.GetMethod("InitiationInterval", BindingFlags.Static | BindingFlags.NonPublic)!;
        var reference = transaction.ReferenceState ?? throw new InvalidOperationException("Straight-line RAM reference missing.");
        int cycles = (int)interval.Invoke(null, [reference.LoopBound, CancellationToken.None])!;
        if (cycles < 3 || allocation.BirSha256 != extracted.BirSha256)
            throw new InvalidOperationException("Straight-line RAM placement did not bind the extracted BIR.");
        int header = reference.LoopBound.Phases.Single(p => p.Block == reference.LoopBound.Header).Phase;
        int latch = reference.LoopBound.Phases.Single(p => p.Block == reference.LoopBound.Latch).Phase;
        var registers = reference.BankLayouts.Where(b => b.Accesses.Any(a => a.IsWrite))
            .Select(b => $"cw_mem_{b.Ordinal}_0").ToImmutableArray();
        var plan = new RamWritebackPlan(allocation.BirSha256, new string('a', 64), new string('b', 64),
            new string('c', 64), latch, header, registers);
        var fullProjection = schedule.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(m => m.Name == "Create" && m.GetParameters().Length == 7);
        // The legacy projection is a separate consumer of the period and register image.
        // The synthetic pins above are used only to exercise its input validation.
        var legacyCreate = schedule.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(m => m.Name == "Create" && m.GetParameters().Length == 3);
        foreach (int period in new[] { 2, 1024 })
        {
            var certificate = (RamWritebackScheduleCertificate)legacyCreate.Invoke(null,
                [plan, period, CancellationToken.None])!;
            if (certificate.InitiationInterval != period || certificate.Schedule.Assignments.IsDefaultOrEmpty)
                throw new InvalidOperationException("Legacy writeback period was not reflected in the certificate.");
        }
        foreach (int period in new[] { 1, 1025 })
        {
            try
            {
                legacyCreate.Invoke(null, [plan, period, CancellationToken.None]);
                throw new InvalidOperationException("Out-of-range writeback period was accepted.");
            }
            catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
                refusal.Message == "Invalid writeback period or register image.") { }
        }
        try
        {
            fullProjection.Invoke(null, [plan, reference, allocation, cycles, CancellationToken.None, true, false]);
            throw new InvalidOperationException("A non-latch write unexpectedly passed full BIR projection.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
            refusal.Message == "Invalid writeback access.") { }
        using var work = new BoundedManagedWorkScheduler(1);
        var compiler = new HardwareCompiler(Pin(bytes), Pin(bytes), new BoundedRoslynHardwareFrontend(inputs),
            work, new CircuitWeave.Backend.Circt.ClockedRegisterSystemVerilogEmitter().Emit);
        var dir = Directory.CreateTempSubdirectory("cw-straight-ram-");
        try
        {
            var store = new CompilerStageStore(dir.FullName);
            var bir = await compiler.CompileMemoryBirAsync(request, store, stopAfter: CompilerStep.Bir);
            if (bir.BirCheckpointSha256 is not { } pin) throw new InvalidOperationException("Straight-line BIR checkpoint missing.");
            var dedicated = await compiler.CompileMemoryBirAsync(request, store, pin, stopAfter: CompilerStep.Hwir);
            if (dedicated.CheckpointSha256 is not { } hwirPin)
                throw new InvalidOperationException("Straight-line dedicated HWIR checkpoint missing.");
            long writesBefore = store.Metrics.LocalWrites;
            try
            {
                await compiler.PipelineFullBirRamWritebackAsync(request, store, hwirPin, "dedicated", false);
                throw new InvalidOperationException("A write outside the latch was unexpectedly pipelined.");
            }
            catch (InvalidDataException error) when (error.Message == "Only writes confined to the loop latch can be pipelined.") { }
            if (store.Metrics.LocalWrites != writesBefore)
                throw new InvalidOperationException("Refused writeback changed the checkpoint store.");
            Console.WriteLine("A2 straight-line RAM latch refusal and retained checkpoint PASS");
        }
        finally { dir.Delete(true); }
    }

    private static void CheckLatchWriteProjection()
    {
        const string source = """
            public static class LatchRam
            {
                public static byte Step(byte[] state, byte[] data, byte count)
                {
                    byte result = 0;
                    for (int i = 0; i < count; i++, state[i & 3] = result)
                    {
                        int address = i & 3;
                        result = unchecked((byte)(state[address] + data[address]));
                    }
                    return result;
                }
            }
            """;
        static string Pin(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
        byte[] bytes = Encoding.UTF8.GetBytes(source);
        byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
        var inputs = new PinnedRoslynCandidateInputs("LatchRam.cs", "LatchRam",
            [("LatchRam.cs", bytes, Pin(bytes))], [("refs/0.dll", core, Pin(core))]);
        var binding = inputs.DescribeSource("synthetic-latch-ram", "0123456789abcdef0123456789abcdef01234567",
            "LatchRam", "Step", ["byte[]", "byte[]", "System.Byte"], "System.Byte");
        var request = new HardwareMemoryBirRequest(binding, "ram", "ram-step", "clk", "read_data",
            new byte[] { 1, 2, 3, 4 }, new Dictionary<int, ReadOnlyMemory<byte>> { [1] = new byte[] { 4, 3, 2, 1 } },
            HardwareMemoryAliasing.Disjoint, new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0"));
        IPersistentHardwareMemoryFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
        HardwareMemoryBirResult extracted = frontend.ExtractMemoryBir(request, CancellationToken.None);
        if (!extracted.Validation.Accepted || extracted.Bir is null)
            throw new InvalidOperationException("Synthetic latch-write RAM extraction failed: " +
                string.Join(" | ", extracted.Validation.Diagnostics.Select(d => d.Code + ": " + d.Message)));
        var transaction = frontend.OpenTransactionPlan(request, extracted.Bir, CancellationToken.None)
            ?? throw new InvalidOperationException("Synthetic latch-write RAM transaction is missing.");
        var reference = transaction.ReferenceState ?? throw new InvalidOperationException("Latch-write reference is missing.");
        var allocation = transaction.Allocate(null, null, false, CancellationToken.None);
        int latch = reference.LoopBound.Phases.Single(p => p.Block == reference.LoopBound.Latch).Phase;
        if (!reference.BankLayouts.SelectMany(bank => bank.Accesses).Any(access => access.IsWrite && access.Phase == latch))
            throw new InvalidOperationException("Synthetic for-incrementor fixture did not place a write in the latch phase.");
        int header = reference.LoopBound.Phases.Single(p => p.Block == reference.LoopBound.Header).Phase;
        var plan = new RamWritebackPlan(allocation.BirSha256, new string('a', 64), new string('b', 64),
            new string('c', 64), latch, header,
            reference.BankLayouts.Where(bank => bank.Accesses.Any(access => access.IsWrite && access.Phase == latch))
                .SelectMany(bank => Enumerable.Range(0, bank.Elements).Select(i => $"cw_mem_{bank.Ordinal}_{i}"))
                .ToImmutableArray());
        Type schedule = typeof(HardwareCompiler).Assembly.GetType("CircuitWeave.Orchestration.RamWritebackSchedule")!;
        int interval = (int)schedule.GetMethod("InitiationInterval", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [reference.LoopBound, CancellationToken.None])!;
        MethodInfo fullProjection = schedule.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(method => method.Name == "Create" && method.GetParameters().Length == 7);
        object certificate = fullProjection.Invoke(null,
            [plan, reference, allocation, interval, CancellationToken.None, true, false])
            ?? throw new InvalidOperationException("Full latch-write projection returned no certificate.");
        if (certificate.GetType().GetProperty("InitiationInterval")?.GetValue(certificate) is not int projected || projected != interval)
            throw new InvalidOperationException("Full latch-write projection changed its initiation interval.");
        Console.WriteLine("A2 synthetic for-incrementor latch-write full projection PASS");
    }

    private static void CheckWritebackProjectionEntry(IRamTransactionState reference, RamAllocationPlan allocation)
    {
        Type schedule = typeof(HardwareCompiler).Assembly.GetType("CircuitWeave.Orchestration.RamWritebackSchedule")
            ?? throw new InvalidOperationException("RAM writeback schedule type is unavailable.");
        MethodInfo intervalMethod = schedule.GetMethod("InitiationInterval", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("RAM writeback interval validator is unavailable.");
        try
        {
            intervalMethod.Invoke(null, [reference.LoopBound, CancellationToken.None]);
            throw new InvalidOperationException("Branched RAM body unexpectedly passed straight-line writeback validation.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
            refusal.Message == "Writeback requires a straight-line loop body.") { }

        MethodInfo analyze = schedule.GetMethod("AnalyzeHeaderFusion", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("RAM header-fusion projection entry is unavailable.");
        var plan = new RamWritebackPlan(allocation.BirSha256, new string('a', 64), new string('b', 64),
            new string('c', 64), 1, 0, System.Collections.Immutable.ImmutableArray<string>.Empty);
        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            try
            {
                analyze.Invoke(null, [plan, reference, allocation, canceled.Token, false]);
                throw new InvalidOperationException("Canceled full RAM projection was accepted.");
            }
            catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException) { }
        }
    }

    private static async Task CheckRetainedOwnership(HardwareCompiler compiler, HardwareMemoryBirRequest request,
        string directory, string pin)
    {
        // A synthetic ownership callback models the stage store boundary only.
        byte[] manifest = File.ReadAllBytes(Path.Combine(directory, pin + ".cw-stage"));
        bool ownsCheckpoint = true;
        int reads = 0;
        var ownedStore = new CompilerStageStore(directory,
            (_, _, _) => throw new Exception("Read-only replay attempted to publish a checkpoint."),
            (address, _) =>
            {
                if (address != pin) throw new Exception("Replay queried a different manifest address.");
                reads++;
                return ownsCheckpoint ? manifest : null;
            })
        {
            RequireRetainedOwnership = true
        };

        var opened = await compiler.CompileMemoryBirAsync(request, ownedStore, pin, stopAfter: CompilerStep.Bir);
        if (opened.BirCheckpointSha256 != pin || reads != 1)
            throw new Exception("Retained replay did not check exact workspace ownership once.");

        ownsCheckpoint = false;
        try
        {
            await compiler.CompileMemoryBirAsync(request, ownedStore, pin, stopAfter: CompilerStep.Bir);
            throw new Exception("Replay accepted a warm local checkpoint after ownership was revoked.");
        }
        catch (InvalidDataException ex) when (ex.Message == "Checkpoint is not retained by the current workspace project.") { }
        if (reads != 2 || ownedStore.Metrics.LocalWrites != 0 ||
            !File.ReadAllBytes(Path.Combine(directory, pin + ".cw-stage")).SequenceEqual(manifest))
            throw new Exception("Refused ownership check changed the local checkpoint or skipped the authority.");
    }
}
