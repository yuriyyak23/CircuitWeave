// SharpHDL/SME/Quokka/ROHD interoperability via generated RTL candidates, not a new trusted HWIR frontend.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Frontend.Roslyn.External;

/// <summary>Foreign source profile pinned to language version and source closure.</summary>
public sealed record AlternateHardwareSource(string Ecosystem, string LanguageVersion,
    string SourceSetDigest, string TopComponent, string? MappingProfileId);

/// <summary>Candidate HDL export from an independent language framework, never admitted portable HWIR.</summary>
public sealed record AlternateHardwareHdlCandidate(string HdlFormat, string HdlArtifactDigest,
    string? OriginMapDigest, string? DiagnosticDigest);

/// <summary>Future interop translator for external C#/Dart hardware ecosystems; provenance required.</summary>
public interface IAlternateHardwareFrontend
{
    Task<AlternateHardwareHdlCandidate> ExportHdlCandidateAsync(AlternateHardwareSource source,
        CancellationToken cancellationToken);
}
