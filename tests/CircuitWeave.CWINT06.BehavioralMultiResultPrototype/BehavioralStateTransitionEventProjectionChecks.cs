using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralStateTransitionEventProjectionChecks
{
    private const string Source = """
        public static class Fixture
        {
            public static ushort Tick(ushort current, bool enable)
            {
                ushort next = current;
                if (enable) next = unchecked((ushort)(current + 1));
                return next;
            }

            public static ushort ReadOnlyMode(ushort current, bool mode)
            {
                ushort next = current;
                if (mode) next = unchecked((ushort)(current + 1));
                return next;
            }
        }
        """;

    private delegate ushort Tick(ushort current, bool enable);

    public static void Run()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Source);
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        MetadataReference[] references = trustedAssemblies.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("R57StateEventFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Pinned non-8080 state-event fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Tick")
            .OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult built = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, method);
        Require(built.Accepted && built.Function is not null,
            "Shared bounded scalar CFG builder refused the state-event fixture: " + built.RefusalReason);
        BehavioralFunctionBoundary pure = BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(built.Function!);
        pure = pure with { Body = pure.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure } };
        var target = new BehavioralStateTarget("state.counter", pure.Results[0].Type, 4);
        BehavioralFunctionBoundary bound = BehavioralStateEquation.Bind(pure,
                ["state.counter", "input.enable"], new[] { target }, "state.counter") ??
            throw new InvalidDataException("Typed state binder refused the source-derived transition.");

        IMethodSymbol readOnlyMethod = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("ReadOnlyMode")
            .OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult readOnlyBuilt = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, readOnlyMethod);
        Require(readOnlyBuilt.Accepted && readOnlyBuilt.Function is not null,
            "Shared bounded scalar CFG builder refused the read-only-state fixture: " + readOnlyBuilt.RefusalReason);
        BehavioralFunctionBoundary readOnlyPure = BehavioralFunctionBoundaryAdapter
            .FromScalarControlFlow(readOnlyBuilt.Function!) with
        {
            Body = BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(readOnlyBuilt.Function!).Body with
            {
                EffectStatus = BehavioralFunctionEffectStatus.ProvenPure
            }
        };
        var readOnlyCountTarget = new BehavioralStateTarget("state.read-count", readOnlyPure.Results[0].Type, 6);
        var readOnlyModeTarget = new BehavioralStateTarget("state.read-mode", readOnlyPure.Parameters[1].Type, 10);
        BehavioralFunctionBoundary readOnlyBound = BehavioralStateEquation.Bind(readOnlyPure,
            ["state.read-count", "state.read-mode"], [readOnlyCountTarget, readOnlyModeTarget],
            "state.read-count") ?? throw new InvalidDataException("Typed read-only state binder refused the source-derived transition.");
        BehavioralStateTransitionProjectionResult readOnlyProjection =
            BehavioralStateTransitionEventProjector.Project(readOnlyBound);
        Require(readOnlyProjection.Accepted && readOnlyBound.StateCommits.Single().Reads.Any(read =>
                    read.State == "state.read-mode" && read.Version == 10) &&
                !BehavioralStateTransitionEventProjector.Project(readOnlyBound with
                    { StateTargets = [readOnlyCountTarget] }).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(readOnlyBound with
                    { StateTargets = [readOnlyCountTarget, readOnlyModeTarget with { CurrentVersion = 9 }] }).Accepted,
            "State registry did not bind or refuse a read-only target's identity/version.");

        BehavioralStateTransitionProjectionResult projection =
            BehavioralStateTransitionEventProjector.Project(bound);
        Require(projection.Accepted, "Common typed transition event projection refused: " + projection.Refusal);
        BehavioralStateTransitionBlockEvents[] blocks = projection.Blocks.ToArray();
        Require(blocks.Length == bound.Body.Blocks.Count && blocks.Any(block => block.Events.Any(item =>
                item is BehavioralControlFlowEvent { Kind: BehavioralTerminatorKind.ConditionalBranch,
                    Condition: not null, TrueTarget: not null, FalseTarget: not null,
                    TruePath: { ExpectedValue: true }, FalsePath: { ExpectedValue: false } })) &&
            blocks.Any(block => block.Events.Any(item => item is BehavioralComputeEvent)) &&
            blocks.Single(block => block.BlockId == bound.Body.EntryBlock).Events.Count(item =>
                item is BehavioralStateReadEvent { State: "state.counter", Version: 4 }) == 1,
            "Projected CFG did not retain the state read, ordered compute, and explicit path predicate.");
        foreach (BehavioralStateTransitionBlockEvents block in blocks.Where(item =>
                     bound.Body.Blocks.Single(candidate => candidate.Id == item.BlockId).TerminatorKind ==
                     BehavioralTerminatorKind.Return))
        {
            Require(block.Events[^1] is BehavioralStateWriteEvent
                    { State: "state.counter", InputVersion: 4, OutputVersion: 5 } write &&
                    bound.Body.Blocks.Single(candidate => candidate.Id == block.BlockId)
                        .ReturnValues.Contains(write.Value, StringComparer.Ordinal),
                "A return-site state commit was not ordered after its control-flow event or selector value.");
        }
        BehavioralStateEffects mirrorCommit = bound.StateCommits.Single() with
        {
            Target = new BehavioralStateTarget("state.mirror", bound.Results[0].Type, 1),
            Write = bound.StateCommits.Single().Write with
            {
                State = "state.mirror",
                Version = 2,
                Incoming = Array.AsReadOnly(bound.StateCommits.Single().Write.Incoming.Select(selector =>
                    selector with { EffectOrder = selector.EffectOrder + 1 }).ToArray())
            }
        };
        BehavioralStateTransitionProjectionResult sharedRead = BehavioralStateTransitionEventProjector.Project(
            bound with
            {
                StateCommits = [bound.StateCommits.Single(), mirrorCommit],
                StateTargets = [.. bound.StateTargets, mirrorCommit.Target!]
            });
        Require(sharedRead.Accepted && sharedRead.Blocks.Single(block => block.BlockId == bound.Body.EntryBlock)
                .Events.Count(item => item is BehavioralStateReadEvent { Value: var value } &&
                    bound.StateCommits.Single().Reads.Any(read => read.Value == value)) == 1 &&
            sharedRead.Blocks.Where(block => bound.Body.Blocks.Single(candidate => candidate.Id == block.BlockId)
                    .TerminatorKind == BehavioralTerminatorKind.Return)
                .All(block => block.Events.OfType<BehavioralStateWriteEvent>().Count() == 2),
            "Shared SSA reads across two target commits were duplicated or rejected.");

        CheckRefusals(bound, projection);
        using var pe = new MemoryStream();
        EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Compiled state-event fixture failed: " + string.Join(" | ",
            emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        var loadContext = new AssemblyLoadContext("r57-state-event-fixture", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Tick tick = assembly.GetType("Fixture")!.GetMethod("Tick")!.CreateDelegate<Tick>();
            Func<ushort, bool, ushort> readOnlyMode = assembly.GetType("Fixture")!
                .GetMethod("ReadOnlyMode")!.CreateDelegate<Func<ushort, bool, ushort>>();
            foreach (ushort current in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (bool enable in new[] { false, true })
            {
                ushort expected = enable ? unchecked((ushort)(current + 1)) : current;
                Require(tick(current, enable) == expected,
                    "Compiled non-8080 transition differs from the independent modulo-u16 oracle.");
                Require(readOnlyMode(current, enable) == expected,
                    "Compiled read-only-state transition differs from the independent modulo-u16 oracle.");
                comparisons++;
            }
        }
        finally { loadContext.Unload(); }

        Console.WriteLine($"DiagnosticOnly shared ordered typed transition-event projection PASS; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"semanticSha256={bound.SemanticTextSha256}; blocks={blocks.Length}; comparisons={comparisons}; " +
            "events=ReadState/Compute/PathPredicate/WriteState; refusals=staleVersion/selector/target; " +
            "helperFaults=NotRepresented; productionAdmission=NotAdmitted.");
    }

    private static void CheckRefusals(BehavioralFunctionBoundary bound,
        BehavioralStateTransitionProjectionResult valid)
    {
        BehavioralStateEffects effects = bound.StateCommits.Single();
        BehavioralFunctionBoundary staleRead = bound with
        {
            StateCommits = [effects with { Reads = effects.Reads.Select(read =>
                read with { Version = read.Version - 1 }).ToArray() }]
        };
        BehavioralFunctionBoundary missingReadTarget = bound with
        {
            StateTargets = []
        };
        BehavioralFunctionBoundary staleReadTarget = bound with
        {
            StateTargets = bound.StateTargets.Select(target => target.Id == "state.counter"
                ? target with { CurrentVersion = target.CurrentVersion - 1 } : target).ToArray()
        };
        BehavioralFunctionBoundary missingSelector = bound with
        {
            StateCommits = [effects with { Write = effects.Write with
            {
                Incoming = effects.Write.Incoming.Skip(1).ToArray()
            } }]
        };
        BehavioralFunctionBoundary wrongSelectorOrdinal = bound with
        {
            StateCommits = [effects with { Write = effects.Write with
            {
                Incoming = effects.Write.Incoming.Select(selector => selector with { ResultOrdinal = 9 }).ToArray()
            } }]
        };
        BehavioralFunctionBodyBlock conditional = bound.Body.Blocks.Single(block =>
            block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch);
        BehavioralFunctionBoundary unknownTarget = bound with
        {
            Body = bound.Body with { Blocks = bound.Body.Blocks.Select(block => block.Id == conditional.Id
                ? block with { TrueTarget = "missing.block" } : block).ToArray() }
        };
        BehavioralFunctionBoundary unknownPredicate = bound with
        {
            Body = bound.Body with { Blocks = bound.Body.Blocks.Select(block =>
                block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch
                    ? block with { Condition = "missing.predicate" } : block).ToArray() }
        };
        BehavioralFunctionBoundary nonBooleanPredicate = bound with
        {
            Body = bound.Body with { Blocks = bound.Body.Blocks.Select(block =>
                block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch
                    ? block with { Condition = "input.current" } : block).ToArray() }
        };
        BehavioralFunctionBoundary unreachableBlock = bound with
        {
            Body = bound.Body with { Blocks = [.. bound.Body.Blocks, new BehavioralFunctionBodyBlock(
                "unreachable.block", [], BehavioralTerminatorKind.Branch, null,
                bound.Body.Blocks.Single(block => block.TerminatorKind ==
                    BehavioralTerminatorKind.ConditionalBranch).FalseTarget, null, [])] }
        };
        BehavioralFunctionBodyBlock sourceBranch = bound.Body.Blocks.Single(block =>
            block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch);
        const string loopBlockId = "loop.backedge";
        BehavioralFunctionBodyBlock loopBlock = new(loopBlockId, [],
            BehavioralTerminatorKind.ConditionalBranch, sourceBranch.Condition,
            loopBlockId, sourceBranch.TrueTarget, []);
        BehavioralFunctionBoundary backedge = bound with
        {
            Body = bound.Body with { Blocks = [.. bound.Body.Blocks.Select(block =>
                    block.Id == sourceBranch.Id ? block with { TrueTarget = loopBlockId } : block), loopBlock] }
        };
        BehavioralFunctionBoundary missingResults = bound with { Results = null! };
        BehavioralFunctionBoundary missingEntry = bound with { Body = bound.Body with { EntryBlock = null! } };
        BehavioralFunctionBodyBlock entryBlock = bound.Body.Blocks.Single(block => block.Id == bound.Body.EntryBlock);
        BehavioralFunctionBoundary missingInstructions = bound with
        {
            Body = bound.Body with { Blocks = bound.Body.Blocks.Select(block => block.Id == entryBlock.Id
                ? block with { Instructions = null! } : block).ToArray() }
        };
        Require(!BehavioralStateTransitionEventProjector.Project(staleRead).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(missingReadTarget).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(staleReadTarget).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(missingSelector).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(wrongSelectorOrdinal).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(unknownTarget).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(unknownPredicate).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(nonBooleanPredicate).Accepted &&
                BehavioralStateTransitionEventProjector.Project(unreachableBlock).Refusal?.Contains(
                    "unreachable", StringComparison.Ordinal) == true &&
                BehavioralStateTransitionEventProjector.Project(backedge).Refusal?.Contains(
                    "bounded-loop contract", StringComparison.Ordinal) == true &&
                !BehavioralStateTransitionEventProjector.Project(missingResults).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(missingEntry).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(missingInstructions).Accepted && valid.Accepted,
            "Transition event projector accepted a stale/unbound read target, missing selector, malformed CFG identity, or null container.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
