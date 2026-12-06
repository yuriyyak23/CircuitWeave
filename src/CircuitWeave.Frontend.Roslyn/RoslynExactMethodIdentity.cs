using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Typed fail-closed refusal from the *exact method selector* stage.</summary>
public sealed class RoslynHardwareResolutionException(string code, string message)
    : Exception($"{code}: {message}")
{
    public string Code { get; } = code;
}

/// <summary>
/// Fingerprints a Roslyn source tree and its exact method signature. The tree hash
/// covers decoded UTF-8 source text, not Git blob bytes, PE or dependency closure.
/// </summary>
public static class RoslynHardwareSymbolFingerprint
{
    public static string ComputeSourceDigest(SyntaxTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return Sha256(Encoding.UTF8.GetBytes(tree.GetText().ToString()));
    }

    public static string ComputeSymbolDigest(IMethodSymbol method, HardwareBindingSource source,
        string sourceDigest)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(source);
        if (!IsSha256(sourceDigest))
            throw new RoslynHardwareResolutionException(HardwareBindingDiagnosticCodes.StaleSource,
                "Source digest must be a lowercase 64-character SHA-256.");

        string fullType = method.ContainingType.ToDisplayString(
            SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "", StringComparison.Ordinal);
        var signature = new
        {
            source.Repository,
            source.Commit,
            source.Path,
            Assembly = method.ContainingAssembly.Name,
            Type = fullType,
            Member = method.Name,
            MemberKind = "method",
            ParameterTypes = method.Parameters.Select(p =>
                CanonicalType(p.Type)).ToArray(),
            ReturnType = CanonicalType(method.ReturnType),
            GenericArity = method.Arity,
            SourceDigest = sourceDigest
        };
        return Sha256(Encoding.UTF8.GetBytes("CircuitWeave/roslyn-exact-symbol/v1\n" +
            JsonSerializer.Serialize(signature)));
    }

    /// <summary>Runtime metadata names for Roslyn predefined scalar types, not C# keyword aliases.</summary>
    public static string CanonicalType(ITypeSymbol type)
    {
        ArgumentNullException.ThrowIfNull(type);
        string name = type.SpecialType.ToString();
        if (name.StartsWith("System_", StringComparison.Ordinal))
            return "System." + name["System_".Length..];
        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            .Replace("global::", "", StringComparison.Ordinal);
    }

    internal static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha256(byte[] value) =>
        Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
}

/// <summary>
/// A checked selector result. No hardware admission or complete body closure
/// is implied; helpers, effects, compilation options and dependencies require
/// separate qualification before producing a hardware lock.
/// </summary>
public sealed record ExactRoslynMethodResolution(IMethodSymbol Method, string SourceDigest,
    string SymbolDigest, string SourcePath);

public sealed class RoslynHardwareSymbolResolver : IRoslynHardwareSymbolResolver
{
    public IMethodSymbol ResolveExactMethod(Compilation compilation,
        HardwareBindingSource source) => ResolveWithEvidence(compilation, source).Method;

    public ExactRoslynMethodResolution ResolveWithEvidence(Compilation compilation,
        HardwareBindingSource source)
        => ResolveWithEvidence(compilation, source, allowPrototypeGap: false);

    /// <summary>
    /// Resolves an exact body from immutable captured compiler bytes for a P candidate.
    /// The literal NotEstablished commit is an explicit provenance gap; this result must
    /// never be used to create or satisfy a strict binding lock.
    /// </summary>
    public ExactRoslynMethodResolution ResolvePrototypeCandidateWithEvidence(Compilation compilation,
        HardwareBindingSource source)
    {
        if (source.Commit != "NotEstablished")
            Refuse(HardwareBindingDiagnosticCodes.StaleSource,
                "Prototype candidate identity requires the explicit NotEstablished commit marker.");
        return ResolveWithEvidence(compilation, source, allowPrototypeGap: true);
    }

    private ExactRoslynMethodResolution ResolveWithEvidence(Compilation compilation,
        HardwareBindingSource source, bool allowPrototypeGap)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(source);

        if (string.IsNullOrWhiteSpace(source.Repository) ||
            !(IsCommit(source.Commit) || allowPrototypeGap && source.Commit == "NotEstablished") || !ValidPath(source.Path) ||
            string.IsNullOrWhiteSpace(source.Assembly) ||
            !RoslynHardwareSymbolFingerprint.IsSha256(source.SourceDigest) ||
            !RoslynHardwareSymbolFingerprint.IsSha256(source.SymbolDigest))
            Refuse(HardwareBindingDiagnosticCodes.StaleSource,
                "Repository/commit/path/assembly plus source/symbol SHA-256 pins are required.");

        if (source.MemberKind != "method" ||
            string.IsNullOrWhiteSpace(source.Type) ||
            string.IsNullOrWhiteSpace(source.Member) ||
            source.GenericArity != 0 ||
            source.ParameterTypes is null ||
            source.ParameterTypes.Any(string.IsNullOrWhiteSpace) ||
            string.IsNullOrWhiteSpace(source.ReturnType))
            Refuse(HardwareBindingDiagnosticCodes.SignatureMismatch,
                "Expected a non-generic method with an exact fully qualified signature.");

        // GetTypeByMetadataName can return imported metadata. Such symbols are not owned bodies.
        if (compilation.Assembly.Name != source.Assembly)
            Refuse(HardwareBindingDiagnosticCodes.BodyNotOwned,
                $"Compilation assembly '{compilation.Assembly.Name}' differs from '{source.Assembly}'.");

        INamedTypeSymbol? type = compilation.GetTypeByMetadataName(source.Type);
        if (type is null)
            Refuse(HardwareBindingDiagnosticCodes.SignatureMismatch, "Declaring type is not present.");
        if (!SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly))
            Refuse(HardwareBindingDiagnosticCodes.BodyNotOwned, "Declaring type is metadata-only.");
        if (type.IsGenericType)
            Refuse(HardwareBindingDiagnosticCodes.UnsupportedSemantics,
                "Open or constructed generic declaring types are not a supported method identity.");

        IMethodSymbol[] overloads = type.GetMembers(source.Member).OfType<IMethodSymbol>()
            .Where(m => m.MethodKind == MethodKind.Ordinary).ToArray();
        IMethodSymbol[] matches = overloads.Where(m =>
            m.Arity == source.GenericArity &&
            m.Parameters.Length == source.ParameterTypes.Count &&
            m.Parameters.All(p => p.RefKind == RefKind.None) &&
            m.Parameters.Select(p => CanonicalType(p.Type))
                .SequenceEqual(source.ParameterTypes, StringComparer.Ordinal) &&
            CanonicalType(m.ReturnType) == source.ReturnType).ToArray();

        if (matches.Length != 1)
            Refuse(matches.Length > 1 ? HardwareBindingDiagnosticCodes.AmbiguousSymbol :
                HardwareBindingDiagnosticCodes.SignatureMismatch,
                $"Expected one exact overload; found {matches.Length} matching candidates.");

        IMethodSymbol method = matches[0];
        if (method.IsGenericMethod)
            Refuse(HardwareBindingDiagnosticCodes.UnsupportedSemantics,
                "Generic method specialization is not represented in bindings/v0.2.");

        MethodDeclarationSyntax[] declarations = method.DeclaringSyntaxReferences
            .Select(s => s.GetSyntax())
            .OfType<MethodDeclarationSyntax>()
            .ToArray();
        MethodDeclarationSyntax[] bodies = declarations.Where(s => s.Body is not null || s.ExpressionBody is not null).ToArray();
        if (bodies.Length != 1 || declarations.Length != 1)
            Refuse(HardwareBindingDiagnosticCodes.BodyNotOwned,
                "Method requires exactly one owned syntax declaration containing a method body.");

        MethodDeclarationSyntax syntax = bodies[0];
        SyntaxTree tree = syntax.SyntaxTree;
        string actualPath = tree.FilePath.Replace('\\', '/');
        if (actualPath != source.Path &&
            !actualPath.EndsWith("/" + source.Path, StringComparison.Ordinal))
            Refuse(HardwareBindingDiagnosticCodes.BodyNotOwned,
                $"Source path does not match declared owned path '{source.Path}'.");

        string digest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(tree);
        if (digest != source.SourceDigest)
            Refuse(HardwareBindingDiagnosticCodes.StaleSource,
                "Owned source tree text digest changed.");

        string symbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(method, source, digest);
        if (symbolDigest != source.SymbolDigest)
            Refuse(HardwareBindingDiagnosticCodes.StaleSource,
                "Exact method identity digest changed.");

        return new ExactRoslynMethodResolution(method, digest, symbolDigest, actualPath);
    }

    private static string CanonicalType(ITypeSymbol type) =>
        RoslynHardwareSymbolFingerprint.CanonicalType(type);

    private static bool IsCommit(string? commit) =>
        commit is { Length: 40 } && commit.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool ValidPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        !path.StartsWith('/') && !path.Contains('\\') &&
        path.Split('/').All(segment => segment is not ("" or "." or ".."));

    private static void Refuse(string code, string reason) =>
        throw new RoslynHardwareResolutionException(code, reason);
}
