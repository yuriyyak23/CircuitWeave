using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Bounded result of joining approved artifact bytes to one semantic reader attempt.</summary>
public sealed record SemanticBirAdmissionResult(bool Accepted, string? RefusalCode,
    string? RefusalReason, ProcessOpReaderSuccess? ReaderSuccess,
    StepMemoryBirProjection? Projection)
{
    internal CoreIdentityAdmission? Identity { get; init; }

    public static SemanticBirAdmissionResult Refuse(string code, string reason) =>
        new(false, code, reason, null, null);
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    internal sealed class AdmittedStepStage
    {
        internal Guid AttemptId { get; }
        internal ushort ProgramCounter { get; }
        internal byte Accumulator { get; }
        internal CoreIdentityAdmission Identity { get; }
        internal BehavioralFunctionBoundary Boundary { get; }
        internal StepMemoryBirProjection Projection { get; }
        internal Cpu8080P0SharedAddressMapping Mapping { get; }
        internal StepRetirement Retirement { get; }
        internal string BoundaryCheckpointSha256 => Artifacts.MemoryBoundaryCheckpointSha256;
        internal string CanonicalBirSha256 => BoundaryCheckpointSha256;
        internal string SourceSha256 { get; }
        internal string ImageSha256 => Projection.ImageSha256;
        internal AdmittedStepArtifactBundle Artifacts { get; }
        internal string ExactSymbol => Boundary.ExactSymbol;
        internal string StepExactSymbol { get; }
        internal string StepSymbolDigest { get; }
        internal string StepSourceDigest { get; }

        private AdmittedStepStage(Guid attemptId, ushort pc, byte accumulator, CoreIdentityAdmission identity,
            BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection,
            Cpu8080P0SharedAddressMapping mapping, StepRetirement retirement, string canonicalSha, string sourceSha,
            string stepExactSymbol, string stepSymbolDigest, string stepSourceDigest, AdmittedStepArtifactBundle artifacts)
        {
            AttemptId = attemptId; ProgramCounter = pc; Accumulator = accumulator; Identity = identity;
            Boundary = boundary; Projection = projection; Mapping = mapping; Retirement = retirement;
            Artifacts = artifacts;
            if (!string.Equals(canonicalSha, BoundaryCheckpointSha256, StringComparison.Ordinal))
                throw new InvalidDataException("The checkpoint digest differs from the admitted artifact.");
            SourceSha256 = sourceSha;
            StepExactSymbol = stepExactSymbol; StepSymbolDigest = stepSymbolDigest; StepSourceDigest = stepSourceDigest;
        }
        internal static SemanticBirAdmissionResult IssuePrepared(BoundedRoslynHardwareFrontend frontend, Guid attemptId,
            HardwareBindingSource stepSource, HardwareBindingSource processOpSource, HardwareBindingSource staSource,
            ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
            out AdmittedStepStage? stage, CancellationToken token)
        {
            stage = null;
            if (attemptId == Guid.Empty)
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-ATTEMPT", "The attempt identity is empty.");
            try
            {
                token.ThrowIfCancellationRequested();
                if (memory.Length != 65_536)
                    return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-IMAGE", "The admitted image shape is invalid.");
                byte[] image = memory.ToArray();
                var context = frontend.BuildIdentityBoundStepMemoryContext(stepSource, processOpSource, staSource, programCounter, image, token);
                var source = context.SourceFiles.Single(file => file.Path == stepSource.Path.Replace('\\', '/'));
                if (!string.Equals(source.Sha256, context.StepRawSourceSha256, StringComparison.Ordinal))
                    return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-STEP-SOURCE", "Step captured source digest differs from the raw source pin.");
                byte[] sourceBytes = source.Bytes.ToArray();
                string text = PinnedRoslynCandidateInputs.DecodeUtf8Source(sourceBytes);
                var artifacts = ExportPreparedStepArtifacts(context, token);
                var mapping = MapSharedAddress(context.Boundary, token);
                var pins = new StepMemorySemanticReaderPins(mapping.BirSha256, context.Projection.ImageSha256,
                    Convert.ToHexStringLower(SHA256.HashData(artifacts.EffectMap)), source.Sha256, text,
                    artifacts.EffectMap, Math.Max(65_536, sourceBytes.Length), sourceBytes,
                    Convert.ToHexStringLower(SHA256.HashData(artifacts.Bir)));
                var result = frontend.AdmitSemanticBirCore(processOpSource, staSource, programCounter, accumulator, image,
                    artifacts.Bir, sourceBytes, artifacts.EffectMap, context.Boundary, context.Projection, pins,
                    out var accepted, token, context);
                token.ThrowIfCancellationRequested();
                if (accepted is not null)
                    stage = new AdmittedStepStage(attemptId, programCounter, accumulator, context.Identity,
                        accepted.Boundary, accepted.Projection, accepted.Mapping, accepted.Retirement,
                        accepted.CanonicalSha, accepted.SourceSha, context.StepExactSymbol, context.StepSymbolDigest, context.StepSourceDigest, accepted.Artifacts);
                return result with { Identity = stage is null ? null : context.Identity };
            }
            catch (ProcessOpContextRefusalException exception)
            { return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-PROCESSOP-" + exception.Refusal, "ProcessOp source binding refused: " + exception.Refusal); }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception) when (exception is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException)
            { return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-IDENTITY", "The identity-bound Step memory context was refused."); }
        }
        internal static SemanticBirAdmissionResult Issue(BoundedRoslynHardwareFrontend frontend, Guid attemptId, HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource, ushort programCounter,
        byte accumulator, ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBirBytes,
        ReadOnlyMemory<byte> sourceBytes, ReadOnlyMemory<byte> effectMapBytes, StepMemorySemanticReaderPins pins,
        out AdmittedStepStage? stage, CancellationToken token = default)
    {
        stage = null;
        if (attemptId == Guid.Empty)
            return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-ATTEMPT", "The attempt identity is empty.");
        if (pins is null)
            return SemanticBirAdmissionResult.Refuse("FG04-PIN", "Artifact or source pins are invalid.");
        try
        {
            if (memory.Length != 65_536)
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-IMAGE", "The admitted image shape is invalid.");
            byte[] image = memory.ToArray();
            var context = frontend.BuildIdentityBoundStepMemoryContext(stepSource, processOpSource, staSource, programCounter, image, token);
            var result = frontend.AdmitSemanticBirCore(processOpSource, staSource, programCounter, accumulator, image,
                canonicalBirBytes, sourceBytes, effectMapBytes, context.Boundary, context.Projection, pins,
                out var accepted, token, context);
            token.ThrowIfCancellationRequested();
            if (accepted is not null)
                stage = new AdmittedStepStage(attemptId, programCounter, accumulator, context.Identity,
                    accepted.Boundary, accepted.Projection, accepted.Mapping, accepted.Retirement,
                    accepted.CanonicalSha, accepted.SourceSha, context.StepExactSymbol,
                    context.StepSymbolDigest, context.StepSourceDigest, accepted.Artifacts);
            return result with { Identity = stage is null ? null : context.Identity };
        }
        catch (ProcessOpContextRefusalException exception)
        { return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-PROCESSOP-" + exception.Refusal, "ProcessOp source binding refused: " + exception.Refusal); }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException)
        { return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-IDENTITY", "The identity-bound Step memory context was refused."); }
        }
    }

    internal SemanticBirAdmissionResult AdmitStepStage(Guid attemptId, HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource, ushort programCounter,
        byte accumulator, ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBirBytes,
        ReadOnlyMemory<byte> sourceBytes, ReadOnlyMemory<byte> effectMapBytes, StepMemorySemanticReaderPins pins,
        out AdmittedStepStage? stage, CancellationToken token = default)
        => AdmittedStepStage.Issue(this, attemptId, stepSource, processOpSource, staSource, programCounter,
            accumulator, memory, canonicalBirBytes, sourceBytes, effectMapBytes, pins, out stage, token);

    internal SemanticBirAdmissionResult AdmitStepStage(Guid attemptId, HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource, ushort programCounter,
        byte accumulator, ReadOnlyMemory<byte> memory, out AdmittedStepStage? stage, CancellationToken token = default)
        => AdmittedStepStage.IssuePrepared(this, attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, memory, out stage, token);

    private sealed record AcceptedCore(BehavioralFunctionBoundary Boundary, StepMemoryBirProjection Projection,
        Cpu8080P0SharedAddressMapping Mapping, StepRetirement Retirement, string CanonicalSha, string SourceSha, AdmittedStepArtifactBundle Artifacts);
    /// <summary>
    /// Builds the identity-bound boundary through the existing Step/ProcessOp/STA
    /// admission path, then joins the approved artifact tuple through the reader.
    /// </summary>
    internal SemanticBirAdmissionResult AdmitSemanticBir(
        HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBirBytes,
        ReadOnlyMemory<byte> sourceBytes, ReadOnlyMemory<byte> effectMapBytes,
        StepMemorySemanticReaderPins pins, CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (memory.Length != 65_536)
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-IMAGE", "The admitted image shape is invalid.");
            byte[] imageSnapshot = memory.ToArray();
            IdentityBoundStepMemoryContext context = BuildIdentityBoundStepMemoryContext(
                stepSource, processOpSource, staSource, programCounter, imageSnapshot, token);
            SemanticBirAdmissionResult result = AdmitSemanticBirCore(processOpSource, staSource, programCounter, accumulator,
                imageSnapshot, canonicalBirBytes, sourceBytes, effectMapBytes, context.Boundary,
                context.Projection, pins, out _, token, context);
            return result with { Identity = result.Accepted ? context.Identity : null };
        }
        catch (ProcessOpContextRefusalException exception)
        { return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-PROCESSOP-" + exception.Refusal, "ProcessOp source binding refused: " + exception.Refusal); }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException
            or InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-IDENTITY",
                "The identity-bound Step memory context was refused.");
        }
    }

    /// <summary>
    /// Joins one approved canonical BIR byte bundle and exact source/effect-map bytes to
    /// the typed ProcessOp producer and semantic reader. Each digest domain is checked
    /// independently before either result is admitted.
    /// </summary>
    internal SemanticBirAdmissionResult AdmitSemanticBir(
        HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        ReadOnlyMemory<byte> canonicalBirBytes, ReadOnlyMemory<byte> sourceBytes,
        ReadOnlyMemory<byte> effectMapBytes, BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection, StepMemorySemanticReaderPins pins,
        CancellationToken token = default)
        => AdmitSemanticBirCore(processOpSource, staSource, programCounter, accumulator, memory, canonicalBirBytes,
            sourceBytes, effectMapBytes, boundary, projection, pins, out _, token);

    private SemanticBirAdmissionResult AdmitSemanticBirCore(
        HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        ReadOnlyMemory<byte> canonicalBirBytes, ReadOnlyMemory<byte> sourceBytes,
        ReadOnlyMemory<byte> effectMapBytes, BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection, StepMemorySemanticReaderPins pins,
        out AcceptedCore? accepted, CancellationToken token, IdentityBoundStepMemoryContext? context = null)
    {
        accepted = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (context is not null &&
                (!ReferenceEquals(boundary, context.Boundary) || !ReferenceEquals(projection, context.Projection)))
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-CONTEXT", "The boundary or projection does not belong to the captured context.");
            ArgumentNullException.ThrowIfNull(processOpSource);
            ArgumentNullException.ThrowIfNull(staSource);
            ArgumentNullException.ThrowIfNull(boundary);
            ArgumentNullException.ThrowIfNull(projection);
            ArgumentNullException.ThrowIfNull(pins);
            if (context is not null && !string.Equals(pins.SourceSha256, context.StepRawSourceSha256, StringComparison.Ordinal))
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-STEP-SOURCE", "Step captured source digest differs from the raw source pin.");
            static bool Hash(string? value) => value is { Length: 64 } && value.All(c =>
                c is >= '0' and <= '9' or >= 'a' and <= 'f');
            if (!Hash(pins.BoundarySha256) || !Hash(pins.CanonicalBirSha256 ?? string.Empty) ||
                !Hash(pins.ImageSha256) || !Hash(pins.SourceSha256) || !Hash(pins.EffectMapSha256) ||
                string.IsNullOrEmpty(pins.SourceText) || pins.MaximumSourceBytes <= 0 ||
                System.Text.Encoding.UTF8.GetByteCount(pins.SourceText) > pins.MaximumSourceBytes)
                return SemanticBirAdmissionResult.Refuse(
                    "FG04-ADMISSION-PIN", "The semantic admission pins are malformed.");
            if (memory.Length != 65_536 || projection.ProgramCounter != programCounter)
                return SemanticBirAdmissionResult.Refuse(
                    "FG04-ADMISSION-IMAGE", "The admitted image shape or program counter differs from the context.");
            string imageSha = Convert.ToHexStringLower(SHA256.HashData(memory.Span));
            if (!string.Equals(imageSha, pins.ImageSha256, StringComparison.Ordinal) ||
                !string.Equals(imageSha, projection.ImageSha256, StringComparison.Ordinal))
                return SemanticBirAdmissionResult.Refuse(
                    "FG04-ADMISSION-IMAGE", "The admitted image digest differs from the context pins.");
            if (canonicalBirBytes.IsEmpty || sourceBytes.IsEmpty || effectMapBytes.IsEmpty ||
                sourceBytes.Length > pins.MaximumSourceBytes || effectMapBytes.Length > 65_536 ||
                !sourceBytes.Span.SequenceEqual(pins.SourceBytes.Span) ||
                !effectMapBytes.Span.SequenceEqual(pins.EffectMapBytes.Span))
                return SemanticBirAdmissionResult.Refuse(
                    "FG04-ADMISSION-BYTES", "Approved artifact bytes do not match the reader pins.");

            if (canonicalBirBytes.Length > 16 * 1024 * 1024)
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-BYTES", "The canonical boundary exceeds the codec limit.");
            byte[] canonicalSnapshot = canonicalBirBytes.ToArray();
            byte[] sourceSnapshot = sourceBytes.ToArray();
            byte[] effectMapSnapshot = effectMapBytes.ToArray();
            if (!sourceSnapshot.AsSpan().SequenceEqual(pins.SourceBytes.Span))
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-BYTES", "Approved artifact bytes do not match the reader pins.");
            if (!effectMapSnapshot.AsSpan().SequenceEqual(pins.EffectMapBytes.Span))
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-BYTES", "Effect map bytes differ from the reader pins.");
            pins = pins with { SourceBytes = sourceSnapshot, EffectMapBytes = effectMapSnapshot };
            string canonicalSha = Convert.ToHexStringLower(SHA256.HashData(canonicalSnapshot));
            string sourceSha = Convert.ToHexStringLower(SHA256.HashData(sourceSnapshot));
            string effectMapSha = Convert.ToHexStringLower(SHA256.HashData(effectMapSnapshot));
            if (!string.Equals(canonicalSha, pins.CanonicalBirSha256, StringComparison.Ordinal) ||
                !string.Equals(sourceSha, pins.SourceSha256, StringComparison.Ordinal) ||
                !string.Equals(effectMapSha, pins.EffectMapSha256, StringComparison.Ordinal))
                return SemanticBirAdmissionResult.Refuse(
                    "FG04-ADMISSION-DIGEST", "Approved artifact bytes do not match their digest pins.");

            BehavioralFunctionBoundary admittedBoundary;
            try
            {
                admittedBoundary = MemoryBoundaryCheckpointCodec.Decode(canonicalSnapshot, token,
                    boundary.ExactSymbol, boundary.SemanticTextSha256);
                if (!canonicalSnapshot.AsSpan().SequenceEqual(MemoryBoundaryCheckpointCodec.Encode(boundary, token)))
                    return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-BOUNDARY", "The canonical boundary differs from the identity-bound context.");
            }
            catch (InvalidDataException)
            {
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-BOUNDARY", "The canonical boundary was refused.");
            }

            var mapping = MapSharedAddress(admittedBoundary, token);
            if (!string.Equals(mapping.BirSha256, pins.BoundarySha256, StringComparison.Ordinal))
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-BOUNDARY", "The boundary digest differs from its pin.");
            StepMemoryBirProjection admittedProjection = ProjectStepMemoryBir(admittedBoundary,
                projection.SourceRegionId, programCounter, memory);
            if (!StepEffectMapDraftJoin.Matches(effectMapSnapshot, admittedProjection, mapping.BirSha256, token))
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-EFFECT-MAP", "The effect map differs from the admitted boundary.");

            if (!TryProducePreparedProcessOpReaderResult(admittedBoundary, programCounter, accumulator,
                    memory, canonicalSnapshot, canonicalSha, out ProcessOpReaderSuccess? success,
                    out ProcessOpReaderRefusal? refusal, token) || success is null)
            {
                return refusal?.Code switch
                {
                    ProcessOpReaderRefusalCode.MissingCanonicalBir => SemanticBirAdmissionResult.Refuse("FG04-PRODUCER-CANONICAL", "The ProcessOp producer requires canonical bytes."),
                    ProcessOpReaderRefusalCode.CanonicalDigestMismatch => SemanticBirAdmissionResult.Refuse("FG04-PRODUCER-DIGEST", "The ProcessOp canonical digest does not match."),
                    ProcessOpReaderRefusalCode.IncompleteEnvelope => SemanticBirAdmissionResult.Refuse("FG04-PRODUCER-ENVELOPE", "The ProcessOp reader envelope is incomplete."),
                    ProcessOpReaderRefusalCode.ImageMismatch => SemanticBirAdmissionResult.Refuse("FG04-PRODUCER-IMAGE", "The ProcessOp boundary image does not match."),
                    ProcessOpReaderRefusalCode.InvalidEffects => SemanticBirAdmissionResult.Refuse("FG04-PRODUCER-EFFECTS", "The ProcessOp source effects are incomplete."),
                    ProcessOpReaderRefusalCode.InvalidSourceOrigin => SemanticBirAdmissionResult.Refuse("FG04-PRODUCER-ORIGIN", "The ProcessOp source origin is invalid."),
                    ProcessOpReaderRefusalCode.EvaluationRefused => SemanticBirAdmissionResult.Refuse("FG04-PRODUCER-EVALUATION", "The ProcessOp evaluation was refused."),
                    ProcessOpReaderRefusalCode.Unspecified => SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-PRODUCER", "The typed ProcessOp producer refused the approved artifacts."),
                    _ => SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-PRODUCER", "The typed ProcessOp producer refused the approved artifacts.")
                };
            }

            StepMemorySemanticReaderResult reader = context is null
                ? ReadSemanticStepMemory(success, admittedBoundary, admittedProjection, pins, token)
                : ReadSemanticStepMemory(success, admittedBoundary, admittedProjection, pins, context, token);
            if (!reader.Accepted || reader.Projection is null)
                return SemanticBirAdmissionResult.Refuse(reader.RefusalCode ?? "FG04-ADMISSION-READER",
                    reader.RefusalReason ?? "The semantic reader refused the approved artifacts.");
            token.ThrowIfCancellationRequested();
            var retirement = new StepRetirement(success.NextPc, success.Cycles, success.NextMemory,
                success.Reads, success.Write, reader.Projection);
            if (ValidateStaRetirement(retirement, programCounter, accumulator, memory.Span, token) is { } reason)
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-RETIREMENT", reason);
            accepted = new(admittedBoundary, reader.Projection, mapping, retirement,
                canonicalSha, sourceSha, new AdmittedStepArtifactBundle(
                    System.Collections.Immutable.ImmutableArray.CreateRange(canonicalSnapshot), canonicalSha,
                    System.Collections.Immutable.ImmutableArray.CreateRange(sourceSnapshot), sourceSha,
                    System.Collections.Immutable.ImmutableArray.CreateRange(effectMapSnapshot), effectMapSha,
                    System.Collections.Immutable.ImmutableArray.CreateRange(memory.ToArray()), imageSha));
            return new(true, null, null, success, reader.Projection);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException
            or InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-REFUSED",
                "The bounded semantic admission was refused.");
        }
    }
}
