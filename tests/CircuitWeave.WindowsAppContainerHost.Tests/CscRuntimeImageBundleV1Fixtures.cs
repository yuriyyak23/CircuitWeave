using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscRuntimeImageBundleV1Fixtures
{
    private const string RunId = "bundle-fixture-run-v1";
    private const int ProcessId = 8123;
    private const string RelativePath = "images/runtime-0000.dll";

    public static void Run()
    {
        byte[] image = File.ReadAllBytes(typeof(CscRuntimeImageBundleV1Fixtures).Assembly.Location);
        string identity = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(image);
        string imageSha = Hash(image);
        byte[] observation = Observation(identity, image.Length, imageSha);
        string observationSha = Hash(observation);
        byte[] manifest = Manifest(identity, image.Length, imageSha, observationSha, RelativePath);
        var imageMap = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal)
            { [RelativePath] = image };

        Accept(manifest, observation, imageMap, "valid exact image bundle");
        Refuse(manifest, observation, imageMap, new string('0', 64),
            observationSha, "wrong external bundle pin");
        Refuse(manifest, Observation(identity, image.Length, imageSha, truncated: true), imageMap,
            Hash(manifest), null, "truncated observation");
        Refuse(Manifest(identity, image.Length, imageSha, observationSha, "../escape.dll"), observation,
            imageMap, null, null, "path traversal");
        Refuse(manifest, observation, new Dictionary<string, ReadOnlyMemory<byte>>(), null, null,
            "missing retained image");
        var extraImage = new Dictionary<string, ReadOnlyMemory<byte>>(imageMap, StringComparer.Ordinal)
            { ["images/extra.dll"] = image };
        Refuse(manifest, observation, extraImage, null, null, "unreferenced retained image");
        byte[] tampered = image.ToArray(); tampered[^1] ^= 0x01;
        Refuse(manifest, observation, new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal)
            { [RelativePath] = tampered }, null, null, "image byte mutation");
        Refuse(Manifest("Other.Assembly, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null",
                image.Length, imageSha, observationSha, RelativePath), observation, imageMap, null, null,
            "PE identity mismatch");
        Refuse(WithDuplicateField(manifest), observation, imageMap, null, null, "duplicate bundle field");
        Refuse(WithUnknownField(manifest), observation, imageMap, null, null, "unknown bundle field");

        Console.WriteLine("PASS Csc runtime image bundle v1: exact inventory, externally pinned load observation, PE identity and byte hashes accepted; truncation, missing/extra/tampered images, path escape, duplicate/unknown fields and identity mismatch refused; DiagnosticOnly/NotAdmitted, dependency closure remains NotEstablished.");
    }

    private static void Accept(byte[] manifest, byte[] observation,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> imageMap, string label)
    {
        bool ok = CSharpHlsCscRuntimeImageBundleV1Reader.TryRead(manifest, Hash(manifest),
            observation, Hash(observation), RunId, ProcessId, imageMap, out var result, out string error);
        Require(ok, label + " refused: " + error);
        Require(result is { ImageCount: 1, DependencyClosure: "DependencyClosureNotEstablished", Status: "RetainedImagesVerifiedNotAdmitted" },
            label + " did not remain diagnostic or report the expected exact image count.");
    }

    private static void Refuse(byte[] manifest, byte[] observation,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> imageMap, string? manifestPin,
        string? observationPin, string label)
    {
        bool ok = CSharpHlsCscRuntimeImageBundleV1Reader.TryRead(manifest, manifestPin ?? Hash(manifest),
            observation, observationPin ?? Hash(observation), RunId, ProcessId, imageMap, out _, out _);
        Require(!ok, label + " was accepted.");
    }

    private static byte[] Observation(string identity, long bytes, string sha, bool truncated = false) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csc-managed-assembly-load-observation/v3",
            qualification = "DiagnosticOnly",
            hashScope = "FileBytesHashed",
            terminal = new { @event = "ProcessExit", environmentExitCodeAtEvent = 0 },
            processId = ProcessId,
            processPath = "C:/sdk/Roslyn/bincore/csc.exe",
            commandLine = "csc.exe /noconfig @response.rsp",
            assemblyCount = 1,
            maximumAssemblyCount = 4096,
            truncated,
            assemblies = new[]
            {
                new { identity, location = "C:/sandbox/sdk/Roslyn/bincore/fixture.dll", fileByteLength = bytes,
                    fileSha256 = sha, fileCaptureStatus = "FileBytesHashed", loadContextName = "Default" }
            },
            binderEvents = Array.Empty<object>(),
            binderEventsTruncated = false
        });

    private static byte[] Manifest(string identity, long bytes, string sha, string observationSha, string relativePath) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsCscRuntimeImageBundleV1Reader.Schema,
            qualification = "DiagnosticOnly",
            admission = "NotAdmitted",
            runId = RunId,
            processId = ProcessId,
            loadObservationSha256 = observationSha,
            images = new[]
            {
                new { identity, observedPath = "C:/sandbox/sdk/Roslyn/bincore/fixture.dll",
                    relativePath, byteLength = bytes, sha256 = sha }
            }
        });

    private static byte[] WithDuplicateField(byte[] manifest) =>
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(manifest).Replace("\"processId\":8123", "\"processId\":8123,\"processId\":8123", StringComparison.Ordinal));

    private static byte[] WithUnknownField(byte[] manifest) =>
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(manifest).Replace("\"admission\":\"NotAdmitted\"", "\"admission\":\"NotAdmitted\",\"unexpected\":true", StringComparison.Ordinal));

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
