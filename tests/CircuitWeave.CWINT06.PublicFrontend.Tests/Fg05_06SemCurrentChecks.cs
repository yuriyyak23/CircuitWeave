using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Verification.Scheduling;

internal static class Fg05_06SemCurrentChecks
{
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static Task Run()
    {
        string sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../../../CircuitWeave-Studio-main/samples/Actual8080/source/emu8080.Core"));
        if (!Directory.Exists(sample))
            sample = @"C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core";
        string[] names = ["Bus.cs", "Cpu.cs", "Flags.cs", "Memory.cs", "OpcodeFetch.cs", "Ops.cs", "Registers.cs", "Utils.cs"];
        var sourceRows = names.Select(name =>
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(sample, name));
            return (name, bytes, Sha(bytes));
        }).ToArray();
        var references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path =>
            {
                byte[] bytes = File.ReadAllBytes(path);
                return ("refs/" + Path.GetFileName(path), bytes, Sha(bytes));
            }).OrderBy(row => row.Item1, StringComparer.Ordinal).ToArray();
        const string repo = "urn:circuitweave:actual8080-local-test";
        const string commit = "c9c5777534fb3bba6b8239f8d1759901ca399175";

        HardwareBindingSource Source(string path, string type, string member, string[] parameters, string result)
        {
            var input = new PinnedRoslynCandidateInputs(path, "emu8080.Core", sourceRows, references,
                configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
            return input.DescribeSource(repo, commit, type, member, parameters, result);
        }

        var step = Source("Cpu.cs", "emu8080.Core.Cpu", "Step", ["emu8080.Core.Memory"], "System.Int32");
        var process = Source("Cpu.cs", "emu8080.Core.Cpu", "ProcessOp",
            ["emu8080.Core.Memory", "System.UInt16"], "System.Int32");
        var sta = Source("Ops.cs", "emu8080.Core.Ops", "STA",
            ["emu8080.Core.Memory", "emu8080.Core.Cpu"], "System.Int32");
        var all = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", sourceRows, references,
            configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
        var frontend = new BoundedRoslynHardwareFrontend(all);

        byte[] image = new byte[65_536];
        image[0x0100] = 0x32; image[0x0101] = 0x10; image[0x0102] = 0x20;
        Require(Sha(image) == "a9c979ded871cd df30d17dc39a0408638b32ca52a0782945d46521f80fc079f3".Replace(" ", ""),
            "independent v0 image digest differs");
        Require(frontend.TryEvaluateStep(step, process, sta, 0x0100, 0x5a, image,
            false, false, false, 0, out var retirement, out var refusal), "TryEvaluateStep refused: " + refusal);
        StepRetirement current = retirement ?? throw new InvalidOperationException("successful Step returned no retirement");
        Require(current.NextPc == 0x0103 && current.Cycles == 13 &&
            current.Reads.SequenceEqual([((ushort)0x0100, (byte)0x32), ((ushort)0x0101, (byte)0x10), ((ushort)0x0102, (byte)0x20)]) &&
            current.Write == ((ushort)0x2010, (byte)0x5a) && current.NextMemory[0x2010] == 0x5a &&
            current.MemoryEffects.Effects.Select(e => e.OperationId).SequenceEqual(
                ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"]),
            "STA retirement/effect order differs from independent vector");
        Require(Sha(current.NextMemory.AsSpan()) == "abcd26ef4937ec5eb5ae0196ba42412e55e2be844a5c90e91c3b1d4d7ef28636",
            "independent v1 image digest differs");

        byte[] wrap = new byte[65_536]; wrap[0xfffe] = 0x32; wrap[0xffff] = 0x10; wrap[0] = 0x20;
        Require(frontend.TryEvaluateStep(step, process, sta, 0xfffe, 0x5a, wrap,
            false, false, false, 0, out var wrapped, out refusal), "ushort wrap Step refused: " + refusal);
        StepRetirement wrapResult = wrapped ?? throw new InvalidOperationException("wrapped Step returned no retirement");
        Require(wrapResult.NextPc == 1 && wrapResult.Reads.SequenceEqual(
            [((ushort)0xfffe, (byte)0x32), ((ushort)0xffff, (byte)0x10), ((ushort)0, (byte)0x20)]) &&
            wrapResult.Write == ((ushort)0x2010, (byte)0x5a), "ushort wrap order/result differs");

        byte[] otherOpcode = image.ToArray(); otherOpcode[0x0100] = 0x00;
        Require(!frontend.TryEvaluateStep(step, process, sta, 0x0100, 0x5a, otherOpcode,
                false, false, false, 0, out var refusedRetirement, out refusal) &&
            refusedRetirement is null && refusal is not null,
            "non-STA opcode unexpectedly produced a retirement");

        var mutableRegisters = sourceRows.Select(row => row.name == "Cpu.cs"
            ? (row.name, bytes: System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(row.bytes)
                .Replace("public Registers Registers { get; }", "public Registers Registers { get; private set; }", StringComparison.Ordinal)), row.Item3)
            : row).ToArray();
        var changedCpu = mutableRegisters.Single(row => row.name == "Cpu.cs").bytes;
        mutableRegisters = mutableRegisters.Select(row => row.name == "Cpu.cs" ?
            (row.name, row.bytes, Sha(changedCpu)) : row).ToArray();
        var mutatedInputs = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", mutableRegisters, references,
            configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
        var mutatedFrontend = new BoundedRoslynHardwareFrontend(mutatedInputs);
        var mutatedStep = mutatedInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Cpu", "Step", ["emu8080.Core.Memory"], "System.Int32");
        var mutatedProcess = mutatedInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Cpu", "ProcessOp", ["emu8080.Core.Memory", "System.UInt16"], "System.Int32");
        var mutatedSta = mutatedInputs.DescribeSource("urn:circuitweave:actual8080-local-test", commit,
            "emu8080.Core.Ops", "STA", ["emu8080.Core.Memory", "emu8080.Core.Cpu"], "System.Int32");
        Require(!mutatedFrontend.TryEvaluateStep(mutatedStep, mutatedProcess, mutatedSta, 0x0100, 0x5a, image,
                false, false, false, 0, out var identityRetirement, out var identityRefusal) &&
            identityRetirement is null && identityRefusal?.Contains("CWID024", StringComparison.Ordinal) == true,
            "mutable Registers storage did not trigger CWID024 refusal");

        var intent = new ScheduleBirIntent("M:" + step.Type + "." + step.Member + "(" +
            string.Join(',', step.ParameterTypes) + ")", new string('a', 64), new string('b', 64), new string('c', 64));
        var memory = new ScheduleMemoryPortConstraint("memory", 1, 1, 1, 0, true);
        var serial = StepStaScheduleV1.CreateSerial(intent, memory, 3, 0, "8080-step", 1000, 100,
            new("sta.form-address", 1, 100, true, "address", 1),
            new("step.next-pc", 1, 100, true, "pc", 1),
            [new("address", 1, 1), new("pc", 1, 1)]);
        Require(serial.Calendar.Where(e => e.ResourceId == "memory").Select(e => e.IssueCycle)
            .SequenceEqual([0, 3, 6, 9]) && serial.RetirementCycle == 11,
            "CreateSerial calendar or retirement differs");
        Require(serial.CheckMemoryCalendar(intent, memory, 3, 0, 2).Feasible,
            "serial schedule rejected the conditional HB transfer timing profile");
        foreach (var variant in new[] { ("dedicated", Cpu8080P0FunctionalUnitCatalog.Dedicated),
                     ("shared", Cpu8080P0FunctionalUnitCatalog.Shared) })
        {
            var targetRows = variant.Item2.Units.ToImmutableDictionary(unit => unit.ResourceId,
                _ => new Cpu8080P0ResourceTiming(1, 50, 1, 1, 1), StringComparer.Ordinal);
            var staInput = frontend.InspectStaScheduleInput(sta, image, variant.Item1, targetRows);
            Require(staInput.Resources.Accepted && staInput.Resources.TimingBindings.Any(binding =>
                    binding.Signature == "Add:ushort(ushort,ushort)" && binding.RequiredResourceId is not null),
                $"{variant.Item1} catalog did not bind the STA PC update");
        }
        Console.WriteLine("FG05/06 SEM1/SEM2 current checks PASS (local candidate behavior; no independent approval/receipt).");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
