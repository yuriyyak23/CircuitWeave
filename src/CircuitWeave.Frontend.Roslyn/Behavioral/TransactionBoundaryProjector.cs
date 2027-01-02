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
    internal static bool IsStandaloneInt32Decrement(IIncrementOrDecrementOperation operation) =>
        operation is { Kind: OperationKind.Decrement, Parent: IExpressionStatementOperation,
            Type.SpecialType: SpecialType.System_Int32, OperatorMethod: null, IsChecked: false, IsLifted: false,
            Target: ILocalReferenceOperation { Type.SpecialType: SpecialType.System_Int32,
                Local: { RefKind: RefKind.None, IsConst: false, Type.SpecialType: SpecialType.System_Int32 } } };

    internal static BehavioralOpcode? LocalUpdate(ICompoundAssignmentOperation operation) =>
        operation.Target is ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } }
            ? WordUpdate(operation) : null;

    // Word shifts never narrow the result. Checked arithmetic still requires
    // a separate non-overflow proof before it can enter this transaction.
    internal static BehavioralOpcode? WordUpdate(ICompoundAssignmentOperation operation)
    {
        if (operation is not { IsLifted: false, OperatorMethod: null,
                InConversion.IsIdentity: true, OutConversion.IsIdentity: true } ||
            operation.Target.Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_UInt32) ||
            !SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type))
            return null;
        if (BehavioralScalarExpressionLowerer.SupportsCompoundShift(operation))
            return UpdateOpcode(operation.OperatorKind);
        if (operation.IsChecked && !RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(operation) ||
            !SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Value.Type) ||
            operation.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                BinaryOperatorKind.UnsignedRightShift)
            return null;
        return UpdateOpcode(operation.OperatorKind);
    }

    internal static BehavioralOpcode? BankUpdate(ICompoundAssignmentOperation update) =>
        update.Target is (IArrayElementReferenceOperation { Indices.Length: 1 } or
            IPropertyReferenceOperation { Arguments.Length: 1 }) &&
        update is { Target.Type.SpecialType: SpecialType.System_Byte, Value.Type.SpecialType: SpecialType.System_Int32,
            IsLifted: false, OperatorMethod: null,
            InConversion: { Exists: true, IsNumeric: true, IsUserDefined: false },
            OutConversion: { Exists: true, IsNumeric: true, IsUserDefined: false } } &&
        (!update.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedNarrowUpdate(update))
            ? UpdateOpcode(update.OperatorKind) : null;

    // C# reads the location before evaluating the RHS, even when a nested
    // invocation writes that same bank. Checked narrowing needs the shared storage-range proof.
    internal static string UpdateByte(ICompoundAssignmentOperation update, BehavioralOpcode opcode,
        string previous, Func<IOperation, string> lower,
        Func<BehavioralOpcode, IReadOnlyList<string>, BehavioralScalarType, IOperation, BigInteger?, int?, BehavioralConversionKind?, string> emit)
    {
        BehavioralScalarType promoted = Scalar(update.Value.Type);
        string left = emit(BehavioralOpcode.Convert, [previous], promoted, update, null, null, BehavioralConversionKind.ZeroExtend);
        string value = emit(opcode, [left, lower(update.Value)], promoted, update, null, null, null);
        return emit(BehavioralOpcode.Convert, [value], Scalar(update.Target.Type), update, null, null, BehavioralConversionKind.Truncate);
    }

    internal static BehavioralOpcode? UpdateOpcode(BinaryOperatorKind kind)
    {
        if (kind == BinaryOperatorKind.UnsignedRightShift)
            return BehavioralOpcode.ShiftRight;
        return BehavioralScalarOperationRules.TryGetBinaryOpcode(kind, out BehavioralOpcode opcode) &&
            opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply or
                BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight or
                BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor
            ? opcode : null;
    }
    internal static BehavioralFunctionBoundary Build(TransactionFsmBir bir, IMethodSymbol method,
        Compilation compilation, CancellationToken ct, IReadOnlyDictionary<IMethodSymbol, IOperation> helpers, TransactionLocalReceivers receivers,
        SortedDictionary<string, string> pinnedSources, IMethodSymbol selectedRoot, IInvocationOperation? forwardedCall,
        IOperation? continuationStart, IReadOnlyDictionary<IInvocationOperation, CopyBounds> copyBounds)
    {
        string BlockId(int ordinal) => ordinal == bir.Entry ? "entry" : $"b{ordinal.ToString(CultureInfo.InvariantCulture)}";
        Dictionary<int, SortedSet<int>> predecessors = bir.Blocks.ToDictionary(b => b.Ordinal, _ => new SortedSet<int>());
        foreach (TransactionBlock block in bir.Blocks)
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
            }).OfType<ILocalSymbol>().Where(local => !receivers.Locations.ContainsKey(local) && !receivers.IsView(local)).Distinct<ILocalSymbol>(SymbolEqualityComparer.Default)
            .OrderBy(local => local.DeclaringSyntaxReferences.FirstOrDefault()?.Span.Start ?? int.MaxValue)
            .ToArray();
        List<TransactionLocalReceivers.Slot> slots = receivers.Slots;
        int total = locals.Length + slots.Count;
        BehavioralScalarType SlotType(int index) =>
            Scalar(index < locals.Length ? locals[index].Type : slots[index - locals.Length].Field.Type);
        List<BehavioralStateTarget> targets = new List<BehavioralStateTarget>();
        List<BehavioralReadState> reads = new List<BehavioralReadState>();
        List<BehavioralStateEffects> commits = new List<BehavioralStateEffects>();
        Dictionary<CaptureId, BehavioralScalarType> captureTypes = new Dictionary<CaptureId, BehavioralScalarType>();
        List<CaptureId> captureOrder = new List<CaptureId>();
        Dictionary<int, HashSet<CaptureId>> captureDefinitions = bir.Blocks.ToDictionary(block => block.Ordinal, _ => new HashSet<CaptureId>());
        foreach (TransactionBlock block in bir.Blocks)
        foreach (IFlowCaptureOperation capture in block.Operations.SelectMany(op => op.DescendantsAndSelf()).OfType<IFlowCaptureOperation>())
        {
            if (receivers.IsArrayCapture(capture)) continue;
            BehavioralScalarType type = Scalar(capture.Value.Type);
            if (captureTypes.TryAdd(capture.Id, type)) captureOrder.Add(capture.Id);
            else if (captureTypes[capture.Id] != type)
                throw new InvalidDataException("Transaction capture definitions disagree about their type.");
            captureDefinitions[block.Ordinal].Add(capture.Id);
        }
        // A capture is an incoming SSA value only if every path defines it.
        // Start from the top of the must-definition lattice, with entry empty.
        Dictionary<int, HashSet<CaptureId>> captureInputs = bir.Blocks.ToDictionary(block => block.Ordinal, block =>
            block.Ordinal == bir.Entry ? new HashSet<CaptureId>() : captureOrder.ToHashSet());
        bool changed;
        do
        {
            ct.ThrowIfCancellationRequested();
            changed = false;
            foreach (TransactionBlock? block in bir.Blocks.Where(block => block.Ordinal != bir.Entry))
            {
                HashSet<CaptureId> input = captureInputs[block.Ordinal];
                int previousCount = input.Count;
                foreach (int pred in predecessors[block.Ordinal])
                    input.RemoveWhere(id => !captureInputs[pred].Contains(id) && !captureDefinitions[pred].Contains(id));
                changed |= input.Count != previousCount;
            }
        } while (changed);
        string CapturePhi(int ordinal, int capture) => $"capture_{BlockId(ordinal)}_{capture}";
        string Phi(int ordinal, int local) => $"phi_{BlockId(ordinal)}_{local}";
        IParameterSymbol[] parameters = method.Parameters.Where(p => !receivers.Locations.ContainsKey(p) && !bir.Regions.Any(r =>
            SymbolEqualityComparer.Default.Equals(r.Parameter, receivers.Canonical(p)))).ToArray();
        Dictionary<IParameterSymbol, int> ordinals = new Dictionary<IParameterSymbol, int>(SymbolEqualityComparer.Default);
        for (int i = 0; i < parameters.Length; i++) ordinals.Add(parameters[i], i);
        if (forwardedCall is not null)
            for (int i = 0; i < parameters.Length; i++)
                ordinals.Add(selectedRoot.Parameters[parameters[i].Ordinal], i);
        List<BehavioralFunctionBodyBlock> blocks = new List<BehavioralFunctionBodyBlock>();
        List<BehavioralFunctionResultSelector> selectors = new List<BehavioralFunctionResultSelector>();
        Dictionary<int, string[]> exits = new Dictionary<int, string[]>();
        Dictionary<int, Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>> captureExits = new Dictionary<int, Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>>();
        TransactionBoundaryMemoryProjection memory = new TransactionBoundaryMemoryProjection(bir, pinnedSources, copyBounds);
        using IDisposable? tailFrame = forwardedCall is null ? null : memory.Invocation.Enter(forwardedCall);
        int nextValue = 0, expansions = 0;
        void ChargeHelper()
        {
            if (++expansions > 256) throw new InvalidDataException("Cyclic helper expansion budget exceeded.");
        }
        string Fresh() => "tx_v" + (nextValue++).ToString(CultureInfo.InvariantCulture);

        foreach (TransactionBlock block in bir.Blocks)
        {
            ct.ThrowIfCancellationRequested();
            string id = BlockId(block.Ordinal);
            memory.Begin(id);
            List<BehavioralInstruction> instructions = new List<BehavioralInstruction>();
            Dictionary<ILocalSymbol, string> values = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            Dictionary<IParameterSymbol, string> arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            Dictionary<CaptureId, (string Value, BehavioralScalarType Type)> captures = new Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>();
            for (int i = 0; i < captureOrder.Count; i++)
                if (captureInputs[block.Ordinal].Contains(captureOrder[i]))
                    captures.Add(captureOrder[i], (CapturePhi(block.Ordinal, i), captureTypes[captureOrder[i]]));
            int order = 0;
            SyntaxNode location = method.DeclaringSyntaxReferences.Single().GetSyntax(ct);
            BehavioralOrigin source = new BehavioralOrigin(location.SyntaxTree.FilePath, location.SpanStart, location.Span.Length);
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
            string[] fields = new string[slots.Count];
            for (int i = 0; i < total; i++)
            {
                string value = Phi(block.Ordinal, i);
                if (block.Ordinal == bir.Entry)
                {
                    value = Fresh();
                    if (i >= locals.Length && slots[i - locals.Length] is { Initial: { } bits } slot)
                    {
                        targets.Add(new(slot.Id, SlotType(i), 0) { InitialBits = bits });
                        reads.Add(new(slot.Id, 0, value, SlotType(i), source));
                    }
                    else instructions.Add(new(value, BehavioralOpcode.Constant, [], SlotType(i),
                        BigInteger.Zero, source) { EffectOrder = order++ });
                }
                if (i < locals.Length) values.Add(locals[i], value);
                else fields[i - locals.Length] = value;
            }

            string ReadBank(IOperation element, IParameterSymbol backing, string index, string? guard)
            {
                // Inactive helper values cannot escape the enclosing select. Give
                // the disabled read an explicit, typed SSA fallback.
                string? hold = guard is null ? null : Emit(BehavioralOpcode.Constant, [],
                    RoslynBehavioralScalarBuilder.ScalarType(element.Type) ??
                        throw new InvalidDataException("Expected a typed byte load."), element, BigInteger.Zero, null, null);
                string result = Fresh();
                memory.Read(element, index, result, order++, backing, guard, hold);
                return result;
            }
            TransactionHelperComposer composer = new TransactionHelperComposer(receivers, fields, Emit, ChargeHelper, ct, memory.Invocation,
                ReadBank,
                (array, backing, index, data, guard) => memory.Write(array, index, data, order++, backing, guard));
            BehavioralScalarExpressionLowerer? lowerer = null;
            string Lower(IOperation operation) => lowerer!.Lower(operation);
            string Address(IArrayElementReferenceOperation array) => array.Indices is [var index]
                ? Lower(index) : throw new InvalidDataException("Transaction memory requires one index.");
            string Read(IArrayElementReferenceOperation array)
            {
                string index = Address(array);
                return ReadBank(array, receivers.Backing(array.ArrayReference), index, composer.ReadGuard);
            }
            lowerer = new(Emit, values, arguments, ct, captures, helpers, chargeExpansion: ChargeHelper,
                stateValues: op => op is IFieldReferenceOperation field && receivers.FieldIndex(field) is int n && n >= 0
                    ? fields[n] : null, loadMemory: Read, effectExpression: op => composer.Expression(op, Lower, composer.RootStorage));

            void Statement(IOperation operation)
            {
                ct.ThrowIfCancellationRequested();
                // The proved latch is an int induction with one pure constant update.
                // Its post-increment value fits int even at the inclusive upper bound.
                if (bir.IsProvedInductionStep(operation))
                {
                    ILocalSymbol local = TransactionFsmBir.StepTarget(operation)!.Local;
                    BehavioralScalarType inductionType = Scalar(local.Type);
                    int delta = TransactionFsmBir.SignedStride(operation, local);
                    string stride = Emit(BehavioralOpcode.Constant, [], inductionType, operation,
                        new BigInteger(Math.Abs(delta)), null, null);
                    values[local] = Emit(delta < 0 ? BehavioralOpcode.Subtract : BehavioralOpcode.Add, [values[local], stride], inductionType,
                        operation, null, null, null);
                    return;
                }
                switch (operation)
                {
                    case IExpressionStatementOperation statement:
                        Statement(statement.Operation);
                        break;
                    case ISimpleAssignmentOperation viewBinding when receivers.IsViewBinding(viewBinding):
                        break;
                    case ISimpleAssignmentOperation { IsImplicit: true, Target: ILocalReferenceOperation created } init
                        when receivers.Locations.TryGetValue(created.Local, out Dictionary<string, int>? owned):
                        if (init.Value is IObjectCreationOperation)
                            foreach (int slot in owned.Values)
                                fields[slot] = Emit(BehavioralOpcode.Constant, [], Scalar(slots[slot].Field.Type),
                                    operation, BigInteger.Zero, null, null);
                        else if (TransactionLocalReceivers.Symbol(init.Value) is not { } original ||
                            !ReferenceEquals(receivers.Locations[original], owned))
                            throw new InvalidDataException("Receiver alias identity changed.");
                        break;
                    case IInvocationOperation call when receivers.IsUpdate(call):
                        _ = composer.Call(call, Lower, composer.RootStorage);
                        break;
                    case IInvocationOperation call when TransactionArrayCopy.TryBind(call, compilation, out var copy):
                    {
                        if (!copyBounds.TryGetValue(call, out var bounds) || bounds.Maximum is < 0 or > 16 ||
                            copy.Count >= 0 && copy.Count != bounds.Maximum)
                            throw new InvalidDataException("Array.Copy lacks a matching source count proof.");
                        int maximum = bounds.Maximum;
                        IParameterSymbol sourceBank = receivers.Backing(copy.Source);
                        IParameterSymbol destinationBank = receivers.Backing(copy.Destination);
                        BehavioralScalarType indexType = Scalar(compilation.GetSpecialType(SpecialType.System_Int32));
                        string? sourceIndex = null, destinationIndex = null, count = null;
                        foreach ((int ordinal, IOperation expression) in copy.ScalarArguments(call))
                        {
                            string scalarArgument = Lower(expression);
                            switch (ordinal)
                            {
                                case 1: sourceIndex = scalarArgument; break;
                                case 3: destinationIndex = scalarArgument; break;
                                case 4: count = scalarArgument; break;
                                default: throw new InvalidDataException("Unexpected Array.Copy scalar argument.");
                            }
                        }
                        if ((count is null) != (copy.CountExpression is null))
                            throw new InvalidDataException("Array.Copy count was not evaluated.");
                        string ConstantIndex(int index) => Emit(BehavioralOpcode.Constant, [], indexType, call, index, null, null);
                        (string Index, int? Exact) Lane(IOperation? expression, string? captured, int lane, CopyTail? tail)
                        {
                            if (TransactionArrayCopy.TryConstantIndex(expression, out int offset))
                                return (ConstantIndex(offset + lane), offset + lane);
                            if (captured is null) throw new InvalidDataException("Array.Copy index was not evaluated.");
                            string address = lane == 0 ? captured : Emit(BehavioralOpcode.Add, [captured, ConstantIndex(lane)],
                                indexType, call, null, null, null);
                            // Physical addresses must fit even for inactive lanes. For
                            // active lanes the source proof makes this mask an identity.
                            if (tail is { } window)
                                address = Emit(BehavioralOpcode.BitwiseAnd, [address, ConstantIndex(window.Depth - 1)],
                                    indexType, call, null, null, null);
                            return (address, null);
                        }
                        string[] snapshot = new string[maximum];
                        string?[]? guards = count is null ? null : new string?[maximum];
                        string? hold = guards is not null && snapshot.Length != 0
                            ? Emit(BehavioralOpcode.Constant, [], Scalar(compilation.GetSpecialType(SpecialType.System_Byte)),
                                call, BigInteger.Zero, null, null)
                            : null;
                        BehavioralScalarType predicateType = Scalar(compilation.GetSpecialType(SpecialType.System_Boolean));
                        // Snapshot every source byte before emitting any destination write.
                        for (int i = 0; i < snapshot.Length; i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var (index, exact) = Lane(copy.SourceIndex, sourceIndex, i, bounds.Source);
                            if (guards is not null)
                                guards[i] = Emit(BehavioralOpcode.LessThan, [ConstantIndex(i), count!],
                                    predicateType, call, null, null, null);
                            snapshot[i] = Fresh();
                            memory.Read(call, index, snapshot[i], order++, sourceBank, guard: guards?[i],
                                hold: hold, exactOffset: exact, copyLane: i);
                        }
                        for (int i = 0; i < snapshot.Length; i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var (index, exact) = Lane(copy.DestinationIndex, destinationIndex, i, bounds.Destination);
                            memory.Write(call, index, snapshot[i], order++, destinationBank, guard: guards?[i],
                                exactOffset: exact, copyLane: i);
                        }
                        break;
                    }
                    case ICompoundAssignmentOperation division
                        when BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(division):
                        lowerer!.LowerLocalUnsignedPowerOfTwoCompoundDivision(division);
                        break;
                    case ICompoundAssignmentOperation division
                        when BehavioralScalarExpressionLowerer.SupportsSignedPowerOfTwoCompoundDivision(division):
                        lowerer!.LowerLocalSignedPowerOfTwoCompoundDivision(division);
                        break;
                    case ICompoundAssignmentOperation { Target: ILocalReferenceOperation accumulator } update
                        when LocalUpdate(update) is { } opcode:
                    {
                        if (!values.TryGetValue(accumulator.Local, out string? previous))
                            throw new InvalidDataException("Missing accumulator value before local update.");
                        values[accumulator.Local] = opcode is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight
                            ? lowerer!.LowerCompoundShift(update, previous)
                            : Emit(opcode, [previous, Lower(update.Value)], Scalar(accumulator.Local.Type),
                                update, null, null, null);
                        break;
                    }
                    case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation target } assign:
                        values[target.Local] = Lower(assign.Value);
                        break;
                    case ICompoundAssignmentOperation { Target: IArrayElementReferenceOperation element } compound
                        when BankUpdate(compound) is { } opcode:
                    {
                            IParameterSymbol bank = receivers.Backing(element.ArrayReference);
                            string index = Address(element);
                            string previous = ReadBank(element, bank, index, null);
                            string updated = UpdateByte(compound, opcode, previous, Lower, Emit);
                        memory.Write(element, index, updated, order++, bank);
                        break;
                    }
                    case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation array } store:
                        string address = Address(array), value = Lower(store.Value);
                        memory.Write(array, address, value, order++, receivers.Backing(array.ArrayReference));
                        break;
                    case IIncrementOrDecrementOperation { IsChecked: false, OperatorMethod: null,
                        Target: ILocalReferenceOperation } localStep
                        when localStep.Kind == OperationKind.Increment || IsStandaloneInt32Decrement(localStep):
                        lowerer!.LowerLocalIncrement(localStep);
                        break;
                    case IVariableDeclaratorOperation { Initializer.Value: { } initializer } declaration:
                        values[declaration.Symbol] = Lower(initializer);
                        break;
                    case IVariableDeclarationGroupOperation or IVariableDeclarationOperation:
                        foreach (IOperation child in operation.ChildOperations) Statement(child);
                        break;
                    case IFlowCaptureOperation capture when receivers.IsArrayCapture(capture):
                        break;
                    case IFlowCaptureOperation capture:
                        captures[capture.Id] = (Lower(capture.Value), Scalar(capture.Value.Type));
                        break;
                    default:
                        throw new InvalidDataException($"Unsupported transaction operation {operation.Kind}.");
                }
            }
            foreach (IOperation operation in block.Operations) Statement(operation);

            string? branch = block.BranchValue is { } branchValue ? Lower(branchValue) : null;
            if (block.IsReturn && branch is not null && forwardedCall is not null)
            {
                IOperation current = continuationStart ?? throw new InvalidDataException("Missing helper continuation.");
                while (current.Parent is IBinaryOperation continuation &&
                    ReferenceEquals(continuation.LeftOperand, current) &&
                    UpdateOpcode(continuation.OperatorKind) is { } opcode)
                {
                    ct.ThrowIfCancellationRequested();
                    BehavioralScalarType type = Scalar(continuation.Type);
                    IOperation rhs = continuation.RightOperand;
                    string operand = rhs.ConstantValue is { HasValue: true, Value: int literal }
                        ? Emit(BehavioralOpcode.Constant, [], type, rhs, new BigInteger(unchecked((uint)literal)), null, null)
                        : Emit(BehavioralOpcode.Argument, [], type, rhs, null, null, null);
                    branch = opcode is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight
                        ? lowerer.LowerShiftExpression(continuation, type, branch, operand)
                        : Emit(opcode, [branch, operand], type, continuation, null, null, null);
                    current = continuation;
                }
                if (current.Parent is not IReturnOperation)
                    throw new InvalidDataException("Cyclic helper continuation did not reach the selected return.");
            }
            ReadOnlyCollection<BehavioralInstruction> frozen = instructions.AsReadOnly();
            if (block.IsReturn && branch is not null)
            {
                selectors.Add(new(0, id, branch));
                int next = 0;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i].Initial is null) continue;
                    BehavioralStateTarget target = targets[next];
                    commits.Add(new([reads[next]], new(target.Id, 1, target.Type, [new(next, id, fields[i])]))
                        { Target = target });
                    next++;
                }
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
            exits.Add(block.Ordinal, locals.Select(local => values[local]).Concat(fields).ToArray());
        }

        List<BehavioralBlockArgument> blockArguments = new List<BehavioralBlockArgument>();
        foreach (TransactionBlock? block in bir.Blocks.Where(block => block.Ordinal != bir.Entry))
            for (int i = 0; i < total; i++)
                blockArguments.Add(new(Phi(block.Ordinal, i), BlockId(block.Ordinal), SlotType(i),
                    new ReadOnlyDictionary<string, string>(predecessors[block.Ordinal].ToDictionary(
                        BlockId, pred => exits[pred][i], StringComparer.Ordinal))));

        foreach (TransactionBlock? block in bir.Blocks.Where(block => block.Ordinal != bir.Entry))
            for (int i = 0; i < captureOrder.Count; i++)
            {
                CaptureId capture = captureOrder[i];
                if (!captureInputs[block.Ordinal].Contains(capture)) continue;
                blockArguments.Add(new(CapturePhi(block.Ordinal, i), BlockId(block.Ordinal), captureTypes[capture],
                    new ReadOnlyDictionary<string, string>(predecessors[block.Ordinal].ToDictionary(
                        BlockId, pred => captureExits[pred][capture].Value, StringComparer.Ordinal))));
            }
        string rootPath = selectedRoot.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath.Replace('\\', '/');
        string semanticSha = pinnedSources[rootPath];
        if (pinnedSources.Count > 1)
        {
            using MemoryStream bytes = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write("circuitweave.transaction-source-closure/v1");
                writer.Write(rootPath);
                foreach ((string? path, string? digest) in pinnedSources)
                {
                    writer.Write(path);
                    writer.Write(digest);
                }
            }
            semanticSha = Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()));
        }
        BehavioralFunctionBoundary boundary = memory.Attach(new BehavioralFunctionBoundary(
            selectedRoot.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), semanticSha,
            Array.AsReadOnly(parameters.Select((p, i) => new BehavioralFunctionParameter(i, Scalar(p.Type))).ToArray()),
            [new(0, "return", Scalar(method.ReturnType))], selectors.AsReadOnly(),
            new("entry", blocks.AsReadOnly(), blockArguments.AsReadOnly(), BehavioralFunctionEffectStatus.ExplicitStateTransition))
            { StateTargets = targets.AsReadOnly(), StateCommits = commits.AsReadOnly() });
        return TransactionBoundaryMemoryProjection.NormalizeReturns(boundary, ct);
    }

    private static BehavioralScalarType Scalar(ITypeSymbol? type) =>
        RoslynBehavioralScalarBuilder.ScalarType(type) ??
            throw new InvalidDataException("Transaction value is not a built-in scalar.");
}
