using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.Scheduling;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-pinned typed SSA def-use projection through an eager pure scalar select.</summary>
internal static class RoslynScalarSelectDependenceChecks
{
    private const string ExpectedSymbol = "Choose";
    private const string ExactDocumentationId = "M:SelectFixture.Choose(System.Int32,System.Boolean,System.Int32,System.Int32)";
    private const string SourcePin = "a0da9b6e0449a765b2731bed3879b39c51ca6ca43d9dc74735224a08fdedf16b";

    public static void Run()
    {
        const string source = """
            public static class SelectFixture
            {
                public static int Choose(int value, bool chooseXor, int xorMask, int andMask)
                {
                    int xorValue = unchecked(value ^ xorMask);
                    int andValue = unchecked(value & andMask);
                    return chooseXor ? xorValue : andValue;
                }

                public static int ChooseCall(int value, bool chooseXor, int xorMask, int andMask) =>
                    Choose(value, chooseXor, xorMask, andMask);
            }
            """;
        CSharpCompilation compilation = Compile(source, "R53SelectDependenceFixture");
        IMethodSymbol method = compilation.GetTypeByMetadataName("SelectFixture")!.GetMembers("Choose")
            .OfType<IMethodSymbol>().Single();
        BehavioralIrResult build = new RoslynBehavioralScalarBuilder().Build(compilation, method);
        Require(build.Accepted, "Roslyn scalar SSA builder refused supported Select fixture: " + build.RefusalReason);
        BehavioralScalarFunction function = build.Function!;
        string sourcePin = SemanticSha(method);
        Require(sourcePin == SourcePin && method.GetDocumentationCommentId() == ExactDocumentationId &&
            method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == ExpectedSymbol &&
            function.SemanticTextSha256 == SyntaxTreeSha(method) && function.ExactSymbol == ExpectedSymbol &&
            function.BlockCount == 1,
            $"Source/symbol pin or shape changed; sha={sourcePin}; doc={method.GetDocumentationCommentId()}; " +
            $"symbol={method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; " +
            $"semantic={function.SemanticTextSha256}; syntax={SyntaxTreeSha(method)}; blocks={function.BlockCount}; operations=" +
            string.Join(',', function.Instructions.Select(item => item.Opcode)));

        BehavioralInstruction[] instructions = function.Instructions.ToArray();
        BehavioralInstruction[] arguments = instructions.Where(item => item.Opcode == BehavioralOpcode.Argument)
            .OrderBy(item => item.ArgumentOrdinal).ToArray();
        BehavioralInstruction[] operations = instructions.Where(item => item.Opcode != BehavioralOpcode.Argument).ToArray();
        Require(arguments.Select(item => item.ArgumentOrdinal).SequenceEqual(new int?[] { 0, 1, 2, 3 }) &&
            operations.Select(item => item.Opcode).SequenceEqual(new[]
            {
                BehavioralOpcode.BitwiseXor, BehavioralOpcode.BitwiseAnd, BehavioralOpcode.Select
            }) && operations[0].Operands.SequenceEqual([arguments[0].Result, arguments[2].Result]) &&
            operations[1].Operands.SequenceEqual([arguments[0].Result, arguments[3].Result]) &&
            operations[2].Operands.SequenceEqual([arguments[1].Result, operations[0].Result, operations[1].Result]) &&
            function.ReturnValue == operations[2].Result,
            "Typed scalar SSA must retain both arm computations, condition order, and the selected return value.");

        string[] ids = operations.Select((instruction, index) =>
            $"op.{instruction.Opcode.ToString().ToLowerInvariant()}.{index}:src-{sourcePin}").ToArray();
        Dictionary<string, string> operationIdByValue = operations.Select((instruction, index) =>
                (instruction.Result, Id: ids[index]))
            .ToDictionary(item => item.Result, item => item.Id, StringComparer.Ordinal);
        BehavioralScalarDefUseEdge[] projectedEdges = BehavioralScalarDefUseProjector.Project(instructions).ToArray();
        List<ScheduleDependence> edges = projectedEdges.Select(edge => new ScheduleDependence(
            operationIdByValue[edge.ProducerValue], operationIdByValue[edge.ConsumerValue], 0, 0,
            ScheduleDependenceKind.Value)).ToList();
        ScheduleDependence[] expectedEdges =
        [
            new(ids[0], ids[2], 0, 0, ScheduleDependenceKind.Value),
            new(ids[1], ids[2], 0, 0, ScheduleDependenceKind.Value)
        ];
        Require(edges.SequenceEqual(expectedEdges), "Select SSA def-use edges are missing, duplicated, or reordered.");
        Require(RefusesMalformedSsa(instructions, duplicateResult: true) &&
            RefusesMalformedSsa(instructions, undefinedOperand: true) &&
            RefusesMalformedSsa(instructions, missingResult: true) &&
            RefusesMalformedSsa(instructions, malformedAlias: true),
            "The shared def-use projector admitted malformed SSA definitions, operands, or aliases.");
        BehavioralScalarDefUseEdge[] aliasEdges = ProjectThroughAlias(instructions);
        Require(aliasEdges.SequenceEqual(ExpectedProjectedEdges(operations)),
            "A transparent Copy chain changed the producer or consumer SSA identity.");

        ScheduleOperationProfile[] profiles = operations.Select((instruction, index) => new ScheduleOperationProfile(
            ids[index], ResultLatencyCycles: 0, CombinationalDelayPicoseconds: 50,
            ResourceModelKnown: true, RequiredResourceId: null, ResourceOccupancyCycles: 0)).ToArray();
        ScheduleProblemInput problem = new("diagnostic.select.fixture.clock", 500, null,
            ImmutableArray.CreateRange(profiles), ImmutableArray.CreateRange(edges),
            ImmutableArray<ScheduleResourceCapacity>.Empty);
        ScheduleCertificate certificate = new(problem.ComputeDigest(), ImmutableArray.Create(
            new ScheduleAssignment(ids[0], 0, null, null), new ScheduleAssignment(ids[1], 0, null, null),
            new ScheduleAssignment(ids[2], 0, null, null)));
        Require(ScheduleCertificateVerifier.Verify(problem, certificate).Feasible,
            "Source-pinned Select feasibility certificate refused.");
        Require(CompareIndependentOracle(compilation) == 2 * 17 * 17 * 17,
            "Independent Select oracle did not cover its complete bounded input grid.");

        CSharpCompilation changedArm = Compile(source.Replace("chooseXor ? xorValue : andValue",
            "chooseXor ? andValue : xorValue", StringComparison.Ordinal), "R53SelectArmMutation");
        IMethodSymbol changedMethod = changedArm.GetTypeByMetadataName("SelectFixture")!.GetMembers("Choose")
            .OfType<IMethodSymbol>().Single();
        Require(SemanticSha(changedMethod) != SourcePin,
            "Swapped select arms escaped the exact source pin.");
        IMethodSymbol helper = compilation.GetTypeByMetadataName("SelectFixture")!.GetMembers("ChooseCall")
            .OfType<IMethodSymbol>().Single();
        Require(!new RoslynBehavioralScalarBuilder().Build(compilation, helper).Accepted,
            "An unsupported helper invocation was admitted into the Select projection profile.");
        Require(!ScheduleCertificateVerifier.Verify(problem with
            { Dependences = ImmutableArray.CreateRange(edges.Take(1)) }, certificate).Feasible,
            "A certificate remained valid after a Select def-use edge was removed.");

        Console.WriteLine($"DiagnosticOnly Roslyn scalar Select dependence projection PASS; symbol={ExpectedSymbol}; " +
            $"sourceSha256={sourcePin}; operations={operations.Length}; derivedValueEdges={edges.Count}; " +
            $"oracleCases={2 * 17 * 17 * 17}; certificate=FeasibilityOnly; " +
            "mutations=swapped select arms, duplicate/missing/undefined SSA, malformed alias, unsupported helper, stale dependency digest; " +
            "memory=excluded; CFG=excluded; scheduler=NotRun");
    }

    private static int CompareIndependentOracle(CSharpCompilation compilation)
    {
        using MemoryStream image = new();
        Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
        Require(emit.Success, "Pinned Select fixture could not emit for compiled-C# oracle.");
        image.Position = 0;
        Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(image);
        MethodInfo choose = assembly.GetType("SelectFixture", throwOnError: true)!.GetMethod("Choose",
            BindingFlags.Public | BindingFlags.Static)!;
        int cases = 0;
        for (int value = -8; value <= 8; value++)
            for (int maskA = -8; maskA <= 8; maskA++)
                for (int maskB = -8; maskB <= 8; maskB++)
                    foreach (bool condition in new[] { false, true })
                    {
                        int expected = condition ? unchecked(value ^ maskA) : unchecked(value & maskB);
                        object? actual = choose.Invoke(null, [value, condition, maskA, maskB]);
                        Require(actual is int result && result == expected,
                            $"Independent compiled-C# Select oracle mismatch at ({value},{condition},{maskA},{maskB}).");
                        cases++;
                    }
        return cases;
    }

    private static bool RefusesMalformedSsa(IReadOnlyList<BehavioralInstruction> instructions,
        bool duplicateResult = false, bool undefinedOperand = false, bool missingResult = false,
        bool malformedAlias = false)
    {
        BehavioralInstruction[] mutated = instructions.ToArray();
        if (duplicateResult)
            mutated[1] = mutated[1] with { Result = mutated[0].Result };
        if (undefinedOperand)
            mutated[^1] = mutated[^1] with { Operands = ["missing.ssa.value"] };
        if (missingResult)
            mutated[1] = mutated[1] with { Result = " " };
        if (malformedAlias)
        {
            BehavioralInstruction source = mutated[2];
            mutated[2] = source with { Opcode = BehavioralOpcode.Copy, Operands = [mutated[0].Result, mutated[1].Result] };
        }
        try
        {
            _ = BehavioralScalarDefUseProjector.Project(mutated);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static BehavioralScalarDefUseEdge[] ProjectThroughAlias(
        IReadOnlyList<BehavioralInstruction> instructions)
    {
        BehavioralInstruction[] withAlias = new BehavioralInstruction[instructions.Count + 1];
        int producerIndex = Array.FindIndex(instructions.ToArray(), item => item.Opcode == BehavioralOpcode.BitwiseXor);
        if (producerIndex < 0) throw new InvalidOperationException("Pinned SSA fixture lost its XOR producer.");
        for (int index = 0; index <= producerIndex; index++) withAlias[index] = instructions[index];
        BehavioralInstruction producer = instructions[producerIndex];
        const string aliasValue = "fixture.alias.xor";
        withAlias[producerIndex + 1] = producer with
        {
            Result = aliasValue,
            Opcode = BehavioralOpcode.Copy,
            Operands = [producer.Result]
        };
        for (int index = producerIndex + 1; index < instructions.Count; index++)
        {
            BehavioralInstruction instruction = instructions[index];
            if (instruction.Opcode == BehavioralOpcode.Select)
                instruction = instruction with
                {
                    Operands = [instruction.Operands[0], aliasValue, instruction.Operands[2]]
                };
            withAlias[index + 1] = instruction;
        }
        return BehavioralScalarDefUseProjector.Project(withAlias).ToArray();
    }

    private static BehavioralScalarDefUseEdge[] ExpectedProjectedEdges(
        IReadOnlyList<BehavioralInstruction> operations) =>
    [
        new(operations[0].Result, operations[2].Result),
        new(operations[1].Result, operations[2].Result)
    ];

    private static CSharpCompilation Compile(string source, string assemblyName)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
        string[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        return CSharpCompilation.Create(assemblyName, [tree], references.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static string SemanticSha(IMethodSymbol method) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(method.DeclaringSyntaxReferences.Single().GetSyntax().ToFullString())));

    private static string SyntaxTreeSha(IMethodSymbol method) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(method.DeclaringSyntaxReferences.Single().SyntaxTree.GetText().ToString())));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
