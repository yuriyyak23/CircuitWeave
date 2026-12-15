using System.Reflection;
using System.Runtime.Loader;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralShiftStateTransitionChecks
{
    private const string Source = """
        public static class Fixture
        {
            public static ushort ShiftState(ushort current, int count) =>
                unchecked((ushort)(current << count));
        }
        """;

    private delegate ushort ShiftState(ushort current, int count);

    public static void Run()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Source);
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        MetadataReference[] references = trustedAssemblies.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("R79ShiftStateTransitionFixture", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Require(!compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Non-8080 shift state fixture did not compile.");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("ShiftState")
            .OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult built = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, method);
        Require(built.Accepted && built.Function is not null,
            "Shared bounded scalar CFG builder refused shift state fixture: " + built.RefusalReason);

        BehavioralFunctionBoundary pure = BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(built.Function!);
        pure = pure with { Body = pure.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure } };
        var target = new BehavioralStateTarget("state.shift", pure.Results[0].Type, 17);
        BehavioralFunctionBoundary bound = BehavioralStateEquation.Bind(pure,
                ["state.shift", "input.count"], [target], "state.shift") ??
            throw new InvalidDataException("Typed state binder refused source-derived shift equation.");
        BehavioralStateTransitionProjectionResult projected = BehavioralStateTransitionEventProjector.Project(bound);
        Require(projected.Accepted, "Common typed transition projector refused shift equation: " + projected.Refusal);
        BehavioralStateTransitionBlockEvents events = projected.Blocks.Single();
        BehavioralStateReadEvent read = events.Events.OfType<BehavioralStateReadEvent>().Single();
        BehavioralComputeEvent shift = events.Events.OfType<BehavioralComputeEvent>()
            .Single(item => item.Opcode == BehavioralOpcode.ShiftLeft);
        BehavioralStateWriteEvent write = events.Events.OfType<BehavioralStateWriteEvent>().Single();
        Require(read.State == "state.shift" && read.Version == 17 &&
                events.Events.OfType<BehavioralComputeEvent>().Any(item => item.Operands.Contains(read.Value)) &&
                shift.Type.IsSigned && shift.Type.Width == 32 && write.InputVersion == 17 &&
                write.OutputVersion == 18 && events.Events.IndexOf(read) < events.Events.IndexOf(shift) &&
                events.Events.IndexOf(shift) < events.Events.IndexOf(write),
            "Projected shift transition did not preserve typed read→compute→write order and version.");

        BehavioralFunctionBodyBlock block = bound.Body.Blocks.Single();
        BehavioralInstruction shiftInstruction = block.Instructions.Single(instruction =>
            instruction.Opcode == BehavioralOpcode.ShiftLeft);
        BehavioralFunctionBoundary wrongCountType = bound with
        {
            Body = bound.Body with
            {
                Blocks = [block with
                {
                    Instructions = [.. block.Instructions.Select(instruction => instruction.Result == shiftInstruction.Operands[1]
                        ? instruction with { Type = new BehavioralScalarType("global::System.UInt16", 16, false, false) }
                        : instruction)]
                }]
            }
        };
        BehavioralFunctionBoundary staleReadVersion = bound with
        {
            StateCommits = [bound.StateCommits.Single() with
            {
                Reads = [.. bound.StateCommits.Single().Reads.Select(item => item with { Version = 16 })]
            }]
        };
        Require(!BehavioralStateTransitionEventProjector.Project(wrongCountType).Accepted &&
                !BehavioralStateTransitionEventProjector.Project(staleReadVersion).Accepted,
            "Typed state transition accepted wrong shift count type or stale state version.");

        using var pe = new MemoryStream();
        EmitResult emit = compilation.Emit(pe);
        Require(emit.Success, "Compiled shift state oracle failed: " + string.Join(" | ",
            emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        var loadContext = new AssemblyLoadContext("r79-shift-state-fixture", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            ShiftState oracle = assembly.GetType("Fixture")!.GetMethod("ShiftState")!.CreateDelegate<ShiftState>();
            foreach (ushort current in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
                foreach (int count in new[] { -65, -33, -32, -1, 0, 1, 15, 16, 31, 32, 33, 63, 64, 65 })
                {
                    ushort observed = oracle(current, count);
                    ushort expected = unchecked((ushort)((int)current << (count & 31)));
                    ushort birValue = EvaluateBIR(built.Function!, current, count);
                    Require(observed == expected && birValue == expected,
                        $"Compiled/BIR state shift mismatch: value={current}, count={count}, compiled={observed}, BIR={birValue}.");
                    comparisons++;
                }
        }
        finally
        {
            loadContext.Unload();
        }

        Require(comparisons == 917504, $"Expected 917,504 compiled shift vectors, received {comparisons}.");
        Console.WriteLine($"Shared typed state shift transition PASS; stateVersion=17→18; comparisons={comparisons}; refusalCases=2; disposition=DiagnosticOnly");
    }

    private static ushort EvaluateBIR(BehavioralScalarControlFlowFunction function, ushort current, int count)
    {
        Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
        Dictionary<string, BehavioralScalarType> types = new(StringComparer.Ordinal);
        BehavioralBasicBlock entry = function.Blocks.Single(block => block.Id == function.EntryBlock);
        foreach (BehavioralInstruction instruction in entry.Instructions)
        {
            BigInteger result = instruction.Opcode switch
            {
                BehavioralOpcode.Argument when instruction.ArgumentOrdinal == 0 => current,
                BehavioralOpcode.Argument when instruction.ArgumentOrdinal == 1 => count,
                BehavioralOpcode.Convert when instruction.Operands.Count == 1 =>
                    ConvertValue(values[instruction.Operands[0]], types[instruction.Operands[0]],
                        instruction.Type, instruction.ConversionKind),
                BehavioralOpcode.ShiftLeft when instruction.Operands.Count == 2 =>
                    Normalize(values[instruction.Operands[0]] << (int)(values[instruction.Operands[1]] & 31), instruction.Type),
                _ => throw new InvalidDataException($"Unsupported BIR instruction in pinned shift fixture: {instruction.Opcode}.")
            };
            values.Add(instruction.Result, result);
            types.Add(instruction.Result, instruction.Type);
        }

        string returnValue = entry.Terminator.ReturnValue ??
            throw new InvalidDataException("Pinned shift BIR has no direct return value.");
        return checked((ushort)Normalize(values[returnValue], function.ReturnType));
    }

    private static BigInteger ConvertValue(BigInteger value, BehavioralScalarType source,
        BehavioralScalarType destination, BehavioralConversionKind? kind) => kind switch
    {
        BehavioralConversionKind.SignExtend when source.IsSigned && !source.IsBoolean =>
            Normalize(Normalize(value, source), destination),
        BehavioralConversionKind.ZeroExtend when !source.IsSigned && !source.IsBoolean =>
            Normalize(UnsignedBits(value, source.Width), destination),
        BehavioralConversionKind.Truncate when destination.Width <= source.Width => Normalize(value, destination),
        BehavioralConversionKind.Reinterpret when source.Width == destination.Width => Normalize(value, destination),
        _ => throw new InvalidDataException("Pinned shift BIR has an unsupported conversion kind or shape.")
    };

    private static BigInteger UnsignedBits(BigInteger value, int width)
    {
        BigInteger modulus = BigInteger.One << width;
        return ((value % modulus) + modulus) % modulus;
    }

    private static BigInteger Normalize(BigInteger value, BehavioralScalarType type)
    {
        BigInteger modulus = BigInteger.One << type.Width;
        BigInteger normalized = ((value % modulus) + modulus) % modulus;
        if (type.IsSigned && normalized >= (modulus >> 1)) normalized -= modulus;
        return normalized;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
