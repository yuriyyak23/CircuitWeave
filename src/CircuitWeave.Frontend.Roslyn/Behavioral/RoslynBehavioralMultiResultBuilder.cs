using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Synthetic-only exact-symbol experiment for pure scalar elements of a named tuple return.
/// It does not interpret tuples as hardware by default or change any scalar/production route.
/// </summary>
internal sealed class RoslynBehavioralMultiResultBuilder(int maxInstructions = 256, int maxParameters = 16,
    int maxResults = 16)
{
    public BehavioralMultiResultBuildResult Build(Compilation compilation, IMethodSymbol method,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        if (maxInstructions is < 1 or > 4096 || maxParameters is < 0 or > 64 || maxResults is < 2 or > 64)
            return Refuse("Configured graph bounds are outside the hard limits.");
        if (!method.IsStatic || method.IsGenericMethod || method.IsAsync || method.IsAbstract || method.IsVirtual ||
            method.ReturnsByRef || method.ReturnsByRefReadonly ||
            method.IsOverride || method.Parameters.Length > maxParameters ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            method.ReturnType is not INamedTypeSymbol { IsTupleType: true } tuple ||
            tuple.TupleElements.Length is < 2 || tuple.TupleElements.Length > maxResults ||
            tuple.TupleElements.Any(element => RoslynBehavioralScalarBuilder.ScalarType(element.Type) is null ||
                string.IsNullOrWhiteSpace(element.Name)) ||
            tuple.TupleElements.Select(element => element.Name).Distinct(StringComparer.Ordinal).Count() != tuple.TupleElements.Length ||
            method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Method signature is outside the named-tuple pure multi-result experiment profile.");

        cancellationToken.ThrowIfCancellationRequested();
        SyntaxNode declaration;
        try { declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return Refuse("Exact method declaration could not be read."); }
        if (declaration is not MethodDeclarationSyntax methodSyntax)
            return Refuse("Declaration does not resolve to the exact supplied method symbol.");
        ISymbol? declaredSymbol;
        try
        {
            declaredSymbol = compilation.GetSemanticModel(declaration.SyntaxTree)
                .GetDeclaredSymbol(methodSyntax, cancellationToken);
        }
        catch (ArgumentException)
        {
            return Refuse("Declaration syntax tree is outside the supplied compilation.");
        }
        if (!SymbolEqualityComparer.Default.Equals(declaredSymbol, method))
            return Refuse("Declaration does not resolve to the exact supplied method symbol.");

        if (compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration, cancellationToken)
            is not IMethodBodyOperation methodBody || methodBody.Syntax.SyntaxTree != declaration.SyntaxTree)
            return Refuse("Roslyn did not provide the owned method body operation.");

        IOperation? returned;
        if (methodBody.BlockBody is { } block && block.Operations is [IReturnOperation { ReturnedValue: { } blockValue }])
            returned = blockValue;
        else if (methodBody.BlockBody is null && methodBody.ExpressionBody is { } expression)
            returned = expression;
        else
            return Refuse("Only an expression body or a single-return body is supported.");

        if (returned is IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } expressionValue }] })
            returned = expressionValue;
        while (returned is IConversionOperation { Conversion.IsLifted: false,
            Conversion.IsIdentity: true, OperatorMethod: null } conversion)
            returned = conversion.Operand;
        if (returned is not ITupleOperation tupleOperation || tupleOperation.Elements.Length != tuple.TupleElements.Length)
            return Refuse("The exact tuple return must expose one direct scalar expression per declared result; observed " +
                (returned is null ? "null" : returned.Kind + "/" + returned.GetType().Name + "/" + returned.Syntax.GetType().Name));
        for (int i = 0; i < tupleOperation.Elements.Length; i++)
            if (!SymbolEqualityComparer.Default.Equals(tupleOperation.Elements[i].Type, tuple.TupleElements[i].Type))
                return Refuse("Tuple element operation type differs from its declared result ordinal.");

        string source = declaration.SyntaxTree.GetText(cancellationToken).ToString();
        string semanticTextHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
        List<BehavioralInstruction> instructions = new List<BehavioralInstruction>();
        Dictionary<ILocalSymbol, string> locals = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
        Dictionary<IParameterSymbol, string> arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
        string Fresh() => "v" + instructions.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        BehavioralOrigin Origin(IOperation operation) => new(declaration.SyntaxTree.FilePath ?? "",
            operation.Syntax.SpanStart, operation.Syntax.Span.Length);
        string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
            IOperation origin, BigInteger? constant = null, int? argumentOrdinal = null,
            BehavioralConversionKind? conversionKind = null)
        {
            if (instructions.Count >= maxInstructions) throw new MultiResultRefusalException("Instruction budget exceeded.");
            string id = Fresh();
            instructions.Add(new(id, opcode, operands, type, constant, Origin(origin), argumentOrdinal, conversionKind));
            return id;
        }

        BehavioralScalarExpressionLowerer expressionLowerer = new BehavioralScalarExpressionLowerer(Emit, locals, arguments, cancellationToken);
        try
        {
            List<BehavioralMultiResultOutput> outputs = new List<BehavioralMultiResultOutput>(tuple.TupleElements.Length);
            for (int i = 0; i < tuple.TupleElements.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BehavioralScalarType type = RoslynBehavioralScalarBuilder.ScalarType(tuple.TupleElements[i].Type)!;
                string value = expressionLowerer.Lower(tupleOperation.Elements[i]);
                outputs.Add(new(i, tuple.TupleElements[i].Name, type, value));
            }
            BehavioralScalarType[] parameters = method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray();
            string exactSymbol = method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            BehavioralMultiResultFunction function = new BehavioralMultiResultFunction(exactSymbol, semanticTextHash, parameters,
                instructions.ToArray(), outputs.ToArray());
            if (!new BehavioralMultiResultIrValidator(maxInstructions, maxResults).Validate(function, out string? reason))
                return Refuse(reason ?? "Multi-result graph validation failed.");
            return new(function, null, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException exception) { return Refuse(exception.Message); }
        catch (MultiResultRefusalException exception) { return Refuse(exception.Message); }
        catch (Exception exception) when (exception is not OutOfMemoryException && exception is not StackOverflowException)
        { return BehavioralMultiResultBuildResult.Refuse("BMR0007", "Unexpected lowering failure was rejected."); }

        BehavioralMultiResultBuildResult Refuse(string message) =>
            BehavioralMultiResultBuildResult.Refuse("BMR0001", message);
    }

    private sealed class MultiResultRefusalException(string message) : Exception(message);
}
