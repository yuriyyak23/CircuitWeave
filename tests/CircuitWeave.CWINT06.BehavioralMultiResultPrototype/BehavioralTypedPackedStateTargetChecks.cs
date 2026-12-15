using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralTypedPackedStateTargetChecks
{
    private const string Source = """
        public static class Fixture
        {
            public static (ushort NextCount, byte NextMix) Pair(
                byte delta, byte tag, ushort count, byte sample) =>
                (unchecked((ushort)(count + delta)), unchecked((byte)(count ^ sample ^ tag)));
        }
        """;

    private const string CfgSource = """
        public static class CfgFixture
        {
            public static (ushort NextCount, byte NextMix) Pair(
                bool increment, ushort count, byte mix)
            {
                ushort nextCount;
                byte nextMix;
                if (increment)
                {
                    nextCount = unchecked((ushort)(count + 3));
                    nextMix = unchecked((byte)(mix ^ (byte)count));
                }
                else
                {
                    nextCount = unchecked((ushort)(count + 1));
                    nextMix = unchecked((byte)(mix + 1));
                }
                return (nextCount, nextMix);
            }

            public static (ushort NextCount, byte NextMix) PairReturns(
                bool increment, ushort count, byte mix)
            {
                if (increment)
                    return (unchecked((ushort)(count + 3)), unchecked((byte)(mix ^ (byte)count)));
                return (unchecked((ushort)(count + 1)), unchecked((byte)(mix + 1)));
            }
        }
        """;

    private const string SwapSource = """
        public static class SwapFixture
        {
            public static (ushort NextLeft, ushort NextRight) Swap(ushort left, ushort right) =>
                (right, left);
        }
        """;

    private delegate (ushort NextCount, byte NextMix) Pair(byte delta, byte tag, ushort count, byte sample);

    public static void Run()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Source);
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        MetadataReference[] references = trustedAssemblies.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("R58TypedPackedStateFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Typed packed-state fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Pair")
            .OfType<IMethodSymbol>().Single();
        BehavioralMultiResultBuildResult built = new RoslynBehavioralMultiResultBuilder().Build(compilation, method);
        Require(built.Accepted, "Common Roslyn multi-result builder refused Pair: " + built.RefusalReason);
        BehavioralFunctionBoundary multiBoundary = BehavioralFunctionBoundaryAdapter.FromMultiResult(built.Function!);
        BehavioralFunctionBoundary pure = multiBoundary with
        {
            Body = multiBoundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        var targets = new[]
        {
            new BehavioralStateTarget("state.count", pure.Results[0].Type, 7),
            new BehavioralStateTarget("state.mix", pure.Results[1].Type, 12)
        };
        BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 2, targets,
            CancellationToken.None);
        Require(bound.StateCommits.Count == 2 &&
                bound.StateCommits[0].Target == targets[0] &&
                bound.StateCommits[0].Reads is [{ State: "state.count", Version: 7 }] &&
                bound.StateCommits[0].Write is { State: "state.count", Version: 8 } &&
                bound.StateCommits[1].Target == targets[1] &&
                bound.StateCommits[1].Reads.Count == 2 &&
                bound.StateCommits[1].Reads.Any(read => read is { State: "state.count", Version: 7 }) &&
                bound.StateCommits[1].Reads.Any(read => read is { State: "state.mix", Version: 12 }) &&
                bound.StateCommits[1].Write is { State: "state.mix", Version: 13 },
            "Ordered packed writes, shared count read, or explicit read/write versions were incorrect.");

        BehavioralStateTransitionProjectionResult projection =
            BehavioralStateTransitionEventProjector.Project(bound);
        Require(projection.Accepted, "Typed packed state boundary did not project: " + projection.Refusal);
        BehavioralStateTransitionEvent[] events = projection.Blocks.Single().Events.ToArray();
        Require(events.Count(item => item is BehavioralStateReadEvent { State: "state.count", Version: 7 }) == 1 &&
                events.Count(item => item is BehavioralStateReadEvent { State: "state.mix", Version: 12 }) == 1 &&
                events.OfType<BehavioralStateWriteEvent>().Select(write =>
                    (write.State, write.InputVersion, write.OutputVersion, write.Value)).SequenceEqual(new[]
                    {
                        ("state.count", 7, 8, bound.StateCommits[0].Write.Incoming[0].Value),
                        ("state.mix", 12, 13, bound.StateCommits[1].Write.Incoming[0].Value)
                    }),
            "Projected packed read reuse, write order, version, or result selector changed.");

        CheckCfgMultiResult();

        CheckRefusals(pure, targets);
        using var pe = new MemoryStream();
        EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Typed packed-state fixture failed to emit: " + string.Join(" | ",
            emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        var loadContext = new AssemblyLoadContext("r58-typed-packed-state", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Pair pair = assembly.GetType("Fixture")!.GetMethod("Pair")!.CreateDelegate<Pair>();
            ushort[] counts = Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value).ToArray();
            foreach (ushort count in counts)
            foreach (byte delta in new byte[] { 0, 1, 127, 255 })
            {
                byte sample = (byte)(count & 0xff);
                byte tag = (byte)(count >> 8);
                var actual = pair(delta, tag, count, sample);
                ushort expectedCount = unchecked((ushort)(count + delta));
                byte expectedMix = unchecked((byte)(count ^ sample ^ tag));
                Require(actual == (expectedCount, expectedMix),
                    "Compiled multi-result transition differs from the independent modulo/XOR oracle.");
                comparisons++;
            }
            for (int value = 0; value < 256; value++)
            for (int tag = 0; tag < 256; tag++)
            {
                ushort count = (ushort)((value << 8) | tag);
                byte delta = (byte)(value ^ tag);
                var actual = pair(delta, (byte)tag, count, (byte)value);
                Require(actual == (unchecked((ushort)(count + delta)), unchecked((byte)(count ^ value ^ tag))),
                    "Compiled byte-domain packed state result differs from the independent oracle.");
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        Console.WriteLine($"DiagnosticOnly typed packed multi-state binding PASS; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"semanticSha256={bound.SemanticTextSha256}; outputs=2; comparisons={comparisons}; " +
            "reads=count@7/mix@12; writes=count@7->8/mix@12->13; sharedReadReuse=true; " +
            "refusals=identity/type/formal/version/overflow; admission=NotAdmitted.");
    }

    private static void CheckCfgMultiResult()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(CfgSource);
        string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        MetadataReference[] references = paths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("R59TypedPackedStateCfgFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Typed packed CFG fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("CfgFixture")!.GetMembers("Pair")
            .OfType<IMethodSymbol>().Single();
        BehavioralFunctionBoundaryBuildResult build = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureMultiResultAssignmentCfg(compilation, method);
        Require(build.Accepted && build.Boundary is not null,
            "Common typed CFG builder refused the packed CFG fixture: " + build.RefusalReason);
        BehavioralFunctionBoundary pure = build.Boundary! with
        {
            Body = build.Boundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        Require(pure.Body.BlockArguments.Count >= 2 && pure.Body.Blocks.Count >= 4,
            "The packed CFG fixture did not provide two predecessor-sensitive value merges.");
        var targets = new[]
        {
            new BehavioralStateTarget("state.count", pure.Results[0].Type, 20),
            new BehavioralStateTarget("state.mix", pure.Results[1].Type, 40)
        };
        BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 1, targets,
            CancellationToken.None);
        Require(bound.StateCommits.Count == 2 &&
                bound.StateCommits.Select(effect => effect.Write.Incoming.Count).SequenceEqual([1, 1]) &&
                bound.StateCommits[0].Target == targets[0] && bound.StateCommits[0].Write.Version == 21 &&
                bound.StateCommits[1].Target == targets[1] && bound.StateCommits[1].Write.Version == 41 &&
                bound.StateCommits.SelectMany(effect => effect.Reads).Select(read => (read.State, read.Version))
                    .Distinct().OrderBy(read => read.State, StringComparer.Ordinal)
                    .SequenceEqual(new[] { ("state.count", 20), ("state.mix", 40) }),
            "Typed CFG commits lost ordered targets, predecessor selectors, or state-read versions.");
        BehavioralStateTransitionProjectionResult projection = BehavioralStateTransitionEventProjector.Project(bound);
        Require(projection.Accepted && projection.Blocks.SelectMany(block => block.Events)
                .OfType<BehavioralStateWriteEvent>().Count() == 2,
            "Typed CFG state event projection refused or lost its simultaneous ordered writes.");

        using var pe = new MemoryStream();
        EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Packed CFG source did not compile to an oracle assembly.");
        var loadContext = new AssemblyLoadContext("r59-typed-packed-state-cfg", isCollectible: true);
        int comparisons = 0;
        int committedCfgReturns = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            var pair = assembly.GetType("CfgFixture")!.GetMethod("Pair")!
                .CreateDelegate<Func<bool, ushort, byte, (ushort NextCount, byte NextMix)>>();
            foreach (ushort count in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (bool increment in new[] { false, true })
            {
                byte mix = (byte)count;
                var actual = pair(increment, count, mix);
                ulong[] birActual = EvaluateCfg(bound, [increment ? 1UL : 0UL, count, mix]);
                var expected = increment
                    ? (unchecked((ushort)(count + 3)), unchecked((byte)(mix ^ (byte)count)))
                    : (unchecked((ushort)(count + 1)), unchecked((byte)(mix + 1)));
                Require(actual == expected && birActual.SequenceEqual(new ulong[] { expected.Item1, expected.Item2 }),
                    "Typed CFG multi-result boundary differs from compiled C# and the independent formula.");
                if (count < 32)
                {
                    BehavioralFunctionBodyBlock returnBlock = bound.Body.Blocks.Single(block =>
                        block.TerminatorKind == BehavioralTerminatorKind.Return);
                    ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                        ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                            .Add("state.count", new(targets[0].Type, 20, count))
                            .Add("state.mix", new(targets[1].Type, 40, mix));
                    BehavioralStateResultValue[] results =
                    [
                        new(0, bound.Results[0].Type, birActual[0]),
                        new(1, bound.Results[1].Type, birActual[1])
                    ];
                    BehavioralStateSnapshotCommitResult commit = BehavioralStateSnapshotCommitter.TryCommitReturn(
                        bound, snapshot, returnBlock.Id, results);
                    BehavioralStateSnapshotCommitResult interpretedCommit =
                        BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(bound, snapshot,
                            [increment ? 1UL : 0UL]);
                    Require(commit.Accepted &&
                            commit.Snapshot["state.count"] == new BehavioralStateSnapshotValue(
                                targets[0].Type, 21, unchecked((ushort)expected.Item1)) &&
                            commit.Snapshot["state.mix"] == new BehavioralStateSnapshotValue(
                                targets[1].Type, 41, unchecked((byte)expected.Item2)) &&
                            snapshot["state.count"].Bits == count && snapshot["state.mix"].Bits == mix,
                        "Typed CFG return did not atomically commit both selected values and versions.");
                    Require(interpretedCommit.Accepted &&
                            interpretedCommit.Snapshot["state.count"] == commit.Snapshot["state.count"] &&
                            interpretedCommit.Snapshot["state.mix"] == commit.Snapshot["state.mix"] &&
                            snapshot["state.count"].Bits == count && snapshot["state.mix"].Bits == mix,
                        "Common BIR interpreter did not evaluate predecessor-specific values and atomically commit both state targets.");
                    if (count == 0)
                    {
                        BehavioralFunctionBoundary reorderedResults = bound with
                        {
                            Results = bound.Results.Reverse().ToArray()
                        };
                        BehavioralFunctionBoundary duplicateBlocks = bound with
                        {
                            Body = bound.Body with
                            {
                                Blocks = bound.Body.Blocks.Select((block, index) => index == 1
                                    ? block with { Id = bound.Body.Blocks[0].Id } : block).ToArray()
                            }
                        };
                        Require(!BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot, "entry", results)
                                    .Accepted &&
                                !BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot, returnBlock.Id,
                                    [results[0]]).Accepted &&
                                !BehavioralStateSnapshotCommitter.TryCommitReturn(bound, snapshot, returnBlock.Id,
                                    [results[0], results[1] with { Type = targets[0].Type }]).Accepted &&
                                !BehavioralStateSnapshotCommitter.TryCommitReturn(bound,
                                    snapshot.SetItem("state.count", new(targets[0].Type, 19, count)),
                                    returnBlock.Id, results).Accepted &&
                                !BehavioralStateSnapshotCommitter.TryCommitReturn(reorderedResults, snapshot,
                                    returnBlock.Id, results).Accepted &&
                                !BehavioralStateSnapshotCommitter.TryCommitReturn(duplicateBlocks, snapshot,
                                    returnBlock.Id, results).Accepted,
                            "Typed CFG return commit accepted a non-return block, malformed result ordering, duplicate block, incomplete/wrongly typed result, or stale snapshot.");
                    }
                    if (count == 0)
                        Require(!BehavioralStateSnapshotCommitter.TryCommitReturn(bound,
                                    snapshot.SetItem("state.mix", new(targets[1].Type, 39, mix)),
                                    returnBlock.Id, results).Accepted,
                            "Typed CFG return commit accepted a stale read-only BIR state version.");
                    committedCfgReturns++;
                }
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        IMethodSymbol returnsMethod = compilation.GetTypeByMetadataName("CfgFixture")!.GetMembers("PairReturns")
            .OfType<IMethodSymbol>().Single();
        BehavioralFunctionBoundaryBuildResult returnsBuild = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureMultiResultAssignmentCfg(compilation, returnsMethod);
        Require(returnsBuild.Accepted && returnsBuild.Boundary is not null,
            "Common typed CFG builder refused the multi-return fixture: " + returnsBuild.RefusalReason);
        BehavioralFunctionBoundary returnsPure = returnsBuild.Boundary! with
        {
            Body = returnsBuild.Boundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        BehavioralFunctionBodyBlock[] returnBlocks = returnsPure.Body.Blocks
            .Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
        Require(returnBlocks.Length == 2 && returnsPure.Body.BlockArguments.Count == 0 &&
                returnsPure.Selectors.Count == 4,
            "Multi-return fixture did not produce both ordered outputs at both return sites.");
        var returnTargets = new[]
        {
            new BehavioralStateTarget("state.count", returnsPure.Results[0].Type, 30),
            new BehavioralStateTarget("state.mix", returnsPure.Results[1].Type, 50)
        };
        BehavioralFunctionBoundary returnBound = BehavioralStateEquation.BindPackedResults(returnsPure, 1,
            returnTargets, CancellationToken.None);
        BehavioralStateTransitionProjectionResult returnProjection =
            BehavioralStateTransitionEventProjector.Project(returnBound);
        Require(returnBound.StateCommits.Count == 2 &&
                returnBound.StateCommits.All(effect => effect.Write.Incoming.Count == 2) &&
                returnBound.StateCommits.SelectMany(effect => effect.Reads)
                    .All(read => read.EffectOrder is >= 0) &&
                returnBound.StateCommits.SelectMany(effect => effect.Write.Incoming)
                    .All(selector => selector.EffectOrder is >= 0) &&
                returnBound.Body.Blocks.SelectMany(block => block.Instructions)
                    .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant))
                    .All(instruction => instruction.EffectOrder is >= 0) &&
                returnProjection.Accepted && returnProjection.Blocks
                    .Where(block => returnBlocks.Any(exit => exit.Id == block.BlockId))
                    .All(block => block.Events.OfType<BehavioralStateWriteEvent>().Count() == 2 &&
                        block.Events.OfType<BehavioralStateWriteEvent>().Select(write => write.State)
                            .SequenceEqual(returnTargets.Select(target => target.Id))),
            "Typed CFG did not assign complete ordered local events and two commits at each direct return site.");

        BehavioralFunctionBodyBlock partialOrderBlock = returnsPure.Body.Blocks.First(block =>
            block.Instructions.Any(instruction =>
                instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant)));
        BehavioralFunctionBoundary partialCallerOrder = returnsPure with
        {
            Body = returnsPure.Body with
            {
                Blocks = Array.AsReadOnly(returnsPure.Body.Blocks.Select(block => block.Id == partialOrderBlock.Id
                    ? block with
                    {
                        Instructions = Array.AsReadOnly(block.Instructions.Select(instruction =>
                            instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant)
                                ? instruction with { EffectOrder = 0 }
                                : instruction).ToArray())
                    }
                    : block).ToArray())
            }
        };
        bool partialCallerOrderRefused = false;
        try
        {
            _ = BehavioralStateEquation.BindPackedResults(partialCallerOrder, 1, returnTargets,
                CancellationToken.None);
        }
        catch (InvalidDataException)
        {
            partialCallerOrderRefused = true;
        }
        Require(partialCallerOrderRefused && partialCallerOrder.Body.Blocks
                .SelectMany(block => block.Instructions).Any(instruction => instruction.EffectOrder == 0) &&
                partialCallerOrder.Body.Blocks.SelectMany(block => block.Instructions)
                    .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant))
                    .Any(instruction => instruction.EffectOrder is null),
            "Typed state binding silently replaced an incomplete caller-supplied local order.");
        int returnComparisons = 0;
        using (var stream = new MemoryStream(pe.ToArray(), writable: false))
        {
            var returnLoadContext = new AssemblyLoadContext("r59-typed-packed-multi-return", isCollectible: true);
            try
            {
                Assembly assembly = returnLoadContext.LoadFromStream(stream);
                var pairReturns = assembly.GetType("CfgFixture")!.GetMethod("PairReturns")!
                    .CreateDelegate<Func<bool, ushort, byte, (ushort NextCount, byte NextMix)>>();
                foreach (ushort count in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
                foreach (bool increment in new[] { false, true })
                {
                    byte mix = (byte)count;
                    var actual = pairReturns(increment, count, mix);
                    ulong[] birActual = EvaluateCfg(returnBound, [increment ? 1UL : 0UL, count, mix]);
                    var expected = increment
                        ? (unchecked((ushort)(count + 3)), unchecked((byte)(mix ^ (byte)count)))
                        : (unchecked((ushort)(count + 1)), unchecked((byte)(mix + 1)));
                    Require(actual == expected && birActual.SequenceEqual(new ulong[] { expected.Item1, expected.Item2 }),
                        "Typed multi-return CFG differs from compiled C# and the independent formula.");
                    if (count < 32)
                    {
                        ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                            ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                                .Add("state.count", new(returnTargets[0].Type, 30, count))
                                .Add("state.mix", new(returnTargets[1].Type, 50, mix));
                        BehavioralStateSnapshotEvaluationResult evaluation =
                            BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(returnBound, snapshot,
                                [increment ? 1UL : 0UL]);
                        Require(evaluation.Accepted && evaluation.Results is { Count: 2 } &&
                                evaluation.Results is IList<BehavioralStateResultValue> resultList && resultList.IsReadOnly &&
                                returnBlocks.Any(block => block.Id == evaluation.ReturnBlockId) &&
                                evaluation.Results[0] == new BehavioralStateResultValue(0, returnTargets[0].Type,
                                    expected.Item1) &&
                                evaluation.Results[1] == new BehavioralStateResultValue(1, returnTargets[1].Type,
                                    expected.Item2) && snapshot["state.count"].Version == 30 &&
                                snapshot["state.count"].Bits == count && snapshot["state.mix"].Version == 50 &&
                                snapshot["state.mix"].Bits == mix,
                            "Typed BIR evaluation did not return the selected ordered tuple without mutating its snapshot.");
                        BehavioralStateSnapshotCommitResult interpreted =
                            BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(returnBound, snapshot,
                                [increment ? 1UL : 0UL]);
                        Require(interpreted.Accepted &&
                                interpreted.Snapshot["state.count"] == new BehavioralStateSnapshotValue(
                                    returnTargets[0].Type, 31, expected.Item1) &&
                                interpreted.Snapshot["state.mix"] == new BehavioralStateSnapshotValue(
                                    returnTargets[1].Type, 51, expected.Item2) &&
                                snapshot["state.count"].Bits == count && snapshot["state.mix"].Bits == mix,
                            "Common BIR interpreter did not select and atomically commit the current multi-return branch.");
                    }
                    returnComparisons++;
                }
            }
            finally { returnLoadContext.Unload(); }
        }
        BehavioralFunctionBoundary missingReturnSelector = returnsPure with
        {
            Selectors = returnsPure.Selectors.Where(selector => selector.BlockId != returnBlocks[0].Id ||
                selector.ResultOrdinal == 0).ToArray()
        };
        bool missingReturnRefused = false;
        try
        {
            _ = BehavioralStateEquation.BindPackedResults(missingReturnSelector, 1, returnTargets,
                CancellationToken.None);
        }
        catch (InvalidDataException) { missingReturnRefused = true; }
        Require(missingReturnRefused, "Typed CFG admitted a missing output selector at one return site.");
        BehavioralFunctionResultSelector duplicateReturnSelector = returnsPure.Selectors[0];
        BehavioralFunctionBoundary duplicateReturnSelectorMutation = returnsPure with
        {
            Selectors = [.. returnsPure.Selectors, duplicateReturnSelector]
        };
        bool duplicateReturnSelectorRefused = false;
        try
        {
            _ = BehavioralStateEquation.BindPackedResults(duplicateReturnSelectorMutation, 1, returnTargets,
                CancellationToken.None);
        }
        catch (InvalidDataException) { duplicateReturnSelectorRefused = true; }
        Require(duplicateReturnSelectorRefused,
            "Typed CFG admitted a duplicate result selector at a return site.");

        CSharpCompilation swapCompilation = CSharpCompilation.Create("R60SnapshotCommitSwapFixture",
            [CSharpSyntaxTree.ParseText(SwapSource)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!swapCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Snapshot/commit swap source did not compile.");
        IMethodSymbol swapMethod = swapCompilation.GetTypeByMetadataName("SwapFixture")!.GetMembers("Swap")
            .OfType<IMethodSymbol>().Single();
        BehavioralFunctionBoundaryBuildResult swapBuild = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureMultiResultAssignmentCfg(swapCompilation, swapMethod);
        Require(swapBuild.Accepted && swapBuild.Boundary is not null,
            "Common typed CFG builder refused the two-state swap fixture: " + swapBuild.RefusalReason);
        BehavioralFunctionBoundary swapPure = swapBuild.Boundary! with
        {
            Body = swapBuild.Boundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        var swapTargets = new[]
        {
            new BehavioralStateTarget("state.left", swapPure.Results[0].Type, 7),
            new BehavioralStateTarget("state.right", swapPure.Results[1].Type, 12)
        };
        BehavioralFunctionBoundary swapBound = BehavioralStateEquation.BindPackedResults(swapPure, 0,
            swapTargets, CancellationToken.None);
        BehavioralStateTransitionProjectionResult swapProjection =
            BehavioralStateTransitionEventProjector.Project(swapBound);
        string leftInput = swapPure.Body.Blocks.SelectMany(block => block.Instructions)
            .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 0)
            .Result;
        string rightInput = swapPure.Body.Blocks.SelectMany(block => block.Instructions)
            .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 1)
            .Result;
        Require(swapBound.StateCommits.Count == 2 &&
                swapBound.StateCommits[0].Reads is [{ State: "state.right", Version: 12, Value: var rightRead }] &&
                rightRead == rightInput &&
                swapBound.StateCommits[1].Reads is [{ State: "state.left", Version: 7, Value: var leftRead }] &&
                leftRead == leftInput && swapProjection.Accepted &&
                swapProjection.Blocks.Single().Events.OfType<BehavioralStateWriteEvent>().Select(write =>
                    (write.State, write.InputVersion, write.OutputVersion, write.Value)).SequenceEqual(new[]
                    {
                        ("state.left", 7, 8, rightInput), ("state.right", 12, 13, leftInput)
                    }),
            "Two-state swap did not read the initial snapshot and commit both cross-target values in order.");
        int swapComparisons = 0;
        using var swapPe = new MemoryStream();
        Require(swapCompilation.Emit(swapPe).Success, "Snapshot/commit swap source failed to emit.");
        using (var stream = new MemoryStream(swapPe.ToArray(), writable: false))
        {
            var swapLoadContext = new AssemblyLoadContext("r60-typed-state-snapshot-swap", isCollectible: true);
            try
            {
                Assembly assembly = swapLoadContext.LoadFromStream(stream);
                var swap = assembly.GetType("SwapFixture")!.GetMethod("Swap")!
                    .CreateDelegate<Func<ushort, ushort, (ushort NextLeft, ushort NextRight)>>();
                foreach (ushort left in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
                {
                    ushort right = unchecked((ushort)(left * 40503 + 97));
                    var actual = swap(left, right);
                    ulong[] birActual = EvaluateCfg(swapBound, [left, right]);
                    Require(actual == (right, left) && birActual.SequenceEqual(new ulong[] { right, left }),
                        "Typed two-state swap differs from the snapshot/commit oracle.");
                    ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                        ImmutableDictionary.CreateRange(StringComparer.Ordinal,
                        new Dictionary<string, BehavioralStateSnapshotValue>
                        {
                            ["state.left"] = new(swapTargets[0].Type, 7, left),
                            ["state.right"] = new(swapTargets[1].Type, 12, right)
                        });
                    BehavioralStateSnapshotWrite[] commits = swapBound.StateCommits.Select(effect =>
                    {
                        int resultOrdinal = effect.Write.Incoming.Single().ResultOrdinal;
                        return new BehavioralStateSnapshotWrite(effect.Write.State, effect.Target!.CurrentVersion,
                            effect.Write.Version, effect.Write.Type, birActual[resultOrdinal]);
                    }).ToArray();
                    BehavioralStateSnapshotCommitResult committed =
                        BehavioralStateSnapshotCommitter.TryCommit(snapshot, commits);
                    Require(committed.Accepted && committed.Snapshot["state.left"] is
                                { Version: 8, Bits: var nextLeft } && nextLeft == right &&
                            committed.Snapshot["state.right"] is
                                { Version: 13, Bits: var nextRight } && nextRight == left &&
                            snapshot["state.left"] is { Version: 7, Bits: var oldLeft } && oldLeft == left &&
                            snapshot["state.right"] is { Version: 12, Bits: var oldRight } && oldRight == right,
                        "Atomic typed state commit did not swap from the original immutable snapshot.");
                    swapComparisons++;
                }
            }
            finally { swapLoadContext.Unload(); }
        }
        BehavioralFunctionBoundary swappedResultSelectors = swapPure with
        {
            Selectors = swapPure.Selectors.Select(selector => selector with
            {
                ResultOrdinal = 1 - selector.ResultOrdinal
            }).ToArray()
        };
        bool swappedResultSelectorsRefused = false;
        try
        {
            _ = BehavioralStateEquation.BindPackedResults(swappedResultSelectors, 0, swapTargets,
                CancellationToken.None);
        }
        catch (InvalidDataException) { swappedResultSelectorsRefused = true; }
        Require(swappedResultSelectorsRefused,
            "Typed state binder admitted a cross-wired result-selector order for a two-state swap.");
        ImmutableDictionary<string, BehavioralStateSnapshotValue> initialSwapSnapshot =
            ImmutableDictionary.CreateRange(StringComparer.Ordinal, new Dictionary<string, BehavioralStateSnapshotValue>
            {
                ["state.left"] = new(swapTargets[0].Type, 7, 0xaaaa),
                ["state.right"] = new(swapTargets[1].Type, 12, 0x5555)
            });
        BehavioralStateSnapshotWrite validLeft = new("state.left", 7, 8, swapTargets[0].Type, 0x5555);
        BehavioralStateSnapshotWrite validRight = new("state.right", 12, 13, swapTargets[1].Type, 0xaaaa);
        BehavioralStateSnapshotCommitResult validSwapCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, [validLeft, validRight]);
        BehavioralStateSnapshotCommitResult staleCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, [validLeft, validRight with { InputVersion = 11 }]);
        BehavioralStateSnapshotCommitResult duplicateCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, [validLeft, validLeft with { Bits = 0x1234 }]);
        BehavioralStateSnapshotCommitResult wrongTypeCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, [validLeft with { Type = new BehavioralScalarType("u8", 8, false, false) },
                validRight]);
        BehavioralStateSnapshotCommitResult wrongWidthCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, [validLeft with { Bits = 1UL << 16 }, validRight]);
        BehavioralStateSnapshotCommitResult overflowCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot.SetItem("state.left", new(swapTargets[0].Type, int.MaxValue, 0xaaaa)),
            [validLeft with { InputVersion = int.MaxValue, OutputVersion = int.MinValue }, validRight]);
        BehavioralStateSnapshotCommitResult holdCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, [validLeft]);
        BehavioralStateSnapshotCommitResult fullHoldCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, []);
        BehavioralStateSnapshotCommitResult nullSnapshotCommit = BehavioralStateSnapshotCommitter.TryCommit(
            null!, [validLeft, validRight]);
        BehavioralStateSnapshotCommitResult nullWritesCommit = BehavioralStateSnapshotCommitter.TryCommit(
            initialSwapSnapshot, null!);
        Require(validSwapCommit.Accepted && !staleCommit.Accepted && staleCommit.Snapshot.Count == 0 &&
                !duplicateCommit.Accepted && duplicateCommit.Snapshot.Count == 0 &&
                !wrongTypeCommit.Accepted && wrongTypeCommit.Snapshot.Count == 0 &&
                !wrongWidthCommit.Accepted && wrongWidthCommit.Snapshot.Count == 0 &&
                !overflowCommit.Accepted && overflowCommit.Snapshot.Count == 0 && holdCommit.Accepted &&
                holdCommit.Snapshot["state.right"] == initialSwapSnapshot["state.right"] &&
                !nullSnapshotCommit.Accepted && nullSnapshotCommit.Snapshot.Count == 0 &&
                !nullWritesCommit.Accepted && nullWritesCommit.Snapshot.Count == 0 &&
                fullHoldCommit.Accepted && fullHoldCommit.Snapshot.Count == initialSwapSnapshot.Count &&
                fullHoldCommit.Snapshot.All(pair => pair.Value == initialSwapSnapshot[pair.Key]) &&
                initialSwapSnapshot["state.left"] == new BehavioralStateSnapshotValue(swapTargets[0].Type, 7, 0xaaaa) &&
                initialSwapSnapshot["state.right"] == new BehavioralStateSnapshotValue(swapTargets[1].Type, 12, 0x5555),
            "Snapshot committer accepted stale/duplicate/overflow writes or exposed partial mutation on refusal.");

        BehavioralFunctionBoundary missingSelector = pure with
        {
            Selectors = pure.Selectors.Skip(1).ToArray()
        };
        bool refused = false;
        try { _ = BehavioralStateEquation.BindPackedResults(missingSelector, 1, targets, CancellationToken.None); }
        catch (InvalidDataException) { refused = true; }
        Require(refused, "Typed packed CFG admitted a missing return selector.");
        BehavioralBlockArgument firstPhi = pure.Body.BlockArguments[0];
        var swappedIncoming = firstPhi.IncomingByPredecessor.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal);
        KeyValuePair<string, string>[] inputs = swappedIncoming.ToArray();
        (swappedIncoming[inputs[0].Key], swappedIncoming[inputs[1].Key]) =
            (inputs[1].Value, inputs[0].Value);
        BehavioralFunctionBoundary swappedPhi = pure with
        {
            Body = pure.Body with { BlockArguments = [firstPhi with { IncomingByPredecessor = swappedIncoming },
                .. pure.Body.BlockArguments.Skip(1)] }
        };
        bool wrongPhiRefused = false;
        try
        {
            _ = BehavioralStateEquation.BindPackedResults(swappedPhi, 1, targets, CancellationToken.None);
        }
        catch (InvalidDataException) { wrongPhiRefused = true; }
        Require(wrongPhiRefused, "Typed packed CFG admitted a type-compatible phi input from the wrong predecessor.");
        Console.WriteLine($"DiagnosticOnly typed packed multi-result CFG PASS; symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"blocks={pure.Body.Blocks.Count}; blockArguments={pure.Body.BlockArguments.Count}; comparisons={comparisons}; snapshotCommits={committedCfgReturns}; " +
            "writes=count@20->21/mix@40->41; phiReads=typed; refusal=missingSelector/nonReturn/incompleteResult/wrongResultType/staleReadOrWriteSnapshot; " +
            $"mutation=wrongPredecessorPhiRefused; semanticSha256={pure.SemanticTextSha256}; admission=NotAdmitted.");
        Console.WriteLine($"DiagnosticOnly typed multi-return packed CFG PASS; symbol={returnsMethod.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"returnSites={returnBlocks.Length}; comparisons={returnComparisons}; writes=count@30->31/mix@50->51; " +
            "perReturnSelectors=complete; refusals=missingReturnSelector/duplicateReturnSelector; " +
            $"semanticSha256={returnsPure.SemanticTextSha256}; admission=NotAdmitted.");
        Console.WriteLine($"DiagnosticOnly typed snapshot/commit swap PASS; symbol={swapMethod.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"semanticSha256={swapBound.SemanticTextSha256}; comparisons={swapComparisons}; " +
            "reads=left@7/right@12; writes=left@7->8<-right@12/right@12->13<-left@7; " +
            "mutations=swappedResultSelectors/staleVersion/duplicateWrite/type/width/versionOverflow/nullRefused; " +
            "immutableInputPreserved=true; admission=NotAdmitted.");
    }

    private static ulong[] EvaluateCfg(BehavioralFunctionBoundary function, ulong[] arguments)
    {
        var blocks = function.Body.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        var phis = function.Body.BlockArguments.ToLookup(argument => argument.BlockId, StringComparer.Ordinal);
        var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
        string current = function.Body.EntryBlock;
        string? predecessor = null;
        for (int step = 0; step < blocks.Count; step++)
        {
            BehavioralFunctionBodyBlock block = blocks[current];
            foreach (BehavioralBlockArgument phi in phis[current])
                values.Add(phi.Id, values[phi.IncomingByPredecessor[predecessor!]]);
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                ulong operand(int ordinal) => values[instruction.Operands[ordinal]];
                ulong mask = (1UL << instruction.Type.Width) - 1;
                ulong value = instruction.Opcode switch
                {
                    BehavioralOpcode.Argument => arguments[instruction.ArgumentOrdinal!.Value],
                    BehavioralOpcode.Constant => (ulong)instruction.ConstantBits!.Value,
                    BehavioralOpcode.Copy or BehavioralOpcode.Convert or BehavioralOpcode.UnaryPlus => operand(0),
                    BehavioralOpcode.Add => operand(0) + operand(1),
                    BehavioralOpcode.BitwiseXor => operand(0) ^ operand(1),
                    _ => throw new InvalidDataException("Fixture BIR opcode is outside its independent evaluator: " + instruction.Opcode)
                };
                values.Add(instruction.Result, value & mask);
            }
            if (block.TerminatorKind == BehavioralTerminatorKind.Return)
                return block.ReturnValues.Select(value => values[value]).ToArray();
            predecessor = current;
            current = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => block.TrueTarget!,
                BehavioralTerminatorKind.ConditionalBranch => values[block.Condition!] != 0
                    ? block.TrueTarget! : block.FalseTarget!,
                _ => throw new InvalidDataException("Fixture BIR has an unknown terminator.")
            };
        }
        throw new InvalidDataException("Fixture BIR path did not terminate.");
    }

    private static void CheckRefusals(BehavioralFunctionBoundary pure, BehavioralStateTarget[] targets)
    {
        Refuse(new[] { targets[0], targets[0] }, "duplicate state target ID");
        Refuse(new[] { targets[1], targets[0] }, "swapped target/result type order");
        Refuse(new[] { targets[0] with { Type = targets[1].Type }, targets[1] }, "wrong target type");
        Refuse(new[] { targets[0], targets[1] with { CurrentVersion = -1 } }, "negative current version");
        Refuse(new[] { targets[0], targets[1] with { CurrentVersion = int.MaxValue } }, "version overflow");
        BehavioralFunctionBoundary wrongTrailingFormal = pure with
        {
            Parameters = [.. pure.Parameters.Take(3), pure.Parameters[3] with
            { Type = new BehavioralScalarType("System.UInt16", 16, false, false) }]
        };
        try
        {
            _ = BehavioralStateEquation.BindPackedResults(wrongTrailingFormal, 2, targets, CancellationToken.None);
            throw new InvalidOperationException("Mismatched trailing current-state formal was admitted.");
        }
        catch (InvalidDataException) { }
        try
        {
            _ = BehavioralStateEquation.BindPackedResults(pure, 2, [targets[0]], CancellationToken.None);
            throw new InvalidOperationException("Missing typed target was admitted.");
        }
        catch (InvalidDataException) { }

        void Refuse(IReadOnlyList<BehavioralStateTarget> candidate, string scenario)
        {
            try
            {
                _ = BehavioralStateEquation.BindPackedResults(pure, 2, candidate, CancellationToken.None);
            }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Typed packed-state binding admitted " + scenario + ".");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
