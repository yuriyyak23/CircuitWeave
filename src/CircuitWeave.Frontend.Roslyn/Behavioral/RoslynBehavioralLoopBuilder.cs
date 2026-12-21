using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Translates previously recognized scalar recurrences into ordinary acyclic BIR.</summary>
internal sealed class RoslynBehavioralLoopBuilder(int maxInstructions = 256, int maxParameters = 16)
{
    /// <summary>Statically unrolls the exact bounded scalar loop shapes proven by RoslynScalarOperationFacts.</summary>
    internal BehavioralFunctionBoundaryBuildResult BuildBoundedScalarForLoop(Compilation compilation,
        IMethodSymbol method, IReadOnlyDictionary<IMethodSymbol, IOperation>? ownedExpressions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        BehavioralFunctionBoundaryBuildResult Refuse(string reason) =>
            BehavioralFunctionBoundaryBuildResult.Refuse("BIRLOOP0001", reason);
        if (maxInstructions is < 1 or > 4096 || maxParameters is < 0 or > 64 ||
            method.IsStatic is false || method.IsGenericMethod || method.IsAsync || method.IsAbstract ||
            method.IsVirtual || method.IsOverride || method.Parameters.Length > maxParameters ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is not { } returnType ||
            method.DeclaringSyntaxReferences.Length != 1)
            return Refuse("Loop method signature is outside the bounded scalar profile.");

        SyntaxNode candidateSyntax = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
        IOperation? candidateBody = candidateSyntax is MethodDeclarationSyntax candidateDeclaration &&
            candidateDeclaration.Body is not null
                ? compilation.GetSemanticModel(candidateSyntax.SyntaxTree).GetOperation(candidateDeclaration.Body,
                    cancellationToken)
                : null;
        bool single = RoslynScalarOperationFacts.TryGetBoundedScalarForLoop(candidateBody,
            method.ReturnType, out ILocalSymbol? accumulator, out IOperation? accumulatorInitializer,
            out IForLoopOperation? loop, out ILocalSymbol? induction,
            out IIncrementOrDecrementOperation? increment, out ISimpleAssignmentOperation? update,
            out int iterationCount);
        bool two = false;
        ILocalSymbol? firstAccumulator = null, secondAccumulator = null, twoInduction = null;
        IOperation? firstInitializer = null, secondInitializer = null, returnedValue = null;
        IForLoopOperation? twoLoop = null;
        IIncrementOrDecrementOperation? twoIncrement = null;
        ISimpleAssignmentOperation? firstUpdate = null, secondUpdate = null;
        int twoIterationCount = 0;
        if (!single)
            two = RoslynScalarOperationFacts.TryGetBoundedScalarForLoopWithTwoRecurrences(candidateBody,
                method.ReturnType, out firstAccumulator, out firstInitializer,
                out secondAccumulator, out secondInitializer, out returnedValue,
                out twoLoop, out twoInduction, out twoIncrement,
                out firstUpdate, out secondUpdate, out twoIterationCount);
        if (!single && !two)
            return Refuse("Only source shapes with a statically proven ascending or descending bound are supported.");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode syntax = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (syntax is not MethodDeclarationSyntax methodSyntax ||
                !SymbolEqualityComparer.Default.Equals(
                    compilation.GetSemanticModel(syntax.SyntaxTree).GetDeclaredSymbol(methodSyntax, cancellationToken), method))
                return Refuse("Loop declaration does not resolve to the exact supplied method symbol.");
            string source = syntax.SyntaxTree.GetText(cancellationToken).ToString();
            string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
            List<BehavioralInstruction> instructions = new List<BehavioralInstruction>();
            Dictionary<ILocalSymbol, string> locals = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            Dictionary<IParameterSymbol, string> arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            int expansionCount = 0;
            HashSet<string> ports = method.Parameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            string Fresh()
            {
                string id = "v" + instructions.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                while (ports.Contains(id)) id = "_" + id;
                return id;
            }
            BehavioralOrigin Origin(IOperation operation) => new(operation.Syntax.SyntaxTree.FilePath ?? "",
                operation.Syntax.SpanStart, operation.Syntax.Span.Length);
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation origin, BigInteger? constant = null, int? argumentOrdinal = null,
                BehavioralConversionKind? conversionKind = null)
            {
                if (instructions.Count >= maxInstructions)
                    throw new BehavioralExpressionRefusalException("Unrolled loop exceeds the BIR instruction budget.");
                instructions.Add(new(Fresh(), opcode, operands, type, constant, Origin(origin),
                    argumentOrdinal, conversionKind));
                return instructions[^1].Result;
            }
            void ChargeExpansion()
            {
                if (++expansionCount > maxInstructions)
                    throw new BehavioralExpressionRefusalException("Unrolled loop helper expansion exceeds the BIR budget.");
            }
            BehavioralScalarExpressionLowerer lowerer = new BehavioralScalarExpressionLowerer(Emit, locals, arguments, cancellationToken,
                ownedExpressions: ownedExpressions, chargeExpansion: ChargeExpansion);
            string Lower(IOperation operation) => lowerer.Lower(operation);
            string Constant(int value, ILocalSymbol inductionLocal, IOperation origin)
            {
                BehavioralScalarType type = RoslynBehavioralScalarBuilder.ScalarType(inductionLocal.Type)!;
                BigInteger bits = new BigInteger(value) & ((BigInteger.One << type.Width) - BigInteger.One);
                return Emit(BehavioralOpcode.Constant, [], type, origin, bits);
            }

            if (single)
            {
                locals.Add(accumulator!, Lower(accumulatorInitializer!));
                for (int iteration = 0; iteration < iterationCount; iteration++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Dictionary<ILocalSymbol, string> values = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default)
                    {
                        [induction!] = Constant(increment!.Kind == OperationKind.Decrement
                            ? iterationCount - iteration : iteration, induction!, loop!)
                    };
                    BehavioralScalarExpressionLowerer iterationLowerer = new BehavioralScalarExpressionLowerer(Emit, values, arguments,
                        cancellationToken, ownedExpressions: ownedExpressions, chargeExpansion: ChargeExpansion);
                    locals[accumulator!] = iterationLowerer.Lower(update!.Value);
                }
                string result = locals[accumulator!];
                if (!new BehavioralScalarIrValidator(maxInstructions).Validate(instructions, returnType,
                        result, out string? reason)) return Refuse(reason ?? "Unrolled scalar loop failed BIR validation.");
                BehavioralFunctionBoundary boundary = BehavioralFunctionBoundaryAdapter.FromScalarExpression(new(
                    method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), digest,
                    method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray(),
                    returnType, instructions.ToArray(), result, 1, instructions.Count));
                return new(boundary with { Body = boundary.Body with
                    { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure } }, null, null);
            }

            locals.Add(firstAccumulator!, Lower(firstInitializer!));
            locals.Add(secondAccumulator!, Lower(secondInitializer!));
            for (int iteration = 0; iteration < twoIterationCount; iteration++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Dictionary<ILocalSymbol, string> values = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default)
                {
                    [twoInduction!] = Constant(twoIncrement!.Kind == OperationKind.Decrement
                        ? twoIterationCount - iteration : iteration, twoInduction!, twoLoop!)
                };
                BehavioralScalarExpressionLowerer iterationLowerer = new BehavioralScalarExpressionLowerer(Emit, values, arguments,
                    cancellationToken, ownedExpressions: ownedExpressions, chargeExpansion: ChargeExpansion);
                string firstNext = iterationLowerer.Lower(firstUpdate!.Value);
                locals[firstAccumulator!] = firstNext;
                values[firstAccumulator!] = firstNext;
                string secondNext = iterationLowerer.Lower(secondUpdate!.Value);
                locals[secondAccumulator!] = secondNext;
            }
            string finalValue = new BehavioralScalarExpressionLowerer(Emit,
                new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default), arguments,
                cancellationToken, ownedExpressions: ownedExpressions, chargeExpansion: ChargeExpansion)
                .Lower(returnedValue!);
            if (!new BehavioralScalarIrValidator(maxInstructions).Validate(instructions, returnType,
                    finalValue, out string? twoReason))
                return Refuse(twoReason ?? "Unrolled two-recurrence loop failed BIR validation.");
            BehavioralFunctionBoundary finalBoundary = BehavioralFunctionBoundaryAdapter.FromScalarExpression(new(
                method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), digest,
                method.Parameters.Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray(),
                returnType, instructions.ToArray(), finalValue, 1, instructions.Count));
            return new(finalBoundary with { Body = finalBoundary.Body with
                { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure } }, null, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (BehavioralExpressionRefusalException exception) { return Refuse(exception.Message); }
    }
}
