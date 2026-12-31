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

    internal static async Task<int> RunRtlAsync(string[] args)
    {
        string[] required = ["--stage-root", "--manifest-sha256", "--pins", "--pins-sha256",
            "--rtl-capture", "--rtl-capture-sha256"];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1]))
                throw new InvalidDataException("Expected one value for each inspect-cpu-rtl option.");
        }
        if (options.Count != required.Length ||
            !ExternalSimulationDigests.IsSha256(options["--manifest-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--pins-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--rtl-capture-sha256"]))
            throw new InvalidDataException("Expected stage root, exact pins and lowercase SHA-256 digests.");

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
            byte[] captureBytes = ReadPinnedJson(options["--rtl-capture"], options["--rtl-capture-sha256"],
                CpuWindowRtlCaptureCodec.MaximumBytes, token);
            var capture = CpuWindowRtlCaptureCodec.Decode(captureBytes, token);
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            var observation = await CSharpHlsCompileService.InspectRetainedCpuWindowRtlAsync(
                new CompilerStageStore(root), options["--manifest-sha256"], expected, capture, token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            object Describe(CpuWindowRtlVariantObservation variant) => new
            {
                status = variant.Status.ToString(),
                diagnosticCode = variant.DiagnosticCode,
                reason = variant.Reason,
                retirementCount = variant.Retirements.Length,
                rawTranscriptPin = variant.Status == ExternalSimulationStatus.Matched
                    ? variant.ToolObservation?.ToolInvocationSha256 : null
            };
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = "cw.cpu-window-rtl-inspection/v1",
                scope = "CandidateOnly",
                manifestSha256 = options["--manifest-sha256"],
                attemptId = expected.AttemptId,
                bothMatched = observation.BothMatched,
                dedicated = Describe(observation.Dedicated),
                shared = Describe(observation.Shared),
                qualification = "NotRun",
                physicalPpa = "NotRun"
            }));
            return observation.BothMatched ? 0 : 2;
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

    private static byte[] ReadPinnedJson(string path, string expectedSha, int maximumBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ExternalSimulationDigests.IsSha256(expectedSha) || !Path.IsPathFullyQualified(path) ||
            !string.Equals(Path.GetFullPath(path), path,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Expected a canonical absolute file path and lowercase SHA-256 pin.");
        HardwareBuildSessionFactory.RequireCanonicalDirectory(Path.GetDirectoryName(path)!);
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Expected a regular capture file without links.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = input.Length;
        if (length is < 1 || length > maximumBytes)
            throw new InvalidDataException("RTL capture exceeds its byte budget.");
        byte[] bytes = new byte[checked((int)length)];
        input.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        if (input.ReadByte() != -1 || input.Length != length ||
            Convert.ToHexStringLower(SHA256.HashData(bytes)) != expectedSha)
            throw new InvalidDataException("RTL capture bytes differ from the independently pinned file.");
        return bytes;
    }

    private static CpuWindowCheckpointPins ReadPins(string path, string expectedSha, CancellationToken token)
    {
        byte[] bytes = ReadPinnedJson(path, expectedSha, 16 * 1024, token);
        return JsonSerializer.Deserialize<CpuWindowCheckpointPins>(bytes, PinOptions) ??
            throw new InvalidDataException("Expected CPU checkpoint pins.");
    }
}

