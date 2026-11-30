using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.RoslynSandbox;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.Cli;

/// <summary>Attaches a pinned observer manifest to its exact SDK capture without executing generators.</summary>
internal static class CSharpHlsGeneratedSourceAttachCommand
{
    private static readonly JsonSerializerOptions CaptureJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 64
    };

    public static int Run(string[] args)
    {
        if (args.Length is not (16 or 18 or 26 or 28))
        {
            Console.Error.WriteLine("Usage: csharp-hls attach-generated --capture <capture.json> --capture-sha256 <sha256> --request <frozen-request.json> --request-sha256 <sha256> --manifest <observer-manifest.json> --manifest-sha256 <sha256> --output <new-capture.json> [--project-id <captured-leaf-project-id>] [--attestation <signed-attestation.json> --attestation-sha256 <sha256> --trusted-public-key <pinned-public.pem> --trusted-public-key-sha256 <sha256> --trusted-key-id <key-id>]");
            return 2;
        }

        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--capture" or "--capture-sha256" or "--request" or "--request-sha256" or
                    "--manifest" or "--manifest-sha256" or "--output" or "--project-id" or "--attestation" or
                    "--attestation-sha256" or "--trusted-public-key" or "--trusted-public-key-sha256" or "--trusted-key-id") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated attach-generated option.");
            foreach (string required in new[] { "--capture", "--capture-sha256", "--request", "--request-sha256",
                "--manifest", "--manifest-sha256", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");

            byte[] captureBytes = ReadPinned(options["--capture"], options["--capture-sha256"],
                CSharpHlsRequestReaderV2.MaxRequestBytes, "capture");
            CSharpHlsProjectCaptureResultV1 capture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(captureBytes, CaptureJson)
                ?? throw new InvalidDataException("Project capture is empty.");
            CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(capture);
            if (!JsonSerializer.SerializeToUtf8Bytes(capture, CaptureJson).AsSpan().SequenceEqual(captureBytes))
                throw new InvalidDataException("Project capture is not in canonical Core JSON encoding.");
            if (capture.SchemaVersion is not (CSharpHlsProjectCaptureV1.Schema or CSharpHlsProjectCaptureV1.SchemaWithHostAttestation or CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile or CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion or CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType or CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects or CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata or CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile or CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties) ||
                capture.Status != "CapturedSdkEvaluatedCompileItems" || capture.Coverage != "ProjectEvaluated" ||
                capture.SdkVersion != CSharpHlsRequestReaderV2.BuildSdkVersion ||
                capture.TargetFramework is not ("net10.0" or "net11.0") ||
                capture.Configuration is not ("Debug" or "Release") || capture.Snapshot is null ||
                capture.Snapshot.Coverage != capture.Coverage ||
                capture.Snapshot.TargetFramework != capture.TargetFramework ||
                capture.Snapshot.ProjectSha256 != capture.ProjectSha256)
                throw new InvalidDataException("Generated-source attachment requires a complete supported SDK project capture.");

            byte[] requestBytes = ReadPinned(options["--request"], options["--request-sha256"],
                RoslynGeneratorSandboxRequestJsonV2.MaximumDocumentBytes, "generator request");
            RoslynGeneratorSandboxRequest request = RoslynGeneratorSandboxRequestJsonV2.Read(requestBytes,
                options["--request-sha256"]);

            byte[] manifestBytes = ReadPinned(options["--manifest"], options["--manifest-sha256"],
                CSharpHlsGeneratedSourceManifestV1.MaxManifestBytes, "generated-source manifest");
            CSharpHlsGeneratedSourceManifestV1 untrusted = JsonSerializer.Deserialize<CSharpHlsGeneratedSourceManifestV1>(
                manifestBytes, new JsonSerializerOptions(CaptureJson) { MaxDepth = 12 })
                ?? throw new InvalidDataException("Generated-source manifest is empty.");
            if (untrusted.InputSnapshotSha256 is not { Length: 64 } inputDigest || inputDigest.Any(character => !Uri.IsHexDigit(character)))
                throw new InvalidDataException("Generated-source manifest input snapshot SHA-256 is invalid.");
            CSharpHlsGeneratedSourceManifestV1 manifest = CSharpHlsGeneratedSourceManifestV1.Read(
                manifestBytes, options["--manifest-sha256"], inputDigest, request);
            string[] attestationOptions = ["--attestation", "--attestation-sha256", "--trusted-public-key",
                "--trusted-public-key-sha256", "--trusted-key-id"];
            bool anyAttestationOption = attestationOptions.Any(options.ContainsKey);
            if (anyAttestationOption && !attestationOptions.All(options.ContainsKey))
                throw new ArgumentException("All five host-attestation trust options are required together.");
            RoslynGeneratorExecutionAttestationV1? hostAttestation = null;
            if (anyAttestationOption)
            {
                byte[] attestationBytes = ReadPinned(options["--attestation"], options["--attestation-sha256"],
                    16 * 1024, "signed host execution attestation");
                hostAttestation = RoslynGeneratorExecutionAttestationV1Codec.Read(attestationBytes);
                byte[] publicKey = ReadPinnedTrustKey(options["--trusted-public-key"],
                    options["--trusted-public-key-sha256"]);
                if (!RoslynGeneratorExecutionAttestationV1Codec.Verify(hostAttestation,
                        options["--trusted-key-id"], publicKey, options["--trusted-public-key-sha256"],
                        options["--request-sha256"], inputDigest, manifestBytes, manifest.Sources.Count,
                        request, DateTimeOffset.UtcNow))
                    throw new InvalidDataException("Signed host execution attestation failed trust-key, freshness, request, snapshot or manifest verification.");
            }

            HwToolchainIdentity toolchain = new(CSharpHlsRequestReaderV2.BuildSdkVersion, "15.0", "hwp-scalar-v1", "circt",
                typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());
            CSharpHlsSnapshotV1 attached = options.TryGetValue("--project-id", out string? projectId)
                ? manifest.AttachToProjectNode(capture.Snapshot, projectId, toolchain, request, hostAttestation)
                : manifest.AttachToSnapshot(capture.Snapshot, capture.Configuration, toolchain, request, hostAttestation);
            CSharpHlsProjectCaptureResultV1 result = capture with
            {
                SchemaVersion = hostAttestation is null || capture.SchemaVersion is CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile or CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion or CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType or CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects or CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata or CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile or CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties
                    ? capture.SchemaVersion : CSharpHlsProjectCaptureV1.SchemaWithHostAttestation,
                Snapshot = attached
            };
            CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(result);
            byte[] outputBytes = JsonSerializer.SerializeToUtf8Bytes(result, CaptureJson);
            if (outputBytes.Length > CSharpHlsRequestReaderV2.MaxRequestBytes)
                throw new InvalidDataException("Generated-source capture exceeds the bounded request size.");
            string output = Path.GetFullPath(options["--output"]);
            if (!Path.IsPathFullyQualified(options["--output"]) || !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output))
                throw new InvalidDataException("Attached capture output must be a new file in an existing directory.");
            WriteNewFile(output, outputBytes);

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "GeneratedSourcesAttached",
                code = "CWHLS3003",
                projectId,
                captureSha256 = options["--capture-sha256"].ToLowerInvariant(),
                requestDigest = request.RequestDigest,
                manifestSha256 = options["--manifest-sha256"].ToLowerInvariant(),
                outputSha256 = Hash(outputBytes),
                output,
                generatedSourceCount = manifest.Sources.Count,
                evidence = manifest.Evidence,
                execution = manifest.Execution,
                hostAttestationSha256 = hostAttestation is null ? null : options["--attestation-sha256"].ToLowerInvariant(),
                hostAttestationKeyId = hostAttestation?.KeyId
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or JsonException or FormatException or NotSupportedException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS3004", message = ex.Message }));
            return 2;
        }
    }

    private static byte[] ReadPinned(string path, string expectedSha, int maximumBytes, string label)
    {
        if (expectedSha.Length != 64 || expectedSha.Any(character => !Uri.IsHexDigit(character)))
            throw new InvalidDataException("Externally pinned " + label + " SHA-256 is invalid.");
        string absolute = Path.GetFullPath(path);
        if (!Path.IsPathFullyQualified(path) || !File.Exists(absolute))
            throw new InvalidDataException("Pinned " + label + " file is absent.");
        FileInfo info = new(absolute);
        if (info.Length is < 1 || info.Length > maximumBytes)
            throw new InvalidDataException("Pinned " + label + " exceeds its byte bound.");
        byte[] bytes = File.ReadAllBytes(absolute);
        if (bytes.Length != info.Length || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(bytes), Convert.FromHexString(expectedSha)))
            throw new InvalidDataException("Pinned " + label + " differs from its external SHA-256.");
        return bytes;
    }

    private static byte[] ReadPinnedTrustKey(string path, string expectedSha)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path)
            throw new InvalidDataException("Trusted attestation public-key path must be canonical and absolute.");
        FileInfo info = new(path);
        if (info.LinkTarget is not null || !info.Exists)
            throw new InvalidDataException("Trusted attestation public key must be a regular non-linked file.");
        for (DirectoryInfo? parent = info.Directory; parent is not null; parent = parent.Parent)
            if (parent.LinkTarget is not null)
                throw new InvalidDataException("Trusted attestation public-key path has a linked parent directory.");
        return ReadPinned(path, expectedSha, 16 * 1024, "trusted attestation public key");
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

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
