using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Checks that the selected ProcessOp body contains the pinned STA dispatch arm.</summary>
internal static class ProcessOpSourceBinding
{
    internal static IMethodSymbol Bind(Compilation compilation, IMethodSymbol method, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        token.ThrowIfCancellationRequested();

        if (method.GetDocumentationCommentId() != "M:emu8080.Core.Cpu.ProcessOp(emu8080.Core.Memory,System.UInt16)" ||
            method.DeclaredAccessibility != Accessibility.Private ||
            method.IsStatic || method.IsGenericMethod || method.IsExtern ||
            method.ReturnsByRef || method.ReturnsByRefReadonly ||
            method.ReturnType.SpecialType != SpecialType.System_Int32 ||
            !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly) ||
            method.Parameters is not [{ RefKind: RefKind.None } memory, { RefKind: RefKind.None } location] ||
            method.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax { ExpressionBody.Expression: var expression } ||
            compilation.GetSemanticModel(site.SyntaxTree).GetOperation(expression, token) is not ISwitchExpressionOperation
            {
                Value: IPropertyReferenceOperation
                {
                    Property: { IsIndexer: true, Type.SpecialType: SpecialType.System_Byte },
                    Instance: IParameterReferenceOperation receiver,
                    Arguments: [{ Value: IConversionOperation
                    {
                        Conversion.IsNumeric: true, IsImplicit: true, Type.SpecialType: SpecialType.System_Int32,
                        Operand: IParameterReferenceOperation address
                    } }]
                } fetch
            } selection ||
            !SymbolEqualityComparer.Default.Equals(fetch.Property.ContainingType, memory.Type) ||
            !SymbolEqualityComparer.Default.Equals(receiver.Parameter, memory) ||
            !SymbolEqualityComparer.Default.Equals(address.Parameter, location))
            throw new InvalidDataException("Expected the pinned Cpu.ProcessOp memory switch.");

        foreach (var arm in selection.Arms)
        {
            if (arm.Guard is not null || arm.Pattern is not IConstantPatternOperation pattern ||
                pattern.Value.ConstantValue is not { HasValue: true, Value: byte or int })
                break;
            if (pattern.Value.ConstantValue.Value is not (0x32 or (byte)0x32)) continue;

            if (arm.Value is IInvocationOperation
                {
                    Instance: null,
                    Arguments: [
                        { Parameter.Ordinal: 0, Value: IParameterReferenceOperation argument },
                        { Parameter.Ordinal: 1, Value: IInstanceReferenceOperation
                            { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } }
                    ]
                } call &&
                call.TargetMethod.GetDocumentationCommentId() == "M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)" &&
                SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingAssembly, compilation.Assembly) &&
                SymbolEqualityComparer.Default.Equals(argument.Parameter, memory))
                return call.TargetMethod;
            break;
        }

        throw new InvalidDataException("ProcessOp 0x32 must invoke the owned Ops.STA(memory, this).");
    }
}
