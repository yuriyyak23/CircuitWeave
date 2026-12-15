using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

/// <summary>A structural plan, without timing admission. A boundary is the edge after its zero-based cycle.</summary>
public sealed record ScheduledRegisterV1(string SourceValue, int Boundary, HwRegisterNode Register);
public sealed record ScheduledDatapathV1(string ProblemDigest, int LatencyCycles,
    ImmutableArray<HwOperationNode> Operations, ImmutableArray<HwConstantNode> Constants,
    ImmutableArray<ScheduledRegisterV1> Registers, HwOutputDriveNode Output,
    ImmutableDictionary<string, int> OperationCycles)
{
    public ImmutableArray<HwRomReadNode> RomReads { get; init; } = [];

    internal static ScheduledDatapathV1 Build(HwModule module, BehavioralScheduleProjectionV1 projection,
        ScheduleProblemInput problem, ScheduleCertificate certificate, HwSequentialClockIntent clock,
        HashSet<string> names, CancellationToken token)
    {
        var check = ScheduleCertificateVerifier.Verify(problem, certificate);
        if (!check.Feasible) throw new InvalidDataException(check.Refusal);
        if (problem.Operations.Any(op => op.ResultLatencyCycles != 0 || op.RequiredResourceId is null ||
                op.ResourceOccupancyCycles != 1) || problem.Resources.Any(r => r.IssueIntervalCycles != 1) ||
            certificate.Assignments.Any(a => a.StartCycle >= 64) ||
            certificate.Assignments.Select(a => (a.ResourceId, a.ResourceInstance)).Distinct().Count()
                != certificate.Assignments.Length)
            throw new InvalidDataException("A fixed II=1 pipeline needs dedicated combinational instances and at most 64 stages.");

        var starts = certificate.Assignments.ToDictionary(a => a.OperationId, a => a.StartCycle, StringComparer.Ordinal);
        int latency = starts.Values.Max() + 1;
        var cycles = projection.Operations.ToDictionary(op => op.ResultValueId, op => starts[op.OperationId],
            StringComparer.Ordinal);
        var ops = module.Nodes.Where(n => n is HwOperationNode or HwRomReadNode)
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        static IReadOnlyList<string> Operands(HwNode node) => node switch
        {
            HwOperationNode op => op.Operands,
            HwRomReadNode rom => [rom.Address],
            _ => throw new InvalidDataException("Unsupported scheduled operation.")
        };
        var constants = module.Nodes.OfType<HwConstantNode>().ToImmutableArray();
        var literals = constants.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var types = module.Ports.Where(p => p.Direction == HwPortDirection.Input)
            .ToDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
        foreach (var op in ops.Values)
            types.Add(op.Id, op is HwOperationNode operation ? operation.ResultType : ((HwRomReadNode)op).ResultType);
        foreach (var c in constants) types.Add(c.Id, c.Type);
        if (module.Nodes.Count != ops.Count + constants.Length + 1 || cycles.Keys.Any(id => !ops.ContainsKey(id)))
            throw new InvalidDataException("Scheduled BIR results do not map to the scalar operation graph.");

        // Lowering may expand one BIR op into several casts, comparisons or shifts.
        // Internal nodes inherit their owner's cycle, never a new independent schedule slot.
        var roots = cycles.Keys.ToHashSet(StringComparer.Ordinal);
        void AssignAuxiliaries(string id, int cycle)
        {
            foreach (string value in Operands(ops[id]))
            {
                if (!ops.ContainsKey(value) || roots.Contains(value)) continue;
                if (cycles.TryGetValue(value, out int assigned))
                {
                    if (assigned != cycle) throw new InvalidDataException("Ambiguous auxiliary operation owner.");
                    continue;
                }
                cycles.Add(value, cycle);
                AssignAuxiliaries(value, cycle);
            }
        }
        foreach (var root in roots) AssignAuxiliaries(root, cycles[root]);
        if (cycles.Count != ops.Count) throw new InvalidDataException("Unscheduled scalar logic remains.");

        var registers = ImmutableArray.CreateBuilder<ScheduledRegisterV1>();
        var paths = new Dictionary<(string, int), string>();
        string Forward(string value, int consumer, bool output = false)
        {
            int birth = cycles.GetValueOrDefault(value);
            if (birth > consumer) throw new InvalidDataException("An operand is used before its scheduled definition.");
            if (literals.Contains(value)) birth = output ? 0 : consumer;
            string signal = value;
            for (int edge = birth; edge < consumer; edge++)
            {
                if (paths.TryGetValue((value, edge), out var prior)) { signal = prior; continue; }
                if (registers.Count >= 4096) throw new InvalidDataException("Forwarding register budget exceeded.");
                var type = types[value];
                var reset = clock.Reset! with { Value = output && edge == consumer - 1
                    ? clock.Reset!.Value : new string('0', type.Width) };
                string id = FormattableString.Invariant($"stage{edge}_r{registers.Count}");
                while (!names.Add(id)) id += "_";
                var reg = new HwRegisterNode(id, type, clock.ClockPort, signal, clock.EnablePort, reset,
                    ops.GetValueOrDefault(value)?.Origin ?? module.Origin, HwRegisterEnablePolicy.ResetDominatesHold);
                registers.Add(new(value, edge, reg));
                paths.Add((value, edge), id);
                signal = id;
            }
            return signal;
        }

        var rewritten = ImmutableArray.CreateBuilder<HwOperationNode>();
        var romReads = ImmutableArray.CreateBuilder<HwRomReadNode>();
        foreach (var op in module.Nodes.OfType<HwOperationNode>())
        {
            token.ThrowIfCancellationRequested();
            rewritten.Add(op with { Operands = op.Operands.Select(v => Forward(v, cycles[op.Id])).ToImmutableArray() });
        }
        foreach (var rom in module.Nodes.OfType<HwRomReadNode>())
        {
            token.ThrowIfCancellationRequested();
            romReads.Add(rom with { Address = Forward(rom.Address, cycles[rom.Id]) });
        }
        var drive = module.Nodes.OfType<HwOutputDriveNode>().Single();
        var outputDrive = drive with { Value = Forward(drive.Value, latency, true) };
        return new(certificate.ProblemDigest, latency, rewritten.ToImmutable(), constants,
            registers.ToImmutable(), outputDrive, cycles.ToImmutableDictionary(StringComparer.Ordinal))
        {
            RomReads = romReads.ToImmutable()
        };
    }
}
