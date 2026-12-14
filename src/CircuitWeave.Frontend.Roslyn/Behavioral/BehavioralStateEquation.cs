namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// The pure SSA value graph supplies mutually exclusive return sites for one edge commit.
internal sealed record BehavioralReadState(string State, int Version, string Value,
    BehavioralScalarType Type, BehavioralOrigin Origin);
internal sealed record BehavioralWriteState(string State, int Version, BehavioralScalarType Type,
    IReadOnlyList<BehavioralFunctionResultSelector> Incoming);
internal sealed record BehavioralStateEquation(BehavioralFunctionBoundary Function,
    IReadOnlyList<BehavioralReadState> Reads, BehavioralWriteState Write)
{
    internal static BehavioralStateEquation? Bind(BehavioralFunctionBoundary function,
        string[] parameters, IReadOnlySet<string> states, string destination)
    {
        if (function.Body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure ||
            function.Results is not [var result] || parameters.Length != function.Parameters.Count ||
            !states.Contains(destination) || function.Selectors.Count == 0) return null;
        int target = Array.IndexOf(parameters, destination);
        if (target < 0 || function.Parameters[target].Type != result.Type) return null;
        var reads = new List<BehavioralReadState>();
        foreach (var block in function.Body.Blocks)
        {
            foreach (var instruction in block.Instructions)
            {
                if (instruction.Opcode != BehavioralOpcode.Argument) continue;
                if (instruction.ArgumentOrdinal is not int ordinal || (uint)ordinal >= (uint)parameters.Length ||
                    instruction.Type != function.Parameters[ordinal].Type) return null;
                if (states.Contains(parameters[ordinal]))
                    reads.Add(new(parameters[ordinal], 0, instruction.Result, instruction.Type, instruction.Origin));
            }
            if (block.TerminatorKind != BehavioralTerminatorKind.Return) continue;
            if (block.ReturnValues is not [var value] || function.Selectors.Count(s =>
                s.ResultOrdinal == 0 && s.BlockId == (function.Body.Blocks.Count == 1 ? null : block.Id) &&
                s.Value == value) != 1) return null;
        }
        if (function.Selectors.Count != function.Body.Blocks.Count(b =>
            b.TerminatorKind == BehavioralTerminatorKind.Return)) return null;
        return new(function, reads.AsReadOnly(), new(destination, 1, result.Type,
            Array.AsReadOnly(function.Selectors.ToArray())));
    }
}
