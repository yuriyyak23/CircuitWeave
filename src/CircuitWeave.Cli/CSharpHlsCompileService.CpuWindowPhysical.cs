using System.Numerics;
using System.Collections.Immutable;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.External;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>Independently retained identifiers for a captured raw physical report.</summary>
public sealed record CpuWindowPhysicalReportPins(Guid AttemptId, string ManifestSha256, Guid CompilerInvocation,
    string ProfilePlanSha256, string StageChainSha256, string ToolInvocationSha256);

/// <summary>Existing CW-INT-16 inputs for a single retained CPU variant.</summary>
public sealed record CpuWindowPhysicalReportInput(ExternalTargetImplementationRequest Target,
    CpuWindowPhysicalReportPins Pins, Sky130HdPhysicalReportBundle? Report, Sky130HdStageChain? Chain);

/// <summary>One variant's report-only observation and metrics from checked report bytes.</summary>
public sealed record CpuWindowPhysicalVariantReport(CpuWindowVariantPins Variant,
    Sky130HdStageChainResult Result, Sky130HdPhysicalMetrics? Metrics);

/// <summary>Metrics in shared minus dedicated order, in the same units as the source reports.</summary>
public sealed record CpuWindowPhysicalReportComparison(CpuWindowCheckpointHandle Checkpoint,
    CpuWindowPhysicalVariantReport Dedicated, CpuWindowPhysicalVariantReport Shared,
    Sky130HdPhysicalMetrics? SharedMinusDedicated);

public sealed partial class CSharpHlsCompileService
{
    /// <summary>
    /// Compare externally captured CW-INT-16 reports for the exact retained CPU pair.
    /// The physical report and chain are raw observations whose provenance is assessed separately.
    /// </summary>
    public static CpuWindowPhysicalReportComparison CompareRetainedCpuWindowPhysicalReports(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        CpuWindowPhysicalReportInput dedicated, CpuWindowPhysicalReportInput shared,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var checkpoint = OpenScheduledCpuWindowCheckpoint(store, manifestSha256, expected, token);

        (ExternalTargetFlowPlan Flow, Sky130HdProfilePlan Profile) OpenTarget(
            CpuWindowPhysicalReportInput input, CpuWindowVariantPins side, CpuWindowPlan plan)
        {
            token.ThrowIfCancellationRequested();
            if (input?.Target is null || input.Pins is not { } pins ||
                pins.AttemptId != expected.AttemptId || pins.ManifestSha256 != checkpoint.Handle.ManifestSha256 ||
                pins.CompilerInvocation != side.Invocation ||
                !ExternalTargetDescriptorAdapter.IsSha256(pins.ProfilePlanSha256) ||
                !ExternalTargetDescriptorAdapter.IsSha256(pins.StageChainSha256) ||
                !ExternalTargetDescriptorAdapter.IsSha256(pins.ToolInvocationSha256))
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-PINS",
                    "Expected independent capture pins for this checkpoint, compiler invocation, profile and physical report.");
            var flow = ExternalTargetDescriptorAdapter.Plan(input.Target);
            var profile = Sky130HdPhysicalPreflight.Plan(input.Target);
            long periodPs = plan.Schedules[0]!.Problem.ClockPeriodPicoseconds;
            if (!flow.DescriptorAccepted || !profile.AcceptedAsData)
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-TARGET",
                    $"Physical target preflight refused ({flow.DiagnosticCode}, {profile.DiagnosticCode}).");
            if (flow.Part != "sky130:sky130_fd_sc_hd" || flow.TopModule != "cw_cpu_window" ||
                flow.ClockPort != "clk" || flow.ClockPeriodNs != periodPs / 1000m ||
                profile.Ext12PlanDigest != flow.PlanDigest || profile.Digest != pins.ProfilePlanSha256 ||
                profile.AcceptedRtlDigest != side.RtlSha256)
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-TARGET",
                    "Expected the retained RTL, scheduled clock and independently pinned physical plan.");
            if ((input.Report is null) != (input.Chain is null) ||
                input.Report is { } report &&
                (report.InvocationDigest != pins.ToolInvocationSha256 ||
                 report.ProfilePlanDigest != pins.ProfilePlanSha256 ||
                 input.Chain!.ChainDigest != pins.StageChainSha256))
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-REPORT", "The captured raw report and stage chain must agree with the independent pins.");
            return (flow, profile);
        }

        var a = OpenTarget(dedicated, expected.Dedicated, checkpoint.Dedicated.Plan);
        var b = OpenTarget(shared, expected.Shared, checkpoint.Shared.Plan);
        if (a.Flow.ClockPeriodNs != b.Flow.ClockPeriodNs ||
            a.Flow.ConstraintDigest != b.Flow.ConstraintDigest ||
            a.Flow.TechnologyLibraryDigest != b.Flow.TechnologyLibraryDigest ||
            a.Profile.PdkRevision != b.Profile.PdkRevision || a.Profile.Corner != b.Profile.Corner ||
            a.Profile.VoltageVolts != b.Profile.VoltageVolts || a.Profile.TemperatureC != b.Profile.TemperatureC ||
            a.Profile.LicenseSpdx != b.Profile.LicenseSpdx ||
            !a.Profile.CollateralDigests.OrderBy(p => p.Key, StringComparer.Ordinal)
                .SequenceEqual(b.Profile.CollateralDigests.OrderBy(p => p.Key, StringComparer.Ordinal)) ||
            !a.Profile.ProposedToolPins.SequenceEqual(b.Profile.ProposedToolPins) ||
            dedicated.Pins.ToolInvocationSha256 == shared.Pins.ToolInvocationSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-PAIR",
                "The comparison requires the same target conditions and distinct physical invocations.");

        CpuWindowPhysicalVariantReport Inspect(CpuWindowPhysicalReportInput input, CpuWindowVariantPins side,
            ExternalTargetFlowPlan flow, Sky130HdProfilePlan profile, out ImmutableArray<string> stageInvocations)
        {
            token.ThrowIfCancellationRequested();
            CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
            var result = Sky130HdStageReceiptInspector.Inspect(flow, profile, input.Report, input.Chain,
                out var metrics, out stageInvocations);
            token.ThrowIfCancellationRequested();
            if (metrics is not null &&
                (result.StageChainDigest != input.Pins.StageChainSha256 ||
                 result.Receipt.ToolInvocationDigest != input.Pins.ToolInvocationSha256 ||
                 result.Receipt.Status != ExternalTargetImplementationStatus.ReportOnly))
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-REPORT", "The reopened report differs from the independent capture pins.");
            return new(side, result, metrics);
        }

        var first = Inspect(dedicated, expected.Dedicated, a.Flow, a.Profile, out var dedicatedInvocations);
        var second = Inspect(shared, expected.Shared, b.Flow, b.Profile, out var sharedInvocations);
        if (first.Metrics is not null && second.Metrics is not null)
        {
            // A distinct aggregate report digest does not establish that the
            // underlying stage invocations were distinct on the two variants.
            if (dedicatedInvocations.ToHashSet(StringComparer.Ordinal).Overlaps(sharedInvocations))
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-PAIR",
                    "The two physical reports reuse a stage invocation identity.");
        }
        CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
        Sky130HdPhysicalMetrics? delta = first.Metrics is { } x && second.Metrics is { } y
            ? new(ExactPhysicalDelta(y.AreaUm2, x.AreaUm2, "area"),
                ExactPhysicalDelta(y.PowerMw, x.PowerMw, "power"),
                ExactPhysicalDelta(y.SetupWnsNs, x.SetupWnsNs, "setup slack"),
                ExactPhysicalDelta(y.HoldWnsNs, x.HoldWnsNs, "hold slack"))
            : null;
        return new(checkpoint.Handle, first, second, delta);
    }

    private static decimal ExactPhysicalDelta(decimal shared, decimal dedicated, string metric)
    {
        decimal delta;
        try { delta = shared - dedicated; }
        catch (OverflowException)
        {
            throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-PAIR",
                $"The shared-minus-dedicated {metric} delta is not exactly representable.");
        }
        byte scale = Math.Max(Math.Max(shared.Scale, dedicated.Scale), delta.Scale);
        if (AtScale(shared, scale) - AtScale(dedicated, scale) != AtScale(delta, scale))
            throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-PAIR",
                $"The shared-minus-dedicated {metric} delta is not exactly representable.");

        return delta;

        static BigInteger AtScale(decimal value, byte scale)
        {
            Span<int> bits = stackalloc int[4];
            decimal.GetBits(value, bits);
            BigInteger magnitude = (uint)bits[0] | ((BigInteger)(uint)bits[1] << 32) |
                ((BigInteger)(uint)bits[2] << 64);
            BigInteger coefficient = bits[3] < 0 ? -magnitude : magnitude;
            return coefficient * BigInteger.Pow(10, scale - value.Scale);
        }
    }
}

