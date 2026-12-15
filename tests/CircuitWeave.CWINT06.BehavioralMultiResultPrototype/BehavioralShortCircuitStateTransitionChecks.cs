using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralShortCircuitStateTransitionChecks
{
    private const string Source = """
        public static class GuardedStateFixture
        {
            public static ushort Step(bool enabled, bool ready, byte delta, ushort current)
            {
                if (enabled && ready && delta != 0)
                    return unchecked((ushort)(current + delta));
                return current;
            }

            public static bool GuardedDivision(bool enabled, int numerator, int denominator)
            {
                if (enabled && denominator != 0)
                    return numerator / denominator > 0;
                return false;
            }
        }
        """;

    public static void Run()
    {
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("CommonShortCircuitStateFixture",
            [CSharpSyntaxTree.ParseText(Source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Short-circuit state fixture did not compile.");

        INamedTypeSymbol fixture = compilation.GetTypeByMetadataName("GuardedStateFixture")!;
        RoslynBehavioralScalarControlFlowBuilder builder = new();
        IMethodSymbol method = fixture.GetMembers("Step").OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult built = builder.BuildPureAssignmentCfg(compilation, method);
        if (!built.Accepted || built.Function is null)
            throw new InvalidOperationException("Common BIR CFG builder refused guarded state transition: " + built.RefusalReason);

        BehavioralFunctionBoundary adapted = BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(built.Function);
        BehavioralFunctionBoundary pure = adapted with
        {
            Body = adapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        BehavioralStateTarget target = new("state.count", pure.Results[0].Type, 17);
        BehavioralFunctionBoundary ordered = BehavioralStateEquation.BindPackedResults(pure, 3,
            [target], CancellationToken.None);
        if (ordered.StateCommits.SelectMany(effects => effects.Reads).Any(read => read.EffectOrder is null) ||
            ordered.StateCommits.SelectMany(effects => effects.Write.Incoming)
                .Any(selector => selector.EffectOrder is null) ||
            ordered.Body.Blocks.SelectMany(block => block.Instructions).Any(instruction =>
                instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant) &&
                instruction.EffectOrder is null))
            throw new InvalidOperationException("Typed state binding did not assign complete local read/compute/write order.");
        BehavioralStateTransitionProjectionResult projection = BehavioralStateTransitionEventProjector.Project(ordered);
        if (!projection.Accepted)
            throw new InvalidOperationException("Common typed state projector refused short-circuit transition: " + projection.Refusal);

        int conditionalBlocks = ordered.Body.Blocks.Count(block =>
            block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch);
        int projectedPathPredicates = projection.Blocks.SelectMany(block => block.Events)
            .OfType<BehavioralControlFlowEvent>().Sum(item =>
                (item.TruePath is null ? 0 : 1) + (item.FalsePath is null ? 0 : 1));
        if (conditionalBlocks < 3 || projectedPathPredicates != conditionalBlocks * 2 ||
            projection.Blocks.Where(block => ordered.Body.Blocks.Single(sourceBlock =>
                    sourceBlock.Id == block.BlockId).TerminatorKind == BehavioralTerminatorKind.Return)
                .Any(block => block.Events.LastOrDefault() is not BehavioralStateWriteEvent ||
                    block.Events.OfType<BehavioralStateWriteEvent>().Count() != 1))
            throw new InvalidOperationException("Short-circuit CFG lost predicate edges or a return-site state write.");

        IMethodSymbol faulting = fixture.GetMembers("GuardedDivision").OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult faultingBuild = builder.BuildPureAssignmentCfg(compilation, faulting);
        if (faultingBuild.Accepted)
            throw new InvalidOperationException("A guarded division without explicit fault semantics crossed the shared BIR boundary.");

        using var pe = new MemoryStream();
        if (!compilation.Emit(pe).Success)
            throw new InvalidOperationException("Independent compiled-C# short-circuit oracle failed to emit.");
        var context = new AssemblyLoadContext("common-short-circuit-state-oracle", isCollectible: true);
        int comparisons = 0;
        int interpreterComparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = context.LoadFromStream(stream);
            var oracle = assembly.GetType("GuardedStateFixture")!.GetMethod("Step")!
                .CreateDelegate<Func<bool, bool, byte, ushort, ushort>>();
            foreach (bool enabled in new[] { false, true })
                foreach (bool ready in new[] { false, true })
                    foreach (byte delta in new byte[] { 0, 1, 0x80, byte.MaxValue })
                        for (int current = 0; current <= ushort.MaxValue; current++)
                        {
                            ushort state = (ushort)current;
                            ulong[] args = [enabled ? 1UL : 0UL, ready ? 1UL : 0UL, delta, state];
                            ulong actual = Evaluate(ordered, args);
                            bool active = enabled && ready && delta != 0;
                            ushort independent = active ? unchecked((ushort)(state + delta)) : state;
                            ushort compiled = oracle(enabled, ready, delta, state);
                            if (actual != independent || actual != compiled)
                                throw new InvalidOperationException(
                                    $"Short-circuit state mismatch: enabled={enabled}, ready={ready}, state={state}, delta={delta}, BIR={actual}, formula={independent}, C#={compiled}.");
                            comparisons++;
                        }

            BehavioralFunctionBoundary mutated = SwapFirstPredicateEdges(ordered);
            if (!BehavioralStateTransitionEventProjector.Project(mutated).Accepted)
                throw new InvalidOperationException("Structurally valid swapped short-circuit predicate edges were unexpectedly rejected.");
            bool mutationDetected = false;
            foreach (bool enabled in new[] { false, true })
                foreach (bool ready in new[] { false, true })
                {
                    const ushort current = 0x7fff;
                    const byte delta = 1;
                    ulong result = Evaluate(mutated, [enabled ? 1UL : 0UL, ready ? 1UL : 0UL, delta, current]);
                    ushort expected = enabled && ready ? (ushort)0x8000 : current;
                    if (result != expected) mutationDetected = true;
                }
            if (!mutationDetected)
                throw new InvalidOperationException("Swapped short-circuit predicate edges did not diverge from the independent oracle.");

            foreach (bool enabled in new[] { false, true })
                foreach (bool ready in new[] { false, true })
                    foreach (byte delta in new byte[] { 0, 1, 0x80, byte.MaxValue })
                        foreach (ushort current in new ushort[] { 0, 1, 0x7fff, 0x8000, ushort.MaxValue })
                        {
                            ImmutableDictionary<string, BehavioralStateSnapshotValue> preEdge =
                                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                                    .WithComparers(StringComparer.Ordinal)
                                    .Add(target.Id, new(target.Type, target.CurrentVersion, current));
                            BehavioralStateSnapshotCommitResult interpreted =
                                BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(ordered, preEdge,
                                    [enabled ? 1UL : 0UL, ready ? 1UL : 0UL, delta]);
                            bool active = enabled && ready && delta != 0;
                            ushort independent = active ? unchecked((ushort)(current + delta)) : current;
                            ushort compiled = oracle(enabled, ready, delta, current);
                            if (!interpreted.Accepted || interpreted.Snapshot[target.Id] !=
                                    new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion + 1, independent) ||
                                independent != compiled)
                                throw new InvalidOperationException("Common BIR snapshot interpreter disagreed with the independent transition oracle.");
                            interpreterComparisons++;
                        }

            ImmutableDictionary<string, BehavioralStateSnapshotValue> interpreterSnapshot =
                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                    .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
            ImmutableDictionary<string, BehavioralStateSnapshotValue> staleSnapshot =
                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                    .Add(target.Id, new(target.Type, target.CurrentVersion - 1, 0));
            if (BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(ordered, staleSnapshot,
                    [1UL, 1UL, 1UL]).Accepted)
                throw new InvalidOperationException("Common BIR snapshot interpreter accepted a stale state version.");
            if (BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(ordered, interpreterSnapshot, []).Accepted)
                throw new InvalidOperationException("Common BIR snapshot interpreter accepted a missing data argument.");

            BehavioralInstruction romCandidate = ordered.Body.Blocks.SelectMany(block => block.Instructions)
                .First(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant));
            BehavioralFunctionBoundary romMutation = ordered with
            {
                Body = ordered.Body with
                {
                    Blocks = Array.AsReadOnly(ordered.Body.Blocks.Select(block => block with
                    {
                        Instructions = Array.AsReadOnly(block.Instructions.Select(instruction =>
                            instruction.Result == romCandidate.Result
                                ? instruction with { Opcode = BehavioralOpcode.RomRead, RomWords = [] }
                                : instruction).ToArray())
                    }).ToArray())
                }
            };
            if (BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(romMutation, interpreterSnapshot,
                    [1UL, 1UL, 1UL]).Accepted)
                throw new InvalidOperationException("Common BIR snapshot interpreter admitted an unversioned ROM read.");

            BehavioralFunctionBodyBlock firstBranch = ordered.Body.Blocks.First(block =>
                block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch);
            BehavioralFunctionBoundary loopMutation = ordered with
            {
                Body = ordered.Body with
                {
                    Blocks = Array.AsReadOnly(ordered.Body.Blocks.Select(block => block.Id == firstBranch.Id
                        ? block with { TrueTarget = block.Id }
                        : block).ToArray())
                }
            };
            if (BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(loopMutation, interpreterSnapshot,
                    [1UL, 1UL, 1UL]).Accepted)
                throw new InvalidOperationException("Common BIR snapshot interpreter admitted an unsupported loop edge.");

            BehavioralInstruction[] comparisonInstructions = ordered.Body.Blocks.SelectMany(block => block.Instructions)
                .Where(instruction => instruction.Opcode == BehavioralOpcode.NotEqual).ToArray();
            BehavioralFunctionBoundary comparisonMutation = ordered with
            {
                Body = ordered.Body with
                {
                    Blocks = Array.AsReadOnly(ordered.Body.Blocks.Select(block => block with
                    {
                        Instructions = Array.AsReadOnly(block.Instructions.Select(instruction =>
                            instruction.Opcode == BehavioralOpcode.NotEqual
                                ? instruction with { Opcode = BehavioralOpcode.Equal }
                                : instruction).ToArray())
                    }).ToArray())
                }
            };
            BehavioralStateSnapshotCommitResult mutatedResult =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(comparisonMutation,
                    interpreterSnapshot, [1UL, 1UL, 1UL]);
            if (comparisonInstructions.Length == 0 || !mutatedResult.Accepted ||
                mutatedResult.Snapshot[target.Id].Bits == 1)
                throw new InvalidOperationException("Common BIR interpreter failed to expose a predicate-operation mutation.");

            ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                    .Add(target.Id, new(target.Type, target.CurrentVersion, ushort.MaxValue));
            (ulong commitBits, string returnId) = EvaluateReturn(ordered,
                [1UL, 1UL, 1UL, ushort.MaxValue]);
            ushort committedValue = oracle(true, true, 1, ushort.MaxValue);
            if (commitBits != committedValue)
                throw new InvalidOperationException("Selected compiled return did not match its common BIR path value.");
            BehavioralStateSnapshotCommitResult commit = BehavioralStateSnapshotCommitter.TryCommitReturn(
                ordered, snapshot, returnId, [new(0, ordered.Results[0].Type, committedValue)]);
            if (!commit.Accepted || commit.Snapshot[target.Id] !=
                new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion + 1, 0))
                throw new InvalidOperationException("Short-circuit return did not commit against the typed pre-transition snapshot.");
        }
        finally
        {
            context.Unload();
        }

        Console.WriteLine($"Roslyn-derived non-8080 short-circuit CFG→typed state PASS; symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"conditionBlocks={conditionalBlocks}; comparisons={comparisons}; interpreterOracleComparisons={interpreterComparisons}; stateVersion=17→18; trueFalsePredicates={projectedPathPredicates}; " +
            "compiledCSharp=Passed; independentFormula=Passed; swappedPredicateMutation=detected; operationMutation=detected; staleSnapshot=refused; guardedDivision=refusedWithoutFaultContract; disposition=DiagnosticOnly.");
    }

    private static BehavioralFunctionBoundary SwapFirstPredicateEdges(BehavioralFunctionBoundary boundary)
    {
        BehavioralFunctionBodyBlock target = boundary.Body.Blocks.First(block =>
            block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch);
        BehavioralFunctionBodyBlock[] blocks = boundary.Body.Blocks.Select(block => block.Id == target.Id
            ? block with { TrueTarget = target.FalseTarget, FalseTarget = target.TrueTarget }
            : block).ToArray();
        return boundary with { Body = boundary.Body with { Blocks = Array.AsReadOnly(blocks) } };
    }

    private static ulong Evaluate(BehavioralFunctionBoundary function, ulong[] arguments) =>
        EvaluateReturn(function, arguments).Value;

    private static (ulong Value, string ReturnBlock) EvaluateReturn(BehavioralFunctionBoundary function,
        ulong[] arguments)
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
                ulong Operand(int ordinal) => values[instruction.Operands[ordinal]];
                ulong mask = instruction.Type.Width == 64 ? ulong.MaxValue : (1UL << instruction.Type.Width) - 1;
                ulong value = instruction.Opcode switch
                {
                    BehavioralOpcode.Argument => arguments[instruction.ArgumentOrdinal!.Value],
                    BehavioralOpcode.Constant => (ulong)instruction.ConstantBits!.Value,
                    BehavioralOpcode.Copy or BehavioralOpcode.Convert or BehavioralOpcode.UnaryPlus => Operand(0),
                    BehavioralOpcode.Add => Operand(0) + Operand(1),
                    BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? 1UL : 0UL,
                    BehavioralOpcode.Equal => Operand(0) == Operand(1) ? 1UL : 0UL,
                    BehavioralOpcode.LogicalNot => Operand(0) == 0 ? 1UL : 0UL,
                    _ => throw new InvalidDataException("Short-circuit fixture evaluator does not model " + instruction.Opcode + ".")
                };
                values.Add(instruction.Result, value & mask);
            }
            if (block.TerminatorKind == BehavioralTerminatorKind.Return)
                return (values[block.ReturnValues.Single()], block.Id);
            predecessor = current;
            current = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => block.TrueTarget!,
                BehavioralTerminatorKind.ConditionalBranch => values[block.Condition!] != 0
                    ? block.TrueTarget! : block.FalseTarget!,
                _ => throw new InvalidDataException("Short-circuit fixture has an unsupported terminator.")
            };
        }
        throw new InvalidDataException("Short-circuit fixture did not terminate within the block budget.");
    }
}
