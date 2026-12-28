using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One completed normal STA instruction. Other registers and bus state are held.</summary>
public sealed record StepRetirement(ushort NextPc, int Cycles, ImmutableArray<byte> NextMemory,
    ImmutableArray<(ushort Address, byte Value)> Reads, (ushort Address, byte Value) Write, StepMemoryBirProjection MemoryEffects);

/// <summary>Immutable bytes and verified hashes from the admitted memory-boundary checkpoint and its inputs.</summary>
public sealed record AdmittedStepArtifactBundle(ImmutableArray<byte> MemoryBoundaryCheckpointBytes, string MemoryBoundaryCheckpointSha256,
    ImmutableArray<byte> SourceBytes, string SourceSha256, ImmutableArray<byte> EffectMapBytes, string EffectMapSha256,
    ImmutableArray<byte> InputImageBytes, string InputImageSha256);

/// <summary>One attempt's admitted result or bounded refusal; no live snapshot authority is implied.</summary>
/// <param name="CanonicalBirSha256">Legacy name for the memory-boundary checkpoint digest, not a general BIR digest. Use <see cref="BoundaryCheckpointSha256"/>.</param>
public sealed record AdmittedStepAttemptResult(Guid AttemptId, StepRetirement? Retirement,
    [property: Obsolete("Legacy checkpoint digest name; use BoundaryCheckpointSha256.")] string? CanonicalBirSha256, string? SourceSha256, string? ImageSha256,
    string? RefusalCode, string? RefusalReason)
{
    public AdmittedStepArtifactBundle? Artifacts { get; init; }
    public ushort? InputProgramCounter { get; init; }
    public byte? InputAccumulator { get; init; }
    /// <summary>SHA-256 of the MemoryBoundaryCheckpointCodec bytes in <see cref="Artifacts"/>.</summary>
#pragma warning disable CS0618 // The legacy positional property retains its public API.
    public string? BoundaryCheckpointSha256 => CanonicalBirSha256;
#pragma warning restore CS0618
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Admit one Step and compare its retirement with the pinned STA oracle.</summary>
    public (AdmittedStepAttemptResult Attempt, AdmittedStepOracleBridgeResult? Comparison) EvaluateAdmittedStepAndCompare(
        Guid attemptId, HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        CancellationToken token = default)
    {
        var attempt = EvaluateAdmittedStepAttempt(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, memory, interruptEnabled, interruptPending, isHalted, interruptEnableDelay, token);
        if (attempt.Retirement is null || attempt.RefusalCode is not null || attempt.RefusalReason is not null)
            return (attempt, null);
        return (attempt, AdmittedStepOracleBridge.Compare(attemptId, attempt, token));
    }

    /// <summary>Admit a caller-supplied normal Step snapshot and retain its attempt identity.</summary>
    public AdmittedStepAttemptResult EvaluateAdmittedStepAttempt(Guid attemptId,
        HardwareBindingSource stepSource, HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        AdmittedStepAttemptResult Refuse(string code, string reason) => new(attemptId, null, null, null, null, code, reason);
        if (interruptEnabled && interruptPending)
            return Refuse("FG03-INTERRUPT", "Interrupt delivery requires queue and restart effects.");
        if (isHalted)
            return Refuse("FG03-HALT", "The halted path does not retire an instruction.");
        if (interruptEnableDelay != 0)
            return Refuse("FG03-DELAY", "Delayed interrupt enable requires additional CPU and bus state.");
        if (memory.Length != 65_536)
            return Refuse("FG03-IMAGE", "Step requires a 65536-byte image.");
        byte[] image = memory.ToArray();
        token.ThrowIfCancellationRequested();
        var admission = AdmitStepStage(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, image, out var stage, token);
        if (!admission.Accepted || stage is null)
            return Refuse(admission.RefusalCode ?? "FG04-ADMISSION-STAGE",
                admission.RefusalReason ?? "No admitted Step stage was produced.");
        if (stage.AttemptId != attemptId)
            return Refuse("FG03-ATTEMPT", "The admitted stage belongs to a different attempt.");
        if (stage.ProgramCounter != programCounter || stage.Accumulator != accumulator)
            return Refuse("FG03-INPUT-MISMATCH", "The admitted stage does not match the caller's PC and accumulator.");
        token.ThrowIfCancellationRequested();
        return new(stage.AttemptId, stage.Retirement, stage.BoundaryCheckpointSha256,
            stage.SourceSha256, stage.ImageSha256, null, null)
        { Artifacts = stage.Artifacts, InputProgramCounter = stage.ProgramCounter, InputAccumulator = stage.Accumulator };
    }

    /// <summary>Evaluate one normal Step through compiler-prepared semantic admission.</summary>
    public bool TryEvaluateAdmittedStep(Guid attemptId, HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        out StepRetirement? retirement, out string? refusal, CancellationToken token = default)
    {
        retirement = null;
        token.ThrowIfCancellationRequested();
        if (interruptEnabled && interruptPending)
        { refusal = "FG-03 Step: Interrupt delivery requires queue and restart effects."; return false; }
        if (isHalted)
        { refusal = "FG-03 Step: The halted path returns 4 without retiring an instruction."; return false; }
        if (interruptEnableDelay != 0)
        { refusal = "FG-03 Step: Delayed interrupt enable requires additional CPU and bus state."; return false; }
        if (memory.Length != 65_536)
        { refusal = "FG-03 Step: Step requires a 65536-byte image."; return false; }
        byte[] image = memory.ToArray();
        token.ThrowIfCancellationRequested();
        var admission = AdmitStepStage(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, image, out var stage, token);
        if (!admission.Accepted || stage is null)
        {
            refusal = $"{admission.RefusalCode ?? "FG04-ADMISSION-STAGE"}: {admission.RefusalReason ?? "No admitted Step stage was produced."}";
            return false;
        }
        if (stage.AttemptId != attemptId || stage.ProgramCounter != programCounter || stage.Accumulator != accumulator)
        { refusal = "FG03-INPUT-MISMATCH: The admitted stage does not match the caller's attempt, PC and accumulator."; return false; }
        token.ThrowIfCancellationRequested();
        retirement = stage.Retirement;
        refusal = null;
        return true;
    }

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
            var context = BuildIdentityBoundStepMemoryContext(stepSource, processOpSource, staSource,
                programCounter, image, token);
            var compilation = context.CallEvidence.Compilation;
            if (DocumentationCommentId.GetFirstSymbolForDeclarationId(context.StepExactSymbol, compilation) is not IMethodSymbol step)
                throw new InvalidDataException("FG-03 source candidate Step symbol is unavailable in the pinned compilation.");
            var candidate = StepSourceBinding.Bind(compilation, step, context.CallEvidence.ProcessOp,
                context.CallEvidence.Sta, token);
            var source = context.SourceFiles.Where(file => file.Path == candidate.SourcePath).ToArray();
            var trees = compilation.SyntaxTrees.Where(tree => tree.FilePath.Replace('\\', '/') == candidate.SourcePath).ToArray();
            if (source.Length != 1 || trees.Length != 1 || candidate.StepSymbol != context.StepExactSymbol ||
                !string.Equals(source[0].Sha256, context.StepRawSourceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(source[0].Bytes.AsSpan())), source[0].Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("FG-03 source candidate does not match the captured Step source pin.");
            var bytes = source[0].Bytes.AsSpan();
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                bytes = bytes[3..];
            string text = new System.Text.UTF8Encoding(false, true).GetString(bytes);
            var treeText = trees[0].GetText(token).ToString();
            if (!string.Equals(text, treeText, StringComparison.Ordinal) || candidate.CallStart < 0 ||
                candidate.CallLength <= 0 || candidate.CallStart > treeText.Length - candidate.CallLength)
                throw new InvalidDataException("FG-03 source candidate call span differs from the captured Step tree.");
            var boundary = context.Boundary;
            var effects = context.Projection;
            var result = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, programCounter, accumulator);
            if (result.Reads.Length != 3 || result.NextMemory.Length != image.Length)
                throw new InvalidDataException("Incomplete ProcessOp retirement.");
            ushort lowAddress = unchecked((ushort)(programCounter + 1));
            ushort highAddress = unchecked((ushort)(programCounter + 2));
            if (result.NextPc != unchecked((ushort)(programCounter + 3)) || result.Cycles != 13 ||
                result.Reads[0] != (programCounter, image[programCounter]) || image[programCounter] != 0x32 ||
                result.Reads[1] != (lowAddress, image[lowAddress]) ||
                result.Reads[2] != (highAddress, image[highAddress]))
                throw new InvalidDataException("ProcessOp retirement has an unexpected PC, cycle count, or read trace.");
            ushort target = (ushort)(result.Reads[1].Value | (result.Reads[2].Value << 8));
            if (result.Write != (target, accumulator))
                throw new InvalidDataException("ProcessOp retirement has an unexpected write.");
            for (int i = 0; i < image.Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (result.NextMemory[i] != (i == target ? accumulator : image[i]))
                    throw new InvalidDataException("ProcessOp retirement has an unexpected memory image.");
            }
            string[] operations = ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"];
            if (effects.Effects.IsDefault || effects.Effects.Length != operations.Length)
                throw new InvalidDataException("ProcessOp retirement has incomplete memory effects.");
            for (int i = 0; i < operations.Length; i++)
            {
                var effect = effects.Effects[i];
                if (effect.OperationId != operations[i] || effect.InputVersion != "mem_v0" ||
                    (i == 3 ? effect.OutputVersion != "mem_v1" : effect.OutputVersion is not null) ||
                    (i > 0 && effect.EffectOrder <= effects.Effects[i - 1].EffectOrder))
                    throw new InvalidDataException("ProcessOp retirement has unexpected memory effect ordering or versions.");
            }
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
