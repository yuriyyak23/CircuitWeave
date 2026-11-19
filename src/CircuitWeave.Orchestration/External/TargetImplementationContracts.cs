// EXT12 / CW-INT-15: target-specific raw reports only.
// Independent verification remains the sole evidence authority.
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Orchestration.External;

/// <summary>Exact target, netlist, constraints and optional technology library identities.</summary>
/// <remarks>The original positional constructor is kept for existing callers.</remarks>
public sealed record ExternalTargetImplementationRequest(string TargetDescriptorDigest,
    string NetlistDigest, string ConstraintDigest, string? TechnologyLibraryDigest)
{
    /// <summary>Explicit in-memory snapshot for data-only target flow planning.</summary>
    public ExternalTargetFlowDescriptor? Descriptor { get; init; }
    /// <summary>Optional CW-INT-16 nominal Sky130HD physical collateral (never execution approval).</summary>
    public Sky130HdPhysicalProfile? Sky130HdProfile { get; init; }
}

public enum ExternalTargetImplementationStatus
{
    NotRun,
    Blocked,
    ReportOnly
}

/// <summary>Raw artifact identities. Never represents qualified PPA, ASIC sign-off or accepted RTL.</summary>
public sealed record ExternalTargetImplementationObservation(string? TimingReportDigest,
    string? AreaReportDigest, string? PlacedNetlistDigest, string? PhysicalDatabaseDigest,
    string? ToolInvocationDigest)
{
    public ExternalTargetImplementationStatus Status { get; init; } =
        ExternalTargetImplementationStatus.NotRun;
    public string? DiagnosticCode { get; init; }
    public string? TargetPart { get; init; }
    public string? PlanDigest { get; init; }
    /// <summary>Optional immutable preflight INPUT identities; never native output receipts.</summary>
    public Ice40PreflightSnapshot? Ice40Preflight { get; init; }
    /// <summary>Optional untrusted nextpnr/ASC raw output receipt; never physical signoff.</summary>
    public Ice40RawReportReceipt? Ice40RawReport { get; init; }
    /// <summary>EXT12/CW-INT-15 cannot grant verification or timing-closure authority.</summary>
    public bool IsQualifiedPpa => false;
}

/// <summary>Existing SPI; native execution needs a separately approved ToolBridge.</summary>
public interface IExternalTargetImplementationProvider
{
    Task<ExternalTargetImplementationObservation> ImplementAsync(
        ExternalTargetImplementationRequest request, CancellationToken cancellationToken);
}
