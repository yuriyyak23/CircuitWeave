using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

internal static class TransactionFsmValidator
{
    internal static string? Check(HwModule module, CancellationToken token,
        out HwTransactionFsmInterface? transactionInterface)
    {
        transactionInterface = null;
        HwRegisterNode[] regs = module.Nodes.OfType<HwRegisterNode>().ToArray();
        if (regs.FirstOrDefault()?.Enable is not { } enable ||
            regs.Any(r => r.Enable != enable || r.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold))
            return "Transaction FSM requires one shared enable and reset priority.";
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        HwBitVectorType bit = new HwBitVectorType(1);
        HwRegisterNode[] pcs = regs.Where(r => r.Id.StartsWith("cw_pc_", StringComparison.Ordinal)).ToArray();
        if (pcs.Length is < 3 or > 129) return "Invalid transaction FSM state count.";
        Dictionary<string, int> index = Enumerable.Range(0, pcs.Length).ToDictionary(i => $"cw_pc_{i}");
        if (pcs.Any(r => !index.ContainsKey(r.Id) || r.Type != bit ||
            r.Reset?.Value != (r.Id == "cw_pc_0" ? "1" : "0")))
            return "The idle state must own the only reset token.";
        bool Constant(string id, string bits) => nodes.GetValueOrDefault(id) is HwConstantNode c &&
            c.Type == bit && c.BitPattern == bits;
        bool Complement(string first, string second) =>
            nodes.GetValueOrDefault(first) is HwOperationNode { Opcode: "not", Operands: [var input] } &&
            input == second;

        Dictionary<(int From, int To), HwMuxNode> edges = new Dictionary<(int From, int To), HwMuxNode>();
        foreach (HwNode node in module.Nodes.Where(n => n.Id.StartsWith("cw_edge_", StringComparison.Ordinal)))
        {
            token.ThrowIfCancellationRequested();
            string[] parts = node.Id.Split('_');
            if (parts.Length != 4 || !int.TryParse(parts[2], out int from) ||
                !int.TryParse(parts[3], out int to) || from < 0 || from >= pcs.Length ||
                to < 0 || to >= pcs.Length || node.Id != $"cw_edge_{from}_{to}" ||
                node is not HwMuxNode mux || mux.Condition != $"cw_pc_{from}" ||
                mux.ResultType != bit || !Constant(mux.WhenFalse, "0") ||
                !edges.TryAdd((from, to), mux))
                return "A transaction edge must be guarded by its exact source state.";
        }

        foreach (HwRegisterNode? pc in pcs)
        {
            token.ThrowIfCancellationRequested();
            int i = index[pc.Id];
            string[] outgoing = edges.Where(e => e.Key.From == i).Select(e => e.Value.WhenTrue).ToArray();
            if (!(outgoing is [var only] && Constant(only, "1")) &&
                (i == 0 || outgoing is not [var a, var b] || !(Complement(a, b) || Complement(b, a))))
                return "A transaction state requires one unconditional edge or two complementary guards.";
            HashSet<string> incoming = edges.Where(e => e.Key.To == i).Select(e => e.Value.Id).ToHashSet(StringComparer.Ordinal);
            Stack<string> pending = new Stack<string>();
            HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
            pending.Push(pc.NextValue);
            while (pending.TryPop(out string? id))
            {
                if (!visited.Add(id)) return "Transaction PC reduction repeats a node.";
                if (incoming.Remove(id)) continue;
                if (nodes.GetValueOrDefault(id) is not HwOperationNode { Opcode: "or", ResultType: var type,
                    Operands: [var left, var right] } || type != bit)
                    return "The next state must OR its exact incoming edges.";
                pending.Push(left);
                pending.Push(right);
            }
            if (incoming.Count != 0) return "Transaction PC reduction omitted an incoming edge.";
        }

        KeyValuePair<(int From, int To), HwMuxNode>[] exits = edges.Where(e => e.Key.To == 0).ToArray();
        if (exits.Length != 1 || exits[0].Key.From == 0 || !Constant(exits[0].Value.WhenTrue, "1") ||
            edges.Keys.Count(e => e.From == exits[0].Key.From) != 1 ||
            nodes.GetValueOrDefault("cw_done") is not HwRegisterNode { Type: var doneType, Reset.Value: "0" } done ||
            doneType != bit || done.NextValue != exits[0].Value.Id)
            return "Completion must come from the unique terminal edge into idle.";
        if (module.Ports.Count(p => p.Name == HwClockedProfiles.ValidOutput && p.Direction == HwPortDirection.Output &&
                p.Kind == HwSignalKind.Data && p.Type == bit) != 1 ||
            module.Nodes.OfType<HwOutputDriveNode>().Count(d =>
                d.OutputPort == HwClockedProfiles.ValidOutput && d.Value == done.Id) != 1)
            return "out_valid must be driven by the completion register.";
        foreach (HwOutputDriveNode? drive in module.Nodes.OfType<HwOutputDriveNode>().Where(d => d.OutputPort != HwClockedProfiles.ValidOutput))
            if (nodes.GetValueOrDefault(drive.Value) is not HwRegisterNode output ||
                nodes.GetValueOrDefault(output.NextValue) is not HwMuxNode mux ||
                mux.Condition != done.NextValue || mux.WhenFalse != output.Id)
                return "Transaction result must hold until the terminal edge.";

        string clock = regs[0].Clock;
        if (module.Ports.Count(p => p.Name == clock && p.Direction == HwPortDirection.Input &&
                p.Kind == HwSignalKind.Clock && p.Type == bit) != 1 ||
            module.Ports.Count(p => p.Name == enable && p.Direction == HwPortDirection.Input &&
                p.Kind == HwSignalKind.Data && p.Type == bit) != 1)
            return "Transaction clock and enable must each bind to one explicit input port.";

        // The graph establishes only a structural lower bound: branch predicates may
        // take any supported value at runtime. Count the launch edge and the unique
        // terminal-to-idle edge, and reject a declared bound shorter than that path.
        int launch = edges.Keys.Single(e => e.From == 0).To;
        int terminal = exits[0].Key.From;
        Dictionary<int, int> distance = new Dictionary<int, int> { [launch] = 1 };
        Queue<int> queue = new Queue<int>();
        queue.Enqueue(launch);
        while (queue.TryDequeue(out int current))
        {
            token.ThrowIfCancellationRequested();
            foreach (int next in edges.Keys.Where(e => e.From == current).Select(e => e.To))
            {
                if (distance.ContainsKey(next)) continue;
                distance.Add(next, distance[current] + 1);
                queue.Enqueue(next);
            }
        }
        if (!distance.TryGetValue(terminal, out int terminalDistance))
            return "The terminal completion state is unreachable from the idle launch state.";
        int minimumEnabledEdges = checked(terminalDistance + 1);
        int maximumEnabledEdges = module.Contract!.Timing.LatencyCycles;
        if (minimumEnabledEdges > maximumEnabledEdges)
            return "The minimum structural completion path exceeds the declared maximum enabled-edge bound.";

        transactionInterface = new HwTransactionFsmInterface(minimumEnabledEdges,
            maximumEnabledEdges, clock, enable, HwClockedProfiles.ValidOutput);
        return null;
    }
}
