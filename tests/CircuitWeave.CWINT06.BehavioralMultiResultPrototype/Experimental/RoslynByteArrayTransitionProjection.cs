using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

/// <summary>Exact fixture-bound Roslyn observation; diagnostic only, never production memory admission.</summary>
internal sealed record RoslynByteArrayTransitionProjectionResult(string ExactSymbol, string SemanticSha256,
    string ArrayParameter, string ReadIndexParameter, string WriteIndexParameter, string ValueParameter,
    IReadOnlyList<string> OrderedEffects, string? Refusal)
{
    public bool Accepted => Refusal is null;
}

internal static class RoslynByteArrayTransitionProjection
{
    public static RoslynByteArrayTransitionProjectionResult TryBuild(Compilation compilation, IMethodSymbol method)
    {
        RoslynByteArrayTransitionProjectionResult Refuse(string why) => new("", "", "", "", "", "", [], why);
        if (method.IsStatic is false || method.IsGenericMethod || method.Parameters.Length != 4 ||
            method.ReturnType.SpecialType != SpecialType.System_Byte || method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Only the exact four-parameter static byte transition is supported.");
        IParameterSymbol[] p = method.Parameters.ToArray();
        if (p[0].Type is not IArrayTypeSymbol array || array.Rank != 1 ||
            array.ElementType.SpecialType != SpecialType.System_Byte ||
            p[1].Type.SpecialType != SpecialType.System_Int32 || p[2].Type.SpecialType != SpecialType.System_Int32 ||
            p[3].Type.SpecialType != SpecialType.System_Byte || p.Any(x => x.RefKind != RefKind.None))
            return Refuse("Array/index/value parameter types are outside the pinned byte[] fixture.");
        SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax();
        if (declaration is not MethodDeclarationSyntax syntax || syntax.Body is null ||
            !SymbolEqualityComparer.Default.Equals(compilation.GetSemanticModel(syntax.SyntaxTree).GetDeclaredSymbol(syntax), method))
            return Refuse("Declaration does not bind to the exact supplied method symbol.");
        SemanticModel semantic = compilation.GetSemanticModel(syntax.SyntaxTree);
        if (semantic.GetOperation(syntax, default) is not IMethodBodyOperation body)
            return Refuse("Roslyn did not provide a method-body operation.");
        if (
            body.BlockBody?.Operations.Length != 3 || body.BlockBody.Operations[0] is not IVariableDeclarationGroupOperation group ||
            group.Declarations.Length != 1 || group.Declarations[0].Declarators.Length != 1 ||
            Strip(group.Declarations[0].Declarators[0].Initializer?.Value) is not IArrayElementReferenceOperation firstRead ||
            body.BlockBody.Operations[1] is not IExpressionStatementOperation expression ||
            Strip(expression.Operation) is not ISimpleAssignmentOperation write ||
            write.Target is not IArrayElementReferenceOperation writeTarget ||
            body.BlockBody.Operations[2] is not IReturnOperation ret ||
            Strip(ret.ReturnedValue) is not IArrayElementReferenceOperation lastRead)
            return Refuse("Body must contain exactly read, array write, return-read in that order; operations=" +
                (body.BlockBody is null ? "null" : string.Join(",", body.BlockBody.Operations.Select(operation => operation.Kind))));
        if (!IsAccess(firstRead, p[0], p[1]) || !IsAccess(writeTarget, p[0], p[2]) ||
            !SymbolEqualityComparer.Default.Equals(write.Value.Type, p[3].Type) ||
            write.Value is not IParameterReferenceOperation valueRef ||
            !SymbolEqualityComparer.Default.Equals(valueRef.Parameter, p[3]) ||
            !IsAccess(lastRead, p[0], p[1]) ||
            !SymbolEqualityComparer.Default.Equals(group.Declarations[0].Declarators[0].Symbol.Type,
                ((IArrayTypeSymbol)p[0].Type).ElementType))
            return Refuse("Array receiver, index, assigned value, or result binding differs from the formal symbols.");
        string semanticText = syntax.Body.NormalizeWhitespace().ToFullString();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(semanticText))).ToLowerInvariant();
        return new(method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), hash,
            p[0].Name, p[1].Name, p[2].Name, p[3].Name,
            ["ReadMemory@v0", "WriteMemory@v0->v1", "ReadMemory@v1"], null);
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
