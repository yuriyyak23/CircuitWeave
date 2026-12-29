using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using System.Numerics;
using Behavioral = CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Per-field source versions. Version zero denotes the incoming state of that field.</summary>
public sealed record PackedStateEffectV1(int Block, PackedStateFieldBindingV1 Location, int SpanStart,
    PackedStateAccessKindV1 Kind, int Before, int After)
{
    public IFieldSymbol Field => Location.Field;
    /// <summary>The current typed state SSA value consumed by a read or read/modify/write.</summary>
    public PackedStateSsaValueV1? ReadValue { get; init; }
    /// <summary>The typed source value produced by a direct assignment RHS.</summary>
    public PackedStateSsaValueV1? AssignedValue { get; init; }
    /// <summary>Result instruction ID of AssignedInstructions.</summary>
    public string? AssignedResultId { get; init; }
    /// <summary>The typed state SSA value defined by a write.</summary>
    public PackedStateSsaValueV1? WriteValue { get; init; }
    /// <summary>Executable scalar BIR for the assigned expression, when it is in the supported expression profile.</summary>
    internal IReadOnlyList<Behavioral.BehavioralInstruction> AssignedInstructions { get; init; } = [];
    /// <summary>Monotonic source effect order within the CFG traversal.</summary>
    public int Sequence { get; init; }
    internal int? CallStart { get; init; }
}
/// <summary>A typed, source-located scalar value participating in packed state SSA.</summary>
public sealed record PackedStateSsaValueV1(string Id, ITypeSymbol Type, int Block,
    int Sequence, int Version, IOperation Source);
public sealed record PackedStatePhiV1(int Block, PackedStateFieldBindingV1 Location, int Version,
    ImmutableDictionary<int, int> Incoming)
{
    public IFieldSymbol Field => Location.Field;
    public PackedStateSsaValueV1? Value { get; init; }
}
public sealed record PackedStateSsaV1(ImmutableArray<PackedStateEffectV1> Effects,
    ImmutableArray<PackedStatePhiV1> Joins, ImmutableDictionary<PackedStateFieldBindingV1, int> ExitVersions)
{
    internal ImmutableArray<Behavioral.BehavioralInstruction> ExecutableInstructions { get; init; } = [];
    internal ImmutableDictionary<PackedStateFieldBindingV1, string> InitialValues { get; init; } =
        ImmutableDictionary<PackedStateFieldBindingV1, string>.Empty;
    internal ImmutableDictionary<PackedStateFieldBindingV1, string> ExitValues { get; init; } =
        ImmutableDictionary<PackedStateFieldBindingV1, string>.Empty;
    internal string? ReturnValue { get; init; }
    internal Behavioral.BehavioralScalarType? ReturnType { get; init; }
}

internal static class PackedStateSsaBuilder
{
    internal static PackedStateSsaV1 Build(IMethodBodyOperation body, PackedStateAccessV1[] accesses,
        IMethodSymbol method, IReadOnlyList<PackedStateFieldBindingV1> fieldBindings,
        IReadOnlyDictionary<IMethodSymbol, IOperation> ownedExpressions,
        IReadOnlyDictionary<(int Start, int Length), Behavioral.PackedStateCall> stateCalls,
        CancellationToken token, PackedReceiverAliases aliases, IParameterSymbol stateRoot, bool instanceRoot)
    {
        ControlFlowGraph cfg = ControlFlowGraph.Create(body, token);
        // CALL/RET control flow currently needs 296 reachable blocks. Keep a
        // bounded margin for that production path while retaining the other
        // CFG safety checks below.
        const int maximumBlocks = 512;
        if (cfg.Blocks.Length > maximumBlocks || accesses.Length > 1024 ||
            cfg.Blocks.Any(b => !b.IsReachable || b.EnclosingRegion.Kind is not
                (ControlFlowRegionKind.Root or ControlFlowRegionKind.LocalLifetime)))
            throw new InvalidOperationException("Packed state requires a bounded reachable CFG without handlers.");
        PackedStateFieldBindingV1[] fields = fieldBindings.Select(binding => binding.Location).ToArray();
        Dictionary<(int SpanStart, int SpanLength), PackedStateAccessV1> sites = accesses.ToDictionary(a => (a.SpanStart, a.SpanLength));
        ImmutableArray<PackedStateEffectV1>.Builder effects = ImmutableArray.CreateBuilder<PackedStateEffectV1>();
        ImmutableArray<PackedStatePhiV1>.Builder phis = ImmutableArray.CreateBuilder<PackedStatePhiV1>();
        Dictionary<int, Dictionary<PackedStateFieldBindingV1, int>> exits = new Dictionary<int, Dictionary<PackedStateFieldBindingV1, int>>();
        HashSet<(int, PackedStateAccessKindV1)> seen = new HashSet<(int, PackedStateAccessKindV1)>();
        HashSet<(int, int)> seenCalls = new HashSet<(int, int)>();
        Dictionary<PackedStateFieldBindingV1, Dictionary<int, PackedStateSsaValueV1>> stateValues = new Dictionary<PackedStateFieldBindingV1, Dictionary<int, PackedStateSsaValueV1>>();
        foreach (PackedStateFieldBindingV1 field in fields) stateValues.Add(field, []);
        int sequence = 0;
        int version = 0;
        foreach (BasicBlock block in cfg.Blocks)
        {
            token.ThrowIfCancellationRequested();
            int[] predecessors = block.Predecessors.Select(e => e.Source.Ordinal).Distinct().ToArray();
            if (block.Predecessors.Any(e => e.Semantics is not
                    (ControlFlowBranchSemantics.Return or ControlFlowBranchSemantics.Regular)) ||
                predecessors.Any(p => p >= block.Ordinal) ||
                block.Kind != BasicBlockKind.Entry && predecessors.Length == 0)
                throw new InvalidOperationException("Unsupported state CFG edge or recurrence.");
            Dictionary<PackedStateFieldBindingV1, int> current = new Dictionary<PackedStateFieldBindingV1, int>();
            foreach (PackedStateFieldBindingV1? field in fields)
            {
                int first = predecessors.Length == 0 ? 0 : exits[predecessors[0]][field];
                if (predecessors.Any(p => exits[p][field] != first))
                {
                    if (phis.Count >= 4096) throw new InvalidOperationException("State join budget exceeded.");
                    first = ++version;
                    IOperation phiSource = block.Operations.FirstOrDefault() ?? block.BranchValue ?? body;
                    PackedStateSsaValueV1 phiValue = new PackedStateSsaValueV1($"packed.state.{field.StorageName}.{first}",
                        field.Field.Type, block.Ordinal, sequence++, first, phiSource);
                    stateValues[field][first] = phiValue;
                    phis.Add(new(block.Ordinal, field, first,
                        predecessors.ToImmutableDictionary(p => p, p => exits[p][field]))
                    {
                        Value = phiValue
                    });
                }
                current.Add(field, first);
            }

            void Effect(IOperation reference, PackedStateAccessKindV1 kind)
            {
                TextSpan span = reference.Syntax.Span;
                if (!sites.TryGetValue((span.Start, span.Length), out PackedStateAccessV1? site)) return;
                if (!(reference is IFieldReferenceOperation field && SymbolEqualityComparer.Default.Equals(field.Field, site.Field) ||
                    reference is IPropertyReferenceOperation property &&
                    (SymbolEqualityComparer.Default.Equals(property.Property, site.Field.AssociatedSymbol) ||
                     kind == PackedStateAccessKindV1.Read && property.Property.GetMethod is { } getter &&
                     ownedExpressions.ContainsKey(getter))) ||
                    site.Kind != PackedStateAccessKindV1.ReadWrite && site.Kind != kind ||
                    !seen.Add((span.Start, kind)))
                    throw new InvalidOperationException("Ambiguous packed-state field effect.");
                int before = current[site.Location];
                PackedStateSsaValueV1? readValue = null;
                if (kind == PackedStateAccessKindV1.Read)
                    readValue = GetStateValue(site.Location, before, reference, block.Ordinal, sequence) with
                    {
                        Source = reference, Block = block.Ordinal, Sequence = sequence
                    };
                PackedStateSsaValueV1? assignedValue = null;
                IOperation? writeSource = null;
                if (kind == PackedStateAccessKindV1.Write && reference.Parent is not null)
                {
                    IOperation target = reference;
                    while (target.Parent is IParenthesizedOperation or IConversionOperation)
                        target = target.Parent;
                    IOperation? assignment = target.Parent;
                    if (assignment is ISimpleAssignmentOperation simple && ReferenceEquals(simple.Target, target))
                    {
                        writeSource = simple.Value;
                    }
                    else if (assignment is ICompoundAssignmentOperation compound && ReferenceEquals(compound.Target, target) ||
                             assignment is IIncrementOrDecrementOperation increment && ReferenceEquals(increment.Target, target))
                        writeSource = assignment;
                    if (writeSource is not null)
                    {
                        if (writeSource.Type is null ||
                            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(writeSource.Type) is not { } rhsType ||
                            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(site.Field.Type) != rhsType)
                            throw new InvalidOperationException("Packed-state assignment RHS must have the exact field scalar type.");
                        assignedValue = new($"packed.expr.{block.Ordinal}.{sequence}", writeSource.Type,
                            block.Ordinal, sequence, before, writeSource);
                    }
                }
                if (kind == PackedStateAccessKindV1.Write && writeSource is null)
                    throw new InvalidOperationException("Packed-state write has no supported value-producing assignment.");
                if (kind == PackedStateAccessKindV1.Write)
                {
                    current[site.Location] = ++version;
                    IOperation source = writeSource ?? reference;
                    PackedStateSsaValueV1 written = new PackedStateSsaValueV1($"packed.state.{site.Location.StorageName}.{version}",
                        site.Field.Type, block.Ordinal, sequence, version, source);
                    stateValues[site.Location][version] = written;
                    // RHS lowering runs after both local and state versions are known.
                    effects.Add(new(block.Ordinal, site.Location, span.Start, kind, before, current[site.Location])
                    {
                        ReadValue = readValue,
                        AssignedValue = assignedValue,
                        WriteValue = written,

                        Sequence = sequence++
                    });
                    return;
                }
                effects.Add(new(block.Ordinal, site.Location, span.Start, kind, before, current[site.Location])
                {
                    ReadValue = readValue,
                    Sequence = sequence++
                });
            }

            PackedStateSsaValueV1 GetStateValue(PackedStateFieldBindingV1 field, int stateVersion,
                IOperation source, int blockOrdinal, int effectSequence)
            {
                if (!stateValues.TryGetValue(field, out Dictionary<int, PackedStateSsaValueV1>? versions))
                    stateValues.Add(field, versions = []);
                if (versions.TryGetValue(stateVersion, out PackedStateSsaValueV1? value))
                    return value;
                value = new($"packed.state.{field.StorageName}.{stateVersion}", field.Field.Type,
                    blockOrdinal, effectSequence, stateVersion, source);
                versions.Add(stateVersion, value);
                return value;
            }

            void Visit(IOperation op, int depth)
            {
                if (depth > 96) throw new InvalidOperationException("Packed state expression is too deep.");
                TextSpan span = op.Syntax.Span;
                if (stateCalls.TryGetValue((span.Start, span.Length), out PackedStateCall? helper) &&
                    (op is IInvocationOperation && !helper.IsSetter ||
                     op is ISimpleAssignmentOperation && helper.IsSetter))
                {
                    if (!seenCalls.Add((span.Start, span.Length)))
                        throw new InvalidOperationException("A packed helper cannot represent more than one CFG operation.");
                    if (op is ISimpleAssignmentOperation setter)
                        Visit(setter.Value, depth + 1);
                    else if (op is IInvocationOperation invocation)
                        foreach (IArgumentOperation? argument in invocation.Arguments.OrderBy(a => a.Syntax.SpanStart))
                            if (argument.Parameter is not { } formal || !helper.IsReceiver(formal.Ordinal))
                                Visit(argument.Value, depth + 1);
                    // Evaluate value arguments before entering the callee, even with named arguments.
                    foreach ((PackedStateFieldBindingV1? field, PackedStateAccessKindV1 kind) in helper.BoundaryEffects())
                    {
                        token.ThrowIfCancellationRequested();
                        if (effects.Count >= 8192)
                            throw new InvalidOperationException("Packed helper effect budget exceeded.");
                        if (!current.TryGetValue(field, out int before))
                            throw new InvalidOperationException("Packed helper refers to an unbound state location.");
                        if (kind == PackedStateAccessKindV1.Read)
                        {
                            effects.Add(new(block.Ordinal, field, span.Start,
                                PackedStateAccessKindV1.Read, before, before)
                            {
                                ReadValue = GetStateValue(field, before, op, block.Ordinal, sequence) with
                                    { Source = op, Block = block.Ordinal, Sequence = sequence },
                                CallStart = span.Start, Sequence = sequence++
                            });
                            continue;
                        }
                        int after = ++version;
                        current[field] = after;
                        PackedStateSsaValueV1 written = new PackedStateSsaValueV1($"packed.state.{field.StorageName}.{after}",
                            field.Field.Type, block.Ordinal, sequence, after, op);
                        stateValues[field].Add(after, written);
                        effects.Add(new(block.Ordinal, field, span.Start, PackedStateAccessKindV1.Write, before, after)
                            { WriteValue = written, CallStart = span.Start, Sequence = sequence++ });
                    }
                    return;
                }
                // A compound update reads its old value before evaluating the RHS, then commits.
                if (op is IAssignmentOperation assignment && assignment.Target is IFieldReferenceOperation or IPropertyReferenceOperation)
                {
                    IOperation target = assignment.Target;
                    if (op is ICompoundAssignmentOperation) Effect(target, PackedStateAccessKindV1.Read);
                    Visit(assignment.Value, depth + 1);
                    Effect(target, PackedStateAccessKindV1.Write);
                }
                else if (op is IIncrementOrDecrementOperation incrementOperation && incrementOperation.Target is IFieldReferenceOperation or IPropertyReferenceOperation)
                {
                    IOperation increment = incrementOperation.Target;
                    Effect(increment, PackedStateAccessKindV1.Read);
                    Effect(increment, PackedStateAccessKindV1.Write);
                }
                else if (op is IFieldReferenceOperation or IPropertyReferenceOperation && sites.ContainsKey((span.Start, span.Length))) Effect(op, PackedStateAccessKindV1.Read);
                else foreach (IOperation child in op.ChildOperations) Visit(child, depth + 1);
            }

            foreach (IOperation operation in block.Operations) Visit(operation, 0);
            if (block.BranchValue is { } condition) Visit(condition, 0);
            exits.Add(block.Ordinal, current);
        }
        if (seen.Count != accesses.Sum(a => a.Kind == PackedStateAccessKindV1.ReadWrite ? 2 : 1))
            throw new InvalidOperationException("Not every source field access maps to a unique CFG effect.");
        if (seenCalls.Count != stateCalls.Count)
            throw new InvalidOperationException("Not every packed helper maps to one CFG invocation.");
        PackedStateSsaV1 result = new PackedStateSsaV1(effects.ToImmutable(), phis.ToImmutable(),
            exits[cfg.Blocks[^1].Ordinal].ToImmutableDictionary());
        return PackedStateExecutableGraph.Build(body, method, fieldBindings, cfg, result, sites,
            ownedExpressions, stateCalls, token, aliases, stateRoot, instanceRoot);
    }

    internal static (IReadOnlyList<Behavioral.BehavioralInstruction> Instructions, string Result)
        LowerAssignedValue(IOperation expression,
        IReadOnlyDictionary<PackedStateFieldBindingV1, string> states,
        IReadOnlyDictionary<(int, int), PackedStateAccessV1> sites, int sequence, CancellationToken token,
        Dictionary<ILocalSymbol, string> locals,
        IReadOnlyDictionary<IMethodSymbol, IOperation> ownedExpressions, Action chargeExpansion,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation> constantTables)
    {
        List<BehavioralInstruction> instructions = new List<Behavioral.BehavioralInstruction>();
        Dictionary<IParameterSymbol, string> arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
        string Emit(Behavioral.BehavioralOpcode opcode, IReadOnlyList<string> operands,
            Behavioral.BehavioralScalarType type, IOperation source, BigInteger? constant,
            int? argumentOrdinal, Behavioral.BehavioralConversionKind? conversion)
        {
            if (instructions.Count >= 16_384)
                throw new InvalidOperationException("Packed expression instruction budget exceeded.");
            string id = $"packed.eval.{sequence}.{instructions.Count}";
            instructions.Add(new(id, opcode, Array.AsReadOnly(operands.ToArray()), type, constant,
                new(source.Syntax.SyntaxTree.FilePath ?? string.Empty, source.Syntax.SpanStart,
                    source.Syntax.Span.Length), argumentOrdinal, conversion));
            return id;
        }
        string EmitRom(string address, Behavioral.BehavioralScalarType type, IOperation source,
            ImmutableArray<BigInteger> words)
        {
            string value = Emit(Behavioral.BehavioralOpcode.RomRead, [address], type, source, null, null, null);
            instructions[^1] = instructions[^1] with { RomWords = words };
            return value;
        }
        BehavioralScalarExpressionLowerer lowerer = new Behavioral.BehavioralScalarExpressionLowerer(Emit, locals, arguments,
            token, ownedExpressions: ownedExpressions, chargeExpansion: chargeExpansion,
            stateValues: operation => sites.TryGetValue((operation.Syntax.SpanStart, operation.Syntax.Span.Length),
                out PackedStateAccessV1? site) ? states[site.Location] : null, constantTables: constantTables, emitRom: EmitRom);
        string result;
        if (expression is ICompoundAssignmentOperation or IIncrementOrDecrementOperation)
        {
            if (expression.Parent is not IExpressionStatementOperation ||
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(expression.Type) is not { } type)
                throw new InvalidOperationException("State updates must be standalone scalar statements.");
            if (expression is ICompoundAssignmentOperation shift &&
                BehavioralScalarExpressionLowerer.SupportsCompoundShift(shift))
            {
                result = lowerer.LowerCompoundShift(shift);
                return (Array.AsReadOnly(instructions.ToArray()), result);
            }
            Behavioral.BehavioralOpcode opcode;
            string left, right;
            if (expression is ICompoundAssignmentOperation { OperatorMethod: null, IsChecked: false,
                IsLifted: false, InConversion.IsIdentity: true, OutConversion.IsIdentity: true } compound &&
                Behavioral.BehavioralScalarOperationRules.TryGetBinaryOpcode(compound.OperatorKind, out opcode) &&
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(compound.Value.Type) == type)
            {
                left = lowerer.Lower(compound.Target);
                right = lowerer.Lower(compound.Value);
            }
            else if (expression is ICompoundAssignmentOperation { OperatorMethod: null, IsChecked: false,
                IsLifted: false, InConversion.IsNumeric: true, OutConversion.IsNumeric: true } promoted &&
                type.Width is 8 or 16 && !type.IsBoolean &&
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(promoted.Value.Type) is
                    { Width: 32, IsSigned: true, IsBoolean: false } intType &&
                Behavioral.BehavioralScalarOperationRules.TryGetBinaryOpcode(promoted.OperatorKind, out BehavioralOpcode promotedOpcode) &&
                promotedOpcode is Behavioral.BehavioralOpcode.Add or Behavioral.BehavioralOpcode.Subtract or
                    Behavioral.BehavioralOpcode.Multiply or Behavioral.BehavioralOpcode.BitwiseAnd or
                    Behavioral.BehavioralOpcode.BitwiseOr or Behavioral.BehavioralOpcode.BitwiseXor)
            {
                BehavioralConversionKind extension = type.IsSigned ? Behavioral.BehavioralConversionKind.SignExtend :
                    Behavioral.BehavioralConversionKind.ZeroExtend;
                left = Emit(Behavioral.BehavioralOpcode.Convert, [lowerer.Lower(promoted.Target)], intType,
                    promoted.Target, null, null, extension);
                right = lowerer.Lower(promoted.Value);
                string value = Emit(promotedOpcode, [left, right], intType, promoted, null, null, null);
                result = Emit(Behavioral.BehavioralOpcode.Convert, [value], type, promoted, null, null,
                    Behavioral.BehavioralConversionKind.Truncate);
                return (Array.AsReadOnly(instructions.ToArray()), result);
            }
            else if (expression is IIncrementOrDecrementOperation { OperatorMethod: null, IsChecked: false,
                IsLifted: false } update && !type.IsBoolean)
            {
                opcode = update.Kind == OperationKind.Increment
                    ? Behavioral.BehavioralOpcode.Add : Behavioral.BehavioralOpcode.Subtract;
                left = lowerer.Lower(update.Target);
                right = Emit(Behavioral.BehavioralOpcode.Constant, [], type, update, BigInteger.One, null, null);
            }
            else throw new InvalidOperationException("Unsupported checked, lifted or converting state update.");
            if (!Behavioral.BehavioralScalarOperationRules.HasValidSignature(opcode, [type, type], type))
                throw new InvalidOperationException("State update has no defined scalar signature.");
            result = Emit(opcode, [left, right], type, expression, null, null, null);
        }
        else result = lowerer.Lower(expression);
        return (Array.AsReadOnly(instructions.ToArray()), result);
    }
}
