using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

/// <summary>Exact-shape observer that derives a bounded right window from a source guard.</summary>
internal sealed record RoslynByteArrayWindowProjectionResult(string ExactSymbol, string SemanticSha256,
    string BackingParameter, string ReadIndexParameter, string WriteAddressParameter, string ValueParameter,
    int RightWindowOffset, int RightWindowLength, IReadOnlyList<string> OrderedEffects, string? Refusal)
{
    public bool Accepted => Refusal is null;
}

internal static class RoslynByteArrayWindowProjection
{
    public static RoslynByteArrayWindowProjectionResult TryBuild(Compilation compilation, IMethodSymbol method,
        int fixtureBackingExtent)
    {
        RoslynByteArrayWindowProjectionResult Refuse(string why) => new("", "", "", "", "", "",
            -1, -1, [], why);
        if (fixtureBackingExtent is < 1 or > 16 || !method.IsStatic || method.IsGenericMethod ||
            method.Parameters.Length != 4 || method.ReturnType.SpecialType != SpecialType.System_Byte ||
            method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Only the exact four-parameter byte transition shape is supported.");
        IParameterSymbol[] parameters = method.Parameters.ToArray();
        if (parameters[0].Type is not IArrayTypeSymbol backing || backing.Rank != 1 ||
            backing.ElementType.SpecialType != SpecialType.System_Byte ||
            parameters[1].Type.SpecialType != SpecialType.System_Int32 ||
            parameters[2].Type.SpecialType != SpecialType.System_Int32 ||
            parameters[3].Type.SpecialType != SpecialType.System_Byte ||
            parameters.Any(parameter => parameter.RefKind != RefKind.None))
            return Refuse("Array/index/value parameter types are outside the exact byte window fixture.");
        SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax();
        if (declaration is not MethodDeclarationSyntax syntax || syntax.Body is null ||
            !SymbolEqualityComparer.Default.Equals(compilation.GetSemanticModel(syntax.SyntaxTree).GetDeclaredSymbol(syntax), method))
            return Refuse("Declaration does not bind to the exact supplied method symbol.");
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return Refuse("Containing compilation has errors.");
        SemanticModel semantic = compilation.GetSemanticModel(syntax.SyntaxTree);
        if (semantic.GetOperation(syntax, default) is not IMethodBodyOperation body ||
            body.BlockBody?.Operations.Length != 4 || syntax.Body.Statements.Count != 4)
            return Refuse("Expected an exact four-operation body with one guard.");
        if (body.BlockBody.Operations[0] is not IVariableDeclarationGroupOperation local ||
            local.Declarations.Length != 1 || local.Declarations[0].Declarators.Length != 1 ||
            Strip(local.Declarations[0].Declarators[0].Initializer?.Value) is not IArrayElementReferenceOperation firstRead ||
            !IsAccess(firstRead, parameters[0], parameters[1]))
            return Refuse("First effect must read the left view by readIndex.");
        if (syntax.Body.Statements[1] is not IfStatementSyntax guardSyntax ||
            semantic.GetOperation(guardSyntax.Condition) is not { } guardCondition)
            return Refuse("Second statement must be a semantic if guard.");
        if (!TryReadRightWindowGuard(guardCondition, parameters[2], out int rightWindowOffset,
                out int upperInclusive) || rightWindowOffset < 0 || upperInclusive < rightWindowOffset ||
            upperInclusive >= fixtureBackingExtent || upperInclusive >= 16)
            return Refuse("Guard must derive a non-negative, ordered interval inside the explicit backing extent and 16-byte cap.");
        int rightWindowLength = checked(upperInclusive - rightWindowOffset + 1);
        if (guardSyntax.Else is not null || guardSyntax.Statement is not ThrowStatementSyntax throwSyntax ||
            throwSyntax.Expression is not ObjectCreationExpressionSyntax exceptionCreation ||
            exceptionCreation.ArgumentList?.Arguments.Count != 0 ||
            semantic.GetTypeInfo(exceptionCreation).Type?.ToDisplayString() != "System.IndexOutOfRangeException" ||
            semantic.GetSymbolInfo(exceptionCreation).Symbol is not IMethodSymbol constructor ||
            constructor.MethodKind != MethodKind.Constructor || constructor.Parameters.Length != 0)
            return Refuse("Guard body must throw IndexOutOfRangeException.");
        if (body.BlockBody.Operations[2] is not IExpressionStatementOperation expression ||
            Strip(expression.Operation) is not ISimpleAssignmentOperation write ||
            Strip(write.Target) is not IArrayElementReferenceOperation writeTarget ||
            !IsAccess(writeTarget, parameters[0], parameters[2]) ||
            Strip(write.Value) is not IParameterReferenceOperation storedValue ||
            !SymbolEqualityComparer.Default.Equals(storedValue.Parameter, parameters[3]))
            return Refuse("Third effect must write value to backing[writeAddress].");
        if (body.BlockBody.Operations[3] is not IReturnOperation returned ||
            Strip(returned.ReturnedValue) is not IArrayElementReferenceOperation finalRead ||
            !IsAccess(finalRead, parameters[0], parameters[1]))
            return Refuse("Final effect must return backing[readIndex].");
        string normalizedBody = syntax.Body.NormalizeWhitespace().ToFullString();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedBody))).ToLowerInvariant();
        return new(method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), hash,
            parameters[0].Name, parameters[1].Name, parameters[2].Name, parameters[3].Name,
            rightWindowOffset, rightWindowLength,
            ["ReadMemory:left@v0", $"BoundsCheck:right[0,{rightWindowLength})",
                "WriteMemory:right@v0->v1", "ReadMemory:left@v1"], null);
    }

    private static bool TryReadRightWindowGuard(IOperation condition, IParameterSymbol address,
        out int lowerInclusive, out int upperInclusive)
    {
        lowerInclusive = upperInclusive = -1;
        IOperation normalized = Strip(condition)!;
        if (normalized is not IBinaryOperation disjunction ||
            disjunction.OperatorKind != BinaryOperatorKind.ConditionalOr ||
            !TryGetComparisonBound(disjunction.LeftOperand, BinaryOperatorKind.LessThan, address, out lowerInclusive) ||
            !TryGetComparisonBound(disjunction.RightOperand, BinaryOperatorKind.GreaterThan, address, out upperInclusive))
            return false;
        return true;
    }

    private static bool TryGetComparisonBound(IOperation operation, BinaryOperatorKind kind,
        IParameterSymbol parameter, out int constant)
    {
        constant = -1;
        if (Strip(operation) is not IBinaryOperation comparison || comparison.OperatorKind != kind ||
            Strip(comparison.LeftOperand) is not IParameterReferenceOperation reference ||
            !SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter))
            return false;
        IOperation right = Strip(comparison.RightOperand)!;
        if (!right.ConstantValue.HasValue || right.ConstantValue.Value is not int bound) return false;
        constant = bound;
        return true;
    }

    private static bool IsAccess(IArrayElementReferenceOperation access, IParameterSymbol backing, IParameterSymbol index) =>
        access.Indices.Length == 1 && access.ArrayReference is IParameterReferenceOperation arrayRef &&
        SymbolEqualityComparer.Default.Equals(arrayRef.Parameter, backing) &&
        Strip(access.Indices[0]) is IParameterReferenceOperation indexRef &&
        SymbolEqualityComparer.Default.Equals(indexRef.Parameter, index) &&
        access.Type?.SpecialType == SpecialType.System_Byte;

    private static IOperation? Strip(IOperation? operation)
    {
        while (operation is IConversionOperation conversion && conversion.IsImplicit)
            operation = conversion.Operand;
        return operation;
    }
}
