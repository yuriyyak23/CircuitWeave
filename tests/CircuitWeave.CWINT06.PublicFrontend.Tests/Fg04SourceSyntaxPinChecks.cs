using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn;

internal static class Fg04SourceSyntaxPinChecks
{
    private sealed record Source(string Path, string Text, StepMemorySourceFilePin Pin);

    internal static void Run()
    {
        Source cpu = MakeSource("src/Cpu.cs", "class Cpu { void Run() { var value = memory[0x100]; } }", bom: true);
        Source registers = MakeSource("src/Registers.cs", "class Registers { void Run() { var value = memory[0x101]; } }");
        Source memory = MakeSource("src/Memory.cs", "class Memory { void Run() { var value = memory[0x102]; } }");
        Source ops = MakeSource("src/Ops.cs", "class Ops { void Run() { memory[0x2010] = 0x5A; } }");
        StepMemoryBirEffect[] effects =
        [
            Effect(cpu, "memory[0x100]", 0, "read0"),
            Effect(registers, "memory[0x101]", 1, "read1"),
            Effect(memory, "memory[0x102]", 2, "read2"),
            Effect(ops, "memory[0x2010] = 0x5A", 3, "write")
        ];
        StepMemorySourceFilePin[] pins = [cpu.Pin, registers.Pin, memory.Pin, ops.Pin];
        Check(StepMemorySourceSyntaxPins.Matches(pins, [.. effects], CancellationToken.None),
            "four ordered read/write source spans match per-path raw-byte pins with initial BOM handling");

        Check(!StepMemorySourceSyntaxPins.Matches([cpu.Pin, cpu.Pin], [.. effects], CancellationToken.None),
            "duplicate pinned source path refuses");
        Check(!StepMemorySourceSyntaxPins.Matches(pins,
            [effects[0] with { SourcePath = "src/Missing.cs" }, .. effects[1..]], CancellationToken.None),
            "missing effect source path refuses");
        Check(!StepMemorySourceSyntaxPins.Matches(pins,
            [effects[0] with { SourceSha256 = new string('0', 64) }, .. effects[1..]], CancellationToken.None),
            "effect/source digest mismatch refuses");
        StepMemorySourceFilePin changedBytesPin = cpu.Pin with
        {
            Bytes = cpu.Pin.Bytes.SetItem(cpu.Pin.Bytes.Length - 1, (byte)'x')
        };
        Check(!StepMemorySourceSyntaxPins.Matches([changedBytesPin], [], CancellationToken.None),
            "changed bytes with a stale raw SHA refuse");
        StepMemorySourceFilePin uppercaseShaPin = cpu.Pin with { Sha256 = cpu.Pin.Sha256.ToUpperInvariant() };
        Check(!StepMemorySourceSyntaxPins.Matches([uppercaseShaPin], [], CancellationToken.None),
            "noncanonical uppercase SHA refuses");
        Check(!StepMemorySourceSyntaxPins.Matches(pins,
            [effects[0] with { SourceStart = effects[0].SourceStart + 1 }, .. effects[1..]], CancellationToken.None),
            "span not bound to an exact syntax node refuses");
        Check(!StepMemorySourceSyntaxPins.Matches(pins,
            [Effect(ops, "memory[0x2010]", 0, "read-from-write-lhs"), effects[1], effects[2], effects[3]],
            CancellationToken.None), "read mapped to a write LHS refuses");
        Check(!StepMemorySourceSyntaxPins.Matches(pins,
            [effects[0], effects[1], effects[2], effects[3] with
            {
                SourcePath = cpu.Path,
                SourceStart = cpu.Text.IndexOf("memory[0x100]", StringComparison.Ordinal),
                SourceLength = "memory[0x100]".Length,
                SourceSha256 = cpu.Pin.Sha256
            }], CancellationToken.None), "write effect mapped to a read node refuses");

        byte[] invalidUtf8 = [0xFF, 0xFE];
        var invalidPin = new StepMemorySourceFilePin("src/Invalid.cs", ImmutableArray.CreateRange(invalidUtf8), Sha(invalidUtf8));
        Check(!StepMemorySourceSyntaxPins.Matches([invalidPin], [], CancellationToken.None),
            "strict UTF-8 decoder refuses malformed bytes");
        byte[] oversized = Encoding.UTF8.GetBytes("//" + new string('x', 65_535));
        var oversizedPin = new StepMemorySourceFilePin("src/Large.cs", ImmutableArray.CreateRange(oversized), Sha(oversized));
        Check(!StepMemorySourceSyntaxPins.Matches([oversizedPin], [], CancellationToken.None),
            "source pin above 65536 bytes refuses");
        var traversalPin = new StepMemorySourceFilePin("src/../Cpu.cs", cpu.Pin.Bytes, cpu.Pin.Sha256);
        Check(!StepMemorySourceSyntaxPins.Matches([traversalPin], [], CancellationToken.None),
            "path traversal pin refuses");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            _ = StepMemorySourceSyntaxPins.Matches(pins, [.. effects], cancelled.Token);
            throw new InvalidOperationException("pre-cancelled source syntax check should throw");
        }
        catch (OperationCanceledException) { }

        Console.WriteLine("FG-04 per-path source syntax pin checks PASS (syntax evidence only)");
    }

    private static Source MakeSource(string path, string text, bool bom = false)
    {
        byte[] content = Encoding.UTF8.GetBytes(text);
        byte[] bytes = bom ? [.. Encoding.UTF8.GetPreamble(), .. content] : content;
        var pin = new StepMemorySourceFilePin(path, ImmutableArray.CreateRange(bytes), Sha(bytes));
        return new(path, text, pin);
    }

    private static StepMemoryBirEffect Effect(Source source, string nodeText, int ordinal, string id)
    {
        int start = source.Text.IndexOf(nodeText, StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException($"Missing fixture text {nodeText}");
        return new(id, id, "entry", ordinal, "index" + ordinal, "data" + ordinal,
            "mem_v0", ordinal == 3 ? "mem_v1" : null, source.Path, start, nodeText.Length, source.Pin.Sha256);
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
