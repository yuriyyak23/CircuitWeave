using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Source admission for one bounded, wrapping fixed-point multiply.</summary>
public sealed record FixedPointMultiplyAdmission
{
    internal FixedPointMultiplyAdmission(string profile, int fraction, string symbol, string typedBodyDigest,
        string behavioralDigest, ImmutableArray<string> operationIds, string bir, string shiftCount,
        (string SignCount, string BiasMask)? correction, string? roundingBias,
        (string QuotientCount, string ParityMask, string Bias)? tiesEven)
    {
        Profile = profile; Fraction = fraction; ExactSymbol = symbol; TypedBodyDigest = typedBodyDigest;
        BehavioralDigest = behavioralDigest; OperationIds = operationIds; Bir = bir;
        ShiftCount = shiftCount; Correction = correction; RoundingBias = roundingBias; TiesEven = tiesEven;
    }

    public string Profile { get; }
    public int Fraction { get; }
    public string ExactSymbol { get; }
    public string TypedBodyDigest { get; }
    public string BehavioralDigest { get; }
    /// <summary>Widenings, multiply, optional sign correction, shift and truncate in SSA order.</summary>
    public ImmutableArray<string> OperationIds { get; }
    internal string Bir { get; }
    internal string ShiftCount { get; }
    internal (string SignCount, string BiasMask)? Correction { get; }
    internal string? RoundingBias { get; }
    internal (string QuotientCount, string ParityMask, string Bias)? TiesEven { get; }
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
        bool biasedRounding = FixedPointMultiplyProfiles.IsCeiling(profile) ||
            profile is FixedPointMultiplyProfiles.UnsignedNearestHalfUpWrap or
                FixedPointMultiplyProfiles.SignedNearestTiesPositiveWrap;
        bool tiesEven = profile is FixedPointMultiplyProfiles.SignedNearestTiesEvenWrap or
            FixedPointMultiplyProfiles.UnsignedNearestTiesEvenWrap;
        bool signed = IsSigned(profile);
        bool towardZero = profile == FixedPointMultiplyProfiles.SignedTowardZeroWrap;
        bool saturate = profile == FixedPointMultiplyProfiles.SignedQ15FloorSaturate;
        bool clamp = FixedPointMultiplyProfiles.IsSignedClamping(profile);
        bool unsignedClamp = FixedPointMultiplyProfiles.IsUnsignedSaturating(profile);
        if (!FixedPointMultiplyProfiles.IsSupported(profile, fraction) ||
            graph.Roots.Length != 1 || graph.Sources.Length != 1 || graph.Sources[0] is not { Projection: { } p, Candidate: { } design } ||
            design.Modules is not [var module])
            throw Refuse("Expected one bounded signed or unsigned scalar root.");
        string narrow = signed ? "short" : "ushort", wide = signed ? "int" : "uint";
        string widen = $"Convert.{(signed ? "SignExtend" : "ZeroExtend")}:{wide}({narrow})";
        string multiply = $"Multiply:{wide}({wide},{wide})";
        string shift = $"ShiftRight:{wide}({wide},int)";
        string truncate = $"Convert.Truncate:{narrow}({wide})";
        if (p.Operations.Count != FixedPointMultiplyProfiles.TypedOperationCount(profile))
            throw Refuse("Unexpected fixed-point operation count.");
        int shiftIndex = saturate || clamp || unsignedClamp ? (biasedRounding ? 4 : 3) : p.Operations.Count - 2;
        var shr = p.Operations[shiftIndex];
        if (p.Operations is not [var a, var b, var mul, .., var trunc] ||
            a.Signature != widen || b.Signature != widen || mul.Signature != multiply || shr.Signature != shift ||
            trunc.Signature != truncate || a.OperandValueIds is not [var av] || b.OperandValueIds is not [var bv] ||
            av == bv || !p.InputArgumentOrdinals.TryGetValue(av, out int ai) || ai != 0 ||
            !p.InputArgumentOrdinals.TryGetValue(bv, out int bi) || bi != 1 || p.InputArgumentOrdinals.Count != 2 ||
            !mul.OperandValueIds.SequenceEqual(new[] { a.ResultValueId, b.ResultValueId }, StringComparer.Ordinal) ||
            shr.OperandValueIds is not [var lhs, var constant] ||
            trunc.OperandValueIds is not [var shifted] ||
            shifted != (saturate || clamp || unsignedClamp ? p.Operations[p.Operations.Count - 2].ResultValueId : shr.ResultValueId) ||
            p.ReturnValueIds is not [var returned] || returned != trunc.ResultValueId)
            throw Refuse("Expected two ordered widenings, multiply, constant shift and truncation in typed BIR.");

        (string SignCount, string BiasMask)? correction = null;
        string? roundingBias = null;
        (string QuotientCount, string ParityMask, string Bias)? tiesEvenShape = null;
        HashSet<string> inputsAndConstants = new([av, bv, constant], StringComparer.Ordinal);
        if (tiesEven)
        {
            var quotient = p.Operations[3];
            var parity = p.Operations[4];
            var bias = p.Operations[5];
            var sum = p.Operations[6];
            if (quotient.Signature != shift ||
                quotient.OperandValueIds is not [var product, var quotientCount] ||
                product != mul.ResultValueId ||
                parity.Signature != $"BitwiseAnd:{wide}({wide},{wide})" ||
                parity.OperandValueIds is not [var quotientValue, var parityMask] ||
                quotientValue != quotient.ResultValueId ||
                bias.Signature != $"Add:{wide}({wide},{wide})" ||
                bias.OperandValueIds is not [var biasedProduct, var biasValue] ||
                biasedProduct != mul.ResultValueId ||
                sum.Signature != $"Add:{wide}({wide},{wide})" ||
                sum.OperandValueIds is not [var biasedValue, var parityValue] ||
                biasedValue != bias.ResultValueId || parityValue != parity.ResultValueId ||
                lhs != sum.ResultValueId)
                throw Refuse($"Expected {wide} ties-to-even parity and two ordered bias additions.");
            tiesEvenShape = (quotientCount, parityMask, biasValue);
            inputsAndConstants.Add(quotientCount);
            inputsAndConstants.Add(parityMask);
            inputsAndConstants.Add(biasValue);
        }
        else if (saturate)
        {
            var compare = p.Operations[4];
            var select = p.Operations[5];
            if (compare.Signature != "Equal:bool(int,int)" ||
                compare.OperandValueIds is not [var value, var limit] || value != shr.ResultValueId ||
                select.Signature != "Select:int(bool,int,int)" ||
                select.OperandValueIds is not [var cond, var maximum, var ordinary] ||
                cond != compare.ResultValueId || ordinary != shr.ResultValueId)
                throw Refuse("Expected the Q15 overflow comparison and saturating select.");
            inputsAndConstants.Add(limit);
            inputsAndConstants.Add(maximum);
        }
        if (clamp)
        {
            string value = shr.ResultValueId;
            foreach (int i in new[] { shiftIndex + 1, shiftIndex + 3 })
            {
                var compare = p.Operations[i];
                var select = p.Operations[i + 1];
                if (compare.Signature != (i == shiftIndex + 1 ? "LessThan:bool(int,int)" : "GreaterThan:bool(int,int)") ||
                    compare.OperandValueIds is not [var subject, var bound] || subject != value ||
                    select.Signature != "Select:int(bool,int,int)" ||
                    select.OperandValueIds is not [var condition, var selectedBound, var unchanged] ||
                    condition != compare.ResultValueId || unchanged != value)
                    throw Refuse("Expected a signed lower clamp followed by a signed upper clamp.");
                inputsAndConstants.Add(bound);
                inputsAndConstants.Add(selectedBound);
                value = select.ResultValueId;
            }
        }
        if (unsignedClamp)
        {
            var compare = p.Operations[shiftIndex + 1];
            var select = p.Operations[shiftIndex + 2];
            if (compare.Signature != "GreaterThan:bool(uint,uint)" ||
                compare.OperandValueIds is not [var subject, var limit] || subject != shr.ResultValueId ||
                select.Signature != "Select:uint(bool,uint,uint)" ||
                select.OperandValueIds is not [var condition, var maximum, var ordinary] ||
                condition != compare.ResultValueId || ordinary != shr.ResultValueId)
                throw Refuse("Expected an unsigned upper clamp.");
            inputsAndConstants.Add(limit);
            inputsAndConstants.Add(maximum);
        }
        if (towardZero)
        {
            var sign = p.Operations[3];
            var bias = p.Operations[4];
            var sum = p.Operations[5];
            if (sign.Signature != shift || sign.OperandValueIds is not [var product, var signCount] ||
                product != mul.ResultValueId || bias.Signature != "BitwiseAnd:int(int,int)" ||
                bias.OperandValueIds is not [var signValue, var biasMask] || signValue != sign.ResultValueId ||
                sum.Signature != "Add:int(int,int)" ||
                !sum.OperandValueIds.SequenceEqual([mul.ResultValueId, bias.ResultValueId], StringComparer.Ordinal) ||
                lhs != sum.ResultValueId)
                throw Refuse("Expected the signed division correction before the final shift.");
            correction = (signCount, biasMask);
            inputsAndConstants.Add(signCount);
            inputsAndConstants.Add(biasMask);
        }
        else if (biasedRounding)
        {
            var sum = p.Operations[3];
            if (sum.Signature != $"Add:{wide}({wide},{wide})" ||
                sum.OperandValueIds is not [var product, var bias] ||
                product != mul.ResultValueId || lhs != sum.ResultValueId)
                throw Refuse("Expected a matching wide rounding bias addition before the final shift.");
            roundingBias = bias;
            inputsAndConstants.Add(bias);
        }
        else if (!tiesEven && lhs != mul.ResultValueId)
            throw Refuse("Expected the product directly at the floor shift.");
        if (p.InputValueIds.Count != inputsAndConstants.Count || !inputsAndConstants.SetEquals(p.InputValueIds))
            throw Refuse("Unexpected input or constant dependency.");

        var inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
        var narrowType = new HwBitVectorType(16, signed ? HwSignedness.Signed : HwSignedness.Unsigned);
        if (inputs.Length != 2 || inputs.Any(port => port.Type != narrowType || port.Kind != HwSignalKind.Data) ||
            module.Ports.Where(port => port.Direction == HwPortDirection.Output).ToArray() is not [var output] ||
            output.Type != narrowType)
            throw Refuse("Expected two 16-bit operands and one matching result.");
        string[] ids = p.Operations.Select(op => op.ResultValueId).ToArray();
        var admission = new FixedPointMultiplyAdmission(profile, fraction, p.ExactSymbol, p.TypedBodyDigest, p.BehavioralDigest,
            [.. p.Operations.Select(op => op.OperationId)], graph.BirId, constant, correction, roundingBias, tiesEvenShape);
        CheckLogic(module, ids, inputs.Select(port => port.Name).ToArray(), output.Name, admission, null, token);
        return admission;
    }

    private static bool IsSigned(string profile) => profile is not (FixedPointMultiplyProfiles.UnsignedFloorWrap or
        FixedPointMultiplyProfiles.UnsignedNearestHalfUpWrap or FixedPointMultiplyProfiles.UnsignedNearestTiesEvenWrap or
        FixedPointMultiplyProfiles.UnsignedCeilingWrap) && !FixedPointMultiplyProfiles.IsUnsignedSaturating(profile);

    private static void CheckLogic(HwModule module, string[] ids, string[] inputs, string output,
        FixedPointMultiplyAdmission admission, FixedBindingReport? physical, CancellationToken token)
    {
        bool signed = IsSigned(admission.Profile);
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
        var trunc = Op(ids[^1], "trunc", narrow, 1);
        if (Arg(a, 0) != inputs[0] || Arg(b, 0) != inputs[1] || Arg(mul, 0) != ids[0] || Arg(mul, 1) != ids[1] ||
            Arg(trunc, 0) != ids[^2]) throw Refuse("Multiply operands or result differ.");

        void CheckConstant(string id, int expected, HwBitVectorType? expectedType = null)
        {
            if (!nodes.TryGetValue(id, out var node) ||
                node is not HwConstantNode { Type: var type, BitPattern: var bits } || type != (expectedType ?? int32) ||
                bits != Convert.ToString(expected, 2).PadLeft(32, '0'))
                throw Refuse("Shift count or bias constant differs.");
        }

        void CheckShift(string id, string operand, string count, int exponent)
        {
            var shift = signed ? Op(Arg(Op(id, "bitcast", wide, 1), 0), "ashr32_mask5", unsigned, 2) :
                Op(id, "lshr32_mask5", unsigned, 2);
            string left = Arg(shift, 0);
            if (signed) left = Arg(Op(left, "bitcast", unsigned, 1), 0);
            var countCast = Op(Arg(shift, 1), "bitcast", unsigned, 1);
            if (left != operand || Arg(countCast, 0) != count)
                throw Refuse("Shift operand or signedness differs.");
            CheckConstant(count, exponent);
        }

        string dividend = ids[2];
        if (admission.Correction is { } correction)
        {
            CheckShift(ids[3], dividend, correction.SignCount, 31);
            var bias = Op(ids[4], "and", wide, 2);
            var sum = Op(ids[5], "add", wide, 2);
            if (Arg(bias, 0) != ids[3] || Arg(bias, 1) != correction.BiasMask ||
                Arg(sum, 0) != dividend || Arg(sum, 1) != ids[4])
                throw Refuse("Signed division correction wiring differs.");
            CheckConstant(correction.BiasMask, (1 << admission.Fraction) - 1);
            dividend = ids[5];
        }
        if (admission.TiesEven is { } tiesEven)
        {
            CheckShift(ids[3], dividend, tiesEven.QuotientCount, admission.Fraction);
            var parity = Op(ids[4], "and", wide, 2);
            var bias = Op(ids[5], "add", wide, 2);
            var sum = Op(ids[6], "add", wide, 2);
            if (Arg(parity, 0) != ids[3] || Arg(parity, 1) != tiesEven.ParityMask ||
                Arg(bias, 0) != dividend || Arg(bias, 1) != tiesEven.Bias ||
                Arg(sum, 0) != ids[5] || Arg(sum, 1) != ids[4])
                throw Refuse("Ties-to-even parity, bias or sum wiring differs.");
            CheckConstant(tiesEven.ParityMask, 1, wide);
            CheckConstant(tiesEven.Bias, (1 << (admission.Fraction - 1)) - 1, wide);
            dividend = ids[6];
        }
        if (admission.RoundingBias is { } roundingBias)
        {
            var sum = Op(ids[3], "add", wide, 2);
            if (Arg(sum, 0) != dividend || Arg(sum, 1) != roundingBias)
                throw Refuse("Rounding bias wiring differs.");
            // Both the product and the largest ceiling bias fit in the promoted
            // width: 2^30 + (2^15 - 1) signed, 65535^2 + (2^16 - 1) unsigned.
            int amount = FixedPointMultiplyProfiles.IsCeiling(admission.Profile)
                ? (1 << admission.Fraction) - 1 : 1 << (admission.Fraction - 1);
            CheckConstant(roundingBias, amount, wide);
            dividend = ids[3];
        }
        bool saturate = admission.Profile == FixedPointMultiplyProfiles.SignedQ15FloorSaturate;
        bool clamp = FixedPointMultiplyProfiles.IsSignedClamping(admission.Profile);
        bool unsignedClamp = FixedPointMultiplyProfiles.IsUnsignedSaturating(admission.Profile);
        int shiftIndex = saturate || clamp || unsignedClamp ? (admission.RoundingBias is null ? 3 : 4) : ids.Length - 2;
        CheckShift(ids[shiftIndex], dividend, admission.ShiftCount, admission.Fraction);
        if (saturate)
        {
            var compare = Op(ids[4], "eq", new HwBitVectorType(1), 2);
            var select = Op(ids[5], "mux", wide, 3);
            if (Arg(compare, 0) != ids[3] || Arg(select, 0) != ids[4] || Arg(select, 2) != ids[3])
                throw Refuse("Q15 saturation wiring differs.");
            CheckConstant(Arg(compare, 1), 32768);
            CheckConstant(Arg(select, 1), short.MaxValue);
        }
        if (clamp)
        {
            string value = ids[shiftIndex];
            foreach (int i in new[] { shiftIndex + 1, shiftIndex + 3 })
            {
                var compare = Op(ids[i], "lt_signed", new HwBitVectorType(1), 2);
                var select = Op(ids[i + 1], "mux", wide, 3);
                bool lower = i == shiftIndex + 1;
                string bound = Arg(compare, lower ? 1 : 0);
                if (Arg(compare, lower ? 0 : 1) != value ||
                    Arg(select, 0) != ids[i] || Arg(select, 2) != value)
                    throw Refuse("Signed saturation comparison or select wiring differs.");
                int limit = lower ? short.MinValue : short.MaxValue;
                CheckConstant(bound, limit);
                CheckConstant(Arg(select, 1), limit);
                value = ids[i + 1];
            }
        }
        if (unsignedClamp)
        {
            string shifted = ids[shiftIndex];
            var compare = Op(ids[shiftIndex + 1], "lt_unsigned", new HwBitVectorType(1), 2);
            var select = Op(ids[shiftIndex + 2], "mux", wide, 3);
            if (Arg(compare, 1) != shifted || Arg(select, 0) != compare.Id || Arg(select, 2) != shifted)
                throw Refuse("Unsigned saturation comparison or select wiring differs.");
            CheckConstant(Arg(compare, 0), ushort.MaxValue, wide);
            CheckConstant(Arg(select, 1), ushort.MaxValue, wide);
        }
        if (module.Nodes.OfType<HwOutputDriveNode>().Where(d => d.OutputPort == output).ToArray() is not [var drive] ||
            Root(drive.Value) != ids[^1])
            throw Refuse("Output wiring differs.");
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
            report.Roots is not [var root] || report.Operations.Length != admission.OperationIds.Length ||
            root.Operations.Length != admission.OperationIds.Length ||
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
        var type = new HwBitVectorType(16, IsSigned(admission.Profile) ? HwSignedness.Signed : HwSignedness.Unsigned);
        bool MatchesPort(HwPortContract binding, HwPortDirection direction) =>
            binding.Direction == direction && binding.Kind == HwSignalKind.Data && binding.Type == type &&
            module.Ports.Any(port => port.Name == binding.Name && port.Direction == direction &&
                port.Kind == HwSignalKind.Data && port.Type == type);
        if (root.Interface.Inputs is not [var left, var right] || left.Name == right.Name ||
            !MatchesPort(left, HwPortDirection.Input) || !MatchesPort(right, HwPortDirection.Input) ||
            !MatchesPort(root.Interface.Output, HwPortDirection.Output))
            throw Refuse("Physical ports do not match the admitted 16-bit operand and result types.");
        CheckLogic(module, ids, [left.Name, right.Name], root.Interface.Output.Name, admission, report, token);
        return report;
    }
}
