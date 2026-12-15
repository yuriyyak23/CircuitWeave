using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal enum BehavioralHelperFault { Unknown, TotalNonThrowing, MayThrow }

internal sealed record BehavioralHelperCall(int Order, string Symbol, string SemanticTextSha256,
    BehavioralHelperFault Fault, string ResultValueId, IReadOnlyList<string> OperandValueIds)
    : BehavioralEffectOperation(Order);

// A closed diagnostic refinement of one straight-line scalar BIR shape. No user-supplied
// purity flag, arbitrary delegate, or inference about the enclosing stateful method.
internal sealed class BehavioralHelperBinding
{
    private readonly bool faultOnZero;

    private BehavioralHelperBinding(string symbol, string hash, bool faultOnZero = false) =>
        (Symbol, SemanticTextSha256, this.faultOnZero) = (symbol, hash, faultOnZero);

    public string Symbol { get; }
    public string SemanticTextSha256 { get; }

    public static BehavioralHelperBinding? Bind(Compilation compilation, IMethodSymbol method)
    {
        if (compilation.Options.CheckOverflow || !method.IsStatic ||
            method.GetDocumentationCommentId() is not string symbol ||
            HasTypeInitializationEffects(method.ContainingType) ||
            compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            return null;

        var body = new RoslynBehavioralScalarBuilder().Build(compilation, method).Function;
        BehavioralScalarType word = new("ushort", 16, false, false);
        BehavioralScalarType integer = new("int", 32, true, false);
        if (body is null || body.Parameters is not [var parameter] || parameter != word ||
            body.ReturnType != word || body.Instructions is not
            [
                { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: 0 } arg,
                { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.ZeroExtend } wide,
                { Opcode: BehavioralOpcode.Constant } one,
                { Opcode: BehavioralOpcode.Add } add,
                { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.Truncate } narrow
            ] || arg.Type != word || wide.Type != integer || one.Type != integer ||
            one.ConstantBits != 1 || add.Type != integer || narrow.Type != word ||
            !wide.Operands.SequenceEqual([arg.Result]) ||
            !add.Operands.SequenceEqual([wide.Result, one.Result]) ||
            !narrow.Operands.SequenceEqual([add.Result]) || body.ReturnValue != narrow.Result)
            return null;

        // Zero-extended u16 + 1 fits i32 for every input. Only the final conversion wraps.
        return new(symbol, body.SemanticTextSha256);
    }

    /// <summary>
    /// Bind one closed diagnostic helper shape that throws InvalidOperationException for zero,
    /// then returns unchecked(value + 1). This is an exact helper contract, not general throw analysis.
    /// </summary>
    public static BehavioralHelperBinding? BindThrowOnZeroIncrement(Compilation compilation, IMethodSymbol method)
    {
        if (compilation.Options.CheckOverflow || !method.IsStatic || method.IsGenericMethod ||
            method.GetDocumentationCommentId() is not string symbol || method.Parameters.Length != 1 ||
            method.Parameters[0].RefKind != RefKind.None || method.Parameters[0].Type.SpecialType != SpecialType.System_UInt16 ||
            method.ReturnType.SpecialType != SpecialType.System_UInt16 || method.DeclaringSyntaxReferences.Length != 1 ||
            HasTypeInitializationEffects(method.ContainingType) ||
            compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return null;

        SyntaxNode syntax = method.DeclaringSyntaxReferences[0].GetSyntax();
        if (syntax is not MethodDeclarationSyntax
            {
                Body.Statements: [IfStatementSyntax { Else: null } fault, ReturnStatementSyntax { Expression: not null } result]
            })
            return null;
        SemanticModel semanticModel = compilation.GetSemanticModel(syntax.SyntaxTree);
        IParameterSymbol parameter = method.Parameters[0];
        if (fault.Statement is not ThrowStatementSyntax { Expression: ObjectCreationExpressionSyntax creationSyntax } ||
            creationSyntax.ArgumentList?.Arguments.Count != 0 ||
            semanticModel.GetOperation(creationSyntax) is not IObjectCreationOperation creation ||
            creation.Constructor?.ContainingType.ToDisplayString() != "System.InvalidOperationException" ||
            semanticModel.GetOperation(fault.Condition) is not IBinaryOperation condition ||
            condition.OperatorKind != BinaryOperatorKind.Equals ||
            !(IsParameter(condition.LeftOperand, parameter) && IsConstantZero(condition.RightOperand) ||
              IsParameter(condition.RightOperand, parameter) && IsConstantZero(condition.LeftOperand)) ||
            result.Expression is not CheckedExpressionSyntax checkedReturn ||
            !checkedReturn.IsKind(SyntaxKind.UncheckedExpression) ||
            semanticModel.GetOperation(checkedReturn.Expression) is not IConversionOperation narrowing ||
            narrowing.Type?.SpecialType != SpecialType.System_UInt16 || narrowing.IsImplicit ||
            narrowing.Operand is not IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, IsChecked: false } add ||
            !IsParameter(add.LeftOperand, parameter) ||
            add.RightOperand.ConstantValue is not { HasValue: true, Value: 1 })
            return null;

        string hash = Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(syntax.SyntaxTree.GetText().ToString())));
        return new(symbol, hash, faultOnZero: true);
    }

    public BehavioralEffectCompute? Resolve(BehavioralHelperCall call)
    {
        bool expectedFaultClass = faultOnZero
            ? call.Fault == BehavioralHelperFault.MayThrow
            : call.Fault == BehavioralHelperFault.TotalNonThrowing;
        if (call.Symbol != Symbol || call.SemanticTextSha256 != SemanticTextSha256 || !expectedFaultClass ||
            call.OperandValueIds.Count != 1)
            return null;
        return new(call.Order, faultOnZero ? BehavioralEffectComputeOpcode.IncrementU16FaultOnZero :
            BehavioralEffectComputeOpcode.IncrementU16Unchecked, call.ResultValueId, call.OperandValueIds);
    }

    private static bool IsParameter(IOperation operation, IParameterSymbol parameter) =>
        operation is IParameterReferenceOperation reference &&
        SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter) ||
        operation is IConversionOperation { IsImplicit: true } conversion && IsParameter(conversion.Operand, parameter);

    private static bool IsConstantZero(IOperation operation) =>
        operation.ConstantValue is { HasValue: true, Value: 0 };

    private static bool HasTypeInitializationEffects(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            if (current.GetMembers().Any(member => member is IFieldSymbol ||
                    member is IMethodSymbol { MethodKind: MethodKind.StaticConstructor }))
                return true;
        return false;
    }
}
