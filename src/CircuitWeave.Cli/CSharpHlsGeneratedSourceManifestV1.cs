using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsGeneratedSourceEntryV1(string Path, string HintName,
    string GeneratorTypeIdentity, string AnalyzerPath, string AnalyzerSha256,
    string Sha256, string Base64);

/// <summary>
/// Bounded, snapshot-bound carrier for outputs from the fixed-purpose Roslyn generator
/// observer. It preserves structural lineage but never asserts that the worker executed honestly.
/// </summary>
public sealed record CSharpHlsGeneratedSourceManifestV1(string Schema,
    string InputSnapshotSha256, string SandboxRequestSha256, string Evidence,
    string Execution, IReadOnlyList<CSharpHlsGeneratedSourceEntryV1> Sources)
{
    private sealed record ObserverCompilerProfileV3(string Schema, string AssemblyName, string OutputKind,
        string OptimizationLevel, bool Deterministic, bool AllowUnsafe, string LanguageVersion,
        string DocumentationMode, string SourceKind, string SourceEncoding, string NullableMode,
        bool CheckOverflow, IReadOnlyList<string> Defines, IReadOnlyList<string> Features);

    public const string SchemaId = "circuitweave.csharp-hls-generated-source-manifest/v1";
    public const int MaxSources = 2048;
    public const int MaxSourceBytes = 2 * 1024 * 1024;
    public const int MaxTotalSourceBytes = 16 * 1024 * 1024;
    public const int MaxManifestBytes = 24 * 1024 * 1024;

    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 12
    };

    public static CSharpHlsGeneratedSourceManifestV1 Create(string inputSnapshotSha256,
        RoslynGeneratorSandboxRequest request, IEnumerable<RoslynGeneratedSource> generatedSources)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(generatedSources);
        if (!Digest(inputSnapshotSha256)) throw new InvalidDataException("Pre-generator input snapshot SHA-256 is invalid.");
        RoslynGeneratedSource[] generated = generatedSources.Take(MaxSources + 1).ToArray();
        if (generated.Length > MaxSources) throw new InvalidDataException("Generated-source count exceeds its cap.");
        long totalBytes = 0;
        List<CSharpHlsGeneratedSourceEntryV1> rows = [];
        foreach (RoslynGeneratedSource source in generated)
        {
            if (source is null || source.Length is < 1 or > MaxSourceBytes ||
                !request.Analyzers.Any(analyzer => analyzer.SandboxRelativePath == source.AnalyzerPath &&
                    analyzer.Sha256 == source.AnalyzerSha256))
                throw new InvalidDataException("Generated source size or analyzer lineage does not match the frozen observer request.");
            totalBytes += source.Length;
            if (totalBytes > MaxTotalSourceBytes)
                throw new InvalidDataException("Generated-source aggregate bytes exceed the snapshot cap.");
            byte[] bytes = source.Bytes;
            string path = "generated/" + source.AnalyzerSha256[..16] + "/" +
                Sha(Encoding.UTF8.GetBytes(source.GeneratorTypeIdentity))[..16] + "/" + source.HintName;
            rows.Add(new(path, source.HintName, source.GeneratorTypeIdentity, source.AnalyzerPath,
                source.AnalyzerSha256, source.Sha256, Convert.ToBase64String(bytes)));
        }
        if (rows.Select(row => row.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Count)
            throw new InvalidDataException("Generated-source output paths collide.");
        return new(SchemaId, inputSnapshotSha256.ToLowerInvariant(), request.RequestDigest,
            "StructuralOnly", "NotEstablished", rows.OrderBy(row => row.Path, StringComparer.Ordinal).ToArray());
    }

    /// <summary>Runs the fixed-purpose observer, structurally validates its result and builds the bounded output manifest.</summary>
    public static async Task<CSharpHlsGeneratedSourceManifestV1> ObserveAsync(
        IRoslynGeneratorSandboxHost host, ReadOnlyMemory<byte> requestDocument,
        string expectedRequestDocumentSha256, string inputSnapshotSha256,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        RoslynGeneratorSandboxRequest request = RoslynGeneratorSandboxRequestJsonV1.Read(
            requestDocument.Span, expectedRequestDocumentSha256);
        cancellationToken.ThrowIfCancellationRequested();
        RoslynGeneratorSandboxResult result = await host.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        RoslynSandboxValidation validation = RoslynSandboxReceiptVerifier.Validate(request, result);
        if (!validation.StructurallyConsistent)
            throw new InvalidDataException("Roslyn generator observer result failed structural validation: " +
                string.Join(",", validation.Diagnostics));
        return Create(inputSnapshotSha256, request, result.GeneratedSources);
    }

    public IReadOnlyList<CSharpHlsSnapshotFileV1> ToSnapshotFiles() => Sources
        .Select(source => new CSharpHlsSnapshotFileV1(source.Path, source.Sha256, source.Base64)).ToArray();

    public IReadOnlyList<CSharpHlsGeneratedSourceV1> ToSnapshotEntries() => Sources
        .Select(source => new CSharpHlsGeneratedSourceV1(source.Path, source.HintName,
            source.GeneratorTypeIdentity, source.AnalyzerPath, source.AnalyzerSha256, source.Sha256,
            InputSnapshotSha256, SandboxRequestSha256, Evidence, Execution)).ToArray();

    /// <summary>Attaches a snapshot-matched root-compilation observer manifest without claiming worker execution proof.</summary>
    public CSharpHlsSnapshotV1 AttachToSnapshot(CSharpHlsSnapshotV1 snapshot, string configuration,
        HwToolchainIdentity toolchain, RoslynGeneratorSandboxRequest request)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (configuration is not ("ExplicitFilesOnly" or "Debug" or "Release"))
            throw new ArgumentException("An explicit supported capture configuration is required.", nameof(configuration));
        ArgumentNullException.ThrowIfNull(toolchain);
        ArgumentNullException.ThrowIfNull(request);
        if (snapshot.GeneratedSources is { Count: > 0 } || snapshot.ProjectReferences?.Any(HasGeneratedSources) == true)
            throw new InvalidDataException("Generated-source observer attachment requires an unobserved root snapshot with no generated ProjectReference nodes.");
        if ((snapshot.ProjectReferences?.Count ?? 0) != 0)
            throw new InvalidDataException("Generated-source observer attachment currently requires a single-project compilation; ProjectReference metadata emission is not part of the frozen observer request.");
        if (Sources.Count is < 1 || snapshot.Sources is null || snapshot.MetadataReferences is null)
            throw new InvalidDataException("A generated-source manifest and complete pre-generator compiler snapshot are required.");

        ValidateObserverCompilationIdentity(snapshot, configuration, request);

        PinnedRoslynCandidateInputs pinned = new(snapshot.PrimarySourcePath, snapshot.AssemblyName,
            snapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
            snapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
            snapshot.Defines, configuration,
            snapshot.TargetFramework, snapshot.ProjectSha256, snapshot.Coverage, snapshot.CompileItemMode,
            snapshot.ProjectReferences?.Select(ToPinnedNode).ToArray(),
            generatorInputsDigest: snapshot.GeneratorInputs is null ? null :
                CSharpHlsRequestReaderV2.ValidateGeneratorInputs(snapshot.GeneratorInputs));
        string inputDigest = pinned.ComputeInputsDigest(toolchain);
        Validate(this, inputDigest, request);

        HashSet<string> existingPaths = snapshot.Sources.Select(file => file.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Sources.Any(source => !existingPaths.Add(source.Path)))
            throw new InvalidDataException("Generated-source output path collides with a captured compiler source.");
        CSharpHlsSnapshotFileV1[] combined = snapshot.Sources.Concat(ToSnapshotFiles())
            .OrderBy(file => file.Path, StringComparer.Ordinal).ToArray();
        return snapshot with { Sources = combined, GeneratedSources = ToSnapshotEntries() };

        static bool HasGeneratedSources(CSharpHlsProjectNodeSnapshotV1 node) =>
            node.GeneratedSources is { Count: > 0 } || node.ProjectReferences.Any(HasGeneratedSources);
        static PinnedRoslynProjectNodeV1 ToPinnedNode(CSharpHlsProjectNodeSnapshotV1 node) =>
            new(node.ProjectId, node.AssemblyName,
                node.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
                    Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                node.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
                    Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                node.Defines, node.ProjectReferences.Select(ToPinnedNode).ToArray(), node.ProjectSha256,
                node.TargetFramework, node.Configuration);
    }

    private static void ValidateObserverCompilationIdentity(CSharpHlsSnapshotV1 snapshot,
        string configuration, RoslynGeneratorSandboxRequest request)
    {
        CSharpHlsGeneratorInputCaptureV1 capturedInputs = snapshot.GeneratorInputs ?? new([], [], [], []);
        ObserverCompilerProfileV3 profile;
        try
        {
            profile = JsonSerializer.Deserialize<ObserverCompilerProfileV3>(request.Profile.Bytes, Strict)
                ?? throw new InvalidDataException("Observer compiler profile is empty.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Observer compiler profile is invalid JSON.", ex); }
        string expectedOptimizationLevel = configuration == "Debug" ? "debug" : "release";
        if (profile.Defines is null || profile.Features is null ||
            profile.Schema != "circuitweave.roslyn-generator-profile/v3" ||
            profile.AssemblyName != snapshot.AssemblyName || profile.OutputKind != "dll" ||
            profile.OptimizationLevel != expectedOptimizationLevel || !profile.Deterministic || profile.AllowUnsafe ||
            profile.LanguageVersion != "15.0" || profile.DocumentationMode != "parse" ||
            profile.SourceKind != "regular" || profile.SourceEncoding != "utf-8" ||
            profile.NullableMode != "disable" || profile.CheckOverflow || profile.Features.Count != 0 ||
            !profile.Defines.SequenceEqual(snapshot.Defines, StringComparer.Ordinal))
            throw new InvalidDataException("Observer compiler profile differs from the exact captured C# compilation options.");

        static void MatchFiles(IReadOnlyList<CSharpHlsSnapshotFileV1> snapshotFiles,
            IReadOnlyList<RoslynSandboxBlob> observerFiles, string category)
        {
            if (snapshotFiles.Count != observerFiles.Count)
                throw new InvalidDataException("Observer " + category + " count differs from the captured compiler snapshot.");
            Dictionary<string, CSharpHlsSnapshotFileV1> expected = snapshotFiles.ToDictionary(file => file.Path,
                StringComparer.Ordinal);
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (RoslynSandboxBlob blob in observerFiles)
            {
                if (!seen.Add(blob.VirtualPath) || !expected.TryGetValue(blob.VirtualPath, out CSharpHlsSnapshotFileV1? row) ||
                    row.Sha256 != blob.Sha256 || !Convert.FromBase64String(row.Base64).AsSpan().SequenceEqual(blob.Bytes))
                    throw new InvalidDataException("Observer " + category + " bytes or virtual path differ from the frozen compiler snapshot: " + blob.VirtualPath);
            }
        }
        MatchFiles(snapshot.Sources, request.Sources, "source");
        MatchFiles(snapshot.MetadataReferences, request.References, "metadata reference");

        static string ProjectVirtualPath(string sourceRoot, string snapshotPath, string category)
        {
            string relative = snapshotPath[(category.Length + 1)..];
            char separator = sourceRoot.StartsWith("/", StringComparison.Ordinal) ? '/' :
                sourceRoot.Contains('\\') ? '\\' : '/';
            return sourceRoot.TrimEnd('/', '\\') + separator + relative.Replace('/', separator);
        }
        static void MatchGeneratorFiles(IReadOnlyList<CSharpHlsSnapshotFileV1> snapshotFiles,
            IReadOnlyList<RoslynSandboxBlob> observerFiles, string category, string sourceRoot, bool packageAsset = false)
        {
            if (snapshotFiles.Count != observerFiles.Count)
                throw new InvalidDataException("Observer " + category + " count differs from the evaluated project capture.");
            Dictionary<string, CSharpHlsSnapshotFileV1> expected = snapshotFiles.ToDictionary(file => file.Path, StringComparer.Ordinal);
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (RoslynSandboxBlob blob in observerFiles)
            {
                if (!seen.Add(blob.SandboxRelativePath) || !expected.TryGetValue(blob.SandboxRelativePath, out CSharpHlsSnapshotFileV1? row) ||
                    row.Sha256 != blob.Sha256 || !Convert.FromBase64String(row.Base64).AsSpan().SequenceEqual(blob.Bytes))
                    throw new InvalidDataException("Observer " + category + " bytes or sandbox path differ from the project capture: " + blob.SandboxRelativePath);
                string expectedVirtual = packageAsset ? row.Path : ProjectVirtualPath(sourceRoot, row.Path, category);
                StringComparison comparison = !sourceRoot.StartsWith("/", StringComparison.Ordinal) && sourceRoot.Contains(':')
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (!string.Equals(blob.VirtualPath, expectedVirtual, comparison))
                    throw new InvalidDataException("Observer " + category + " virtual path differs from the project capture: " + blob.VirtualPath);
            }
        }
        MatchGeneratorFiles(capturedInputs.Analyzers, request.Analyzers, "analyzers", snapshot.SourceRoot, packageAsset: true);
        MatchGeneratorFiles(capturedInputs.AdditionalFiles, request.AdditionalFiles, "additional", snapshot.SourceRoot);
        MatchGeneratorFiles(capturedInputs.AnalyzerConfigs, request.AnalyzerConfigs, "analyzer-configs", snapshot.SourceRoot);
        MatchGeneratorFiles(capturedInputs.EmbeddedFiles, request.EmbeddedFiles, "embedded", snapshot.SourceRoot);
    }

    public static byte[] SerializeCanonical(CSharpHlsGeneratedSourceManifestV1 manifest)
    {
        Validate(manifest, null, null);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, Strict);
        if (bytes.Length > MaxManifestBytes) throw new InvalidDataException("Generated-source manifest exceeds its byte cap.");
        return bytes;
    }

    public static CSharpHlsGeneratedSourceManifestV1 Read(ReadOnlySpan<byte> bytes,
        string expectedSha256, string expectedInputSnapshotSha256, RoslynGeneratorSandboxRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (bytes.Length is < 1 or > MaxManifestBytes || !Digest(expectedSha256) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("Generated-source manifest size or external SHA-256 is invalid.");
        RejectDuplicateProperties(bytes);
        CSharpHlsGeneratedSourceManifestV1 manifest = JsonSerializer.Deserialize<CSharpHlsGeneratedSourceManifestV1>(bytes, Strict)
            ?? throw new InvalidDataException("Generated-source manifest is empty.");
        Validate(manifest, expectedInputSnapshotSha256, request);
        if (!SerializeCanonical(manifest).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Generated-source manifest is not canonical JSON.");
        return manifest;
    }

    private static void Validate(CSharpHlsGeneratedSourceManifestV1 manifest,
        string? expectedInputSnapshotSha256, RoslynGeneratorSandboxRequest? request)
    {
        if (manifest is null || manifest.Schema != SchemaId || !Digest(manifest.InputSnapshotSha256) ||
            !Digest(manifest.SandboxRequestSha256) || manifest.Evidence != "StructuralOnly" ||
            manifest.Execution != "NotEstablished" || manifest.Sources is null || manifest.Sources.Count > MaxSources ||
            (expectedInputSnapshotSha256 is not null && manifest.InputSnapshotSha256 != expectedInputSnapshotSha256.ToLowerInvariant()) ||
            (request is not null && manifest.SandboxRequestSha256 != request.RequestDigest))
            throw new InvalidDataException("Generated-source manifest schema, snapshot, request or evidence state is invalid.");
        long totalBytes = 0;
        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        string? previous = null;
        foreach (CSharpHlsGeneratedSourceEntryV1 source in manifest.Sources)
        {
            if (source is null || !SafeGeneratedPath(source.Path) ||
                !RoslynSandboxPath.IsValidHintName(source.HintName) ||
                source.GeneratorTypeIdentity is not { Length: > 0 and <= 1024 } || source.GeneratorTypeIdentity.Any(char.IsControl) ||
                !RoslynSandboxPath.IsValid(source.AnalyzerPath) || !Digest(source.AnalyzerSha256) || !Digest(source.Sha256) ||
                !paths.Add(source.Path) || (previous is not null && StringComparer.Ordinal.Compare(previous, source.Path) >= 0))
                throw new InvalidDataException("Generated-source manifest entry identity, path or ordering is invalid.");
            previous = source.Path;
            byte[] content;
            try { content = Convert.FromBase64String(source.Base64); }
            catch (FormatException ex) { throw new InvalidDataException("Generated-source bytes are malformed base64.", ex); }
            if (content.Length is < 1 or > MaxSourceBytes || Sha(content) != source.Sha256 ||
                !string.Equals(source.Path, "generated/" + source.AnalyzerSha256[..16] + "/" +
                    Sha(Encoding.UTF8.GetBytes(source.GeneratorTypeIdentity))[..16] + "/" + source.HintName,
                    StringComparison.Ordinal))
                throw new InvalidDataException("Generated-source bytes or deterministic path do not match their pins.");
            try { _ = new UTF8Encoding(false, true).GetString(content); }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("Generated-source bytes are not strict UTF-8.", ex); }
            totalBytes += content.Length;
            if (totalBytes > MaxTotalSourceBytes) throw new InvalidDataException("Generated-source aggregate byte cap exceeded.");
            if (request is not null && !request.Analyzers.Any(analyzer => analyzer.SandboxRelativePath == source.AnalyzerPath &&
                analyzer.Sha256 == source.AnalyzerSha256))
                throw new InvalidDataException("Generated-source analyzer lineage is absent from the frozen observer request.");
        }
    }

    private static void RejectDuplicateProperties(ReadOnlySpan<byte> bytes)
    {
        Utf8JsonReader reader = new(bytes, new JsonReaderOptions { MaxDepth = 12 });
        Stack<HashSet<string>> scopes = new();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.StartObject) scopes.Push(new(StringComparer.Ordinal));
            else if (reader.TokenType == JsonTokenType.EndObject) scopes.Pop();
            else if (reader.TokenType == JsonTokenType.PropertyName &&
                (scopes.Count == 0 || !scopes.Peek().Add(reader.GetString()!)))
                throw new InvalidDataException("Generated-source manifest contains duplicate JSON properties.");
        }
    }

    private static bool SafeGeneratedPath(string? path) => path is { Length: > 0 and <= 4096 } &&
        path.StartsWith("generated/", StringComparison.Ordinal) && RoslynSandboxPath.IsValid(path);
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

internal static class RoslynSandboxPath
{
    public static bool IsValid(string? path) => path is { Length: > 0 and <= 1024 } &&
        !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') && !path.Any(char.IsControl) &&
        path.Split('/').All(part => part.Length is > 0 and <= 255 && part is not ("." or "..") &&
            !part.EndsWith(' ') && !part.EndsWith('.'));
    public static bool IsValidHintName(string? value) => IsValid(value) && !value!.Contains(':');
}
