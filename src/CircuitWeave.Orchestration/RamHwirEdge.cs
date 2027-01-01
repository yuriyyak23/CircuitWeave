using CircuitWeave.HWIR;
using CircuitWeave.Verification;

namespace CircuitWeave.Orchestration;

/// <summary>Lazy two-state evaluation of one RAM HWIR edge against a fixed pre-edge register file.</summary>
public sealed class RamHwirEdge
{
    private readonly IReadOnlyDictionary<string, HwNode> nodes;
    private readonly Dictionary<string, HwScalarValue> values;
    private readonly CancellationToken token;

    public RamHwirEdge(IReadOnlyDictionary<string, HwNode> nodes,
        IReadOnlyDictionary<string, HwScalarValue> state, IReadOnlyDictionary<string, HwScalarValue> inputs,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(inputs);
        this.nodes = nodes;
        this.token = token;
        values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal);
        foreach (var (id, value) in state) values.Add(id, value);
        foreach (var (id, value) in inputs) values.Add(id, value);
    }

    public HwScalarValue Read(string id) => Read(id, 0);

    private HwScalarValue Read(string id, int depth)
    {
        if (values.TryGetValue(id, out HwScalarValue? value)) return value;
        token.ThrowIfCancellationRequested();
        if (depth > 512) throw new InvalidDataException("RAM expression depth limit exceeded.");
        value = nodes[id] switch
        {
            HwConstantNode c => new(c.Type, Convert.ToUInt64(c.BitPattern, 2)),
            HwMuxNode mux => Read(Read(mux.Condition, depth + 1).Bits.IsZero ?
                mux.WhenFalse : mux.WhenTrue, depth + 1),
            HwOperationNode op => HwScalarReferenceEvaluator.Evaluate(op,
                op.Operands.Select(w => Read(w, depth + 1)).ToArray()),
            _ => throw new InvalidDataException("Unsupported transaction wire " + id)
        };
        values.Add(id, value);
        return value;
    }

    /// <summary>Evaluate all next values against the same pre-edge state.</summary>
    public Dictionary<string, HwScalarValue> Next(IEnumerable<HwRegisterNode> registers) =>
        registers.ToDictionary(r => r.Id, r => Read(r.NextValue), StringComparer.Ordinal);
}
