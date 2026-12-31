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
        var template = (MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(StepText)!;
        var guards = template.Body!.Statements;
        if (method.GetDocumentationCommentId() != "M:emu8080.Core.Cpu.Step(emu8080.Core.Memory)" ||
            method.ReturnType.SpecialType != SpecialType.System_Int32 ||
            method.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax { Body: { } body } syntax ||
            !SyntaxFactory.AreEquivalent(syntax.WithBody(template.Body), template) ||
            body.Statements.Count is < 5 or > 7 ||
            !SyntaxFactory.AreEquivalent(body.Statements[0], guards[0]) ||
            !SyntaxFactory.AreEquivalent(body.Statements[1], guards[1]))
            throw new InvalidDataException("Expected the pinned Cpu.Step guards, dispatch and retirement.");

        var model = compilation.GetSemanticModel(syntax.SyntaxTree);
        var statements = body.Statements;
        // Identical guard text can bind to overloaded operators in another
        // capture. Only built-in Boolean short circuiting has the required order.
        bool BuiltInGuard(StatementSyntax statement, bool shortCircuit)
        {
            if (statement is not IfStatementSyntax conditional ||
                model.GetOperation(conditional, token) is not IConditionalOperation
                    { Condition: { Type.SpecialType: SpecialType.System_Boolean } condition })
                return false;
            if (shortCircuit && condition is not IBinaryOperation
                { OperatorKind: BinaryOperatorKind.ConditionalAnd, IsLifted: false, OperatorMethod: null })
                return false;
            return !condition.DescendantsAndSelf().Any(op => op is
                IBinaryOperation { OperatorMethod: not null } or IUnaryOperation { OperatorMethod: not null } or
                IIncrementOrDecrementOperation { OperatorMethod: not null } or
                IConversionOperation { Conversion.IsUserDefined: true } or IDynamicInvocationOperation);
        }
        if (!BuiltInGuard(statements[0], true) || !BuiltInGuard(statements[1], false))
            throw new InvalidDataException("Step requires built-in interrupt and halt conditions.");
        // A new local must never shadow a field used by the unchanged guard text.
        var guardNames = new[] { guards[0], guards[1], guards[3] }
            .SelectMany(g => g.DescendantTokens()).Where(t => t.IsKind(SyntaxKind.IdentifierToken))
            .Select(t => t.ValueText).ToHashSet(StringComparer.Ordinal);
        IVariableDeclaratorOperation ReadLocal(int position)
        {
            if (position >= statements.Count - 1 ||
                statements[position] is not LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 } declaration ||
                model.GetOperation(declaration, token) is not IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol.RefKind: RefKind.None, Initializer: not null } local] }] } ||
                guardNames.Contains(local.Symbol.Name))
                throw new InvalidDataException("Step requires a single by-value local without guard shadowing.");
            return local;
        }

        int cursor = 2;
        var cycles = ReadLocal(cursor++);
        IVariableDeclaratorOperation? savedPc = null;
        if (cycles.Symbol.Type.SpecialType == SpecialType.System_UInt16)
        {
            savedPc = cycles;
            cycles = ReadLocal(cursor++);
        }
        if (cycles.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
            cycles.Initializer!.Value is not IInvocationOperation call ||
            !SymbolEqualityComparer.Default.Equals(call.TargetMethod, process) ||
            process.ReturnType.SpecialType != SpecialType.System_Int32 || process.ReturnsByRef || process.ReturnsByRefReadonly)
            throw new InvalidDataException("Step must capture the exact ProcessOp result.");
        programCounter = CoreObjectIdentityAnalyzer.RequireStepEdge(method, call, savedPc);

        // A single value copy may straddle the delayed interrupt update. The
        // short-circuit expression itself must occur exactly once after dispatch.
        bool delaySeen = false, copied = false;
        while (cursor < statements.Count - 1)
        {
            if (!delaySeen && SyntaxFactory.AreEquivalent(statements[cursor], guards[3]) &&
                BuiltInGuard(statements[cursor], true))
            {
                delaySeen = true;
                cursor++;
                continue;
            }
            var copy = ReadLocal(cursor++);
            if (copied || copy.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
                copy.Initializer!.Value is not ILocalReferenceOperation source ||
                !SymbolEqualityComparer.Default.Equals(source.Local, cycles.Symbol))
                throw new InvalidDataException("Step may only copy the unchanged ProcessOp result.");
            cycles = copy;
            copied = true;
        }
        if (!delaySeen || statements[^1] is not ReturnStatementSyntax result ||
            model.GetOperation(result, token) is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
            !SymbolEqualityComparer.Default.Equals(cycles.Symbol, returned.Local))
            throw new InvalidDataException("Step must return the unchanged result after the interrupt delay update.");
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
        var selection = ProcessOpSourceBinding.RequireDispatch(compilation, process, token).Selection;
        var image = process.Parameters[0];
        if (sta.GetDocumentationCommentId() != "M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)")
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
