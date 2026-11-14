// Artifact identities for produced tool files; content hashes and scope, not success assertions.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.ToolBridge.External;

/// <summary>Immutable output descriptor; SHA-256 must be checked against actual bytes by the consumer.</summary>
public sealed record ExternalProducedArtifact(string Role, string RelativePath,
    string Sha256, long SizeBytes, string MediaType, string ProducingActionId);

/// <summary>Untrusted outcome envelope; does not certify semantic equivalence.</summary>
public sealed record ExternalToolObservation(string CapabilityId, string InvocationDigest,
    int? ExitCode, bool OutputTruncated, IReadOnlyList<ExternalProducedArtifact> Artifacts,
    string? DiagnosticCode);
