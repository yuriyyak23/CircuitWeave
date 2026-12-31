using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Prove a single wrapping update to the storage already bound by RequireStepEdge.</summary>
internal static class NopSourceBinding
{
    internal static bool ProvesIncrement(Compilation compilation, IMethodSymbol nop, IFieldReferenceOperation stepPc,
        IReadOnlyDictionary<string, string> trees, CancellationToken token)
    {
        if (nop.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax { Body: { } body } ||
            body.Statements.Count is < 2 or > 5 || nop.ReturnType.SpecialType != SpecialType.System_Int32 ||
            nop.ReturnsByRef || nop.ReturnsByRefReadonly || nop.IsAsync ||
            stepPc.Instance is not IPropertyReferenceOperation registers ||
            stepPc.Field.IsVolatile || stepPc.Field.Type.SpecialType != SpecialType.System_UInt16 ||
            !SymbolEqualityComparer.Default.Equals(stepPc.Field.ContainingAssembly, compilation.Assembly) ||
            stepPc.Field.DeclaringSyntaxReferences is not [var fieldSite] ||
            !trees.ContainsKey(fieldSite.SyntaxTree.FilePath.Replace('\\', '/')))
            return false;

        var model = compilation.GetSemanticModel(body.SyntaxTree);
        var same = SymbolEqualityComparer.Default;
        ILocalSymbol? cpuAlias = null, registersAlias = null, savedPc = null;
        static bool Local(IOperation? value, ILocalSymbol symbol) =>
            value is ILocalReferenceOperation reference && SymbolEqualityComparer.Default.Equals(reference.Local, symbol);
        bool Cpu(IOperation? value) => cpuAlias is not null ? Local(value, cpuAlias) :
            value is IParameterReferenceOperation parameter && same.Equals(parameter.Parameter, nop.Parameters[1]);
        bool Registers(IOperation? value) => registersAlias is not null ? Local(value, registersAlias) :
            value is IPropertyReferenceOperation property && same.Equals(property.Property, registers.Property) &&
            Cpu(property.Instance);
        bool Pc(IOperation? value) => value is IFieldReferenceOperation field &&
            same.Equals(field.Field, stepPc.Field) && Registers(field.Instance);

        // Only identity-preserving local declarations, in dependency order. A copied
        // PC is a value, never a writable alias. No intervening effect is allowed.
        for (int i = 0; i < body.Statements.Count - 2; i++)
        {
            if (body.Statements[i] is not LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 } declaration ||
                model.GetOperation(declaration, token) is not IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None } local, Initializer.Value: { } value }] }] } ||
                !same.Equals(local.Type, value.Type) || savedPc is not null)
                return false;
            if (cpuAlias is null && registersAlias is null && Cpu(value)) cpuAlias = local;
            else if (registersAlias is null && Registers(value)) registersAlias = local;
            else if (Pc(value)) savedPc = local;
            else return false;
        }

        if (model.GetOperation(body.Statements[^1], token) is not IReturnOperation
                { ReturnedValue.ConstantValue: { HasValue: true, Value: 4 } } ||
            model.GetOperation(body.Statements[^2], token) is not IExpressionStatementOperation statement)
            return false;
        return statement.Operation switch
        {
            IIncrementOrDecrementOperation { Kind: OperationKind.Increment, IsChecked: false, IsLifted: false,
                OperatorMethod: null } inc => savedPc is null && Pc(inc.Target),
            ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add, IsChecked: false, IsLifted: false,
                OperatorMethod: null, InConversion.IsUserDefined: false, OutConversion.IsUserDefined: false,
                Value: { Type.SpecialType: SpecialType.System_Int32, ConstantValue: { HasValue: true, Value: 1 } } } add
                => savedPc is null && Pc(add.Target),
            ISimpleAssignmentOperation { IsRef: false, Value: IConversionOperation
                { Type.SpecialType: SpecialType.System_UInt16, IsChecked: false, OperatorMethod: null,
                  Operand: IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, IsLifted: false, OperatorMethod: null,
                    Type.SpecialType: SpecialType.System_Int32,
                    LeftOperand: IConversionOperation { IsImplicit: true, OperatorMethod: null,
                        Operand.Type.SpecialType: SpecialType.System_UInt16 } widened,
                    RightOperand.ConstantValue: { HasValue: true, Value: 1 } } } } assign
                => Pc(assign.Target) && (savedPc is null ? Pc(widened.Operand) : Local(widened.Operand, savedPc)),
            _ => false
        };
    }
}
