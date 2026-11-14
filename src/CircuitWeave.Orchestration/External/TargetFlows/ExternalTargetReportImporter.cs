namespace CircuitWeave.Orchestration.External;

/// <summary>
/// External report annotation plus immutable bytes. All fields are UNTRUSTED:
/// matching a SHA-256 does not establish that a tool produced the report.
/// </summary>
public sealed record ExternalTargetTimingReading(string PlanDigest, string ReportDigest,
    byte[] ReportBytes, decimal? WorstSlackNs, bool Complete, int UnconstrainedPathCount,
    string ToolInvocationDigest);

/// <summary>
/// Read-only digest/timing gates. Not a STA parser, process attestation or sign-off authority.
/// </summary>
public static class ExternalTargetReportImporter
{
    public static ExternalTargetImplementationObservation Inspect(
        ExternalTargetFlowPlan plan, ExternalTargetTimingReading? reading)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ExternalTargetImplementationObservation Refuse(string code, string? rawDigest = null) =>
            new(rawDigest, null, null, null, null)
            {
                Status = ExternalTargetImplementationStatus.Blocked,
                DiagnosticCode = code,
                TargetPart = plan.Part,
                PlanDigest = plan.PlanDigest
            };

        if (!ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(plan))
            return Refuse("CW-EXT12-PLAN-INVALID");
        if (reading is null)
            return new ExternalTargetImplementationObservation(null, null, null, null, null)
            {
                Status = ExternalTargetImplementationStatus.NotRun,
                DiagnosticCode = "CW-EXT12-TIMING-NOT-RUN",
                TargetPart = plan.Part,
                PlanDigest = plan.PlanDigest
            };

        if (reading.ReportBytes is null ||
            reading.ReportBytes.Length is < 1 or > 1_048_576 ||
            !ExternalTargetDescriptorAdapter.IsSha256(reading.ReportDigest) ||
            !ExternalTargetDescriptorAdapter.IsSha256(reading.ToolInvocationDigest) ||
            reading.PlanDigest != plan.PlanDigest ||
            ExternalTargetDescriptorAdapter.Sha256(reading.ReportBytes) != reading.ReportDigest)
            return Refuse("CW-EXT12-STALE-REPORT");

        if (!reading.Complete || reading.WorstSlackNs is null ||
            reading.UnconstrainedPathCount != 0)
            return Refuse("CW-EXT12-TIMING-INCOMPLETE", reading.ReportDigest);
        if (reading.WorstSlackNs < 0)
            return Refuse("CW-EXT12-TIMING-FAIL", reading.ReportDigest);

        // A caller-provided positive summary is NOT a verified native STA observation.
        // It stays report-only and is never eligible to promote RTL or certify PPA.
        return new ExternalTargetImplementationObservation(reading.ReportDigest,
            null, null, null, reading.ToolInvocationDigest)
        {
            Status = ExternalTargetImplementationStatus.ReportOnly,
            DiagnosticCode = "CW-EXT12-REPORT-UNATTESTED",
            TargetPart = plan.Part,
            PlanDigest = plan.PlanDigest
        };
    }
}
