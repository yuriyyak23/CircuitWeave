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

/// <summary>Source-derived scalar SSA dependencies for an independent pure non-memory shape.</summary>
internal static class RoslynPureDependenceProjectionChecks
{
    private const string ExpectedSymbol = "Mix";
    private const string ExactDocumentationId = "M:Fixture.Mix(System.Int32,System.Int32,System.Int32)";
    private const string SourcePin = "0517d735cf1c09499466b1e4d813166e2a7bc18595aaeed5bf278b3399e009ed";
    private const int ClockPeriodPicoseconds = 500;
    private const long AddDelayPicoseconds = 60;
    private const long MultiplyDelayPicoseconds = 120;

    public static void Run()
    {
        const string source = """
            public static class Fixture
            {
                public static int Mix(int a, int b, int c)
                {
                    int left = unchecked(a + b);
                    int right = unchecked(b * c);
                    return unchecked(left + right);
                }

                public static int MixCall(int a, int b, int c) => Mix(a, b, c);
            }
            """;
        CSharpCompilation compilation = Compile(source, "R51PureDependenceFixture");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Mix")
            .OfType<IMethodSymbol>().Single();
        BehavioralScalarFunction function = Build(compilation, method);
        string sourcePin = SemanticSha(method);
        Require(method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == ExpectedSymbol &&
            method.GetDocumentationCommentId() == ExactDocumentationId &&
            sourcePin == SourcePin &&
            function.SemanticTextSha256 == SyntaxTreeSha(method) &&
            function.ExactSymbol == ExpectedSymbol && function.BlockCount == 1 &&
            function.Instructions.Select(item => item.Opcode).SequenceEqual(new[]
            {
                BehavioralOpcode.Argument, BehavioralOpcode.Argument, BehavioralOpcode.Add,
                BehavioralOpcode.Argument, BehavioralOpcode.Multiply, BehavioralOpcode.Add
            }), $"Exact method, source pin, or scalar SSA operation shape changed; sourceSha256={sourcePin}; " +
                $"symbol={method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; " +
                $"ops={string.Join(',', function.Instructions.Select(item => item.Opcode))}");
        int oracleCases = CompareIndependentOracle(compilation);

        BehavioralInstruction[] scheduled = function.Instructions
            .Where(item => item.Opcode is not BehavioralOpcode.Argument).ToArray();
        Require(scheduled.Length == 3 && scheduled.All(item => item.Type.ClrType == "int" && item.Type.Width == 32),
            "Scheduled SSA operations must be exactly three typed Int32 operators: " +
            string.Join(",", scheduled.Select(item => $"{item.Type.ClrType}/{item.Type.Width}")));
        string[] ids = scheduled.Select((instruction, index) =>
            $"op.{instruction.Opcode.ToString().ToLowerInvariant()}.{index}:src-{sourcePin}").ToArray();
        ScheduleOperationProfile[] profiles = scheduled.Select((instruction, index) => new ScheduleOperationProfile(
            ids[index], ResultLatencyCycles: 0,
            CombinationalDelayPicoseconds: instruction.Opcode == BehavioralOpcode.Multiply
                ? MultiplyDelayPicoseconds : AddDelayPicoseconds,
            ResourceModelKnown: true, RequiredResourceId: null, ResourceOccupancyCycles: 0)).ToArray();

        Dictionary<string, string> producerByValue = scheduled.Select((instruction, index) =>
                (instruction.Result, Id: ids[index]))
            .ToDictionary(item => item.Result, item => item.Id, StringComparer.Ordinal);
        List<ScheduleDependence> edges = [];
        foreach (var (instruction, index) in scheduled.Select((instruction, index) => (instruction, index)))
            foreach (string operand in instruction.Operands)
                if (producerByValue.TryGetValue(operand, out string? producer))
                    edges.Add(new(producer, ids[index], profiles.Single(item => item.Id == producer)
                        .ResultLatencyCycles!.Value, 0, ScheduleDependenceKind.Value));

        ScheduleDependence[] independentlyExpected =
        [
            new(ids[0], ids[2], 0, 0, ScheduleDependenceKind.Value),
            new(ids[1], ids[2], 0, 0, ScheduleDependenceKind.Value)
        ];
        Require(edges.SequenceEqual(independentlyExpected),
            "Roslyn-derived SSA use/def graph did not preserve the independent computations and final join.");
        Require(scheduled[0].Operands.All(operand => function.Instructions.Any(item =>
                item.Result == operand && item.Opcode == BehavioralOpcode.Argument)) &&
            scheduled[1].Operands.All(operand => function.Instructions.Any(item =>
                item.Result == operand && item.Opcode == BehavioralOpcode.Argument)),
            "Independent source parameters must be explicitly bound as inputs, not invented as operation edges.");

        ScheduleProblemInput problem = new("diagnostic.pure.fixture.clock", ClockPeriodPicoseconds, null,
            ImmutableArray.CreateRange(profiles), ImmutableArray.CreateRange(edges),
            ImmutableArray<ScheduleResourceCapacity>.Empty);
        ScheduleCertificate certificate = new(problem.ComputeDigest(), ImmutableArray.Create(
            new ScheduleAssignment(ids[0], 0, null, null),
            new ScheduleAssignment(ids[1], 0, null, null),
            new ScheduleAssignment(ids[2], 0, null, null)));
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate);
        Require(check.Feasible, "Source-pinned pure SSA feasibility certificate refused: " + check.Refusal);

        foreach ((string left, string right) in new[]
        {
            ("a + b", "a - b"), ("b * c", "b / c")
        })
        {
            CSharpCompilation mutated = Compile(source.Replace(left, right, StringComparison.Ordinal),
                "R51PureDependenceMutatedFixture");
            IMethodSymbol mutatedMethod = mutated.GetTypeByMetadataName("Fixture")!.GetMembers("Mix")
                .OfType<IMethodSymbol>().Single();
            Require(SemanticSha(mutatedMethod) != SourcePin,
                $"Source mutation '{left}' → '{right}' escaped the exact source pin.");
        }
        Require(!new RoslynBehavioralScalarBuilder().Build(compilation,
                compilation.GetTypeByMetadataName("Fixture")!.GetMembers("MixCall").OfType<IMethodSymbol>().Single()).Accepted,
            "Unsupported helper call was admitted into this source-pinned pure dependence profile.");
        ScheduleCertificateCheck stale = ScheduleCertificateVerifier.Verify(problem with
            { Dependences = ImmutableArray.CreateRange(edges.Take(1)) }, certificate);
        Require(!stale.Feasible, "Certificate was accepted after its dependency manifest changed.");

        Console.WriteLine($"DiagnosticOnly Roslyn pure SSA dependence projection PASS; symbol={ExpectedSymbol}; " +
            $"sourceSha256={sourcePin}; operations={scheduled.Length}; derivedValueEdges={edges.Count}; " +
            $"independentInputs=bound; oracleCases={oracleCases}; certificate=FeasibilityOnly; " +
            "mutations=source arithmetic, unsupported call, stale digest; " +
            "memory=excluded; CFG=excluded; scheduler=NotRun");
    }

    private static BehavioralScalarFunction Build(Compilation compilation, IMethodSymbol method)
    {
        BehavioralIrResult result = new RoslynBehavioralScalarBuilder().Build(compilation, method);
        Require(result.Accepted, "Roslyn scalar SSA builder refused supported fixture: " + result.RefusalReason);
        return result.Function!;
    }

    private static int CompareIndependentOracle(CSharpCompilation compilation)
    {
        using MemoryStream image = new();
        Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
        Require(emit.Success, "Pinned pure fixture could not be emitted for the independent oracle.");
        image.Position = 0;
        Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(image);
        MethodInfo method = assembly.GetType("Fixture", throwOnError: true)!.GetMethod("Mix",
            BindingFlags.Public | BindingFlags.Static)!;
        int cases = 0;
        for (int a = -4; a <= 4; a++)
            for (int b = -4; b <= 4; b++)
                for (int c = -4; c <= 4; c++)
                {
                    int expected = unchecked(unchecked(a + b) + unchecked(b * c));
                    object? actual = method.Invoke(null, [a, b, c]);
                    Require(actual is int value && value == expected,
                        $"Independent compiled-C# oracle mismatch at ({a},{b},{c}).");
                    cases++;
                }
        return cases;
    }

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
