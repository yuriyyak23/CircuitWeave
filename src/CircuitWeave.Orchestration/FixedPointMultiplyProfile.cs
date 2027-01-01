using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Source admission for one bounded, wrapping fixed-point multiply.</summary>
public sealed record FixedPointMultiplyAdmission
{
    internal FixedPointMultiplyAdmission(string profile, int fraction, string symbol, string typedBodyDigest,
        string behavioralDigest, ImmutableArray<string> operationIds, string bir, string constant)
    {
        Profile = profile; Fraction = fraction; ExactSymbol = symbol; TypedBodyDigest = typedBodyDigest;
        BehavioralDigest = behavioralDigest; OperationIds = operationIds; Bir = bir; Constant = constant;
    }

    public string Profile { get; }
    public int Fraction { get; }
    public string ExactSymbol { get; }
    public string TypedBodyDigest { get; }
    public string BehavioralDigest { get; }
    /// <summary>Widen left, widen right, multiply, shift, truncate, in SSA order.</summary>
    public ImmutableArray<string> OperationIds { get; }
    internal string Bir { get; }
    internal string Constant { get; }
}

/// <summary>Admission for exact typed scalar Q-format multiplication and its issued fixed pipeline.</summary>
public static class FixedPointMultiplyProfile
{
    private static InvalidDataException Refuse(string reason) => new("FG10-FIXED-MUL: " + reason);

    public static FixedPointMultiplyAdmission Admit(HardwareSemanticGraph graph, string profile, int fraction,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        token.ThrowIfCancellationRequested();
        bool signed = profile == "signed16-floor-wrap";
        if ((!signed && profile != "unsigned16-floor-wrap") || fraction < 1 || fraction > (signed ? 15 : 16) ||
            graph.Roots.Length != 1 || graph.Sources.Length != 1 || graph.Sources[0] is not { Projection: { } p, Candidate: { } design } ||
            design.Modules is not [var module])
            throw Refuse("Expected one bounded signed or unsigned scalar root.");
        string narrow = signed ? "short" : "ushort", wide = signed ? "int" : "uint";
        string widen = $"Convert.{(signed ? "SignExtend" : "ZeroExtend")}:{wide}({narrow})";
        string multiply = $"Multiply:{wide}({wide},{wide})";
        string shift = $"ShiftRight:{wide}({wide},int)";
        string truncate = $"Convert.Truncate:{narrow}({wide})";
        if (p.Operations is not [var a, var b, var mul, var shr, var trunc] ||
            a.Signature != widen || b.Signature != widen || mul.Signature != multiply || shr.Signature != shift ||
            trunc.Signature != truncate || a.OperandValueIds is not [var av] || b.OperandValueIds is not [var bv] ||
            av == bv || !p.InputArgumentOrdinals.TryGetValue(av, out int ai) || ai != 0 ||
            !p.InputArgumentOrdinals.TryGetValue(bv, out int bi) || bi != 1 || p.InputArgumentOrdinals.Count != 2 ||
            !mul.OperandValueIds.SequenceEqual(new[] { a.ResultValueId, b.ResultValueId }, StringComparer.Ordinal) ||
            shr.OperandValueIds is not [var lhs, var constant] || lhs != mul.ResultValueId ||
            trunc.OperandValueIds is not [var shifted] || shifted != shr.ResultValueId ||
            p.ReturnValueIds is not [var returned] || returned != trunc.ResultValueId ||
            p.InputValueIds.Count != 3 || !p.InputValueIds.ToHashSet(StringComparer.Ordinal).SetEquals([av, bv, constant]))
            throw Refuse("Expected two ordered widenings, multiply, constant shift and truncation in typed BIR.");

        var inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
        var narrowType = new HwBitVectorType(16, signed ? HwSignedness.Signed : HwSignedness.Unsigned);
        if (inputs.Length != 2 || inputs.Any(port => port.Type != narrowType || port.Kind != HwSignalKind.Data) ||
            module.Ports.Where(port => port.Direction == HwPortDirection.Output).ToArray() is not [var output] ||
            output.Type != narrowType)
            throw Refuse("Expected two 16-bit operands and one matching result.");
        string[] ids = [a.ResultValueId, b.ResultValueId, mul.ResultValueId, shr.ResultValueId, trunc.ResultValueId];
        CheckLogic(module, ids, inputs.Select(port => port.Name).ToArray(), constant, fraction, signed, output.Name,
            null, token);
        return new(profile, fraction, p.ExactSymbol, p.TypedBodyDigest, p.BehavioralDigest,
            [.. p.Operations.Select(op => op.OperationId)], graph.BirId, constant);
    }

    private static void CheckLogic(HwModule module, string[] ids, string[] inputs, string constant, int fraction,
        bool signed, string output, FixedBindingReport? physical, CancellationToken token)
    {
        var narrow = new HwBitVectorType(16, signed ? HwSignedness.Signed : HwSignedness.Unsigned);
        var wide = new HwBitVectorType(32, signed ? HwSignedness.Signed : HwSignedness.Unsigned);
        var unsigned = new HwBitVectorType(32);
        var int32 = new HwBitVectorType(32, HwSignedness.Signed);
        var nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var forwarding = physical?.Forwarding.ToDictionary(r => r.Id, StringComparer.Ordinal);
        string Root(string id)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (nodes.TryGetValue(id, out var n) && n is HwRegisterNode reg)
            {
                token.ThrowIfCancellationRequested();
                if (!seen.Add(id) || physical is null || forwarding is null || !forwarding.TryGetValue(id, out var row) ||
                    row.NextValue != reg.NextValue || row.Width != reg.Type.Width || reg.Clock != physical.Clock ||
                    reg.Enable != physical.Enable || reg.Reset?.Signal != physical.Reset ||
                    reg.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold)
                    throw Refuse("Invalid physical forwarding chain.");
                id = reg.NextValue;
            }
            return id;
        }
        HwOperationNode Op(string id, string opcode, HwBitVectorType type, int arity)
        {
            if (!nodes.TryGetValue(id, out var n) || n is not HwOperationNode op || op.Opcode != opcode ||
                op.ResultType != type || op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None ||
                op.Operands.Count != arity) throw Refuse("Unexpected typed HWIR operation " + opcode + ".");
            return op;
        }
        string Arg(HwOperationNode op, int i) => Root(op.Operands[i]);
        token.ThrowIfCancellationRequested();
        var a = Op(ids[0], signed ? "sext" : "zext", wide, 1);
        var b = Op(ids[1], signed ? "sext" : "zext", wide, 1);
        var mul = Op(ids[2], "mul", wide, 2);
        var trunc = Op(ids[4], "trunc", narrow, 1);
        if (Arg(a, 0) != inputs[0] || Arg(b, 0) != inputs[1] || Arg(mul, 0) != ids[0] || Arg(mul, 1) != ids[1] ||
            Arg(trunc, 0) != ids[3]) throw Refuse("Multiply operands or result differ.");
        var shift = signed ? Op(Arg(Op(ids[3], "bitcast", wide, 1), 0), "ashr32_mask5", unsigned, 2) :
            Op(ids[3], "lshr32_mask5", unsigned, 2);
        string left = Arg(shift, 0);
        if (signed) left = Arg(Op(left, "bitcast", unsigned, 1), 0);
        var count = Op(Arg(shift, 1), "bitcast", unsigned, 1);
        if (left != ids[2] || Arg(count, 0) != constant || !nodes.TryGetValue(constant, out var c) ||
            c is not HwConstantNode { Type: var ct, BitPattern: var bits } || ct != int32 ||
            bits != Convert.ToString(fraction, 2).PadLeft(32, '0') ||
            module.Nodes.OfType<HwOutputDriveNode>().Where(d => d.OutputPort == output).ToArray() is not [var drive] ||
            Root(drive.Value) != ids[4])
            throw Refuse("Shift count, signedness or output wiring differs.");
    }

    public static FixedBindingReport CheckPhysical(FixedPointMultiplyAdmission admission,
        CompilationResult<HardwareVariantResult> result, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(admission);
        ArgumentNullException.ThrowIfNull(result);
        token.ThrowIfCancellationRequested();
        var variant = result.Profile;
        ClockedCandidate candidate;
        HwValidatedDesign design;
        if (variant.StopAfter == CompilerStep.Rtl)
        {
            result.RequireStageStop(CompilerStep.Rtl, result.RequestSha256, result.SnapshotSha256, false);
            design = result.RequireCandidateDesign(v => v.Candidate);
            candidate = variant.Candidate ?? throw Refuse("Missing issued RTL candidate.");
        }
        else
        {
            (candidate, design) = result.OpenClockedPublication(result.RequestSha256, result.SnapshotSha256);
        }
        var stages = variant.Stages;
        stages.Validate();
        if (candidate.RtlSha256 is null || design.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.FixedPipeline ||
            stages.Keys is not [.., { Step: CompilerStep.Hwir }, { Step: CompilerStep.Rtl }] ||
            variant.PhysicalBindings is not { } report || report.AdmittedBirSha256 != admission.Bir ||
            report.ArchitectureStageSha256 != stages.Keys.Single(k => k.Step == CompilerStep.Architecture).Digest ||
            report.ScheduleStageSha256 != stages.Keys.Single(k => k.Step == CompilerStep.Schedule).Digest ||
            report.Roots is not [var root] || report.Operations.Length != 5 || root.Operations.Length != 5 ||
            !root.Operations.Select(op => op.SourceOperationId).SequenceEqual(admission.OperationIds, StringComparer.Ordinal) ||
            root.BehavioralDigest != admission.BehavioralDigest || variant.Certificate is null ||
            report.ProblemDigest != variant.Certificate.ProblemDigest)
            throw Refuse("Expected the issued fixed RTL and the same admitted BIR and schedule.");
        var module = design.Design.Modules.Single();
        var ids = root.Operations.Select(op => op.PhysicalNode).ToArray();
        for (int i = 0; i < root.Operations.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var mapping = root.Operations[i];
            var matches = report.Operations.Where(op => op.OperationId == mapping.ScheduledOperationId).ToArray();
            if (matches is not [var op] || op.PhysicalNode != mapping.PhysicalNode ||
                op.LogicalValue != mapping.SourceValueId)
                throw Refuse("Source-to-scheduled operation mapping differs.");
            if (!op.Unit.Feasible || op.Issue.ResourceId != op.Unit.ResourceId || op.Issue.ResourceInstance != op.Unit.Instance ||
                op.ReadyCycle != checked(op.Issue.StartCycle + op.Unit.ResultLatency) ||
                !variant.Certificate.Assignments.Any(a => a == op.Issue) || !module.Nodes.Any(n => n.Id == op.PhysicalNode))
                throw Refuse("Physical FU reservation or operation mapping differs.");
        }
        var inputs = root.Interface.Inputs.Select(p => p.Name).ToArray();
        if (inputs.Length != 2) throw Refuse("Physical input interface differs.");
        CheckLogic(module, ids, inputs, admission.Constant, admission.Fraction, admission.Profile == "signed16-floor-wrap",
            root.Interface.Output.Name, report, token);
        return report;
    }
}
