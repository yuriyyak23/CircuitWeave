using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

public sealed record TemporalBinding(string LogicalOperationId, string PhysicalOperationId,
    string FunctionalUnitId, int IssuePhase, string SlotRegister, ImmutableArray<string> Operands,
    HwSourceOrigin? Origin)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LogicalOpcode { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DecodedValue { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int InvertedOperands { get; internal init; }
}

public sealed record TemporalArchitecture(string SourceDesignDigest, string Opcode,
    HwTimingContract Timing, ImmutableArray<TemporalBinding> Bindings)
{
    // Legacy publication schemas are closed. Expose this only on explicit
    // structural reports and to SDK consumers of the materialized architecture.
    [System.Text.Json.Serialization.JsonIgnore]
    public CircuitWeave.Frontend.FunctionalUnitReservation SlotReservation => TemporalAllocation.SlotUnit;
}

/// <summary>One enabled edge captures inputs, N issue operations, one commits all state.</summary>
internal static class TemporalHardwareMaterializer
{
    internal static (HwDesign Design, TemporalArchitecture Architecture) Build(
        HwValidatedDesign source, string opcode, CancellationToken token)
    {
        HwDesign design = source.Design;
        HwModule module = design.Modules.Single();
        HwRegisterNode[] registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        if (design.Toolchain.HardwareLanguageProfile is not
                ("hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset) ||
            module.Contract is not { Kind: HwModuleKind.Clocked, Reset: { } reset } contract ||
            registers.Length == 0 || registers[0].Enable is not { } enable ||
            registers.Any(r => r.Enable != enable) ||
            module.Ports.Any(p => p.Name == HwClockedProfiles.ValidOutput))
            throw new InvalidDataException("Temporal binding requires a synchronous state transition with one common enable and a free out_valid port.");

        TemporalAllocation.IssuePlan plan = TemporalAllocation.Bind(module, opcode, token);
        ImmutableArray<HwOperationNode> operations = plan.Operations;
        int period = plan.Period;
        HwTimingContract timing = contract.Timing with { LatencyCycles = period, InitiationInterval = period };
        HwBitVectorType bit = new HwBitVectorType(1);
        List<HwNode> nodes = new List<HwNode>();
        Dictionary<string, string> substitutions = new Dictionary<string, string>(StringComparer.Ordinal);
        string unit = TemporalAllocation.SlotUnit.ResourceId;
        static string Phase(int i) => $"cw_phase_{i}";
        string Map(string id) => substitutions.GetValueOrDefault(id, id);
        HwRegisterNode Register(string id, HwBitVectorType type, string next, HwSourceOrigin? origin = null) =>
            new(id, type, registers[0].Clock, next, enable,
                reset with { Value = id == Phase(0) ? "1" : new string('0', type.Width) },
                origin, HwRegisterEnablePolicy.ResetDominatesHold);
        string Hold(string id, int phase, string value, HwBitVectorType type)
        {
            string mux = $"cw_load_{nodes.Count}";
            nodes.Add(new HwMuxNode(mux, Phase(phase), value, id, type));
            return mux;
        }

        for (int i = 0; i < period; i++)
            nodes.Add(Register(Phase(i), bit, Phase((i + period - 1) % period)));
        nodes.Add(Register("cw_done", bit, Phase(period - 1)));
        nodes.Add(new HwOutputDriveNode("cw_valid_drive", HwClockedProfiles.ValidOutput, "cw_done"));

        int sample = 0;
        foreach (HwPortContract? port in module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (port.Direction != HwPortDirection.Input || port.Kind != HwSignalKind.Data)
                continue;
            string id = $"cw_sample_{sample++}";
            substitutions.Add(port.Name, id);
            nodes.Add(Register(id, port.Type, Hold(id, 0, port.Name, port.Type)));
        }

        if (plan.Bindings.Any(binding => binding.InvertedOperands != 0))
            nodes.Add(new HwConstantNode("cw_ones", operations[0].ResultType,
                new string('1', operations[0].ResultType.Width)));
        string Invert(string id, string signal)
        {
            nodes.Add(new HwOperationNode(id, "xor", [signal, "cw_ones"], operations[0].ResultType));
            return id;
        }
        for (int i = 0; i < operations.Length; i++)
        {
            HwOperationNode op = operations[i];
            TemporalBinding binding = plan.Bindings[i];
            string slot = binding.SlotRegister;
            string decoded = binding.InvertedOperands == 0 ? slot : Invert(binding.DecodedValue!, slot);
            substitutions.Add(op.Id, decoded);
            string writeback = Hold(slot, binding.IssuePhase, unit, op.ResultType);
            nodes.Add(Register(slot, op.ResultType, writeback, op.Origin));
        }

        // At the issue edge all earlier slots are stable, including across stalls.
        string Steer(int operand)
        {
            string Input(int phase)
            {
                HwOperationNode operation = operations[phase];
                string input = Map(operation.Operands[operand]);
                return (plan.Bindings[phase].InvertedOperands & (1 << operand)) != 0
                    ? Invert($"cw_encode_{phase + 1}_{operand}", input) : input;
            }
            string value = Input(operations.Length - 1);
            for (int i = operations.Length - 2; i >= 0; i--)
            {
                string id = $"cw_select_{operand}_{i + 1}";
                nodes.Add(new HwMuxNode(id, Phase(i + 1), Input(i),
                    value, operations[i].ResultType));
                value = id;
            }
            return value;
        }
        nodes.Add(new HwOperationNode(unit, plan.PhysicalOpcode, [Steer(0), Steer(1)], operations[0].ResultType));
        HashSet<string> reserved = module.Ports.Select(p => p.Name).Concat(module.Nodes.Select(n => n.Id))
            .ToHashSet(StringComparer.Ordinal);
        if (reserved.Contains(HwClockedProfiles.ValidOutput) ||
            reserved.Any(id => id.StartsWith("cw_", StringComparison.Ordinal)))
            throw new InvalidDataException("Temporal controller names collide with source signals.");

        foreach (HwNode? node in module.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (substitutions.ContainsKey(node.Id)) continue;
            nodes.Add(node switch
            {
                HwOperationNode op => op with { Operands = op.Operands.Select(Map).ToArray() },
                HwMuxNode mux => mux with { Condition = Map(mux.Condition),
                    WhenTrue = Map(mux.WhenTrue), WhenFalse = Map(mux.WhenFalse) },
                HwRomReadNode rom => rom with { Address = Map(rom.Address) },
                HwRegisterNode reg => reg with
                    { NextValue = Hold(reg.Id, period - 1, Map(reg.NextValue), reg.Type) },
                HwConstantNode or HwOutputDriveNode => node,
                _ => throw new InvalidDataException("Unsupported node in temporal transition.")
            });
        }
        HwPortContract[] ports = [.. module.Ports,
            new(HwClockedProfiles.ValidOutput, HwPortDirection.Output, bit, ClockDomain: timing.ClockDomain)];
        HwModule physical = module with
        {
            Ports = ports, Nodes = nodes.ToArray(),
            Contract = contract with { Ports = ports, Timing = timing, Reset = reset with { Value = "" } }
        };
        return (design with
        {
            Modules = [physical], Evidence = [],
            Toolchain = design.Toolchain with { HardwareLanguageProfile = HwClockedProfiles.Temporal }
        }, new(source.CanonicalDigest, opcode, timing, plan.Bindings));
    }
}
