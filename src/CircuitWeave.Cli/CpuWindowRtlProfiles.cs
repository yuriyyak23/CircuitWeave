using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal enum CpuRtlProfile { StartOnly, FirstWrite, AllBoundaries, MissingHighResponse }

internal static class CpuWindowRtlProfiles
{
    internal static CpuRtlProfile Parse(string profile) => profile switch
    {
        "start-only" => CpuRtlProfile.StartOnly,
        "first-write" => CpuRtlProfile.FirstWrite,
        "all-boundaries" => CpuRtlProfile.AllBoundaries,
        "missing-high-response" => CpuRtlProfile.MissingHighResponse,
        _ => throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS", "Unsupported CPU RTL scenario profile.")
    };

    internal static ExternalSimulationScenario Build(CpuRtlProfile profile, CpuWindowPlan plan,
        ReadOnlyMemory<byte> image, string expectedTraceSha256, CancellationToken token) => profile switch
    {
        CpuRtlProfile.StartOnly => CpuWindowRtlScenario.Build(plan, image, expectedTraceSha256, token),
        CpuRtlProfile.FirstWrite => CpuWindowRtlScenario.Build(plan, image, expectedTraceSha256, true, token),
        CpuRtlProfile.AllBoundaries => CpuWindowRtlScenario.BuildWithBoundaryHolds(plan, image, expectedTraceSha256, token),
        CpuRtlProfile.MissingHighResponse => CpuWindowRtlScenario.BuildWithMissingHighResponse(plan, image, expectedTraceSha256, token),
        _ => throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS", "Unsupported CPU RTL scenario profile.")
    };

    internal static (ExternalSimulationScenario Scenario, CpuRtlProfile Profile) Select(CpuWindowPlan plan,
        ReadOnlyMemory<byte> image, string expectedTraceSha256, string expectedPlan, CancellationToken token)
    {
        if (!ExternalSimulationDigests.IsSha256(expectedPlan))
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS", "Missing independent scenario digest.");
        foreach (var profile in new[] { CpuRtlProfile.MissingHighResponse, CpuRtlProfile.StartOnly,
                     CpuRtlProfile.FirstWrite, CpuRtlProfile.AllBoundaries })
        {
            token.ThrowIfCancellationRequested();
            var scenario = Build(profile, plan, image, expectedTraceSha256, token);
            if (ExternalSimulationDigests.PlanSha256(scenario) == expectedPlan)
                return (scenario, profile);
        }
        throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS", "No supported CPU scenario matches the independent plan pin.");
    }
}
