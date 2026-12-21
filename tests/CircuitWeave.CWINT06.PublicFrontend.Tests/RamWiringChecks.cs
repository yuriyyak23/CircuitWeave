using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;

internal static class RamWiringChecks
{
    public static void Run()
    {
        foreach (int width in new[] { 32, 64 })
        foreach (bool signed in new[] { false, true })
        {
            var type = new HwBitVectorType(width, signed ? HwSignedness.Signed : HwSignedness.Unsigned);
            var reset = new HwResetContract("reset", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0");
            var plan = new RamAllocationPlan(new string('a', 64), "mul3",
                [new("A", 1, "B", null), new("B", 2, "A", null)], [new("bank", 0, 2)],
                [new("cw_ram_shared_fu", width, signed,
                    [new("v1", "first", 1, "x", "y", null, null, ["join"]),
                     new("v2", "second", 2, "y", "z", "cw_ram_share_operand_0_1", "cw_ram_share_operand_1_1", ["join"])],
                    "mul", new(3, 3, 4))]);
            List<HwNode> nodes =
            [
                new HwWireNode("x", type),
                new HwWireNode("y", type),
                new HwWireNode("z", type),
                new HwOperationNode("first", "mul", ["x", "y"], type),
                new HwOperationNode("second", "mul", ["y", "z"], type),
                new HwMuxNode("join", "cw_pc_1", "first", "second", type),
                new HwRegisterNode("sink", type, "clk", "join", "enable", reset)
            ];
            for (int i = 0; i <= plan.PhysicalPhaseCount(); i++)
                nodes.Add(new HwRegisterNode($"cw_pc_{i}", new(1), "clk", $"cw_pc_{i}", "en",
                    reset with { Value = i == 0 ? "1" : "0" }));
            for (int i = 0; i < 2; i++)
                nodes.Add(new HwRegisterNode($"cw_mem_0_{i}", new(8), "clk", $"cw_mem_0_{i}", "en", reset));
            var original = nodes.ToDictionary(n => n.Id);
            RamFsmTemporalAllocation.Apply(nodes, plan, "clk", "enable", reset, default);
            RamFsmTemporalAllocation.VerifyBindings(original, nodes, plan, default);
            bool Matches(IEnumerable<HwNode> graph) =>
                RamArchitectureMetrics.MatchesPlan(new("m", "m", [], graph.ToArray(), []), plan);
            if (!Matches(nodes)) throw new Exception("Valid split product rejected for width=" + width +
                ", signed=" + signed + ", phases=" + plan.PhysicalPhaseCount() +
                ", units=" + plan.Units.Length +
                ", nodes=" + string.Join(";", nodes.Select(n => n.Id + ":" + n.GetType().Name)));
            foreach (var node in nodes)
            {
                HwNode? mutant = node switch
                {
                    HwMuxNode { Id: "cw_ram_share_operand_0_1" } m => m with { WhenTrue = "z" },
                    HwMuxNode { Id: "cw_ram_share_operand_1_1" } m => m with { WhenFalse = "x" },
                    HwOperationNode { Id: "cw_ram_mul_stage_lhs_bits" } op =>
                        op with { Operands = ["cw_ram_share_operand_1_1"] },
                    HwRegisterNode { Id: "sink" } r => r with { NextValue = "cw_ram_mul_result" },
                    HwMuxNode { Id: "join" } m => m with { Condition = "cw_pc_2" },
                    HwOperationNode { Id: "cw_ram_mul_stage_sum" } op =>
                        op with { Operands = ["cw_ram_mul_stage_partial", "cw_ram_mul_stage_partial"] },
                    _ => null
                };
                if (mutant is null) continue;
                var changed = nodes.Select(n => n.Id == mutant.Id ? mutant : n).ToArray();
                if (node.Id == "cw_ram_mul_stage_sum")
                {
                    if (Matches(changed)) throw new Exception("Changed partial product accepted.");
                    continue;
                }
                try { RamFsmTemporalAllocation.VerifyBindings(original, changed, plan, default); }
                catch (InvalidDataException) { continue; }
                throw new Exception($"Changed binding accepted at {node.Id}.");
            }
        }
    }
}
