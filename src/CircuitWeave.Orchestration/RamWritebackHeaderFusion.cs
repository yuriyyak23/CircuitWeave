using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

internal sealed class RamFoldedNodeBudgetException()
    : Exception("Folded-header lowering exceeds the HWIR validation node limit.");

/// <summary>Fuse a checked scalar loop header into the preceding latch edge.</summary>
internal static class RamWritebackHeaderFusion
{
    internal static HwValidationResult Lower(HwValidatedDesign pendingImage,
        RamWritebackSchedule.VerifiedHeaderFusionPlacement placement, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(placement);
        RamWritebackPlan plan = placement.Plan;
        RamWritebackScheduleCertificate certificate = placement.Certificate;
        static InvalidDataException Invalid() => new("Unsupported RAM header-fusion HWIR or phase transfer.");
        if (pendingImage.Design.Modules is not [var module] || module.Instances.Count != 0)
            throw Invalid();
        const int latchBranchEdges = 2;
        int generatedNodeBudget = FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances -
            module.Nodes.Count - latchBranchEdges;
        static RamFoldedNodeBudgetException NodeBudgetExceeded() => new();
        if (generatedNodeBudget < 1)
            throw NodeBudgetExceeded();
        Dictionary<string, HwNode> original = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        RamLoopBound loop = placement.Loop;
        RamPhaseBranch[] branches = placement.Branches.Where(b => b.HeaderFusionEligible).ToArray();
        if (branches is not [var branch] || branch.Phase != plan.HeaderPhase ||
            loop.Phases.Single(p => p.Block == loop.Header).Phase != plan.HeaderPhase ||
            loop.Phases.Single(p => p.Block == loop.Latch).Phase != plan.LatchPhase)
            throw Invalid();
        int header = plan.HeaderPhase, latch = plan.LatchPhase;
        int preheader = loop.Phases.Single(p => p.Block == loop.Preheader).Phase;
        int yes = branch.TruePhase, no = branch.FalsePhase;
        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        if (new[] { header, latch, preheader, yes, no }.Distinct().Count() != 5 ||
            loop.Phases.Single(p => p.Phase == header).TrueTarget != loop.Phases.Single(p => p.Phase == yes).Block ||
            loop.Phases.Single(p => p.Phase == header).FalseTarget != loop.Phases.Single(p => p.Phase == no).Block ||
            loop.Phases.Single(p => p.Phase == latch).TrueTarget != loop.Header ||
            loop.Phases.Single(p => p.Phase == latch).FalseTarget is not null)
            throw Invalid();
        int interval = certificate.InitiationInterval;
        var offsets = RamWritebackSchedule.PeriodicOffsets(loop, token, allowBalanced: true);
        if (offsets[loop.Latch] != interval) throw Invalid();
        bool balancedBody = offsets.Count > interval + 1;
        Dictionary<string, int> placements = new(StringComparer.Ordinal);
        HashSet<int> body = new();
        foreach (var (block, offset) in offsets)
        {
            token.ThrowIfCancellationRequested();
            int phase = phases[block].Phase;
            if (phase != header) body.Add(phase);
            int cycle = phase == header ? interval - 1 : offset - 1;
            if (cycle < 0 || cycle >= interval ||
                !placements.TryAdd(FormattableString.Invariant($"phase:{phase}"), cycle))
                throw Invalid();
        }
        foreach (ScheduleAssignment assignment in certificate.Schedule.Assignments)
        {
            token.ThrowIfCancellationRequested();
            if (assignment.OperationId.StartsWith("phase:", StringComparison.Ordinal) &&
                (!placements.Remove(assignment.OperationId, out int cycle) || assignment.StartCycle != cycle ||
                 assignment.ResourceId is not null || assignment.ResourceInstance is not null))
                throw Invalid();
        }
        if (placements.Count != 0) throw Invalid();

        HwBitVectorType bit = new HwBitVectorType(1);
        static string Edge(int from, int to) => FormattableString.Invariant($"cw_edge_{from}_{to}");
        static string Pc(int phase) => FormattableString.Invariant($"cw_pc_{phase}");
        HwMuxNode ReadEdge(int from, int to)
        {
            if (original.GetValueOrDefault(Edge(from, to)) is not HwMuxNode e ||
                e.Condition != Pc(from) || e.ResultType != bit ||
                original.GetValueOrDefault(e.WhenFalse) is not HwConstantNode { BitPattern: "0" } z || z.Type != bit)
                throw Invalid();
            return e;
        }
        HwMuxNode taken = ReadEdge(header, yes);
        HwMuxNode other = ReadEdge(header, no);
        HwMuxNode back = ReadEdge(latch, header);
        _ = ReadEdge(preheader, header);
        if (original.GetValueOrDefault(other.WhenTrue) is not HwOperationNode
            { Opcode: "not", Operands: [var predicate] } inverse || predicate != taken.WhenTrue ||
            inverse.ResultType != bit ||
            original.GetValueOrDefault(back.WhenTrue) is not HwConstantNode { BitPattern: "1" } one || one.Type != bit)
            throw Invalid();
        if (original.ContainsKey(Edge(latch, yes)) || original.ContainsKey(Edge(latch, no)))
            throw Invalid();

        System.Collections.Immutable.ImmutableArray<RamPhaseTransfer> transfers = placement.Transfers;
        if (transfers.IsDefault) throw Invalid();
        Dictionary<int, HashSet<int>> incoming = loop.Phases.Select(phase => phase.Phase).Prepend(0)
            .ToDictionary(phase => phase, _ => new HashSet<int>());
        HashSet<string> expectedEdges = new HashSet<string>(StringComparer.Ordinal);
        void AdmitEdge(int from, int to)
        {
            if (!incoming[to].Add(from) || !expectedEdges.Add(Edge(from, to))) throw Invalid();
            _ = ReadEdge(from, to);
        }
        AdmitEdge(0, phases[loop.Entry].Phase);
        foreach (RamControlPhase phase in loop.Phases)
        {
            token.ThrowIfCancellationRequested();
            AdmitEdge(phase.Phase, phase.TrueTarget is { } target ? phases[target].Phase : 0);
            if (phase.FalseTarget is { } alternative) AdmitEdge(phase.Phase, phases[alternative].Phase);
        }
        if (!expectedEdges.SetEquals(original.Keys.Where(id => id.StartsWith("cw_edge_", StringComparison.Ordinal))) ||
            !incoming[header].SetEquals([preheader, latch]))
            throw Invalid();

        // A phi must be exactly the original guarded mux chain, with one arm per CFG predecessor.
        string PhiInput(int ordinal, int target, int from)
        {
            if (ordinal < 0 || !incoming.TryGetValue(target, out HashSet<int>? predecessors) || !predecessors.Contains(from))
                throw Invalid();
            string id = FormattableString.Invariant($"cw_phi_{ordinal}");
            if (original.GetValueOrDefault(id) is not HwRegisterNode reg) throw Invalid();
            HashSet<string> required = predecessors.Select(p => Edge(p, target)).ToHashSet(StringComparer.Ordinal);
            string cursor = reg.NextValue;
            string? selected = null;
            while (cursor != id)
            {
                token.ThrowIfCancellationRequested();
                if (original.GetValueOrDefault(cursor) is not HwMuxNode mux ||
                    mux.ResultType != reg.Type || !required.Remove(mux.Condition))
                    throw Invalid();
                if (mux.Condition == Edge(from, target)) selected = mux.WhenTrue;
                cursor = mux.WhenFalse;
            }
            return required.Count == 0 && selected is not null ? selected : throw Invalid();
        }

        if (balancedBody)
        {
            // Only the header is bypassed. All original body mux chains
            // must still match their complete checked predecessor sets.
            HashSet<int> slots = new();
            foreach (var group in transfers.Where(t => t.ConsumerPhase == header || body.Contains(t.ConsumerPhase))
                         .GroupBy(t => (t.ConsumerPhase, t.ArgumentId)))
            {
                token.ThrowIfCancellationRequested();
                int target = group.Key.ConsumerPhase;
                var first = group.First();
                if (first.ArgumentOrdinal is not int ordinal || ordinal < 0 ||
                    !slots.Add(ordinal) || group.Any(t => t.ArgumentOrdinal != ordinal) ||
                    !incoming[target].SetEquals(group.Select(t => t.ProducerPhase))) throw Invalid();
                // PhiInput walks the complete mux chain once per slot.
                _ = PhiInput(ordinal, target, first.ProducerPhase);
            }
        }

        RamPhaseTransfer[] headerTransfers = transfers.Where(t => t.ConsumerPhase == header && t.ProducerPhase == latch).ToArray();
        Dictionary<string, string> substitutions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (RamPhaseTransfer? transfer in headerTransfers)
        {
            token.ThrowIfCancellationRequested();
            if (transfer.ArgumentOrdinal is not int ordinal ||
                !substitutions.TryAdd(FormattableString.Invariant($"cw_phi_{ordinal}"), PhiInput(ordinal, header, latch)))
                throw Invalid();
        }
        HashSet<int?> headerOrdinals = transfers.Where(t => t.ConsumerPhase == header).Select(t => t.ArgumentOrdinal).ToHashSet();
        if (headerOrdinals.Count != substitutions.Count || headerOrdinals.Contains(null)) throw Invalid();

        // Keep the original latch pulse for the initial-entry phi capture and all pending-image logic.
        const string pulse = "cw_wb_header_capture_pulse";
        if (original.ContainsKey(pulse)) throw Invalid();
        string oldEdge = Edge(latch, header);
        string Rename(string id) => id == oldEdge ? pulse : id;
        List<HwNode> result = new List<HwNode>();
        foreach (HwNode node in module.Nodes)
        {
            token.ThrowIfCancellationRequested();
            result.Add(node switch
            {
                HwMuxNode m => m with { Id = Rename(m.Id), Condition = Rename(m.Condition),
                    WhenTrue = Rename(m.WhenTrue), WhenFalse = Rename(m.WhenFalse) },
                HwOperationNode op => op with { Operands = op.Operands.Select(Rename).ToArray() },
                HwRegisterNode r => r with { NextValue = Rename(r.NextValue) },
                HwRomReadNode r => r with { Address = Rename(r.Address) },
                HwOutputDriveNode d when d.Value != oldEdge => d,
                HwConstantNode => node,
                _ => throw Invalid()
            });
        }

        Dictionary<string, string> memo = new Dictionary<string, string>(StringComparer.Ordinal);
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> sharedLogic = new HashSet<string>(StringComparer.Ordinal);
        foreach (RamSharedUnit unit in placement.Allocation.Units)
        {
            token.ThrowIfCancellationRequested();
            sharedLogic.Add(unit.Id);
            foreach (RamUnitUse use in unit.Uses)
            {
                if (use.LeftMux is { } left) sharedLogic.Add(left);
                if (use.RightMux is { } right) sharedLogic.Add(right);
            }
        }
        int sequence = 0;
        string Fresh()
        {
            if (++sequence > generatedNodeBudget) throw NodeBudgetExceeded();
            string id = FormattableString.Invariant($"cw_wb_fused_{sequence}");
            if (original.ContainsKey(id)) throw Invalid();
            return id;
        }
        string Translate(string id, int depth = 0)
        {
            token.ThrowIfCancellationRequested();
            if (depth > 256) throw Invalid();
            if (substitutions.TryGetValue(id, out string? value)) return Rename(value);
            if (sharedLogic.Contains(id)) throw Invalid();
            if (memo.TryGetValue(id, out value)) return value;
            if (!active.Add(id)) throw Invalid();
            string translated;
            switch (original.GetValueOrDefault(id))
            {
                case HwRegisterNode input when input.Type.Signedness is HwSignedness.Signed or HwSignedness.Unsigned:
                    int? sampled = loop.BoundInput is int first && id == FormattableString.Invariant($"cw_arg_{first}")
                        ? first : loop.SecondBoundInput is int second && id == FormattableString.Invariant($"cw_arg_{second}")
                            ? second : null;
                    if (sampled is not int ordinal || !loop.MatchesBoundInput(ordinal, input.Type.Width,
                            input.Type.Signedness == HwSignedness.Signed)) throw Invalid();
                    // The translated comparison must use the same sampled
                    // transaction input on the initial and bypassed headers.
                    if (original.GetValueOrDefault(input.NextValue) is not HwMuxNode sample ||
                        sample.Condition != Pc(0) || sample.WhenFalse != input.Id || sample.ResultType != input.Type ||
                        !module.Ports.Any(p => p.Name == sample.WhenTrue && p.Direction == HwPortDirection.Input &&
                            p.Type == input.Type) ||
                        original.GetValueOrDefault(Pc(latch)) is not HwRegisterNode control ||
                        input.Clock != control.Clock || input.Enable != control.Enable ||
                        input.EnablePolicy != control.EnablePolicy || input.Reset is not { } reset ||
                        control.Reset != (reset with { Value = "0" }) || reset.Value != new string('0', input.Type.Width))
                        throw Invalid();
                    translated = id;
                    break;
                case HwConstantNode:
                    translated = id;
                    break;
                case HwOperationNode op when op.Faults == HwFaultSemantics.None:
                    string[] operands = op.Operands.Select(v => Translate(v, depth + 1)).ToArray();
                    translated = Fresh();
                    result.Add(op with { Id = translated, Operands = operands });
                    break;
                case HwMuxNode mux:
                    string condition = Translate(mux.Condition, depth + 1);
                    string whenTrue = Translate(mux.WhenTrue, depth + 1);
                    string whenFalse = Translate(mux.WhenFalse, depth + 1);
                    translated = Fresh();
                    result.Add(mux with { Id = translated, Condition = condition, WhenTrue = whenTrue, WhenFalse = whenFalse });
                    break;
                default:
                    throw Invalid();
            }
            active.Remove(id);
            memo.Add(id, translated);
            return translated;
        }
        string test = Translate(taken.WhenTrue);
        string notTest = Fresh();
        result.Add(new HwOperationNode(notTest, "not", [test], bit));
        result.Add(new HwMuxNode(Edge(latch, yes), Pc(latch), test, back.WhenFalse, bit));
        result.Add(new HwMuxNode(Edge(latch, no), Pc(latch), notTest, back.WhenFalse, bit));

        RamPhaseTransfer[] successorTransfers = transfers.Where(t => t.ProducerPhase == header &&
            (t.ConsumerPhase == yes || t.ConsumerPhase == no)).ToArray();
        foreach (RamPhaseTransfer? transfer in successorTransfers)
        {
            token.ThrowIfCancellationRequested();
            if (transfer.ArgumentOrdinal is not int ordinal) throw Invalid();
            string id = FormattableString.Invariant($"cw_phi_{ordinal}");
            if (original.GetValueOrDefault(id) is not HwRegisterNode reg) throw Invalid();
            string headerValue = PhiInput(ordinal, transfer.ConsumerPhase, header);
            string translated = Translate(headerValue);
            string mux = Fresh();
            result.Add(new HwMuxNode(mux, Edge(latch, transfer.ConsumerPhase), translated, Rename(reg.NextValue), reg.Type));
            int index = result.FindIndex(n => n.Id == id);
            if (index < 0 || result[index] is not HwRegisterNode updated) throw Invalid();
            result[index] = updated with { NextValue = mux };
        }

        // Rebuild only affected state reductions using the exact new incoming edge set.
        foreach (int target in new[] { header, yes, no })
        {
            List<string> edgeIds = incoming[target].Select(from => Edge(from, target))
                .Where(id => id != oldEdge)
                .Order(StringComparer.Ordinal).ToList();
            if (target != header) edgeIds.Add(Edge(latch, target));
            if (edgeIds.Count == 0 || original.GetValueOrDefault(Pc(target)) is not HwRegisterNode pc) throw Invalid();
            string next = edgeIds[0];
            foreach (string edge in edgeIds.Skip(1))
            {
                string join = Fresh();
                result.Add(new HwOperationNode(join, "or", [next, edge], bit));
                next = join;
            }
            int index = result.FindIndex(n => n.Id == pc.Id);
            if (index < 0) throw Invalid();
            result[index] = pc with { NextValue = next };
        }
        return new FailClosedHardwareIrValidator().Validate(pendingImage.Design with
        {
            Modules = [module with { Nodes = result.ToArray() }],
            Evidence = []
        }, token);
    }
}
