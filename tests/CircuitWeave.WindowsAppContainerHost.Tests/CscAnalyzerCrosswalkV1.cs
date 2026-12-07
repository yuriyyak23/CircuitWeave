using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

/// <summary>One analyzer image copied from a concrete compiler or project capture.</summary>
internal sealed record CscAnalyzerImageV1(string Path, byte[] Bytes, string Sha256);

/// <summary>
/// Diagnostic-only correlation between analyzers in an observed Csc invocation and the
/// project's captured generator inputs. This is not a generator execution receipt or
/// accepted P-01 evidence. Dependency closure is deliberately reported as unevaluated.
/// </summary>
internal sealed record CscAnalyzerCrosswalkV1(
    string Schema,
    string Status,
    bool Accepted,
    string AnalyzerCoverage,
    string DependencyClosure,
    IReadOnlyList<CscAnalyzerCrosswalkRowV1> Analyzers,
    IReadOnlyList<string> Refusals)
{
    public const string SchemaV1 = "circuitweave.csc-analyzer-crosswalk/v1";

    public static CscAnalyzerCrosswalkV1 Create(
        IReadOnlyList<CscAnalyzerImageV1> cscAnalyzers,
        IReadOnlyList<CscAnalyzerImageV1> projectGeneratorAnalyzers)
    {
        ArgumentNullException.ThrowIfNull(cscAnalyzers);
        ArgumentNullException.ThrowIfNull(projectGeneratorAnalyzers);

        List<string> refusals = [];
        if (cscAnalyzers.Count == 0)
            refusals.Add("Csc analyzer list is empty.");

        long totalBytes = 0;
        ValidateRows("Csc", cscAnalyzers, required: true);
        ValidateRows("project", projectGeneratorAnalyzers, required: false);
        if (refusals.Count != 0)
            return new(SchemaV1, "Refused", Accepted: false, "Refused", "NotEvaluated", [], refusals.Distinct(StringComparer.Ordinal).ToArray());

        Dictionary<string, CscAnalyzerImageV1> projectByHash = [];
        foreach (CscAnalyzerImageV1 row in projectGeneratorAnalyzers)
        {
            string hash = row.Sha256.ToLowerInvariant();
            if (!projectByHash.TryAdd(hash, row))
                refusals.Add("Captured project analyzer byte identity is duplicated: " + hash + ".");
        }

        List<AnalyzerAssembly> assemblies = [];
        foreach (CscAnalyzerImageV1 row in cscAnalyzers)
        {
            try { assemblies.Add(ReadAssembly(row)); }
            catch (Exception ex) when (ex is BadImageFormatException or IOException or InvalidOperationException or ArgumentOutOfRangeException)
            {
                refusals.Add("Csc analyzer metadata could not be read (" + ex.GetType().Name + "): " + row.Path + ".");
                assemblies.Add(new(row, string.Empty, new Dictionary<string, AnalyzerType>(StringComparer.Ordinal), []));
            }
        }

        Dictionary<string, AnalyzerAssembly?> assemblyByName = new(StringComparer.OrdinalIgnoreCase);
        foreach (AnalyzerAssembly assembly in assemblies.Where(item => item.AssemblyName.Length != 0))
        {
            if (!assemblyByName.TryAdd(assembly.AssemblyName, assembly))
            {
                assemblyByName[assembly.AssemblyName] = null;
                refusals.Add("Csc analyzer assembly identity is duplicated and cannot be resolved: " + assembly.AssemblyName + ".");
            }
        }
        Dictionary<string, AnalyzerKind> initialKinds = assemblies.ToDictionary(
            assembly => assembly.Row.Path,
            assembly => ClassifyAssembly(assembly, assemblyByName),
            StringComparer.OrdinalIgnoreCase);
        HashSet<string> generatorSupportAssemblies = FindGeneratorSupportAssemblies(assemblies, assemblyByName, initialKinds);

        List<CscAnalyzerCrosswalkRowV1> crosswalkRows = [];
        foreach (AnalyzerAssembly assembly in assemblies)
        {
            CscAnalyzerImageV1 cscRow = assembly.Row;
            AnalyzerKind kind = initialKinds[assembly.Row.Path];
            if (kind == AnalyzerKind.Unknown && generatorSupportAssemblies.Contains(assembly.AssemblyName))
                kind = AnalyzerKind.GeneratorSupportDependency;
            if (kind == AnalyzerKind.Unknown)
                refusals.Add("Csc analyzer has no recognized generator, diagnostic analyzer, or generator-support role in the observed assembly graph: " + cscRow.Path + ".");

            string? matchedProjectPath = null;
            bool matched = false;
            bool requiresProjectInput = kind is AnalyzerKind.SourceGenerator or AnalyzerKind.GeneratorSupportDependency;
            if (requiresProjectInput && projectByHash.TryGetValue(cscRow.Sha256.ToLowerInvariant(), out CscAnalyzerImageV1? projectRow))
            {
                matched = cscRow.Bytes.AsSpan().SequenceEqual(projectRow.Bytes);
                if (matched) matchedProjectPath = projectRow.Path;
                else refusals.Add("Csc and project analyzer rows share a hash but their bytes differ: " + cscRow.Path + ".");
            }

            crosswalkRows.Add(new(
                cscRow.Path,
                cscRow.Bytes.LongLength,
                cscRow.Sha256.ToLowerInvariant(),
                kind.ToString(),
                requiresProjectInput ? matched : null,
                matchedProjectPath));
        }

        bool unknown = crosswalkRows.Any(row => row.Classification == nameof(AnalyzerKind.Unknown));
        bool missing = crosswalkRows.Any(row => row.Classification is nameof(AnalyzerKind.SourceGenerator) or nameof(AnalyzerKind.GeneratorSupportDependency) && row.ProjectInputMatched != true);
        bool refused = refusals.Count != 0;
        string coverage = refused || unknown ? "Refused" : missing ? "Incomplete" : "Complete";
        return new(
            SchemaV1,
            refused || unknown || missing ? "Refused" : "DiagnosticOnly",
            Accepted: false,
            coverage,
            DependencyClosure: "NotEvaluated",
            crosswalkRows,
            refusals.Distinct(StringComparer.Ordinal).ToArray());

        void ValidateRows(string label, IReadOnlyList<CscAnalyzerImageV1> rows, bool required)
        {
            if (rows.Count > 2048)
            {
                refusals.Add(label + " analyzer count exceeds 2048.");
                return;
            }
            HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> hashes = new(StringComparer.Ordinal);
            foreach (CscAnalyzerImageV1? nullableRow in rows)
            {
                CscAnalyzerImageV1? row = nullableRow;
                if (row is null || string.IsNullOrWhiteSpace(row.Path) || row.Path.Length > 4096 ||
                    Path.IsPathRooted(row.Path) || row.Path.Split(['/', '\\']).Any(part => part is ".." or "."))
                {
                    refusals.Add(label + " analyzer has an empty or unsafe relative path.");
                    continue;
                }
                if (!paths.Add(row.Path)) refusals.Add(label + " analyzer path is duplicated: " + row.Path + ".");
                if (row.Bytes is null || row.Bytes.Length is < 1 or > 32 * 1024 * 1024)
                {
                    refusals.Add(label + " analyzer image is empty or exceeds 32 MiB: " + row.Path + ".");
                    continue;
                }
                totalBytes += row.Bytes.LongLength;
                if (totalBytes > 128L * 1024 * 1024)
                {
                    refusals.Add("Analyzer images exceed the aggregate 128 MiB bound.");
                    return;
                }
                string actual = Convert.ToHexStringLower(SHA256.HashData(row.Bytes));
                if (!IsSha256(row.Sha256) || !string.Equals(actual, row.Sha256, StringComparison.OrdinalIgnoreCase))
                    refusals.Add(label + " analyzer SHA-256 does not match its bytes: " + row.Path + ".");
                if (!hashes.Add(actual)) refusals.Add(label + " analyzer byte identity is duplicated: " + actual + ".");
            }
            if (required && rows.Count == 0) refusals.Add(label + " analyzer list is empty.");
        }
    }

    /// <summary>Exercise complete, exact 8080 project/Csc mismatch, missing-input, bad-pin, and malformed-image vectors against captured Csc bytes.</summary>
    public static void RunFixtures(IReadOnlyList<CscAnalyzerImageV1> cscAnalyzers,
        IReadOnlyList<CscAnalyzerImageV1> evaluatedProjectInputs)
    {
        CscAnalyzerCrosswalkV1 classified = Create(cscAnalyzers, []);
        if (classified.Analyzers.Any(row => row.Classification == nameof(AnalyzerKind.Unknown)) ||
            classified.Analyzers.Count != cscAnalyzers.Count)
            throw new InvalidDataException("Csc analyzer crosswalk fixture could not classify every captured analyzer row: " +
                string.Join("; ", classified.Refusals) + " Rows: " +
                string.Join(", ", classified.Analyzers.Where(row => row.Classification == nameof(AnalyzerKind.Unknown)).Select(row => row.CscPath)));

        List<CscAnalyzerImageV1> generatorInputs = [];
        for (int index = 0; index < cscAnalyzers.Count; index++)
            if (classified.Analyzers[index].Classification is nameof(AnalyzerKind.SourceGenerator) or nameof(AnalyzerKind.GeneratorSupportDependency))
                generatorInputs.Add(cscAnalyzers[index] with { Path = "fixture/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".dll" });
        if (generatorInputs.Count == 0)
            throw new InvalidDataException("Csc analyzer crosswalk fixture requires at least one source generator.");

        CscAnalyzerCrosswalkV1 complete = Create(cscAnalyzers, generatorInputs);
        if (complete.Status != "DiagnosticOnly" || complete.AnalyzerCoverage != "Complete" || complete.Accepted ||
            complete.DependencyClosure != "NotEvaluated")
            throw new InvalidDataException("Complete analyzer crosswalk fixture did not remain diagnostic-only and unaccepted.");

        // Reproduce the latest 8080 run's evaluated-project view: the Csc
        // response has ten analyzer images, while GeneratorInputs contains only
        // the two SDK diagnostic analyzers. The eight generator/support images
        // are physically present in the Csc bundle but must remain unmatched.
        CscAnalyzerCrosswalkRowV1[] expectedDiagnostics = classified.Analyzers
            .Where(row => row.Classification == nameof(AnalyzerKind.DiagnosticAnalyzer)).ToArray();
        CscAnalyzerCrosswalkRowV1[] expectedGenerators = classified.Analyzers
            .Where(row => row.Classification == nameof(AnalyzerKind.SourceGenerator)).ToArray();
        CscAnalyzerCrosswalkRowV1[] expectedSupport = classified.Analyzers
            .Where(row => row.Classification == nameof(AnalyzerKind.GeneratorSupportDependency)).ToArray();
        if (cscAnalyzers.Count != 10 || expectedDiagnostics.Length != 2 || expectedGenerators.Length != 7 ||
            expectedSupport.Length != 1)
            throw new InvalidDataException("Exact 8080 mismatch fixture requires 10 Csc rows classified 2 diagnostic, 7 generator, and 1 support dependency.");

        if (evaluatedProjectInputs.Count != 2)
            throw new InvalidDataException("Exact 8080 mismatch fixture requires the two analyzer images embedded in the evaluated SDK project capture.");
        foreach (CscAnalyzerCrosswalkRowV1 diagnostic in expectedDiagnostics)
        {
            CscAnalyzerImageV1 cscImage = cscAnalyzers.Single(image => image.Path == diagnostic.CscPath);
            if (evaluatedProjectInputs.Count(projectImage =>
                    projectImage.Sha256.Equals(cscImage.Sha256, StringComparison.OrdinalIgnoreCase) &&
                    projectImage.Bytes.AsSpan().SequenceEqual(cscImage.Bytes)) != 1)
                throw new InvalidDataException("Evaluated project capture does not contain exactly one byte-identical row for Csc diagnostic analyzer " + diagnostic.CscPath + ".");
        }
        CscAnalyzerCrosswalkV1 exactProjectMismatch = Create(cscAnalyzers, evaluatedProjectInputs);
        if (exactProjectMismatch.Status != "Refused" || exactProjectMismatch.Accepted ||
            exactProjectMismatch.AnalyzerCoverage != "Incomplete" ||
            exactProjectMismatch.DependencyClosure != "NotEvaluated" ||
            exactProjectMismatch.Analyzers.Count != 10 ||
            exactProjectMismatch.Analyzers.Count(row => row.Classification == nameof(AnalyzerKind.DiagnosticAnalyzer)) != 2 ||
            exactProjectMismatch.Analyzers.Count(row => row.Classification == nameof(AnalyzerKind.SourceGenerator)) != 7 ||
            exactProjectMismatch.Analyzers.Count(row => row.Classification == nameof(AnalyzerKind.GeneratorSupportDependency)) != 1 ||
            exactProjectMismatch.Analyzers.Count(row => row.ProjectInputMatched == false) != 8 ||
            exactProjectMismatch.Analyzers.Count(row => row.ProjectInputMatched is null) != 2 ||
            exactProjectMismatch.Analyzers.Any(row => row.ProjectPath is not null))
            throw new InvalidDataException("Exact 8080 project/Csc mismatch did not remain Refused/Incomplete/unaccepted with exactly 2 diagnostic, 7 generator, 1 support, and 8 unmatched rows.");

        CscAnalyzerCrosswalkV1 missing = Create(cscAnalyzers, generatorInputs.Skip(1).ToArray());
        if (missing.Status != "Refused" || missing.AnalyzerCoverage != "Incomplete" || missing.Accepted)
            throw new InvalidDataException("Missing source-generator mutation was not refused.");

        CscAnalyzerImageV1 first = generatorInputs[0];
        string wrongHash = first.Sha256[0] == '0' ? "1" + first.Sha256[1..] : "0" + first.Sha256[1..];
        CscAnalyzerCrosswalkV1 pinMutation = Create(cscAnalyzers, [first with { Sha256 = wrongHash }, .. generatorInputs.Skip(1)]);
        if (pinMutation.Status != "Refused" || pinMutation.Accepted)
            throw new InvalidDataException("Analyzer byte-hash mutation was not refused.");

        byte[] malformedBytes = [0x43, 0x57, 0x48, 0x4C, 0x53];
        CscAnalyzerImageV1 malformed = new("analyzer/malformed.dll", malformedBytes,
            Convert.ToHexStringLower(SHA256.HashData(malformedBytes)));
        CscAnalyzerCrosswalkV1 malformedImage = Create([malformed], []);
        if (malformedImage.Status != "Refused" || malformedImage.Analyzers.Single().Classification != nameof(AnalyzerKind.Unknown) || malformedImage.Accepted)
            throw new InvalidDataException("Malformed analyzer image was not refused as Unknown.");
    }

    private static AnalyzerAssembly ReadAssembly(CscAnalyzerImageV1 row)
    {
        using MemoryStream stream = new(row.Bytes, writable: false);
        using PEReader pe = new(stream, PEStreamOptions.LeaveOpen);
        if (!pe.HasMetadata) throw new BadImageFormatException("Analyzer has no managed metadata.");
        MetadataReader metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly) throw new BadImageFormatException("Analyzer metadata is not an assembly.");

        AssemblyDefinition definition = metadata.GetAssemblyDefinition();
        string assemblyName = metadata.GetString(definition.Name);
        Dictionary<string, AnalyzerType> types = new(StringComparer.Ordinal);
        foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
        {
            TypeDefinition type = metadata.GetTypeDefinition(handle);
            string name = DefinitionName(metadata, handle);
            AnalyzerType analyzerType = new(
                ReadTypeEdge(metadata, type.BaseType, assemblyName),
                type.GetInterfaceImplementations().Select(interfaceHandle =>
                    ReadTypeEdge(metadata, metadata.GetInterfaceImplementation(interfaceHandle).Interface, assemblyName))
                    .Where(edge => edge is not null).Cast<AnalyzerTypeEdge>().ToArray());
            if (!types.TryAdd(name, analyzerType))
                throw new BadImageFormatException("Analyzer metadata contains duplicate type identities.");
        }
        string[] references = metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new(row, assemblyName, types, references);
    }

    private static AnalyzerTypeEdge? ReadTypeEdge(MetadataReader metadata, EntityHandle handle, string localAssemblyName)
    {
        if (handle.IsNil) return null;
        if (handle.Kind == HandleKind.TypeDefinition)
            return new(localAssemblyName, DefinitionName(metadata, (TypeDefinitionHandle)handle));
        if (handle.Kind != HandleKind.TypeReference) return null;
        TypeReference reference = metadata.GetTypeReference((TypeReferenceHandle)handle);
        string name = TypeName(metadata.GetString(reference.Namespace), metadata.GetString(reference.Name));
        EntityHandle scope = reference.ResolutionScope;
        if (scope.Kind == HandleKind.AssemblyReference)
        {
            string assembly = metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
            return new(assembly, name);
        }
        if (scope.Kind == HandleKind.TypeReference)
        {
            AnalyzerTypeEdge? parentEdge = ReadTypeEdge(metadata, scope, localAssemblyName);
            if (parentEdge is null) return null;
            string nestedName = parentEdge.TypeName + "+" + metadata.GetString(reference.Name);
            return parentEdge with { TypeName = nestedName };
        }
        return null;
    }

    private static string DefinitionName(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        TypeDefinition type = metadata.GetTypeDefinition(handle);
        string name = metadata.GetString(type.Name);
        TypeDefinitionHandle declaringType = type.GetDeclaringType();
        if (!declaringType.IsNil) return DefinitionName(metadata, declaringType) + "+" + name;
        return TypeName(metadata.GetString(type.Namespace), name);
    }

    private static AnalyzerKind ClassifyAssembly(AnalyzerAssembly assembly,
        IReadOnlyDictionary<string, AnalyzerAssembly?> assembliesByName)
    {
        bool hasGenerator = assembly.Types.Keys.Any(typeName => ImplementsGenerator(
            new(assembly.AssemblyName, typeName), assembliesByName, new HashSet<TypeIdentity>()));
        if (hasGenerator) return AnalyzerKind.SourceGenerator;
        bool hasDiagnosticAnalyzer = assembly.Types.Keys.Any(typeName => IsDiagnosticAnalyzer(
            new(assembly.AssemblyName, typeName), assembliesByName, new HashSet<TypeIdentity>()));
        return hasDiagnosticAnalyzer ? AnalyzerKind.DiagnosticAnalyzer : AnalyzerKind.Unknown;
    }

    private static bool ImplementsGenerator(TypeIdentity identity, IReadOnlyDictionary<string, AnalyzerAssembly?> assemblies,
        HashSet<TypeIdentity> visited)
    {
        if (!visited.Add(identity) || !TryGetType(identity, assemblies, out AnalyzerType? type) || type is null) return false;
        foreach (AnalyzerTypeEdge edge in type.Interfaces)
        {
            if (edge.AssemblyName.Equals("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase) &&
                edge.TypeName is "Microsoft.CodeAnalysis.ISourceGenerator" or "Microsoft.CodeAnalysis.IIncrementalGenerator") return true;
            if (ImplementsGenerator(new(edge.AssemblyName, edge.TypeName), assemblies, visited)) return true;
        }
        return type.BaseType is not null && ImplementsGenerator(
            new(type.BaseType.AssemblyName, type.BaseType.TypeName), assemblies, visited);
    }

    private static bool IsDiagnosticAnalyzer(TypeIdentity identity, IReadOnlyDictionary<string, AnalyzerAssembly?> assemblies,
        HashSet<TypeIdentity> visited)
    {
        if (!visited.Add(identity) || !TryGetType(identity, assemblies, out AnalyzerType? type) || type is null || type.BaseType is null) return false;
        AnalyzerTypeEdge baseType = type.BaseType;
        if (baseType.AssemblyName.Equals("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase) &&
            baseType.TypeName == "Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer") return true;
        return IsDiagnosticAnalyzer(new(baseType.AssemblyName, baseType.TypeName), assemblies, visited);
    }

    private static bool TryGetType(TypeIdentity identity, IReadOnlyDictionary<string, AnalyzerAssembly?> assemblies,
        out AnalyzerType? type)
    {
        type = null;
        return assemblies.TryGetValue(identity.AssemblyName, out AnalyzerAssembly? assembly) && assembly is not null &&
            assembly.Types.TryGetValue(identity.TypeName, out type);
    }

    private static HashSet<string> FindGeneratorSupportAssemblies(IReadOnlyList<AnalyzerAssembly> assemblies,
        IReadOnlyDictionary<string, AnalyzerAssembly?> assembliesByName, IReadOnlyDictionary<string, AnalyzerKind> kinds)
    {
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> pending = new(assemblies.Where(assembly => kinds[assembly.Row.Path] == AnalyzerKind.SourceGenerator)
            .Select(assembly => assembly.AssemblyName));
        while (pending.TryDequeue(out string? name))
        {
            if (!visited.Add(name) || !assembliesByName.TryGetValue(name, out AnalyzerAssembly? assembly) || assembly is null)
                continue;
            foreach (string reference in assembly.References)
                if (assembliesByName.TryGetValue(reference, out AnalyzerAssembly? target) && target is not null)
                    pending.Enqueue(reference);
        }
        return visited;
    }

    private static string TypeName(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(character => char.IsAsciiHexDigit(character));

    private enum AnalyzerKind { SourceGenerator, DiagnosticAnalyzer, GeneratorSupportDependency, Unknown }

    private sealed record AnalyzerAssembly(CscAnalyzerImageV1 Row, string AssemblyName,
        IReadOnlyDictionary<string, AnalyzerType> Types, IReadOnlyList<string> References);
    private sealed record AnalyzerType(AnalyzerTypeEdge? BaseType, IReadOnlyList<AnalyzerTypeEdge> Interfaces);
    private sealed record AnalyzerTypeEdge(string AssemblyName, string TypeName);
    private sealed record TypeIdentity(string AssemblyName, string TypeName);
}

internal sealed record CscAnalyzerCrosswalkRowV1(
    string CscPath,
    long ByteLength,
    string Sha256,
    string Classification,
    bool? ProjectInputMatched,
    string? ProjectPath);
