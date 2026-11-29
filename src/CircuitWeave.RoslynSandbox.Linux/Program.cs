using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.RoslynSandbox;
using CircuitWeave.RoslynSandbox.Linux;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Diagnostics;

if (args.Length == 2 && args[0] == "--worker")
{
    try
    {
        await SandboxWorker.RunAsync(args[1]);
        return 0;
    }
    catch (Exception error) when (error is IOException or InvalidDataException or JsonException or
        ArgumentException or InvalidOperationException or BadImageFormatException or
        ReflectionTypeLoadException or NotSupportedException)
    {
        Console.Error.WriteLine(args[0] == "--worker"
            ? SandboxWorker.DiagnosticCode(error)
            : "CW-ROS-SANDBOX-SUPERVISOR: " + error.GetType().Name);
        return 2;
    }
}

if (args.Length >= 4 && args[0] == "--supervisor")
{
    try
    {
        return await SandboxSupervisor.RunAsync(args[1], args[2], args[3..]);
    }
    catch (Exception error) when (error is IOException or InvalidOperationException or
        ArgumentException or System.ComponentModel.Win32Exception)
    {
        Console.Error.WriteLine("CW-ROS-SANDBOX-SUPERVISOR: " + error.GetType().Name);
        return 2;
    }
}

Console.Error.WriteLine("This executable is an internal fixed-purpose sandbox worker.");
return 2;

internal static class SandboxSupervisor
{
    private const string AttachMarker = "CW-ROS-SUPERVISOR-ATTACHED\n";

    public static async Task<int> RunAsync(string cgroupPath, string bubblewrapPath, string[] bubblewrapArgs)
    {
        if (!OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(cgroupPath) ||
            Path.GetFullPath(cgroupPath) != cgroupPath || !File.Exists(Path.Combine(cgroupPath, "cgroup.procs")) ||
            !Path.IsPathFullyQualified(bubblewrapPath) || Path.GetFullPath(bubblewrapPath) != bubblewrapPath ||
            bubblewrapArgs.Length < 1)
            throw new InvalidDataException("Fixed Linux supervisor arguments required.");

        // This process joins the controller before it creates bubblewrap. The sandbox and every
        // descendant therefore inherit the preconfigured delegated cgroup before user code starts.
        await File.WriteAllTextAsync(Path.Combine(cgroupPath, "cgroup.procs"),
            Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Console.Out.Write(AttachMarker);
        Console.Out.Flush();

        var info = new ProcessStartInfo(bubblewrapPath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
            CreateNoWindow = true
        };
        info.Environment.Clear();
        foreach (string argument in bubblewrapArgs) info.ArgumentList.Add(argument);
        using Process child = Process.Start(info) ?? throw new InvalidOperationException("Bubblewrap did not start.");
        Console.Out.WriteLine("CW-ROS-SUPERVISOR-BWRAP-STARTED");
        Console.Out.Flush();
        await child.WaitForExitAsync().ConfigureAwait(false);
        Console.Out.WriteLine("CW-ROS-SUPERVISOR-BWRAP-EXIT:" + child.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Console.Out.Flush();
        return child.ExitCode;
    }
}

internal static class SandboxWorker
{
    private static string _stage = "entry";
    private static void SetStage(string stage)
    {
        _stage = stage;
        Console.Error.WriteLine("CW-ROS-SANDBOX-WORKER-STAGE:stage=" + stage);
        Console.Error.Flush();
    }
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 32
    };
    private static readonly JsonSerializerOptions StrictProfileJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 32
    };
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static string DiagnosticCode(Exception error)
    {
        string reason = error is BadImageFormatException badImage
            ? badImage.Message.Contains("reference assembly", StringComparison.OrdinalIgnoreCase) ? "ReferenceAssembly" :
              badImage.Message.Contains("incorrect format", StringComparison.OrdinalIgnoreCase) ? "IncorrectFormat" :
              badImage.Message.Contains("not a valid", StringComparison.OrdinalIgnoreCase) ? "InvalidImage" : "OtherBadImage"
            : error is ReflectionTypeLoadException typeLoad
                ? LoaderCode(typeLoad)
                : "None";
        return $"CW-ROS-SANDBOX-WORKER-DIAG:stage={_stage};type={error.GetType().Name};reason={reason}";

        static string LoaderCode(ReflectionTypeLoadException error)
        {
            Exception? loader = error.LoaderExceptions.FirstOrDefault(item => item is not null);
            if (loader is null) return "LoaderUnknown";
            string message = loader.Message;
            string? dependency = null;
            const string marker = "Could not load file or assembly '";
            int start = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (start >= 0)
            {
                start += marker.Length;
                int end = message.IndexOf('\'', start);
                if (end > start) dependency = message[start..end].Split(',')[0];
            }
            string name = new((dependency ?? "unknown").Select(c =>
                char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').Take(48).ToArray());
            return $"loader={loader.GetType().Name};dep={name}";
        }
    }

    public static async Task RunAsync(string manifestPath)
    {
        SetStage("manifest-read");
        if (!OperatingSystem.IsLinux() || manifestPath != "/input/request.json")
            throw new InvalidDataException("Fixed Linux worker entry required.");
        byte[] manifestBytes = await File.ReadAllBytesAsync(manifestPath);
        if (manifestBytes.Length is < 1 or > 16 * 1024 * 1024)
            throw new InvalidDataException("Worker manifest outside the fixed bound.");
        SandboxWireManifest manifest = JsonSerializer.Deserialize<SandboxWireManifest>(manifestBytes, StrictJson)
            ?? throw new InvalidDataException("Worker manifest missing.");
        if (manifest.Schema != SandboxWireSchemas.Manifest || !IsSha256(manifest.RequestDigest) ||
            !IsSha256(manifest.ProfileSha256) ||
            manifest.Sources.Length is < 1 or > 2048 || manifest.References.Length is < 1 or > 2048 ||
            manifest.Analyzers.Length > 256 || manifest.AnalyzerDependencies.Length > 2048 || manifest.AdditionalFiles.Length > 2048 ||
            manifest.AnalyzerConfigs.Length > 256 ||
            manifest.EmbeddedFiles.Length > 256 ||
            manifest.MaxGeneratedSourceCount is < 1 or > 4096 ||
            manifest.MaxGeneratedSourceBytes is < 1 or > 256L * 1024 * 1024)
            throw new InvalidDataException("Worker manifest fields outside contract bounds.");

        SetStage("compiler-profile");
        byte[] profileBytes = ReadPinned(manifest.Profile, manifest.ProfileSha256, 1 * 1024 * 1024);
        SandboxGeneratorProfile profile = JsonSerializer.Deserialize<SandboxGeneratorProfile>(profileBytes, StrictProfileJson)
            ?? throw new InvalidDataException("Generator profile missing.");
        if (profile.Schema != SandboxWireSchemas.Profile ||
            string.IsNullOrWhiteSpace(profile.AssemblyName) || profile.AssemblyName.Length > 128 ||
            profile.AssemblyName.IndexOfAny(['/', '\\', ':', '\r', '\n', '\0']) >= 0 ||
            profile.OutputKind is not ("dll" or "exe") ||
            profile.OptimizationLevel is not ("debug" or "release") ||
            !profile.Deterministic || profile.AllowUnsafe ||
            profile.LanguageVersion is not ("13.0" or "15.0") || profile.DocumentationMode != "parse" ||
            profile.SourceKind != "regular" || profile.SourceEncoding != "utf-8" ||
            profile.NullableMode is not ("enable" or "disable") ||
            profile.CheckOverflow || profile.Defines is null || profile.Defines.Length > 128 ||
            profile.Defines.Any(x => x is null || x.Length is < 1 or > 64 ||
                !(char.IsAsciiLetter(x[0]) || x[0] == '_') ||
                x.Skip(1).Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) ||
            !profile.Defines.SequenceEqual(profile.Defines.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            profile.Defines.Distinct(StringComparer.Ordinal).Count() != profile.Defines.Length ||
            profile.Features is null || profile.Features.Length > 64 ||
            profile.Features.Any(feature => feature is null || feature.Length is < 3 or > 4096 ||
                feature.IndexOf('=') <= 0 || feature.IndexOf('=') == feature.Length - 1 ||
                feature[..feature.IndexOf('=')].Any(char.IsWhiteSpace) || feature.Any(char.IsControl)) ||
            !profile.Features.SequenceEqual(profile.Features.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            profile.Features.Select(feature => feature[..feature.IndexOf('=')]).Distinct(StringComparer.Ordinal).Count() != profile.Features.Length)
            throw new InvalidDataException("Unsupported generator profile.");

        SetStage("frozen-input-read");
        byte[][] sourceBytes = ReadCategory(manifest.Sources, "sources", 16 * 1024 * 1024);
        _ = ReadCategory(manifest.AnalyzerDependencies, "analyzer-dependencies", 32 * 1024 * 1024);
        // Preserve and verify pinned embedded-source rows at the process boundary. GeneratorDriver
        // does not perform Csc emit/PDB embedding, so these bytes are intentionally not injected
        // into its compilation; later emit composition must consume them explicitly.
        foreach (SandboxWireInput item in manifest.EmbeddedFiles)
            _ = ReadPinned(item.Path, item.Sha256, 16 * 1024 * 1024);

        SetStage("roslyn-pin");
        string actualRoslynPin = LinuxRoslynGeneratorSandboxHost.HashRoslynAssemblies(AppContext.BaseDirectory);
        if (!string.Equals(actualRoslynPin, Environment.GetEnvironmentVariable("CW_ROSLYN_PIN"), StringComparison.Ordinal))
            throw new InvalidDataException("Roslyn runtime assembly pin mismatch.");

        SetStage("compilation-create");
        LanguageVersion language = profile.LanguageVersion switch
        {
            "15.0" => LanguageVersion.Preview,
            "13.0" => LanguageVersion.CSharp13,
            _ => throw new InvalidDataException("Language version unsupported.")
        };
        var parseOptions = new CSharpParseOptions(language, DocumentationMode.Parse,
            SourceCodeKind.Regular, preprocessorSymbols: profile.Defines)
            .WithFeatures(profile.Features.Select(feature =>
            {
                int separator = feature.IndexOf('=');
                return new KeyValuePair<string, string>(feature[..separator], feature[(separator + 1)..]);
            }));
        var trees = manifest.Sources.Select((item, i) => CSharpSyntaxTree.ParseText(
            SourceText.From(StrictUtf8.GetString(sourceBytes[i]), new UTF8Encoding(false), SourceHashAlgorithm.Sha256),
            parseOptions, item.VirtualPath)).ToImmutableArray();
        sourceBytes = [];
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

        var referenceBuilder = ImmutableArray.CreateBuilder<MetadataReference>(manifest.References.Length);
        foreach (SandboxWireInput item in manifest.References)
        {
            if (item is null || !item.Path.StartsWith("references/", StringComparison.Ordinal))
                throw new InvalidDataException("Worker input role path mismatch.");
            VerifyPinnedFile(item.Path, item.Sha256, 64 * 1024 * 1024);
            referenceBuilder.Add(MetadataReference.CreateFromFile(GetPinnedPath(item.Path)));
        }
        ImmutableArray<MetadataReference> references = referenceBuilder.ToImmutable();
        CSharpCompilation compilation = CSharpCompilation.Create(profile.AssemblyName,
            trees, references, new CSharpCompilationOptions(profile.OutputKind == "exe"
                    ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: LinuxRoslynGeneratorSandboxHost.ParseOptimizationLevel(profile.OptimizationLevel),
                allowUnsafe: false, deterministic: true,
                nullableContextOptions: profile.NullableMode == "enable" ? NullableContextOptions.Enable : NullableContextOptions.Disable,
                checkOverflow: profile.CheckOverflow));

        SetStage("generator-load-context");
        var analyzerLoadContext = new CapturedAnalyzerLoadContext(manifest.Analyzers, manifest.AnalyzerDependencies);
        ImmutableArray<Assembly> analyzerAssemblies = analyzerLoadContext.LoadCapturedAssemblies();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        var generators = ImmutableArray.CreateBuilder<ISourceGenerator>();
        int generatorOrdinal = 0;
        for (int analyzerIndex = 0; analyzerIndex < analyzerAssemblies.Length; analyzerIndex++)
        {
            SetStage($"generator-load-{analyzerIndex:D3}");
            Assembly assembly = analyzerAssemblies[analyzerIndex];
            SetStage($"generator-types-{analyzerIndex:D3}");
            Type[] types = assembly.GetTypes();
            foreach (Type type in types.Where(t => !t.IsAbstract && !t.IsInterface)
                .OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                if (typeof(ISourceGenerator).IsAssignableFrom(type))
                    generators.Add(new TrackingSourceGenerator((ISourceGenerator)(Activator.CreateInstance(type) ?? throw new InvalidDataException("Generator construction failed.")), generatorOrdinal++, analyzerIndex));
                else if (typeof(IIncrementalGenerator).IsAssignableFrom(type))
                    generators.Add(new TrackingSourceGenerator(((IIncrementalGenerator)(Activator.CreateInstance(type) ?? throw new InvalidDataException("Incremental generator construction failed."))).AsSourceGenerator(), generatorOrdinal++, analyzerIndex));
            }
        }
        byte[][] additionalBytes = ReadCategory(manifest.AdditionalFiles, "additional", 16 * 1024 * 1024);
        var additional = manifest.AdditionalFiles.Select((item, i) => (AdditionalText)new MemoryAdditionalText(
            item.VirtualPath, SourceText.From(StrictUtf8.GetString(additionalBytes[i]), new UTF8Encoding(false), SourceHashAlgorithm.Sha256))).ToImmutableArray();
        additionalBytes = [];
        byte[][] analyzerConfigBytes = ReadCategory(manifest.AnalyzerConfigs, "analyzer-configs", 4 * 1024 * 1024);
        AnalyzerConfigOptionsProvider configProvider = StrictGlobalAnalyzerConfigProvider.Create(
            manifest.AnalyzerConfigs, analyzerConfigBytes, StrictUtf8);
        analyzerConfigBytes = [];
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

        SetStage("generator-driver-create");
        TextWriter protocol = Console.Out;
        Console.SetOut(TextWriter.Null);
        GeneratorDriverRunResult run;
        try
        {
            GeneratorDriver driver = CSharpGeneratorDriver.Create(generators.ToImmutable(), additional,
                parseOptions, configProvider, new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, false));
            SetStage("generator-driver-run");
            driver = driver.RunGeneratorsAndUpdateCompilation(compilation,
                out Compilation updatedCompilation, out ImmutableArray<Diagnostic> compilationDiagnostics);
            run = driver.GetRunResult();
            if (compilationDiagnostics.Any(x => x.Severity == DiagnosticSeverity.Error) ||
                updatedCompilation.GetDiagnostics().Any(x => x.Severity == DiagnosticSeverity.Error))
                throw new InvalidDataException("Updated generator compilation returned an error diagnostic.");
            int generatedCount = run.Results.Sum(x => x.GeneratedSources.Length);
            if (updatedCompilation.SyntaxTrees.Count() != trees.Length + generatedCount)
                throw new InvalidDataException("Updated compilation did not contain every generated source tree.");
        }
        finally { Console.SetOut(protocol); }
        if (run.Results.Any(x => x.Exception is not null) || run.Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("GeneratorDriver returned an exception or error diagnostic.");

        SetStage("output-frame");
        long total = 0;
        var generated = run.Results.SelectMany(generatorResult =>
        {
            if (generatorResult.Generator is not TrackingSourceGenerator tracking ||
                (uint)tracking.AnalyzerIndex >= (uint)manifest.Analyzers.Length)
                throw new InvalidDataException("Generator output has no captured analyzer lineage.");
            SandboxWireInput analyzer = manifest.Analyzers[tracking.AnalyzerIndex];
            return generatorResult.GeneratedSources.Select(item =>
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(item.SourceText.ToString());
                total += bytes.Length;
                if (total > manifest.MaxGeneratedSourceBytes)
                    throw new InvalidDataException("Generated source byte limit exceeded.");
                return new SandboxWireGenerated(item.HintName,
                    Convert.ToBase64String(bytes), Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                    tracking.GeneratorTypeIdentity, analyzer.Path, analyzer.Sha256);
            });
        }).ToArray();
        if (generated.Length > manifest.MaxGeneratedSourceCount)
            throw new InvalidDataException("Generated source count limit exceeded.");

        SandboxWireOutput output = new(SandboxWireSchemas.Output, manifest.RequestDigest, actualRoslynPin, generated);
        protocol.WriteLine(SandboxWireSchemas.OutputPrefix + JsonSerializer.Serialize(output));
        protocol.Flush();
    }

    private static byte[][] ReadCategory(SandboxWireInput[] inputs, string category, int maxBytes) =>
        inputs.Select(item =>
        {
            if (item is null || !item.Path.StartsWith(category + "/", StringComparison.Ordinal))
                throw new InvalidDataException("Worker input role path mismatch.");
            return ReadPinned(item.Path, item.Sha256, maxBytes);
        }).ToArray();

    private static void VerifyPinnedFile(string relativePath, string expectedSha256, int maxBytes)
    {
        string full = GetPinnedPath(relativePath);
        var info = new FileInfo(full);
        if (!info.Exists || info.Length > maxBytes || info.LinkTarget is not null)
            throw new InvalidDataException("Worker input is absent, linked or outside byte bound.");
        using FileStream stream = File.OpenRead(full);
        string actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Worker input pin mismatch.");
    }

    private static byte[] ReadPinned(string relativePath, string expectedSha256, int maxBytes)
    {
        string full = GetPinnedPath(relativePath);
        var info = new FileInfo(full);
        if (!info.Exists || info.Length > maxBytes || info.LinkTarget is not null)
            throw new InvalidDataException("Worker input is absent, linked or outside byte bound.");
        byte[] bytes = File.ReadAllBytes(full);
        string actual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Worker input pin mismatch.");
        return bytes;
    }

    private static string GetPinnedPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.StartsWith('/') || relativePath.Contains('\\') ||
            relativePath.Split('/').Any(p => p is "" or "." or ".."))
            throw new InvalidDataException("Worker path is not sandbox-relative.");
        string full = Path.GetFullPath(Path.Combine("/input", relativePath));
        if (!full.StartsWith("/input/", StringComparison.Ordinal))
            throw new InvalidDataException("Worker path escapes input root.");
        return full;
    }

    private static bool IsSha256(string value) => value is { Length: 64 } && value.All(c =>
        c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    // Analyzer inputs are executable code, and several captured SDK analyzers depend on
    // sibling analyzer DLLs. Resolve those dependencies only from the digest-verified
    // request bytes. Returning null delegates framework/Roslyn dependencies to the fixed
    // worker load context inside the sandbox's pinned runtime and driver mounts.
    private sealed class CapturedAnalyzerLoadContext : AssemblyLoadContext
    {
        private sealed record Image(AssemblyName Identity, string Path, string Sha256);
        private readonly Dictionary<string, List<Image>> _bySimpleName = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Assembly> _loaded = new(StringComparer.OrdinalIgnoreCase);
        private readonly Image[] _generatorImages;
        private readonly object _gate = new();

        public CapturedAnalyzerLoadContext(SandboxWireInput[] images, SandboxWireInput[] dependencies) : base("cw-captured-analyzers", isCollectible: false)
        {
            _generatorImages = AddImages(images, new List<Image>(images.Length));
            AddImages(dependencies, []);

            Image[] AddImages(SandboxWireInput[] captured, List<Image> candidates)
            {
                foreach (SandboxWireInput input in captured)
                {
                    byte[] bytes = ReadPinned(input.Path, input.Sha256, 64 * 1024 * 1024);
                    AssemblyName identity;
                    try { identity = ReadAssemblyIdentity(bytes); }
                    finally { CryptographicOperations.ZeroMemory(bytes); }
                    var image = new Image(identity, input.Path, input.Sha256);
                    string simpleName = identity.Name ?? throw new InvalidDataException("Analyzer assembly has no simple name.");
                    if (_bySimpleName.TryGetValue(simpleName, out List<Image>? existingImages))
                    {
                        Image? prior = existingImages.FirstOrDefault(candidate => IdentityEquals(candidate.Identity, identity));
                        if (prior is not null && !string.Equals(prior.Sha256, image.Sha256, StringComparison.Ordinal))
                            throw new InvalidDataException("Captured analyzer dependency identity is ambiguous.");
                        if (prior is null) existingImages.Add(image);
                    }
                    else _bySimpleName.Add(simpleName, [image]);
                    candidates.Add(image);
                }
                return candidates.ToArray();
            }
        }

        public ImmutableArray<Assembly> LoadCapturedAssemblies()
        {
            var result = ImmutableArray.CreateBuilder<Assembly>(_generatorImages.Length);
            foreach (Image image in _generatorImages) result.Add(LoadImage(image));
            return result.ToImmutable();
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is null || !_bySimpleName.TryGetValue(assemblyName.Name, out List<Image>? candidates))
                return null;
            Image? image = candidates.SingleOrDefault(candidate => IdentityEquals(assemblyName, candidate.Identity));
            return image is null ? null : LoadImage(image);
        }

        private Assembly LoadImage(Image image)
        {
            string key = image.Identity.FullName ?? image.Identity.Name ?? throw new InvalidDataException("Analyzer identity is empty.");
            lock (_gate)
            {
                if (_loaded.TryGetValue(key, out Assembly? existing)) return existing;
                byte[] bytes = ReadPinned(image.Path, image.Sha256, 64 * 1024 * 1024);
                Assembly loaded;
                try
                {
                    using var stream = new MemoryStream(bytes, writable: false);
                    loaded = LoadFromStream(stream);
                }
                finally { CryptographicOperations.ZeroMemory(bytes); }
                _loaded.Add(key, loaded);
                return loaded;
            }
        }

        private static bool IdentityEquals(AssemblyName left, AssemblyName right) =>
            string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase) &&
            left.Version == right.Version &&
            string.Equals(left.CultureName ?? string.Empty, right.CultureName ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
            (left.GetPublicKeyToken() ?? []).SequenceEqual(right.GetPublicKeyToken() ?? []);

        private static AssemblyName ReadAssemblyIdentity(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) throw new BadImageFormatException("Captured analyzer has no managed metadata.");
            MetadataReader metadata = pe.GetMetadataReader();
            if (!metadata.IsAssembly) throw new BadImageFormatException("Captured analyzer is not an assembly.");
            AssemblyDefinition definition = metadata.GetAssemblyDefinition();
            var name = new AssemblyName
            {
                Name = metadata.GetString(definition.Name),
                Version = definition.Version,
                CultureName = definition.Culture.IsNil ? string.Empty : metadata.GetString(definition.Culture)
            };
            if (!definition.PublicKey.IsNil) name.SetPublicKey(metadata.GetBlobBytes(definition.PublicKey));
            return name;
        }
    }

#pragma warning disable RS1042 // Fixed-purpose sandbox decorator, not a generator shipped to a compiler.
#pragma warning disable CS0618 // The sandbox must decorate legacy generators to preserve captured input semantics.
    private sealed class TrackingSourceGenerator(ISourceGenerator inner, int ordinal, int analyzerIndex) : ISourceGenerator
    {
        public int AnalyzerIndex => analyzerIndex;
        public string GeneratorTypeIdentity => (inner.GetType().Assembly.GetName().Name ?? "") + "::" +
            (inner.GetType().FullName ?? inner.GetType().Name);
        public void Initialize(GeneratorInitializationContext context)
        {
            SetStage($"generator-init-{ordinal:D3}-analyzer-{analyzerIndex:D3}-start");
            inner.Initialize(context);
            SetStage($"generator-init-{ordinal:D3}-analyzer-{analyzerIndex:D3}-end");
        }
        public void Execute(GeneratorExecutionContext context)
        {
            SetStage($"generator-execute-{ordinal:D3}-analyzer-{analyzerIndex:D3}-start");
            inner.Execute(context);
            SetStage($"generator-execute-{ordinal:D3}-analyzer-{analyzerIndex:D3}-end");
        }
    }
#pragma warning restore CS0618
#pragma warning restore RS1042

    private sealed class MemoryAdditionalText(string path, SourceText text) : AdditionalText
    {
        public override string Path => path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => text;
    }

    // Captured Csc closure currently supplies global configs only. Roslyn's AnalyzerConfig.Parse
    // silently discards malformed lines, so this deliberately narrow parser rejects sections,
    // malformed assignments, duplicate keys and non-global files before running any generator.
    private sealed class StrictGlobalAnalyzerConfigProvider : AnalyzerConfigOptionsProvider
    {
        private readonly AnalyzerConfigOptions _global;
        private StrictGlobalAnalyzerConfigProvider(Dictionary<string, string> values) => _global = new FrozenAnalyzerConfigOptions(values);
        public override AnalyzerConfigOptions GlobalOptions => _global;
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => FrozenAnalyzerConfigOptions.Empty;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => FrozenAnalyzerConfigOptions.Empty;

        public static AnalyzerConfigOptionsProvider Create(SandboxWireInput[] rows, byte[][] bytes, UTF8Encoding utf8)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rows.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(rows[i].VirtualPath)) throw new InvalidDataException("Analyzer config virtual path missing.");
                string content = utf8.GetString(bytes[i]);
                bool global = false;
                foreach (string raw in content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
                    if (line.StartsWith('[')) throw new InvalidDataException("Section-based analyzer config is outside the supported global-only profile.");
                    int equals = line.IndexOf('=');
                    if (equals <= 0) throw new InvalidDataException("Malformed analyzer config assignment.");
                    string key = line[..equals].Trim();
                    string value = line[(equals + 1)..].Trim();
                    if (key.Length == 0 || key.Any(char.IsWhiteSpace) || key.Any(char.IsControl))
                        throw new InvalidDataException("Invalid analyzer config key.");
                    if (key.Equals("is_global", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!value.Equals("true", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Only is_global=true configs are supported.");
                        global = true;
                        continue;
                    }
                    if (key.Equals("global_level", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _))
                            throw new InvalidDataException("Invalid analyzer config global_level.");
                        continue;
                    }
                    if (!values.TryAdd(key, value)) throw new InvalidDataException("Duplicate analyzer config option; precedence is ambiguous.");
                }
                if (!global) throw new InvalidDataException("Analyzer config is not explicitly global.");
            }
            return new StrictGlobalAnalyzerConfigProvider(values);
        }
    }

    private sealed class FrozenAnalyzerConfigOptions(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public static FrozenAnalyzerConfigOptions Empty { get; } = new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        public override IEnumerable<string> Keys => values.Keys;
    }
}
