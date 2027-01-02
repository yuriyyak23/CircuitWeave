using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Read-only BIR experiment for exact-owned pure scalar straight-line methods.</summary>
internal sealed class RoslynBehavioralScalarBuilder(int maxInstructions = 256, int maxParameters = 16)
{
    public BehavioralIrResult Build(Compilation compilation, IMethodSymbol method,
        CancellationToken cancellationToken = default) => Build(compilation, method, cancellationToken, null);

    internal BehavioralIrResult Build(Compilation compilation, IMethodSymbol method,
        CancellationToken cancellationToken, IReadOnlyDictionary<IMethodSymbol, IOperation>? ownedExpressions)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        if (maxInstructions is < 1 or > 4096 || maxParameters is < 0 or > 64)
            return BehavioralIrResult.Refuse("BIR0001", "Configured graph bounds are outside the hard limits.");
        if (method.IsStatic is false || method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.Parameters.Length > maxParameters ||
            method.Parameters.Any(p => p.RefKind != RefKind.None || ScalarType(p.Type) is null) ||
            ScalarType(method.ReturnType) is not { } returnType || method.DeclaringSyntaxReferences.Length != 1)
            return BehavioralIrResult.Refuse("BIR0002", "Method signature is outside the pure scalar experiment profile.");

        cancellationToken.ThrowIfCancellationRequested();
        SyntaxNode declaration;
        try { declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return BehavioralIrResult.Refuse("BIR0003", "Exact method declaration could not be read."); }
        if (declaration is not MethodDeclarationSyntax methodSyntax ||
            !SymbolEqualityComparer.Default.Equals(
                compilation.GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(methodSyntax, cancellationToken), method))
            return BehavioralIrResult.Refuse("BIR0003", "Declaration does not resolve to the exact supplied method symbol.");
        IOperation? root = compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration, cancellationToken);
        if (root is not IMethodBodyOperation methodBody || methodBody.Syntax.SyntaxTree != declaration.SyntaxTree)
            return BehavioralIrResult.Refuse("BIR0004", "Roslyn did not provide the owned method body operation.");

        string source = declaration.SyntaxTree.GetText(cancellationToken).ToString();
        string semanticTextHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
        List<BehavioralInstruction> instructions = new List<BehavioralInstruction>();
        Dictionary<ILocalSymbol, string> locals = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
        Dictionary<IParameterSymbol, string> arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
        string Fresh() => "v" + instructions.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        BehavioralOrigin Origin(IOperation op) => new(op.Syntax.SyntaxTree.FilePath ?? "", op.Syntax.SpanStart, op.Syntax.Span.Length);
        BehavioralIrResult Refuse(string why) => BehavioralIrResult.Refuse("BIR0005", why);

        string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
            IOperation origin, BigInteger? constant = null, int? argumentOrdinal = null,
            BehavioralConversionKind? conversionKind = null)
        {
            if (instructions.Count >= maxInstructions) throw new BehavioralRefusalException("Instruction budget exceeded.");
            string id = Fresh();
            instructions.Add(new(id, opcode, operands, type, constant, Origin(origin), argumentOrdinal, conversionKind));
            return id;
        }
        string EmitRom(string address, BehavioralScalarType type, IOperation operation, ImmutableArray<BigInteger> words)
        {
            string value = Emit(BehavioralOpcode.RomRead, [address], type, operation);
            instructions[^1] = instructions[^1] with { RomWords = words };
            return value;
        }
        int remainingExpansions = maxInstructions;
        void ChargeExpansion()
        {
            if (--remainingExpansions < 0)
                throw new BehavioralExpressionRefusalException("Owned helper expansion exceeded the function budget.");
        }
        BehavioralScalarExpressionLowerer expressionLowerer = new BehavioralScalarExpressionLowerer(Emit, locals, arguments,
            cancellationToken, ownedExpressions: ownedExpressions, chargeExpansion: ChargeExpansion, emitRom: EmitRom,
            sourceScalarBody: true);
        string Lower(IOperation operation) => expressionLowerer.Lower(operation);

        try
        {
            IBlockOperation? block = methodBody.BlockBody;
            IOperation? expression = methodBody.ExpressionBody;
            string? returned = null;
            if (RoslynScalarOperationFacts.TryGetScalarTupleLocalCopy(methodBody, method, out var tuple))
            {
                var shape = tuple!;
                // Exact owned tuple fields are scalar bindings. Read both RHS
                // lanes from the old value map before publishing either update.
                var bindings = new Dictionary<ILocalSymbol, (string First, string Second)>(SymbolEqualityComparer.Default);
                var initial = (First: Lower(shape.Initializer.Elements[0]), Second: Lower(shape.Initializer.Elements[1]));
                bindings.Add(shape.Original, initial);
                bindings.Add(shape.Copy, initial);
                string ReadLane(IOperation value)
                {
                    if (value is IFieldReferenceOperation { Instance: ILocalReferenceOperation local } field &&
                        bindings.TryGetValue(local.Local, out var pair))
                        return field.Field.Name == "Item1" ? pair.First : pair.Second;
                    return Lower(value);
                }
                foreach (var update in shape.Updates)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var replacement = update.Replacement is { } literal
                        ? (First: ReadLane(literal.Elements[0]), Second: ReadLane(literal.Elements[1]))
                        : bindings[((ILocalReferenceOperation)update.AssignmentValue).Local];
                    bindings[update.Target] = replacement;
                }
                returned = ReadLane(shape.ReturnedField);
            }
            else if (block is null)
            {
                if (expression is null) return BehavioralIrResult.Refuse("BIR0005", "Method has no supported body.");
                returned = expression is IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } expressionValue }] }
                    ? Lower(expressionValue) : Lower(expression);
            }
            else
            {
                for (int index = 0; index < block.Operations.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var statement = block.Operations[index];
                    switch (statement)
                    {
                        case IVariableDeclarationGroupOperation declarations when returned is null:
                            foreach (IVariableDeclaratorOperation declarator in declarations.Declarations.SelectMany(d => d.Declarators))
                                expressionLowerer.DeclareLocal(declarator, method);
                            break;
                        case ILocalFunctionOperation localFunction when
                            ImmediateStaticDelegate.IsOwnedLocalDeclaration(localFunction, block, cancellationToken):
                            // Local declarations are checked by the owned helper
                            // closure and do not emit instructions in the caller.
                            break;
                        case IBlockOperation scope when returned is null &&
                            (index == block.Operations.Length - 1 || OwnedScalarExpressions.IsScopedReturnGuard(scope)):
                            returned = expressionLowerer.LowerReturnChoice(block, index, method);
                            index = block.Operations.Length - 1;
                            break;
                        case IBlockOperation lexical when returned is null:
                            expressionLowerer.LowerLocalScope(lexical, method);
                            break;
                        case ISwitchOperation returning when returned is null && OwnedScalarExpressions.HasSwitchReturn(returning):
                            returned = expressionLowerer.LowerReturnChoice(block, index, method);
                            index = block.Operations.Length - 1;
                            break;
                        case ISwitchOperation selection when returned is null:
                            expressionLowerer.LowerLocalSwitch(selection, method);
                            break;
                        case IConditionalOperation terminal when returned is null &&
                            (index == block.Operations.Length - 1 || OwnedScalarExpressions.IsReturnGuard(terminal)):
                            returned = expressionLowerer.LowerReturnChoice(block, index, method);
                            index = block.Operations.Length - 1;
                            break;
                        case IConditionalOperation branch when returned is null:
                            expressionLowerer.LowerLocalChoice(branch, method);
                            break;
                        case IExpressionStatementOperation update when returned is null:
                            expressionLowerer.LowerLocalUpdate(update.Operation);
                            break;
                        case IReturnOperation { ReturnedValue: { } value } when returned is null:
                            returned = Lower(value);
                            break;
                        default:
                            throw new BehavioralRefusalException("Control flow, effects, and statements after return are outside this straight-line slice.");
                    }
                    if (instructions.Count > maxInstructions) throw new BehavioralRefusalException("Instruction budget exceeded.");
                }
            }
            if (returned is null) return BehavioralIrResult.Refuse("BIR0005", "Method does not have one scalar return value.");
            if (!new BehavioralScalarIrValidator(maxInstructions).Validate(instructions, returnType, returned, out string? reason))
                return BehavioralIrResult.Refuse("BIR0006", reason ?? "BIR validation failed.");
            if (!ArgumentsMatchSignature(instructions, method.Parameters.Select(p => ScalarType(p.Type)!).ToArray()))
                return BehavioralIrResult.Refuse("BIR0006", "Argument nodes do not match the exact method signature.");
            string exactSymbol = method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return new(new(exactSymbol, semanticTextHash, method.Parameters.Select(p => ScalarType(p.Type)!).ToArray(), returnType,
                instructions.ToArray(), returned, 1, instructions.Count), null, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException ex) { return Refuse(ex.Message); }
        catch (BehavioralRefusalException ex) { return Refuse(ex.Message); }
        catch (Exception ex) when (ex is not OutOfMemoryException && ex is not StackOverflowException)
        { return BehavioralIrResult.Refuse("BIR0007", "Unexpected lowering failure was rejected."); }
    }

    private static bool ArgumentsMatchSignature(IReadOnlyList<BehavioralInstruction> instructions,
        IReadOnlyList<BehavioralScalarType> parameters)
    {
        HashSet<int> seen = new HashSet<int>();
        foreach (BehavioralInstruction argument in instructions.Where(i => i.Opcode == BehavioralOpcode.Argument))
        {
            if (argument.ArgumentOrdinal is not int ordinal || ordinal < 0 || ordinal >= parameters.Count ||
                argument.Type != parameters[ordinal] || !seen.Add(ordinal)) return false;
        }
        return true;
    }

    internal static BehavioralScalarType? ScalarType(ITypeSymbol? type)
    {
        if (type is null) return null;
        (int Width, bool Signed, bool Bool)? shape = type.SpecialType switch
        {
            SpecialType.System_Boolean => (1, false, true),
            SpecialType.System_SByte => (8, true, false), SpecialType.System_Byte => (8, false, false),
            SpecialType.System_Int16 => (16, true, false), SpecialType.System_UInt16 => (16, false, false),
            SpecialType.System_Char => (16, false, false),
            SpecialType.System_Int32 => (32, true, false), SpecialType.System_UInt32 => (32, false, false),
            SpecialType.System_Int64 => (64, true, false), SpecialType.System_UInt64 => (64, false, false),
            _ => null
        };
        return shape is { } s ? new(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), s.Width, s.Signed, s.Bool) : null;
    }

    private sealed class BehavioralRefusalException(string message) : Exception(message);
}
