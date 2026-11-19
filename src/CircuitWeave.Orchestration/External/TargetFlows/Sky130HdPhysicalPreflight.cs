using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Orchestration.External;

/// <summary>
/// In-memory, byte-pinned Sky130HD collateral. No path is accepted from a PDK or a
/// manifest: materialization and native approval belong to the existing ToolBridge owner.
/// A declared license/revision/corner is metadata, not independent legal qualification.
/// </summary>
public sealed record Sky130HdPinnedCollateral(
    string Role, byte[] Bytes, string Sha256, string PdkRevision,
    string Corner, string LicenseSpdx);

/// <summary>
/// Optional EXT12 ASIC profile, version cw.int16.sky130hd.profile.v1.
/// The two accepted-RTL identities are claimed upstream receipt identifiers, not proof.
/// No artifact in this record grants Accepted RTL, tool approval or physical signoff.
/// </summary>
public sealed record Sky130HdPhysicalProfile(
    string PdkRevision, string LicenseSpdx, string LicenseTextSha256,
    string Corner, decimal VoltageVolts, decimal TemperatureC,
    string AcceptedRtlDigest, string AcceptedRtlReceiptDigest,
    IReadOnlyList<Sky130HdPinnedCollateral> Collateral,
    IReadOnlyList<ExternalTargetToolPin> ToolPins);

/// <summary>Deterministic data-only physical preflight result, never an execution token.</summary>
public sealed record Sky130HdProfilePlan(
    bool AcceptedAsData, string DiagnosticCode, string? Digest,
    string? Ext12PlanDigest, IReadOnlyDictionary<string, string> CollateralDigests,
    IReadOnlyList<ExternalTargetToolPin> ProposedToolPins)
{
    public string? PdkRevision { get; init; }
    public string? Corner { get; init; }
    public string? AcceptedRtlDigest { get; init; }
    public string? AcceptedRtlReceiptDigest { get; init; }
    public string? LicenseSpdx { get; init; }
    public string? LicenseTextSha256 { get; init; }
    public decimal VoltageVolts { get; init; }
    public decimal TemperatureC { get; init; }
    public bool NativeExecutionApproved => false;
    public bool IsPhysicalSignoff => false;
}

/// <summary>
/// A deliberately bounded nominal TT/25C/1.8V Sky130HD profile layered on the
/// existing EXT12 ASIC netlist/SDC/Liberty descriptor. Neither gate is a native parser.
/// Other corners and actual signoff require a separate qualified implementation.
/// </summary>
public static class Sky130HdPhysicalPreflight
{
    public const string Version = "cw.int16.sky130hd.profile.v1";
    public const string NominalCorner = "tt_025C_1v80";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string[] Roles =
    [
        "cells-lef", "cells-spice", "drc-deck", "liberty",
        "lvs-deck", "pdk-license", "rc-corner", "tech-lef"
    ];
    private static readonly string[] NativeTools =
        ["magic", "netgen", "openroad", "opensta", "yosys"];

    public static Sky130HdProfilePlan Plan(ExternalTargetImplementationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        static Sky130HdProfilePlan Deny(string code) => new(false, code, null, null,
            new ReadOnlyDictionary<string, string>(new Dictionary<string, string>()),
            Array.Empty<ExternalTargetToolPin>());

        ExternalTargetFlowPlan basePlan = ExternalTargetDescriptorAdapter.Plan(request);
        if (!basePlan.DescriptorAccepted ||
            request.Descriptor?.Kind != ExternalTargetFlowKind.Sky130HdStaReadOnly)
            return Deny("CW-INT16-EXT12-ASIC-REQUIRED");

        Sky130HdPhysicalProfile? profile = request.Sky130HdProfile;
        if (profile is null || profile.Collateral is null || profile.ToolPins is null)
            return Deny("CW-INT16-PROFILE-MISSING");

        if (!Regex.IsMatch(profile.PdkRevision ?? "",
                @"\A[0-9a-f]{40}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.LicenseSpdx ?? "",
                @"\A[A-Za-z][A-Za-z0-9.+-]{0,63}\z", RegexOptions.CultureInvariant) ||
            !ExternalTargetDescriptorAdapter.IsSha256(profile.LicenseTextSha256) ||
            !ExternalTargetDescriptorAdapter.IsSha256(profile.AcceptedRtlDigest) ||
            !ExternalTargetDescriptorAdapter.IsSha256(profile.AcceptedRtlReceiptDigest) ||
            profile.Corner != NominalCorner ||
            profile.VoltageVolts != 1.80m || profile.TemperatureC != 25m)
            return Deny("CW-INT16-PDK-IDENTITY");

        if (profile.Collateral.Count != Roles.Length ||
            profile.Collateral.Any(file => file is null || file.Bytes is null ||
                file.Role is null || file.PdkRevision is null ||
                file.Corner is null || file.LicenseSpdx is null ||
                file.Bytes.Length is < 1 or > 8_388_608) ||
            profile.Collateral.Sum(file => (long)file.Bytes.Length) > 33_554_432)
            return Deny("CW-INT16-COLLATERAL");

        Sky130HdPinnedCollateral[] files = profile.Collateral
            .Select(file => file with { Bytes = file.Bytes.ToArray() })
            .OrderBy(file => file.Role, StringComparer.Ordinal).ToArray();
        if (!files.Select(file => file.Role)
                .SequenceEqual(Roles, StringComparer.Ordinal) ||
            files.Any(file => file.PdkRevision != profile.PdkRevision ||
                file.Corner != profile.Corner ||
                file.LicenseSpdx != profile.LicenseSpdx ||
                !ExternalTargetDescriptorAdapter.IsSha256(file.Sha256) ||
                file.Sha256 != ExternalTargetDescriptorAdapter.Sha256(file.Bytes)))
            return Deny("CW-INT16-COLLATERAL-PIN");

        Dictionary<string, string> pins = files.ToDictionary(file => file.Role,
            file => file.Sha256, StringComparer.Ordinal);
        if (pins["liberty"] != basePlan.TechnologyLibraryDigest ||
            pins["pdk-license"] != profile.LicenseTextSha256)
            return Deny("CW-INT16-PDK-IDENTITY");

        if (profile.ToolPins.Count != NativeTools.Length ||
            profile.ToolPins.Any(pin => pin is null || pin.Id is null ||
                pin.Version is null || pin.ExecutablePath is null ||
                !ExternalTargetDescriptorAdapter.IsSha256(pin.Sha256) ||
                !Regex.IsMatch(pin.Version, @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z",
                    RegexOptions.CultureInvariant) ||
                !ExternalTargetDescriptorAdapter.IsPinnedAbsolutePath(pin.ExecutablePath)))
            return Deny("CW-INT16-TOOL-PIN");

        ExternalTargetToolPin[] toolPins = profile.ToolPins
            .OrderBy(pin => pin.Id, StringComparer.Ordinal).ToArray();
        if (!toolPins.Select(pin => pin.Id)
                .SequenceEqual(NativeTools, StringComparer.Ordinal) ||
            basePlan.ProposedToolPins.Any(pin =>
                !toolPins.Any(candidate => candidate == pin)))
            return Deny("CW-INT16-TOOL-PIN");

        try
        {
            // Lexical, deliberately negative-only cell-family screen. Never assume that
            // LEF/Liberty/Spice are semantically consistent from these text matches.
            byte[] netlistSnapshot = request.Descriptor.Inputs["netlist"].ToArray();
            if (ExternalTargetDescriptorAdapter.Sha256(netlistSnapshot) != basePlan.NetlistDigest)
                return Deny("CW-INT16-INPUT-MUTATED");
            string netlist = StrictUtf8.GetString(netlistSnapshot);
            string liberty = StrictUtf8.GetString(files.Single(f => f.Role == "liberty").Bytes);
            string lef = StrictUtf8.GetString(files.Single(f => f.Role == "cells-lef").Bytes);
            HashSet<string> used = Matches(netlist,
                @"\b(sky130_fd_sc_hd__[A-Za-z0-9_]+)\s+[A-Za-z_][A-Za-z0-9_]*\s*\(");
            HashSet<string> libCells = Matches(liberty,
                @"\bcell\s*\(\s*""?(sky130_fd_sc_hd__[A-Za-z0-9_]+)""?\s*\)");
            HashSet<string> lefCells = Matches(lef,
                @"(?m)^[ \t]*MACRO[ \t]+(sky130_fd_sc_hd__[A-Za-z0-9_]+)\s*$");
            if (used.Count == 0 || !used.IsSubsetOf(libCells) || !used.IsSubsetOf(lefCells))
                return Deny("CW-INT16-CELL-SET");
        }
        catch (DecoderFallbackException)
        {
            return Deny("CW-INT16-CELL-SET");
        }

        Sky130HdProfilePlan plan = new(true, "CW-INT16-DATA-ONLY", null,
            basePlan.PlanDigest,
            new ReadOnlyDictionary<string, string>(pins),
            Array.AsReadOnly(toolPins))
        {
            PdkRevision = profile.PdkRevision,
            Corner = profile.Corner,
            AcceptedRtlDigest = profile.AcceptedRtlDigest,
            AcceptedRtlReceiptDigest = profile.AcceptedRtlReceiptDigest,
            LicenseSpdx = profile.LicenseSpdx,
            LicenseTextSha256 = profile.LicenseTextSha256,
            VoltageVolts = profile.VoltageVolts,
            TemperatureC = profile.TemperatureC
        };
        return plan with { Digest = ComputeDigest(plan) };
    }

    /// <summary>
    /// Detect mutation of public data-only plan metadata before accepting a raw report.
    /// A caller can still forge a complete plan; this is not a trust/signature gate.
    /// </summary>
    public static bool HasConsistentDigest(Sky130HdProfilePlan? plan)
    {
        if (plan is null || !plan.AcceptedAsData ||
            !ExternalTargetDescriptorAdapter.IsSha256(plan.Digest) ||
            !ExternalTargetDescriptorAdapter.IsSha256(plan.Ext12PlanDigest) ||
            !ExternalTargetDescriptorAdapter.IsSha256(plan.AcceptedRtlDigest) ||
            !ExternalTargetDescriptorAdapter.IsSha256(plan.AcceptedRtlReceiptDigest) ||
            !ExternalTargetDescriptorAdapter.IsSha256(plan.LicenseTextSha256) ||
            !Regex.IsMatch(plan.PdkRevision ?? "", @"\A[0-9a-f]{40}\z") ||
            !Regex.IsMatch(plan.LicenseSpdx ?? "",
                @"\A[A-Za-z][A-Za-z0-9.+-]{0,63}\z") ||
            plan.Corner != NominalCorner ||
            plan.VoltageVolts != 1.80m || plan.TemperatureC != 25m ||
            plan.CollateralDigests is null || plan.CollateralDigests.Count != Roles.Length ||
            plan.CollateralDigests.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Key).SequenceEqual(Roles, StringComparer.Ordinal) == false ||
            plan.CollateralDigests.Any(p =>
                !ExternalTargetDescriptorAdapter.IsSha256(p.Value)) ||
            plan.CollateralDigests["pdk-license"] != plan.LicenseTextSha256 ||
            plan.ProposedToolPins is null || plan.ProposedToolPins.Count != NativeTools.Length ||
            plan.ProposedToolPins.Any(pin => pin is null || pin.Id is null ||
                pin.Version is null || pin.ExecutablePath is null ||
                !ExternalTargetDescriptorAdapter.IsSha256(pin.Sha256) ||
                !Regex.IsMatch(pin.Version,
                    @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z") ||
                !ExternalTargetDescriptorAdapter.IsPinnedAbsolutePath(pin.ExecutablePath)) ||
            !plan.ProposedToolPins.Select(pin => pin.Id)
                .OrderBy(id => id, StringComparer.Ordinal)
                .SequenceEqual(NativeTools, StringComparer.Ordinal))
            return false;

        return string.Equals(plan.Digest, ComputeDigest(plan), StringComparison.Ordinal);
    }

    private static HashSet<string> Matches(string data, string pattern) =>
        Regex.Matches(data, pattern, RegexOptions.CultureInvariant)
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

    private static string ComputeDigest(Sky130HdProfilePlan plan)
    {
        IEnumerable<string> fields =
        [
            Version, plan.Ext12PlanDigest!, plan.PdkRevision!, plan.Corner!,
            plan.VoltageVolts.ToString(CultureInfo.InvariantCulture),
            plan.TemperatureC.ToString(CultureInfo.InvariantCulture),
            plan.LicenseSpdx!, plan.LicenseTextSha256!,
            plan.AcceptedRtlDigest!, plan.AcceptedRtlReceiptDigest!
        ];
        fields = fields.Concat(plan.CollateralDigests
            .OrderBy(x => x.Key, StringComparer.Ordinal)
            .SelectMany(x => new[] { x.Key, x.Value }));
        fields = fields.Concat(plan.ProposedToolPins
            .OrderBy(x => x.Id, StringComparer.Ordinal)
            .SelectMany(x => new[] { x.Id, x.Version, x.ExecutablePath, x.Sha256 }));
        StringBuilder buffer = new();
        foreach (string field in fields)
        {
            buffer.Append(Encoding.UTF8.GetByteCount(field).ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(field).Append(';');
        }
        return Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(buffer.ToString()))).ToLowerInvariant();
    }
}
