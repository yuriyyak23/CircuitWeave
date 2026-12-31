using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Evaluate the pinned STA body on a private pre-instruction snapshot, excluding opcode fetch.</summary>
    public bool TryEvaluateSta(HardwareBindingSource source, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, out ushort nextPc, out int cycles, out ImmutableArray<byte> nextMemory,
        out ImmutableArray<(ushort Address, byte Value)> reads, out (ushort Address, byte Value)? write,
        out string? refusal, CancellationToken token = default)
    {
        nextPc = programCounter;
        cycles = 0;
        nextMemory = [];
        reads = [];
        write = null;
        token.ThrowIfCancellationRequested();
        try
        {
            ArgumentNullException.ThrowIfNull(source);
            if (memory.Length != 65536) throw new InvalidDataException("STA requires a 65536-byte image.");
            var image = ImmutableArray.CreateBuilder<ulong>(memory.Length);
            foreach (byte element in memory.Span) image.Add(element);
            var owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
                node.Compilation.AssemblyName == source.Assembly && node.PinnedTrees.ContainsKey(source.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new InvalidDataException("STA requires a single compilable pinned owner.");
            var method = new RoslynHardwareSymbolResolver().ResolveWithEvidence(owner.Compilation, source).Method;
            var boundary = BuildSta(owner.Compilation, method, inputs.SourcePins(), image.MoveToImmutable(), token);
            var pc = boundary.StateTargets[0];
            var a = boundary.StateTargets[1];
            Dictionary<string, BehavioralStateSnapshotValue> snapshot = new()
            {
                [pc.Id] = new(pc.Type, 0, programCounter),
                [a.Id] = new(a.Type, 0, accumulator)
            };
            List<(ushort Address, byte Value)> loads = new(2), stores = new(1);
            var evaluation = BehavioralStateSnapshotTransitionInterpreter.EvaluateSta(boundary, snapshot, loads, stores);
            if (!evaluation.Accepted || evaluation.ReturnBlockId is not { } block ||
                evaluation.Results is not [var timing, _] || loads.Count != 2 || stores.Count != 1 ||
                !evaluation.MemorySnapshot.TryGetValue(boundary.MemoryTargets[0].Id, out var updated) ||
                updated.Version != 1)
                throw new InvalidDataException(evaluation.RefusalReason ?? "Incomplete STA memory transition.");
            var commit = BehavioralStateSnapshotCommitter.TryCommitReturn(boundary, snapshot, block, evaluation.Results, sta: true);
            if (!commit.Accepted || !commit.Snapshot.TryGetValue(pc.Id, out var after) || after.Version != 1)
                throw new InvalidDataException(commit.Refusal ?? "Missing PC commit.");
            var bytes = updated.Elements.Select(x => checked((byte)x)).ToImmutableArray();
            token.ThrowIfCancellationRequested();
            cycles = checked((int)timing.Bits);
            nextPc = checked((ushort)after.Bits);
            nextMemory = bytes;
            reads = [.. loads];
            write = stores[0];
            refusal = null;
            return true;
        }
        catch (Exception error) when (error is RoslynHardwareResolutionException or InvalidDataException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            refusal = "FG-02/04 STA: " + error.Message;
            return false;
        }
    }

    private static BehavioralFunctionBoundary BuildSta(Compilation compilation, IMethodSymbol method,
        IReadOnlyDictionary<string, string> pins, ImmutableArray<ulong> image, CancellationToken token)
        => BuildStaWithEvidence(compilation, method, pins, image, token).Boundary;

    private static (BehavioralFunctionBoundary Boundary, ImmediateReadSemanticEvidence Evidence) BuildStaWithEvidence(
        Compilation compilation, IMethodSymbol method, IReadOnlyDictionary<string, string> pins,
        ImmutableArray<ulong> image, CancellationToken token)
    {
        var source = StaSourceBinding.Bind(compilation, method, pins, token);
        var (pair, evidence) = ImmediateReadProjection.BuildWithEvidence(compilation, source.Immediate, pins, token, image, source.Backing, source.Identity);
        var block = pair.Body.Blocks.Single();
        var region = pair.MemoryTargets.Single();
        var pc = new BehavioralStateTarget("cpu.Registers.ProgramCounter", pair.Parameters.Single().Type, 0);
        var a = new BehavioralStateTarget("cpu.Registers.A", region.ElementType, 0);
        var timing = new BehavioralScalarType("int", 32, true, false);
        static BehavioralOrigin Origin(IOperation op) => new(op.Syntax.SyntaxTree.FilePath.Replace('\\','/'),
            op.Syntax.SpanStart, op.Syntax.Span.Length);
        var store = Origin(source.Store);
        var update = Origin(source.Update);
        // Reserve event zero for the incoming PC. Preserve the callee's interleaved
        // compute/read order and consume its actual return selector as the store index.
        var code = block.Instructions.Select(i => i with { EffectOrder = i.EffectOrder + 1 }).ToList();
        var effects = pair.MemoryOperations.Select(m => m with { Order = m.Order + 1 }).ToList();
        var input = code.Single(i => i.Opcode == BehavioralOpcode.Argument);
        int order = Math.Max(code.Max(i => i.EffectOrder ?? 0), effects.Max(m => m.Order)) + 1;
        var accumulator = Origin(source.AccumulatorOrigin);
        code.Add(new("sta.a", BehavioralOpcode.Argument, [], a.Type, null, accumulator, 1));
        var readA = new BehavioralReadState(a.Id, 0, "sta.a", a.Type, accumulator) { EffectOrder = order++ };
        effects.Add(new BehavioralMemoryWriteOperation(order++, block.Id, region.Id,
            pair.Selectors.Single().Value, 0, 1, "sta.a")
        {
            Origin = new(store.Path, store.Start, store.Length, pins[store.Path].ToLowerInvariant())
        });
        code.Add(new("sta.length", BehavioralOpcode.Constant, [], pc.Type, 3, update));
        code.Add(new("sta.next", BehavioralOpcode.Add, [input.Result, "sta.length"], pc.Type, null, update)
            { EffectOrder = order++ });
        code.Add(new("sta.cycles", BehavioralOpcode.Constant, [], timing, 13, Origin(source.Return)));
        var next = new BehavioralFunctionResultSelector(1, block.Id, "sta.next") { EffectOrder = order };
        var current = new BehavioralReadState(pc.Id, 0, input.Result, pc.Type, input.Origin) { EffectOrder = 0 };
        var boundary = pair with
        {
            ExactSymbol = method.GetDocumentationCommentId()!,
            SemanticTextSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source.Digest + pair.SemanticTextSha256))),
            Parameters = [new(0, pc.Type), new(1, a.Type)],
            Results = [new(0, "cycles", timing), new(1, "nextPc", pc.Type)],
            Selectors = [new(0, block.Id, "sta.cycles"), next],
            Body = pair.Body with { Blocks = [block with { Instructions = code.AsReadOnly(), ReturnValues = ["sta.cycles", "sta.next"] }] },
            StateTargets = [pc, a],
            StateCommits = [new BehavioralStateEffects([current, readA], new(pc.Id, 1, pc.Type, [next])) { Target = pc }],
            MemoryOperations = effects.AsReadOnly(),
            MemoryBlockVersions = [new(block.Id, region.Id, 0, 1)],
            MemoryVersionIdentities = [.. pair.MemoryVersionIdentities, new(region.Id, 1, "mem_v1")]
        };
        return (boundary, evidence);
    }
}
