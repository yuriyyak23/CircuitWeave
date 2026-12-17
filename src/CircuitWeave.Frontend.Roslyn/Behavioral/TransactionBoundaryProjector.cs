using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Projects a source-admitted transaction into the common typed CFG.</summary>
internal static class TransactionBoundaryProjector
{
    internal static BehavioralFunctionBoundary Build(TransactionFsmBir bir, IMethodSymbol method,
        CancellationToken ct, IReadOnlyDictionary<IMethodSymbol, IOperation> helpers, TransactionLocalReceivers receivers)
    {
        string BlockId(int ordinal) => ordinal == bir.Entry ? "entry" : $"b{ordinal.ToString(CultureInfo.InvariantCulture)}";
        var predecessors = bir.Blocks.ToDictionary(b => b.Ordinal, _ => new SortedSet<int>());
        foreach (var block in bir.Blocks)
        {
            if (block.OnTrue is int yes) predecessors[yes].Add(block.Ordinal);
            if (block.OnFalse is int no) predecessors[no].Add(block.Ordinal);
        }
        if (predecessors[bir.Entry].Count != 0)
            throw new InvalidDataException("The transaction preheader must have no executable predecessors.");

        ILocalSymbol[] locals = bir.Blocks.SelectMany(block => block.Operations.Concat(
                block.BranchValue is { } value ? [value] : Array.Empty<IOperation>()))
            .SelectMany(op => op.DescendantsAndSelf()).Select(op => op switch
            {
                ILocalReferenceOperation use => use.Local,
                IVariableDeclaratorOperation declaration => declaration.Symbol,
                _ => null
            }).OfType<ILocalSymbol>().Distinct<ILocalSymbol>(SymbolEqualityComparer.Default)
            .OrderBy(local => local.DeclaringSyntaxReferences.FirstOrDefault()?.Span.Start ?? int.MaxValue)
            .ToArray();
        BehavioralScalarType LocalType(ILocalSymbol local) =>
            Scalar(receivers.Fields.TryGetValue(local, out var field) ? field.Type : local.Type);
        var captureTypes = new Dictionary<CaptureId, BehavioralScalarType>();
        var captureOrder = new List<CaptureId>();
        var captureDefinitions = bir.Blocks.ToDictionary(block => block.Ordinal, _ => new HashSet<CaptureId>());
        foreach (var block in bir.Blocks)
        foreach (var capture in block.Operations.SelectMany(op => op.DescendantsAndSelf()).OfType<IFlowCaptureOperation>())
        {
            var type = Scalar(capture.Value.Type);
            if (captureTypes.TryAdd(capture.Id, type)) captureOrder.Add(capture.Id);
            else if (captureTypes[capture.Id] != type)
                throw new InvalidDataException("Transaction capture definitions disagree about their type.");
            captureDefinitions[block.Ordinal].Add(capture.Id);
        }
        // A capture is an incoming SSA value only if every path defines it.
        // Start from the top of the must-definition lattice, with entry empty.
        var captureInputs = bir.Blocks.ToDictionary(block => block.Ordinal, block =>
            block.Ordinal == bir.Entry ? new HashSet<CaptureId>() : captureOrder.ToHashSet());
        bool changed;
        do
        {
            ct.ThrowIfCancellationRequested();
            changed = false;
            foreach (var block in bir.Blocks.Where(block => block.Ordinal != bir.Entry))
            {
                var input = captureInputs[block.Ordinal];
                int previousCount = input.Count;
                foreach (int pred in predecessors[block.Ordinal])
                    input.RemoveWhere(id => !captureInputs[pred].Contains(id) && !captureDefinitions[pred].Contains(id));
                changed |= input.Count != previousCount;
            }
        } while (changed);
        string CapturePhi(int ordinal, int capture) => $"capture_{BlockId(ordinal)}_{capture}";
        string Phi(int ordinal, int local) => $"phi_{BlockId(ordinal)}_{local}";
        var parameters = method.Parameters.Where(p => !bir.Regions.Any(r =>
            SymbolEqualityComparer.Default.Equals(r.Parameter, p))).ToArray();
        var ordinals = new Dictionary<IParameterSymbol, int>(SymbolEqualityComparer.Default);
        for (int i = 0; i < parameters.Length; i++) ordinals.Add(parameters[i], i);
        var blocks = new List<BehavioralFunctionBodyBlock>();
        var selectors = new List<BehavioralFunctionResultSelector>();
        var exits = new Dictionary<int, string[]>();
        var captureExits = new Dictionary<int, Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>>();
        var memory = new TransactionBoundaryMemoryProjection(bir);
        int nextValue = 0, expansions = 0;
        void ChargeHelper()
        {
            if (++expansions > 256) throw new InvalidDataException("Cyclic helper expansion budget exceeded.");
        }
        string Fresh() => "tx_v" + (nextValue++).ToString(CultureInfo.InvariantCulture);

        foreach (var block in bir.Blocks)
        {
            ct.ThrowIfCancellationRequested();
            string id = BlockId(block.Ordinal);
            memory.Begin(id);
            var instructions = new List<BehavioralInstruction>();
            var values = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            var arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            var captures = new Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>();
            for (int i = 0; i < captureOrder.Count; i++)
                if (captureInputs[block.Ordinal].Contains(captureOrder[i]))
                    captures.Add(captureOrder[i], (CapturePhi(block.Ordinal, i), captureTypes[captureOrder[i]]));
            int order = 0;
            var location = method.DeclaringSyntaxReferences.Single().GetSyntax(ct);
            var source = new BehavioralOrigin(location.SyntaxTree.FilePath, location.SpanStart, location.Span.Length);
            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? bits, int? ordinal, BehavioralConversionKind? conversion)
            {
                string result = Fresh();
                if (opcode == BehavioralOpcode.Argument && operation is IParameterReferenceOperation parameter)
                    ordinal = ordinals[parameter.Parameter];
                instructions.Add(new(result, opcode, Array.AsReadOnly(operands.ToArray()), type, bits,
                    new(operation.Syntax.SyntaxTree.FilePath, operation.Syntax.SpanStart, operation.Syntax.Span.Length),
                    ordinal, conversion) { EffectOrder = order++ });
                return result;
            }
            for (int i = 0; i < locals.Length; i++)
            {
                string value = Phi(block.Ordinal, i);
                if (block.Ordinal == bir.Entry)
                {
                    value = Fresh();
                    instructions.Add(new(value, BehavioralOpcode.Constant, [], LocalType(locals[i]),
                        BigInteger.Zero, source) { EffectOrder = order++ });
                }
                values.Add(locals[i], value);
            }

            BehavioralScalarExpressionLowerer? lowerer = null;
            string Lower(IOperation operation) => lowerer!.Lower(operation);
            string Address(IArrayElementReferenceOperation array) => array.Indices is [var index]
                ? Lower(index) : throw new InvalidDataException("Transaction memory requires one index.");
            string Read(IArrayElementReferenceOperation array)
            {
                string index = Address(array), result = Fresh();
                memory.Read(array, index, result, order++);
                return result;
            }
            lowerer = new(Emit, values, arguments, ct, captures, helpers, chargeExpansion: ChargeHelper,
                stateValues: op => op is IFieldReferenceOperation { Instance: ILocalReferenceOperation receiver } field &&
                    receivers.IsField(field) ? values[receiver.Local] : null, loadMemory: Read);

            void Statement(IOperation operation)
            {
                ct.ThrowIfCancellationRequested();
                switch (operation)
                {
                    case IExpressionStatementOperation statement:
                        Statement(statement.Operation);
                        break;
                    case ISimpleAssignmentOperation { IsImplicit: true, Target: ILocalReferenceOperation created,
                        Value: IObjectCreationOperation } when receivers.Fields.ContainsKey(created.Local):
                        values[created.Local] = Emit(BehavioralOpcode.Constant, [], LocalType(created.Local),
                            operation, BigInteger.Zero, null, null);
                        break;
                    case IInvocationOperation { Instance: ILocalReferenceOperation receiver } call when receivers.IsUpdate(call):
                    {
                        ChargeHelper();
                        var actuals = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
                        foreach (var actual in call.Arguments.OrderBy(a => a.Syntax.SpanStart))
                            actuals.Add(actual.Parameter!, Lower(actual.Value));
                        string prior = values[receiver.Local];
                        var rhs = new BehavioralScalarExpressionLowerer(Emit, new(SymbolEqualityComparer.Default),
                            actuals, ct, expansionDepth: 1, stateValues: op =>
                                op is IFieldReferenceOperation f && SymbolEqualityComparer.Default.Equals(
                                    f.Field, receivers.Fields[receiver.Local]) ? prior : null);
                        values[receiver.Local] = rhs.Lower(receivers.Updates[call.TargetMethod]);
                        break;
                    }
                    case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation target } assign:
                        values[target.Local] = Lower(assign.Value);
                        break;
                    case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation array } store:
                        string index = Address(array), value = Lower(store.Value);
                        memory.Write(array, index, value, order++);
                        break;
                    case IIncrementOrDecrementOperation { Kind: OperationKind.Increment, IsChecked: false,
                        OperatorMethod: null, Target: ILocalReferenceOperation target }:
                        var type = Scalar(target.Local.Type);
                        string one = Emit(BehavioralOpcode.Constant, [], type, operation, BigInteger.One, null, null);
                        values[target.Local] = Emit(BehavioralOpcode.Add, [values[target.Local], one], type,
                            operation, null, null, null);
                        break;
                    case IVariableDeclaratorOperation { Initializer.Value: { } initializer } declaration:
                        values[declaration.Symbol] = Lower(initializer);
                        break;
                    case IVariableDeclarationGroupOperation or IVariableDeclarationOperation:
                        foreach (var child in operation.ChildOperations) Statement(child);
                        break;
                    case IFlowCaptureOperation capture:
                        captures[capture.Id] = (Lower(capture.Value), Scalar(capture.Value.Type));
                        break;
                    default:
                        throw new InvalidDataException($"Unsupported transaction operation {operation.Kind}.");
                }
            }
            foreach (var operation in block.Operations) Statement(operation);

            string? branch = block.BranchValue is { } branchValue ? Lower(branchValue) : null;
            var frozen = instructions.AsReadOnly();
            if (block.IsReturn && branch is not null)
            {
                selectors.Add(new(0, id, branch));
                blocks.Add(new(id, frozen, BehavioralTerminatorKind.Return, null, null, null, [branch]));
            }
            else if (block.OnTrue is int yes && block.OnFalse is int no && branch is not null)
                blocks.Add(new(id, frozen, BehavioralTerminatorKind.ConditionalBranch, branch, BlockId(yes), BlockId(no), []));
            else if (block.OnTrue is int next && block.OnFalse is null && branch is null)
                blocks.Add(new(id, frozen, BehavioralTerminatorKind.Branch, null, BlockId(next), null, []));
            else
                throw new InvalidDataException("Invalid transaction terminator.");
            memory.End();
            captureExits.Add(block.Ordinal, captures);
            exits.Add(block.Ordinal, locals.Select(local => values[local]).ToArray());
        }

        var blockArguments = new List<BehavioralBlockArgument>();
        foreach (var block in bir.Blocks.Where(block => block.Ordinal != bir.Entry))
            for (int i = 0; i < locals.Length; i++)
                blockArguments.Add(new(Phi(block.Ordinal, i), BlockId(block.Ordinal), LocalType(locals[i]),
                    new ReadOnlyDictionary<string, string>(predecessors[block.Ordinal].ToDictionary(
                        BlockId, pred => exits[pred][i], StringComparer.Ordinal))));

        foreach (var block in bir.Blocks.Where(block => block.Ordinal != bir.Entry))
            for (int i = 0; i < captureOrder.Count; i++)
            {
                CaptureId capture = captureOrder[i];
                if (!captureInputs[block.Ordinal].Contains(capture)) continue;
                blockArguments.Add(new(CapturePhi(block.Ordinal, i), BlockId(block.Ordinal), captureTypes[capture],
                    new ReadOnlyDictionary<string, string>(predecessors[block.Ordinal].ToDictionary(
                        BlockId, pred => captureExits[pred][capture].Value, StringComparer.Ordinal))));
            }
        var syntax = method.DeclaringSyntaxReferences.Single().GetSyntax(ct);
        string semanticSha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            syntax.SyntaxTree.GetText(ct).ToString())));
        return memory.Attach(new BehavioralFunctionBoundary(
            method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticSha,
            Array.AsReadOnly(parameters.Select((p, i) => new BehavioralFunctionParameter(i, Scalar(p.Type))).ToArray()),
            [new(0, "return", Scalar(method.ReturnType))], selectors.AsReadOnly(),
            new("entry", blocks.AsReadOnly(), blockArguments.AsReadOnly(), BehavioralFunctionEffectStatus.ExplicitStateTransition)));
    }

    private static BehavioralScalarType Scalar(ITypeSymbol? type) =>
        RoslynBehavioralScalarBuilder.ScalarType(type) ??
            throw new InvalidDataException("Transaction value is not a built-in scalar.");
}
