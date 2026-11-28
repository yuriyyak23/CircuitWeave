using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.RoslynSandbox;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsGeneratorSandboxHostPinsV1(string SchemaVersion,
    RoslynSandboxPin Roslyn, RoslynSandboxPin Runtime, RoslynSandboxPin Driver,
    RoslynSandboxLimits Limits);

/// <summary>Builds a frozen, request-only sandbox input from one exact SDK capture.</summary>
public static class CSharpHlsProjectGeneratorSandboxRequestFactoryV1
{
    public const string HostPinsSchema = "circuitweave.csharp-hls-generator-host-pins/v1";
    private const string ProfileSchema = "circuitweave.roslyn-generator-profile/v3";

    private static readonly JsonSerializerOptions CanonicalJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 16
    };

    public static byte[] SerializeHostPinsCanonical(CSharpHlsGeneratorSandboxHostPinsV1 pins)
    {
        ArgumentNullException.ThrowIfNull(pins);
        if (pins.SchemaVersion != HostPinsSchema)
            throw new ArgumentException("Unsupported generator host-pins schema.", nameof(pins));
        return JsonSerializer.SerializeToUtf8Bytes(pins, CanonicalJson);
    }

    public static CSharpHlsGeneratorSandboxHostPinsV1 ReadHostPinsCanonical(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > 64 * 1024)
            throw new InvalidDataException("Generator host-pins document is outside the 64 KiB limit.");
        CSharpHlsGeneratorSandboxHostPinsV1 pins;
        try
        {
            pins = JsonSerializer.Deserialize<CSharpHlsGeneratorSandboxHostPinsV1>(bytes, CanonicalJson)
                ?? throw new InvalidDataException("Generator host-pins document is empty.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Generator host-pins document is malformed.", ex); }
        if (pins.SchemaVersion != HostPinsSchema || pins.Roslyn is null || pins.Runtime is null ||
            pins.Driver is null || pins.Limits is null ||
            !SerializeHostPinsCanonical(pins).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Generator host-pins schema or canonical encoding is invalid.");
        return pins;
    }

    public static RoslynGeneratorSandboxRequest Create(CSharpHlsProjectCaptureResultV1 capture,
        CSharpHlsGeneratorSandboxHostPinsV1 pins)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(pins);
        CSharpHlsSnapshotV1 snapshot = capture.Snapshot ??
            throw new InvalidDataException("Project capture has no compiler snapshot.");
        if (capture.SchemaVersion != CSharpHlsProjectCaptureV1.Schema ||
            capture.Status != "CapturedSdkEvaluatedCompileItems" || capture.Coverage != "ProjectEvaluated" ||
            capture.SdkVersion != CSharpHlsRequestReaderV2.BuildSdkVersion ||
            capture.TargetFramework is not ("net10.0" or "net11.0") ||
            capture.Configuration is not ("Debug" or "Release") ||
            snapshot.Coverage != "ProjectEvaluated" || snapshot.TargetFramework != capture.TargetFramework ||
            snapshot.ProjectSha256 != capture.ProjectSha256 || snapshot.ProjectReferences is { Count: > 0 })
            throw new InvalidDataException("Generator request factory requires one supported, pinned single-project capture.");
        if (!PortableAbsolutePath(snapshot.SourceRoot))
            throw new InvalidDataException("Captured source root must be an absolute Windows or POSIX display path.");
        if (pins.SchemaVersion != HostPinsSchema || pins.Roslyn is null || pins.Runtime is null ||
            pins.Driver is null || pins.Limits is null)
            throw new InvalidDataException("Generator host component pins are incomplete or unsupported.");

        string roslynPath = typeof(CSharpCompilation).Assembly.Location;
        if (string.IsNullOrWhiteSpace(roslynPath) || !File.Exists(roslynPath) ||
            !string.Equals(Hash(File.ReadAllBytes(roslynPath)), pins.Roslyn.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Host Roslyn pin does not match the compiler assembly loaded by Core.");

        CSharpHlsGeneratorInputCaptureV1 generatorInputs = snapshot.GeneratorInputs ??
            throw new InvalidDataException("Capture contains no generator inputs.");
        _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputs(generatorInputs);
        if (generatorInputs.Analyzers.Count == 0)
            throw new InvalidDataException("Capture has no analyzer assemblies to execute.");

        string optimizationLevel = capture.Configuration.ToLowerInvariant();
        byte[] profileBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = ProfileSchema,
            assemblyName = snapshot.AssemblyName,
            outputKind = "dll",
            optimizationLevel,
            deterministic = true,
            allowUnsafe = false,
            languageVersion = "15.0",
            documentationMode = "parse",
            sourceKind = "regular",
            sourceEncoding = "utf-8",
            nullableMode = "disable",
            checkOverflow = false,
            defines = snapshot.Defines,
            features = Array.Empty<string>()
        }, CanonicalJson);

        static byte[] Decode(CSharpHlsSnapshotFileV1 file)
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(file.Base64); }
            catch (FormatException ex) { throw new InvalidDataException("Captured generator input has invalid base64.", ex); }
            if (!string.Equals(Hash(bytes), file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Captured generator input SHA-256 does not match its bytes: " + file.Path);
            return bytes;
        }

        static string SandboxPath(string category, string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Contains('\\') || path.Contains(':') ||
                path.Split('/').Any(part => part is "" or "." or ".."))
                throw new InvalidDataException("Captured input path is not canonical: " + path);
            return category + "/" + path;
        }

        RoslynSandboxBlob[] MakeFiles(IReadOnlyList<CSharpHlsSnapshotFileV1> rows,
            string category, Func<CSharpHlsSnapshotFileV1, string>? virtualPath = null) => rows
                .Select(row => new RoslynSandboxBlob(SandboxPath(category, row.Path), Decode(row), row.Sha256,
                    virtualPath?.Invoke(row))).ToArray();

        RoslynSandboxBlob[] MakeProjectInputs(IReadOnlyList<CSharpHlsSnapshotFileV1> rows,
            string category, bool capturePathHasCategoryPrefix = false) => rows
            .Select(row => new RoslynSandboxBlob(SandboxPath(category, row.Path), Decode(row), row.Sha256,
                ProjectVirtualPath(snapshot.SourceRoot, capturePathHasCategoryPrefix
                    ? StripPrefix(row.Path, category) : row.Path))).ToArray();

        return new RoslynGeneratorSandboxRequest(
            new RoslynSandboxBlob("profile/csc.json", profileBytes, Hash(profileBytes)),
            MakeProjectInputs(snapshot.Sources, "sources"),
            MakeFiles(snapshot.MetadataReferences, "references"),
            generatorInputs.Analyzers.Select(row => new RoslynSandboxBlob(
                SandboxPath("analyzers", StripPrefix(row.Path, "analyzers")), Decode(row), row.Sha256)),
            MakeProjectInputs(generatorInputs.AdditionalFiles, "additional", capturePathHasCategoryPrefix: true),
            pins.Roslyn, pins.Runtime, pins.Driver, pins.Limits,
            MakeProjectInputs(generatorInputs.AnalyzerConfigs, "analyzer-configs", capturePathHasCategoryPrefix: true),
            MakeProjectInputs(generatorInputs.EmbeddedFiles, "embedded", capturePathHasCategoryPrefix: true));
    }

    private static string StripPrefix(string path, string category) =>
        path.StartsWith(category + "/", StringComparison.Ordinal)
            ? path[(category.Length + 1)..]
            : throw new InvalidDataException("Captured input is outside its declared category: " + path);

    private static string ProjectVirtualPath(string sourceRoot, string relativePath)
    {
        char separator = sourceRoot.StartsWith("/", StringComparison.Ordinal) ? '/' : '\\';
        return sourceRoot.TrimEnd('/', '\\') + separator + relativePath.Replace('/', separator);
    }

    private static bool PortableAbsolutePath(string value)
    {
        bool drive = value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/';
        bool unc = value.StartsWith("\\\\", StringComparison.Ordinal) || value.StartsWith("//", StringComparison.Ordinal);
        bool posix = value.StartsWith('/', StringComparison.Ordinal);
        return (drive || unc || posix) && value.Length <= 4096 && !value.Any(char.IsControl) &&
            !value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(part => part is "." or "..");
    }

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

internal static class CSharpHlsGeneratorRequestCommand
{
    private static readonly JsonSerializerOptions CaptureJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 64
    };

    public static int Run(string[] args)
    {
        if (args.Length != 10)
        {
            Console.Error.WriteLine("Usage: csharp-hls generator-request --capture <capture.json> --capture-sha256 <sha256> --pins <host-pins.json> --output <new-request.json>");
            return 2;
        }
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--capture" or "--capture-sha256" or "--pins" or "--output") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicate generator-request option.");
            foreach (string required in new[] { "--capture", "--capture-sha256", "--pins", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");

            string capturePath = Path.GetFullPath(options["--capture"]);
            byte[] captureBytes = ReadBoundedFile(capturePath, CSharpHlsRequestReaderV2.MaxRequestBytes);
            if (!IsSha(options["--capture-sha256"]) ||
                !string.Equals(Hash(captureBytes), options["--capture-sha256"], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Capture file is absent or differs from its externally supplied SHA-256.");
            RejectDuplicateProperties(captureBytes);
            CSharpHlsProjectCaptureResultV1 capture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
                captureBytes, CaptureJson) ?? throw new InvalidDataException("Project capture is empty.");
            if (!JsonSerializer.SerializeToUtf8Bytes(capture, CaptureJson).AsSpan().SequenceEqual(captureBytes))
                throw new InvalidDataException("Project capture is not in its canonical Core JSON encoding.");
            var pins = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.ReadHostPinsCanonical(
                ReadBoundedFile(Path.GetFullPath(options["--pins"]), 64 * 1024));
            RoslynGeneratorSandboxRequest request = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(capture, pins);
            byte[] document = RoslynGeneratorSandboxRequestJsonV1.SerializeCanonical(request);
            string output = Path.GetFullPath(options["--output"]);
            if (!Path.IsPathFullyQualified(options["--output"]) ||
                !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output))
                throw new InvalidDataException("Generator request output must be a new file in an existing directory.");
            string temporary = output + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(document);
                stream.Flush(flushToDisk: true);
                File.Move(temporary, output, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "GeneratorRequestCreated",
                code = "CWHLS3002",
                captureSha256 = options["--capture-sha256"].ToLowerInvariant(),
                requestDocumentSha256 = Hash(document),
                requestDigest = request.RequestDigest,
                output,
                sourceCount = request.Sources.Length,
                referenceCount = request.References.Length,
                analyzerCount = request.Analyzers.Length,
                additionalFileCount = request.AdditionalFiles.Length,
                analyzerConfigCount = request.AnalyzerConfigs.Length,
                embeddedFileCount = request.EmbeddedFiles.Length,
                execution = "NotRun",
                evidence = "RequestOnly"
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                   ArgumentException or JsonException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS3003", message = ex.Message }));
            return 2;
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static bool IsSha(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static void RejectDuplicateProperties(ReadOnlySpan<byte> bytes)
    {
        Utf8JsonReader reader = new(bytes, new JsonReaderOptions { MaxDepth = 64 });
        Stack<HashSet<string>> scopes = new();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.StartObject) scopes.Push(new(StringComparer.Ordinal));
            else if (reader.TokenType == JsonTokenType.EndObject) scopes.Pop();
            else if (reader.TokenType == JsonTokenType.PropertyName &&
                     (scopes.Count == 0 || !scopes.Peek().Add(reader.GetString()!)))
                throw new InvalidDataException("Project capture contains duplicate JSON properties.");
        }
    }

    private static byte[] ReadBoundedFile(string path, int maxBytes)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > maxBytes)
            throw new InvalidDataException("Input file is empty or exceeds its byte limit: " + path);
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Input file changed or exceeded its byte limit while being read: " + path);
        return bytes;
    }
}
