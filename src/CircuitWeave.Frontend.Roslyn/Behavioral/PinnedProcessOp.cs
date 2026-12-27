using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>
    /// Fetches one opcode from the pinned ProcessOp memory image and evaluates the
    /// existing STA BIR only for the 0x32 dispatch arm.
    /// </summary>
    public bool TryEvaluateProcessOp(HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, out ushort nextPc, out int cycles,
        out ImmutableArray<byte> nextMemory, out ImmutableArray<(ushort Address, byte Value)> reads,
        out (ushort Address, byte Value)? write, out string? refusal,
        CancellationToken token = default)
    {
        nextPc = programCounter;
        cycles = 0;
        nextMemory = [];
        reads = [];
        write = null;
        token.ThrowIfCancellationRequested();
        try
        {
            ArgumentNullException.ThrowIfNull(processOpSource);
            ArgumentNullException.ThrowIfNull(staSource);
            if (memory.Length != 65_536)
                throw new InvalidDataException("ProcessOp requires a 65536-byte image.");

            RoslynProjectCompilationNode? owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
                node.Compilation.AssemblyName == processOpSource.Assembly &&
                node.PinnedTrees.ContainsKey(processOpSource.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new InvalidDataException("ProcessOp requires a single compilable pinned owner.");

            IMethodSymbol processOp = new RoslynHardwareSymbolResolver()
                .ResolveWithEvidence(owner.Compilation, processOpSource).Method;
            ProcessOpSourceBinding.Bind(owner.Compilation, processOp, token);

            byte opcode = memory.Span[programCounter];
            if (opcode != 0x32)
                throw new InvalidDataException($"ProcessOp opcode 0x{opcode:X2} is outside the accepted STA branch 0x32.");

            if (!TryEvaluateSta(staSource, programCounter, accumulator, memory, out nextPc, out cycles,
                    out nextMemory, out ImmutableArray<(ushort Address, byte Value)> staReads, out write,
                    out refusal, token))
            {
                reads = [];
                return false;
            }

            reads = staReads.Insert(0, (programCounter, opcode));
            refusal = null;
            return true;
        }
        catch (Exception error) when (error is RoslynHardwareResolutionException or InvalidDataException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            nextPc = programCounter;
            cycles = 0;
            nextMemory = [];
            reads = [];
            write = null;
            refusal = "FG-06 ProcessOp: " + error.Message;
            return false;
        }
    }
}
