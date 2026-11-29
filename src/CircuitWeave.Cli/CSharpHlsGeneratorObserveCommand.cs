using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.RoslynSandbox;
using CircuitWeave.RoslynSandbox.Linux;

namespace CircuitWeave.Cli;

/// <summary>Runs one externally pinned frozen generator request on a qualified Linux sandbox host.</summary>
internal static class CSharpHlsGeneratorObserveCommand
{
    private static readonly string[] ValueOptions =
    [
        "--request", "--request-sha256", "--input-snapshot-sha256", "--runtime-root", "--driver-root",
        "--bwrap", "--cgroup-root", "--staging-root", "--host-budget-attestation",
        "--host-budget-attestation-sha256", "--signing-key", "--signing-key-id",
        "--attestation-output", "--output"
    ];

    public static async Task<int> RunAsync(string[] args)
    {
        if (!OperatingSystem.IsLinux())
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "Refused", code = "CWHLS3006",
                message = "generator-observe requires the qualified Linux sandbox host."
            }));
            return 2;
        }
        if (args.Length != 2 + ValueOptions.Length * 2)
        {
            Console.Error.WriteLine("Usage: csharp-hls generator-observe --request <frozen-request.json> --request-sha256 <sha256> --input-snapshot-sha256 <sha256> --runtime-root <absolute-dir> --driver-root <absolute-dir> --bwrap <absolute-file> --cgroup-root <delegated-cgroup-dir> --staging-root <private-dir> --host-budget-attestation <absolute-json> --host-budget-attestation-sha256 <external-sha256> --signing-key <root-protected-p256-private-pem> --signing-key-id <trusted-key-id> --attestation-output <new-attestation.json> --output <new-manifest.json>");
            return 2;
        }

        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int index = 2; index < args.Length; index += 2)
                if (!ValueOptions.Contains(args[index], StringComparer.Ordinal) ||
                    !options.TryAdd(args[index], args[index + 1]))
                    throw new ArgumentException("Unknown or duplicated generator-observe option.");

            byte[] requestDocument = ReadPinned(options["--request"], options["--request-sha256"],
                RoslynGeneratorSandboxRequestJsonV2.MaximumDocumentBytes, "generator request");
            RoslynGeneratorSandboxRequest request = RoslynGeneratorSandboxRequestJsonV2.Read(
                requestDocument, options["--request-sha256"]);
            if (!IsSha(options["--input-snapshot-sha256"]))
                throw new InvalidDataException("Pre-generator input snapshot SHA-256 is invalid.");

            LinuxRoslynSandboxHostOptions hostOptions = new(
                Absolute(options["--runtime-root"], "runtime root"),
                Absolute(options["--driver-root"], "driver root"),
                "CircuitWeave.RoslynSandbox.Linux.dll",
                Absolute(options["--bwrap"], "bubblewrap executable"),
                Absolute(options["--cgroup-root"], "delegated cgroup root"),
                Absolute(options["--staging-root"], "private staging root"),
                request.Roslyn, request.Runtime, request.Driver,
                Absolute(options["--host-budget-attestation"], "host budget attestation"),
                options["--host-budget-attestation-sha256"]);

            (string roslyn, string runtime, string driver) = LinuxRoslynGeneratorSandboxHost.ComputeConfiguredPins(hostOptions);
            if (!SameSha(roslyn, request.Roslyn.Sha256) || !SameSha(runtime, request.Runtime.Sha256) ||
                !SameSha(driver, request.Driver.Sha256))
                throw new InvalidDataException("Configured component bytes differ from frozen pins; computed SHA-256: Roslyn=" +
                    roslyn + ", runtime=" + runtime + ", driver=" + driver + ".");

            LinuxRoslynGeneratorSandboxHost host = new(hostOptions);
            RoslynGeneratorSandboxResult sandboxResult = await host.ExecuteAsync(request).ConfigureAwait(false);
            RoslynSandboxValidation validation = RoslynSandboxReceiptVerifier.Validate(request, sandboxResult);
            if (!validation.StructurallyConsistent)
                throw new InvalidDataException("Roslyn generator observer result failed structural validation: " +
                    string.Join(",", validation.Diagnostics));
            CSharpHlsGeneratedSourceManifestV1 manifest = CSharpHlsGeneratedSourceManifestV1.Create(
                options["--input-snapshot-sha256"], request, sandboxResult.GeneratedSources);
            byte[] manifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(manifest);
            string keyPath = Absolute(options["--signing-key"], "attestation signing key");
            string keyId = options["--signing-key-id"];
            byte[] keyBytes = ReadSigningKey(keyPath);
            RoslynGeneratorExecutionAttestationV1 attestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
                keyId, System.Text.Encoding.UTF8.GetString(keyBytes), options["--request-sha256"],
                options["--input-snapshot-sha256"], manifestBytes, manifest.Sources.Count,
                request, sandboxResult.Receipt, DateTimeOffset.UtcNow);
            byte[] attestationBytes = RoslynGeneratorExecutionAttestationV1Codec.SerializeCanonical(attestation);
            string attestationOutput = Absolute(options["--attestation-output"], "attestation output");
            string output = Absolute(options["--output"], "manifest output");
            if (string.Equals(output, attestationOutput, StringComparison.Ordinal) ||
                !Directory.Exists(Path.GetDirectoryName(output)) ||
                !Directory.Exists(Path.GetDirectoryName(attestationOutput)) ||
                File.Exists(output) || File.Exists(attestationOutput))
                throw new InvalidDataException("Manifest and attestation outputs must be distinct new files in existing directories.");
            WriteNewFile(output, manifestBytes);
            try { WriteNewFile(attestationOutput, attestationBytes); }
            catch { File.Delete(output); throw; }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "GeneratorObservationCreated",
                code = "CWHLS3005",
                requestDocumentSha256 = options["--request-sha256"].ToLowerInvariant(),
                requestDigest = request.RequestDigest,
                inputSnapshotSha256 = manifest.InputSnapshotSha256,
                manifestSha256 = Sha(manifestBytes),
                manifest = output,
                attestationSha256 = Sha(attestationBytes),
                attestation = attestationOutput,
                attestationKeyId = attestation.KeyId,
                generatedSourceCount = manifest.Sources.Count,
                zeroOutputObserved = manifest.Sources.Count == 0,
                evidence = manifest.Evidence,
                execution = manifest.Execution
            }));
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or JsonException or InvalidOperationException or NotSupportedException or
            System.ComponentModel.Win32Exception or OverflowException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "Refused", code = "CWHLS3006", message = error.Message
            }));
            return 2;
        }
    }

    private static string Absolute(string path, string label)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path)
            throw new InvalidDataException("A canonical absolute " + label + " path is required.");
        return path;
    }

    private static byte[] ReadPinned(string path, string expectedSha256, int maximumBytes, string label)
    {
        if (!IsSha(expectedSha256)) throw new InvalidDataException("Externally pinned " + label + " SHA-256 is invalid.");
        string absolute = Absolute(path, label);
        FileInfo info = new(absolute);
        if (info.LinkTarget is not null || !info.Exists || info.Length is < 1 || info.Length > maximumBytes)
            throw new InvalidDataException("Pinned " + label + " is absent, linked, or outside its byte bound.");
        byte[] bytes = File.ReadAllBytes(absolute);
        if (bytes.Length != info.Length || !SameSha(Sha(bytes), expectedSha256))
            throw new InvalidDataException("Pinned " + label + " differs from its externally supplied SHA-256.");
        return bytes;
    }

    private static void WriteNewFile(string path, byte[] bytes)
    {
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static byte[] ReadSigningKey(string path)
    {
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("The attestation signing key is read only on the qualified Linux observer host.");
        FileInfo info = new(path);
        if (info.LinkTarget is not null || !info.Exists || info.Length is < 1 or > 16 * 1024)
            throw new InvalidDataException("Attestation signing key must be a regular private PEM file no larger than 16 KiB.");
        UnixFileMode mode = File.GetUnixFileMode(path);
        UnixFileMode forbidden = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if ((mode & UnixFileMode.UserRead) == 0 || (mode & forbidden) != 0)
            throw new InvalidDataException("Attestation signing key must be owner-readable and inaccessible to group/other users.");
        return File.ReadAllBytes(path);
    }

    private static bool IsSha(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static bool SameSha(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static string Sha(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
