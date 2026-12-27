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
}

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
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(root);
        cancellationToken.ThrowIfCancellationRequested();
        List<CoreObjectIdentity> objects = new();
        List<CoreStorageIdentity> storage = new();
        List<CoreAliasProof> proofs = new();
        List<CoreIdentityRefusal> refusals = new();
        Dictionary<ISymbol, CoreObjectIdentity> bindings = new(SymbolEqualityComparer.Default);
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

        new CoreIdentityWalker(cancellationToken, Kind, Add, allocations, bindings,
            Refuse, RecordStorage).Visit(operation);
        if (objects.Count == 0)
            refusals.Add(new("CWID004", "No finite Cpu, Registers, Memory, or Bus identity was found.", syntax.Span.Start, syntax.Span.Length));

        foreach ((CoreObjectIdentity left, int leftIndex) in objects.Select((value, index) => (value, index)))
            foreach (CoreObjectIdentity right in objects.Skip(leftIndex + 1))
            {
                CoreAliasRelation relation = left.Provenance.StartsWith("allocation:", StringComparison.Ordinal) &&
                    right.Provenance.StartsWith("allocation:", StringComparison.Ordinal)
                    ? CoreAliasRelation.ProvenDisjoint : CoreAliasRelation.MayAlias;
                proofs.Add(new(left.Id, right.Id, relation,
                    relation == CoreAliasRelation.ProvenDisjoint
                        ? "Distinct bounded allocation sites cannot denote the same object."
                        : "Distinct formals or paths lack a proof of disjointness.", 0, 0));
            }
        foreach ((CoreStorageIdentity left, int leftIndex) in storage.Select((value, index) => (value, index)))
            foreach (CoreStorageIdentity right in storage.Skip(leftIndex + 1))
            {
                CoreAliasRelation relation = left.ObjectId == right.ObjectId && left.FieldPath == right.FieldPath
                    ? CoreAliasRelation.MustAlias
                    : objects.FirstOrDefault(item => item.Id == left.ObjectId)?.Provenance.StartsWith("allocation:", StringComparison.Ordinal) == true &&
                      objects.FirstOrDefault(item => item.Id == right.ObjectId)?.Provenance.StartsWith("allocation:", StringComparison.Ordinal) == true
                        ? CoreAliasRelation.ProvenDisjoint : CoreAliasRelation.MayAlias;
                proofs.Add(new(left.Id, right.Id, relation,
                    relation == CoreAliasRelation.MustAlias
                        ? "The same object and field path are referenced."
                        : relation == CoreAliasRelation.ProvenDisjoint
                            ? "Storage belongs to distinct bounded allocation sites."
                            : "Storage paths lack a proof of disjointness.", 0, 0));
            }
        return new(objects.AsReadOnly(), storage.AsReadOnly(), proofs.AsReadOnly(), refusals.AsReadOnly());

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
                IFieldReferenceOperation field when Resolve(field.Instance, depth + 1) is { } owner =>
                    bindings.TryGetValue(field.Field, out CoreObjectIdentity? bound) ? bound : owner,
                _ => null
            };
        }

        void RecordStorage(IFieldReferenceOperation field)
        {
            CoreObjectIdentity? owner = Resolve(field.Instance);
            if (owner is null)
            {
                Refuse("CWID021", "A storage reference has no finite receiver identity.", field);
                return;
            }
            AddStorage(owner, field.Field, field.Field.Name, field);
        }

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

    public override void VisitDynamicInvocation(IDynamicInvocationOperation operation)
    {
        refuse("CWID030", "Dynamic invocation has no finite object identity.", operation);
        base.VisitDynamicInvocation(operation);
    }

    public override void VisitInvocation(IInvocationOperation operation)
    {
        if (operation.TargetMethod is { IsVirtual: true, IsAbstract: true } ||
            operation.TargetMethod.ContainingType.TypeKind == TypeKind.Interface)
            refuse("CWID031", "Abstract or interface dispatch has no pinned finite receiver identity.", operation);
        base.VisitInvocation(operation);
    }
}
