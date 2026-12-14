using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

/// <summary>Fixture-scoped source observer for two indexed byte[] parameters; alias is supplied separately.</summary>
internal sealed record RoslynByteArrayAliasProjectionResult(string ExactSymbol, string SemanticSha256,
    string LeftParameter, string RightParameter, string ReadIndexParameter, string WriteIndexParameter,
    string ValueParameter, IReadOnlyList<string> OrderedEffects, string? Refusal)
{
    public bool Accepted => Refusal is null;
}

internal static class RoslynByteArrayAliasProjection
{
    public static RoslynByteArrayAliasProjectionResult TryBuild(Compilation compilation, IMethodSymbol method)
    {
        RoslynByteArrayAliasProjectionResult Refuse(string why) => new("", "", "", "", "", "", "", [], why);
        if (!method.IsStatic || method.IsGenericMethod || method.Parameters.Length != 5 ||
            method.ReturnType.SpecialType != SpecialType.System_Byte || method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Only the pinned two-array byte transition signature is supported.");
        IParameterSymbol[] p = method.Parameters.ToArray();
        if (p[0].Type is not IArrayTypeSymbol leftArray || p[1].Type is not IArrayTypeSymbol rightArray ||
            leftArray.Rank != 1 || rightArray.Rank != 1 ||
            leftArray.ElementType.SpecialType != SpecialType.System_Byte ||
            rightArray.ElementType.SpecialType != SpecialType.System_Byte ||
            p[2].Type.SpecialType != SpecialType.System_Int32 || p[3].Type.SpecialType != SpecialType.System_Int32 ||
            p[4].Type.SpecialType != SpecialType.System_Byte || p.Any(parameter => parameter.RefKind != RefKind.None))
            return Refuse("Array/index/value parameter types are outside the bounded byte[] profile.");
        if (SymbolEqualityComparer.Default.Equals(p[0], p[1]))
            return Refuse("Left and right array operands must be distinct formal symbols; runtime alias remains fixture supplied.");
        SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax();
        if (declaration is not MethodDeclarationSyntax syntax || syntax.Body is null ||
            !SymbolEqualityComparer.Default.Equals(compilation.GetSemanticModel(syntax.SyntaxTree).GetDeclaredSymbol(syntax), method))
            return Refuse("Declaration does not bind to the exact supplied method symbol.");
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return Refuse("Containing compilation has errors.");
        SemanticModel semantic = compilation.GetSemanticModel(syntax.SyntaxTree);
        if (semantic.GetOperation(syntax, default) is not IMethodBodyOperation body ||
            body.BlockBody?.Operations.Length != 3 ||
            body.BlockBody.Operations[0] is not IVariableDeclarationGroupOperation group ||
            group.Declarations.Length != 1 || group.Declarations[0].Declarators.Length != 1 ||
            Strip(group.Declarations[0].Declarators[0].Initializer?.Value) is not IArrayElementReferenceOperation beforeRead ||
            body.BlockBody.Operations[1] is not IExpressionStatementOperation expression ||
            Strip(expression.Operation) is not ISimpleAssignmentOperation write ||
            Strip(write.Target) is not IArrayElementReferenceOperation writeTarget ||
            Strip(write.Value) is not IParameterReferenceOperation storedValue ||
            body.BlockBody.Operations[2] is not IReturnOperation returned ||
            Strip(returned.ReturnedValue) is not IArrayElementReferenceOperation afterRead)
            return Refuse("Body must be exactly local-read, indexed-write, return-read.");
        if (!IsAccess(beforeRead, p[0], p[2]) || !IsAccess(writeTarget, p[1], p[3]) ||
            !SymbolEqualityComparer.Default.Equals(storedValue.Parameter, p[4]) ||
            !IsAccess(afterRead, p[0], p[2]) ||
            group.Declarations[0].Declarators[0].Symbol.Type.SpecialType != SpecialType.System_Byte)
            return Refuse("Array receiver, index, stored value, or read result differs from the exact formal symbols.");
        string bodyText = syntax.Body.NormalizeWhitespace().ToFullString();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(bodyText))).ToLowerInvariant();
        return new(method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), hash,
            p[0].Name, p[1].Name, p[2].Name, p[3].Name, p[4].Name,
            ["ReadMemory:left@v0", "WriteMemory:right@v0->v1", "ReadMemory:left@v1-or-fixture-bound"], null);
    }

    private static bool IsAccess(IArrayElementReferenceOperation access, IParameterSymbol array, IParameterSymbol index) =>
        access.Indices.Length == 1 && access.ArrayReference is IParameterReferenceOperation arrayRef &&
        SymbolEqualityComparer.Default.Equals(arrayRef.Parameter, array) &&
        access.Indices[0] is IParameterReferenceOperation indexRef &&
        SymbolEqualityComparer.Default.Equals(indexRef.Parameter, index) &&
        access.Type?.SpecialType == SpecialType.System_Byte;

    private static IOperation? Strip(IOperation? operation)
    {
        while (operation is IConversionOperation conversion && conversion.IsImplicit)
            operation = conversion.Operand;
        return operation;
    }
}
