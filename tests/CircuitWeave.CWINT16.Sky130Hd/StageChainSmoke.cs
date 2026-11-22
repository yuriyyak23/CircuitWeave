using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Orchestration.External;
using CircuitWeave.ToolBridge;

internal static class StageChainSmoke
{
    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static string FakeSha(char digit) => new(digit, 64);
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    public static int Run(ExternalTargetFlowPlan ext12, Sky130HdProfilePlan profile,
        Sky130HdPhysicalReportBundle rawInput)
    {
        int checks = 0;
        void Check(bool condition, string description)
        {
            checks++;
            if (!condition)
                throw new InvalidOperationException("CW-INT16 stage chain FAIL: " + description);
            Console.WriteLine("PASS untrusted stage-chain gate: " + description);
        }

        Dictionary<string, string> known = new(StringComparer.Ordinal)
        {
            ["input-netlist"] = ext12.NetlistDigest!,
            ["constraints"] = ext12.ConstraintDigest!
        };
        foreach ((string role, string digest) in profile.CollateralDigests)
            known.Add(role, digest);

        List<Sky130HdStageReceipt> receipts = new();
        string previous = profile.Digest!;
        foreach (Sky130HdStageRequirement spec in Sky130HdStageReceiptInspector.RequiredStages)
        {
            ExternalTargetToolPin tool = profile.ProposedToolPins.Single(p => p.Id == spec.ToolId);
            var audit = new ToolAuditRecord(spec.ToolId, tool.Sha256, FakeSha('c'),
                FakeSha('d'), FakeSha('e'), 0,
                ToolBridgeDiagnosticCodes.Success, false, 1);
            var consumed = spec.Consumes.ToDictionary(role => role, role => known[role],
                StringComparer.Ordinal);
            var producedArtifact = rawInput.Artifacts.Single(a => a.Role == spec.Produces);
            var produced = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [spec.Produces] = producedArtifact.Sha256
            };
            Sky130HdStageReceipt receipt = new(spec.StageId, audit, consumed,
                produced, previous, FakeSha('0'));
            receipt = receipt with
            {
                StageDigest = Sky130HdStageReceiptInspector.ComputeStageDigest(
                    profile.Digest!, ext12.PlanDigest!, receipt)
            };
            receipts.Add(receipt);
            previous = receipt.StageDigest;
            known.Add(spec.Produces, producedArtifact.Sha256);
        }

        Sky130HdStageChain chain = new(
            Sky130HdStageReceiptInspector.Version, profile.Digest!, ext12.PlanDigest!,
            receipts, FakeSha('0'));
        chain = chain with
        {
            ChainDigest = Sky130HdStageReceiptInspector.ComputeChainDigest(chain)
        };

        byte[] auditIndex = Sky130HdStageReceiptInspector.EncodeAuditIndex(receipts);
        Sky130HdPhysicalReportBundle raw = rawInput with
        {
            Artifacts = rawInput.Artifacts.Select(artifact => artifact.Role == "tool-audit"
                ? artifact with { Bytes = auditIndex, Sha256 = Sha(auditIndex) }
                : artifact).ToArray()
        };
        Check(Sky130HdStageReceiptInspector.RequiredStages.Count == 12,
            "fixed 12 physical role stages");
        Check(chain.Stages.Select(s => s.StageId)
                .SequenceEqual(Sky130HdStageReceiptInspector.RequiredStages.Select(r => r.StageId)),
            "stage receipt order matches immutable role plan");

        var positive = Sky130HdStageReceiptInspector.Inspect(ext12, profile, raw, chain);
        Check(positive.Receipt.Status == ExternalTargetImplementationStatus.ReportOnly &&
            positive.Receipt.DiagnosticCode == "CW-INT16-REPORT-UNATTESTED" &&
            positive.StageChainDigest == chain.ChainDigest &&
            positive.Signoff.Status == ExternalTargetImplementationStatus.Blocked &&
            !positive.IsIndependentPhysicalEvidence && !positive.IsTapeoutReady,
            "synthetic consistent ToolBridge DTOs are report-only, signoff remains blocked");

        void Deny(Sky130HdPhysicalReportBundle changed, Sky130HdStageChain? changedChain,
            string expected, string description,
            ExternalTargetFlowPlan? changedExt12 = null,
            Sky130HdProfilePlan? changedProfile = null)
        {
            var observed = Sky130HdStageReceiptInspector.Inspect(
                changedExt12 ?? ext12, changedProfile ?? profile, changed, changedChain);
            Check(observed.Receipt.Status == ExternalTargetImplementationStatus.Blocked &&
                observed.Receipt.DiagnosticCode == expected &&
                observed.StageChainDigest is null && !observed.IsTapeoutReady,
                description);
        }

        var missing = Sky130HdStageReceiptInspector.Inspect(ext12, profile, raw, null);
        Check(missing.Receipt.Status == ExternalTargetImplementationStatus.Blocked &&
            missing.Receipt.DiagnosticCode == "CW-INT16-STAGE-CHAIN-MISSING",
            "raw report without stage-chain receipts cannot complete lineage");
        var notRun = Sky130HdStageReceiptInspector.Inspect(ext12, profile, null, null);
        Check(notRun.Receipt.Status == ExternalTargetImplementationStatus.NotRun,
            "missing physical report is NotRun, never synthetic success");

        Deny(raw, chain with { Stages = chain.Stages.Skip(1).ToArray() },
            "CW-INT16-STAGE-CHAIN-MISSING", "missing synth stage refused");
        Deny(raw, chain with { Stages = chain.Stages.Reverse().ToArray() },
            "CW-INT16-STAGE-TOOL-AUDIT", "reordered stages refused");
        Deny(raw, chain with
        {
            Stages = chain.Stages.Select((s, i) => i == 0
                ? s with { PreviousStageDigest = FakeSha('f') } : s).ToArray()
        }, "CW-INT16-STAGE-TOOL-AUDIT", "forged previous stage digest refused");

        // A caller can self-consistently replace raw bytes+hash: the legacy
        // importer can still call this ReportOnly. The stage-chain binds the
        // frozen report bytes to the recorded output identities and blocks swap.
        Sky130HdPhysicalReportBundle WithRole(string role, string contents)
        {
            byte[] bytes = Bytes(contents);
            return raw with
            {
                Artifacts = raw.Artifacts.Select(a => a.Role == role ?
                    a with { Bytes = bytes, Sha256 = Sha(bytes) } : a).ToArray()
            };
        }
        var swappedDef = WithRole("routed-def", "VERSION 5.8 ;\nDESIGN substituted ;\n");
        Check(ExternalTargetReportImporter.InspectSky130Hd(profile, swappedDef)
            .Receipt.Status == ExternalTargetImplementationStatus.ReportOnly,
            "legacy raw importer intentionally has no verified output lineage");
        Deny(swappedDef, chain, "CW-INT16-STAGE-ARTIFACT-LINEAGE",
            "post-tool output DEF swapped with recomputed digest refused");
        Deny(WithRole("extracted-spef", "*SPEF \"substituted\"\n"), chain,
            "CW-INT16-STAGE-ARTIFACT-LINEAGE",
            "post-tool extracted parasitics swapped with recomputed digest refused");
        Deny(WithRole("tool-audit", "caller replaced audit index\n"), chain,
            "CW-INT16-STAGE-AUDIT-INDEX", "audit-index text mutation refused");

        Sky130HdStageChain Mutate(int index,
            Func<Sky130HdStageReceipt, Sky130HdStageReceipt> mutate)
            => chain with
            {
                Stages = chain.Stages.Select((s, i) =>
                    i == index ? mutate(s) : s).ToArray()
            };

        Deny(raw, Mutate(4, s => s with
        {
            ConsumedDigests = new Dictionary<string, string>(s.ConsumedDigests)
            {
                ["cts-def"] = FakeSha('a')
            }
        }), "CW-INT16-STAGE-ARTIFACT-LINEAGE",
            "routing must consume exact CTS database");
        Deny(raw, Mutate(3, s => s with
        {
            Audit = s.Audit with { ExecutableSha256 = FakeSha('1') }
        }), "CW-INT16-STAGE-TOOL-AUDIT",
            "wrong tool binary digest cannot replay physical stage");
        Deny(raw, Mutate(2, s => s with
        {
            Audit = s.Audit with { ExitCode = 17 }
        }), "CW-INT16-STAGE-TOOL-AUDIT",
            "failed OpenROAD exit refused despite successful report");
        Deny(raw, Mutate(6, s => s with
        {
            Audit = s.Audit with { OutputTruncated = true }
        }), "CW-INT16-STAGE-TOOL-AUDIT",
            "truncated OpenSTA output refused");
        Deny(raw, Mutate(8, s => s with
        {
            Audit = s.Audit with { DiagnosticCode = ToolBridgeDiagnosticCodes.TimedOut }
        }), "CW-INT16-STAGE-TOOL-AUDIT",
            "timeout audit cannot be reported as success");
        Deny(raw, Mutate(10, s => s with
        {
            StageDigest = FakeSha('a')
        }), "CW-INT16-STAGE-DIGEST",
            "forged stage receipt digest refused");
        Deny(raw, chain with { ChainDigest = FakeSha('b') },
            "CW-INT16-STAGE-CHAIN-DIGEST", "forged chain digest refused");
        Deny(raw, chain with { Ext12PlanDigest = FakeSha('b') },
            "CW-INT16-STAGE-CHAIN-MISSING", "stale EXT12 plan association refused");
        Deny(raw, chain, "CW-INT16-STAGE-SCOPE-MISMATCH",
            "mutated EXT12 clock/SDC metadata refused",
            changedExt12: ext12 with { ConstraintDigest = FakeSha('a') });
        Deny(raw, chain, "CW-INT16-STAGE-SCOPE-MISMATCH",
            "mutated nominal PDK profile digest refused",
            changedProfile: profile with { LicenseTextSha256 = FakeSha('a') });
        Deny(WithRole("drc", "Total DRC errors: 2\n"), chain,
            "CW-INT16-DRC-LVS", "DRC failure wins over purported successful stage audits");
        Deny(WithRole("sta-setup", "worst slack: -0.1\nUnconstrained endpoints: 1\n"), chain,
            "CW-INT16-WNS-MISMATCH", "contradictory STA reading wins over stage audit claims");

        Console.WriteLine($"CW-INT16 STAGE-CHAIN SMOKE: {checks} synthetic contract checks; " +
            "native ToolBridge invoked: NO; physical signoff BLOCKED.");
        return checks;
    }
}
