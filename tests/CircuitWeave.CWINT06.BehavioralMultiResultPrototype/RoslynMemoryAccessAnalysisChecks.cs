using System.Collections.Immutable;
using System.Text;
using System.Security.Cryptography;
using System.Reflection;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class RoslynMemoryAccessAnalysisChecks
{
    private const string Repository = "diagnostic-fixture";
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private const string SourcePath = "MemoryFixture.cs";

    public static void Run()
    {
        CheckMemorySsaBoundariesAndCancellation();
        CheckTryInductionExtentBoundary();
        CheckInductionHelperRefusals();
        CheckBoundedHelperCalls();
        CheckBoundedRamReadPolarity();
        CheckSparseAddressMasks();
        CheckSourceDerivedMemoryExecution();
        const string positiveSource = """
            public static class MemoryFixture
            {
                public static byte Exchange(byte[] memory, byte value)
                {
                    byte previous = memory[0];
                    memory[1] = value;
                    return previous;
                }
            }
            """;
        var (frontend, bindingSource) = Build(positiveSource,
            "Exchange", ["byte[]", "System.Byte"]);
        var region = new HwMemoryRegionV1("bytes", 4);
        var view = new HwMemoryViewV1("bytes.whole", "bytes", 0, 4);
        SourceMemoryAccessReportV1 positive = frontend.AnalyzeMemoryAccesses(bindingSource, 0, region, view);
        Require(positive.SymbolDigest is { Length: 64 } && positive.Analysis.Accepted &&
            positive.Accesses.Select(access => (access.Kind, access.Offset, access.SequenceOrder)).SequenceEqual(
                new[] { (HwMemoryAccessKind.Read, 0UL, 0L), (HwMemoryAccessKind.Write, 1UL, 1L) }) &&
            positive.Analysis.Versions.Select(version =>
                (version.VersionBefore, version.VersionAfter, version.ObservedVersion)).SequenceEqual(
                new[] { (0L, 0L, (long?)0), (0L, 1L, (long?)null) }),
            "Pinned constant-index byte read/write did not preserve source order and region versions.");

        const string dynamicIndex = """
            public static class MemoryFixture
            {
                public static byte Read(byte[] memory, int index) => memory[index];
            }
            """;
        Refuse(dynamicIndex, "Read", ["byte[]", "System.Int32"], region, view,
            "dynamic index");

        const string alias = """
            public static class MemoryFixture
            {
                public static byte Read(byte[] memory)
                {
                    byte[] alias = memory;
                    return alias[0];
                }
            }
            """;
        Refuse(alias, "Read", ["byte[]"], region, view, "array alias");

        const string conditional = """
            public static class MemoryFixture
            {
                public static void Write(byte[] memory, bool enable, byte value)
                {
                    if (enable) memory[0] = value;
                }
            }
            """;
        Refuse(conditional, "Write", ["byte[]", "System.Boolean", "System.Byte"],
            region, view, "conditional access");

        const string outOfBounds = """
            public static class MemoryFixture
            {
                public static byte Read(byte[] memory) => memory[4];
            }
            """;
        var (boundsFrontend, boundsSource) = Build(outOfBounds, "Read", ["byte[]"]);
        SourceMemoryAccessReportV1 bounds = boundsFrontend.AnalyzeMemoryAccesses(boundsSource, 0, region, view);
        Require(bounds.SymbolDigest is null && !bounds.Analysis.Accepted &&
            bounds.Analysis.Diagnostics.Any(diagnostic => diagnostic.Code == "HWMEM0002"),
            "An out-of-view constant source access did not fail closed during source analysis.");

        Console.WriteLine("DiagnosticOnly Roslyn memory access analysis PASS; orderedReadWrite=passed; " +
            "refusals=dynamicIndex/alias/conditional; bounds=refused");
    }

    private static void CheckMemorySsaBoundariesAndCancellation()
    {
        var region = new HwMemoryRegionV1("bytes", 4);
        var view = new HwMemoryViewV1("bytes.whole", "bytes", 0, 4);
        var (roslynFrontend, roslynBinding) = Build(
            "public static class MemoryFixture { public static byte Read(byte[] memory) => memory[0]; }",
            "Read", ["byte[]"]);
        using (var preCancelled = new CancellationTokenSource())
        {
            preCancelled.Cancel();
            try
            {
                roslynFrontend.AnalyzeMemorySsa(roslynBinding, 0, region, view, preCancelled.Token);
                throw new InvalidOperationException("Roslyn memory SSA ignored pre-cancelled analysis.");
            }
            catch (OperationCanceledException) when (preCancelled.IsCancellationRequested) { }
        }
        static HwMemoryAccessV1 Access(int index, HwMemoryAccessKind kind) =>
            new("a" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), "bytes.whole",
                0, 1, index, kind);
        static HwMemoryEffectBlockV1 Block(string id, IReadOnlyList<string> predecessors,
            IReadOnlyList<string> successors, IReadOnlyList<HwMemoryAccessV1> accesses) =>
            new(id, predecessors, successors, accesses);

        var loopAccesses = Enumerable.Range(0, 512)
            .Select(index => Access(index, index == 0 ? HwMemoryAccessKind.Write : HwMemoryAccessKind.Read))
            .ToArray();
        HwMemoryEffectBlockV1[] validBlocks =
        [
            Block("entry", [], ["loop"], []),
            Block("loop", ["entry", "loop"], ["loop", "exit"], loopAccesses),
            Block("exit", ["loop"], [], [])
        ];
        HwMemorySsaAnalysisV1 valid = HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(
            region, [view], validBlocks, "entry", CancellationToken.None);
        Require(valid.Accepted && valid.Accesses.Count == 512 && valid.Phis.Any(phi => phi.BlockId == "loop") &&
            valid.Accesses.Skip(1).All(access => access.ReachingWriteAccessIds.Contains("a0")),
            "Exactly 512 effects with a loop-carried phi or dependency were not preserved.");

        HwMemoryEffectBlockV1[] oversizedEffects =
        [
            Block("entry", [], ["loop"], []),
            Block("loop", ["entry", "loop"], ["loop", "exit"], loopAccesses.Take(256).ToArray()),
            Block("exit", ["loop"], [], Enumerable.Range(512, 257)
                .Select(index => Access(index, HwMemoryAccessKind.Read)).ToArray())
        ];
        HwMemorySsaAnalysisV1 effectRefusal = HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(
            region, [view], oversizedEffects, "entry", CancellationToken.None);
        Require(!effectRefusal.Accepted && effectRefusal.Diagnostics.Any(diagnostic => diagnostic.Code == "HWMEM0003"),
            "513 effects spread across multiple blocks did not fail with HWMEM0003.");

        using (var cancellation = new CancellationTokenSource())
        {
            var cancellableAccesses = new EnumeratingList<HwMemoryAccessV1>(loopAccesses, cancellation, cancelOnEnumeration: 4);
            HwMemoryEffectBlockV1[] cancellableBlocks =
            [
                Block("entry", [], ["loop"], []),
                Block("loop", ["entry", "loop"], ["loop", "exit"], cancellableAccesses),
                Block("exit", ["loop"], [], [])
            ];
            try
            {
                HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(region, [view], cancellableBlocks, "entry", cancellation.Token);
                throw new InvalidOperationException("Memory SSA ignored cancellation at the fixed-point boundary.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            Require(cancellableAccesses.EnumerationCount == 4,
                "Cancellation was not triggered while ordered loop effects were materialized.");
        }

        using (var cancellation = new CancellationTokenSource())
        {
            var oversizedEdges = new EnumeratingList<string>(["entry", "loop", "exit", "unexpected"],
                cancellation, throwOnEnumeration: true);
            HwMemoryEffectBlockV1[] malformedEdges =
            [
                Block("entry", [], ["loop"], []),
                Block("loop", ["entry", "loop"], oversizedEdges, []),
                Block("exit", ["loop"], [], [])
            ];
            HwMemorySsaAnalysisV1 edgeRefusal = HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(
                region, [view], malformedEdges, "entry", CancellationToken.None);
            Require(!edgeRefusal.Accepted && edgeRefusal.Diagnostics.Any(diagnostic => diagnostic.Code == "HWMEM0003") &&
                oversizedEdges.EnumerationCount == 0,
                "Oversized CFG edge collection was enumerated before HWMEM0003 refusal.");
        }

        var oversizedPredecessors = new EnumeratingList<string>(["entry", "loop", "exit", "unexpected"],
            throwOnEnumeration: true);
        HwMemoryEffectBlockV1[] malformedPredecessors =
        [
            Block("entry", [], ["loop"], []),
            Block("loop", oversizedPredecessors, ["loop", "exit"], []),
            Block("exit", ["loop"], [], [])
        ];
        HwMemorySsaAnalysisV1 predecessorRefusal = HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(
            region, [view], malformedPredecessors, "entry", CancellationToken.None);
        Require(!predecessorRefusal.Accepted && predecessorRefusal.Diagnostics.Any(diagnostic => diagnostic.Code == "HWMEM0003") &&
            oversizedPredecessors.EnumerationCount == 0,
            "Oversized CFG predecessor collection was enumerated before HWMEM0003 refusal.");

        Console.WriteLine("SEM1 memory SSA exact 512 effects, 513 refusal, loop phi/dependence, fixed-point cancellation, and pre-enumeration predecessor/successor refusal PASS");
    }

    private sealed class EnumeratingList<T>(IReadOnlyList<T> items, CancellationTokenSource? cancellation = null,
        int cancelOnEnumeration = int.MaxValue, bool throwOnEnumeration = false) : IReadOnlyList<T>
    {
        public int EnumerationCount { get; private set; }
        public int Count => items.Count;
        public T this[int index] => items[index];

        public IEnumerator<T> GetEnumerator()
        {
            EnumerationCount++;
            if (throwOnEnumeration) throw new InvalidOperationException("Instrumented collection was enumerated.");
            if (EnumerationCount == cancelOnEnumeration) cancellation?.Cancel();
            return items.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static void CheckBoundedHelperCalls()
    {
        var region = new HwMemoryRegionV1("bytes", 4);
        var view = new HwMemoryViewV1("bytes.whole", "bytes", 0, 4);
        foreach (string loop in new[]
        {
            "for (int i = 0; i < 4; i++) { if ((i & 1) == 0) result ^= Read(memory, i); }",
            "int i = 0; while (i < 4) { if ((i & 1) == 0) result ^= Read(memory, i); i++; }"
        })
        {
            string source = "public static class MemoryFixture { " +
                "private static byte Read(byte[] memory, int index) => memory[index]; " +
                "public static byte Step(byte[] memory) { byte result = 0; " + loop + " return result; } }";
            var (frontend, binding) = Build(source, "Step", ["byte[]"]);
            var report = frontend.AnalyzeMemorySsa(binding, 0, region, view);
            Require(!report.Analysis.Accepted && report.Analysis.Diagnostics.Any(d => d.Code == "HWMEM0002"),
                "Unadmitted conditional helper must fail closed: " + loop + " | " +
                string.Join(" | ", report.Analysis.Diagnostics.Select(d => d.Code + ": " + d.Message)));
        }
    }

    private static void CheckInductionHelperRefusals()
    {
        var region = new HwMemoryRegionV1("bytes", 4);
        var view = new HwMemoryViewV1("bytes.whole", "bytes", 0, 4);
        foreach (string loop in new[]
        {
            "for (int i = 0; (i = i + 1) < limit; i++) result ^= Read(memory, i);",
            "int i = 0; while (i < limit) { result ^= Read(memory, (i = i + 1)); }",
            "int i = 0; while (i < limit) { result ^= Read(memory, i); if (limit == 0) i = 99; else i++; }",
            "int i = 0; while (i < 4) { result ^= Read(memory, i); i += limit == 0 ? 1 : 2; }",
            "for (int i = 0; i != 4; i++) result ^= Read(memory, i);",
            "int i = 0; while (i < 4) { result ^= Read(memory, i); if (i == 2) i = 0; else i++; }",
            "for (int i = 0; i < limit; i++) result ^= Read(memory, i);",
            "for (int i = 0; i < 4; i++) { ref byte item = ref (i == 0 ? ref memory[0] : ref memory[i]); result ^= item; }"
        })
        {
            string source = "public static class MemoryFixture { private static byte Read(byte[] memory, int index) => memory[index]; " +
                "public static byte Step(byte[] memory, int limit) { byte result = 0; " + loop + " return result; } }";
            var (frontend, binding) = Build(source, "Step", ["byte[]", "System.Int32"]);
            var report = frontend.AnalyzeMemorySsa(binding, 0, region, view);
            Require(!report.Analysis.Accepted && report.Analysis.Diagnostics.Any(d => d.Code == "HWMEM0002"),
                "Unproven helper induction must refuse: " + loop);
        }
    }

    private static void CheckTryInductionExtentBoundary()
    {
        const string source = "class C { static void M(byte[] memory) { for (int i = 0; i < 4; i++) { var x = memory[i]; } } }";
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
        string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        MetadataReference[] references = paths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("InductionExtentFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "Induction fixture failed to compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("C")!.GetMembers("M").OfType<IMethodSymbol>().Single();
        IMethodBodyOperation body = (IMethodBodyOperation)compilation.GetSemanticModel(tree).GetOperation(
            method.DeclaringSyntaxReferences.Single().GetSyntax())!;
        ControlFlowGraph cfg = ControlFlowGraph.Create(body)!;
        ILocalReferenceOperation address = cfg.Blocks.SelectMany(block => block.Operations)
            .SelectMany(Walk).OfType<IArrayElementReferenceOperation>().SelectMany(element => Walk(element.Indices[0]))
            .OfType<ILocalReferenceOperation>().Single();
        MethodInfo probe = typeof(BoundedRoslynHardwareFrontend).GetMethod("TryInductionExtent",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        object?[] arguments = [compilation, cfg.Blocks.ToArray(), address, CancellationToken.None, 0, null];
        bool positive = (bool)probe.Invoke(null, arguments)!;
        Require(positive && Equals(arguments[4], 4),
            "Bounded for-loop induction local was not recognized.");

        (bool Accepted, int Extent) Probe(string loop)
        {
            string candidate = "class C { static void M(byte[] memory, int limit) { " + loop + " } }";
            SyntaxTree candidateTree = CSharpSyntaxTree.ParseText(candidate);
            CSharpCompilation candidateCompilation = CSharpCompilation.Create("InductionRefusalFixture", [candidateTree], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            Require(!candidateCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
                "Induction refusal fixture failed to compile: " + loop);
            IMethodSymbol candidateMethod = candidateCompilation.GetTypeByMetadataName("C")!.GetMembers("M").OfType<IMethodSymbol>().Single();
            IMethodBodyOperation candidateBody = (IMethodBodyOperation)candidateCompilation.GetSemanticModel(candidateTree).GetOperation(
                candidateMethod.DeclaringSyntaxReferences.Single().GetSyntax())!;
            ControlFlowGraph candidateCfg = ControlFlowGraph.Create(candidateBody)!;
            ILocalReferenceOperation candidateAddress = candidateCfg.Blocks.SelectMany(block => block.Operations)
                .SelectMany(Walk).OfType<IArrayElementReferenceOperation>().SelectMany(element => Walk(element.Indices[0]))
                .OfType<ILocalReferenceOperation>().First();
            object?[] candidateArguments = [candidateCompilation, candidateCfg.Blocks.ToArray(), candidateAddress,
                CancellationToken.None, 0, null];
            bool accepted = (bool)probe.Invoke(null, candidateArguments)!;
            return (accepted, (int)candidateArguments[4]!);
        }

        Require(Probe("for (int i = 0; i < 4; i++) { var x = memory[i]; }") is (true, 4),
            "Bounded for-loop helper probe did not preserve the exact extent.");
        Require(Probe("int i = 0; while (i < 4) { var x = memory[i]; i++; }") is (true, 4),
            "Bounded while-loop helper probe did not preserve the exact extent.");
        foreach (string equivalent in new[]
        {
            "int i = 0; while (4 > i) { var x = memory[i]; i++; }",
            "int i = 0; while (i <= 3) { var x = memory[i]; i++; }",
            "int i = 0; while (3 >= i) { var x = memory[i]; i++; }",
            "for (int i = 3; i >= 0; i--) { var x = memory[i]; }"
        })
            Require(Probe(equivalent) is (true, 4),
                "Equivalent comparison polarity or inclusive induction did not preserve its range: " + equivalent);
        Require(Probe("int i = 0; int end = 4; while (i < end) { var x = memory[i]; i++; }") is (true, 4),
            "A unique non-ref initializer for the loop limit was not followed.");
        Require(!Probe("int i = 0; int end = 4; while (i < end) { var x = memory[i]; end++; i++; }").Accepted,
            "A loop-modified local limit was accepted as an induction bound.");
        Require(Probe("for (int i = 0; i < 4; i++) { if (i == 2) { var x = memory[i]; } }") is (true, 4),
            "Conditional access inside a bounded loop did not retain the loop extent.");
        Require(Probe("int i = 0; while (i < 4) { if ((i & 1) == 0) { var x = memory[i]; } i++; }") is (true, 4),
            "A branch-conditional access inside a bounded while-loop did not retain its proven extent.");
        Require(!Probe("for (int i = 0; i < 4; i++) { var x = memory[i = i + 1]; }").Accepted,
            "Induction analysis accepted a counter mutated by the indexed address.");
        Require(Probe("for (int i = 0; i < 4; i++) { var x = memory[i]; if (limit == 0) break; }").Accepted,
            "An early exit before the bound should preserve the proven access extent.");
        Require(!Probe("for (int i = 0; i < 4; i++) { var x = memory[i]; if (limit == 0) i = 3; }").Accepted,
            "Induction analysis accepted a second counter write in the loop body.");

        static IEnumerable<IOperation> Walk(IOperation operation)
        {
            yield return operation;
            foreach (IOperation child in operation.ChildOperations)
                foreach (IOperation nested in Walk(child)) yield return nested;
        }
    }

    private static void CheckSourceDerivedMemoryExecution()
    {
        const string readBeforeWrite = """
            public static class MemoryFixture
            {
                public static byte Step(byte[] memory, int readAddress, int writeAddress,
                    bool readEnable, bool writeEnable, byte writeValue, byte previous) {
                    byte result = readEnable ? memory[readAddress & 5] : previous;
                    if (writeEnable) memory[writeAddress & 5] = writeValue;
                    return result;
                }
            }
            """;
        const string writeBeforeRead = """
            public static class MemoryFixture
            {
                public static byte Step(byte[] memory, int readAddress, int writeAddress,
                    bool readEnable, bool writeEnable, byte writeValue, byte previous) {
                    if (writeEnable) memory[writeAddress & 5] = writeValue;
                    return readEnable ? memory[readAddress & 5] : previous;
                }
            }
            """;

        (BehavioralFunctionBoundary Boundary, HwValidationResult Materialized) Build(string source,
            HwReadDuringWrite collision)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(source);
            byte[] coreLibrary = File.ReadAllBytes(typeof(object).Assembly.Location);
            var metadata = new[]
            {
                ($"references/core.dll", coreLibrary,
                    Convert.ToHexStringLower(SHA256.HashData(coreLibrary)))
            };
            var inputs = new PinnedRoslynCandidateInputs(SourcePath, "MemoryFixture",
                [(SourcePath, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)))], metadata);
            HardwareBindingSource binding = inputs.DescribeSource(Repository, Commit, "MemoryFixture", "Step",
                ["byte[]", "System.Int32", "System.Int32", "System.Boolean", "System.Boolean", "System.Byte", "System.Byte"],
                "System.Byte");
            var frontend = new BoundedRoslynHardwareFrontend(inputs);
            HwToolchainIdentity toolchain = new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0");
            HwValidationResult materialized = frontend.ExtractBoundedRam(binding, "ram", "ram-step",
                "clk", "read_data", new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 },
                toolchain, out BehavioralFunctionBoundary? boundary);
            Require(materialized.Accepted && boundary is not null && boundary.MemoryTargets.Single().ReadDuringWrite == collision,
                "Source BIR and executable RAM profile disagreed on masked memory ordering. " +
                string.Join(" | ", materialized.Diagnostics.Select(diagnostic => diagnostic.Message)));
            return (boundary!, materialized);
        }

        static BehavioralStateSnapshotEvaluationResult Evaluate(BehavioralFunctionBoundary boundary,
            bool readEnable, bool writeEnable, ulong writeAddress, ulong readAddress, ulong previous)
        {
            ulong[] arguments = [readAddress, writeAddress, readEnable ? 1UL : 0UL,
                writeEnable ? 1UL : 0UL, 0xA5, previous];
            return BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(boundary,
                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty,
                arguments, ImmutableDictionary<string, BehavioralMemorySnapshotValue>.Empty);
        }

        foreach (var (source, collision, readExpected) in new[]
        {
            (readBeforeWrite, HwReadDuringWrite.OldData, 6UL),
            (writeBeforeRead, HwReadDuringWrite.NewData, 0xA5UL)
        })
        {
            (BehavioralFunctionBoundary boundary, _) = Build(source, collision);
            string targetId = boundary.MemoryTargets.Single().Id;
            string backingId = boundary.MemoryTargets.Single().BackingRegionId;
            BehavioralStateSnapshotEvaluationResult observed = Evaluate(boundary,
                readEnable: true, writeEnable: true, writeAddress: 5, readAddress: 5, previous: 0x3C);
            Require(observed.Accepted && observed.Results!.Single().Bits == readExpected &&
                    observed.MemorySnapshot[boundary.MemoryTargets.Single().Id].Elements[5] == 0xA5 &&
                    observed.MemorySnapshot[boundary.MemoryTargets.Single().Id].Version == 1,
                "Masked RAM read/write ordering or collision policy produced the wrong snapshot result.");
            BehavioralStateSnapshotCommitResult committed = BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(
                boundary, ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty,
                [5, 5, 1, 1, 0xA5, 0x3C]);
            Require(committed.Accepted && committed.Snapshot.Count == 0 &&
                    committed.MemorySnapshot[boundary.MemoryTargets.Single().Id].Elements[5] == 0xA5 &&
                    committed.MemorySnapshot[boundary.MemoryTargets.Single().Id].Version == 1,
                "Valid memory transition did not atomically commit its logical memory snapshot.");
            BehavioralStateSnapshotEvaluationResult repeated = BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(
                boundary, ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty,
                [5, 5, 1, 1, 0x5A, 0x3C], committed.MemorySnapshot);
            ulong repeatedRead = collision == HwReadDuringWrite.OldData ? 0xA5UL : 0x5AUL;
            Require(repeated.Accepted && repeated.Results!.Single().Bits == repeatedRead &&
                    repeated.MemorySnapshot[targetId].Version == 2 &&
                    repeated.MemorySnapshot[targetId].Elements[5] == 0x5A,
                "A second transition did not rebase memory SSA versions or apply the read-during-write policy to the committed snapshot.");

            BehavioralStateSnapshotEvaluationResult held = Evaluate(boundary,
                readEnable: false, writeEnable: false, writeAddress: 5, readAddress: 5, previous: 0x3C);
            Require(held.Accepted && held.Results!.Single().Bits == 0x3C &&
                    held.MemorySnapshot[boundary.MemoryTargets.Single().Id].Version == 1 &&
                    held.MemorySnapshot[boundary.MemoryTargets.Single().Id].Elements[5] == 6,
                "Disabled read/write guards did not hold prior output and immutable memory contents.");

            var negativeVersion = ImmutableDictionary<string, BehavioralMemorySnapshotValue>.Empty
                .Add(targetId, new(backingId, -1, boundary.MemoryTargets.Single().InitialElements));
            var oversized = ImmutableDictionary<string, BehavioralMemorySnapshotValue>.Empty
                .Add(targetId, new(backingId, 0,
                    boundary.MemoryTargets.Single().InitialElements.Add(0xEE)));
            var foreignTarget = ImmutableDictionary<string, BehavioralMemorySnapshotValue>.Empty
                .Add(targetId, new(backingId, 0, boundary.MemoryTargets.Single().InitialElements))
                .Add("foreign", new("foreign-region", 0, boundary.MemoryTargets.Single().InitialElements));
            var malformedMemory = ImmutableDictionary<string, BehavioralMemorySnapshotValue>.Empty
                .Add(targetId, new(backingId, 0, ImmutableArray.CreateRange(new ulong[15])));
            foreach (var invalidMemory in new[] { malformedMemory, oversized, negativeVersion, foreignTarget })
            {
                BehavioralStateSnapshotEvaluationResult invalid = BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(
                    boundary, ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty,
                    [5, 5, 1, 1, 0xA5, 0x3C], invalidMemory);
                Require(!invalid.Accepted && invalid.Results is null && invalid.MemorySnapshot.Count == 0,
                    "Malformed RAM snapshot geometry/version/identity partially returned a result or memory snapshot.");
                BehavioralStateSnapshotCommitResult invalidCommit = BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(
                    boundary, ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty,
                    [5, 5, 1, 1, 0xA5, 0x3C], invalidMemory);
                Require(!invalidCommit.Accepted && invalidCommit.Snapshot.Count == 0 && invalidCommit.MemorySnapshot.Count == 0,
                    "Refused RAM transition returned a partial scalar or memory commit.");
            }
        }
    }

    private static void CheckSparseAddressMasks()
    {
        const string supported = """
            public static class MemoryFixture
            {
                public static byte Step(byte[] memory, int readAddress, int writeAddress,
                    bool readEnable, bool writeEnable, byte writeValue, byte previous) {
                    if (writeEnable) memory[writeAddress & 5] = writeValue;
                    return readEnable ? memory[readAddress & 5] : previous;
                }
            }
            """;
        const string outsideDepth = """
            public static class MemoryFixture
            {
                public static byte Step(byte[] memory, int readAddress, int writeAddress,
                    bool readEnable, bool writeEnable, byte writeValue, byte previous) {
                    if (writeEnable) memory[writeAddress & 16] = writeValue;
                    return readEnable ? memory[readAddress & 5] : previous;
                }
            }
            """;
        HwToolchainIdentity toolchain = new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0");
        HwValidationResult Extract(string source)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(source);
            string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
                throw new InvalidOperationException("Runtime reference set is unavailable."))
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            var metadata = referencePaths.Select((path, index) =>
            {
                byte[] reference = File.ReadAllBytes(path);
                return ($"references/{index}.dll", reference,
                    Convert.ToHexStringLower(SHA256.HashData(reference)));
            }).ToArray();
            var inputs = new PinnedRoslynCandidateInputs(SourcePath, "MemoryFixture",
                [(SourcePath, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)))], metadata);
            HardwareBindingSource binding = inputs.DescribeSource(Repository, Commit, "MemoryFixture", "Step",
                ["byte[]", "System.Int32", "System.Int32", "System.Boolean", "System.Boolean", "System.Byte", "System.Byte"],
                "System.Byte");
            return new BoundedRoslynHardwareFrontend(inputs).ExtractBoundedRam(binding, "ram", "ram-step",
                "clk", "read_data", new byte[16], toolchain);
        }
        HwValidationResult admitted = Extract(supported);
        Require(admitted.Accepted && admitted.Validated is not null,
            "Sparse in-range RAM address masks were refused.");
        HwRam1R1WNode ram = admitted.Validated!.Design.Modules.Single().Nodes.OfType<HwRam1R1WNode>().Single();
        HwOperationNode[] addressMasks = admitted.Validated.Design.Modules.Single().Nodes
            .OfType<HwOperationNode>().Where(operation => operation.Opcode == "and").ToArray();
        Require(addressMasks.Length == 2 && addressMasks.All(operation => operation.Operands.Any(operand =>
                admitted.Validated.Design.Modules.Single().Nodes.OfType<HwConstantNode>()
                    .Any(constant => constant.Id == operand && constant.BitPattern.EndsWith("0101", StringComparison.Ordinal)))) &&
            addressMasks.Any(operation => operation.Id == ram.ReadAddress) &&
            addressMasks.Any(operation => operation.Id == ram.WriteAddress),
            "Sparse RAM address masks were not materialized as read and write ingress AND nodes.");
        HwValidationResult refused = Extract(outsideDepth);
        Require(!refused.Accepted && refused.Validated is null,
            "RAM address mask outside the memory depth was accepted.");
    }

    private static void CheckBoundedRamReadPolarity()
    {
        const string activeHigh = """
            public static class MemoryFixture
            {
                public static byte Step(byte[] memory, int readAddress, int writeAddress,
                    bool readEnable, bool writeEnable, byte writeValue, byte previous) {
                    if (writeEnable) memory[writeAddress & 3] = writeValue;
                    return readEnable ? memory[readAddress & 3] : previous;
                }
            }
            """;
        const string activeLow = """
            public static class MemoryFixture
            {
                public static byte Step(byte[] memory, int readAddress, int writeAddress,
                    bool readEnable, bool writeEnable, byte writeValue, byte previous) {
                    if (writeEnable) memory[writeAddress & 3] = writeValue;
                    return !readEnable ? previous : memory[readAddress & 3];
                }
            }
            """;
        const string wrongPolarity = """
            public static class MemoryFixture
            {
                public static byte Step(byte[] memory, int readAddress, int writeAddress,
                    bool readEnable, bool writeEnable, byte writeValue, byte previous) {
                    if (writeEnable) memory[writeAddress & 3] = writeValue;
                    return !readEnable ? memory[readAddress & 3] : previous;
                }
            }
            """;
        HwToolchainIdentity toolchain = new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0");
        HwValidationResult Extract(string source)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(source);
            string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
                throw new InvalidOperationException("Runtime reference set is unavailable."))
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            var metadata = referencePaths.Select((path, index) =>
            {
                byte[] reference = File.ReadAllBytes(path);
                return ($"references/{index}.dll", reference,
                    Convert.ToHexStringLower(SHA256.HashData(reference)));
            }).ToArray();
            var inputs = new PinnedRoslynCandidateInputs(SourcePath, "MemoryFixture",
                [(SourcePath, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)))], metadata);
            HardwareBindingSource binding = inputs.DescribeSource(Repository, Commit, "MemoryFixture", "Step",
                ["byte[]", "System.Int32", "System.Int32", "System.Boolean", "System.Boolean", "System.Byte", "System.Byte"],
                "System.Byte");
            return new BoundedRoslynHardwareFrontend(inputs).ExtractBoundedRam(binding, "ram", "ram-step",
                "clk", "read_data", new byte[] { 1, 2, 3, 4 }, toolchain);
        }
        foreach (string source in new[] { activeHigh, activeLow })
        {
            HwValidationResult result = Extract(source);
            Require(result.Accepted && result.Validated is not null,
                "RAM read/hold was not materialized for supported read-enable polarity.");
            HwRam1R1WNode ram = result.Validated!.Design.Modules.Single().Nodes.OfType<HwRam1R1WNode>().Single();
            Require(ram.ReadEnable == "readEnable" && ram.InitialBytes.SequenceEqual(new byte[] { 1, 2, 3, 4 }) &&
                    ram.Contract.ReadDuringWrite == HwReadDuringWrite.NewData &&
                    result.Validated.Design.Modules.Single().Nodes.OfType<HwOutputDriveNode>()
                        .Single(node => node.OutputPort == "read_data").Value == ram.Id,
                "RAM materialization lost read-enable identity, initial image, write-before-read collision contract or output data binding.");
        }
        HwValidationResult refused = Extract(wrongPolarity);
        Require(!refused.Accepted && refused.Validated is null,
            "RAM materializer accepted read data on the disabled polarity.");
    }

    private static (BoundedRoslynHardwareFrontend Frontend, HardwareBindingSource Source) Build(
        string source, string member, IReadOnlyList<string> parameters)
    {
        byte[] sourceBytes = Encoding.UTF8.GetBytes(source);
        string[] requiredReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
            throw new InvalidOperationException("Runtime reference set is unavailable."))
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var metadata = requiredReferences.Select((path, index) =>
        {
            byte[] bytes = File.ReadAllBytes(path);
            return ($"references/{index}.dll", bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }).ToArray();
        var inputs = new PinnedRoslynCandidateInputs(SourcePath, "MemoryFixture",
            [(SourcePath, sourceBytes, Convert.ToHexStringLower(SHA256.HashData(sourceBytes)))], metadata);
        HardwareBindingSource binding = inputs.DescribeSource(Repository, Commit, "MemoryFixture",
            member, parameters, member == "Write" ? "System.Void" : "System.Byte");
        return (new BoundedRoslynHardwareFrontend(inputs), binding);
    }

    private static void Refuse(string source, string member, IReadOnlyList<string> parameters,
        HwMemoryRegionV1 region, HwMemoryViewV1 view, string label)
    {
        var (frontend, binding) = Build(source, member, parameters);
        SourceMemoryAccessReportV1 result = frontend.AnalyzeMemoryAccesses(binding, 0, region, view);
        Require(!result.Analysis.Accepted &&
            result.Analysis.Diagnostics.Any(diagnostic => diagnostic.Code == "HWMEM0002"),
            $"Unsupported memory source shape was not refused ({label}).");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
