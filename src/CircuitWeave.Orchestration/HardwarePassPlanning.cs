using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>
/// Logical ordering of an individual module pass. This does not execute passes,
/// authorize work, or establish equivalence.
/// </summary>
public enum HardwarePassDependencyMode
{
    /// <summary>Independent module-local transformations, in one logical wave.</summary>
    FullyParallel,
    /// <summary>Children must complete before a parent module begins.</summary>
    BottomUp,
    /// <summary>Single module per wave; use for shared mutable state.</summary>
    Serial
}

/// <summary>
/// The pass implementer is responsible for proving that declared effects agree
/// with the pass implementation. This record is not that proof.
/// </summary>
public sealed record HardwarePassDefinition(
    string Id,
    HardwarePassDependencyMode Mode,
    bool ReadsChildResults = false,
    bool MutatesSharedState = false,
    bool Deterministic = true);

public sealed record HardwarePassWave(
    string PassId,
    int Wave,
    IReadOnlyList<string> ModuleIds);

public sealed record HardwarePassPlan(
    IReadOnlyList<HardwarePassWave> Waves,
    IReadOnlyList<string> ModuleIds);

public interface IHardwarePassPlanner
{
    HardwarePassPlan Build(HwDesign design, IReadOnlyList<HardwarePassDefinition> passes);
}

public sealed class HardwarePassPlanException(string message) : InvalidOperationException(message);

/// <summary>
/// Deterministic dependency-wave planner inspired by LiveHD's module-level
/// fully parallel / bottom-up scheduling. It does not run tasks or mutate HWIR.
/// All internal dependencies must resolve; blackbox IP is not validated here.
/// </summary>
public sealed class DeterministicHardwarePassPlanner : IHardwarePassPlanner
{
    public HardwarePassPlan Build(HwDesign design, IReadOnlyList<HardwarePassDefinition> passes)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(passes);
        if (design.Modules is null || design.Modules.Count == 0)
            throw new HardwarePassPlanException("At least one HWIR module is required.");
        if (passes.Count == 0)
            throw new HardwarePassPlanException("At least one pass is required.");

        Dictionary<string, HwModule> modules = new Dictionary<string, HwModule>(StringComparer.Ordinal);
        foreach (HwModule? module in design.Modules)
        {
            if (module is null || string.IsNullOrWhiteSpace(module.Id) ||
                !modules.TryAdd(module.Id, module))
                throw new HardwarePassPlanException("Module IDs must be nonempty and unique.");
        }
        if (!modules.ContainsKey(design.TopModule))
            throw new HardwarePassPlanException("The top module ID does not exist in this HWIR.");

        HashSet<string> passIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (HardwarePassDefinition? pass in passes)
        {
            if (pass is null || string.IsNullOrWhiteSpace(pass.Id) ||
                !passIds.Add(pass.Id) ||
                !Enum.IsDefined(pass.Mode) ||
                !pass.Deterministic)
                throw new HardwarePassPlanException("Pass IDs must be unique; modes must be supported and deterministic.");

            if (pass.Mode == HardwarePassDependencyMode.FullyParallel && pass.ReadsChildResults)
                throw new HardwarePassPlanException("A pass reading child results cannot be fully parallel.");

            if (pass.Mode != HardwarePassDependencyMode.Serial && pass.MutatesSharedState)
                throw new HardwarePassPlanException("Shared mutable state requires serial scheduling or redesign.");
        }

        // Internal module dependency edges: parent -> child, each distinct module
        // compiled once even when instantiated multiple times.
        Dictionary<string, HashSet<string>> children = modules.Keys.ToDictionary(k => k, _ => new HashSet<string>(StringComparer.Ordinal),
            StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> parents = modules.Keys.ToDictionary(k => k, _ => new HashSet<string>(StringComparer.Ordinal),
            StringComparer.Ordinal);

        foreach (HwModule module in modules.Values)
        {
            IEnumerable<HwInstanceNode> instances = module.Instances.Concat(module.Nodes.OfType<HwInstanceNode>());
            Dictionary<string, HwInstanceNode> identities = new Dictionary<string, HwInstanceNode>(StringComparer.Ordinal);
            foreach (HwInstanceNode? instance in instances)
            {
                if (instance is null || string.IsNullOrWhiteSpace(instance.Id))
                    throw new HardwarePassPlanException("Instance IDs must be nonempty.");
                if (identities.TryGetValue(instance.Id, out HwInstanceNode? prior))
                {
                    if (prior.ModuleReference != instance.ModuleReference ||
                        prior.IpBindingId != instance.IpBindingId)
                        throw new HardwarePassPlanException("Inconsistent duplicate instance identity.");
                    continue;
                }
                identities.Add(instance.Id, instance);

                if (modules.ContainsKey(instance.ModuleReference))
                {
                    if (instance.IpBindingId is not null)
                        throw new HardwarePassPlanException("An internal module cannot have external-IP identity.");
                    children[module.Id].Add(instance.ModuleReference);
                    parents[instance.ModuleReference].Add(module.Id);
                }
                else if (string.IsNullOrWhiteSpace(instance.IpBindingId))
                {
                    throw new HardwarePassPlanException(
                        "Unresolved module reference without an explicit external-IP binding.");
                }
            }
        }

        // Kahn-style leaf-first waves; do not use DFS order or worker completion
        // time as the output order. Reject cycles, including direct recursion.
        Dictionary<string, int> remaining = children.ToDictionary(kv => kv.Key,
            kv => kv.Value.Count, StringComparer.Ordinal);
        List<string[]> bottomUp = new List<string[]>();
        string[] wave = remaining.Where(kv => kv.Value == 0)
            .Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        int processed = 0;
        while (wave.Length > 0)
        {
            bottomUp.Add(wave);
            processed += wave.Length;
            SortedSet<string> next = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string? child in wave)
                foreach (string? parent in parents[child])
                    if (--remaining[parent] == 0)
                        next.Add(parent);
            wave = next.ToArray();
        }
        if (processed != modules.Count)
            throw new HardwarePassPlanException("Cycle detected in internal module dependencies.");

        string[] allModules = modules.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        List<HardwarePassWave> plan = new List<HardwarePassWave>();
        foreach (HardwarePassDefinition pass in passes)
        {
            IReadOnlyList<string[]> waves = pass.Mode switch
            {
                HardwarePassDependencyMode.FullyParallel => new List<string[]> { allModules },
                HardwarePassDependencyMode.BottomUp => bottomUp,
                HardwarePassDependencyMode.Serial =>
                    allModules.Select(id => new[] { id }).ToList(),
                _ => throw new HardwarePassPlanException("Unknown pass dependency mode.")
            };
            for (int i = 0; i < waves.Count; i++)
                plan.Add(new HardwarePassWave(pass.Id, i, Array.AsReadOnly(waves[i])));
        }
        return new HardwarePassPlan(plan.AsReadOnly(), Array.AsReadOnly(allModules));
    }
}
