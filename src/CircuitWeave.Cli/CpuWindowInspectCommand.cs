using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static class CpuWindowInspectCommand
{
    private static readonly JsonSerializerOptions PinOptions = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8
    };

    internal static int Run(string[] args)
    {
        string[] required = ["--stage-root", "--manifest-sha256", "--pins", "--pins-sha256"];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1]))
                throw new InvalidDataException("Expected one value for each inspect-cpu-window option.");
        }
        if (options.Count != required.Length ||
            !ExternalSimulationDigests.IsSha256(options["--manifest-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--pins-sha256"]))
            throw new InvalidDataException("Expected stage root, pins file and two lowercase SHA-256 pins.");

        using var cancellation = new CancellationTokenSource();
        void Cancel(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            CancellationToken token = cancellation.Token;
            var expected = ReadPins(options["--pins"], options["--pins-sha256"], token);
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            var store = new CompilerStageStore(root);
            string address = options["--manifest-sha256"];
            var snapshot = CSharpHlsCompileService.OpenScheduledCpuWindowCheckpoint(store, address, expected, token);

            object Describe(CpuWindowVariantSnapshot variant, CpuWindowVariantPins pins)
            {
                var schedule = variant.Plan.CertifyDispatch(token);
                return new
                {
                    invocation = pins.Invocation,
                    hwirSha256 = pins.HwirSha256,
                    rtlSha256 = pins.RtlSha256,
                    semanticId = variant.Plan.SemanticId,
                    scheduleProblemSha256 = schedule.Certificate.ProblemDigest,
                    clockPeriodPicoseconds = schedule.Problem.ClockPeriodPicoseconds,
                    enabledEdges = schedule.EnabledEdges,
                    gaps = schedule.Gaps
                };
            }

            var report = new
            {
                schemaVersion = "cw.cpu-window-inspection/v1",
                status = "CandidateOnly",
                manifestSha256 = address,
                attemptId = expected.AttemptId,
                bindingSha256 = expected.BindingSha256,
                expectationSha256 = expected.ExpectationSha256,
                sourceSha256 = snapshot.Observations[0].SourceSha256,
                initialImageSha256 = expected.InitialImageSha256,
                finalImageSha256 = snapshot.Observations[^1].ResultImageSha256,
                dedicated = Describe(snapshot.Dedicated, expected.Dedicated),
                shared = Describe(snapshot.Shared, expected.Shared),
                retirements = snapshot.Observations.Select(frame => new
                {
                    ordinal = frame.Ordinal,
                    pc = frame.ProgramCounter,
                    nextPc = frame.NextPc,
                    architecturalCycles = frame.Cycles,
                    reads = frame.Reads,
                    write = frame.Write,
                    resultImageSha256 = frame.ResultImageSha256
                }).ToArray(),
                externalRtl = "NotRun",
                physicalPpa = "NotRun",
                qualification = "NotRun"
            };
            string json = JsonSerializer.Serialize(report);
            CpuWindowCheckpointStore.Recheck(store, address, token);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(json);
            return 0;
        }
        catch (VerificationRefusal refusal)
        {
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }
    }

    private static CpuWindowCheckpointPins ReadPins(string path, string expectedSha, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(path) ||
            !string.Equals(Path.GetFullPath(path), path,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Expected an absolute canonical CPU pins file.");
        HardwareBuildSessionFactory.RequireCanonicalDirectory(Path.GetDirectoryName(path)!);
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Expected a regular CPU pins file without links.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = input.Length;
        if (length is < 1 or > 16 * 1024)
            throw new InvalidDataException("CPU pins file exceeds its byte budget.");
        byte[] bytes = new byte[checked((int)length)];
        input.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        if (input.ReadByte() != -1 || input.Length != length ||
            Convert.ToHexStringLower(SHA256.HashData(bytes)) != expectedSha)
            throw new InvalidDataException("CPU pins bytes differ from the independently pinned file.");
        return JsonSerializer.Deserialize<CpuWindowCheckpointPins>(bytes, PinOptions) ??
            throw new InvalidDataException("Expected CPU checkpoint pins.");
    }
}

