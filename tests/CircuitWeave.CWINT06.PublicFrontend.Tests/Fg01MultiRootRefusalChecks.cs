using System.Security.Cryptography;
using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class Fg01MultiRootRefusalChecks
{
    public static void Run()
    {
        const string path = "Pair.cs";
        const string source = """
            class Memory { public byte[] _bytes = new byte[65536]; public byte Read(ushort address) => _bytes[address]; public void Write(ushort address, byte value) => _bytes[address] = value; }
            class Registers { public ushort PC; public byte A; }
            class Cpu { public Registers Registers = new(); public int Step(Memory memory) { byte opcode = memory.Read(Registers.PC++); if (opcode != 0x32) return 0; byte low = memory.Read(Registers.PC++); byte high = memory.Read(Registers.PC++); memory.Write((ushort)(low | (high << 8)), Registers.A); return 13; } }
            static class Roots { public static int Pair(Cpu first, Cpu second, Memory shared) { first.Step(shared); return second.Step(shared); } }
            """;
        byte[] sourceBytes = System.Text.Encoding.UTF8.GetBytes(source);
        string sourceSha = Convert.ToHexStringLower(SHA256.HashData(sourceBytes));
        byte[] coreLibrary = File.ReadAllBytes(typeof(object).Assembly.Location);
        var inputs = new PinnedRoslynCandidateInputs(path, "MultiRoot", sourceBytes, coreLibrary);
        var frontend = new BoundedRoslynHardwareFrontend(inputs);
        var compilation = inputs.Compile();
        IMethodSymbol pair = compilation.GetTypeByMetadataName("Roots")!.GetMembers("Pair")
            .OfType<IMethodSymbol>().Single();
        var selected = new PackedStateSelectionV1("MultiRoot", path, sourceSha,
            pair.GetDocumentationCommentId()!, 0, RefKind.None, 24,
            [new("Registers.PC", 0, 16), new("Registers.A", 16, 8)])
        { ReceiverDomain = PackedStateSelectionV1.NonNullSelectedPaths };
        PackedStateProjectionResultV1 result = frontend.AnalyzePackedState(selected);
        Require(!result.Accepted && result.StateSsa is null && result.Accesses.Count == 0 &&
            result.Refusal?.Contains("additional object input", StringComparison.OrdinalIgnoreCase) == true,
            "public multi-root analysis did not return the bounded additional-object refusal: " + result.Refusal);
        Require(inputs.MatchesSourcePin("MultiRoot", path, sourceSha), "Pair source pin was not retained");
        Console.WriteLine("FG01 public multi-root Pair refusal PASS (candidate-only; no BIR/HWIR/retirement).");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
