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
        BehavioralFunctionBoundary WithOperation(int index, BehavioralMemoryOperation operation)
        {
            var operations = good.MemoryOperations.ToArray();
            operations[index] = operation;
            return good with { MemoryOperations = operations };
        }
        BehavioralFunctionBoundary WithInstruction(string result,
            Func<BehavioralInstruction, BehavioralInstruction> mutate)
        {
            var blocks = good.Body.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction => instruction.Result == result
                    ? mutate(instruction) : instruction).ToArray()
            }).ToArray();
            return good with { Body = good.Body with { Blocks = blocks } };
        }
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
        BehavioralMemoryReadOperation low = (BehavioralMemoryReadOperation)good.MemoryOperations[1];
        BehavioralMemoryReadOperation high = (BehavioralMemoryReadOperation)good.MemoryOperations[2];
        BehavioralMemoryWriteOperation store = (BehavioralMemoryWriteOperation)good.MemoryOperations[3];
        AssertRefused(WithOperation(1, low with { GuardValueId = "forced.guard" }),
            0x100, image, true, true, true, "low-read guard");
        AssertRefused(WithOperation(1, low with { GuardValueId = "forced.guard", HoldValueId = "held.low" }),
            0x100, image, true, true, true, "low-read guard and hold");
        AssertRefused(WithOperation(2, high with { GuardValueId = "forced.guard" }),
            0x100, image, true, true, true, "high-read guard");
        AssertRefused(WithOperation(2, high with { GuardValueId = "forced.guard", HoldValueId = "held.high" }),
            0x100, image, true, true, true, "high-read guard and hold");
        AssertRefused(WithOperation(3, store with { GuardValueId = "forced.guard" }),
            0x100, image, true, true, true, "store guard");

        string regionId = good.MemoryTargets.Single().Id;
        AssertRefused(good with { MemoryVersionIdentities = good.MemoryVersionIdentities
                .Where(row => row.Version != 0).ToArray() },
            0x100, image, true, true, true, "missing mem_v0 identity");
        AssertRefused(good with { MemoryVersionIdentities = good.MemoryVersionIdentities
                .Where(row => row.Version != 1).ToArray() },
            0x100, image, true, true, true, "missing mem_v1 identity");
        AssertRefused(good with { MemoryVersionIdentities = good.MemoryVersionIdentities.Select(row =>
                row.Version == 0 ? row with { SourceVersionId = "wrong.mem_v0" } : row).ToArray() },
            0x100, image, true, true, true, "wrong mem_v0 identity");
        AssertRefused(good with { MemoryVersionIdentities = good.MemoryVersionIdentities.Append(
                new BehavioralMemoryVersionIdentity(regionId, 0, "duplicate.mem_v0")).ToArray() },
            0x100, image, true, true, true, "duplicate mem_v0 identity");

        AssertRefused(WithOperation(1, low with { Order = ((BehavioralMemoryOperation)good.MemoryOperations[0]).Order }),
            0x100, image, true, true, true, "duplicate fetch/low effect order");
        AssertRefused(WithOperation(1, low with { Order = high.Order + 1 }),
            0x100, image, true, true, true, "low/high effect order inversion");
        AssertRefused(WithOperation(0, ((BehavioralMemoryReadOperation)good.MemoryOperations[0]) with
                { IndexValueId = "wrong.pc" }),
            0x100, image, true, true, false, "fetch PC index mutation");
        AssertRefused(WithInstruction("step.accept", instruction => instruction with
                { Opcode = BehavioralOpcode.NotEqual }),
            0x100, image, true, true, false, "opcode comparison mutation");
        AssertRefused(WithInstruction("step.accept", instruction => instruction with
                { Operands = [instruction.Operands[1], instruction.Operands[0]] }),
            0x100, image, true, true, false, "opcode comparison operand order");
        Console.WriteLine("FG02 boundary consumer mutation checks PASS.");
    }

    private static void AssertRefused(BehavioralFunctionBoundary boundary, ushort pc, byte[] image,
        bool executor, bool projector, bool mapping, string name)
    {
        if (executor)
        {
            try { BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, pc, 0x5a); }
            catch (Exception ex) when (IsBoundedRefusal(ex)) { goto Projector; }
            throw new InvalidOperationException(name + " accepted by ProcessOp executor.");
        }
    Projector:
        if (projector)
        {
            var projection = typeof(BoundedRoslynHardwareFrontend).GetMethod("ProjectStepMemoryBir",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            try { projection.Invoke(null, [boundary, "test-region", pc, (ReadOnlyMemory<byte>)image]); }
            catch (TargetInvocationException ex) when (ex.InnerException is not null && IsBoundedRefusal(ex.InnerException)) { goto Mapping; }
            throw new InvalidOperationException(name + " accepted by Step projector.");
        }
    Mapping:
        if (mapping)
        {
            var map = typeof(BoundedRoslynHardwareFrontend).GetMethod("MapSharedAddress",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            try { map.Invoke(null, [boundary, default(System.Threading.CancellationToken)]); }
            catch (TargetInvocationException ex) when (ex.InnerException is not null && IsBoundedRefusal(ex.InnerException)) { return; }
            throw new InvalidOperationException(name + " accepted by shared address mapping.");
        }
    }

    private static bool IsBoundedRefusal(Exception exception) => exception is InvalidDataException or
        ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException;
}

