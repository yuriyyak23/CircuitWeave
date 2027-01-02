using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed class ProcessOpCallEdgeEvidence
{
    public Compilation Compilation { get; }
    public IMethodSymbol ProcessOp { get; }
    public IMethodSymbol Sta { get; }
    public IParameterSymbol MemoryParameter { get; }
    public IParameterSymbol StaMemoryParameter { get; }
    public IInvocationOperation Invocation { get; }
    public string Path { get; }
    public int Start { get; }
    public int Length { get; }
    public string SourceSha256 { get; }
    // Raw bytes must be checked against this pin by the source snapshot consumer.
    public bool RawSourceVerified => false;

    private ProcessOpCallEdgeEvidence(Compilation compilation, IMethodSymbol processOp, IMethodSymbol sta,
        IParameterSymbol memoryParameter, IParameterSymbol staMemoryParameter, IInvocationOperation invocation,
        string path, int start, int length, string sourceSha256)
    {
        Compilation = compilation; ProcessOp = processOp; Sta = sta; MemoryParameter = memoryParameter;
        StaMemoryParameter = staMemoryParameter; Invocation = invocation; Path = path; Start = start;
        Length = length; SourceSha256 = sourceSha256;
    }

    internal static ProcessOpCallEdgeEvidence Create(Compilation compilation, IMethodSymbol method,
        IInvocationOperation call, IReadOnlyDictionary<string, string> pins)
    {
        var target = call.TargetMethod;
        var site = method.DeclaringSyntaxReferences.Single();
        if (call.Arguments.Length != 2 || call.Arguments[0].Parameter is not { RefKind: RefKind.None } parameter ||
            !SymbolEqualityComparer.Default.Equals(parameter, target.Parameters[0]) ||
            call.Arguments[0].Value is not IParameterReferenceOperation argument ||
            !SymbolEqualityComparer.Default.Equals(argument.Parameter, method.Parameters[0]))
            throw new InvalidDataException("FG-02 ProcessOp 0x32 call edge is ambiguous or unsupported.");
        string path = site.SyntaxTree.FilePath.Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(path) || compilation.SyntaxTrees.Count(tree =>
                string.Equals(tree.FilePath.Replace('\\', '/'), path, StringComparison.Ordinal)) != 1 ||
            !pins.TryGetValue(path, out var pin) ||
            pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit) || call.Syntax.Span.Length <= 0)
            throw new InvalidDataException("FG-02 ProcessOp call edge source pin is missing, invalid or ambiguous.");
        return new(compilation, method, target, argument.Parameter, parameter, call, path,
            call.Syntax.SpanStart, call.Syntax.Span.Length, pin.ToLowerInvariant());
    }

}

internal enum ProcessOpBindRefusal
{
    None, InvalidInput, UnsupportedBody, MissingSwitch, MissingOpcode32Branch, AmbiguousOpcode32Branch,
    WrongTarget, UnsupportedArgumentsOrReceiver, MissingOrInvalidSourcePin, MissingSourcePin, InvalidSourcePin, SemanticValidationFailed,
    AmbiguousSourcePath
}

internal static class ProcessOpSourceBinding
{
    internal sealed record NopCallEdgeCandidate(Compilation Compilation, IMethodSymbol ProcessOp,
        IMethodSymbol Target, IInvocationOperation Invocation, string Path, string SourceSha256);

    internal static IInvocationOperation BindCmaCall(Compilation compilation, IMethodSymbol process,
        IMethodSymbol cma, IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        var call = RequireDispatch(compilation, process, token).RequireCall(0x2F);
        if (cma.GetDocumentationCommentId() != "M:emu8080.Core.Ops.CMA(emu8080.Core.Memory,emu8080.Core.Cpu)" ||
            !SymbolEqualityComparer.Default.Equals(cma, call.TargetMethod) || !cma.IsStatic ||
            cma.DeclaringSyntaxReferences is not [var site] || !compilation.SyntaxTrees.Contains(site.SyntaxTree) ||
            !pins.TryGetValue(site.SyntaxTree.FilePath.Replace('\\', '/'), out var pin) ||
            pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit) ||
            process.DeclaringSyntaxReferences is not [var processSite] ||
            !pins.TryGetValue(processSite.SyntaxTree.FilePath.Replace('\\', '/'), out var processPin) ||
            processPin is not { Length: 64 } || !processPin.All(Uri.IsHexDigit))
            throw new InvalidDataException("FG-02 CMA dispatch target or source pin differs.");
        return call;
    }

    internal static NopCallEdgeCandidate BindNopCandidate(Compilation compilation, IMethodSymbol method,
        IMethodSymbol expectedNop, IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var dispatch = RequireDispatch(compilation, method, token);
        if (expectedNop.GetDocumentationCommentId() != "M:emu8080.Core.Ops.NOP(emu8080.Core.Memory,emu8080.Core.Cpu)" ||
            !SymbolEqualityComparer.Default.Equals(expectedNop.ContainingAssembly, compilation.Assembly) ||
            expectedNop.DeclaringSyntaxReferences is not [var nopSite] || !compilation.SyntaxTrees.Contains(nopSite.SyntaxTree) ||
            method.DeclaringSyntaxReferences is not [var site] || !compilation.SyntaxTrees.Contains(site.SyntaxTree))
            throw new InvalidDataException("FG-02 NOP target or source compilation is unsupported.");
        string nopPath = nopSite.SyntaxTree.FilePath.Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(nopPath) || compilation.SyntaxTrees.Count(t =>
                string.Equals(t.FilePath.Replace('\\', '/'), nopPath, StringComparison.Ordinal)) != 1 ||
            !pins.TryGetValue(nopPath, out var nopPin) || nopPin is not { Length: 64 } || !nopPin.All(Uri.IsHexDigit))
            throw new InvalidDataException("FG-02 NOP target source pin is missing, invalid or ambiguous.");
        if (nopSite.GetSyntax(token) is not MethodDeclarationSyntax { ExpressionBody: null, Body: { Statements.Count: >= 2 and <= 5 } body } ||
            body.Statements.Take(body.Statements.Count - 2).Any(s => s is not LocalDeclarationStatementSyntax) ||
            body.Statements[^2] is not ExpressionStatementSyntax || body.Statements[^1] is not ReturnStatementSyntax)
            throw new InvalidDataException("FG-02 NOP target body is not the pinned bounded method form.");
        var call = dispatch.RequireCall(0x00);
        if (!SymbolEqualityComparer.Default.Equals(call.TargetMethod, expectedNop) || call.Instance is not null ||
            expectedNop.Parameters.Length != 2 || call.Arguments is not [
                { Parameter.Ordinal: 0, Value: IParameterReferenceOperation memory },
                { Parameter.Ordinal: 1, Value: IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } }
            ] || !SymbolEqualityComparer.Default.Equals(memory.Parameter, method.Parameters[0]) ||
            !SymbolEqualityComparer.Default.Equals(call.Arguments[0].Parameter, expectedNop.Parameters[0]) ||
            !SymbolEqualityComparer.Default.Equals(call.Arguments[1].Parameter, expectedNop.Parameters[1]) ||
            call.Arguments.Any(a => a.Parameter?.RefKind != RefKind.None))
            throw new InvalidDataException("FG-02 NOP call edge is ambiguous or unsupported.");
        string path = site.SyntaxTree.FilePath.Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(path) || compilation.SyntaxTrees.Count(t =>
                string.Equals(t.FilePath.Replace('\\', '/'), path, StringComparison.Ordinal)) != 1 ||
            !pins.TryGetValue(path, out var pin) || pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit) ||
            call.Syntax.Span.Length <= 0)
            throw new InvalidDataException("FG-02 NOP source pin is missing, invalid or ambiguous.");
        return new(compilation, method, expectedNop, call, path, pin.ToLowerInvariant());
    }

    internal static bool TryBindEvidence(Compilation compilation, IMethodSymbol method,
        IMethodSymbol expectedSta, IReadOnlyDictionary<string, string> pins, CancellationToken token,
        out ProcessOpCallEdgeEvidence? evidence, out ProcessOpBindRefusal refusal)
    {
        evidence = null;
        refusal = ProcessOpBindRefusal.InvalidInput;
        token.ThrowIfCancellationRequested();
        if (compilation is null || method is null || expectedSta is null || pins is null) return false;
        try
        {
            if (method.DeclaringSyntaxReferences is not [var site] || !compilation.SyntaxTrees.Contains(site.SyntaxTree))
                return false;
            if (site.GetSyntax(token) is not MethodDeclarationSyntax syntax || SwitchValue(syntax) is not { } dispatchSyntax)
            { refusal = ProcessOpBindRefusal.UnsupportedBody; return false; }
            if (dispatchSyntax is not (SwitchExpressionSyntax or SwitchStatementSyntax))
            { refusal = ProcessOpBindRefusal.MissingSwitch; return false; }
            var dispatch = RequireDispatch(compilation, method, token);
            refusal = dispatch.Select(0x32, out var call);
            if (call is null) return false;
            if (!SymbolEqualityComparer.Default.Equals(call.TargetMethod, expectedSta))
            { refusal = ProcessOpBindRefusal.WrongTarget; return false; }
            if (call.Instance is not null ||
                method.Parameters.Length != 2 || expectedSta.Parameters.Length != 2 ||
                call.Arguments is not [
                    { Parameter.Ordinal: 0, Value: IParameterReferenceOperation argument },
                    { Parameter.Ordinal: 1, Value: IInstanceReferenceOperation
                        { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } }
                ] ||
                !SymbolEqualityComparer.Default.Equals(argument.Parameter, method.Parameters[0]) ||
                !SymbolEqualityComparer.Default.Equals(call.Arguments[0].Parameter, expectedSta.Parameters[0]) ||
                !SymbolEqualityComparer.Default.Equals(call.Arguments[1].Parameter, expectedSta.Parameters[1]) ||
                call.Arguments.Any(a => a.Parameter?.RefKind != RefKind.None))
            { refusal = ProcessOpBindRefusal.UnsupportedArgumentsOrReceiver; return false; }
            string path = site.SyntaxTree.FilePath.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(path) || !pins.TryGetValue(path, out var pin))
            { refusal = ProcessOpBindRefusal.MissingSourcePin; return false; }
            if (compilation.SyntaxTrees.Count(tree => string.Equals(tree.FilePath.Replace('\\', '/'), path, StringComparison.Ordinal)) != 1)
            { refusal = ProcessOpBindRefusal.AmbiguousSourcePath; return false; }
            if (pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit))
            { refusal = ProcessOpBindRefusal.InvalidSourcePin; return false; }
            refusal = ProcessOpBindRefusal.SemanticValidationFailed;
            evidence = ProcessOpCallEdgeEvidence.Create(compilation, method, call, pins);
            refusal = ProcessOpBindRefusal.None;
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            if (refusal is ProcessOpBindRefusal.None or ProcessOpBindRefusal.InvalidInput)
                refusal = ProcessOpBindRefusal.SemanticValidationFailed;
            return false;
        }
    }

    internal static ProcessOpCallEdgeEvidence BindEvidence(Compilation compilation, IMethodSymbol method,
        IMethodSymbol expectedSta, IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        if (TryBindEvidence(compilation, method, expectedSta, pins, token, out var evidence, out var refusal))
            return evidence!;
        throw new InvalidDataException($"FG-02 ProcessOp call edge refused: {refusal}.");
    }

    internal static IMethodSymbol Bind(Compilation compilation, IMethodSymbol method, CancellationToken token)
    {
        return RequireDispatch(compilation, method, token).RequireCall(0x32).TargetMethod;
    }

    internal sealed class OpcodeDispatch(IMethodSymbol process, IOperation selection, IPropertyReferenceOperation fetch)
    {
        internal IPropertyReferenceOperation Fetch => fetch;

        internal IInvocationOperation RequireCall(byte opcode)
        {
            var refusal = Select(opcode, out var call);
            return call ?? throw new InvalidDataException($"FG-02 ProcessOp 0x{opcode:X2} refused: {refusal}.");
        }

        internal ProcessOpBindRefusal Select(byte opcode, out IInvocationOperation? call)
        {
            call = null;
            if (opcode is not (0x00 or 0x2F or 0x32)) return ProcessOpBindRefusal.UnsupportedBody;
            IOperation? result = null;
            if (selection is ISwitchExpressionOperation expression)
            {
                foreach (var arm in expression.Arms)
                {
                    if (arm.Pattern is not IConstantPatternOperation pattern ||
                        !TryByte(pattern.Value, out byte value))
                    {
                        if (result is null) return ProcessOpBindRefusal.UnsupportedBody;
                        continue;
                    }
                    if (value == opcode && result is not null)
                        return ProcessOpBindRefusal.AmbiguousOpcode32Branch;
                    if (result is null && arm.Guard is not null)
                        return ProcessOpBindRefusal.UnsupportedBody;
                    if (value == opcode) result = arm.Value;
                }
            }
            else if (selection is ISwitchOperation statement)
            {
                // A section may share its single return across several labels.
                // A default label is a fallback regardless of its textual position.
                foreach (var section in statement.Cases)
                {
                    foreach (var clause in section.Clauses)
                    {
                        if (clause is IDefaultCaseClauseOperation) continue;
                        if (clause is not ISingleValueCaseClauseOperation label || !TryByte(label.Value, out byte value))
                            return ProcessOpBindRefusal.UnsupportedBody;
                        if (value != opcode) continue;
                        if (result is not null) return ProcessOpBindRefusal.AmbiguousOpcode32Branch;
                        if (section.Body is not [IReturnOperation { ReturnedValue: { } returned }])
                            return ProcessOpBindRefusal.UnsupportedBody;
                        result = returned;
                    }
                }
            }

            if (result is null) return ProcessOpBindRefusal.MissingOpcode32Branch;
            if (result is not IInvocationOperation invocation || invocation.Instance is not null ||
                invocation.TargetMethod.GetDocumentationCommentId() != (opcode switch
                {
                    0x32 => "M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)",
                    0x2F => "M:emu8080.Core.Ops.CMA(emu8080.Core.Memory,emu8080.Core.Cpu)",
                    _ => "M:emu8080.Core.Ops.NOP(emu8080.Core.Memory,emu8080.Core.Cpu)"
                }) ||
                !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingAssembly, process.ContainingAssembly))
                return ProcessOpBindRefusal.WrongTarget;
            try
            {
                CoreObjectIdentityAnalyzer.RequireProcessEdge(process, invocation);
            }
            catch (InvalidDataException)
            {
                return ProcessOpBindRefusal.UnsupportedArgumentsOrReceiver;
            }
            call = invocation;
            return ProcessOpBindRefusal.None;
        }

        private static bool TryByte(IOperation constant, out byte value)
        {
            switch (constant.ConstantValue)
            {
                case { HasValue: true, Value: byte b }: value = b; return true;
                case { HasValue: true, Value: int i and >= 0 and <= 255 }: value = (byte)i; return true;
                default: value = 0; return false;
            }
        }
    }

    private static SyntaxNode? SwitchValue(MethodDeclarationSyntax syntax)
    {
        if (syntax.Body is null) return syntax.ExpressionBody?.Expression;
        var statements = syntax.Body.Statements;
        if (syntax.ExpressionBody is not null || statements.Count is < 1 or > 3) return null;
        for (int i = 0; i < statements.Count - 1; i++)
            if (statements[i] is not LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 }) return null;
        return statements[^1] switch
        {
            ReturnStatementSyntax result => result.Expression,
            SwitchStatementSyntax statement => statement,
            _ => null
        };
    }

    // Both projection and admission need the actual indexer span, even when
    // the governing expression of the switch is just a reference to a byte.
    internal static OpcodeDispatch
        RequireDispatch(Compilation compilation, IMethodSymbol method, CancellationToken token)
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
            !compilation.SyntaxTrees.Contains(site.SyntaxTree) ||
            site.GetSyntax(token) is not MethodDeclarationSyntax syntax || SwitchValue(syntax) is not { } expression)
            throw new InvalidDataException("Expected the pinned Cpu.ProcessOp memory switch.");

        var model = compilation.GetSemanticModel(site.SyntaxTree);
        if (!SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(syntax, token), method) ||
            model.GetOperation(expression, token) is not { } selection)
            throw new InvalidDataException("Expected the pinned Cpu.ProcessOp switch.");

        IOperation source = selection switch
        {
            ISwitchExpressionOperation { Type.SpecialType: SpecialType.System_Int32 } result => result.Value,
            ISwitchOperation statement => statement.Value,
            _ => throw new InvalidDataException("ProcessOp must return the exact Int32 switch result.")
        };
        // Peel only an optional byte snapshot and then an optional UInt16
        // address snapshot, in reverse declaration order. The fetch itself
        // remains the source origin of the single memory effect.
        int prefix = (syntax.Body?.Statements.Count ?? 1) - 1;
        IOperation ResolveCopy(IOperation value, SpecialType type)
        {
            if (value is not ILocalReferenceOperation reference) return value;
            if (prefix == 0 || model.GetOperation(syntax.Body!.Statements[--prefix], token) is not
                IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None } local,
                    Initializer.Value: { } initializer }] }] } ||
                local.Type.SpecialType != type || initializer.Type?.SpecialType != type ||
                !SymbolEqualityComparer.Default.Equals(reference.Local, local))
                throw new InvalidDataException("ProcessOp requires exact by-value address and opcode copies.");
            return initializer;
        }
        source = ResolveCopy(source, SpecialType.System_Byte);
        if (source is not IPropertyReferenceOperation
            {
                Property: { IsIndexer: true, Type.SpecialType: SpecialType.System_Byte,
                    ReturnsByRef: false, ReturnsByRefReadonly: false,
                    GetMethod: { IsVirtual: false, IsOverride: false, IsAbstract: false } },
                Instance: IParameterReferenceOperation receiver,
                Arguments: [{ ArgumentKind: ArgumentKind.Explicit, Parameter: { Ordinal: 0, RefKind: RefKind.None },
                    Value: IConversionOperation { Conversion: { Exists: true, IsNumeric: true, IsUserDefined: false },
                    OperatorMethod: null, IsImplicit: true, Type.SpecialType: SpecialType.System_Int32,
                    Operand: { } index } }]
            } fetch ||
            !SymbolEqualityComparer.Default.Equals(fetch.Property.ContainingType, memory.Type) ||
            !SymbolEqualityComparer.Default.Equals(receiver.Parameter, memory) ||
            ResolveCopy(index, SpecialType.System_UInt16) is not IParameterReferenceOperation address ||
            !SymbolEqualityComparer.Default.Equals(address.Parameter, location) || prefix != 0)
            throw new InvalidDataException("Expected the pinned Cpu.ProcessOp memory switch.");

        if (index is ILocalReferenceOperation snapshot)
        {
            foreach (var use in selection.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
            {
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(use, snapshot) && SymbolEqualityComparer.Default.Equals(use.Local, snapshot.Local))
                    throw new InvalidDataException("ProcessOp address copy must be used only for the opcode fetch.");
            }
        }

        return new OpcodeDispatch(method, selection, fetch);
    }
}
