// Data-only action planning; actual process execution remains IHardwareToolBridge's responsibility.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.ToolBridge.External;

/// <summary>Host-approved proposed invocation with expected artifacts; not an authorization token.</summary>
public sealed record ExternalToolActionPlan(string CapabilityId, ToolInvocation Invocation,
    IReadOnlyList<string> ExpectedRelativeOutputs, string InputSetDigest);

/// <summary>Produces an auditable invocation proposal without starting any process.</summary>
public interface IExternalToolActionPlanner
{
    ExternalToolActionPlan Plan(string capabilityId, IReadOnlyDictionary<string, string> Inputs);
}
