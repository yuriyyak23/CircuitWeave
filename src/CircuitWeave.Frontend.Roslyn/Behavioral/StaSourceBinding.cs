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
        IOperation Return, string Digest, CoreIdentityAdmission Identity, IFieldSymbol Backing,
        IOperation AccumulatorOrigin, IParameterSymbol StoreMemory) Bind(Compilation compilation, IMethodSymbol method,
        IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        static InvalidDataException Invalid(string message) => new(message);
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(pins);
        token.ThrowIfCancellationRequested();
        const string staId = "M:emu8080.Core.Ops.STA(emu8080.Core.Memory,emu8080.Core.Cpu)";
        const string immediateId = "M:emu8080.Core.Registers.ReadImmediate(emu8080.Core.Memory)";
        const string staHeader = "public static int STA(Memory memory, Cpu cpu) { }";
        const string setterText = "public byte this[int index] { get => _bytes[index]; set => _bytes[index] = value; }";
        if (method.GetDocumentationCommentId() != staId || !method.IsStatic ||
            method.IsGenericMethod || method.IsVararg || method.IsExtern || method.ReturnsByRef ||
            method.Parameters.Length != 2 || method.Parameters.Any(p => p.RefKind != RefKind.None) ||
            method.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax { Body: not null } syntax ||
            !SyntaxFactory.AreEquivalent(syntax.WithBody(SyntaxFactory.Block()), SyntaxFactory.ParseMemberDeclaration(staHeader)) ||
            compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax, token) is not
                IMethodBodyOperation { BlockBody: { } block })
            throw Invalid("Expected the pinned exact static STA method.");
        string path = Normalize(syntax.SyntaxTree.FilePath);
        if (!pins.TryGetValue(path, out string? pin) || !IsSha256(pin))
            throw Invalid("STA source pin is absent.");
        var statements = block.Operations;
        var same = SymbolEqualityComparer.Default;
        // Only declarations dominating the entire straight-line transition.
        // No local-to-local chains, conversions, ref bindings or alternate owners.
        ILocalSymbol? memoryAlias = null, registersAlias = null;
        IParameterReferenceOperation? memorySource = null;
        IPropertyReferenceOperation? registersSource = null;
        bool BindReceiver(IOperation statement)
        {
            if (statement is not IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None } receiver, Initializer.Value: { } initializer }] }] } ||
                receiver.Type.TypeKind != TypeKind.Class || !same.Equals(receiver.Type, initializer.Type))
                return false;
            if (memoryAlias is null && initializer is IParameterReferenceOperation parameter &&
                same.Equals(parameter.Parameter, method.Parameters[0]))
                (memoryAlias, memorySource) = (receiver, parameter);
            else if (registersAlias is null && initializer is IPropertyReferenceOperation
                { Property.Name: "Registers", Instance: IParameterReferenceOperation owner } property &&
                same.Equals(owner.Parameter, method.Parameters[1]))
                (registersAlias, registersSource) = (receiver, property);
            else throw Invalid("STA receiver must alias the original memory or CPU registers.");
            return true;
        }
        int first = 0;
        while (first < Math.Min(2, statements.Length) && BindReceiver(statements[first])) first++;
        IOperation? ResolveMemory(IOperation? value) =>
            value is ILocalReferenceOperation local && same.Equals(local.Local, memoryAlias) ? memorySource : value;
        if (statements.Length is < 4 or > 8 || statements.Length - first < 4 ||
            statements[first] is not IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_UInt16 } address,
                    Initializer.Value: IInvocationOperation immediateCall }] }] } ||
            immediateCall.TargetMethod.GetDocumentationCommentId() != immediateId ||
            immediateCall.Type?.SpecialType != SpecialType.System_UInt16 ||
            statements[^3] is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation
                { IsRef: false, Target: IPropertyReferenceOperation { Property.IsIndexer: true } index } store } ||
            statements[^2] is not IExpressionStatementOperation { Operation: ICompoundAssignmentOperation update } ||
            statements[^1] is not IReturnOperation { ReturnedValue.ConstantValue: { HasValue: true, Value: 13 } } result)
            throw Invalid("STA requires one immediate read, an ordered byte store, a PC update and return 13.");
        IMethodSymbol immediate = immediateCall.TargetMethod;
        var receiverSource = immediateCall.Instance;
        if (registersAlias is not null)
        {
            if (receiverSource is not ILocalReferenceOperation local || !same.Equals(local.Local, registersAlias))
                throw Invalid("STA must read the immediate through its bound register alias.");
            receiverSource = registersSource;
        }
        if (immediateCall.IsVirtual)
            throw Invalid($"CWID031 at {immediateCall.Syntax.Span}: virtual STA receiver dispatch is unresolved.");
        if (!SymbolEqualityComparer.Default.Equals(immediate.ContainingAssembly, compilation.Assembly) ||
            immediate.IsStatic || immediate.DeclaringSyntaxReferences.Length != 1 ||
            immediate.Parameters is not [{ RefKind: RefKind.None } formal] ||
            immediateCall.Arguments is not [{ ArgumentKind: ArgumentKind.Explicit } argument] ||
            !same.Equals(argument.Parameter, formal) ||
            ResolveMemory(argument.Value) is not IParameterReferenceOperation memoryArg ||
            !same.Equals(memoryArg.Parameter, method.Parameters[0]) ||
            receiverSource is not IPropertyReferenceOperation { Property.Name: "Registers",
                Instance: IParameterReferenceOperation { Parameter.Ordinal: 1 } cpu })
            throw Invalid("STA immediate call does not bind the exact CPU receiver and memory argument.");
        IPropertySymbol registers = ((IPropertyReferenceOperation)receiverSource).Property;
        if (registers.SetMethod is not null || registers.GetMethod is null ||
            !SymbolEqualityComparer.Default.Equals(registers.ContainingType, cpu.Parameter.Type) ||
            !SymbolEqualityComparer.Default.Equals(registers.ContainingAssembly, compilation.Assembly) ||
            registers.DeclaringSyntaxReferences is not [var getterSite] ||
            !SyntaxFactory.AreEquivalent(getterSite.GetSyntax(token), SyntaxFactory.ParseMemberDeclaration("public Registers Registers { get; }")) ||
            !pins.TryGetValue(Normalize(getterSite.SyntaxTree.FilePath), out string? registersPin) ||
            !IsSha256(registersPin))
            throw Invalid("Cpu.Registers source or getter is not pinned.");
        // The UInt16 -> Int32 index widening may occur at the copy or at
        // the indexer. No other conversion or intervening effect is allowed.
        static ILocalSymbol? IndexSource(IOperation value) => value switch
        {
            ILocalReferenceOperation local => local.Local,
            IConversionOperation { IsImplicit: true, OperatorMethod: null, Conversion.IsNumeric: true,
                Type.SpecialType: SpecialType.System_Int32,
                Operand: ILocalReferenceOperation { Type.SpecialType: SpecialType.System_UInt16 } source } => source.Local,
            _ => null
        };
        ILocalSymbol? copiedAddress = null, copiedByte = null;
        IOperation byteSource = store.Value;
        // A direct ReadImmediate can precede the receiver declarations. Only
        // the pinned get-only property and original Memory formal are reusable.
        int copyStart = first + 1;
        while (copyStart < statements.Length - 3 && BindReceiver(statements[copyStart])) copyStart++;
        if (registersSource is not null &&
            !same.Equals(registersSource.Property, registers))
            throw Invalid("STA register alias differs from the immediate receiver.");
        for (int i = copyStart; i < statements.Length - 3; i++)
        {
            if (statements[i] is not IVariableDeclarationGroupOperation
                { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None } local, Initializer.Value: { } value }] }] } ||
                !same.Equals(local.Type, value.Type))
                throw Invalid("STA accepts only single by-value local copies.");
            if (copiedAddress is null && same.Equals(IndexSource(value), address))
                copiedAddress = local;
            else if (copiedByte is null && value is IFieldReferenceOperation)
            {
                copiedByte = local;
                byteSource = value;
            }
            else throw Invalid("STA local is not a copy of the immediate address or accumulator.");
        }
        if (ResolveMemory(index.Instance) is not IParameterReferenceOperation storeMemory ||
            !same.Equals(storeMemory.Parameter, method.Parameters[0]) ||
            (memoryAlias is not null && argument.Value is not ILocalReferenceOperation && index.Instance is not ILocalReferenceOperation) ||
            index.Arguments is not [{ Value: { Type.SpecialType: SpecialType.System_Int32 } operand }] ||
            !same.Equals(IndexSource(operand), copiedAddress ?? address) ||
            copiedByte is not null && (store.Value is not ILocalReferenceOperation data || !same.Equals(data.Local, copiedByte)))
            throw Invalid("STA must store the captured byte at the exact zero-extended immediate address.");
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
        if (byteSource is not IFieldReferenceOperation { Field.Name: "A" } accumulator ||
            accumulator.Field.Type.SpecialType != SpecialType.System_Byte || accumulator.Field.IsStatic || accumulator.Field.IsVolatile ||
            !SymbolEqualityComparer.Default.Equals(accumulator.Field.ContainingType, immediate.ContainingType) ||
            !pins.TryGetValue(Normalize(accumulator.Field.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath), out string? cpuPin) ||
            !IsSha256(cpuPin))
            throw Invalid("STA accumulator field is not pinned.");
        if (registersAlias is not null && immediateCall.Instance is not ILocalReferenceOperation &&
            accumulator.Instance is not ILocalReferenceOperation &&
            update.Target is not IFieldReferenceOperation { Instance: ILocalReferenceOperation })
            throw Invalid("STA must consume its register alias in the immediate read, accumulator read or PC update.");
        if (update.OperatorKind != BinaryOperatorKind.Add ||
            update.Value.ConstantValue is not { HasValue: true, Value: 3 } ||
            update.Target is not IFieldReferenceOperation { Field.Name: "ProgramCounter", Field.IsVolatile: false } pc ||
            !SymbolEqualityComparer.Default.Equals(pc.Field.ContainingType, immediate.ContainingType) ||
            update.Target.Type?.SpecialType != SpecialType.System_UInt16 ||
            update.InConversion.IsUserDefined || update.OutConversion.IsUserDefined ||
            update.IsChecked || update.IsLifted || update.OperatorMethod is not null)
            throw Invalid("STA PC update must use the exact unchecked UInt16 addition.");
        CoreIdentityAdmission identity = CoreObjectIdentityAnalyzer.RequireStaIdentity(compilation, method, registers, accumulator, pc,
            memoryArg, storeMemory, token, registersAlias);
        string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("|", new[] { pin, registersPin, memoryPin, cpuPin }.Select(value => value.ToLowerInvariant())))));

        // Keep the canonical direct-store origin for existing pinned BIR. Only
        // a separate A initializer introduces a distinct source location.
        return (immediate, store, update, result, digest, identity, backing, copiedByte is null ? store : accumulator,
            storeMemory.Parameter);
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
