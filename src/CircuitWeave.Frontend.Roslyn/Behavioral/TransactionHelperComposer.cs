using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Bounded structured helper composition into the caller's executable scalar SSA.</summary>
internal sealed class TransactionHelperComposer(TransactionLocalReceivers receivers, string[] fields,
    Func<BehavioralOpcode, IReadOnlyList<string>, BehavioralScalarType, IOperation, BigInteger?, int?, BehavioralConversionKind?, string> emit,
    Action charge, CancellationToken token, TransactionInvocationPath invocation,
    Func<IArrayElementReferenceOperation, IParameterSymbol, string, string> readMemory,
    Action<IArrayElementReferenceOperation, IParameterSymbol, string, string, string?> writeMemory)
{
    // Guard is local to this invocation, before the enclosing call predicate.
    // A null guard means either all paths return or all fall through.
    private readonly record struct Exit(bool Returned, string? Value, string? Guard = null);
    private string? predicate;
    private readonly HashSet<IMethodSymbol> active = new(SymbolEqualityComparer.Default);
    private static BehavioralScalarType Type(ITypeSymbol? type) => RoslynBehavioralScalarBuilder.ScalarType(type)
        ?? throw new InvalidDataException("Helper requires a scalar value.");
    private static InvalidDataException Invalid() => new("Unsupported bounded receiver helper control or effect.");
    private string Select(string condition, string yes, string no, ITypeSymbol? type, IOperation origin) =>
        yes == no ? yes : emit(BehavioralOpcode.Select, [condition, yes, no], Type(type), origin, null, null, null);

    internal Dictionary<string, int> RootStorage(IOperation? op) => TransactionLocalReceivers.Symbol(op) is { } symbol &&
        receivers.Locations.TryGetValue(symbol, out var storage) ? storage : throw Invalid();

    internal string? Expression(IOperation op, Func<IOperation, string> lower,
        Func<IOperation?, Dictionary<string, int>> storage, Func<IOperation, IParameterSymbol>? memory = null)
    {
        if (op is IInvocationOperation call && receivers.Updates.ContainsKey(call.TargetMethod))
            return Call(call, lower, storage, memory) ?? throw Invalid();
        if (op is IBinaryOperation { OperatorMethod: null, IsLifted: false,
            OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr } binary)
        {
            if (binary.Type?.SpecialType != SpecialType.System_Boolean) throw Invalid();
            string condition = lower(binary.LeftOperand);
            bool and = binary.OperatorKind == BinaryOperatorKind.ConditionalAnd;
            var before = fields.ToArray();
            string right = OnPath(condition, and, binary, () => lower(binary.RightOperand));
            var after = fields.ToArray();
            Merge(condition, and ? after : before, and ? before : after, binary);
            string constant = emit(BehavioralOpcode.Constant, [], Type(binary.Type), binary,
                and ? BigInteger.Zero : BigInteger.One, null, null);
            return Select(condition, and ? right : constant, and ? constant : right, binary.Type, binary);
        }
        // Conditional expressions require branch-local state even when calls occur inside operands.
        if (op is IConditionalOperation { WhenTrue: { } yes, WhenFalse: { } no } conditional)
        {
            string condition = lower(conditional.Condition);
            var before = fields.ToArray();
            string left = OnPath(condition, true, conditional, () => lower(yes));
            var leftFields = fields.ToArray();
            Array.Copy(before, fields, fields.Length);
            string right = OnPath(condition, false, conditional, () => lower(no));
            Merge(condition, leftFields, fields.ToArray(), conditional);
            return Select(condition, left, right, conditional.Type, conditional);
        }
        return null;
    }

    private T OnPath<T>(string condition, bool whenTrue, IOperation origin, Func<T> lower)
    {
        var prior = predicate;
        var boolean = new BehavioralScalarType("bool", 1, false, true);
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
        Func<IOperation?, Dictionary<string, int>> callerStorage, Func<IOperation, IParameterSymbol>? callerMemory = null)
    {
        token.ThrowIfCancellationRequested();
        charge();
        if (active.Count >= 8 || active.Contains(call.TargetMethod) || !receivers.Updates.TryGetValue(call.TargetMethod, out var body))
            throw Invalid();
        try
        {
            var self = callerStorage(call.Instance);
            var objects = new Dictionary<IParameterSymbol, Dictionary<string, int>>(SymbolEqualityComparer.Default);
            var memories = new Dictionary<IParameterSymbol, IParameterSymbol>(SymbolEqualityComparer.Default);
            var arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            foreach (var actual in TransactionHelperFlow.Actuals(call))
            {
                var formal = actual.Parameter ?? throw Invalid();
                if (formal.Type.TypeKind == TypeKind.Class) objects.Add(formal, callerStorage(actual.Value));
                else if (formal.Type is IArrayTypeSymbol)
                    memories.Add(formal, callerMemory is null ? receivers.Backing(actual.Value) : callerMemory(actual.Value));
                else arguments.Add(formal, lowerArgument(actual.Value));
            }
            active.Add(call.TargetMethod);
            using var frame = invocation.Enter(call);
            var objectLocals = new Dictionary<ILocalSymbol, Dictionary<string, int>>(SymbolEqualityComparer.Default);
            Dictionary<string, int> Storage(IOperation? op) => op switch
            {
                IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } => self,
                IParameterReferenceOperation p when objects.TryGetValue(p.Parameter, out var slots) => slots,
                ILocalReferenceOperation l when objectLocals.TryGetValue(l.Local, out var slots) => slots,
                _ => throw Invalid()
            };
            var memoryLocals = new Dictionary<ILocalSymbol, IParameterSymbol>(SymbolEqualityComparer.Default);
            IParameterSymbol Memory(IOperation op) => op switch
            {
                IParameterReferenceOperation p when memories.TryGetValue(p.Parameter, out var root) => root,
                ILocalReferenceOperation l when memoryLocals.TryGetValue(l.Local, out var root) => root,
                _ => throw Invalid()
            };
            int Slot(IFieldReferenceOperation f) => receivers.ResolveField(Storage(f.Instance), f.Field);
            var locals = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            BehavioralScalarExpressionLowerer? rhs = null;
            string Lower(IOperation op) => rhs!.Lower(op);
            rhs = new(emit, locals, arguments, token, expansionDepth: active.Count,
                stateValues: op => op is IFieldReferenceOperation f ? fields[Slot(f)] : null,
                loadMemory: array => array.Indices is [var index] ? readMemory(array, Memory(array.ArrayReference), Lower(index)) : throw Invalid(),
                effectExpression: op => Expression(op, Lower, Storage, Memory));

            var boolean = new BehavioralScalarType("bool", 1, false, true);
            string? JoinValue(string condition, Exit a, Exit b, IOperation origin) =>
                a.Value is { } left && b.Value is { } right
                    ? Select(condition, left, right, call.TargetMethod.ReturnType, origin)
                    : a.Value ?? b.Value;
            string? Union(string? a, string? b, IOperation origin) => a is null ? b : b is null ? a :
                emit(BehavioralOpcode.BitwiseOr, [a, b], boolean, origin, null, null, null);

            Exit Execute(TransactionHelperFlow plan, int start = 0)
            {
                for (int i = start; i < plan.Steps.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    charge();
                    var (statement, fork) = plan.Steps[i];
                    var flow = Statement(statement, fork);
                    if (flow.Returned) return flow;
                    if (flow.Guard is not { } done) continue;
                    if (i + 1 == plan.Steps.Length) return flow;
                    // Retired paths keep their state and result. Only the live
                    // predecessor set executes the single continuation.
                    var retired = fields.ToArray();
                    var tail = OnPath(done, false, statement, () => Execute(plan, i + 1));
                    Merge(done, retired, fields.ToArray(), statement);
                    return new(tail.Returned, JoinValue(done, flow, tail, statement),
                        tail.Returned ? null : Union(done, tail.Guard, statement));
                }
                return default;
            }
            Exit Statement(IOperation statement, TransactionHelperFlow.Split? fork)
            {
                switch (statement)
                {
                    case IReturnOperation ret: return new(true, ret.ReturnedValue is { } returnedValue ? Lower(returnedValue) : null);
                    case IInvocationOperation nested:
                        _ = Call(nested, Lower, Storage, Memory);
                        return default;
                    case IConditionalOperation branch when fork is not null:
                    {
                        string condition = Lower(branch.Condition);
                        var before = fields.ToArray();
                        var priorLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                        var priorObjects = objectLocals.ToArray();
                        var priorMemories = memoryLocals.ToArray();
                        void RestoreAliases()
                        {
                            objectLocals.Clear();
                            foreach (var pair in priorObjects) objectLocals.Add(pair.Key, pair.Value);
                            memoryLocals.Clear();
                            foreach (var pair in priorMemories) memoryLocals.Add(pair.Key, pair.Value);
                        }
                        var left = OnPath(condition, true, branch, () => Execute(fork.TruePath));
                        var leftFields = fields.ToArray();
                        var leftLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                        Array.Copy(before, fields, fields.Length);
                        locals.Clear();
                        foreach (var pair in priorLocals) locals.Add(pair.Key, pair.Value);
                        RestoreAliases();
                        var right = OnPath(condition, false, branch, () => Execute(fork.FalsePath));
                        RestoreAliases();

                        Merge(condition, leftFields, fields.ToArray(), branch);
                        var rightLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                        locals.Clear();
                        foreach (var pair in priorLocals)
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
                    case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type.TypeKind: TypeKind.Class,
                        Initializer.Value: { } receiver } alias:
                        objectLocals[alias.Symbol] = Storage(receiver);
                        return default;
                    case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type: IArrayTypeSymbol,
                        Initializer.Value: { } source } alias:
                        memoryLocals[alias.Symbol] = Memory(source);
                        return default;
                    case IVariableDeclaratorOperation { Initializer.Value: { } value } local:
                        locals.Add(local.Symbol, Lower(value));
                        return default;
                    case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation local } assign:
                        if (!locals.ContainsKey(local.Local)) throw Invalid();
                        locals[local.Local] = Lower(assign.Value);
                        return default;
                    case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation array } assign:
                        if (array.Indices is not [var index]) throw Invalid();
                        var backing = Memory(array.ArrayReference);
                        string address = Lower(index);
                        string data = Lower(assign.Value);
                        writeMemory(array, backing, address, data, predicate);
                        return default;
                    case ISimpleAssignmentOperation { IsRef: false, Target: IFieldReferenceOperation field } assign:
                        fields[Slot(field)] = Lower(assign.Value);
                        return default;
                    case ICompoundAssignmentOperation { Target: IFieldReferenceOperation field, IsChecked: false,
                        IsLifted: false, OperatorMethod: null, InConversion.IsIdentity: true, OutConversion.IsIdentity: true } compound:
                    {
                        if (field.Type?.SpecialType != SpecialType.System_Int32) throw Invalid();
                        int slot = Slot(field);
                        string previous = fields[slot];
                        var opcode = compound.OperatorKind switch
                        {
                            BinaryOperatorKind.Add => BehavioralOpcode.Add,
                            BinaryOperatorKind.Subtract => BehavioralOpcode.Subtract,
                            BinaryOperatorKind.Multiply => BehavioralOpcode.Multiply,
                            _ => throw Invalid()
                        };
                        string delta = Lower(compound.Value);
                        fields[slot] = emit(opcode, [previous, delta], Type(field.Type), compound, null, null, null);
                        return default;
                    }
                    case IIncrementOrDecrementOperation { Target: IFieldReferenceOperation field, IsChecked: false,
                        IsLifted: false, OperatorMethod: null, Kind: OperationKind.Increment } increment:
                    {
                        if (field.Type?.SpecialType != SpecialType.System_Int32) throw Invalid();
                        int slot = Slot(field);
                        string one = emit(BehavioralOpcode.Constant, [], Type(field.Type), increment, BigInteger.One, null, null);
                        fields[slot] = emit(BehavioralOpcode.Add, [fields[slot], one], Type(field.Type), increment, null, null, null);
                        return default;
                    }
                    case IEmptyOperation: return default;
                    default: throw Invalid();
                }
            }
            var result = Execute(body);
            if (!call.TargetMethod.ReturnsVoid && (!result.Returned || result.Value is null)) throw Invalid();
            return result.Value;
        }
        finally { active.Remove(call.TargetMethod); }
    }
}
