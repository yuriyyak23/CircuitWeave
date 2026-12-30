using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Bounded structured helper composition into the caller's executable scalar SSA.</summary>
internal sealed class TransactionHelperComposer(TransactionLocalReceivers receivers, string[] fields,
    Func<BehavioralOpcode, IReadOnlyList<string>, BehavioralScalarType, IOperation, BigInteger?, int?, BehavioralConversionKind?, string> emit,
    Action charge, CancellationToken token, TransactionInvocationPath invocation,
    Func<IOperation, IParameterSymbol, string, string?, string> readMemory,
    Action<IOperation, IParameterSymbol, string, string, string?> writeMemory)
{
    // Guard is local to this invocation, before the enclosing call predicate.
    // A null guard means either all paths return or all fall through.
    private readonly record struct Exit(bool Returned, string? Value, string? Guard = null);
    private string? predicate;
    internal string? ReadGuard => predicate;
    private readonly HashSet<IMethodSymbol> active = new(SymbolEqualityComparer.Default);
    private static BehavioralScalarType Type(ITypeSymbol? type) => RoslynBehavioralScalarBuilder.ScalarType(type)
        ?? throw new InvalidDataException("Helper requires a scalar value.");
    private static InvalidDataException Invalid() => new("Unsupported bounded receiver helper control or effect.");
    private string Select(string condition, string yes, string no, ITypeSymbol? type, IOperation origin) =>
        yes == no ? yes : emit(BehavioralOpcode.Select, [condition, yes, no], Type(type), origin, null, null, null);

    internal Dictionary<string, int> RootStorage(IOperation? op) => TransactionLocalReceivers.Symbol(op) is { } symbol &&
        receivers.Locations.TryGetValue(symbol, out Dictionary<string, int>? storage) ? storage : throw Invalid();

    internal sealed record BoundView(string Guard, IParameterSymbol Yes, IParameterSymbol No);

    internal string? Expression(IOperation op, Func<IOperation, string> lower,
        Func<IOperation?, Dictionary<string, int>> storage, Func<IOperation, IParameterSymbol>? memory = null,
        Func<IOperation, BoundView?>? viewOf = null)
    {
        if (op is IInvocationOperation call && receivers.Updates.ContainsKey(call.TargetMethod))
            return Call(call, lower, storage, memory, viewOf) ?? throw Invalid();
        if (op is IBinaryOperation { OperatorMethod: null, IsLifted: false,
            OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr } binary)
        {
            if (binary.Type?.SpecialType != SpecialType.System_Boolean) throw Invalid();
            string condition = lower(binary.LeftOperand);
            bool and = binary.OperatorKind == BinaryOperatorKind.ConditionalAnd;
            string[] before = fields.ToArray();
            string right = OnPath(condition, and, binary, () => lower(binary.RightOperand));
            string[] after = fields.ToArray();
            Merge(condition, and ? after : before, and ? before : after, binary);
            string constant = emit(BehavioralOpcode.Constant, [], Type(binary.Type), binary,
                and ? BigInteger.Zero : BigInteger.One, null, null);
            return Select(condition, and ? right : constant, and ? constant : right, binary.Type, binary);
        }
        // Conditional expressions require branch-local state even when calls occur inside operands.
        if (op is IConditionalOperation { WhenTrue: { } yes, WhenFalse: { } no } conditional)
        {
            if (conditional.IsRef) throw Invalid();
            string condition = lower(conditional.Condition);
            string[] before = fields.ToArray();
            string left = OnPath(condition, true, conditional, () => lower(yes));
            string[] leftFields = fields.ToArray();
            Array.Copy(before, fields, fields.Length);
            string right = OnPath(condition, false, conditional, () => lower(no));
            Merge(condition, leftFields, fields.ToArray(), conditional);
            return Select(condition, left, right, conditional.Type, conditional);
        }
        return null;
    }

    private T OnPath<T>(string condition, bool whenTrue, IOperation origin, Func<T> lower)
    {
        string? prior = predicate;
        BehavioralScalarType boolean = new BehavioralScalarType("bool", 1, false, true);
        string guard = whenTrue ? condition : emit(BehavioralOpcode.LogicalNot, [condition], boolean, origin, null, null, null);
        predicate = prior is null ? guard : emit(BehavioralOpcode.BitwiseAnd, [prior, guard], boolean, origin, null, null, null);
        try { return lower(); }
        finally { predicate = prior; }
    }

    private void Merge(string condition, string[] yes, string[] no, IOperation origin)
    {
        for (int i = 0; i < fields.Length; i++)
            fields[i] = Select(condition, yes[i], no[i], receivers.Slots[i].Field.Type, origin);
    }

    internal string? Call(IInvocationOperation call, Func<IOperation, string> lowerArgument,
        Func<IOperation?, Dictionary<string, int>> callerStorage, Func<IOperation, IParameterSymbol>? callerMemory = null,
        Func<IOperation, BoundView?>? callerView = null)
    {
        token.ThrowIfCancellationRequested();
        charge();
        if (active.Count >= 8 || active.Contains(call.TargetMethod))
            throw Invalid();
        try
        {
            TransactionHelperFlow.CallEdge edge = receivers.BindCall(call);
            Dictionary<string, int> self = callerStorage(call.Instance);
            Dictionary<IParameterSymbol, Dictionary<string, int>> objects = new Dictionary<IParameterSymbol, Dictionary<string, int>>(SymbolEqualityComparer.Default);
            Dictionary<ISymbol, BoundView> choices = new Dictionary<ISymbol, BoundView>(SymbolEqualityComparer.Default);
            Dictionary<IParameterSymbol, IParameterSymbol> memories = new Dictionary<IParameterSymbol, IParameterSymbol>(SymbolEqualityComparer.Default);
            Dictionary<IParameterSymbol, string> arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            foreach (IArgumentOperation actual in edge.Arguments)
            {
                IParameterSymbol formal = actual.Parameter ?? throw Invalid();
                if (formal.Type.TypeKind == TypeKind.Class) objects.Add(formal, callerStorage(actual.Value));
                else if (formal.Type is IArrayTypeSymbol && callerView?.Invoke(actual.Value) is { } captured)
                {
                    if (SymbolEqualityComparer.Default.Equals(captured.Yes, captured.No))
                        memories.Add(formal, captured.Yes);
                    else choices.Add(formal, captured);
                }
                else if (formal.Type is IArrayTypeSymbol)
                    memories.Add(formal, callerMemory is null ? receivers.Backing(actual.Value) : callerMemory(actual.Value));
                else arguments.Add(formal, lowerArgument(actual.Value));
            }
            active.Add(call.TargetMethod);
            using IDisposable frame = invocation.Enter(call);
            Dictionary<ILocalSymbol, Dictionary<string, int>> objectLocals = new Dictionary<ILocalSymbol, Dictionary<string, int>>(SymbolEqualityComparer.Default);
            Dictionary<string, int> Storage(IOperation? op) => op switch
            {
                IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } => self,
                IParameterReferenceOperation p when objects.TryGetValue(p.Parameter, out Dictionary<string, int>? slots) => slots,
                ILocalReferenceOperation l when objectLocals.TryGetValue(l.Local, out Dictionary<string, int>? slots) => slots,
                _ => throw Invalid()
            };
            Dictionary<ILocalSymbol, IParameterSymbol> memoryLocals = new Dictionary<ILocalSymbol, IParameterSymbol>(SymbolEqualityComparer.Default);
            IParameterSymbol Memory(IOperation op) =>
                TransactionStorageIdentity.ResolveByteArray(op, memoryLocals, memories) ?? throw Invalid();
            BoundView? Choice(IOperation op) => TransactionStorageIdentity.Lookup(op, choices);
            // Bind an inline array selection at the caller, before entering the
            // callee. Only a captured bool formal and pure backing references qualify.
            BoundView? ResolveView(IOperation op) => Choice(op) ??
                (TransactionStorageIdentity.ResolveChoice(op, Memory) is { } view &&
                    arguments.TryGetValue(view.Selector, out string? guard)
                    ? new BoundView(guard, view.Yes, view.No) : null);
            string Read(IArrayElementReferenceOperation array)
            {
                if (array.Indices is not [var index]) throw Invalid();
                string address = Lower(index);
                return ReadView(array, array.ArrayReference, address);
            }
            string ReadView(IOperation origin, IOperation backing, string address)
            {
                if (ResolveView(backing) is not { } view)
                    return readMemory(origin, Memory(backing), address, predicate);
                if (SymbolEqualityComparer.Default.Equals(view.Yes, view.No))
                    return readMemory(origin, view.Yes, address, predicate);
                string yes = OnPath(view.Guard, true, origin, () => readMemory(origin, view.Yes, address, predicate));
                string no = OnPath(view.Guard, false, origin, () => readMemory(origin, view.No, address, predicate));
                return Select(view.Guard, yes, no, origin.Type, origin);
            }
            void WriteView(IOperation origin, IOperation backingArray, string address, string data)
            {
                BoundView? selected = ResolveView(backingArray);
                if (selected is null) writeMemory(origin, Memory(backingArray), address, data, predicate);
                else if (SymbolEqualityComparer.Default.Equals(selected.Yes, selected.No))
                    writeMemory(origin, selected.Yes, address, data, predicate);
                else
                {
                    void WriteArm(IParameterSymbol backing, bool positive) =>
                        OnPath(selected.Guard, positive, origin, () =>
                        {
                            writeMemory(origin, backing, address, data, predicate);
                            return true;
                        });
                    WriteArm(selected.Yes, true);
                    WriteArm(selected.No, false);
                }
            }
            int Slot(IFieldReferenceOperation f) => receivers.ResolveField(Storage(f.Instance), f.Field);
            Dictionary<ILocalSymbol, string> locals = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            BehavioralScalarExpressionLowerer? rhs = null;
            string Lower(IOperation op) => rhs!.Lower(op);
            (IOperation Bank, string Address) SpanAddress(IPropertyReferenceOperation property, bool write)
            {
                if (property.Instance is not ILocalReferenceOperation local ||
                    receivers.SpanOf(local.Local) is not { } span || write && span.ReadOnly) throw Invalid();
                IOperation index = property.Arguments[0].Value;
                string address = Lower(index);
                if (span.Offset != 0)
                {
                    string delta = emit(BehavioralOpcode.Constant, [], Type(index.Type), property, span.Offset, null, null);
                    address = emit(BehavioralOpcode.Add, [address, delta], Type(index.Type), property, null, null, null);
                }
                return (span.Array, address);
            }
            string? Effect(IOperation op)
            {
                if (op is not IPropertyReferenceOperation property || !receivers.IsSpanIndex(property))
                    return Expression(op, Lower, Storage, Memory, ResolveView);
                (IOperation? bank, string? address) = SpanAddress(property, false);
                return ReadView(property, bank, address);
            }
            rhs = new(emit, locals, arguments, token, expansionDepth: active.Count,
                stateValues: op => op is IFieldReferenceOperation f ? fields[Slot(f)] : null,
                loadMemory: Read,
                effectExpression: Effect);

            BehavioralScalarType boolean = new BehavioralScalarType("bool", 1, false, true);
            string? JoinValue(string condition, Exit a, Exit b, IOperation origin) =>
                a.Value is { } left && b.Value is { } right
                    ? Select(condition, left, right, call.TargetMethod.ReturnType, origin)
                    : a.Value ?? b.Value;
            string? Union(string? a, string? b, IOperation origin) => a is null ? b : b is null ? a :
                emit(BehavioralOpcode.BitwiseOr, [a, b], boolean, origin, null, null, null);

            Exit Resume(IOperation statement, Exit flow, Func<Exit> continuation)
            {
                string done = flow.Guard ?? throw Invalid();
                string[] retired = fields.ToArray();
                Exit tail = OnPath(done, false, statement, continuation);
                Merge(done, retired, fields.ToArray(), statement);
                return new(tail.Returned, JoinValue(done, flow, tail, statement),
                    tail.Returned ? null : Union(done, tail.Guard, statement));
            }
            Exit Statement(IOperation statement, int depth)
            {
                charge();
                switch (statement)
                {
                    case IReturnOperation ret: return new(true, ret.ReturnedValue is { } returnedValue ? Lower(returnedValue) : null);
                    case IInvocationOperation nested:
                        _ = Call(nested, Lower, Storage, Memory, ResolveView);
                        return default;
                    case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type.TypeKind: TypeKind.Class,
                        Initializer.Value: { } receiver } alias:
                        objectLocals[alias.Symbol] = Storage(receiver);
                        return default;
                    case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type: IArrayTypeSymbol,
                        Initializer.Value: { } source } alias:
                        if (Choice(source) is { } copied) choices[alias.Symbol] = copied;
                        else if (TransactionStorageIdentity.ResolveChoice(source, Memory) is { } view &&
                            arguments.ContainsKey(view.Selector))
                        {
                            if (SymbolEqualityComparer.Default.Equals(view.Yes, view.No))
                                memoryLocals[alias.Symbol] = view.Yes;
                            else choices[alias.Symbol] = new(arguments[view.Selector], view.Yes, view.No);
                        }
                        else memoryLocals[alias.Symbol] = Memory(source);
                        return default;
                    case IVariableDeclaratorOperation declaration when receivers.SpanOf(declaration.Symbol) is { } span:
                        if (ResolveView(span.Array) is null) _ = Memory(span.Array);
                        return default;
                    case ICompoundAssignmentOperation { Target: IPropertyReferenceOperation property } update
                        when receivers.IsSpanIndex(property) && TransactionBoundaryProjector.BankUpdate(update) is { } spanOpcode:
                    {
                            (IOperation Bank, string Address) location = SpanAddress(property, true);
                        string previous = ReadView(property, location.Bank, location.Address);
                        string updated = TransactionBoundaryProjector.UpdateByte(update, spanOpcode, previous, Lower, emit);
                        WriteView(property, location.Bank, location.Address, updated);
                        return default;
                    }
                    case ISimpleAssignmentOperation { IsRef: false, Target: IPropertyReferenceOperation property } store
                        when receivers.IsSpanIndex(property):
                    {
                            (IOperation Bank, string Address) location = SpanAddress(property, true);
                        WriteView(property, location.Bank, location.Address, Lower(store.Value));
                        return default;
                    }
                    case IVariableDeclaratorOperation { Initializer.Value: { } value } local:
                        locals[local.Symbol] = Lower(value);
                        return default;
                    case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation local } assign:
                        if (!locals.ContainsKey(local.Local)) throw Invalid();
                        locals[local.Local] = Lower(assign.Value);
                        return default;
                    case ICompoundAssignmentOperation { Target: IArrayElementReferenceOperation element } update
                        when TransactionBoundaryProjector.BankUpdate(update) is { } bankOpcode:
                    {
                        string indexValue = Lower(element.Indices[0]);
                        string previous = ReadView(element, element.ArrayReference, indexValue);
                        string updated = TransactionBoundaryProjector.UpdateByte(update, bankOpcode, previous, Lower, emit);
                        WriteView(element, element.ArrayReference, indexValue, updated);
                        return default;
                    }
                    case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation array } assign:
                        if (array.Indices is not [var index]) throw Invalid();
                        string address = Lower(index);
                        string data = Lower(assign.Value);
                        WriteView(array, array.ArrayReference, address, data);
                        return default;
                    case ISimpleAssignmentOperation { IsRef: false, Target: IFieldReferenceOperation field } assign:
                        fields[Slot(field)] = Lower(assign.Value);
                        return default;
                    case ICompoundAssignmentOperation division
                        when BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(division):
                        rhs!.LowerLocalUnsignedPowerOfTwoCompoundDivision(division);
                        return default;
                    case ICompoundAssignmentOperation division
                        when BehavioralScalarExpressionLowerer.SupportsSignedPowerOfTwoCompoundDivision(division):
                        rhs!.LowerLocalSignedPowerOfTwoCompoundDivision(division);
                        return default;
                    case ICompoundAssignmentOperation { Target: ILocalReferenceOperation accumulator } update
                        when TransactionBoundaryProjector.LocalUpdate(update) is { } localOpcode:
                    {
                        if (!locals.TryGetValue(accumulator.Local, out string? previous)) throw Invalid();
                        locals[accumulator.Local] = localOpcode is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight
                            ? rhs!.LowerCompoundShift(update, previous)
                            : emit(localOpcode, [previous, Lower(update.Value)], Type(accumulator.Local.Type),
                                update, null, null, null);
                        return default;
                    }
                    case ICompoundAssignmentOperation { Target: IFieldReferenceOperation field } compound
                        when field.Type?.SpecialType == SpecialType.System_Int32 &&
                             TransactionBoundaryProjector.WordUpdate(compound) is { } fieldOpcode:
                    {
                        int slot = Slot(field);
                        string previous = fields[slot];
                        fields[slot] = fieldOpcode is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight
                            ? rhs!.LowerCompoundShift(compound, previous)
                            : emit(fieldOpcode, [previous, Lower(compound.Value)], Type(field.Type), compound, null, null, null);
                        return default;
                    }
                    case IIncrementOrDecrementOperation { Target: IFieldReferenceOperation field, IsChecked: false,
                        IsLifted: false, OperatorMethod: null, Kind: OperationKind.Increment or OperationKind.Decrement } increment:
                    {
                        if (field.Type?.SpecialType != SpecialType.System_Int32) throw Invalid();
                        int slot = Slot(field);
                        string one = emit(BehavioralOpcode.Constant, [], Type(field.Type), increment, BigInteger.One, null, null);
                        fields[slot] = emit(increment.Kind == OperationKind.Increment ? BehavioralOpcode.Add : BehavioralOpcode.Subtract,
                            [fields[slot], one], Type(field.Type), increment, null, null, null);
                        return default;
                    }
                    case IIncrementOrDecrementOperation { Target: ILocalReferenceOperation counter, IsChecked: false,
                        IsLifted: false, OperatorMethod: null, Kind: OperationKind.Increment or OperationKind.Decrement } increment
                        when (increment.Parent?.Parent is IForLoopOperation ||
                            increment.Parent?.Parent is IWhileLoopOperation ||
                            increment.Parent?.Parent?.Parent is IWhileLoopOperation) &&
                            counter.Type?.SpecialType == SpecialType.System_Int32:
                    {
                        string previous = locals[counter.Local];
                        string one = emit(BehavioralOpcode.Constant, [], Type(counter.Type), increment, BigInteger.One, null, null);
                        locals[counter.Local] = emit(increment.Kind == OperationKind.Increment ? BehavioralOpcode.Add : BehavioralOpcode.Subtract,
                            [previous, one], Type(counter.Type), increment, null, null, null);
                        return default;
                    }
                    case IEmptyOperation: return default;
                    default: throw Invalid();
                }
            }
            Exit Split(IOperation branch, int depth, Func<Exit> yes, Func<Exit> no)
            {
                charge();
                string condition = Lower(TransactionHelperFlow.Predicate(branch));
                string[] before = fields.ToArray();
                Dictionary<ILocalSymbol, string> priorLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                KeyValuePair<ILocalSymbol, Dictionary<string, int>>[] priorObjects = objectLocals.ToArray();
                KeyValuePair<ILocalSymbol, IParameterSymbol>[] priorMemories = memoryLocals.ToArray();
                KeyValuePair<ISymbol, BoundView>[] priorChoices = choices.ToArray();
                void RestoreAliases()
                {
                    objectLocals.Clear();
                    foreach (KeyValuePair<ILocalSymbol, Dictionary<string, int>> pair in priorObjects) objectLocals.Add(pair.Key, pair.Value);
                    choices.Clear();
                    foreach (KeyValuePair<ISymbol, BoundView> pair in priorChoices) choices.Add(pair.Key, pair.Value);
                    memoryLocals.Clear();
                    foreach (KeyValuePair<ILocalSymbol, IParameterSymbol> pair in priorMemories) memoryLocals.Add(pair.Key, pair.Value);
                }
                Exit left = OnPath(condition, true, branch, yes);
                string[] leftFields = fields.ToArray();
                Dictionary<ILocalSymbol, string> leftLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                Array.Copy(before, fields, fields.Length);
                locals.Clear();
                foreach (KeyValuePair<ILocalSymbol, string> pair in priorLocals) locals.Add(pair.Key, pair.Value);
                RestoreAliases();
                Exit right = OnPath(condition, false, branch, no);
                RestoreAliases();

                Merge(condition, leftFields, fields.ToArray(), branch);
                Dictionary<ILocalSymbol, string> rightLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                locals.Clear();
                foreach (KeyValuePair<ILocalSymbol, string> pair in priorLocals)
                    locals[pair.Key] = Select(condition, leftLocals[pair.Key], rightLocals[pair.Key], pair.Key.Type, branch);
                string? value = JoinValue(condition, left, right, branch);
                if (left.Returned && right.Returned) return new(true, value);
                string? Mask(Exit exit, bool positive)
                {
                    if (!exit.Returned && exit.Guard is null) return null;
                    string arm = positive ? condition :
                        emit(BehavioralOpcode.LogicalNot, [condition], boolean, branch, null, null, null);
                    return exit.Guard is { } guard
                        ? emit(BehavioralOpcode.BitwiseAnd, [arm, guard], boolean, branch, null, null, null)
                        : arm;
                }
                return new(false, value, Union(Mask(left, true), Mask(right, false), branch));
            }
            Exit result = edge.Body.Project<Exit>(default, 0, Statement, Split, exit => exit.Returned, token,
                exit => exit.Guard is not null, Resume);
            if (!call.TargetMethod.ReturnsVoid && (!result.Returned || result.Value is null)) throw Invalid();
            return result.Value;
        }
        finally { active.Remove(call.TargetMethod); }
    }
}
