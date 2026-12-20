using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

public sealed record RamWritebackPlan(string BirSha256, string ParentArchitectureSha256,
    string ParentCheckpointSha256, string ParentHwirSha256, int LatchPhase, int HeaderPhase,
    ImmutableArray<string> Registers)
{
    public string Schema => "circuitweave.ram-writeback/v1";
    public int DelayEnabledEdges => 1;
    public string Forwarding => "PendingBankImage";
}

public sealed record RamWritebackCandidate(RamWritebackPlan Plan, string PlanSha256, Guid Invocation,
    string RequestSha256, string SnapshotSha256, ClockedCompilationOutcome Result)
{
    public string Publication => "NotRun";
    public string Verification => "NotRun";
}

public sealed partial class HardwareCompiler
{
    /// <summary>Overlap latch writeback with the next header, retaining one
    /// transaction token. No change to iteration distance or completion bound.</summary>
    public Task<RamWritebackCandidate> PipelineRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, bool emitRtl, CancellationToken token = default) =>
        PipelineRamWritebackAsync(input, store, hwirCheckpoint, "dedicated", emitRtl, token);

    /// <summary>Replay an exact combinational allocation. Multi-cycle units and
    /// registered memory ports require distinct launch and commit proofs.</summary>
    public async Task<RamWritebackCandidate> PipelineRamWritebackAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string hwirCheckpoint, string selection, bool emitRtl,
        CancellationToken token = default)
    {
        string? opcode = selection == "dedicated" ? null : selection;
        if (string.IsNullOrEmpty(selection) || opcode is not null &&
            (!RamAllocationPlan.SupportsTemporalUnit(opcode) || RamAllocationPlan.UnitTiming(opcode) is not null))
            throw new InvalidDataException("Expected a dedicated or combinational shared RAM selection.");
        token.ThrowIfCancellationRequested();
        var stages = persistentMemory ?? throw new InvalidDataException("A persistent RAM frontend is required.");
        var saved = await stages.ResumePhysicalAsync(input, snapshot, request, store, hwirCheckpoint, opcode, token)
            .ConfigureAwait(false);
        if (saved.CheckpointSha256 != hwirCheckpoint || saved.ReplayedHwirSha256 is not { } parent ||
            saved.ArchitectureCheckpointSha256 is not { } architecture ||
            saved.Allocation is not { MemorySchedule: null, Units.IsDefault: false } allocation ||
            allocation.Opcode != opcode || allocation.Units.Any(unit => unit.Timing is not null) ||
            !allocation.TryReservations(out _) ||
            saved.ReferenceState is not { } reference || saved.Validation.Validated is not { } original ||
            original.Design.Modules is not [var module] || !RamArchitectureMetrics.MatchesPlan(module, allocation))
            throw new InvalidDataException("Expected the exact register-bank HWIR checkpoint for this allocation.");
        var loop = reference.LoopBound;
        if (!loop.NestedLoops.IsDefault || loop.Latches.Skip(1).Any() ||
            loop.Phases.Single(p => p.Block == loop.Latch).FalseTarget is not null)
            throw new InvalidDataException("Writeback overlap requires a single unconditional latch.");
        int latch = loop.Phases.Single(p => p.Block == loop.Latch).Phase;
        int header = loop.Phases.Single(p => p.Block == loop.Header).Phase;
        string pc = $"cw_pc_{latch}";
        var lookup = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        if (latch == header || !lookup.ContainsKey($"cw_edge_{latch}_{header}") ||
            lookup.Keys.Count(k => k.StartsWith($"cw_edge_{latch}_", StringComparison.Ordinal)) != 1 ||
            lookup.Keys.Concat(module.Ports.Select(p => p.Name)).Any(k => k.StartsWith("cw_wb_", StringComparison.Ordinal)))
            throw new InvalidDataException("Writeback requires an unconditional latch to header edge and free controller names.");

        var targets = ImmutableArray.CreateBuilder<string>();
        foreach (var bank in allocation.Banks)
        for (int i = 0; i < bank.Elements; i++)
        {
            token.ThrowIfCancellationRequested();
            string id = $"cw_mem_{bank.Ordinal}_{i}";
            if (lookup.GetValueOrDefault(id) is not HwRegisterNode reg)
                throw new InvalidDataException("Register bank is incomplete.");
            if (reg.NextValue == id) continue;
            if (lookup.GetValueOrDefault(reg.NextValue) is not HwMuxNode gate ||
                gate.Condition != pc || gate.WhenFalse != id)
                throw new InvalidDataException("Only writes confined to the loop latch can be pipelined.");
            targets.Add(id);
        }
        if (targets.Count == 0) throw new InvalidDataException("No latch writes to pipeline.");
        var plan = new RamWritebackPlan(allocation.BirSha256, architecture, hwirCheckpoint, parent,
            latch, header, targets.ToImmutable());
        // The parent architecture and HWIR pins already bind the selected units.
        var planPin = CompilerStageGraph.Hash(plan.Schema, plan);
        var validation = LowerWriteback(original.Design, module, lookup, plan, token);
        var invocation = Guid.NewGuid();
        var outcome = await clocked.CompileAsync(new(validation, emitRtl), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(plan, planPin, invocation, request, snapshot, outcome);
    }

    private static HwValidationResult LowerWriteback(HwDesign design, HwModule module,
        Dictionary<string, HwNode> lookup, RamWritebackPlan plan, CancellationToken token)
    {
        var targets = plan.Registers.ToHashSet(StringComparer.Ordinal);
        string Read(string id) => targets.Contains(id) ? "cw_wb_visible_" + id : id;
        const string pending = "cw_wb_pending";
        var nodes = new List<HwNode>();
        var latch = (HwRegisterNode)lookup[$"cw_pc_{plan.LatchPhase}"];
        nodes.Add(latch with { Id = pending, NextValue = latch.Id });
        foreach (var node in module.Nodes)
        {
            token.ThrowIfCancellationRequested();
            if (node is HwRegisterNode reg && targets.Contains(reg.Id))
            {
                // Capture the final ordered image, including guarded holds and RAW
                // forwarding. Until drain the pending value is the logical bank.
                string data = "cw_wb_data_" + reg.Id, next = "cw_wb_commit_" + reg.Id;
                nodes.Add(reg with { Id = data });
                nodes.Add(new HwMuxNode(Read(reg.Id), pending, data, reg.Id, reg.Type));
                nodes.Add(new HwMuxNode(next, pending, data, reg.Id, reg.Type));
                nodes.Add(reg with { NextValue = next });
                continue;
            }
            nodes.Add(node switch
            {
                HwOperationNode op => op with { Operands = op.Operands.Select(Read).ToArray() },
                HwMuxNode mux => mux with { Condition = Read(mux.Condition), WhenTrue = Read(mux.WhenTrue),
                    WhenFalse = Read(mux.WhenFalse) },
                HwRegisterNode other => other with { NextValue = Read(other.NextValue) },
                HwRomReadNode rom => rom with { Address = Read(rom.Address) },
                HwOutputDriveNode drive when !targets.Contains(drive.Value) => drive,
                HwConstantNode => node,
                _ => throw new InvalidDataException("Unsupported register-bank consumer in writeback pipeline.")
            });
        }
        return new FailClosedHardwareIrValidator().Validate(design with
            { Modules = [module with { Nodes = nodes.ToArray() }], Evidence = [] }, token);
    }
}
