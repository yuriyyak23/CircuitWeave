using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Control witness for one validated candidate. Does not attest RTL or data equivalence.</summary>
public sealed record RamControlBinding(string Schema, RamLoopBound Loop, string RequestSha256,
    string SnapshotSha256, RamArchitectureMetrics Architecture, string HwirSha256, string? RtlSha256,
    string CompareNode, string InductionRegister, string IncrementNode, string CompletionEdge,
    string Clock, string Enable, ImmutableArray<string> SharedUnits)
{
    internal static RamControlBinding Bind(RamLoopBound loop, HwValidatedDesign design, ClockedCandidate candidate,
        string request, string snapshot, RamArchitectureMetrics architecture, RamAllocationPlan? allocation)
    {
        if (candidate.TransactionTiming is not { } timing)
            throw new InvalidDataException("Missing RAM transaction timing.");
        return Derive(loop, design, timing, request, snapshot, candidate.HwirSha256,
            candidate.RtlSha256, architecture, allocation);
    }

    internal static RamControlBinding Derive(RamLoopBound loop, HwValidatedDesign design, TransactionFsmTiming timing,
        string request, string snapshot, string hwir, string? rtl, RamArchitectureMetrics architecture, RamAllocationPlan? allocation)
    {
        static InvalidDataException Invalid() => new("Transaction control differs from the BIR loop witness.");
        if (timing.MaximumEnabledEdges != (allocation?.MaximumEnabledEdges(loop.MaximumEnabledEdges) ?? loop.MaximumEnabledEdges) ||
            design.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.TransactionFsm ||
            design.Design.Modules is not [var module] || architecture.BirSha256 != loop.BirSha256 ||
            architecture.HwirSha256 != hwir || !architecture.MatchesDesign(module) ||
            !HardwareBuildSession.IsSha256(request) || !HardwareBuildSession.IsSha256(snapshot))
            throw Invalid();

        // TransactionFsmValidator already established reset/enable, one-hot edge reductions,
        // complementary guards and registered completion. Match that topology to BIR blocks.
        var nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        int Phase(string block) => phases[block].Phase;
        string Edge(int from, int to) => $"cw_edge_{from}_{to}";
        int Launch(int phase) => allocation?.LaunchPhase(phase) ?? phase;
        var expected = new HashSet<string>(StringComparer.Ordinal) { Edge(0, Launch(Phase(loop.Entry))) };
        foreach (var p in loop.Phases)
        {
            int launch = Launch(p.Phase);
            if (launch == p.Phase) continue;
            foreach (var edge in new[] { Edge(launch, launch + 1), Edge(launch + 1, launch + 2), Edge(launch + 2, p.Phase) })
            {
                if (nodes.GetValueOrDefault(edge) is not HwMuxNode mux ||
                    nodes.GetValueOrDefault(mux.WhenTrue) is not HwConstantNode { BitPattern: "1" })
                    throw Invalid();
                expected.Add(edge);
            }
        }
        var incoming = loop.Phases.ToDictionary(p => p.Phase, _ => new List<int>());
        string? completion = null;
        foreach (var p in loop.Phases)
        {
            if (p.TrueTarget is null)
            {
                completion = Edge(p.Phase, 0);
                expected.Add(completion);
            }
            foreach (string next in new[] { p.TrueTarget, p.FalseTarget }.OfType<string>())
            {
                expected.Add(Edge(p.Phase, Launch(Phase(next))));
                incoming[Phase(next)].Add(p.Phase);
            }
        }
        if (completion is null || !expected.SetEquals(nodes.Keys.Where(id => id.StartsWith("cw_edge_", StringComparison.Ordinal))) ||
            nodes["cw_done"] is not HwRegisterNode done || done.NextValue != completion)
            throw Invalid();
        if (allocation is not null)
        {
            if (!allocation.MatchesLoop(loop) || allocation.Opcode != architecture.SharedOpcode) throw Invalid();
            var plannedUnits = allocation.Units.Select(unit => unit.Id).Order(StringComparer.Ordinal);
            var actualUnits = nodes.Keys.Where(id => id.StartsWith("cw_ram_shared_fu", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
            if (!plannedUnits.SequenceEqual(actualUnits)) throw Invalid();
            if (!RamArchitectureMetrics.MatchesPlan(module, allocation)) throw Invalid();
        }

        int header = Phase(loop.Header), latch = Phase(loop.Latch);
        string trueEdge = Edge(header, Launch(Phase(phases[loop.Header].TrueTarget!)));
        if (nodes[trueEdge] is not HwMuxNode guard ||
            nodes[guard.WhenTrue] is not HwOperationNode { Opcode: "lt_signed", Operands: [var induction, var bound] } compare ||
            nodes[induction] is not HwRegisterNode { Type.Width: 32 })
            throw Invalid();
        bool Constant(string id, int n) => nodes[id] is HwConstantNode { Type.Width: 32 } c &&
            c.BitPattern == Convert.ToString(n, 2).PadLeft(32, '0');
        if (loop.BoundInput is int ordinal)
        {
            string argument = $"cw_arg_{ordinal}";
            bool matches = nodes[bound] switch
            {
                HwOperationNode { Opcode: "bitcast", Operands: [var extended] } =>
                    nodes[extended] is HwOperationNode { Opcode: "zext", Operands: [var value] } &&
                    value == argument && nodes[value] is HwRegisterNode { Type.Width: 8 } &&
                    loop.MaximumIterations == byte.MaxValue,
                HwOperationNode { Opcode: "and", Operands: [var value, var mask] } =>
                    value == argument && nodes[value] is HwRegisterNode { Type.Width: 32, Type.Signedness: HwSignedness.Signed } &&
                    loop.MaximumIterations is > 0 and <= 256 && Constant(mask, loop.MaximumIterations),
                _ => false
            };
            if (!matches) throw Invalid();
        }
        else if (!Constant(bound, loop.MaximumIterations)) throw Invalid();

        // Resolve mux chains only for one known active edge or phase. An unknown
        // predicate must never be treated as false when establishing the bound.
        string Select(string id, string active, bool phase)
        {
            int remaining = nodes.Count;
            while (nodes[id] is HwMuxNode mux)
            {
                if (--remaining < 0 || (phase
                    ? !mux.Condition.StartsWith("cw_pc_", StringComparison.Ordinal) || nodes[mux.Condition] is not HwRegisterNode
                    : !expected.Contains(mux.Condition))) throw Invalid();
                id = mux.Condition == active ? mux.WhenTrue : mux.WhenFalse;
            }
            return id;
        }
        string PhiInput(string id, int from, int to)
        {
            if (nodes[id] is not HwRegisterNode register || !id.StartsWith("cw_phi_", StringComparison.Ordinal))
                throw Invalid();
            return Select(register.NextValue, Edge(from, Launch(to)), false);
        }
        if (!Constant(PhiInput(induction, Phase(loop.Preheader), header), 0)) throw Invalid();
        string increment = PhiInput(induction, latch, header);
        if (nodes[increment] is not HwOperationNode { Opcode: "add", Operands: [var prior, var stride] } ||
            !Constant(Select(stride, $"cw_pc_{latch}", true), 1)) throw Invalid();
        var visited = new HashSet<(int, string)>();
        void CheckCarry(int phase, string id)
        {
            if (phase == header)
            {
                if (id != induction) throw Invalid();
                return;
            }
            if (!visited.Add((phase, id))) return;
            if (incoming[phase].Count == 0) throw Invalid();
            foreach (int from in incoming[phase]) CheckCarry(from, PhiInput(id, from, phase));
        }
        CheckCarry(latch, Select(prior, $"cw_pc_{latch}", true));
        return new("circuitweave.ram-loop-bound/v1", loop, request, snapshot, architecture,
            hwir, rtl, compare.Id, induction, increment, completion,
            timing.ClockPort, timing.EnablePort,
            [.. nodes.Keys.Where(id => id.StartsWith("cw_ram_shared_fu", StringComparison.Ordinal)).Order(StringComparer.Ordinal)]);
    }
}
