using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static class CpuWindowRetainCommand
{
    internal const int MaximumCpuInputBytes = 48 * 1024 * 1024;
    private static readonly JsonSerializerOptions CpuInputJson = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 24
    };

    internal static CpuWindowCapturedInput DecodeCpuInput(byte[] bytes) =>
        JsonSerializer.Deserialize<CpuWindowCapturedInput>(bytes, CpuInputJson) ??
            throw new InvalidDataException("Expected exact CPU window capture input.");

    internal static async Task<int> RunAsync(string[] args, bool preview = false)
    {
        bool liveStep = args[1] == "preview-cpu-step";
        string[] required = preview
            ? ["--request", "--request-sha256", "--cpu-input", "--cpu-input-sha256"]
            : ["--stage-root", "--request", "--request-sha256", "--cpu-input", "--cpu-input-sha256"];
        string[] evidenceKeys = ["--runtime-state", "--runtime-state-sha256", "--step-trace", "--step-trace-sha256"];
        bool withEvidence = args.Where((_, i) => i >= 2 && i % 2 == 0)
            .Any(name => evidenceKeys.Contains(name, StringComparer.Ordinal));
        if (withEvidence) required = [.. required, .. evidenceKeys];
        bool withBusPlan = preview && liveStep && args.Where((_, i) => i >= 2 && i % 2 == 0)
            .Contains("--step-bus-plan", StringComparer.Ordinal);
        if (withBusPlan) required = [.. required, "--step-bus-plan"];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1]))
                throw new InvalidDataException(preview
                    ? "Expected one value for each preview-cpu-window option."
                    : "Expected one value for each retain-cpu-window option.");
        }
        if (options.Count != required.Length ||
            !ExternalSimulationDigests.IsSha256(options["--request-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--cpu-input-sha256"]))
            throw new InvalidDataException(preview
                ? "Expected request, CPU input and lowercase SHA-256 pins."
                : "Expected stage root, request, CPU input and lowercase SHA-256 pins.");
        string? busPlan = options.GetValueOrDefault("--step-bus-plan");
        if (busPlan is not (null or "sta-nop" or "missing-fetch-response" or "unsupported-opcode" or "unsolicited-response"))
            throw new InvalidDataException("Unsupported live Step bus plan.");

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
            string? root = preview ? null :
                HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            byte[] ReadPinned(string path, int maximum, string expectedSha)
            {
                token.ThrowIfCancellationRequested();
                if (!Path.IsPathFullyQualified(path) ||
                    !string.Equals(Path.GetFullPath(path), path,
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException("Expected an absolute canonical input path.");
                HardwareBuildSessionFactory.RequireCanonicalDirectory(Path.GetDirectoryName(path)!);
                if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("Expected a regular input file without links.");
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                long length = input.Length;
                if (length is < 1 || length > maximum)
                    throw new InvalidDataException("Pinned input exceeds its byte budget.");
                byte[] bytes = new byte[checked((int)length)];
                input.ReadExactly(bytes);
                token.ThrowIfCancellationRequested();
                if (input.ReadByte() != -1 || input.Length != length ||
                    Convert.ToHexStringLower(SHA256.HashData(bytes)) != expectedSha)
                    throw new InvalidDataException("Pinned input bytes differ from the supplied SHA-256.");
                return bytes;
            }

            byte[] requestBytes = ReadPinned(options["--request"],
                CSharpHlsRequestReaderV2.MaxRequestBytes, options["--request-sha256"]);
            byte[] inputBytes = ReadPinned(options["--cpu-input"], MaximumCpuInputBytes,
                options["--cpu-input-sha256"]);
            token.ThrowIfCancellationRequested();
            CpuWindowCapturedInput input = DecodeCpuInput(inputBytes);
            // Validate the independent trace before deriving artifacts, creating a
            // stage store or publishing preview bytes. Keep the v1 output intact.
            object? evidence = withEvidence ? CpuWindowInspectCommand.CheckCaptureEvidence(input, options, token) : null;
            void Publish(object candidate)
            {
                string json = evidence is null ? JsonSerializer.Serialize(candidate) : JsonSerializer.Serialize(new
                {
                    schemaVersion = preview ? "cw.cpu-window-preview/v2" : "cw.cpu-window-retention/v2",
                    status = preview ? "PreviewOnly" : "CandidateOnly",
                    runtimeEvidence = evidence,
                    candidate
                });
                token.ThrowIfCancellationRequested();
                Console.WriteLine(json);
            }
            token.ThrowIfCancellationRequested();
            if (liveStep)
            {
                var result = CSharpHlsCompileService.PreviewCapturedLiveCpuStep(
                    requestBytes, options["--request-sha256"], input, token, busPlan);
                Publish(result);
            }
            else if (preview)
            {
                CpuWindowPairPreview result = CSharpHlsCompileService.PreviewCapturedCpuWindowPair(
                    requestBytes, options["--request-sha256"], input, token);
                token.ThrowIfCancellationRequested();
                Publish(new
                {
                    schemaVersion = "cw.cpu-window-preview/v1",
                    status = "PreviewOnly",
                    result.AttemptId,
                    result.RequestSha256,
                    result.SnapshotSha256,
                    result.ExpectationSha256,
                    dedicated = new
                    {
                        result.Dedicated.SemanticId,
                        result.Dedicated.HwirSha256,
                        hwir = Convert.ToBase64String(result.Dedicated.Hwir.AsSpan()),
                        result.Dedicated.EnabledEdges
                    },
                    shared = new
                    {
                        result.Shared.SemanticId,
                        result.Shared.HwirSha256,
                        hwir = Convert.ToBase64String(result.Shared.Hwir.AsSpan()),
                        result.Shared.EnabledEdges
                    }
                });
            }
            else
            {
                var handle = await CSharpHlsCompileService.CompareAndRetainCapturedCpuWindowPairAsync(
                    new CompilerStageStore(root!), requestBytes, options["--request-sha256"], input, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                Publish(new
                {
                    schemaVersion = "cw.cpu-window-retention/v1",
                    status = "CandidateOnly",
                    handle.ManifestSha256,
                    handle.Pins
                });
            }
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
}
