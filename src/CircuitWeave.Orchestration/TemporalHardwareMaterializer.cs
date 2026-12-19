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
        var design = source.Design;
        var module = design.Modules.Single();
        var registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        if (design.Toolchain.HardwareLanguageProfile is not
                ("hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset) ||
            module.Contract is not { Kind: HwModuleKind.Clocked, Reset: { } reset } contract ||
            registers.Length == 0 || registers[0].Enable is not { } enable ||
            registers.Any(r => r.Enable != enable) ||
            module.Ports.Any(p => p.Name == HwClockedProfiles.ValidOutput))
            throw new InvalidDataException("Temporal binding requires a synchronous state transition with one common enable and a free out_valid port.");

        var operations = TemporalAllocation.Bind(module, opcode, token);
        int period = operations.Length + 2;
        var timing = contract.Timing with { LatencyCycles = period, InitiationInterval = period };
        var bit = new HwBitVectorType(1);
        var nodes = new List<HwNode>();
        var substitutions = new Dictionary<string, string>(StringComparer.Ordinal);
        var bindings = ImmutableArray.CreateBuilder<TemporalBinding>(operations.Length);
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
        foreach (var port in module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (port.Direction != HwPortDirection.Input || port.Kind != HwSignalKind.Data)
                continue;
            string id = $"cw_sample_{sample++}";
            substitutions.Add(port.Name, id);
            nodes.Add(Register(id, port.Type, Hold(id, 0, port.Name, port.Type)));
        }

        // De Morgan encoding shares AND/OR. Two's complement shares add/sub
        // using a widened sum so the carry-in is represented explicitly.
        bool logicSharing = opcode == TemporalAllocation.SharedLogic;
        bool arithmeticSharing = opcode == TemporalAllocation.SharedArithmetic;
        bool mixed = logicSharing || arithmeticSharing;
        if (mixed)
            nodes.Add(new HwConstantNode("cw_ones", operations[0].ResultType,
                new string('1', operations[0].ResultType.Width)));
        string Invert(string id, string signal)
        {
            nodes.Add(new HwOperationNode(id, "xor", [signal, "cw_ones"], operations[0].ResultType));
            return id;
        }
        for (int i = 0; i < operations.Length; i++)
        {
            var op = operations[i];
            string slot = $"cw_slot_{i + 1}";
            string decoded = mixed && (logicSharing ? op.Opcode == "or" : op.Opcode == "sub")
                ? Invert($"cw_decode_{i + 1}", slot) : slot;
            substitutions.Add(op.Id, decoded);
            string writeback = Hold(slot, i + 1, unit, op.ResultType);
            nodes.Add(Register(slot, op.ResultType, writeback, op.Origin));
            bindings.Add(new(op.Id, unit, unit, i + 1, slot, [.. op.Operands], op.Origin)
                { LogicalOpcode = mixed ? op.Opcode : null, DecodedValue = mixed ? decoded : null });
        }

        // At the issue edge all earlier slots are stable, including across stalls.
        string Steer(int operand)
        {
            string Input(int phase)
            {
                var operation = operations[phase];
                string input = Map(operation.Operands[operand]);
                return logicSharing && operation.Opcode == "or"
                    ? Invert($"cw_encode_{phase + 1}_{operand}", input)
                    : arithmeticSharing && operation.Opcode == "sub" && operand == 1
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
        if (arithmeticSharing)
        {
            var wide = new HwBitVectorType(checked(operations[0].ResultType.Width + 1), operations[0].ResultType.Signedness);
            nodes.Add(new HwConstantNode("cw_carry", wide, new string('0', wide.Width - 1) + "1"));
            nodes.Add(new HwOperationNode("cw_widen_left", "concat", ["0", Steer(0)], wide));
            nodes.Add(new HwOperationNode("cw_widen_right", "concat", ["0", Steer(1)], wide));
            nodes.Add(new HwOperationNode("cw_widen_carry", "concat", ["0", "cw_carry"], wide));
            nodes.Add(new HwOperationNode("cw_shared_sum", "add", ["cw_widen_left", "cw_widen_right"], wide));
            nodes.Add(new HwOperationNode(unit, "slice", ["cw_shared_sum"], operations[0].ResultType));
        }
        else nodes.Add(new HwOperationNode(unit, mixed ? "and" : opcode, [Steer(0), Steer(1)], operations[0].ResultType));
        var reserved = module.Ports.Select(p => p.Name).Concat(module.Nodes.Select(n => n.Id))
            .ToHashSet(StringComparer.Ordinal);
        if (reserved.Contains(HwClockedProfiles.ValidOutput) ||
            reserved.Any(id => id.StartsWith("cw_", StringComparison.Ordinal)))
            throw new InvalidDataException("Temporal controller names collide with source signals.");

        foreach (var node in module.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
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
        var physical = module with
        {
            Ports = ports, Nodes = nodes.ToArray(),
            Contract = contract with { Ports = ports, Timing = timing, Reset = reset with { Value = "" } }
        };
        return (design with
        {
            Modules = [physical], Evidence = [],
            Toolchain = design.Toolchain with { HardwareLanguageProfile = HwClockedProfiles.Temporal }
        }, new(source.CanonicalDigest, opcode, timing, bindings.MoveToImmutable()));
    }
}
