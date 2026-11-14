using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Components;

/// <summary>Host-side static elaboration, never a runtime tick executor.</summary>
public abstract class HwComponent : IHardwareComponent
{
    public abstract HwModule Describe(IHardwareBuildContext context);
}

public abstract class HwImportedComponent : HwComponent
{
    public sealed override HwModule Describe(IHardwareBuildContext context) =>
        throw new HwElaborationException(HwElaborationCodes.SemanticRefused,
            "Golden import requires independently qualified binding and source provenance.");
}

public interface IHardwareComponent
{
    HwModule Describe(IHardwareBuildContext context);
}

public interface IHardwareBuildContext
{
    HwBuildCapabilities Capabilities { get; }
    HwModuleBuilder CreateModule(string name);
    HwModule Seal(HwModuleBuilder builder);
}

public sealed class HwBuildContext : IHardwareBuildContext
{
    private readonly Dictionary<string, HwModuleBuilder> _builders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HwModule> _modules = new(StringComparer.Ordinal);

    public HwBuildCapabilities Capabilities { get; }

    public HwBuildContext(HwBuildCapabilities capabilities)
    {
        if (capabilities.MaxNodes <= 0)
            throw new HwElaborationException(HwElaborationCodes.Budget, "MaxNodes must be positive.");
        Capabilities = capabilities;
    }

    public HwModuleBuilder CreateModule(string name)
    {
        HwModuleBuilder.ValidateName(name);
        if (_builders.ContainsKey(name))
            throw new HwElaborationException(HwElaborationCodes.DuplicateSymbol,
                $"Duplicate module name '{name}'.");
        HwModuleBuilder builder = new HwModuleBuilder(this, name);
        _builders.Add(name, builder);
        return builder;
    }

    public HwModule Seal(HwModuleBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!ReferenceEquals(builder.Context, this) ||
            !_builders.TryGetValue(builder.Name, out HwModuleBuilder? registered) ||
            !ReferenceEquals(registered, builder))
            throw new HwElaborationException(HwElaborationCodes.Context,
                "Builder belongs to a different build context.");
        HwModule module = builder.SealInternal();
        _modules.Add(module.Id, module);
        return module;
    }

    internal bool IsSealedChild(HwModule module) =>
        module is not null && _modules.TryGetValue(module.Id, out HwModule? owned) &&
        ReferenceEquals(module, owned);

    /// <summary>
    /// Structural CANDIDATE only. Toolchain identity is supplied by the caller;
    /// neither a module freeze nor structural preflight is semantic admission.
    /// </summary>
    public HwDesign CreateCandidate(HwModule top, HwToolchainIdentity toolchain)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(toolchain);
        if (!IsSealedChild(top))
            throw new HwElaborationException(HwElaborationCodes.Context,
                "Top module was not sealed in this context.");
        // Only the exact transitive closure of this top belongs to the candidate.
        // Other independently sealed modules in the same context must not alter
        // its graph or canonical digest. Count the complete hierarchy against the
        // caller's MaxNodes budget, not just each builder in isolation.
        const int maxHierarchyDepth = 128;
        Dictionary<string, HwModule> reachable = new Dictionary<string, HwModule>(StringComparer.Ordinal);
        // A DAG can share a child at multiple depths. Revisit when a longer
        // path is found, otherwise the hierarchy-depth bound is bypassable.
        Dictionary<string, int> deepestVisit = new Dictionary<string, int>(StringComparer.Ordinal);
        Stack<(HwModule Module, int Depth)> pending = new Stack<(HwModule Module, int Depth)>();
        pending.Push((top, 0));
        long totalNodes = 0;
        while (pending.Count != 0)
        {
            (HwModule? module, int depth) = pending.Pop();
            if (depth > maxHierarchyDepth)
                throw new HwElaborationException(HwElaborationCodes.Budget,
                    $"Module hierarchy exceeds {maxHierarchyDepth} levels.");
            if (!IsSealedChild(module))
                throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
                    $"Unowned/unsealed module '{module.Id}' in static topology.");
            if (reachable.TryAdd(module.Id, module))
            {
                totalNodes += (long)module.Nodes.Count + module.Instances.Count;
                if (totalNodes > Capabilities.MaxNodes)
                    throw new HwElaborationException(HwElaborationCodes.Budget,
                        $"Reachable hierarchy contains {totalNodes} nodes/instances; " +
                        $"MaxNodes is {Capabilities.MaxNodes}.");
            }
            if (deepestVisit.TryGetValue(module.Id, out int previousDepth) &&
                previousDepth >= depth)
                continue;
            deepestVisit[module.Id] = depth;

            // Reverse stable order for a stable depth-first traversal.
            foreach (HwInstanceNode? instance in module.Instances
                .OrderByDescending(i => i.Id, StringComparer.Ordinal))
            {
                if (!_modules.TryGetValue(instance.ModuleReference, out HwModule? child))
                    throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
                        $"Instance '{instance.Id}' references unsealed module " +
                        $"'{instance.ModuleReference}'.");
                pending.Push((child, depth + 1));
            }
        }

        HwModule[] modules = reachable.Values.OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();
        HwDesign design = new HwDesign("hwir/v0.1", top.Id, Array.AsReadOnly(modules),
            toolchain, Array.AsReadOnly(Array.Empty<HwEvidenceReference>()));
        HwStructuralPreflightResult preflight = new HardwareIrStructuralPreflight().Check(design);
        if (!preflight.WellFormed)
            throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
                "HWIR structural preflight refused candidate.",
                preflight.Diagnostics);
        return design;
    }
}

public interface IHardwareElaborator
{
    HwValidatedDesign Elaborate(IHardwareComponent top, HwBuildCapabilities capabilities,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs the actual current semantic validator. A structurally valid graph without
/// precise provenance / admitted opcodes is REFUSED, never marked accepted.
/// </summary>
public sealed class HardwareElaborator : IHardwareElaborator
{
    public HwValidatedDesign Elaborate(IHardwareComponent top, HwBuildCapabilities capabilities,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(top);
        cancellationToken.ThrowIfCancellationRequested();
        HwBuildContext context = new HwBuildContext(capabilities);
        HwModule module = top.Describe(context);
        cancellationToken.ThrowIfCancellationRequested();
        HwDesign design = context.CreateCandidate(module,
            new HwToolchainIdentity("unqualified", "unqualified",
                "hwp-components-structural-v1", "none"));
        HwValidationResult admission = new ScalarCombinationalHardwareIrValidator()
            .Validate(design, cancellationToken);
        if (!admission.Accepted || admission.Validated is null)
            throw new HwElaborationException(HwElaborationCodes.SemanticRefused,
                "Structural component candidate lacks admitted HWIR semantic/source contract.",
                admission.Diagnostics);
        return admission.Validated;
    }
}
