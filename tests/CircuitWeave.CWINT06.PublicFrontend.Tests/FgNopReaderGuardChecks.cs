using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class FgNopReaderGuardChecks
{
    public static void Run()
    {
        var inputs = new PinnedRoslynCandidateInputs("Nop.cs", "Nop",
            Encoding.UTF8.GetBytes("namespace Nop; public sealed class Placeholder {}"),
            File.ReadAllBytes(typeof(object).Assembly.Location));
        var frontend = new BoundedRoslynHardwareFrontend(inputs);
        ExpectRefusal(frontend, null, "FG03-NOP-INPUT", "null request");

        NopStepReaderRequestV1 valid = CreateRequest();
        ExpectRefusal(frontend, valid with { AttemptId = Guid.Empty }, "FG03-NOP-INPUT", "empty attempt ID");
        ExpectRefusal(frontend, valid with { InputImage = ImmutableArray<byte>.Empty }, "FG03-NOP-INPUT", "short input image");
        ExpectRefusal(frontend, valid with { CanonicalBirBytes = default }, "FG03-NOP-INPUT", "missing BIR bytes");
        ExpectRefusal(frontend, valid with { SourceBytes = default }, "FG03-NOP-INPUT", "missing source bytes");
        ExpectRefusal(frontend, valid with { StepSource = null }, "FG03-NOP-INPUT", "missing Step binding");
        ExpectRefusal(frontend, valid with { ProcessOpSource = null }, "FG03-NOP-INPUT", "missing ProcessOp binding");
        ExpectRefusal(frontend, valid with { NopSource = null }, "FG03-NOP-INPUT", "missing NOP binding");
        ExpectRefusal(frontend, valid with
        {
            CanonicalBirBytes = ImmutableArray.CreateRange(new byte[16 * 1024 * 1024 + 1])
        }, "FG03-NOP-INPUT", "oversized canonical BIR");

        ExpectRefusal(frontend, valid with { ImageSha256 = new string('0', 64) }, "FG03-NOP-PIN", "image digest mismatch");
        ExpectRefusal(frontend, valid with { SourceSha256 = new string('0', 64) }, "FG03-NOP-PIN", "source digest mismatch");
        ExpectRefusal(frontend, valid with { CanonicalBirSha256 = new string('0', 64) }, "FG03-NOP-PIN", "BIR digest mismatch");

        NopStepReaderResultV1 unavailable = frontend.ReadNopStepV1(valid);
        if (unavailable.Success is not null || unavailable.Refusal is not
            { Code: "FG03-NOP-COMPILATION", Reason.Length: > 0 })
            throw new InvalidOperationException($"Fully pinned synthetic inputs did not preserve the exact compilation refusal. Actual={unavailable.Refusal?.Code} {unavailable.Refusal?.Reason}");

        NopStepReaderRequestV1 actual = CreateActualRequest(out BoundedRoslynHardwareFrontend actualFrontend);
        NopStepReaderResultV1 actualResult = actualFrontend.ReadNopStepV1(actual);
        if (actualResult.Success is not null || actualResult.Refusal is not
            { Code: "FG03-NOP-READER-UNAVAILABLE", Reason.Length: > 0 })
            throw new InvalidOperationException($"Compilable sample did not reach unavailable-reader refusal. Actual={actualResult.Refusal?.Code} {actualResult.Refusal?.Reason}");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            _ = frontend.ReadNopStepV1(valid, cancelled.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("FG-NOP reader input guards/refusal vectors PASS (semantic reader unavailable; no success issued).");
            return;
        }
        throw new InvalidOperationException("Pre-cancelled NOP reader call did not propagate cancellation.");
    }

    private static NopStepReaderRequestV1 CreateRequest()
    {
        byte[] image = new byte[65_536];
        byte[] bir = Encoding.UTF8.GetBytes("synthetic-canonical-bir-placeholder");
        byte[] source = Encoding.UTF8.GetBytes("synthetic-source-placeholder");
        var immutableImage = ImmutableArray.CreateRange(image);
        var immutableBir = ImmutableArray.CreateRange(bir);
        var immutableSource = ImmutableArray.CreateRange(source);
        StepMemorySourceFilePin FilePin(string path) => new(path, immutableSource, Sha(immutableSource.AsSpan()));
        return new NopStepReaderRequestV1(Guid.NewGuid(), 0x0100, 0x5a, immutableImage,
            Sha(immutableSource.AsSpan()), Sha(immutableBir.AsSpan()), Sha(immutableImage.AsSpan()))
        {
            CanonicalBirBytes = immutableBir,
            SourceBytes = immutableSource,
            StepSource = Binding("Step.cs", "Step"),
            ProcessOpSource = Binding("Cpu.cs", "ProcessOp"),
            NopSource = Binding("Ops.cs", "NOP"),
            StepSourceFile = FilePin("Step.cs"),
            ProcessOpSourceFile = FilePin("Cpu.cs"),
            NopSourceFile = FilePin("Ops.cs")
        };
    }

    private static HardwareBindingSource Binding(string path, string member) => new()
    {
        Repository = "synthetic-test",
        Commit = new string('a', 40),
        Path = path,
        Assembly = "emu8080.Core",
        Type = member == "NOP" ? "emu8080.Core.Ops" : "emu8080.Core.Cpu",
        Member = member,
        MemberKind = "method",
        ParameterTypes = [],
        ReturnType = "System.Int32",
        GenericArity = 0
    };

    private static NopStepReaderRequestV1 CreateActualRequest(out BoundedRoslynHardwareFrontend frontend)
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
            .Split(Path.PathSeparator).Distinct(StringComparer.OrdinalIgnoreCase).Select(path =>
            {
                byte[] bytes = File.ReadAllBytes(path);
                return ("refs/" + Path.GetFileName(path), bytes, Sha(bytes));
            }).OrderBy(row => row.Item1, StringComparer.Ordinal).ToArray();
        const string repository = "urn:circuitweave:actual8080-local-test";
        const string commit = "c9c5777534fb3bba6b8239f8d1759901ca399175";
        var inputs = new PinnedRoslynCandidateInputs("Cpu.cs", "emu8080.Core", sourceRows, references,
            configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
        HardwareBindingSource Source(string path, string type, string member, string[] parameters) =>
            inputs.DescribeSource(repository, commit, type, member, parameters, "System.Int32");
        HardwareBindingSource step = Source("Cpu.cs", "emu8080.Core.Cpu", "Step", ["emu8080.Core.Memory"]);
        HardwareBindingSource process = Source("Cpu.cs", "emu8080.Core.Cpu", "ProcessOp",
            ["emu8080.Core.Memory", "System.UInt16"]);
        HardwareBindingSource nop = Source("Ops.cs", "emu8080.Core.Ops", "NOP",
            ["emu8080.Core.Memory", "emu8080.Core.Cpu"]);
        byte[] image = new byte[65_536];
        byte[] bir = Encoding.UTF8.GetBytes("synthetic-canonical-bir-placeholder");
        byte[] sourceBytes = sourceRows.Single(row => row.name == "Cpu.cs").bytes;
        var request = new NopStepReaderRequestV1(Guid.NewGuid(), 0x0100, 0x5a,
            ImmutableArray.CreateRange(image), Sha(sourceBytes), Sha(bir), Sha(image))
        {
            CanonicalBirBytes = ImmutableArray.CreateRange(bir),
            SourceBytes = ImmutableArray.CreateRange(sourceBytes),
            StepSource = step, ProcessOpSource = process, NopSource = nop,
            StepSourceFile = new StepMemorySourceFilePin("Cpu.cs", ImmutableArray.CreateRange(sourceBytes), Sha(sourceBytes)),
            ProcessOpSourceFile = new StepMemorySourceFilePin("Cpu.cs", ImmutableArray.CreateRange(sourceBytes), Sha(sourceBytes)),
            NopSourceFile = new StepMemorySourceFilePin("Ops.cs",
                ImmutableArray.CreateRange(sourceRows.Single(row => row.name == "Ops.cs").bytes),
                sourceRows.Single(row => row.name == "Ops.cs").Item3)
        };
        frontend = new BoundedRoslynHardwareFrontend(inputs);
        return request;
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void ExpectRefusal(BoundedRoslynHardwareFrontend frontend,
        NopStepReaderRequestV1? request, string code, string name)
    {
        NopStepReaderResultV1 result = frontend.ReadNopStepV1(request);
        if (result.Success is not null || result.Refusal is not { } refusal || refusal.Code != code ||
            string.IsNullOrWhiteSpace(refusal.Reason))
            throw new InvalidOperationException($"NOP reader failed to refuse {name} with {code}.");
    }
}
