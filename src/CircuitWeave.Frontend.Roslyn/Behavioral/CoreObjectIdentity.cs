using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Finite object classes admitted by the Core identity subset.</summary>
internal enum CoreObjectKind
{
    Cpu,
    Registers,
    Memory,
    Bus,
    Other
}

/// <summary>How two logical object or storage paths relate at the selected call boundary.</summary>
internal enum CoreAliasRelation
{
    MustAlias,
    MayAlias,
    ProvenDisjoint,
    Unknown
}

/// <summary>A stable identity for one parameter or one bounded allocation site.</summary>
internal sealed record CoreObjectIdentity(
    string Id,
    CoreObjectKind Kind,
    string TypeName,
    string Provenance,
    int InstanceOrdinal);

internal sealed record CoreStorageIdentity(
    string Id,
    string ObjectId,
    string FieldPath,
    string TypeName);

internal sealed record CoreAliasProof(string LeftId, string RightId, CoreAliasRelation Relation,
    string Reason, int SpanStart, int SpanLength);

internal sealed record CoreIdentityRefusal(string Code, string Reason, int SpanStart, int SpanLength);

internal sealed record CoreObjectIdentityAnalysis(
    IReadOnlyList<CoreObjectIdentity> Objects,
    IReadOnlyList<CoreStorageIdentity> Storage,
    IReadOnlyList<CoreAliasProof> AliasProofs,
    IReadOnlyList<CoreIdentityRefusal> Refusals)
{
    internal bool Accepted => Refusals.Count == 0 && Objects.Count != 0;

    internal CoreAliasRelation Compare(string left, string right)
    {
        if (!Accepted) return CoreAliasRelation.Unknown;
        if (left == right)
            return Objects.Any(item => item.Id == left) || Storage.Any(item => item.Id == left)
                ? CoreAliasRelation.MustAlias : CoreAliasRelation.Unknown;
        return AliasProofs.FirstOrDefault(pair =>
            pair.LeftId == left && pair.RightId == right ||
            pair.LeftId == right && pair.RightId == left)?.Relation ?? CoreAliasRelation.Unknown;
    }
}

/// <summary>Identity proof retained by a caller while it constructs one admitted BIR boundary.</summary>
internal sealed record CoreIdentityAdmission(
    CoreObjectIdentityAnalysis Facts,
    string CpuId,
    string RegistersId,
    string MemoryId,
    string AccumulatorStorageId,
    string ProgramCounterStorageId,
    int SourceSpanStart,
    int SourceSpanLength);

/// <summary>
/// Builds the bounded identity facts consumed by Core semantic lowering. The analyzer
/// deliberately does not infer general CLR heap semantics. A parameter is a possible
/// shared object, while distinct admitted allocation sites are proven disjoint.
/// </summary>
internal static class CoreObjectIdentityAnalyzer
{
    private const int MaxObjects = 64;
    private const int MaxStorage = 512;
    private const int MaxDepth = 8;

    internal static CoreObjectIdentityAnalysis Analyze(Compilation compilation, IMethodSymbol root,
        CancellationToken cancellationToken = default) =>
        Analyze(compilation, root, null, cancellationToken);

    // Transport the caller's identities by exact symbol substitution. The caller
    // and callee use different formal symbols even when the object is shared.
    internal static IFieldReferenceOperation RequireStepEdge(IMethodSymbol step, IInvocationOperation call,
        IVariableDeclaratorOperation? savedPc)
    {
        var process = call.TargetMethod;
        if (process.Parameters is not [var memoryFormal, var addressFormal] ||
            call.Arguments is not [{ ArgumentKind: ArgumentKind.Explicit } memoryArgument,
                { ArgumentKind: ArgumentKind.Explicit, Parameter: { Ordinal: 1, RefKind: RefKind.None,
                    Type.SpecialType: SpecialType.System_UInt16 }, Value: var address } addressArgument] ||
            !SymbolEqualityComparer.Default.Equals(memoryArgument.Parameter, memoryFormal) ||
            !SymbolEqualityComparer.Default.Equals(addressArgument.Parameter, addressFormal))
            throw new InvalidDataException($"CWID024 at {call.Syntax.Span}: missing UInt16 PC argument.");
        if (savedPc is not null)
        {
            if (savedPc.Symbol is not { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_UInt16 } ||
                savedPc.Initializer is null || address is not ILocalReferenceOperation copy ||
                !SymbolEqualityComparer.Default.Equals(copy.Local, savedPc.Symbol))
                throw new InvalidDataException($"CWID024 at {call.Syntax.Span}: substituted Step PC copy.");
            address = savedPc.Initializer.Value;
        }
        if (step.IsStatic || process.IsStatic || call.IsVirtual ||
            step.ContainingType.TypeKind != TypeKind.Class ||
            !SymbolEqualityComparer.Default.Equals(step.ContainingType, process.ContainingType) ||
            !IsThis(call.Instance, step) || !SameMemory(step, call) ||
            address is not IFieldReferenceOperation { Field.Name: "ProgramCounter", Type.SpecialType: SpecialType.System_UInt16,
                Instance: IPropertyReferenceOperation { Property.Name: "Registers" } registers } pc ||
            !IsThis(registers.Instance, step) || registers.Property.IsVirtual ||
            registers.Property.IsOverride || registers.Property.SetMethod is not null ||
            registers.Type?.TypeKind != TypeKind.Class ||
            PackedStateLocation.PropertyStorage(registers.Property) is not { IsReadOnly: true } ||
            !SymbolEqualityComparer.Default.Equals(registers.Type, pc.Field.ContainingType) ||
            pc.Field.IsStatic || pc.Field.IsVolatile || pc.Field.RefKind != RefKind.None)
            throw new InvalidDataException($"CWID024 at {call.Syntax.Span}: unresolved Step receiver, PC or memory identity.");
        return pc;
    }

    internal static void RequireProcessEdge(IMethodSymbol process, IInvocationOperation call)
    {
        if (process.IsStatic || process.ContainingType.TypeKind != TypeKind.Class ||
            !call.TargetMethod.IsStatic || !SameMemory(process, call) ||
            call.Arguments is not [_, { Parameter: { Ordinal: 1, RefKind: RefKind.None } cpu, Value: var value }] ||
            !IsThis(value, process) || !SymbolEqualityComparer.Default.Equals(cpu.Type, process.ContainingType))
            throw new InvalidDataException($"CWID025 at {call.Syntax.Span}: unresolved STA CPU or memory identity.");
    }

    private static bool IsThis(IOperation? value, IMethodSymbol caller) =>
        value is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } &&
        SymbolEqualityComparer.Default.Equals(value.Type, caller.ContainingType);

    private static string StoragePath(IFieldSymbol field) =>
        $"{field.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}::{field.MetadataName}";

    private static bool SameMemory(IMethodSymbol caller, IInvocationOperation call) =>
        caller.Parameters.Length > 0 && caller.Parameters[0] is { RefKind: RefKind.None, Type.TypeKind: TypeKind.Class } memory &&
        call.Arguments.Length > 0 && call.Arguments[0] is
            { Parameter: { Ordinal: 0, RefKind: RefKind.None } formal, Value: IParameterReferenceOperation actual } &&
        SymbolEqualityComparer.Default.Equals(actual.Parameter, memory) &&
        SymbolEqualityComparer.Default.Equals(formal.Type, memory.Type);

    // The STA binder has already pinned the exact body and get-only auto-property.
    // Only that getter can supply a stable nested receiver in this profile.
    internal static CoreIdentityAdmission RequireStaIdentity(Compilation compilation, IMethodSymbol method,
        IPropertySymbol registers, IFieldReferenceOperation accumulator, IFieldReferenceOperation pc,
        IParameterReferenceOperation readMemory, IOperation? writeMemory, CancellationToken token,
        ILocalSymbol? registersAlias = null)
    {
        var facts = Analyze(compilation, method, registers, token, registersAlias);
        if (facts.Refusals.FirstOrDefault() is { } refusal)
            throw new InvalidDataException($"{refusal.Code} at {refusal.SpanStart}+{refusal.SpanLength}: {refusal.Reason}");

        var memories = facts.Objects.Where(item => item.Kind == CoreObjectKind.Memory).ToArray();
        var receivers = facts.Objects.Where(item => item.Kind == CoreObjectKind.Registers).ToArray();
        var accumulators = facts.Storage.Where(item => item.FieldPath == StoragePath(accumulator.Field)).ToArray();
        var counters = facts.Storage.Where(item => item.FieldPath == StoragePath(pc.Field)).ToArray();
        if (memories.Length != 1 || receivers.Length != 1 || accumulators.Length != 1 || counters.Length != 1)
            throw new InvalidDataException($"CWID026 at {pc.Syntax.Span}: unresolved single-root identity join.");
        var memory = memories[0];
        var receiver = receivers[0];
        var a = accumulators[0];
        var counter = counters[0];
        RequireSingleRootIdentityJoin(facts, memory, receiver, a, counter, accumulator, pc, readMemory, writeMemory);
        var cpus = facts.Objects.Where(item => item.Kind == CoreObjectKind.Cpu &&
            item.Provenance == $"parameter:{method.Parameters[1].Ordinal}:{method.Parameters[1].Name}" &&
            receiver is not null && receiver.Provenance == $"{item.Id}.Registers").ToArray();
        if (cpus.Length != 1 || facts.Objects.Count(item => item.Kind == CoreObjectKind.Cpu) != 1)
            throw new InvalidDataException($"CWID026 at {pc.Syntax.Span}: unresolved single-root identity join.");
        if (memory is null || receiver is null || a is null || counter is null ||
            !UsesPinnedRegisters(accumulator) || !UsesPinnedRegisters(pc) ||
            writeMemory is not IParameterReferenceOperation target ||
            !SymbolEqualityComparer.Default.Equals(readMemory.Parameter, target.Parameter) ||
            !SymbolEqualityComparer.Default.Equals(readMemory.Parameter, method.Parameters[0]) ||
            facts.Compare(a.ObjectId, receiver.Id) != CoreAliasRelation.MustAlias ||
            facts.Compare(counter.ObjectId, receiver.Id) != CoreAliasRelation.MustAlias ||
            facts.Compare(a.Id, counter.Id) != CoreAliasRelation.ProvenDisjoint ||
            facts.AliasProofs.Any(pair => pair.Relation is CoreAliasRelation.MayAlias or CoreAliasRelation.Unknown))
            throw new InvalidDataException($"CWID022 at {pc.Syntax.Span}: unresolved STA receiver or storage alias.");

        bool UsesPinnedRegisters(IFieldReferenceOperation field) =>
            field.Field.RefKind == RefKind.None &&
            (field.Instance is ILocalReferenceOperation alias && SymbolEqualityComparer.Default.Equals(alias.Local, registersAlias) ||
             field.Instance is IPropertyReferenceOperation { Instance: IParameterReferenceOperation cpu } property &&
             SymbolEqualityComparer.Default.Equals(property.Property, registers) &&
             SymbolEqualityComparer.Default.Equals(cpu.Parameter, method.Parameters[1]));

        return new CoreIdentityAdmission(facts, cpus[0].Id,
            receiver.Id, memory.Id, a.Id, counter.Id, pc.Syntax.SpanStart, pc.Syntax.Span.Length);
    }

    private static CoreObjectIdentityAnalysis Analyze(Compilation compilation, IMethodSymbol root,
        IPropertySymbol? pinnedRegisters, CancellationToken cancellationToken, ILocalSymbol? registersAlias = null)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(root);
        cancellationToken.ThrowIfCancellationRequested();
        List<CoreObjectIdentity> objects = new();
        List<CoreStorageIdentity> storage = new();
        List<CoreAliasProof> proofs = new();
        List<CoreIdentityRefusal> refusals = new();
        Dictionary<ISymbol, CoreObjectIdentity> bindings = new(SymbolEqualityComparer.Default);
        Dictionary<string, ITypeSymbol> types = new();
        Dictionary<string, CoreObjectIdentity> registerReceivers = new();
        Dictionary<IObjectCreationOperation, CoreObjectIdentity> allocations =
            new(ReferenceEqualityComparer.Instance);
        int nextOrdinal = 0;

        CoreObjectKind Kind(ITypeSymbol? type)
        {
            string name = type?.Name ?? string.Empty;
            return name switch
            {
                "Cpu" => CoreObjectKind.Cpu,
                "Registers" => CoreObjectKind.Registers,
                "Memory" => CoreObjectKind.Memory,
                "Bus" => CoreObjectKind.Bus,
                _ => CoreObjectKind.Other
            };
        }

        void Refuse(string code, string reason, IOperation? operation)
        {
            SyntaxNode? syntax = operation?.Syntax;
            refusals.Add(new(code, reason, syntax?.Span.Start ?? 0, syntax?.Span.Length ?? 0));
        }

        CoreObjectIdentity Add(string provenance, ITypeSymbol type, CoreObjectKind kind,
            IOperation? operation)
        {
            if (objects.Count >= MaxObjects)
            {
                Refuse("CWID010", $"Finite object bound {MaxObjects} was exceeded.", operation);
                return new("refused", kind, type.ToDisplayString(), provenance, -1);
            }
            CoreObjectIdentity identity = new($"core.obj.{nextOrdinal:x4}", kind,
                type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), provenance, nextOrdinal++);
            objects.Add(identity);
            types.Add(identity.Id, type);
            return identity;
        }

        if (!root.IsStatic && root.ContainingType.IsReferenceType)
        {
            CoreObjectKind receiverKind = Kind(root.ContainingType);
            if (receiverKind != CoreObjectKind.Other)
                bindings[root.ContainingType] = Add("receiver:this", root.ContainingType, receiverKind, null);
        }
        foreach (IParameterSymbol parameter in root.Parameters)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CoreObjectKind kind = Kind(parameter.Type);
            if (kind == CoreObjectKind.Other || parameter.RefKind is RefKind.Ref or RefKind.Out)
                continue;
            if (parameter.Type.IsReferenceType)
                bindings[parameter] = Add($"parameter:{parameter.Ordinal}:{parameter.Name}", parameter.Type, kind, null);
        }

        if (root.DeclaringSyntaxReferences is not [var declaration])
        {
            refusals.Add(new("CWID001", "The selected root must have one source declaration.", 0, 0));
            return new(objects, storage, proofs, refusals);
        }
        SyntaxNode syntax = declaration.GetSyntax(cancellationToken);
        SemanticModel model = compilation.GetSemanticModel(syntax.SyntaxTree);
        IOperation? operation = model.GetOperation(syntax, cancellationToken);
        if (operation is null)
        {
            refusals.Add(new("CWID003", "The selected root body has no Roslyn operation.", syntax.Span.Start, syntax.Span.Length));
            return new(objects, storage, proofs, refusals);
        }

        // Only the STA binder supplies an alias after proving the closed statement
        // sequence. Recheck its declaration on this model and reuse the owner's ID.
        if (registersAlias is not null)
        {
            // At most two direct receiver bindings and the immediate read can
            // precede the scalar copies in the admitted STA prefix.
            var initializer = (operation as IMethodBodyOperation)?.BlockBody?.Operations.Take(3)
                .OfType<IVariableDeclarationGroupOperation>()
                .SelectMany(group => group.Declarations).SelectMany(declaration => declaration.Declarators)
                .SingleOrDefault(item => SymbolEqualityComparer.Default.Equals(item.Symbol, registersAlias))?.Initializer;
            if (registersAlias.RefKind != RefKind.None ||
                initializer?.Value is not IPropertyReferenceOperation { Instance: IParameterReferenceOperation cpu } property ||
                !SymbolEqualityComparer.Default.Equals(registersAlias.Type, property.Type) ||
                !SymbolEqualityComparer.Default.Equals(cpu.Parameter, root.Parameters[1]) ||
                !SymbolEqualityComparer.Default.Equals(property.Property, pinnedRegisters) ||
                Resolve(property) is not { Kind: CoreObjectKind.Registers } receiver)
                Refuse("CWID023", "The STA register alias has no pinned receiver.", operation);
            else
                bindings.Add(registersAlias, receiver);
        }
        new CoreIdentityWalker(cancellationToken, Kind, Add, allocations, bindings,
            Refuse, RecordStorage).Visit(operation);
        if (objects.Count == 0)
            refusals.Add(new("CWID004", "No finite Cpu, Registers, Memory, or Bus identity was found.", syntax.Span.Start, syntax.Span.Length));

        HashSet<(string, string)> disjointOwners = new();
        foreach ((CoreObjectIdentity left, int leftIndex) in objects.Select((value, index) => (value, index)))
            foreach (CoreObjectIdentity right in objects.Skip(leftIndex + 1))
            {
                CoreAliasRelation relation = SeparateClasses(types[left.Id], types[right.Id]) ||
                    left.Provenance.StartsWith("allocation:", StringComparison.Ordinal) &&
                    right.Provenance.StartsWith("allocation:", StringComparison.Ordinal)
                    ? CoreAliasRelation.ProvenDisjoint : CoreAliasRelation.MayAlias;
                if (relation == CoreAliasRelation.ProvenDisjoint)
                {
                    disjointOwners.Add((left.Id, right.Id));
                    disjointOwners.Add((right.Id, left.Id));
                }
                proofs.Add(new(left.Id, right.Id, relation,
                    relation == CoreAliasRelation.ProvenDisjoint
                        ? "Incompatible classes or distinct bounded allocations."
                        : "Distinct formals or paths lack a proof of disjointness.", 0, 0));
            }
        bool independentFields = pinnedRegisters is not null &&
            !pinnedRegisters.Type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
                "System.Runtime.InteropServices.StructLayoutAttribute");
        foreach ((CoreStorageIdentity left, int leftIndex) in storage.Select((value, index) => (value, index)))
            foreach (CoreStorageIdentity right in storage.Skip(leftIndex + 1))
            {
                // Storage IDs are canonical. Repeated accesses are compared by Compare.
                bool separate = left.ObjectId == right.ObjectId
                    ? independentFields && types.TryGetValue(left.ObjectId, out var ownerType) &&
                      SymbolEqualityComparer.Default.Equals(ownerType, pinnedRegisters?.Type)
                    : disjointOwners.Contains((left.ObjectId, right.ObjectId));
                CoreAliasRelation relation = separate ? CoreAliasRelation.ProvenDisjoint : CoreAliasRelation.MayAlias;
                proofs.Add(new(left.Id, right.Id, relation,
                    separate ? "Distinct owners or non-overlapping register fields."
                        : "Storage paths lack a proof of disjointness.", 0, 0));
            }
        return new(objects.AsReadOnly(), storage.AsReadOnly(), proofs.AsReadOnly(), refusals.AsReadOnly());

        static bool SeparateClasses(ITypeSymbol left, ITypeSymbol right)
        {
            if (left.TypeKind != TypeKind.Class || right.TypeKind != TypeKind.Class) return false;
            static bool DerivesFrom(ITypeSymbol type, ITypeSymbol candidate)
            {
                for (ITypeSymbol? current = type; current != null; current = current.BaseType)
                    if (SymbolEqualityComparer.Default.Equals(current, candidate)) return true;
                return false;
            }
            return !DerivesFrom(left, right) && !DerivesFrom(right, left);
        }

        void AddStorage(CoreObjectIdentity owner, IFieldSymbol field, string path, IOperation reference)
        {
            if (storage.Count >= MaxStorage)
            {
                Refuse("CWID011", $"Finite storage bound {MaxStorage} was exceeded.", reference);
                return;
            }
            string id = $"{owner.Id}.storage.{path}";
            if (storage.Any(item => item.Id == id)) return;
            storage.Add(new(id, owner.Id, path,
                field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
        }

        CoreObjectIdentity? Resolve(IOperation? value, int depth = 0)
        {
            if (depth > MaxDepth)
            {
                Refuse("CWID020", $"Object path depth exceeds the finite bound {MaxDepth}.", value);
                return null;
            }
            value = TransactionStorageIdentity.StripIdentity(value);
            return value switch
            {
                ILocalReferenceOperation local => bindings.GetValueOrDefault(local.Local),
                IParameterReferenceOperation parameter => bindings.GetValueOrDefault(parameter.Parameter),
                IInstanceReferenceOperation => bindings.Values.FirstOrDefault(item => item.Provenance == "receiver:this"),
                IObjectCreationOperation creation => allocations.GetValueOrDefault(creation),
                IPropertyReferenceOperation property when pinnedRegisters is not null &&
                    SymbolEqualityComparer.Default.Equals(property.Property, pinnedRegisters) &&
                    property.Instance is IParameterReferenceOperation parameter &&
                    bindings.TryGetValue(parameter.Parameter, out var cpu) && cpu.Kind == CoreObjectKind.Cpu =>
                    RegistersOf(cpu, property),
                _ => null
            };
        }

        CoreObjectIdentity? RegistersOf(CoreObjectIdentity cpu, IPropertyReferenceOperation property)
        {
            if (property.Type is not { TypeKind: TypeKind.Class } type || property.Property.ReturnsByRef ||
                property.Property.ReturnsByRefReadonly || property.Property.IsVirtual || property.Property.IsOverride)
            {
                Refuse("CWID023", "A register copy or unpinned getter cannot supply persistent storage.", property);
                return null;
            }
            if (!registerReceivers.TryGetValue(cpu.Id, out var registers))
            {
                registers = Add($"{cpu.Id}.Registers", type, CoreObjectKind.Registers, property);
                registerReceivers.Add(cpu.Id, registers);
            }
            return registers;
        }

        void RecordStorage(IFieldReferenceOperation field)
        {
            CoreObjectIdentity? owner = Resolve(field.Instance);
            if (owner is null)
            {
                Refuse("CWID021", "A storage reference has no finite receiver identity.", field);
                return;
            }
            AddStorage(owner, field.Field, StoragePath(field.Field), field);
        }

    }

    // This is the single-root reader seam. It consumes the finite identity analysis
    // before any boundary is exposed to a reader or scheduler.
    private static void RequireSingleRootIdentityJoin(CoreObjectIdentityAnalysis facts,
        CoreObjectIdentity? memory, CoreObjectIdentity? registers, CoreStorageIdentity? accumulator,
        CoreStorageIdentity? programCounter, IFieldReferenceOperation accumulatorReference,
        IFieldReferenceOperation programCounterReference, IParameterReferenceOperation readMemory,
        IOperation? writeMemory)
    {
        if (!facts.Accepted || memory is null || memory.Kind != CoreObjectKind.Memory ||
            registers is null || registers.Kind != CoreObjectKind.Registers ||
            accumulator is null || programCounter is null ||
            facts.Compare(accumulator.ObjectId, registers.Id) != CoreAliasRelation.MustAlias ||
            facts.Compare(programCounter.ObjectId, registers.Id) != CoreAliasRelation.MustAlias ||
            facts.Compare(accumulator.Id, programCounter.Id) != CoreAliasRelation.ProvenDisjoint ||
            writeMemory is not IParameterReferenceOperation target ||
            !SymbolEqualityComparer.Default.Equals(readMemory.Parameter, target.Parameter) ||
            accumulatorReference.Syntax.Span.Length <= 0 || programCounterReference.Syntax.Span.Length <= 0 ||
            readMemory.Syntax.Span.Length <= 0 || writeMemory.Syntax.Span.Length <= 0 ||
            facts.AliasProofs.Any(pair => pair.Relation is CoreAliasRelation.MayAlias or CoreAliasRelation.Unknown))
            throw new InvalidDataException($"CWID026 at {programCounterReference.Syntax.Span}: unresolved single-root identity join.");
    }
}

internal sealed class CoreIdentityWalker : OperationWalker
{
    private readonly CancellationToken token;
    private readonly Func<ITypeSymbol?, CoreObjectKind> kind;
    private readonly Func<string, ITypeSymbol, CoreObjectKind, IOperation?, CoreObjectIdentity> add;
    private readonly Dictionary<IObjectCreationOperation, CoreObjectIdentity> allocations;
    private readonly Dictionary<ISymbol, CoreObjectIdentity> bindings;
    private readonly Action<string, string, IOperation?> refuse;
    private readonly Action<IFieldReferenceOperation> recordStorage;

    internal CoreIdentityWalker(CancellationToken token, Func<ITypeSymbol?, CoreObjectKind> kind,
        Func<string, ITypeSymbol, CoreObjectKind, IOperation?, CoreObjectIdentity> add,
        Dictionary<IObjectCreationOperation, CoreObjectIdentity> allocations,
        Dictionary<ISymbol, CoreObjectIdentity> bindings, Action<string, string, IOperation?> refuse,
        Action<IFieldReferenceOperation> recordStorage)
    {
        this.token = token;
        this.kind = kind;
        this.add = add;
        this.allocations = allocations;
        this.bindings = bindings;
        this.refuse = refuse;
        this.recordStorage = recordStorage;
    }

    public override void VisitObjectCreation(IObjectCreationOperation operation)
    {
        token.ThrowIfCancellationRequested();
        CoreObjectKind objectKind = kind(operation.Type);
        if (objectKind != CoreObjectKind.Other && operation.Type is { IsReferenceType: true })
        {
            CoreObjectIdentity identity = add($"allocation:{operation.Syntax.SyntaxTree.FilePath}:{operation.Syntax.Span.Start}",
                operation.Type, objectKind, operation);
            allocations[operation] = identity;
            if (operation.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declaration })
                bindings[declaration.Symbol] = identity;
        }
        base.VisitObjectCreation(operation);
    }

    public override void VisitFieldReference(IFieldReferenceOperation operation)
    {
        recordStorage(operation);
        base.VisitFieldReference(operation);
    }

    public override void VisitSimpleAssignment(ISimpleAssignmentOperation operation)
    {
        if (operation.Target is ILocalReferenceOperation local &&
            kind(local.Local.Type) != CoreObjectKind.Other && local.Local.Type.IsReferenceType)
            refuse("CWID032", "Reassignment of an identity-bearing local has no proven object binding.", operation);
        if (operation.IsRef)
            refuse("CWID032", "A ref assignment cannot preserve a by-value storage identity.", operation);
        base.VisitSimpleAssignment(operation);
    }

    public override void VisitVariableDeclarator(IVariableDeclaratorOperation operation)
    {
        // A ref local can alias scalar fields as well as object references. The
        // bounded identity graph tracks only by-value bindings for both.
        if (operation.Symbol.RefKind != RefKind.None)
            refuse("CWID032", "A ref local has no proven by-value storage binding.", operation);
        base.VisitVariableDeclarator(operation);
    }

    public override void VisitArgument(IArgumentOperation operation)
    {
        if (operation.Parameter is { RefKind: not RefKind.None })
            refuse("CWID032", "A by-reference argument can escape the bounded storage identity.", operation);
        base.VisitArgument(operation);
    }

    public override void VisitDynamicInvocation(IDynamicInvocationOperation operation)
    {
        refuse("CWID030", "Dynamic invocation has no finite object identity.", operation);
        base.VisitDynamicInvocation(operation);
    }

    public override void VisitInvocation(IInvocationOperation operation)
    {
        if (operation.IsVirtual || operation.TargetMethod.IsAbstract ||
            operation.TargetMethod.ContainingType.TypeKind == TypeKind.Interface)
            refuse("CWID031", "Virtual, abstract or interface dispatch has no pinned finite receiver identity.", operation);
        base.VisitInvocation(operation);
    }
}
