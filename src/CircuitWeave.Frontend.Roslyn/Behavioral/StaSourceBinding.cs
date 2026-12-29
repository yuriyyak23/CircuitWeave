using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class StaSourceBinding
{
    internal static (IMethodSymbol Immediate, IOperation Store, IOperation Update,
        IOperation Return, string Digest, CoreIdentityAdmission Identity, IFieldSymbol Backing) Bind(Compilation compilation, IMethodSymbol method,
        IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        static InvalidDataException Invalid(string message) => new(message);
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(pins);
        token.ThrowIfCancellationRequested();
        const string staId = "M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)";
        const string immediateId = "M:emu8080.Core.Registers.ReadImmediate(emu8080.Core.Memory)";
        const string staText = "public static int STA(Memory memory, Cpu cpu) { var res = cpu.Registers.ReadImmediate(memory); memory[res] = cpu.Registers.A; cpu.Registers.ProgramCounter += 3; return 13; }";
        const string setterText = "public byte this[int index] { get => _bytes[index]; set => _bytes[index] = value; }";
        if (method.GetDocumentationCommentId() != staId || !method.IsStatic ||
            method.IsGenericMethod || method.IsVararg || method.IsExtern || method.ReturnsByRef ||
            method.Parameters.Length != 2 || method.Parameters.Any(p => p.RefKind != RefKind.None) ||
            method.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax syntax ||
            !SyntaxFactory.AreEquivalent(syntax, SyntaxFactory.ParseMemberDeclaration(staText)) ||
            compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax, token) is not IMethodBodyOperation body)
            throw Invalid("Expected the pinned exact static STA method.");
        string path = Normalize(syntax.SyntaxTree.FilePath);
        if (!pins.TryGetValue(path, out string? pin) || !IsSha256(pin))
            throw Invalid("STA source pin is absent.");
        IInvocationOperation[] calls = body.DescendantsAndSelf().OfType<IInvocationOperation>().ToArray();
        IInvocationOperation immediateCall = calls.SingleOrDefault(call =>
            call.TargetMethod.GetDocumentationCommentId() == immediateId) ??
            throw Invalid("STA must call exact Registers.ReadImmediate(Memory).");
        IMethodSymbol immediate = immediateCall.TargetMethod;
        if (immediateCall.IsVirtual)
            throw Invalid($"CWID031 at {immediateCall.Syntax.Span}: virtual STA receiver dispatch is unresolved.");
        if (!SymbolEqualityComparer.Default.Equals(immediate.ContainingAssembly, compilation.Assembly) ||
            immediate.IsStatic || immediate.DeclaringSyntaxReferences.Length != 1 ||
            immediateCall.Arguments is not [{ Value: IParameterReferenceOperation memoryArg }] ||
            memoryArg.Parameter.Ordinal != 0 ||
            immediateCall.Instance is not IPropertyReferenceOperation { Property.Name: "Registers",
                Instance: IParameterReferenceOperation { Parameter.Ordinal: 1 } cpu })
            throw Invalid("STA immediate call does not bind the exact CPU receiver and memory argument.");
        IPropertySymbol registers = ((IPropertyReferenceOperation)immediateCall.Instance).Property;
        if (registers.SetMethod is not null || registers.GetMethod is null ||
            !SymbolEqualityComparer.Default.Equals(registers.ContainingType, cpu.Parameter.Type) ||
            !SymbolEqualityComparer.Default.Equals(registers.ContainingAssembly, compilation.Assembly) ||
            registers.DeclaringSyntaxReferences is not [var getterSite] ||
            !SyntaxFactory.AreEquivalent(getterSite.GetSyntax(token), SyntaxFactory.ParseMemberDeclaration("public Registers Registers { get; }")) ||
            !pins.TryGetValue(Normalize(getterSite.SyntaxTree.FilePath), out string? registersPin) ||
            !IsSha256(registersPin))
            throw Invalid("Cpu.Registers source or getter is not pinned.");
        IPropertyReferenceOperation[] indexes = body.DescendantsAndSelf().OfType<IPropertyReferenceOperation>()
            .Where(item => item.Property.IsIndexer).ToArray();
        IPropertyReferenceOperation index = indexes.SingleOrDefault(item =>
            item.Instance is IParameterReferenceOperation { Parameter.Ordinal: 0 } &&
            item.Parent is ISimpleAssignmentOperation { Target: var target } && ReferenceEquals(target, item)) ??
            throw Invalid("STA must write through the exact Memory indexer.");
        IPropertySymbol indexer = index.Property;
        if (!SymbolEqualityComparer.Default.Equals(indexer.ContainingType, method.Parameters[0].Type) ||
            !SymbolEqualityComparer.Default.Equals(indexer.ContainingAssembly, compilation.Assembly) ||
            indexer.Parameters.Length != 1 || indexer.Parameters[0].Type.SpecialType != SpecialType.System_Int32 ||
            indexer.Type.SpecialType != SpecialType.System_Byte || indexer.SetMethod is not { } setter ||
            setter.DeclaringSyntaxReferences is not [var setterSite] ||
            setterSite.GetSyntax(token) is not AccessorDeclarationSyntax setterSyntax ||
            !SyntaxFactory.AreEquivalent(setterSyntax.Parent?.Parent as IndexerDeclarationSyntax,
                SyntaxFactory.ParseMemberDeclaration(setterText)) ||
            !pins.TryGetValue(Normalize(setterSite.SyntaxTree.FilePath), out string? memoryPin) || !IsSha256(memoryPin))
            throw Invalid("Memory indexer setter is not the pinned byte-array write.");
        var setterModel = compilation.GetSemanticModel(setterSite.SyntaxTree);
        if (setterSyntax.ExpressionBody is not { } expression ||
            setterModel.GetOperation(expression.Expression, token) is not ISimpleAssignmentOperation
            {
                Target: IArrayElementReferenceOperation
                {
                    ArrayReference: IFieldReferenceOperation { Field: { IsReadOnly: true, IsStatic: false } backing },
                    Indices: [IParameterReferenceOperation { Parameter.Ordinal: 0 }]
                },
                Value: IParameterReferenceOperation { Parameter.Ordinal: 1 }
            } || !SymbolEqualityComparer.Default.Equals(backing.ContainingType, indexer.ContainingType))
            throw Invalid("STA must store into the same Memory._bytes backing read by ReadAddress.");
        ISimpleAssignmentOperation store = (ISimpleAssignmentOperation)index.Parent!;
        IFieldReferenceOperation accumulator = body.DescendantsAndSelf().OfType<IFieldReferenceOperation>()
            .SingleOrDefault(field => field.Field.Name == "A" &&
                field.Instance is IPropertyReferenceOperation { Property.Name: "Registers" }) ??
            throw Invalid("STA accumulator receiver is not Cpu.Registers.");
        if (accumulator.Field.Type.SpecialType != SpecialType.System_Byte || accumulator.Field.IsStatic || accumulator.Field.IsVolatile ||
            !SymbolEqualityComparer.Default.Equals(accumulator.Field.ContainingType, immediate.ContainingType) ||
            !pins.TryGetValue(Normalize(accumulator.Field.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath), out string? cpuPin) ||
            !IsSha256(cpuPin))
            throw Invalid("STA accumulator field is not pinned.");
        ICompoundAssignmentOperation update = body.DescendantsAndSelf().OfType<ICompoundAssignmentOperation>()
            .SingleOrDefault(operation => operation.OperatorKind == BinaryOperatorKind.Add &&
                operation.Target is IFieldReferenceOperation { Field.Name: "ProgramCounter",
                    Instance: IPropertyReferenceOperation { Property.Name: "Registers" } } &&
                operation.Value.ConstantValue is { HasValue: true, Value: 3 }) ??
            throw Invalid("STA must add three to Cpu.Registers.ProgramCounter.");
        if (update.Target is not IFieldReferenceOperation pc ||
            !SymbolEqualityComparer.Default.Equals(pc.Field.ContainingType, immediate.ContainingType) ||
            update.Target.Type?.SpecialType != SpecialType.System_UInt16 ||
            update.InConversion.IsUserDefined || update.OutConversion.IsUserDefined ||
            update.IsChecked || update.IsLifted || update.OperatorMethod is not null)
            throw Invalid("STA PC update must use the exact unchecked UInt16 addition.");
        IReturnOperation result = body.DescendantsAndSelf().OfType<IReturnOperation>()
            .SingleOrDefault(item => item.ReturnedValue?.ConstantValue is { HasValue: true, Value: 13 }) ??
            throw Invalid("STA must return the exact 13 T-state constant.");
        CoreIdentityAdmission identity = CoreObjectIdentityAnalyzer.RequireStaIdentity(compilation, method, registers, accumulator, pc,
            memoryArg, index.Instance, token);
        string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("|", new[] { pin, registersPin, memoryPin, cpuPin }.Select(value => value.ToLowerInvariant())))));

        return (immediate, store, update, result, digest, identity, backing);
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
