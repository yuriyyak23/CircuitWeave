using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static class CpuWindowRetainCommand
{
    private const int MaximumCpuInputBytes = 48 * 1024 * 1024;
    private static readonly JsonSerializerOptions CpuInputJson = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 24
    };

    internal static async Task<int> RunPreviewAsync(string[] args)
    {
        string[] required = ["--request", "--request-sha256", "--cpu-input", "--cpu-input-sha256"];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1]))
                throw new InvalidDataException("Expected one value for each preview-cpu-window option.");
        }
        if (options.Count != required.Length ||
            !ExternalSimulationDigests.IsSha256(options["--request-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--cpu-input-sha256"]))
            throw new InvalidDataException("Expected request, CPU input and lowercase SHA-256 pins.");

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
            CpuWindowCapturedInput input = JsonSerializer.Deserialize<CpuWindowCapturedInput>(inputBytes, CpuInputJson) ??
                throw new InvalidDataException("Expected exact CPU window capture input.");
            CpuWindowPairPreview preview = await CSharpHlsCompileService.PreviewCapturedCpuWindowPair(
                requestBytes, options["--request-sha256"], input, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "cw.cpu-window-preview/v1",
                status = "PreviewOnly",
                preview.AttemptId,
                preview.RequestSha256,
                preview.SnapshotSha256,
                preview.ExpectationSha256,
                dedicated = new
                {
                    preview.Dedicated.SemanticId,
                    preview.Dedicated.HwirSha256,
                    hwir = Convert.ToBase64String(preview.Dedicated.Hwir.AsSpan()),
                    preview.Dedicated.EnabledEdges
                },
                shared = new
                {
                    preview.Shared.SemanticId,
                    preview.Shared.HwirSha256,
                    hwir = Convert.ToBase64String(preview.Shared.Hwir.AsSpan()),
                    preview.Shared.EnabledEdges
                }
            }));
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

    internal static async Task<int> RunAsync(string[] args)
    {
        string[] required = ["--stage-root", "--request", "--request-sha256", "--cpu-input", "--cpu-input-sha256"];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1]))
                throw new InvalidDataException("Expected one value for each retain-cpu-window option.");
        }
        if (options.Count != required.Length ||
            !ExternalSimulationDigests.IsSha256(options["--request-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--cpu-input-sha256"]))
            throw new InvalidDataException("Expected stage root, request, CPU input and lowercase SHA-256 pins.");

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
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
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
            CpuWindowCapturedInput input = JsonSerializer.Deserialize<CpuWindowCapturedInput>(inputBytes, CpuInputJson) ??
                throw new InvalidDataException("Expected exact CPU window capture input.");
            var handle = await CSharpHlsCompileService.CompareAndRetainCapturedCpuWindowPairAsync(
                new CompilerStageStore(root), requestBytes, options["--request-sha256"], input, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = "cw.cpu-window-retention/v1",
                status = "CandidateOnly",
                handle.ManifestSha256,
                handle.Pins
            }));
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
