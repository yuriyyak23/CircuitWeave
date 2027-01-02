namespace CircuitWeave.Contracts;

/// <summary>Supported 16-bit fixed-point multiplication contracts.</summary>
public static class FixedPointMultiplyProfiles
{
    public const string SignedFloorWrap = "signed16-floor-wrap";
    public const string UnsignedFloorWrap = "unsigned16-floor-wrap";
    public const string UnsignedNearestHalfUpWrap = "unsigned16-nearest-half-up-wrap";
    public const string UnsignedNearestTiesEvenWrap = "unsigned16-nearest-ties-even-wrap";
    public const string SignedTowardZeroWrap = "signed16-toward-zero-wrap";
    public const string SignedNearestTiesPositiveWrap = "signed16-nearest-ties-positive-wrap";
    public const string SignedNearestTiesEvenWrap = "signed16-nearest-ties-even-wrap";
    public const string SignedCeilingWrap = "signed16-ceiling-wrap";
    public const string UnsignedCeilingWrap = "unsigned16-ceiling-wrap";
    public const string SignedQ15FloorSaturate = "signed16-q15-floor-saturate";
    public const string SignedFloorSaturate = "signed16-floor-saturate";
    public const string UnsignedFloorSaturate = "unsigned16-floor-saturate";
    public const string UnsignedCeilingSaturate = "unsigned16-ceiling-saturate";

    public static bool IsSupported(string? profile, int fraction) => profile switch
    {
        SignedFloorWrap or SignedTowardZeroWrap or SignedNearestTiesPositiveWrap or
            SignedNearestTiesEvenWrap or SignedCeilingWrap => fraction is >= 1 and <= 15,
        UnsignedFloorWrap or UnsignedNearestHalfUpWrap or UnsignedNearestTiesEvenWrap or
            UnsignedFloorSaturate or UnsignedCeilingWrap or UnsignedCeilingSaturate => fraction is >= 1 and <= 16,
        SignedQ15FloorSaturate => fraction == 15,
        SignedFloorSaturate => fraction is >= 1 and <= 15,
        _ => false
    };

    public static bool IsUnsignedSaturating(string? profile) => profile is UnsignedFloorSaturate or UnsignedCeilingSaturate;
    public static bool IsSaturating(string? profile) =>
        profile is SignedQ15FloorSaturate or SignedFloorSaturate || IsUnsignedSaturating(profile);
    public static bool IsCeiling(string? profile) => profile is SignedCeilingWrap or UnsignedCeilingWrap or UnsignedCeilingSaturate;
}
