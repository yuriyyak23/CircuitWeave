using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralEffectMemoryJoinChecks
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType Byte = new("byte", 8, false, false);
    private static readonly BehavioralScalarType Int32 = new("int", 32, true, false);

    public static void Run()
    {
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        var model = Create();
        var valid = validator.Validate(model);
        Require(valid.Valid, $"memory phi fixture refused: {valid.Refusal}");
        for (int initial = 0; initial < 256; initial++)
        foreach (bool left in new[] { false, true })
        {
            byte[] original = [(byte)initial, (byte)(initial + 1), (byte)(initial + 2), (byte)(initial + 3)];
            byte[] oracle = [.. original];
            byte branchValue = left ? (byte)(initial ^ 0x5a) : (byte)(initial ^ 0xa5);
            oracle[0] = branchValue;
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(),
                new Dictionary<string, IReadOnlyList<object>>
                    { ["memory.bytes"] = original.Select(value => (object)value).ToArray() },
                new Dictionary<string, object>
                {
                    ["input.left"] = left, ["input.index"] = 0,
                    ["input.left-value"] = (byte)(initial ^ 0x5a),
                    ["input.right-value"] = (byte)(initial ^ 0xa5)
                }, out var result, out var fault, out string? refusal);
            Require(evaluated && fault is null && refusal is null && result is not null &&
                Equals(result.ReturnValue, branchValue) && result.Memory!["memory.bytes"].SequenceEqual(oracle.Cast<object>()) &&
                original.SequenceEqual(new byte[] { (byte)initial, (byte)(initial + 1), (byte)(initial + 2), (byte)(initial + 3) }) &&
                result.MemoryVersions!["memory.bytes"] == 3 &&
                result.OperationTrace.Contains("MemoryPhi:memory-region:fixture@1->2") &&
                result.OperationTrace[^2] == "WriteMemory:memory.bytes[0]@2->3" &&
                result.OperationTrace[^1] == "ReadMemory:memory.bytes[0]@3",
                $"memory phi/oracle mismatch initial={initial}, left={left}: {refusal}");
        }

        Require(!validator.Validate(model with { MemoryJoin = null }).Valid,
            "missing memory phi was admitted");
        var phi = model.MemoryJoin!.Arguments[0];
        Require(!validator.Validate(model with { MemoryJoin = new([phi with { OutputVersion = 3 }]) }).Valid,
            "non-next memory phi version was admitted");
        Require(!validator.Validate(model with { Join = model.Join! with
            { ReturnMemoryVersions = new Dictionary<string, int> { ["memory.bytes"] = 2 } } }).Valid,
            "stale joined memory return was admitted");
        Require(!validator.Validate(model with { MemoryJoin = new([phi with
            { IncomingByPredecessor = new Dictionary<string, int> { ["path.left"] = 1 } }]) }).Valid,
            "incomplete memory phi edge set was admitted");
        CheckOverlappingViews(validator);
        CheckIndependentRegions(validator);
        Console.WriteLine("memory-phi CFG checks passed: 512 base, 512 overlapping-view and 512 multi-region array-oracle cases plus mutation/fault checks");
    }

    private static void CheckOverlappingViews(BehavioralEffectTransitionPrototypeValidator validator)
    {
        BehavioralEffectTransitionPrototype model = CreateOverlappingViews();
        Require(validator.Validate(model).Valid, "overlapping MayAlias memory phi fixture refused");
        Require(!validator.Validate(model with { MemoryAliasProofs =
            [new("memory.left", "memory.right", BehavioralEffectAliasDisposition.ProvenDisjoint)] }).Valid,
            "false disjoint proof for overlapping views was admitted");
        Require(!validator.Validate(model with { MemoryJoin = new([]) }).Valid,
            "missing region phi for overlapping views was admitted");
        var phi = model.MemoryJoin!.Arguments.Single();
        Require(!validator.Validate(model with { MemoryJoin = new([phi with { OutputVersion = 4 }]) }).Valid,
            "incorrect overlapping-region phi output was admitted");
        Require(!validator.Validate(model with { MemoryJoin = new([phi with
            { IncomingByPredecessor = new Dictionary<string, int> { ["path.left"] = 2, ["path.right"] = 1 } }]) }).Valid,
            "swapped overlapping-view phi edges were admitted");
        Require(!validator.Validate(model with { Paths = [model.Paths[0], model.Paths[1] with
            { ReturnMemoryVersions = new Dictionary<string, int> { ["memory.left"] = 1, ["memory.right"] = 2 } }] }).Valid,
            "inconsistent view versions on one backing region were admitted");
        bool inconsistentInitial = validator.TryEvaluateWithMemory(model, new Dictionary<string, object>(),
            new Dictionary<string, IReadOnlyList<object>>
            {
                ["memory.left"] = new object[] { (byte)10, (byte)11, (byte)12 },
                ["memory.right"] = new object[] { (byte)99, (byte)12, (byte)13 }
            }, new Dictionary<string, object>(), out _, out _, out string? initialRefusal);
        Require(!inconsistentInitial && initialRefusal?.Contains("overlapping backing bytes", StringComparison.Ordinal) == true,
            "inconsistent initial overlapping views were accepted");

        for (int initial = 0; initial < 256; initial++)
        foreach (bool leftPath in new[] { false, true })
        {
            byte[] originalLeft = [(byte)initial, (byte)(initial + 1), (byte)(initial + 2)];
            byte[] originalRight = [originalLeft[1], originalLeft[2], (byte)(initial + 3)];
            byte[] expected = [.. originalLeft];
            byte selected = leftPath ? (byte)(initial ^ 0x35) : (byte)(initial ^ 0xc7);
            expected[1] = leftPath ? selected : (byte)(initial ^ 0x6a);
            if (!leftPath) expected[1] = selected;
            bool evaluated = validator.TryEvaluateWithMemory(model, new Dictionary<string, object>(),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = originalLeft.Cast<object>().ToArray(),
                    ["memory.right"] = originalRight.Cast<object>().ToArray()
                }, new Dictionary<string, object>
                {
                    ["input.left"] = leftPath, ["input.left-index"] = 1, ["input.right-index"] = 0,
                    ["input.left-value"] = (byte)(initial ^ 0x35),
                    ["input.right-first"] = (byte)(initial ^ 0x6a),
                    ["input.right-final"] = (byte)(initial ^ 0xc7)
                }, out var result, out var fault, out string? refusal);
            byte[] expectedRight = [expected[1], expected[2], originalRight[2]];
            Require(evaluated && fault is null && refusal is null && result is not null &&
                Equals(result.ReturnValue, selected) &&
                result.SsaValues!["join.left-read"] is byte leftRead && leftRead == selected &&
                result.SsaValues["join.right-read"] is byte rightRead && rightRead == selected &&
                result.Memory!["memory.left"].SequenceEqual(expected.Cast<object>()) &&
                result.Memory["memory.right"].SequenceEqual(expectedRight.Cast<object>()) &&
                result.MemoryVersions!["memory.left"] == 3 && result.MemoryVersions["memory.right"] == 3 &&
                result.OperationTrace.Contains($"MemoryPhi:memory-region:shared@{(leftPath ? 1 : 2)}->3") &&
                result.OperationTrace.TakeLast(2).SequenceEqual(new[]
                    { "ReadMemory:memory.left[1]@3", "ReadMemory:memory.right[0]@3" }) &&
                originalLeft.SequenceEqual(new byte[] { (byte)initial, (byte)(initial + 1), (byte)(initial + 2) }) &&
                originalRight.SequenceEqual(new byte[] { (byte)(initial + 1), (byte)(initial + 2), (byte)(initial + 3) }),
                $"overlapping-view phi oracle mismatch initial={initial}, left={leftPath}, evaluated={evaluated}, fault={fault}, refusal={refusal}, return={result?.ReturnValue}, left={string.Join(',', result?.Memory?["memory.left"] ?? [])}, right={string.Join(',', result?.Memory?["memory.right"] ?? [])}, versions={string.Join(',', result?.MemoryVersions?.Select(pair => $"{pair.Key}:{pair.Value}") ?? [])}, trace={string.Join('|', result?.OperationTrace ?? [])}");
        }
    }

    private static void CheckIndependentRegions(BehavioralEffectTransitionPrototypeValidator validator)
    {
        BehavioralEffectTransitionPrototype model = CreateIndependentRegions();
        Require(validator.Validate(model).Valid, "independent-region memory phi fixture refused");
        Require(!validator.Validate(model with { MemoryJoin = new([]) }).Valid,
            "omitted disjoint-region phi was admitted");
        Require(!validator.Validate(model with { MemoryJoin = new(model.MemoryJoin!.Arguments.Concat(
            [model.MemoryJoin.Arguments[0]]).ToArray()) }).Valid,
            "duplicate disjoint-region phi was admitted");
        Require(!validator.Validate(model with { MemoryJoin = new(model.MemoryJoin.Arguments.Concat(
            [new BehavioralEffectMemoryArgument("memory-region:unknown", 1,
                new Dictionary<string, int> { ["path.left"] = 0, ["path.right"] = 0 })]).ToArray()) }).Valid,
            "unknown backing-region phi was admitted");
        Require(!validator.Validate(model with { Join = model.Join! with
            { ReturnMemoryVersions = new Dictionary<string, int> { ["memory.left"] = 2, ["memory.right"] = 2 } } }).Valid,
            "cross-region returned version contamination was admitted");
        Require(!validator.Validate(model with { Join = model.Join! with
            { ReturnMemoryVersions = new Dictionary<string, int> { ["memory.left"] = 2 } } }).Valid,
            "incomplete joined memory return map was admitted");
        Require(!validator.Validate(model with { Join = model.Join! with
            { ReturnMemoryVersions = new Dictionary<string, int>
                { ["memory.left"] = 2, ["memory.right"] = 3, ["memory.extra"] = 0 } } }).Valid,
            "extra joined memory return target was admitted");
        var staleRead = (BehavioralEffectReadMemory)model.Join!.Operations[0];
        Require(!validator.Validate(model with { Join = model.Join with
            { Operations = [staleRead with { MemoryVersion = 0 }, model.Join.Operations[1]] } }).Valid,
            "pre-phi stale memory read was admitted");

        for (int initial = 0; initial < 256; initial++)
        foreach (bool leftPath in new[] { false, true })
        {
            byte[] originalLeft = [(byte)initial, (byte)(initial + 1)];
            byte[] originalRight = [(byte)(initial + 2), (byte)(initial + 3)];
            byte[] expectedLeft = [.. originalLeft];
            byte[] expectedRight = [.. originalRight];
            byte leftValue = (byte)(initial ^ 0x51);
            byte rightValue = (byte)(initial ^ 0xa2);
            if (leftPath) expectedLeft[0] = leftValue;
            else expectedRight[0] = rightValue;
            bool evaluated = validator.TryEvaluateWithMemory(model, new Dictionary<string, object>(),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = originalLeft.Cast<object>().ToArray(),
                    ["memory.right"] = originalRight.Cast<object>().ToArray()
                }, new Dictionary<string, object>
                {
                    ["input.left"] = leftPath, ["input.index"] = 0, ["input.join-index"] = 0,
                    ["input.left-value"] = leftValue, ["input.right-value"] = rightValue
                }, out var result, out var fault, out string? refusal);
            byte expectedReturn = expectedLeft[0];
            Require(evaluated && fault is null && refusal is null && result is not null &&
                Equals(result.ReturnValue, expectedReturn) &&
                result.SsaValues!["join.right-read"] is byte rightRead && rightRead == expectedRight[0] &&
                result.Memory!["memory.left"].SequenceEqual(expectedLeft.Cast<object>()) &&
                result.Memory["memory.right"].SequenceEqual(expectedRight.Cast<object>()) &&
                result.MemoryVersions!["memory.left"] == 2 && result.MemoryVersions["memory.right"] == 3 &&
                result.OperationTrace.Contains($"MemoryPhi:memory-region:independent-left@{(leftPath ? 1 : 0)}->2") &&
                result.OperationTrace.Contains($"MemoryPhi:memory-region:independent-right@{(leftPath ? 0 : 2)}->3") &&
                originalLeft.SequenceEqual(new byte[] { (byte)initial, (byte)(initial + 1) }) &&
                originalRight.SequenceEqual(new byte[] { (byte)(initial + 2), (byte)(initial + 3) }),
                $"independent-region phi oracle mismatch initial={initial}, left={leftPath}, evaluated={evaluated}, fault={fault}, refusal={refusal}, return={result?.ReturnValue}, left={string.Join(',', result?.Memory?["memory.left"] ?? [])}, right={string.Join(',', result?.Memory?["memory.right"] ?? [])}, versions={string.Join(',', result?.MemoryVersions?.Select(pair => $"{pair.Key}:{pair.Value}") ?? [])}, trace={string.Join('|', result?.OperationTrace ?? [])}");
        }

        bool faulted = validator.TryEvaluateWithMemory(model,
            new Dictionary<string, object>(),
            new Dictionary<string, IReadOnlyList<object>>
            {
                ["memory.left"] = new object[] { (byte)1, (byte)2 },
                ["memory.right"] = new object[] { (byte)3, (byte)4 }
            }, new Dictionary<string, object>
            {
                ["input.left"] = false, ["input.index"] = 0, ["input.join-index"] = 2,
                ["input.left-value"] = (byte)9, ["input.right-value"] = (byte)8
            }, out var faultSnapshot, out var joinFault, out string? faultRefusal);
        Require(!faulted && joinFault is { Kind: "System.IndexOutOfRangeException", TargetId: "memory.left", Index: 2 } &&
            faultSnapshot is { Completed: false } && faultSnapshot.MemoryVersions!["memory.left"] == 2 &&
            faultSnapshot.MemoryVersions["memory.right"] == 3 &&
            faultSnapshot.State.Count == 0 && faultRefusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true,
            "post-phi bounds fault lost region versions or fault snapshot");
    }

    private static BehavioralEffectTransitionPrototype CreateOverlappingViews()
    {
        var left = new BehavioralEffectMemoryTarget("memory.left", Byte, 3, "shared", 0);
        var right = new BehavioralEffectMemoryTarget("memory.right", Byte, 3, "shared", 1);
        var values = new[]
        {
            new BehavioralEffectValue("input.left", Bool, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.left-index", Int32, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.right-index", Int32, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.left-value", Byte, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.right-first", Byte, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.right-final", Byte, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("arg.value", Byte, BehavioralEffectValueKind.BlockArgument),
            new BehavioralEffectValue("join.left-read", Byte, BehavioralEffectValueKind.MemoryRead),
            new BehavioralEffectValue("join.right-read", Byte, BehavioralEffectValueKind.MemoryRead)
        };
        BehavioralEffectPath[] paths =
        [
            new("path.left", [new("input.left", true)],
                [new BehavioralEffectWriteMemory(0, left.Id, 0, 1, "input.left-index", "input.left-value")],
                new Dictionary<string, int>(), "input.left-value",
                new Dictionary<string, int> { [left.Id] = 1, [right.Id] = 1 }),
            new("path.right", [new("input.left", false)],
                [new BehavioralEffectWriteMemory(0, right.Id, 0, 1, "input.right-index", "input.right-first"),
                 new BehavioralEffectWriteMemory(1, right.Id, 1, 2, "input.right-index", "input.right-final")],
                new Dictionary<string, int>(), "input.right-final",
                new Dictionary<string, int> { [left.Id] = 2, [right.Id] = 2 })
        ];
        var argument = new BehavioralBlockArgument("arg.value", "block.join", Byte,
            new Dictionary<string, string> { ["path.left"] = "input.left-value", ["path.right"] = "input.right-final" });
        var join = new BehavioralEffectJoin(argument, [],
            [new BehavioralEffectReadMemory(0, left.Id, 3, "input.left-index", "join.left-read"),
             new BehavioralEffectReadMemory(1, right.Id, 3, "input.right-index", "join.right-read")],
            new Dictionary<string, int>(), "join.right-read",
            new Dictionary<string, int> { [left.Id] = 3, [right.Id] = 3 });
        var memoryJoin = new BehavioralEffectMemoryJoin([new("memory-region:shared", 3,
            new Dictionary<string, int> { ["path.left"] = 1, ["path.right"] = 2 })]);
        return new("diagnostic-overlapping-view-memory-phi", values, [], [], [], paths, Byte, join,
            [left, right], [new(left.Id, right.Id, BehavioralEffectAliasDisposition.MayAlias)], memoryJoin);
    }

    private static BehavioralEffectTransitionPrototype CreateIndependentRegions()
    {
        var left = new BehavioralEffectMemoryTarget("memory.left", Byte, 2, "independent-left", 0);
        var right = new BehavioralEffectMemoryTarget("memory.right", Byte, 2, "independent-right", 0);
        var values = new[]
        {
            new BehavioralEffectValue("input.left", Bool, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.index", Int32, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.join-index", Int32, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.left-value", Byte, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("input.right-value", Byte, BehavioralEffectValueKind.Input),
            new BehavioralEffectValue("arg.value", Byte, BehavioralEffectValueKind.BlockArgument),
            new BehavioralEffectValue("join.left-read", Byte, BehavioralEffectValueKind.MemoryRead),
            new BehavioralEffectValue("join.right-read", Byte, BehavioralEffectValueKind.MemoryRead)
        };
        BehavioralEffectPath[] paths =
        [
            new("path.left", [new("input.left", true)],
                [new BehavioralEffectWriteMemory(0, left.Id, 0, 1, "input.index", "input.left-value")],
                new Dictionary<string, int>(), "input.left-value",
                new Dictionary<string, int> { [left.Id] = 1, [right.Id] = 0 }),
            new("path.right", [new("input.left", false)],
                [new BehavioralEffectWriteMemory(0, right.Id, 0, 1, "input.index", "input.right-value"),
                 new BehavioralEffectWriteMemory(1, right.Id, 1, 2, "input.index", "input.right-value")],
                new Dictionary<string, int>(), "input.right-value",
                new Dictionary<string, int> { [left.Id] = 0, [right.Id] = 2 })
        ];
        var argument = new BehavioralBlockArgument("arg.value", "block.join", Byte,
            new Dictionary<string, string> { ["path.left"] = "input.left-value", ["path.right"] = "input.right-value" });
        var join = new BehavioralEffectJoin(argument, [],
            [new BehavioralEffectReadMemory(0, left.Id, 2, "input.join-index", "join.left-read"),
             new BehavioralEffectReadMemory(1, right.Id, 3, "input.join-index", "join.right-read")],
            new Dictionary<string, int>(), "join.left-read",
            new Dictionary<string, int> { [left.Id] = 2, [right.Id] = 3 });
        var memoryJoin = new BehavioralEffectMemoryJoin(
        [
            new("memory-region:independent-left", 2,
                new Dictionary<string, int> { ["path.left"] = 1, ["path.right"] = 0 }),
            new("memory-region:independent-right", 3,
                new Dictionary<string, int> { ["path.left"] = 0, ["path.right"] = 2 })
        ]);
        return new("diagnostic-independent-region-memory-phi", values, [], [], [], paths, Byte, join,
            [left, right], [new(left.Id, right.Id, BehavioralEffectAliasDisposition.ProvenDisjoint)], memoryJoin);
    }

    private static BehavioralEffectTransitionPrototype Create()
    {
        BehavioralEffectValue[] values =
        [
            new("input.left", Bool, BehavioralEffectValueKind.Input),
            new("input.index", Int32, BehavioralEffectValueKind.Input),
            new("input.left-value", Byte, BehavioralEffectValueKind.Input),
            new("input.right-value", Byte, BehavioralEffectValueKind.Input),
            new("arg.value", Byte, BehavioralEffectValueKind.BlockArgument),
            new("join.read", Byte, BehavioralEffectValueKind.MemoryRead)
        ];
        var target = new BehavioralEffectMemoryTarget("memory.bytes", Byte, 4, "fixture", 0);
        BehavioralEffectPath[] paths =
        [
            new("path.left", [new("input.left", true)],
                [new BehavioralEffectWriteMemory(0, target.Id, 0, 1, "input.index", "input.left-value")],
                new Dictionary<string, int>(), "input.left-value", new Dictionary<string, int> { [target.Id] = 1 }),
            new("path.right", [new("input.left", false)],
                [new BehavioralEffectWriteMemory(0, target.Id, 0, 1, "input.index", "input.right-value")],
                new Dictionary<string, int>(), "input.right-value", new Dictionary<string, int> { [target.Id] = 1 })
        ];
        var block = new BehavioralBlockArgument("arg.value", "block.join", Byte,
            new Dictionary<string, string> { ["path.left"] = "input.left-value", ["path.right"] = "input.right-value" });
        var join = new BehavioralEffectJoin(block, [],
            [new BehavioralEffectWriteMemory(0, target.Id, 2, 3, "input.index", "arg.value"),
             new BehavioralEffectReadMemory(1, target.Id, 3, "input.index", "join.read")],
            new Dictionary<string, int>(), "join.read", new Dictionary<string, int> { [target.Id] = 3 });
        var memoryJoin = new BehavioralEffectMemoryJoin([new("memory-region:fixture", 2,
            new Dictionary<string, int> { ["path.left"] = 1, ["path.right"] = 1 })]);
        return new("diagnostic-memory-phi", values, [], [], [], paths, Byte, join,
            [target], [], memoryJoin);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
