using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>The documentation ID distinguishes a by-reference overload from a by-value overload.</summary>
public sealed record PackedStateSelectionV1(string AssemblyName, string SourcePath, string SourceSha256,
    string MethodDocumentationId, int StateOrdinal, RefKind StateRefKind, int PackedWidth,
    IReadOnlyList<PackedStateSliceV1> Fields);
public sealed record PackedStateSliceV1(string FieldName, int LeastSignificantBit, int Width);

public sealed partial class BoundedRoslynHardwareFrontend
{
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
            selection.StateRefKind is not (RefKind.Ref or RefKind.In or RefKind.RefReadOnlyParameter) ||
            string.IsNullOrWhiteSpace(selection.SourcePath) ||
            !inputs.SourcePins().TryGetValue(selection.SourcePath, out var sourceHash) ||
            !string.Equals(sourceHash, selection.SourceSha256, StringComparison.OrdinalIgnoreCase))
            return Reject("Missing pinned source, explicit field layout or exact by-reference method selector.");
        try
        {
            var owner = inputs.CompileSourceNodes(cancellationToken).SingleOrDefault(n =>
                n.Compilation.AssemblyName == selection.AssemblyName && n.PinnedTrees.ContainsKey(selection.SourcePath));
            if (owner is null || owner.Compilation.GetDiagnostics(cancellationToken).Any(d =>
                d.Severity == DiagnosticSeverity.Error)) return Reject("A single compilable source owner is required.");
            var matches = DocumentationCommentId.GetSymbolsForDeclarationId(selection.MethodDocumentationId,
                owner.Compilation).OfType<IMethodSymbol>().Where(m =>
                    SymbolEqualityComparer.Default.Equals(m.ContainingAssembly, owner.Compilation.Assembly) &&
                    m.GetDocumentationCommentId() == selection.MethodDocumentationId &&
                    m.DeclaringSyntaxReferences is [var reference] &&
                    reference.SyntaxTree.FilePath.Replace('\\', '/') == selection.SourcePath).Take(2).ToArray();
            if (matches is not [var method] || !method.IsStatic || method.MethodKind != MethodKind.Ordinary ||
                method.ContainingType.IsGenericType || method.IsVararg || method.IsExtern ||
                method.PartialDefinitionPart is not null || method.PartialImplementationPart is not null ||
                (uint)selection.StateOrdinal >= (uint)method.Parameters.Length ||
                method.Parameters[selection.StateOrdinal] is not { Type: INamedTypeSymbol type } state ||
                state.RefKind != selection.StateRefKind ||
                !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, owner.Compilation.Assembly) ||
                type.DeclaringSyntaxReferences.Length == 0 || type.IsGenericType ||
                method.Parameters.Any(p => p.Ordinal != state.Ordinal && (p.RefKind != RefKind.None ||
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null)))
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
            var fields = new List<PackedStateFieldBindingV1>();
            foreach (var slice in selection.Fields.ToArray())
            {
                if (slice is null || string.IsNullOrWhiteSpace(slice.FieldName) ||
                    type.GetMembers(slice.FieldName).OfType<IFieldSymbol>().ToArray() is not [var field] ||
                    field.IsImplicitlyDeclared || field.RefKind != RefKind.None || field.IsVolatile || Ignored(field))
                    return Reject("Each slice must name a direct non-volatile field with a unique source declaration.");
                fields.Add(new(field, slice.LeastSignificantBit, slice.Width));
            }
            if (method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) is not MethodDeclarationSyntax syntax ||
                owner.Compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax, cancellationToken)
                    is not IMethodBodyOperation body)
                return Reject("The selected source method has no owned Roslyn body.");
            return RoslynPackedStateProjection.Analyze(owner.Compilation, method, body,
                new(type, state, selection.PackedWidth, fields.AsReadOnly()),
                tree => owner.PinnedTrees.ContainsKey(tree.FilePath.Replace('\\', '/')), cancellationToken);
        }
        catch (Exception ex) when (ex is BoundedRoslynCandidateException or ArgumentException or
            InvalidOperationException or BadImageFormatException or FormatException or OverflowException)
        {
            return Reject(ex.Message);
        }
    }
}
