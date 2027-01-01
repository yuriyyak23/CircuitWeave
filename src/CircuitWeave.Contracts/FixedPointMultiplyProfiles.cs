namespace CircuitWeave.Contracts;

/// <summary>Supported 16-bit fixed-point multiplication contracts.</summary>
public static class FixedPointMultiplyProfiles
{
    public const string SignedFloorWrap = "signed16-floor-wrap";
    public const string UnsignedFloorWrap = "unsigned16-floor-wrap";
    public const string UnsignedNearestHalfUpWrap = "unsigned16-nearest-half-up-wrap";
    public const string SignedTowardZeroWrap = "signed16-toward-zero-wrap";
    public const string SignedNearestTiesPositiveWrap = "signed16-nearest-ties-positive-wrap";

    public static bool IsSupported(string? profile, int fraction) => profile switch
    {
        SignedFloorWrap or SignedTowardZeroWrap or SignedNearestTiesPositiveWrap => fraction is >= 1 and <= 15,
        UnsignedFloorWrap or UnsignedNearestHalfUpWrap => fraction is >= 1 and <= 16,
        _ => false
    };
}
