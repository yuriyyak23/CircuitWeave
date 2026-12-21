// SPDX-License-Identifier: GPL-3.0-only
// CW-INT-15 S8: bounded import of RAW iCE40 outputs only. This class never
// launches Yosys/nextpnr, validates tool provenance, or grants physical signoff.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Orchestration.External;

/// <summary>Untrusted bytes claimed to be produced by a native flow.</summary>
public sealed record Ice40RawArtifact(string Role, byte[] Bytes, string Sha256);

/// <summary>
/// Fixed three-role bundle. Every asserted digest is self-reported; this is
/// neither a ToolBridge attestation nor evidence that any tool actually ran.
/// </summary>
public sealed record Ice40RawReportBundle(
    string PlanDigest, string FileListDigest, string AcceptedRtlSetDigest,
    string ToolInvocationDigest, IReadOnlyList<Ice40RawArtifact> Artifacts);

/// <summary>
/// Reproducible digest of claimed target output bytes, separate from accepted RTL.
/// Not a hardware, timing-closure, pinout, or physical signoff receipt.
/// </summary>
public sealed record Ice40RawReportReceipt(
    string ReceiptDigest, IReadOnlyList<Ice40FileIdentity> Artifacts,
    decimal AchievedFmaxMhz, decimal RequiredFmaxMhz)
{
    public string TrustState => "ReportOnly";
    public bool IsIndependentlyQualified => false;
}

/// <summary>
/// Validates the documented nextpnr --report JSON fmax/utilization grammar and
/// the frozen CW-INT-15 input plan. No source, tool, pinout, routing or independent
/// path coverage authority is acquired by this import.
/// </summary>
public static class Ice40RawReportImporter
{
    public const string ContractVersion = "cw.int15.raw-output.v1";
    private static readonly string[] Roles =
        ["nextpnr-report", "placed-asc", "synth-netlist"];
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static ExternalTargetImplementationObservation Inspect(
        ExternalTargetImplementationRequest request,
        CircuitWeave.Orchestration.HardwareCompilationResult? compilation,
        Ice40RawReportBundle? report,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        // Recheck the current input snapshot instead of taking a mutable and
        // caller-fabricated plan/filelist digest at face value. The Coordinator
        // itself, not this importer, owns functional RTL acceptance.
        (ExternalTargetFlowPlan? plan, Ice40PreflightSnapshot? snapshot, string? diagnostic) = Ice40Hx8kPreflight.Inspect(request, compilation);
        ExternalTargetImplementationObservation Deny(
            ExternalTargetImplementationStatus status, string code) =>
            new(null, null, null, null, null)
            {
                Status = status, DiagnosticCode = code, TargetPart = plan.Part,
                PlanDigest = plan.PlanDigest
            };

        if (snapshot is null || !ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(plan))
            return Deny(ExternalTargetImplementationStatus.Blocked, diagnostic);
        if (report is null)
            return Deny(ExternalTargetImplementationStatus.NotRun, "CW-INT15-OUTPUT-NOT-RUN");

        // Cap the enumerable and all raw bytes before constructing dictionaries
        // or parsing untrusted JSON/ASC. Duplicate roles and case aliases are
        // rejected, never silently overwritten.
        if (report.PlanDigest != plan.PlanDigest ||
            report.FileListDigest != snapshot.FileListDigest ||
            report.AcceptedRtlSetDigest != snapshot.AcceptedRtlSetDigest ||
            !ExternalTargetDescriptorAdapter.IsSha256(report.ToolInvocationDigest) ||
            report.Artifacts is null || report.Artifacts.Count != Roles.Length ||
            report.Artifacts.Any(a => a is null || a.Role is null ||
                a.Bytes is null || a.Sha256 is null ||
                a.Bytes.Length is < 1 or > 8_388_608) ||
            report.Artifacts.Sum(a => (long)a.Bytes.Length) > 12_582_912)
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-REPORT-STALE");

        cancellationToken.ThrowIfCancellationRequested();
        Ice40RawArtifact[] frozen = report.Artifacts
            .Select(a => a with { Bytes = a.Bytes.ToArray() })
            .OrderBy(a => a.Role, StringComparer.Ordinal)
            .ToArray();
        if (!frozen.Select(a => a.Role).SequenceEqual(Roles, StringComparer.Ordinal) ||
            frozen.Any(a => !ExternalTargetDescriptorAdapter.IsSha256(a.Sha256) ||
                !string.Equals(ExternalTargetDescriptorAdapter.Sha256(a.Bytes),
                    a.Sha256, StringComparison.Ordinal)))
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-REPORT-STALE");

        Dictionary<string, Ice40RawArtifact> byRole =
            frozen.ToDictionary(a => a.Role, StringComparer.Ordinal);

        // The synthesized netlist must match the ALREADY PINNED expected bytes.
        // Equality is a reproducibility/identity test, not RTL equivalence.
        if (byRole["synth-netlist"].Sha256 != plan.NetlistDigest)
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-NETLIST-MISMATCH");

        string asc;
        try { asc = StrictUtf8.GetString(byRole["placed-asc"].Bytes); }
        catch (DecoderFallbackException)
        {
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-ASC-INCOMPLETE");
        }

        // Minimal negative screen only. An .asc header cannot certify routing,
        // package, chipdb, placement, pad validity or a programming bitstream.
        if (!asc.StartsWith(".device 8k\n", StringComparison.Ordinal) ||
            asc.Contains('\r') || asc.Contains('\0') || !asc.EndsWith('\n'))
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-ASC-INCOMPLETE");

        cancellationToken.ThrowIfCancellationRequested();
        if (!TryReadNextpnr(byRole["nextpnr-report"].Bytes, plan.ClockPort!,
            out decimal achieved, out decimal required))
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-TIMING-INCOMPLETE");

        decimal expected = 1000m / plan.ClockPeriodNs!.Value;
        if (required != expected)
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-TIMING-CONSTRAINT");
        if (achieved < required)
            return Deny(ExternalTargetImplementationStatus.Blocked, "CW-INT15-TIMING-FAIL");

        cancellationToken.ThrowIfCancellationRequested();
        Ice40FileIdentity[] identities = frozen.Select(a =>
            new Ice40FileIdentity(a.Role,
                a.Role switch
                {
                    "nextpnr-report" => "out/nextpnr.json",
                    "placed-asc" => "out/placed.asc",
                    _ => "out/synth.json"
                }, a.Bytes.Length, a.Sha256)).ToArray();

        string digest = HashFields(new[]
        {
            ContractVersion, plan.PlanDigest!, snapshot.FileListDigest,
            snapshot.AcceptedRtlSetDigest, report.ToolInvocationDigest,
            achieved.ToString(CultureInfo.InvariantCulture),
            required.ToString(CultureInfo.InvariantCulture)
        }.Concat(identities.SelectMany(a => new[]
        {
            a.Role, a.RelativePath, a.SizeBytes.ToString(CultureInfo.InvariantCulture),
            a.Sha256
        })));
        Ice40RawReportReceipt receipt = new Ice40RawReportReceipt(digest,
            Array.AsReadOnly(identities), achieved, required);

        // Fmax describes only nextpnr's reported clock domain; no independent
        // STA endpoint coverage, package pinout, source equivalence, tool
        // authenticity, or OS isolation has been attested.
        return new ExternalTargetImplementationObservation(
            byRole["nextpnr-report"].Sha256,
            byRole["nextpnr-report"].Sha256,
            null,
            byRole["placed-asc"].Sha256,
            report.ToolInvocationDigest)
        {
            Status = ExternalTargetImplementationStatus.ReportOnly,
            DiagnosticCode = "CW-INT15-REPORT-UNATTESTED",
            TargetPart = plan.Part,
            PlanDigest = plan.PlanDigest,
            Ice40Preflight = snapshot,
            Ice40RawReport = receipt
        };
    }

    private static bool TryReadNextpnr(byte[] raw, string clock,
        out decimal achieved, out decimal required)
    {
        achieved = 0m;
        required = 0m;
        if (raw.Length is < 2 or > 1_048_576) return false;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(raw, new JsonDocumentOptions
            {
                MaxDepth = 32, CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false
            });
            JsonElement root = doc.RootElement;
            if (!NoDuplicateProperties(root) ||
                !TryObject(root, "fmax", out JsonElement fmax) ||
                fmax.EnumerateObject().Count() != 1 ||
                !TryObject(fmax, clock, out JsonElement domain) ||
                !TryNumber(domain, "achieved", out achieved) ||
                !TryNumber(domain, "constraint", out required) ||
                achieved is <= 0m or > 1000m || required is <= 0m or > 1000m ||
                !TryObject(root, "utilization", out JsonElement utilization))
                return false;

            int count = 0;
            bool hasUsed = false;
            foreach (JsonProperty bel in utilization.EnumerateObject())
            {
                if (++count > 128 ||
                    bel.Name.Length is < 1 or > 128 ||
                    !bel.Name.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_') ||
                    !TryNonnegativeInt(bel.Value, "used", out int used) ||
                    !TryNonnegativeInt(bel.Value, "available", out int available) ||
                    available is < 1 or > 1_000_000 || used > available)
                    return false;
                hasUsed |= used > 0;
            }
            return count > 0 && hasUsed;
        }
        catch (JsonException) { return false; }
    }

    private static bool TryObject(JsonElement parent, string property, out JsonElement result)
    {
        result = default;
        return parent.ValueKind == JsonValueKind.Object &&
            parent.TryGetProperty(property, out result) &&
            result.ValueKind == JsonValueKind.Object;
    }

    private static bool TryNumber(JsonElement parent, string property, out decimal result)
    {
        result = 0;
        return parent.ValueKind == JsonValueKind.Object &&
            parent.TryGetProperty(property, out JsonElement value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out result);
    }

    private static bool TryNonnegativeInt(JsonElement parent, string property, out int result)
    {
        result = 0;
        return parent.ValueKind == JsonValueKind.Object &&
            parent.TryGetProperty(property, out JsonElement value) &&
            value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out result) && result >= 0;
    }

    // Do not let duplicate JSON keys replace an unfavorable clock/metric with
    // a favorable one. Walk the entire bounded document, including arrays.
    private static bool NoDuplicateProperties(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in node.EnumerateObject())
                if (!names.Add(property.Name) || !NoDuplicateProperties(property.Value))
                    return false;
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in node.EnumerateArray())
                if (!NoDuplicateProperties(item)) return false;
        }
        return true;
    }

    private static string HashFields(IEnumerable<string> fields)
    {
        StringBuilder builder = new();
        foreach (string field in fields)
            builder.Append(Encoding.UTF8.GetByteCount(field)
                .ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(field).Append(';');
        return Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }
}
