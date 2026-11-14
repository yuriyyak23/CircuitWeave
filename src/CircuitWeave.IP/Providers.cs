using CircuitWeave.Contracts;

namespace CircuitWeave.IP;

/// <summary>External ecosystems are deliberately unqualified until an exact, offline,
/// licensed adapter and independent evidence authority exist.</summary>
public abstract class HardwareIpProviderBase : IHardwareIpProvider
{
    public abstract string ProviderId { get; }
    public virtual IReadOnlyList<HardwareIpCandidate> Query(HardwareIpQuery query) =>
        throw new IpQualificationException(IpDiagnosticCodes.ProviderUnavailable,
            "Unqualified external IP provider: " + ProviderId);
    public virtual HardwareResolvedIp Resolve(HardwareIpCandidate candidate, HwTargetDescription target) =>
        throw new IpQualificationException(IpDiagnosticCodes.ProviderUnavailable,
            "Unqualified external IP provider: " + ProviderId);
}

public sealed class FuseSocIpProvider : HardwareIpProviderBase { public override string ProviderId => "fusesoc"; }
public sealed class IpXactIpProvider : HardwareIpProviderBase { public override string ProviderId => "ip-xact"; }
public sealed class PulpIpProvider : HardwareIpProviderBase { public override string ProviderId => "pulp"; }
public sealed class OpenTitanIpProvider : HardwareIpProviderBase { public override string ProviderId => "opentitan"; }
public sealed class IntelQuartusIpProvider : HardwareIpProviderBase { public override string ProviderId => "intel-quartus"; }
public sealed class AsicTechnologyIpProvider : HardwareIpProviderBase { public override string ProviderId => "asic"; }
public sealed class PeakRdlGeneratorProvider : HardwareIpProviderBase { public override string ProviderId => "peakrdl"; }
public sealed class OpenTitanReggenProvider : HardwareIpProviderBase { public override string ProviderId => "opentitan-reggen"; }

/// <summary>Catalog discovery is not admission. Only Qualify, with evidence checked by
/// an injected independent authority, may produce a resolved/locked local IP.
/// The legacy Resolve signature has no evidence argument and necessarily refuses.</summary>
public sealed class LocalManifestIpProvider : HardwareIpProviderBase
{
    private readonly SortedDictionary<string, (IpLocalManifest Manifest, HardwareIpCandidate Candidate)> _catalog =
        new(StringComparer.Ordinal);
    private readonly FailClosedIpCompatibilityChecker _checker;
    private readonly HashSet<(string Provider, string Core, string Version, IpTargetPin Target)>
        _identities = new();

    private static IpLocalManifest FreezeManifest(IpLocalManifest value)
    {
        // JsonSerializer deserializes IReadOnlyList<T> as a mutable List<T>.
        // Do not let Query consumers mutate live catalog contracts/proof pins,
        // even through IList<T> casts on public record properties.
        return value with
        {
            Contract = value.Contract with
            {
                Ports = Array.AsReadOnly(value.Contract.Ports.ToArray())
            },
            Dependencies = Array.AsReadOnly(value.Dependencies.ToArray()),
            EvidencePins = Array.AsReadOnly(value.EvidencePins.ToArray())
        };
    }

    public LocalManifestIpProvider(IEnumerable<string> manifestJson, IHardwareIpEvidenceAuthority? authority = null)
    {
        ArgumentNullException.ThrowIfNull(manifestJson);
        _checker = new FailClosedIpCompatibilityChecker(authority);
        foreach (string json in manifestJson)
        {
            if (_catalog.Count >= 128)
                throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch,
                    "Local catalog exceeds its 128-manifest resource budget.");
            IpLocalManifest manifest = FreezeManifest(IpLocalManifestCodec.Parse(json));
            string digest = IpLocalManifestCodec.Digest(manifest);
            if (!_identities.Add((manifest.Provider, manifest.CoreId, manifest.Version,
                    manifest.Target)))
                throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch,
                    "Conflicting or duplicated local IP provider/core/version/target identity: " +
                    manifest.CoreId + "@" + manifest.Version);
            HardwareIpCandidate candidate = new HardwareIpCandidate(manifest.Provider, manifest.Version, manifest.CoreId,
                manifest.TopModule, manifest.LicenseSpdx, manifest.Contract, manifest.SourceDigest,
                Array.AsReadOnly(manifest.Dependencies.OrderBy(d => d.Id, StringComparer.Ordinal)
                    .Select(d => d.Sha256).ToArray()))
            {
                Qualification = new IpCandidateQualification(manifest, digest)
            };
            if (!_catalog.TryAdd(digest, (manifest, candidate)))
                throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch,
                    "Duplicate local manifest digest: " + digest);
        }
    }

    public override string ProviderId => "local-manifest";

    public override IReadOnlyList<HardwareIpCandidate> Query(HardwareIpQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(query.Requirement);
        ArgumentNullException.ThrowIfNull(query.Target);
        // Discovery only; neither a returned candidate nor a manifest evidence PIN
        // grants permission to instantiate hardware.
        return _catalog.Values
            .Where(x => x.Manifest.Contract.SemanticId == query.Requirement.SemanticId &&
                x.Manifest.Target == new IpTargetPin(query.Target.Name, query.Target.Family,
                    query.Target.Backend, query.Target.Technology ?? "", query.Target.ToolchainDigest ?? ""))
            .OrderBy(x => x.Candidate.CoreId, StringComparer.Ordinal)
            .ThenBy(x => x.Candidate.Version, StringComparer.Ordinal)
            .ThenBy(x => x.Candidate.Qualification!.ManifestDigest, StringComparer.Ordinal)
            .Select(x => x.Candidate)
            .ToArray();
    }

    public HardwareResolvedIp Qualify(HardwareIpQuery query, HardwareIpCandidate candidate,
        IReadOnlyList<HwEvidenceReference> independentlyPresentedEvidence) =>
        throw new IpQualificationException(IpDiagnosticCodes.SourceMismatch,
            "Local source and dependency bytes are mandatory. Use the artifact-bundle overload.");

    public HardwareResolvedIp Qualify(HardwareIpQuery query, HardwareIpCandidate candidate,
        IReadOnlyList<HwEvidenceReference> independentlyPresentedEvidence, IpLocalArtifactBundle artifacts)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Qualification is null ||
            !_catalog.TryGetValue(candidate.Qualification.ManifestDigest, out (IpLocalManifest Manifest, HardwareIpCandidate Candidate) pinned))
            throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch,
                "Candidate was not selected from this exact locally pinned catalog.");
        // Caller-owned local payloads are hashed before any lock can be issued.
        // Stale, absent or wrong-version dependencies cannot be masked by metadata equality.
        IpLocalManifestCodec.VerifyArtifacts(pinned.Manifest, artifacts);
        // Compare checks the current canonical manifest digest and every candidate field,
        // so a modified copy of an enrolled candidate cannot silently inherit trust.
        HardwareIpCompatibility result = _checker.Compare(query.Requirement, candidate, query.Target, independentlyPresentedEvidence);
        if (!result.Accepted)
        {
            HwDiagnostic first = result.Diagnostics.First();
            throw new IpQualificationException(first.Code,
                string.Join("; ", result.Diagnostics.Select(d => d.Code + ": " + d.Message)));
        }
        if (candidate.Qualification.ManifestDigest != IpLocalManifestCodec.Digest(pinned.Manifest))
            throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch, "Catalog entry was mutated.");
        IpQualifiedProviderLock locked = IpProviderLockCodec.Create(pinned.Manifest, independentlyPresentedEvidence);
        string digest = IpProviderLockCodec.Digest(locked);
        IpProviderLockCodec.Verify(locked, digest, pinned.Manifest, independentlyPresentedEvidence);
        // Never return a caller-owned (possibly mutable) candidate copy after
        // verifying it. The catalog keeps the canonical deep-read-only snapshot.
        return new HardwareResolvedIp(pinned.Candidate, digest, pinned.Candidate.TopModule,
            Array.AsReadOnly(independentlyPresentedEvidence
                .OrderBy(e => e.EvidenceId, StringComparer.Ordinal).ToArray()));
    }

    public override HardwareResolvedIp Resolve(HardwareIpCandidate candidate, HwTargetDescription target) =>
        throw new IpQualificationException(IpDiagnosticCodes.EvidenceRequired,
            "Resolve cannot consume independent evidence. Use LocalManifestIpProvider.Qualify with explicit evidence.");
}

public sealed class DeterministicIpProviderRegistry : IHardwareIpProviderRegistry
{
    private readonly IReadOnlyDictionary<string, IHardwareIpProvider> _providers;
    public DeterministicIpProviderRegistry(IEnumerable<IHardwareIpProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        SortedDictionary<string, IHardwareIpProvider> entries = new SortedDictionary<string, IHardwareIpProvider>(StringComparer.Ordinal);
        foreach (IHardwareIpProvider? provider in providers)
        {
            if (provider is null || !IpDigest.Token(provider.ProviderId))
                throw new IpQualificationException(IpDiagnosticCodes.UnknownProvider,
                    "Provider IDs must be explicit, non-empty, safe tokens.");
            if (!entries.TryAdd(provider.ProviderId, provider))
                throw new IpQualificationException(IpDiagnosticCodes.DuplicateProvider,
                    "Duplicate provider ID: " + provider.ProviderId);
        }
        _providers = entries;
    }

    public IHardwareIpProvider Resolve(string providerId)
    {
        if (providerId is null || !_providers.TryGetValue(providerId, out IHardwareIpProvider? provider))
            throw new IpQualificationException(IpDiagnosticCodes.UnknownProvider,
                "Unknown IP provider: " + (providerId ?? "<null>"));
        return provider;
    }
}
