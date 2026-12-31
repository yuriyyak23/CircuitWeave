using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class CmaStepBir
{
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
