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
            Require(csharpReadFault == "System.IndexOutOfRangeException" && !evaluated &&
                result is { Completed: false, ReturnValue: null } && fault ==
                    new BehavioralEffectFault(csharpReadFault, "memory.bytes", badIndex) &&
                result.Memory!["memory.bytes"].SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }) &&
                result.MemoryVersions!["memory.bytes"] == 0 &&
                result.OperationTrace[^1] == $"Fault:{csharpReadFault}:memory.bytes[{badIndex}]" &&
                refusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true &&
                image.SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }),
                "Out-of-bounds read did not return its explicit fault snapshot without mutating its input image.");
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
        Require(csharpWriteFault == "System.IndexOutOfRangeException" && !writeFault &&
            faultResult is { Completed: false, ReturnValue: null } &&
            writeFaultKind == new BehavioralEffectFault(csharpWriteFault, "memory.bytes", 4) &&
            faultResult.Memory!["memory.bytes"].SequenceEqual(writeFaultImage) &&
            faultResult.MemoryVersions!["memory.bytes"] == 0 &&
            writeRefusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true &&
            writeFaultImage.SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }),
            "Out-of-bounds write mutated memory or lost the exact fault snapshot.");

        CheckPartialWriteFaultBoundary(validator, model);

        BehavioralEffectPath path = model.Paths[0];
        Refuse(validator, model with
        {
            MemoryTargets = [null!]
        }, "null memory target descriptor");
        Refuse(validator, model with { Paths = [path with
        {
            Operations = [((BehavioralEffectReadMemory)path.Operations[0]) with { TargetId = null! },
                path.Operations[1], path.Operations[2]]
        }] }, "null memory operation target id");
        foreach (var (readMutation, name) in new (Func<BehavioralEffectReadMemory, BehavioralEffectReadMemory> Mutation,
                     string Name)[]
                 {
                     (read => read with { IndexValueId = null! }, "null memory read index id"),
                     (read => read with { ResultValueId = null! }, "null memory read result id")
                 })
        {
            BehavioralEffectOperation[] operations = [readMutation((BehavioralEffectReadMemory)path.Operations[0]),
                path.Operations[1], path.Operations[2]];
            Refuse(validator, model with { Paths = [path with { Operations = operations }] }, name);
        }
        foreach (var (writeMutation, name) in new (Func<BehavioralEffectWriteMemory, BehavioralEffectWriteMemory> Mutation,
                     string Name)[]
                 {
                     (write => write with { IndexValueId = null! }, "null memory write index id"),
                     (write => write with { ValueId = null! }, "null memory write value id")
                 })
        {
            BehavioralEffectOperation[] operations = [path.Operations[0],
                writeMutation((BehavioralEffectWriteMemory)path.Operations[1]), path.Operations[2]];
            Refuse(validator, model with { Paths = [path with { Operations = operations }] }, name);
        }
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

        bool nullImageMap = validator.TryEvaluateWithMemory(model,
            new Dictionary<string, object>(StringComparer.Ordinal), null!,
            new Dictionary<string, object>
            {
                ["input.index"] = 0,
                ["input.write-index"] = 0,
                ["input.value"] = (byte)9
            }, out var nullImageMapResult, out _, out _);
        Require(!nullImageMap && nullImageMapResult is null,
            "Null initial memory map was accepted or dereferenced.");

        BehavioralEffectTransitionPrototype aliasModel = CreateAliasedMemoryModel();
        Accept(validator, aliasModel, "overlapping memory views with shared backing");
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            object[] leftImage = [ (byte)10, (byte)11, (byte)12, (byte)13 ];
            object[] rightImage = [ (byte)12, (byte)13 ];
            bool aliasRun = validator.TryEvaluateWithMemory(aliasModel,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = leftImage,
                    ["memory.right"] = rightImage
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = 2,
                    ["input.write-index"] = 0,
                    ["input.value"] = (byte)value
                }, out var aliasResult, out _, out string? aliasRefusal);
            Require(aliasRun && aliasResult is not null && Equals(aliasResult.ReturnValue, (byte)value) &&
                Equals(aliasResult.SsaValues!["memory.read.before"], (byte)12) &&
                Equals(aliasResult.Memory!["memory.left"][2], (byte)value) &&
                Equals(aliasResult.Memory["memory.right"][0], (byte)value) &&
                aliasResult.OperationTrace.SequenceEqual(new[]
                {
                    "ReadMemory:memory.left[2]@0",
                    "WriteMemory:memory.right[0]@0->1",
                    "ReadMemory:memory.left[2]@1"
                }) && leftImage[2].Equals((byte)12) && rightImage[0].Equals((byte)12),
                $"Overlapping views did not share byte/version or mutated an input image: {aliasRefusal}");
        }
        BehavioralEffectOperation[] staleAliasRead = [aliasModel.Paths[0].Operations[0],
            aliasModel.Paths[0].Operations[1],
            ((BehavioralEffectReadMemory)aliasModel.Paths[0].Operations[2]) with { MemoryVersion = 0 }];
        Refuse(validator, aliasModel with
        {
            Paths = [aliasModel.Paths[0] with { Operations = staleAliasRead }]
        }, "stale cross-view read after alias write");

        BehavioralEffectTransitionPrototype wawModel = CreateAliasedMemoryWawModel();
        Accept(validator, wawModel, "WAW version chain across overlapping memory views");
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            var images = new Dictionary<string, IReadOnlyList<object>>
            {
                ["memory.left"] = new object[] { (byte)10, (byte)11, (byte)12, (byte)13 },
                ["memory.right"] = new object[] { (byte)12, (byte)13 }
            };
            bool wawRun = validator.TryEvaluateWithMemory(wawModel,
                new Dictionary<string, object>(StringComparer.Ordinal), images,
                new Dictionary<string, object>
                {
                    ["input.index"] = 2,
                    ["input.write-index"] = 0,
                    ["input.first-value"] = (byte)(value ^ 0xA5),
                    ["input.second-value"] = (byte)value
                }, out var wawResult, out _, out string? wawRefusal);
            Require(wawRun && wawResult is not null && Equals(wawResult.ReturnValue, (byte)value) &&
                Equals(wawResult.SsaValues!["memory.read.before"], (byte)12) &&
                Equals(wawResult.Memory!["memory.left"][2], (byte)value) &&
                Equals(wawResult.Memory["memory.right"][0], (byte)value) &&
                wawResult.OperationTrace.SequenceEqual(new[]
                {
                    "ReadMemory:memory.left[2]@0",
                    "WriteMemory:memory.left[2]@0->1",
                    "WriteMemory:memory.right[0]@1->2",
                    "ReadMemory:memory.left[2]@2"
                }), $"Aliased WAW chain failed at value {value}: {wawRefusal}");
        }

        BehavioralEffectTransitionPrototype disjointModel = CreateDisjointMemoryModel();
        Accept(validator, disjointModel, "disjoint windows with shared backing version");
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            bool disjointRun = validator.TryEvaluateWithMemory(disjointModel,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = new object[] { (byte)10, (byte)11 },
                    ["memory.right"] = new object[] { (byte)12, (byte)13 }
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = 0,
                    ["input.write-index"] = 0,
                    ["input.value"] = (byte)value
                }, out var disjointResult, out _, out string? disjointRefusal);
            Require(disjointRun && disjointResult is not null && Equals(disjointResult.ReturnValue, (byte)12) &&
                Equals(disjointResult.Memory!["memory.left"][0], (byte)value) &&
                Equals(disjointResult.Memory["memory.left"][1], (byte)11) &&
                Equals(disjointResult.Memory["memory.right"][0], (byte)12) &&
                Equals(disjointResult.Memory["memory.right"][1], (byte)13) &&
                disjointResult.OperationTrace.SequenceEqual(new[]
                {
                    "ReadMemory:memory.left[0]@0",
                    "WriteMemory:memory.left[0]@0->1",
                    "ReadMemory:memory.right[0]@1"
                }), $"Disjoint views lost backing isolation/shared version at value {value}: {disjointRefusal}");
        }

        BehavioralEffectTransitionPrototype isolatedModel = CreateSeparateMemoryRegionsModel();
        Accept(validator, isolatedModel, "separate memory backing region isolation");
        foreach (byte value in new byte[] { 0, 1, 128, 255 })
        {
            bool isolatedRun = validator.TryEvaluateWithMemory(isolatedModel,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = new object[] { (byte)10, (byte)11 },
                    ["memory.right"] = new object[] { (byte)20, (byte)21 }
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = 0,
                    ["input.write-index"] = 0,
                    ["input.value"] = value
                }, out var isolatedResult, out _, out string? isolatedRefusal);
            Require(isolatedRun && isolatedResult is not null && Equals(isolatedResult.ReturnValue, (byte)20) &&
                Equals(isolatedResult.Memory!["memory.left"][0], value) &&
                Equals(isolatedResult.Memory["memory.right"][0], (byte)20) &&
                isolatedResult.OperationTrace.SequenceEqual(new[]
                {
                    "ReadMemory:memory.left[0]@0",
                    "WriteMemory:memory.left[0]@0->1",
                    "ReadMemory:memory.right[0]@0"
                }), $"Distinct storage regions interacted at value {value}: {isolatedRefusal}");
        }

        Require(validator.TryEvaluateWithMemory(aliasModel,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = new object[] { (byte)10, (byte)11, (byte)12, (byte)13 },
                    ["memory.right"] = new object[] { (byte)99, (byte)13 }
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = 0, ["input.write-index"] = 0, ["input.value"] = (byte)7
                }, out _, out _, out _ ) == false,
            "Conflicting overlapping initial memory views were accepted.");
        foreach (BehavioralEffectAliasDisposition disposition in new[]
                 { BehavioralEffectAliasDisposition.ProvenDisjoint, BehavioralEffectAliasDisposition.Unknown })
            Refuse(validator, aliasModel with
            {
                MemoryAliasProofs = [new("memory.left", "memory.right", disposition)]
            }, $"incorrect overlap proof {disposition}");
        Refuse(validator, aliasModel with { MemoryAliasProofs = [] }, "missing memory alias proof");

        BehavioralEffectPath aliasPath = aliasModel.Paths[0];
        var viewFaultOps = new BehavioralEffectOperation[]
        {
            new BehavioralEffectReadMemory(0, "memory.right", 0, "input.write-index", "memory.read.before"),
            new BehavioralEffectWriteMemory(1, "memory.right", 0, 1, "input.write-index", "input.value"),
            new BehavioralEffectReadMemory(2, "memory.left", 1, "input.index", "memory.read.after")
        };
        BehavioralEffectTransitionPrototype viewFaultModel = aliasModel with
        {
            Paths = [aliasPath with { Operations = viewFaultOps }]
        };
        bool viewFault = validator.TryEvaluateWithMemory(viewFaultModel,
            new Dictionary<string, object>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<object>>
            {
                ["memory.left"] = new object[] { (byte)10, (byte)11, (byte)12, (byte)13 },
                ["memory.right"] = new object[] { (byte)12, (byte)13 }
            }, new Dictionary<string, object>
            {
                ["input.index"] = 0, ["input.write-index"] = 2, ["input.value"] = (byte)77
            }, out BehavioralEffectEvaluation? viewFaultResult, out BehavioralEffectFault? viewBoundsFault, out _);
        Require(!viewFault && viewBoundsFault == new BehavioralEffectFault(
            "System.IndexOutOfRangeException", "memory.right", 2) &&
            viewFaultResult is { Completed: false } &&
            viewFaultResult.Memory!["memory.left"].SequenceEqual(new object[] { (byte)10, (byte)11, (byte)12, (byte)13 }) &&
            viewFaultResult.MemoryVersions!["memory.left"] == 0 &&
            viewFaultResult.OperationTrace[^1] == "Fault:System.IndexOutOfRangeException:memory.right[2]",
            "View-relative OOB did not fault when the same backing address existed in a wider view.");

        Console.WriteLine($"DiagnosticOnly finite memory PASS comparisons={comparisons} extent=4 aliasComparisons=256 " +
            "wawComparisons=256 disjointComparisons=256 separateRegionComparisons=4 " +
            "orderedReadWrite=true boundsFault=System.IndexOutOfRangeException CFGJoin=refused");
    }

    private static void CheckPartialWriteFaultBoundary(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype baseline)
    {
        BehavioralEffectPath path = baseline.Paths[0];
        BehavioralEffectWriteMemory write = (BehavioralEffectWriteMemory)path.Operations[1];
        BehavioralEffectReadMemory faultRead = (BehavioralEffectReadMemory)path.Operations[0];
        BehavioralEffectReadMemory readAfter = (BehavioralEffectReadMemory)path.Operations[2];
        BehavioralEffectWriteState stateWrite = new(0, "fixture.counter", 0, 1, "input.value");
        BehavioralEffectTransitionPrototype writeThenFault = baseline with
        {
            ModelName = "synthetic.finite-byte-memory.write-before-fault",
            StateTargets = [new("fixture.counter", Byte)],
            Paths = [path with
            {
                Operations = [
                    stateWrite,
                    write with { Order = 1 },
                    faultRead with { Order = 2, MemoryVersion = 1 },
                    readAfter with { Order = 3, MemoryVersion = 1 }
                ],
                ReturnStateVersions = new Dictionary<string, int> { ["fixture.counter"] = 1 }
            }]
        };
        byte[] oracle = [10, 20, 30, 40];
        byte oracleCounter = 5;
        IReadOnlyList<object> callerImage = oracle.Cast<object>().ToArray();
        oracleCounter = 77;
        oracle[2] = 77;
        bool oracleFaulted = false;
        try { _ = oracle[4]; }
        catch (IndexOutOfRangeException) { oracleFaulted = true; }
        bool writeFaulted = validator.TryEvaluateWithMemory(writeThenFault,
            new Dictionary<string, object> { ["fixture.counter"] = (byte)5 },
            new Dictionary<string, IReadOnlyList<object>> { ["memory.bytes"] = callerImage },
            new Dictionary<string, object>
            {
                ["input.index"] = 4, ["input.write-index"] = 2, ["input.value"] = (byte)77
            }, out BehavioralEffectEvaluation? partial, out BehavioralEffectFault? writeThenFaultKind,
            out string? writeThenFaultRefusal);
        Require(oracleFaulted && !writeFaulted &&
            writeThenFaultKind == new BehavioralEffectFault("System.IndexOutOfRangeException", "memory.bytes", 4) &&
            partial is { Completed: false, ReturnValue: null } &&
            Equals(partial.State["fixture.counter"], oracleCounter) &&
            partial.StateVersions!["fixture.counter"] == 1 &&
            partial.Memory!["memory.bytes"].SequenceEqual(oracle.Cast<object>()) &&
            partial.MemoryVersions!["memory.bytes"] == 1 &&
            partial.OperationTrace.SequenceEqual(new[]
            {
                "WriteState:fixture.counter@0->1",
                "WriteMemory:memory.bytes[2]@0->1",
                "Fault:System.IndexOutOfRangeException:memory.bytes[4]"
            }) && callerImage.SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }) &&
            writeThenFaultRefusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true,
            "Write-before-fault did not preserve the exact partial state/version/trace from the independent array oracle.");

        BehavioralEffectTransitionPrototype faultThenWrite = writeThenFault with
        {
            ModelName = "synthetic.finite-byte-memory.fault-before-write",
            Paths = [path with
            {
                Operations = [
                    faultRead with { Order = 0, MemoryVersion = 0 },
                    stateWrite with { Order = 1 },
                    write with { Order = 2 },
                    readAfter with { Order = 3, MemoryVersion = 1 }
                ],
                ReturnStateVersions = new Dictionary<string, int> { ["fixture.counter"] = 1 }
            }]
        };
        bool earlyFaulted = validator.TryEvaluateWithMemory(faultThenWrite,
            new Dictionary<string, object> { ["fixture.counter"] = (byte)5 },
            new Dictionary<string, IReadOnlyList<object>> { ["memory.bytes"] = callerImage },
            new Dictionary<string, object>
            {
                ["input.index"] = 4, ["input.write-index"] = 2, ["input.value"] = (byte)77
            }, out BehavioralEffectEvaluation? beforeWrite, out _, out _);
        Require(!earlyFaulted && beforeWrite is { Completed: false } &&
            Equals(beforeWrite.State["fixture.counter"], (byte)5) &&
            beforeWrite.StateVersions!["fixture.counter"] == 0 &&
            beforeWrite.Memory!["memory.bytes"].SequenceEqual(callerImage) &&
            beforeWrite.MemoryVersions!["memory.bytes"] == 0 &&
            beforeWrite.OperationTrace.SequenceEqual(new[]
                { "Fault:System.IndexOutOfRangeException:memory.bytes[4]" }),
            "Fault-before-write incorrectly committed the later write.");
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

    private static BehavioralEffectTransitionPrototype CreateAliasedMemoryModel() =>
        new("synthetic.finite-byte-memory.alias", [
                new("input.index", Int32, BehavioralEffectValueKind.Input),
                new("input.write-index", Int32, BehavioralEffectValueKind.Input),
                new("input.value", Byte, BehavioralEffectValueKind.Input),
                new("memory.read.before", Byte, BehavioralEffectValueKind.MemoryRead),
                new("memory.read.after", Byte, BehavioralEffectValueKind.MemoryRead)
            ], [], [], [], [new("single", [], [
                new BehavioralEffectReadMemory(0, "memory.left", 0, "input.index", "memory.read.before"),
                new BehavioralEffectWriteMemory(1, "memory.right", 0, 1,
                    "input.write-index", "input.value"),
                new BehavioralEffectReadMemory(2, "memory.left", 1, "input.index", "memory.read.after")
            ], new Dictionary<string, int>(StringComparer.Ordinal), "memory.read.after",
                new Dictionary<string, int> { ["memory.left"] = 1, ["memory.right"] = 1 })], Byte,
            MemoryTargets:
            [
                new("memory.left", Byte, 4, "storage.bytes", 0),
                new("memory.right", Byte, 2, "storage.bytes", 2)
            ],
            MemoryAliasProofs: [new("memory.left", "memory.right", BehavioralEffectAliasDisposition.MayAlias)]);

    private static BehavioralEffectTransitionPrototype CreateAliasedMemoryWawModel() =>
        new("synthetic.finite-byte-memory.alias-waw", [
                new("input.index", Int32, BehavioralEffectValueKind.Input),
                new("input.write-index", Int32, BehavioralEffectValueKind.Input),
                new("input.first-value", Byte, BehavioralEffectValueKind.Input),
                new("input.second-value", Byte, BehavioralEffectValueKind.Input),
                new("memory.read.before", Byte, BehavioralEffectValueKind.MemoryRead),
                new("memory.read.after", Byte, BehavioralEffectValueKind.MemoryRead)
            ], [], [], [], [new("single", [], [
                new BehavioralEffectReadMemory(0, "memory.left", 0, "input.index", "memory.read.before"),
                new BehavioralEffectWriteMemory(1, "memory.left", 0, 1,
                    "input.index", "input.first-value"),
                new BehavioralEffectWriteMemory(2, "memory.right", 1, 2,
                    "input.write-index", "input.second-value"),
                new BehavioralEffectReadMemory(3, "memory.left", 2, "input.index", "memory.read.after")
            ], new Dictionary<string, int>(StringComparer.Ordinal), "memory.read.after",
                new Dictionary<string, int> { ["memory.left"] = 2, ["memory.right"] = 2 })], Byte,
            MemoryTargets:
            [
                new("memory.left", Byte, 4, "storage.bytes", 0),
                new("memory.right", Byte, 2, "storage.bytes", 2)
            ],
            MemoryAliasProofs: [new("memory.left", "memory.right", BehavioralEffectAliasDisposition.MayAlias)]);

    private static BehavioralEffectTransitionPrototype CreateDisjointMemoryModel() =>
        new("synthetic.finite-byte-memory.disjoint-shared-version", [
                new("input.index", Int32, BehavioralEffectValueKind.Input),
                new("input.write-index", Int32, BehavioralEffectValueKind.Input),
                new("input.value", Byte, BehavioralEffectValueKind.Input),
                new("memory.read.before", Byte, BehavioralEffectValueKind.MemoryRead),
                new("memory.read.after", Byte, BehavioralEffectValueKind.MemoryRead)
            ], [], [], [], [new("single", [], [
                new BehavioralEffectReadMemory(0, "memory.left", 0, "input.index", "memory.read.before"),
                new BehavioralEffectWriteMemory(1, "memory.left", 0, 1,
                    "input.write-index", "input.value"),
                new BehavioralEffectReadMemory(2, "memory.right", 1, "input.index", "memory.read.after")
            ], new Dictionary<string, int>(StringComparer.Ordinal), "memory.read.after",
                new Dictionary<string, int> { ["memory.left"] = 1, ["memory.right"] = 1 })], Byte,
            MemoryTargets:
            [
                new("memory.left", Byte, 2, "storage.bytes", 0),
                new("memory.right", Byte, 2, "storage.bytes", 2)
            ],
            MemoryAliasProofs: [new("memory.left", "memory.right", BehavioralEffectAliasDisposition.ProvenDisjoint)]);

    private static BehavioralEffectTransitionPrototype CreateSeparateMemoryRegionsModel() =>
        new("synthetic.finite-byte-memory.separate-regions", [
                new("input.index", Int32, BehavioralEffectValueKind.Input),
                new("input.write-index", Int32, BehavioralEffectValueKind.Input),
                new("input.value", Byte, BehavioralEffectValueKind.Input),
                new("memory.read.before", Byte, BehavioralEffectValueKind.MemoryRead),
                new("memory.read.after", Byte, BehavioralEffectValueKind.MemoryRead)
            ], [], [], [], [new("single", [], [
                new BehavioralEffectReadMemory(0, "memory.left", 0, "input.index", "memory.read.before"),
                new BehavioralEffectWriteMemory(1, "memory.left", 0, 1,
                    "input.write-index", "input.value"),
                new BehavioralEffectReadMemory(2, "memory.right", 0, "input.index", "memory.read.after")
            ], new Dictionary<string, int>(StringComparer.Ordinal), "memory.read.after",
                new Dictionary<string, int> { ["memory.left"] = 1, ["memory.right"] = 0 })], Byte,
            MemoryTargets:
            [
                new("memory.left", Byte, 2, "storage.left", 0),
                new("memory.right", Byte, 2, "storage.right", 0)
            ],
            MemoryAliasProofs: [new("memory.left", "memory.right", BehavioralEffectAliasDisposition.ProvenDisjoint)]);
}
