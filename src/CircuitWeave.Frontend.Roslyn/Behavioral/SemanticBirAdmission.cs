using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Bounded result of joining approved artifact bytes to one semantic reader attempt.</summary>
public sealed record SemanticBirAdmissionResult(bool Accepted, string? RefusalCode,
    string? RefusalReason, ProcessOpReaderSuccess? ReaderSuccess,
    StepMemoryBirProjection? Projection)
{
    public static SemanticBirAdmissionResult Refuse(string code, string reason) =>
        new(false, code, reason, null, null);
}

public sealed partial class BoundedRoslynHardwareFrontend
{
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
            IdentityBoundStepMemoryContext context = BuildIdentityBoundStepMemoryContext(
                stepSource, processOpSource, staSource, programCounter, memory, token);
            return AdmitSemanticBir(processOpSource, staSource, programCounter, accumulator,
                memory, canonicalBirBytes, sourceBytes, effectMapBytes, context.Boundary,
                context.Projection, pins, token);
        }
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
    {
        try
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(processOpSource);
            ArgumentNullException.ThrowIfNull(staSource);
            ArgumentNullException.ThrowIfNull(boundary);
            ArgumentNullException.ThrowIfNull(projection);
            ArgumentNullException.ThrowIfNull(pins);
            static bool Hash(string value) => value.Length == 64 && value.All(c =>
                c is >= '0' and <= '9' or >= 'a' and <= 'f');
            if (!Hash(pins.BoundarySha256) || !Hash(pins.CanonicalBirSha256 ?? string.Empty) ||
                !Hash(pins.ImageSha256) || !Hash(pins.SourceSha256) || !Hash(pins.EffectMapSha256) ||
                pins.SourceText.Length == 0 || pins.MaximumSourceBytes <= 0 ||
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

            string canonicalSha = Convert.ToHexStringLower(SHA256.HashData(canonicalBirBytes.Span));
            string sourceSha = Convert.ToHexStringLower(SHA256.HashData(sourceBytes.Span));
            string effectMapSha = Convert.ToHexStringLower(SHA256.HashData(effectMapBytes.Span));
            if (!string.Equals(canonicalSha, pins.CanonicalBirSha256, StringComparison.Ordinal) ||
                !string.Equals(sourceSha, pins.SourceSha256, StringComparison.Ordinal) ||
                !string.Equals(effectMapSha, pins.EffectMapSha256, StringComparison.Ordinal))
                return SemanticBirAdmissionResult.Refuse(
                    "FG04-ADMISSION-DIGEST", "Approved artifact bytes do not match their digest pins.");

            if (!TryProduceProcessOpReaderResult(processOpSource, staSource, programCounter, accumulator,
                    memory, canonicalBirBytes, canonicalSha, out ProcessOpReaderSuccess? success,
                    out ProcessOpReaderRefusal? refusal, token) || success is null)
                return SemanticBirAdmissionResult.Refuse("FG04-ADMISSION-PRODUCER",
                    "The typed ProcessOp producer refused the approved artifacts.");

            StepMemorySemanticReaderResult reader = ReadSemanticStepMemory(
                success, boundary, projection, pins, token);
            if (!reader.Accepted || reader.Projection is null)
                return SemanticBirAdmissionResult.Refuse(reader.RefusalCode ?? "FG04-ADMISSION-READER",
                    reader.RefusalReason ?? "The semantic reader refused the approved artifacts.");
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
