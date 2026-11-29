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
        RoslynGeneratorSandboxRequest request = RoslynGeneratorSandboxRequestJsonV2.Read(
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

    public CSharpHlsGeneratorObservationV1 ToObservation() =>
        new(InputSnapshotSha256, SandboxRequestSha256, Sources.Count, Evidence, Execution);

    /// <summary>Attaches a snapshot-matched root-compilation observer manifest without claiming worker execution proof.</summary>
    public CSharpHlsSnapshotV1 AttachToSnapshot(CSharpHlsSnapshotV1 snapshot, string configuration,
        HwToolchainIdentity toolchain, RoslynGeneratorSandboxRequest request,
        RoslynGeneratorExecutionAttestationV1? hostAttestation = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (configuration is not ("ExplicitFilesOnly" or "Debug" or "Release"))
            throw new ArgumentException("An explicit supported capture configuration is required.", nameof(configuration));
        ArgumentNullException.ThrowIfNull(toolchain);
        ArgumentNullException.ThrowIfNull(request);
        if (snapshot.GeneratedSources is { Count: > 0 } || snapshot.GeneratorObservation is not null)
            throw new InvalidDataException("Generated-source observer attachment requires an unobserved root snapshot.");
        if (snapshot.Sources is null || snapshot.MetadataReferences is null)
            throw new InvalidDataException("A generated-source manifest and complete pre-generator compiler snapshot are required.");

        PinnedRoslynCandidateInputs pinned = ToPinnedCompilation(snapshot, configuration);
        string inputDigest = pinned.ComputeInputsDigest(toolchain);
        PinnedRoslynProjectGraphCompilationV1 compiledGraph = pinned.CompileProjectGraph();
        List<CSharpHlsSnapshotFileV1> observerReferences = snapshot.MetadataReferences.ToList();
        AddProjectReferenceImages(compiledGraph, observerReferences);
        ValidateObserverCompilationIdentity(snapshot with { MetadataReferences = observerReferences }, configuration, request);
        Validate(this, inputDigest, request);
        ValidateAttestation(hostAttestation, inputDigest, request);

        HashSet<string> existingPaths = snapshot.Sources.Select(file => file.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Sources.Any(source => !existingPaths.Add(source.Path)))
            throw new InvalidDataException("Generated-source output path collides with a captured compiler source.");
        // The pre-generator input digest is order-sensitive. Preserve the exact captured
        // source order and append generated rows in their already-canonical manifest order.
        CSharpHlsSnapshotFileV1[] combined = snapshot.Sources.Concat(ToSnapshotFiles()).ToArray();
        CSharpHlsSnapshotV1 attached = snapshot with
        {
            Sources = combined, GeneratedSources = ToSnapshotEntries(),
            GeneratorObservation = Sources.Count == 0 || hostAttestation is not null ? ToObservation() : null,
            GeneratorAttestation = hostAttestation
        };
        ValidateAttachedSnapshotBounds(attached);
        return attached;

        static PinnedRoslynCandidateInputs ToPinnedCompilation(CSharpHlsSnapshotV1 captured,
            string capturedConfiguration)
        {
            CSharpHlsProjectGeneratorSandboxRequestFactoryV1.RequireObservedProjectGenerators(
                captured.ProjectReferences ?? []);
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

            string? generatorInputsDigest = captured.GeneratorInputs is null ? null :
                captured.GeneratorInputs.AnalyzerDependencies is null
                    ? CSharpHlsRequestReaderV2.ValidateGeneratorInputs(captured.GeneratorInputs)
                    : CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(captured.GeneratorInputs);
            PinnedRoslynGeneratedSourceV1[] rootGenerated = (captured.GeneratedSources ?? []).Select(row =>
                new PinnedRoslynGeneratedSourceV1(row.Path, row.HintName, row.GeneratorTypeIdentity,
                    row.AnalyzerPath, row.AnalyzerSha256, row.Sha256, row.InputSnapshotSha256,
                    row.SandboxRequestSha256, row.Evidence, row.Execution)).ToArray();
            PinnedRoslynGeneratorObservationV1? rootObservation = captured.GeneratorObservation is null ? null :
                new(captured.GeneratorObservation.InputSnapshotSha256, captured.GeneratorObservation.SandboxRequestSha256,
                    captured.GeneratorObservation.GeneratedSourceCount, captured.GeneratorObservation.Evidence,
                    captured.GeneratorObservation.Execution);
            return new PinnedRoslynCandidateInputs(captured.PrimarySourcePath, captured.AssemblyName,
                captured.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                captured.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                captured.Defines, capturedConfiguration, captured.TargetFramework, captured.ProjectSha256,
                captured.Coverage, captured.CompileItemMode,
                (captured.ProjectReferences ?? []).Select(PinNode).ToArray(), rootGenerated,
                generatorInputsDigest, rootObservation,
                captured.NullableMode ?? "disable", captured.ImplicitUsingsMode ?? "disable",
                captured.LanguageVersion, captured.OutputType);
        }

        static void AddProjectReferenceImages(PinnedRoslynProjectGraphCompilationV1 graph,
            List<CSharpHlsSnapshotFileV1> references)
        {
            foreach (RoslynProjectCompilationNode emitted in graph.Nodes
                .Where(node => node.ProjectId != "$root").OrderBy(node => node.ProjectId, StringComparer.Ordinal))
            {
                byte[] image = emitted.MetadataImage is { } imageMemory ? imageMemory.ToArray() : throw new InvalidDataException(
                    "Pinned ProjectReference did not produce an emitted metadata image: " + emitted.ProjectId);
                references.Add(new("project-references/" + emitted.ProjectId + ".dll",
                    Sha(image), Convert.ToBase64String(image)));
            }
        }
    }

    /// <summary>Attaches an observer manifest to one selected project node and its emitted dependency closure.</summary>
    public CSharpHlsSnapshotV1 AttachToProjectNode(CSharpHlsSnapshotV1 graph, string projectId,
        HwToolchainIdentity toolchain, RoslynGeneratorSandboxRequest request,
        RoslynGeneratorExecutionAttestationV1? hostAttestation = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (string.IsNullOrWhiteSpace(projectId))
            throw new ArgumentException("A stable project node ID is required.", nameof(projectId));
        CSharpHlsProjectNodeSnapshotV1? selected = null;
        void Find(IEnumerable<CSharpHlsProjectNodeSnapshotV1> nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes)
            {
                if (node.ProjectId == projectId)
                {
                    if (selected is not null) throw new InvalidDataException("Project node ID is ambiguous in the captured graph.");
                    selected = node;
                }
                Find(node.ProjectReferences);
            }
        }
        Find(graph.ProjectReferences ?? []);
        CSharpHlsProjectNodeSnapshotV1 target = selected ??
            throw new InvalidDataException("Project node ID does not exist in the captured graph.");
        if (target.GeneratedSources is { Count: > 0 } || target.GeneratorObservation is not null)
            throw new InvalidDataException("Selected project node already has generated-source observations.");
        CSharpHlsProjectGeneratorSandboxRequestFactoryV1.RequireObservedProjectGenerators(target.ProjectReferences);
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
            return new(node.ProjectId, node.AssemblyName,
                node.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
                    Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                node.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
                    Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
                node.Defines, node.ProjectReferences.Select(PinNode).ToArray(), node.ProjectSha256,
                node.TargetFramework, node.Configuration, generated, generatorDigest, node.CompileItemMode,
                node.GeneratorObservation is null ? null : new PinnedRoslynGeneratorObservationV1(
                    node.GeneratorObservation.InputSnapshotSha256, node.GeneratorObservation.SandboxRequestSha256,
                    node.GeneratorObservation.GeneratedSourceCount, node.GeneratorObservation.Evidence,
                    node.GeneratorObservation.Execution));
        }
        PinnedRoslynCandidateInputs pinned = new(target.Sources[0].Path, target.AssemblyName,
            target.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
            target.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
            target.Defines, target.Configuration, target.TargetFramework, target.ProjectSha256,
            "ProjectEvaluated", target.CompileItemMode, target.ProjectReferences.Select(PinNode).ToArray(),
            generatorInputsDigest: target.GeneratorInputs is null ? null :
                target.GeneratorInputs.AnalyzerDependencies is null
                    ? CSharpHlsRequestReaderV2.ValidateGeneratorInputs(target.GeneratorInputs)
                    : CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(target.GeneratorInputs));
        string inputDigest = pinned.ComputeInputsDigest(toolchain);
        PinnedRoslynProjectGraphCompilationV1 emittedGraph = pinned.CompileProjectGraph();
        List<CSharpHlsSnapshotFileV1> observerReferences = target.MetadataReferences.ToList();
        foreach (RoslynProjectCompilationNode emitted in emittedGraph.Nodes
            .Where(node => node.ProjectId != "$root").OrderBy(node => node.ProjectId, StringComparer.Ordinal))
        {
            byte[] image = emitted.MetadataImage is { } imageMemory ? imageMemory.ToArray() : throw new InvalidDataException(
                "Pinned ProjectReference did not produce an emitted metadata image: " + emitted.ProjectId);
            observerReferences.Add(new("project-references/" + emitted.ProjectId + ".dll",
                Sha(image), Convert.ToBase64String(image)));
        }
        CSharpHlsSnapshotV1 leaf = new("ProjectEvaluated", target.AssemblyName,
            target.Sources[0].Path, target.Sources, observerReferences, target.Defines,
            target.SourceRoot, target.TargetFramework, target.ProjectSha256, target.CompileItemMode,
            [], null, target.GeneratorInputs, NullableMode: target.NullableMode,
            ImplicitUsingsMode: target.ImplicitUsingsMode, LanguageVersion: target.LanguageVersion,
            OutputType: target.OutputType);
        ValidateObserverCompilationIdentity(leaf, target.Configuration, request);
        Validate(this, inputDigest, request);
        ValidateAttestation(hostAttestation, inputDigest, request);
        HashSet<string> existingPaths = target.Sources.Select(file => file.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Sources.Any(source => !existingPaths.Add(source.Path)))
            throw new InvalidDataException("Generated-source output path collides with a captured compiler source.");
        CSharpHlsSnapshotV1 attached = leaf with
        {
            // Keep the project's captured compiler input order stable across attach.
            Sources = target.Sources.Concat(ToSnapshotFiles()).ToArray(),
            GeneratedSources = ToSnapshotEntries(),
            GeneratorObservation = Sources.Count == 0 || hostAttestation is not null ? ToObservation() : null,
            GeneratorAttestation = hostAttestation
        };

        int matches = 0;
        IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> Replace(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> nodes) =>
            nodes.Select(node =>
            {
                IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> children = Replace(node.ProjectReferences);
                if (node.ProjectId != projectId) return node with { ProjectReferences = children };
                matches++;
                return node with { Sources = attached.Sources, GeneratedSources = attached.GeneratedSources,
                    GeneratorObservation = attached.GeneratorObservation,
                    GeneratorAttestation = attached.GeneratorAttestation,
                    ProjectReferences = children };
            }).ToArray();
        IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> replaced = Replace(graph.ProjectReferences ?? []);
        if (matches != 1) throw new InvalidDataException("Project node attachment did not resolve exactly one node.");
        CSharpHlsSnapshotV1 attachedGraph = graph with { ProjectReferences = replaced };
        ValidateAttachedSnapshotBounds(attachedGraph);
        return attachedGraph;
    }

    private static void ValidateAttachedSnapshotBounds(CSharpHlsSnapshotV1 snapshot)
    {
        long sourceBytes = 0, metadataBytes = 0, generatorBytes = 0;
        int sourceFiles = 0, metadataFiles = 0, generatorFiles = 0, nodes = 0;
        void AddFiles(IReadOnlyList<CSharpHlsSnapshotFileV1> rows, bool source)
        {
            if (rows is null) throw new InvalidDataException("Attached project graph contains a missing file category.");
            foreach (CSharpHlsSnapshotFileV1 row in rows)
            {
                byte[] bytes;
                try { bytes = Convert.FromBase64String(row.Base64); }
                catch (FormatException ex) { throw new InvalidDataException("Attached project graph contains invalid base64.", ex); }
                if (!Digest(row.Sha256) || Sha(bytes) != row.Sha256 || bytes.Length is < 1 or > 32 * 1024 * 1024 ||
                    (source && bytes.Length > 2 * 1024 * 1024))
                    throw new InvalidDataException("Attached project graph file bytes exceed bounds or fail their SHA pin: " + row.Path);
                if (source) { sourceFiles++; sourceBytes += bytes.Length; }
                else { metadataFiles++; metadataBytes += bytes.Length; }
            }
        }
        void AddGeneratorInputs(CSharpHlsGeneratorInputCaptureV1? inputs)
        {
            if (inputs is null) return;
            if (inputs.AnalyzerDependencies is null)
                _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputs(inputs);
            else
                _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(inputs);
            CSharpHlsSnapshotFileV1[] files = inputs.Analyzers.Concat(inputs.AdditionalFiles)
                .Concat(inputs.AnalyzerConfigs).Concat(inputs.EmbeddedFiles)
                .Concat(inputs.AnalyzerDependencies ?? []).ToArray();
            generatorFiles += files.Length;
            generatorBytes += files.Sum(file => (long)Convert.FromBase64String(file.Base64).Length);
        }
        void Visit(IReadOnlyList<CSharpHlsSnapshotFileV1> sources,
            IReadOnlyList<CSharpHlsSnapshotFileV1> metadata, CSharpHlsGeneratorInputCaptureV1? generatorInputs,
            IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> children)
        {
            nodes++;
            AddFiles(sources, source: true);
            AddFiles(metadata, source: false);
            AddGeneratorInputs(generatorInputs);
            foreach (CSharpHlsProjectNodeSnapshotV1 child in children)
                Visit(child.Sources, child.MetadataReferences, child.GeneratorInputs, child.ProjectReferences);
        }
        Visit(snapshot.Sources, snapshot.MetadataReferences, snapshot.GeneratorInputs, snapshot.ProjectReferences ?? []);
        if (nodes > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes || sourceFiles > 2048 ||
            metadataFiles > 2048 || sourceBytes > MaxTotalSourceBytes || metadataBytes > 128L * 1024 * 1024 ||
            generatorFiles > 8192 || generatorBytes > 64L * 1024 * 1024)
            throw new InvalidDataException("Generated-source attachment exceeds the captured project graph file or byte bounds.");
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
            profile.AssemblyName != snapshot.AssemblyName || profile.OutputKind != (snapshot.OutputType == "Exe" ? "exe" : "dll") ||
            profile.OptimizationLevel != expectedOptimizationLevel || !profile.Deterministic || profile.AllowUnsafe ||
            profile.LanguageVersion != (snapshot.LanguageVersion ?? "15.0") || profile.DocumentationMode != "parse" ||
            profile.SourceKind != "regular" || profile.SourceEncoding != "utf-8" ||
            profile.NullableMode != "disable" || profile.CheckOverflow || profile.Features.Count != 0 ||
            !profile.Defines.SequenceEqual(snapshot.Defines, StringComparer.Ordinal))
            throw new InvalidDataException("Observer compiler profile differs from the exact captured C# compilation options.");

        static void MatchFiles(IReadOnlyList<CSharpHlsSnapshotFileV1> snapshotFiles,
            IReadOnlyList<RoslynSandboxBlob> observerFiles, string category,
            Func<string, string>? expectedVirtualPath = null)
        {
            if (snapshotFiles.Count != observerFiles.Count)
                throw new InvalidDataException("Observer " + category + " count differs from the captured compiler snapshot.");
            StringComparer pathComparer = StringComparer.OrdinalIgnoreCase;
            Dictionary<string, CSharpHlsSnapshotFileV1> expected = new(pathComparer);
            foreach (CSharpHlsSnapshotFileV1 file in snapshotFiles)
            {
                expected[file.Path] = file;
                if (expectedVirtualPath is not null)
                    expected[expectedVirtualPath(file.Path)] = file;
            }
            HashSet<string> seen = new(pathComparer);
            foreach (RoslynSandboxBlob blob in observerFiles)
            {
                if (!seen.Add(blob.VirtualPath) || !expected.TryGetValue(blob.VirtualPath, out CSharpHlsSnapshotFileV1? row) ||
                    row.Sha256 != blob.Sha256 || !Convert.FromBase64String(row.Base64).AsSpan().SequenceEqual(blob.Bytes))
                    throw new InvalidDataException("Observer " + category + " bytes or virtual path differ from the frozen compiler snapshot: " + blob.VirtualPath);
            }
        }
        MatchFiles(snapshot.Sources, request.Sources, "source",
            path => ProjectVirtualPath(snapshot.SourceRoot, "sources/" + path, "sources"));
        MatchFiles(snapshot.MetadataReferences, request.References, "metadata reference",
            path => "references/" + path);
        CSharpHlsSnapshotFileV1[] packageReferences = snapshot.MetadataReferences
            .Where(file => file.Path.StartsWith("refs/packages/", StringComparison.Ordinal))
            .OrderBy(file => file.Path, StringComparer.Ordinal).ToArray();
        List<(string Path, string Sha256, string Base64)> expectedDependencies = packageReferences
            .Select(row => ("analyzer-dependencies/" + row.Path["refs/".Length..], row.Sha256, row.Base64)).ToList();
        if (capturedInputs.AnalyzerDependencies is { } capturedDependencies)
            expectedDependencies.AddRange(capturedDependencies.Select(row => (row.Path, row.Sha256, row.Base64)));
        expectedDependencies = expectedDependencies.OrderBy(row => row.Path, StringComparer.Ordinal).ToList();
        if (expectedDependencies.Count != request.AnalyzerDependencies.Length)
            throw new InvalidDataException("Observer analyzer dependency count differs from the captured analyzer and package dependency closure.");
        for (int i = 0; i < expectedDependencies.Count; i++)
        {
            (string expectedPath, string expectedSha, string expectedBase64) = expectedDependencies[i];
            RoslynSandboxBlob dependency = request.AnalyzerDependencies[i];
            if (dependency.SandboxRelativePath != expectedPath || dependency.Sha256 != expectedSha ||
                !Convert.FromBase64String(expectedBase64).AsSpan().SequenceEqual(dependency.Bytes))
                throw new InvalidDataException("Observer analyzer dependency bytes or path differ from the captured package compile reference: " + dependency.SandboxRelativePath);
        }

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

    private void ValidateAttestation(RoslynGeneratorExecutionAttestationV1? attestation,
        string inputDigest, RoslynGeneratorSandboxRequest request)
    {
        if (attestation is null) return;
        if (attestation.Schema != RoslynGeneratorExecutionAttestationV1Codec.Schema ||
            !Digest(attestation.RequestDocumentSha256) || attestation.RequestDigest != request.RequestDigest ||
            attestation.InputSnapshotSha256 != inputDigest ||
            attestation.ManifestSha256 != Sha(SerializeCanonical(this)) ||
            attestation.GeneratedSourceCount != Sources.Count ||
            !Digest(attestation.HostBudgetAttestationSha256) ||
            !Digest(attestation.IsolationReceiptSha256) ||
            attestation.SignatureBase64 is not { Length: >= 80 and <= 256 })
            throw new InvalidDataException("Signed generator attestation does not bind this manifest, request, snapshot or output count.");
    }

    private static void Validate(CSharpHlsGeneratedSourceManifestV1 manifest,
        string? expectedInputSnapshotSha256, RoslynGeneratorSandboxRequest? request)
    {
        if (manifest is null || manifest.Schema != SchemaId || !Digest(manifest.InputSnapshotSha256) ||
            !Digest(manifest.SandboxRequestSha256) || manifest.Evidence != "StructuralOnly" ||
            manifest.Execution != "NotEstablished" || manifest.Sources is null || manifest.Sources.Count > MaxSources ||
            (expectedInputSnapshotSha256 is not null && manifest.InputSnapshotSha256 != expectedInputSnapshotSha256.ToLowerInvariant()) ||
            (request is not null && manifest.SandboxRequestSha256 != request.RequestDigest))
            throw new InvalidDataException("Generated-source manifest schema, snapshot, request or evidence state is invalid. " +
                "Expected input snapshot=" + (expectedInputSnapshotSha256 ?? "<not-pinned>") + "; actual=" +
                (manifest?.InputSnapshotSha256 ?? "<missing>"));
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
