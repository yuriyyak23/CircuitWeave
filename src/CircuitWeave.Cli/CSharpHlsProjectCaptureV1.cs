using System.Security.Cryptography;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Bridge;
using CircuitWeave.Contracts;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsProjectCaptureResultV1(string SchemaVersion, string Status,
    string Coverage, string TargetFramework, string Configuration, string SdkVersion, string ProjectSha256,
    CSharpHlsSnapshotV1 Snapshot,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CSharpHlsBuildImportCaptureV1>? BuildImports = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? GraphRoot = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? UseSdkRoslynForCompanion = null);

public sealed record CSharpHlsBuildImportCaptureV1(string ProjectSha256, string Path, string Sha256, string Base64);

/// <summary>Strict SDK profile with statically allowlisted project shape and pinned out-of-process evaluation.</summary>
public static class CSharpHlsProjectCaptureV1
{
    public const string Schema = "circuitweave.csharp-hls-sdk-project-capture/v1";
    public const string SchemaWithHostAttestation = "circuitweave.csharp-hls-sdk-project-capture/v2";
    public const string SchemaWithCompilerProfile = "circuitweave.csharp-hls-sdk-project-capture/v3";
    public const string SchemaWithBuildImports = SchemaWithCompilerProfile;
    public const string SchemaWithGraphRoot = "circuitweave.csharp-hls-sdk-project-capture/v4";
    public const string SchemaWithSdkRoslynFalseProfile = "circuitweave.csharp-hls-sdk-project-capture/v5";
    public const string SchemaWithProjectLanguageVersion = "circuitweave.csharp-hls-sdk-project-capture/v6";
    public const string SchemaWithProjectOutputType = "circuitweave.csharp-hls-sdk-project-capture/v7";
    public const string SchemaWithNuGetBuildEffects = "circuitweave.csharp-hls-sdk-project-capture/v8";
    public const string SchemaWithProjectEdgeMetadata = "circuitweave.csharp-hls-sdk-project-capture/v9";
    public const string SchemaWithFrameworkReferenceProfile = "circuitweave.csharp-hls-sdk-project-capture/v10";
    public const string SchemaWithIncomingGlobalProperties = "circuitweave.csharp-hls-sdk-project-capture/v11";
    public const string SdkGeneratedSourcePrefix = "sdk-generated/";
    private const int MaxProjectBytes = 2 * 1024 * 1024;
    // Studio's captured-source reader caps each displayed source at 2 MiB.
    private const int MaxSourceFileBytes = 2 * 1024 * 1024;
    private const int MaxSourceBytes = 16 * 1024 * 1024;
    private const int MaxReferenceBytes = 128 * 1024 * 1024;
    private const int MaxFiles = 2048;
    private const int MaxBuildImportRows = 128;
    private const int MaxBuildImportBytes = 4 * 1024;
    private const int MaxDefineConstantAppendCount = 64;
    private const int MaxDefineConstantIdentifierLength = 128;
    private const int MaxCompileIncludePatternLength = 4096;
    private const string ApprovedBuildPropsSha256 = "71571d1d9e049febfd0d7b025984b566bc6b19ab13b4a86fbf4850279f221fa9";
    private const string ApprovedBuildTargetsSha256 = "f04194038e80d29464b02ae9eacae1ef1cfc80ca5a0f713de1f62b4debca0309";
    private const string ApprovedSdkRoslynHostTargetsSha256 = "dfcb7a2a9d2411eb5c8091133c1e2fd555a1e6c880ea0650332afef500b2e8b2";
    // This project-only Roslyn component declaration is an IDE capability under
    // the pinned SDK. Keep it bound to the audited analyzer project bytes.
    private const string ApprovedRoslynComponentProjectSha256 = "aa9d3e211d6a9add8281e140aadb3920f3fb595083a3d9fe2a2b8385cd177934";
    private static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static IReadOnlyList<string> ExplicitProjectReferenceGlobalPropertiesToRemove(
        string projectPath, XElement item)
    {
        XAttribute? attributeMetadata = item.Attribute("GlobalPropertiesToRemove");
        XElement[] elementMetadata = item.Elements().Where(child =>
            child.Name.LocalName == "GlobalPropertiesToRemove").ToArray();
        if (attributeMetadata is not null && elementMetadata.Length > 0)
            throw ProjectLocationError(projectPath, item,
                "ProjectReference GlobalPropertiesToRemove must use one literal metadata form, not both attribute and element.");
        string raw = (attributeMetadata?.Value ?? elementMetadata.SingleOrDefault()?.Value ?? "").Trim();
        if (raw.Contains('$') || raw.Contains('%') || raw.Any(char.IsControl))
            throw ProjectLocationError(projectPath, item,
                "ProjectReference GlobalPropertiesToRemove must be a literal property-name list.");
        string[] values = raw.Length == 0 ? [] : raw.Split(';', StringSplitOptions.TrimEntries);
        bool Identifier(string value) => value.Length is > 0 and <= 128 &&
            (value[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_') &&
            value.All(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or
                >= '0' and <= '9' or '_');
        if (values.Length > 32 || values.Any(value => !Identifier(value)) ||
            values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Length)
            throw ProjectLocationError(projectPath, item,
                "ProjectReference GlobalPropertiesToRemove has invalid, duplicate or over-limit property names.");
        return values.Order(StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<CSharpHlsProjectGlobalPropertyV1> ExplicitProjectReferenceGlobalPropertiesToAdd(
        string projectPath, XElement item)
    {
        XAttribute? attributeMetadata = item.Attribute("AdditionalProperties");
        XElement[] elementMetadata = item.Elements().Where(child =>
            child.Name.LocalName == "AdditionalProperties").ToArray();
        if (attributeMetadata is not null && elementMetadata.Length > 0 ||
            elementMetadata.Length > 1)
            throw ProjectLocationError(projectPath, item,
                "ProjectReference AdditionalProperties must use one literal metadata form.");
        string raw = (attributeMetadata?.Value ?? elementMetadata.SingleOrDefault()?.Value ?? "").Trim();
        if (raw.Contains('$') || raw.Any(char.IsControl))
            throw ProjectLocationError(projectPath, item,
                "ProjectReference AdditionalProperties must be literal and must not contain property expansion.");
        string[] assignments = raw.Length == 0 ? [] : raw.Split(';', StringSplitOptions.TrimEntries);
        if (assignments.Length > 8 || assignments.Any(assignment => assignment.Length is 0 or > 640))
            throw ProjectLocationError(projectPath, item,
                "ProjectReference AdditionalProperties is empty, malformed or exceeds its eight-property bound.");
        List<CSharpHlsProjectGlobalPropertyV1> values = [];
        foreach (string assignment in assignments)
        {
            int equals = assignment.IndexOf('=');
            if (equals is < 1 || equals == assignment.Length - 1)
                throw ProjectLocationError(projectPath, item,
                    "ProjectReference AdditionalProperties entries must be literal Name=Value pairs.");
            string name = assignment[..equals].Trim();
            string value = assignment[(equals + 1)..].Trim();
            if (value.Contains('%'))
            {
                if (name != "DefineConstants" || !value.Contains("%3B", StringComparison.Ordinal))
                    throw ProjectLocationError(projectPath, item,
                        "ProjectReference AdditionalProperties escaping is supported only for DefineConstants semicolon separators.");
                value = value.Replace("%3B", ";", StringComparison.Ordinal);
                if (value.Contains('%'))
                    throw ProjectLocationError(projectPath, item,
                        "ProjectReference DefineConstants contains unsupported escaping.");
            }
            bool validName = name.Length is > 0 and <= 128 &&
                (name[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_') &&
                name.All(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or
                    >= '0' and <= '9' or '_');
            if (!validName || value.Length is < 1 or > 512 || value.Any(char.IsControl))
                throw ProjectLocationError(projectPath, item,
                    "ProjectReference AdditionalProperties contains an invalid name or value.");
            if (!CSharpHlsProjectGlobalPropertyContractV1.IsSupported(name, value))
                throw ProjectLocationError(projectPath, item,
                    "ProjectReference AdditionalProperties is outside the typed capture profile: " + name);
            values.Add(new(name, value));
        }
        if (values.Select(value => value.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Count)
            throw ProjectLocationError(projectPath, item,
                "ProjectReference AdditionalProperties contains duplicate or conflicting property names.");
        return values.OrderBy(value => value.Name, StringComparer.Ordinal).ToArray();
    }

    private static string ReadDeclaredSingleTargetFramework(string projectPath)
    {
        EnsureNoReparse(projectPath);
        FileInfo info = new(projectPath);
        if (!info.Exists || info.Length is < 1 or > MaxProjectBytes)
            throw new InvalidDataException("ProjectReference child project exceeds the bounded TFM-selection input limit.");
        byte[] bytes = ReadCaptureFile(projectPath, MaxProjectBytes);
        if (bytes.Length != info.Length)
            throw new InvalidDataException("ProjectReference child project changed during TFM selection.");
        using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            MaxCharactersInDocument = MaxProjectBytes, IgnoreComments = true, IgnoreWhitespace = true
        });
        XDocument document = XDocument.Load(reader);
        XElement root = document.Root ?? throw new InvalidDataException("ProjectReference child XML has no root element.");
        if (root.Name.LocalName != "Project" || root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk" ||
            root.Descendants().Any(element => element.Name.LocalName == "TargetFrameworks"))
            throw new InvalidDataException("ProjectReference child must be a single-target Microsoft.NET.Sdk project.");
        XElement[] values = root.Elements().Where(element => element.Name.LocalName == "PropertyGroup")
            .SelectMany(group => group.Elements().Where(element => element.Name.LocalName == "TargetFramework"))
            .ToArray();
        if (values.Length != 1 || values[0].Parent?.Attribute("Condition") is not null ||
            values[0].Attributes().Any() || values[0].HasElements)
            throw new InvalidDataException("ProjectReference child TFM must be one unconditional literal TargetFramework property.");
        string targetFramework = values[0].Value.Trim();
        if (targetFramework is not ("net10.0" or "net11.0" or "netstandard2.0"))
            throw new InvalidDataException("ProjectReference child TFM is outside the bounded supported TFM set: " + targetFramework);
        return targetFramework;
    }

    private static string ParseSelectedProjectReferenceTargetFramework(string projectPath, XElement item,
        string setTargetFramework, string nearestTargetFramework, string declaredTargetFramework)
    {
        string selected = nearestTargetFramework;
        if (!string.IsNullOrWhiteSpace(setTargetFramework))
        {
            string[] assignments = setTargetFramework.Split(';', StringSplitOptions.TrimEntries);
            if (assignments.Length != 1 || !assignments[0].StartsWith("TargetFramework=", StringComparison.Ordinal))
                throw ProjectLocationError(projectPath, item,
                    "PrepareProjectReferences selected TFM metadata must contain exactly one TargetFramework assignment.");
            string setFramework = assignments[0]["TargetFramework=".Length..];
            if (selected.Length > 0 && selected != setFramework)
                throw ProjectLocationError(projectPath, item,
                    "PrepareProjectReferences nearest and explicitly set child TFMs disagree.");
            selected = setFramework;
        }
        if (selected.Length == 0) selected = declaredTargetFramework;
        if (selected is not ("net10.0" or "net11.0" or "netstandard2.0"))
            throw ProjectLocationError(projectPath, item,
                "PrepareProjectReferences selected an unsupported child TFM: " + selected);
        return selected;
    }

    private static string PinnedReferencePackForTfm(string dotnetRoot, string targetFramework)
    {
        string version = targetFramework switch
        {
            "net10.0" => "10.0.15",
            "net11.0" => "11.0.1",
            _ => throw new InvalidDataException("The target framework has no verified pinned reference closure: " + targetFramework)
        };
        return Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref", version, "ref", targetFramework);
    }

    private static bool TryReadProjectReferenceConfiguration(string setConfiguration,
        IReadOnlyList<string> explicitRemovals, string inheritedConfiguration, out string configuration)
    {
        configuration = inheritedConfiguration;
        string[] assignments = setConfiguration.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (assignments.Length == 0)
            return !explicitRemovals.Contains("Configuration", StringComparer.OrdinalIgnoreCase) &&
                configuration is "Debug" or "Release";
        if (assignments.Length != 1 || !assignments[0].StartsWith("Configuration=", StringComparison.Ordinal))
            return false;
        configuration = assignments[0]["Configuration=".Length..];
        return configuration is "Debug" or "Release";
    }

    private static string[] ParseSdkUndefineProperties(string projectPath, XElement item, string values)
    {
        string[] names = values.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Length > 32 || names.Any(name => name.Length is > 128 ||
                !(name[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_') ||
                name.Any(character => !(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))) ||
            names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
            throw ProjectLocationError(projectPath, item, "PrepareProjectReferences UndefineProperties metadata is malformed.");
        return names;
    }

    private static bool ContainsSdkRoslynFalseProfile(string rootProjectPath, string graphRoot)
    {
        HashSet<string> visited = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        bool found = false;
        void Visit(string projectPath, int depth)
        {
            string fullProjectPath = Path.GetFullPath(projectPath);
            if (!IsUnder(graphRoot, fullProjectPath) || !visited.Add(fullProjectPath)) return;
            if (depth > CSharpHlsRequestReaderV2.MaxProjectGraphDepth ||
                visited.Count > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes)
                throw new InvalidDataException("ProjectReference graph exceeds the bounded profile scan limits.");
            EnsureNoReparse(fullProjectPath);
            FileInfo info = new(fullProjectPath);
            if (!info.Exists || info.Length is < 1 or > MaxProjectBytes)
                throw new InvalidDataException("Project file exceeds the bounded profile scan limits.");
            byte[] bytes = ReadCaptureFile(fullProjectPath, MaxProjectBytes);
            if (bytes.Length != info.Length)
                throw new InvalidDataException("Project changed during bounded profile scan.");
            string xmlText = Encoding.UTF8.GetString(bytes);
            if (xmlText.Contains("UseSdkRoslynForCompanion", StringComparison.Ordinal)) found = true;
            using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxProjectBytes, IgnoreComments = true, IgnoreWhitespace = true
            });
            XDocument document = XDocument.Load(reader);
            XElement root = document.Root ?? throw new InvalidDataException("Project XML has no root element.");
            string projectDirectory = Path.GetDirectoryName(fullProjectPath)!;
            foreach (XElement reference in root.Descendants().Where(element => element.Name.LocalName == "ProjectReference"))
            {
                string? include = reference.Attribute("Include")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include) || include.Contains('*') ||
                    include.Contains('?') || include.Contains('$') || include.Contains('%') ||
                    Path.GetExtension(include) != ".csproj") continue;
                string child = Path.GetFullPath(Path.Combine(projectDirectory,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                if (IsUnder(graphRoot, child) && File.Exists(child)) Visit(child, depth + 1);
            }
        }
        Visit(rootProjectPath, 0);
        return found;
    }

    private static bool ContainsExplicitLanguageVersion(string rootProjectPath, string graphRoot)
    {
        HashSet<string> visited = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        bool found = false;
        void Visit(string projectPath, int depth)
        {
            string fullProjectPath = Path.GetFullPath(projectPath);
            if (!IsUnder(graphRoot, fullProjectPath) || !visited.Add(fullProjectPath)) return;
            if (depth > CSharpHlsRequestReaderV2.MaxProjectGraphDepth ||
                visited.Count > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes)
                throw new InvalidDataException("ProjectReference graph exceeds the bounded language-profile scan limits.");
            EnsureNoReparse(fullProjectPath);
            FileInfo info = new(fullProjectPath);
            if (!info.Exists || info.Length is < 1 or > MaxProjectBytes)
                throw new InvalidDataException("Project file exceeds the bounded language-profile scan limits.");
            byte[] bytes = ReadCaptureFile(fullProjectPath, MaxProjectBytes);
            if (bytes.Length != info.Length)
                throw new InvalidDataException("Project changed during bounded language-profile scan.");
            using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxProjectBytes, IgnoreComments = true, IgnoreWhitespace = true
            });
            XDocument document = XDocument.Load(reader);
            XElement root = document.Root ?? throw new InvalidDataException("Project XML has no root element.");
            if (root.Descendants().Any(element => element.Name.LocalName == "LangVersion")) found = true;
            string projectDirectory = Path.GetDirectoryName(fullProjectPath)!;
            foreach (XElement reference in root.Descendants().Where(element => element.Name.LocalName == "ProjectReference"))
            {
                string? include = reference.Attribute("Include")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include) || include.Contains('*') ||
                    include.Contains('?') || include.Contains('$') || include.Contains('%') ||
                    Path.GetExtension(include) != ".csproj") continue;
                string child = Path.GetFullPath(Path.Combine(projectDirectory,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                if (IsUnder(graphRoot, child) && File.Exists(child)) Visit(child, depth + 1);
            }
        }
        Visit(rootProjectPath, 0);
        return found;
    }

    private static bool ContainsExplicitOutputType(string rootProjectPath, string graphRoot)
    {
        HashSet<string> visited = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        bool found = false;
        void Visit(string projectPath, int depth)
        {
            string fullProjectPath = Path.GetFullPath(projectPath);
            if (!IsUnder(graphRoot, fullProjectPath) || !visited.Add(fullProjectPath)) return;
            if (depth > CSharpHlsRequestReaderV2.MaxProjectGraphDepth ||
                visited.Count > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes)
                throw new InvalidDataException("ProjectReference graph exceeds the bounded output-type scan limits.");
            EnsureNoReparse(fullProjectPath);
            FileInfo info = new(fullProjectPath);
            if (!info.Exists || info.Length is < 1 or > MaxProjectBytes)
                throw new InvalidDataException("Project file exceeds the bounded output-type scan limits.");
            byte[] bytes = ReadCaptureFile(fullProjectPath, MaxProjectBytes);
            if (bytes.Length != info.Length)
                throw new InvalidDataException("Project changed during bounded output-type scan.");
            using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxProjectBytes, IgnoreComments = true, IgnoreWhitespace = true
            });
            XDocument document = XDocument.Load(reader);
            XElement root = document.Root ?? throw new InvalidDataException("Project XML has no root element.");
            if (root.Descendants().Any(element => element.Name.LocalName == "OutputType")) found = true;
            string projectDirectory = Path.GetDirectoryName(fullProjectPath)!;
            foreach (XElement reference in root.Descendants().Where(element => element.Name.LocalName == "ProjectReference"))
            {
                string? include = reference.Attribute("Include")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include) || include.Contains('*') ||
                    include.Contains('?') || include.Contains('$') || include.Contains('%') ||
                    Path.GetExtension(include) != ".csproj") continue;
                string child = Path.GetFullPath(Path.Combine(projectDirectory,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                if (IsUnder(graphRoot, child) && File.Exists(child)) Visit(child, depth + 1);
            }
        }
        Visit(rootProjectPath, 0);
        return found;
    }

    private static bool ContainsProjectReferenceAdditionalProperties(string rootProjectPath, string graphRoot)
    {
        HashSet<string> visited = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        bool found = false;
        void Visit(string projectPath, int depth)
        {
            string fullProjectPath = Path.GetFullPath(projectPath);
            if (!IsUnder(graphRoot, fullProjectPath) || !visited.Add(fullProjectPath)) return;
            if (depth > CSharpHlsRequestReaderV2.MaxProjectGraphDepth ||
                visited.Count > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes)
                throw new InvalidDataException("ProjectReference additional-property scan exceeds graph limits.");
            EnsureNoReparse(fullProjectPath);
            FileInfo info = new(fullProjectPath);
            if (!info.Exists || info.Length is < 1 or > MaxProjectBytes)
                throw new InvalidDataException("Project file exceeds the bounded AdditionalProperties scan limit.");
            byte[] bytes = ReadCaptureFile(fullProjectPath, MaxProjectBytes);
            if (bytes.Length != info.Length)
                throw new InvalidDataException("Project changed during AdditionalProperties preflight.");
            using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxProjectBytes, IgnoreComments = true, IgnoreWhitespace = true
            });
            XDocument document = XDocument.Load(reader);
            string projectDirectory = Path.GetDirectoryName(fullProjectPath)!;
            foreach (XElement reference in (document.Root?.Descendants() ?? [])
                         .Where(element => element.Name.LocalName == "ProjectReference"))
            {
                if (reference.Attribute("AdditionalProperties") is not null ||
                    reference.Elements().Any(element => element.Name.LocalName == "AdditionalProperties"))
                {
                    _ = ExplicitProjectReferenceGlobalPropertiesToAdd(fullProjectPath, reference);
                    found = true;
                }
                string? include = reference.Attribute("Include")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include) || include.Contains('*') ||
                    include.Contains('?') || include.Contains('$') || include.Contains('%') ||
                    Path.GetExtension(include) != ".csproj") continue;
                string childPath = Path.GetFullPath(Path.Combine(projectDirectory,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                if (IsUnder(graphRoot, childPath) && File.Exists(childPath)) Visit(childPath, depth + 1);
            }
        }
        Visit(rootProjectPath, 0);
        return found;
    }

    private static bool ContainsNetStandardProjectReference(string rootProjectPath, string graphRoot)
    {
        HashSet<string> visited = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        bool found = false;
        void Visit(string projectPath, int depth)
        {
            string fullProjectPath = Path.GetFullPath(projectPath);
            if (!IsUnder(graphRoot, fullProjectPath) || !visited.Add(fullProjectPath)) return;
            if (depth > CSharpHlsRequestReaderV2.MaxProjectGraphDepth ||
                visited.Count > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes)
                throw new InvalidDataException("ProjectReference graph exceeds the bounded netstandard scan limits.");
            EnsureNoReparse(fullProjectPath);
            FileInfo info = new(fullProjectPath);
            if (!info.Exists || info.Length is < 1 or > MaxProjectBytes)
                throw new InvalidDataException("Project file exceeds the bounded netstandard scan limits.");
            byte[] bytes = ReadCaptureFile(fullProjectPath, MaxProjectBytes);
            if (bytes.Length != info.Length)
                throw new InvalidDataException("Project changed during bounded netstandard scan.");
            using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxProjectBytes, IgnoreComments = true, IgnoreWhitespace = true
            });
            XDocument document = XDocument.Load(reader);
            XElement root = document.Root ?? throw new InvalidDataException("Project XML has no root element.");
            string projectDirectory = Path.GetDirectoryName(fullProjectPath)!;
            foreach (XElement reference in root.Descendants().Where(element => element.Name.LocalName == "ProjectReference"))
            {
                string? include = reference.Attribute("Include")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include) || include.Contains('*') ||
                    include.Contains('?') || include.Contains('$') || include.Contains('%') ||
                    Path.GetExtension(include) != ".csproj") continue;
                string child = Path.GetFullPath(Path.Combine(projectDirectory,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                if (!IsUnder(graphRoot, child) || !File.Exists(child)) continue;
                if (ReadDeclaredSingleTargetFramework(child) == "netstandard2.0") found = true;
                Visit(child, depth + 1);
            }
        }
        Visit(rootProjectPath, 0);
        return found;
    }

    private static string? FindNetStandardNuGetPackageRoot(string rootProjectPath, string graphRoot)
    {
        HashSet<string> visited = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        List<string> roots = [];
        void Visit(string projectPath, int depth)
        {
            string fullProjectPath = Path.GetFullPath(projectPath);
            if (!IsUnder(graphRoot, fullProjectPath) || !visited.Add(fullProjectPath)) return;
            if (depth > CSharpHlsRequestReaderV2.MaxProjectGraphDepth ||
                visited.Count > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes)
                throw new InvalidDataException("ProjectReference graph exceeds the bounded NuGet-root scan limits.");
            string tfm = ReadDeclaredSingleTargetFramework(fullProjectPath);
            if (tfm == "netstandard2.0")
            {
                string assetsPath = Path.Combine(Path.GetDirectoryName(fullProjectPath)!, "obj", "project.assets.json");
                FileInfo assetsFile = new(assetsPath);
                if (!assetsFile.Exists || assetsFile.Length is < 1 or > 64L * 1024 * 1024)
                    throw new InvalidDataException("Restored netstandard2.0 project.assets.json is required for the bounded package reference profile.");
                using JsonDocument assets = JsonDocument.Parse(ReadCaptureFile(assetsPath, 64L * 1024 * 1024),
                    new JsonDocumentOptions { MaxDepth = 64 });
                JsonElement project = assets.RootElement.GetProperty("project");
                JsonElement restore = project.GetProperty("restore");
                string packageRoot = restore.GetProperty("packagesPath").GetString() ?? "";
                if (!Path.IsPathFullyQualified(packageRoot) || !Directory.Exists(packageRoot))
                    throw new InvalidDataException("Restored netstandard2.0 packagesPath must be an existing absolute directory.");
                roots.Add(Path.GetFullPath(packageRoot));
            }
            byte[] bytes = ReadCaptureFile(fullProjectPath, MaxProjectBytes);
            using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxProjectBytes, IgnoreComments = true, IgnoreWhitespace = true
            });
            XDocument document = XDocument.Load(reader);
            string projectDirectory = Path.GetDirectoryName(fullProjectPath)!;
            foreach (XElement reference in (document.Root?.Descendants() ?? []).Where(element => element.Name.LocalName == "ProjectReference"))
            {
                string? include = reference.Attribute("Include")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include) || include.Contains('*') ||
                    include.Contains('?') || include.Contains('$') || include.Contains('%') ||
                    Path.GetExtension(include) != ".csproj") continue;
                string child = Path.GetFullPath(Path.Combine(projectDirectory,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                if (IsUnder(graphRoot, child) && File.Exists(child)) Visit(child, depth + 1);
            }
        }
        Visit(rootProjectPath, 0);
        if (roots.Count == 0) return null;
        if (roots.Distinct(PathComparer).Count() != 1)
            throw new InvalidDataException("All netstandard2.0 graph nodes must use one exact restored NuGet package root.");
        return roots[0];
    }

    public static CSharpHlsProjectCaptureResultV1 Capture(string projectPath,
        string targetFramework, string configuration, string referencePackPath, string sdkVersion,
        string? pinnedDotnetRoot = null, string? pinnedGraphRoot = null)
    {
        using IDisposable pathBoundary = AppContainerPathBoundaryV1.BeginCaptureScope();
        if (targetFramework is not ("net10.0" or "net11.0"))
            throw new InvalidDataException("Top-level C# HLS capture requires the pinned net10.0 or net11.0 target framework.");
        string? graphRoot = null;
        if (!string.IsNullOrWhiteSpace(pinnedGraphRoot))
        {
            if (!Path.IsPathFullyQualified(pinnedGraphRoot))
                throw new InvalidDataException("Explicit graph root must be an absolute directory path.");
            graphRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pinnedGraphRoot));
            if (!Directory.Exists(graphRoot))
                throw new InvalidDataException("Explicit graph root must be an existing directory.");
            EnsureNoReparse(graphRoot);
        }
        string dotnetRoot = string.IsNullOrWhiteSpace(pinnedDotnetRoot)
            ? CSharpHlsMsBuildEvaluatorV1.DotnetRoot : Path.GetFullPath(pinnedDotnetRoot);
        if (!Path.IsPathFullyQualified(dotnetRoot) || !Directory.Exists(dotnetRoot))
            throw new InvalidDataException("Pinned .NET SDK root must be an existing absolute directory.");
        HashSet<string> activeProjects = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        HashSet<string> capturedProjects = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        string canonicalProject = Path.GetFullPath(projectPath);
        string effectiveGraphRoot = graphRoot ?? Path.GetDirectoryName(canonicalProject)!;
        if (!IsSameOrUnder(effectiveGraphRoot, Path.GetDirectoryName(canonicalProject)!))
            throw new InvalidDataException("Root project directory must remain beneath the selected graph root.");
        bool useSdkRoslynFalseProfile = ContainsSdkRoslynFalseProfile(canonicalProject, effectiveGraphRoot);
        bool useProjectOutputTypeSchema = graphRoot is not null ||
            ContainsExplicitOutputType(canonicalProject, effectiveGraphRoot) ||
            ContainsNetStandardProjectReference(canonicalProject, effectiveGraphRoot) ||
            ContainsProjectReferenceAdditionalProperties(canonicalProject, effectiveGraphRoot);
        bool useProjectLanguageVersionSchema = graphRoot is not null || useSdkRoslynFalseProfile || useProjectOutputTypeSchema ||
            ContainsExplicitLanguageVersion(canonicalProject, effectiveGraphRoot);
        return CaptureGraph(projectPath, targetFramework, configuration, referencePackPath, sdkVersion,
            activeProjects, capturedProjects, effectiveGraphRoot, 0, dotnetRoot,
            graphRoot is null && !useSdkRoslynFalseProfile ? null : effectiveGraphRoot,
            useSdkRoslynFalseProfile, useProjectLanguageVersionSchema, useProjectOutputTypeSchema);
    }

    private static CSharpHlsProjectCaptureResultV1 CaptureGraph(string projectPath,
        string targetFramework, string configuration, string referencePackPath, string sdkVersion,
        HashSet<string> activeProjects, HashSet<string> capturedProjects, string? graphRoot, int depth,
        string dotnetRoot, string? explicitGraphRoot = null, bool useSdkRoslynFalseProfile = false,
        bool useProjectLanguageVersionSchema = false, bool useProjectOutputTypeSchema = false,
        bool setTargetFrameworkGlobally = true,
        IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? incomingGlobalProperties = null)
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
                graphRoot ?? Path.GetDirectoryName(canonicalProjectPath)!, depth, dotnetRoot, explicitGraphRoot,
                useSdkRoslynFalseProfile, useProjectLanguageVersionSchema, useProjectOutputTypeSchema,
                setTargetFrameworkGlobally, incomingGlobalProperties);
            if (depth == 0)
            {
                ValidateGraphAggregate(result.Snapshot);
                bool hasNuGetBuildEffects = ContainsNuGetBuildEffects(result.Snapshot);
                bool hasFrameworkReferenceProfile = ContainsFrameworkReferenceProfiles(result.Snapshot.ProjectReferences);
                bool hasIncomingGlobalProperties = ContainsIncomingGlobalProperties(result.Snapshot.ProjectReferences);
                if (hasNuGetBuildEffects && !useProjectOutputTypeSchema)
                    throw new InvalidDataException("NuGet build-effect profile v1 currently requires capture v7 outputType and language-version bindings.");
                if (explicitGraphRoot is not null || useProjectLanguageVersionSchema || useProjectOutputTypeSchema || hasNuGetBuildEffects)
                {
                    if (explicitGraphRoot is not null)
                    {
                        EnsureNoReparse(explicitGraphRoot);
                        if (!Directory.Exists(explicitGraphRoot))
                            throw new InvalidDataException("Selected graph root changed during project capture.");
                    }
                    result = result with
                    {
                        GraphRoot = explicitGraphRoot,
                        SchemaVersion = hasIncomingGlobalProperties ? SchemaWithIncomingGlobalProperties :
                            hasFrameworkReferenceProfile ? SchemaWithFrameworkReferenceProfile :
                            result.Snapshot.ProjectReferences is { Count: > 0 } && useProjectOutputTypeSchema
                            ? SchemaWithProjectEdgeMetadata : hasNuGetBuildEffects ? SchemaWithNuGetBuildEffects :
                            useProjectOutputTypeSchema ? SchemaWithProjectOutputType :
                            useProjectLanguageVersionSchema ? SchemaWithProjectLanguageVersion :
                            useSdkRoslynFalseProfile ? SchemaWithSdkRoslynFalseProfile :
                            result.SchemaVersion == SchemaWithGraphRoot ? SchemaWithGraphRoot : result.SchemaVersion,
                        UseSdkRoslynForCompanion = useSdkRoslynFalseProfile ? false : null
                    };
                    if (explicitGraphRoot is not null || useSdkRoslynFalseProfile)
                        ValidateGraphRootCapture(result);
                    if (useProjectLanguageVersionSchema || useProjectOutputTypeSchema)
                        ValidateProjectLanguageVersionCapture(result);
                    if (useProjectOutputTypeSchema)
                        ValidateProjectOutputTypeCapture(result);
                    if (hasNuGetBuildEffects)
                        ValidateNuGetBuildEffectProfiles(result);
                    if (hasFrameworkReferenceProfile)
                    {
                        ValidateGraphRootCapture(result);
                        ValidateFrameworkReferenceProfiles(result);
                    }
                    if (hasIncomingGlobalProperties)
                        ValidateIncomingGlobalProperties(result);
                }
            }
            return result;
        }
        finally { activeProjects.Remove(canonicalProjectPath); }
    }

    private static CSharpHlsProjectCaptureResultV1 CaptureSingle(string projectPath,
        string targetFramework, string configuration, string referencePackPath, string sdkVersion,
        HashSet<string> activeProjects, HashSet<string> capturedProjects, string graphRoot, int depth,
        string dotnetRoot, string? explicitGraphRoot, bool useSdkRoslynFalseProfile,
        bool useProjectLanguageVersionSchema, bool useProjectOutputTypeSchema,
        bool setTargetFrameworkGlobally,
        IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? incomingGlobalProperties)
    {
        string project = Path.GetFullPath(projectPath);
        string projectRoot = Path.GetDirectoryName(project) ?? throw new InvalidDataException("Project has no directory.");
        bool netStandardProject = targetFramework == "netstandard2.0";
        string referencePack = Path.GetFullPath(referencePackPath);
        string referencePackVersion = targetFramework switch
        {
            "net10.0" => "10.0.15",
            "net11.0" => "11.0.1",
            _ => ""
        };
        string expectedReferencePack = Path.Combine(dotnetRoot,
            "packs", "Microsoft.NETCore.App.Ref", referencePackVersion, "ref", targetFramework);
        if (!Path.IsPathFullyQualified(projectPath) || !Path.IsPathFullyQualified(referencePackPath) ||
            string.IsNullOrWhiteSpace(sdkVersion) || !File.Exists(project) ||
            configuration is not ("Debug" or "Release") ||
            (!netStandardProject && (!Directory.Exists(referencePack) ||
                !string.Equals(referencePack, expectedReferencePack,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                string.IsNullOrEmpty(referencePackVersion))))
            throw new InvalidDataException("Supported capture requires an absolute SDK project, matching pinned net10/net11 reference pack, or an exact verified netstandard2.0 child closure.");
        EnsureNoReparse(project);
        if (!netStandardProject) EnsureNoReparse(referencePack);

        FileInfo projectInfo = new(project);
        if (projectInfo.Length is < 1 or > MaxProjectBytes) throw new InvalidDataException("Project file exceeds the 2 MiB cap.");
        byte[] projectBytes = ReadCaptureFile(project, MaxProjectBytes);
        if (projectBytes.Length != projectInfo.Length)
            throw new InvalidDataException("Project changed while its bytes were captured.");
        string projectSha256 = Sha(projectBytes);
        List<CapturedBuildImportInputV1> capturedBuildImports = CaptureApprovedBuildImports(projectRoot, projectSha256);
        void VerifyProjectPin()
        {
            EnsureNoReparse(project);
            FileInfo current = new(project);
            if (!current.Exists || current.Length != projectBytes.Length || current.Length > MaxProjectBytes)
                throw new InvalidDataException("Project changed during bounded SDK capture.");
            byte[] currentBytes = ReadCaptureFile(project, MaxProjectBytes);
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
        List<string> appendedDefineConstants = [];
        List<XElement> compileItems = [];
        List<XElement> additionalFileItems = [];
        List<XElement> embeddedFileItems = [];
        List<XElement> analyzerItems = [];
        List<XElement> fileReferences = [];
        List<XElement> projectReferences = [];
        List<XElement> packageReferences = [];
        bool hasConditionalSdkRoslynPackage = false;
        bool hasInactiveSdkRoslynMetadataGroup = false;
        bool hasSdkRoslynHostImport = false;
        foreach (XElement child in root.Elements())
        {
            if (child.Name.LocalName == "PropertyGroup")
            {
                if (child.Attribute("Condition") is not null || child.Attributes().Any())
                    throw new InvalidDataException("Conditional or attributed PropertyGroups are not supported.");
                foreach (XElement property in child.Elements())
                {
                    string name = property.Name.LocalName;
                    string value = property.Value.Trim();
                    string[] appended = [];
                    bool validDefineAppend = name == "DefineConstants" &&
                        TryParseDefineConstantsAppend(value, out appended);
                    if (validDefineAppend) appendedDefineConstants.AddRange(appended);
                    bool approvedRoslynAnalyzerProperty = IsApprovedRoslynAnalyzerProperty(projectSha256, name, value);
                    if (property.Attribute("Condition") is not null || property.Attributes().Any() || property.HasElements ||
                        (property.Value.Contains('$') && !validDefineAppend && !approvedRoslynAnalyzerProperty) ||
                        property.Value.Contains('%') ||
                        (!AllowedProperties.Contains(name) && !approvedRoslynAnalyzerProperty) ||
                        (RoslynAnalyzerProjectPropertyNames.Contains(name, StringComparer.Ordinal) &&
                            !approvedRoslynAnalyzerProperty) || !properties.TryAdd(name, value))
                        throw new InvalidDataException("Unsupported, conditional or duplicate project property: " + name);
                }
            }
            else if (child.Name.LocalName == "ItemGroup")
            {
                string? groupCondition = child.Attribute("Condition")?.Value;
                if (groupCondition is not null)
                {
                    if (!useSdkRoslynFalseProfile || child.Attributes().Count() != 1 ||
                        groupCondition != "'$(UseSdkRoslynForCompanion)' == 'true'")
                        throw ProjectLocationError(project, child, "Conditional or attributed ItemGroups are not supported.");
                    XElement[] metadataItems = child.Elements().ToArray();
                    if (hasInactiveSdkRoslynMetadataGroup || metadataItems.Length != 1 ||
                        metadataItems[0].Name.LocalName != "AssemblyMetadata" ||
                        metadataItems[0].Attributes().Count() != 2 || metadataItems[0].HasElements ||
                        metadataItems[0].Attribute("Include")?.Value != "CompanionSdkRoslynHost" ||
                        metadataItems[0].Attribute("Value")?.Value != "$(NETCoreSdkVersion)" ||
                        metadataItems[0].Value.Length != 0)
                        throw ProjectLocationError(project, child,
                            "Only the exact inactive CompanionSdkRoslynHost AssemblyMetadata group is supported.");
                    hasInactiveSdkRoslynMetadataGroup = true;
                    continue;
                }
                if (child.Attributes().Any())
                    throw new InvalidDataException("Attributed ItemGroups are not supported.");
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
                    else if (item.Name.LocalName == "ProjectReference" && item.Attributes().All(attribute =>
                            attribute.Name.LocalName is "Include" or "GlobalPropertiesToRemove" or "AdditionalProperties") &&
                        item.Attribute("Include") is not null &&
                        (item.Attributes().Count() == 1 || item.Attribute("GlobalPropertiesToRemove") is not null ||
                         item.Attribute("AdditionalProperties") is not null) &&
                        item.Elements().All(metadata => (metadata.Name.LocalName is "GlobalPropertiesToRemove" or "AdditionalProperties") &&
                            !metadata.HasElements && !metadata.Attributes().Any()) &&
                        item.Elements().Count(metadata => metadata.Name.LocalName == "GlobalPropertiesToRemove") <= 1 &&
                        item.Elements().Count(metadata => metadata.Name.LocalName == "AdditionalProperties") <= 1 &&
                        (item.HasElements || item.Value.Length == 0))
                    {
                        _ = ExplicitProjectReferenceGlobalPropertiesToRemove(project, item);
                        _ = ExplicitProjectReferenceGlobalPropertiesToAdd(project, item);
                        projectReferences.Add(item);
                    }
                    else if (item.Name.LocalName == "PackageReference" && !item.HasElements && item.Value.Length == 0)
                    {
                        string? condition = item.Attribute("Condition")?.Value;
                        if (condition is null && item.Attributes().Count() == 2 &&
                            item.Attribute("Include") is not null && item.Attribute("Version") is not null)
                            packageReferences.Add(item);
                        else if (condition is null && IsApprovedRoslynAnalyzerPackageReference(projectSha256, item))
                            packageReferences.Add(item);
                        else if (useSdkRoslynFalseProfile && condition == "'$(UseSdkRoslynForCompanion)' != 'true'" &&
                            item.Attributes().Count() == 3 &&
                            item.Attribute("Include")?.Value == "Microsoft.CodeAnalysis.CSharp" &&
                            item.Attribute("Version")?.Value == "5.12.0")
                        {
                            if (hasConditionalSdkRoslynPackage)
                                throw ProjectLocationError(project, item, "Only one pinned conditional Roslyn package is supported.");
                            hasConditionalSdkRoslynPackage = true;
                            packageReferences.Add(item);
                        }
                        else
                            throw ProjectLocationError(project, item,
                                "Conditional PackageReference is supported only for the exact pinned Roslyn selection profile.");
                    }
                    else
                        throw ProjectLocationError(project, item, "Unsupported project item: " + item.Name.LocalName +
                            ". Only unconditional Compile, Analyzer, AdditionalFiles and EmbeddedFiles Include paths, file-backed Reference HintPath items, exact-version PackageReference items and bounded ProjectReference Include paths with literal GlobalPropertiesToRemove/typed AdditionalProperties metadata are supported.");
                }
            }
            else if (child.Name.LocalName == "Import")
            {
                if (!useSdkRoslynFalseProfile || hasSdkRoslynHostImport || child.Attributes().Count() != 1 ||
                    child.Attribute("Project")?.Value != "SdkRoslynHost.targets" || child.HasElements || child.Value.Length != 0)
                    throw ProjectLocationError(project, child, "Only the exact pinned, inactive SdkRoslynHost.targets import is supported in capture v5.");
                capturedBuildImports.Add(CaptureApprovedSdkRoslynHostImport(projectRoot, projectSha256));
                hasSdkRoslynHostImport = true;
            }
            else
                throw new InvalidDataException("Unsupported project construct: " + child.Name.LocalName);
        }

        if (projectSha256 == ApprovedRoslynComponentProjectSha256)
            foreach ((string name, string expected) in ApprovedRoslynAnalyzerProjectProperties)
                if (!properties.TryGetValue(name, out string? actual) || actual != expected)
                    throw new InvalidDataException("Pinned Roslyn analyzer project property profile is incomplete or changed: " + name);

        if (hasConditionalSdkRoslynPackage != hasInactiveSdkRoslynMetadataGroup ||
            hasConditionalSdkRoslynPackage != hasSdkRoslynHostImport)
            throw new InvalidDataException("The pinned Roslyn package, inactive AssemblyMetadata group and SDK Roslyn import must appear together.");
        if ((hasConditionalSdkRoslynPackage || hasInactiveSdkRoslynMetadataGroup || hasSdkRoslynHostImport) && !useSdkRoslynFalseProfile)
            throw new InvalidDataException("Conditional Roslyn selection requires capture profile v5.");

        Require(properties, "TargetFramework", targetFramework);
        string? Incoming(string name) => incomingGlobalProperties?
            .SingleOrDefault(value => value.Name == name)?.Value;
        // Omission follows the pinned SDK's effective 15.0 default. Explicit 13.0
        // is carried only by capture v6 and parsed with the C# 13 grammar downstream.
        string effectiveLanguageVersion = Incoming("LangVersion") ?? properties.GetValueOrDefault("LangVersion", "15.0");
        if (effectiveLanguageVersion is not ("13.0" or "15.0") ||
            (effectiveLanguageVersion == "13.0" && !useProjectLanguageVersionSchema))
            throw new InvalidDataException("LangVersion must be omitted or explicitly set to supported 13.0 or 15.0 in capture v6/v7.");
        // Microsoft.NET.Sdk defaults Compile discovery to enabled. The isolated
        // evaluation below remains authoritative and must resolve to this value.
        string defaultCompileItems = properties.GetValueOrDefault("EnableDefaultCompileItems", "true");
        if (defaultCompileItems is not ("true" or "false"))
            throw new InvalidDataException("EnableDefaultCompileItems must be true or false.");
        string implicitUsings = Incoming("ImplicitUsings") ?? properties.GetValueOrDefault("ImplicitUsings", string.Empty);
        if (implicitUsings is not ("" or "disable" or "enable"))
            throw new InvalidDataException("ImplicitUsings must evaluate to disable or enable.");
        string implicitUsingsMode = implicitUsings == "enable" ? "enable" : "disable";
        string nullable = Incoming("Nullable") ?? properties.GetValueOrDefault("Nullable", string.Empty);
        if (nullable is not ("" or "disable" or "enable"))
            throw new InvalidDataException("Nullable must evaluate to disable or enable.");
        string nullableMode = nullable == "enable" ? "enable" : "disable";
        string outputType = Incoming("OutputType") ?? properties.GetValueOrDefault("OutputType", "Library");
        if (outputType is not ("Library" or "Exe") || (outputType == "Exe" && !useProjectOutputTypeSchema))
            throw new InvalidDataException("OutputType must be Library in legacy captures; capture v7 supports only Library or Exe.");
        string generateAssemblyInfo = properties.GetValueOrDefault("GenerateAssemblyInfo",
            capturedBuildImports.Any(input => input.Capture.Path == "Directory.Build.props") ? "false" : "true");
        if (generateAssemblyInfo is not ("true" or "false"))
            throw new InvalidDataException("GenerateAssemblyInfo must evaluate to true or false.");
        string generateTargetFrameworkAttribute = properties.GetValueOrDefault("GenerateTargetFrameworkAttribute",
            capturedBuildImports.Any(input => input.Capture.Path == "Directory.Build.props") ? "false" : "true");
        bool importedBuildProps = capturedBuildImports.Any(input => input.Capture.Path == "Directory.Build.props");
        if (importedBuildProps && (generateAssemblyInfo != "false" || generateTargetFrameworkAttribute != "false"))
            throw new InvalidDataException("Approved Directory.Build.props generation switches must remain false after project evaluation.");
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

        List<string> modeledCompilePaths = [];
        HashSet<string> modeledCompilePathSet = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement item in compileItems)
        {
            string include = item.Attribute("Include")!.Value.Trim();
            if (include.Length is < 1 or > MaxCompileIncludePatternLength || include.Contains('$') ||
                include.Contains('%') || include.Contains('?') || include.Contains(';'))
                throw ProjectLocationError(project, item, "Compile Include must be a bounded relative path without properties, items, lists or '?' wildcards: " + include);
            string normalizedInclude = include.Replace('\\', '/');
            if (normalizedInclude.Contains('*'))
            {
                if (!TryParseBoundedCompileGlob(normalizedInclude, out string relativeDirectory))
                    throw ProjectLocationError(project, item, "Compile glob must be a nonrecursive leaf *.cs pattern under a safe relative directory: " + include);
                string searchDirectory = relativeDirectory.Length == 0 ? projectRoot :
                    Path.GetFullPath(Path.Combine(projectRoot, relativeDirectory.Replace('/', Path.DirectorySeparatorChar)));
                if (!IsSameOrUnder(projectRoot, searchDirectory))
                    throw ProjectLocationError(project, item, "Compile glob directory escapes the project root: " + include);
                if (!Directory.Exists(searchDirectory)) continue;
                EnsureNoReparse(searchDirectory);
                foreach (string match in Directory.EnumerateFiles(searchDirectory, "*.cs", SearchOption.TopDirectoryOnly)
                    .Where(path => Path.GetExtension(path).Equals(".cs", StringComparison.Ordinal))
                    .Select(Path.GetFullPath).Order(PathComparer))
                {
                    EnsureNoReparse(match);
                    AddModeledCompilePath(match, item);
                }
            }
            else
            {
                if (Path.IsPathRooted(normalizedInclude) || !SafeRelative(normalizedInclude))
                    throw ProjectLocationError(project, item, "Explicit Compile Include must be a safe relative file path: " + include);
                string fullPath = Path.GetFullPath(Path.Combine(projectRoot,
                    normalizedInclude.Replace('/', Path.DirectorySeparatorChar)));
                if (!IsUnder(projectRoot, fullPath))
                    throw ProjectLocationError(project, item, "Explicit Compile Include escapes the project root: " + include);
                AddModeledCompilePath(fullPath, item);
            }
        }
        void AddModeledCompilePath(string fullPath, XElement item)
        {
            string relative = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
            if (!SafeRelative(relative) || relative.Length > MaxCompileIncludePatternLength || relative.Any(char.IsControl) ||
                !Path.GetExtension(relative).Equals(".cs", StringComparison.Ordinal) || !modeledCompilePathSet.Add(relative))
                throw ProjectLocationError(project, item, "Compile Include expansion contains an unsafe, non-C# or duplicate path: " + relative);
            FileInfo file = new(fullPath);
            if (!file.Exists || file.Length is < 1 or > MaxSourceFileBytes)
                throw ProjectLocationError(project, item, "Compile Include expansion found a missing, empty or oversized source: " + relative);
            if (modeledCompilePaths.Count >= MaxFiles)
                throw ProjectLocationError(project, item, "Compile Include expansion exceeds the 2,048 file cap.");
            modeledCompilePaths.Add(fullPath);
        }
        void VerifyCompileGlobMembership()
        {
            foreach (XElement item in compileItems)
            {
                string normalized = item.Attribute("Include")!.Value.Trim().Replace('\\', '/');
                if (!TryParseBoundedCompileGlob(normalized, out string relativeDirectory)) continue;
                string directory = relativeDirectory.Length == 0 ? projectRoot : Path.GetFullPath(Path.Combine(
                    projectRoot, relativeDirectory.Replace('/', Path.DirectorySeparatorChar)));
                string[] current = Directory.Exists(directory)
                    ? Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly)
                        .Where(path => Path.GetExtension(path).Equals(".cs", StringComparison.Ordinal))
                        .Select(Path.GetFullPath).Order(PathComparer).ToArray()
                    : [];
                string[] modeled = modeledCompilePaths.Where(path => Path.GetDirectoryName(path) is { } parent &&
                    Path.GetFullPath(parent).Equals(Path.GetFullPath(directory),
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    .Order(PathComparer).ToArray();
                if (!current.SequenceEqual(modeled, PathComparer))
                    throw ProjectLocationError(project, item, "Compile glob directory membership changed during capture: " + normalized);
            }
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
            ["LangVersion"] = effectiveLanguageVersion,
            ["EnableDefaultCompileItems"] = defaultCompileItems,
            ["ImplicitUsings"] = implicitUsings,
            ["Nullable"] = nullable,
            ["OutputType"] = outputType,
            ["GenerateAssemblyInfo"] = generateAssemblyInfo,
            ["GenerateTargetFrameworkAttribute"] = generateTargetFrameworkAttribute,
            ["AllowUnsafeBlocks"] = allowUnsafe,
            ["CheckForOverflowUnderflow"] = "false"
        };
        if (incomingGlobalProperties is not null)
            foreach (CSharpHlsProjectGlobalPropertyV1 property in incomingGlobalProperties)
                expectedProperties[property.Name] = property.Value;
        if (properties.ContainsKey("IsRoslynComponent"))
            expectedProperties.Add("IsRoslynComponent", "true");
        if (projectSha256 == ApprovedRoslynComponentProjectSha256)
        {
            expectedProperties.Add("EnforceExtendedAnalyzerRules", "true");
            expectedProperties.Add("GeneratePackageOnBuild", "false");
            expectedProperties.Add("NoWarn", "1701;1702;RS2007");
        }
        foreach (XElement item in projectReferences)
        {
            IReadOnlyList<string> explicitRemovals = ExplicitProjectReferenceGlobalPropertiesToRemove(project, item);
            IReadOnlyList<CSharpHlsProjectGlobalPropertyV1> explicitAdditions =
                ExplicitProjectReferenceGlobalPropertiesToAdd(project, item);
            if (explicitRemovals.Contains("TargetFramework", StringComparer.OrdinalIgnoreCase) ||
                explicitRemovals.Contains("Configuration", StringComparer.OrdinalIgnoreCase) ||
                explicitRemovals.Contains("UseSdkRoslynForCompanion", StringComparer.OrdinalIgnoreCase))
                throw ProjectLocationError(project, item,
                    "ProjectReference GlobalPropertiesToRemove cannot remove a Core-selected TFM, configuration or compiler-selection global.");
            if (explicitRemovals.Count > 0 && !useProjectOutputTypeSchema)
                throw ProjectLocationError(project, item,
                    "Non-empty ProjectReference GlobalPropertiesToRemove requires capture v9 typed project-node metadata.");
            string include = item.Attribute("Include")!.Value.Trim().Replace('\\', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(include) || include.Contains('*') || include.Contains('?') ||
                Path.IsPathRooted(include) || include.Contains('$') || include.Contains('%') ||
                Path.GetExtension(include) != ".csproj")
                throw ProjectLocationError(project, item, "ProjectReference Include must be an explicit relative .csproj path.");
            string childPath = Path.GetFullPath(Path.Combine(projectRoot, include));
            if (!IsUnder(graphRoot, childPath))
                throw new InvalidDataException("ProjectReference path must remain beneath the captured graph root.");
            EnsureNoReparse(childPath);
            string declaredChildTfm = ReadDeclaredSingleTargetFramework(childPath);
            if (declaredChildTfm != "netstandard2.0")
            {
                string childReferencePack = PinnedReferencePackForTfm(dotnetRoot, declaredChildTfm);
                if (!Directory.Exists(childReferencePack))
                    throw ProjectLocationError(project, item,
                        "The pinned SDK bundle does not contain the child's framework reference pack: " + declaredChildTfm);
            }
        }
        CSharpHlsNetStandardReferenceClosureV1? frameworkReferenceClosure = null;
        string? netStandardNuGetPackageRoot = FindNetStandardNuGetPackageRoot(project, graphRoot);
        string? graphProjectExtensionsPath = null;
        (string Path, string Sha256)? graphAssetsPin = null;
        if (netStandardNuGetPackageRoot is not null)
        {
            graphProjectExtensionsPath = Path.GetFullPath(Path.Combine(projectRoot, "obj"));
            string graphAssetsPath = Path.Combine(graphProjectExtensionsPath, "project.assets.json");
            FileInfo graphAssetsInfo = new(graphAssetsPath);
            if (!graphAssetsInfo.Exists || graphAssetsInfo.Length is < 1 or > 64L * 1024 * 1024)
                throw new InvalidDataException("A restored project.assets.json is required for a graph containing netstandard2.0.");
            graphAssetsPin = (graphAssetsPath, Sha(ReadCaptureFile(graphAssetsPath, 64L * 1024 * 1024)));
        }
        if (netStandardProject)
        {
            frameworkReferenceClosure = CSharpHlsNetStandardReferenceClosureV1.Capture(project,
                configuration, sdkVersion, dotnetRoot, expectedProperties,
                allowApprovedDirectoryBuildImports: capturedBuildImports.Count > 0,
                useSdkRoslynForCompanionFalseProfile: useSdkRoslynFalseProfile);
            referencePack = frameworkReferenceClosure.ReferenceDirectory;
            if (!string.Equals(Path.TrimEndingDirectorySeparator(netStandardNuGetPackageRoot ?? ""),
                    Path.TrimEndingDirectorySeparator(frameworkReferenceClosure.NuGetPackageRoot),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Netstandard package root changed during framework reference capture.");
            EnsureNoReparse(referencePack);
        }
        var initialEditorConfigProbes = CaptureEditorConfigProbes(projectRoot, modeledCompilePaths);
        VerifyProjectPin();
        CSharpHlsMsBuildEvaluationV1 initialEvaluation = CSharpHlsMsBuildEvaluatorV1.Evaluate(project,
            targetFramework, configuration, sdkVersion, null, null, null, null, null, expectedProperties, dotnetRoot,
            allowApprovedDirectoryBuildImports: capturedBuildImports.Count > 0,
            useSdkRoslynForCompanionFalseProfile: useSdkRoslynFalseProfile,
            setTargetFrameworkGlobally: setTargetFrameworkGlobally,
            nuGetPackageRootForReferenceQuery: netStandardNuGetPackageRoot,
            projectExtensionsPathForEvaluation: graphProjectExtensionsPath,
            incomingGlobalProperties: incomingGlobalProperties);
        // Retain ancestor membership, including absent editorconfig files,
        // across the subsequent evaluation and final capture.
        VerifyEditorConfigProbes(initialEditorConfigProbes);
        var editorConfigProbes = CaptureEditorConfigProbes(projectRoot, initialEvaluation.CompileFiles);
        // Capture evaluated analyzer configuration immediately after evaluation,
        // before source and package capture can observe a different file.
        var capturedAnalyzerConfigs = CaptureGeneratorFiles(initialEvaluation.AnalyzerConfigFiles, projectRoot,
            "analyzer-configs", 256, 4 * 1024 * 1024, 4 * 1024 * 1024,
            path => Path.GetExtension(path) is ".editorconfig" or ".globalconfig");
        VerifyEditorConfigProbes(editorConfigProbes);
        VerifyProjectPin();
        VerifyBuildImportPins(capturedBuildImports);
        if (initialEvaluation.CompileFiles.Count is < 1 or > MaxFiles)
            throw new InvalidDataException("Pinned SDK Compile item count is outside limits.");
        VerifyModeledCompileSet(initialEvaluation.CompileFiles, modeledCompilePaths, defaultCompileItems,
            capturedBuildImports.Any(input => input.Capture.Path == "Directory.Build.targets"));
        VerifyCompileGlobMembership();
        if (appendedDefineConstants.Any(symbol => !initialEvaluation.Defines.Contains(symbol, StringComparer.Ordinal)))
            throw new InvalidDataException("Pinned SDK evaluation did not preserve every literal DefineConstants append symbol.");

        List<CSharpHlsSnapshotFileV1> sources = [];
        List<(string Path, string Sha256)> capturedFilePins = [];
        if (frameworkReferenceClosure is not null)
            capturedFilePins.AddRange(frameworkReferenceClosure.PhysicalPins);
        if (graphAssetsPin is { } assetsPin)
            capturedFilePins.Add(assetsPin);
        HashSet<string> sourceNames = new(StringComparer.OrdinalIgnoreCase);
        long sourceTotal = 0;
        Dictionary<string, CSharpHlsMsBuildGeneratedCompileSourceV1> sdkGeneratedSources =
            initialEvaluation.GeneratedCompileSources.ToDictionary(source => source.Path, StringComparer.Ordinal);
        foreach (string evaluatedPath in initialEvaluation.CompileFiles)
        {
            string fullPath = Path.GetFullPath(evaluatedPath);
            if (!IsUnder(projectRoot, fullPath) || Path.GetExtension(fullPath) != ".cs")
                throw new InvalidDataException("Evaluated Compile source escapes the project root or is not a .cs file: " + evaluatedPath);
            EnsureNoReparse(fullPath);
            string relative = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase))
            {
                string generatedPath = SdkGeneratedSourcePrefix + relative[4..];
                if (!sdkGeneratedSources.TryGetValue(generatedPath, out CSharpHlsMsBuildGeneratedCompileSourceV1? generated))
                    throw new InvalidDataException("Restored project obj contains an unmodeled Compile source: " + relative);
                FileInfo generatedInfo = new(fullPath);
                if (!generatedInfo.Exists || generatedInfo.Length is < 1 or > MaxSourceFileBytes)
                    throw new InvalidDataException("Restored SDK-generated Compile source is missing, empty or oversized: " + relative);
                byte[] generatedBytes = ReadCaptureFile(fullPath, MaxSourceFileBytes);
                if (generatedBytes.Length != generatedInfo.Length || Sha(generatedBytes) != generated.Sha256 ||
                    !generatedBytes.AsSpan().SequenceEqual(Convert.FromBase64String(generated.Base64)))
                    throw new InvalidDataException("Restored project SDK-generated Compile bytes differ from the pinned SDK evaluation: " + relative);
                capturedFilePins.Add((fullPath, generated.Sha256));
                continue;
            }
            if (!SafeRelative(relative) || !sourceNames.Add(relative))
                throw new InvalidDataException("Unsafe or duplicate Compile path: " + relative);
            FileInfo info = new(fullPath);
            if (!info.Exists || info.Length is < 1 or > MaxSourceFileBytes)
                throw new InvalidDataException("Missing, empty or oversized Compile source: " + relative);
            byte[] bytes = ReadCaptureFile(fullPath, MaxSourceFileBytes);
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
            byte[] bytes = ReadCaptureFile(file, 32L * 1024 * 1024);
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
            byte[] bytes = ReadCaptureFile(fullPath, 32L * 1024 * 1024);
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
            capturedAnalyzerConfigs,
            CaptureGeneratorFiles(initialEvaluation.EmbeddedFiles, projectRoot, "embedded", 256, 16 * 1024 * 1024, 16 * 1024 * 1024),
            evaluatedAnalyzerDependencies);
        if (generatorInputs.Analyzers.Count == 0 && generatorInputs.AdditionalFiles.Count == 0 &&
            generatorInputs.AnalyzerConfigs.Count == 0 && generatorInputs.EmbeddedFiles.Count == 0 &&
            generatorInputs.AnalyzerDependencies is not { Count: > 0 })
            generatorInputs = null;
        CSharpHlsNuGetBuildEffectProfileV1? nuGetBuildEffects = CaptureNuGetBuildEffectProfile(
            packageCapture, initialEvaluation, projectRoot);
        if (nuGetBuildEffects is not null)
        {
            if (!useProjectOutputTypeSchema)
                throw new InvalidDataException("NuGet build-effect profile v1 currently requires capture v7 outputType and language-version bindings.");
            if (generatorInputs is null)
                throw new InvalidDataException("NuGet build effects require a generator-input record to preserve node lineage.");
            generatorInputs = generatorInputs with { NuGetBuildEffects = nuGetBuildEffects };
            _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV3(generatorInputs);
        }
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
            expectedAdditionalFiles, null, expectedEmbeddedFiles, expectedProperties, dotnetRoot,
            allowApprovedDirectoryBuildImports: capturedBuildImports.Count > 0,
            useSdkRoslynForCompanionFalseProfile: useSdkRoslynFalseProfile,
            setTargetFrameworkGlobally: setTargetFrameworkGlobally,
            nuGetPackageRootForReferenceQuery: netStandardNuGetPackageRoot,
            projectExtensionsPathForEvaluation: graphProjectExtensionsPath,
            incomingGlobalProperties: incomingGlobalProperties);
        VerifyEditorConfigProbes(editorConfigProbes);
        VerifyProjectPin();
        VerifyBuildImportPins(capturedBuildImports);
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
            !initialEvaluation.EmbeddedFiles.SequenceEqual(evaluation.EmbeddedFiles, PathComparer) ||
            !initialEvaluation.EmbeddedResourceFiles.SequenceEqual(evaluation.EmbeddedResourceFiles, PathComparer) ||
            !NuGetEffectPropertiesEqual(initialEvaluation.EvaluatedProperties, evaluation.EvaluatedProperties))
            throw new InvalidDataException("Pinned SDK generator input items changed between project evaluations.");
        VerifyModeledCompileSet(evaluation.CompileFiles, modeledCompilePaths, defaultCompileItems,
            capturedBuildImports.Any(input => input.Capture.Path == "Directory.Build.targets"));
        VerifyCompileGlobMembership();
        string compileItemMode = defaultCompileItems == "true" ? "SdkDefaults" : "ExplicitIncludes";
        List<CSharpHlsProjectNodeSnapshotV1> capturedProjectReferences = [];
        HashSet<string> childCompileFiles = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (XElement item in projectReferences)
        {
            IReadOnlyList<string> explicitRemovals = ExplicitProjectReferenceGlobalPropertiesToRemove(project, item);
            IReadOnlyList<CSharpHlsProjectGlobalPropertyV1> explicitAdditions =
                ExplicitProjectReferenceGlobalPropertiesToAdd(project, item);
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
            string childTargetFramework = ReadDeclaredSingleTargetFramework(childProjectPath);
            string childReferencePack = childTargetFramework == "netstandard2.0"
                ? Path.Combine(Path.GetDirectoryName(childProjectPath)!, "obj")
                : PinnedReferencePackForTfm(dotnetRoot, childTargetFramework);
            CSharpHlsProjectCaptureResultV1 childCapture = CaptureGraph(childProjectPath, childTargetFramework,
                configuration, childReferencePack, sdkVersion, activeProjects, capturedProjects, graphRoot, depth + 1,
                dotnetRoot, explicitGraphRoot, useSdkRoslynFalseProfile, useProjectLanguageVersionSchema,
                useProjectOutputTypeSchema, setTargetFrameworkGlobally, explicitAdditions);
            if (childCapture.BuildImports is not null)
                capturedBuildImports.AddRange(childCapture.BuildImports.Select(row => new CapturedBuildImportInputV1(
                    row, null)));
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
                child.ProjectReferences ?? [], GeneratorInputs: child.GeneratorInputs,
                FrameworkReferenceProfile: child.InternalFrameworkReferenceProfile,
                NullableMode: child.NullableMode, ImplicitUsingsMode: child.ImplicitUsingsMode,
                LanguageVersion: useProjectLanguageVersionSchema ? child.LanguageVersion ?? "15.0" : null,
                OutputType: useProjectOutputTypeSchema ? child.OutputType ?? "Library" : null,
                GlobalPropertiesToRemove: useProjectOutputTypeSchema
                    ? explicitRemovals : null,
                GlobalPropertiesToAdd: explicitAdditions.Count > 0 ? explicitAdditions : null));
        }
        if (initialEvaluation.CompileFiles.Any(path => childCompileFiles.Contains(Path.GetFullPath(path))))
            throw new InvalidDataException("Parent SDK Compile set overlaps a referenced project's source files; project nodes must remain separate compilations.");
        bool hasEnabledCompilerMode = nullableMode == "enable" || implicitUsingsMode == "enable" ||
            capturedProjectReferences.Any(node => NodeHasEnabledCompilerMode(node));
        bool useV3Capture = explicitGraphRoot is not null || hasEnabledCompilerMode || capturedBuildImports.Count > 0 ||
            useProjectLanguageVersionSchema || useProjectOutputTypeSchema;
        static bool NodeHasEnabledCompilerMode(CSharpHlsProjectNodeSnapshotV1 node) =>
            node.NullableMode == "enable" || node.ImplicitUsingsMode == "enable" ||
            node.ProjectReferences.Any(NodeHasEnabledCompilerMode);
        static CSharpHlsProjectNodeSnapshotV1 NormalizeCompilerModes(CSharpHlsProjectNodeSnapshotV1 node) =>
            node with { NullableMode = node.NullableMode ?? "disable",
                ImplicitUsingsMode = node.ImplicitUsingsMode ?? "disable",
                ProjectReferences = node.ProjectReferences.Select(NormalizeCompilerModes).ToArray() };
        static CSharpHlsProjectNodeSnapshotV1 ClearCompilerModes(CSharpHlsProjectNodeSnapshotV1 node) =>
            node with { NullableMode = null, ImplicitUsingsMode = null,
                ProjectReferences = node.ProjectReferences.Select(ClearCompilerModes).ToArray() };
        IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> captureProjectReferences = useV3Capture
            ? capturedProjectReferences.Select(NormalizeCompilerModes).ToArray()
            : capturedProjectReferences.Select(ClearCompilerModes).ToArray();
        CSharpHlsSnapshotV1 snapshot = new CSharpHlsSnapshotV1("ProjectEvaluated", assemblyName, sources[0].Path,
            sources, references, evaluation.Defines, projectRoot, targetFramework, projectSha256,
            compileItemMode, captureProjectReferences, GeneratorInputs: generatorInputs,
            NullableMode: useV3Capture ? nullableMode : null,
            ImplicitUsingsMode: useV3Capture ? implicitUsingsMode : null,
            LanguageVersion: useProjectLanguageVersionSchema ? effectiveLanguageVersion : null,
            OutputType: useProjectOutputTypeSchema ? outputType : null,
            InternalFrameworkReferenceProfile: frameworkReferenceClosure?.Profile);
        if (!useV3Capture)
            snapshot = snapshot with
            {
                NullableMode = null,
                ImplicitUsingsMode = null,
                ProjectReferences = captureProjectReferences
            };
        bool hasFrameworkReferenceProfile = ContainsFrameworkReferenceProfiles(captureProjectReferences);
        bool hasIncomingGlobalProperties = ContainsIncomingGlobalProperties(captureProjectReferences);
        string captureSchema = hasIncomingGlobalProperties ? SchemaWithIncomingGlobalProperties :
            hasFrameworkReferenceProfile
            ? SchemaWithFrameworkReferenceProfile : useProjectOutputTypeSchema && captureProjectReferences.Count > 0
            ? SchemaWithProjectEdgeMetadata : nuGetBuildEffects is not null ? SchemaWithNuGetBuildEffects :
            useProjectOutputTypeSchema ? SchemaWithProjectOutputType :
            useProjectLanguageVersionSchema ? SchemaWithProjectLanguageVersion :
            explicitGraphRoot is not null ? SchemaWithGraphRoot :
            useV3Capture ? SchemaWithCompilerProfile : Schema;
        IReadOnlyList<CSharpHlsBuildImportCaptureV1>? importRows = useV3Capture
            ? capturedBuildImports.Select(input => input.Capture)
                .OrderBy(row => row.ProjectSha256, StringComparer.Ordinal)
                .ThenBy(row => row.Path, StringComparer.Ordinal).ToArray()
            : null;
        VerifyEditorConfigProbes(initialEditorConfigProbes);
        VerifyEditorConfigProbes(editorConfigProbes);
        VerifyProjectPin();
        VerifyBuildImportPins(capturedBuildImports);
        VerifyCompileGlobMembership();
        foreach ((string path, string sha256) in capturedFilePins)
            VerifyCapturedFilePin(path, sha256);
        VerifyBuildImportClosurePins(capturedBuildImports, projectSha256, projectRoot, captureProjectReferences);
        CSharpHlsProjectCaptureResultV1 capture = new(captureSchema, "CapturedSdkEvaluatedCompileItems", "ProjectEvaluated", targetFramework,
            configuration, sdkVersion, projectSha256, snapshot, importRows);
        if (hasIncomingGlobalProperties)
            ValidateIncomingGlobalProperties(capture);
        return capture;
    }

    private static readonly HashSet<string> AllowedProperties = new(StringComparer.Ordinal)
    {
        "TargetFramework", "LangVersion", "EnableDefaultCompileItems", "ImplicitUsings", "Nullable",
        "OutputType", "GenerateAssemblyInfo", "GenerateTargetFrameworkAttribute", "AllowUnsafeBlocks", "CheckForOverflowUnderflow",
        "AssemblyName", "DefineConstants"
    };
    private static readonly string[] RoslynAnalyzerProjectPropertyNames =
        ["IsRoslynComponent", "EnforceExtendedAnalyzerRules", "GeneratePackageOnBuild", "NoWarn"];
    private static readonly IReadOnlyDictionary<string, string> ApprovedRoslynAnalyzerProjectProperties =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["IsRoslynComponent"] = "true",
            ["EnforceExtendedAnalyzerRules"] = "true",
            ["GeneratePackageOnBuild"] = "false",
            ["NoWarn"] = "$(NoWarn);RS2007"
        };

    private static bool IsApprovedRoslynAnalyzerProperty(string projectSha256, string name, string value) =>
        projectSha256 == ApprovedRoslynComponentProjectSha256 &&
        ApprovedRoslynAnalyzerProjectProperties.TryGetValue(name, out string? expected) && value == expected;

    private static bool IsApprovedRoslynAnalyzerPackageReference(string projectSha256, XElement item) =>
        projectSha256 == ApprovedRoslynComponentProjectSha256 && item.Attributes().Count() == 3 &&
        item.Attribute("Include")?.Value == "Microsoft.CodeAnalysis.CSharp" &&
        item.Attribute("Version")?.Value == "5.12.0" && item.Attribute("PrivateAssets")?.Value == "all";

    private sealed record CapturedBuildImportInputV1(CSharpHlsBuildImportCaptureV1 Capture, string? FilePath);

    /// <summary>Strictly validates the v3 imported-build closure before capture data enters another Core route.</summary>
    public static void ValidateBuildImportClosure(CSharpHlsProjectCaptureResultV1 capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ValidateGraphRootCapture(capture);
        ValidateFrameworkReferenceProfiles(capture);
        if (capture.SchemaVersion == SchemaWithIncomingGlobalProperties)
            ValidateIncomingGlobalProperties(capture);
        if (capture.SchemaVersion != SchemaWithBuildImports)
        {
            if (capture.SchemaVersion is SchemaWithGraphRoot or SchemaWithSdkRoslynFalseProfile or SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties)
            {
                ValidateBuildImportRows(capture);
                return;
            }
            if (capture.BuildImports is not null)
                throw new InvalidDataException("Only capture v3 can carry a build-import closure.");
            return;
        }
        // Earlier compiler-profile v3 captures predate buildImports. Preserve those
        // captures; newly emitted captures include the array (empty when no imports).
        if (capture.BuildImports is null) return;
        ValidateBuildImportRows(capture);
    }

    private static void ValidateBuildImportRows(CSharpHlsProjectCaptureResultV1 capture)
    {
        if (capture.BuildImports is null) return;
        if (capture.BuildImports.Count > MaxBuildImportRows)
            throw new InvalidDataException("Capture v3 buildImports exceeds its row bound.");
        HashSet<string> projectShas = new(StringComparer.OrdinalIgnoreCase) { NormalizeSha256(capture.ProjectSha256) };
        void AddNodes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes ?? [])
            {
                if (node is null || !IsSha256(node.ProjectSha256))
                    throw new InvalidDataException("Capture build-import owner project identity is invalid.");
                projectShas.Add(NormalizeSha256(node.ProjectSha256));
                AddNodes(node.ProjectReferences);
            }
        }
        AddNodes(capture.Snapshot?.ProjectReferences);
        string? previousProject = null;
        string? previousPath = null;
        long totalBytes = 0;
        HashSet<string> unique = new(StringComparer.OrdinalIgnoreCase);
        foreach (CSharpHlsBuildImportCaptureV1 row in capture.BuildImports)
        {
            if (row is null || !IsSha256(row.ProjectSha256) || !projectShas.Contains(NormalizeSha256(row.ProjectSha256)) ||
                row.Path is not ("Directory.Build.props" or "Directory.Build.targets") &&
                !((capture.SchemaVersion is SchemaWithSdkRoslynFalseProfile or SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties) &&
                      capture.UseSdkRoslynForCompanion == false && row.Path == "SdkRoslynHost.targets") ||
                !IsSha256(row.Sha256) || string.IsNullOrWhiteSpace(row.Base64) ||
                !unique.Add(NormalizeSha256(row.ProjectSha256) + "/" + row.Path))
                throw new InvalidDataException("Capture build-import row has an unknown owner, path, duplicate or malformed SHA.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(row.Base64); }
            catch (FormatException error) { throw new InvalidDataException("Capture build-import bytes are not valid base64.", error); }
            if (bytes.Length is < 1 or > MaxBuildImportBytes || Convert.ToBase64String(bytes) != row.Base64 ||
                Sha(bytes) != NormalizeSha256(row.Sha256))
                throw new InvalidDataException("Capture build-import bytes differ from their canonical Base64 or SHA-256 pin.");
            ValidateApprovedBuildImportShape(row.Path, bytes);
            totalBytes += bytes.Length;
            if (totalBytes > MaxBuildImportRows * MaxBuildImportBytes)
                throw new InvalidDataException("Capture build-import closure exceeds its aggregate byte cap.");
            string owner = NormalizeSha256(row.ProjectSha256);
            if (previousProject is not null && (StringComparer.Ordinal.Compare(previousProject, owner) > 0 ||
                (previousProject == owner && StringComparer.Ordinal.Compare(previousPath, row.Path) >= 0)))
                throw new InvalidDataException("Capture build-import rows must be sorted by project SHA and virtual path.");
            previousProject = owner;
            previousPath = row.Path;
        }
    }

    /// <summary>Validates the explicit v4 graph boundary without relying on the original filesystem.</summary>
    public static void ValidateGraphRootCapture(CSharpHlsProjectCaptureResultV1 capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        if (capture.SchemaVersion is SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties)
        {
            if (capture.Snapshot?.ProjectReferences is not { Count: > 0 })
                throw new InvalidDataException("Capture v9 requires a non-empty ProjectReference graph.");
            void ValidateEdges(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
            {
                if (nodes is null)
                    throw new InvalidDataException("Capture v9 ProjectReference node has a null ProjectReferences collection.");
                foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes)
                {
                    if (node is null || node.ProjectReferences is null || node.GlobalPropertiesToRemove is null ||
                        !node.GlobalPropertiesToRemove.SequenceEqual(node.GlobalPropertiesToRemove
                            .Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
                        node.GlobalPropertiesToRemove.Count > 32 ||
                        node.GlobalPropertiesToRemove.Any(name => string.IsNullOrEmpty(name) || name.Length > 128 ||
                            !(name[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_') ||
                            name.Any(character => !(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))) ||
                        node.GlobalPropertiesToRemove.Distinct(StringComparer.OrdinalIgnoreCase).Count() != node.GlobalPropertiesToRemove.Count)
                        throw new InvalidDataException("Capture v9 requires canonical bounded GlobalPropertiesToRemove on every ProjectReference node.");
                    ValidateEdges(node.ProjectReferences);
                }
            }
            ValidateEdges(capture.Snapshot.ProjectReferences);
        }
        if (capture.SchemaVersion is SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties)
        {
            ValidateNuGetBuildEffectProfiles(capture);
            if (capture.UseSdkRoslynForCompanion is not (null or false))
                throw new InvalidDataException("Capture v6/v7/v8 only admits the fixed UseSdkRoslynForCompanion=false profile.");
            ValidateProjectLanguageVersionCapture(capture);
            if (capture.SchemaVersion is SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties)
                ValidateProjectOutputTypeCapture(capture);
            if (capture.BuildImports is null)
                throw new InvalidDataException("Capture v6/v7/v8 requires an explicit buildImports array, including when empty.");
            if (capture.GraphRoot is null) return;
        }
        else if (capture.SchemaVersion is not (SchemaWithGraphRoot or SchemaWithSdkRoslynFalseProfile))
        {
            if (capture.GraphRoot is not null || capture.UseSdkRoslynForCompanion is not null)
                throw new InvalidDataException("Only capture v4/v5 can carry a graph boundary or SDK Roslyn selection marker.");
            return;
        }
        if (capture.SchemaVersion == SchemaWithGraphRoot && capture.UseSdkRoslynForCompanion is not null)
            throw new InvalidDataException("Capture v4 cannot carry the v5 SDK Roslyn selection marker.");
        if (capture.SchemaVersion == SchemaWithSdkRoslynFalseProfile && capture.UseSdkRoslynForCompanion != false)
            throw new InvalidDataException("Capture v5 requires useSdkRoslynForCompanion=false.");
        if (capture.BuildImports is null)
            throw new InvalidDataException("Capture v4 requires an explicit buildImports array, including when empty.");
        string graphRoot = capture.GraphRoot ??
            throw new InvalidDataException("Capture v4 requires an explicit graphRoot.");
        if (!IsCanonicalAbsoluteDirectory(graphRoot))
            throw new InvalidDataException("Capture v4 graphRoot must be an absolute path.");
        static bool IsCanonicalAbsoluteDirectory(string path)
        {
            if (IsCanonicalWindowsAbsoluteDirectory(path)) return true;
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return false;
            try
            {
                return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), path,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            }
            catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
            { return false; }
        }
        bool IsWithinGraph(string path) => IsCanonicalAbsoluteDirectory(path) && IsSameOrUnder(graphRoot, path);
        if (capture.Snapshot is null || capture.Snapshot.NullableMode is not ("disable" or "enable") ||
            capture.Snapshot.ImplicitUsingsMode is not ("disable" or "enable") || !IsWithinGraph(capture.Snapshot.SourceRoot))
            throw new InvalidDataException("Capture v4 root project sourceRoot must remain beneath graphRoot.");
        void ValidateNodes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes ?? [])
            {
                if (node is null || node.NullableMode is not ("disable" or "enable") ||
                    node.ImplicitUsingsMode is not ("disable" or "enable") || !IsWithinGraph(node.SourceRoot))
                    throw new InvalidDataException("Capture v4 ProjectReference sourceRoot must remain beneath graphRoot.");
                ValidateNodes(node.ProjectReferences);
            }
        }
        ValidateNodes(capture.Snapshot.ProjectReferences);
    }

    public static void ValidateProjectLanguageVersionCapture(CSharpHlsProjectCaptureResultV1 capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        if (capture.SchemaVersion is not (SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties))
        {
            if (capture.Snapshot?.LanguageVersion is not null || ContainsLanguageVersions(capture.Snapshot?.ProjectReferences) ||
                capture.Snapshot?.OutputType is not null || ContainsOutputTypes(capture.Snapshot?.ProjectReferences))
            throw new InvalidDataException("Captured project language/output types require capture v6/v7/v8.");
            return;
        }
        if (capture.Snapshot is not { } rootSnapshot || !SupportedProjectLanguageVersion(rootSnapshot.LanguageVersion))
            throw new InvalidDataException("Capture v6 requires a supported effective root LangVersion.");
        if (capture.SchemaVersion == SchemaWithProjectLanguageVersion &&
            (capture.Snapshot?.OutputType is not null || ContainsOutputTypes(capture.Snapshot?.ProjectReferences)))
            throw new InvalidDataException("Capture v6 cannot carry project output types; use capture v7.");
        void ValidateNodes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes ?? [])
            {
                if (node is null || !SupportedProjectLanguageVersion(node.LanguageVersion))
                    throw new InvalidDataException("Capture v6 requires a supported effective LangVersion on every project node.");
                ValidateNodes(node.ProjectReferences);
            }
        }
        ValidateNodes(rootSnapshot.ProjectReferences);
    }

    private static bool SupportedProjectLanguageVersion(string? version) => version is "13.0" or "15.0";

    public static void ValidateProjectOutputTypeCapture(CSharpHlsProjectCaptureResultV1 capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        if (capture.SchemaVersion is not (SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties))
        {
            if (capture.Snapshot?.OutputType is not null || ContainsOutputTypes(capture.Snapshot?.ProjectReferences))
                throw new InvalidDataException("Only capture v7 may carry project output types.");
            return;
        }
        if (!SupportedProjectOutputType(capture.Snapshot?.OutputType))
            throw new InvalidDataException("Capture v7 requires root outputType Library or Exe.");
        void ValidateNodes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes ?? [])
            {
                if (node is null || !SupportedProjectOutputType(node.OutputType))
                    throw new InvalidDataException("Capture v7 requires outputType Library or Exe on every ProjectReference node.");
                ValidateNodes(node.ProjectReferences);
            }
        }
        ValidateNodes(capture.Snapshot?.ProjectReferences);
    }

    private static bool ContainsLanguageVersions(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.LanguageVersion is not null || ContainsLanguageVersions(node.ProjectReferences)) == true;

    private static bool ContainsOutputTypes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.OutputType is not null || ContainsOutputTypes(node.ProjectReferences)) == true;

    private static bool ContainsNuGetBuildEffects(CSharpHlsSnapshotV1 snapshot) =>
        snapshot.GeneratorInputs?.NuGetBuildEffects is not null ||
        ContainsNuGetBuildEffects(snapshot.ProjectReferences);

    private static void ValidateFrameworkReferenceProfiles(CSharpHlsProjectCaptureResultV1 capture)
    {
        bool schema = capture.SchemaVersion is SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;
        void ValidateNodes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes ?? [])
            {
                if (node is null)
                    throw new InvalidDataException("Capture project graph contains a null node.");
                if (node.ProjectReferences is null)
                    throw new InvalidDataException("Capture project graph node has a null ProjectReferences collection.");
                if (node.MetadataReferences is null || node.MetadataReferences.Any(reference =>
                        reference is null || reference.Path is null || reference.Sha256 is null || reference.Base64 is null))
                    throw new InvalidDataException("Capture project graph node has a null or malformed metadata reference collection.");
                if (!schema && (node.FrameworkReferenceProfile is not null || node.TargetFramework == "netstandard2.0"))
                    throw new InvalidDataException("netstandard2.0 reference nodes and framework-reference profiles require capture v10.");
                if (schema)
                {
                    CSharpHlsFrameworkReferenceProfileCodecV1.Validate(node.FrameworkReferenceProfile,
                        node.TargetFramework, node.MetadataReferences.Select(reference => (reference.Path, reference.Sha256)));
                    if (node.TargetFramework == "netstandard2.0" &&
                        node.MetadataReferences.Where(reference => reference.Path.StartsWith(
                            CSharpHlsFrameworkReferenceProfileCodecV1.ReferencePrefix, StringComparison.Ordinal))
                        .Select(reference => (long)Convert.FromBase64String(reference.Base64).Length).Sum() !=
                        node.FrameworkReferenceProfile!.ReferenceBytes)
                        throw new InvalidDataException("Capture framework reference byte total differs from the pinned profile.");
                }
                ValidateNodes(node.ProjectReferences);
            }
        }
        ValidateNodes(capture.Snapshot?.ProjectReferences);
    }

    private static bool ContainsNuGetBuildEffects(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.GeneratorInputs?.NuGetBuildEffects is not null ||
            ContainsNuGetBuildEffects(node.ProjectReferences)) == true;

    private static bool ContainsFrameworkReferenceProfiles(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is not null && (node.FrameworkReferenceProfile is not null ||
            ContainsFrameworkReferenceProfiles(node.ProjectReferences))) == true;

    private static bool ContainsIncomingGlobalProperties(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is not null && (node.GlobalPropertiesToAdd is { Count: > 0 } ||
            ContainsIncomingGlobalProperties(node.ProjectReferences))) == true;

    private static void ValidateIncomingGlobalProperties(CSharpHlsProjectCaptureResultV1 capture)
    {
        if (capture.SchemaVersion != SchemaWithIncomingGlobalProperties ||
            capture.Snapshot.ProjectReferences is not { Count: > 0 })
            throw new InvalidDataException("Capture v11 requires a ProjectReference graph with incoming global properties.");
        void Visit(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes)
            {
                if (node is null || node.GlobalPropertiesToAdd is null ||
                    !CSharpHlsProjectGlobalPropertyContractV1.IsValid(node.GlobalPropertiesToAdd) ||
                    node.ProjectReferences is null)
                    throw new InvalidDataException("Capture v11 requires canonical typed incoming global properties and child arrays.");
                Visit(node.ProjectReferences);
            }
        }
        Visit(capture.Snapshot.ProjectReferences);
        if (!ContainsIncomingGlobalProperties(capture.Snapshot.ProjectReferences))
            throw new InvalidDataException("Capture v11 requires at least one non-empty incoming global-property edge.");
    }

    private static void ValidateNuGetBuildEffectProfiles(CSharpHlsProjectCaptureResultV1 capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        bool found = false;
        void ValidateGeneratorInputs(CSharpHlsGeneratorInputCaptureV1? inputs)
        {
            if (inputs?.NuGetBuildEffects is not { } profile) return;
            found = true;
            CSharpHlsNuGetBuildEffectProfileCodecV1.Validate(profile);
        }
        void Visit(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes ?? [])
            {
                if (node is null) throw new InvalidDataException("Capture v8 project graph contains a null node.");
                ValidateGeneratorInputs(node.GeneratorInputs);
                Visit(node.ProjectReferences);
            }
        }
        ValidateGeneratorInputs(capture.Snapshot?.GeneratorInputs);
        Visit(capture.Snapshot?.ProjectReferences);
        if (capture.SchemaVersion == SchemaWithNuGetBuildEffects && !found)
            throw new InvalidDataException("Capture v8 requires at least one exact NuGet build-effect profile.");
        if (capture.SchemaVersion is not (SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties) && found)
            throw new InvalidDataException("NuGet build-effect profiles require capture v8.");
    }

    private static bool SupportedProjectOutputType(string? outputType) => outputType is "Library" or "Exe";

    private static List<CapturedBuildImportInputV1> CaptureApprovedBuildImports(string projectRoot, string projectSha256)
    {
        Dictionary<string, string> found = new(StringComparer.Ordinal);
        for (DirectoryInfo? directory = new(projectRoot); directory is not null; directory = directory.Parent)
        {
            string packages = Path.Combine(directory.FullName, "Directory.Packages.props");
            if (File.Exists(packages))
                throw new InvalidDataException("Restricted capture does not admit imported Directory.Packages.props: " + Path.GetFullPath(packages));
            foreach (string name in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                string path = Path.Combine(directory.FullName, name);
                if (!File.Exists(path)) continue;
                if (!found.TryAdd(name, path))
                    throw new InvalidDataException("Restricted capture does not admit multiple ancestor copies of " + name + ".");
            }
        }
        List<CapturedBuildImportInputV1> result = [];
        foreach (string name in new[] { "Directory.Build.props", "Directory.Build.targets" })
        {
            if (!found.TryGetValue(name, out string? path)) continue;
            EnsureNoReparse(path);
            FileInfo info = new(path);
            if (!info.Exists || info.Length is < 1 or > MaxBuildImportBytes)
                throw new InvalidDataException("Approved imported build input is missing or outside its byte cap: " + Path.GetFullPath(path));
            byte[] bytes = ReadCaptureFile(path, MaxBuildImportBytes);
            if (bytes.Length != info.Length)
                throw new InvalidDataException("Imported build file changed while its bytes were captured: " + Path.GetFullPath(path));
            ValidateApprovedBuildImportShape(name, bytes);
            CSharpHlsBuildImportCaptureV1 capture = new(projectSha256, name, Sha(bytes), Convert.ToBase64String(bytes));
            result.Add(new(capture, Path.GetFullPath(path)));
        }
        return result;
    }

    private static CapturedBuildImportInputV1 CaptureApprovedSdkRoslynHostImport(string projectRoot, string projectSha256)
    {
        string path = Path.Combine(projectRoot, "SdkRoslynHost.targets");
        EnsureNoReparse(path);
        FileInfo info = new(path);
        if (!info.Exists || info.Length is < 1 or > MaxBuildImportBytes)
            throw new InvalidDataException("Pinned SdkRoslynHost.targets is missing or outside its byte cap: " + Path.GetFullPath(path));
        byte[] bytes = ReadCaptureFile(path, MaxBuildImportBytes);
        if (bytes.Length != info.Length)
            throw new InvalidDataException("SdkRoslynHost.targets changed while its bytes were captured.");
        ValidateApprovedBuildImportShape("SdkRoslynHost.targets", bytes);
        CSharpHlsBuildImportCaptureV1 capture = new(projectSha256, "SdkRoslynHost.targets", Sha(bytes), Convert.ToBase64String(bytes));
        return new(capture, Path.GetFullPath(path));
    }

    private static void ValidateApprovedBuildImportShape(string path, byte[] bytes)
    {
        string expected = path switch
        {
            "Directory.Build.props" => ApprovedBuildPropsSha256,
            "Directory.Build.targets" => ApprovedBuildTargetsSha256,
            "SdkRoslynHost.targets" => ApprovedSdkRoslynHostTargetsSha256,
            _ => ""
        };
        string observed = Sha(bytes);
        if (expected.Length == 0 || observed != expected)
            throw new InvalidDataException($"Imported build input is outside the exact approved content pin: {path}; expectedSha256={expected}, observedSha256={observed}.");
        using XmlReader xml = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBuildImportBytes,
            IgnoreComments = true, IgnoreWhitespace = true
        });
        XDocument document = XDocument.Load(xml);
        XElement root = document.Root ?? throw new InvalidDataException("Approved imported build file has no root element.");
        if (root.Name.LocalName != "Project" || root.Attributes().Any())
            throw new InvalidDataException("Approved imported build file has an unsupported root shape.");
        if (path == "Directory.Build.props")
        {
            XElement[] groups = root.Elements().ToArray();
            string[] expectedNames = ["BaseIntermediateOutputPath", "OutputPath", "GenerateAssemblyInfo",
                "GenerateTargetFrameworkAttribute", "BaseIntermediateOutputPath", "OutputPath", "DefaultItemExcludes"];
            XElement[] properties = groups.Length == 1 && groups[0].Name.LocalName == "PropertyGroup"
                ? groups[0].Elements().ToArray() : [];
            if (properties.Length != expectedNames.Length ||
                !properties.Select(element => element.Name.LocalName).SequenceEqual(expectedNames, StringComparer.Ordinal))
                throw new InvalidDataException("Approved Directory.Build.props property effect shape changed.");
        }
        else if (path == "Directory.Build.targets")
        {
            XElement[] groups = root.Elements().ToArray();
            XElement[] items = groups.Length == 1 && groups[0].Name.LocalName == "ItemGroup"
                ? groups[0].Elements().ToArray() : [];
            string[] expectedNames = ["Compile", "Compile", "Compile", "Compile", "Compile", "None"];
            if (items.Length != expectedNames.Length ||
                !items.Select(element => element.Name.LocalName).SequenceEqual(expectedNames, StringComparer.Ordinal) ||
                items.Any(item => item.Attributes().Count() != 1 || item.Attribute("Remove") is null || item.HasElements))
                throw new InvalidDataException("Approved Directory.Build.targets item-removal effect shape changed.");
        }
        else
        {
            XElement[] targets = root.Elements().ToArray();
            if (targets.Length != 1 || targets[0].Name.LocalName != "Target" ||
                targets[0].Attribute("Name")?.Value != "BindCompanionSdkRoslynHost" ||
                targets[0].Attribute("BeforeTargets")?.Value != "ResolveAssemblyReferences" ||
                targets[0].Attribute("Condition")?.Value != "'$(UseSdkRoslynForCompanion)' == 'true'")
                throw new InvalidDataException("Pinned SdkRoslynHost.targets has an unsupported or active target shape.");
        }
    }

    private static Dictionary<string, string?> CaptureEditorConfigProbes(
        string projectRoot, IReadOnlyList<string> sources)
    {
        var probes = new Dictionary<string, string?>(PathComparer);
        foreach (string source in sources.Prepend(Path.Combine(projectRoot, "project.cs")))
        {
            for (DirectoryInfo? directory = new(Path.GetDirectoryName(Path.GetFullPath(source))!);
                 directory is not null; directory = directory.Parent)
            {
                string path = Path.Combine(directory.FullName, ".editorconfig");
                if (probes.ContainsKey(path)) continue;
                if (probes.Count >= 8192)
                    throw new InvalidDataException("EditorConfig ancestry exceeds the capture bound.");
                probes.Add(path, EditorConfigProbeHash(path));
            }
        }
        return probes;
    }

    private static string? EditorConfigProbeHash(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
                throw new InvalidDataException("EditorConfig probe resolved to a directory: " + path);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        EnsureNoReparse(path);
        byte[] bytes = ReadCaptureFile(path, 4 * 1024 * 1024, allowEmpty: true);
        return Sha(bytes);
    }

    private static void VerifyEditorConfigProbes(Dictionary<string, string?> probes)
    {
        foreach ((string path, string? expected) in probes)
            if (EditorConfigProbeHash(path) != expected)
                throw new InvalidDataException("EditorConfig ancestry changed during capture: " + path);
    }

    private static void VerifyBuildImportPins(IEnumerable<CapturedBuildImportInputV1> imports)
    {
        foreach (CapturedBuildImportInputV1 input in imports)
        {
            if (input.FilePath is null) continue; // Descendants verify their own physical imported files before returning.
            EnsureNoReparse(input.FilePath);
            FileInfo info = new(input.FilePath);
            byte[] bytes = ReadCaptureFile(input.FilePath, MaxBuildImportBytes);
            if (!info.Exists || bytes.Length > MaxBuildImportBytes || bytes.Length != info.Length ||
                Sha(bytes) != input.Capture.Sha256 || Convert.ToBase64String(bytes) != input.Capture.Base64)
                throw new InvalidDataException("Imported build file changed during SDK capture: " + input.Capture.Path);
        }
    }

    private static void VerifyBuildImportClosurePins(IEnumerable<CapturedBuildImportInputV1> imports,
        string rootProjectSha256, string rootProjectRoot,
        IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> projectReferences)
    {
        Dictionary<string, string> projectRoots = new(StringComparer.OrdinalIgnoreCase)
        {
            [NormalizeSha256(rootProjectSha256)] = Path.GetFullPath(rootProjectRoot)
        };
        void AddNodeRoots(IEnumerable<CSharpHlsProjectNodeSnapshotV1> nodes)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes)
            {
                if (!IsSha256(node.ProjectSha256) || !Path.IsPathFullyQualified(node.SourceRoot) ||
                    !projectRoots.TryAdd(NormalizeSha256(node.ProjectSha256), Path.GetFullPath(node.SourceRoot)))
                    throw new InvalidDataException("Captured graph has ambiguous project identity while rechecking imported build inputs.");
                AddNodeRoots(node.ProjectReferences);
            }
        }
        AddNodeRoots(projectReferences);

        CSharpHlsBuildImportCaptureV1[] rows = imports.Select(input => input.Capture).ToArray();
        foreach ((string projectSha, string sourceRoot) in projectRoots)
        {
            string[] expectedNames = rows.Where(row => NormalizeSha256(row.ProjectSha256) == projectSha)
                .Select(row => row.Path).ToArray();
            foreach (string name in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                List<string> discovered = [];
                for (DirectoryInfo? directory = new(sourceRoot); directory is not null; directory = directory.Parent)
                {
                    string packageProps = Path.Combine(directory.FullName, "Directory.Packages.props");
                    if (File.Exists(packageProps))
                        throw new InvalidDataException("Directory.Packages.props appeared during graph capture: " + Path.GetFullPath(packageProps));
                    string candidate = Path.Combine(directory.FullName, name);
                    if (File.Exists(candidate)) discovered.Add(Path.GetFullPath(candidate));
                }
                bool expected = expectedNames.Contains(name, StringComparer.Ordinal);
                if (discovered.Count > 1 || (discovered.Count == 1) != expected)
                    throw new InvalidDataException("Imported build-file ancestry changed during graph capture for " + name + ".");
                if (discovered.Count == 0) continue;
                string path = discovered[0];
                EnsureNoReparse(path);
                FileInfo info = new(path);
                byte[] bytes = ReadCaptureFile(path, MaxBuildImportBytes);
                CSharpHlsBuildImportCaptureV1 row = rows.Single(import =>
                    NormalizeSha256(import.ProjectSha256) == projectSha && import.Path == name);
                if (!info.Exists || bytes.Length > MaxBuildImportBytes || bytes.Length != info.Length ||
                    Sha(bytes) != row.Sha256 || Convert.ToBase64String(bytes) != row.Base64)
                    throw new InvalidDataException("Imported build file changed during graph capture: " + name);
                CapturedBuildImportInputV1? original = imports.FirstOrDefault(input =>
                    NormalizeSha256(input.Capture.ProjectSha256) == projectSha && input.Capture.Path == name);
                if (original?.FilePath is not null && !Path.GetFullPath(original.FilePath).Equals(path,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException("Imported build-file resolution changed during graph capture: " + name);
            }
            bool sdkRoslynImportExpected = expectedNames.Contains("SdkRoslynHost.targets", StringComparer.Ordinal);
            if (sdkRoslynImportExpected)
            {
                string path = Path.GetFullPath(Path.Combine(sourceRoot, "SdkRoslynHost.targets"));
                EnsureNoReparse(path);
                FileInfo info = new(path);
                byte[] bytes = ReadCaptureFile(path, MaxBuildImportBytes);
                CSharpHlsBuildImportCaptureV1 row = rows.Single(import =>
                    NormalizeSha256(import.ProjectSha256) == projectSha && import.Path == "SdkRoslynHost.targets");
                if (!info.Exists || bytes.Length is < 1 or > MaxBuildImportBytes || bytes.Length != info.Length ||
                    Sha(bytes) != row.Sha256 || Convert.ToBase64String(bytes) != row.Base64)
                    throw new InvalidDataException("SdkRoslynHost.targets changed during project graph capture.");
                ValidateApprovedBuildImportShape("SdkRoslynHost.targets", bytes);
                CapturedBuildImportInputV1? original = imports.FirstOrDefault(input =>
                    NormalizeSha256(input.Capture.ProjectSha256) == projectSha && input.Capture.Path == "SdkRoslynHost.targets");
                if (original?.FilePath is not null && !Path.GetFullPath(original.FilePath).Equals(path,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException("SdkRoslynHost.targets resolution changed during graph capture.");
            }
        }
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string NormalizeSha256(string? value) => (value ?? "").ToLowerInvariant();

    private sealed record PackageMetadataCaptureV1(IReadOnlyList<CSharpHlsSnapshotFileV1> References,
        IReadOnlyList<CSharpHlsSnapshotFileV1> Analyzers,
        IReadOnlyList<CSharpHlsSnapshotFileV1> AnalyzerDependencies,
        IReadOnlyList<(string FullPath, string CapturedPath)> AnalyzerSources,
        IReadOnlyList<(string Path, string Sha256)> Pins, (string Path, string Sha256) AssetsPin,
        long TotalBytes, IReadOnlyList<CSharpHlsNuGetBuildAssetPinV1> BuildEffectPackages);

    private static CSharpHlsNuGetBuildEffectProfileV1? CaptureNuGetBuildEffectProfile(
        PackageMetadataCaptureV1? packages, CSharpHlsMsBuildEvaluationV1 evaluation, string projectRoot)
    {
        if (packages?.BuildEffectPackages.Count is not > 0) return null;
        string Evaluated(string name) => evaluation.EvaluatedProperties.TryGetValue(name, out string? value)
            ? value ?? "" : throw new InvalidDataException("NuGet build-effect profile is missing evaluated property: " + name);

        string[] releaseNotes = ["AnalyzerReleases.Shipped.md", "AnalyzerReleases.Unshipped.md"];
        foreach (string name in releaseNotes)
        {
            string path = Path.GetFullPath(Path.Combine(projectRoot, name));
            if (File.Exists(path))
                throw new InvalidDataException("Microsoft.CodeAnalysis.Analyzers adds project release-note files as AdditionalFiles outside the current no-added-input profile: " + name);
        }
        if (evaluation.EmbeddedResourceFiles.Count != 0)
            throw new InvalidDataException("Microsoft.CodeAnalysis.Analyzers resx AdditionalFiles effect is outside the current profile because EmbeddedResource is nonempty.");

        CSharpHlsNuGetBuildEffectProfileV1 profile = new(
            CSharpHlsNuGetBuildEffectProfileCodecV1.Schema,
            CSharpHlsNuGetBuildEffectProfileCodecV1.ProfileId,
            packages.BuildEffectPackages.OrderBy(package => package.PackageVersion, StringComparer.Ordinal).ToArray(),
            CSharpHlsNuGetBuildEffectProfileCodecV1.RuleVersionPropertyNames.Select(name =>
                new CSharpHlsNuGetBuildPropertyV1(name, Evaluated(name))).ToArray(),
            Evaluated("TreatWarningsAsErrors"),
            Evaluated("SkipGlobalAnalyzerConfigForPackage"),
            Evaluated("SkipAddAllResxFilesAsAdditionalFiles"),
            evaluation.EmbeddedResourceFiles.Count,
            CSharpHlsNuGetBuildEffectProfileCodecV1.Status,
            [], []);
        CSharpHlsNuGetBuildEffectProfileCodecV1.Validate(profile);
        return profile;
    }

    private static bool NuGetEffectPropertiesEqual(IReadOnlyDictionary<string, string?> left,
        IReadOnlyDictionary<string, string?> right)
    {
        string[] names = CSharpHlsNuGetBuildEffectProfileCodecV1.RuleVersionPropertyNames.Concat(
            ["TreatWarningsAsErrors", "SkipGlobalAnalyzerConfigForPackage", "SkipAddAllResxFilesAsAdditionalFiles"]).ToArray();
        return names.All(name => left.TryGetValue(name, out string? leftValue) &&
            right.TryGetValue(name, out string? rightValue) && StringComparer.Ordinal.Equals(leftValue, rightValue));
    }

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
        byte[] assetsBytes = ReadCaptureFile(assetsPath, 16L * 1024 * 1024);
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
        List<CSharpHlsNuGetBuildAssetPinV1> buildEffectPackages = [];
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
            List<string> selectedBuildTransitiveAssets = [];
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
                    else if ((codeExecutionAsset is "build" or "buildTransitive") &&
                        packageComparer.Equals(packageId, "Microsoft.CodeAnalysis.Analyzers"))
                    {
                        _ = CSharpHlsNuGetBuildEffectProfileCodecV1.Pin(packageVersion);
                        foreach (JsonProperty selectedAsset in selectedAssets.EnumerateObject())
                        {
                            string path = selectedAsset.Name.Replace('\\', '/');
                            bool approvedPath = path is
                                "buildTransitive/Microsoft.CodeAnalysis.Analyzers.props" or
                                "buildTransitive/Microsoft.CodeAnalysis.Analyzers.targets";
                            if (!approvedPath || !SafeRelative(path) || selectedAsset.Value.ValueKind != JsonValueKind.Object ||
                                selectedAsset.Value.EnumerateObject().Any())
                            {
                                string reason = "Microsoft.CodeAnalysis.Analyzers build assets are outside the exact pinned no-added-input profile: " + identity + "/" + path;
                                if (relatedReference is null) throw new InvalidDataException(reason);
                                throw ProjectLocationError(projectPath, relatedReference, reason);
                            }
                            selectedBuildTransitiveAssets.Add(path);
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

            if (selectedBuildTransitiveAssets.Count > 0 &&
                (!packageComparer.Equals(packageId, "Microsoft.CodeAnalysis.Analyzers") ||
                 selectedBuildTransitiveAssets.Count != 2 || selectedBuildTransitiveAssets.Distinct(StringComparer.Ordinal).Count() != 2 ||
                 !selectedBuildTransitiveAssets.Contains("buildTransitive/Microsoft.CodeAnalysis.Analyzers.props", StringComparer.Ordinal) ||
                 !selectedBuildTransitiveAssets.Contains("buildTransitive/Microsoft.CodeAnalysis.Analyzers.targets", StringComparer.Ordinal)))
                throw new InvalidDataException("Microsoft.CodeAnalysis.Analyzers must select exactly the pinned props and targets pair.");

            bool hasCompileAssets = targetLibrary.Value.TryGetProperty("compile", out JsonElement compileAssets);
            if (hasCompileAssets && compileAssets.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("NuGet assets has a malformed compile selection for " + identity);
            if (hasCompileAssets && compileAssets.EnumerateObject().Count() > MaxFiles)
                throw new InvalidDataException("NuGet package compile asset count exceeds the file cap: " + identity);
            if (!hasCompileAssets && selectedAnalyzerAssets.Count == 0 && selectedBuildTransitiveAssets.Count == 0) continue;

            string? packageRoot = packageFolders.EnumerateObject().Select(folder => folder.Name)
                .Where(Directory.Exists)
                .Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)))
                .FirstOrDefault();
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
            byte[] packageBytes = ReadCaptureFile(packageArchive, packageInfo.Length);
            string archiveSha512Path = packageArchive + ".sha512";
            string packageMetadataPath = Path.Combine(packageDirectory, ".nupkg.metadata");
            if (!File.Exists(archiveSha512Path) || !File.Exists(packageMetadataPath))
                throw new InvalidDataException("NuGet package cache is missing its archive or restore identity pins: " + identity);
            EnsureNoReparse(archiveSha512Path);
            EnsureNoReparse(packageMetadataPath);
            byte[] archiveSha512Bytes = ReadCaptureFile(archiveSha512Path, 4096);
            byte[] packageMetadataBytes = ReadCaptureFile(packageMetadataPath, 2 * 1024 * 1024);
            string archiveSha512 = Encoding.UTF8.GetString(archiveSha512Bytes).Trim();
            using JsonDocument packageMetadata = JsonDocument.Parse(packageMetadataBytes,
                new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            if (packageBytes.Length != packageInfo.Length ||
                Convert.ToBase64String(SHA512.HashData(packageBytes)) != archiveSha512 ||
                !packageMetadata.RootElement.TryGetProperty("contentHash", out JsonElement cachedContentHash) ||
                cachedContentHash.GetString() != expectedPackageSha512)
                throw new InvalidDataException("NuGet package archive or restored content hash does not match project.assets.json: " + identity);
            string packageDigest = Sha(packageBytes);
            CSharpHlsNuGetBuildAssetPinV1? buildEffectPin = null;
            if (selectedBuildTransitiveAssets.Count > 0)
            {
                buildEffectPin = CSharpHlsNuGetBuildEffectProfileCodecV1.Pin(packageVersion);
                if (packageId != buildEffectPin.PackageId || packageDigest != buildEffectPin.ArchiveSha256 ||
                    archiveSha512 != buildEffectPin.ArchiveSha512)
                    throw new InvalidDataException("Microsoft.CodeAnalysis.Analyzers archive identity differs from the exact no-added-input profile: " + identity);
            }
            pins.Add((packageArchive, packageDigest));
            pins.Add((archiveSha512Path, Sha(archiveSha512Bytes)));
            pins.Add((packageMetadataPath, Sha(packageMetadataBytes)));
            using MemoryStream packageStream = new(packageBytes, writable: false);
            using ZipArchive archive = new(packageStream, ZipArchiveMode.Read, leaveOpen: false);
            if (archive.Entries.Count > 8192)
                throw new InvalidDataException("NuGet package archive entry count exceeds its cap: " + identity);

            if (buildEffectPin is not null)
            {
                foreach (string assetPath in selectedBuildTransitiveAssets.Order(StringComparer.Ordinal))
                {
                    ZipArchiveEntry? entry = archive.GetEntry(assetPath);
                    if (entry is null || entry.Length is < 1 or > 256 * 1024)
                        throw new InvalidDataException("Pinned NuGet build asset is missing or exceeds its bound: " + identity + "/" + assetPath);
                    byte[] bytes = ReadArchiveAsset(entry);
                    string expectedAssetSha256 = assetPath.EndsWith(".props", StringComparison.Ordinal)
                        ? buildEffectPin.PropsSha256 : buildEffectPin.TargetsSha256;
                    if (bytes.Length != entry.Length || Sha(bytes) != expectedAssetSha256)
                        throw new InvalidDataException("Pinned NuGet build asset SHA differs from the exact profile: " + identity + "/" + assetPath);
                    string extractedPath = Path.GetFullPath(Path.Combine(packageDirectory,
                        assetPath.Replace('/', Path.DirectorySeparatorChar)));
                    if (!IsUnder(packageDirectory, extractedPath) || !File.Exists(extractedPath))
                        throw new InvalidDataException("Pinned NuGet build asset is absent from its package root: " + identity + "/" + assetPath);
                    EnsureNoReparse(extractedPath);
                    byte[] extractedBytes = ReadCaptureFile(extractedPath, bytes.Length);
                    if (!extractedBytes.AsSpan().SequenceEqual(bytes))
                        throw new InvalidDataException("Extracted NuGet build asset differs from its pinned archive entry: " + identity + "/" + assetPath);
                    pins.Add((extractedPath, expectedAssetSha256));
                }
                if (buildEffectPackages.Any(existing => existing.PackageVersion == buildEffectPin.PackageVersion))
                    throw new InvalidDataException("The same Microsoft.CodeAnalysis.Analyzers build-effect package identity was selected more than once.");
                buildEffectPackages.Add(buildEffectPin);
            }

            foreach (string assetPath in selectedAnalyzerAssets)
            {
                ZipArchiveEntry? entry = archive.GetEntry(assetPath);
                if (entry is null || entry.Length is < 1 or > 32L * 1024 * 1024)
                    throw new InvalidDataException("NuGet archive does not contain a bounded analyzer DLL: " + identity + "/" + assetPath);
                byte[] bytes = ReadArchiveAsset(entry);
                if (bytes.Length != entry.Length || analyzers.Count >= 256 ||
                    analyzerDependencyBytes + analyzerBytes + bytes.Length > 64L * 1024 * 1024)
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
                    byte[] bytes = ReadArchiveAsset(entry);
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
                byte[] bytes = ReadArchiveAsset(entry);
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
            pins, (assetsPath, assetsSha256), totalBytes,
            buildEffectPackages.OrderBy(package => package.PackageVersion, StringComparer.Ordinal).ToArray());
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
                byte[] evaluatedBytes = ReadCaptureFile(fullPath, 32L * 1024 * 1024);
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
                byte[] localBytes = ReadCaptureFile(fullPath, 32L * 1024 * 1024);
                string localRelative = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
                string localCapturePath = "analyzers/project/" + localRelative;
                if (localBytes.Length != localInfo.Length || !SafeRelative(localRelative) ||
                    analyzers.Any(row => string.Equals(row.Path, localCapturePath, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Project Analyzer changed or has an unsafe/duplicate capture path: " + fullPath);
                string localSha = Sha(localBytes);
                analyzerBytes += localBytes.Length;
                if (analyzerBytes > 64L * 1024 * 1024)
                    throw new InvalidDataException("Analyzer and dependency bytes exceed the aggregate capture limit.");
                analyzers.Add(new(localCapturePath, localSha, Convert.ToBase64String(localBytes)));
                pins.Add((fullPath, localSha));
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
            byte[] bytes = ReadCaptureFile(fullPath, 32L * 1024 * 1024);
            string relative = Path.GetRelativePath(sdkRoot, fullPath).Replace('\\', '/');
            string capturedPath = "analyzers/sdk/" + relative;
            if (bytes.Length != info.Length || !SafeRelative(relative) ||
                analyzers.Any(row => string.Equals(row.Path, capturedPath, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Pinned SDK analyzer changed or has an unsafe/duplicate capture path: " + fullPath);
            string sha = Sha(bytes);
            analyzerBytes += bytes.Length;
            if (analyzerBytes > 64L * 1024 * 1024)
                throw new InvalidDataException("Analyzer and dependency bytes exceed the aggregate capture limit.");
            analyzers.Add(new(capturedPath, sha, Convert.ToBase64String(bytes)));
            pins.Add((fullPath, sha));
            sdkAnalyzerDirectories.Add(Path.GetDirectoryName(fullPath)!);
        }

        foreach (string directory in sdkAnalyzerDirectories.Order(PathComparer))
        {
            EnsureNoReparse(directory);
            EnumerationOptions enumeration = new EnumerationOptions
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
                byte[] bytes = ReadCaptureFile(sibling, 32L * 1024 * 1024);
                string relative = Path.GetRelativePath(sdkRoot, sibling).Replace('\\', '/');
                string capturedPath = "analyzer-dependencies/sdk/" + relative;
                if (bytes.Length != info.Length || !SafeRelative(relative) || !dependencyPaths.Add(capturedPath))
                    throw new InvalidDataException("Pinned SDK analyzer dependency changed or has an unsafe/duplicate capture path: " + sibling);
                string sha = Sha(bytes);
                analyzerBytes += bytes.Length;
                if (analyzerBytes > 64L * 1024 * 1024)
                    throw new InvalidDataException("Analyzer and dependency bytes exceed the aggregate capture limit.");
                dependencies.Add(new(capturedPath, sha, Convert.ToBase64String(bytes)));
                pins.Add((sibling, sha));
            }
        }

        foreach (string directory in projectAnalyzerDirectories.Order(PathComparer))
        {
            EnsureNoReparse(directory);
            EnumerationOptions enumeration = new EnumerationOptions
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
                byte[] bytes = ReadCaptureFile(sibling, 32L * 1024 * 1024);
                string relative = Path.GetRelativePath(projectRoot, sibling).Replace('\\', '/');
                string capturedPath = "analyzer-dependencies/project/" + relative;
                if (bytes.Length != info.Length || !SafeRelative(relative))
                    throw new InvalidDataException("Project Analyzer dependency changed or has an unsafe capture path: " + sibling);
                if (!dependencyPaths.Add(capturedPath)) continue;
                string sha = Sha(bytes);
                analyzerBytes += bytes.Length;
                if (analyzerBytes > 64L * 1024 * 1024)
                    throw new InvalidDataException("Analyzer and dependency bytes exceed the aggregate capture limit.");
                dependencies.Add(new(capturedPath, sha, Convert.ToBase64String(bytes)));
                pins.Add((sibling, sha));
            }
        }

        if (analyzers.Count > 256 || analyzerBytes > 64L * 1024 * 1024)
            throw new InvalidDataException("Evaluated analyzer and dependency closure exceeds its count/64 MiB bound.");
        return (analyzers.OrderBy(row => row.Path, StringComparer.Ordinal).ToArray(),
            dependencies.OrderBy(row => row.Path, StringComparer.Ordinal).ToArray(), pins);
    }

    private static byte[] ReadCaptureFile(string path, long maximum, bool allowEmpty = false)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = stream.Length;
        if (length < (allowEmpty ? 0 : 1) || length > maximum)
            throw new InvalidDataException("Capture input is outside its byte budget: " + path);
        byte[] bytes = ReadExactAsset(stream, length);
        if (stream.Length != length)
            throw new InvalidDataException("Capture input length changed while reading: " + path);
        return bytes;
    }

    private static byte[] ReadArchiveAsset(ZipArchiveEntry entry)
    {
        // Call sites enforce the narrower per-kind limit before opening the entry.
        using Stream stream = entry.Open();
        return ReadExactAsset(stream, entry.Length);
    }

    private static byte[] ReadExactAsset(Stream stream, long length)
    {
        byte[] bytes = new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Package input exceeds its declared length.");
        return bytes;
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
            try
            {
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
            catch (BadImageFormatException ex)
            { throw new InvalidDataException("Captured analyzer image is malformed: " + row.Path, ex); }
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
            if (!info.Exists)
                throw new InvalidDataException("Captured " + sandboxCategory + " input is missing: " + relative);
            long length = info.Length;
            if (length > maxFileBytes || length > maxTotalBytes - totalBytes)
                throw new InvalidDataException("Captured " + sandboxCategory + " input exceeds its byte limit: " + relative);
            byte[] bytes = ReadCaptureFile(fullPath, length, allowEmpty: true);
            if (bytes.LongLength != length)
                throw new InvalidDataException("Captured " + sandboxCategory + " input changed length: " + relative);
            totalBytes += length;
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
            _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputsForCurrentProfile(inputs);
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

    private static void EnsureNoReparse(string path)
    {
        AppContainerPathBoundaryV1.EnsureNoReparse(path,
            "Reparse points are not allowed in captured project inputs");
    }

    private static void VerifyCapturedFilePin(string path, string expectedSha256)
    {
        EnsureNoReparse(path);
        // Initial admission already enforced the per-kind size and empty-file
        // rules. A zero-byte generator input must still match its original pin.
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.SequentialScan);
        long length = stream.Length;
        if (length > 64L * 1024 * 1024 ||
            Convert.ToHexStringLower(SHA256.HashData(stream)) != expectedSha256 ||
            stream.Position != length || stream.ReadByte() != -1)
            throw new InvalidDataException("Captured source or metadata reference SHA-256 changed during SDK evaluation: " + path);
    }

    private static bool IsUnder(string root, string path)
    {
        if (LooksLikeWindowsAbsolutePath(root) || LooksLikeWindowsAbsolutePath(path))
            return IsCanonicalWindowsAbsoluteDirectory(root) && IsCanonicalWindowsAbsoluteDirectory(path) &&
                path.StartsWith(root.EndsWith('\\') ? root : root + "\\", StringComparison.OrdinalIgnoreCase);
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static bool IsSameOrUnder(string root, string path)
    {
        if (LooksLikeWindowsAbsolutePath(root) || LooksLikeWindowsAbsolutePath(path))
            return IsCanonicalWindowsAbsoluteDirectory(root) && IsCanonicalWindowsAbsoluteDirectory(path) &&
                (string.Equals(root, path, StringComparison.OrdinalIgnoreCase) || IsUnder(root, path));
        return Path.GetFullPath(root).Equals(Path.GetFullPath(path),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            IsUnder(root, path);
    }

    // Captures are produced on the user's host OS and retain its canonical absolute paths.
    // Validate Windows-rooted capture paths lexically when the same bytes are consumed by
    // the Linux route runtime; Path.IsPathFullyQualified treats C:\... as relative there.
    private static bool IsCanonicalWindowsAbsoluteDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            path.Contains('/') || path.EndsWith('\\') && path.Length > 3)
            return false;
        if (path.Length == 3) return true;
        foreach (string segment in path[3..].Split('\\', StringSplitOptions.None))
            if (segment.Length == 0 || segment is "." or "..") return false;
        return true;
    }

    private static bool LooksLikeWindowsAbsolutePath(string path) =>
        path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';

    private static bool TryParseDefineConstantsAppend(string value, out string[] symbols)
    {
        symbols = [];
        const string prefix = "$(DefineConstants);";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || value.Length > 2048) return false;
        string tail = value[prefix.Length..];
        string[] candidates = tail.Split(';', StringSplitOptions.None);
        if (candidates.Length is < 1 or > MaxDefineConstantAppendCount ||
            candidates.Any(symbol => symbol.Length is < 1 or > MaxDefineConstantIdentifierLength ||
                !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(symbol)) ||
            candidates.Distinct(StringComparer.OrdinalIgnoreCase).Count() != candidates.Length)
            return false;
        symbols = candidates;
        return true;
    }

    private static bool TryParseBoundedCompileGlob(string pattern, out string relativeDirectory)
    {
        relativeDirectory = "";
        if (pattern.Length is < 4 or > MaxCompileIncludePatternLength || pattern.Contains('?') ||
            pattern.Contains("**", StringComparison.Ordinal) || pattern.Count(character => character == '*') != 1)
            return false;
        int separator = pattern.LastIndexOf('/');
        string leaf = separator < 0 ? pattern : pattern[(separator + 1)..];
        if (leaf != "*.cs") return false;
        string directory = separator < 0 ? "" : pattern[..separator];
        if (directory.Length > 0 && (Path.IsPathRooted(directory) || !SafeRelative(directory) ||
            directory.Length > MaxCompileIncludePatternLength || directory.Any(character =>
                char.IsControl(character) || character is '*' or '?' or '$' or '%')))
            return false;
        relativeDirectory = directory;
        return true;
    }

    private static void VerifyModeledCompileSet(IReadOnlyList<string> evaluatedFiles,
        IReadOnlyList<string> modeledFiles, string defaultCompileItems, bool approvedTargetsImported)
    {
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        HashSet<string> evaluated = evaluatedFiles.Select(Path.GetFullPath).ToHashSet(comparer);
        HashSet<string> modeled = modeledFiles.Select(Path.GetFullPath).Where(path =>
        {
            if (!approvedTargetsImported) return true;
            return !Path.GetFullPath(path).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries).Contains(".artifacts", comparer);
        }).ToHashSet(comparer);
        bool matches = defaultCompileItems == "true"
            ? modeled.IsSubsetOf(evaluated)
            : modeled.SetEquals(evaluated);
        if (!matches)
            throw new InvalidDataException("Statically expanded Compile Includes differ from the pinned SDK Compile item set.");
    }

    private static bool SafeRelative(string value) => !string.IsNullOrWhiteSpace(value) && !Path.IsPathRooted(value) &&
        !value.Contains(':') && value.Split('/').All(part => part is not ("" or "." or ".."));

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
