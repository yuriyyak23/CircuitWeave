namespace CircuitWeave.Bindings;

public static class HardwareBindingDiagnosticCodes
{
    public const string UnknownSchema = "HWB0001";
    public const string StaleSource = "HWB0002";
    public const string AmbiguousSymbol = "HWB0003";
    public const string SignatureMismatch = "HWB0004";
    public const string IntentConflict = "HWB0005";
    public const string BodyNotOwned = "HWB0006";
    public const string UnsupportedSemantics = "HWB0007";
    public const string MissingEvidence = "HWB0008";
    public const string UnresolvedTemporalContract = "HWB0009";
    public const string BlockedBinding = "HWB0010";
    public const string UnknownProvider = "HWB0011";
    public const string LicenseNotApproved = "HWB0012";
}
