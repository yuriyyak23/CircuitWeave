using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Executes a pinned STA/NOP controller while deriving bus data from live memory.</summary>
public static class LiveCpuStepReplay
{
    /// <summary>Drive the byte bus from the observed requests and match the resulting retirements to the witness.</summary>
    public static ImmutableArray<CpuWindowFrame> Observe(ClockedStateEvaluator graph,
        CpuWindowPlan witness, ReadOnlyMemory<byte> initialImage, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(witness);
        static void Require(bool condition, string message)
        {
            if (!condition) throw new VerificationRefusal("FG03-LIVE-STEP", message);
        }

        token.ThrowIfCancellationRequested();
        Require(initialImage.Length == 65_536 && witness.AttemptId != Guid.Empty &&
            !witness.Frames.IsDefault && witness.Frames.Length is >= 2 and <= 64 &&
            !witness.Schedules.IsDefault && witness.Schedules.Length == witness.Frames.Length &&
            witness.CmaComplement is null, "Invalid live STA/NOP profile.");
        Require(graph.SemanticId == witness.SemanticId + "_live_sta_nop_v1",
            "The live Step graph identity differs.");

        var requiredOutputs = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["request"] = 1, ["write"] = 1, ["retired"] = 1, ["fault"] = 1,
            ["address"] = 16, ["write_data"] = 8, ["pc"] = 16, ["phase"] = 8,
            ["low"] = 8, ["high"] = 8, ["cycles"] = 8, ["next_pc"] = 16,
            ["opcode"] = 8, ["ordinal"] = 8, ["gap"] = 8, ["accumulator"] = 8
        };
        Require(graph.OutputTypes.Count == requiredOutputs.Count &&
            requiredOutputs.All(pair => graph.OutputTypes.TryGetValue(pair.Key, out var type) &&
                type.Width == pair.Value), "The live Step output profile differs.");
        Require(graph.InputTypes.Count == 3 && graph.InputTypes.TryGetValue("start", out var startType) &&
            startType.Width == 1 && graph.InputTypes.TryGetValue("response_valid", out var validType) &&
            validType.Width == 1 && graph.InputTypes.TryGetValue("read_data", out var dataType) &&
            dataType.Width == 8, "The live Step input profile differs.");

        var memoryPort = witness.Schedules[0]?.Problem.MemoryPorts.SingleOrDefault() ??
            throw new VerificationRefusal("FG03-LIVE-STEP", "Missing memory port profile.");
        int latency = memoryPort.ReadLatencyCycles;
        Require(latency is >= 0 and <= 30, "Unsupported read latency.");
        byte[] image = initialImage.ToArray();
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        var state = requiredOutputs.Keys.ToImmutableDictionary(name => name, _ => 0UL, StringComparer.Ordinal);
        var frames = ImmutableArray.CreateBuilder<CpuWindowFrame>(witness.Frames.Length);
        var inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["start"] = 0, ["response_valid"] = 0, ["read_data"] = 0
        };

        state = graph.Evaluate(state, inputs, enabled: false, reset: true, token);
        void Hold()
        {
            var held = graph.Evaluate(state, inputs, enabled: false, reset: false, token);
            Require(state.All(pair => held[pair.Key] == pair.Value), "Live Step changed state on a disabled edge.");
        }

        var entry = witness.Schedules[0]!;
        int edgeLimit = Math.Max(entry.RetirementCycle, CpuWindowSchedule.NopRetirementCycle(entry)) + 1;
        Require(edgeLimit is >= 1 and <= 255, "Unsupported live Step edge budget.");
        int cooldown = Math.Max(entry.Problem.Resources.Max(r => r.IssueIntervalCycles),
            entry.Problem.Operations.Max(op => op.ResourceOccupancyCycles));

        for (int i = 0; i < witness.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ushort pc = checked((ushort)state["pc"]);
            byte accumulator = checked((byte)state["accumulator"]);
            string before = Hash(image);
            Require(state["fault"] == 0 && state["ordinal"] == (ulong)i &&
                state["phase"] == 0 && state["request"] == 0 &&
                state["gap"] == (ulong)(i == 0 ? 0 : cooldown), $"Invalid entry state for Step {i}.");

            inputs["start"] = 1;
            for (int wait = 0; i > 0 && wait < cooldown; wait++)
            {
                state = graph.Evaluate(state, inputs, enabled: true, reset: false, token);
                Require(state["phase"] == 0 && state["request"] == 0 && state["write"] == 0 &&
                    state["fault"] == 0 && state["retired"] == 0 && state["ordinal"] == (ulong)i &&
                    state["gap"] == (ulong)(cooldown - wait - 1) &&
                    state["pc"] == pc && state["accumulator"] == accumulator, "Live Step started during resource cooldown.");
            }

            Hold();
            state = graph.Evaluate(state, inputs, enabled: true, reset: false, token);
            Require(state["request"] == 1 && state["write"] == 0 && state["address"] == pc,
                "Live Step must begin with a fetch at architectural PC.");
            inputs["start"] = 0;

            var reads = ImmutableArray.CreateBuilder<StaOracleRead>(3);
            StaOracleWrite? write = null;
            var responses = new Dictionary<int, byte>();
            for (int cycle = 0; cycle < edgeLimit; cycle++)
            {
                token.ThrowIfCancellationRequested();
                Require(state["phase"] != 0 && state["pc"] == pc && state["ordinal"] == (ulong)i &&
                    state["accumulator"] == accumulator, $"Architectural state changed before retirement {i}.");
                StaOracleWrite? acceptedWrite = null;
                if (state["request"] == 1)
                {
                    ushort address = checked((ushort)state["address"]);
                    if (state["write"] == 1)
                    {
                        byte value = checked((byte)state["write_data"]);
                        Require(reads.Count == 3 && reads[0].Value == 0x32 && write is null &&
                            address == (ushort)(reads[1].Value | reads[2].Value << 8) &&
                            value == accumulator && responses.Count == 0, $"Unexpected store at Step {i}.");
                        acceptedWrite = new(address, value);
                    }
                    else
                    {
                        Require(write is null && reads.Count < 3 &&
                            (reads.Count == 0 || reads[0].Value == 0x32) &&
                            address == unchecked((ushort)(pc + reads.Count)), $"Unexpected read at Step {i}.");
                        byte value = image[address];
                        reads.Add(new(address, value));
                        Require(responses.TryAdd(cycle + latency, value), "Multiple reads share a response edge.");
                    }
                }
                else
                    Require(state["write"] == 0, "Write asserted without a request.");

                bool valid = responses.Remove(cycle, out byte data);
                inputs["response_valid"] = valid ? 1UL : 0UL;
                inputs["read_data"] = data;
                Hold();
                state = graph.Evaluate(state, inputs, enabled: true, reset: false, token);
                Require(state["fault"] == 0, $"The live controller refused the response at Step {i}, edge {cycle}.");
                if (acceptedWrite is { } store)
                {
                    write = store;
                    image[store.Address] = store.Value;
                }
                if (state["retired"] == 1) break;
            }

            var expected = witness.Frames[i];
            var observedReads = reads.ToImmutable();
            string after = Hash(image);
            Require(state["retired"] == 1 && state["ordinal"] == (ulong)i + 1 &&
                state["phase"] == 0 && state["request"] == 0 && state["write"] == 0 &&
                state["accumulator"] == accumulator && responses.Count == 0 &&
                pc == expected.ProgramCounter && accumulator == expected.Accumulator &&
                state["pc"] == expected.NextPc && state["cycles"] == (ulong)expected.Cycles &&
                observedReads.SequenceEqual(expected.Reads) && write == expected.Write &&
                before == expected.InitialImageSha256 && after == expected.ResultImageSha256,
                $"Live effects differ from the independent expectation at retirement {i}.");

            frames.Add(expected with
            {
                ProgramCounter = pc, Accumulator = accumulator, NextPc = checked((ushort)state["pc"]),
                Cycles = checked((int)state["cycles"]), Reads = observedReads, Write = write,
                InitialImageSha256 = before, ResultImageSha256 = after
            });
            inputs["response_valid"] = inputs["read_data"] = 0;
        }
        token.ThrowIfCancellationRequested();
        return frames.MoveToImmutable();
    }
}
