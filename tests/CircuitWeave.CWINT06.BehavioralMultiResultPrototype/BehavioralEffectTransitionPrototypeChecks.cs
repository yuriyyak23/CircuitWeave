using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Model-level checks only; these do not extract or lower Actual8080 ADC.</summary>
internal static partial class BehavioralEffectTransitionPrototypeChecks
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType Byte = new("byte", 8, false, false);
    private static readonly BehavioralScalarType Int32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    public static void Run(Microsoft.CodeAnalysis.Compilation compilation, Microsoft.CodeAnalysis.IMethodSymbol method,
        Microsoft.CodeAnalysis.Compilation toggleCompilation, Microsoft.CodeAnalysis.IMethodSymbol toggleMethod,
        Microsoft.CodeAnalysis.IMethodSymbol earlyToggleMethod,
        Microsoft.CodeAnalysis.Compilation conjunctionToggleCompilation,
        Microsoft.CodeAnalysis.IMethodSymbol conjunctionToggleMethod,
        Microsoft.CodeAnalysis.Compilation repeatedToggleCompilation,
        Microsoft.CodeAnalysis.IMethodSymbol repeatedToggleMethod)
    {
        BehavioralEffectTransitionPrototype carryModel = CreateCarryShapedModel();
        BehavioralEffectTransitionPrototypeValidator validator = new();
        Accept(validator, carryModel, "Carry-shaped diamond");
        CheckCarryOracle(validator, carryModel);
        CheckMutations(validator, carryModel);
        CheckComputeOrderMutation(validator, carryModel);

        BehavioralEffectTransitionPrototype branchReadModel = CreateBranchLocalReadModel();
        Accept(validator, branchReadModel, "branch-local ReadState");
        CheckBranchLocalReadOracle(validator, branchReadModel);
        CheckBranchLocalReadMutation(validator, branchReadModel);

        var binding = BehavioralHelperBinding.Bind(compilation, method)
            ?? throw new InvalidDataException("Expected a total scalar increment helper.");
        validator = new(binding);
        BehavioralEffectTransitionPrototype counterModel = CreateEnabledCounterModel(binding);
        Accept(validator, counterModel, "non-8080 enabled-counter/clear");
        CheckCounterOracle(validator, counterModel);
        CheckHelperMutations(validator, counterModel);
        CheckCounterJoin(validator, counterModel);
        CheckToggleFsm(validator, toggleCompilation, toggleMethod);
        CheckToggleEarlyReturn(validator, toggleCompilation, earlyToggleMethod);
        CheckToggleConjunction(validator, conjunctionToggleCompilation, conjunctionToggleMethod);
        CheckToggleTwice(validator, repeatedToggleCompilation, repeatedToggleMethod);
        CheckPackedStateSlices(validator);
        CheckSharedBackingRegion(validator);
        CheckFiniteMemory(validator);
        CheckSourceDerivedFiniteMemory(validator);
        CheckSourceDerivedMemoryAliases(validator);
        CheckSourceDerivedPartialOverlapWindow(validator);
        Console.WriteLine($"Counter helper={binding.Symbol} semanticSha256={binding.SemanticTextSha256} fault=TotalNonThrowing");

        Console.WriteLine("DiagnosticOnly effect-transition prototype PASS; models=carry-shaped,branch-local-read,non8080-counter-repeated-helper-writes,non8080-toggle-fsm,non8080-conjunction-toggle,non8080-repeated-write-toggle; stateReadsAndWritesOrdered=true; predicatePartition=true; mutations=passed; actualOpsADC=NotLowered; HWIR=NotRun.");
    }

    private static void CheckSourceDerivedFiniteMemory(BehavioralEffectTransitionPrototypeValidator validator)
    {
        const string fixture = "public static class Fixture { public static byte Exchange(byte[] memory, int readIndex, int writeIndex, byte value) { byte before = memory[readIndex]; memory[writeIndex] = value; return memory[readIndex]; } public static byte Other(byte[] memory, int readIndex, int writeIndex, byte value) => memory[readIndex]; }";
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(fixture);
        string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var refs = paths.Select(path => MetadataReference.CreateFromFile(path));
        Compilation compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("R38MemoryFixture", [tree], refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Pinned byte-array source fixture has compilation errors.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Exchange").OfType<IMethodSymbol>().Single();
        RoslynByteArrayTransitionProjectionResult projection = RoslynByteArrayTransitionProjection.TryBuild(compilation, method);
        Require(projection.Accepted && projection.ArrayParameter == "memory" &&
            projection.ReadIndexParameter == "readIndex" && projection.WriteIndexParameter == "writeIndex" &&
            projection.ValueParameter == "value" && projection.OrderedEffects.SequenceEqual(
                ["ReadMemory@v0", "WriteMemory@v0->v1", "ReadMemory@v1"]),
            "Pinned byte-array source projection did not bind exact operands and effect order: " + projection.Refusal);
        BehavioralEffectOperation[] projectedOps = CreateMemoryModel().Paths[0].Operations.ToArray();
        Require(projection.OrderedEffects.Count == projectedOps.Length &&
            projectedOps[0] is BehavioralEffectReadMemory first && first.IndexValueId == "input.index" &&
            projectedOps[1] is BehavioralEffectWriteMemory write && write.IndexValueId == "input.write-index" &&
            projectedOps[2] is BehavioralEffectReadMemory last && last.IndexValueId == "input.index" &&
            projection.ReadIndexParameter == "readIndex" && projection.WriteIndexParameter == "writeIndex",
            "Source-bound index roles and ordered effects did not match the bounded transition model.");
        IMethodSymbol other = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Other").OfType<IMethodSymbol>().Single();
        Require(!RoslynByteArrayTransitionProjection.TryBuild(compilation, other).Accepted,
            "Projection accepted a method without the required ordered write transition.");
        string changed = fixture.Replace("memory[writeIndex] = value", "memory[readIndex] = value", StringComparison.Ordinal);
        var changedTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(changed);
        Compilation changedCompilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("R38MemoryMutant", [changedTree], refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        IMethodSymbol changedMethod = changedCompilation.GetTypeByMetadataName("Fixture")!.GetMembers("Exchange").OfType<IMethodSymbol>().Single();
        Require(!RoslynByteArrayTransitionProjection.TryBuild(changedCompilation, changedMethod).Accepted,
            "Source projection accepted a changed write-index operand.");
        string wrongRead = fixture.Replace("memory[readIndex]", "memory[writeIndex]", StringComparison.Ordinal);
        var wrongReadTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(wrongRead);
        Compilation wrongReadCompilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("R38ReadMutant", [wrongReadTree], refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        IMethodSymbol wrongReadMethod = wrongReadCompilation.GetTypeByMetadataName("Fixture")!.GetMembers("Exchange").OfType<IMethodSymbol>().Single();
        Require(!RoslynByteArrayTransitionProjection.TryBuild(wrongReadCompilation, wrongReadMethod).Accepted,
            "Source projection accepted a changed read-index operand.");

        using var pe = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Pinned byte-array source fixture did not emit: " +
            string.Join(" | ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        System.Reflection.Assembly assembly = System.Reflection.Assembly.Load(pe.ToArray());
        System.Reflection.MethodInfo compiledExchange = assembly.GetType("Fixture")!.GetMethod("Exchange")!;
        BehavioralEffectTransitionPrototype model = CreateMemoryModel();
        int compared = 0;
        for (int readIndex = 0; readIndex < 4; readIndex++)
        for (int writeIndex = 0; writeIndex < 4; writeIndex++)
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            byte[] sourceMemory = [10, 20, 30, 40];
            byte[] oracleMemory = [.. sourceMemory];
            oracleMemory[writeIndex] = (byte)value;
            byte expected = oracleMemory[readIndex];
            IReadOnlyList<object> image = new object[] { (byte)10, (byte)20, (byte)30, (byte)40 };
            object? actual = compiledExchange.Invoke(null,
                [sourceMemory, readIndex, writeIndex, (byte)value]);
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>> { ["memory.bytes"] = image },
                new Dictionary<string, object>
                {
                    ["input.index"] = readIndex,
                    ["input.write-index"] = writeIndex,
                    ["input.value"] = (byte)value
                }, out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                out string? refusal);
            Require(evaluated && fault is null && refusal is null && result is not null &&
                Equals(actual, expected) && Equals(actual, result.ReturnValue) &&
                Equals(result.SsaValues!["memory.read.before"], new byte[] { 10, 20, 30, 40 }[readIndex]) &&
                sourceMemory.SequenceEqual(oracleMemory) &&
                result.Memory!["memory.bytes"].Select(item => (byte)item).SequenceEqual(oracleMemory) &&
                result.MemoryVersions!["memory.bytes"] == 1 &&
                result.OperationTrace.SequenceEqual(new[]
                {
                    $"ReadMemory:memory.bytes[{readIndex}]@0",
                    $"WriteMemory:memory.bytes[{writeIndex}]@0->1",
                    $"ReadMemory:memory.bytes[{readIndex}]@1"
                }) && image.SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }),
                $"Compiled Exchange, independent array oracle, and typed model diverged at read={readIndex}, write={writeIndex}, value={value}: {refusal}");
            compared++;
        }

        foreach (bool invalidRead in new[] { true, false })
        foreach (int badIndex in new[] { -1, 4 })
        {
            byte[] sourceMemory = [10, 20, 30, 40];
            object? actualFault = null;
            try
            {
                _ = compiledExchange.Invoke(null, [sourceMemory, invalidRead ? badIndex : 1,
                    invalidRead ? 2 : badIndex, (byte)77]);
            }
            catch (System.Reflection.TargetInvocationException exception)
            {
                actualFault = exception.InnerException;
            }
            int readInput = invalidRead ? badIndex : 1;
            int writeInput = invalidRead ? 2 : badIndex;
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.bytes"] = sourceMemory.Cast<object>().ToArray()
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = readInput,
                    ["input.write-index"] = writeInput,
                    ["input.value"] = (byte)77
                }, out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                out string? refusal);
            IReadOnlyList<string> expectedTrace = invalidRead
                ? [$"Fault:System.IndexOutOfRangeException:memory.bytes[{badIndex}]"]
                : ["ReadMemory:memory.bytes[1]@0",
                    $"Fault:System.IndexOutOfRangeException:memory.bytes[{badIndex}]"];
            Require(actualFault is IndexOutOfRangeException && !evaluated && result is { Completed: false } &&
                fault == new BehavioralEffectFault("System.IndexOutOfRangeException", "memory.bytes", badIndex) &&
                result.OperationTrace.SequenceEqual(expectedTrace) &&
                (invalidRead
                    ? !result.SsaValues!.ContainsKey("memory.read.before")
                    : Equals(result.SsaValues!["memory.read.before"], (byte)20)) &&
                result.Memory!["memory.bytes"].SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }) &&
                result.MemoryVersions!["memory.bytes"] == 0 &&
                sourceMemory.SequenceEqual(new byte[] { 10, 20, 30, 40 }) &&
                refusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true,
                $"Compiled Exchange and typed model disagreed at {(invalidRead ? "read" : "write")}-fault index {badIndex}.");
        }
        Console.WriteLine($"Source-derived byte-array transition matched compiled C# and independent array oracle; symbol={projection.ExactSymbol}; semanticSha256={projection.SemanticSha256}; validCases={compared}; boundaryFaultCases=4; effects=read/write/read; extent=fixture-supplied; disposition=DiagnosticOnly; productionMemoryAdmission=Blocked");
    }

    private static void CheckSourceDerivedMemoryAliases(BehavioralEffectTransitionPrototypeValidator validator)
    {
        const string fixture = "public static class Fixture { public static byte ExchangeAlias(byte[] left, byte[] right, int readIndex, int writeIndex, byte value) { byte before = left[readIndex]; right[writeIndex] = value; return left[readIndex]; } public static byte ReadOnly(byte[] left, byte[] right, int readIndex, int writeIndex, byte value) => left[readIndex]; }";
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(fixture);
        string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var refs = paths.Select(path => MetadataReference.CreateFromFile(path));
        Compilation compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("R40AliasFixture", [tree], refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("ExchangeAlias")
            .OfType<IMethodSymbol>().Single();
        const string semanticPin = "b08ced9aaf88044eac3c752e8b74fa3b857a212ee657406a7847ceae3e43913e";
        RoslynByteArrayAliasProjectionResult projection = RoslynByteArrayAliasProjection.TryBuild(compilation, method);
        Require(projection.Accepted && projection.ExactSymbol ==
                "Fixture.ExchangeAlias(byte[], byte[], int, int, byte)" && projection.SemanticSha256 == semanticPin &&
            projection.LeftParameter == "left" && projection.RightParameter == "right" &&
            projection.ReadIndexParameter == "readIndex" && projection.WriteIndexParameter == "writeIndex" &&
            projection.ValueParameter == "value" && projection.OrderedEffects.SequenceEqual(
                ["ReadMemory:left@v0", "WriteMemory:right@v0->v1", "ReadMemory:left@v1-or-fixture-bound"]),
            "Two-view source projection did not bind exact formal identities/effect order: " + projection.Refusal);
        IMethodSymbol readOnly = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("ReadOnly")
            .OfType<IMethodSymbol>().Single();
        Require(!RoslynByteArrayAliasProjection.TryBuild(compilation, readOnly).Accepted,
            "Two-view projection accepted a source method without the indexed write.");
        string wrongReceiver = fixture.Replace("right[writeIndex] = value", "left[writeIndex] = value", StringComparison.Ordinal);
        var wrongReceiverTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(wrongReceiver);
        Compilation wrongReceiverCompilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "R40AliasReceiverMutant", [wrongReceiverTree], refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        IMethodSymbol wrongReceiverMethod = wrongReceiverCompilation.GetTypeByMetadataName("Fixture")!
            .GetMembers("ExchangeAlias").OfType<IMethodSymbol>().Single();
        Require(!RoslynByteArrayAliasProjection.TryBuild(wrongReceiverCompilation, wrongReceiverMethod).Accepted,
            "Two-view projection accepted a mutation that redirected the store to the read receiver.");

        using var pe = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Two-view source fixture did not emit: " +
            string.Join(" | ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        System.Reflection.MethodInfo compiledExchange = System.Reflection.Assembly.Load(pe.ToArray())
            .GetType("Fixture")!.GetMethod("ExchangeAlias")!;
        int comparisons = 0;
        foreach (bool mustAlias in new[] { true, false })
        {
            BehavioralEffectTransitionPrototype model = CreateSourceAliasModel(mustAlias);
            Accept(validator, model, mustAlias ? "source-bound must-alias memory views" :
                "source-bound disjoint memory views");
            for (int readIndex = 0; readIndex < 4; readIndex++)
            for (int writeIndex = 0; writeIndex < 4; writeIndex++)
            for (int value = 0; value <= byte.MaxValue; value++)
            {
                byte[] left = [10, 11, 12, 13];
                byte[] right = mustAlias ? left : [40, 41, 42, 43];
                byte[] expectedLeft = [.. left];
                byte[] expectedRight = mustAlias ? expectedLeft : [.. right];
                expectedRight[writeIndex] = (byte)value;
                if (mustAlias) expectedLeft[writeIndex] = (byte)value;
                byte expectedReturn = expectedLeft[readIndex];
                IReadOnlyList<object> leftImage = new object[] { (byte)10, (byte)11, (byte)12, (byte)13 };
                IReadOnlyList<object> rightImage = mustAlias
                    ? new object[] { (byte)10, (byte)11, (byte)12, (byte)13 }
                    : new object[] { (byte)40, (byte)41, (byte)42, (byte)43 };
                object? actual = compiledExchange.Invoke(null,
                    [left, right, readIndex, writeIndex, (byte)value]);
                bool evaluated = validator.TryEvaluateWithMemory(model,
                    new Dictionary<string, object>(StringComparer.Ordinal),
                    new Dictionary<string, IReadOnlyList<object>>
                    {
                        ["memory.left"] = leftImage,
                        ["memory.right"] = rightImage
                    },
                    new Dictionary<string, object>
                    {
                        ["input.index"] = readIndex,
                        ["input.write-index"] = writeIndex,
                        ["input.value"] = (byte)value
                    }, out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                    out string? refusal);
                int leftVersion = mustAlias ? 1 : 0;
                IReadOnlyList<string> expectedTrace =
                [
                    $"ReadMemory:memory.left[{readIndex}]@0",
                    $"WriteMemory:memory.right[{writeIndex}]@0->1",
                    $"ReadMemory:memory.left[{readIndex}]@{leftVersion}"
                ];
                Require(evaluated && fault is null && refusal is null && result is not null &&
                    Equals(actual, expectedReturn) && Equals(actual, result.ReturnValue) &&
                    Equals(result.SsaValues!["memory.read.before"], (byte)leftImage[readIndex]) &&
                    left.SequenceEqual(expectedLeft) && right.SequenceEqual(expectedRight) &&
                    result.Memory!["memory.left"].Select(item => (byte)item).SequenceEqual(expectedLeft) &&
                    result.Memory["memory.right"].Select(item => (byte)item).SequenceEqual(expectedRight) &&
                    result.MemoryVersions!["memory.left"] == leftVersion &&
                    result.MemoryVersions["memory.right"] == 1 &&
                    result.OperationTrace.SequenceEqual(expectedTrace) &&
                    leftImage.SequenceEqual(new object[] { (byte)10, (byte)11, (byte)12, (byte)13 }) &&
                    rightImage.SequenceEqual(mustAlias
                        ? new object[] { (byte)10, (byte)11, (byte)12, (byte)13 }
                        : new object[] { (byte)40, (byte)41, (byte)42, (byte)43 }),
                    $"Compiled ExchangeAlias and explicit {(mustAlias ? "MustAlias" : "ProvenDisjoint")} model diverged at read={readIndex}, write={writeIndex}, value={value}: {refusal}");
                comparisons++;
            }

            foreach (bool invalidRead in new[] { true, false })
            foreach (int badIndex in new[] { -1, 4 })
            {
                byte[] left = [10, 11, 12, 13];
                byte[] right = mustAlias ? left : [40, 41, 42, 43];
                IReadOnlyList<object> leftImage = new object[] { (byte)10, (byte)11, (byte)12, (byte)13 };
                IReadOnlyList<object> rightImage = mustAlias
                    ? new object[] { (byte)10, (byte)11, (byte)12, (byte)13 }
                    : new object[] { (byte)40, (byte)41, (byte)42, (byte)43 };
                object? actualFault = null;
                int read = invalidRead ? badIndex : 1;
                int writeIndex = invalidRead ? 2 : badIndex;
                try { _ = compiledExchange.Invoke(null, [left, right, read, writeIndex, (byte)77]); }
                catch (System.Reflection.TargetInvocationException exception) { actualFault = exception.InnerException; }
                bool evaluated = validator.TryEvaluateWithMemory(model,
                    new Dictionary<string, object>(StringComparer.Ordinal),
                    new Dictionary<string, IReadOnlyList<object>>
                    {
                        ["memory.left"] = leftImage,
                        ["memory.right"] = rightImage
                    },
                    new Dictionary<string, object>
                    {
                        ["input.index"] = read,
                        ["input.write-index"] = writeIndex,
                        ["input.value"] = (byte)77
                    }, out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                    out string? refusal);
                IReadOnlyList<string> expectedTrace = invalidRead
                    ? [$"Fault:System.IndexOutOfRangeException:memory.left[{badIndex}]"]
                    : ["ReadMemory:memory.left[1]@0",
                        $"Fault:System.IndexOutOfRangeException:memory.right[{badIndex}]"];
                Require(actualFault is IndexOutOfRangeException && !evaluated && result is { Completed: false } &&
                    fault == new BehavioralEffectFault("System.IndexOutOfRangeException",
                        invalidRead ? "memory.left" : "memory.right", badIndex) &&
                    result.OperationTrace.SequenceEqual(expectedTrace) &&
                    (invalidRead ? !result.SsaValues!.ContainsKey("memory.read.before") :
                        Equals(result.SsaValues!["memory.read.before"], (byte)11)) &&
                    result.MemoryVersions!["memory.left"] == 0 && result.MemoryVersions["memory.right"] == 0 &&
                    result.Memory!["memory.left"].SequenceEqual(leftImage) &&
                    result.Memory["memory.right"].SequenceEqual(rightImage) &&
                    left.SequenceEqual(new byte[] { 10, 11, 12, 13 }) &&
                    (mustAlias ? ReferenceEquals(left, right) : !ReferenceEquals(left, right)) &&
                    refusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true,
                    $"Compiled ExchangeAlias and explicit {(mustAlias ? "MustAlias" : "ProvenDisjoint")} model disagreed at {(invalidRead ? "read" : "write")}-fault {badIndex}.");
            }
        }
        Console.WriteLine($"Source-derived explicit memory alias bindings matched compiled C# and independent array oracle; symbol={projection.ExactSymbol}; semanticSha256={projection.SemanticSha256}; validCases={comparisons}; aliasRelations=MustAlias,ProvenDisjoint; boundaryFaultCases=8; aliasInferredFromType=false; disposition=DiagnosticOnly; productionMemoryAdmission=Blocked");
    }

    private static BehavioralEffectTransitionPrototype CreateSourceAliasModel(bool mustAlias)
    {
        string leftRegion = mustAlias ? "storage.shared" : "storage.left";
        string rightRegion = mustAlias ? "storage.shared" : "storage.right";
        int leftReturnVersion = mustAlias ? 1 : 0;
        return new("diagnostic.source-byte-array-alias", [
                new("input.index", Int32, BehavioralEffectValueKind.Input),
                new("input.write-index", Int32, BehavioralEffectValueKind.Input),
                new("input.value", Byte, BehavioralEffectValueKind.Input),
                new("memory.read.before", Byte, BehavioralEffectValueKind.MemoryRead),
                new("memory.read.after", Byte, BehavioralEffectValueKind.MemoryRead)
            ], [], [], [], [new("single", [], [
                new BehavioralEffectReadMemory(0, "memory.left", 0, "input.index", "memory.read.before"),
                new BehavioralEffectWriteMemory(1, "memory.right", 0, 1, "input.write-index", "input.value"),
                new BehavioralEffectReadMemory(2, "memory.left", leftReturnVersion, "input.index", "memory.read.after")
            ], new Dictionary<string, int>(StringComparer.Ordinal), "memory.read.after",
                new Dictionary<string, int>
                {
                    ["memory.left"] = leftReturnVersion,
                    ["memory.right"] = 1
                })], Byte,
            MemoryTargets:
            [
                new("memory.left", Byte, 4, leftRegion, 0),
                new("memory.right", Byte, 4, rightRegion, 0)
            ],
            MemoryAliasProofs:
            [new("memory.left", "memory.right", mustAlias
                ? BehavioralEffectAliasDisposition.MustAlias
                : BehavioralEffectAliasDisposition.ProvenDisjoint)]);
    }

    private static void CheckSourceDerivedPartialOverlapWindow(BehavioralEffectTransitionPrototypeValidator validator)
    {
        const string fixture = "public static class Fixture { public static byte ExchangeWindow(byte[] backing, int readIndex, int writeAddress, byte value) { byte before = backing[readIndex]; if (writeAddress < 1 || writeAddress > 2) throw new System.IndexOutOfRangeException(); backing[writeAddress] = value; return backing[readIndex]; } }";
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(fixture);
        string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var refs = paths.Select(path => MetadataReference.CreateFromFile(path));
        Compilation compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("R41PartialOverlapFixture", [tree], refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Partial-overlap source fixture has compilation errors.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("ExchangeWindow")
            .OfType<IMethodSymbol>().Single();
        RoslynByteArrayWindowProjectionResult projection = RoslynByteArrayWindowProjection.TryBuild(compilation, method, 4);
        Require(projection.Accepted && projection.ExactSymbol ==
                "Fixture.ExchangeWindow(byte[], int, int, byte)" &&
            projection.BackingParameter == "backing" && projection.ReadIndexParameter == "readIndex" &&
            projection.WriteAddressParameter == "writeAddress" && projection.ValueParameter == "value" &&
            projection.RightWindowOffset == 1 && projection.RightWindowLength == 2 &&
            projection.OrderedEffects.SequenceEqual([
                "ReadMemory:left@v0", "BoundsCheck:right[0,2)",
                "WriteMemory:right@v0->v1", "ReadMemory:left@v1"]),
            "Partial-overlap projection did not bind the exact source effects/window premise: " + projection.Refusal);
        const string semanticPin = "90211020044479e296e7b1cca328efc1421fc6fb69cb4c5d0733de840ccf11fe";
        Require(projection.SemanticSha256 == semanticPin,
            $"Partial-overlap source body pin changed: actual={projection.SemanticSha256}");

        RoslynByteArrayWindowProjectionResult lowerChanged = ProjectSourceMutation(
            fixture.Replace("writeAddress < 1", "writeAddress < 0", StringComparison.Ordinal), "R41LowerBoundMutation");
        RoslynByteArrayWindowProjectionResult upperChanged = ProjectSourceMutation(
            fixture.Replace("writeAddress > 2", "writeAddress > 3", StringComparison.Ordinal), "R41UpperBoundMutation");
        Require(lowerChanged.Accepted && lowerChanged.RightWindowOffset == 0 && lowerChanged.RightWindowLength == 3 &&
                upperChanged.Accepted && upperChanged.RightWindowOffset == 1 && upperChanged.RightWindowLength == 3,
            "Projection did not derive the changed valid window geometry from its source guard.");

        string wrongStoreIndex = fixture.Replace("backing[writeAddress] = value", "backing[readIndex] = value", StringComparison.Ordinal);
        string wrongStoreReceiver = fixture.Replace("backing[writeAddress] = value", "other[writeAddress] = value", StringComparison.Ordinal);
        string wrongReadIndex = fixture.Replace("byte before = backing[readIndex]", "byte before = backing[writeAddress]", StringComparison.Ordinal);
        string wrongGuardJoin = fixture.Replace("writeAddress < 1 || writeAddress > 2",
            "writeAddress < 1 && writeAddress > 2", StringComparison.Ordinal);
        string wrongLowerOperator = fixture.Replace("writeAddress < 1", "writeAddress <= 1", StringComparison.Ordinal);
        string reversedGuard = fixture.Replace("writeAddress < 1 || writeAddress > 2",
            "writeAddress > 2 || writeAddress < 1", StringComparison.Ordinal);
        string negativeWindow = fixture.Replace("writeAddress < 1", "writeAddress < -1", StringComparison.Ordinal);
        string oversizedWindow = fixture.Replace("writeAddress > 2", "writeAddress > 16", StringComparison.Ordinal);
        string outsideFixtureBacking = fixture.Replace("writeAddress > 2", "writeAddress > 4", StringComparison.Ordinal);
        string removedGuard = fixture.Replace(
            "if (writeAddress < 1 || writeAddress > 2) throw new System.IndexOutOfRangeException(); ",
            string.Empty, StringComparison.Ordinal);
        string[] refusedMutations =
            [wrongStoreIndex, wrongStoreReceiver, wrongReadIndex, wrongGuardJoin, wrongLowerOperator, reversedGuard,
             negativeWindow, oversizedWindow, outsideFixtureBacking, removedGuard];
        foreach (string mutation in refusedMutations)
        {
            Require(!ProjectSourceMutation(mutation, "R41PartialOverlapMutant").Accepted,
                "Partial-overlap projection accepted a mutated index, receiver, guard, or invalid window.");
        }

        RoslynByteArrayWindowProjectionResult ProjectSourceMutation(string mutation, string assemblyName)
        {
            var mutantTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(mutation);
            Compilation mutant = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(assemblyName,
                [mutantTree], refs,
                new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            IMethodSymbol mutantMethod = mutant.GetTypeByMetadataName("Fixture")!.GetMembers("ExchangeWindow")
                .OfType<IMethodSymbol>().Single();
            return RoslynByteArrayWindowProjection.TryBuild(mutant, mutantMethod, 4);
        }

        using var pe = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Partial-overlap fixture failed to emit: " +
            string.Join(" | ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        System.Reflection.MethodInfo compiled = System.Reflection.Assembly.Load(pe.ToArray())
            .GetType("Fixture")!.GetMethod("ExchangeWindow")!;
        BehavioralEffectTransitionPrototype model = CreatePartialOverlapWindowModel(
            projection.RightWindowOffset, projection.RightWindowLength);
        Accept(validator, model, "partial-overlap byte-array window transition");
        int comparisons = 0;
        for (int readIndex = 0; readIndex < 4; readIndex++)
        for (int writeAddress = 1; writeAddress <= 2; writeAddress++)
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            byte[] backing = [10, 20, 30, 40];
            byte[] expected = [.. backing];
            expected[writeAddress] = (byte)value;
            byte expectedReturn = expected[readIndex];
            IReadOnlyList<object> leftImage = new object[] { (byte)10, (byte)20, (byte)30, (byte)40 };
            IReadOnlyList<object> rightImage = new object[] { (byte)20, (byte)30 };
            object? actual = compiled.Invoke(null, [backing, readIndex, writeAddress, (byte)value]);
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = leftImage,
                    ["memory.right"] = rightImage
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = readIndex,
                    ["input.write-index"] = writeAddress - 1,
                    ["input.value"] = (byte)value
                }, out BehavioralEffectEvaluation? result, out BehavioralEffectFault? fault,
                out string? refusal);
            Require(evaluated && fault is null && refusal is null && result is not null &&
                Equals(actual, expectedReturn) && Equals(actual, result.ReturnValue) &&
                Equals(result.SsaValues!["memory.read.before"], new byte[] { 10, 20, 30, 40 }[readIndex]) &&
                backing.SequenceEqual(expected) &&
                result.Memory!["memory.left"].Select(item => (byte)item).SequenceEqual(expected) &&
                result.Memory["memory.right"].Select(item => (byte)item).SequenceEqual(
                    new byte[] { expected[1], expected[2] }) &&
                result.MemoryVersions!["memory.left"] == 1 && result.MemoryVersions["memory.right"] == 1 &&
                result.OperationTrace.SequenceEqual(new[]
                {
                    $"ReadMemory:memory.left[{readIndex}]@0",
                    $"WriteMemory:memory.right[{writeAddress - 1}]@0->1",
                    $"ReadMemory:memory.left[{readIndex}]@1"
                }) && leftImage.SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }) &&
                rightImage.SequenceEqual(new object[] { (byte)20, (byte)30 }),
                $"Compiled ExchangeWindow and partial-overlap model diverged at read={readIndex}, writeAddress={writeAddress}, value={value}: {refusal}");
            comparisons++;
        }

        int boundaryCases = 0;
        foreach (int badReadIndex in new[] { -1, 4 })
        {
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = new object[] { (byte)10, (byte)20, (byte)30, (byte)40 },
                    ["memory.right"] = new object[] { (byte)20, (byte)30 }
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = badReadIndex, ["input.write-index"] = 0, ["input.value"] = (byte)99
                }, out BehavioralEffectEvaluation? modelFault, out BehavioralEffectFault? fault,
                out string? refusal);
            byte[] backing = [10, 20, 30, 40];
            object? actualFault = null;
            try { _ = compiled.Invoke(null, [backing, badReadIndex, 1, (byte)99]); }
            catch (System.Reflection.TargetInvocationException exception) { actualFault = exception.InnerException; }
            Require(!evaluated && actualFault is IndexOutOfRangeException && modelFault is { Completed: false } &&
                fault == new BehavioralEffectFault("System.IndexOutOfRangeException", "memory.left", badReadIndex) &&
                modelFault.OperationTrace.SequenceEqual([
                    $"Fault:System.IndexOutOfRangeException:memory.left[{badReadIndex}]"]) &&
                modelFault.MemoryVersions!["memory.left"] == 0 && modelFault.MemoryVersions["memory.right"] == 0 &&
                modelFault.Memory!["memory.left"].SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }) &&
                backing.SequenceEqual(new byte[] { 10, 20, 30, 40 }) &&
                refusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true,
                $"Left-view read fault disagreed at index {badReadIndex}.");
            boundaryCases++;
        }

        foreach (int badWriteAddress in new[] { 0, 3 })
        {
            byte[] backing = [10, 20, 30, 40];
            object? actualFault = null;
            try { _ = compiled.Invoke(null, [backing, 0, badWriteAddress, (byte)99]); }
            catch (System.Reflection.TargetInvocationException exception) { actualFault = exception.InnerException; }
            int modelWriteIndex = badWriteAddress - 1;
            bool evaluated = validator.TryEvaluateWithMemory(model,
                new Dictionary<string, object>(StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>
                {
                    ["memory.left"] = new object[] { (byte)10, (byte)20, (byte)30, (byte)40 },
                    ["memory.right"] = new object[] { (byte)20, (byte)30 }
                },
                new Dictionary<string, object>
                {
                    ["input.index"] = 0, ["input.write-index"] = modelWriteIndex, ["input.value"] = (byte)99
                }, out BehavioralEffectEvaluation? modelFault, out BehavioralEffectFault? fault,
                out string? refusal);
            Require(!evaluated && actualFault is IndexOutOfRangeException && modelFault is { Completed: false } &&
                fault == new BehavioralEffectFault("System.IndexOutOfRangeException", "memory.right", modelWriteIndex) &&
                modelFault.OperationTrace.SequenceEqual([
                    "ReadMemory:memory.left[0]@0",
                    $"Fault:System.IndexOutOfRangeException:memory.right[{modelWriteIndex}]"]) &&
                Equals(modelFault.SsaValues!["memory.read.before"], (byte)10) &&
                modelFault.MemoryVersions!["memory.left"] == 0 && modelFault.MemoryVersions["memory.right"] == 0 &&
                modelFault.Memory!["memory.left"].SequenceEqual(new object[] { (byte)10, (byte)20, (byte)30, (byte)40 }) &&
                modelFault.Memory["memory.right"].SequenceEqual(new object[] { (byte)20, (byte)30 }) &&
                backing.SequenceEqual(new byte[] { 10, 20, 30, 40 }) &&
                refusal?.StartsWith("BoundsFault:", StringComparison.Ordinal) == true,
                $"Right-view bounds fault disagreed at physical write address {badWriteAddress}.");
            boundaryCases++;
        }

        Console.WriteLine($"Source-derived partial-overlap window transition matched compiled C# and independent array oracle; symbol={projection.ExactSymbol}; semanticSha256={projection.SemanticSha256}; validCases={comparisons}; boundaryFaultCases={boundaryCases}; windows=left[0,4),right[{projection.RightWindowOffset},{projection.RightWindowOffset + projection.RightWindowLength}); rightWindowBounds=source-derived; leftExtent=fixture-supplied:4; relation=fixture-supplied-MayAlias; guardAndIndexRefusals={refusedMutations.Length}; disposition=DiagnosticOnly; productionMemoryAdmission=Blocked");
    }

    private static BehavioralEffectTransitionPrototype CreatePartialOverlapWindowModel(
        int rightWindowOffset, int rightWindowLength) =>
        new("diagnostic.source-byte-array-partial-overlap", [
                new("input.index", Int32, BehavioralEffectValueKind.Input),
                new("input.write-index", Int32, BehavioralEffectValueKind.Input),
                new("input.value", Byte, BehavioralEffectValueKind.Input),
                new("memory.read.before", Byte, BehavioralEffectValueKind.MemoryRead),
                new("memory.read.after", Byte, BehavioralEffectValueKind.MemoryRead)
            ], [], [], [], [new("single", [], [
                new BehavioralEffectReadMemory(0, "memory.left", 0, "input.index", "memory.read.before"),
                new BehavioralEffectWriteMemory(1, "memory.right", 0, 1, "input.write-index", "input.value"),
                new BehavioralEffectReadMemory(2, "memory.left", 1, "input.index", "memory.read.after")
            ], new Dictionary<string, int>(StringComparer.Ordinal), "memory.read.after",
                new Dictionary<string, int>
                {
                    ["memory.left"] = 1,
                    ["memory.right"] = 1
                })], Byte,
            MemoryTargets:
            [
                new("memory.left", Byte, 4, "storage.partial", 0),
                new("memory.right", Byte, rightWindowLength, "storage.partial", rightWindowOffset)
            ],
            MemoryAliasProofs:
            [new("memory.left", "memory.right", BehavioralEffectAliasDisposition.MayAlias)]);

    private static BehavioralEffectTransitionPrototype CreateCarryShapedModel(bool swapPredicates = false)
    {
        BehavioralEffectValue[] values =
        [
            new("input.a", Byte, BehavioralEffectValueKind.Input),
            new("input.b", Byte, BehavioralEffectValueKind.Input),
            new("sum.promoted", Int32, BehavioralEffectValueKind.Computed),
            new("sum.narrowed", U16, BehavioralEffectValueKind.Computed),
            new("carry.read", Bool, BehavioralEffectValueKind.StateRead),
            new("pc.read", U16, BehavioralEffectValueKind.StateRead),
            new("sum.with-carry", U16, BehavioralEffectValueKind.Computed),
            new("result.with-carry", Byte, BehavioralEffectValueKind.Computed),
            new("result.without-carry", Byte, BehavioralEffectValueKind.Computed),
            new("carry.next-true", Bool, BehavioralEffectValueKind.ExistingSsa),
            new("carry.next-false", Bool, BehavioralEffectValueKind.ExistingSsa),
            new("pc.next", U16, BehavioralEffectValueKind.ExistingSsa)
        ];
        BehavioralEffectStateTarget[] targets =
        [new("fixture.state.carry", Bool), new("fixture.state.pc", U16)];
        bool truePredicate = !swapPredicates;
        bool falsePredicate = swapPredicates;
        BehavioralEffectPath[] paths =
        [
            new("carry-true-path",
                [new BehavioralEffectPredicate("carry.read", truePredicate)],
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.IncrementU16Unchecked,
                     "sum.with-carry", ["sum.narrowed"]),
                 new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
                     "result.with-carry", ["sum.with-carry"]),
                 new BehavioralEffectWriteState(2, "fixture.state.carry", 0, 1, "carry.next-true"),
                 new BehavioralEffectWriteState(3, "fixture.state.pc", 0, 1, "pc.next")],
                new Dictionary<string, int>(StringComparer.Ordinal)
                { ["fixture.state.carry"] = 1, ["fixture.state.pc"] = 1 },
                "result.with-carry"),
            new("carry-false-path",
                [new BehavioralEffectPredicate("carry.read", falsePredicate)],
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
                     "result.without-carry", ["sum.narrowed"]),
                 new BehavioralEffectWriteState(1, "fixture.state.carry", 0, 1, "carry.next-false"),
                 new BehavioralEffectWriteState(2, "fixture.state.pc", 0, 1, "pc.next")],
                new Dictionary<string, int>(StringComparer.Ordinal)
                { ["fixture.state.carry"] = 1, ["fixture.state.pc"] = 1 },
                "result.without-carry")
        ];

        return new BehavioralEffectTransitionPrototype(
            "synthetic.carry-shaped-diamond.model-only",
            values,
            targets,
            [new BehavioralEffectAliasProof("fixture.state.carry", "fixture.state.pc",
                BehavioralEffectAliasDisposition.ProvenDisjoint)],
            [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.AddU8PromoteToI32,
                 "sum.promoted", ["input.a", "input.b"]),
             new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                 "sum.narrowed", ["sum.promoted"]),
             new BehavioralEffectReadState(2, "fixture.state.carry", 0, "carry.read"),
             new BehavioralEffectReadState(3, "fixture.state.pc", 0, "pc.read")],
            paths,
            Byte);
    }

    private static BehavioralEffectTransitionPrototype CreateEnabledCounterModel(BehavioralHelperBinding binding)
    {
        BehavioralEffectValue[] values =
        [
            new("input.enabled", Bool, BehavioralEffectValueKind.Input),
            new("input.clear", Bool, BehavioralEffectValueKind.Input),
            new("counter.read", U16, BehavioralEffectValueKind.StateRead),
            new("counter.incremented", U16, BehavioralEffectValueKind.Computed),
            new("counter.incremented.twice", U16, BehavioralEffectValueKind.Computed),
            new("counter.after", U16, BehavioralEffectValueKind.StateRead),
            new("counter.zero", U16, BehavioralEffectValueKind.ExistingSsa)
        ];
        BehavioralEffectPath MakePath(string id, bool clear, bool enabled,
            string valueId, int returnedVersion, bool write) => new(id,
            [new BehavioralEffectPredicate("input.clear", clear),
             new BehavioralEffectPredicate("input.enabled", enabled)],
            write ? [new BehavioralEffectWriteState(0, "fixture.counter", 0, 1, valueId)] : [],
            new Dictionary<string, int>(StringComparer.Ordinal)
            { ["fixture.counter"] = returnedVersion }, valueId);

        return new BehavioralEffectTransitionPrototype(
            "synthetic.non8080.enabled-counter-clear.model-only",
            values,
            [new BehavioralEffectStateTarget("fixture.counter", U16)],
            [],
            [new BehavioralEffectReadState(0, "fixture.counter", 0, "counter.read")],
            [
                MakePath("clear-and-enabled", true, true, "counter.zero", 1, true),
                MakePath("clear-and-disabled", true, false, "counter.zero", 1, true),
                new("increment", [new("input.clear", false), new("input.enabled", true)],
                    [new BehavioralHelperCall(0, binding.Symbol, binding.SemanticTextSha256,
                         BehavioralHelperFault.TotalNonThrowing, "counter.incremented", ["counter.read"]),
                     new BehavioralEffectWriteState(1, "fixture.counter", 0, 1, "counter.incremented"),
                     new BehavioralHelperCall(2, binding.Symbol, binding.SemanticTextSha256,
                         BehavioralHelperFault.TotalNonThrowing, "counter.incremented.twice", ["counter.incremented"]),
                     new BehavioralEffectWriteState(3, "fixture.counter", 1, 2, "counter.incremented.twice"),
                     new BehavioralEffectReadState(4, "fixture.counter", 2, "counter.after")],
                    new Dictionary<string, int> { ["fixture.counter"] = 2 }, "counter.after"),
                MakePath("hold", false, false, "counter.read", 0, false)
            ],
            U16);
    }

    private static BehavioralEffectTransitionPrototype CreateBranchLocalReadModel()
    {
        BehavioralEffectValue[] values =
        [
            new("input.condition", Bool, BehavioralEffectValueKind.Input),
            new("true.state.read", Bool, BehavioralEffectValueKind.StateRead),
            new("false.state.read", Bool, BehavioralEffectValueKind.StateRead)
        ];
        const string target = "fixture.state.enabled";
        return new BehavioralEffectTransitionPrototype(
            "synthetic.branch-local-read.model-only",
            values,
            [new BehavioralEffectStateTarget(target, Bool)],
            [],
            [],
            [
                new("condition-true",
                    [new BehavioralEffectPredicate("input.condition", true)],
                    [new BehavioralEffectReadState(0, target, 0, "true.state.read")],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [target] = 0 },
                    "true.state.read"),
                new("condition-false",
                    [new BehavioralEffectPredicate("input.condition", false)],
                    [new BehavioralEffectReadState(0, target, 0, "false.state.read")],
                    new Dictionary<string, int>(StringComparer.Ordinal) { [target] = 0 },
                    "false.state.read")
            ],
            Bool);
    }

    private static void CheckBranchLocalReadOracle(
        BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        foreach (bool condition in new[] { false, true })
        foreach (bool stateValue in new[] { false, true })
        {
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model,
                new Dictionary<string, object>(StringComparer.Ordinal)
                    { ["fixture.state.enabled"] = stateValue },
                new Dictionary<string, object>(StringComparer.Ordinal)
                    { ["input.condition"] = condition });
            Require(evaluated.PathId == (condition ? "condition-true" : "condition-false") &&
                    Equals(evaluated.ReturnValue, stateValue) &&
                    Equals(evaluated.State["fixture.state.enabled"], stateValue),
                "Branch-local ReadState differs from its reference value/state oracle.");
        }
    }

    private static void CheckBranchLocalReadMutation(
        BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        BehavioralEffectPath first = model.Paths[0];
        Refuse(validator, model with
        {
            Paths = [first with
            {
                Operations = [first.Operations[0],
                    new BehavioralEffectReadState(1, "fixture.state.enabled", 0, "true.state.read")]
            }, model.Paths[1]]
        }, "duplicate branch-local ReadState definition");
    }

    private static void CheckToggleFsm(BehavioralEffectTransitionPrototypeValidator validator,
        Microsoft.CodeAnalysis.Compilation compilation, Microsoft.CodeAnalysis.IMethodSymbol method)
    {
        BehavioralControlFlowIrResult sourceResult = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, method);
        BehavioralScalarControlFlowFunction source = sourceResult.Function ??
            throw new InvalidDataException($"Pinned Toggle source failed bounded CFG lowering: {sourceResult.RefusalReason}");
        const string target = "fixture.fsm.enabled";
        const string semanticPin = "017b604c894fc558d27b324262071ed5ff4181d49109135ca9ff2c988d1bfdc6";
        const string exactSymbol = "Toggle";
        var binding = new BehavioralEffectToggleCfgBinding(exactSymbol, semanticPin, 0, 1, target);
        BehavioralEffectToggleCfgProjectionResult projection =
            BehavioralEffectToggleCfgProjection.TryBuild(source, binding);
        Require(projection.Accepted && StringComparer.Ordinal.Equals(source.ExactSymbol, exactSymbol) &&
                StringComparer.Ordinal.Equals(source.SemanticTextSha256, semanticPin),
            $"Reviewed Toggle projection refused: {projection.Refusal}; actualSymbol={source.ExactSymbol}; actualSemanticSha256={source.SemanticTextSha256}");
        BehavioralEffectTransitionPrototype model = projection.Model!;

        Require(!BehavioralEffectToggleCfgProjection.TryBuild(source,
                    binding with { StateParameterOrdinal = 1, GuardParameterOrdinal = 0 }).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(source,
                    binding with { ExactSymbol = "Other.Toggle" }).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(source with { ExactSymbol = "Other.Toggle" }, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(source,
                    binding with { SemanticTextSha256 = new string('0', 64) }).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(source,
                    binding with { StateTargetId = " " }).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(source,
                    binding with { StateParameterOrdinal = -1 }).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(source with { BlockArguments = null! }, binding).Accepted,
            "Toggle projection accepted a swapped/dropped state binding, wrong exact symbol, or stale source pin.");

        BehavioralBasicBlock sourceBranch = source.Blocks.Single(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch);
        BehavioralBasicBlock sourceToggleArm = source.Blocks.Single(block => block.Id == sourceBranch.Terminator.TrueTarget);
        BehavioralBlockArgument sourceReturn = source.BlockArguments.Single(argument =>
            argument.Id == source.Blocks.Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return)
                .Terminator.ReturnValue);
        BehavioralScalarControlFlowFunction wrongBranch = source with
        {
            Blocks = source.Blocks.Select(block => block.Id == sourceBranch.Id
                ? block with { Terminator = block.Terminator with { Condition = "unbound.guard" } } : block).ToArray()
        };
        BehavioralScalarControlFlowFunction wrongJoin = source with
        {
            BlockArguments = [sourceReturn with
            {
                IncomingByPredecessor = new Dictionary<string, string>(sourceReturn.IncomingByPredecessor,
                    StringComparer.Ordinal) { [sourceToggleArm.Id] = "unbound.return" }
            }]
        };
        BehavioralScalarControlFlowFunction wrongStateType = source with
        {
            Blocks = source.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction =>
                    instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 0
                        ? instruction with { Type = Byte } : instruction).ToArray()
            }).ToArray()
        };
        BehavioralScalarControlFlowFunction wrongBooleanWidth = source with
        {
            Parameters = [source.Parameters[0] with { Width = 2 }, source.Parameters[1]],
            Blocks = source.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction =>
                    instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 0
                        ? instruction with { Type = instruction.Type with { Width = 2 } } : instruction).ToArray()
            }).ToArray()
        };
        BehavioralScalarControlFlowFunction extraBranch = source with
        {
            Blocks = [.. source.Blocks, sourceBranch with { Id = "extra.branch" }]
        };
        BehavioralScalarControlFlowFunction nullInstructions = source with
        {
            Blocks = source.Blocks.Select(block => block.Id == source.EntryBlock
                ? block with { Instructions = null! } : block).ToArray()
        };
        Require(!BehavioralEffectToggleCfgProjection.TryBuild(wrongBranch, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(wrongJoin, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(wrongStateType, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(wrongBooleanWidth, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(extraBranch, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(nullInstructions, binding).Accepted,
            "Toggle projection accepted a branch, merge, malformed typed SSA, ambiguous branch, or missing-node mutation.");
        Accept(validator, model, "non-8080 toggle FSM");

        foreach (bool initial in new[] { false, true })
        foreach (bool step in new[] { false, true })
        {
            BehavioralEffectEvaluation actual = Evaluate(validator, model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [target] = initial },
                new Dictionary<string, object>(StringComparer.Ordinal)
                { [model.Values.Single(value => value.Kind == BehavioralEffectValueKind.Input).Id] = step });
            bool expected = step ? !initial : initial;
            Require(actual.Completed && actual.PathId == (step ? model.Paths[0].Id : model.Paths[1].Id) &&
                    Equals(actual.ReturnValue, expected) && Equals(actual.State[target], expected) &&
                    actual.StateVersions![target] == (step ? 1 : 0),
                "Toggle FSM diverged from the independent next-state oracle.");
        }

        BehavioralEffectTransitionPrototype wrongResultType = model with
        {
            Values = model.Values.Select(value => value.Kind == BehavioralEffectValueKind.Computed
                ? value with { Type = Byte } : value).ToArray()
        };
        Refuse(validator, wrongResultType, "BooleanNot result type mutation");
        BehavioralEffectPath togglePath = model.Paths[0];
        BehavioralEffectPath staleVersion = togglePath with
        {
            Operations = togglePath.Operations.Select(operation => operation is BehavioralEffectWriteState write
                ? write with { InputVersion = 1 } : operation).ToArray()
        };
        Refuse(validator, model with { Paths = [staleVersion, model.Paths[1]] },
            "stale state version in source-derived transition");
        var changedCompilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("ChangedToggleFixture",
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
                "public static class ToggleFixture { public static bool Toggle(bool current, bool step) { bool next = current; if (step) next = current; return next; } }")],
            compilation.References, new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(
                Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        var changedMethod = changedCompilation.GetTypeByMetadataName("ToggleFixture")!.GetMembers("Toggle")
            .OfType<Microsoft.CodeAnalysis.IMethodSymbol>().Single();
        BehavioralScalarControlFlowFunction changedSource = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(changedCompilation, changedMethod).Function!;
        Require(!StringComparer.Ordinal.Equals(source.SemanticTextSha256, changedSource.SemanticTextSha256) &&
                !StringComparer.Ordinal.Equals(semanticPin,
                    changedSource.SemanticTextSha256),
            "Changed Toggle source unexpectedly retained its semantic-text pin.");
        Console.WriteLine($"Source-derived non-8080 Toggle CFG→state projection PASS; symbol={source.ExactSymbol}; semanticSha256={source.SemanticTextSha256}; vectors=4; sourceSsaBoundToStateAndGuard=true; versionedWrite=true; holdVersion=0; sourceMutationPinChanges=true; disposition=DiagnosticOnly");
    }

    private static void CheckToggleEarlyReturn(BehavioralEffectTransitionPrototypeValidator validator,
        Microsoft.CodeAnalysis.Compilation compilation, Microsoft.CodeAnalysis.IMethodSymbol method)
    {
        BehavioralControlFlowIrResult built = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, method);
        BehavioralScalarControlFlowFunction source = built.Function ??
            throw new InvalidDataException($"Early-return Toggle CFG refused: {built.RefusalReason}");
        const string semanticPin = "017b604c894fc558d27b324262071ed5ff4181d49109135ca9ff2c988d1bfdc6";
        var binding = new BehavioralEffectToggleCfgBinding("ToggleEarly", semanticPin,
            StateParameterOrdinal: 0, GuardParameterOrdinal: 1, StateTargetId: "fixture.fsm.early");
        BehavioralEffectToggleCfgProjectionResult projection =
            BehavioralEffectToggleCfgProjection.TryBuild(source, binding);
        if (!projection.Accepted || !StringComparer.Ordinal.Equals(source.ExactSymbol, "ToggleEarly") ||
            !StringComparer.Ordinal.Equals(source.SemanticTextSha256, semanticPin))
            throw new InvalidDataException($"Early-return Toggle projection refused: {projection.Refusal}; hash={source.SemanticTextSha256}; cfg={System.Text.Json.JsonSerializer.Serialize(source)}");
        BehavioralBasicBlock earlyBranch = source.Blocks.Single(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch);
        BehavioralBasicBlock earlyTrue = source.Blocks.Single(block => block.Id == earlyBranch.Terminator.TrueTarget);
        BehavioralBasicBlock earlyFalse = source.Blocks.Single(block => block.Id == earlyBranch.Terminator.FalseTarget);
        BehavioralScalarControlFlowFunction wrongEarlyTrueValue = source with
        {
            Blocks = source.Blocks.Select(block => block.Id == earlyTrue.Id
                ? block with { Terminator = block.Terminator with { ReturnValue = "wrong.ssa" } } : block).ToArray()
        };
        BehavioralScalarControlFlowFunction wrongEarlyFalseValue = source with
        {
            Blocks = source.Blocks.Select(block => block.Id == earlyFalse.Id
                ? block with { Terminator = block.Terminator with { ReturnValue = "wrong.ssa" } } : block).ToArray()
        };
        BehavioralScalarControlFlowFunction swappedEarlyEdges = source with
        {
            Blocks = source.Blocks.Select(block => block.Id == earlyBranch.Id
                ? block with { Terminator = block.Terminator with
                    { TrueTarget = earlyBranch.Terminator.FalseTarget, FalseTarget = earlyBranch.Terminator.TrueTarget } } : block).ToArray()
        };
        Require(!BehavioralEffectToggleCfgProjection.TryBuild(source,
                    binding with { StateParameterOrdinal = 1, GuardParameterOrdinal = 0 }).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(wrongEarlyTrueValue, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(wrongEarlyFalseValue, binding).Accepted &&
                !BehavioralEffectToggleCfgProjection.TryBuild(swappedEarlyEdges, binding).Accepted,
            "Early-return Toggle projection accepted swapped bindings, bad return SSA values, or swapped successors.");
        BehavioralEffectTransitionPrototype model = projection.Model!;
        Accept(validator, model, "non-8080 early-return toggle FSM");
        foreach (bool initial in new[] { false, true })
        foreach (bool step in new[] { false, true })
        {
            string guardId = model.Values.Single(value => value.Kind == BehavioralEffectValueKind.Input).Id;
            BehavioralEffectEvaluation actual = Evaluate(validator, model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [binding.StateTargetId] = initial },
                new Dictionary<string, object>(StringComparer.Ordinal) { [guardId] = step });
            bool expected = step ? !initial : initial;
            Require(actual.Completed && Equals(actual.ReturnValue, expected) &&
                    Equals(actual.State[binding.StateTargetId], expected) &&
                    actual.StateVersions![binding.StateTargetId] == (step ? 1 : 0) &&
                    actual.PathId == (step ? model.Paths[0].Id : model.Paths[1].Id),
                "Early-return Toggle CFG diverged from the independent next-state oracle.");
        }
        Console.WriteLine($"Source-derived early-return Toggle CFG→state projection PASS; symbol={source.ExactSymbol}; semanticSha256={source.SemanticTextSha256}; vectors=4; disposition=DiagnosticOnly");
    }

    private static void CheckToggleConjunction(BehavioralEffectTransitionPrototypeValidator validator,
        Microsoft.CodeAnalysis.Compilation compilation, Microsoft.CodeAnalysis.IMethodSymbol method)
    {
        BehavioralControlFlowIrResult built = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, method);
        BehavioralScalarControlFlowFunction source = built.Function ??
            throw new InvalidDataException($"Conjunction Toggle CFG refused: {built.RefusalReason}");
        const string semanticPin = "a0bdb85aa86dc49a40149fdf04961b10b761bcb9dff834c2c25bc4bd9a0a50b3";
        var binding = new BehavioralEffectConjunctionCfgBinding("ToggleWhenReady", semanticPin,
            StateParameterOrdinal: 0, StepParameterOrdinal: 1, ArmedParameterOrdinal: 2,
            StateTargetId: "fixture.fsm.ready");
        BehavioralBasicBlock entry = source.Blocks.Single(block => block.Id == source.EntryBlock);
        BehavioralBasicBlock nested = source.Blocks.Single(block => block.Id == entry.Terminator.TrueTarget);
        BehavioralBasicBlock toggle = source.Blocks.Single(block => block.Id == nested.Terminator.TrueTarget);
        BehavioralBasicBlock hold = source.Blocks.Single(block => block.Id == nested.Terminator.FalseTarget);
        SemanticModel semantic = compilation.GetSemanticModel(method.DeclaringSyntaxReferences.Single().SyntaxTree);
        if (semantic.GetOperation(method.DeclaringSyntaxReferences.Single().GetSyntax()) is not IMethodBodyOperation body)
            throw new InvalidDataException("Conjunction fixture Roslyn method body is unavailable.");
        ControlFlowGraph roslynCfg = ControlFlowGraph.Create(body);
        BehavioralInstruction[] parameterValues = source.Blocks.SelectMany(block => block.Instructions)
            .Where(instruction => instruction.Opcode == BehavioralOpcode.Argument).ToArray();
        string SsaValue(int ordinal) => parameterValues.Single(instruction => instruction.ArgumentOrdinal == ordinal).Result;
        BehavioralRoslynCfgPathResult enumeratedPaths = BehavioralRoslynCfgPathEnumerator.TryEnumerate(roslynCfg,
            operation =>
            {
                if (operation is IParameterReferenceOperation parameter)
                {
                    for (int ordinal = 0; ordinal < method.Parameters.Length; ordinal++)
                        if (SymbolEqualityComparer.Default.Equals(parameter.Parameter, method.Parameters[ordinal]))
                            return new BehavioralRoslynCfgPredicateBinding(SsaValue(ordinal));
                }
                if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                        Operand: IParameterReferenceOperation operand })
                {
                    for (int ordinal = 0; ordinal < method.Parameters.Length; ordinal++)
                        if (SymbolEqualityComparer.Default.Equals(operand.Parameter, method.Parameters[ordinal]))
                            return new BehavioralRoslynCfgPredicateBinding(SsaValue(ordinal), Inverted: true);
                }
                return null;
            });
        if (!enumeratedPaths.Accepted || enumeratedPaths.Paths!.Count != 3 ||
            BehavioralRoslynCfgPathEnumerator.TryEnumerate(roslynCfg, _ => null).Accepted)
            throw new InvalidDataException("Shared Roslyn path enumeration failed the conjunction or missing-binding check: " + enumeratedPaths.Refusal);
        BasicBlock firstBodyBlock = roslynCfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry)
            .FallThroughSuccessor?.Destination ?? throw new InvalidDataException("Conjunction CFG has no first body block.");
        var sourceIdByOrdinal = roslynCfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block)
            .ToDictionary(block => block.Ordinal, block => ReferenceEquals(block, firstBodyBlock)
                ? "entry" : "b" + block.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var sourceBlocksById = source.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        string stepSsaId = SsaValue(binding.StepParameterOrdinal);
        string armedSsaId = SsaValue(binding.ArmedParameterOrdinal);
        int nestedOrdinal = sourceIdByOrdinal.Single(pair => pair.Value == nested.Id).Key;
        var extractedPredicatesByPathId = new Dictionary<string, IReadOnlyList<BehavioralEffectPredicate>>(StringComparer.Ordinal);
        foreach (BehavioralRoslynCfgPath path in enumeratedPaths.Paths)
        {
            string terminalSourceBlock = path.BlockOrdinals.Where(sourceIdByOrdinal.ContainsKey)
                .Select(ordinal => sourceIdByOrdinal[ordinal])
                .LastOrDefault(id => sourceBlocksById.TryGetValue(id, out BehavioralBasicBlock? candidate) &&
                    candidate.Terminator.Kind == BehavioralTerminatorKind.Return)
                ?? throw new InvalidDataException("Enumerated conjunction path has no source return block.");
            bool? step = path.Predicates.Where(predicate => predicate.ValueId == stepSsaId)
                .Select(predicate => (bool?)predicate.ExpectedValue).SingleOrDefault();
            bool? armed = path.Predicates.Where(predicate => predicate.ValueId == armedSsaId)
                .Select(predicate => (bool?)predicate.ExpectedValue).SingleOrDefault();
            string pathId = step == false && armed is null ? hold.Id :
                step == true && armed == false ? nested.Id :
                step == true && armed == true ? toggle.Id :
                throw new InvalidDataException("Roslyn predicates do not identify one of the three bounded conjunction paths.");
            string expectedReturnBlock = pathId == toggle.Id ? toggle.Id : hold.Id;
            if (terminalSourceBlock != expectedReturnBlock ||
                pathId == nested.Id && !path.BlockOrdinals.Contains(nestedOrdinal) ||
                !extractedPredicatesByPathId.TryAdd(pathId, path.Predicates.Select(predicate =>
                    new BehavioralEffectPredicate(predicate.ValueId, predicate.ExpectedValue)).ToArray()))
                throw new InvalidDataException("Roslyn enumerator path/predicate binding differs from the exact conjunction CFG.");
        }
        BehavioralEffectConjunctionCfgProjectionResult projection =
            BehavioralEffectConjunctionCfgProjection.TryBuild(source, binding);
        if (!projection.Accepted || !StringComparer.Ordinal.Equals(source.ExactSymbol, binding.ExactSymbol) ||
            !StringComparer.Ordinal.Equals(source.SemanticTextSha256, semanticPin))
            throw new InvalidDataException($"Conjunction Toggle projection refused: {projection.Refusal}; hash={source.SemanticTextSha256}; cfg={System.Text.Json.JsonSerializer.Serialize(source)}");

        BehavioralScalarControlFlowFunction MutateBlock(string id, Func<BehavioralBasicBlock, BehavioralBasicBlock> mutate) =>
            source with { Blocks = source.Blocks.Select(block => block.Id == id ? mutate(block) : block).ToArray() };
        BehavioralScalarControlFlowFunction swappedEntry = MutateBlock(entry.Id, block => block with
        {
            Terminator = block.Terminator with
                { TrueTarget = block.Terminator.FalseTarget, FalseTarget = block.Terminator.TrueTarget }
        });
        BehavioralScalarControlFlowFunction swappedNested = MutateBlock(nested.Id, block => block with
        {
            Terminator = block.Terminator with
                { TrueTarget = block.Terminator.FalseTarget, FalseTarget = block.Terminator.TrueTarget }
        });
        BehavioralScalarControlFlowFunction wrongPredicate = MutateBlock(nested.Id, block => block with
            { Terminator = block.Terminator with { Condition = "v1" } });
        BehavioralScalarControlFlowFunction unexpectedNestedOperation = MutateBlock(nested.Id, block => block with
            { Instructions = [toggle.Instructions.Single() with { Result = "v4" }] });
        BehavioralScalarControlFlowFunction wrongToggleReturn = MutateBlock(toggle.Id, block => block with
            { Terminator = block.Terminator with { ReturnValue = "v0" } });
        BehavioralScalarControlFlowFunction wrongHoldReturn = MutateBlock(hold.Id, block => block with
            { Terminator = block.Terminator with { ReturnValue = "v3" } });
        BehavioralScalarControlFlowFunction missingArmedBlock = source with
            { Blocks = source.Blocks.Where(block => block.Id != nested.Id).ToArray() };
        Require(!BehavioralEffectConjunctionCfgProjection.TryBuild(source,
                    binding with { StateParameterOrdinal = 1, StepParameterOrdinal = 0 }).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(source,
                    binding with { ExactSymbol = "Other.ToggleWhenReady" }).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(source,
                    binding with { SemanticTextSha256 = new string('0', 64) }).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(swappedEntry, binding).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(swappedNested, binding).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(wrongPredicate, binding).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(unexpectedNestedOperation, binding).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(wrongToggleReturn, binding).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(wrongHoldReturn, binding).Accepted &&
                !BehavioralEffectConjunctionCfgProjection.TryBuild(missingArmedBlock, binding).Accepted,
            "Conjunction Toggle projector accepted swapped bindings/edges, wrong predicate or return SSA, or a missing CFG predecessor block.");

        BehavioralEffectTransitionPrototype model = projection.Model!;
        Require(model.Paths.Count == extractedPredicatesByPathId.Count && model.Paths.All(path =>
                extractedPredicatesByPathId.TryGetValue(path.Id, out IReadOnlyList<BehavioralEffectPredicate>? predicates) &&
                path.Predicates.SequenceEqual(predicates)),
            "Shared Roslyn path predicates differ from the fixture's exact nested-branch expectation.");
        model = model with { Paths = model.Paths.Select(path => path with
            { Predicates = extractedPredicatesByPathId[path.Id] }).ToArray() };
        Accept(validator, model, "non-8080 short-circuit conjunction toggle");
        foreach (bool current in new[] { false, true })
        foreach (bool step in new[] { false, true })
        foreach (bool armed in new[] { false, true })
        {
            bool toggles = step && armed;
            bool expected = toggles ? !current : current;
            BehavioralEffectEvaluation actual = Evaluate(validator, model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [binding.StateTargetId] = current },
                new Dictionary<string, object>(StringComparer.Ordinal)
                    { ["v1"] = step, ["v2"] = armed });
            Require(actual.Completed && Equals(actual.ReturnValue, expected) &&
                    Equals(actual.State[binding.StateTargetId], expected) &&
                    actual.StateVersions![binding.StateTargetId] == (toggles ? 1 : 0) &&
                    actual.PathId == (toggles ? toggle.Id : step ? nested.Id : hold.Id),
                "Conjunction Toggle CFG diverged from the independent next-state oracle.");
        }
        BehavioralEffectPath active = model.Paths.Single(path => path.Predicates.Count == 2 &&
            path.Predicates.All(predicate => predicate.ExpectedValue));
        BehavioralEffectWriteState activeWrite = (BehavioralEffectWriteState)active.Operations.Single(operation =>
            operation is BehavioralEffectWriteState);
        Refuse(validator, model with
        {
            Paths = model.Paths.Select(path => path.Id == active.Id
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write
                    ? write with { InputVersion = 1 } : operation).ToArray() } : path).ToArray()
        }, "stale state version in conjunction Toggle");
        Require(activeWrite.InputVersion == 0 && activeWrite.OutputVersion == 1,
            "Conjunction Toggle must advance exactly one state version on its active path.");
        Console.WriteLine($"Source-derived conjunction Toggle CFG→state projection PASS; symbol={source.ExactSymbol}; semanticSha256={source.SemanticTextSha256}; vectors=8; activePredicate=step&&armed; sharedRoslynPaths=3; extractedPredicatesBoundToTypedInputs=true; falsePaths=hold; disposition=DiagnosticOnly");
    }

    private static void CheckToggleTwice(BehavioralEffectTransitionPrototypeValidator validator,
        Microsoft.CodeAnalysis.Compilation compilation, Microsoft.CodeAnalysis.IMethodSymbol method)
    {
        BehavioralControlFlowIrResult built = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, method);
        BehavioralScalarControlFlowFunction source = built.Function ??
            throw new InvalidDataException($"Repeated-toggle CFG refused: {built.RefusalReason}");
        const string semanticPin = "d22a5928ef64fdb6f0bfce13437a7bf8e6c27e567a0def47d6abf86eb653701d";
        var binding = new BehavioralEffectRepeatedToggleCfgBinding("ToggleTwice", semanticPin,
            StateParameterOrdinal: 0, StepParameterOrdinal: 1, StateTargetId: "fixture.fsm.twice");
        BehavioralEffectRepeatedToggleCfgProjectionResult projection =
            BehavioralEffectRepeatedToggleCfgProjection.TryBuild(source, binding);
        if (!projection.Accepted || !StringComparer.Ordinal.Equals(source.ExactSymbol, binding.ExactSymbol) ||
            !StringComparer.Ordinal.Equals(source.SemanticTextSha256, semanticPin))
            throw new InvalidDataException($"Repeated-toggle projection refused: {projection.Refusal}; hash={source.SemanticTextSha256}; cfg={System.Text.Json.JsonSerializer.Serialize(source)}");

        BehavioralBasicBlock entry = source.Blocks.Single(block => block.Id == source.EntryBlock);
        BehavioralBasicBlock activeBlock = source.Blocks.Single(block => block.Id == entry.Terminator.TrueTarget);
        BehavioralBasicBlock merge = source.Blocks.Single(block => block.Id == entry.Terminator.FalseTarget);
        BehavioralInstruction firstNot = activeBlock.Instructions[0];
        BehavioralInstruction secondNot = activeBlock.Instructions[1];
        BehavioralScalarControlFlowFunction MutateBlock(string id, Func<BehavioralBasicBlock, BehavioralBasicBlock> mutate) =>
            source with { Blocks = source.Blocks.Select(block => block.Id == id ? mutate(block) : block).ToArray() };
        BehavioralScalarControlFlowFunction swappedEdges = MutateBlock(entry.Id, block => block with
        {
            Terminator = block.Terminator with
                { TrueTarget = block.Terminator.FalseTarget, FalseTarget = block.Terminator.TrueTarget }
        });
        BehavioralScalarControlFlowFunction wrongBranchCondition = MutateBlock(entry.Id, block => block with
            { Terminator = block.Terminator with { Condition = "v0" } });
        BehavioralScalarControlFlowFunction wrongStateArgumentType = MutateBlock(entry.Id, block => block with
            { Instructions = [block.Instructions[0] with { Type = Byte }, block.Instructions[1]] });
        BehavioralScalarControlFlowFunction wrongStepArgumentType = MutateBlock(entry.Id, block => block with
            { Instructions = [block.Instructions[0], block.Instructions[1] with { Type = Byte }] });
        BehavioralScalarControlFlowFunction collidingMergeSsa = source with
        {
            BlockArguments = [source.BlockArguments[0] with { Id = firstNot.Result }]
        };
        BehavioralScalarControlFlowFunction wrongFirstOperand = MutateBlock(activeBlock.Id, block => block with
            { Instructions = [block.Instructions[0] with { Operands = ["v1"] }, block.Instructions[1]] });
        BehavioralScalarControlFlowFunction wrongSecondOperand = MutateBlock(activeBlock.Id, block => block with
            { Instructions = [block.Instructions[0], block.Instructions[1] with { Operands = ["v0"] }] });
        BehavioralScalarControlFlowFunction swappedComputeOrder = MutateBlock(activeBlock.Id, block => block with
            { Instructions = [block.Instructions[1], block.Instructions[0]] });
        BehavioralScalarControlFlowFunction extraActiveOperation = MutateBlock(activeBlock.Id, block => block with
            { Instructions = [.. block.Instructions, block.Instructions[0] with { Result = "v4" }] });
        BehavioralScalarControlFlowFunction wrongActiveMerge = source with
        {
            BlockArguments = [source.BlockArguments[0] with
            {
                IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal)
                { [entry.Id] = firstNot.Result, [activeBlock.Id] = secondNot.Result }
            }]
        };
        BehavioralScalarControlFlowFunction wrongHoldMerge = source with
        {
            BlockArguments = [source.BlockArguments[0] with
            {
                IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal)
                { [entry.Id] = secondNot.Result, [activeBlock.Id] = secondNot.Result }
            }]
        };
        BehavioralScalarControlFlowFunction missingActiveBlock = source with
            { Blocks = source.Blocks.Where(block => block.Id != activeBlock.Id).ToArray() };
        Require(!BehavioralEffectRepeatedToggleCfgProjection.TryBuild(source,
                    binding with { StateParameterOrdinal = 1, StepParameterOrdinal = 0 }).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(source,
                    binding with { ExactSymbol = "Other.ToggleTwice" }).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(source,
                    binding with { SemanticTextSha256 = new string('0', 64) }).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(swappedEdges, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(wrongBranchCondition, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(wrongStateArgumentType, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(wrongStepArgumentType, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(collidingMergeSsa, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(wrongFirstOperand, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(wrongSecondOperand, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(swappedComputeOrder, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(extraActiveOperation, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(wrongActiveMerge, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(wrongHoldMerge, binding).Accepted &&
                !BehavioralEffectRepeatedToggleCfgProjection.TryBuild(missingActiveBlock, binding).Accepted,
            "Repeated-toggle projector accepted incorrect bindings, path/SSA order, merge values, or malformed CFG topology.");

        BehavioralEffectTransitionPrototype model = projection.Model!;
        Accept(validator, model, "non-8080 repeated state write transition");
        string stepValueId = model.Values.Single(value => value.Kind == BehavioralEffectValueKind.Input).Id;
        BehavioralEffectPath activePath = model.Paths.Single(path => path.Predicates.Single().ExpectedValue);
        BehavioralEffectWriteState[] writes = activePath.Operations.OfType<BehavioralEffectWriteState>().ToArray();
        Require(writes is [{ InputVersion: 0, OutputVersion: 1 }, { InputVersion: 1, OutputVersion: 2 }],
            "Repeated-toggle writes must form one target version chain from 0 to 2.");
        foreach (bool current in new[] { false, true })
        foreach (bool step in new[] { false, true })
        {
            bool expected = step ? !(!current) : current;
            BehavioralEffectEvaluation actual = Evaluate(validator, model,
                new Dictionary<string, object>(StringComparer.Ordinal) { [binding.StateTargetId] = current },
                new Dictionary<string, object>(StringComparer.Ordinal) { [stepValueId] = step });
            Require(actual.Completed && Equals(actual.ReturnValue, expected) &&
                    Equals(actual.State[binding.StateTargetId], expected) &&
                    actual.StateVersions![binding.StateTargetId] == (step ? 2 : 0) &&
                    actual.PathId == (step ? activeBlock.Id : merge.Id),
                "Repeated-toggle transition differs from the independent next-state/version oracle.");
            IReadOnlyList<string> expectedTrace = step
                ? [$"ReadState:{binding.StateTargetId}@0", $"Compute:BooleanNot:{firstNot.Result}",
                   $"WriteState:{binding.StateTargetId}@0->1", $"Compute:BooleanNot:{secondNot.Result}",
                   $"WriteState:{binding.StateTargetId}@1->2"]
                : [$"ReadState:{binding.StateTargetId}@0"];
            Require(actual.OperationTrace.SequenceEqual(expectedTrace),
                "Repeated-toggle operation trace lost the source-pinned compute/write order.");
        }

        BehavioralEffectOperation[] activeOperations = activePath.Operations.ToArray();
        Refuse(validator, model with
        {
            Paths = model.Paths.Select(path => path.Id == activePath.Id
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write &&
                    write.InputVersion == 1 ? write with { InputVersion = 0 } : operation).ToArray() } : path).ToArray()
        }, "stale input version on second repeated write");
        Refuse(validator, model with
        {
            Paths = model.Paths.Select(path => path.Id == activePath.Id
                ? path with { Operations = [activeOperations[0], activeOperations[2], activeOperations[1], activeOperations[3]] } : path).ToArray()
        }, "reordered compute/write operations on repeated target");
        BehavioralEffectTransitionPrototype wrongSecondWriteValue = model with
        {
            Paths = model.Paths.Select(path => path.Id == activePath.Id
                ? path with { Operations = path.Operations.Select(operation => operation is BehavioralEffectWriteState write &&
                    write.InputVersion == 1 ? write with { ValueId = firstNot.Result } : operation).ToArray() } : path).ToArray()
        };
        BehavioralEffectEvaluation mutated = Evaluate(validator, wrongSecondWriteValue,
            new Dictionary<string, object>(StringComparer.Ordinal) { [binding.StateTargetId] = false },
            new Dictionary<string, object>(StringComparer.Ordinal) { [stepValueId] = true });
        Require(!Equals(mutated.State[binding.StateTargetId], false),
            "Independent next-state oracle failed to detect a wrong second-write SSA value.");
        Console.WriteLine($"Source-derived repeated-write Toggle CFG→state projection PASS; symbol={source.ExactSymbol}; semanticSha256={source.SemanticTextSha256}; vectors=4; activeWriteVersions=0→1→2; traceOrder=compute/write/compute/write; disposition=DiagnosticOnly");
    }

    private static void CheckCarryOracle(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        byte[] boundaryValues = [0, 1, 0x0F, 0x7F, 0x80, 0xFF];
        int comparisons = 0;
        foreach (byte a in boundaryValues)
        foreach (byte b in boundaryValues)
        foreach (bool initialCarry in new[] { false, true })
        {
            ushort initialPc = 0x1234;
            int promotedSum = (int)a + (int)b;
            ushort narrowedSum = unchecked((ushort)promotedSum);
            ushort resultWord = initialCarry ? unchecked((ushort)(narrowedSum + 1)) : narrowedSum;
            byte expectedResult = unchecked((byte)resultWord);
            var inputSsa = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["input.a"] = a,
                ["input.b"] = b,
                ["carry.next-true"] = true,
                ["carry.next-false"] = false,
                ["pc.next"] = unchecked((ushort)(initialPc + 1))
            };
            var initial = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["fixture.state.carry"] = initialCarry,
                ["fixture.state.pc"] = initialPc
            };
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model, initial, inputSsa);
            string expectedPath = initialCarry ? "carry-true-path" : "carry-false-path";
            bool expectedCarry = initialCarry;
            ushort expectedPc = unchecked((ushort)(initialPc + 1));
            Require(evaluated.PathId == expectedPath && Equals(evaluated.ReturnValue, expectedResult) &&
                    Equals(evaluated.State["fixture.state.carry"], expectedCarry) &&
                    Equals(evaluated.State["fixture.state.pc"], expectedPc),
                "Carry-shaped model differs from its independent branch/state oracle.");
            List<string> trace = evaluated.OperationTrace.ToList();
            int computeIndex = trace.FindIndex(operation =>
                operation.StartsWith("Compute:AddU8PromoteToI32:", StringComparison.Ordinal));
            int carryReadIndex = trace.FindIndex(operation =>
                operation == "ReadState:fixture.state.carry@0");
            int branchComputeIndex = trace.FindIndex(operation =>
                operation.StartsWith(initialCarry ? "Compute:IncrementU16Unchecked:" :
                    "Compute:TruncateU16ToU8Unchecked:", StringComparison.Ordinal));
            int firstWriteIndex = trace.FindIndex(operation =>
                operation.StartsWith("WriteState:", StringComparison.Ordinal));
            Require(computeIndex >= 0 && carryReadIndex > computeIndex &&
                    branchComputeIndex > carryReadIndex && firstWriteIndex > branchComputeIndex,
                "Ordered operation trace did not preserve compute-before-Carry and branch-compute-before-write.");
            comparisons++;
        }
        Require(comparisons == boundaryValues.Length * boundaryValues.Length * 2,
            "Carry-shaped independent boundary grid did not cover all inputs and Carry values.");
    }

    private static void CheckCounterOracle(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        foreach (ushort before in new ushort[] { 0, 7, ushort.MaxValue })
        foreach (bool clear in new[] { false, true })
        foreach (bool enabled in new[] { false, true })
        {
            ushort incremented = unchecked((ushort)(before + 1));
            ushort incrementedTwice = unchecked((ushort)(incremented + 1));
            ushort expected = clear ? (ushort)0 : enabled ? incrementedTwice : before;
            var initial = new Dictionary<string, object>(StringComparer.Ordinal)
            { ["fixture.counter"] = before };
            var inputs = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["input.enabled"] = enabled,
                ["input.clear"] = clear,
                ["counter.zero"] = (ushort)0
            };
            BehavioralEffectEvaluation evaluated = Evaluate(validator, model, initial, inputs);
            string path = clear ? (enabled ? "clear-and-enabled" : "clear-and-disabled") :
                enabled ? "increment" : "hold";
            Require(evaluated.PathId == path && Equals(evaluated.ReturnValue, expected) &&
                    Equals(evaluated.State["fixture.counter"], expected),
                "Non-8080 clear/enable model differs from its independent transition oracle.");
            if (!clear && enabled)
                Require(evaluated.OperationTrace is ["ReadState:fixture.counter@0", var helper1,
                        "Compute:IncrementU16Unchecked:counter.incremented", "WriteState:fixture.counter@0->1",
                        var helper2, "Compute:IncrementU16Unchecked:counter.incremented.twice",
                        "WriteState:fixture.counter@1->2", "ReadState:fixture.counter@2"] &&
                    helper1.StartsWith("Helper:", StringComparison.Ordinal) &&
                    helper2.StartsWith("Helper:", StringComparison.Ordinal), "Invalid repeated-helper/readback order.");
            else
                Require(evaluated.OperationTrace.Count == (clear ? 2 : 1) &&
                    !evaluated.OperationTrace.Any(op => op.StartsWith("Helper:", StringComparison.Ordinal)),
                    "Inactive helper was evaluated.");
        }
    }

    private static void CheckHelperMutations(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        var path = model.Paths.Single(p => p.Id == "increment");
        var call = (BehavioralHelperCall)path.Operations[0];
        var secondCall = (BehavioralHelperCall)path.Operations[2];
        var secondWrite = (BehavioralEffectWriteState)path.Operations[3];
        var read = (BehavioralEffectReadState)path.Operations[4];
        BehavioralEffectTransitionPrototype Change(BehavioralHelperCall helper, BehavioralEffectWriteState write,
            BehavioralEffectReadState after) =>
            model with { Paths = model.Paths.Select(p => p != path ? p : p with
                { Operations = [helper, path.Operations[1], secondCall, write, after] }).ToArray() };
        BehavioralEffectTransitionPrototype ChangeSecond(BehavioralHelperCall helper) =>
            model with { Paths = model.Paths.Select(p => p != path ? p : p with
                { Operations = [call, path.Operations[1], helper, secondWrite, read] }).ToArray() };
        Refuse(new(), model, "missing scalar helper binding");
        Refuse(validator, Change(call with { Symbol = call.Symbol + ".other" }, secondWrite, read), "foreign helper");
        Refuse(validator, Change(call with { SemanticTextSha256 = new string('0', 64) }, secondWrite, read), "stale body");
        Refuse(validator, Change(call with { OperandValueIds = ["input.clear"] }, secondWrite, read), "helper input type");
        Refuse(validator, Change(call, secondWrite with { InputVersion = 0 }, read), "stale second write version");
        Refuse(validator, ChangeSecond(secondCall with { OperandValueIds = ["input.clear"] }), "composed helper input type");
        Refuse(validator, ChangeSecond(secondCall with { Fault = BehavioralHelperFault.MayThrow }), "second helper MayThrow");
        Refuse(validator, Change(call with { Fault = BehavioralHelperFault.MayThrow }, secondWrite, read), "MayThrow helper");
        foreach (var fault in new[] { BehavioralHelperFault.Unknown, BehavioralHelperFault.MayThrow })
        {
            var unsafeModel = Change(call with { Fault = fault }, secondWrite, read);
            Refuse(validator, unsafeModel, "unproven helper totality");
            var unsafeSecond = ChangeSecond(secondCall with { Fault = fault });
            Refuse(validator, unsafeSecond, "unproven second helper totality");
            // Refuse the whole model before executing even a path bypassing the call.
            var state = new Dictionary<string, object> { ["fixture.counter"] = (ushort)9 };
            Require(!validator.TryEvaluate(unsafeModel, state, new Dictionary<string, object>
                { ["input.enabled"] = false, ["input.clear"] = true, ["counter.zero"] = (ushort)0 },
                out var result, out var reason) && result is null &&
                reason?.Contains("fault boundary", StringComparison.Ordinal) == true &&
                Equals(state["fixture.counter"], (ushort)9), "Unproven helper escaped preflight.");
            var secondState = new Dictionary<string, object> { ["fixture.counter"] = (ushort)9 };
            Require(!validator.TryEvaluate(unsafeSecond, secondState, new Dictionary<string, object>
                { ["input.enabled"] = false, ["input.clear"] = true, ["counter.zero"] = (ushort)0 },
                out var secondResult, out var secondReason) && secondResult is null &&
                secondReason?.Contains("fault boundary", StringComparison.Ordinal) == true &&
                Equals(secondState["fixture.counter"], (ushort)9), "Unproven second helper escaped preflight.");
        }
    }

    private static void CheckMutations(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        BehavioralEffectPath[] swappedPaths = model.Paths.Select(path => path with
        {
            Predicates = path.Predicates.Select(predicate => predicate with
                { ExpectedValue = !predicate.ExpectedValue }).ToArray()
        }).ToArray();
        BehavioralEffectTransitionPrototype swappedPredicate = model with { Paths = swappedPaths };
        Accept(validator, swappedPredicate, "swapped-predicate mutation shape");
        var carryInputs = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["input.a"] = (byte)1,
            ["input.b"] = (byte)2,
            ["carry.next-true"] = true,
            ["carry.next-false"] = false,
            ["pc.next"] = (ushort)0x1235
        };
        var carryState = new Dictionary<string, object>(StringComparer.Ordinal)
        { ["fixture.state.carry"] = true, ["fixture.state.pc"] = (ushort)0x1234 };
        BehavioralEffectEvaluation swappedResult = Evaluate(validator, swappedPredicate, carryState, carryInputs);
        var original = Evaluate(validator, model, carryState, carryInputs);
        Require(original.PathId == "carry-true-path" && Equals(original.ReturnValue, (byte)4) &&
                Equals(original.State["fixture.state.carry"], true) &&
                swappedResult.PathId == "carry-false-path" && Equals(swappedResult.ReturnValue, (byte)3) &&
                Equals(swappedResult.State["fixture.state.carry"], false),
            "Independent oracle did not detect the swapped path-predicate mutation.");

        BehavioralEffectPath first = model.Paths[0];
        Dictionary<string, int> staleReturn = first.ReturnStateVersions.ToDictionary(
            pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        staleReturn["fixture.state.carry"] = 0;
        Refuse(validator, model with
        {
            Paths = [first with { ReturnStateVersions = staleReturn }, model.Paths[1]]
        }, "stale state return version");

        BehavioralEffectPath[] reordered =
        [first with { Operations = first.Operations.Reverse().ToArray() }, model.Paths[1]];
        Refuse(validator, model with { Paths = reordered }, "reordered effects");

        BehavioralEffectPath missingWrite = first with
        {
            Operations = [first.Operations[0]],
            ReturnStateVersions = new Dictionary<string, int>(StringComparer.Ordinal)
            { ["fixture.state.carry"] = 1, ["fixture.state.pc"] = 1 }
        };
        Refuse(validator, model with { Paths = [missingWrite, model.Paths[1]] }, "missing state write");

        BehavioralEffectOperation duplicateCarryWrite =
            new BehavioralEffectWriteState(3, "fixture.state.carry", 1, 2, "carry.next-true");
        BehavioralEffectPath duplicateWrite = first with
        {
            Operations = [first.Operations[0], first.Operations[1],
                first.Operations[2], duplicateCarryWrite, first.Operations[3] with { Order = 4 }]
        };
        Refuse(validator, model with { Paths = [duplicateWrite, model.Paths[1]] }, "duplicate state write");

        BehavioralEffectValue[] wrongTypes = model.Values.Select(value => value.Id == "carry.next-true"
            ? value with { Type = Byte } : value).ToArray();
        Refuse(validator, model with { Values = wrongTypes }, "state/value type mismatch");

        BehavioralEffectValue[] wrongComputeType = model.Values.Select(value => value.Id == "sum.promoted"
            ? value with { Type = U16 } : value).ToArray();
        Refuse(validator, model with { Values = wrongComputeType }, "Compute result type mismatch");

        BehavioralEffectOperation[] missingComputeDefinition =
        [
            new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                "sum.narrowed", ["sum.promoted"]),
            new BehavioralEffectReadState(1, "fixture.state.carry", 0, "carry.read"),
            new BehavioralEffectReadState(2, "fixture.state.pc", 0, "pc.read")
        ];
        Refuse(validator, model with { Prelude = missingComputeDefinition }, "Compute use before definition");

        BehavioralEffectAliasProof[] unknownAlias = model.AliasProofs.Select(proof => proof with
        { Disposition = BehavioralEffectAliasDisposition.Unknown }).ToArray();
        Refuse(validator, model with { AliasProofs = unknownAlias }, "unknown alias");
    }

    private static void CheckComputeOrderMutation(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model)
    {
        BehavioralEffectOperation[] reorderedPrelude =
        [
            new BehavioralEffectReadState(0, "fixture.state.carry", 0, "carry.read"),
            new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.AddU8PromoteToI32,
                "sum.promoted", ["input.a", "input.b"]),
            new BehavioralEffectCompute(2, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                "sum.narrowed", ["sum.promoted"]),
            new BehavioralEffectReadState(3, "fixture.state.pc", 0, "pc.read")
        ];
        BehavioralEffectTransitionPrototype reorderedModel = model with { Prelude = reorderedPrelude };
        Accept(validator, reorderedModel, "compute/read order mutation shape");

        BehavioralEffectEvaluation evaluated = Evaluate(validator, reorderedModel,
            new Dictionary<string, object>(StringComparer.Ordinal)
            { ["fixture.state.carry"] = true, ["fixture.state.pc"] = (ushort)0x1234 },
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["input.a"] = (byte)1,
                ["input.b"] = (byte)2,
                ["carry.next-true"] = true,
                ["carry.next-false"] = false,
                ["pc.next"] = (ushort)0x1235
            });
        int computeIndex = evaluated.OperationTrace.ToList().FindIndex(operation =>
            operation.StartsWith("Compute:AddU8PromoteToI32:", StringComparison.Ordinal));
        int carryReadIndex = evaluated.OperationTrace.ToList().FindIndex(operation =>
            operation == "ReadState:fixture.state.carry@0");
        Require(carryReadIndex >= 0 && computeIndex > carryReadIndex,
            "Independent operation-order check failed to detect a Compute/ReadState reorder.");
    }

    private static BehavioralEffectEvaluation Evaluate(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, IReadOnlyDictionary<string, object> initial,
        IReadOnlyDictionary<string, object> values)
    {
        if (!validator.TryEvaluate(model, initial, values,
                out BehavioralEffectEvaluation? result, out string? refusal) || result is null)
            throw new InvalidDataException($"Expected diagnostic model evaluation; refused: {refusal}");
        return result;
    }

    private static void Accept(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, string name)
    {
        BehavioralEffectValidationResult result = validator.Validate(model);
        Require(result.Valid, $"Expected '{name}' to validate; refused: {result.Refusal}");
    }

    private static void Refuse(BehavioralEffectTransitionPrototypeValidator validator,
        BehavioralEffectTransitionPrototype model, string name)
    {
        BehavioralEffectValidationResult result = validator.Validate(model);
        Require(!result.Valid, $"Expected '{name}' mutation to refuse.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
