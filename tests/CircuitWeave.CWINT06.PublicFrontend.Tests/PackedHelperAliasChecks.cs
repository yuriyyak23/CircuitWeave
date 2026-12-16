using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

internal static class PackedHelperAliasChecks
{
    internal static void Run()
    {
        const string source = """
            public sealed class State
            {
                public uint X;
                public uint Y;

                static void Update(State writer, uint value, State reader)
                {
                    writer.X = value;
                    reader.Y = reader.X ^ reader.Y;
                }

                static void Replace(State writer, State reader)
                {
                    reader = writer;
                    reader.X = 3u;
                }

                public static void Step(State s, uint value)
                {
                    var alias = s;
                    Update(reader: alias, value: value, writer: s);
                }

                public static void Different(State s, State other)
                {
                    Update(s, 1u, other);
                }

                public static void Reassigned(State s)
                {
                    Replace(s, s);
                }
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(source, path: "State.cs");
        var compilation = CSharpCompilation.Create("SharedState", [tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Invalid receiver fixture.");
        var state = compilation.GetTypeByMetadataName("State")!;
        var x = new PackedStateFieldBindingV1((IFieldSymbol)state.GetMembers("X").Single(), 0, 32);
        var y = new PackedStateFieldBindingV1((IFieldSymbol)state.GetMembers("Y").Single(), 32, 32);
        PackedStateProjectionResultV1 Project(string name)
        {
            var method = (IMethodSymbol)state.GetMembers(name).Single();
            var syntax = method.DeclaringSyntaxReferences.Single().GetSyntax();
            var body = (IMethodBodyOperation)compilation.GetSemanticModel(tree).GetOperation(syntax)!;
            return RoslynPackedStateProjection.Analyze(compilation, method, body,
                new(state, method.Parameters[0], 64, [x, y]) { NonNullSelectedPaths = true });
        }
        var result = Project("Step");
        if (!result.Accepted || result.StateSsa is not { } ssa)
            throw new InvalidOperationException("Shared state call refused: " + result.Refusal);
        var definitions = ssa.ExecutableInstructions.ToDictionary(i => i.Result);
        string Resolve(string value)
        {
            while (definitions[value] is { Opcode: BehavioralOpcode.Copy } copy)
                value = copy.Operands.Single();
            return value;
        }
        var xor = definitions[Resolve(ssa.ExitValues[y])];
        if (xor.Opcode != BehavioralOpcode.BitwiseXor ||
            Resolve(xor.Operands[0]) != Resolve(ssa.ExitValues[x]) ||
            definitions[Resolve(ssa.ExitValues[x])].ArgumentOrdinal != 1 ||
            Resolve(xor.Operands[1]) != ssa.InitialValues[y])
            throw new InvalidOperationException("Aliased read did not see the preceding write and the incoming Y.");
        if (Project("Different").Accepted || Project("Reassigned").Accepted)
            throw new InvalidOperationException("Unproven or reassigned state identity was accepted.");
    }
}
