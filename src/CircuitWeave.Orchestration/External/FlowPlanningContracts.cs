// Data-only Edalize/FuseSoC EDA flow planning; no arbitrary scripts executed from manifests.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Orchestration.External;

/// <summary>Opaque planned flow with a dependency closure and explicit script-execution risk.</summary>
public sealed record ExternalEdaFlowPlan(string FlowId, string InputSetDigest,
    IReadOnlyList<string> RequiredCapabilityIds, IReadOnlyList<string> PlannedArtifactRoles,
    bool RequiresNestedProcessIsolation, string? GeneratedPlanDigest);

/// <summary>Future planner output is untrusted data until a reviewed isolated runner authorizes each child.</summary>
public interface IExternalEdaFlowPlanner
{
    Task<ExternalEdaFlowPlan> PlanAsync(string PinnedFlowDescriptionDigest,
        CancellationToken cancellationToken);
}
