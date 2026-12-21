using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

public sealed record CSharpHlsRootResolutionOutcomeV1(string RootId, string Status, string Code, string Message,
    string? SourcePath = null, int? Start = null, int? Length = null);
public sealed record CSharpHlsUncompanionedIntentV1(string RootId, string SourcePath, string SourceSha256,
    int DeclarationStart, int DeclarationLength, string MetadataType, string Member,
    IReadOnlyList<string> ParameterTypes, string ReturnType, string IntentAttribute, string? ModuleName,
    string Code, string? IgnoreReason);
public sealed record CSharpHlsCompanionResolutionV1(string Status, string Code,
    IReadOnlyList<HardwareBindingEntry> Bindings, IReadOnlyList<string> Diagnostics,
    IReadOnlyList<CSharpHlsRootResolutionOutcomeV1>? RootOutcomes = null);

/// <summary>Resolves CircuitWeave-owned companion metadata against one immutable Roslyn snapshot.</summary>
public static class CSharpHlsCompanionResolverV1
{
    internal static RegisterEquationV1[] BindStateResults(CSharpHlsTransitionV1 transition,
        CSharpHlsCompanionSetV1 companions, CSharpHlsCompanionResolutionV1 resolution,
        string selectedRootId, PinnedRoslynCandidateInputs inputs, HwToolchainIdentity toolchain)
    {
        transition.Validate(companions, selectedRootId);
        Dictionary<string, HardwareBindingEntry> bindings = resolution.Bindings.ToDictionary(b => b.BindingId, StringComparer.Ordinal);
        return transition.Results.Select(row =>
        {
            if (!bindings.TryGetValue(row.RootId, out HardwareBindingEntry? binding))
                throw new InvalidDataException("Unresolved transition equation: " + row.RootId);
            HardwareBindingSource source = binding.Source;
            string selector = source.Type + "." + source.Member + "(" +
                string.Join(",", source.ParameterTypes) + "):" + source.ReturnType;
            return new RegisterEquationV1(row.StateParameter, row.OutputPort,
                inputs.CreateRequest(toolchain, selector), binding);
        }).ToArray();
    }

    /// <summary>Find explicit method-, type-, field- or property-level hardware intent that has no exact companion selector.</summary>
    public static IReadOnlyList<CSharpHlsUncompanionedIntentV1> DiscoverUncompanionedIntents(
        PinnedRoslynCandidateInputs inputs, CSharpHlsCompanionSetV1 companions) =>
        DiscoverUncompanionedIntents(inputs, companions, default);

    public static IReadOnlyList<CSharpHlsUncompanionedIntentV1> DiscoverUncompanionedIntents(
        PinnedRoslynCandidateInputs inputs, CSharpHlsCompanionSetV1 companions, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(companions);
        IReadOnlyList<CSharpCompilation> compilations = inputs.HasProjectReferences
            ? inputs.GetCompiledGraph(token).Nodes.Select(node => (CSharpCompilation)node.Compilation).ToArray()
            : [inputs.Compile(token)];
        Dictionary<string, string> sourcePins = inputs.SourcePins();
        List<CSharpHlsUncompanionedIntentV1> findings = [];
        HashSet<string> discoveredTypes = new(StringComparer.Ordinal);
        foreach (CSharpCompilation compilation in compilations)
        {
            string assemblyName = compilation.AssemblyName ?? "";
            foreach (SyntaxTree tree in compilation.SyntaxTrees.OrderBy(t => t.FilePath, StringComparer.Ordinal))
            {
            if (!sourcePins.TryGetValue(tree.FilePath.Replace('\\', '/'), out string? sourceSha)) continue;
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (MethodDeclarationSyntax declaration in tree.GetRoot(token).DescendantNodes()
                         .OfType<MethodDeclarationSyntax>().OrderBy(m => m.SpanStart))
            {
                if (model.GetDeclaredSymbol(declaration) is not IMethodSymbol method || method.IsImplicitlyDeclared ||
                    method.MethodKind != MethodKind.Ordinary) continue;
                AttributeData[] declaredMethodIntent = method.GetAttributes()
                    .Concat(method.Parameters.SelectMany(parameter => parameter.GetAttributes()))
                    .Concat(method.GetReturnTypeAttributes())
                    .Where(a => IntentName(a) is not null).ToArray();
                if (declaredMethodIntent.Length == 0) continue;
                AttributeData[] effectiveIntentAttributes = declaredMethodIntent
                    .Concat(method.ContainingType.GetAttributes())
                    .Where(a => IntentName(a) is not null).ToArray();
                string[] intentAttributes = effectiveIntentAttributes
                    .Select(IntentName).Where(name => name is not null).Select(name => name!)
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                if (intentAttributes.Length == 0) continue;
                string intentLabel = string.Join("+", intentAttributes);
                string? ignoreReason = effectiveIntentAttributes.FirstOrDefault(a =>
                    a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute")?
                    .ConstructorArguments.FirstOrDefault().Value as string;
                string outcomeCode = intentAttributes.Contains("HwIgnore", StringComparer.Ordinal) &&
                    string.IsNullOrWhiteSpace(ignoreReason) ? "CWHLS1203" : "CWHLS1201";
                string metadataType = MetadataType(method.ContainingType);
                string[] parameters = method.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type)).ToArray();
                string returnType = RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType);
                bool hasExactCompanion = companions.Roots.Any(root => root.AssemblyName == assemblyName &&
                    root.SourcePath == tree.FilePath.Replace('\\', '/') && root.MetadataType == metadataType &&
                    root.Member == method.Name && root.GenericArity == method.Arity &&
                    root.ParameterTypes.SequenceEqual(parameters, StringComparer.Ordinal) && root.ReturnType == returnType);
                if (hasExactCompanion) continue;
                Microsoft.CodeAnalysis.Text.TextSpan span = declaration.Span;
                string? moduleName = method.ContainingType.GetAttributes().FirstOrDefault(a =>
                    a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwModuleAttribute")?
                    .ConstructorArguments.FirstOrDefault().Value as string;
                string stableIdentity = string.Join("\\n", assemblyName, metadataType, method.Name, sourceSha,
                    string.Join(",", parameters), returnType, tree.FilePath.Replace('\\', '/'), span.Start,
                    span.Length, intentLabel);
                string rootId = "discovered-intent-" + Sha(Encoding.UTF8.GetBytes(stableIdentity))[..32];
                findings.Add(new(rootId, tree.FilePath.Replace('\\', '/'), sourceSha, span.Start, span.Length,
                    metadataType, method.Name, parameters, returnType, intentLabel, moduleName, outcomeCode, ignoreReason));
            }
            foreach (TypeDeclarationSyntax declaration in tree.GetRoot(token).DescendantNodes()
                         .OfType<TypeDeclarationSyntax>().OrderBy(t => t.SpanStart))
            {
                if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol type) continue;
                string metadataType = MetadataType(type);
                AttributeData[] typeIntents = type.GetAttributes().Where(a =>
                        a.ApplicationSyntaxReference?.SyntaxTree == tree &&
                        declaration.Span.Contains(a.ApplicationSyntaxReference.Span) &&
                        TypeIntentName(a) is not null)
                    .ToArray();
                if (typeIntents.Length == 0 || !discoveredTypes.Add(assemblyName + ":" + metadataType)) continue;
                bool methodIntent = type.GetMembers().OfType<IMethodSymbol>().Any(m =>
                    m.GetAttributes().Any(a => IntentName(a) is not null));
                bool hasTypeCompanion = companions.Roots.Any(root => root.AssemblyName == assemblyName &&
                    root.MetadataType == metadataType);
                if (methodIntent || hasTypeCompanion) continue;
                string intentLabel = string.Join("+", typeIntents.Select(TypeIntentName)
                    .Where(name => name is not null).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                string? ignoreReason = typeIntents.FirstOrDefault(a =>
                    a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute")?
                    .ConstructorArguments.FirstOrDefault().Value as string;
                string outcomeCode = intentLabel.Split('+').Contains("HwIgnore", StringComparer.Ordinal) &&
                    string.IsNullOrWhiteSpace(ignoreReason) ? "CWHLS1203" : "CWHLS1201";
                string? moduleName = typeIntents.FirstOrDefault(a =>
                    a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwModuleAttribute")?
                    .ConstructorArguments.FirstOrDefault().Value as string;
                Microsoft.CodeAnalysis.Text.TextSpan span = declaration.Span;
                string stableIdentity = string.Join("\\n", assemblyName, metadataType, sourceSha,
                    tree.FilePath.Replace('\\', '/'), span.Start, span.Length, intentLabel);
                string rootId = "discovered-intent-" + Sha(Encoding.UTF8.GetBytes(stableIdentity))[..32];
                findings.Add(new(rootId, tree.FilePath.Replace('\\', '/'), sourceSha, span.Start, span.Length,
                    metadataType, "<type>", [], "", intentLabel, moduleName, outcomeCode, ignoreReason));
            }
            foreach (MemberDeclarationSyntax declaration in tree.GetRoot(token).DescendantNodes()
                         .Where(node => node is FieldDeclarationSyntax or PropertyDeclarationSyntax)
                         .OfType<MemberDeclarationSyntax>().OrderBy(node => node.SpanStart))
            {
                ISymbol[] symbols = declaration switch
                {
                    FieldDeclarationSyntax field => field.Declaration.Variables
                        .Select(variable => model.GetDeclaredSymbol(variable)).OfType<IFieldSymbol>().Cast<ISymbol>().ToArray(),
                    PropertyDeclarationSyntax property when model.GetDeclaredSymbol(property) is IPropertySymbol symbol => [symbol],
                    _ => []
                };
                foreach (ISymbol symbol in symbols)
                {
                    AttributeData[] memberIntents = symbol.GetAttributes().Where(a => IntentName(a) is not null).ToArray();
                    if (memberIntents.Length == 0 || symbol.ContainingType is not { } containingType) continue;
                    string intentLabel = string.Join("+", memberIntents.Select(IntentName)
                        .Where(name => name is not null).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                    string? ignoreReason = memberIntents.FirstOrDefault(a =>
                        a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute")?
                        .ConstructorArguments.FirstOrDefault().Value as string;
                    string outcomeCode = intentLabel.Split('+').Contains("HwIgnore", StringComparer.Ordinal) &&
                        string.IsNullOrWhiteSpace(ignoreReason) ? "CWHLS1203" : "CWHLS1201";
                    string metadataType = MetadataType(containingType);
                    Microsoft.CodeAnalysis.Text.TextSpan span = declaration.Span;
                    string member = symbol.MetadataName;
                    string stableIdentity = string.Join("\\n", assemblyName, metadataType, member, sourceSha,
                        tree.FilePath.Replace('\\', '/'), span.Start, span.Length, intentLabel);
                    string rootId = "discovered-intent-" + Sha(Encoding.UTF8.GetBytes(stableIdentity))[..32];
                    string? moduleName = containingType.GetAttributes().FirstOrDefault(a =>
                        a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwModuleAttribute")?
                        .ConstructorArguments.FirstOrDefault().Value as string;
                    string memberType = symbol switch
                    {
                        IFieldSymbol field => RoslynHardwareSymbolFingerprint.CanonicalType(field.Type),
                        IPropertySymbol property => RoslynHardwareSymbolFingerprint.CanonicalType(property.Type),
                        _ => ""
                    };
                    findings.Add(new(rootId, tree.FilePath.Replace('\\', '/'), sourceSha, span.Start, span.Length,
                        metadataType, member, [], memberType, intentLabel, moduleName, outcomeCode, ignoreReason));
                }
            }
        }
        }
        return findings.OrderBy(f => f.SourcePath, StringComparer.Ordinal).ThenBy(f => f.DeclarationStart)
            .ThenBy(f => f.RootId, StringComparer.Ordinal).ToArray();
    }

    public static CSharpHlsCompanionSetV1 Parse(ReadOnlySpan<byte> companionBytes)
    {
        if (companionBytes.Length is < 1 or > 1024 * 1024)
            throw new InvalidDataException("Companion source exceeds the 1 MiB limit.");
        int first = 0;
        while (first < companionBytes.Length && char.IsWhiteSpace((char)companionBytes[first])) first++;
        if (first < companionBytes.Length && companionBytes[first] == (byte)'{')
            return CSharpHlsCompanionSchemas.Parse(companionBytes);

        string source = new UTF8Encoding(false, true).GetString(companionBytes);
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source,
            new CSharpParseOptions(LanguageVersion.CSharp15));
        if (tree.GetDiagnostics().Any(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error))
            throw new InvalidDataException("Companion C# syntax is invalid.");
        ClassDeclarationSyntax[] documents = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(c => c.AttributeLists.SelectMany(a => a.Attributes)
                .Any(a => a.Name.ToString() is "CSharpHlsCompanionSet" or "CSharpHlsCompanionSetAttribute"))
            .ToArray();
        if (documents.Length != 1) throw new InvalidDataException("Expected one attributed companion set class.");
        FieldDeclarationSyntax[] fields = documents[0].Members.OfType<FieldDeclarationSyntax>()
            .Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword) &&
                f.Declaration.Type.ToString() == "string" &&
                f.Declaration.Variables.Any(v => v.Identifier.ValueText == "CanonicalJson"))
            .ToArray();
        if (fields.Length != 1 || fields[0].Declaration.Variables.Count != 1 ||
            fields[0].Declaration.Variables[0].Initializer?.Value is not LiteralExpressionSyntax literal ||
            !literal.IsKind(SyntaxKind.StringLiteralExpression))
            throw new InvalidDataException("Attributed companion must contain one canonical JSON string constant.");
        byte[] json = Encoding.UTF8.GetBytes(literal.Token.ValueText);
        CSharpHlsCompanionSetV1 value = CSharpHlsCompanionSchemas.Parse(json);
        byte[] regenerated = CSharpHlsCompanionCSharpSourceV1.Generate(value, documents[0].Identifier.ValueText);
        if (!companionBytes.SequenceEqual(regenerated))
            throw new InvalidDataException("Attributed companion source is not the canonical generated form.");
        return value;
    }

    public static CSharpHlsCompanionResolutionV1 Resolve(ReadOnlySpan<byte> canonicalJson,
        string expectedSnapshotDigest, string repository, string commit,
        PinnedRoslynCandidateInputs inputs, HwToolchainIdentity toolchain) =>
        Resolve(canonicalJson, expectedSnapshotDigest, repository, commit, inputs, toolchain, default);

    public static CSharpHlsCompanionResolutionV1 Resolve(ReadOnlySpan<byte> canonicalJson,
        string expectedSnapshotDigest, string repository, string commit,
        PinnedRoslynCandidateInputs inputs, HwToolchainIdentity toolchain, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            CSharpHlsCompanionSetV1 companions = Parse(canonicalJson);
            if (companions.SnapshotSha256 != expectedSnapshotDigest ||
                inputs.ComputeInputsDigest(toolchain) != expectedSnapshotDigest)
                return Refused("CWHLS1101", "Companion compiler snapshot digest is stale.");
            if (string.IsNullOrWhiteSpace(repository) || commit.Length != 40 || commit.Any(c => !Uri.IsHexDigit(c)))
                return Refused("CWHLS1102", "Repository and full commit identity are required.");
            PinnedRoslynProjectGraphCompilationV1? graph = inputs.HasProjectReferences
                ? inputs.GetCompiledGraph(token) : null;
            CSharpCompilation rootCompilation = graph?.Root ?? inputs.Compile(token);
            RoslynProjectCompilationNode[] compilationNodes = graph?.Nodes.ToArray() ??
                [new RoslynProjectCompilationNode(rootCompilation, inputs.SourcePins())];
            Dictionary<string, string> sourceAssemblies = inputs.SourceAssemblyPins();
            List<HardwareBindingEntry> bindings = new List<HardwareBindingEntry>();
            List<CSharpHlsRootResolutionOutcomeV1> outcomes = new List<CSharpHlsRootResolutionOutcomeV1>();
            foreach (CSharpHlsCompanionRootV1 root in companions.Roots)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    RoslynProjectCompilationNode[] owners = compilationNodes.Where(node =>
                        node.Compilation.AssemblyName == root.AssemblyName &&
                        node.PinnedTrees.ContainsKey(root.SourcePath)).Take(2).ToArray();
                    if (owners.Length != 1 || !sourceAssemblies.TryGetValue(root.SourcePath, out string? sourceAssembly) ||
                        sourceAssembly != root.AssemblyName)
                    {
                        string expectedAssembly = root.AssemblyName.Length > 96 ? root.AssemblyName[..96] : root.AssemblyName;
                        string capturedAssembly = sourceAssemblies.TryGetValue(root.SourcePath, out string? captured)
                            ? captured.Length > 96 ? captured[..96] : captured : "<missing>";
                        throw new CSharpHlsRootResolutionException("CWHLS1103",
                            $"Companion source path and assembly do not identify one captured project node: {root.RootId}; " +
                            $"ownerCount={owners.Length}; expectedAssembly={expectedAssembly}; capturedAssembly={capturedAssembly}",
                            root.SourcePath, root.DeclarationStart, root.DeclarationLength);
                    }
                    HardwareBindingEntry binding = ResolveRoot(root, (CSharpCompilation)owners[0].Compilation,
                        inputs, repository, commit);
                    bindings.Add(binding);
                    outcomes.Add(new(root.RootId, "Resolved", "CWHLS0000", "Exact Roslyn overload, source SHA and declaration span matched."));
                }
                catch (CSharpHlsRootResolutionException ex)
                { outcomes.Add(new(root.RootId, "Refused", ex.Code, ex.Message, ex.SourcePath, ex.Start, ex.Length)); }
                catch (Exception ex) when (ex is ArgumentException or InvalidDataException or FormatException or OverflowException)
                { outcomes.Add(new(root.RootId, "Refused", "CWHLS1107", ex.Message)); }
            }
            CSharpHlsRootResolutionOutcomeV1[] frozen = outcomes.ToArray();
            string status = bindings.Count == companions.Roots.Count ? "Resolved" : bindings.Count > 0 ? "Partial" : "Refused";
            string code = status == "Resolved" ? "CWHLS0000" : status == "Partial" ? "CWHLS1110" : frozen[0].Code;
            return new(status, code, bindings, frozen.Where(o => o.Status != "Resolved").Select(o => o.Message).ToArray(), frozen);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or FormatException or OverflowException)
        { return Refused("CWHLS1100", ex.Message); }
        catch (BoundedRoslynCandidateException ex)
        { return Refused(ex.Code, ex.Message); }
    }

    private static CSharpHlsCompanionResolutionV1 Refused(string code, string message) =>
        new("Refused", code, [], [message], []);

    private static string MetadataType(INamedTypeSymbol type)
    {
        string local = type.ContainingType is null ? type.MetadataName : MetadataType(type.ContainingType) + "+" + type.MetadataName;
        return type.ContainingNamespace is { IsGlobalNamespace: false } ns && type.ContainingType is null
            ? ns.ToDisplayString() + "." + local : local;
    }

    private static string? IntentName(AttributeData attribute)
    {
        INamedTypeSymbol? type = attribute.AttributeClass;
        if (type is null || !type.AllInterfaces.Any(i =>
                i.ToDisplayString() == "CircuitWeave.Contracts.IHardwareIntentAttribute" &&
                i.ContainingAssembly.Identity.GetDisplayName() == typeof(IHardwareIntentAttribute).Assembly.GetName().FullName))
            return null;
        return type.Name.EndsWith("Attribute", StringComparison.Ordinal)
            ? type.Name[..^"Attribute".Length] : type.Name;
    }

    private static string? TypeIntentName(AttributeData attribute) => IntentName(attribute);

    private static string Sha(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static HardwareBindingEntry ResolveRoot(CSharpHlsCompanionRootV1 root,
        CSharpCompilation compilation, PinnedRoslynCandidateInputs inputs, string repository, string commit)
    {
        if (!inputs.SourcePins().TryGetValue(root.SourcePath, out string? sourceSha) ||
            !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(sourceSha), Convert.FromHexString(root.SourceSha256)))
            throw new CSharpHlsRootResolutionException("CWHLS1103", "Companion source path, assembly or byte SHA does not match capture: " + root.RootId);
        HardwareBindingSource source = inputs.DescribeSource(compilation, root.AssemblyName, root.SourcePath,
            repository, commit, root.MetadataType, root.Member, root.ParameterTypes, root.ReturnType);
        if (source.Path != root.SourcePath || source.Assembly != root.AssemblyName)
            throw new CSharpHlsRootResolutionException("CWHLS1104", "Companion selector resolved to a different source symbol: " + root.RootId);
        IMethodSymbol[] matches = compilation.GetTypeByMetadataName(root.MetadataType)?
            .GetMembers(root.Member).OfType<IMethodSymbol>().Where(m =>
                m.Arity == root.GenericArity && m.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
                    .SequenceEqual(root.ParameterTypes, StringComparer.Ordinal) &&
                RoslynHardwareSymbolFingerprint.CanonicalType(m.ReturnType) == root.ReturnType &&
                m.DeclaringSyntaxReferences.Any(s => s.SyntaxTree.FilePath == root.SourcePath)).Take(2).ToArray() ?? [];
        if (matches.Length != 1)
            throw new CSharpHlsRootResolutionException("CWHLS1105", "Companion overload selector is missing or ambiguous: " + root.RootId);
        ValidateScalarIntentCompatibility(root, matches[0]);
        Microsoft.CodeAnalysis.Text.TextSpan declarationSpan = matches[0].DeclaringSyntaxReferences.Single().Span;
        if (declarationSpan.Start != root.DeclarationStart || declarationSpan.Length != root.DeclarationLength)
            throw new CSharpHlsRootResolutionException("CWHLS1106", "Companion declaration span differs from the resolved overload: " + root.RootId);
        return new HardwareBindingEntry
        {
            BindingId = root.RootId, Revision = 1, Source = source,
            Hardware = new HardwareBindingHardware
            {
                ModuleName = root.ModuleName, SemanticId = root.SemanticId, Kind = "combinational",
                ResultWidth = root.ResultWidth, Signedness = root.Signedness, Overflow = root.Overflow,
                LatencyCycles = root.LatencyCycles, InitiationInterval = root.InitiationInterval
            },
            Implementation = new HardwareBindingImplementation { Kind = "source" },
            Policy = new HardwareBindingPolicy { LanguageProfile = CSharpHlsCompanionSchemas.ScalarProfileV1 }
        };
    }

    private static void ValidateScalarIntentCompatibility(CSharpHlsCompanionRootV1 root, IMethodSymbol method)
    {
        foreach (AttributeData attribute in method.GetAttributes()
                     .Concat(method.Parameters.SelectMany(parameter => parameter.GetAttributes()))
                     .Concat(method.GetReturnTypeAttributes())
                     .Concat(method.ContainingType.GetAttributes()))
        {
            string? name = attribute.AttributeClass?.ToDisplayString();
            object? value = attribute.ConstructorArguments.FirstOrDefault().Value;
            bool conflict = name switch
            {
                "CircuitWeave.Contracts.HwClockedAttribute" or "CircuitWeave.Contracts.HwIgnoreAttribute" or
                    "CircuitWeave.Contracts.HwUseIpAttribute" => true,
                "CircuitWeave.Contracts.HwModuleAttribute" => value as string != root.ModuleName,
                "CircuitWeave.Contracts.HwLatencyAttribute" => value is not int latency || latency != root.LatencyCycles,
                "CircuitWeave.Contracts.HwPipelineAttribute" => value is not int ii || ii != root.InitiationInterval,
                "CircuitWeave.Contracts.HwCombinationalAttribute" => false,
                _ => IntentName(attribute) is not null
            };
            if (conflict)
                throw new CSharpHlsRootResolutionException("CWHLS1202",
                    "Source hardware intent conflicts with the hwp-scalar-v1 companion contract: " + name + ".",
                    attribute.ApplicationSyntaxReference?.SyntaxTree.FilePath.Replace('\\', '/'),
                    attribute.ApplicationSyntaxReference?.Span.Start, attribute.ApplicationSyntaxReference?.Span.Length);
        }
    }

    private sealed class CSharpHlsRootResolutionException(string code, string message,
        string? sourcePath = null, int? start = null, int? length = null) : Exception(message)
    {
        public string Code { get; } = code;
        public string? SourcePath { get; } = sourcePath;
        public int? Start { get; } = start;
        public int? Length { get; } = length;
    }
}
