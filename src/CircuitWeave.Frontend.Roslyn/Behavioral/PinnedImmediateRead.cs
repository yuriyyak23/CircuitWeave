using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>
    /// Evaluate the pinned ReadImmediate source on a snapshot of Registers.ProgramCounter
    /// and Memory._bytes. The trace contains only reads performed by the BIR interpreter.
    /// No RAM materialization or persisted checkpoint is produced.
    /// </summary>
    public bool TryEvaluateReadImmediate(HardwareBindingSource source, ushort programCounter,
        ReadOnlyMemory<byte> memory, out ushort value, out ImmutableArray<(ushort Address, byte Value)> reads,
        out string? refusal, CancellationToken token = default)
    {
        value = 0;
        reads = [];
        token.ThrowIfCancellationRequested();
        try
        {
            ArgumentNullException.ThrowIfNull(source);
            if (memory.Length != 65536)
                throw new InvalidDataException("Memory._bytes requires exactly 65536 bytes.");
            var image = ImmutableArray.CreateBuilder<ulong>(memory.Length);
            foreach (byte element in memory.Span) image.Add(element);
            RoslynProjectCompilationNode? owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
                node.Compilation.AssemblyName == source.Assembly && node.PinnedTrees.ContainsKey(source.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new InvalidDataException("ReadImmediate requires a single compilable pinned owner.");
            IMethodSymbol method = new RoslynHardwareSymbolResolver().ResolveWithEvidence(owner.Compilation, source).Method;
            BehavioralFunctionBoundary boundary = ImmediateReadProjection.Build(owner.Compilation, method,
                inputs.SourcePins(), token, image.MoveToImmutable());
            List<(ushort Address, byte Value)> trace = new(2);
            var evaluation = BehavioralStateSnapshotTransitionInterpreter.EvaluateImmediate(boundary, programCounter, trace);
            if (!evaluation.Accepted || evaluation.Results is not [{ Type: { Width: 16, IsSigned: false }, Bits: var bits }] ||
                trace.Count != 2 || bits > ushort.MaxValue)
                throw new InvalidDataException(evaluation.RefusalReason ?? "Expected two BIR reads and one UInt16 result.");
            token.ThrowIfCancellationRequested();
            value = (ushort)bits;
            reads = [.. trace];
            refusal = null;
            return true;
        }
        catch (Exception error) when (error is RoslynHardwareResolutionException or InvalidDataException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            refusal = "FG-02/04 ReadImmediate: " + error.Message;
            return false;
        }
    }
}
