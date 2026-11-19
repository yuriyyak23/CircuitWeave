using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Bindings;

public sealed record HardwareBindingsLock(string SchemaVersion, string ManifestDigest,
    string SourceClosureDigest, string ToolchainDigest, string TargetDigest,
    IReadOnlyList<LockedBinding> Bindings);

public sealed record LockedBinding(string BindingId, string SourceSymbolDigest,
    string SemanticContractDigest, string? ImplementationDigest, string Status);

/// <summary>
/// OwnedSourceClosure is supplied only after independently resolving the exact method body
/// and its dependency set. The lock writer never invents a closure from a selector.
/// </summary>
public sealed record BindingResolutionResult(HwAdmissionVerdict Verdict,
    HardwareBindingEntry Binding, HwSourceSymbolIdentity? ResolvedSource,
    HwHardwareContract? Contract, IReadOnlyList<HwDiagnostic> Diagnostics,
    HwSourceClosure? OwnedSourceClosure = null);

public interface IHardwareManifestLoader
{
    HardwareBindingsManifest Load(string path);
}

public interface IHardwareBindingResolver
{
    BindingResolutionResult Resolve(HardwareBindingEntry binding, HwSourceClosure closure,
        CancellationToken cancellationToken = default);
}

public interface IHardwareBindingLockWriter
{
    HardwareBindingsLock CreateLock(HardwareBindingsManifest manifest,
        IReadOnlyList<BindingResolutionResult> resolved, HwTargetDescription target);
}

public interface IHardwareBindingEvidenceGate
{
    HwAdmissionVerdict Evaluate(HardwareBindingEntry binding, HardwareBindingsLock bindingLock,
        IReadOnlyList<HwEvidenceReference> evidence);
}

public sealed class HardwareManifestLoader : IHardwareManifestLoader
{
    public HardwareBindingsManifest Load(string path) => HardwareManifestCodec.LoadFile(path);
}

/// <summary>
/// Only a trusted injected verifier may establish owned method/body/assembly closure.
/// The default instance always refuses; no selector-only success path exists.
/// </summary>
public sealed class HardwareBindingResolver : IHardwareBindingResolver
{
    private readonly IIndependentBindingSourceVerifier? _verifier;

    public HardwareBindingResolver(IIndependentBindingSourceVerifier? verifier = null) =>
        _verifier = verifier;

    public BindingResolutionResult Resolve(HardwareBindingEntry binding, HwSourceClosure closure,
        CancellationToken cancellationToken = default) =>
        BindingResolutionRules.Resolve(binding, closure, _verifier, cancellationToken);

    /// <summary>
    /// Batch entry point into the SAME P02 resolver. Missing or extra closure keys
    /// are refusals rather than implicitly ignored modules. Every result still
    /// requires independent source admission before the lock writer will accept it.
    /// </summary>
    public IReadOnlyList<BindingResolutionResult> ResolveAll(
        HardwareBindingsManifest manifest,
        IReadOnlyDictionary<string, HwSourceClosure> closures,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(closures);
        cancellationToken.ThrowIfCancellationRequested();
        if (manifest.Toolchain?.HardwareLanguageProfile !=
                HardwareBindingLockCodec.MultiBindingProfile ||
            manifest.Bindings is null || manifest.Bindings.Count is < 2 or > 128 ||
            manifest.Bindings.Any(x => x is null || string.IsNullOrWhiteSpace(x.BindingId)) ||
            manifest.Bindings.Select(x => x.BindingId)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != manifest.Bindings.Count)
            throw new HardwareBindingLockException(
                HardwareBindingLockDiagnosticCodes.UnsupportedBatchProfile,
                "Batch resolution requires a complete 2..128-entry explicit scalar-multi manifest.");
        if (closures.Count != manifest.Bindings.Count ||
            closures.Keys.Any(k => !manifest.Bindings.Any(b =>
                string.Equals(k, b.BindingId, StringComparison.Ordinal))))
            throw new HardwareBindingLockException(
                HardwareBindingLockDiagnosticCodes.MissingResolution,
                "Every manifest binding, and no other key, requires a pinned owned source closure.");

        List<BindingResolutionResult> results = new(manifest.Bindings.Count);
        foreach (HardwareBindingEntry binding in manifest.Bindings
            .OrderBy(b => b.BindingId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!closures.TryGetValue(binding.BindingId, out HwSourceClosure? closure) ||
                closure is null)
                throw new HardwareBindingLockException(
                    HardwareBindingLockDiagnosticCodes.MissingResolution,
                    $"Missing owned closure for binding {binding.BindingId}.");
            results.Add(Resolve(binding, closure, cancellationToken));
        }
        return Array.AsReadOnly(results.ToArray());
    }
}

public sealed class HardwareBindingLockWriter : IHardwareBindingLockWriter
{
    public HardwareBindingsLock CreateLock(HardwareBindingsManifest manifest,
        IReadOnlyList<BindingResolutionResult> resolved, HwTargetDescription target) =>
        HardwareBindingLockCodec.Create(manifest, resolved, target);
}

/// <summary>
/// Validates immutable externally generated evidence with a second, independently
/// injected authority. Evaluate preserves the v0.2 interface; EvaluateDetailed
/// exposes deterministic diagnostic codes to callers.
/// </summary>
public sealed class HardwareBindingEvidenceGate : IHardwareBindingEvidenceGate
{
    private readonly IBindingEvidenceArtifactReader? _reader;
    private readonly IIndependentBindingEvidenceVerifier? _verifier;

    public HardwareBindingEvidenceGate(
        IBindingEvidenceArtifactReader? reader = null,
        IIndependentBindingEvidenceVerifier? verifier = null)
    {
        _reader = reader;
        _verifier = verifier;
    }

    public HwAdmissionVerdict Evaluate(HardwareBindingEntry binding,
        HardwareBindingsLock bindingLock, IReadOnlyList<HwEvidenceReference> evidence) =>
        EvaluateDetailed(binding, bindingLock, evidence).Verdict;

    public BindingEvidenceGateResult EvaluateDetailed(HardwareBindingEntry binding,
        HardwareBindingsLock bindingLock, IReadOnlyList<HwEvidenceReference> evidence) =>
        BindingEvidenceRules.Evaluate(binding, bindingLock, evidence, _reader, _verifier);
}
