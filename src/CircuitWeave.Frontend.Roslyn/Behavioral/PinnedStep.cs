using System.Collections.Immutable;
using CircuitWeave.Bindings;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One completed normal STA instruction. Other registers and bus state are held.</summary>
public sealed record StepRetirement(ushort NextPc, int Cycles, ImmutableArray<byte> NextMemory,
    ImmutableArray<(ushort Address, byte Value)> Reads, (ushort Address, byte Value) Write, StepMemoryBirProjection MemoryEffects);

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Evaluate one normal Step from a caller-owned CPU snapshot and a private memory image.</summary>
    public bool TryEvaluateStep(HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        out StepRetirement? retirement, out string? refusal, CancellationToken token = default)
    {
        retirement = null;
        token.ThrowIfCancellationRequested();
        try
        {
            if (interruptEnabled && interruptPending)
                throw new InvalidDataException("Interrupt delivery requires queue and restart effects.");
            if (isHalted)
                throw new InvalidDataException("The halted path returns 4 without retiring an instruction.");
            if (interruptEnableDelay != 0)
                throw new InvalidDataException("Delayed interrupt enable requires additional CPU and bus state.");
            if (memory.Length != 65_536)
                throw new InvalidDataException("Step requires a 65536-byte image.");

            ArgumentNullException.ThrowIfNull(stepSource);
            ArgumentNullException.ThrowIfNull(processOpSource);
            ArgumentNullException.ThrowIfNull(staSource);
            // Fetch and STA must observe the same pre-instruction bytes, including self-overwriting STA.
            byte[] image = memory.ToArray();
            var effects = InspectStepMemoryBir(stepSource, processOpSource, staSource, programCounter, image, token);
            if (!TryEvaluateProcessOp(processOpSource, staSource, programCounter, accumulator, image,
                    out var nextPc, out var cycles, out var nextMemory, out var reads, out var write,
                    out refusal, token))
                return false;

            if (write is not { } store || reads.Length != 3 || nextMemory.Length != image.Length)
                throw new InvalidDataException("Incomplete ProcessOp retirement.");
            token.ThrowIfCancellationRequested();
            retirement = new(nextPc, cycles, nextMemory, reads, store, effects);
            refusal = null;
            return true;
        }
        catch (Exception error) when (error is RoslynHardwareResolutionException or InvalidDataException
            or ArgumentException or InvalidOperationException or OverflowException or BoundedRoslynCandidateException)
        {
            refusal = "FG-03 Step: " + error.Message;
            return false;
        }
    }
}
