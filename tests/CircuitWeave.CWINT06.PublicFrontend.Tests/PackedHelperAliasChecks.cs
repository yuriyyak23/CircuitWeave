using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using System.Text;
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

                static void Choose(State writer, State reader, bool condition)
                {
                    if (condition) writer.X = 1u;
                    else reader.Y = reader.X;
                }

                public static void Conditional(State s, bool condition)
                {
                    Choose(s, s, condition);
                }

                public static void WithArgument(State s)
                {
                    Update(reader: s, value: s.X, writer: s);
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
        var inputs = new PinnedRoslynCandidateInputs("State.cs", "SharedState", Encoding.UTF8.GetBytes(source),
            File.ReadAllBytes(typeof(object).Assembly.Location));
        var compilation = inputs.Compile();
        var tree = compilation.SyntaxTrees.Single(t => t.FilePath == "State.cs");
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
        var orderedEffects = ssa.Effects.OrderBy(effect => effect.Sequence).ToArray();
        if (!orderedEffects.Select(e => (e.Location, e.Kind)).SequenceEqual([
                (x, PackedStateAccessKindV1.Write), (y, PackedStateAccessKindV1.Read), (y, PackedStateAccessKindV1.Write)]) ||
            orderedEffects.Select(effect => effect.Sequence).Distinct().Count() != 3 ||
            orderedEffects[1].Before != 0 || orderedEffects[1].ReadValue?.Version != orderedEffects[1].Before ||
            orderedEffects[2].Before != orderedEffects[1].After ||
            orderedEffects[2].WriteValue?.Version != orderedEffects[2].After)
            throw new InvalidOperationException("Aliased helper effects lost source order or the read-before-write dependency.");
        var withArgument = Project("WithArgument");
        if (withArgument.StateSsa?.Effects is not
            [{ Kind: PackedStateAccessKindV1.Read, CallStart: null, Before: 0 },
             { Kind: PackedStateAccessKindV1.Write, CallStart: not null }, ..])
            throw new InvalidOperationException("Argument read must precede the helper: " + withArgument.Refusal);
        var conditional = Project("Conditional");
        if (conditional.StateSsa is not { } joined ||
            !joined.Effects.Select(e => (e.Location, e.Kind)).SequenceEqual([
                (x, PackedStateAccessKindV1.Read), (y, PackedStateAccessKindV1.Read),
                (x, PackedStateAccessKindV1.Write), (y, PackedStateAccessKindV1.Write)]) ||
            joined.Effects.Select(e => e.Sequence).Distinct().Count() != 4 ||
            joined.Effects.Where(e => e.Kind == PackedStateAccessKindV1.Write)
                .Any(e => e.Before != 0 || e.WriteValue?.Version != e.After))
            throw new InvalidOperationException("Branch helper effects lost source order or incoming state dependencies: " + conditional.Refusal);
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

        var frontend = new BoundedRoslynHardwareFrontend(inputs);
        var selector = new PackedStateSelectionV1("SharedState", "State.cs", inputs.SourcePins()["State.cs"],
            state.GetMembers("Step").Single().GetDocumentationCommentId()!, 0, RefKind.None, 0, [])
            { ReceiverDomain = PackedStateSelectionV1.NonNullSelectedPaths };
        var layout = frontend.InferPackedStateLayout(selector, new HashSet<string>(), default);
        if (layout.PackedWidth != 64 || !layout.Fields.Select(f => f.FieldName).SequenceEqual(["X", "Y"]))
            throw new InvalidOperationException("Automatic layout lost helper effects.");
        var validation = frontend.ExtractPackedClockedTransition(layout,
            new Dictionary<string, string> { ["X"] = "next_x", ["Y"] = "next_y" }, "shared-state",
            new("shared_state", "clk", HwClockEdge.Rising,
                new("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, new string('0', 32)), "en", null),
            new("11.0.101", "15", "hwp-scalar-v1", "circt-cli"), "shared-state", new string('a', 40), out var writes);
        if (!validation.Accepted || writes.Count != 2 ||
            !writes.Select(write => write.State).Order().SequenceEqual(new[] { "X", "Y" }) ||
            writes.Single(write => write.State == "X") is not { Version: 1, Reads.Count: 0 } ||
            writes.Single(write => write.State == "Y") is not { Version: 1, Reads.Count: 1 } yWrite ||
            yWrite.Reads[0] is not { State: "Y", Version: 0, Path: "State.cs", Start: >= 0, Length: > 0 } ||
            string.IsNullOrWhiteSpace(yWrite.RegisterInput))
            throw new InvalidOperationException("Shared state HWIR refused: " +
                string.Join(", ", validation.Diagnostics.Select(d => d.Message)));
    }
}
