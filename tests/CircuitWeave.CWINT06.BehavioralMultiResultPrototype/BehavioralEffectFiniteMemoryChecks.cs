using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static partial class BehavioralEffectTransitionPrototypeChecks
{
    private static void CheckFiniteMemory(BehavioralEffectTransitionPrototypeValidator validator)
    {
        BehavioralEffectTransitionPrototype model = CreateMemoryModel();
        Accept(validator, model, "finite byte memory read/write transition");
        int comparisons = 0;
        for (int index = 0; index < 4; index++)
        for (int writeIndex = 0; writeIndex < 4; writeIndex++)
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            byte[] oracle = Enumerable.Range(0, 4)
                .Select(cell => (byte)(value + cell * 53 + index * 17 + writeIndex * 29)).ToArray();
            byte[] original = [.. oracle];
            byte expectedReadBefore = oracle[index];
            oracle[writeIndex] = (byte)value;
            byte expectedReadAfter = oracle[index];
            IReadOnlyList<object> image = original.Cast<object>().ToArray();
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>> { ["memory.bytes"] = image },
                new Dictionary<string, object>
                {
                    ["input.index"] = index,
                    ["input.write-index"] = writeIndex,
                    ["input.value"] = (byte)value
                }, out var result, out var fault, out string? refusal);
            Require(evaluated && fault is null && refusal is null && result is not null &&
                Equals(result.ReturnValue, expectedReadAfter) &&
                Equals(result.SsaValues!["memory.read.before"], expectedReadBefore) &&
                Equals(result.Memory!["memory.bytes"][index], expectedReadAfter) &&
                result.Memory["memory.bytes"].Select(item => (byte)item)
                    .SequenceEqual(oracle) &&
                result.OperationTrace.SequenceEqual(new[]
                {
                    $"ReadMemory:memory.bytes[{index}]@0",
                    $"WriteMemory:memory.bytes[{writeIndex}]@0->1",
                    $"ReadMemory:memory.bytes[{index}]@1"
                }) && image.Select(item => (byte)item).SequenceEqual(original) &&
                expectedReadBefore == original[index],
                $"Finite memory transition disagreed with the independent array oracle at read={index}, write={writeIndex}, value={value}: {refusal}");
            comparisons++;
        }

        foreach (int badIndex in new[] { -1, 4, int.MinValue, int.MaxValue })
        {
            string? csharpReadFault = CaptureArrayFault(badIndex, write: false);
            IReadOnlyList<object> image = new object[] { (byte)10, (byte)20, (byte)30, (byte)40 };
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>> { ["memory.bytes"] = image },
                new Dictionary<string, object>
                {
                    ["input.index"] = badIndex,
                    ["input.write-index"] = 0,
                    ["input.value"] = (byte)99
                }, out var result, out var fault, out string? refusal);
            Require(csharpReadFault == "System.IndexOutOfRangeException" && !evaluated && result is null && fault ==
                    new BehavioralEffectFault(csharpReadFault, "memory.bytes", badIndex) &&
                refusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true &&
                image.SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }),
                "Out-of-bounds read did not return the exact explicit fault without mutating its input image.");
        }

        IReadOnlyList<object> writeFaultImage = new object[] { (byte)10, (byte)20, (byte)30, (byte)40 };
        string? csharpWriteFault = CaptureArrayFault(4, write: true);
        bool writeFault = validator.TryEvaluateWithMemory(model,
            new Dictionary<string, object>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<object>> { ["memory.bytes"] = writeFaultImage },
            new Dictionary<string, object>
            {
                ["input.index"] = 0,
                ["input.write-index"] = 4,
                ["input.value"] = (byte)99
            }, out var faultResult, out var writeFaultKind, out string? writeRefusal);
        Require(csharpWriteFault == "System.IndexOutOfRangeException" && !writeFault && faultResult is null &&
            writeFaultKind == new BehavioralEffectFault(csharpWriteFault, "memory.bytes", 4) &&
            writeRefusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true &&
            writeFaultImage.SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }),
            "Out-of-bounds write mutated the caller's memory image or lost its fault boundary.");

        BehavioralEffectPath path = model.Paths[0];
        BehavioralEffectOperation[] staleRead = [path.Operations[0], path.Operations[1],
            ((BehavioralEffectReadMemory)path.Operations[2]) with { MemoryVersion = 0 }];
        Refuse(validator, model with { Paths = [path with { Operations = staleRead }] },
            "stale memory read after write");

        BehavioralEffectOperation[] reordered = [path.Operations[1] with { Order = 0 },
            path.Operations[0] with { Order = 1 }, path.Operations[2] with { Order = 2 }];
        Refuse(validator, model with { Paths = [path with { Operations = reordered }] },
            "write moved before memory read");

        BehavioralEffectValue[] wrongIndexType = model.Values.Select(value => value.Id == "input.index"
            ? value with { Type = Byte } : value).ToArray();
        Refuse(validator, model with { Values = wrongIndexType }, "non-int32 memory index");
        Refuse(validator, model with { MemoryTargets = [new("memory.bytes", Byte, int.MaxValue)] },
            "unbounded or excessive memory extent");
        Refuse(validator, model with { Paths = [path with { ReturnMemoryVersions =
            new Dictionary<string, int> { ["memory.bytes"] = 0 } }] },
            "stale returned memory version");
        Refuse(validator, model with { Paths = [path with { ReturnMemoryVersions = null }] },
            "missing returned memory version");
        Refuse(validator, model with { Join = new BehavioralEffectJoin(
            new("memory.join", "other", Byte, new Dictionary<string, string>()), [], [],
            new Dictionary<string, int>(), "memory.read.after") }, "memory CFG join without memory phi");

        bool legacyCall = validator.TryEvaluate(model,
            new Dictionary<string, object>(StringComparer.Ordinal),
            new Dictionary<string, object>
            {
                ["input.index"] = 0,
                ["input.write-index"] = 0,
                ["input.value"] = (byte)1
            }, out var legacyResult, out _);
        Require(!legacyCall && legacyResult is null,
            "Memory evaluation silently accepted a call that omitted the required initial memory image.");

        bool badImage = validator.TryEvaluateWithMemory(model,
            new Dictionary<string, object>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<object>>
            {
                ["memory.bytes"] = new object[] { (byte)1, (byte)2, (byte)3 }
            },
            new Dictionary<string, object>
            {
                ["input.index"] = 0,
                ["input.write-index"] = 0,
                ["input.value"] = (byte)9
            }, out var badImageResult, out _, out _);
        Require(!badImage && badImageResult is null,
            "Wrong-extent initial memory image was accepted.");

        bool nullImage = validator.TryEvaluateWithMemory(model,
            new Dictionary<string, object>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<object>>
            {
                ["memory.bytes"] = null!
            },
            new Dictionary<string, object>
            {
                ["input.index"] = 0,
                ["input.write-index"] = 0,
                ["input.value"] = (byte)9
            }, out var nullImageResult, out _, out _);
        Require(!nullImage && nullImageResult is null,
            "Null initial memory image was accepted or dereferenced.");

        Console.WriteLine($"DiagnosticOnly finite memory PASS comparisons={comparisons} extent=4 " +
            "orderedReadWrite=true boundsFault=System.IndexOutOfRangeException CFGJoin=refused");
    }

    private static string? CaptureArrayFault(int index, bool write)
    {
        byte[] array = [1, 2, 3, 4];
        try
        {
            if (write) array[index] = 9;
            else _ = array[index];
            return null;
        }
        catch (Exception exception)
        {
            return exception.GetType().FullName;
        }
    }

    private static BehavioralEffectTransitionPrototype CreateMemoryModel() =>
        new("synthetic.finite-byte-memory.read-write", [
                new("input.index", Int32, BehavioralEffectValueKind.Input),
                new("input.write-index", Int32, BehavioralEffectValueKind.Input),
                new("input.value", Byte, BehavioralEffectValueKind.Input),
                new("memory.read.before", Byte, BehavioralEffectValueKind.MemoryRead),
                new("memory.read.after", Byte, BehavioralEffectValueKind.MemoryRead)
            ], [], [], [], [new("single", [], [
                new BehavioralEffectReadMemory(0, "memory.bytes", 0, "input.index", "memory.read.before"),
                new BehavioralEffectWriteMemory(1, "memory.bytes", 0, 1,
                    "input.write-index", "input.value"),
                new BehavioralEffectReadMemory(2, "memory.bytes", 1, "input.index", "memory.read.after")
            ], new Dictionary<string, int>(StringComparer.Ordinal), "memory.read.after",
                new Dictionary<string, int> { ["memory.bytes"] = 1 })], Byte,
            MemoryTargets: [new("memory.bytes", Byte, 4)]);
}
