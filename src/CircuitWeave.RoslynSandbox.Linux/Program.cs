using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.RoslynSandbox;
using CircuitWeave.RoslynSandbox.Linux;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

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
        Console.Error.WriteLine("CW-ROS-SANDBOX-WORKER: " + error.GetType().Name);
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
        await child.WaitForExitAsync().ConfigureAwait(false);
        return child.ExitCode;
    }
}

internal static class SandboxWorker
{
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 32
    };
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static async Task RunAsync(string manifestPath)
    {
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
            manifest.Analyzers.Length > 256 || manifest.AdditionalFiles.Length > 2048 ||
            manifest.MaxGeneratedSourceCount is < 1 or > 4096 ||
            manifest.MaxGeneratedSourceBytes is < 1 or > 256L * 1024 * 1024)
            throw new InvalidDataException("Worker manifest fields outside contract bounds.");

        byte[] profileBytes = ReadPinned(manifest.Profile, manifest.ProfileSha256, 1 * 1024 * 1024);
        SandboxGeneratorProfile profile = JsonSerializer.Deserialize<SandboxGeneratorProfile>(profileBytes, StrictJson)
            ?? throw new InvalidDataException("Generator profile missing.");
        if (profile.Schema != SandboxWireSchemas.Profile ||
            profile.LanguageVersion != "15.0" || profile.NullableMode is not ("enable" or "disable") ||
            profile.CheckOverflow || profile.Defines is null || profile.Defines.Length > 16 ||
            profile.Defines.Any(x => x is null || x.Length is < 1 or > 64 ||
                !(char.IsAsciiLetter(x[0]) || x[0] == '_') ||
                x.Skip(1).Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) ||
            !profile.Defines.SequenceEqual(profile.Defines.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            profile.Defines.Distinct(StringComparer.Ordinal).Count() != profile.Defines.Length)
            throw new InvalidDataException("Unsupported generator profile.");

        byte[][] sourceBytes = ReadCategory(manifest.Sources, "sources", 16 * 1024 * 1024);
        byte[][] referenceBytes = ReadCategory(manifest.References, "references", 64 * 1024 * 1024);
        byte[][] analyzerBytes = ReadCategory(manifest.Analyzers, "analyzers", 64 * 1024 * 1024);
        byte[][] additionalBytes = ReadCategory(manifest.AdditionalFiles, "additional", 16 * 1024 * 1024);

        string actualRoslynPin = LinuxRoslynGeneratorSandboxHost.HashRoslynAssemblies(AppContext.BaseDirectory);
        if (!string.Equals(actualRoslynPin, Environment.GetEnvironmentVariable("CW_ROSLYN_PIN"), StringComparison.Ordinal))
            throw new InvalidDataException("Roslyn runtime assembly pin mismatch.");

        LanguageVersion language = profile.LanguageVersion == "15.0"
            ? LanguageVersion.Preview
            : LanguageVersionFacts.TryParse(profile.LanguageVersion, out LanguageVersion parsed)
                ? parsed : throw new InvalidDataException("Language version unsupported.");
        var parseOptions = new CSharpParseOptions(language, preprocessorSymbols: profile.Defines);
        var trees = manifest.Sources.Select((item, i) => CSharpSyntaxTree.ParseText(
            SourceText.From(StrictUtf8.GetString(sourceBytes[i]), new UTF8Encoding(false), SourceHashAlgorithm.Sha256),
            parseOptions, item.Path)).ToImmutableArray();
        var references = referenceBytes.Select(bytes => MetadataReference.CreateFromImage(ImmutableArray.Create(bytes))).ToImmutableArray();
        CSharpCompilation compilation = CSharpCompilation.Create("CircuitWeaveGeneratorReplay",
            trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: profile.NullableMode == "enable" ? NullableContextOptions.Enable : NullableContextOptions.Disable,
                checkOverflow: profile.CheckOverflow));

        var generators = ImmutableArray.CreateBuilder<ISourceGenerator>();
        foreach (byte[] bytes in analyzerBytes)
        {
            Assembly assembly = Assembly.Load(bytes);
            Type[] types = assembly.GetTypes();
            foreach (Type type in types.Where(t => !t.IsAbstract && !t.IsInterface))
            {
                if (typeof(ISourceGenerator).IsAssignableFrom(type))
                    generators.Add((ISourceGenerator)(Activator.CreateInstance(type) ?? throw new InvalidDataException("Generator construction failed.")));
                else if (typeof(IIncrementalGenerator).IsAssignableFrom(type))
                    generators.Add(((IIncrementalGenerator)(Activator.CreateInstance(type) ?? throw new InvalidDataException("Incremental generator construction failed."))).AsSourceGenerator());
            }
        }
        var additional = manifest.AdditionalFiles.Select((item, i) => (AdditionalText)new MemoryAdditionalText(
            item.Path, SourceText.From(StrictUtf8.GetString(additionalBytes[i]), new UTF8Encoding(false), SourceHashAlgorithm.Sha256))).ToImmutableArray();

        TextWriter protocol = Console.Out;
        Console.SetOut(TextWriter.Null);
        GeneratorDriverRunResult run;
        try
        {
            GeneratorDriver driver = CSharpGeneratorDriver.Create(generators.ToImmutable(), additional, parseOptions);
            driver = driver.RunGenerators(compilation);
            run = driver.GetRunResult();
        }
        finally { Console.SetOut(protocol); }
        if (run.Results.Any(x => x.Exception is not null) || run.Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("GeneratorDriver returned an exception or error diagnostic.");

        long total = 0;
        var generated = run.Results.SelectMany(x => x.GeneratedSources).Select(item =>
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(item.SourceText.ToString());
            total += bytes.Length;
            if (total > manifest.MaxGeneratedSourceBytes)
                throw new InvalidDataException("Generated source byte limit exceeded.");
            return new SandboxWireGenerated(item.HintName,
                Convert.ToBase64String(bytes), Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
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

    private static byte[] ReadPinned(string relativePath, string expectedSha256, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.StartsWith('/') || relativePath.Contains('\\') ||
            relativePath.Split('/').Any(p => p is "" or "." or ".."))
            throw new InvalidDataException("Worker path is not sandbox-relative.");
        string full = Path.GetFullPath(Path.Combine("/input", relativePath));
        if (!full.StartsWith("/input/", StringComparison.Ordinal))
            throw new InvalidDataException("Worker path escapes input root.");
        var info = new FileInfo(full);
        if (!info.Exists || info.Length is < 1 || info.Length > maxBytes || info.LinkTarget is not null)
            throw new InvalidDataException("Worker input is absent, linked or outside byte bound.");
        byte[] bytes = File.ReadAllBytes(full);
        string actual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Worker input pin mismatch.");
        return bytes;
    }

    private static bool IsSha256(string value) => value is { Length: 64 } && value.All(c =>
        c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private sealed class MemoryAdditionalText(string path, SourceText text) : AdditionalText
    {
        public override string Path => path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => text;
    }
}
