using System.Globalization;
using System.Text;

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

/// <summary>Raw physical artifact bytes and their claimed SHA-256; no provenance authority.</summary>
public sealed record Sky130HdRawArtifact(string Role, byte[] Bytes, string Sha256);

/// <summary>
/// Caller-supplied physical report bundle, v1. Figures are cross-checked against
/// bounded raw text, but the reports themselves are unauthenticated observations.
/// </summary>
public sealed record Sky130HdPhysicalReportBundle(
    string ProfilePlanDigest, IReadOnlyList<Sky130HdRawArtifact> Artifacts,
    string InvocationDigest, decimal? ClaimedSetupWnsNs, decimal? ClaimedHoldWnsNs,
    int? ClaimedDrcErrors, int? ClaimedLvsMismatches);

/// <summary>Area, power and slack parsed from raw physical report bytes.</summary>
public sealed record Sky130HdPhysicalMetrics(decimal AreaUm2, decimal PowerMw,
    decimal SetupWnsNs, decimal HoldWnsNs);

/// <summary>Signoff is intentionally separate from the raw target receipt.</summary>
public sealed record Sky130HdSignoffDisposition(
    ExternalTargetImplementationStatus Status, string DiagnosticCode,
    string? ProfilePlanDigest, string? RoutedDefDigest)
{
    // Only an independently qualified PDK/corner/reports authority may ever sign off.
    public bool IsPhysicalSignoff => false;
    public bool IsTapeoutReady => false;
}

public static class ExternalTargetReportImporter
{
    private static readonly string[] PhysicalRoles =
    [
        "area", "cts-def", "drc", "extracted-spef", "floorplan-def",
        "lvs", "placed-def", "power", "routed-def", "sta-hold",
        "sta-setup", "synth-netlist", "tool-audit"
    ];
    private static readonly System.Text.UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>
    /// Structural/digest/metric cross-check of a scoped Sky130HD physical bundle.
    /// This method does not authenticate tools, PDK, source, reports or signoff.
    /// </summary>
    public static (ExternalTargetImplementationObservation Receipt,
        Sky130HdSignoffDisposition Signoff) InspectSky130Hd(
        Sky130HdProfilePlan plan, Sky130HdPhysicalReportBundle? report) =>
        InspectSky130Hd(plan, report, out _);

    /// <summary>Also returns metrics from the same validated raw report snapshot.</summary>
    public static (ExternalTargetImplementationObservation Receipt,
        Sky130HdSignoffDisposition Signoff) InspectSky130Hd(
        Sky130HdProfilePlan plan, Sky130HdPhysicalReportBundle? report,
        out Sky130HdPhysicalMetrics? metrics)
    {
        metrics = null;
        ArgumentNullException.ThrowIfNull(plan);
        (ExternalTargetImplementationObservation, Sky130HdSignoffDisposition) Deny(
            ExternalTargetImplementationStatus status, string code)
        {
            ExternalTargetImplementationObservation receipt = new ExternalTargetImplementationObservation(null, null, null, null, null)
            {
                Status = status,
                DiagnosticCode = code,
                TargetPart = "sky130:sky130_fd_sc_hd",
                PlanDigest = plan.Digest
            };
            return (receipt, new Sky130HdSignoffDisposition(status, code, plan.Digest, null));
        }

        if (!Sky130HdPhysicalPreflight.HasConsistentDigest(plan))
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-PLAN-MUTATED");
        if (report is null)
            return Deny(ExternalTargetImplementationStatus.NotRun, "CW-INT16-PHYSICAL-NOT-RUN");

        if (report.ProfilePlanDigest != plan.Digest ||
            !ExternalTargetDescriptorAdapter.IsSha256(report.InvocationDigest) ||
            report.Artifacts is null || report.Artifacts.Count != PhysicalRoles.Length ||
            report.Artifacts.Any(a => a is null || a.Role is null || a.Bytes is null ||
                a.Sha256 is null || a.Bytes.Length is < 1 or > 33_554_432) ||
            report.Artifacts.Sum(a => (long)a.Bytes.Length) > 67_108_864)
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-REPORT-STALE");

        Sky130HdRawArtifact[] artifacts = report.Artifacts
            .Select(a => a with { Bytes = a.Bytes.ToArray() })
            .OrderBy(a => a.Role, StringComparer.Ordinal).ToArray();
        if (!artifacts.Select(a => a.Role).SequenceEqual(PhysicalRoles,
                StringComparer.Ordinal) ||
            artifacts.Any(a => !ExternalTargetDescriptorAdapter.IsSha256(a.Sha256) ||
                ExternalTargetDescriptorAdapter.Sha256(a.Bytes) != a.Sha256))
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-REPORT-STALE");

        Dictionary<string, Sky130HdRawArtifact> byRole = artifacts
            .ToDictionary(a => a.Role, StringComparer.Ordinal);
        string Text(string role) => StrictUtf8.GetString(byRole[role].Bytes);
        try
        {
            if (!Text("extracted-spef").StartsWith("*SPEF ", StringComparison.Ordinal) ||
                !Text("routed-def").Contains("DESIGN ", StringComparison.Ordinal) ||
                !Text("placed-def").Contains("DESIGN ", StringComparison.Ordinal) ||
                !Text("cts-def").Contains("DESIGN ", StringComparison.Ordinal) ||
                !Text("floorplan-def").Contains("DESIGN ", StringComparison.Ordinal))
                return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-PARASITICS-OR-DB");

            if (!TryReadDecimal(Text("sta-setup"), "worst slack",
                    out decimal setup) ||
                !TryReadDecimal(Text("sta-hold"), "worst slack",
                    out decimal hold) ||
                !TryReadInt(Text("sta-setup"), "Unconstrained endpoints",
                    out int unSetup) ||
                !TryReadInt(Text("sta-hold"), "Unconstrained endpoints",
                    out int unHold) ||
                report.ClaimedSetupWnsNs != setup ||
                report.ClaimedHoldWnsNs != hold)
                return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-WNS-MISMATCH");

            if (unSetup != 0 || unHold != 0)
                return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-UNCONSTRAINED");
            if (setup < 0m || hold < 0m)
                return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-TIMING-FAIL");

            if (!TryReadInt(Text("drc"), "Total DRC errors", out int drc) ||
                !TryReadInt(Text("lvs"), "Total LVS mismatches", out int lvs) ||
                report.ClaimedDrcErrors != drc || report.ClaimedLvsMismatches != lvs ||
                drc != 0 || lvs != 0)
                return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-DRC-LVS");

            if (!TryReadDecimal(Text("area"), "Area um2", out decimal area) ||
                !TryReadDecimal(Text("power"), "Power mW", out decimal power) ||
                area <= 0m || power < 0m)
                return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-PPA-INCOMPLETE");
            metrics = new Sky130HdPhysicalMetrics(area, power, setup, hold);
        }
        catch (DecoderFallbackException)
        {
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT16-REPORT-DECODE");
        }

        // Even perfect self-consistent report bytes do not authenticate their producer.
        ExternalTargetImplementationObservation raw = new ExternalTargetImplementationObservation(
            byRole["sta-setup"].Sha256, byRole["area"].Sha256, null,
            byRole["routed-def"].Sha256, report.InvocationDigest)
        {
            Status = ExternalTargetImplementationStatus.ReportOnly,
            DiagnosticCode = "CW-INT16-REPORT-UNATTESTED",
            TargetPart = "sky130:sky130_fd_sc_hd",
            PlanDigest = plan.Digest
        };
        return (raw, new Sky130HdSignoffDisposition(
            ExternalTargetImplementationStatus.Blocked,
            "CW-INT16-INDEPENDENT-SIGNOFF-MISSING", plan.Digest,
            byRole["routed-def"].Sha256));
    }

    // A deliberately narrow machine-readable output grammar. Real tool adapters
    // must produce independently captured raw reports conforming to this grammar.
    // A synthetic fixture cannot make the output verified.
    private static bool TryReadField(string report, string name, out ReadOnlySpan<char> field)
    {
        field = default;
        // A malformed second occurrence cannot be ignored in favour of a valid one.
        foreach (var range in report.AsSpan().Split('\n'))
        {
            var line = report.AsSpan(range).Trim(" \t");
            int colon = line.IndexOf(':');
            if (colon < 0 || !line[..colon].TrimEnd(" \t").SequenceEqual(name)) continue;
            if (!field.IsEmpty) return false;
            field = line[(colon + 1)..].TrimStart(" \t");
            if (field.IsEmpty) return false;
        }
        return !field.IsEmpty;
    }

    private static bool TryReadDecimal(string report, string name, out decimal value)
    {
        value = 0m;
        if (!TryReadField(report, name, out var field)) return false;
        var magnitude = field[0] is '-' or '+' ? field[1..] : field;
        int point = magnitude.IndexOf('.');
        var whole = point < 0 ? magnitude : magnitude[..point];
        var fraction = point < 0 ? default : magnitude[(point + 1)..];
        if (whole.IsEmpty || whole.ContainsAnyExceptInRange('0', '9') ||
            point >= 0 && (fraction.IsEmpty || fraction.ContainsAnyExceptInRange('0', '9')))
            return false;

        // Decimal.TryParse may round a tiny timing violation to zero. Strip
        // redundant zeros first, then require the exact scale of the source.
        int scale = fraction.TrimEnd('0').Length;
        if (scale > 28) return false;
        if (point >= 0) field = field[..(field.Length - fraction.Length + scale)];
        return decimal.TryParse(field, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && value.Scale == scale;
    }

    private static bool TryReadInt(string report, string name, out int value)
    {
        value = 0;
        return TryReadField(report, name, out var field) && !field.ContainsAnyExceptInRange('0', '9') &&
            int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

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
