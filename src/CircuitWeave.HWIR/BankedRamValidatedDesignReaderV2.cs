namespace CircuitWeave.HWIR;

/// <summary>
/// Reads canonical HWIR v0.2 bytes and applies strict semantic admission.
/// Syntax failures and cancellation propagate from the codec; semantic refusals
/// are returned unchanged by the validator.
/// </summary>
public static class BankedRamValidatedDesignReaderV2
{
    public static HwValidationResult Read(ReadOnlySpan<byte> payload,
        CancellationToken cancellationToken = default)
    {
        HwDesign design = BankedRamDesignCodecV2.Deserialize(payload, cancellationToken);
        return new FailClosedHardwareIrValidator().Validate(design, cancellationToken);
    }
}
