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

/// <summary>Source-pinned typed Convert/Add def-use and compatibility rows.</summary>
internal static class RoslynScalarConvertAddDependenceChecks
{
    private const string ExpectedSymbol = "Fold";
    private const string ExactDocumentationId = "M:ConvertFixture.Fold(System.Byte,System.SByte)";
    private const string SourcePin = "5272783d0fb9191fcb87c390538e5075265ad174a8c5b04a3ca5645180cd70cc";

    public static void Run()
    {
        const string source = """
            public static class ConvertFixture
            {
                public static ushort Fold(byte u, sbyte s)
                {
                    int unsignedValue = unchecked((int)u);
                    int signedValue = unchecked((int)s);
                    int sum = unchecked(unsignedValue + signedValue);
                    return unchecked((ushort)sum);
                }

                private static byte Identity(byte value) => value;
                public static ushort FoldCall(byte u, sbyte s) =>
                    unchecked((ushort)(Identity(u) + s));
            }
            """;
        CSharpCompilation compilation = Compile(source, "R52ConvertAddDependenceFixture");
        IMethodSymbol method = compilation.GetTypeByMetadataName("ConvertFixture")!.GetMembers("Fold")
            .OfType<IMethodSymbol>().Single();
        BehavioralIrResult build = new RoslynBehavioralScalarBuilder().Build(compilation, method);
        Require(build.Accepted, "Roslyn scalar SSA builder refused supported Convert/Add fixture: " + build.RefusalReason);
        BehavioralScalarFunction function = build.Function!;
        string sourcePin = SemanticSha(method);
        Require(sourcePin == SourcePin && method.GetDocumentationCommentId() == ExactDocumentationId &&
            method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == ExpectedSymbol &&
            function.SemanticTextSha256 == SyntaxTreeSha(method) && function.ExactSymbol == ExpectedSymbol &&
            function.BlockCount == 1, $"Source/symbol pin or shape changed; sha={sourcePin}.");

        BehavioralInstruction[] scheduled = function.Instructions
            .Where(item => item.Opcode != BehavioralOpcode.Argument).ToArray();
        BehavioralInstruction[] arguments = function.Instructions
            .Where(item => item.Opcode == BehavioralOpcode.Argument).ToArray();
        Require(scheduled.Length == 4 &&
            scheduled.Select(item => item.Opcode).SequenceEqual(new[]
            {
                BehavioralOpcode.Convert, BehavioralOpcode.Convert, BehavioralOpcode.Add, BehavioralOpcode.Convert
            }) && arguments.Length == 2 && arguments.Select(item => item.ArgumentOrdinal)
                .SequenceEqual(new int?[] { 0, 1 }) &&
            scheduled[0].Operands.SequenceEqual([arguments[0].Result]) &&
            scheduled[1].Operands.SequenceEqual([arguments[1].Result]) &&
            scheduled[2].Operands.SequenceEqual([scheduled[0].Result, scheduled[1].Result]) &&
            scheduled[3].Operands.SequenceEqual([scheduled[2].Result]),
            "Expected two input Converts, ordered Add operands and one result Truncate.");
        Require(scheduled.All(item => item.Type.Width is 16 or 32) &&
            arguments[0].Type.ClrType == "byte" && arguments[1].Type.ClrType == "sbyte" &&
            scheduled[0].Type.ClrType == "int" && scheduled[1].Type.ClrType == "int" &&
            scheduled[2].Type.ClrType == "int" && scheduled[3].Type.ClrType == "ushort" &&
            scheduled[0].ConversionKind == BehavioralConversionKind.ZeroExtend &&
            scheduled[1].ConversionKind == BehavioralConversionKind.SignExtend &&
            scheduled[2].ConversionKind is null &&
            scheduled[3].ConversionKind == BehavioralConversionKind.Truncate,
            "Convert/Add static type, width, or conversion-kind catalog row changed.");

        string[] ids = scheduled.Select((instruction, index) =>
            $"op.{instruction.Opcode.ToString().ToLowerInvariant()}.{index}:src-{sourcePin}").ToArray();
        long[] delays = [45, 45, 70, 45]; // Explicit profile inputs; not source-derived timing.
        ScheduleOperationProfile[] profiles = scheduled.Select((instruction, index) =>
            new ScheduleOperationProfile(ids[index], ResultLatencyCycles: 0,
                CombinationalDelayPicoseconds: delays[index], ResourceModelKnown: true,
                RequiredResourceId: null, ResourceOccupancyCycles: 0)).ToArray();
        Dictionary<string, string> producerByValue = scheduled.Select((instruction, index) =>
                (instruction.Result, Id: ids[index]))
            .ToDictionary(item => item.Result, item => item.Id, StringComparer.Ordinal);
        List<ScheduleDependence> edges = [];
        foreach (var (instruction, index) in scheduled.Select((instruction, index) => (instruction, index)))
            foreach (string operand in instruction.Operands)
                if (producerByValue.TryGetValue(operand, out string? producer))
                    edges.Add(new(producer, ids[index], profiles.Single(item => item.Id == producer)
                        .ResultLatencyCycles!.Value, 0, ScheduleDependenceKind.Value));
        ScheduleDependence[] expectedEdges =
        [
            new(ids[0], ids[2], 0, 0, ScheduleDependenceKind.Value),
            new(ids[1], ids[2], 0, 0, ScheduleDependenceKind.Value),
            new(ids[2], ids[3], 0, 0, ScheduleDependenceKind.Value)
        ];
        Require(edges.SequenceEqual(expectedEdges), "Typed Convert/Add SSA use-def edges changed or were omitted.");

        ScheduleProblemInput problem = new("diagnostic.convert-add.clock", 500, null,
            ImmutableArray.CreateRange(profiles), ImmutableArray.CreateRange(edges),
            ImmutableArray<ScheduleResourceCapacity>.Empty);
        ScheduleCertificate certificate = new(problem.ComputeDigest(), ImmutableArray.Create(
            new ScheduleAssignment(ids[0], 0, null, null), new ScheduleAssignment(ids[1], 0, null, null),
            new ScheduleAssignment(ids[2], 0, null, null), new ScheduleAssignment(ids[3], 0, null, null)));
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate);
        Require(check.Feasible, "Convert/Add certificate refused: " + check.Refusal);
        int oracleCases = CompareIndependentOracle(compilation);

        CSharpCompilation changed = Compile(source.Replace("unchecked((int)u)", "checked((int)u)",
            StringComparison.Ordinal), "R52CheckedConvertMutation");
        IMethodSymbol changedMethod = changed.GetTypeByMetadataName("ConvertFixture")!.GetMembers("Fold")
            .OfType<IMethodSymbol>().Single();
        Require(SemanticSha(changedMethod) != SourcePin &&
            !new RoslynBehavioralScalarBuilder().Build(changed, changedMethod).Accepted,
            "Checked conversion escaped the source pin or supported scalar operation profile.");
        string checkedAddSource = source.Replace("unchecked(unsignedValue + signedValue)",
            "checked(unsignedValue + signedValue)", StringComparison.Ordinal);
        CSharpCompilation checkedAdd = Compile(checkedAddSource, "R52CheckedAddMutation");
        IMethodSymbol checkedAddMethod = checkedAdd.GetTypeByMetadataName("ConvertFixture")!.GetMembers("Fold")
            .OfType<IMethodSymbol>().Single();
        Require(SemanticSha(checkedAddMethod) != SourcePin &&
            !new RoslynBehavioralScalarBuilder().Build(checkedAdd, checkedAddMethod).Accepted,
            "Checked Add escaped the source pin or supported scalar operation profile.");
        foreach (string mutatedSource in new[]
        {
            source.Replace("unchecked((int)u)", "unchecked((int)s)", StringComparison.Ordinal),
            source.Replace("unsignedValue + signedValue", "signedValue + unsignedValue", StringComparison.Ordinal)
        })
        {
            CSharpCompilation operandMutation = Compile(mutatedSource, "R52OperandMutation");
            IMethodSymbol operandMutationMethod = operandMutation.GetTypeByMetadataName("ConvertFixture")!
                .GetMembers("Fold").OfType<IMethodSymbol>().Single();
            Require(SemanticSha(operandMutationMethod) != SourcePin,
                "A changed input-to-convert or Add operand order escaped the exact source pin.");
        }
        IMethodSymbol callMethod = compilation.GetTypeByMetadataName("ConvertFixture")!.GetMembers("FoldCall")
            .OfType<IMethodSymbol>().Single();
        Require(!new RoslynBehavioralScalarBuilder().Build(compilation, callMethod).Accepted,
            "A user helper invocation was admitted into the pure Convert/Add profile.");
        Require(!ScheduleCertificateVerifier.Verify(problem with
            { Dependences = ImmutableArray.CreateRange(edges.Skip(1)) }, certificate).Feasible,
            "A certificate remained valid after a typed Convert/Add edge was removed.");

        Console.WriteLine($"DiagnosticOnly Roslyn typed Convert/Add dependence projection PASS; symbol={ExpectedSymbol}; " +
            $"sourceSha256={sourcePin}; operations={scheduled.Length}; edges={edges.Count}; " +
            "convertRows=zeroExtend/signExtend/truncate; oracleCases=" + oracleCases +
            "; certificate=FeasibilityOnly; mutations=checked convert/add, source operand binding/order, helper call, stale digest; " +
            "memory=excluded; CFG=excluded; scheduler=NotRun");
    }

    private static int CompareIndependentOracle(CSharpCompilation compilation)
    {
        using MemoryStream image = new();
        Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
        Require(emit.Success, "Pinned Convert/Add fixture could not emit for compiled-C# oracle.");
        image.Position = 0;
        Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(image);
        MethodInfo fold = assembly.GetType("ConvertFixture", throwOnError: true)!.GetMethod("Fold",
            BindingFlags.Public | BindingFlags.Static)!;
        int cases = 0;
        for (int u = 0; u <= byte.MaxValue; u++)
            for (int s = sbyte.MinValue; s <= sbyte.MaxValue; s++)
            {
                int signedValue = (s & 0x80) == 0 ? s : s | unchecked((int)0xffffff00);
                ushort expected = (ushort)((u + signedValue) & 0xffff);
                object? actual = fold.Invoke(null, [(byte)u, (sbyte)s]);
                Require(actual is ushort value && value == expected,
                    $"Compiled-C# Convert/Add oracle mismatch at ({u},{s}).");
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
