using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed record CmaSourceEvidence(BehavioralOrigin PcRead, BehavioralOrigin AccumulatorRead,
    BehavioralOrigin AccumulatorUpdate, BehavioralOrigin PcUpdate, BehavioralOrigin Return,
    BehavioralMemoryOrigin Fetch, string BackingRegionId);

internal static class CmaSourceBinding
{
    internal static CmaSourceEvidence Bind(Compilation compilation, IMethodSymbol step, IMethodSymbol process,
        IMethodSymbol cma, IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        InvalidDataException Refuse() => new("FG03-CMA-SOURCE: exact bounded CMA storage and effects are required.");
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(process);
        ArgumentNullException.ThrowIfNull(cma);
        ArgumentNullException.ThrowIfNull(pins);
        var same = SymbolEqualityComparer.Default;
        string Pin(SyntaxTree tree)
        {
            string path = tree.FilePath.Replace('\\', '/');
            if (!compilation.SyntaxTrees.Contains(tree) ||
                compilation.SyntaxTrees.Count(t => t.FilePath.Replace('\\', '/') == path) != 1 ||
                !pins.TryGetValue(path, out string? pin) || pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit))
                throw Refuse();
            return pin.ToLowerInvariant();
        }
        void PinSymbol(ISymbol symbol)
        {
            if (!same.Equals(symbol.ContainingAssembly, compilation.Assembly) ||
                symbol.DeclaringSyntaxReferences is not [var site]) throw Refuse();
            _ = Pin(site.SyntaxTree);
        }
        BehavioralOrigin Origin(IOperation op) => new(op.Syntax.SyntaxTree.FilePath.Replace('\\', '/'),
            op.Syntax.SpanStart, op.Syntax.Span.Length);
        token.ThrowIfCancellationRequested();
        StepSourceBinding.BindProcessEdge(compilation, step, process, out var stepPc, token);
        var call = ProcessOpSourceBinding.BindCmaCall(compilation, process, cma, pins, token);
        PinSymbol(step); PinSymbol(process); PinSymbol(cma); PinSymbol(stepPc.Field);
        if (stepPc.Instance is not IPropertyReferenceOperation registers ||
            registers.Property is not { IsVirtual: false, IsOverride: false, IsStatic: false, SetMethod: null,
                GetMethod: not null } property ||
            property.DeclaringSyntaxReferences is not [var regSite] ||
            regSite.GetSyntax(token) is not PropertyDeclarationSyntax { ExpressionBody: null,
                AccessorList.Accessors: [var getter] } ||
            !getter.IsKind(SyntaxKind.GetAccessorDeclaration) || getter.Body is not null ||
            getter.ExpressionBody is not null || !getter.SemicolonToken.IsKind(SyntaxKind.SemicolonToken) ||
            getter.SemicolonToken.IsMissing || PackedStateLocation.PropertyStorage(property) is not { IsReadOnly: true })
            throw Refuse();
        PinSymbol(property);
        if (cma.Parameters is not [{ RefKind: RefKind.None } memory, { RefKind: RefKind.None } cpu] ||
            !same.Equals(memory.Type, process.Parameters[0].Type) || !same.Equals(cpu.Type, step.ContainingType) ||
            cma.ReturnType.SpecialType != SpecialType.System_Int32 || cma.ReturnsByRef || cma.ReturnsByRefReadonly ||
            cma.IsAsync || cma.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax { Body.Statements: [var accStatement, var pcStatement, var ret] } ||
            compilation.GetSemanticModel(site.SyntaxTree) is not { } model ||
            model.GetOperation(accStatement, token) is not IExpressionStatementOperation
                { Operation: ISimpleAssignmentOperation { IsRef: false, Target: IFieldReferenceOperation acc,
                    Value: IConversionOperation { Type.SpecialType: SpecialType.System_Byte, IsChecked: false,
                        OperatorMethod: null, Operand: IUnaryOperation { OperatorKind: UnaryOperatorKind.BitwiseNegation,
                            OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32,
                            Operand: IConversionOperation { IsImplicit: true, OperatorMethod: null,
                                Type.SpecialType: SpecialType.System_Int32, Operand: IFieldReferenceOperation read } } } } } ||
            model.GetOperation(pcStatement, token) is not IExpressionStatementOperation
                { Operation: IIncrementOrDecrementOperation { Kind: OperationKind.Increment, IsChecked: false,
                    IsLifted: false, OperatorMethod: null, Target: IFieldReferenceOperation pc } } ||
            model.GetOperation(ret, token) is not IReturnOperation { ReturnedValue.ConstantValue: { HasValue: true, Value: 4 } })
            throw Refuse();
        bool Receiver(IOperation? instance) => instance is IPropertyReferenceOperation r &&
            same.Equals(r.Property, property) && r.Instance is IParameterReferenceOperation p && same.Equals(p.Parameter, cpu);
        if (acc.Field.Name != "A" || acc.Field.Type.SpecialType != SpecialType.System_Byte ||
            acc.Field.IsStatic || acc.Field.IsVolatile || acc.Field.IsReadOnly || acc.Field.RefKind != RefKind.None ||
            !same.Equals(acc.Field.ContainingType, property.Type) || !same.Equals(acc.Field, read.Field) ||
            !Receiver(acc.Instance) || !Receiver(read.Instance) ||
            !same.Equals(pc.Field, stepPc.Field) || !Receiver(pc.Instance) ||
            !same.Equals(pc.Field.ContainingType, property.Type) || pc.Field.IsReadOnly ||
            !same.Equals(call.TargetMethod, cma)) throw Refuse();
        PinSymbol(acc.Field);
        var dispatch = ProcessOpSourceBinding.RequireDispatch(compilation, process, token);
        var fetch = dispatch.Fetch;
        var indexer = fetch.Property;
        if (indexer.GetMethod is not { IsStatic: false, IsVirtual: false, IsOverride: false, IsAbstract: false } getterMethod ||
            getterMethod.DeclaringSyntaxReferences is not [var getterSite] ||
            !compilation.SyntaxTrees.Contains(getterSite.SyntaxTree) ||
            getterSite.GetSyntax(token) is not AccessorDeclarationSyntax { ExpressionBody.Expression: { } expr } ||
            !getterSite.GetSyntax(token).IsKind(SyntaxKind.GetAccessorDeclaration) ||
            compilation.GetSemanticModel(getterSite.SyntaxTree).GetOperation(expr, token) is not
                IArrayElementReferenceOperation { ArrayReference: IFieldReferenceOperation { Field: var backing } fieldRef,
                    Indices: [IParameterReferenceOperation index] } ||
            !backing.IsReadOnly || backing.IsStatic || backing.IsVolatile ||
            backing.Type is not IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte } ||
            !same.Equals(backing.ContainingType, indexer.ContainingType) ||
            fieldRef.Instance is not IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } ||
            indexer.Parameters is not [var indexParameter] || !same.Equals(index.Parameter, indexParameter) ||
            !same.Equals(indexer.ContainingType, memory.Type)) throw Refuse();
        PinSymbol(backing);
        string backingId = backing.GetDocumentationCommentId() ?? throw Refuse();
        var fetchOrigin = Origin(fetch);
        return new(Origin(pc), Origin(read), Origin(model.GetOperation(accStatement, token)!),
            Origin(model.GetOperation(pcStatement, token)!), Origin(model.GetOperation(ret, token)!),
            new(fetchOrigin.Path, fetchOrigin.Start, fetchOrigin.Length, Pin(fetch.Syntax.SyntaxTree)),
            "parameter:0:" + process.Parameters[0].Name + "/" + backingId);
    }
}
