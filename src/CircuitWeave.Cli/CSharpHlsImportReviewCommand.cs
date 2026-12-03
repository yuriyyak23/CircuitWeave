using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace CircuitWeave.Cli;

/// <summary>
/// Produces a static review packet for build imports. This command deliberately does not
/// evaluate MSBuild, load an SDK, execute a target, or create a producer capture/request.
/// Its output is evidence for review only and never grants admission.
/// </summary>
internal static class CSharpHlsImportReviewCommand
{
    private const string Schema = "circuitweave.csharp-hls-import-review/v1";
    private const string SchemaV2 = "circuitweave.csharp-hls-import-review/v2";
    private const int MaxProjectCount = 64;
    private const int MaxInputCount = 128;
    private const int MaxInputBytes = 1024 * 1024;
    private const int MaxTotalInputBytes = 8 * 1024 * 1024;
    private const int MaxFactCount = 20_000;
    private const int MaxEdgeCount = 4_096;
    private const int MaxReportBytes = 32 * 1024 * 1024;
    private const long MaxXmlCharacters = 1024 * 1024;

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 32
    };

    private sealed record FileSnapshot(string Path, string Kind, byte[] Bytes, string Sha256);
    private sealed record ProjectRow(string Path, string Sha256, int Bytes);
    private sealed record InputRow(string Kind, string Path, string OwnerProjectPath, string OwnerProjectSha256,
        int Bytes, string Sha256, string Base64);
    private sealed record AttributeRow(string Name, string Value);
    private sealed record FactRow(string InputPath, string OwnerProjectPath, string OwnerProjectSha256, string ElementPath,
        string Element, int Line, string? Condition, string Text, IReadOnlyList<AttributeRow> Attributes);
    private sealed record EdgeRow(string OwnerProjectPath, string OwnerProjectSha256, string SourcePath, int Line,
        string Kind, string Expression, string Reason);
    private sealed record ReviewReport(string Schema, string ReviewStatus, string AdmissionStatus,
        bool EvaluationInvoked, bool CaptureProduced, bool ClosureComplete, string RootProjectPath,
        string GraphRoot, int ProjectCount, int InputFileCount, int UniqueInputFileCount, int TotalInputBytes,
        IReadOnlyList<ProjectRow> Projects, IReadOnlyList<InputRow> Inputs,
        IReadOnlyList<FactRow> Facts, IReadOnlyList<EdgeRow> UnresolvedEdges,
        IReadOnlyList<string> Limitations);
    private sealed record SdkBootstrapInput(string SdkName, string RelativePath, string Path, int Bytes,
        string Sha256, string Base64);
    private sealed record ReviewReportV2(string Schema, string ReviewStatus, string AdmissionStatus,
        bool EvaluationInvoked, bool CaptureProduced, bool ClosureComplete, string RootProjectPath,
        string GraphRoot, string SdkRoot, string SdkVersion, int ProjectCount, int InputFileCount,
        int UniqueInputFileCount, int TotalInputBytes, IReadOnlyList<ProjectRow> Projects,
        IReadOnlyList<InputRow> Inputs, IReadOnlyList<FactRow> Facts, IReadOnlyList<EdgeRow> UnresolvedEdges,
        IReadOnlyList<SdkBootstrapInput> SdkBootstrapInputs, IReadOnlyList<string> Limitations);

    public static int Run(string[] args)
    {
        if (args.Length is not (8 or 12))
        {
            Console.Error.WriteLine("Usage: csharp-hls review-imports --project <absolute.csproj> --graph-root <absolute-dir> --output <new-json-file> [--sdk-root <absolute-sdk-version-dir> --sdk-version <version>]");
            return 2;
        }

        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (args[i] is not ("--project" or "--graph-root" or "--output" or "--sdk-root" or "--sdk-version") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated review-imports option.");
            }
            foreach (string required in new[] { "--project", "--graph-root", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");
            bool hasSdkRoot = options.ContainsKey("--sdk-root"), hasSdkVersion = options.ContainsKey("--sdk-version");
            if (hasSdkRoot != hasSdkVersion || options.Count != (hasSdkRoot ? 5 : 3))
                throw new ArgumentException("--sdk-root and --sdk-version must be supplied together with the required options.");

            string graphRoot = CanonicalDirectory(options["--graph-root"], "graph root");
            string rootProject = CanonicalFile(options["--project"], "project", graphRoot);
            string output = Path.GetFullPath(options["--output"]);
            if (!Path.IsPathFullyQualified(options["--output"]) ||
                !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output) || Directory.Exists(output))
                throw new InvalidDataException("Review output must be a new absolute file in an existing directory.");
            EnsureNoReparsePath(output, Path.GetDirectoryName(output)!);

            string? sdkRoot = hasSdkRoot ? CanonicalDirectory(options["--sdk-root"], "SDK root") : null;
            string? sdkVersion = hasSdkVersion ? options["--sdk-version"] : null;
            if (sdkRoot is not null && (sdkVersion is not { Length: > 0 and <= 64 } ||
                !string.Equals(Path.GetFileName(sdkRoot), sdkVersion, StringComparison.Ordinal)))
                throw new ArgumentException("SDK version must match the final directory name of the explicit SDK root.");

            Builder builder = new(graphRoot, rootProject, includeSdkElements: sdkRoot is not null);
            ReviewReport report = builder.Build();
            byte[] bytes = sdkRoot is null
                ? JsonSerializer.SerializeToUtf8Bytes(report, Json)
                : JsonSerializer.SerializeToUtf8Bytes(ToV2(report, sdkRoot, sdkVersion!, builder.SdkNames), Json);
            if (bytes.Length is < 1 or > MaxReportBytes)
                throw new InvalidDataException("Import review report exceeds its 32 MiB bound.");
            WriteNewFile(output, bytes);

            if (sdkRoot is null)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    status = report.ReviewStatus,
                    admissionStatus = report.AdmissionStatus,
                    code = "CWHLS3010",
                    reportSha256 = Sha(bytes),
                    output,
                    projectCount = report.ProjectCount,
                    inputFileCount = report.InputFileCount,
                    uniqueInputFileCount = report.UniqueInputFileCount,
                    totalInputBytes = report.TotalInputBytes,
                    unresolvedEdgeCount = report.UnresolvedEdges.Count,
                    closureComplete = report.ClosureComplete,
                    evaluationInvoked = false,
                    captureProduced = false
                }));
            }
            else
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    status = report.ReviewStatus,
                    admissionStatus = report.AdmissionStatus,
                    code = "CWHLS3012",
                    reportSha256 = Sha(bytes),
                    output,
                    projectCount = report.ProjectCount,
                    inputFileCount = report.InputFileCount,
                    uniqueInputFileCount = report.UniqueInputFileCount,
                    totalInputBytes = report.TotalInputBytes,
                    unresolvedEdgeCount = report.UnresolvedEdges.Count,
                    sdkBootstrapInputCount = builder.SdkNames.Count * 2,
                    closureComplete = report.ClosureComplete,
                    evaluationInvoked = false,
                    captureProduced = false
                }));
            }
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or XmlException or JsonException or NotSupportedException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "Refused",
                admissionStatus = "NotAdmitted",
                code = "CWHLS3011",
                message = ex.Message,
                evaluationInvoked = false,
                captureProduced = false
            }));
            return 2;
        }
    }

    private sealed class Builder(string graphRoot, string rootProject, bool includeSdkElements)
    {
        private readonly Dictionary<string, FileSnapshot> _files = new(PathComparer);
        private readonly HashSet<string> _processedFiles = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ProjectRow> _projects = new(PathComparer);
        private readonly List<InputRow> _inputs = [];
        private readonly List<FactRow> _facts = [];
        private readonly List<EdgeRow> _edges = [];
        private readonly HashSet<string> _edgeKeys = new(StringComparer.Ordinal);
        private int _totalBytes;
        private int _uniqueBytes;

        public IReadOnlyList<string> SdkNames => _edges.Where(edge => edge.Kind == "ImplicitSdkImport")
            .SelectMany(edge => edge.Expression.Split(';', StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        public ReviewReport Build()
        {
            Queue<string> pendingProjects = new();
            HashSet<string> seenProjects = new(PathComparer);
            pendingProjects.Enqueue(rootProject);
            while (pendingProjects.Count > 0)
            {
                string projectPath = pendingProjects.Dequeue();
                if (!seenProjects.Add(projectPath)) continue;
                if (_projects.Count >= MaxProjectCount)
                    throw new InvalidDataException("Project-reference graph exceeds the 64-project review bound.");

                FileSnapshot projectFile = Capture(projectPath, "Project");
                _projects.Add(projectPath, new(projectPath, projectFile.Sha256, projectFile.Bytes.Length));
                AddInput(projectFile, projectPath, projectFile.Sha256, "Project");

                foreach (string import in FindAncestorImports(projectPath))
                    ProcessFile(import, "AncestorImport", projectPath, projectFile.Sha256, Path.GetDirectoryName(projectPath)!, pendingProjects);
                ProcessFile(projectPath, "Project", projectPath, projectFile.Sha256, Path.GetDirectoryName(projectPath)!, pendingProjects);
            }

            if (_facts.Count > MaxFactCount || _edges.Count > MaxEdgeCount)
                throw new InvalidDataException("Import review facts or unresolved edges exceed their bounded count.");

            const string limitations = "No MSBuild property expansion, condition evaluation, SDK resolution, target execution, package restore, or compiler invocation is performed. Every listed effect remains Unreviewed and NotAdmitted.";
            return new ReviewReport(Schema, "Unreviewed", "NotAdmitted", false, false, false,
                rootProject, graphRoot, _projects.Count, _inputs.Count, _files.Count, _totalBytes,
                _projects.Values.OrderBy(x => x.Path, PathComparer).ToArray(),
                _inputs.OrderBy(x => x.Path, PathComparer).ThenBy(x => x.OwnerProjectPath, PathComparer)
                    .ThenBy(x => x.OwnerProjectSha256, StringComparer.Ordinal)
                    .ThenBy(x => x.Kind, StringComparer.Ordinal).ToArray(),
                _facts.OrderBy(x => x.InputPath, PathComparer).ThenBy(x => x.OwnerProjectPath, PathComparer).ThenBy(x => x.Line)
                    .ThenBy(x => x.ElementPath, StringComparer.Ordinal).ToArray(),
                _edges.OrderBy(x => x.SourcePath, PathComparer).ThenBy(x => x.OwnerProjectPath, PathComparer).ThenBy(x => x.Line)
                    .ThenBy(x => x.Kind, StringComparer.Ordinal).ThenBy(x => x.Expression, StringComparer.Ordinal).ToArray(),
                [limitations]);
        }

        private void ProcessFile(string path, string kind, string ownerProjectPath, string ownerProjectSha,
            string projectDirectory, Queue<string> pendingProjects)
        {
            string fullPath = Path.GetFullPath(path);
            EnsureWithinRoot(fullPath, graphRoot, "review input");
            string visitKey = ownerProjectPath + "\n" + fullPath;
            if (!_processedFiles.Add(visitKey)) return;
            FileSnapshot snapshot = Capture(fullPath, kind);
            AddInput(snapshot, ownerProjectPath, ownerProjectSha, kind);

            XDocument document = ParseXml(snapshot.Bytes, fullPath);
            XElement? root = document.Root;
            if (root is null)
                throw new InvalidDataException("Build input has no XML root element: " + fullPath);

            XAttribute? sdk = root.Attribute("Sdk");
            if (sdk is not null)
                AddEdge(ownerProjectPath, ownerProjectSha, fullPath, Line(root), "ImplicitSdkImport", sdk.Value,
                    "SDK imports are not resolved without MSBuild evaluation.");
            if (includeSdkElements)
            {
                foreach (XElement sdkElement in root.Descendants().Where(element => element.Name.LocalName == "Sdk"))
                    AddEdge(ownerProjectPath, ownerProjectSha, fullPath, Line(sdkElement), "ImplicitSdkImport",
                        sdkElement.Attribute("Name")?.Value ?? "",
                        "SDK element imports are not resolved; its Version and selection semantics remain unresolved.");
            }

            AddFacts(root, fullPath, ownerProjectPath, ownerProjectSha, "", 0);
            foreach (XElement element in root.Descendants())
            {
                if (element.Name.LocalName == "Import")
                {
                    XAttribute? project = element.Attribute("Project");
                    if (project is null)
                    {
                        AddEdge(ownerProjectPath, ownerProjectSha, fullPath, Line(element), "Import", "",
                            "Import element has no Project attribute.");
                    }
                    else
                    {
                        ProcessStaticImport(ownerProjectPath, ownerProjectSha, fullPath, project.Value,
                            element.Attribute("Condition")?.Value, Line(element), pendingProjects);
                    }
                }
                else if (element.Name.LocalName == "ProjectReference")
                {
                    if (element.Attribute("Include") is { } include)
                        ProcessProjectReference(ownerProjectPath, ownerProjectSha, fullPath, projectDirectory, include.Value,
                            element.Attribute("Condition")?.Value, Line(element), pendingProjects);
                    if (element.Attribute("Update") is { } update)
                        AddEdge(ownerProjectPath, ownerProjectSha, fullPath, Line(element), "ProjectReferenceUpdate", update.Value,
                            "MSBuild Update selector is preserved as text; item matching, Condition evaluation, metadata ordering/precedence, and final evaluated child globals remain unresolved.");
                }
                else if (element.Name.LocalName == "PackageReference" && element.Attribute("Update") is { } packageUpdate)
                {
                    AddEdge(ownerProjectPath, ownerProjectSha, fullPath, Line(element), "PackageReferenceUpdate", packageUpdate.Value,
                        "MSBuild Update selector is preserved as text; item matching, Condition evaluation, metadata ordering/precedence, and final evaluated package identity/version remain unresolved.");
                }
            }
        }

        private void ProcessStaticImport(string ownerPath, string ownerSha, string sourcePath, string expression,
            string? condition, int line, Queue<string> pendingProjects)
        {
            if (condition is not null)
                AddEdge(ownerPath, ownerSha, sourcePath, line, "ConditionalImport", expression,
                    "Condition is preserved as text and not evaluated; import is a possible edge only.");
            if (HasExpansionOrPattern(expression))
            {
                AddEdge(ownerPath, ownerSha, sourcePath, line, "Import", expression,
                    "Import path contains an MSBuild expression, escape, list, or wildcard and was not expanded.");
                return;
            }
            string candidate = Path.IsPathFullyQualified(expression)
                ? Path.GetFullPath(expression) : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourcePath)!, expression));
            if (!IsWithinRoot(candidate, graphRoot))
            {
                AddEdge(ownerPath, ownerSha, sourcePath, line, "Import", expression,
                    "Static import candidate escapes the declared graph root and was not read.");
                return;
            }
            if (!File.Exists(candidate))
            {
                AddEdge(ownerPath, ownerSha, sourcePath, line, "Import", expression,
                    "Static import candidate does not exist in the current filesystem snapshot.");
                return;
            }
            ProcessFile(candidate, "ExplicitImport", ownerPath, ownerSha,
                Path.GetDirectoryName(rootProject)!, pendingProjects);
        }

        private void ProcessProjectReference(string ownerPath, string ownerSha, string sourcePath, string projectDirectory,
            string expression, string? condition, int line, Queue<string> pendingProjects)
        {
            if (condition is not null)
                AddEdge(ownerPath, ownerSha, sourcePath, line, "ConditionalProjectReference", expression,
                    "Condition is preserved as text and not evaluated; edge is a possible reference only.");
            if (HasExpansionOrPattern(expression))
            {
                AddEdge(ownerPath, ownerSha, sourcePath, line, "ProjectReference", expression,
                    "ProjectReference path contains an MSBuild expression, escape, list, or wildcard and was not expanded.");
                return;
            }
            string candidate = Path.GetFullPath(Path.Combine(projectDirectory,
                expression.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
            if (!IsWithinRoot(candidate, graphRoot))
            {
                AddEdge(ownerPath, ownerSha, sourcePath, line, "ProjectReference", expression,
                    "Static ProjectReference candidate escapes the declared graph root and was not read.");
                return;
            }
            if (!string.Equals(Path.GetExtension(candidate), ".csproj", StringComparison.OrdinalIgnoreCase))
            {
                AddEdge(ownerPath, ownerSha, sourcePath, line, "ProjectReference", expression,
                    "Static ProjectReference candidate is not a .csproj file.");
                return;
            }
            if (!File.Exists(candidate))
            {
                AddEdge(ownerPath, ownerSha, sourcePath, line, "ProjectReference", expression,
                    "Static ProjectReference candidate does not exist in the current filesystem snapshot.");
                return;
            }
            pendingProjects.Enqueue(CanonicalFile(candidate, "referenced project", graphRoot));
        }

        private IEnumerable<string> FindAncestorImports(string projectPath)
        {
            HashSet<string> found = new(PathComparer);
            DirectoryInfo? directory = new(Path.GetDirectoryName(projectPath)!);
            while (directory is not null)
            {
                string full = Path.GetFullPath(directory.FullName);
                if (!PathComparer.Equals(full, graphRoot) && !IsWithinRoot(full, graphRoot)) break;
                foreach (string name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
                {
                    string candidate = Path.Combine(full, name);
                    if (File.Exists(candidate)) found.Add(CanonicalFile(candidate, "ancestor build import", graphRoot));
                }
                if (PathComparer.Equals(full, graphRoot)) break;
                directory = directory.Parent;
            }
            return found.OrderBy(x => x, PathComparer).ToArray();
        }

        private FileSnapshot Capture(string path, string kind)
        {
            string fullPath = Path.GetFullPath(path);
            EnsureWithinRoot(fullPath, graphRoot, "review input");
            EnsureNoReparsePath(fullPath, graphRoot);
            FileInfo info = new(fullPath);
            if (!info.Exists || info.Length is < 1 or > MaxInputBytes)
                throw new InvalidDataException($"Review input is missing or outside its 1 MiB bound: {fullPath}");
            byte[] bytes;
            using (FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024,
                FileOptions.SequentialScan))
            {
                if (stream.Length is < 1 or > MaxInputBytes)
                    throw new InvalidDataException($"Review input is outside its 1 MiB bound: {fullPath}");
                bytes = new byte[checked((int)stream.Length)];
                stream.ReadExactly(bytes);
            }
            if (bytes.Length != info.Length)
                throw new InvalidDataException("Review input changed while its bytes were read: " + fullPath);
            string key = fullPath;
            if (_files.TryGetValue(key, out FileSnapshot? existing))
            {
                if (!CryptographicOperations.FixedTimeEquals(existing.Bytes, bytes))
                    throw new InvalidDataException("Review input changed during one review operation: " + fullPath);
                return existing;
            }
            if (_files.Count >= MaxInputCount || _uniqueBytes > MaxTotalInputBytes - bytes.Length)
                throw new InvalidDataException("Review inputs exceed the 128-file / 8 MiB aggregate bound.");
            FileSnapshot snapshot = new(fullPath, kind, bytes, Sha(bytes));
            _files.Add(key, snapshot);
            _uniqueBytes += bytes.Length;
            return snapshot;
        }

        private void AddInput(FileSnapshot snapshot, string ownerPath, string ownerSha, string kind)
        {
            if (_inputs.Any(input => PathComparer.Equals(input.Path, snapshot.Path) &&
                PathComparer.Equals(input.OwnerProjectPath, ownerPath))) return;
            if (_totalBytes > MaxTotalInputBytes - snapshot.Bytes.Length)
                throw new InvalidDataException("Review input ownership rows exceed the 8 MiB aggregate report bound.");
            _inputs.Add(new(kind, snapshot.Path, ownerPath, ownerSha, snapshot.Bytes.Length,
                snapshot.Sha256, Convert.ToBase64String(snapshot.Bytes)));
            _totalBytes += snapshot.Bytes.Length;
            if (_inputs.Count > MaxInputCount)
                throw new InvalidDataException("Review input-owner rows exceed the 128-row bound.");
        }

        private void AddFacts(XElement element, string inputPath, string ownerPath, string ownerSha, string parentPath, int depth)
        {
            if (depth > 64) throw new InvalidDataException("Build import XML exceeds the 64-level static review bound.");
            if (_facts.Count >= MaxFactCount)
                throw new InvalidDataException("Build import XML exceeds the 20,000-fact review bound.");
            string name = element.Name.ToString();
            string elementPath = parentPath.Length == 0 ? name : parentPath;
            string? condition = element.Attribute("Condition")?.Value;
            string text = string.Concat(element.Nodes().OfType<XText>().Select(node => node.Value));
            if (text.Length > 16_384)
                throw new InvalidDataException("A build import XML text value exceeds the 16 KiB fact bound.");
            AttributeRow[] attrs = element.Attributes().Select(attribute =>
                new AttributeRow(attribute.Name.ToString(), attribute.Value))
                .OrderBy(attribute => attribute.Name, StringComparer.Ordinal).ToArray();
            _facts.Add(new(inputPath, ownerPath, ownerSha, elementPath, name, Line(element), condition, text, attrs));

            Dictionary<string, int> occurrence = new(StringComparer.Ordinal);
            foreach (XElement child in element.Elements())
            {
                string childName = child.Name.ToString();
                int index = occurrence.TryGetValue(childName, out int seen) ? seen + 1 : 1;
                occurrence[childName] = index;
                AddFacts(child, inputPath, ownerPath, ownerSha, elementPath + "/" + childName + "[" + index + "]", depth + 1);
            }
        }

        private void AddEdge(string ownerPath, string ownerSha, string sourcePath, int line, string kind, string expression, string reason)
        {
            string key = ownerPath + "\n" + sourcePath + "\n" + line + "\n" + kind + "\n" + expression + "\n" + reason;
            if (_edgeKeys.Add(key)) _edges.Add(new(ownerPath, ownerSha, sourcePath, line, kind, expression, reason));
            if (_edges.Count > MaxEdgeCount)
                throw new InvalidDataException("Import review has more than 4,096 unresolved or conditional edges.");
        }
    }

    private static XDocument ParseXml(byte[] bytes, string path)
    {
        using MemoryStream stream = new(bytes, writable: false);
        using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxXmlCharacters,
            MaxCharactersFromEntities = 0,
            IgnoreComments = false,
            IgnoreWhitespace = false,
            CloseInput = false
        });
        try { return XDocument.Load(reader, LoadOptions.SetLineInfo); }
        catch (XmlException ex) { throw new XmlException($"Static XML review refused malformed input {path}: {ex.Message}", ex); }
    }

    private static ReviewReportV2 ToV2(ReviewReport report, string sdkRoot, string sdkVersion,
        IReadOnlyList<string> sdkNames)
    {
        if (sdkNames.Count is < 1 or > 16)
            throw new InvalidDataException("Versioned SDK bootstrap review requires 1 to 16 simple SDK declarations.");
        List<SdkBootstrapInput> inputs = [];
        foreach (string sdkName in sdkNames)
        {
            if (sdkName.Length is < 1 or > 128 || sdkName.Any(ch =>
                !(char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_')))
                throw new InvalidDataException("SDK declaration is not a bounded simple SDK name: " + sdkName);
            foreach (string fileName in new[] { "Sdk.props", "Sdk.targets" })
            {
                string relative = Path.Combine("Sdks", sdkName, "Sdk", fileName);
                string candidate = Path.GetFullPath(Path.Combine(sdkRoot, relative));
                EnsureWithinRoot(candidate, sdkRoot, "SDK bootstrap input");
                EnsureNoReparsePath(candidate, sdkRoot);
                FileInfo info = new(candidate);
                if (!info.Exists || info.Length is < 1 or > MaxInputBytes)
                    throw new InvalidDataException("SDK bootstrap input is missing or exceeds its 1 MiB bound: " + candidate);
                byte[] content;
                using (FileStream stream = new(candidate, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.SequentialScan))
                {
                    if (stream.Length is < 1 or > MaxInputBytes)
                        throw new InvalidDataException("SDK bootstrap input is outside its 1 MiB bound: " + candidate);
                    content = new byte[checked((int)stream.Length)];
                    stream.ReadExactly(content);
                }
                if (content.Length != info.Length)
                    throw new InvalidDataException("SDK bootstrap input changed while its bytes were read: " + candidate);
                inputs.Add(new SdkBootstrapInput(sdkName, relative.Replace(Path.DirectorySeparatorChar, '/'),
                    candidate, content.Length, Sha(content), Convert.ToBase64String(content)));
            }
        }
        string limitation = "SDK bootstrap inputs pin only the immediate SDK props/targets bytes for the explicitly named SDK root/version. Nested SDK imports, SDK selection, package resolution, conditions, evaluation, targets and compiler effects remain unresolved; this report is Unreviewed and NotAdmitted.";
        return new ReviewReportV2(SchemaV2, report.ReviewStatus, report.AdmissionStatus,
            report.EvaluationInvoked, report.CaptureProduced, report.ClosureComplete, report.RootProjectPath,
            report.GraphRoot, sdkRoot, sdkVersion, report.ProjectCount, report.InputFileCount,
            report.UniqueInputFileCount, report.TotalInputBytes, report.Projects, report.Inputs, report.Facts,
            report.UnresolvedEdges, inputs.OrderBy(input => input.SdkName, StringComparer.Ordinal)
                .ThenBy(input => input.RelativePath, StringComparer.Ordinal).ToArray(), [limitation]);
    }

    private static string CanonicalDirectory(string value, string label)
    {
        if (!Path.IsPathFullyQualified(value)) throw new ArgumentException(label + " must be absolute.");
        string full = Path.GetFullPath(value);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException(label + " does not exist: " + full);
        EnsureNoReparseAncestors(full);
        return Path.TrimEndingDirectorySeparator(full);
    }

    private static string CanonicalFile(string value, string label, string root)
    {
        if (!Path.IsPathFullyQualified(value)) throw new ArgumentException(label + " must be absolute.");
        string full = Path.GetFullPath(value);
        EnsureWithinRoot(full, root, label);
        EnsureNoReparsePath(full, root);
        FileInfo info = new(full);
        if (!info.Exists || info.Length is < 1 or > MaxInputBytes)
            throw new InvalidDataException(label + " is missing or exceeds the 1 MiB bound: " + full);
        return full;
    }

    private static bool HasExpansionOrPattern(string value) =>
        value.Length == 0 || value.IndexOfAny(['$', '@', '%', '*', '?', ';']) >= 0;

    private static bool IsWithinRoot(string path, string root)
    {
        string relative = Path.GetRelativePath(root, path);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return relative != "." && !Path.IsPathFullyQualified(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, comparison) &&
            !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, comparison);
    }

    private static void EnsureWithinRoot(string path, string root, string label)
    {
        if (!IsWithinRoot(path, root))
            throw new InvalidDataException(label + " must remain beneath the declared graph root: " + path);
    }

    private static void EnsureNoReparsePath(string path, string root)
    {
        string fullRoot = Path.GetFullPath(root);
        string fullPath = Path.GetFullPath(path);
        if (PathComparer.Equals(fullPath, fullRoot))
        {
            EnsureNoReparseAncestors(fullRoot);
            return;
        }
        EnsureWithinRoot(fullPath, fullRoot, "path");
        string relative = Path.GetRelativePath(fullRoot, fullPath);
        string current = fullRoot;
        EnsureNoReparseAncestors(fullRoot);
        foreach (string segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Review path cannot contain a symbolic link or reparse point: " + current);
        }
    }

    private static void EnsureNoReparseAncestors(string path)
    {
        string? current = Path.GetFullPath(path);
        while (current is not null)
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Review path cannot contain a symbolic link or reparse point: " + current);
            current = Path.GetDirectoryName(current);
        }
    }

    private static void WriteNewFile(string output, byte[] bytes)
    {
        string temporary = output + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, output, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static int Line(XElement element) => element is IXmlLineInfo info && info.HasLineInfo() ? info.LineNumber : 0;
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
