using System.Collections.Immutable;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Behavioral = CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Builds one flattened, typed BIR graph for source state effects and acyclic CFG joins.</summary>
internal static class PackedStateExecutableGraph
{
    private sealed record Edge(int Source, int Destination);

    internal static PackedStateSsaV1 Build(IMethodBodyOperation body, IMethodSymbol method,
        IReadOnlyList<PackedStateFieldBindingV1> fieldBindings, ControlFlowGraph cfg,
        PackedStateSsaV1 ssa, IReadOnlyDictionary<(int, int), PackedStateAccessV1> sites,
        IReadOnlyDictionary<IMethodSymbol, IOperation> ownedExpressions,
        IReadOnlyDictionary<(int Start, int Length), Behavioral.PackedStateCall> stateCalls,
        CancellationToken token, PackedReceiverAliases aliases, IParameterSymbol stateRoot, bool instanceRoot)
    {
        if (fieldBindings.Count is < 1 or > 256 ||
            fieldBindings.Select(field => field.Location).Distinct().Count() != fieldBindings.Count)
            throw new InvalidOperationException("Packed state fields must have one stable formal order.");

        ImmutableArray<BehavioralInstruction>.Builder instructions = ImmutableArray.CreateBuilder<Behavioral.BehavioralInstruction>();
        ImmutableDictionary<PackedStateFieldBindingV1, string>.Builder initial = ImmutableDictionary.CreateBuilder<PackedStateFieldBindingV1, string>();
        Dictionary<PackedStateFieldBindingV1, Dictionary<int, string>> stateVersions = new Dictionary<PackedStateFieldBindingV1, Dictionary<int, string>>();
        Dictionary<int, Dictionary<PackedStateFieldBindingV1, string>> blockValues = new Dictionary<int, Dictionary<PackedStateFieldBindingV1, string>>();
        Dictionary<int, Dictionary<ILocalSymbol, string>> localExits = new Dictionary<int, Dictionary<ILocalSymbol, string>>();
        Dictionary<int, Dictionary<ILocalSymbol, IArrayCreationOperation>> tableExits = new Dictionary<int, Dictionary<ILocalSymbol, IArrayCreationOperation>>();
        Dictionary<int, PackedStateEffectV1> loweredWrites = new Dictionary<int, PackedStateEffectV1>();
        Dictionary<int, Dictionary<PackedStateFieldBindingV1, int>> blockVersions = new Dictionary<int, Dictionary<PackedStateFieldBindingV1, int>>();
        Dictionary<int, string?> blockGuards = new Dictionary<int, string?>();
        Dictionary<Edge, string?> edgeGuards = new Dictionary<Edge, string?>();
        Dictionary<int, string> argumentValues = new Dictionary<int, string>();
        string? returnValue = null;
        BehavioralScalarType? returnType = method.ReturnsVoid ? null :
            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) ??
            throw new InvalidOperationException("Packed results require a built-in scalar return type.");
        Dictionary<int, string> returnValues = new Dictionary<int, string>();
        Dictionary<int, PackedStatePhiV1[]> joins = ssa.Joins.GroupBy(join => join.Block).ToDictionary(group => group.Key, group => group.ToArray());
        Dictionary<int, PackedStateEffectV1[]> effects = ssa.Effects.GroupBy(effect => effect.Block)
            .ToDictionary(group => group.Key, group => group.OrderBy(effect => effect.Sequence).ToArray());
        BehavioralScalarType boolean = cfg.Blocks.FirstOrDefault(block =>
                block.ConditionKind != ControlFlowConditionKind.None && block.BranchValue?.Type is not null)
            is { } conditional && Behavioral.RoslynBehavioralScalarBuilder.ScalarType(conditional.BranchValue!.Type)
            is { IsBoolean: true, Width: 1 } conditionType
                ? conditionType : new Behavioral.BehavioralScalarType("bool", 1, false, true);
        int helperExpansions = 0;
        int loweredStateCalls = 0;
        void ChargeExpansion()
        {
            if (++helperExpansions > 256)
                throw new InvalidOperationException("Packed helper inlining budget exceeded.");
        }
        int graphSequence = 100_000;
        const int maximumInstructions = 16_384;

        void Reserve(int count = 1)
        {
            if (count < 0 || instructions.Count > maximumInstructions - count)
                throw new InvalidOperationException("Packed executable instruction budget exceeded.");
        }

        foreach ((PackedStateFieldBindingV1? binding, int index) in fieldBindings.Select((binding, index) => (binding, index)))
        {
            token.ThrowIfCancellationRequested();
            if (Behavioral.RoslynBehavioralScalarBuilder.ScalarType(binding.Field.Type) is not { } type)
                throw new InvalidOperationException("Packed state input is not a supported scalar.");
            string value = $"packed.state.{binding.Location.StorageName}.0";
            // An implicit hold has no field-read syntax. Anchor it to the owning method.
            PackedStateEffectV1? firstRead = ssa.Effects.FirstOrDefault(e => e.ReadValue is { Version: 0 } &&
                e.Location == binding.Location);
            BehavioralOrigin origin = firstRead is null ? Origin(body) : new Behavioral.BehavioralOrigin(
                body.Syntax.SyntaxTree.FilePath, firstRead.SpanStart, firstRead.ReadValue!.Source.Syntax.Span.Length);
            Reserve();
            instructions.Add(new(value, Behavioral.BehavioralOpcode.Argument, [], type, null, origin,
                checked(method.Parameters.Length + index)));
            argumentValues.Add(method.Parameters.Length + index, value);
            initial.Add(binding.Location, value);
            stateVersions.Add(binding.Location, new Dictionary<int, string> { [0] = value });
        }
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (parameter.RefKind != RefKind.None ||
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is not { } parameterType)
                continue;
            string value = $"packed.argument.{parameter.Ordinal}";
            Reserve();
            instructions.Add(new(value, Behavioral.BehavioralOpcode.Argument, [], parameterType, null,
                Origin(body), parameter.Ordinal));
            argumentValues.Add(parameter.Ordinal, value);
        }

        string? Emit(Behavioral.BehavioralOpcode opcode, IReadOnlyList<string> operands,
            Behavioral.BehavioralScalarType type, IOperation source)
        {
            if (graphSequence >= 200_000) throw new InvalidOperationException("Packed executable graph budget exceeded.");
            string id = $"packed.graph.{graphSequence++}";
            Reserve();
            instructions.Add(new(id, opcode, Array.AsReadOnly(operands.ToArray()), type, null,
                new(source.Syntax.SyntaxTree.FilePath ?? string.Empty, source.Syntax.SpanStart,
                    source.Syntax.Span.Length)));
            return id;
        }

        string? Combine(Behavioral.BehavioralOpcode opcode, string? left, string? right,
            IOperation source)
        {
            if (left is null) return right;
            if (right is null) return left;
            return Emit(opcode, [left, right], boolean, source);
        }

        string? EdgeCondition(BasicBlock source, BasicBlock destination, string? condition,
            IOperation origin)
        {
            ControlFlowBranch? conditional = source.ConditionalSuccessor;
            ControlFlowBranch? fallThrough = source.FallThroughSuccessor;
            bool isConditional = conditional?.Destination?.Ordinal == destination.Ordinal;
            bool isFallThrough = fallThrough?.Destination?.Ordinal == destination.Ordinal;
            if (!isConditional && !isFallThrough)
                throw new InvalidOperationException("Packed state graph has an unaccounted CFG edge.");
            if (conditional is null || source.ConditionKind == ControlFlowConditionKind.None)
                return null;
            if (condition is null || source.BranchValue?.Type is null ||
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(source.BranchValue.Type) != boolean)
                throw new InvalidOperationException("CFG branch predicate has no executable Boolean value.");
            bool conditionalTakesCondition = source.ConditionKind == ControlFlowConditionKind.WhenTrue;
            bool takeCondition = isConditional == conditionalTakesCondition;
            return takeCondition ? condition : Emit(Behavioral.BehavioralOpcode.LogicalNot,
                [condition], boolean, origin);
        }

        foreach (BasicBlock block in cfg.Blocks)
        {
            token.ThrowIfCancellationRequested();
            ValidateBlock(block);
            int[] predecessors = block.Predecessors.Select(edge => edge.Source.Ordinal).Distinct().ToArray();
            // All fields at a join share the same predecessor guards.
            string?[] incomingPathTerms = predecessors.Select(predecessor =>
                Combine(Behavioral.BehavioralOpcode.BitwiseAnd, blockGuards[predecessor],
                    edgeGuards.GetValueOrDefault(new(predecessor, block.Ordinal)), block.BranchValue ?? body)).ToArray();
            if (block.Kind == BasicBlockKind.Exit && returnType is not null)
            {
                // Select the scalar result and all committed fields on the same CFG path.
                if (predecessors.Length == 0 || predecessors.Length != returnValues.Count ||
                    block.Predecessors.Any(edge => edge.Semantics != ControlFlowBranchSemantics.Return) ||
                    predecessors.Length > 1 && incomingPathTerms.Any(guard => guard is null))
                    throw new InvalidOperationException("Every packed exit path must return a guarded scalar value.");
                for (int i = 0; i < predecessors.Length; i++)
                {
                    if (!returnValues.TryGetValue(predecessors[i], out string? incoming))
                        throw new InvalidOperationException("Missing packed result for an exit predecessor.");
                    if (returnValue is null) returnValue = incoming;
                    else if (returnValue != incoming)
                        returnValue = Emit(Behavioral.BehavioralOpcode.Select,
                            [incomingPathTerms[i]!, incoming, returnValue], returnType, body);
                }
            }
            Dictionary<PackedStateFieldBindingV1, string> current = new Dictionary<PackedStateFieldBindingV1, string>();
            Dictionary<PackedStateFieldBindingV1, int> versions = new Dictionary<PackedStateFieldBindingV1, int>();
            foreach (PackedStateFieldBindingV1 field in stateVersions.Keys)
            {
                if (predecessors.Length == 0)
                {
                    current.Add(field, stateVersions[field][0]);
                    versions.Add(field, 0);
                    continue;
                }

                int firstVersion = blockVersions[predecessors[0]][field];
                string firstValue = blockValues[predecessors[0]][field];
                int[] incomingVersions = predecessors.Select(predecessor => blockVersions[predecessor][field]).ToArray();
                if (joins.TryGetValue(block.Ordinal, out PackedStatePhiV1[]? blockJoins) &&
                    blockJoins.SingleOrDefault(join => join.Location == field) is { } phi)
                {
                    (string Value, string? Guard)[] incoming = predecessors.Select((predecessor, index) =>
                        (Value: blockValues[predecessor][field], Guard: incomingPathTerms[index])).ToArray();
                    if (incoming.Any(item => item.Guard is null) && incoming.Length != 1)
                        throw new InvalidOperationException("Packed state join has overlapping unconditional paths.");
                    string selected = incoming[0].Value;
                    for (int i = 1; i < incoming.Length; i++)
                    {
                        string predicate = incoming[i].Guard ??
                            throw new InvalidOperationException("Packed state join is missing a path predicate.");
                        string select = i == incoming.Length - 1
                            ? phi.Value!.Id : $"packed.merge.{graphSequence++}";
                        Reserve();
                        instructions.Add(new(select, Behavioral.BehavioralOpcode.Select,
                            Array.AsReadOnly(new[] { predicate, incoming[i].Value, selected }), TypeOf(field),
                            null, Origin(phi.Value?.Source ?? block.BranchValue ?? body)));
                        selected = select;
                    }
                    if (!stateVersions[field].TryAdd(phi.Version, phi.Value!.Id))
                        throw new InvalidOperationException("Packed phi version is duplicated.");
                    current.Add(field, selected);
                    versions.Add(field, phi.Version);
                }
                else
                {
                    if (incomingVersions.Any(value => value != firstVersion))
                        throw new InvalidOperationException("State version divergence has no typed phi node.");
                    current.Add(field, firstValue);
                    versions.Add(field, firstVersion);
                }
            }

            if (predecessors.Length == 0) blockGuards.Add(block.Ordinal, null);
            else
            {
                string? path = incomingPathTerms[0];
                for (int i = 1; i < incomingPathTerms.Length; i++)
                    path = Combine(Behavioral.BehavioralOpcode.BitwiseOr, path, incomingPathTerms[i],
                        block.BranchValue ?? body);
                blockGuards.Add(block.Ordinal, path);
            }

            Dictionary<ILocalSymbol, string> locals = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
            Dictionary<ILocalSymbol, IArrayCreationOperation> tables = new Dictionary<ILocalSymbol, IArrayCreationOperation>(SymbolEqualityComparer.Default);
            if (predecessors.Length != 0)
            {
                foreach ((ILocalSymbol? local, IArrayCreationOperation? table) in tableExits[predecessors[0]])
                    if (predecessors.All(p => tableExits[p].TryGetValue(local, out IArrayCreationOperation? incoming) &&
                        ReferenceEquals(incoming, table)))
                        tables.Add(local, table);
                foreach ((ILocalSymbol? local, string? first) in localExits[predecessors[0]])
                {
                    if (predecessors.Any(p => !localExits[p].ContainsKey(local))) continue;
                    string value = first;
                    for (int i = 1; i < predecessors.Length; i++)
                    {
                        string incoming = localExits[predecessors[i]][local];
                        if (incoming == value) continue;
                        if (incomingPathTerms[i] is not { } predicate ||
                            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(local.Type) is not { } type)
                            throw new InvalidOperationException("Local phi has no typed predecessor value or guard.");
                        value = Emit(Behavioral.BehavioralOpcode.Select, [predicate, incoming, value], type,
                            block.BranchValue ?? body)!;
                    }
                    locals.Add(local, value);
                }
            }

            PackedStateEffectV1[] writes = effects.GetValueOrDefault(block.Ordinal, [])
                .Where(e => e.Kind == PackedStateAccessKindV1.Write).ToArray();
            Dictionary<int, PackedStateEffectV1> writeEffects = writes.Where(e => e.CallStart is null).ToDictionary(e => e.SpanStart);
            ILookup<int, PackedStateEffectV1> callWrites = writes.Where(e => e.CallStart.HasValue).ToLookup(e => e.CallStart.GetValueOrDefault());
            int expectedCallWrites = writes.Length - writeEffects.Count;
            int committedCallWrites = 0;
            foreach (IOperation statement in block.Operations)
            {
                IOperation operation = statement is IExpressionStatementOperation expression ? expression.Operation : statement;
                ILocalSymbol? destination = null;
                if (operation is ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation targetLocal,
                        Value: IInvocationOperation rhsCall } &&
                    stateCalls.ContainsKey((rhsCall.Syntax.SpanStart, rhsCall.Syntax.Span.Length)))
                {
                    destination = targetLocal.Local;
                    operation = rhsCall;
                }
                TextSpan span = operation.Syntax.Span;
                if (stateCalls.TryGetValue((span.Start, span.Length), out PackedStateCall? helper) &&
                    (operation is IInvocationOperation && !helper.IsSetter ||
                     operation is ISimpleAssignmentOperation && helper.IsSetter))
                {
                    ChargeExpansion();
                    loweredStateCalls++;
                    Dictionary<int, string> arguments = new Dictionary<int, string>();
                    if (operation is ISimpleAssignmentOperation setter)
                    {
                        (IReadOnlyList<BehavioralInstruction> Instructions, string Result) rhs = PackedStateSsaBuilder.LowerAssignedValue(setter.Value, current, sites,
                            graphSequence++, token, locals, ownedExpressions, ChargeExpansion, tables);
                        Append(rhs.Instructions);
                        arguments.Add(0, rhs.Result);
                    }
                    else if (operation is IInvocationOperation invocation)
                    {
                        foreach (IArgumentOperation? argument in invocation.Arguments.OrderBy(a => a.Syntax.SpanStart))
                        {
                            if (argument.Parameter is not { } formal ||
                                (uint)formal.Ordinal >= helper.Method.Parameters.Length ||
                                !SymbolEqualityComparer.Default.Equals(helper.Method.Parameters[formal.Ordinal], formal))
                                throw new InvalidOperationException("Packed helper argument lacks an exact formal.");
                            if (helper.IsReceiver(formal.Ordinal)) continue;
                            if (formal.RefKind != RefKind.None ||
                                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(formal.Type) is not { } argumentType ||
                                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(argument.Value.Type) != argumentType)
                                throw new InvalidOperationException("Packed helper value argument type does not match.");
                            (IReadOnlyList<BehavioralInstruction> Instructions, string Result) rhs = PackedStateSsaBuilder.LowerAssignedValue(argument.Value, current, sites,
                                graphSequence++, token, locals, ownedExpressions, ChargeExpansion, tables);
                            Append(rhs.Instructions);
                            arguments.Add(formal.Ordinal, rhs.Result);
                        }
                    }

                    // Alias initial state to the actual caller values. Clone all other
                    // definitions under fresh ids, preserving helper source provenance.
                    string prefix = $"packed.call.{graphSequence++}.";
                    Dictionary<string, string> remap = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach ((PackedStateFieldBindingV1? stateField, string? initialValue) in helper.Ssa.InitialValues)
                        remap.Add(initialValue, current[stateField]);
                    int definition = 0;
                    foreach (BehavioralInstruction instruction in helper.Ssa.ExecutableInstructions)
                    {
                        token.ThrowIfCancellationRequested();
                        if (instruction.Opcode == Behavioral.BehavioralOpcode.Argument)
                        {
                            if (!remap.ContainsKey(instruction.Result))
                            {
                                if (instruction.ArgumentOrdinal is not int ordinal ||
                                    !arguments.TryGetValue(ordinal, out string? actual))
                                    throw new InvalidOperationException("Packed helper argument is unbound.");
                                remap.Add(instruction.Result, actual);
                            }
                            continue;
                        }
                        string value = prefix + definition++;
                        Reserve();
                        instructions.Add(instruction with
                        {
                            Result = value,
                            Operands = instruction.Operands.Select(operand => remap[operand]).ToArray()
                        });
                        remap.Add(instruction.Result, value);
                    }
                    // FG-02: the result and all exit fields use the same cloned CFG.
                    // Keep the returned SSA id even when the caller overwrites its source field.
                    if (destination is not null)
                    {
                        if (destination.RefKind != RefKind.None ||
                            !SymbolEqualityComparer.Default.Equals(destination.Type, helper.Method.ReturnType) ||
                            helper.Ssa.ReturnType is not { } resultType ||
                            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(destination.Type) != resultType ||
                            helper.Ssa.ReturnValue is not { } result || !remap.TryGetValue(result, out string? captured))
                            throw new InvalidOperationException("Packed helper result lacks an exact scalar definition.");
                        locals[destination] = captured;
                    }
                    else if (!helper.Method.ReturnsVoid)
                        throw new InvalidOperationException("Packed helper result has no local destination.");
                    foreach (PackedStateEffectV1? callEffect in callWrites[span.Start])
                    {
                        string value = remap[helper.Ssa.ExitValues[callEffect.Location]];
                        Commit(callEffect, value, []);
                        committedCallWrites++;
                    }
                    continue;
                }
                if (IsReceiverDeclaration(operation)) continue;
                if (operation is ISimpleAssignmentOperation
                    { Target: ILocalReferenceOperation { Type: IArrayTypeSymbol } tableLocal } tableAssignment)
                {
                    if (!tableLocal.IsDeclaration || tableLocal.Local.RefKind != RefKind.None ||
                        Behavioral.OwnedConstantLookup.Unwrap(tableAssignment.Value) is not IArrayCreationOperation creation ||
                        !SymbolEqualityComparer.Default.Equals(tableLocal.Local.Type, creation.Type) ||
                        !Behavioral.OwnedConstantLookup.IsTable(creation) ||
                        !tables.TryAdd(tableLocal.Local, creation))
                        throw new InvalidOperationException("A local lookup table needs one immutable constant initializer.");
                    continue;
                }
                if (operation is ISimpleAssignmentOperation { Target: ILocalReferenceOperation local } assignment)
                {
                    if (local.Local.RefKind != RefKind.None ||
                        Behavioral.RoslynBehavioralScalarBuilder.ScalarType(local.Local.Type) is not { } type ||
                        Behavioral.RoslynBehavioralScalarBuilder.ScalarType(assignment.Value.Type) != type)
                        throw new InvalidOperationException("Local assignment requires one non-ref scalar of the exact RHS type.");
                    (IReadOnlyList<BehavioralInstruction> Instructions, string Result) rhs = PackedStateSsaBuilder.LowerAssignedValue(assignment.Value, current, sites,
                        graphSequence++, token, locals, ownedExpressions, ChargeExpansion, tables);
                    Append(rhs.Instructions);
                    locals[local.Local] = rhs.Result;
                    continue;
                }

                if (LocalUpdateTarget(operation) is { } updated)
                {
                    if (updated.Local.RefKind != RefKind.None || updated.Local.IsConst ||
                        !SymbolEqualityComparer.Default.Equals(updated.Local.ContainingSymbol, method) ||
                        !locals.ContainsKey(updated.Local))
                        throw new InvalidOperationException("A local update requires a defined scalar value.");
                    (IReadOnlyList<BehavioralInstruction> Instructions, string Result) rhs = PackedStateSsaBuilder.LowerAssignedValue(operation, current, sites, graphSequence++, token,
                        locals, ownedExpressions, ChargeExpansion, tables);
                    Append(rhs.Instructions);
                    locals[updated.Local] = rhs.Result;
                    continue;
                }
                IOperation? target = operation switch
                {
                    IAssignmentOperation assignmentOp => assignmentOp.Target,
                    IIncrementOrDecrementOperation update => update.Target,
                    _ => null
                };
                if (target is not (IFieldReferenceOperation or IPropertyReferenceOperation) ||
                    !writeEffects.Remove(target.Syntax.SpanStart, out PackedStateEffectV1? effect) ||
                    effect.AssignedValue is not { } assigned)
                    throw new InvalidOperationException("Expected one standalone local assignment or packed-state update.");
                (IReadOnlyList<BehavioralInstruction> Instructions, string Result) lowered = PackedStateSsaBuilder.LowerAssignedValue(assigned.Source, current, sites,
                    graphSequence++, token, locals, ownedExpressions, ChargeExpansion, tables);
                Append(lowered.Instructions);
                Commit(effect, lowered.Result, lowered.Instructions);
            }
            if (writeEffects.Count != 0 || committedCallWrites != expectedCallWrites)
                throw new InvalidOperationException("Nested writes are outside the executable packed profile.");

            void Commit(PackedStateEffectV1 effect, string value,
                IReadOnlyList<Behavioral.BehavioralInstruction> assignedInstructions)
            {
                if (!versions.TryGetValue(effect.Location, out int before) || before != effect.Before ||
                    effect.WriteValue is not { } write ||
                    !stateVersions[effect.Location].TryAdd(write.Version, write.Id))
                    throw new InvalidOperationException("Packed state version is duplicated.");
                Reserve();
                instructions.Add(new(write.Id, Behavioral.BehavioralOpcode.Copy, [value],
                    TypeOf(effect.Location), null, Origin(write.Source)));
                current[effect.Location] = write.Id;
                versions[effect.Location] = write.Version;
                loweredWrites.Add(effect.Sequence, effect with
                    { AssignedInstructions = assignedInstructions, AssignedResultId = value });
            }
            localExits.Add(block.Ordinal, locals);
            tableExits.Add(block.Ordinal, tables);

            string? branchValue = null;
            if (block.ConditionKind != ControlFlowConditionKind.None)
            {
                if (block.BranchValue is null)
                    throw new InvalidOperationException("Conditional block has no branch expression.");
                (IReadOnlyList<BehavioralInstruction> Instructions, string Result) lowered = PackedStateSsaBuilder.LowerAssignedValue(block.BranchValue,
                    current, sites, graphSequence++, token, locals, ownedExpressions, ChargeExpansion, tables);
                BehavioralScalarType? branchType = Behavioral.RoslynBehavioralScalarBuilder.ScalarType(block.BranchValue.Type);
                if (branchType is not { IsBoolean: true, Width: 1 } ||
                    lowered.Instructions.Count != 0 && lowered.Instructions[^1].Type != branchType)
                    throw new InvalidOperationException("Packed branch predicate did not lower to Boolean BIR.");
                Append(lowered.Instructions);
                branchValue = lowered.Result;
            }

            bool returnsValue = block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return ||
                block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Return;
            if (returnsValue && returnType is not null)
            {
                if (block.ConditionKind != ControlFlowConditionKind.None || block.BranchValue is null ||
                    block.FallThroughSuccessor?.Destination?.Kind != BasicBlockKind.Exit ||
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(block.BranchValue.Type) != returnType)
                    throw new InvalidOperationException("Packed return edge does not match the declared scalar result.");
                (IReadOnlyList<BehavioralInstruction> Instructions, string Result) returned = PackedStateSsaBuilder.LowerAssignedValue(block.BranchValue, current, sites,
                    graphSequence++, token, locals, ownedExpressions, ChargeExpansion, tables);
                Append(returned.Instructions);
                returnValues.Add(block.Ordinal, returned.Result);
            }
            blockValues.Add(block.Ordinal, current);
            blockVersions.Add(block.Ordinal, versions);
            AddEdge(block.ConditionalSuccessor);
            AddEdge(block.FallThroughSuccessor);

            void AddEdge(ControlFlowBranch? edge)
            {
                if (edge?.Destination is not { } destination ||
                    edge.Semantics is not (ControlFlowBranchSemantics.Regular or ControlFlowBranchSemantics.Return))
                    return;
                Edge edgeKey = new Edge(block.Ordinal, destination.Ordinal);
                if (edgeGuards.ContainsKey(edgeKey)) return;
                if (block.ConditionKind == ControlFlowConditionKind.None ||
                    block.ConditionalSuccessor?.Destination?.Ordinal ==
                    block.FallThroughSuccessor?.Destination?.Ordinal)
                    edgeGuards.Add(edgeKey, null);
                else
                    edgeGuards.Add(edgeKey, EdgeCondition(block, destination, branchValue,
                        block.BranchValue ?? body));
            }
        }

        void Append(IEnumerable<Behavioral.BehavioralInstruction> values)
        {
            foreach (BehavioralInstruction instruction in values)
            {
                if (instruction.Opcode == Behavioral.BehavioralOpcode.Argument &&
                    instruction.ArgumentOrdinal is int ordinal)
                {
                    if (argumentValues.TryGetValue(ordinal, out string? canonical))
                    {
                        Reserve();
                        instructions.Add(instruction with
                        {
                            Opcode = Behavioral.BehavioralOpcode.Copy,
                            Operands = Array.AsReadOnly(new[] { canonical }),
                            ArgumentOrdinal = null
                        });
                        continue;
                    }
                    argumentValues.Add(ordinal, instruction.Result);
                }
                else if (instruction.Opcode == Behavioral.BehavioralOpcode.Argument)
                    throw new InvalidOperationException("Packed BIR argument is missing its formal ordinal.");
                Reserve();
                instructions.Add(instruction);
            }
        }

        if (loweredStateCalls != stateCalls.Count)
            throw new InvalidOperationException("Not every packed state call was lowered as a complete statement.");
        Dictionary<PackedStateFieldBindingV1, string> finalValues = blockValues[cfg.Blocks[^1].Ordinal];
        foreach (PackedStateFieldBindingV1 field in stateVersions.Keys)
            if (!finalValues.ContainsKey(field))
                throw new InvalidOperationException("Packed transition exit is missing a field value.");
        return ssa with
        {
            Effects = ssa.Effects.Select(e => loweredWrites.GetValueOrDefault(e.Sequence, e)).ToImmutableArray(),
            ExecutableInstructions = instructions.ToImmutable(),
            InitialValues = initial.ToImmutable(),
            ExitValues = finalValues.ToImmutableDictionary(),
            ReturnValue = returnValue,
            ReturnType = returnType
        };

        static Behavioral.BehavioralScalarType TypeOf(PackedStateFieldBindingV1 field) =>
            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(field.Field.Type) ??
            throw new InvalidOperationException("Packed state field lost its scalar type.");

        static Behavioral.BehavioralOrigin Origin(IOperation source) =>
            new(source.Syntax.SyntaxTree.FilePath ?? string.Empty, source.Syntax.SpanStart,
                source.Syntax.Span.Length);

        bool IsReceiverDeclaration(IOperation op) => op is ISimpleAssignmentOperation
            { IsRef: false, Target: ILocalReferenceOperation { IsDeclaration: true } local } &&
            aliases.Contains(local.Local);

        static ILocalReferenceOperation? LocalUpdateTarget(IOperation operation) => operation switch
        {
            IIncrementOrDecrementOperation { Target: ILocalReferenceOperation local, OperatorMethod: null, IsChecked: false, IsLifted: false } => local,
            ICompoundAssignmentOperation
            {
                Parent: IExpressionStatementOperation, Target: ILocalReferenceOperation local,
                OperatorMethod: null, IsLifted: false
            } update when BehavioralScalarExpressionLowerer.SupportsCompoundShift(update) ||
                BehavioralScalarExpressionLowerer.SupportsNarrowCompoundAssignment(update) ||
                RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(update) ||
                RoslynScalarOperationFacts.IsSafeCheckedBooleanCompoundBitwise(update) => local,
            ICompoundAssignmentOperation
            {
                Parent: IExpressionStatementOperation, Target: ILocalReferenceOperation local,
                OperatorMethod: null, IsChecked: false, IsLifted: false,
                OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply
                    or BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr
                    or BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift
            } => local,
            _ => null
        };

        void ValidateBlock(BasicBlock block)
        {
            foreach (IOperation statement in block.Operations)
            {
                IOperation operation = statement is IExpressionStatementOperation expression ? expression.Operation : statement;
                TextSpan span = operation.Syntax.Span;
                bool stateCall = stateCalls.TryGetValue((span.Start, span.Length), out PackedStateCall? call) &&
                    (operation is IInvocationOperation && !call.IsSetter ||
                     operation is ISimpleAssignmentOperation && call.IsSetter);
                if (!stateCall && operation is not
                    (ISimpleAssignmentOperation or ICompoundAssignmentOperation or IIncrementOrDecrementOperation))
                    throw new InvalidOperationException("Only explicit state updates are permitted as packed statements.");
            }
            Stack<IOperation> pending = new Stack<IOperation>(block.Operations);
            while (pending.TryPop(out IOperation? operation))
            {
                token.ThrowIfCancellationRequested();
                if (IsReceiverDeclaration(operation)) continue;
                if (operation is IObjectCreationOperation or
                    IVariableDeclarationGroupOperation or IFlowCaptureOperation or IFlowCaptureReferenceOperation or
                    IThrowOperation or IAwaitOperation or IAnonymousFunctionOperation or ILocalFunctionOperation)
                    throw new InvalidOperationException("Packed transition contains an operation outside the executable scalar profile.");
                bool boundSetter = stateCalls.TryGetValue((operation.Syntax.SpanStart, operation.Syntax.Span.Length), out PackedStateCall? setterCall) &&
                    setterCall.IsSetter && operation is ISimpleAssignmentOperation;
                if (!boundSetter && operation is IAssignmentOperation assignment &&
                    assignment is not ISimpleAssignmentOperation { Target: ILocalReferenceOperation } &&
                    LocalUpdateTarget(assignment) is null &&
                    (assignment.Target is not (IFieldReferenceOperation or IPropertyReferenceOperation) ||
                     !ssa.Effects.Any(e => e.Kind == PackedStateAccessKindV1.Write && e.SpanStart == assignment.Target.Syntax.SpanStart)))
                    throw new InvalidOperationException("Packed transition writes a non-state destination.");
                if (operation is IIncrementOrDecrementOperation update &&
                    update.Target is not ILocalReferenceOperation &&
                    (update.Target is not (IFieldReferenceOperation or IPropertyReferenceOperation) ||
                     !ssa.Effects.Any(e => e.Kind == PackedStateAccessKindV1.Write && e.SpanStart == update.Target.Syntax.SpanStart)))
                    throw new InvalidOperationException("Packed transition updates a non-state destination.");
                if (operation is IArrayCreationOperation creation &&
                    !Behavioral.OwnedConstantLookup.IsAllowedAllocation(creation))
                    throw new InvalidOperationException("Packed state cannot retain an array allocation or alias.");
                if (operation is ILocalReferenceOperation { Type: IArrayTypeSymbol, IsDeclaration: false } array)
                {
                    IOperation operand = array;
                    while (operand.Parent is IParenthesizedOperation) operand = operand.Parent;
                    bool readsElement = operand.Parent is IArrayElementReferenceOperation read &&
                        ReferenceEquals(read.ArrayReference, operand) &&
                        (read.Type is not IArrayTypeSymbol || Behavioral.OwnedConstantLookup.IsRowConsumer(read));
                    bool readsLength = operand.Parent is IPropertyReferenceOperation property &&
                        Behavioral.OwnedConstantLookup.IsLengthReceiver(property, operand);
                    bool readsDimension = operand.Parent is IInvocationOperation dimension &&
                        Behavioral.OwnedConstantLookup.IsDimensionReceiver(dimension, operand);
                    if (!readsElement && !readsLength && !readsDimension)
                        throw new InvalidOperationException("A local lookup table cannot escape or be used as an alias.");
                }
                if (operation is IFieldReferenceOperation { Field.IsConst: false } access &&
                    !sites.ContainsKey((access.Syntax.SpanStart, access.Syntax.Span.Length)) &&
                    !RoslynPackedStateProjection.IsDeclaredPathPrefix(
                        access, fieldBindings, stateRoot, instanceRoot, aliases))
                    throw new InvalidOperationException("Packed transition reads a field without a declared state slice.");
                foreach (IOperation child in operation.ChildOperations)
                {
                    if (boundSetter && operation is ISimpleAssignmentOperation setter && ReferenceEquals(child, setter.Target))
                        continue;
                    if (operation is IInvocationOperation invocation && ReferenceEquals(invocation.Instance, child) &&
                        stateCalls.TryGetValue((invocation.Syntax.SpanStart, invocation.Syntax.Span.Length), out PackedStateCall? bound) &&
                        bound.HasInstanceReceiver && SymbolEqualityComparer.Default.Equals(bound.Method, invocation.TargetMethod))
                        continue;
                    if (operation is IPropertyReferenceOperation property && ReferenceEquals(property.Instance, child) &&
                        property.Property.GetMethod is { } getter && ownedExpressions.ContainsKey(getter) &&
                        ssa.Effects.Any(effect => effect.Block == block.Ordinal && effect.SpanStart == property.Syntax.SpanStart &&
                            effect.Kind == PackedStateAccessKindV1.Read))
                        continue;
                    pending.Push(child);
                }
            }
            if (block.BranchValue is { } branch)
            {
                Stack<IOperation> pendingBranch = new Stack<IOperation>();
                pendingBranch.Push(branch);
                while (pendingBranch.TryPop(out IOperation? operation))
                {
                    if (operation is IFlowCaptureReferenceOperation or IFlowCaptureOperation)
                        throw new InvalidOperationException("Packed branch predicate requires a direct scalar expression.");
                    foreach (IOperation child in operation.ChildOperations) pendingBranch.Push(child);
                }
            }
        }
    }
}
