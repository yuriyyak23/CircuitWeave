using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>The documentation ID distinguishes a by-reference overload from a by-value overload.</summary>
public sealed record PackedStateSelectionV1(string AssemblyName, string SourcePath, string SourceSha256,
    string MethodDocumentationId, int StateOrdinal, RefKind StateRefKind, int PackedWidth,
    IReadOnlyList<PackedStateSliceV1> Fields)
{
    public const string NonNullSelectedPaths = "NonNullSelectedPaths";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ReceiverDomain { get; init; }
}
public sealed record PackedStateSliceV1(string FieldName, int LeastSignificantBit, int Width)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string PhysicalName => FieldName.Replace(".", "__", StringComparison.Ordinal);
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    private static IEnumerable<IMethodSymbol> ResolvePackedMethods(Compilation compilation, PackedStateSelectionV1 selection) =>
        DocumentationCommentId.GetSymbolsForDeclarationId(selection.MethodDocumentationId, compilation)
            .OfType<IMethodSymbol>().Where(m =>
                SymbolEqualityComparer.Default.Equals(m.ContainingAssembly, compilation.Assembly) &&
                m.GetDocumentationCommentId() == selection.MethodDocumentationId &&
                m.DeclaringSyntaxReferences is [var reference] &&
                reference.SyntaxTree.FilePath.Replace('\\', '/') == selection.SourcePath);

    /// <summary>Infers and validates a deterministic packed layout for all scalar leaves of the selected state type.</summary>
    public PackedStateSelectionV1 InferPackedStateLayout(PackedStateSelectionV1 selector,
        CancellationToken cancellationToken = default) =>
        InferPackedStateLayout(selector, null, cancellationToken);

    /// <summary>Retain the complete SSA effect footprint plus explicitly requested observable locations.</summary>
    public PackedStateSelectionV1 InferPackedStateLayout(PackedStateSelectionV1 selector,
        IReadOnlySet<string>? observableFields, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        cancellationToken.ThrowIfCancellationRequested();
        if (selector.Fields is not { Count: 0 } || selector.PackedWidth != 0 ||
            selector.MethodDocumentationId is not { Length: > 2 and <= 2048 } ||
            !selector.MethodDocumentationId.StartsWith("M:", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(selector.SourcePath) || string.IsNullOrWhiteSpace(selector.AssemblyName) ||
            !inputs.SourcePins().TryGetValue(selector.SourcePath, out string? pin) ||
            !string.Equals(pin, selector.SourceSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Automatic layout requires empty fields, zero width, a pinned source and exact method identity.");
        try
        {
            IMethodSymbol[] matches = inputs.CompileSourceNodes(cancellationToken)
                .Where(node => node.Compilation.AssemblyName == selector.AssemblyName &&
                    node.PinnedTrees.ContainsKey(selector.SourcePath))
                .SelectMany(node => ResolvePackedMethods(node.Compilation, selector)).Take(2).ToArray();
            if (matches is not [var method] ||
                (uint)selector.StateOrdinal >= (uint)method.Parameters.Length ||
                method.Parameters[selector.StateOrdinal].Type is not INamedTypeSymbol stateType ||
                method.Parameters[selector.StateOrdinal].RefKind != selector.StateRefKind)
                throw new InvalidDataException("Automatic layout could not resolve one exact state parameter.");
            List<PackedStateSliceV1> slices = new List<PackedStateSliceV1>();
            int offset = 0, visitedMembers = 0;
            HashSet<INamedTypeSymbol> visited = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            if (!Visit(stateType, "", 0))
                throw new InvalidDataException("State contains unsupported, recursive, ambiguous or non-scalar storage.");
            if (slices.Count == 0)
                throw new InvalidDataException("State has no supported scalar storage.");
            PackedStateSelectionV1 expanded = selector with { PackedWidth = offset, Fields = slices.AsReadOnly() };
            PackedStateProjectionResultV1 result = AnalyzePackedState(expanded, cancellationToken);
            if (!result.Accepted)
                throw new InvalidDataException(result.Refusal ?? "Inferred state layout was rejected by the packed-state analyzer.");
            if (observableFields is null || result.StateSsa is not { } ssa) return expanded;
            HashSet<string> required = ssa.Effects.Select(effect => effect.Location.StorageName)
                .ToHashSet(StringComparer.Ordinal);
            required.UnionWith(observableFields);
            if (required.Count == 0) return expanded;
            List<PackedStateSliceV1> selected = new List<PackedStateSliceV1>();
            int width = 0;
            foreach (PackedStateSliceV1 slice in slices)
            {
                if (!required.Remove(slice.FieldName)) continue;
                selected.Add(slice with { LeastSignificantBit = width });
                width += slice.Width;
            }
            if (required.Count != 0)
                throw new InvalidDataException("A requested state location is missing from the inferred layout.");
            if (selected.Count == slices.Count) return expanded;
            PackedStateSelectionV1 compact = expanded with { Fields = selected.AsReadOnly(), PackedWidth = width };
            PackedStateProjectionResultV1 projected = AnalyzePackedState(compact, cancellationToken);
            if (!projected.Accepted || projected.StateSsa is not { } reduced ||
                !ssa.Effects.Select(Identity).SequenceEqual(reduced.Effects.Select(Identity)))
                throw new InvalidDataException(projected.Refusal ?? "State projection changed ordered storage effects.");
            return compact;

            static (int, int, string, PackedStateAccessKindV1) Identity(PackedStateEffectV1 effect) =>
                (effect.Block, effect.SpanStart, effect.Location.StorageName, effect.Kind);

            bool Visit(INamedTypeSymbol type, string prefix, int depth)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (depth > 8 || type.IsGenericType || type.DeclaringSyntaxReferences.Length == 0 ||
                    !visited.Add(type) || Ignored(type) ||
                    type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
                        "System.Runtime.InteropServices.StructLayoutAttribute" &&
                        (attribute.ConstructorArguments.FirstOrDefault().Value?.ToString() == "2" ||
                         attribute.NamedArguments.Any(pair => pair.Key == "Value" && pair.Value.Value?.ToString() == "2"))))
                    return false;
                // A computed accessor is behavior, not another register. Its body is
                // admitted separately when read or written by the selected method.
                ISymbol[] members = type.GetMembers().OfType<IFieldSymbol>()
                    .Where(field => !field.IsStatic && !Ignored(field))
                    .Select(field => field.AssociatedSymbol ?? field)
                    .Where(member => !Ignored(member))
                    .OrderBy(member => member.Name, StringComparer.Ordinal).ToArray();
                foreach (ISymbol? member in members)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (++visitedMembers > 4096)
                        return false;
                    if (PackedStateLocation.FindStorage(type, member.Name) is not
                            { IsStatic: false, IsVolatile: false, RefKind: RefKind.None } storage ||
                        HasFieldOffset(storage) || storage.IsReadOnly && !storage.Type.IsReferenceType)
                        continue;
                    ITypeSymbol memberType = storage.Type;
                    string path = prefix.Length == 0 ? member.Name : prefix + "." + member.Name;
                    if (memberType is INamedTypeSymbol { SpecialType: SpecialType.None, IsGenericType: false,
                            DeclaringSyntaxReferences.Length: > 0 } nested &&
                        nested.TypeKind is TypeKind.Class or TypeKind.Struct)
                    {
                        if (!SymbolEqualityComparer.Default.Equals(nested.ContainingAssembly, method.ContainingAssembly))
                            continue;
                        if (!Visit(nested, path, depth + 1)) { visited.Remove(type); return false; }
                        continue;
                    }
                    int width = Behavioral.RoslynBehavioralScalarBuilder.ScalarType(memberType)?.Width ?? 0;
                    // The subsequent body analysis rejects any access to storage omitted here.
                    if (width == 0) continue;
                    if (slices.Count >= 256 || offset > 4096 - width)
                    { visited.Remove(type); return false; }
                    slices.Add(new(path, offset, width));
                    offset += width;
                }
                visited.Remove(type);
                return true;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or
            BoundedRoslynCandidateException or RoslynHardwareResolutionException or
            BadImageFormatException or FormatException or OverflowException)
        {
            throw new InvalidDataException("Automatic packed-state layout inference failed closed: " + ex.Message, ex);
        }

        static bool Ignored(ISymbol symbol) => symbol.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute");

        static bool HasFieldOffset(IFieldSymbol field) => field.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "System.Runtime.InteropServices.FieldOffsetAttribute");

    }

    /// <summary>Analyze source state without relaxing scalar binding or admitting a ref parameter into HWIR.</summary>
    public PackedStateProjectionResultV1 AnalyzePackedState(PackedStateSelectionV1 selection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        cancellationToken.ThrowIfCancellationRequested();
        static PackedStateProjectionResultV1 Reject(string message) => PackedStateProjectionResultV1.Reject(message);
        if (selection.Fields is not { Count: >= 1 and <= 256 } ||
            selection.MethodDocumentationId is not { Length: > 2 and <= 2048 } ||
            !selection.MethodDocumentationId.StartsWith("M:", StringComparison.Ordinal) ||
            selection.StateRefKind is not (RefKind.None or RefKind.Ref or RefKind.In or RefKind.RefReadOnlyParameter) ||
            selection.ReceiverDomain is not (null or PackedStateSelectionV1.NonNullSelectedPaths) ||
            selection.StateRefKind == RefKind.None && selection.ReceiverDomain != PackedStateSelectionV1.NonNullSelectedPaths ||
            string.IsNullOrWhiteSpace(selection.SourcePath) ||
            !inputs.SourcePins().TryGetValue(selection.SourcePath, out string? sourceHash) ||
            !string.Equals(sourceHash, selection.SourceSha256, StringComparison.OrdinalIgnoreCase))
            return Reject("Missing pinned source, explicit field layout or exact by-reference method selector.");
        try
        {
            RoslynProjectCompilationNode? owner = inputs.CompileSourceNodes(cancellationToken).SingleOrDefault(n =>
                n.Compilation.AssemblyName == selection.AssemblyName && n.PinnedTrees.ContainsKey(selection.SourcePath));
            if (owner is null || owner.Compilation.GetDiagnostics(cancellationToken).Any(d =>
                d.Severity == DiagnosticSeverity.Error)) return Reject("A single compilable source owner is required.");
            IMethodSymbol[] matches = ResolvePackedMethods(owner.Compilation, selection).Take(2).ToArray();
            if (matches is not [var method] || !method.IsStatic || method.MethodKind != MethodKind.Ordinary ||
                method.ContainingType.IsGenericType || method.IsVararg || method.IsExtern ||
                method.PartialDefinitionPart is not null || method.PartialImplementationPart is not null ||
                (uint)selection.StateOrdinal >= (uint)method.Parameters.Length ||
                method.Parameters[selection.StateOrdinal] is not { Type: INamedTypeSymbol type } state ||
                state.RefKind != selection.StateRefKind ||
                !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, owner.Compilation.Assembly) ||
                type.DeclaringSyntaxReferences.Length == 0 || type.IsGenericType ||
                (state.RefKind == RefKind.None && type.TypeKind != TypeKind.Class) ||
                (state.RefKind != RefKind.None && type.TypeKind != TypeKind.Struct) ||
                method.Parameters.Any(p => p.Ordinal != state.Ordinal && (p.RefKind != RefKind.None ||
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null &&
                    (selection.ReceiverDomain != PackedStateSelectionV1.NonNullSelectedPaths ||
                     p.Type.TypeKind != TypeKind.Class))))
                return Reject("Expected one exact source-owned state parameter with ordinary scalar inputs.");
            // Explicit field offsets can alias even when the requested hardware slices do not.
            // Independent SSA versions are sound only for disjoint CLR storage.
            if (type.GetMembers().OfType<IFieldSymbol>().Any(f => !f.IsStatic && f.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == "System.Runtime.InteropServices.FieldOffsetAttribute")))
                return Reject("Explicit CLR field offsets require an alias-aware state contract.");
            static bool Ignored(ISymbol symbol) => symbol.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute");
            if (Ignored(method) || Ignored(method.ContainingType) || Ignored(type) || method.Parameters.Any(Ignored))
                return Reject("Hardware exclusion on the selected method, parameter or state type.");
            List<PackedStateFieldBindingV1> fields = new List<PackedStateFieldBindingV1>();
            foreach (PackedStateSliceV1? slice in selection.Fields.ToArray())
            {
                if (slice is null || string.IsNullOrWhiteSpace(slice.FieldName))
                    return Reject("Each slice must name a source field path.");
                List<IFieldSymbol> path = new List<IFieldSymbol>();
                INamedTypeSymbol receiver = type;
                string[] segments = slice.FieldName.Split('.');
                foreach (string segment in segments)
                {
                    IFieldSymbol? field = PackedStateLocation.FindStorage(receiver, segment);
                    if (segment.Length == 0 || receiver.TypeKind is not (TypeKind.Struct or TypeKind.Class) || receiver.IsGenericType ||
                        receiver.GetMembers().OfType<IFieldSymbol>().Any(f => !f.IsStatic && f.GetAttributes().Any(a =>
                            a.AttributeClass?.ToDisplayString() == "System.Runtime.InteropServices.FieldOffsetAttribute")) ||
                        field is null || field.IsStatic || field.RefKind != RefKind.None ||
                        field.IsVolatile || Ignored(field) || Ignored(receiver))
                        return Reject("Each path must select unique non-volatile source fields in non-overlapping structs.");
                    path.Add(field);
                    if (path.Count < segments.Length && (field.Type is not INamedTypeSymbol nested ||
                        nested.TypeKind is not (TypeKind.Struct or TypeKind.Class) ||
                        nested.DeclaringSyntaxReferences.Length == 0))
                        return Reject("Nested receivers require a source-owned struct or class.");
                    if (field.Type is INamedTypeSymbol next) receiver = next;
                }
                fields.Add(new(path[^1], slice.LeastSignificantBit, slice.Width) { Path = path.AsReadOnly() });
            }
            if (method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) is not MethodDeclarationSyntax syntax ||
                owner.Compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax, cancellationToken)
                    is not IMethodBodyOperation body)
                return Reject("The selected source method has no owned Roslyn body.");
            // Preserve source ordinals and reject any use, including a capture in a nested body.
            foreach (IParameterReferenceOperation reference in body.DescendantsAndSelf().OfType<IParameterReferenceOperation>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!SymbolEqualityComparer.Default.Equals(reference.Parameter, state) &&
                    reference.Parameter.Type.TypeKind == TypeKind.Class)
                    return Reject("An additional object input requires a proven unused formal.");
            }
            return RoslynPackedStateProjection.Analyze(owner.Compilation, method, body,
                new(type, state, selection.PackedWidth, fields.AsReadOnly())
                {
                    NonNullSelectedPaths = selection.ReceiverDomain == PackedStateSelectionV1.NonNullSelectedPaths
                },
                tree => owner.PinnedTrees.ContainsKey(tree.FilePath.Replace('\\', '/')), cancellationToken);
        }
        catch (Exception ex) when (ex is BoundedRoslynCandidateException or ArgumentException or
            InvalidOperationException or BadImageFormatException or FormatException or OverflowException)
        {
            return Reject(ex.Message);
        }
    }
}
