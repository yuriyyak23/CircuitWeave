using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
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

    internal static void RequireObservedProjectGenerators(
        IEnumerable<CSharpHlsProjectNodeSnapshotV1> projectNodes)
    {
        foreach (CSharpHlsProjectNodeSnapshotV1 node in projectNodes)
        {
            bool hasGenerators = node.GeneratorInputs?.Analyzers.Count > 0;
            bool hasObservation = node.GeneratedSources is { Count: > 0 } || node.GeneratorObservation is not null;
            if (hasGenerators && !hasObservation)
                throw new InvalidDataException("ProjectReference source generators must be observed before compiling a dependent project: " + node.ProjectId);
            RequireObservedProjectGenerators(node.ProjectReferences);
        }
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
        CSharpHlsGeneratorSandboxHostPinsV1 pins) => Create(capture, pins, out _);

    public static RoslynGeneratorSandboxRequest Create(CSharpHlsProjectCaptureResultV1 capture,
        CSharpHlsGeneratorSandboxHostPinsV1 pins, out string inputSnapshotSha256)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(pins);
        CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(capture);
        CSharpHlsSnapshotV1 snapshot = capture.Snapshot ??
            throw new InvalidDataException("Project capture has no compiler snapshot.");
        if (snapshot.GeneratedSources is { Count: > 0 } || snapshot.GeneratorObservation is not null ||
            snapshot.GeneratorAttestation is not null)
            throw new InvalidDataException("The root compilation already has a generator observation.");
        if (capture.SchemaVersion is not (CSharpHlsProjectCaptureV1.Schema or CSharpHlsProjectCaptureV1.SchemaWithHostAttestation or CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile or CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion or CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType) ||
            capture.Status != "CapturedSdkEvaluatedCompileItems" || capture.Coverage != "ProjectEvaluated" ||
            capture.SdkVersion != CSharpHlsRequestReaderV2.BuildSdkVersion ||
            capture.TargetFramework is not ("net10.0" or "net11.0") ||
            capture.Configuration is not ("Debug" or "Release") ||
            snapshot.Coverage != "ProjectEvaluated" || snapshot.TargetFramework != capture.TargetFramework ||
            snapshot.ProjectSha256 != capture.ProjectSha256)
            throw new InvalidDataException("Generator request factory requires a supported, pinned project capture.");
        if (!PortableAbsolutePath(snapshot.SourceRoot))
            throw new InvalidDataException("Captured source root must be an absolute Windows or POSIX display path.");
        if (pins.SchemaVersion != HostPinsSchema || pins.Roslyn is null || pins.Runtime is null ||
            pins.Driver is null || pins.Limits is null)
            throw new InvalidDataException("Generator host component pins are incomplete or unsupported.");

        string roslynPath = typeof(CSharpCompilation).Assembly.Location;
        string? roslynRoot = string.IsNullOrWhiteSpace(roslynPath) ? null : Path.GetDirectoryName(roslynPath);
        if (roslynRoot is null || !Directory.Exists(roslynRoot) ||
            !string.Equals(RoslynSandboxComponentPins.ComputeRoslynAssembliesSha256(roslynRoot),
                pins.Roslyn.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Host Roslyn pin does not match the Roslyn compiler assembly pair loaded by Core.");

        CSharpHlsGeneratorInputCaptureV1 generatorInputs = snapshot.GeneratorInputs ??
            throw new InvalidDataException("Capture contains no generator inputs.");
        if (generatorInputs.AnalyzerDependencies is null)
            throw new InvalidDataException("Capture predates analyzer dependency closure; recapture with the current Core producer.");
        _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(generatorInputs);
        if (generatorInputs.Analyzers.Count == 0)
            throw new InvalidDataException("Capture has no analyzer assemblies to execute.");

        PinnedRoslynCandidateInputs pinned = PinCompilation(snapshot, capture.Configuration);
        inputSnapshotSha256 = ComputeInputSnapshotSha256(pinned);
        PinnedRoslynProjectGraphCompilationV1 compiledGraph = pinned.CompileProjectGraph();
        List<CSharpHlsSnapshotFileV1> observerReferences = snapshot.MetadataReferences.ToList();
        AddProjectReferenceImages(compiledGraph, observerReferences);

        string optimizationLevel = capture.Configuration.ToLowerInvariant();
        byte[] profileBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = ProfileSchema,
            assemblyName = snapshot.AssemblyName,
            outputKind = snapshot.OutputType == "Exe" ? "exe" : "dll",
            optimizationLevel,
            deterministic = true,
            allowUnsafe = false,
            languageVersion = snapshot.LanguageVersion ?? "15.0",
            documentationMode = "parse",
            sourceKind = "regular",
            sourceEncoding = "utf-8",
            nullableMode = snapshot.NullableMode ?? "disable",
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
            .Select(row =>
            {
                string relative = capturePathHasCategoryPrefix ? StripPrefix(row.Path, category) : row.Path;
                return new RoslynSandboxBlob(SandboxPath(category, relative), Decode(row), row.Sha256,
                    ProjectVirtualPath(snapshot.SourceRoot, relative));
            }).ToArray();

        return new RoslynGeneratorSandboxRequest(
            new RoslynSandboxBlob("profile/csc.json", profileBytes, Hash(profileBytes)),
            MakeProjectInputs(snapshot.Sources, "sources"),
            MakeFiles(observerReferences, "references"),
            generatorInputs.Analyzers.Select(row => new RoslynSandboxBlob(
                SandboxPath("analyzers", StripPrefix(row.Path, "analyzers")), Decode(row), row.Sha256)),
            MakeProjectInputs(generatorInputs.AdditionalFiles, "additional", capturePathHasCategoryPrefix: true),
            pins.Roslyn, pins.Runtime, pins.Driver, pins.Limits,
            MakeProjectInputs(generatorInputs.AnalyzerConfigs, "analyzer-configs", capturePathHasCategoryPrefix: true),
            MakeProjectInputs(generatorInputs.EmbeddedFiles, "embedded", capturePathHasCategoryPrefix: true),
            generatorInputs.AnalyzerDependencies.Select(row => new RoslynSandboxBlob(
                    SandboxPath("analyzer-dependencies", StripPrefix(row.Path, "analyzer-dependencies")),
                    Decode(row), row.Sha256))
                .Concat(snapshot.MetadataReferences.Where(file => file.Path.StartsWith("refs/packages/", StringComparison.Ordinal))
                    .Select(file => new RoslynSandboxBlob(
                        SandboxPath("analyzer-dependencies", StripPrefix(file.Path, "refs")),
                        Decode(file), file.Sha256)))
                .OrderBy(blob => blob.SandboxRelativePath, StringComparer.Ordinal));
    }

    /// <summary>Creates an isolated generator request for one exact project node in a captured graph.</summary>
    public static RoslynGeneratorSandboxRequest CreateForProjectNode(CSharpHlsProjectCaptureResultV1 capture,
        CSharpHlsGeneratorSandboxHostPinsV1 pins, string projectId) => CreateForProjectNode(capture, pins, projectId, out _);

    public static RoslynGeneratorSandboxRequest CreateForProjectNode(CSharpHlsProjectCaptureResultV1 capture,
        CSharpHlsGeneratorSandboxHostPinsV1 pins, string projectId, out string inputSnapshotSha256)
    {
        ArgumentNullException.ThrowIfNull(capture);
        CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(capture);
        if (string.IsNullOrWhiteSpace(projectId))
            throw new ArgumentException("A stable project node ID is required.", nameof(projectId));
        CSharpHlsProjectNodeSnapshotV1? match = null;
        void Visit(IEnumerable<CSharpHlsProjectNodeSnapshotV1> nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes)
            {
                if (node.ProjectId == projectId)
                {
                    if (match is not null) throw new InvalidDataException("Project node ID is ambiguous in the captured graph.");
                    match = node;
                }
                Visit(node.ProjectReferences);
            }
        }
        Visit(capture.Snapshot.ProjectReferences ?? []);
        CSharpHlsProjectNodeSnapshotV1 selected = match ??
            throw new InvalidDataException("Project node ID does not exist in the captured graph.");
        if (selected.GeneratedSources is { Count: > 0 } || selected.GeneratorObservation is not null)
            throw new InvalidDataException("Selected project node already has generated-source observations.");
        CSharpHlsSnapshotV1 selectedSnapshot = new("ProjectEvaluated", selected.AssemblyName,
            selected.Sources[0].Path, selected.Sources, selected.MetadataReferences, selected.Defines,
            selected.SourceRoot, selected.TargetFramework, selected.ProjectSha256, selected.CompileItemMode,
            selected.ProjectReferences, selected.GeneratedSources, selected.GeneratorInputs,
            selected.GeneratorObservation, NullableMode: selected.NullableMode,
            ImplicitUsingsMode: selected.ImplicitUsingsMode,
            LanguageVersion: selected.LanguageVersion, OutputType: selected.OutputType);
        PinnedRoslynCandidateInputs graphInputs = PinCompilation(selectedSnapshot, selected.Configuration);
        PinnedRoslynProjectGraphCompilationV1 graph = graphInputs.CompileProjectGraph();
        List<CSharpHlsSnapshotFileV1> observerReferences = selected.MetadataReferences.ToList();
        AddProjectReferenceImages(graph, observerReferences);
        CSharpHlsSnapshotV1 leaf = new("ProjectEvaluated", selected.AssemblyName,
            selected.Sources[0].Path, selected.Sources, observerReferences, selected.Defines,
            selected.SourceRoot, selected.TargetFramework, selected.ProjectSha256, selected.CompileItemMode,
            [], null, selected.GeneratorInputs, NullableMode: selected.NullableMode,
            ImplicitUsingsMode: selected.ImplicitUsingsMode,
            LanguageVersion: selected.LanguageVersion, OutputType: selected.OutputType);
        CSharpHlsProjectCaptureResultV1 leafCapture = capture with
        {
            Coverage = "ProjectEvaluated", TargetFramework = selected.TargetFramework,
            Configuration = selected.Configuration, ProjectSha256 = selected.ProjectSha256, Snapshot = leaf,
            // The selected node's child compilations have already been collapsed into
            // metadata references for this generator invocation. Keep only import pins
            // owned by the synthetic leaf capture root; validate the full graph above.
            BuildImports = capture.BuildImports?.Where(row => row.ProjectSha256.Equals(
                selected.ProjectSha256, StringComparison.OrdinalIgnoreCase)).ToArray()
        };
        return Create(leafCapture, pins, out inputSnapshotSha256);
    }

    private static string ComputeInputSnapshotSha256(PinnedRoslynCandidateInputs inputs)
    {
        HwToolchainIdentity toolchain = new(CSharpHlsRequestReaderV2.BuildSdkVersion, "15.0", "hwp-scalar-v1", "circt",
            typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());
        return inputs.ComputeInputsDigest(toolchain);
    }

    private static PinnedRoslynCandidateInputs PinCompilation(CSharpHlsSnapshotV1 snapshot,
        string configuration)
    {
        RequireObservedProjectGenerators(snapshot.ProjectReferences ?? []);
        PinnedRoslynProjectNodeV1 PinNode(CSharpHlsProjectNodeSnapshotV1 node)
        {
            string? generatorDigest = node.GeneratorInputs is null ? null :
                node.GeneratorInputs.AnalyzerDependencies is null
                    ? CSharpHlsRequestReaderV2.ValidateGeneratorInputs(node.GeneratorInputs)
                    : CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(node.GeneratorInputs);
            PinnedRoslynGeneratedSourceV1[] generated = (node.GeneratedSources ?? []).Select(row =>
                new PinnedRoslynGeneratedSourceV1(row.Path, row.HintName, row.GeneratorTypeIdentity,
                    row.AnalyzerPath, row.AnalyzerSha256, row.Sha256, row.InputSnapshotSha256,
                    row.SandboxRequestSha256, row.Evidence, row.Execution)).ToArray();
            PinnedRoslynGeneratorObservationV1? observation = node.GeneratorObservation is null ? null :
                new(node.GeneratorObservation.InputSnapshotSha256, node.GeneratorObservation.SandboxRequestSha256,
                    node.GeneratorObservation.GeneratedSourceCount, node.GeneratorObservation.Evidence,
                    node.GeneratorObservation.Execution);
            return new(node.ProjectId, node.AssemblyName,
                node.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
                    Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                node.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
                    Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                node.Defines, node.ProjectReferences.Select(PinNode).ToArray(), node.ProjectSha256,
                node.TargetFramework, node.Configuration, generated, generatorDigest, node.CompileItemMode,
                observation, node.NullableMode ?? "disable", node.ImplicitUsingsMode ?? "disable",
                node.LanguageVersion, node.OutputType);
        }

        string? rootGeneratorDigest = snapshot.GeneratorInputs is null ? null :
            snapshot.GeneratorInputs.AnalyzerDependencies is null
                ? CSharpHlsRequestReaderV2.ValidateGeneratorInputs(snapshot.GeneratorInputs)
                : CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(snapshot.GeneratorInputs);
        PinnedRoslynGeneratedSourceV1[] rootGenerated = (snapshot.GeneratedSources ?? []).Select(row =>
            new PinnedRoslynGeneratedSourceV1(row.Path, row.HintName, row.GeneratorTypeIdentity,
                row.AnalyzerPath, row.AnalyzerSha256, row.Sha256, row.InputSnapshotSha256,
                row.SandboxRequestSha256, row.Evidence, row.Execution)).ToArray();
        PinnedRoslynGeneratorObservationV1? rootObservation = snapshot.GeneratorObservation is null ? null :
            new(snapshot.GeneratorObservation.InputSnapshotSha256, snapshot.GeneratorObservation.SandboxRequestSha256,
                snapshot.GeneratorObservation.GeneratedSourceCount, snapshot.GeneratorObservation.Evidence,
                snapshot.GeneratorObservation.Execution);
        return new PinnedRoslynCandidateInputs(snapshot.PrimarySourcePath, snapshot.AssemblyName,
            snapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
            snapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
            snapshot.Defines, configuration, snapshot.TargetFramework, snapshot.ProjectSha256,
            snapshot.Coverage, snapshot.CompileItemMode,
            (snapshot.ProjectReferences ?? []).Select(PinNode).ToArray(), rootGenerated, rootGeneratorDigest,
            rootObservation, snapshot.NullableMode ?? "disable", snapshot.ImplicitUsingsMode ?? "disable",
            snapshot.LanguageVersion, snapshot.OutputType);
    }

    private static void AddProjectReferenceImages(PinnedRoslynProjectGraphCompilationV1 graph,
        List<CSharpHlsSnapshotFileV1> references)
    {
        foreach (RoslynProjectCompilationNode emitted in graph.Nodes
            .Where(node => node.ProjectId != "$root").OrderBy(node => node.ProjectId, StringComparer.Ordinal))
        {
            byte[] image = emitted.MetadataImage is { } imageMemory ? imageMemory.ToArray() : throw new InvalidDataException(
                "Pinned ProjectReference did not produce an emitted metadata image: " + emitted.ProjectId);
            references.Add(new("project-references/" + emitted.ProjectId + ".dll",
                Convert.ToHexString(SHA256.HashData(image)).ToLowerInvariant(), Convert.ToBase64String(image)));
        }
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
        if (args.Length is not (10 or 12))
        {
            Console.Error.WriteLine("Usage: csharp-hls generator-request --capture <capture.json> --capture-sha256 <sha256> --pins <host-pins.json> --output <new-request.json> [--project-id <captured-leaf-project-id>]");
            return 2;
        }
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--capture" or "--capture-sha256" or "--pins" or "--output" or "--project-id") ||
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
            RoslynGeneratorSandboxRequest request;
            string inputSnapshotSha256;
            if (options.TryGetValue("--project-id", out string? projectId))
                request = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.CreateForProjectNode(
                    capture, pins, projectId, out inputSnapshotSha256);
            else
                request = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(
                    capture, pins, out inputSnapshotSha256);
            byte[] document = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(request);
            string output = Path.GetFullPath(options["--output"]);
            if (!Path.IsPathFullyQualified(options["--output"]) ||
                !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output))
                throw new InvalidDataException("Generator request output must be a new file in an existing directory.");
            string temporary = output + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(document);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, output, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "GeneratorRequestCreated",
                code = "CWHLS3002",
                projectId,
                captureSha256 = options["--capture-sha256"].ToLowerInvariant(),
                requestDocumentSha256 = Hash(document), requestDocumentSchema = RoslynGeneratorSandboxRequestJsonV2.Schema,
                requestDigest = request.RequestDigest,
                inputSnapshotSha256,
                output,
                sourceCount = request.Sources.Length,
                referenceCount = request.References.Length,
                analyzerCount = request.Analyzers.Length,
                analyzerDependencyCount = request.AnalyzerDependencies.Length,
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
