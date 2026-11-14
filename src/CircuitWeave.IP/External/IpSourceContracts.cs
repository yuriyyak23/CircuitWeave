// PULP Common Cells/AXI/OpenTitan metadata for exact versioned RTL source without auto-qualification.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.IP.External;

/// <summary>Approved source snapshot identity; IP compatibility and licences must be checked elsewhere.</summary>
public sealed record ExternalIpSourceSnapshot(string Repository, string Commit,
    IReadOnlyList<string> SourceSha256, string? SpdxExpression, string TopModule);

/// <summary>Future adapter for PULP/OpenTitan/third-party RTL source snapshots.</summary>
public interface IExternalIpSourceCatalog
{
    Task<IReadOnlyList<ExternalIpSourceSnapshot>> ListSnapshotsAsync(string CatalogId,
        CancellationToken cancellationToken);
}
