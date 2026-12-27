using System.Collections.Immutable;
using System.Reflection;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class Fg02BoundaryMutationChecks
{
    public static void Run()
    {
        string[] names = ["Bus.cs", "Cpu.cs", "Flags.cs", "Memory.cs", "OpcodeFetch.cs", "Ops.cs", "Registers.cs", "Utils.cs"];
        string sample = @"C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core";
        var trees = names.Select(name => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(sample, name)), path: name)).ToArray();
        var refs = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!.Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("emu8080.Core", trees, refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var cpu = compilation.GetTypeByMetadataName("emu8080.Core.Cpu")!;
        var process = cpu.GetMembers("ProcessOp").OfType<IMethodSymbol>().Single();
        var ops = compilation.GetTypeByMetadataName("emu8080.Core.Ops")!;
        var sta = ops.GetMembers("STA").OfType<IMethodSymbol>().Single();
        var pins = trees.ToDictionary(t => t.FilePath, t => Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t.ToString()))), StringComparer.Ordinal);
        var image = new byte[65_536]; image[0x100] = 0x32; image[0x101] = 0x10; image[0x102] = 0x20;
        var good = BoundedRoslynHardwareFrontend.BuildPinnedProcessOp(compilation, process, sta, pins, image, default);
        AssertRefused(good with { MemoryOperations = good.MemoryOperations.Select(effect =>
            effect is BehavioralMemoryReadOperation read && read.ResultValueId == "step.opcode"
                ? read with { GuardValueId = "forced.guard" } : effect).ToArray() },
            0x100, image, executor: true, projector: true, mapping: true, "conditional fetch");
        AssertRefused(good with { MemoryOperations = good.MemoryOperations.Select(effect =>
            effect is BehavioralMemoryReadOperation read && read.ResultValueId == "step.opcode"
                ? read with { HoldValueId = "held.opcode" } : effect).ToArray() },
            0x100, image, true, true, true, "held fetch");
        AssertRefused(good with { MemoryVersionIdentities = good.MemoryVersionIdentities.Append(
            new BehavioralMemoryVersionIdentity(good.MemoryTargets.Single().Id, 2, "mem_v2")).ToArray() },
            0x100, image, true, true, true, "additional memory version");
        AssertRefused(good with { MemoryVersionIdentities = good.MemoryVersionIdentities.Select(row =>
            row.Version == 1 ? row with { SourceVersionId = "wrong" } : row).ToArray() },
            0x100, image, true, true, true, "wrong mem_v1");
        AssertRefused(good with { Body = good.Body with { Blocks = good.Body.Blocks.Select(block =>
                block with { Instructions = block.Instructions.Select(i => i.Result == "step.sta"
                ? i with { ConstantBits = 1 } : i).ToArray() }).ToArray() } },
            0x100, image, true, true, false, "guard mutation");
        Console.WriteLine("FG02 boundary consumer mutation checks PASS.");
    }

    private static void AssertRefused(BehavioralFunctionBoundary boundary, ushort pc, byte[] image,
        bool executor, bool projector, bool mapping, string name)
    {
        if (executor)
        {
            try { BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, pc, 0x5a); }
            catch (InvalidDataException) { goto Projector; }
            throw new InvalidOperationException(name + " accepted by ProcessOp executor.");
        }
    Projector:
        if (projector)
        {
            var projection = typeof(BoundedRoslynHardwareFrontend).GetMethod("ProjectStepMemoryBir",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            try { projection.Invoke(null, [boundary, "test-region", pc, (ReadOnlyMemory<byte>)image]); }
            catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { goto Mapping; }
            throw new InvalidOperationException(name + " accepted by Step projector.");
        }
    Mapping:
        if (mapping)
        {
            var map = typeof(BoundedRoslynHardwareFrontend).GetMethod("MapSharedAddress",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            try { map.Invoke(null, [boundary, default(System.Threading.CancellationToken)]); }
            catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { return; }
            throw new InvalidOperationException(name + " accepted by shared address mapping.");
        }
    }
}

