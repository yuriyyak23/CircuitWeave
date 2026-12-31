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
        IMethodSymbol expectedSta, IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        var target = ProcessOpSourceBinding.Bind(compilation, method, token);
        if (!SymbolEqualityComparer.Default.Equals(target, expectedSta))
            throw new InvalidDataException("FG-02 ProcessOp call edge target mismatch.");
        var site = method.DeclaringSyntaxReferences.Single();
        var selection = ProcessOpSourceBinding.RequireDispatch(compilation, method, token).Selection;
        var calls = selection.Arms.Where(a => a.Pattern is IConstantPatternOperation p &&
            p.Value.ConstantValue is { HasValue: true, Value: 0x32 or (byte)0x32 }).ToArray();
        if (calls.Length != 1 || calls[0].Value is not IInvocationOperation call ||
            call.Arguments.Length != 2 || call.Arguments[0].Parameter is not { RefKind: RefKind.None } parameter ||
            !SymbolEqualityComparer.Default.Equals(parameter, target.Parameters[0]) ||
            call.Arguments[0].Value is not IParameterReferenceOperation argument ||
            !SymbolEqualityComparer.Default.Equals(argument.Parameter, method.Parameters[0]))
            throw new InvalidDataException("FG-02 ProcessOp 0x32 call edge is ambiguous or unsupported.");
        CoreObjectIdentityAnalyzer.RequireProcessEdge(method, call);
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

    internal static NopCallEdgeCandidate BindNopCandidate(Compilation compilation, IMethodSymbol method,
        IMethodSymbol expectedNop, IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var selection = RequireDispatch(compilation, method, token).Selection;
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
        var arms = selection.Arms.Where(a => a.Pattern is IConstantPatternOperation p &&
            p.Value.ConstantValue is { HasValue: true, Value: 0 or (byte)0 }).ToArray();
        if (arms.Length != 1 || selection.Arms.TakeWhile(a => a != arms[0]).Any(a =>
                a.Guard is not null || a.Pattern is not IConstantPatternOperation) ||
            arms[0].Guard is not null || arms[0].Value is not IInvocationOperation call ||
            !SymbolEqualityComparer.Default.Equals(call.TargetMethod, expectedNop) || call.Instance is not null ||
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
            if (site.GetSyntax(token) is not MethodDeclarationSyntax syntax || SwitchValue(syntax) is not { } expression)
            { refusal = ProcessOpBindRefusal.UnsupportedBody; return false; }
            if (compilation.GetSemanticModel(site.SyntaxTree).GetOperation(expression, token) is not ISwitchExpressionOperation selection)
            { refusal = ProcessOpBindRefusal.MissingSwitch; return false; }
            var arms = selection.Arms.Where(a => a.Pattern is IConstantPatternOperation p &&
                p.Value.ConstantValue is { HasValue: true, Value: 0x32 or (byte)0x32 }).ToArray();
            if (arms.Length == 0) { refusal = ProcessOpBindRefusal.MissingOpcode32Branch; return false; }
            if (arms.Length != 1) { refusal = ProcessOpBindRefusal.AmbiguousOpcode32Branch; return false; }
            if (arms[0].Value is not IInvocationOperation call)
            { refusal = ProcessOpBindRefusal.UnsupportedArgumentsOrReceiver; return false; }
            if (!SymbolEqualityComparer.Default.Equals(call.TargetMethod, expectedSta))
            { refusal = ProcessOpBindRefusal.WrongTarget; return false; }
            if (arms[0].Guard is not null || call.Instance is not null ||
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
            evidence = ProcessOpCallEdgeEvidence.Create(compilation, method, expectedSta, pins, token);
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
        var selection = RequireDispatch(compilation, method, token).Selection;
        var memory = method.Parameters[0];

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

    private static ExpressionSyntax? SwitchValue(MethodDeclarationSyntax syntax) => syntax switch
    {
        { Body: null, ExpressionBody.Expression: var expression } => expression,
        { ExpressionBody: null, Body.Statements: [ReturnStatementSyntax result] } => result.Expression,
        { ExpressionBody: null, Body.Statements: [LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 },
            ReturnStatementSyntax result] } => result.Expression,
        _ => null
    };

    // Both projection and admission need the actual indexer span, even when
    // the governing expression of the switch is just a reference to a byte.
    internal static (ISwitchExpressionOperation Selection, IPropertyReferenceOperation Fetch)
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
            model.GetOperation(expression, token) is not ISwitchExpressionOperation selection ||
            selection.Type?.SpecialType != SpecialType.System_Int32)
            throw new InvalidDataException("ProcessOp must return the exact Int32 switch result.");

        IOperation source = selection.Value;
        if (syntax.Body?.Statements is [var declaration, _])
        {
            if (model.GetOperation(declaration, token) is not IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Byte } local,
                    Initializer.Value: { } initializer }] }] } ||
                source is not ILocalReferenceOperation reference ||
                !SymbolEqualityComparer.Default.Equals(reference.Local, local))
                throw new InvalidDataException("ProcessOp must switch on its single by-value opcode fetch.");
            source = initializer;
        }
        if (source is not IPropertyReferenceOperation
            {
                Property: { IsIndexer: true, Type.SpecialType: SpecialType.System_Byte,
                    ReturnsByRef: false, ReturnsByRefReadonly: false,
                    GetMethod: { IsVirtual: false, IsOverride: false, IsAbstract: false } },
                Instance: IParameterReferenceOperation receiver,
                Arguments: [{ ArgumentKind: ArgumentKind.Explicit, Parameter: { Ordinal: 0, RefKind: RefKind.None },
                    Value: IConversionOperation { Conversion: { Exists: true, IsNumeric: true, IsUserDefined: false },
                    OperatorMethod: null, IsImplicit: true, Type.SpecialType: SpecialType.System_Int32,
                    Operand: IParameterReferenceOperation address } }]
            } fetch ||
            !SymbolEqualityComparer.Default.Equals(fetch.Property.ContainingType, memory.Type) ||
            !SymbolEqualityComparer.Default.Equals(receiver.Parameter, memory) ||
            !SymbolEqualityComparer.Default.Equals(address.Parameter, location))
            throw new InvalidDataException("Expected the pinned Cpu.ProcessOp memory switch.");

        return (selection, fetch);
    }
}
