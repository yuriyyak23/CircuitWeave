using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>A typed SSA producer/consumer dependency after transparent value aliases are resolved.</summary>
internal sealed record BehavioralScalarDefUseEdge(string ProducerValue, string ConsumerValue);

/// <summary>
/// Derives value dependencies from validated, ordered scalar SSA without treating inputs as operations.
/// Operation signatures and type compatibility remain the responsibility of the BIR validator.
/// </summary>
internal static class BehavioralScalarDefUseProjector
{
    public static ImmutableArray<BehavioralScalarDefUseEdge> Project(
        IReadOnlyList<BehavioralInstruction> instructions)
    {
        ArgumentNullException.ThrowIfNull(instructions);
        Dictionary<string, string> canonicalValues = new(StringComparer.Ordinal);
        Dictionary<string, string> operationProducers = new(StringComparer.Ordinal);
        HashSet<string> declaredValues = new(StringComparer.Ordinal);
        List<BehavioralScalarDefUseEdge> edges = [];
        HashSet<(string Producer, string Consumer)> edgeKeys = [];

        foreach (BehavioralInstruction instruction in instructions)
        {
            if (instruction is null || string.IsNullOrWhiteSpace(instruction.Result) || instruction.Type is null ||
                instruction.Operands is null || !declaredValues.Add(instruction.Result))
                throw new InvalidDataException("Scalar SSA result/type is missing or the result is duplicated.");

            string[] canonicalOperands = new string[instruction.Operands.Count];
            for (int operandIndex = 0; operandIndex < instruction.Operands.Count; operandIndex++)
            {
                string operand = instruction.Operands[operandIndex];
                if (string.IsNullOrWhiteSpace(operand) || !canonicalValues.TryGetValue(operand, out string? canonical))
                    throw new InvalidDataException("Scalar SSA operand is undefined or does not dominate its use.");
                canonicalOperands[operandIndex] = canonical;
            }

            if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus)
            {
                if (canonicalOperands.Length != 1)
                    throw new InvalidDataException("A transparent scalar SSA alias must have exactly one operand.");
                canonicalValues.Add(instruction.Result, canonicalOperands[0]);
                continue;
            }

            canonicalValues.Add(instruction.Result, instruction.Result);
            if (instruction.Opcode is BehavioralOpcode.Argument or BehavioralOpcode.Constant)
                continue;

            foreach (string canonicalOperand in canonicalOperands)
                if (operationProducers.TryGetValue(canonicalOperand, out string? producer) &&
                    edgeKeys.Add((producer, instruction.Result)))
                    edges.Add(new(producer, instruction.Result));

            operationProducers.Add(instruction.Result, instruction.Result);
        }

        return edges.ToImmutableArray();
    }
}
