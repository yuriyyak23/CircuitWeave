// Capability metadata for explicitly registered external EDA tools; not a second executable registry.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.ToolBridge.External;

/// <summary>Advertised capability of a pinned, separately approved EDA tool. Discovery never grants permission.</summary>
public sealed record ExternalToolCapability(string ProviderId, string CapabilityId, string ProtocolVersion,
    IReadOnlyList<string> InputFormats, IReadOnlyList<string> OutputFormats, string? PlatformConstraint);

/// <summary>Read-only capability projection over the existing trusted ToolBridge registrations.</summary>
public interface IExternalToolCapabilityView
{
    IReadOnlyList<ExternalToolCapability> DescribeCapabilities();
}
