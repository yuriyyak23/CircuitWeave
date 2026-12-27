using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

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
            byte[] image = memory.ToArray();
            var owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
                node.Compilation.AssemblyName == stepSource.Assembly && node.PinnedTrees.ContainsKey(stepSource.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new InvalidDataException("Step requires one compilable pinned owner.");
            var resolver = new RoslynHardwareSymbolResolver();
            IMethodSymbol Resolve(HardwareBindingSource source)
            {
                if (source.Repository != stepSource.Repository || source.Commit != stepSource.Commit ||
                    source.Assembly != stepSource.Assembly || !owner.PinnedTrees.ContainsKey(source.Path))
                    throw new InvalidDataException("Step, ProcessOp and STA must share one pinned compilation and revision.");
                return resolver.ResolveExactMethod(owner.Compilation, source);
            }

            var step = Resolve(stepSource);
            var process = Resolve(processOpSource);
            var sta = Resolve(staSource);
            StepSourceBinding.Bind(owner.Compilation, step, process, sta, token);
            var pins = inputs.SourcePins();
            var field = process.Parameters[0].Type.GetMembers("_bytes").OfType<IFieldSymbol>().Single();
            string path = field.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath.Replace('\\', '/');
            if (field.GetDocumentationCommentId() is not { } fieldId || !pins.TryGetValue(path, out var pin))
                throw new InvalidDataException("Memory backing requires a pinned field declaration.");
            var boundary = BuildPinnedProcessOp(owner.Compilation, process, sta, pins, image, token);
            var effects = ProjectStepMemoryBir(boundary, $"{fieldId}@{pin.ToLowerInvariant()}", programCounter, image);
            var result = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, programCounter, accumulator);
            if (result.Reads.Length != 3 || result.NextMemory.Length != image.Length)
                throw new InvalidDataException("Incomplete ProcessOp retirement.");
            token.ThrowIfCancellationRequested();
            retirement = new(result.NextPc, result.Cycles, result.NextMemory, result.Reads, result.Write, effects);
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
