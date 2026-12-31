using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class CmaStepBir
{
    /// <summary>Cold-check the canonical bounded CMA boundary without claiming source admission.</summary>
    internal static (ushort NextPc, byte NextAccumulator, int Cycles) ReplayCanonical(
        ReadOnlySpan<byte> canonicalBir, string exactStepSymbol, ushort pc, byte accumulator,
        ReadOnlyMemory<byte> image, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (image.Length != 65_536 || image.Span[pc] != 0x2F ||
            string.IsNullOrWhiteSpace(exactStepSymbol) || canonicalBir.Length is < 1 or > 16 * 1024 * 1024)
            throw new InvalidDataException("FG03-CMA-REPLAY: invalid pinned opcode, source symbol or bytes.");
        var boundary = MemoryBoundaryCheckpointCodec.Decode(canonicalBir.ToArray(), token);
        var word = new BehavioralScalarType("ushort", 16, false, false);
        var octet = new BehavioralScalarType("byte", 8, false, false);
        var integer = new BehavioralScalarType("int", 32, true, false);
        static bool Origin(BehavioralOrigin? origin) => origin is
            { Path.Length: > 0, Start: >= 0, Length: > 0 };
        if (boundary.ExactSymbol != exactStepSymbol || boundary.SemanticTextSha256 is not { Length: 64 } semantic ||
            !semantic.All(Uri.IsHexDigit) || boundary.Parameters is not [{ Ordinal: 0, Type: var pType }, { Ordinal: 1, Type: var aType }] ||
            pType != word || aType != octet || boundary.Results is not
                [{ Ordinal: 0, Type: var cyclesType }, { Ordinal: 1, Type: var nextPcType },
                 { Ordinal: 2, Type: var nextAType }, { Ordinal: 3, Type: var opcodeType }] ||
            cyclesType != integer || nextPcType != word || nextAType != octet || opcodeType != octet ||
            boundary.Body.Blocks is not [{ Id: "entry", Instructions: var code, TerminatorKind: BehavioralTerminatorKind.Return,
                ReturnValues: ["cycles", "pc.next", "a.next", "opcode"] }] ||
            code.Count != 8 || code[0] is not { Result: "pc", Opcode: BehavioralOpcode.Argument, Type: var firstType } || firstType != word ||
            code[1] is not { Result: "a", Opcode: BehavioralOpcode.Argument, Type: var secondType } || secondType != octet ||
            code[2] is not { Result: "a.int", Opcode: BehavioralOpcode.Convert, Operands: ["a"], Type: var widened } || widened != integer ||
            code[3] is not { Result: "a.not", Opcode: BehavioralOpcode.OnesComplement, Operands: ["a.int"], Type: var inverted } || inverted != integer ||
            code[4] is not { Result: "a.next", Opcode: BehavioralOpcode.Convert, Operands: ["a.not"], Type: var truncated } || truncated != octet ||
            code[5] is not { Result: "one", Opcode: BehavioralOpcode.Constant, ConstantBits: var one } || one != 1 ||
            code[6] is not { Result: "pc.next", Opcode: BehavioralOpcode.Add, Operands: ["pc", "one"], Type: var pcResult } || pcResult != word ||
            code[7] is not { Result: "cycles", Opcode: BehavioralOpcode.Constant, ConstantBits: var four, Type: var duration } ||
            four != 4 || duration != integer ||
            boundary.StateTargets is not [{ Type: var statePc }, { Type: var stateA }] || statePc != word || stateA != octet ||
            boundary.StateCommits is not [{ } commitA, { } commitPc] ||
            commitA.Reads is not [{ State: "cpu.Registers.A", Version: 0 }] ||
            commitA.Write is not { State: "cpu.Registers.A", Version: 1, Incoming: [{ Value: "a.next" }] } ||
            commitPc.Reads is not [{ State: "cpu.Registers.ProgramCounter", Version: 0 }] ||
            commitPc.Write is not { State: "cpu.Registers.ProgramCounter", Version: 1, Incoming: [{ Value: "pc.next" }] } ||
            boundary.MemoryTargets is not [{ ElementCount: 65_536, InitialElements: var bytes }] ||
            !bytes.SequenceEqual(image.ToArray().Select(value => (ulong)value)) ||
            boundary.MemoryOperations is not [BehavioralMemoryReadOperation
                { Order: 1, BlockId: "entry", TargetId: "memory", IndexValueId: "pc", InputVersion: 0,
                    ResultValueId: "opcode", Origin: { } fetch, GuardValueId: null, HoldValueId: null }] ||
            !Origin(code[0].Origin) || !Origin(code[1].Origin) || !Origin(code[2].Origin) || !Origin(code[3].Origin) ||
            !Origin(code[4].Origin) || !Origin(code[5].Origin) || !Origin(code[6].Origin) || !Origin(code[7].Origin) ||
            fetch.Path is not { Length: > 0 } || fetch.Start < 0 || fetch.Length <= 0 ||
            boundary.MemoryVersionIdentities is not [{ TargetId: "memory", Version: 0, SourceVersionId: "mem_v0" }] ||
            boundary.MemoryBlockVersions is not [{ BlockId: "entry", TargetId: "memory", EntryVersion: 0, ExitVersion: 0 }] ||
            !MemoryBoundaryCheckpointCodec.Encode(boundary, token).AsSpan().SequenceEqual(canonicalBir))
            throw new InvalidDataException("FG03-CMA-REPLAY: boundary shape differs from canonical CMA.");

        var snapshot = new Dictionary<string, BehavioralStateSnapshotValue>(StringComparer.Ordinal)
        {
            ["cpu.Registers.ProgramCounter"] = new(word, 0, pc),
            ["cpu.Registers.A"] = new(octet, 0, accumulator)
        };
        var evaluation = BehavioralStateSnapshotTransitionInterpreter.EvaluateCma(boundary, snapshot);
        if (!evaluation.Accepted || evaluation.Results is not { } results || evaluation.ReturnBlockId is not { } returned ||
            results.Count != 4 || results[0].Bits != 4 || results[1].Bits != unchecked((ushort)(pc + 1)) ||
            results[2].Bits != unchecked((byte)~accumulator) || results[3].Bits != 0x2F ||
            !evaluation.MemorySnapshot.TryGetValue(boundary.MemoryTargets[0].Id, out var memory) || memory.Version != 0 ||
            !memory.Elements.SequenceEqual(boundary.MemoryTargets[0].InitialElements))
            throw new InvalidDataException(evaluation.RefusalReason ?? "FG03-CMA-REPLAY: typed evaluation differs.");
        var commit = BehavioralStateSnapshotCommitter.TryCommitReturn(boundary, snapshot, returned, results, cma: true);
        if (!commit.Accepted || commit.Snapshot["cpu.Registers.ProgramCounter"].Version != 1 ||
            commit.Snapshot["cpu.Registers.A"].Version != 1)
            throw new InvalidDataException(commit.Refusal ?? "FG03-CMA-REPLAY: state commit differs.");
        token.ThrowIfCancellationRequested();
        return (checked((ushort)commit.Snapshot["cpu.Registers.ProgramCounter"].Bits),
            checked((byte)commit.Snapshot["cpu.Registers.A"].Bits), checked((int)results[0].Bits));
    }

    internal static (byte[] CanonicalBir, ushort NextPc, byte NextAccumulator, int Cycles) Evaluate(
        CmaSourceEvidence evidence, string exactStepSymbol, string semanticSha256, ushort pc, byte accumulator,
        ReadOnlyMemory<byte> image, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (image.Length != 65536 || image.Span[pc] != 0x2F)
            throw new InvalidDataException("FG03-CMA-OPCODE: Expected the pinned CMA fetch.");
        var word = new BehavioralScalarType("ushort", 16, false, false);
        var octet = new BehavioralScalarType("byte", 8, false, false);
        var integer = new BehavioralScalarType("int", 32, true, false);
        var p = new BehavioralStateTarget("cpu.Registers.ProgramCounter", word, 0);
        var a = new BehavioralStateTarget("cpu.Registers.A", octet, 0);
        var region = new BehavioralMemoryRegionTarget("memory", evidence.BackingRegionId, octet, 65536, 0, 0)
        { InitialElements = image.ToArray().Select(value => (ulong)value).ToImmutableArray() };
        const string block = "entry";
        var pcRead = new BehavioralReadState(p.Id, 0, "pc", word, evidence.PcRead) { EffectOrder = 0 };
        var aRead = new BehavioralReadState(a.Id, 0, "a", octet, evidence.AccumulatorRead) { EffectOrder = 2 };
        var pcWrite = new BehavioralFunctionResultSelector(1, block, "pc.next") { EffectOrder = 8 };
        var aWrite = new BehavioralFunctionResultSelector(2, block, "a.next") { EffectOrder = 7 };
        BehavioralInstruction[] code =
        [
            new("pc", BehavioralOpcode.Argument, [], word, null, evidence.PcRead, 0),
            new("a", BehavioralOpcode.Argument, [], octet, null, evidence.AccumulatorRead, 1),
            new("a.int", BehavioralOpcode.Convert, ["a"], integer, null, evidence.AccumulatorRead, ConversionKind: BehavioralConversionKind.ZeroExtend) { EffectOrder = 3 },
            new("a.not", BehavioralOpcode.OnesComplement, ["a.int"], integer, null, evidence.AccumulatorUpdate) { EffectOrder = 4 },
            new("a.next", BehavioralOpcode.Convert, ["a.not"], octet, null, evidence.AccumulatorUpdate, ConversionKind: BehavioralConversionKind.Truncate) { EffectOrder = 5 },
            new("one", BehavioralOpcode.Constant, [], word, 1, evidence.PcUpdate),
            new("pc.next", BehavioralOpcode.Add, ["pc", "one"], word, null, evidence.PcUpdate) { EffectOrder = 6 },
            new("cycles", BehavioralOpcode.Constant, [], integer, 4, evidence.Return)
        ];
        var boundary = new BehavioralFunctionBoundary(exactStepSymbol, semanticSha256,
            [new(0, word), new(1, octet)],
            [new(0, "cycles", integer), new(1, "nextPc", word), new(2, "nextAccumulator", octet), new(3, "opcode", octet)],
            [new(0, block, "cycles"), pcWrite, aWrite, new(3, block, "opcode")],
            new(block, [new(block, code, BehavioralTerminatorKind.Return, null, null, null,
                ["cycles", "pc.next", "a.next", "opcode"])], [], BehavioralFunctionEffectStatus.ExplicitStateTransition))
        {
            StateTargets = [p, a],
            StateCommits = [new([aRead], new(a.Id, 1, octet, [aWrite])) { Target = a },
                new([pcRead], new(p.Id, 1, word, [pcWrite])) { Target = p }],
            MemoryTargets = [region],
            MemoryOperations = [new BehavioralMemoryReadOperation(1, block, region.Id, "pc", 0, "opcode") { Origin = evidence.Fetch }],
            MemoryBlockVersions = [new(block, region.Id, 0, 0)],
            MemoryVersionIdentities = [new(region.Id, 0, "mem_v0")]
        };
        var snapshot = new Dictionary<string, BehavioralStateSnapshotValue>(StringComparer.Ordinal)
        {
            [p.Id] = new(word, 0, pc), [a.Id] = new(octet, 0, accumulator)
        };
        byte[] bytes = MemoryBoundaryCheckpointCodec.Encode(boundary, token);
        boundary = MemoryBoundaryCheckpointCodec.Decode(bytes, token, exactStepSymbol, semanticSha256);
        var evaluation = BehavioralStateSnapshotTransitionInterpreter.EvaluateCma(boundary, snapshot);
        if (!evaluation.Accepted || evaluation.Results is not { } results ||
            evaluation.ReturnBlockId is not { } returned || results[3].Bits != 0x2F ||
            !evaluation.MemorySnapshot.TryGetValue(region.Id, out var memory) || memory.Version != 0 ||
            !memory.Elements.SequenceEqual(region.InitialElements))
            throw new InvalidDataException(evaluation.RefusalReason ?? "FG03-CMA-BIR: Unexpected fetch or memory effect.");
        var commit = BehavioralStateSnapshotCommitter.TryCommitReturn(boundary, snapshot, returned, results, cma: true);
        if (!commit.Accepted || commit.Snapshot[p.Id].Version != 1 || commit.Snapshot[a.Id].Version != 1)
            throw new InvalidDataException(commit.Refusal ?? "FG03-CMA-BIR: Missing state commit.");
        return (bytes, checked((ushort)commit.Snapshot[p.Id].Bits), checked((byte)commit.Snapshot[a.Id].Bits), checked((int)results[0].Bits));
    }
}
