using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Source-ordered logical accesses for one explicitly bounded byte-array parameter.</summary>
public sealed record SourceMemoryAccessReportV1(string? SymbolDigest,
    IReadOnlyList<HwMemoryAccessV1> Accesses, HwMemoryRegionAnalysisV1 Analysis);

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>
    /// Extract straight-line constant-index byte accesses from pinned source for memory preflight.
    /// No memory port, clock, initial content or hardware admission is inferred.
    /// </summary>
    public SourceMemoryAccessReportV1 AnalyzeMemoryAccesses(HardwareBindingSource source,
        int parameterOrdinal, HwMemoryRegionV1 region, HwMemoryViewV1 view,
        CancellationToken cancellationToken = default)
    {
        static SourceMemoryAccessReportV1 Refuse(string message) =>
            new(null, [], new([], [new("HWMEM0002", HwDiagnosticSeverity.Error, message)]));

        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(view);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var owner = inputs.CompileSourceNodes(cancellationToken).SingleOrDefault(node =>
                node.Compilation.AssemblyName == source.Assembly && node.PinnedTrees.ContainsKey(source.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(cancellationToken)
                .Any(d => d.Severity == DiagnosticSeverity.Error))
                return Refuse("Memory analysis requires one compilable pinned owner.");
            var exact = new RoslynHardwareSymbolResolver().ResolveWithEvidence(owner.Compilation, source);
            var method = exact.Method;
            if (!method.IsStatic || method.IsAsync || method.IsExtern || method.ReturnsByRef || method.ReturnsByRefReadonly ||
                parameterOrdinal < 0 || parameterOrdinal >= method.Parameters.Length ||
                method.Parameters[parameterOrdinal].Type is not IArrayTypeSymbol
                    { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte } ||
                method.Parameters.Any(p => p.Ordinal != parameterOrdinal &&
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                !method.ReturnsVoid && Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null)
                return Refuse("Expected one explicit byte-array parameter and ordinary scalar data.");
            var memory = method.Parameters[parameterOrdinal];
            var declaration = method.DeclaringSyntaxReferences.Single().GetSyntax(cancellationToken);
            if (owner.Compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration, cancellationToken)
                is not IMethodBodyOperation body || (body.BlockBody ?? body.ExpressionBody) is not { } block)
                return Refuse("Memory access body is unavailable.");

            var accesses = new List<HwMemoryAccessV1>();
            int budget = 2048;
            bool Access(IArrayElementReferenceOperation element, HwMemoryAccessKind kind)
            {
                if (element.ArrayReference is not IParameterReferenceOperation reference ||
                    !SymbolEqualityComparer.Default.Equals(reference.Parameter, memory) ||
                    element.Indices is not [{ ConstantValue: { HasValue: true, Value: int index } }] ||
                    index < 0 || accesses.Count >= 512) return false;
                string id = exact.SymbolDigest + "/" + element.Syntax.SpanStart.ToString(System.Globalization.CultureInfo.InvariantCulture);
                accesses.Add(new(id, view.Id, (ulong)index, 1, accesses.Count, kind));
                return true;
            }

            // Evaluate a store's RHS before creating its new version. The receiver and
            // constant index carry no effects. Refuse all conditional evaluation here.
            bool Visit(IOperation op, int depth)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (--budget < 0 || depth > 64) return false;
                switch (op)
                {
                    case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation target } write:
                        return Visit(write.Value, depth + 1) && Access(target, HwMemoryAccessKind.Write);
                    case IArrayElementReferenceOperation read:
                        return Access(read, HwMemoryAccessKind.Read);
                    case IParameterReferenceOperation p:
                        return !SymbolEqualityComparer.Default.Equals(p.Parameter, memory);
                    case IVariableDeclaratorOperation local when local.Symbol.RefKind == RefKind.None &&
                        Behavioral.RoslynBehavioralScalarBuilder.ScalarType(local.Symbol.Type) is not null:
                    case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation }:
                    case ILocalReferenceOperation { Local.RefKind: RefKind.None }:
                    case IVariableDeclarationGroupOperation or IVariableDeclarationOperation or IVariableInitializerOperation:
                    case IExpressionStatementOperation or IReturnOperation or IParenthesizedOperation or ILiteralOperation:
                    case IConversionOperation { OperatorMethod: null, IsChecked: false } conversion
                        when conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric:
                    case IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false } binary
                        when Behavioral.BehavioralScalarOperationRules.TryGetBinaryOpcode(binary.OperatorKind, out _):
                    case IUnaryOperation { OperatorMethod: null, IsChecked: false } unary
                        when Behavioral.BehavioralScalarOperationRules.TryGetUnaryOpcode(unary.OperatorKind, out _):
                        return op.ChildOperations.All(child => Visit(child, depth + 1));
                    default:
                        return false;
                }
            }

            for (int i = 0; i < block.Operations.Length; i++)
            {
                var statement = block.Operations[i];
                if (statement is IReturnOperation && i + 1 != block.Operations.Length || !Visit(statement, 0))
                    return Refuse("Unbounded index, alias, unsupported effect or control flow in memory access sequence.");
            }
            if (accesses.Count == 0) return Refuse("No bounded memory access was found.");
            var analysis = HwMemoryRegionAnalyzerV1.AnalyzeOrderedAccesses(region, [view], accesses);
            return new(exact.SymbolDigest, accesses.AsReadOnly(), analysis);
        }
        catch (Exception ex) when (ex is RoslynHardwareResolutionException or BoundedRoslynCandidateException
            or ArgumentException or InvalidOperationException or BadImageFormatException)
        {
            return Refuse(ex.Message);
        }
    }
}
