using System.Collections.Immutable;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Projects an admitted transaction BIR into the shared typed behavioral boundary.</summary>
internal static class TransactionBoundaryProjector
{
    internal static BehavioralFunctionBoundary Build(TransactionFsmBir bir, IMethodSymbol method,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bir);
        ArgumentNullException.ThrowIfNull(method);
        ct.ThrowIfCancellationRequested();
        if (bir.Blocks.IsDefaultOrEmpty || bir.Blocks.Length > 64 || bir.Regions.IsDefaultOrEmpty ||
            bir.Regions.Length > 4 || !bir.Blocks.Any(block => block.Ordinal == bir.Entry))
            throw new InvalidDataException("Transaction BIR is outside the admitted projection bounds.");

        string BlockId(int ordinal) => ordinal == bir.Entry ? "entry" : "b" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var blocksByOrdinal = bir.Blocks.ToDictionary(block => block.Ordinal);
        var successors = bir.Blocks.ToDictionary(block => block.Ordinal, block =>
            new[] { block.OnTrue, block.OnFalse }.Where(target => target.HasValue)
                .Select(target => target!.Value).Distinct().ToArray());
        if (successors.Values.SelectMany(value => value).Any(target => !blocksByOrdinal.ContainsKey(target)))
            throw new InvalidDataException("Transaction BIR has an edge to an unknown block.");
        var predecessors = bir.Blocks.ToDictionary(block => block.Ordinal, _ => new HashSet<int>());
        foreach (var pair in successors)
            foreach (int target in pair.Value) predecessors[target].Add(pair.Key);

        ILocalSymbol[] locals = bir.Blocks.SelectMany(block => block.Operations)
            .SelectMany(Descendants).OfType<ILocalReferenceOperation>().Select(reference => reference.Local)
            .Concat(bir.Blocks.SelectMany(block => block.Operations).SelectMany(Descendants)
                .OfType<IVariableDeclaratorOperation>().Select(declaration => declaration.Symbol))
            .Concat(bir.Blocks.SelectMany(block => block.Operations).SelectMany(Descendants)
                .OfType<IIncrementOrDecrementOperation>().Select(increment => increment.Target)
                .OfType<ILocalReferenceOperation>().Select(reference => reference.Local))
            .Distinct(SymbolEqualityComparer.Default).Cast<ILocalSymbol>()
            .OrderBy(local => local.DeclaringSyntaxReferences.FirstOrDefault()?.Span.Start ?? int.MaxValue).ToArray();
        var localTypes = locals.ToDictionary(local => local, local => Scalar(local.Type), SymbolEqualityComparer.Default);
        var blockArguments = new List<BehavioralBlockArgument>();
        var incomingLocalValues = new Dictionary<(ILocalSymbol Local, int Block), string>();
        var entryInitialValues = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
        int freshLocal = 0;
        foreach (ILocalSymbol local in locals)
        {
            string initial = "local_initial_" + freshLocal++;
            entryInitialValues.Add(local, initial);
            foreach (var block in bir.Blocks)
            {
                string id = "local_phi_" + BlockId(block.Ordinal) + "_" + freshLocal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                incomingLocalValues.Add((local, block.Ordinal), id);
                var incoming = new Dictionary<string, string>(StringComparer.Ordinal);
                if (block.Ordinal == bir.Entry)
                    incoming.Add("$entry", initial);
                foreach (int predecessor in predecessors[block.Ordinal].OrderBy(value => value))
                    incoming.Add(BlockId(predecessor), "local_exit_" + BlockId(predecessor) + "_" + (freshLocal - 1));
                blockArguments.Add(new(id, BlockId(block.Ordinal), localTypes[local], incoming));
            }
        }

        var parameters = method.Parameters.Where(parameter => !bir.Regions.Any(region =>
            SymbolEqualityComparer.Default.Equals(region.Parameter, parameter))).ToArray();
        var parameterMap = parameters.Select((parameter, index) => (parameter, index))
            .ToDictionary(pair => pair.parameter, pair => "arg_" + pair.index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                SymbolEqualityComparer.Default);
        var instructionsByBlock = bir.Blocks.ToDictionary(block => block.Ordinal, _ => new List<BehavioralInstruction>());
        var exitsByBlock = new Dictionary<(ILocalSymbol Local, int Block), string>();
        var memory = new TransactionBoundaryMemoryProjection(bir);
        int nextValue = 0;
        foreach (var block in bir.Blocks.OrderBy(block => block.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            string blockId = BlockId(block.Ordinal);
            memory.Begin(blockId);
            var instructions = instructionsByBlock[block.Ordinal];
            var values = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            foreach (ILocalSymbol local in locals)
                values.Add(local, incomingLocalValues[(local, block.Ordinal)]);
            var arguments = new Dictionary<IParameterSymbol, string>(parameterMap, SymbolEqualityComparer.Default);
            var captures = new Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>();
            int order = 0;
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? constant, int? ordinal, BehavioralConversionKind? conversion)
            {
                string result = "tx_v" + nextValue++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                instructions.Add(new(result, opcode, operands.ToArray(), type, constant,
                    new(operation.Syntax.SyntaxTree.FilePath, operation.Syntax.SpanStart, operation.Syntax.Span.Length),
                    ordinal, conversion) { EffectOrder = order++ });
                return result;
            }
            string Read(IArrayElementReferenceOperation element)
            {
                string index = element.Indices is [var one] ? lowerer!.Lower(one) :
                    throw new InvalidDataException("Transaction memory access must have one index.");
                string result = "tx_memread" + nextValue++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                memory.Read(element, index, result, order++);
                return result;
            }
            var lowerer = new BehavioralScalarExpressionLowerer(Emit, values, arguments, ct, captures,
                loadMemory: Read);
            void Assign(ILocalSymbol local, string value)
            {
                if (Scalar(local.Type) != instructionsType(value, instructions, localTypes, incomingLocalValues, local, block.Ordinal))
                    throw new InvalidDataException("Transaction local assignment changes its scalar type.");
                values[local] = value;
            }
            foreach (IOperation operation in block.Operations)
            {
                ct.ThrowIfCancellationRequested();
                switch (operation)
                {
                    case IExpressionStatementOperation { Operation: ISimpleAssignmentOperation { IsRef: false,
                        Target: ILocalReferenceOperation target } assignment }:
                        Assign(target.Local, lowerer.Lower(assignment.Value));
                        break;
                    case IExpressionStatementOperation { Operation: ISimpleAssignmentOperation { IsRef: false,
                        Target: IArrayElementReferenceOperation element } assignment }:
                    {
                        string index = element.Indices is [var one] ? lowerer.Lower(one) :
                            throw new InvalidDataException("Transaction memory access must have one index.");
                        string value = lowerer.Lower(assignment.Value);
                        memory.Write(element, index, value, order++);
                        break;
                    }
                    case IExpressionStatementOperation { Operation: IIncrementOrDecrementOperation
                        { Kind: OperationKind.Increment, IsChecked: false, OperatorMethod: null,
                            Target: ILocalReferenceOperation target } }:
                        string current = values[target.Local];
                        string oneValue = Emit(BehavioralOpcode.Constant, [], Scalar(target.Type!), operation,
                            BigInteger.One, null, null);
                        Assign(target.Local, Emit(BehavioralOpcode.Add, [current, oneValue], Scalar(target.Type!), operation,
                            null, null, null));
                        break;
                    case IVariableDeclarationGroupOperation or IVariableDeclarationOperation:
                        VisitDeclaration(operation, lowerer, Assign);
                        break;
                    case IFlowCaptureOperation capture:
                        captures.Add(capture.Id, (lowerer.Lower(capture.Value), Scalar(capture.Value.Type!)));
                        break;
                    default:
                        throw new InvalidDataException($"Unsupported transaction operation {operation.Kind}.");
                }
            }
            var blockInstructions = instructions;
            foreach (ILocalSymbol local in locals)
                exitsByBlock.Add((local, block.Ordinal), values[local]);
            // Patch the preallocated phi maps with exact predecessor exit values.
            for (int i = 0; i < blockArguments.Count; i++)
            {
                BehavioralBlockArgument argument = blockArguments[i];
                if (argument.BlockId != blockId) continue;
                ILocalSymbol local = locals.Single(item => incomingLocalValues[(item, block.Ordinal)] == argument.Id);
                var incoming = new Dictionary<string, string>(StringComparer.Ordinal);
                if (block.Ordinal == bir.Entry) incoming.Add("$entry", entryInitialValues[local]);
                foreach (int predecessor in predecessors[block.Ordinal].OrderBy(value => value))
                    incoming.Add(BlockId(predecessor), exitsByBlock.TryGetValue((local, predecessor), out string? exitValue)
                        ? exitValue : "local_exit_" + BlockId(predecessor) + "_" + locals.IndexOf(local));
                blockArguments[i] = argument with { IncomingByPredecessor = incoming };
            }
            memory.End();
        }

        var bodyBlocks = new List<BehavioralFunctionBodyBlock>();
        var selectors = new List<BehavioralFunctionResultSelector>();
        foreach (var block in bir.Blocks.OrderBy(block => block.Ordinal))
        {
            string id = BlockId(block.Ordinal);
            if (block.IsReturn)
            {
                if (block.BranchValue is null) throw new InvalidDataException("Transaction return has no value.");
                string result = lowerReturn(block.Ordinal, block.BranchValue);
                selectors.Add(new(0, id, result));
                bodyBlocks.Add(new(id, instructionsByBlock[block.Ordinal], BehavioralTerminatorKind.Return,
                    null, null, null, [result]));
            }
            else if (block.OnTrue is int yes && block.OnFalse is int no && block.BranchValue is { } condition)
            {
                string predicate = lowerReturn(block.Ordinal, condition);
                bodyBlocks.Add(new(id, instructionsByBlock[block.Ordinal], BehavioralTerminatorKind.ConditionalBranch,
                    predicate, BlockId(yes), BlockId(no), []));
            }
            else if (block.OnTrue is int next && block.OnFalse is null)
                bodyBlocks.Add(new(id, instructionsByBlock[block.Ordinal], BehavioralTerminatorKind.Branch,
                    null, BlockId(next), null, []));
            else throw new InvalidDataException("Transaction block has an unsupported terminator.");
        }
        var boundary = new BehavioralFunctionBoundary(method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            string.Empty,
            Array.AsReadOnly(parameters.Select(parameter => new BehavioralFunctionParameter(parameter.Ordinal,
                Scalar(parameter.Type))).ToArray()),
            Array.AsReadOnly([new BehavioralFunctionResult(0, "return", Scalar(method.ReturnType))]),
            Array.AsReadOnly(selectors.ToArray()),
            new(BlockId(bir.Entry), Array.AsReadOnly(bodyBlocks.ToArray()), Array.AsReadOnly(blockArguments.ToArray()),
                BehavioralFunctionEffectStatus.ExplicitStateTransition));
        return memory.Attach(boundary);

        string lowerReturn(int ordinal, IOperation operation)
        {
            // Return/branch expressions are lowered in a dedicated pass only when the block has no trailing
            // operations. Build() records those values below through the operation cache.
            if (terminatorValues.TryGetValue((ordinal, operation), out string? value)) return value;
            throw new InvalidDataException("Transaction terminator expression was not projected.");
        }
    }

    private static IEnumerable<IOperation> Descendants(IOperation operation)
    {
        yield return operation;
        foreach (IOperation child in operation.ChildOperations)
            foreach (IOperation nested in Descendants(child)) yield return nested;
    }

    private static BehavioralScalarType Scalar(ITypeSymbol type) =>
        RoslynBehavioralScalarBuilder.ScalarType(type) ?? throw new InvalidDataException("Transaction value is not a built-in scalar.");

    private static BehavioralScalarType instructionsType(string value, List<BehavioralInstruction> instructions,
        Dictionary<ILocalSymbol, BehavioralScalarType> localTypes,
        Dictionary<(ILocalSymbol Local, int Block), string> blockValues, ILocalSymbol local, int block)
    {
        if (localTypes.TryGetValue(local, out var type) && blockValues[(local, block)] == value) return type;
        return instructions.LastOrDefault(instruction => instruction.Result == value)?.Type ??
            throw new InvalidDataException("Transaction value type is unavailable.");
    }

    private static void VisitDeclaration(IOperation operation, BehavioralScalarExpressionLowerer lowerer,
        Action<ILocalSymbol, string> assign)
    {
        if (operation is IVariableDeclaratorOperation { Initializer.Value: { } value } declaration)
        {
            assign(declaration.Symbol, lowerer.Lower(value));
            return;
        }
        foreach (IOperation child in operation.ChildOperations) VisitDeclaration(child, lowerer, assign);
    }
}
