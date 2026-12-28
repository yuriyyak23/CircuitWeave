using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class FgNopCallEdgeChecks
{
    private sealed record Fixture(CSharpCompilation Compilation, IMethodSymbol ProcessOp,
        IMethodSymbol Nop, Dictionary<string, string> Pins);

    public static void Run()
    {
        Fixture fixture = CreateFixture();
        var candidate = ProcessOpSourceBinding.BindNopCandidate(fixture.Compilation, fixture.ProcessOp,
            fixture.Nop, Uppercase(fixture.Pins), CancellationToken.None);
        if (!SymbolEqualityComparer.Default.Equals(candidate.ProcessOp, fixture.ProcessOp) ||
            !SymbolEqualityComparer.Default.Equals(candidate.Target, fixture.Nop) ||
            !SymbolEqualityComparer.Default.Equals(candidate.Invocation.TargetMethod, fixture.Nop) ||
            candidate.Path != "Cpu.cs" || candidate.SourceSha256 != fixture.Pins["Cpu.cs"])
            throw new InvalidOperationException("Pinned NOP call-edge candidate differs from the exact ProcessOp source binding.");

        var missingNopPin = new Dictionary<string, string>(fixture.Pins, StringComparer.Ordinal);
        missingNopPin.Remove("Ops.cs");
        Refuses(fixture, missingNopPin, "NOP target source pin is missing, invalid or ambiguous", "missing NOP pin");

        var invalidNopPin = new Dictionary<string, string>(fixture.Pins, StringComparer.Ordinal)
        { ["Ops.cs"] = "bad" };
        Refuses(fixture, invalidNopPin, "NOP target source pin is missing, invalid or ambiguous", "invalid NOP pin");

        var missingProcessPin = new Dictionary<string, string>(fixture.Pins, StringComparer.Ordinal);
        missingProcessPin.Remove("Cpu.cs");
        Refuses(fixture, missingProcessPin, "NOP source pin is missing, invalid or ambiguous", "missing ProcessOp pin");

        var invalidProcessPin = new Dictionary<string, string>(fixture.Pins, StringComparer.Ordinal)
        { ["Cpu.cs"] = "bad" };
        Refuses(fixture, invalidProcessPin, "NOP source pin is missing, invalid or ambiguous", "invalid ProcessOp pin");

        var duplicateNopPath = fixture.Compilation.AddSyntaxTrees(
            CSharpSyntaxTree.ParseText("namespace emu8080.Core;", path: "Ops.cs"));
        Refuses(duplicateNopPath, GetMethod(duplicateNopPath, "Cpu", "ProcessOp"),
            GetMethod(duplicateNopPath, "Ops", "NOP"),
            fixture.Pins, "NOP target source pin is missing, invalid or ambiguous", "duplicate NOP path");

        var duplicateProcessPath = fixture.Compilation.AddSyntaxTrees(
            CSharpSyntaxTree.ParseText("namespace emu8080.Core;", path: "Cpu.cs"));
        Refuses(duplicateProcessPath, GetMethod(duplicateProcessPath, "Cpu", "ProcessOp"),
            GetMethod(duplicateProcessPath, "Ops", "NOP"),
            fixture.Pins, "NOP source pin is missing, invalid or ambiguous", "duplicate ProcessOp path");

        Fixture guarded = CreateFixture(cpuSource: """
            namespace emu8080.Core;
            public sealed class Cpu
            {
                public ushort ProgramCounter { get; set; }
                private int ProcessOp(Memory memory, ushort location) => memory[location] switch
                {
                    0x32 => Ops.STA(memory, this),
                    0x00 when location >= 0 => Ops.NOP(memory, this),
                    _ => 0
                };
            }
            """);
        Refuses(guarded, guarded.Pins, "FG-02 NOP call edge is ambiguous or unsupported", "guarded NOP arm");

        Fixture wrongTarget = CreateFixture(cpuSource: """
            namespace emu8080.Core;
            public sealed class Cpu
            {
                public ushort ProgramCounter { get; set; }
                private int ProcessOp(Memory memory, ushort location) => memory[location] switch
                {
                    0x32 => Ops.STA(memory, this),
                    0x00 => Ops.STA(memory, this),
                    _ => 0
                };
            }
            """);
        Refuses(wrongTarget, wrongTarget.Pins, "FG-02 NOP call edge is ambiguous or unsupported", "NOP arm bound to STA");

        Console.WriteLine("FG-NOP ProcessOp call-edge candidate source-pin vectors PASS (binding only; no reader admission).");
    }

    private static Fixture CreateFixture(string? cpuSource = null)
    {
        const string memorySource = "namespace emu8080.Core; public sealed class Memory { public byte this[int address] => 0; }";
        const string opsSource = "namespace emu8080.Core; public static class Ops { public static int STA(Memory memory, Cpu cpu) => 0; public static int NOP(Memory memory, Cpu cpu) { cpu.ProgramCounter++; return 4; } }";
        cpuSource ??= """
            namespace emu8080.Core;
            public sealed class Cpu
            {
                public ushort ProgramCounter { get; set; }
                private int ProcessOp(Memory memory, ushort location) => memory[location] switch
                {
                    0x32 => Ops.STA(memory, this),
                    0x00 => Ops.NOP(memory, this),
                    _ => 0
                };
            }
            """;
        SyntaxTree[] trees =
        [
            CSharpSyntaxTree.ParseText(memorySource, path: "Memory.cs"),
            CSharpSyntaxTree.ParseText(cpuSource, path: "Cpu.cs"),
            CSharpSyntaxTree.ParseText(opsSource, path: "Ops.cs")
        ];
        var references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        CSharpCompilation compilation = CSharpCompilation.Create("emu8080.Core", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Diagnostic? error = compilation.GetDiagnostics().FirstOrDefault(diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Error);
        if (error is not null)
            throw new InvalidOperationException("NOP call-edge fixture did not compile: " + error);
        IMethodSymbol processOp = GetMethod(compilation, "Cpu", "ProcessOp");
        IMethodSymbol nop = GetMethod(compilation, "Ops", "NOP");
        Dictionary<string, string> pins = trees.ToDictionary(tree => tree.FilePath,
            tree => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(tree.ToString()))),
            StringComparer.Ordinal);
        return new(compilation, processOp, nop, pins);
    }

    private static IMethodSymbol GetMethod(CSharpCompilation compilation, string typeName, string methodName) =>
        compilation.GetTypeByMetadataName("emu8080.Core." + typeName)!.GetMembers(methodName)
            .OfType<IMethodSymbol>().Single();

    private static Dictionary<string, string> Uppercase(Dictionary<string, string> pins) =>
        pins.ToDictionary(pair => pair.Key, pair => pair.Value.ToUpperInvariant(), StringComparer.Ordinal);

    private static void Refuses(Fixture fixture, IReadOnlyDictionary<string, string> pins,
        string reason, string name) => Refuses(fixture.Compilation, fixture.ProcessOp,
            fixture.Nop, pins, reason, name);

    private static void Refuses(CSharpCompilation compilation, IMethodSymbol processOp, IMethodSymbol nop,
        IReadOnlyDictionary<string, string> pins, string reason, string name)
    {
        try
        {
            _ = ProcessOpSourceBinding.BindNopCandidate(compilation, processOp, nop, pins, CancellationToken.None);
        }
        catch (InvalidDataException exception) when (exception.Message.Contains(reason, StringComparison.Ordinal))
        { return; }
        throw new InvalidOperationException("FG-NOP call-edge binder accepted " + name + ".");
    }
}
