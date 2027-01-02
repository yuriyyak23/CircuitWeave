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
    public const string SignedCeilingSaturate = "signed16-ceiling-saturate";
    public const string UnsignedFloorSaturate = "unsigned16-floor-saturate";
    public const string UnsignedCeilingSaturate = "unsigned16-ceiling-saturate";

    public static bool IsSupported(string? profile, int fraction) => profile switch
    {
        SignedFloorWrap or SignedTowardZeroWrap or SignedNearestTiesPositiveWrap or
            SignedNearestTiesEvenWrap or SignedCeilingWrap => fraction is >= 1 and <= 15,
        UnsignedFloorWrap or UnsignedNearestHalfUpWrap or UnsignedNearestTiesEvenWrap or
            UnsignedFloorSaturate or UnsignedCeilingWrap or UnsignedCeilingSaturate => fraction is >= 1 and <= 16,
        SignedQ15FloorSaturate => fraction == 15,
        SignedFloorSaturate or SignedCeilingSaturate => fraction is >= 1 and <= 15,
        _ => false
    };

    /// <summary>Exact typed BIR operation count for an admitted profile.</summary>
    public static int TypedOperationCount(string? profile) => profile switch
    {
        SignedFloorWrap or UnsignedFloorWrap => 5,
        SignedCeilingWrap or UnsignedCeilingWrap or UnsignedNearestHalfUpWrap or SignedNearestTiesPositiveWrap => 6,
        SignedQ15FloorSaturate or UnsignedFloorSaturate => 7,
        SignedTowardZeroWrap or UnsignedCeilingSaturate => 8,
        SignedFloorSaturate or SignedNearestTiesEvenWrap or UnsignedNearestTiesEvenWrap => 9,
        SignedCeilingSaturate => 10,
        _ => 0
    };

    public static bool IsUnsignedSaturating(string? profile) => profile is UnsignedFloorSaturate or UnsignedCeilingSaturate;
    public static bool IsSaturating(string? profile) =>
        profile == SignedQ15FloorSaturate || IsSignedClamping(profile) || IsUnsignedSaturating(profile);
    public static bool IsSignedClamping(string? profile) => profile is SignedFloorSaturate or SignedCeilingSaturate;
    public static bool IsCeiling(string? profile) => profile is
        SignedCeilingWrap or SignedCeilingSaturate or UnsignedCeilingWrap or UnsignedCeilingSaturate;
}
