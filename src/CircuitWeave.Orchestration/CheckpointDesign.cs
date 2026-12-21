using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Structural encoding only. The restored design has no validation or publication authority.</summary>
internal sealed record CheckpointDesign(byte[] Bytes, string[] Ports, string[] Nodes)
{
    internal static CheckpointDesign Capture(HwDesign design)
    {
        HwModule module = RequireModule(design);
        CanonicalHwirSerializer codec = new CanonicalHwirSerializer();
        return new(codec.Serialize(new HwValidatedDesign(design, codec.ComputeSha256(design), [])),
            module.Ports.Select(port => port.Name).ToArray(), module.Nodes.Select(node => node.Id).ToArray());
    }

    internal HwDesign Open()
    {
        if (Bytes is not { Length: > 0 } || Ports is null || Nodes is null)
            throw new InvalidDataException("Missing checkpoint design.");
        HwDesign design = new CanonicalHwirSerializer().Deserialize(Bytes);
        HwModule module = RequireModule(design);
        HwPortContract[] ports = Restore(Ports, module.Ports, port => port.Name);
        HwNode[] nodes = Restore(Nodes, module.Nodes, node => node.Id);
        return design with { Modules = [module with
        {
            Ports = ports, Nodes = nodes, Contract = module.Contract! with { Ports = ports }
        }] };
    }

    private static HwModule RequireModule(HwDesign design)
    {
        if (design.Modules is not [var module] || module.Instances.Count != 0 ||
            module.Contract is not { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None } contract ||
            !contract.Ports.SequenceEqual(module.Ports))
            throw new InvalidDataException("Expected a standalone pure combinational checkpoint design.");
        return module;
    }

    private static T[] Restore<T>(string[] order, IReadOnlyList<T> rows, Func<T, string> id)
    {
        Dictionary<string, T> byId = rows.ToDictionary(id, StringComparer.Ordinal);
        if (order.Length != rows.Count || order.Any(key => key is null || !byId.ContainsKey(key)) ||
            order.Distinct(StringComparer.Ordinal).Count() != rows.Count)
            throw new InvalidDataException("Invalid checkpoint declaration order.");
        return order.Select(key => byId[key]).ToArray();
    }
}