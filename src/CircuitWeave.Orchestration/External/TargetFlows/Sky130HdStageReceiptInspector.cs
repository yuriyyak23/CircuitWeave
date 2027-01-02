// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration.External;

/// <summary>
/// Fixed Sky130HD physical step and artifact roles. These are a validation contract,
/// NOT native commands, executable approvals, timing signoff or proof of tool execution.
/// </summary>
public sealed record Sky130HdStageRequirement(
    string StageId, string ToolId, IReadOnlyList<string> Consumes, string Produces);

/// <summary>
/// Caller-supplied scoped raw stage receipt. Audit is a ToolBridge DTO, but its mere
/// presence does not establish that the ToolBridge produced or authenticated it.
/// </summary>
public sealed record Sky130HdStageReceipt(
    string StageId, ToolAuditRecord Audit,
    IReadOnlyDictionary<string, string> ConsumedDigests,
    IReadOnlyDictionary<string, string> ProducedDigests,
    string PreviousStageDigest, string StageDigest);

/// <summary>Untrusted ordered observations that must trace the whole role dependency DAG.</summary>
public sealed record Sky130HdStageChain(
    string SchemaVersion, string ProfilePlanDigest, string Ext12PlanDigest,
    IReadOnlyList<Sky130HdStageReceipt> Stages, string ChainDigest);

/// <summary>
/// Report-only physical receipt and a separate, permanently unqualified signoff.
/// An output stage hash is not an attestation or a native exit certificate.
/// </summary>
public sealed record Sky130HdStageChainResult(
    ExternalTargetImplementationObservation Receipt,
    Sky130HdSignoffDisposition Signoff,
    string? StageChainDigest)
{
    public bool IsIndependentPhysicalEvidence => false;
    public bool IsTapeoutReady => false;
}

/// <summary>
/// Additional CW-INT-16 S8/S9 integrity gate: correlate exact physical report bytes,
/// fixed stage order and roles, proposed tool pins, and caller-supplied native audit DTOs.
/// This deliberately does not execute EDA or grant any independent evidence authority.
/// </summary>
public static class Sky130HdStageReceiptInspector
{
    public const string Version = "cw.int16.sky130hd.stage-chain.v1";
    public const string AuditIndexVersion = "cw.int16.sky130hd.tool-audit-index.v1";

    private static Sky130HdStageRequirement Stage(
        string id, string tool, string output, params string[] inputs) =>
        new(id, tool, Array.AsReadOnly(inputs), output);

    private static readonly IReadOnlyList<Sky130HdStageRequirement> Stages =
        Array.AsReadOnly(new[]
        {
            Stage("synth", "yosys", "synth-netlist", "input-netlist", "liberty"),
            Stage("floorplan", "openroad", "floorplan-def",
                "synth-netlist", "tech-lef", "cells-lef", "constraints"),
            Stage("place", "openroad", "placed-def", "floorplan-def", "cells-lef"),
            Stage("cts", "openroad", "cts-def", "placed-def", "constraints"),
            Stage("route", "openroad", "routed-def", "cts-def", "tech-lef"),
            Stage("extract", "openroad", "extracted-spef", "routed-def", "rc-corner"),
            Stage("sta-setup", "opensta", "sta-setup",
                "routed-def", "extracted-spef", "liberty", "constraints"),
            Stage("sta-hold", "opensta", "sta-hold",
                "routed-def", "extracted-spef", "liberty", "constraints"),
            Stage("drc", "magic", "drc", "routed-def", "tech-lef", "drc-deck"),
            Stage("lvs", "netgen", "lvs",
                "routed-def", "synth-netlist", "cells-spice", "lvs-deck"),
            Stage("area", "openroad", "area", "routed-def"),
            Stage("power", "openroad", "power", "routed-def", "liberty")
        });

    public static IReadOnlyList<Sky130HdStageRequirement> RequiredStages => Stages;

    /// <summary>Stable unkeyed digest. Any caller can calculate it; not an attestation.</summary>
    public static string ComputeStageDigest(
        string profilePlanDigest, string ext12PlanDigest, Sky130HdStageReceipt stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        IEnumerable<string> fields = new[]
        {
            Version, "stage", profilePlanDigest, ext12PlanDigest,
            stage.StageId, stage.PreviousStageDigest, stage.Audit.DeterministicDigest
        };
        fields = fields.Concat(stage.ConsumedDigests.OrderBy(p => p.Key, StringComparer.Ordinal)
            .SelectMany(p => new[] { p.Key, p.Value }));
        fields = fields.Concat(stage.ProducedDigests.OrderBy(p => p.Key, StringComparer.Ordinal)
            .SelectMany(p => new[] { p.Key, p.Value }));
        return Fingerprint(fields);
    }

    /// <summary>Stable unkeyed chain digest, NOT a signature or proof.</summary>
    public static string ComputeChainDigest(Sky130HdStageChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        return Fingerprint(new[]
        {
            Version, "chain", chain.ProfilePlanDigest, chain.Ext12PlanDigest
        }.Concat(chain.Stages.Select(stage => stage.StageDigest)));
    }

    /// <summary>
    /// Deterministic text that the caller can capture as the tool-audit report role.
    /// This only checks self-consistency; it does not authenticate audit provenance.
    /// </summary>
    public static byte[] EncodeAuditIndex(IReadOnlyList<Sky130HdStageReceipt> stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        StringBuilder index = new StringBuilder(AuditIndexVersion).Append('\n');
        foreach (Sky130HdStageReceipt stage in stages)
            index.Append(stage.StageId).Append(':')
                .Append(stage.Audit.DeterministicDigest).Append('\n');
        return Encoding.UTF8.GetBytes(index.ToString());
    }

    public static Sky130HdStageChainResult Inspect(
        ExternalTargetFlowPlan ext12, Sky130HdProfilePlan profile,
        Sky130HdPhysicalReportBundle? report, Sky130HdStageChain? chain) =>
        Inspect(ext12, profile, report, chain, out _);

    /// <summary>Returns report metrics only after all stages and the raw audit index pass.</summary>
    public static Sky130HdStageChainResult Inspect(
        ExternalTargetFlowPlan ext12, Sky130HdProfilePlan profile,
        Sky130HdPhysicalReportBundle? report, Sky130HdStageChain? chain,
        out Sky130HdPhysicalMetrics? metrics) =>
        Inspect(ext12, profile, report, chain, out metrics, out _);

    /// <summary>Returns validated metrics and the invocation pins from the same audited stage snapshot.</summary>
    public static Sky130HdStageChainResult Inspect(
        ExternalTargetFlowPlan ext12, Sky130HdProfilePlan profile,
        Sky130HdPhysicalReportBundle? report, Sky130HdStageChain? chain,
        out Sky130HdPhysicalMetrics? metrics, out ImmutableArray<string> stageInvocations)
    {
        metrics = null;
        stageInvocations = [];
        ArgumentNullException.ThrowIfNull(ext12);
        ArgumentNullException.ThrowIfNull(profile);

        Sky130HdStageChainResult Refuse(
            ExternalTargetImplementationStatus status, string code)
        {
            ExternalTargetImplementationObservation receipt = new ExternalTargetImplementationObservation(
                null, null, null, null, null)
            {
                Status = status,
                DiagnosticCode = code,
                TargetPart = "sky130:sky130_fd_sc_hd",
                PlanDigest = profile.Digest
            };
            return new Sky130HdStageChainResult(receipt,
                new Sky130HdSignoffDisposition(
                    status == ExternalTargetImplementationStatus.NotRun
                        ? ExternalTargetImplementationStatus.NotRun
                        : ExternalTargetImplementationStatus.Blocked,
                    code, profile.Digest, null), null);
        }

        if (!ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(ext12) ||
            ext12.Part != "sky130:sky130_fd_sc_hd" ||
            !Sky130HdPhysicalPreflight.HasConsistentDigest(profile) ||
            profile.Ext12PlanDigest != ext12.PlanDigest ||
            profile.CollateralDigests["liberty"] != ext12.TechnologyLibraryDigest ||
            ext12.ProposedToolPins.Any(pin =>
                !profile.ProposedToolPins.Any(proposed => proposed == pin)))
            return Refuse(ExternalTargetImplementationStatus.Blocked,
                "CW-INT16-STAGE-SCOPE-MISMATCH");

        if (report is null)
            return Refuse(ExternalTargetImplementationStatus.NotRun,
                "CW-INT16-PHYSICAL-NOT-RUN");

        // Freeze bounded raw artifacts before independently computing report identity.
        if (report.Artifacts is null || report.Artifacts.Count != 13 ||
            report.Artifacts.Any(a => a is null || a.Bytes is null ||
                a.Bytes.Length is < 1 or > 33_554_432) ||
            report.Artifacts.Sum(a => (long)a.Bytes.Length) > 67_108_864)
            return Refuse(ExternalTargetImplementationStatus.Blocked,
                "CW-INT16-REPORT-STALE");
        Sky130HdPhysicalReportBundle frozen = report with
        {
            Artifacts = Array.AsReadOnly(report.Artifacts
                .Select(a => a with { Bytes = a.Bytes.ToArray() }).ToArray())
        };
        (ExternalTargetImplementationObservation Receipt, Sky130HdSignoffDisposition Signoff) existing =
            ExternalTargetReportImporter.InspectSky130Hd(profile, frozen, out Sky130HdPhysicalMetrics? parsedMetrics);
        if (existing.Receipt.Status != ExternalTargetImplementationStatus.ReportOnly)
            return new Sky130HdStageChainResult(existing.Receipt, existing.Signoff, null);

        if (chain is null || chain.SchemaVersion != Version ||
            chain.ProfilePlanDigest != profile.Digest ||
            chain.Ext12PlanDigest != ext12.PlanDigest ||
            chain.Stages is null || chain.Stages.Count != Stages.Count ||
            !ExternalTargetDescriptorAdapter.IsSha256(chain.ChainDigest))
            return Refuse(ExternalTargetImplementationStatus.Blocked,
                "CW-INT16-STAGE-CHAIN-MISSING");

        if (chain.Stages.Any(stage => stage is null || stage.Audit is null ||
            stage.StageId is null || stage.PreviousStageDigest is null ||
            stage.ConsumedDigests is null || stage.ProducedDigests is null ||
            !ExternalTargetDescriptorAdapter.IsSha256(stage.StageDigest) ||
            !ExternalTargetDescriptorAdapter.IsSha256(stage.PreviousStageDigest) ||
            stage.ConsumedDigests.Count > 8 || stage.ProducedDigests.Count != 1 ||
            stage.ConsumedDigests.Any(p => p.Key is null ||
                !ExternalTargetDescriptorAdapter.IsSha256(p.Value)) ||
            stage.ProducedDigests.Any(p => p.Key is null ||
                !ExternalTargetDescriptorAdapter.IsSha256(p.Value))))
            return Refuse(ExternalTargetImplementationStatus.Blocked,
                "CW-INT16-STAGE-RECEIPT-INVALID");

        // Snapshot every mutable input dictionary before comparing a stage's claimed
        // dependency closure. This catches mutation during caller-side report assembly.
        Sky130HdStageReceipt[] receipts;
        try
        {
            receipts = chain.Stages.Select(stage => stage with
            {
                ConsumedDigests = new ReadOnlyDictionary<string, string>(
                    new Dictionary<string, string>(stage.ConsumedDigests,
                        StringComparer.Ordinal)),
                ProducedDigests = new ReadOnlyDictionary<string, string>(
                    new Dictionary<string, string>(stage.ProducedDigests,
                        StringComparer.Ordinal))
            }).ToArray();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            return Refuse(ExternalTargetImplementationStatus.Blocked,
                "CW-INT16-STAGE-RECEIPT-INVALID");
        }

        Dictionary<string, string> known = new(StringComparer.Ordinal)
        {
            ["input-netlist"] = ext12.NetlistDigest!,
            ["constraints"] = ext12.ConstraintDigest!
        };
        foreach (KeyValuePair<string, string> file in profile.CollateralDigests)
            known.Add(file.Key, file.Value);

        Dictionary<string, Sky130HdRawArtifact> raw = frozen.Artifacts.ToDictionary(
            artifact => artifact.Role, StringComparer.Ordinal);
        Dictionary<string, ExternalTargetToolPin> toolPins = profile.ProposedToolPins.ToDictionary(
            pin => pin.Id, StringComparer.Ordinal);

        string previous = profile.Digest!;
        var invocations = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Stages.Count; i++)
        {
            Sky130HdStageRequirement expected = Stages[i];
            Sky130HdStageReceipt stage = receipts[i];
            ToolAuditRecord audit = stage.Audit;

            if (stage.StageId != expected.StageId ||
                stage.PreviousStageDigest != previous ||
                audit.ToolId != expected.ToolId ||
                !toolPins.TryGetValue(expected.ToolId, out ExternalTargetToolPin? pin) ||
                audit.ExecutableSha256 != pin.Sha256 ||
                !ExternalTargetDescriptorAdapter.IsSha256(audit.InputSha256) ||
                !invocations.Add(audit.InputSha256!) ||
                !ExternalTargetDescriptorAdapter.IsSha256(audit.StdoutSha256) ||
                !ExternalTargetDescriptorAdapter.IsSha256(audit.StderrSha256) ||
                audit.ExitCode != 0 ||
                audit.DiagnosticCode != ToolBridgeDiagnosticCodes.Success ||
                audit.OutputTruncated || audit.ElapsedMilliseconds < 0)
                return Refuse(ExternalTargetImplementationStatus.Blocked,
                    "CW-INT16-STAGE-TOOL-AUDIT");

            if (stage.ConsumedDigests.Count != expected.Consumes.Count ||
                expected.Consumes.Any(role =>
                    !stage.ConsumedDigests.TryGetValue(role, out string? claimed) ||
                    !known.TryGetValue(role, out string? actual) ||
                    claimed != actual) ||
                stage.ProducedDigests.Count != 1 ||
                !stage.ProducedDigests.TryGetValue(expected.Produces, out string? produced) ||
                !raw.TryGetValue(expected.Produces, out Sky130HdRawArtifact? artifact) ||
                produced != artifact.Sha256 ||
                !known.TryAdd(expected.Produces, produced))
                return Refuse(ExternalTargetImplementationStatus.Blocked,
                    "CW-INT16-STAGE-ARTIFACT-LINEAGE");

            string digest = ComputeStageDigest(profile.Digest!,
                ext12.PlanDigest!, stage);
            if (stage.StageDigest != digest)
                return Refuse(ExternalTargetImplementationStatus.Blocked,
                    "CW-INT16-STAGE-DIGEST");
            previous = digest;
        }

        Sky130HdStageChain frozenChain = chain with
        {
            Stages = Array.AsReadOnly(receipts)
        };
        if (chain.ChainDigest != ComputeChainDigest(frozenChain))
            return Refuse(ExternalTargetImplementationStatus.Blocked,
                "CW-INT16-STAGE-CHAIN-DIGEST");

        // Raw audit-index bytes are compared to the exact ToolBridge audit DTO
        // digests. Caller can fabricate both: still strictly ReportOnly.
        if (!raw["tool-audit"].Bytes.AsSpan()
                .SequenceEqual(EncodeAuditIndex(receipts)))
            return Refuse(ExternalTargetImplementationStatus.Blocked,
                "CW-INT16-STAGE-AUDIT-INDEX");

        metrics = parsedMetrics;
        stageInvocations = [.. receipts.Select(stage => stage.Audit.InputSha256)];
        return new Sky130HdStageChainResult(existing.Receipt, existing.Signoff,
            chain.ChainDigest);
    }

    private static string Fingerprint(IEnumerable<string> fields)
    {
        StringBuilder builder = new StringBuilder();
        foreach (string field in fields)
        {
            builder.Append(Encoding.UTF8.GetByteCount(field).ToString(
                CultureInfo.InvariantCulture)).Append(':').Append(field).Append(';');
        }
        return Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }
}
