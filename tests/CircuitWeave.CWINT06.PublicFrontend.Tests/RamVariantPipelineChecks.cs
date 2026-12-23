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
using CircuitWeave.Verification.Scheduling;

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
            RamRankingCandidate[] incompleteRankingCandidates = rows
                .Where(row => row.Candidate is not null)
                .Select(row => new RamRankingCandidate(row.Candidate!, null))
                .ToArray();
            RamTargetRanking incompleteRanking = RamTargetComparison.Rank(incompleteRankingCandidates,
                ["latencyCycles"]);
            if (incompleteRanking.Status != "NotRun" ||
                incompleteRanking.Reason != "CompleteComparableTargetObservationsRequired" ||
                !incompleteRanking.Selections.IsEmpty || !incompleteRanking.ParetoSelections.IsEmpty ||
                !incompleteRanking.OrderedObservations.IsEmpty || incompleteRanking.Objectives is not ["latencyCycles"])
                throw new Exception("RAM target ranking inferred an outcome without complete target observations.");
            Console.WriteLine($"V3 exact issued implementations with no target observations preserve {incompleteRanking.Status}/{incompleteRanking.Reason} PASS");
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
        CheckModuloVerifierBounds();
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

    private static void CheckModuloVerifierBounds()
    {
        static ScheduleCertificate Check(ScheduleProblemInput problem)
        {
            IReadOnlyDictionary<string, ResourceDescriptor> descriptors = new Dictionary<string, ResourceDescriptor>();
            string digest = ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(problem, descriptors);
            var certificate = new ScheduleCertificate(digest,
                problem.Operations.Select(operation => new ScheduleAssignment(operation.Id, 0, null, null)).ToImmutableArray());
            ScheduleCertificateCheck result = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(problem, certificate, descriptors);
            if (!result.Feasible)
                throw new InvalidOperationException("Enabled modulo verifier refused an in-bound certificate: " + result.Refusal);
            return certificate;
        }

        ScheduleProblemInput operationBoundary = new("clk", 0, 1,
            Enumerable.Range(0, 1024).Select(index => new ScheduleOperationProfile($"op{index}", 0, null, true, null, 0)).ToImmutableArray(),
            [], []);
        _ = Check(operationBoundary);
        ScheduleProblemInput excessOperations = operationBoundary with
        {
            Operations = [.. operationBoundary.Operations, new("op1024", 0, null, true, null, 0)]
        };
        if (ScheduleCertificateVerifier.VerifyEnabledModuloCycles(excessOperations,
            new ScheduleCertificate(ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(excessOperations, new Dictionary<string, ResourceDescriptor>()),
                excessOperations.Operations.Select(operation => new ScheduleAssignment(operation.Id, 0, null, null)).ToImmutableArray()),
            new Dictionary<string, ResourceDescriptor>()) is not
            { Feasible: false, Refusal: "Clock profile, II, or bounded immutable input collections are invalid." })
            throw new InvalidOperationException("Enabled modulo verifier did not report its bounded-input refusal for 1025 operations.");

        ImmutableArray<ScheduleOperationProfile> pair =
            [new("source", 0, null, true, null, 0), new("target", 0, null, true, null, 0)];
        ScheduleProblemInput dependenceBoundary = new("clk", 0, 1, pair,
            Enumerable.Repeat(new ScheduleDependence("source", "target", 0, 0, ScheduleDependenceKind.Control), 16384).ToImmutableArray(), []);
        _ = Check(dependenceBoundary);
        ScheduleProblemInput excessDependences = dependenceBoundary with
        {
            Dependences = [.. dependenceBoundary.Dependences, new("source", "target", 0, 0, ScheduleDependenceKind.Control)]
        };
        var excessCertificate = new ScheduleCertificate(
            ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(excessDependences, new Dictionary<string, ResourceDescriptor>()),
            excessDependences.Operations.Select(operation => new ScheduleAssignment(operation.Id, 0, null, null)).ToImmutableArray());
        if (ScheduleCertificateVerifier.VerifyEnabledModuloCycles(excessDependences, excessCertificate,
            new Dictionary<string, ResourceDescriptor>()) is not
            { Feasible: false, Refusal: "Clock profile, II, or bounded immutable input collections are invalid." })
            throw new InvalidOperationException("Enabled modulo verifier did not report its bounded-input refusal for 16385 dependences.");
        var exhaustedProblem = new ScheduleProblemInput("clk", 10, 1,
            [new("source", 0, 0, true, null, 0), new("target", 0, 0, true, null, 0)],
            [new("source", "target", 1, 0, ScheduleDependenceKind.Control)], []);
        ModuloScheduleResult exhausted = ModuloScheduling.ScheduleModulo(exhaustedProblem,
            maximumStartCycle: 1, searchBudget: 1);
        if (exhausted.Outcome != ModuloScheduleOutcome.SearchExhausted || exhausted.Attempts != 1 ||
            exhausted.Certificate is not null)
            throw new InvalidOperationException("A one-attempt modulo search did not preserve SearchExhausted.");
        Type modulo = typeof(ModuloScheduling);
        MethodInfo enabled = modulo.GetMethod("ScheduleEnabledModulo", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Enabled modulo scheduler entry point is missing.");
        foreach (ScheduleDependence malformed in new[]
        {
            new ScheduleDependence("source", "source", 2, 1, (ScheduleDependenceKind)99),
            new ScheduleDependence("source", "target", 0, 0, ScheduleDependenceKind.EffectOrder),
            new ScheduleDependence("source", "source", 2, 1, ScheduleDependenceKind.Value),
            new ScheduleDependence("missing", "source", 2, 1, ScheduleDependenceKind.Control)
        })
        {
            ScheduleProblemInput malformedProblem = new("clk", 0, 1,
                [new("source", 1, null, true, null, 0), new("target", 0, null, true, null, 0)], [malformed], []);
            var malformedAssignments = malformedProblem.Operations
                .Select(operation => new ScheduleAssignment(operation.Id, 0, null, null)).ToImmutableArray();
            var malformedCertificate = new ScheduleCertificate(
                ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(malformedProblem, new Dictionary<string, ResourceDescriptor>()),
                malformedAssignments);
            ScheduleCertificateCheck malformedCheck = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(
                malformedProblem, malformedCertificate, new Dictionary<string, ResourceDescriptor>());
            if (malformedCheck.Feasible || string.IsNullOrWhiteSpace(malformedCheck.Refusal))
                throw new InvalidOperationException($"Enabled-modulo verifier accepted malformed dependence {malformed.Kind}.");
            try
            {
                enabled.Invoke(null, [malformedProblem, new Dictionary<string, ResourceDescriptor>(), malformedAssignments,
                    CancellationToken.None]);
                throw new InvalidOperationException($"Enabled scheduler converted malformed {malformed.Kind} dependence into a schedule bound.");
            }
            catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
                refusal.Message == "Invalid recurrence dependence.") { }
        }
        CheckMissingResourceIdentity();
        CheckDuplicateBackingPools(enabled);
        Console.WriteLine("A2 enabled-modulo verifier limits 1024/1025 operations and 16384/16385 dependences PASS");
        Console.WriteLine("A2 malformed modulo kind/effect/value/identity refusals PASS");
        Console.WriteLine("A2 enabled verifier missing resource identity and typed RAM pool PASS");
        Console.WriteLine("A2 enabled scheduler/verifier reject aliased backing pools and accept distinct pools PASS");
        Console.WriteLine("A2 modulo search budget preserves SearchExhausted PASS");
    }

    private static void CheckMissingResourceIdentity()
    {
        var placeholder = new ResourceDescriptor("typed-placeholder", ResourceKind.FunctionalUnit,
            ResourceTimeDomain.EnabledCycles, "test", 1);
        foreach (string? resourceId in new string?[] { null, string.Empty })
        {
            ScheduleProblemInput malformed = new("clk", 0, 1,
                [new("op", 0, null, true, null, 0)], [],
                [new(resourceId!, 1, 1)]);
            var certificate = new ScheduleCertificate(new string('0', 64),
                [new ScheduleAssignment("op", 0, null, null)]);
            ScheduleCertificateCheck check = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(
                malformed, certificate, new Dictionary<string, ResourceDescriptor> { [placeholder.ResourceId] = placeholder });
            if (check.Feasible || check.Refusal != "Resource capacity/issue-interval model is invalid or unsupported.")
                throw new InvalidOperationException($"Enabled verifier did not reject resource ID '{resourceId ?? "<null>"}' before digest validation.");
        }

        const string typedRamPool = "mul/32/u";
        var descriptor = new ResourceDescriptor(typedRamPool, ResourceKind.FunctionalUnit,
            ResourceTimeDomain.EnabledCycles, "synthetic-typed-ram-pool", 1);
        ScheduleProblemInput valid = new("clk", 0, 1,
            [new("op", 0, null, true, typedRamPool, 1)], [],
            [new(typedRamPool, 1, 1)]);
        var descriptors = new Dictionary<string, ResourceDescriptor> { [typedRamPool] = descriptor };
        string digest = ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(valid, descriptors);
        var validCertificate = new ScheduleCertificate(digest,
            [new ScheduleAssignment("op", 0, typedRamPool, 0)]);
        ScheduleCertificateCheck first = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(valid, validCertificate, descriptors);
        ScheduleCertificateCheck replay = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(
            valid, validCertificate with { ProblemDigest = ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(valid, descriptors) }, descriptors);
        if (!first.Feasible || !replay.Feasible || first != replay ||
            ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(valid, descriptors) != digest ||
            validCertificate.Assignments is not [{ OperationId: "op", StartCycle: 0, ResourceId: typedRamPool, ResourceInstance: 0 }])
            throw new InvalidOperationException("Enabled verifier changed a valid typed RAM-pool digest, assignment, or result.");
    }

    private static void CheckDuplicateBackingPools(MethodInfo enabledScheduler)
    {
        const string firstId = "ram_pool_a";
        const string secondId = "ram_pool_b";
        ResourceDescriptor First(string backing) => new(firstId, ResourceKind.FunctionalUnit,
            ResourceTimeDomain.EnabledCycles, backing, 1);
        ResourceDescriptor Second(string backing) => new(secondId, ResourceKind.FunctionalUnit,
            ResourceTimeDomain.EnabledCycles, backing, 1);
        ScheduleProblemInput Problem() => new("clk", 0, 1,
            [new("op", 0, null, true, firstId, 1)], [],
            [new(firstId, 1, 1), new(secondId, 1, 1)]);
        ImmutableArray<ScheduleAssignment> assignments = [new("op", 0, firstId, 0)];

        ScheduleProblemInput duplicate = Problem();
        Dictionary<string, ResourceDescriptor> duplicateDescriptors = new(StringComparer.Ordinal)
        {
            [firstId] = First("same-physical-pool"),
            [secondId] = Second("same-physical-pool")
        };
        ScheduleCertificate duplicateCertificate = new(
            ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(duplicate, duplicateDescriptors), assignments);
        ScheduleCertificateCheck duplicateCheck = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(
            duplicate, duplicateCertificate, duplicateDescriptors);
        if (duplicateCheck.Feasible ||
            duplicateCheck.Refusal != "Resource capacity/issue-interval model is invalid or unsupported.")
            throw new InvalidOperationException("Enabled verifier accepted distinct IDs for one physical backing pool.");
        try
        {
            enabledScheduler.Invoke(null, [duplicate, duplicateDescriptors, assignments, CancellationToken.None]);
            throw new InvalidOperationException("Enabled scheduler accepted distinct IDs for one physical backing pool.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
            refusal.Message == "Enabled-cycle resource IDs must name distinct backing pools.") { }

        ScheduleProblemInput distinct = Problem();
        Dictionary<string, ResourceDescriptor> distinctDescriptors = new(StringComparer.Ordinal)
        {
            [firstId] = First("physical-pool-a"),
            [secondId] = Second("physical-pool-b")
        };
        ScheduleCertificate distinctCertificate = new(
            ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(distinct, distinctDescriptors), assignments);
        ScheduleCertificateCheck distinctCheck = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(
            distinct, distinctCertificate, distinctDescriptors);
        object? scheduled = enabledScheduler.Invoke(null,
            [distinct, distinctDescriptors, assignments, CancellationToken.None]);
        if (!distinctCheck.Feasible || scheduled is not ModuloScheduleResult
            { Outcome: ModuloScheduleOutcome.Scheduled, Certificate: not null })
            throw new InvalidOperationException("Distinct physical backing pools lost valid scheduler/verifier acceptance.");
    }

    private static void CheckLatchWriteProjection()
    {
        foreach (int statements in new[] { 4, 16, 64, 96, 123, 124, 125, 126, 127, 128 })
        {
            string body = string.Concat(Enumerable.Repeat(
                "result = unchecked((byte)(result + state[address] + data[address]));\n                        ", statements));
            string generatedSource = """
                public static class LatchRam
                {
                    public static byte Step(byte[] state, byte[] data, byte count)
                    {
                        byte result = 0;
                        for (int i = 0; i < count; i++, state[i & 3] = result)
                        {
                            int address = i & 3;
                """ + body + """
                        }
                        return result;
                    }
                }
                """;
            if (statements == 4)
                generatedSource = generatedSource.Replace("byte result = 0;", "byte result = 0; byte seed = state[0];", StringComparison.Ordinal)
                    .Replace("result + state[address] + data[address]", "result + state[address] + data[address] + seed", StringComparison.Ordinal);
            (int operations, int transfers, bool projectionAccepted) = Probe(generatedSource, statements == 4);
            if (statements <= 125 && (operations <= 0 || !projectionAccepted) ||
                statements == 126 && (operations != 1023 || projectionAccepted) ||
                statements >= 127 && (operations != -1 || projectionAccepted))
                throw new InvalidOperationException($"Unexpected generated projection outcome for {statements} statements.");
            Console.WriteLine($"A2 extracted generated statements={statements}; operations={operations}; transfers={transfers}; Project={projectionAccepted}");
        }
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
        var checkedPhaseOperations = reference.GetPhaseOperations();
        var checkedPhaseTransfers = reference.GetPhaseTransfers();
        if (checkedPhaseOperations.IsDefaultOrEmpty || checkedPhaseOperations.Any(operation =>
                operation is null || operation.InputOrders.IsDefault || string.IsNullOrWhiteSpace(operation.Opcode)) ||
            checkedPhaseTransfers.Any(transfer => transfer is null || string.IsNullOrWhiteSpace(transfer.ArgumentId) ||
                string.IsNullOrWhiteSpace(transfer.IncomingValueId)))
            throw new InvalidOperationException("The extractor did not expose a complete checked phase dataflow inventory.");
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
        MethodInfo verifyProjection = schedule.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(method => method.Name == "Verify" && method.GetParameters().Length == 7);
        verifyProjection.Invoke(null, [plan, reference, allocation, interval, certificate, CancellationToken.None, true]);
        var projectedSchedule = ((RamWritebackScheduleCertificate)certificate).Schedule;
        if (projectedSchedule.Assignments.IsDefaultOrEmpty ||
            projectedSchedule.Assignments.Any(assignment => assignment is null))
            throw new InvalidOperationException("Connected extracted Project omitted schedule assignments.");
        var writtenBanks = reference.BankLayouts.Where(bank => bank.Accesses.Any(access => access.IsWrite))
            .Select(bank => bank.Ordinal).ToHashSet();
        MethodInfo requirePending = schedule.GetMethod("RequirePendingImagePlacement", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Pending-image placement verifier is unavailable.");
        requirePending.Invoke(null, [certificate, writtenBanks, CancellationToken.None]);
        var oversizedTransfers = Enumerable.Range(0, 16385)
            .Select(index => new RamPhaseTransfer(latch, null, header, $"synthetic-overflow-{index}", "value"))
            .ToImmutableArray();
        var oversizedReference = new PhaseTransferOverlay(reference, reference.GetPhaseOperations(), oversizedTransfers);
        try
        {
            fullProjection.Invoke(null,
                [plan, oversizedReference, allocation, interval, CancellationToken.None, true, true]);
            throw new InvalidOperationException("Full BIR projection accepted an over-limit phase-transfer inventory.");
        }
        catch (TargetInvocationException error) when (error.InnerException?.GetType().Name == "RamWritebackProfileLimitException" &&
            error.InnerException.Message == "Full BIR writeback exceeds the phase transfer bound.") { }
        var oversizedOperations = Enumerable.Range(0, 1025)
            .Select(index => new RamPhaseOperation(latch, index, null, "SyntheticNoOp", null, null, [], null, false))
            .ToImmutableArray();
        var oversizedOperationReference = new PhaseTransferOverlay(reference, oversizedOperations,
            reference.GetPhaseTransfers());
        try
        {
            fullProjection.Invoke(null,
                [plan, oversizedOperationReference, allocation, interval, CancellationToken.None, true, true]);
            throw new InvalidOperationException("Full BIR projection accepted 1025 checked phase operations.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
            refusal.Message == "Full BIR writeback requires bounded checked phase dataflow.") { }
        Console.WriteLine($"A2 latch-write projection checked phase operations={checkedPhaseOperations.Length}, " +
            $"transfers={checkedPhaseTransfers.Length}; 1025-operation/16385-transfer refusals PASS");


        static (int Operations, int Transfers, bool Projected) Probe(string source, bool checkMaterializer)
        {
            static string Pin(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
            byte[] bytes = Encoding.UTF8.GetBytes(source);
            byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
            var inputs = new PinnedRoslynCandidateInputs("LatchRam.cs", "LatchRam",
                [("LatchRam.cs", bytes, Pin(bytes))], [("refs/0.dll", core, Pin(core))]);
            var binding = inputs.DescribeSource("synthetic-latch-probe", "0123456789abcdef0123456789abcdef01234567",
                "LatchRam", "Step", ["byte[]", "byte[]", "System.Byte"], "System.Byte");
            var request = new HardwareMemoryBirRequest(binding, "ram", "ram-step", "clk", "read_data",
                new byte[] { 1, 2, 3, 4 }, new Dictionary<int, ReadOnlyMemory<byte>> { [1] = new byte[] { 4, 3, 2, 1 } },
                HardwareMemoryAliasing.Disjoint, new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0"));
            IPersistentHardwareMemoryFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
            HardwareMemoryBirResult extracted = frontend.ExtractMemoryBir(request, CancellationToken.None);
            if (!extracted.Validation.Accepted || extracted.Bir is null)
                throw new InvalidOperationException("Generated latch probe extraction failed: " +
                    string.Join(" | ", extracted.Validation.Diagnostics.Select(d => d.Code + ": " + d.Message)));
            HardwareRamFsmPlan transaction = frontend.OpenTransactionPlan(request, extracted.Bir, CancellationToken.None)
                ?? throw new InvalidOperationException("Generated latch probe transaction is missing.");
            IRamTransactionState state = transaction.ReferenceState
                ?? throw new InvalidOperationException("Generated latch probe reference state is missing.");
            RamAllocationPlan allocation = transaction.Allocate(null, null, false, CancellationToken.None);
            ImmutableArray<RamPhaseOperation> operations;
            try { operations = state.GetPhaseOperations(); }
            catch (InvalidDataException error) when (error.Message == "Phase dataflow exceeds the supported operation bound.")
            { return (-1, -1, false); }
            ImmutableArray<RamPhaseTransfer> transfers = state.GetPhaseTransfers();
            int latchPhase = state.LoopBound.Phases.Single(p => p.Block == state.LoopBound.Latch).Phase;
            int headerPhase = state.LoopBound.Phases.Single(p => p.Block == state.LoopBound.Header).Phase;
            var plan = new RamWritebackPlan(allocation.BirSha256, new string('a', 64), new string('b', 64),
                new string('c', 64), latchPhase, headerPhase,
                state.BankLayouts.Where(bank => bank.Accesses.Any(access => access.IsWrite && access.Phase == latchPhase))
                    .SelectMany(bank => Enumerable.Range(0, bank.Elements).Select(i => $"cw_mem_{bank.Ordinal}_{i}"))
                    .ToImmutableArray());
            Type schedule = typeof(HardwareCompiler).Assembly.GetType("CircuitWeave.Orchestration.RamWritebackSchedule")!;
            int interval = (int)schedule.GetMethod("InitiationInterval", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [state.LoopBound, CancellationToken.None])!;
            MethodInfo project = schedule.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .Single(method => method.Name == "Create" && method.GetParameters().Length == 7);
            bool accepted = true;
            try
            {
                var certificate = (RamWritebackScheduleCertificate)project.Invoke(null,
                    [plan, state, allocation, interval, CancellationToken.None, true, true])!;
                MethodInfo verify = schedule.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                    .Single(method => method.Name == "Verify" && method.GetParameters().Length == 7);
                verify.Invoke(null, [plan, state, allocation, interval, certificate, CancellationToken.None, true]);
                MethodInfo pending = schedule.GetMethod("RequirePendingImagePlacement", BindingFlags.Static | BindingFlags.NonPublic)!;
                var writtenBanks = state.BankLayouts.Where(bank => bank.Accesses.Any(access => access.IsWrite))
                    .Select(bank => bank.Ordinal).ToHashSet();
                pending.Invoke(null, [certificate, writtenBanks, CancellationToken.None]);
                int captureIndex = Array.FindIndex(certificate.Schedule.Assignments.ToArray(), assignment => assignment.OperationId.StartsWith("capture:", StringComparison.Ordinal));
                if (captureIndex < 0) throw new InvalidOperationException("A2 capture assignment missing.");
                var changedAssignments = certificate.Schedule.Assignments.SetItem(captureIndex,
                    certificate.Schedule.Assignments[captureIndex] with { StartCycle = interval });
                var changedPlacement = certificate with { Schedule = certificate.Schedule with { Assignments = changedAssignments } };
                try
                {
                    pending.Invoke(null, [changedPlacement, writtenBanks, CancellationToken.None]);
                    throw new InvalidOperationException("A2 accepted a changed pending-image placement.");
                }
                catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
                    refusal.Message == "Pending-image placement differs from the physical bank binding.") { }
                int commitIndex = Array.FindIndex(certificate.Schedule.Assignments.ToArray(),
                    assignment => assignment.OperationId.StartsWith("commit:", StringComparison.Ordinal));
                if (commitIndex < 0) throw new InvalidOperationException("A2 commit assignment missing.");
                var assignments = certificate.Schedule.Assignments;
                void RejectPending(ImmutableArray<ScheduleAssignment> changed, string reason)
                {
                    try
                    {
                        pending.Invoke(null, [certificate with { Schedule = certificate.Schedule with { Assignments = changed } },
                            writtenBanks, CancellationToken.None]);
                        throw new InvalidOperationException("A2 accepted " + reason);
                    }
                    catch (TargetInvocationException error) when (error.InnerException is InvalidDataException) { }
                }
                RejectPending(assignments.RemoveAt(commitIndex), "missing bank commit");
                RejectPending(assignments.Add(assignments[captureIndex]), "duplicate bank capture");
                RejectPending(assignments.SetItem(commitIndex, assignments[commitIndex] with { ResourceInstance = 1 }),
                    "wrong bank resource instance");
                RejectPending(assignments.SetItem(captureIndex, assignments[captureIndex] with { ResourceId = "other" }),
                    "wrong bank resource identity");
                using (var canceled = new CancellationTokenSource())
                {
                    canceled.Cancel();
                    try
                    {
                        pending.Invoke(null, [certificate, writtenBanks, canceled.Token]);
                        throw new InvalidOperationException("A2 accepted cancelled pending placement.");
                    }
                    catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException) { }
                }
                try
                {
                    verify.Invoke(null, [plan, state, allocation, interval,
                        certificate with { PlanSha256 = new string('0', 64) }, CancellationToken.None, true]);
                    throw new InvalidOperationException("A2 accepted a changed certificate pin.");
                }
                catch (TargetInvocationException error) when (error.InnerException is InvalidDataException refusal &&
                        refusal.Message == "Writeback certificate differs from the selected BIR allocation and placement.") { }
                if (checkMaterializer)
                    CheckPublicWriteback(request, inputs, bytes);
            }
            catch (TargetInvocationException error) when (error.InnerException?.GetType().Name == "RamWritebackProfileLimitException" &&
                error.InnerException.Message == "Full BIR writeback exceeds the periodic operation bound.")
            { accepted = false; }
            return (operations.Length, transfers.Length, accepted);
        }
    }

    private static void CheckPublicWriteback(HardwareMemoryBirRequest request, PinnedRoslynCandidateInputs inputs, byte[] bytes)
    {
        string pin = Convert.ToHexStringLower(SHA256.HashData(bytes));
        using var work = new BoundedManagedWorkScheduler(1);
        var compiler = new HardwareCompiler(pin, pin, new BoundedRoslynHardwareFrontend(inputs), work,
            new CircuitWeave.Backend.Circt.ClockedRegisterSystemVerilogEmitter().Emit);
        var dir = Directory.CreateTempSubdirectory("cw-writeback-placement-");
        try
        {
            var store = new CompilerStageStore(dir.FullName);
            var compiled = compiler.CompileRamAsync(request, true, store, requireFsm: true).GetAwaiter().GetResult().Result;
            RamEvidenceMalformedChecks.CheckManifest(compiled);
            var parent = compiler.CompileMemoryBirAsync(request, store, stopAfter: CompilerStep.Hwir).GetAwaiter().GetResult();
            string parentPin = parent.CheckpointSha256 ?? throw new InvalidOperationException("Missing writeback parent.");
            var addParent = compiler.CompileMemoryBirAsync(request, store, stopAfter: CompilerStep.Hwir,
                temporalUnit: "add").GetAwaiter().GetResult();
            string addParentPin = addParent.CheckpointSha256 ?? throw new InvalidOperationException("Missing add architecture parent.");
            var alternative = compiler.CompileRamAsync(request, true, store, addParentPin, temporalUnit: "add")
                .GetAwaiter().GetResult().Result;
            if (compiled.Profile.Allocation?.Opcode is not null || alternative.Profile.Allocation?.Opcode != "add" ||
                compiled.HwirSha256 == alternative.HwirSha256 || compiled.Profile.Allocation?.BirSha256 != alternative.Profile.Allocation?.BirSha256)
                throw new InvalidOperationException("V3 ranking fixture did not issue distinct dedicated/add implementations from one BIR.");
            RamTargetRanking notRun = RamTargetComparison.Rank(
                [new(compiled, null), new(alternative, null)], ["latencyCycles"]);
            if (notRun.Status != "NotRun" || notRun.Reason != "CompleteComparableTargetObservationsRequired" ||
                !notRun.Selections.IsEmpty || !notRun.ParetoSelections.IsEmpty || !notRun.OrderedObservations.IsEmpty)
                throw new InvalidOperationException("V3 ranked implementations without target observations.");
            var candidate = compiler.PipelineFullBirRamWritebackAsync(request, store, parentPin, "dedicated", false).GetAwaiter().GetResult();
            if (candidate.Certificate is not { } certificate || candidate.CertificateSha256 is not { } certificatePin ||
                candidate.Result.Candidate is not { } lowered)
                throw new InvalidOperationException("Full BIR writeback did not produce validated HWIR and certificate.");
            var replay = compiler.ReplayFullBirRamWritebackAsync(request, store, parentPin, "dedicated", certificatePin,
                lowered.HwirSha256, false).GetAwaiter().GetResult();
            if (replay.CertificateSha256 != certificatePin || replay.Certificate?.PlanSha256 != certificate.PlanSha256 ||
                replay.Result.Candidate?.HwirSha256 != lowered.HwirSha256)
                throw new InvalidOperationException("Full BIR writeback replay changed its certificate or HWIR.");
            Console.WriteLine("V3 exact dedicated/add issued implementations with incomplete target observations preserve NotRun PASS");
            long writes = store.Metrics.LocalWrites;
            try
            {
                compiler.ReplayFullBirRamWritebackAsync(request, store, parentPin, "dedicated", new string('0', 64),
                    null, false).GetAwaiter().GetResult();
                throw new InvalidOperationException("Full BIR writeback accepted a changed certificate pin.");
            }
            catch (InvalidDataException error) when (error.Message == "Writeback certificate does not match the retained replay pin.") { }
            if (store.Metrics.LocalWrites != writes) throw new InvalidOperationException("Refused writeback replay published a checkpoint.");
            var report = compiler.ExploreRamStructureAsync(request, store, parent.BirCheckpointSha256,
                search: new(1, 2, 1, 2)).GetAwaiter().GetResult();
            // Exercise the report consumer against a real producer-issued report before
            // using it for folded replay. These mutations preserve unrelated pins so the
            // assertions cover inventory shape/order and frontier binding directly.
            var rankedReport = RamStructuralComparison.Rank(report, ["hwirNodes", "operations"]);
            if (rankedReport.IsDefaultOrEmpty || !rankedReport.Any(row => row.Selection == report.Pareto.Selections[0]))
                throw new InvalidOperationException("Producer-issued RAM report did not rank its claimed frontier.");
            void RejectReport(RamExplorationReport changed, string reason)
            {
                try
                {
                    RamStructuralComparison.Rank(changed, ["hwirNodes", "operations"]);
                    throw new InvalidOperationException("RAM report consumer accepted " + reason + ".");
                }
                catch (InvalidDataException) { }
            }
            RejectReport(report with { Variants = report.Variants.RemoveAt(0) }, "truncated variant metadata");
            RejectReport(report with { StructuralRows = report.StructuralRows.RemoveAt(0) }, "truncated structural rows");
            RejectReport(report with { Infeasible = report.Infeasible.Add(new RamInfeasibleSelection("dedicated", "synthetic-extra", null)) },
                "extra outcome outside the requested inventory");
            RejectReport(report with { Pareto = report.Pareto with { Selections = report.Pareto.Selections.Reverse().ToImmutableArray() } },
                "misordered claimed frontier");
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                var cancelled = compiler.ExploreFoldedRamAlternativesWithPrefixAsync(request, store, report,
                    TimeSpan.FromSeconds(30), cancellation.Token).GetAwaiter().GetResult();
                if (!cancelled.Cancelled || cancelled.IsComplete || !cancelled.Rows.IsEmpty)
                    throw new InvalidOperationException("Cancelled folded search returned completed rows.");
            }
            var folded = compiler.ExploreFoldedRamAlternativesWithPrefixAsync(request, store, report,
                TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            if (!folded.IsComplete || folded.Cancelled || folded.Rows.IsEmpty ||
                !folded.Rows.Select(row => row.Selection).SequenceEqual(report.Variants.Select(row => row.Selection)))
                throw new InvalidOperationException("Folded search did not return the ordered admitted parents.");
            try
            {
                compiler.ExploreFoldedRamAlternativesWithPrefixAsync(request, store,
                    report with { RequestSha256 = new string('0', 64) }, TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
                throw new InvalidOperationException("Folded search accepted a changed request pin.");
            }
            catch (InvalidDataException error) when (error.Message == "Folded search requires one bounded admitted RAM report.") { }
            if (report.Variants.IsEmpty) throw new InvalidOperationException("Missing folded lineage fixture.");
            var firstVariant = report.Variants[0];
            var firstRow = report.StructuralRows.Single(row => row.Selection == firstVariant.Selection);
            void RejectLineage(RamExplorationReport changed)
            {
                try
                {
                    compiler.ExploreFoldedRamAlternativesWithPrefixAsync(request, store, changed, TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
                    throw new InvalidOperationException("Folded search accepted changed parent lineage.");
                }
                catch (InvalidDataException error) when (error.Message == "Folded search parent differs from the admitted RAM report.") { }
            }
            var changedArchitecture = firstVariant with { ArchitectureCheckpointSha256 = firstVariant.BirCheckpointSha256 };
            RejectLineage(report with { Variants = report.Variants.SetItem(0, changedArchitecture) });
            var changedHwir = firstVariant with { HwirSha256 = firstVariant.BirSha256 };
            RejectLineage(report with
            {
                Variants = report.Variants.SetItem(0, changedHwir),
                StructuralRows = report.StructuralRows.Replace(firstRow, firstRow with
                { Metrics = firstRow.Metrics with { HwirSha256 = changedHwir.HwirSha256 } })
            });
            if (folded.Rows.Any(row => row.Disposition != RamFoldedDisposition.UnsupportedLoop || row.ScheduleRefusal is not null))
                throw new InvalidOperationException("Ineligible header was not rejected by folded search.");
            Console.WriteLine("A2/V1 folded search rejects ineligible header and changed parent architecture/HWIR pins PASS");
            Console.WriteLine("A2 public full-BIR writeback materialization and pinned replay PASS");
        }
        finally { dir.Delete(true); }
    }

    private sealed class PhaseTransferOverlay(IRamTransactionState inner,
        ImmutableArray<RamPhaseOperation> operations, ImmutableArray<RamPhaseTransfer> transfers) : IRamTransactionState
    {
        public string BirSha256 => inner.BirSha256;
        public RamLoopBound LoopBound => inner.LoopBound;
        public string? NextBlock => inner.NextBlock;
        public int EnabledEdges => inner.EnabledEdges;
        public int MaximumEnabledEdges => inner.MaximumEnabledEdges;
        public bool OutValid => inner.OutValid;
        public byte Result => inner.Result;
        public ulong ResultBits => inner.ResultBits;
        public ImmutableDictionary<string, int> FieldOrdinals => inner.FieldOrdinals;
        public ImmutableDictionary<string, ulong> CommittedFields => inner.CommittedFields;
        public ImmutableDictionary<string, RamBankSnapshot> Banks => inner.Banks;
        public ImmutableArray<RamBankLayout> BankLayouts => inner.BankLayouts;
        public RamMemorySsaView? MemorySsa => inner.MemorySsa;
        public ImmutableArray<RamFieldLayout> FieldLayouts => inner.FieldLayouts;
        public ImmutableArray<RamPhaseOperation> GetPhaseOperations(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            return operations;
        }
        public ImmutableArray<RamPhaseTransfer> GetPhaseTransfers(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            return transfers;
        }
        public ImmutableArray<RamPhaseBranch> GetPhaseBranches(CancellationToken token = default) =>
            inner.GetPhaseBranches(token);
        public bool TryReadLastValue(string block, string value, out ulong bits) =>
            inner.TryReadLastValue(block, value, out bits);
        public IRamTransactionState RisingEdge(bool reset, bool enable, ReadOnlySpan<ulong> inputs,
            CancellationToken token = default) => inner.RisingEdge(reset, enable, inputs, token);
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
        await CheckRetainedStageCopies(compiler, request, directory);
    }

    private static async Task CheckRetainedStageCopies(HardwareCompiler compiler, HardwareMemoryBirRequest request, string directory)
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        string goodDir = Path.Combine(directory, "owned-stage-good");
        string badDir = Path.Combine(directory, "owned-stage-bad");
        string recoveryDir = Path.Combine(directory, "owned-stage-recovery");
        Directory.CreateDirectory(goodDir);
        Directory.CreateDirectory(badDir);
        Directory.CreateDirectory(recoveryDir);
        var retained = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int commits = 0, opens = 0;
        var good = new CompilerStageStore(goodDir, (_, offered, _) =>
        {
            commits++;
            using var json = System.Text.Json.JsonDocument.Parse(offered);
            var root = json.RootElement;
            byte[] payload = root.GetProperty("Payload").GetBytesFromBase64();
            if (Hash(payload) != root.GetProperty("PayloadSha256").GetString())
                throw new Exception("Offered stage payload digest differs from its encoded bytes.");
            retained.Add(Hash(offered), offered.ToArray());
            offered[^1] ^= 1; // The callback owns its copy only.
        }, (address, _) => { opens++; return retained.GetValueOrDefault(address)?.ToArray(); })
        { RequireRetainedOwnership = true };
        var published = await compiler.CompileMemoryBirAsync(request, good, stopAfter: CompilerStep.Bir);
        if (published.BirCheckpointSha256 is not { } address || commits == 0 || opens != commits ||
            !retained.TryGetValue(address, out var exact) ||
            !File.ReadAllBytes(Path.Combine(goodDir, address + ".cw-stage")).SequenceEqual(exact))
            throw new Exception("Published local stage differs from the authoritative retained copy.");
        int recoveryReads = 0;
        var recovery = new CompilerStageStore(recoveryDir,
            (_, _, _) => throw new Exception("Recovery republished a retained stage."),
            (pin, _) => { recoveryReads++; return retained.GetValueOrDefault(pin)?.ToArray(); })
        { RequireRetainedOwnership = true };
        var recovered = await compiler.CompileMemoryBirAsync(request, recovery, address, stopAfter: CompilerStep.Bir);
        if (recovered.BirCheckpointSha256 != address || recoveryReads == 0)
            throw new Exception("Exact retained stage recovery failed.");
        byte[]? corrupted = null;
        int rejectedCommits = 0;
        var bad = new CompilerStageStore(badDir, (_, offered, _) =>
        {
            rejectedCommits++;
            offered[^1] ^= 1;
            corrupted = offered;
        }, (_, _) => corrupted) { RequireRetainedOwnership = true };
        try
        {
            await compiler.CompileMemoryBirAsync(request, bad, stopAfter: CompilerStep.Bir);
            throw new Exception("Corrupted retained stage was published.");
        }
        catch (InvalidDataException ex) when (ex.Message == "Workspace did not retain the exact compiler stage manifest.") { }
        if (rejectedCommits != 1 || Directory.EnumerateFiles(badDir, "*.cw-stage").Any() ||
            File.Exists(Path.Combine(badDir, ".cw-stage.pending")))
            throw new Exception("Refused retained stage became visible locally.");
        Console.WriteLine("R1 retained stage owned bytes, mutation refusal and recovery PASS");
    }
}
