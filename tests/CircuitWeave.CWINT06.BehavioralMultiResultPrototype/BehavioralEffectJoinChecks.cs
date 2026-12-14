using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static partial class BehavioralEffectTransitionPrototypeChecks
{
    // A counter with a sample latch. Clear samples the old count, increment samples the
    // new count, hold samples zero. A common tail returns the low byte of the live count.
    private static void CheckCounterJoin(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype counter)
    {
        const string count = "fixture.counter", sample = "fixture.sample";
        var paths = counter.Paths.Select(path => path with
        {
            ReturnValueId = path.Id switch
            {
                "increment" => "counter.after",
                "hold" => "counter.zero",
                _ => "counter.read"
            },
            ReturnStateVersions = new Dictionary<string, int>
                { [count] = path.ReturnStateVersions[count], [sample] = 0 }
        }).ToArray();
        BehavioralBlockArgument value = new("sample.value", "tail", U16,
            paths.ToDictionary(p => p.Id, p => p.ReturnValueId, StringComparer.Ordinal));
        BehavioralEffectStateArgument countPhi = new(count, 3,
            paths.ToDictionary(p => p.Id, p => p.ReturnStateVersions[count], StringComparer.Ordinal));
        BehavioralEffectStateArgument samplePhi = new(sample, 1,
            paths.ToDictionary(p => p.Id, _ => 0, StringComparer.Ordinal));
        var write = new BehavioralEffectWriteState(0, sample, 1, 2, value.Id);
        var read = new BehavioralEffectReadState(1, count, 3, "tail.count");
        var narrow = new BehavioralEffectCompute(2, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
            "tail.low", ["tail.count"]);
        BehavioralEffectJoin join = new(value, [countPhi, samplePhi], [write, read, narrow],
            new Dictionary<string, int> { [count] = 3, [sample] = 2 }, "tail.low");
        var model = counter with
        {
            ModelName = "synthetic.counter.sample-latch",
            Values = [.. counter.Values, new(value.Id, U16, BehavioralEffectValueKind.BlockArgument),
                new("tail.count", U16, BehavioralEffectValueKind.StateRead),
                new("tail.low", Byte, BehavioralEffectValueKind.Computed)],
            StateTargets = [.. counter.StateTargets, new(sample, U16)],
            AliasProofs = [new(count, sample, BehavioralEffectAliasDisposition.ProvenDisjoint)],
            Paths = paths, ReturnType = Byte, Join = join
        };
        Accept(validator, model, "counter state and value convergence");
        var reversed = model with { Paths = paths.Reverse().ToArray() };
        int comparisons = 0;
        foreach (var graph in new[] { model, reversed })
        foreach (ushort before in new ushort[] { 0, 1, 254, 255, 256, 32767, 65534, 65535 })
        foreach (bool clear in new[] { false, true })
        foreach (bool enable in new[] { false, true })
        {
            var result = Run(graph, before, clear, enable);
            int next = clear ? 0 : enable ? (before + 2) & 65535 : before;
            int sampled = clear ? before : enable ? next : 0;
            string expectedPath = clear ? (enable ? "clear-and-enabled" : "clear-and-disabled") :
                enable ? "increment" : "hold";
            string edge = clear ? "counter.read" : enable ? "counter.after" : "counter.zero";
            Require(result.PathId == expectedPath && Equals(result.ReturnValue, (byte)(next & 255)) &&
                Equals(result.State[count], (ushort)next) && Equals(result.State[sample], (ushort)sampled),
                "Joined state/value disagrees with the independent sample-latch oracle.");
            Require(result.OperationTrace.TakeLast(6).SequenceEqual(new[]
            {
                $"Join:tail:{expectedPath}:{edge}->sample.value",
                $"StatePhi:{count}@{(clear ? 1 : enable ? 2 : 0)}->3", $"StatePhi:{sample}@0->1",
                $"WriteState:{sample}@1->2", $"ReadState:{count}@3", "Compute:TruncateU16ToU8Unchecked:tail.low"
            }) && result.OperationTrace.Count(op => op.StartsWith("WriteState:", StringComparison.Ordinal)) ==
                (clear ? 2 : enable ? 3 : 1), "Join serialized an inactive branch or changed the tail order.");
            comparisons++;
        }

        BehavioralEffectEvaluation Run(BehavioralEffectTransitionPrototype graph, ushort before,
            bool clear, bool enable) => Evaluate(validator, graph,
                new Dictionary<string, object> { [count] = before, [sample] = (ushort)42 },
                new Dictionary<string, object> { ["input.enabled"] = enable, ["input.clear"] = clear,
                    ["counter.zero"] = (ushort)0 });

        void Reject(BehavioralEffectJoin changed, string name) =>
            Refuse(validator, model with { Join = changed }, name);

        var missing = new Dictionary<string, string>(value.IncomingByPredecessor);
        missing.Remove("hold");
        Reject(join with { ValueArgument = value with { IncomingByPredecessor = missing } }, "missing SSA edge");
        var swapped = new Dictionary<string, string>(value.IncomingByPredecessor)
            { ["increment"] = "counter.zero", ["hold"] = "counter.after" };
        Reject(join with { ValueArgument = value with { IncomingByPredecessor = swapped } }, "swapped SSA edges");
        var stale = new Dictionary<string, int>(countPhi.IncomingByPredecessor) { ["hold"] = 1 };
        Reject(join with { StateArguments = [countPhi with { IncomingByPredecessor = stale }, samplePhi] },
            "hold edge falsely claims a write");
        Reject(join with { StateArguments = [samplePhi] }, "missing state join");
        Reject(join with { StateArguments = [countPhi, countPhi] }, "duplicate state join");
        Reject(join with { StateArguments = [countPhi with { OutputVersion = 1 }, samplePhi] }, "old phi version");
        Reject(join with { Operations = [write with { ValueId = "counter.after" }, read, narrow] },
            "branch-local value escaping dominance");
        Reject(join with { Operations = [write, read with { StateVersion = 1 }, narrow] }, "read pre-join version");
        Reject(join with { ReturnStateVersions = new Dictionary<string, int> { [count] = 2, [sample] = 1 } },
            "stale post-join write");
        Reject(join with { ReturnValueId = value.Id }, "wrong final type");
        Refuse(validator, model with { Join = null }, "unbound tail");

        // A complete predicate permutation is structurally legal. Observe its semantic difference.
        var inverted = model with { Paths = paths.Select(p => p with
        {
            Predicates = p.Predicates.Select(test => test.BooleanValueId == "input.enabled"
                ? test with { ExpectedValue = !test.ExpectedValue } : test).ToArray()
        }).ToArray() };
        var original = Run(model, 255, false, true);
        var mutant = Run(inverted, 255, false, true);
        Require(original.PathId == "increment" && Equals(original.ReturnValue, (byte)1) &&
            Equals(original.State[count], (ushort)257) && Equals(original.State[sample], (ushort)257) &&
            mutant.PathId == "hold" && Equals(mutant.ReturnValue, (byte)255) &&
            Equals(mutant.State[count], (ushort)255) && Equals(mutant.State[sample], (ushort)0),
            "Predicate permutation escaped the state/value oracle.");
        Console.WriteLine($"DiagnosticOnly state join PASS comparisons={comparisons} paths=4 targets=2 " +
            "pathOrderInvariant=true predicateMutation=Detected HWIR=NotRun");
    }
}
