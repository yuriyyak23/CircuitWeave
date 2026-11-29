using System.Security.Cryptography;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsProjectCaptureResultV1(string SchemaVersion, string Status,
    string Coverage, string TargetFramework, string Configuration, string SdkVersion, string ProjectSha256,
    CSharpHlsSnapshotV1 Snapshot);

/// <summary>Strict SDK profile with statically allowlisted project shape and pinned out-of-process evaluation.</summary>
public static class CSharpHlsProjectCaptureV1
{
    public const string Schema = "circuitweave.csharp-hls-sdk-project-capture/v1";
    public const string SchemaWithHostAttestation = "circuitweave.csharp-hls-sdk-project-capture/v2";
    public const string SdkGeneratedSourcePrefix = "sdk-generated/";
    private const int MaxProjectBytes = 2 * 1024 * 1024;
    // Studio's captured-source reader caps each displayed source at 2 MiB.
    private const int MaxSourceFileBytes = 2 * 1024 * 1024;
    private const int MaxSourceBytes = 16 * 1024 * 1024;
    private const int MaxReferenceBytes = 128 * 1024 * 1024;
    private const int MaxFiles = 2048;
    private static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static CSharpHlsProjectCaptureResultV1 Capture(string projectPath,
        string targetFramework, string configuration, string referencePackPath, string sdkVersion,
        string? pinnedDotnetRoot = null)
    {
        string dotnetRoot = string.IsNullOrWhiteSpace(pinnedDotnetRoot)
            ? CSharpHlsMsBuildEvaluatorV1.DotnetRoot : Path.GetFullPath(pinnedDotnetRoot);
        if (!Path.IsPathFullyQualified(dotnetRoot) || !Directory.Exists(dotnetRoot))
            throw new InvalidDataException("Pinned .NET SDK root must be an existing absolute directory.");
        HashSet<string> activeProjects = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        HashSet<string> capturedProjects = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        return CaptureGraph(projectPath, targetFramework, configuration, referencePackPath, sdkVersion,
            activeProjects, capturedProjects, null, 0, dotnetRoot);
    }

    private static CSharpHlsProjectCaptureResultV1 CaptureGraph(string projectPath,
        string targetFramework, string configuration, string referencePackPath, string sdkVersion,
        HashSet<string> activeProjects, HashSet<string> capturedProjects, string? graphRoot, int depth,
        string dotnetRoot)
    {
        string canonicalProjectPath = Path.GetFullPath(projectPath);
        if (depth > CSharpHlsRequestReaderV2.MaxProjectGraphDepth ||
            capturedProjects.Count >= RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes ||
            !activeProjects.Add(canonicalProjectPath) ||
            !capturedProjects.Add(canonicalProjectPath))
            throw new InvalidDataException("ProjectReference graph contains a cycle/duplicate node or exceeds the bounded JSON depth.");
        try
        {
            CSharpHlsProjectCaptureResultV1 result = CaptureSingle(canonicalProjectPath, targetFramework, configuration, referencePackPath,
                sdkVersion, activeProjects, capturedProjects,
                graphRoot ?? Path.GetDirectoryName(canonicalProjectPath)!, depth, dotnetRoot);
            if (depth == 0) ValidateGraphAggregate(result.Snapshot);
            return result;
        }
        finally { activeProjects.Remove(canonicalProjectPath); }
    }

    private static CSharpHlsProjectCaptureResultV1 CaptureSingle(string projectPath,
        string targetFramework, string configuration, string referencePackPath, string sdkVersion,
        HashSet<string> activeProjects, HashSet<string> capturedProjects, string graphRoot, int depth,
        string dotnetRoot)
    {
        string project = Path.GetFullPath(projectPath);
        string projectRoot = Path.GetDirectoryName(project) ?? throw new InvalidDataException("Project has no directory.");
        string referencePack = Path.GetFullPath(referencePackPath);
        string referencePackVersion = targetFramework switch
        {
            "net10.0" => "10.0.15",
            "net11.0" => "11.0.0",
            _ => ""
        };
        string expectedReferencePack = Path.Combine(dotnetRoot,
            "packs", "Microsoft.NETCore.App.Ref", referencePackVersion, "ref", targetFramework);
        if (!Path.IsPathFullyQualified(projectPath) || !Path.IsPathFullyQualified(referencePackPath) ||
            string.IsNullOrWhiteSpace(sdkVersion) ||
            !File.Exists(project) || !Directory.Exists(referencePack) ||
            !string.Equals(referencePack, expectedReferencePack,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            string.IsNullOrEmpty(referencePackVersion) || configuration is not ("Debug" or "Release"))
            throw new InvalidDataException("Supported capture requires an absolute SDK project, matching pinned net10.0/10.0.15 or net11.0/11.0.0 reference pack and Debug or Release configuration.");
        EnsureNoReparse(project);
        EnsureNoReparse(referencePack);
        RejectDirectoryBuildOverrides(projectRoot);

        FileInfo projectInfo = new(project);
        if (projectInfo.Length is < 1 or > MaxProjectBytes) throw new InvalidDataException("Project file exceeds the 2 MiB cap.");
        byte[] projectBytes = File.ReadAllBytes(project);
        if (projectBytes.Length != projectInfo.Length)
            throw new InvalidDataException("Project changed while its bytes were captured.");
        string projectSha256 = Sha(projectBytes);
        void VerifyProjectPin()
        {
            EnsureNoReparse(project);
            FileInfo current = new(project);
            if (!current.Exists || current.Length != projectBytes.Length || current.Length > MaxProjectBytes)
                throw new InvalidDataException("Project changed during bounded SDK capture.");
            byte[] currentBytes = File.ReadAllBytes(project);
            if (currentBytes.Length != projectBytes.Length || Sha(currentBytes) != projectSha256)
                throw new InvalidDataException("Project SHA-256 changed during bounded SDK capture.");
        }
        using XmlReader xml = XmlReader.Create(new MemoryStream(projectBytes), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxProjectBytes,
            IgnoreComments = true, IgnoreWhitespace = true
        });
        XDocument document = XDocument.Load(xml, LoadOptions.SetLineInfo);
        XElement root = document.Root ?? throw new InvalidDataException("Project XML has no root element.");
        if (root.Name.LocalName != "Project" || root.Attributes().Any(a => a.Name.LocalName != "Sdk") ||
            root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk")
            throw new InvalidDataException("Only plain Microsoft.NET.Sdk projects are supported.");

        Dictionary<string, string> properties = new(StringComparer.Ordinal);
        List<XElement> compileItems = [];
        List<XElement> additionalFileItems = [];
        List<XElement> embeddedFileItems = [];
        List<XElement> analyzerItems = [];
        List<XElement> fileReferences = [];
        List<XElement> projectReferences = [];
        List<XElement> packageReferences = [];
        foreach (XElement child in root.Elements())
        {
            if (child.Name.LocalName == "PropertyGroup")
            {
                if (child.Attribute("Condition") is not null || child.Attributes().Any())
                    throw new InvalidDataException("Conditional or attributed PropertyGroups are not supported.");
                foreach (XElement property in child.Elements())
                {
                    string name = property.Name.LocalName;
                    if (property.Attribute("Condition") is not null || property.Attributes().Any() || property.HasElements ||
                        property.Value.Contains('$') || property.Value.Contains('%') || !AllowedProperties.Contains(name) ||
                        !properties.TryAdd(name, property.Value.Trim()))
                        throw new InvalidDataException("Unsupported, conditional or duplicate project property: " + name);
                }
            }
            else if (child.Name.LocalName == "ItemGroup")
            {
                if (child.Attribute("Condition") is not null || child.Attributes().Any())
                    throw new InvalidDataException("Conditional or attributed ItemGroups are not supported.");
                foreach (XElement item in child.Elements())
                {
                    if (item.Name.LocalName == "Compile" && item.Attributes().Count() == 1 &&
                        item.Attribute("Include") is not null && !item.HasElements && item.Value.Length == 0)
                        compileItems.Add(item);
                    else if (item.Name.LocalName == "AdditionalFiles" && item.Attributes().Count() == 1 &&
                        item.Attribute("Include") is not null && !item.HasElements && item.Value.Length == 0)
                        additionalFileItems.Add(item);
                    else if (item.Name.LocalName == "EmbeddedFiles" && item.Attributes().Count() == 1 &&
                        item.Attribute("Include") is not null && !item.HasElements && item.Value.Length == 0)
                        embeddedFileItems.Add(item);
                    else if (item.Name.LocalName == "Analyzer" && item.Attributes().Count() == 1 &&
                        item.Attribute("Include") is not null && !item.HasElements && item.Value.Length == 0)
                        analyzerItems.Add(item);
                    else if (item.Name.LocalName == "Reference" && item.Attributes().Count() == 1 &&
                        item.Attribute("Include") is not null && item.Elements().Count() == 1 &&
                        item.Elements().Single().Name.LocalName == "HintPath" &&
                        !item.Elements().Single().HasElements && !item.Elements().Single().Attributes().Any())
                        fileReferences.Add(item);
                    else if (item.Name.LocalName == "ProjectReference" && item.Attributes().Count() == 1 &&
                        item.Attribute("Include") is not null && !item.HasElements && item.Value.Length == 0)
                        projectReferences.Add(item);
                    else if (item.Name.LocalName == "PackageReference" && item.Attributes().Count() == 2 &&
                        item.Attribute("Include") is not null && item.Attribute("Version") is not null &&
                        !item.HasElements && item.Value.Length == 0)
                        packageReferences.Add(item);
                    else
                        throw ProjectLocationError(project, item, "Unsupported project item: " + item.Name.LocalName +
                            ". Only unconditional Compile, Analyzer, AdditionalFiles and EmbeddedFiles Include paths, file-backed Reference HintPath items, exact-version PackageReference items and bounded ProjectReference Include paths are supported.");
                }
            }
            else
                throw new InvalidDataException("Unsupported project construct: " + child.Name.LocalName);
        }

        Require(properties, "TargetFramework", targetFramework);
        // The pinned SDK resolves an omitted LangVersion deterministically. Accept
        // that SDK default only when isolated evaluation confirms 15.0; an explicit
        // project value must still match the supported language.
        if (properties.TryGetValue("LangVersion", out string? configuredLanguageVersion) &&
            configuredLanguageVersion != "15.0")
            throw new InvalidDataException("LangVersion must be omitted or explicitly set to 15.0.");
        // Microsoft.NET.Sdk defaults Compile discovery to enabled. The isolated
        // evaluation below remains authoritative and must resolve to this value.
        string defaultCompileItems = properties.GetValueOrDefault("EnableDefaultCompileItems", "true");
        if (defaultCompileItems is not ("true" or "false"))
            throw new InvalidDataException("EnableDefaultCompileItems must be true or false.");
        string implicitUsings = properties.GetValueOrDefault("ImplicitUsings", string.Empty);
        if (implicitUsings is not ("" or "disable"))
            throw new InvalidDataException("ImplicitUsings must be disabled by the pinned SDK default or explicitly set to disable.");
        string nullable = properties.GetValueOrDefault("Nullable", string.Empty);
        if (nullable is not ("" or "disable"))
            throw new InvalidDataException("Nullable must be disabled by the pinned SDK default or explicitly set to disable.");
        string outputType = properties.GetValueOrDefault("OutputType", "Library");
        if (outputType != "Library")
            throw new InvalidDataException("OutputType must evaluate to Library.");
        string generateAssemblyInfo = properties.GetValueOrDefault("GenerateAssemblyInfo", "true");
        if (generateAssemblyInfo is not ("true" or "false"))
            throw new InvalidDataException("GenerateAssemblyInfo must evaluate to true or false.");
        string generateTargetFrameworkAttribute = properties.GetValueOrDefault("GenerateTargetFrameworkAttribute", "true");
        if (generateTargetFrameworkAttribute is not ("true" or "false"))
            throw new InvalidDataException("GenerateTargetFrameworkAttribute must evaluate to true or false.");
        string allowUnsafe = properties.GetValueOrDefault("AllowUnsafeBlocks", "false");
        if (allowUnsafe != "false")
            throw new InvalidDataException("AllowUnsafeBlocks must evaluate to false.");
        if (properties.GetValueOrDefault("CheckForOverflowUnderflow", "false") != "false")
            throw new InvalidDataException("Checked arithmetic project mode is outside hwp-scalar-v1.");
        string assemblyName = properties.GetValueOrDefault("AssemblyName") ?? Path.GetFileNameWithoutExtension(project);
        if (assemblyName.Length is < 1 or > 128 || compileItems.Count > MaxFiles ||
            (compileItems.Count == 0 && defaultCompileItems != "true"))
            throw new InvalidDataException("Assembly or Compile item count is outside limits.");

        foreach (XElement item in compileItems)
        {
            string include = item.Attribute("Include")!.Value.Trim();
            if (string.IsNullOrWhiteSpace(include) || include.Contains('*') || include.Contains('?') ||
                Path.IsPathRooted(include) || include.Contains('$') || include.Contains('%'))
                throw new InvalidDataException("Explicit Compile Include must be a relative file path without properties or wildcards: " + include);
        }
        foreach (XElement item in additionalFileItems.Concat(embeddedFileItems).Concat(analyzerItems))
        {
            string include = item.Attribute("Include")!.Value.Trim();
            if (string.IsNullOrWhiteSpace(include) || include.Contains('*') || include.Contains('?') ||
                Path.IsPathRooted(include) || include.Contains('$') || include.Contains('%'))
                throw ProjectLocationError(project, item,
                    item.Name.LocalName + " Include must be a relative file path without properties or wildcards: " + include);
            if (item.Name.LocalName == "Analyzer")
            {
                if (!Path.GetExtension(include).Equals(".dll", StringComparison.OrdinalIgnoreCase))
                    throw ProjectLocationError(project, item, "Project Analyzer Include must be a .dll path: " + include);
                string analyzerPath = Path.GetFullPath(Path.Combine(projectRoot,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                if (!IsUnder(projectRoot, analyzerPath))
                    throw ProjectLocationError(project, item,
                        "Project Analyzer Include must resolve beneath the project root: " + include);
            }
        }
        foreach (XElement item in fileReferences)
        {
            string identity = item.Attribute("Include")!.Value.Trim();
            string hintPath = item.Elements().Single().Value.Trim();
            if (string.IsNullOrWhiteSpace(identity) || identity.Length > 256 || identity.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(hintPath) || hintPath.Contains('*') || hintPath.Contains('?') ||
                Path.IsPathRooted(hintPath) || hintPath.Contains('$') || hintPath.Contains('%'))
                throw new InvalidDataException("Reference Include and HintPath must be explicit bounded values.");
        }
        foreach (XElement item in packageReferences)
        {
            string id = item.Attribute("Include")!.Value.Trim();
            string version = item.Attribute("Version")!.Value.Trim();
            if (!PackageId(id) || !ExactPackageVersion(version))
                throw ProjectLocationError(project, item,
                    "PackageReference Include and Version must be explicit package identity and exact version literals.");
        }

        // Inspect and pin the restored package selection as part of static preflight.
        // Unsupported package assets are refused before any SDK evaluation can contribute
        // Compile items or defines to the captured snapshot.
        PackageMetadataCaptureV1? packageCapture = packageReferences.Count == 0
            ? null
            : CapturePackageMetadataReferences(project, projectRoot, targetFramework, packageReferences, dotnetRoot);

        Dictionary<string, string> expectedProperties = new(StringComparer.Ordinal)
        {
            ["TargetFramework"] = targetFramework,
            ["Configuration"] = configuration,
            ["AssemblyName"] = assemblyName,
            ["LangVersion"] = "15.0",
            ["EnableDefaultCompileItems"] = defaultCompileItems,
            ["ImplicitUsings"] = implicitUsings,
            ["Nullable"] = nullable,
            ["OutputType"] = outputType,
            ["GenerateAssemblyInfo"] = generateAssemblyInfo,
            ["GenerateTargetFrameworkAttribute"] = generateTargetFrameworkAttribute,
            ["AllowUnsafeBlocks"] = allowUnsafe,
            ["CheckForOverflowUnderflow"] = "false"
        };
        VerifyProjectPin();
        CSharpHlsMsBuildEvaluationV1 initialEvaluation = CSharpHlsMsBuildEvaluatorV1.Evaluate(project,
            targetFramework, configuration, sdkVersion, null, null, null, null, null, expectedProperties, dotnetRoot);
        VerifyProjectPin();
        if (initialEvaluation.CompileFiles.Count is < 1 or > MaxFiles)
            throw new InvalidDataException("Pinned SDK Compile item count is outside limits.");

        List<CSharpHlsSnapshotFileV1> sources = [];
        List<(string Path, string Sha256)> capturedFilePins = [];
        HashSet<string> sourceNames = new(StringComparer.OrdinalIgnoreCase);
        long sourceTotal = 0;
        foreach (string evaluatedPath in initialEvaluation.CompileFiles)
        {
            string fullPath = Path.GetFullPath(evaluatedPath);
            if (!IsUnder(projectRoot, fullPath) || Path.GetExtension(fullPath) != ".cs")
                throw new InvalidDataException("Evaluated Compile source escapes the project root or is not a .cs file: " + evaluatedPath);
            EnsureNoReparse(fullPath);
            string relative = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
            if (!SafeRelative(relative) || !sourceNames.Add(relative))
                throw new InvalidDataException("Unsafe or duplicate Compile path: " + relative);
            FileInfo info = new(fullPath);
            if (!info.Exists || info.Length is < 1 or > MaxSourceFileBytes)
                throw new InvalidDataException("Missing, empty or oversized Compile source: " + relative);
            byte[] bytes = File.ReadAllBytes(fullPath);
            sourceTotal += bytes.Length;
            if (bytes.Length != info.Length || sourceTotal > MaxSourceBytes)
                throw new InvalidDataException("Compile source changed during capture or total source bytes exceed 16 MiB.");
            _ = new UTF8Encoding(false, true).GetString(bytes);
            sources.Add(new(relative, Sha(bytes), Convert.ToBase64String(bytes)));
            capturedFilePins.Add((fullPath, sources[^1].Sha256));
        }
        foreach (CSharpHlsMsBuildGeneratedCompileSourceV1 generated in initialEvaluation.GeneratedCompileSources)
        {
            byte[] bytes = Convert.FromBase64String(generated.Base64);
            string path = generated.Path;
            if (!SafeRelative(path) || !path.StartsWith(SdkGeneratedSourcePrefix, StringComparison.Ordinal) ||
                bytes.Length is < 1 or > MaxSourceFileBytes || Sha(bytes) != generated.Sha256 || !sourceNames.Add(path))
                throw new InvalidDataException("Pinned SDK generated source has an invalid path, identity or byte length.");
            sourceTotal += bytes.Length;
            if (sourceTotal > MaxSourceBytes)
                throw new InvalidDataException("Project Compile source bytes exceed 16 MiB including SDK-generated inputs.");
            sources.Add(new(path, generated.Sha256, generated.Base64));
        }

        string[] referenceFiles = Directory.GetFiles(referencePack, "*.dll", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
        if (referenceFiles.Length is < 1 or > MaxFiles) throw new InvalidDataException("Reference pack DLL count is outside limits.");
        List<CSharpHlsSnapshotFileV1> references = [];
        long referenceTotal = 0;
        foreach (string file in referenceFiles)
        {
            EnsureNoReparse(file);
            FileInfo info = new(file);
            if (!info.Exists || info.Length is < 1 or > 32L * 1024 * 1024)
                throw new InvalidDataException("Missing, empty or oversized reference assembly: " + info.Name);
            byte[] bytes = File.ReadAllBytes(file);
            referenceTotal += bytes.Length;
            if (bytes.Length != info.Length || referenceTotal > MaxReferenceBytes)
                throw new InvalidDataException("Reference assembly changed during capture or total exceeds 128 MiB.");
            references.Add(new($"refs/{targetFramework}/" + info.Name, Sha(bytes), Convert.ToBase64String(bytes)));
            capturedFilePins.Add((file, references[^1].Sha256));
        }

        HashSet<string> referencePaths = references.Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (XElement item in fileReferences)
        {
            string hintPath = item.Elements().Single().Value.Trim();
            string fullPath = Path.GetFullPath(Path.Combine(projectRoot, hintPath));
            if (!IsUnder(projectRoot, fullPath) || Path.GetExtension(fullPath) != ".dll")
                throw new InvalidDataException("Reference HintPath must resolve to a .dll beneath the project root: " + hintPath);
            EnsureNoReparse(fullPath);
            string relative = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
            string snapshotPath = "refs/project/" + relative;
            if (!SafeRelative(relative) || !referencePaths.Add(snapshotPath))
                throw new InvalidDataException("Unsafe or duplicate project reference path: " + relative);
            FileInfo info = new(fullPath);
            if (!info.Exists || info.Length is < 1 or > 32L * 1024 * 1024)
                throw new InvalidDataException("Missing, empty or oversized project reference: " + relative);
            byte[] bytes = File.ReadAllBytes(fullPath);
            referenceTotal += bytes.Length;
            if (bytes.Length != info.Length || referenceTotal > MaxReferenceBytes)
                throw new InvalidDataException("Project reference changed during capture or total metadata bytes exceed 128 MiB.");
            references.Add(new(snapshotPath, Sha(bytes), Convert.ToBase64String(bytes)));
            capturedFilePins.Add((fullPath, references[^1].Sha256));
        }

        if (packageCapture is not null)
        {
            referenceTotal += packageCapture.TotalBytes;
            if (referenceTotal > MaxReferenceBytes)
                throw new InvalidDataException("Framework, file-backed and NuGet metadata references exceed 128 MiB.");
            foreach (CSharpHlsSnapshotFileV1 packageReference in packageCapture.References)
                if (!referencePaths.Add(packageReference.Path))
                    throw new InvalidDataException("Duplicate NuGet metadata reference path: " + packageReference.Path);
            references.AddRange(packageCapture.References);
            capturedFilePins.AddRange(packageCapture.Pins);
            capturedFilePins.Add(packageCapture.AssetsPin);
        }
        if (references.Count > MaxFiles) throw new InvalidDataException("Metadata reference count exceeds 2,048 files.");

        string[] ExplicitItemPaths(IEnumerable<XElement> items) => items.Select(item =>
            Path.GetFullPath(Path.Combine(projectRoot, item.Attribute("Include")!.Value.Trim()
                .Replace('\\', Path.DirectorySeparatorChar)))).Order(PathComparer).ToArray();
        string[] expectedCompileFiles = initialEvaluation.CompileFiles.ToArray();
        string[] expectedAdditionalFiles = ExplicitItemPaths(additionalFileItems);
        string[] expectedEmbeddedFiles = ExplicitItemPaths(embeddedFileItems);
        (IReadOnlyList<CSharpHlsSnapshotFileV1> evaluatedAnalyzers,
            IReadOnlyList<CSharpHlsSnapshotFileV1> evaluatedAnalyzerDependencies,
            IReadOnlyList<(string Path, string Sha256)> sdkAnalyzerPins) = CaptureEvaluatedAnalyzers(
                initialEvaluation.AnalyzerFiles, packageCapture, projectRoot, dotnetRoot);
        capturedFilePins.AddRange(sdkAnalyzerPins);
        CSharpHlsGeneratorInputCaptureV1? generatorInputs = new(
            evaluatedAnalyzers,
            CaptureGeneratorFiles(initialEvaluation.AdditionalFiles, projectRoot, "additional", 2048, 16 * 1024 * 1024, 16 * 1024 * 1024),
            CaptureGeneratorFiles(initialEvaluation.AnalyzerConfigFiles, projectRoot, "analyzer-configs", 256, 4 * 1024 * 1024, 4 * 1024 * 1024,
                path => Path.GetExtension(path) is ".editorconfig" or ".globalconfig"),
            CaptureGeneratorFiles(initialEvaluation.EmbeddedFiles, projectRoot, "embedded", 256, 16 * 1024 * 1024, 16 * 1024 * 1024),
            evaluatedAnalyzerDependencies);
        if (generatorInputs.Analyzers.Count == 0 && generatorInputs.AdditionalFiles.Count == 0 &&
            generatorInputs.AnalyzerConfigs.Count == 0 && generatorInputs.EmbeddedFiles.Count == 0 &&
            generatorInputs.AnalyzerDependencies is not { Count: > 0 })
            generatorInputs = null;
        void PinGeneratorInputs(string category, IReadOnlyList<CSharpHlsSnapshotFileV1> files)
        {
            foreach (CSharpHlsSnapshotFileV1 file in files)
                capturedFilePins.Add((Path.GetFullPath(Path.Combine(projectRoot,
                    file.Path[(category.Length + 1)..].Replace('/', Path.DirectorySeparatorChar))), file.Sha256));
        }
        if (generatorInputs is not null)
        {
            PinGeneratorInputs("additional", generatorInputs.AdditionalFiles);
            PinGeneratorInputs("analyzer-configs", generatorInputs.AnalyzerConfigs);
            PinGeneratorInputs("embedded", generatorInputs.EmbeddedFiles);
        }
        VerifyProjectPin();
        CSharpHlsMsBuildEvaluationV1 evaluation = CSharpHlsMsBuildEvaluatorV1.Evaluate(project,
            targetFramework, configuration, sdkVersion, expectedCompileFiles, initialEvaluation.AnalyzerFiles,
            expectedAdditionalFiles, null, expectedEmbeddedFiles, expectedProperties, dotnetRoot);
        VerifyProjectPin();
        foreach ((string path, string sha256) in capturedFilePins)
            VerifyCapturedFilePin(path, sha256);
        if (!initialEvaluation.Defines.SequenceEqual(evaluation.Defines, StringComparer.Ordinal))
            throw new InvalidDataException("Pinned SDK defines changed between project evaluations.");
        if (!initialEvaluation.GeneratedCompileSources.Select(file => (file.Path, file.Sha256)).SequenceEqual(
                evaluation.GeneratedCompileSources.Select(file => (file.Path, file.Sha256))))
            throw new InvalidDataException("Pinned SDK generated Compile inputs changed between project evaluations.");
        if (!initialEvaluation.AdditionalFiles.SequenceEqual(evaluation.AdditionalFiles, PathComparer) ||
            !initialEvaluation.AnalyzerFiles.SequenceEqual(evaluation.AnalyzerFiles, PathComparer) ||
            !initialEvaluation.AnalyzerConfigFiles.SequenceEqual(evaluation.AnalyzerConfigFiles, PathComparer) ||
            !initialEvaluation.EmbeddedFiles.SequenceEqual(evaluation.EmbeddedFiles, PathComparer))
            throw new InvalidDataException("Pinned SDK generator input items changed between project evaluations.");
        string compileItemMode = defaultCompileItems == "true" ? "SdkDefaults" : "ExplicitIncludes";
        List<CSharpHlsProjectNodeSnapshotV1> capturedProjectReferences = [];
        HashSet<string> childCompileFiles = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (XElement item in projectReferences)
        {
            string include = item.Attribute("Include")!.Value.Trim().Replace('\\', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(include) || include.Contains('*') || include.Contains('?') ||
                Path.IsPathRooted(include) || include.Contains('$') || include.Contains('%') ||
                Path.GetExtension(include) != ".csproj")
                throw new InvalidDataException("ProjectReference Include must be an explicit relative .csproj path.");
            string childProjectPath = Path.GetFullPath(Path.Combine(projectRoot, include));
            if (!IsUnder(graphRoot, childProjectPath))
                throw new InvalidDataException("ProjectReference path must remain beneath the captured graph root.");
            EnsureNoReparse(childProjectPath);
            string relativeProject = Path.GetRelativePath(graphRoot, childProjectPath).Replace('\\', '/');
            if (!SafeRelative(relativeProject))
                throw new InvalidDataException("ProjectReference identity escapes the captured graph root.");
            CSharpHlsProjectCaptureResultV1 childCapture = CaptureGraph(childProjectPath, targetFramework,
                configuration, referencePackPath, sdkVersion, activeProjects, capturedProjects, graphRoot, depth + 1,
                dotnetRoot);
            void AddChildSourcePaths(CSharpHlsSnapshotV1 nodeSnapshot)
            {
                foreach (CSharpHlsSnapshotFileV1 childSource in nodeSnapshot.Sources)
                {
                    string childSourcePath = Path.GetFullPath(Path.Combine(nodeSnapshot.SourceRoot,
                        childSource.Path.Replace('/', Path.DirectorySeparatorChar)));
                    childCompileFiles.Add(childSourcePath);
                }
                foreach (CSharpHlsProjectNodeSnapshotV1 nested in nodeSnapshot.ProjectReferences ?? [])
                {
                    foreach (CSharpHlsSnapshotFileV1 nestedSource in nested.Sources)
                        childCompileFiles.Add(Path.GetFullPath(Path.Combine(nested.SourceRoot,
                            nestedSource.Path.Replace('/', Path.DirectorySeparatorChar))));
                    AddNested(nested.ProjectReferences);
                }
                void AddNested(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> nestedNodes)
                {
                    foreach (CSharpHlsProjectNodeSnapshotV1 nested in nestedNodes)
                    {
                        foreach (CSharpHlsSnapshotFileV1 nestedSource in nested.Sources)
                            childCompileFiles.Add(Path.GetFullPath(Path.Combine(nested.SourceRoot,
                                nestedSource.Path.Replace('/', Path.DirectorySeparatorChar))));
                        AddNested(nested.ProjectReferences);
                    }
                }
            }
            AddChildSourcePaths(childCapture.Snapshot);
            string projectId = "p-" + Sha(Encoding.UTF8.GetBytes(relativeProject))[..32];
            CSharpHlsSnapshotV1 child = childCapture.Snapshot;
            capturedProjectReferences.Add(new(projectId, child.SourceRoot, child.AssemblyName,
                child.ProjectSha256!, child.TargetFramework, childCapture.Configuration,
                child.CompileItemMode!, child.Sources, child.MetadataReferences, child.Defines,
                child.ProjectReferences ?? [], GeneratorInputs: child.GeneratorInputs));
        }
        if (initialEvaluation.CompileFiles.Any(path => childCompileFiles.Contains(Path.GetFullPath(path))))
            throw new InvalidDataException("Parent SDK Compile set overlaps a referenced project's source files; project nodes must remain separate compilations.");
        var snapshot = new CSharpHlsSnapshotV1("ProjectEvaluated", assemblyName, sources[0].Path,
            sources, references, evaluation.Defines, projectRoot, targetFramework, projectSha256,
            compileItemMode, capturedProjectReferences, GeneratorInputs: generatorInputs);
        return new(Schema, "CapturedSdkEvaluatedCompileItems", "ProjectEvaluated", targetFramework,
            configuration, sdkVersion, projectSha256, snapshot);
    }

    private static readonly HashSet<string> AllowedProperties = new(StringComparer.Ordinal)
    {
        "TargetFramework", "LangVersion", "EnableDefaultCompileItems", "ImplicitUsings", "Nullable",
        "OutputType", "GenerateAssemblyInfo", "GenerateTargetFrameworkAttribute", "AllowUnsafeBlocks", "CheckForOverflowUnderflow",
        "AssemblyName", "DefineConstants"
    };

    private sealed record PackageMetadataCaptureV1(IReadOnlyList<CSharpHlsSnapshotFileV1> References,
        IReadOnlyList<CSharpHlsSnapshotFileV1> Analyzers,
        IReadOnlyList<CSharpHlsSnapshotFileV1> AnalyzerDependencies,
        IReadOnlyList<(string FullPath, string CapturedPath)> AnalyzerSources,
        IReadOnlyList<(string Path, string Sha256)> Pins, (string Path, string Sha256) AssetsPin,
        long TotalBytes);

    private static PackageMetadataCaptureV1 CapturePackageMetadataReferences(string projectPath,
        string projectRoot, string targetFramework, IReadOnlyList<XElement> packageItems, string dotnetRoot)
    {
        string assetsPath = Path.Combine(projectRoot, "obj", "project.assets.json");
        if (!File.Exists(assetsPath))
            throw ProjectLocationError(projectPath, packageItems[0],
                "PackageReference capture requires pinned obj/project.assets.json from an SDK restore; no restore is run by the producer.");
        EnsureNoReparse(assetsPath);
        FileInfo assetsInfo = new(assetsPath);
        if (assetsInfo.Length is < 1 or > 16L * 1024 * 1024)
            throw new InvalidDataException("NuGet project.assets.json is empty or exceeds the 16 MiB cap.");
        byte[] assetsBytes = File.ReadAllBytes(assetsPath);
        if (assetsBytes.Length != assetsInfo.Length)
            throw new InvalidDataException("NuGet project.assets.json changed while being captured.");
        string assetsSha256 = Sha(assetsBytes);
        using JsonDocument assets = JsonDocument.Parse(assetsBytes, new JsonDocumentOptions { MaxDepth = 64 });
        JsonElement root = assets.RootElement;
        if (!root.TryGetProperty("version", out JsonElement assetsVersion) ||
            assetsVersion.ValueKind != JsonValueKind.Number || assetsVersion.GetInt32() is not (3 or 4) ||
            !root.TryGetProperty("project", out JsonElement projectNode) ||
            !projectNode.TryGetProperty("restore", out JsonElement restore) ||
            !restore.TryGetProperty("projectPath", out JsonElement restoredProject) ||
            restoredProject.GetString() is not { } restoredProjectPath ||
            !string.Equals(Path.GetFullPath(restoredProjectPath), projectPath,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            !projectNode.TryGetProperty("frameworks", out JsonElement frameworks) ||
            !frameworks.TryGetProperty(targetFramework, out JsonElement framework) ||
            !framework.TryGetProperty("dependencies", out JsonElement directDependencies) ||
            !root.TryGetProperty("targets", out JsonElement targets) ||
            !targets.TryGetProperty(targetFramework, out JsonElement target) ||
            !root.TryGetProperty("libraries", out JsonElement libraries) ||
            !root.TryGetProperty("packageFolders", out JsonElement packageFolders) ||
            packageFolders.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("NuGet project.assets.json does not match the exact project path and selected TFM.");

        StringComparer packageComparer = StringComparer.OrdinalIgnoreCase;
        Dictionary<string, string> declaredVersions = new(packageComparer);
        foreach (XElement item in packageItems)
        {
            string id = item.Attribute("Include")!.Value.Trim();
            string version = item.Attribute("Version")!.Value.Trim();
            if (!declaredVersions.TryAdd(id, version))
                throw ProjectLocationError(projectPath, item, "Duplicate PackageReference identity is not supported: " + id);
            if (!directDependencies.TryGetProperty(id, out JsonElement dependency) ||
                !dependency.TryGetProperty("target", out JsonElement dependencyTarget) ||
                dependencyTarget.GetString() != "Package" ||
                !dependency.TryGetProperty("version", out JsonElement dependencyVersion) ||
                dependencyVersion.GetString() != "[" + version + ", )")
                throw ProjectLocationError(projectPath, item,
                    "Restored PackageReference version does not match its exact project Version literal: " + id + "/" + version);
        }

        List<CSharpHlsSnapshotFileV1> references = [];
        List<CSharpHlsSnapshotFileV1> analyzers = [];
        List<CSharpHlsSnapshotFileV1> analyzerDependencies = [];
        List<(string FullPath, string CapturedPath)> analyzerSources = [];
        List<(string Path, string Sha256)> pins = [];
        HashSet<string> referencePaths = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> analyzerPaths = new(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        long analyzerBytes = 0;
        long analyzerDependencyBytes = 0;
        long packageArchiveBytes = 0;
        int packageCount = 0;
        foreach (JsonProperty targetLibrary in target.EnumerateObject())
        {
            if (!targetLibrary.Value.TryGetProperty("type", out JsonElement type) || type.GetString() != "package")
                continue;
            if (++packageCount > 256)
                throw new InvalidDataException("Resolved NuGet package count exceeds the 256-package cap.");
            string identity = targetLibrary.Name;
            int split = identity.LastIndexOf('/');
            if (split is <= 0 || split == identity.Length - 1)
                throw new InvalidDataException("NuGet assets contains an invalid package identity: " + identity);
            string packageId = identity[..split];
            string packageVersion = identity[(split + 1)..];
            if (!libraries.TryGetProperty(identity, out JsonElement library) ||
                !library.TryGetProperty("type", out JsonElement libraryType) || libraryType.GetString() != "package" ||
                !library.TryGetProperty("path", out JsonElement libraryPathElement) ||
                libraryPathElement.GetString() is not { } libraryPath || !SafeRelative(libraryPath.Replace('\\', '/')) ||
                !library.TryGetProperty("sha512", out JsonElement packageHashElement) ||
                packageHashElement.GetString() is not { } expectedPackageSha512 ||
                !ValidBase64Sha512(expectedPackageSha512))
                throw new InvalidDataException("NuGet assets is missing a valid package archive identity/hash: " + identity);

            List<string> selectedAnalyzerAssets = [];
            foreach (string codeExecutionAsset in new[] { "analyzers", "build", "buildMultiTargeting", "buildTransitive", "contentFiles", "frameworkAssemblies" })
                if (targetLibrary.Value.TryGetProperty(codeExecutionAsset, out JsonElement selectedAssets))
                {
                    XElement? relatedReference = packageItems.FirstOrDefault(item =>
                        packageComparer.Equals(item.Attribute("Include")!.Value.Trim(), packageId));
                    if (selectedAssets.ValueKind != JsonValueKind.Object)
                    {
                        string malformed = "NuGet assets has a malformed " + codeExecutionAsset + " selection for " + identity;
                        throw relatedReference is null ? new InvalidDataException(malformed) :
                            ProjectLocationError(projectPath, relatedReference, malformed);
                    }
                    if (codeExecutionAsset == "analyzers")
                    {
                        foreach (JsonProperty selectedAnalyzer in selectedAssets.EnumerateObject())
                        {
                            string path = selectedAnalyzer.Name.Replace('\\', '/');
                            if (!SafeRelative(path) || !path.StartsWith("analyzers/", StringComparison.Ordinal) ||
                                Path.GetExtension(path) != ".dll")
                                throw new InvalidDataException("NuGet analyzer selection must contain safe analyzer DLL paths: " + identity + "/" + path);
                            selectedAnalyzerAssets.Add(path);
                        }
                    }
                    else if (selectedAssets.EnumerateObject().Any(asset =>
                        !SafeRelative(asset.Name.Replace('\\', '/')) ||
                        !asset.Name.Replace('\\', '/').EndsWith("/_._", StringComparison.Ordinal) ||
                        asset.Value.ValueKind != JsonValueKind.Object || asset.Value.EnumerateObject().Any()))
                    {
                        string assetName = selectedAssets.EnumerateObject().First(asset =>
                            !SafeRelative(asset.Name.Replace('\\', '/')) ||
                            !asset.Name.Replace('\\', '/').EndsWith("/_._", StringComparison.Ordinal) ||
                            asset.Value.ValueKind != JsonValueKind.Object || asset.Value.EnumerateObject().Any()).Name;
                        string reason = "NuGet build/content assets can change compilation and are outside the bounded profile: ";
                        throw relatedReference is null
                            ? new InvalidDataException(reason + identity + "/" + assetName)
                            : ProjectLocationError(projectPath, relatedReference, reason + identity + "/" + assetName);
                    }
                }

            bool hasCompileAssets = targetLibrary.Value.TryGetProperty("compile", out JsonElement compileAssets);
            if (hasCompileAssets && compileAssets.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("NuGet assets has a malformed compile selection for " + identity);
            if (hasCompileAssets && compileAssets.EnumerateObject().Count() > MaxFiles)
                throw new InvalidDataException("NuGet package compile asset count exceeds the file cap: " + identity);
            if (!hasCompileAssets && selectedAnalyzerAssets.Count == 0) continue;

            string? packageRoot = packageFolders.EnumerateObject().Select(folder => folder.Name)
                .Where(Directory.Exists).Select(Path.GetFullPath).FirstOrDefault();
            if (packageRoot is null)
                throw new InvalidDataException("NuGet package folder from project.assets.json is not available.");
            EnsureNoReparse(packageRoot);
            string packageDirectory = Path.GetFullPath(Path.Combine(packageRoot,
                libraryPath.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsUnder(packageRoot, packageDirectory) || !Directory.Exists(packageDirectory))
                throw new InvalidDataException("NuGet package path escapes or is absent from its declared package folder: " + identity);
            EnsureNoReparse(packageDirectory);
            string[] packageArchives = Directory.GetFiles(packageDirectory, "*.nupkg", SearchOption.TopDirectoryOnly);
            if (packageArchives.Length != 1)
                throw new InvalidDataException("NuGet package must have exactly one archive in the declared global package folder: " + identity);
            string packageArchive = packageArchives[0];
            EnsureNoReparse(packageArchive);
            FileInfo packageInfo = new(packageArchive);
            if (!packageInfo.Exists || packageInfo.Length is < 1 or > 32L * 1024 * 1024)
                throw new InvalidDataException("NuGet package archive is empty or exceeds the 32 MiB per-package cap: " + identity);
            packageArchiveBytes += packageInfo.Length;
            if (packageArchiveBytes > 256L * 1024 * 1024)
                throw new InvalidDataException("NuGet package archive set exceeds the 256 MiB aggregate cap.");
            byte[] packageBytes = File.ReadAllBytes(packageArchive);
            string archiveSha512Path = packageArchive + ".sha512";
            string packageMetadataPath = Path.Combine(packageDirectory, ".nupkg.metadata");
            if (!File.Exists(archiveSha512Path) || !File.Exists(packageMetadataPath))
                throw new InvalidDataException("NuGet package cache is missing its archive or restore identity pins: " + identity);
            EnsureNoReparse(archiveSha512Path);
            EnsureNoReparse(packageMetadataPath);
            byte[] archiveSha512Bytes = File.ReadAllBytes(archiveSha512Path);
            byte[] packageMetadataBytes = File.ReadAllBytes(packageMetadataPath);
            string archiveSha512 = Encoding.UTF8.GetString(archiveSha512Bytes).Trim();
            using JsonDocument packageMetadata = JsonDocument.Parse(packageMetadataBytes,
                new JsonDocumentOptions { MaxDepth = 8 });
            if (packageBytes.Length != packageInfo.Length ||
                Convert.ToBase64String(SHA512.HashData(packageBytes)) != archiveSha512 ||
                !packageMetadata.RootElement.TryGetProperty("contentHash", out JsonElement cachedContentHash) ||
                cachedContentHash.GetString() != expectedPackageSha512)
                throw new InvalidDataException("NuGet package archive or restored content hash does not match project.assets.json: " + identity);
            pins.Add((packageArchive, Sha(packageBytes)));
            pins.Add((archiveSha512Path, Sha(archiveSha512Bytes)));
            pins.Add((packageMetadataPath, Sha(packageMetadataBytes)));
            using MemoryStream packageStream = new(packageBytes, writable: false);
            using ZipArchive archive = new(packageStream, ZipArchiveMode.Read, leaveOpen: false);
            if (archive.Entries.Count > 8192)
                throw new InvalidDataException("NuGet package archive entry count exceeds its cap: " + identity);

            foreach (string assetPath in selectedAnalyzerAssets)
            {
                ZipArchiveEntry? entry = archive.GetEntry(assetPath);
                if (entry is null || entry.Length is < 1 or > 32L * 1024 * 1024)
                    throw new InvalidDataException("NuGet archive does not contain a bounded analyzer DLL: " + identity + "/" + assetPath);
                using Stream entryStream = entry.Open();
                using MemoryStream entryBytes = new((int)entry.Length);
                entryStream.CopyTo(entryBytes);
                byte[] bytes = entryBytes.ToArray();
                if (bytes.Length != entry.Length || analyzers.Count >= 256 ||
                    analyzerBytes + bytes.Length > 64L * 1024 * 1024)
                    throw new InvalidDataException("NuGet analyzer bytes exceed the bounded analyzer capture limits.");
                string capturedPath = "analyzers/packages/" + packageId + "/" + packageVersion + "/" + assetPath;
                if (!SafeRelative(capturedPath) || !analyzerPaths.Add(capturedPath))
                    throw new InvalidDataException("Unsafe or duplicate NuGet analyzer identity: " + capturedPath);
                analyzers.Add(new(capturedPath, Sha(bytes), Convert.ToBase64String(bytes)));
                analyzerSources.Add((Path.GetFullPath(Path.Combine(packageDirectory,
                    assetPath.Replace('/', Path.DirectorySeparatorChar))), capturedPath));
                analyzerBytes += bytes.Length;
            }

            if (selectedAnalyzerAssets.Count > 0)
            {
                HashSet<string> selectedPaths = selectedAnalyzerAssets.ToHashSet(StringComparer.Ordinal);
                HashSet<string> analyzerDirectories = selectedAnalyzerAssets
                    .Select(path => path[..path.LastIndexOf('/')])
                    .ToHashSet(StringComparer.Ordinal);
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string siblingPath = entry.FullName.Replace('\\', '/');
                    bool underAnalyzerDirectory = analyzerDirectories.Any(directory =>
                        siblingPath.StartsWith(directory + "/", StringComparison.Ordinal));
                    if (!underAnalyzerDirectory ||
                        !Path.GetExtension(siblingPath).Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
                        selectedPaths.Contains(siblingPath))
                        continue;
                    if (!SafeRelative(siblingPath) || entry.Length is < 1 or > 32L * 1024 * 1024)
                        throw new InvalidDataException("NuGet analyzer dependency is unsafe or exceeds its per-file bound: " + identity + "/" + siblingPath);
                    using Stream entryStream = entry.Open();
                    using MemoryStream entryBytes = new((int)entry.Length);
                    entryStream.CopyTo(entryBytes);
                    byte[] bytes = entryBytes.ToArray();
                    if (bytes.Length != entry.Length || analyzerDependencies.Count >= 2048 ||
                        analyzerDependencyBytes + analyzerBytes + bytes.Length > 64L * 1024 * 1024)
                        throw new InvalidDataException("NuGet analyzer and sibling dependency bytes exceed the bounded capture limits.");
                    string capturedPath = "analyzer-dependencies/packages/" + packageId + "/" + packageVersion + "/" + siblingPath;
                    if (!SafeRelative(capturedPath) || !analyzerPaths.Add(capturedPath))
                        throw new InvalidDataException("Unsafe or duplicate NuGet analyzer dependency identity: " + capturedPath);
                    analyzerDependencies.Add(new(capturedPath, Sha(bytes), Convert.ToBase64String(bytes)));
                    analyzerDependencyBytes += bytes.Length;
                }
            }

            if (hasCompileAssets)
            foreach (JsonProperty compileAsset in compileAssets.EnumerateObject())
            {
                string assetPath = compileAsset.Name.Replace('\\', '/');
                if (assetPath.EndsWith("/_._", StringComparison.Ordinal)) continue;
                if (!SafeRelative(assetPath) || Path.GetExtension(assetPath) != ".dll")
                    throw new InvalidDataException("NuGet compile asset is not a safe relative DLL path: " + identity + "/" + assetPath);
                ZipArchiveEntry? entry = archive.GetEntry(assetPath);
                if (entry is null || entry.Length is < 1 or > 32L * 1024 * 1024)
                    throw new InvalidDataException("NuGet archive does not contain a bounded compile DLL: " + identity + "/" + assetPath);
                using Stream entryStream = entry.Open();
                using MemoryStream entryBytes = new((int)entry.Length);
                entryStream.CopyTo(entryBytes);
                byte[] bytes = entryBytes.ToArray();
                if (bytes.Length != entry.Length || totalBytes + bytes.Length > MaxReferenceBytes)
                    throw new InvalidDataException("NuGet compile DLL changed or aggregate metadata bytes exceed 128 MiB.");
                string snapshotPath = "refs/packages/" + packageId + "/" + packageVersion + "/" + assetPath;
                if (!SafeRelative(snapshotPath) || !referencePaths.Add(snapshotPath))
                    throw new InvalidDataException("Unsafe or duplicate NuGet compile reference identity: " + snapshotPath);
                string sha = Sha(bytes);
                references.Add(new(snapshotPath, sha, Convert.ToBase64String(bytes)));
                totalBytes += bytes.Length;
            }
        }

        return new(references, analyzers.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray(),
            analyzerDependencies.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray(),
            analyzerSources.OrderBy(source => source.CapturedPath, StringComparer.Ordinal).ToArray(),
            pins, (assetsPath, assetsSha256), totalBytes);
    }

    private static (IReadOnlyList<CSharpHlsSnapshotFileV1> Analyzers,
        IReadOnlyList<CSharpHlsSnapshotFileV1> Dependencies,
        IReadOnlyList<(string Path, string Sha256)> Pins) CaptureEvaluatedAnalyzers(
        IReadOnlyList<string> evaluatedPaths, PackageMetadataCaptureV1? packageCapture, string projectRoot,
        string dotnetRoot)
    {
        Dictionary<string, string> packageAnalyzerPaths = (packageCapture?.AnalyzerSources ?? [])
            .ToDictionary(source => Path.GetFullPath(source.FullPath), source => source.CapturedPath, PathComparer);
        Dictionary<string, CSharpHlsSnapshotFileV1> packageAnalyzerRows =
            (packageCapture?.Analyzers ?? []).ToDictionary(row => row.Path, StringComparer.Ordinal);
        HashSet<string> seenPackageAnalyzers = new(PathComparer);
        List<CSharpHlsSnapshotFileV1> analyzers = (packageCapture?.Analyzers ?? []).ToList();
        List<CSharpHlsSnapshotFileV1> dependencies = (packageCapture?.AnalyzerDependencies ?? []).ToList();
        List<(string Path, string Sha256)> pins = [];
        HashSet<string> dependencyPaths = dependencies.Select(row => row.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        long analyzerBytes = analyzers.Sum(row => (long)Convert.FromBase64String(row.Base64).Length) +
            dependencies.Sum(row => (long)Convert.FromBase64String(row.Base64).Length);
        string sdkRoot = Path.GetFullPath(dotnetRoot);
        HashSet<string> sdkAnalyzerDirectories = new(PathComparer);
        HashSet<string> projectAnalyzerDirectories = new(PathComparer);
        HashSet<string> selectedProjectAnalyzers = new(PathComparer);

        foreach (string evaluatedPath in evaluatedPaths)
        {
            string fullPath = Path.GetFullPath(evaluatedPath);
            if (Path.GetExtension(fullPath) != ".dll")
                throw new InvalidDataException("Evaluated Analyzer item is not a DLL: " + fullPath);
            if (packageAnalyzerPaths.TryGetValue(fullPath, out string? capturedPackagePath))
            {
                if (!seenPackageAnalyzers.Add(fullPath) || !packageAnalyzerRows.TryGetValue(capturedPackagePath,
                    out CSharpHlsSnapshotFileV1? archived))
                    throw new InvalidDataException("Evaluated NuGet analyzer path is duplicated or absent from the pinned package archive: " + fullPath);
                EnsureNoReparse(fullPath);
                byte[] evaluatedBytes = File.ReadAllBytes(fullPath);
                if (Sha(evaluatedBytes) != archived.Sha256 ||
                    !evaluatedBytes.AsSpan().SequenceEqual(Convert.FromBase64String(archived.Base64)))
                    throw new InvalidDataException("Evaluated NuGet analyzer bytes differ from the pinned package archive: " + fullPath);
                continue;
            }

            if (IsUnder(projectRoot, fullPath))
            {
                EnsureNoReparse(fullPath);
                FileInfo localInfo = new(fullPath);
                if (!localInfo.Exists || localInfo.Length is < 1 or > 32L * 1024 * 1024 || analyzers.Count >= 256)
                    throw new InvalidDataException("Project Analyzer is absent or outside its file/count bound: " + fullPath);
                byte[] localBytes = File.ReadAllBytes(fullPath);
                string localRelative = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
                string localCapturePath = "analyzers/project/" + localRelative;
                if (localBytes.Length != localInfo.Length || !SafeRelative(localRelative) ||
                    analyzers.Any(row => string.Equals(row.Path, localCapturePath, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Project Analyzer changed or has an unsafe/duplicate capture path: " + fullPath);
                string localSha = Sha(localBytes);
                analyzers.Add(new(localCapturePath, localSha, Convert.ToBase64String(localBytes)));
                pins.Add((fullPath, localSha));
                analyzerBytes += localBytes.Length;
                selectedProjectAnalyzers.Add(fullPath);
                projectAnalyzerDirectories.Add(Path.GetDirectoryName(fullPath)!);
                continue;
            }

            if (!IsUnder(sdkRoot, fullPath))
                throw new InvalidDataException("Evaluated Analyzer item is outside the pinned SDK and selected NuGet package archives: " + fullPath);
            EnsureNoReparse(fullPath);
            FileInfo info = new(fullPath);
            if (!info.Exists || info.Length is < 1 or > 32L * 1024 * 1024 || analyzers.Count >= 256)
                throw new InvalidDataException("Pinned SDK analyzer is absent or outside its file/count bound: " + fullPath);
            byte[] bytes = File.ReadAllBytes(fullPath);
            string relative = Path.GetRelativePath(sdkRoot, fullPath).Replace('\\', '/');
            string capturedPath = "analyzers/sdk/" + relative;
            if (bytes.Length != info.Length || !SafeRelative(relative) ||
                analyzers.Any(row => string.Equals(row.Path, capturedPath, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Pinned SDK analyzer changed or has an unsafe/duplicate capture path: " + fullPath);
            string sha = Sha(bytes);
            analyzers.Add(new(capturedPath, sha, Convert.ToBase64String(bytes)));
            pins.Add((fullPath, sha));
            analyzerBytes += bytes.Length;
            sdkAnalyzerDirectories.Add(Path.GetDirectoryName(fullPath)!);
        }

        foreach (string directory in sdkAnalyzerDirectories.Order(PathComparer))
        {
            EnsureNoReparse(directory);
            var enumeration = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                MaxRecursionDepth = 16
            };
            string[] siblings = Directory.GetFiles(directory, "*.dll", enumeration)
                .Select(Path.GetFullPath).Order(PathComparer).ToArray();
            if (siblings.Length > 2048)
                throw new InvalidDataException("Pinned SDK analyzer dependency directory exceeds its file bound: " + directory);
            foreach (string sibling in siblings)
            {
                if (evaluatedPaths.Any(path => string.Equals(Path.GetFullPath(path), sibling,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                    continue;
                EnsureNoReparse(sibling);
                FileInfo info = new(sibling);
                if (!info.Exists || info.Length is < 1 or > 32L * 1024 * 1024 || dependencies.Count >= 2048)
                    throw new InvalidDataException("Pinned SDK analyzer dependency is absent or outside its file/count bound: " + sibling);
                byte[] bytes = File.ReadAllBytes(sibling);
                string relative = Path.GetRelativePath(sdkRoot, sibling).Replace('\\', '/');
                string capturedPath = "analyzer-dependencies/sdk/" + relative;
                if (bytes.Length != info.Length || !SafeRelative(relative) || !dependencyPaths.Add(capturedPath))
                    throw new InvalidDataException("Pinned SDK analyzer dependency changed or has an unsafe/duplicate capture path: " + sibling);
                string sha = Sha(bytes);
                dependencies.Add(new(capturedPath, sha, Convert.ToBase64String(bytes)));
                pins.Add((sibling, sha));
                analyzerBytes += bytes.Length;
            }
        }

        foreach (string directory in projectAnalyzerDirectories.Order(PathComparer))
        {
            EnsureNoReparse(directory);
            var enumeration = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                MaxRecursionDepth = 16
            };
            string[] siblings = Directory.GetFiles(directory, "*.dll", enumeration)
                .Select(Path.GetFullPath).Order(PathComparer).ToArray();
            if (siblings.Length > 2048)
                throw new InvalidDataException("Project Analyzer dependency directory exceeds its file bound: " + directory);
            foreach (string sibling in siblings)
            {
                if (selectedProjectAnalyzers.Contains(sibling)) continue;
                EnsureNoReparse(sibling);
                FileInfo info = new(sibling);
                if (!info.Exists || info.Length is < 1 or > 32L * 1024 * 1024 || dependencies.Count >= 2048)
                    throw new InvalidDataException("Project Analyzer dependency is absent or outside its file/count bound: " + sibling);
                byte[] bytes = File.ReadAllBytes(sibling);
                string relative = Path.GetRelativePath(projectRoot, sibling).Replace('\\', '/');
                string capturedPath = "analyzer-dependencies/project/" + relative;
                if (bytes.Length != info.Length || !SafeRelative(relative))
                    throw new InvalidDataException("Project Analyzer dependency changed or has an unsafe capture path: " + sibling);
                if (!dependencyPaths.Add(capturedPath)) continue;
                string sha = Sha(bytes);
                dependencies.Add(new(capturedPath, sha, Convert.ToBase64String(bytes)));
                pins.Add((sibling, sha));
                analyzerBytes += bytes.Length;
            }
        }

        if (analyzers.Count > 256 || analyzerBytes > 64L * 1024 * 1024)
            throw new InvalidDataException("Evaluated analyzer and dependency closure exceeds its count/64 MiB bound.");
        return (analyzers.OrderBy(row => row.Path, StringComparer.Ordinal).ToArray(),
            dependencies.OrderBy(row => row.Path, StringComparer.Ordinal).ToArray(), pins);
    }

    private static bool PackageId(string value) => value.Length is > 0 and <= 128 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');

    internal static bool ContainsSourceGenerators(IReadOnlyList<CSharpHlsSnapshotFileV1> analyzerRows)
    {
        foreach (CSharpHlsSnapshotFileV1 row in analyzerRows)
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(row.Base64); }
            catch (FormatException ex) { throw new InvalidDataException("Captured analyzer image is malformed.", ex); }
            using MemoryStream stream = new(bytes, writable: false);
            using PEReader pe = new(stream);
            if (!pe.HasMetadata) throw new InvalidDataException("Captured Analyzer item is not a managed assembly: " + row.Path);
            MetadataReader metadata = pe.GetMetadataReader();
            if (!metadata.IsAssembly) throw new InvalidDataException("Captured Analyzer item is not an assembly: " + row.Path);
            bool sdkBuiltinDiagnosticAnalyzer = row.Path.StartsWith("analyzers/sdk/", StringComparison.Ordinal) &&
                row.Path.Contains("/Sdks/Microsoft.NET.Sdk/analyzers/", StringComparison.Ordinal) &&
                (row.Path.EndsWith("/Microsoft.CodeAnalysis.NetAnalyzers.dll", StringComparison.Ordinal) ||
                 row.Path.EndsWith("/Microsoft.CodeAnalysis.CSharp.NetAnalyzers.dll", StringComparison.Ordinal));
            foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
                if (MayGenerate(metadata, handle, new HashSet<TypeDefinitionHandle>(), sdkBuiltinDiagnosticAnalyzer)) return true;
        }
        return false;

        static bool MayGenerate(MetadataReader metadata, TypeDefinitionHandle handle,
            HashSet<TypeDefinitionHandle> active, bool knownSdkDiagnosticAnalyzer)
        {
            if (!active.Add(handle)) return true;
            TypeDefinition type = metadata.GetTypeDefinition(handle);
            foreach (InterfaceImplementationHandle interfaceHandle in type.GetInterfaceImplementations())
                if (FullName(metadata, metadata.GetInterfaceImplementation(interfaceHandle).Interface) is
                    "Microsoft.CodeAnalysis.ISourceGenerator" or "Microsoft.CodeAnalysis.IIncrementalGenerator")
                    return true;
            EntityHandle baseType = type.BaseType;
            if (baseType.IsNil) return false;
            string baseName = FullName(metadata, baseType);
            if (baseName == "Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer" ||
                baseName.StartsWith("System.", StringComparison.Ordinal))
                return false;
            if (baseType.Kind == HandleKind.TypeDefinition)
                return MayGenerate(metadata, (TypeDefinitionHandle)baseType, active, knownSdkDiagnosticAnalyzer);
            return !knownSdkDiagnosticAnalyzer;
        }

        static string FullName(MetadataReader metadata, EntityHandle handle) => handle.Kind switch
        {
            HandleKind.TypeDefinition => TypeName(metadata, metadata.GetTypeDefinition((TypeDefinitionHandle)handle).Namespace,
                metadata.GetTypeDefinition((TypeDefinitionHandle)handle).Name),
            HandleKind.TypeReference => TypeName(metadata, metadata.GetTypeReference((TypeReferenceHandle)handle).Namespace,
                metadata.GetTypeReference((TypeReferenceHandle)handle).Name),
            _ => "<unknown>"
        };

        static string TypeName(MetadataReader metadata, StringHandle ns, StringHandle name)
        {
            string typeName = metadata.GetString(name);
            string namespaceName = ns.IsNil ? string.Empty : metadata.GetString(ns);
            return namespaceName.Length == 0 ? typeName : namespaceName + "." + typeName;
        }
    }

    private static IReadOnlyList<CSharpHlsSnapshotFileV1> CaptureGeneratorFiles(
        IReadOnlyList<string> evaluatedPaths, string projectRoot, string sandboxCategory,
        int maxFiles, int maxFileBytes, long maxTotalBytes, Func<string, bool>? pathFilter = null)
    {
        if (evaluatedPaths.Count > maxFiles)
            throw new InvalidDataException("Captured " + sandboxCategory + " input count exceeds its limit.");
        List<CSharpHlsSnapshotFileV1> captured = [];
        HashSet<string> relativePaths = new(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (string evaluatedPath in evaluatedPaths.Order(PathComparer))
        {
            string fullPath = Path.GetFullPath(evaluatedPath);
            if (!IsUnder(projectRoot, fullPath) || pathFilter is not null && !pathFilter(fullPath))
                throw new InvalidDataException("Captured " + sandboxCategory + " input escapes the project root or has an unsupported extension: " + evaluatedPath);
            EnsureNoReparse(fullPath);
            string relative = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
            if (!SafeRelative(relative) || !relativePaths.Add(relative))
                throw new InvalidDataException("Captured " + sandboxCategory + " input path is unsafe or duplicated: " + relative);
            FileInfo info = new(fullPath);
            if (!info.Exists || info.Length > maxFileBytes)
                throw new InvalidDataException("Captured " + sandboxCategory + " input is missing or oversized: " + relative);
            byte[] bytes = File.ReadAllBytes(fullPath);
            totalBytes += bytes.Length;
            if (bytes.Length != info.Length || totalBytes > maxTotalBytes)
                throw new InvalidDataException("Captured " + sandboxCategory + " input changed or exceeds its aggregate byte limit: " + relative);
            string snapshotPath = sandboxCategory + "/" + relative;
            captured.Add(new(snapshotPath, Sha(bytes), Convert.ToBase64String(bytes)));
        }
        return captured.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray();
    }

    private static bool ExactPackageVersion(string value) => value.Length is > 0 and <= 64 &&
        char.IsAsciiDigit(value[0]) && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '+');

    private static bool ValidBase64Sha512(string value)
    {
        try { return Convert.FromBase64String(value).Length == 64; }
        catch (FormatException) { return false; }
    }

    private static void ValidateGraphAggregate(CSharpHlsSnapshotV1 snapshot)
    {
        long sources = 0, metadata = 0, generatorInputs = 0;
        int sourceFiles = 0, metadataFiles = 0, generatorFiles = 0, nodes = 0;
        HashSet<string> assemblies = new(StringComparer.Ordinal) { snapshot.AssemblyName };
        HashSet<string> projectIds = new(StringComparer.Ordinal);
        VisitNode(snapshot.AssemblyName, null, snapshot.Sources, snapshot.MetadataReferences,
            snapshot.GeneratorInputs, snapshot.ProjectReferences ?? []);
        void VisitNode(string assemblyName, string? projectId, IReadOnlyList<CSharpHlsSnapshotFileV1> sourceRows,
            IReadOnlyList<CSharpHlsSnapshotFileV1> metadataRows, CSharpHlsGeneratorInputCaptureV1? nodeInputs,
            IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> children)
        {
            nodes++;
            if (projectId is not null && (!projectIds.Add(projectId) || !assemblies.Add(assemblyName)))
                throw new InvalidDataException("ProjectReference graph contains duplicate project IDs or assembly names.");
            sourceFiles += sourceRows.Count;
            metadataFiles += metadataRows.Count;
            sources += sourceRows.Sum(file => (long)Convert.FromBase64String(file.Base64).Length);
            metadata += metadataRows.Sum(file => (long)Convert.FromBase64String(file.Base64).Length);
            generatorInputs += CountGeneratorInputBytes(nodeInputs);
            foreach (CSharpHlsProjectNodeSnapshotV1 child in children)
                VisitNode(child.AssemblyName, child.ProjectId, child.Sources, child.MetadataReferences,
                    child.GeneratorInputs, child.ProjectReferences);
        }
        if (nodes > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes || sourceFiles > MaxFiles ||
            metadataFiles > MaxFiles || sources > MaxSourceBytes || metadata > MaxReferenceBytes ||
            generatorFiles > 8192 || generatorInputs > 64L * 1024 * 1024)
            throw new InvalidDataException("Captured ProjectReference graph exceeds aggregate file or byte limits.");

        long CountGeneratorInputBytes(CSharpHlsGeneratorInputCaptureV1? inputs)
        {
            if (inputs is null) return 0;
            _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(inputs);
            CSharpHlsSnapshotFileV1[] files = inputs.Analyzers.Concat(inputs.AdditionalFiles)
                .Concat(inputs.AnalyzerConfigs).Concat(inputs.EmbeddedFiles)
                .Concat(inputs.AnalyzerDependencies ?? []).ToArray();
            generatorFiles += files.Length;
            return files.Sum(file => (long)Convert.FromBase64String(file.Base64).Length);
        }
    }

    private static void Require(Dictionary<string, string> properties, string name, string expected)
    {
        if (properties.GetValueOrDefault(name) != expected)
            throw new InvalidDataException("Project property must be explicitly set to " + name + "=" + expected + ".");
    }

    private static InvalidDataException ProjectLocationError(string projectPath, XObject node, string message)
    {
        if (node is IXmlLineInfo lineInfo && lineInfo.HasLineInfo())
            message += $" ({projectPath}:{lineInfo.LineNumber}:{lineInfo.LinePosition})";
        else
            message += " (" + projectPath + ")";
        return new InvalidDataException(message);
    }

    private static void RejectDirectoryBuildOverrides(string root)
    {
        for (DirectoryInfo? directory = new(root); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) ||
                File.Exists(Path.Combine(directory.FullName, "Directory.Build.targets")) ||
                File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
                throw new InvalidDataException("Directory.Build.* and Directory.Packages.props prevent restricted static project capture.");
    }

    private static void EnsureNoReparse(string path)
    {
        FileSystemInfo? current = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        while (current is not null)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse points are not allowed in captured project inputs: " + path);
            current = current switch
            {
                FileInfo file => file.Directory,
                DirectoryInfo directory => directory.Parent,
                _ => null
            };
        }
    }

    private static void VerifyCapturedFilePin(string path, string expectedSha256)
    {
        EnsureNoReparse(path);
        FileInfo current = new(path);
        if (!current.Exists || current.Length is < 1 or > 32L * 1024 * 1024)
            throw new InvalidDataException("Captured source or metadata reference changed during SDK evaluation: " + path);
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length != current.Length || Sha(bytes) != expectedSha256)
            throw new InvalidDataException("Captured source or metadata reference SHA-256 changed during SDK evaluation: " + path);
    }

    private static bool IsUnder(string root, string path)
    {
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static bool SafeRelative(string value) => !string.IsNullOrWhiteSpace(value) && !Path.IsPathRooted(value) &&
        !value.Contains(':') && value.Split('/').All(part => part is not ("" or "." or ".."));

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
