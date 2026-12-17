using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Bounded structured helper composition into the caller's executable scalar SSA.</summary>
internal sealed class TransactionHelperComposer(TransactionLocalReceivers receivers, string[] fields,
    Func<BehavioralOpcode, IReadOnlyList<string>, BehavioralScalarType, IOperation, BigInteger?, int?, BehavioralConversionKind?, string> emit,
    Action charge, CancellationToken token,
    Func<IArrayElementReferenceOperation, IParameterSymbol, string, string> readMemory,
    Action<IArrayElementReferenceOperation, IParameterSymbol, string, string, string?> writeMemory)
{
    private string? predicate;
    private readonly HashSet<IMethodSymbol> active = new(SymbolEqualityComparer.Default);
    private static BehavioralScalarType Type(ITypeSymbol? type) => RoslynBehavioralScalarBuilder.ScalarType(type)
        ?? throw new InvalidDataException("Helper requires a scalar value.");
    private static InvalidDataException Invalid() => new("Unsupported bounded receiver helper control or effect.");
    private string Select(string condition, string yes, string no, ITypeSymbol? type, IOperation origin) =>
        yes == no ? yes : emit(BehavioralOpcode.Select, [condition, yes, no], Type(type), origin, null, null, null);

    private static IParameterSymbol RootMemory(IOperation op) => op is IParameterReferenceOperation
        { Parameter.Type: IArrayTypeSymbol { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte } } p
        ? p.Parameter : throw Invalid();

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
            foreach (var actual in call.Arguments.OrderBy(a => a.Syntax.SpanStart))
            {
                var formal = actual.Parameter ?? throw Invalid();
                if (formal.Type.TypeKind == TypeKind.Class) objects.Add(formal, callerStorage(actual.Value));
                else if (formal.Type is IArrayTypeSymbol)
                    memories.Add(formal, callerMemory is null ? RootMemory(actual.Value) : callerMemory(actual.Value));
                else arguments.Add(formal, lowerArgument(actual.Value));
            }
            active.Add(call.TargetMethod);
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

            (bool Returned, string? Value) Execute(IEnumerable<IOperation> statements)
            {
                IEnumerable<IOperation> Flatten(IOperation operation) => operation switch
                {
                    IBlockOperation block => block.Operations.SelectMany(Flatten),
                    IVariableDeclarationGroupOperation or IVariableDeclarationOperation =>
                        operation.ChildOperations.SelectMany(Flatten),
                    _ => new[] { operation }
                };
                var ordered = statements.SelectMany(Flatten).ToArray();
                for (int i = 0; i < ordered.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    charge();
                    if (ordered[i] is IConditionalOperation branch)
                        return Statement(branch, ordered.Skip(i + 1).ToArray());
                    var flow = Statement(ordered[i]);
                    if (flow.Returned) return flow;
                }
                return (false, null);
            }
            (bool Returned, string? Value) Statement(IOperation statement, IReadOnlyList<IOperation>? continuation = null)
            {
                switch (statement)
                {
                    case IBlockOperation block: return Execute(block.Operations);
                    case IReturnOperation ret: return (true, ret.ReturnedValue is { } returnedValue ? Lower(returnedValue) : null);
                    case IExpressionStatementOperation expression: return Statement(expression.Operation);
                    case IInvocationOperation nested:
                        _ = Call(nested, Lower, Storage, Memory);
                        return (false, null);
                    case IConditionalOperation { WhenTrue: { } yes } branch:
                    {
                        string condition = Lower(branch.Condition);
                        var before = fields.ToArray();
                        var priorLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                        // A returning arm needs its own guarded suffix. Otherwise the branch
                        // joins here and its fallthrough is lowered once after the merge.
                        bool hasReturn = branch.DescendantsAndSelf().Any(op => op is IReturnOperation);
                        var suffix = hasReturn ? continuation ?? [] : Array.Empty<IOperation>();
                        var left = OnPath(condition, true, branch, () => Execute(new[] { yes }.Concat(suffix)));
                        var leftFields = fields.ToArray();
                        var leftLocals = new Dictionary<ILocalSymbol, string>(locals, SymbolEqualityComparer.Default);
                        Array.Copy(before, fields, fields.Length);
                        locals.Clear();
                        foreach (var pair in priorLocals) locals.Add(pair.Key, pair.Value);
                        var right = OnPath(condition, false, branch, () => Execute((branch.WhenFalse is { } no ? new[] { no } : Array.Empty<IOperation>()).Concat(suffix)));
                        // Falling off a void helper and an explicit return are equivalent
                        // after the complete suffix has been consumed.
                        if (left.Returned != right.Returned && !call.TargetMethod.ReturnsVoid) throw Invalid();
                        Merge(condition, leftFields, fields.ToArray(), branch);
                        foreach (var pair in priorLocals)
                            locals[pair.Key] = Select(condition, leftLocals[pair.Key], locals[pair.Key], pair.Key.Type, branch);
                        if (left.Returned || right.Returned)
                            return (true, left.Value is null && right.Item2 is null ? null :
                                Select(condition, left.Value ?? throw Invalid(), right.Item2 ?? throw Invalid(), call.TargetMethod.ReturnType, branch));

                        return !hasReturn && continuation is { Count: > 0 }
                            ? Execute(continuation)
                            : (false, null);
                    }
                    case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type.TypeKind: TypeKind.Class,
                        Initializer.Value: { } receiver } alias:
                        objectLocals[alias.Symbol] = Storage(receiver);
                        return (false, null);
                    case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type: IArrayTypeSymbol,
                        Initializer.Value: { } source } alias:
                        memoryLocals[alias.Symbol] = Memory(source);
                        return (false, null);
                    case IVariableDeclaratorOperation { Initializer.Value: { } value } local:
                        locals.Add(local.Symbol, Lower(value));
                        return (false, null);
                    case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation local } assign:
                        if (!locals.ContainsKey(local.Local)) throw Invalid();
                        locals[local.Local] = Lower(assign.Value);
                        return (false, null);
                    case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation array } assign:
                        if (array.Indices is not [var index]) throw Invalid();
                        var backing = Memory(array.ArrayReference);
                        string address = Lower(index);
                        string data = Lower(assign.Value);
                        writeMemory(array, backing, address, data, predicate);
                        return (false, null);
                    case ISimpleAssignmentOperation { IsRef: false, Target: IFieldReferenceOperation field } assign:
                        fields[Slot(field)] = Lower(assign.Value);
                        return (false, null);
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
                        return (false, null);
                    }
                    case IIncrementOrDecrementOperation { Target: IFieldReferenceOperation field, IsChecked: false,
                        IsLifted: false, OperatorMethod: null, Kind: OperationKind.Increment } increment:
                    {
                        if (field.Type?.SpecialType != SpecialType.System_Int32) throw Invalid();
                        int slot = Slot(field);
                        string one = emit(BehavioralOpcode.Constant, [], Type(field.Type), increment, BigInteger.One, null, null);
                        fields[slot] = emit(BehavioralOpcode.Add, [fields[slot], one], Type(field.Type), increment, null, null, null);
                        return (false, null);
                    }
                    case IEmptyOperation: return (false, null);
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
