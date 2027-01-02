using System.Collections.Immutable;
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Stable result of binding the source-only ReadImmediate memory-read pair.</summary>
internal enum ImmediateReadSourceRefusal
{
    None,
    InvalidInput,
    InvalidIdentity,
    MissingSourcePin,
    InvalidSourcePin,
    UnsupportedReadImmediate,
    UnsupportedReadAddress,
    BackingMismatch,
    AmbiguousReadPair
}

internal sealed record ImmediateReadSourceEvidenceResult(
    ImmediateReadSourceEvidence? Evidence,
    ImmediateReadSourceRefusal? Refusal)
{
    internal bool Accepted => Evidence is not null && Refusal is null;
}

/// <summary>
/// Producer-issued semantic source evidence for the two ordered byte reads in
/// ReadAddress. It deliberately contains no evaluated addresses, memory values,
/// boundary, or admission authority.
/// </summary>
internal sealed class ImmediateReadSourceEvidence
{
    internal sealed record ReadEffect(
        string Role,
        int Order,
        IArrayElementReferenceOperation Operation,
        IFieldSymbol BackingField,
        string SourcePath,
        int SourceStart,
        int SourceLength,
        string SourceSha256);

    private ImmediateReadSourceEvidence(
        Compilation compilation,
        IMethodSymbol readImmediate,
        IMethodSymbol readAddress,
        IParameterSymbol memoryParameter,
        IFieldSymbol backingField,
        string memoryId,
        ImmutableArray<ReadEffect> reads)
    {
        Compilation = compilation;
        ReadImmediate = readImmediate;
        ReadAddress = readAddress;
        MemoryParameter = memoryParameter;
        BackingField = backingField;
        MemoryId = memoryId;
        Reads = reads;
    }

    internal Compilation Compilation { get; }
    internal IMethodSymbol ReadImmediate { get; }
    internal IMethodSymbol ReadAddress { get; }
    internal IParameterSymbol MemoryParameter { get; }
    internal IFieldSymbol BackingField { get; }
    internal string MemoryId { get; }
    internal ImmutableArray<ReadEffect> Reads { get; }

    /// <summary>
    /// Binds the exact source implementations without evaluating them. Both source
    /// methods must be in the supplied compilation and covered by its digest pins.
    /// </summary>
    internal static ImmediateReadSourceEvidenceResult Bind(
        Compilation compilation,
        IMethodSymbol readImmediate,
        IReadOnlyDictionary<string, string> sourcePins,
        IFieldSymbol expectedBacking,
        CoreIdentityAdmission identity,
        CancellationToken token)
    {
        if (compilation is null || readImmediate is null || sourcePins is null || expectedBacking is null || identity is null)
            return Refuse(ImmediateReadSourceRefusal.InvalidInput);
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(identity.MemoryId) || !identity.Facts.Accepted)
            return Refuse(ImmediateReadSourceRefusal.InvalidIdentity);

        ImmediateReadSourceRefusal? PinRefusal(IMethodSymbol method)
        {
            if (method.DeclaringSyntaxReferences.Length != 1) return null;
            string path = Normalize(method.DeclaringSyntaxReferences[0].SyntaxTree.FilePath);
            if (!sourcePins.TryGetValue(path, out string? sha)) return ImmediateReadSourceRefusal.MissingSourcePin;
            return IsCanonicalSha256(sha) ? null : ImmediateReadSourceRefusal.InvalidSourcePin;
        }
        if (PinRefusal(readImmediate) is { } immediatePinRefusal) return Refuse(immediatePinRefusal);

        if (!TryBindMethod(compilation, readImmediate,
                ImmediateId, DirectImmediate,
                sourcePins, token, out var immediateBody, out _, out _))
            return Refuse(ImmediateReadSourceRefusal.UnsupportedReadImmediate);

        IInvocationOperation[] immediateCalls = immediateBody.DescendantsAndSelf()
            .OfType<IInvocationOperation>().Take(2).ToArray();
        if (immediateCalls.Length != 1 || immediateCalls[0].Instance is not IParameterReferenceOperation memoryReceiver ||
            readImmediate.Parameters.Length != 1 ||
            !SymbolEqualityComparer.Default.Equals(memoryReceiver.Parameter, readImmediate.Parameters[0]))
            return Refuse(ImmediateReadSourceRefusal.UnsupportedReadImmediate);

        IMethodSymbol readAddress = immediateCalls[0].TargetMethod;
        if (PinRefusal(readAddress) is { } addressPinRefusal) return Refuse(addressPinRefusal);
        if (!TryBindMethod(compilation, readAddress,
                "M:emu8080.Core.Memory.ReadAddress(System.Int32)",
                "public ushort ReadAddress(int startLoc) { var lo = _bytes[startLoc]; var hi = _bytes[unchecked((ushort)(startLoc + 1))]; return Utils.GetValue(hi, lo); }",
                sourcePins, token, out var addressBody, out string addressPath, out string addressSha))
            return Refuse(ImmediateReadSourceRefusal.UnsupportedReadAddress);

        IArrayElementReferenceOperation[] arrayReads = addressBody.DescendantsAndSelf()
            .OfType<IArrayElementReferenceOperation>().Take(3).ToArray();
        if (arrayReads.Length != 2 || arrayReads[0].Syntax.SpanStart >= arrayReads[1].Syntax.SpanStart ||
            arrayReads[0].Syntax.Span.Length <= 0 || arrayReads[1].Syntax.Span.Length <= 0 ||
            arrayReads[0].Syntax.SyntaxTree != addressBody.Syntax.SyntaxTree ||
            arrayReads[1].Syntax.SyntaxTree != addressBody.Syntax.SyntaxTree)
            return Refuse(ImmediateReadSourceRefusal.AmbiguousReadPair);

        bool IsExpectedBacking(IArrayElementReferenceOperation read) =>
            read.ArrayReference is IFieldReferenceOperation
            {
                Instance: IInstanceReferenceOperation,
                Field: { IsReadOnly: true, IsStatic: false, IsVolatile: false,
                    Type: IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte } } field
            } && SymbolEqualityComparer.Default.Equals(field, expectedBacking) &&
            SymbolEqualityComparer.Default.Equals(field.ContainingType, readAddress.ContainingType);

        if (!IsExpectedBacking(arrayReads[0]) || !IsExpectedBacking(arrayReads[1]))
            return Refuse(ImmediateReadSourceRefusal.BackingMismatch);

        if (expectedBacking.DeclaringSyntaxReferences.Length != 1)
            return Refuse(ImmediateReadSourceRefusal.BackingMismatch);
        string backingPath = Normalize(expectedBacking.DeclaringSyntaxReferences[0].SyntaxTree.FilePath);
        if (backingPath.Length == 0 || !sourcePins.TryGetValue(backingPath, out string? backingSha))
            return Refuse(ImmediateReadSourceRefusal.MissingSourcePin);
        if (!IsCanonicalSha256(backingSha)) return Refuse(ImmediateReadSourceRefusal.InvalidSourcePin);

        var reads = ImmutableArray.Create(
            MakeRead("read-low", 0, arrayReads[0], addressPath, addressSha, expectedBacking),
            MakeRead("read-high", 1, arrayReads[1], addressPath, addressSha, expectedBacking));
        return new(new ImmediateReadSourceEvidence(compilation, readImmediate, readAddress,
            memoryReceiver.Parameter, expectedBacking, identity.MemoryId, reads), null);

        static ReadEffect MakeRead(string role, int order, IArrayElementReferenceOperation operation,
            string path, string sha, IFieldSymbol backing) =>
            new(role, order, operation, backing, path, operation.Syntax.SpanStart,
                operation.Syntax.Span.Length, sha);
    }

    internal const string ImmediateId = "M:emu8080.Core.Registers.ReadImmediate(emu8080.Core.Memory)";
    internal const string DirectImmediate =
        "public ushort ReadImmediate(Memory memory) => memory.ReadAddress(unchecked((ushort)(this.ProgramCounter + 1)));";

    // Both source evidence and the BIR producer must accept the same PC snapshot.
    // Keep the addition and the UInt16 wrap on the same side of the copy as in C#.
    internal static bool MatchesHelper(MethodDeclarationSyntax syntax, string id, string expected,
        IMethodBodyOperation body)
    {
        if (SyntaxFactory.AreEquivalent(syntax, SyntaxFactory.ParseMemberDeclaration(expected))) return true;
        if (id != ImmediateId || syntax.Body?.Statements is not
            [LocalDeclarationStatementSyntax { Declaration.Variables: [var declaration] }, ReturnStatementSyntax] ||
            declaration.Identifier.Text is not { Length: > 0 and <= 128 } name ||
            body.BlockBody?.Operations is not [IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None,
                    Type.SpecialType: SpecialType.System_UInt16 } local, Initializer.Value: { } initializer }] }] },
                IReturnOperation { ReturnedValue: IInvocationOperation { Arguments: [var argument] } }] ||
            body.DescendantsAndSelf().OfType<ILocalReferenceOperation>().Take(2).ToArray() is not [var use] ||
            !SymbolEqualityComparer.Default.Equals(use.Local, local) ||
            !argument.Value.DescendantsAndSelf().Contains(use) ||
            !SymbolEqualityComparer.Default.Equals(initializer.Type, local.Type))
            return false;

        string type = ((LocalDeclarationStatementSyntax)syntax.Body.Statements[0]).Declaration.Type.ToString();
        if (type is not ("var" or "ushort")) return false;
        string source = initializer is IFieldReferenceOperation
            ? $"public ushort ReadImmediate(Memory memory) {{ {type} {name} = this.ProgramCounter; return memory.ReadAddress(unchecked((ushort)({name} + 1))); }}"
            : $"public ushort ReadImmediate(Memory memory) {{ {type} {name} = unchecked((ushort)(this.ProgramCounter + 1)); return memory.ReadAddress({name}); }}";
        return SyntaxFactory.AreEquivalent(syntax, SyntaxFactory.ParseMemberDeclaration(source));
    }

    private static bool TryBindMethod(
        Compilation compilation,
        IMethodSymbol method,
        string expectedId,
        string expectedSource,
        IReadOnlyDictionary<string, string> sourcePins,
        CancellationToken token,
        out IMethodBodyOperation body,
        out string path,
        out string sha)
    {
        body = null!;
        path = string.Empty;
        sha = string.Empty;
        token.ThrowIfCancellationRequested();
        if (method.GetDocumentationCommentId() != expectedId || method.IsStatic || method.IsVirtual ||
            method.IsOverride || method.IsAbstract || method.IsExtern || method.IsAsync || method.IsGenericMethod ||
            method.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax syntax ||
            !compilation.SyntaxTrees.Contains(syntax.SyntaxTree) ||
            compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax, token) is not IMethodBodyOperation methodBody ||
            !MatchesHelper(syntax, expectedId, expectedSource, methodBody))
            return false;

        path = Normalize(syntax.SyntaxTree.FilePath);
        if (path.Length == 0 || !sourcePins.TryGetValue(path, out string? sourceSha))
            return false;
        if (!IsCanonicalSha256(sourceSha))
            return false;
        sha = sourceSha;
        body = methodBody;
        return true;
    }

    private static ImmediateReadSourceEvidenceResult Refuse(ImmediateReadSourceRefusal refusal) => new(null, refusal);
    private static string Normalize(string path) => path.Replace('\\', '/');

    private static bool IsCanonicalSha256(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
