// FuseSoC/Bender/IP-XACT catalogs expose candidate data only; qualification remains in CircuitWeave.IP.
// Extension point: declarations only. No tool is launched or evidence accepted here.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.IP.External;

/// <summary>Unqualified imported IP descriptor, without permission to instantiate.</summary>
public sealed record ExternalCatalogEntry(string Ecosystem, string CoreId,
    string Revision, string ManifestDigest, IReadOnlyList<string> SourceDigests,
    string? LicenseSpdx, string? TargetFamily);

/// <summary>Read-only offline catalog discovery; must never promote discovered IP to qualified.</summary>
public interface IExternalIpCatalogReader
{
    Task<IReadOnlyList<ExternalCatalogEntry>> ReadAsync(string CatalogSnapshotDigest,
        CancellationToken cancellationToken);
}
