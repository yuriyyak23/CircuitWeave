using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>
/// Reads canonical HWIR v0.2 bytes and applies strict semantic admission.
/// Syntax failures and cancellation propagate from the codec; semantic refusals
/// are returned unchanged by the validator.
/// </summary>
public static class BankedRamValidatedDesignReaderV2
{
    /// <summary>Checks an independently supplied canonical v0.2 candidate digest before strict admission.</summary>
    public static HwValidationResult Read(ReadOnlySpan<byte> payload, string? expectedDigest,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (expectedDigest is not { Length: 64 } ||
            !expectedDigest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            return DigestRefusal();

        if (!CanonicalHwirCodec.MatchesCandidateDigest("hwir/v0.2", payload,
                expectedDigest, cancellationToken))
            return DigestRefusal();

        return Read(payload, cancellationToken);
    }

    private static HwValidationResult DigestRefusal() => new(false, null,
        [new HwDiagnostic("HWI0406", HwDiagnosticSeverity.Error,
            "The expected canonical v0.2 candidate digest is missing, invalid, or mismatched.")]);

    public static HwValidationResult Read(ReadOnlySpan<byte> payload,
        CancellationToken cancellationToken = default)
    {
        HwDesign design = BankedRamDesignCodecV2.Deserialize(payload, cancellationToken);
        return new FailClosedHardwareIrValidator().Validate(design, cancellationToken);
    }
}
