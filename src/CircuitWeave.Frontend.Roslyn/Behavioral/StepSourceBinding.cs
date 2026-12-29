using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// Source-only candidate; source bytes and runtime state need independent admission.
internal sealed record StepSourceCandidateEvidence(string StepSymbol, string ProcessSymbol,
    string StaSymbol, string SourcePath, int CallStart, int CallLength);

internal sealed record StepProcessCallEvidence(string StepSymbol, string ProcessSymbol,
    string SourcePath, int CallStart, int CallLength);

internal static class StepSourceBinding
{
    // Match the complete caller so an extra assignment, early return or repeated
    // dispatch cannot introduce another effect between evaluation and retirement.
    private const string StepText = """
        public int Step(Memory memory)
        {
            if (Bus.InterruptEnabled && _interrupts.TryDequeue(out byte opcode))
            {
                IsHalted = false;
                DisableInterrupts();
                return Ops.RestartAt(memory, this, (opcode >> 3) & 7, Registers.ProgramCounter);
            }
            if (IsHalted) return 4;
            int cycles = ProcessOp(memory, Registers.ProgramCounter);
            if (interruptEnableDelay > 0 && --interruptEnableDelay == 0)
                Bus.Interrupt(true);
            return cycles;
        }
        """;

    internal static StepSourceCandidateEvidence Bind(Compilation compilation, IMethodSymbol method, IMethodSymbol process,
        IMethodSymbol sta, CancellationToken token)
    {
        var edge = BindProcessEdge(compilation, method, process, token);
        ProcessOpSourceBinding.Bind(compilation, process, token);
        return BindStaDispatch(compilation, process, sta, edge, token);
    }

    internal static StepProcessCallEvidence BindProcessEdge(Compilation compilation, IMethodSymbol method,
        IMethodSymbol process, CancellationToken token)
        => BindProcessEdge(compilation, method, process, out _, token);

    internal static StepProcessCallEvidence BindProcessEdge(Compilation compilation, IMethodSymbol method,
        IMethodSymbol process, out IFieldReferenceOperation programCounter, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (method.GetDocumentationCommentId() != "M:emu8080.Core.Cpu.Step(emu8080.Core.Memory)" ||
            method.ReturnType.SpecialType != SpecialType.System_Int32 ||
            method.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax syntax ||
            !SyntaxFactory.AreEquivalent(syntax, SyntaxFactory.ParseMemberDeclaration(StepText)))
            throw new InvalidDataException("Expected the pinned Cpu.Step guards, dispatch and retirement.");

        var model = compilation.GetSemanticModel(syntax.SyntaxTree);
        if (syntax.Body?.Statements is not [_, _, LocalDeclarationStatementSyntax declaration, _, ReturnStatementSyntax result] ||
            model.GetOperation(declaration, token) is not IVariableDeclarationGroupOperation
            {
                Declarations: [{ Declarators: [var variable] }]
            } ||
            variable.Initializer?.Value is not IInvocationOperation call ||
            !SymbolEqualityComparer.Default.Equals(call.TargetMethod, process) ||
            call.Instance is not IInstanceReferenceOperation ||
            call.Arguments is not [
                { Value: IParameterReferenceOperation memory },
                { Value: IFieldReferenceOperation { Field.Name: "ProgramCounter", Type.SpecialType: SpecialType.System_UInt16,
                    Instance: IPropertyReferenceOperation { Property.Name: "Registers", Instance: IInstanceReferenceOperation } } pc }] ||
            !SymbolEqualityComparer.Default.Equals(memory.Parameter, method.Parameters[0]) ||
            model.GetOperation(result, token) is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol, returned.Local))
            throw new InvalidDataException("Step must return the unchanged result of ProcessOp(memory, Registers.ProgramCounter).");

        CoreObjectIdentityAnalyzer.RequireStepEdge(method, call);
        programCounter = pc;
        if (process.DeclaredAccessibility != Accessibility.Private || process.IsVirtual || process.IsOverride || process.IsAbstract ||
            !SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(syntax, token), method) ||
            process.DeclaringSyntaxReferences is not [var processSite] ||
            !compilation.SyntaxTrees.Contains(processSite.SyntaxTree) ||
            !SymbolEqualityComparer.Default.Equals(compilation.GetSemanticModel(processSite.SyntaxTree)
                .GetDeclaredSymbol(processSite.GetSyntax(token), token), process))
            throw new InvalidDataException("Step and nonvirtual ProcessOp must belong to the same compilation.");
        string path = syntax.SyntaxTree.FilePath.Replace('\\', '/');
        string? stepId = method.GetDocumentationCommentId();
        string? processId = process.GetDocumentationCommentId();
        if (string.IsNullOrWhiteSpace(path) || stepId is null || processId is null || call.Syntax.Span.Length <= 0)
            throw new InvalidDataException("FG-03 source candidate requires an identifiable Step call site.");
        return new(stepId, processId, path, call.Syntax.SpanStart, call.Syntax.Span.Length);
    }

    private static StepSourceCandidateEvidence BindStaDispatch(Compilation compilation, IMethodSymbol process,
        IMethodSymbol sta, StepProcessCallEvidence edge, CancellationToken token)
    {
        if (process.DeclaredAccessibility != Accessibility.Private ||
            process.Parameters is not [var image, var location] ||
            location.Type.SpecialType != SpecialType.System_UInt16 ||
            process.DeclaringSyntaxReferences is not [var dispatch] ||
            dispatch.GetSyntax(token) is not MethodDeclarationSyntax { ExpressionBody.Expression: var expression } ||
            compilation.GetSemanticModel(expression.SyntaxTree).GetOperation(expression, token) is not ISwitchExpressionOperation
            {
                Value: IPropertyReferenceOperation { Property.IsIndexer: true, Instance: IParameterReferenceOperation receiver,
                    Arguments: [{ Value: IConversionOperation { Conversion.IsLifted: false, OperatorMethod: null, Conversion.Exists: true,
                        Operand: IParameterReferenceOperation address } }] }
            } selection ||
            !SymbolEqualityComparer.Default.Equals(receiver.Parameter, image) ||
            !SymbolEqualityComparer.Default.Equals(address.Parameter, location) ||
            sta.GetDocumentationCommentId() != "M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)")
            throw new InvalidDataException("Expected the pinned ProcessOp memory dispatch.");

        foreach (var arm in selection.Arms)
        {
            if (arm.Guard != null || arm.Pattern is not IConstantPatternOperation pattern)
                throw new InvalidDataException("Expected constant opcode arms before STA.");
            if (Convert.ToInt32(pattern.Value.ConstantValue.Value) != 0x32) continue;
            if (arm.Value is IInvocationOperation { Arguments: [
                    { Value: IParameterReferenceOperation argument }, { Value: IInstanceReferenceOperation }] } invocation &&
                SymbolEqualityComparer.Default.Equals(argument.Parameter, image) &&
                SymbolEqualityComparer.Default.Equals(invocation.TargetMethod, sta))
            {
                string? staId = sta.GetDocumentationCommentId();
                if (staId is null)
                    throw new InvalidDataException("FG-03 source candidate requires an identifiable Step call site.");
                return new(edge.StepSymbol, edge.ProcessSymbol, staId, edge.SourcePath, edge.CallStart, edge.CallLength);
            }
            break;
        }
        throw new InvalidDataException("Opcode 0x32 must invoke the selected STA(memory, this).");
    }
}
