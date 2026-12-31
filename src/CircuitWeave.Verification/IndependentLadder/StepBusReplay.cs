using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Replays the pinned Step/STA clocked bus against a private memory image.</summary>
public static class StepBusReplay
{
    public static PinnedStaObservation Observe(ClockedStateEvaluator graph,
        PinnedStaOracleResult expected, ReadOnlyMemory<byte> initialImage,
        StepStaScheduleV1 schedule, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (graph is null || expected is null || schedule is null || initialImage.Length != 65_536 ||
            expected.Reads.IsDefault || expected.Reads.Length != 3 || expected.Reads.Any(r => r is null) ||
            expected.Write is null || expected.AttemptId == Guid.Empty ||
            schedule.Problem?.BirIntent is not { } intent || schedule.Certificate is null ||
            graph.SemanticId != "cw_step_" + schedule.Certificate.ProblemDigest ||
            graph.Origin.IdentityDigest != intent.SymbolDigest || intent.TypedBodyDigest != expected.CanonicalBirSha256 ||
            schedule.RetirementCycle is < 1 or > 254)
            throw Refuse("Malformed Step/STA replay input.");

        var inputs = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal)
        {
            ["start"] = new(1), ["response_valid"] = new(1), ["read_data"] = new(8)
        };
        var outputs = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal)
        {
            ["request"] = new(1), ["write"] = new(1), ["retired"] = new(1), ["fault"] = new(1),
            ["address"] = new(16), ["write_data"] = new(8), ["pc"] = new(16), ["phase"] = new(8),
            ["low"] = new(8), ["high"] = new(8), ["cycles"] = new(8), ["next_pc"] = new(16)
        };
        if (!SameTypes(graph.InputTypes, inputs) || !SameTypes(graph.OutputTypes, outputs))
            throw Refuse("Step/STA graph interface differs from the bus profile.");

        byte[] image = initialImage.ToArray();
        string initialDigest = Digest(image);
        ClockedStaReplay.RequireSemVector(expected, initialDigest);

        try
        {
            var ports = schedule.Problem.MemoryPorts;
            if (ports.IsDefault || ports.Length != 1 || ports[0] is not { ResourceId: "memory" } memory ||
                schedule.Problem.Resources.IsDefault)
                throw Refuse("Step/STA requires one explicit memory profile.");
            var resources = schedule.Problem.Resources.Where(r => r is not null && r.Id == "memory").ToArray();
            if (resources.Length != 1)
                throw Refuse("Step/STA requires one memory issue interval.");
            var check = schedule.CheckMemoryCalendar(intent, memory,
                resources[0].IssueIntervalCycles, 0, memory.ReadLatencyCycles + 1);
            if (!check.Feasible)
                throw Refuse("Invalid Step/STA calendar: " + check.Refusal);

            var assignments = schedule.Certificate.Assignments.ToDictionary(a => a.OperationId, a => a.StartCycle,
                StringComparer.Ordinal);
            string[] busOps = ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"];
            var byCycle = busOps.ToDictionary(id => assignments[id], id => id, EqualityComparer<int>.Default);
            if (byCycle.Keys.Any(c => c < 0 || c > schedule.RetirementCycle))
                throw Refuse("Bus issue lies outside the retirement window.");

            var zero = graph.OutputTypes.Keys.ToDictionary(k => k, _ => 0UL, StringComparer.Ordinal);
            var signals = new Dictionary<string, ulong>(StringComparer.Ordinal)
            {
                ["start"] = 0, ["response_valid"] = 0, ["read_data"] = 0
            };
            var state = graph.Evaluate(zero, signals, enabled: true, reset: true, token);
            if (state["phase"] != 0 || state["pc"] != expected.ProgramCounter ||
                state["request"] != 0 || state["retired"] != 0 || state["fault"] != 0)
                throw Refuse("Reset did not establish the expected idle state.");

            signals["start"] = 1;
            state = graph.Evaluate(state, signals, enabled: true, reset: false, token);
            signals["start"] = 0;
            var reads = ImmutableArray.CreateBuilder<StaOracleRead>(3);
            var writes = ImmutableArray.CreateBuilder<StaOracleWrite>(1);
            var responses = new Dictionary<int, byte>();

            for (int cycle = 0; cycle <= schedule.RetirementCycle; cycle++)
            {
                token.ThrowIfCancellationRequested();
                if (state["phase"] != (ulong)(cycle + 1) || state["pc"] != expected.ProgramCounter ||
                    state["retired"] != 0 || state["fault"] != 0)
                    throw Refuse($"Unexpected control state before edge {cycle}.");

                bool issued = byCycle.TryGetValue(cycle, out string? operation);
                if (state["request"] != (issued ? 1UL : 0UL) || (!issued && state["write"] != 0))
                    throw Refuse($"Request differs from the calendar at edge {cycle}.");

                if (issued)
                {
                    bool write = operation == "sta.write-accumulator";
                    if (state["write"] != (write ? 1UL : 0UL))
                        throw Refuse($"Bus direction differs at edge {cycle}.");
                    ushort address = checked((ushort)state["address"]);
                    if (write)
                    {
                        byte data = checked((byte)state["write_data"]);
                        if (writes.Count != 0 || reads.Count != 3 ||
                            address != expected.Write.Address || data != expected.Write.Value)
                            throw Refuse("Store differs from the independent expectation.");
                        writes.Add(new(address, data));
                        image[address] = data;
                    }
                    else
                    {
                        int index = operation switch
                        {
                            "step.fetch-opcode" => 0,
                            "sta.read-low" => 1,
                            "sta.read-high" => 2,
                            _ => throw Refuse("Unknown bus operation.")
                        };
                        byte data = image[address];
                        if (index != reads.Count || address != expected.Reads[index].Address ||
                            data != expected.Reads[index].Value)
                            throw Refuse($"Read {index} differs from the independent expectation.");
                        reads.Add(new(address, data));
                        if (!responses.TryAdd(checked(cycle + memory.ReadLatencyCycles), data))
                            throw Refuse("Multiple read responses share an edge.");
                    }
                }

                bool response = responses.Remove(cycle, out byte responseData);
                signals["response_valid"] = response ? 1UL : 0UL;
                signals["read_data"] = response ? responseData : 0UL;
                state = graph.Evaluate(state, signals, enabled: true, reset: false, token);
            }

            if (state["retired"] != 1 || state["fault"] != 0 || state["request"] != 0 ||
                state["phase"] != 0 || state["pc"] != expected.NextPc || state["next_pc"] != expected.NextPc ||
                state["write"] != 0 ||
                state["cycles"] != 13 ||
                reads.Count != 3 || writes.Count != 1 || responses.Count != 0 ||
                state["low"] != reads[1].Value || state["high"] != reads[2].Value)
                throw Refuse("Retirement state or bus effects differ from the Step/STA profile.");

            var observed = new PinnedStaObservation(expected.AttemptId, expected.CanonicalBirSha256,
                initialDigest, expected.ProgramCounter, writes[0].Value,
                reads.ToImmutable(), writes.ToImmutable(), checked((ushort)state["pc"]),
                checked((int)state["cycles"]), Digest(image))
            {
                SourceSha256 = expected.SourceSha256,
                EffectMapSha256 = expected.EffectMapSha256
            };
            PinnedStaObservationComparer.RequireMatch(expected, observed, token);
            return observed;
        }
        catch (OperationCanceledException) { throw; }
        catch (VerificationRefusal) { throw; }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or
            InvalidOperationException or KeyNotFoundException or OverflowException or NullReferenceException)
        {
            throw Refuse("Step/STA replay refused: " + error.Message);
        }
    }

    private static bool SameTypes(IReadOnlyDictionary<string, HwBitVectorType> actual,
        IReadOnlyDictionary<string, HwBitVectorType> expected) =>
        actual.Count == expected.Count && expected.All(p => actual.TryGetValue(p.Key, out var type) && type == p.Value);

    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static VerificationRefusal Refuse(string reason) => new("HWV1030", reason);
}
