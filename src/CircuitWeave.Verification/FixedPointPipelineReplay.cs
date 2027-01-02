using System.Numerics;
using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Verification;

/// <summary>Independent post-edge observation of one fixed-point pipeline cycle.</summary>
public sealed record FixedPointReplayRow(bool Reset, bool Enable, bool InValid, ushort Left, ushort Right,
    bool ExpectedValid, ushort ExpectedResult);

public sealed record FixedPointReplayResult(int Accepted, int Retired, int Dropped, int ResetEdges,
    int StallEdges, int Edges);

/// <summary>Replays pinned HWIR and an independent Q-format arithmetic model.</summary>
public static class FixedPointPipelineReplay
{
    private static InvalidDataException Refuse(string reason) => new("FG10-FIXED-REPLAY: " + reason);

    private static BigInteger Bits(string bits, int width)
    {
        if (bits is null || bits.Length != width || bits.Any(c => c is not ('0' or '1')))
            throw Refuse("Invalid bit pattern.");
        BigInteger value = 0;
        foreach (char bit in bits) value = (value << 1) | (bit - '0');
        return value;
    }

    public static FixedPointReplayResult Replay(ReadOnlyMemory<byte> hwir, string expectedSha256, string profile,
        int fraction, string leftPort, string rightPort, string outputPort, IReadOnlyList<FixedPointReplayRow> rows,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        token.ThrowIfCancellationRequested();
        bool nearestEven = profile is FixedPointMultiplyProfiles.SignedNearestTiesEvenWrap or
            FixedPointMultiplyProfiles.UnsignedNearestTiesEvenWrap;
        bool signed = profile == FixedPointMultiplyProfiles.SignedNearestTiesEvenWrap ||
            profile is FixedPointMultiplyProfiles.SignedFloorWrap or
            FixedPointMultiplyProfiles.SignedTowardZeroWrap or FixedPointMultiplyProfiles.SignedNearestTiesPositiveWrap or
            FixedPointMultiplyProfiles.SignedCeilingWrap ||
            profile == FixedPointMultiplyProfiles.SignedQ15FloorSaturate || FixedPointMultiplyProfiles.IsSignedClamping(profile);
        bool unsignedSaturate = FixedPointMultiplyProfiles.IsUnsignedSaturating(profile);
        bool saturate = FixedPointMultiplyProfiles.IsSaturating(profile);
        bool ceiling = FixedPointMultiplyProfiles.IsCeiling(profile);
        bool towardZero = profile == FixedPointMultiplyProfiles.SignedTowardZeroWrap;
        bool nearest = profile is FixedPointMultiplyProfiles.UnsignedNearestHalfUpWrap or
            FixedPointMultiplyProfiles.SignedNearestTiesPositiveWrap;
        if (!FixedPointMultiplyProfiles.IsSupported(profile, fraction) ||
            hwir.Length is < 1 or > 8 * 1024 * 1024 || expectedSha256 is not { Length: 64 } ||
            !expectedSha256.All(char.IsAsciiHexDigitLower) || rows.Count is < 1 or > 65_536 ||
            rows[0] is not { Reset: true } || string.IsNullOrEmpty(leftPort) || string.IsNullOrEmpty(rightPort) ||
            string.IsNullOrEmpty(outputPort) || leftPort == rightPort)
            throw Refuse("Expected a bounded pinned Q-format design and reset-first trace.");
        byte[] raw = hwir.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(raw)) != expectedSha256)
            throw Refuse("Raw HWIR pin differs.");
        var serializer = new CanonicalHwirSerializer();
        var design = serializer.Deserialize(raw);
        token.ThrowIfCancellationRequested();
        var validation = new FailClosedHardwareIrValidator().Validate(design, token);
        if (!validation.Accepted || validation.Validated is not { FixedPipeline: { } pipeline } validated ||
            !raw.AsSpan().SequenceEqual(serializer.Serialize(validated)) ||
            design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.FixedPipeline ||
            design.Modules is not [var module] || design.TopModule != module.Id || module.Instances.Count != 0 ||
            module.Contract is not { Kind: HwModuleKind.Clocked, Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None } ||
            module.Nodes.Count is < 1 or > 4096 || pipeline.ValidStages.IsDefaultOrEmpty || pipeline.ValidStages.Length > 64 ||
            (long)module.Nodes.Count * rows.Count > 16_777_216)
            throw Refuse("Expected canonical bounded fixed-pipeline HWIR.");

        var narrow = new HwBitVectorType(16, signed ? HwSignedness.Signed : HwSignedness.Unsigned);
        var bit = new HwBitVectorType(1);
        var ports = module.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
        bool Port(string name, HwPortDirection direction, HwSignalKind kind, HwBitVectorType type) =>
            ports.TryGetValue(name, out var p) && p.Direction == direction && p.Kind == kind && p.Type == type;
        var clocks = module.Ports.Where(p => p.Kind == HwSignalKind.Clock).ToArray();
        var resets = module.Ports.Where(p => p.Kind == HwSignalKind.Reset).ToArray();
        if (ports.Count != 8 || clocks is not [var clock] || resets is not [var reset] ||
            !Port(clock.Name, HwPortDirection.Input, HwSignalKind.Clock, bit) ||
            !Port(reset.Name, HwPortDirection.Input, HwSignalKind.Reset, bit) ||
            !Port(pipeline.EnablePort, HwPortDirection.Input, HwSignalKind.Data, bit) ||
            !Port(HwClockedProfiles.ValidInput, HwPortDirection.Input, HwSignalKind.Data, bit) ||
            !Port(HwClockedProfiles.ValidOutput, HwPortDirection.Output, HwSignalKind.Data, bit) ||
            !Port(leftPort, HwPortDirection.Input, HwSignalKind.Data, narrow) ||
            !Port(rightPort, HwPortDirection.Input, HwSignalKind.Data, narrow) ||
            !Port(outputPort, HwPortDirection.Output, HwSignalKind.Data, narrow))
            throw Refuse("Unexpected fixed-point interface.");

        var registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        var drives = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
        if (drives.Length != 2 || drives.Select(d => d.OutputPort).Distinct(StringComparer.Ordinal).Count() != 2 ||
            drives.Any(d => !registers.Any(r => r.Id == d.Value)) ||
            registers.Any(r => r.Clock != clock.Name || r.Enable != pipeline.EnablePort ||
                r.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold || r.InitialValue is not null ||
                r.Reset is not { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } rr || rr.Signal != reset.Name ||
                r.Type.FourState || r.Type.Width is < 1 or > 64) ||
            module.Nodes.Any(n => n is not (HwRegisterNode or HwOutputDriveNode or HwConstantNode or HwOperationNode)) ||
            module.Nodes.OfType<HwOperationNode>().Any(op =>
                (op.Opcode is not ("sext" or "zext" or "bitcast" or "mul" or "ashr32_mask5" or "lshr32_mask5" or "trunc") &&
                    !((towardZero || nearestEven) && (op.Opcode is "add" or "and")) &&
                    !((nearest || ceiling) && op.Opcode == "add") &&
                    !(saturate && (op.Opcode is "eq" or "mux" ||
                        FixedPointMultiplyProfiles.IsSignedClamping(profile) && op.Opcode == "lt_signed" ||
                        unsignedSaturate && op.Opcode == "lt_unsigned"))) ||
                op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None || op.ResultType.FourState ||
                op.ResultType.Width is < 1 or > 64))
            throw Refuse("Unsupported register, output or scalar operation.");
        string resultReg = drives.Single(d => d.OutputPort == outputPort).Value;
        string validReg = drives.Single(d => d.OutputPort == HwClockedProfiles.ValidOutput).Value;
        var state = registers.ToDictionary(r => r.Id, r => Bits(r.Reset!.Value, r.Type.Width), StringComparer.Ordinal);
        var constants = module.Nodes.OfType<HwConstantNode>().ToDictionary(c => c.Id, c =>
        {
            if (c.Type.FourState || c.Type.Width is < 1 or > 64) throw Refuse("Unsupported constant type.");
            return new HwScalarValue(c.Type, Bits(c.BitPattern, c.Type.Width));
        }, StringComparer.Ordinal);
        var ops = module.Nodes.OfType<HwOperationNode>().ToDictionary(op => op.Id, StringComparer.Ordinal);
        var registerInputs = registers.ToDictionary(r => r.Id, r => r.NextValue, StringComparer.Ordinal);
        var resultCone = new HashSet<string>(StringComparer.Ordinal);
        var pendingSignals = new Stack<string>();
        pendingSignals.Push(resultReg);
        while (pendingSignals.TryPop(out string? signal))
        {
            token.ThrowIfCancellationRequested();
            if (!resultCone.Add(signal))
                continue;
            if (registerInputs.TryGetValue(signal, out var next))
                pendingSignals.Push(next);
            else if (ops.TryGetValue(signal, out var operation))
                foreach (string operand in operation.Operands)
                    pendingSignals.Push(operand);
        }
        if (ops.Keys.Any(id => !resultCone.Contains(id)))
            throw Refuse("Scalar operation is disconnected from the fixed-point result.");
        if (!resultCone.Contains(leftPort) || !resultCone.Contains(rightPort) ||
            module.Ports.Any(p => p.Direction == HwPortDirection.Input &&
                p.Name != leftPort && p.Name != rightPort && resultCone.Contains(p.Name)))
            throw Refuse("The numeric result must depend on both operands and have no control signal as data.");

        // The fixed-pipeline validator has already ruled out feedback. Trace
        // through forwarding registers to check the arithmetic boundary.
        string SourceOf(string signal)
        {
            while (registerInputs.TryGetValue(signal, out var next)) signal = next;
            return signal;
        }
        var productType = new HwBitVectorType(32, narrow.Signedness);
        bool IsWidening(string signal, string port) =>
            ops.TryGetValue(SourceOf(signal), out var widening) && widening.Opcode == (signed ? "sext" : "zext") &&
            widening.ResultType == productType && widening.Operands is [var operand] && SourceOf(operand) == port;
        if (ops.Values.Where(op => op.Opcode == "mul").ToArray() is not [var productOp] ||
            productOp.ResultType != productType || productOp.Operands is not [var left, var right] ||
            !IsWidening(left, leftPort) || !IsWidening(right, rightPort) ||
            !ops.TryGetValue(SourceOf(resultReg), out var truncate) || truncate.Opcode != "trunc" ||
            truncate.ResultType != narrow)
            throw Refuse("Expected one exact widened multiply in operand order and a truncated result.");

        // Check the raw count before the hardware mask. Sparse vectors can
        // otherwise match a different scale or a count with the same residue.
        var word = new HwBitVectorType(32);
        var signedWord = new HwBitVectorType(32, HwSignedness.Signed);
        int ShiftCount(HwOperationNode shift)
        {
            if (shift.Opcode != (signed ? "ashr32_mask5" : "lshr32_mask5") || shift.ResultType != word ||
                shift.Operands is not [var data, var count])
                throw Refuse("Fixed-point shift has the wrong width or signedness.");

            string countSource = SourceOf(count);
            HwBitVectorType countType = word;
            if (ops.TryGetValue(countSource, out var cast) && cast is
                { Opcode: "bitcast", Operands: [var operand] } && cast.ResultType == word)
            {
                countSource = SourceOf(operand);
                countType = signedWord;
            }
            if (!constants.TryGetValue(countSource, out var literal) || literal.Type != countType || literal.Bits > 31)
                throw Refuse("Expected an exact constant fixed-point shift count before masking.");
            if (towardZero)
            {
                string dataSource = SourceOf(data);
                if (ops.TryGetValue(dataSource, out var dataCast) && dataCast is
                    { Opcode: "bitcast", Operands: [var signedData] } && dataCast.ResultType == word)
                    dataSource = SourceOf(signedData);
                if ((literal.Bits == 31) != (dataSource == productOp.Id))
                    throw Refuse("The sign-extraction shift must consume the widened product.");
            }
            return (int)literal.Bits;
        }

        int[] expectedCounts = towardZero ? [fraction, 31] : nearestEven ? [fraction, fraction] : [fraction];
        if (!ops.Values.Where(op => op.Opcode is "ashr32_mask5" or "lshr32_mask5")
            .Select(ShiftCount).Order().SequenceEqual(expectedCounts))
            throw Refuse("Fixed-point shift count or scale differs from the profile.");

        string Dividend(HwOperationNode shift)
        {
            string dividend = SourceOf(shift.Operands[0]);
            if (signed)
            {
                if (!ops.TryGetValue(dividend, out var cast) ||
                    cast is not { Opcode: "bitcast", Operands: [var operand] } || cast.ResultType != word)
                    throw Refuse("Signed fixed-point shift must reinterpret the signed dividend.");
                dividend = SourceOf(operand);
            }
            return dividend;
        }

        HwOperationNode Binary(string signal, string opcode)
        {
            if (!ops.TryGetValue(SourceOf(signal), out var operation) || operation.Opcode != opcode ||
                operation.ResultType != productType || operation.Operands.Count != 2)
                throw Refuse($"Expected exact fixed-point {opcode} in the rounding chain.");
            return operation;
        }

        void RequireLiteral(string signal, int value)
        {
            if (!constants.TryGetValue(SourceOf(signal), out var literal) ||
                literal.Type != productType || literal.Bits != unchecked((uint)value))
                throw Refuse("Fixed-point rounding constant differs from the profile.");
        }

        string ClampInput(string signal, string comparator, int bound, bool boundFirst)
        {
            if (!ops.TryGetValue(SourceOf(signal), out var select) ||
                select is not { Opcode: "mux", Operands: [var condition, var limit, var unchanged] } ||
                select.ResultType != productType ||
                !ops.TryGetValue(SourceOf(condition), out var compare) ||
                compare.Opcode != comparator || compare.ResultType != bit || compare.Operands.Count != 2)
                throw Refuse("Expected exact fixed-point saturation comparison and select.");
            string value = SourceOf(unchanged);
            if (SourceOf(compare.Operands[boundFirst ? 1 : 0]) != value)
                throw Refuse("Fixed-point clamp must compare and select the same value.");
            RequireLiteral(compare.Operands[boundFirst ? 0 : 1], bound);
            RequireLiteral(limit, profile == FixedPointMultiplyProfiles.SignedQ15FloorSaturate
                ? short.MaxValue : bound);
            return value;
        }

        HwOperationNode ResultShift(string signal)
        {
            string source = SourceOf(signal);
            if (signed)
            {
                if (!ops.TryGetValue(source, out var cast) ||
                    cast is not { Opcode: "bitcast", Operands: [var operand] } || cast.ResultType != productType)
                    throw Refuse("Expected a signed result adapter after the fixed-point shift.");
                source = SourceOf(operand);
            }
            if (!ops.TryGetValue(source, out var shift) || ShiftCount(shift) != fraction)
                throw Refuse("Expected the exact final fixed-point shift.");
            return shift;
        }

        if (towardZero || nearestEven)
        {
            var finalShift = ResultShift(truncate.Operands.Single());
            var sum = Binary(Dividend(finalShift), "add");
            var correction = Binary(sum.Operands[1], "and");
            string firstShiftSource = SourceOf(correction.Operands[0]);
            if (signed)
            {
                if (!ops.TryGetValue(firstShiftSource, out var cast) ||
                    cast is not { Opcode: "bitcast", Operands: [var operand] } || cast.ResultType != productType)
                    throw Refuse("Expected the signed correction adapter.");
                firstShiftSource = SourceOf(operand);
            }
            if (!ops.TryGetValue(firstShiftSource, out var firstShift) ||
                ShiftCount(firstShift) != (towardZero ? 31 : fraction) ||
                firstShift.Id == finalShift.Id || Dividend(firstShift) != productOp.Id)
                throw Refuse("Fixed-point sign or quotient extraction differs from the widened product.");
            RequireLiteral(correction.Operands[1], towardZero ? (1 << fraction) - 1 : 1);
            if (towardZero)
            {
                if (SourceOf(sum.Operands[0]) != productOp.Id)
                    throw Refuse("Toward-zero correction must be added to the widened product.");
            }
            else
            {
                var bias = Binary(sum.Operands[0], "add");
                if (SourceOf(bias.Operands[0]) != productOp.Id)
                    throw Refuse("Ties-even bias must be added to the widened product.");
                RequireLiteral(bias.Operands[1], (1 << (fraction - 1)) - 1);
            }
        }
        else
        {
            string resultInput = SourceOf(truncate.Operands.Single());
            if (profile == FixedPointMultiplyProfiles.SignedQ15FloorSaturate)
                resultInput = ClampInput(resultInput, "eq", 32768, false);
            else if (FixedPointMultiplyProfiles.IsSignedClamping(profile))
            {
                resultInput = ClampInput(resultInput, "lt_signed", short.MaxValue, true);
                resultInput = ClampInput(resultInput, "lt_signed", short.MinValue, false);
            }
            else if (unsignedSaturate)
                resultInput = ClampInput(resultInput, "lt_unsigned", ushort.MaxValue, true);
            var shift = ResultShift(resultInput);
            string dividend = Dividend(shift);
            if (nearest || ceiling)
            {
                int expectedBias = ceiling ? (1 << fraction) - 1 : 1 << (fraction - 1);
                var biasAdd = Binary(dividend, "add");
                if (SourceOf(biasAdd.Operands[0]) != productOp.Id)
                    throw Refuse("Fixed-point rounding bias or product lineage differs from the profile.");
                RequireLiteral(biasAdd.Operands[1], expectedBias);
            }
            else if (dividend != productOp.Id)
                throw Refuse("Fixed-point floor shift must consume the widened product.");
        }

        var types = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
        foreach (var r in registers) types.Add(r.Id, r.Type);
        foreach (var c in constants) types.Add(c.Key, c.Value.Type);
        var ordered = new List<HwOperationNode>();
        var remaining = new Dictionary<string, HwOperationNode>(ops, StringComparer.Ordinal);
        while (remaining.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var ready = remaining.Values.Where(op => op.Operands.All(types.ContainsKey)).ToArray();
            if (ready.Length == 0) throw Refuse("Unresolved combinational dependency or cycle.");
            foreach (var op in ready)
            {
                ordered.Add(op); types.Add(op.Id, op.ResultType); remaining.Remove(op.Id);
            }
        }
        if (registers.Any(r => !types.TryGetValue(r.NextValue, out var t) || t != r.Type) ||
            registers.Single(r => r.Id == resultReg).Type != narrow || registers.Single(r => r.Id == validReg).Type != bit)
            throw Refuse("Register data or output types differ.");

        var expected = new ushort?[pipeline.ValidStages.Length];
        int accepted = 0, retired = 0, dropped = 0, resetsSeen = 0, stalls = 0;
        // Use division and remainder so the oracle does not repeat the lowered bias and shift.
        long divisor = 1L << fraction;
        ushort Multiply(ushort a, ushort b)
        {
            long product = signed
                ? (long)unchecked((short)a) * unchecked((short)b)
                : (long)a * b;
            long quotient = Math.DivRem(product, divisor, out long remainder);
            if (nearestEven)
            {
                long magnitude = Math.Abs(remainder);
                long doubled = 2 * magnitude;
                if (doubled > divisor || doubled == divisor && (quotient & 1) != 0)
                    quotient += remainder < 0 ? -1 : 1;
            }
            else if (nearest)
            {
                if (2 * remainder >= divisor) quotient++;
                if (2 * remainder < -divisor) quotient--;
            }
            else if (ceiling)
            {
                if (remainder > 0) quotient++;
            }
            else if (!towardZero && remainder < 0)
            {
                quotient--;
            }
            if (unsignedSaturate) quotient = Math.Clamp(quotient, 0L, (long)ushort.MaxValue);
            else if (saturate) quotient = Math.Clamp(quotient, short.MinValue, short.MaxValue);
            return unchecked((ushort)quotient);
        }

        for (int edge = 0; edge < rows.Count; edge++)
        {
            token.ThrowIfCancellationRequested();
            var row = rows[edge] ?? throw Refuse("Missing trace row.");
            if (row.Reset)
            {
                resetsSeen++;
                for (int i = 0; i < expected.Length - 1; i++) if (expected[i].HasValue) dropped++;
                Array.Clear(expected);
                foreach (var r in registers) state[r.Id] = Bits(r.Reset!.Value, r.Type.Width);
            }
            else if (!row.Enable) stalls++;
            else
            {
                var values = new Dictionary<string, HwScalarValue>(constants, StringComparer.Ordinal);
                foreach (var p in module.Ports.Where(p => p.Direction == HwPortDirection.Input))
                {
                    BigInteger value = p.Name == leftPort ? row.Left : p.Name == rightPort ? row.Right :
                        p.Name == pipeline.EnablePort ? 1 : p.Name == HwClockedProfiles.ValidInput && row.InValid ? 1 : 0;
                    values.Add(p.Name, new(p.Type, value));
                }
                foreach (var r in registers) values.Add(r.Id, new(r.Type, state[r.Id]));
                foreach (var op in ordered)
                    values.Add(op.Id, HwScalarReferenceEvaluator.Evaluate(op, op.Operands.Select(id => values[id]).ToArray()));
                foreach (var r in registers) state[r.Id] = values[r.NextValue].Bits;
                for (int i = expected.Length - 1; i > 0; i--) expected[i] = expected[i - 1];
                expected[0] = row.InValid ? Multiply(row.Left, row.Right) : null;
                if (row.InValid) accepted++;
                if (expected[^1].HasValue) retired++;
            }
            // The final valid slot has already retired on its entry edge.
            int inFlight = 0;
            for (int stage = 0; stage < pipeline.ValidStages.Length; stage++)
            {
                bool occupied = state[pipeline.ValidStages[stage]] != BigInteger.Zero;
                if (occupied != expected[stage].HasValue)
                    throw Refuse($"Post-edge valid differs from the transaction model at edge {edge}, stage {stage}.");
                if (occupied && stage < pipeline.ValidStages.Length - 1)
                    inFlight++;
            }
            if (accepted != retired + dropped + inFlight)
                throw Refuse($"Transaction conservation differs at edge {edge}.");
            bool actualValid = state[validReg] != BigInteger.Zero;
            ushort actualResult = checked((ushort)state[resultReg]);
            if (expected[^1] is ushort expectedResult && actualResult != expectedResult)
                throw Refuse($"Post-edge result differs from the independent Q model at edge {edge}.");
            if (actualValid != row.ExpectedValid || actualResult != row.ExpectedResult)
                throw Refuse($"Pinned vector differs from the HWIR post-edge output at edge {edge}.");
        }
        if (expected.Any(v => v.HasValue) || accepted != retired + dropped)
            throw Refuse("Trace must drain all accepted transactions.");
        return new(accepted, retired, dropped, resetsSeen, stalls, rows.Count);
    }
}
