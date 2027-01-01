using System.Text.Json;

namespace CircuitWeave.Cli;

internal sealed record ClockedParityRegister(string OutputPort, int Width, string ResetBits, string EnablePort);

/// <summary>Checks post-rising-edge samples against the kernel owner's independent expectations.</summary>
internal static class ClockedParityEdges
{
    private const int MaxEdges = 4096;

    public static int Compare(JsonElement expected, JsonElement native, JsonElement circt,
        string clockPort, string resetPort, IReadOnlyDictionary<string, int> inputWidths,
        IReadOnlyList<ClockedParityRegister> registers)
    {
        var reference = Validate(expected, clockPort, resetPort, inputWidths, registers);
        var outputs = registers.ToDictionary(r => r.OutputPort, r => r.Width, StringComparer.Ordinal);
        void Check(string backend, JsonElement observations)
        {
            if (observations.ValueKind != JsonValueKind.Array || observations.GetArrayLength() != reference.Count)
                throw new InvalidDataException($"FG14-CLOCKED-EDGES: Incorrect {backend} edge count.");
            int index = 0;
            foreach (var edge in observations.EnumerateArray())
            {
                var sample = ReadEdge(edge, inputWidths, outputs);
                foreach (var (name, bits) in reference[index].Inputs)
                    if (sample.Inputs[name] != bits)
                        throw new InvalidDataException($"FG14-CLOCKED-EDGES: {backend} edge {index}, input {name} differs.");
                foreach (var (name, bits) in reference[index].Outputs)
                    if (sample.Outputs[name] != bits)
                        throw new InvalidDataException($"FG14-CLOCKED-EDGES: {backend} edge {index}, output {name} differs.");
                index++;
            }
        }
        Check("native", native);
        Check("circt", circt);
        return reference.Count;
    }

    internal sealed record Edge(Dictionary<string, string> Inputs, Dictionary<string, string> Outputs);

    internal static IReadOnlyList<Edge> Validate(JsonElement expected, string clockPort, string resetPort,
        IReadOnlyDictionary<string, int> inputWidths, IReadOnlyList<ClockedParityRegister> registers)
    {
        static InvalidDataException Refuse(string reason) => new("FG14-CLOCKED-EDGES: " + reason);

        if (string.IsNullOrWhiteSpace(clockPort) || string.IsNullOrWhiteSpace(resetPort) || clockPort == resetPort ||
            inputWidths.Count is < 2 or > 63 || inputWidths.ContainsKey(clockPort) ||
            !inputWidths.TryGetValue(resetPort, out int resetWidth) || resetWidth != 1 ||
            inputWidths.Any(p => string.IsNullOrWhiteSpace(p.Key) || p.Value is < 1 or > 64) ||
            registers.Count is < 1 or > 17 ||
            registers.Select(r => r.OutputPort).Distinct(StringComparer.Ordinal).Count() != registers.Count ||
            registers.Any(r => string.IsNullOrWhiteSpace(r.OutputPort) || r.OutputPort == clockPort ||
                inputWidths.ContainsKey(r.OutputPort) || r.Width is < 1 or > 64 ||
                !IsBits(r.ResetBits, r.Width) || r.EnablePort == resetPort ||
                !inputWidths.TryGetValue(r.EnablePort, out int width) || width != 1))
            throw Refuse("Unsupported clock, reset, enable or registered output interface.");

        int count = expected.ValueKind == JsonValueKind.Array ? expected.GetArrayLength() : 0;
        if (count is < 5 or > MaxEdges)
            throw Refuse("Expected 5–4096 rising edges.");

        var outputs = registers.ToDictionary(r => r.OutputPort, r => r.Width, StringComparer.Ordinal);
        Dictionary<string, string>? previous = null;
        Dictionary<string, string>? previousInputs = null;
        var coverage = registers.ToDictionary(r => r.OutputPort, _ => 0, StringComparer.Ordinal);
        bool IsDataPort(string port) => port != resetPort && !registers.Any(r => r.EnablePort == port);
        bool hasDataPorts = inputWidths.Keys.Any(IsDataPort);
        var samples = new List<Edge>(count);
        foreach (var expectedEdge in expected.EnumerateArray())
        {
            int edge = samples.Count;
            var reference = ReadEdge(expectedEdge, inputWidths, outputs);
            samples.Add(reference);
            if (edge == 0 && reference.Inputs[resetPort] != "1")
                throw Refuse("The first edge must establish the reset state.");
            foreach (var register in registers)
            {
                string output = register.OutputPort;
                string value = reference.Outputs[output];
                bool reset = reference.Inputs[resetPort] == "1";
                bool enabled = reference.Inputs[register.EnablePort] == "1";
                if (reset && value != register.ResetBits)
                    throw Refuse($"Edge {edge}: output {output} violates reset priority.");
                if (!reset && !enabled && (previous is null || value != previous[output]))
                    throw Refuse($"Edge {edge}: output {output} violates hold.");
                // Require reset with enable, a changed load, hold, reset while disabled,
                // and a subsequent changed load for at least one Q.
                int stage = coverage[output];
                if (stage == 0 && reset && enabled) stage = 1;
                else if (stage == 1 && !reset && enabled && value != register.ResetBits) stage = 2;
                else if (stage == 2 && !reset && !enabled && previousInputs is not null &&
                    (!hasDataPorts || inputWidths.Keys.Any(p => IsDataPort(p) &&
                        previousInputs[p] != reference.Inputs[p]))) stage = 3;
                else if (stage == 3 && reset && !enabled && previous is not null && previous[output] != register.ResetBits) stage = 4;
                else if (stage == 4 && !reset && enabled && value != register.ResetBits) stage = 5;
                coverage[output] = stage;
            }
            previous = reference.Outputs;
            previousInputs = reference.Inputs;
        }
        if (!coverage.Values.Contains(5))
            throw Refuse("A changing output must cover reset priority, load, hold, disabled reset and reload.");
        return samples;
    }

    private static bool IsBits(string? value, int width) =>
        value is not null && value.Length == width && value.All(bit => bit is '0' or '1');

    private static Edge ReadEdge(
        JsonElement edge, IReadOnlyDictionary<string, int> inputWidths, IReadOnlyDictionary<string, int> outputWidths)
    {
        if (edge.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("FG14-CLOCKED-EDGES: An edge must be an object.");
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in edge.EnumerateObject())
            if (!fields.TryAdd(property.Name, property.Value))
                throw new InvalidDataException("FG14-CLOCKED-EDGES: Duplicate edge field.");
        if (fields.Count != 2 || !fields.TryGetValue("inputs", out var inputs) || !fields.TryGetValue("outputs", out var outputs))
            throw new InvalidDataException("FG14-CLOCKED-EDGES: Exactly inputs and outputs are required.");
        return new(ReadPorts(inputs, inputWidths), ReadPorts(outputs, outputWidths));
    }

    private static Dictionary<string, string> ReadPorts(JsonElement ports, IReadOnlyDictionary<string, int> widths)
    {
        if (ports.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("FG14-CLOCKED-EDGES: Port values must be an object.");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var port in ports.EnumerateObject())
        {
            if (!widths.TryGetValue(port.Name, out int width) || port.Value.ValueKind != JsonValueKind.String ||
                !IsBits(port.Value.GetString(), width) || !result.TryAdd(port.Name, port.Value.GetString()!))
                throw new InvalidDataException("FG14-CLOCKED-EDGES: Unknown, duplicate or mistyped port value.");
        }
        if (result.Count != widths.Count)
            throw new InvalidDataException("FG14-CLOCKED-EDGES: Missing port value.");
        return result;
    }
}
