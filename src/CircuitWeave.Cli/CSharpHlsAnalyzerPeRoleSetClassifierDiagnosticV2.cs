using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Collections.Immutable;

namespace CircuitWeave.Cli;

/// <summary>
/// Diagnostic-only bounded PE role-set classifier. Unlike V1, it preserves assemblies that
/// independently implement both Roslyn diagnostic-analyzer and source-generator contracts.
/// It never infers an SDK/support role from a filename or path and is not admission evidence.
/// </summary>
public static class CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2
{
    public const string Schema = "circuitweave.csharp-hls-analyzer-pe-role-set-classification/v2";
    public const string Qualification = "DiagnosticOnly";
    public const string Admission = "NotAdmitted";
    public const int MaximumImageBytes = 64 * 1024 * 1024;
    public const int MaximumClosureImages = 256;
    public const long MaximumClosureBytes = 256L * 1024 * 1024;
    public const int MaximumAliases = 64;
    public const int MaximumTraversalSteps = 100_000;
    public const int MaximumTypeDefinitionsPerImage = 250_000;
    public const int MaximumExportedTypesPerImage = 250_000;
    public const int MaximumTypeForwarderSteps = 64;
    public const int MaximumUnresolvedEdges = 2048;
    public const int MaximumTypeSpecificationSignatureBytes = 512;

    private const string DiagnosticAnalyzer = "Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer";
    private const string SourceGenerator = "Microsoft.CodeAnalysis.ISourceGenerator";
    private const string IncrementalGenerator = "Microsoft.CodeAnalysis.IIncrementalGenerator";
    private const TypeAttributes ForwarderFlag = (TypeAttributes)0x00200000;

    /// <summary>Classify one pinned PE image against exact caller-pinned dependency bytes and observed aliases.</summary>
    public static CSharpHlsAnalyzerPeRoleSetClassificationV2 Classify(
        string path,
        ReadOnlyMemory<byte> image,
        string expectedSha256,
        IReadOnlyList<CSharpHlsAnalyzerPeClosureImage> pinnedClosure,
        IReadOnlyList<CSharpHlsAnalyzerPeReferenceAlias> observedAliases)
    {
        string actualSha = Sha(image.Span);
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || path.Any(char.IsControl))
            return Refused(path ?? string.Empty, actualSha, "InvalidInputPath");
        if (!IsSha(expectedSha256) || !Eq(actualSha, expectedSha256))
            return Refused(path, actualSha, "InputShaMismatch");
        if (image.Length is < 128 or > MaximumImageBytes || pinnedClosure is null || observedAliases is null ||
            pinnedClosure.Count > MaximumClosureImages || observedAliases.Count > MaximumAliases)
            return Refused(path, actualSha, "ImageOrClosureLimitExceeded");

        try
        {
            using Resolver resolver = new Resolver(pinnedClosure, observedAliases);
            using AssemblyImage root = new(image.ToArray());
            if (!root.Valid)
                return Unknown(path, actualSha, "MalformedOrNonManagedPE");
            if (root.Metadata.TypeDefinitions.Count > MaximumTypeDefinitionsPerImage)
                return Refused(path, actualSha, "TypeDefinitionLimitExceeded");

            WalkState state = new WalkState();
            foreach (TypeDefinitionHandle type in root.Metadata.TypeDefinitions)
            {
                if (state.Steps >= MaximumTraversalSteps)
                {
                    state.Unresolved = true;
                    state.LimitReached = true;
                    break;
                }
                state.RootType = root.TypeName(type);
                WalkType(root, type, resolver, state, new HashSet<string>(StringComparer.Ordinal), 0);
            }

            string[] roles = state.Roles.Order(StringComparer.Ordinal).ToArray();
            string classification = roles.Length == 0 ? "Unknown" : state.Unresolved ? "Partial" : "Complete";
            string reason = state.LimitReached ? "TraversalLimitExceeded" :
                state.Unresolved ? roles.Length == 0 ? "UnresolvedMetadataAncestry" : "PartiallyResolvedMetadataAncestry" :
                roles.Length == 0 ? "NoRecognizedRoslynRole" : "ResolvedRoslynRoleSet";
            return new(Schema, Qualification, Admission, path, actualSha, roles, classification, reason,
                state.DecodedGenericTypeSpecificationCount, state.UnresolvedEdges.ToArray(),
                state.UnresolvedEdgeCount > state.UnresolvedEdges.Count);
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or InvalidDataException or
            ArgumentException or InvalidOperationException or OverflowException)
        {
            string detail = new string(ex.Message.Where(c => !char.IsControl(c)).Take(192).ToArray());
            return Refused(path, actualSha, "MalformedOrUnresolvedMetadata:" + ex.GetType().Name + ":" + detail);
        }
    }

    private static void WalkType(AssemblyImage image, TypeDefinitionHandle handle, Resolver resolver,
        WalkState state, HashSet<string> active, int depth)
    {
        if (!Step(state, depth)) return;
        TypeDefinition type = image.Metadata.GetTypeDefinition(handle);
        string identity = image.Identity + "|" + image.TypeName(handle);
        if (!active.Add(identity)) { state.Unresolved = true; return; }
        try
        {
            foreach (InterfaceImplementationHandle ih in type.GetInterfaceImplementations())
            {
                if (!Step(state, depth)) return;
                WalkEntity(image, image.Metadata.GetInterfaceImplementation(ih).Interface, "interface", resolver, state, active, depth + 1);
            }
            if (!type.BaseType.IsNil)
                WalkEntity(image, type.BaseType, "base", resolver, state, active, depth + 1);
        }
        finally { active.Remove(identity); }
    }

    private static void WalkEntity(AssemblyImage source, EntityHandle entity, string relation, Resolver resolver,
        WalkState state, HashSet<string> active, int depth)
    {
        if (!Step(state, depth)) return;
        if (entity.Kind == HandleKind.TypeDefinition)
        {
            WalkType(source, (TypeDefinitionHandle)entity, resolver, state, active, depth + 1);
            return;
        }
        if (entity.Kind == HandleKind.TypeSpecification)
        {
            TypeSpecification specification = source.Metadata.GetTypeSpecification((TypeSpecificationHandle)entity);
            byte[] signatureBytes = source.Metadata.GetBlobBytes(specification.Signature);
            if (signatureBytes.Length is 0 or > MaximumTypeSpecificationSignatureBytes)
            {
                MarkUnresolved(source, "TypeSpecification", relation, "TypeSpecificationSignatureLimit", state);
                return;
            }
            SignatureType decoded = specification.DecodeSignature(SignatureTypeProvider.Instance, genericContext: null);
            if (decoded is GenericInstantiationSignatureType { GenericType: NamedSignatureType named })
            {
                // Generic arguments do not change the generic definition's base/interface ancestry.
                // Their signature is still structurally decoded, but only the exact generic type
                // definition is followed. Nested TypeRef scopes remain fail-closed in WalkEntity.
                state.DecodedGenericTypeSpecificationCount++;
                WalkEntity(source, named.Handle, relation, resolver, state, active, depth + 1);
                return;
            }
            MarkUnresolved(source, "TypeSpecification:" + decoded.Shape, relation,
                "UnsupportedTypeSpecificationForm", state);
            return;
        }
        if (entity.Kind != HandleKind.TypeReference)
        {
            MarkUnresolved(source, entity.Kind.ToString(), relation, "UnsupportedEntityKind", state);
            return;
        }

        TypeReferenceHandle referenceHandle = (TypeReferenceHandle)entity;
        if (!TryDescribeTypeReference(source, referenceHandle, out string assemblyIdentity,
                out string fullName, out string failure))
        {
            MarkUnresolved(source, "TypeReference:" + fullName, relation, failure, state);
            return;
        }
        if (fullName is "System.Object" or "System.ValueType" or "System.Enum" or "System.MulticastDelegate") return;
        if (!resolver.TryResolve(source.Identity, assemblyIdentity, out AssemblyImage? target) || target is null)
        {
            MarkUnresolved(source, "TypeReference:" + assemblyIdentity + ":" + fullName, relation, "MissingExactImage", state);
            return;
        }
        AssemblyImage? resolvedImage = null;
        TypeDefinitionHandle targetType = default;
        string resolutionFailure = string.Empty;
        bool typeResolved = target.Valid && resolver.TryResolveType(target, fullName,
            out resolvedImage, out targetType, out resolutionFailure);
        if (!typeResolved || resolvedImage is null)
        {
            MarkUnresolved(source, "TypeReference:" + assemblyIdentity + ":" + fullName, relation,
                resolutionFailure.Length == 0 ? "MissingTargetType" : resolutionFailure, state);
            return;
        }

        if (fullName == DiagnosticAnalyzer) { state.Roles.Add("DiagnosticAnalyzer"); return; }
        if (fullName == SourceGenerator) { state.Roles.Add("SourceGenerator"); return; }
        if (fullName == IncrementalGenerator) { state.Roles.Add("SourceGenerator"); return; }
        WalkType(resolvedImage, targetType, resolver, state, active, depth + 1);
    }

    private static bool Step(WalkState state, int depth)
    {
        if (depth > 64 || ++state.Steps > MaximumTraversalSteps)
        {
            state.Unresolved = true;
            state.LimitReached = true;
            return false;
        }
        return true;
    }

    private static void MarkUnresolved(AssemblyImage source, string target, string relation, string reason, WalkState state)
    {
        state.Unresolved = true;
        state.UnresolvedEdgeCount++;
        if (state.UnresolvedEdges.Count < MaximumUnresolvedEdges)
            state.UnresolvedEdges.Add(new(source.Identity, state.RootType, relation, target, reason));
    }

    private static bool TryDescribeTypeReference(AssemblyImage source, TypeReferenceHandle handle,
        out string assemblyIdentity, out string fullName, out string failure)
    {
        string foundAssemblyIdentity = string.Empty;
        string foundFullName = string.Empty;
        string foundFailure = string.Empty;
        HashSet<TypeReferenceHandle> active = new HashSet<TypeReferenceHandle>();
        bool success = Visit(handle, 0);
        assemblyIdentity = foundAssemblyIdentity;
        fullName = foundFullName;
        failure = foundFailure;
        return success;

        bool Visit(TypeReferenceHandle current, int depth)
        {
            if (depth > 64 || !active.Add(current))
            {
                foundFailure = depth > 64 ? "NestedScopeLimitExceeded" : "NestedScopeCycle";
                return false;
            }
            try
            {
                TypeReference reference = source.Metadata.GetTypeReference(current);
                string localName = source.Metadata.GetString(reference.Name);
                if (reference.ResolutionScope.Kind == HandleKind.AssemblyReference)
                {
                    AssemblyReference ar = source.Metadata.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope);
                    foundAssemblyIdentity = AssemblyIdentity(source.Metadata.GetString(ar.Name), ar.Version,
                        ar.Culture.IsNil ? "neutral" : source.Metadata.GetString(ar.Culture),
                        PublicKeyToken(source.Metadata.GetBlobBytes(ar.PublicKeyOrToken), (ar.Flags & AssemblyFlags.PublicKey) != 0));
                    string ns = reference.Namespace.IsNil ? string.Empty : source.Metadata.GetString(reference.Namespace);
                    foundFullName = ns.Length == 0 ? localName : ns + "." + localName;
                    return true;
                }
                if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
                {
                    if (!reference.Namespace.IsNil && source.Metadata.GetString(reference.Namespace).Length != 0)
                    {
                        foundFailure = "NestedReferenceNamespaceUnsupported";
                        foundFullName = localName;
                        return false;
                    }
                    if (!Visit((TypeReferenceHandle)reference.ResolutionScope, depth + 1))
                    {
                        foundFullName = foundFullName.Length == 0 ? localName : foundFullName + "+" + localName;
                        return false;
                    }
                    foundFullName += "+" + localName;
                    return true;
                }
                foundFailure = "UnsupportedResolutionScope:" + reference.ResolutionScope.Kind;
                foundFullName = localName;
                return false;
            }
            finally { active.Remove(current); }
        }
    }

    private static CSharpHlsAnalyzerPeRoleSetClassificationV2 Refused(string path, string sha, string reason) =>
        new(Schema, Qualification, Admission, path, sha, [], "Refused", reason, 0, [], false);
    private static CSharpHlsAnalyzerPeRoleSetClassificationV2 Unknown(string path, string sha, string reason) =>
        new(Schema, Qualification, Admission, path, sha, [], "Unknown", reason, 0, [], false);
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private sealed class WalkState
    {
        public HashSet<string> Roles { get; } = new(StringComparer.Ordinal);
        public bool Unresolved;
        public bool LimitReached;
        public int Steps;
        public string RootType = string.Empty;
        public int UnresolvedEdgeCount;
        public int DecodedGenericTypeSpecificationCount;
        public List<CSharpHlsAnalyzerPeUnresolvedEdgeV2> UnresolvedEdges { get; } = [];
    }

    private abstract record SignatureType(string Shape);
    private sealed record NamedSignatureType(EntityHandle Handle) : SignatureType("NamedType");
    private sealed record GenericInstantiationSignatureType(SignatureType GenericType,
        ImmutableArray<SignatureType> TypeArguments) : SignatureType("GenericInstantiation");
    private sealed record OtherSignatureType(string Kind) : SignatureType(Kind);

    private sealed class SignatureTypeProvider : ISignatureTypeProvider<SignatureType, object?>
    {
        public static SignatureTypeProvider Instance { get; } = new();
        public SignatureType GetArrayType(SignatureType elementType, ArrayShape shape) => new OtherSignatureType("Array");
        public SignatureType GetByReferenceType(SignatureType elementType) => new OtherSignatureType("ByReference");
        public SignatureType GetFunctionPointerType(MethodSignature<SignatureType> signature) => new OtherSignatureType("FunctionPointer");
        public SignatureType GetGenericInstantiation(SignatureType genericType, ImmutableArray<SignatureType> typeArguments) =>
            new GenericInstantiationSignatureType(genericType, typeArguments);
        public SignatureType GetGenericMethodParameter(object? genericContext, int index) => new OtherSignatureType("GenericMethodParameter");
        public SignatureType GetGenericTypeParameter(object? genericContext, int index) => new OtherSignatureType("GenericTypeParameter");
        public SignatureType GetModifiedType(SignatureType modifier, SignatureType unmodifiedType, bool isRequired) =>
            new OtherSignatureType(isRequired ? "RequiredModifier" : "OptionalModifier");
        public SignatureType GetPinnedType(SignatureType elementType) => new OtherSignatureType("Pinned");
        public SignatureType GetPointerType(SignatureType elementType) => new OtherSignatureType("Pointer");
        public SignatureType GetPrimitiveType(PrimitiveTypeCode typeCode) => new OtherSignatureType("Primitive:" + typeCode);
        public SignatureType GetSZArrayType(SignatureType elementType) => new OtherSignatureType("SzArray");
        public SignatureType GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            new NamedSignatureType(handle);
        public SignatureType GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
            new NamedSignatureType(handle);
        public SignatureType GetTypeFromSpecification(MetadataReader reader, object? genericContext,
            TypeSpecificationHandle handle, byte rawTypeKind) => new OtherSignatureType("NestedTypeSpecification");
    }

    private sealed class Resolver : IDisposable
    {
        private readonly Dictionary<string, AssemblyImage> _images = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<AssemblyImage> _ownedImages = [];
        private readonly Dictionary<string, AssemblyImage> _aliases = new(StringComparer.Ordinal);

        public Resolver(IReadOnlyList<CSharpHlsAnalyzerPeClosureImage> closure,
            IReadOnlyList<CSharpHlsAnalyzerPeReferenceAlias> observedAliases)
        {
            try
            {
                long totalBytes = 0;
                foreach (CSharpHlsAnalyzerPeClosureImage item in closure)
                {
                    if (item.Bytes.Length is < 128 or > MaximumImageBytes || _images.Count >= MaximumClosureImages)
                        throw new InvalidDataException("Pinned closure image limit exceeded.");
                    totalBytes = checked(totalBytes + item.Bytes.Length);
                    if (totalBytes > MaximumClosureBytes) throw new InvalidDataException("Pinned closure byte limit exceeded.");
                    string actualSha = Sha(item.Bytes.Span);
                    if (!IsSha(item.Sha256) || !Eq(actualSha, item.Sha256))
                        throw new InvalidDataException("Pinned closure image SHA-256 mismatch.");

                    AssemblyImage parsed = new(item.Bytes.ToArray());
                    if (!parsed.Valid || !_images.TryAdd(parsed.Identity, parsed))
                    {
                        parsed.Dispose();
                        throw new InvalidDataException("Pinned closure contains malformed or duplicate assembly identity.");
                    }
                    _ownedImages.Add(parsed);
                }

                HashSet<string> aliasKeys = new(StringComparer.Ordinal);
                foreach (CSharpHlsAnalyzerPeReferenceAlias alias in observedAliases)
                {
                    if (alias.EventId != 291 || !alias.Success ||
                        string.IsNullOrWhiteSpace(alias.RequestingAssemblyIdentity) || alias.RequestingAssemblyIdentity.Length > 1024 ||
                        string.IsNullOrWhiteSpace(alias.RequestedAssemblyIdentity) || alias.RequestedAssemblyIdentity.Length > 1024 ||
                        string.IsNullOrWhiteSpace(alias.TargetAssemblyIdentity) || alias.TargetAssemblyIdentity.Length > 1024 ||
                        string.IsNullOrWhiteSpace(alias.ResultPath) || alias.ResultPath.Length > 4096 || !Path.IsPathFullyQualified(alias.ResultPath) ||
                        alias.ResultByteLength < 128 || !IsSha(alias.TargetSha256) ||
                        !_images.TryGetValue(CanonicalIdentity(alias.TargetAssemblyIdentity), out AssemblyImage? target) || target is null ||
                        target.BytesLength != alias.ResultByteLength || !Eq(target.Sha256, alias.TargetSha256))
                        throw new InvalidDataException("Observed reference alias is malformed or its exact target is not pinned.");
                    string key = AliasKey(alias.RequestingAssemblyIdentity, alias.RequestedAssemblyIdentity);
                    if (!aliasKeys.Add(key)) throw new InvalidDataException("Duplicate requester/request alias.");
                    _aliases.Add(key, target);
                }
            }
            catch { Dispose(); throw; }
        }

        public bool TryResolve(string requester, string requested, out AssemblyImage? image)
        {
            if (_images.TryGetValue(CanonicalIdentity(requested), out image)) return true;
            return _aliases.TryGetValue(AliasKey(requester, requested), out image);
        }

        public bool TryResolveType(AssemblyImage startingImage, string fullName,
            out AssemblyImage? resolvedImage, out TypeDefinitionHandle type,
            out string failure)
        {
            resolvedImage = null;
            type = default;
            failure = string.Empty;
            AssemblyImage current = startingImage;
            HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
            for (int step = 0; step < MaximumTypeForwarderSteps; step++)
            {
                string visitKey = current.Identity + "\0" + fullName;
                if (!visited.Add(visitKey))
                {
                    failure = "TypeForwarderCycle";
                    return false;
                }
                if (current.TryFindType(fullName, out type))
                {
                    resolvedImage = current;
                    return true;
                }
                if (current.IsAmbiguousType(fullName))
                {
                    failure = "AmbiguousForwardedType";
                    return false;
                }
                if (!current.TryGetForwarder(fullName, out string targetIdentity, out bool ambiguous))
                {
                    failure = ambiguous ? "AmbiguousTypeForwarder" : "MissingTargetType";
                    return false;
                }
                if (!_images.TryGetValue(CanonicalIdentity(targetIdentity), out AssemblyImage? next) || next is null)
                {
                    failure = "MissingForwardedAssembly";
                    return false;
                }
                current = next;
            }
            failure = "TypeForwarderLimitExceeded";
            return false;
        }

        private static string AliasKey(string requester, string requested) => CanonicalIdentity(requester) + "\0" + CanonicalIdentity(requested);
        public void Dispose() { foreach (AssemblyImage image in _ownedImages) image.Dispose(); }
    }

    private sealed class AssemblyImage : IDisposable
    {
        private readonly MemoryStream _stream;
        private readonly PEReader? _pe;
        private readonly Dictionary<string, TypeDefinitionHandle> _types = new(StringComparer.Ordinal);
        private readonly HashSet<string> _ambiguousTypes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _forwarders = new(StringComparer.Ordinal);
        private readonly HashSet<string> _ambiguousForwarders = new(StringComparer.Ordinal);
        public MetadataReader Metadata { get; } = null!;
        public bool Valid { get; }
        public string Identity { get; } = string.Empty;
        public long BytesLength { get; }
        public string Sha256 { get; }

        public AssemblyImage(byte[] bytes)
        {
            BytesLength = bytes.LongLength;
            Sha256 = Sha(bytes);
            _stream = new MemoryStream(bytes, writable: false);
            try
            {
                _pe = new PEReader(_stream);
                if (!_pe.HasMetadata) return;
                Metadata = _pe.GetMetadataReader();
                if (!Metadata.IsAssembly || Metadata.TypeDefinitions.Count > MaximumTypeDefinitionsPerImage ||
                    Metadata.ExportedTypes.Count > MaximumExportedTypesPerImage) return;
                AssemblyDefinition def = Metadata.GetAssemblyDefinition();
                string name = Metadata.GetString(def.Name);
                string culture = def.Culture.IsNil ? "neutral" : Metadata.GetString(def.Culture);
                string token = PublicKeyToken(Metadata.GetBlobBytes(def.PublicKey), hasFullPublicKey: true);
                Identity = AssemblyIdentity(name, def.Version, culture, token);
                foreach (TypeDefinitionHandle type in Metadata.TypeDefinitions)
                {
                    string fullName = TypeName(type);
                    if (!_types.TryAdd(fullName, type)) _ambiguousTypes.Add(fullName);
                }
                foreach (ExportedTypeHandle exportedHandle in Metadata.ExportedTypes)
                {
                    ExportedType exported = Metadata.GetExportedType(exportedHandle);
                    if ((exported.Attributes & ForwarderFlag) == 0) continue;
                    string forwardedName = ExportedTypeName(exportedHandle, new HashSet<ExportedTypeHandle>(), 0);
                    if (!TryGetForwarderTarget(exportedHandle, new HashSet<ExportedTypeHandle>(), 0,
                            out string targetIdentity))
                    {
                        _ambiguousForwarders.Add(forwardedName);
                        continue;
                    }
                    if (!_forwarders.TryAdd(forwardedName, targetIdentity)) _ambiguousForwarders.Add(forwardedName);
                }
                foreach (string forwardedTypeName in _forwarders.Keys.Concat(_ambiguousForwarders))
                    if (_types.ContainsKey(forwardedTypeName)) _ambiguousTypes.Add(forwardedTypeName);
                Valid = true;
            }
            catch { _pe?.Dispose(); _stream.Dispose(); throw; }
        }

        public string TypeName(TypeDefinitionHandle handle) => TypeName(handle, new HashSet<TypeDefinitionHandle>(), 0);

        private string TypeName(TypeDefinitionHandle handle, HashSet<TypeDefinitionHandle> active, int depth)
        {
            if (depth > 64 || !active.Add(handle))
                throw new InvalidDataException(depth > 64 ? "Nested type definition depth exceeded." : "Nested type definition cycle.");
            try
            {
            TypeDefinition type = Metadata.GetTypeDefinition(handle);
            string localName = Metadata.GetString(type.Name);
            TypeDefinitionHandle declaringType = type.GetDeclaringType();
                return declaringType.IsNil ? TypeName(type.Namespace, type.Name) :
                    TypeName(declaringType, active, depth + 1) + "+" + localName;
            }
            finally { active.Remove(handle); }
        }

        public string TypeName(StringHandle ns, StringHandle name)
        {
            string local = Metadata.GetString(name), space = ns.IsNil ? string.Empty : Metadata.GetString(ns);
            return space.Length == 0 ? local : space + "." + local;
        }

        public bool TryFindType(string fullName, out TypeDefinitionHandle result)
        {
            if (!_ambiguousTypes.Contains(fullName) && _types.TryGetValue(fullName, out result)) return true;
            result = default;
            return false;
        }

        public bool IsAmbiguousType(string fullName) => _ambiguousTypes.Contains(fullName);

        public bool TryGetForwarder(string fullName, out string targetIdentity, out bool ambiguous)
        {
            ambiguous = _ambiguousForwarders.Contains(fullName);
            if (!ambiguous && _forwarders.TryGetValue(fullName, out targetIdentity!)) return true;
            targetIdentity = string.Empty;
            return false;
        }

        private string ExportedTypeName(ExportedTypeHandle handle,
            HashSet<ExportedTypeHandle> active, int depth)
        {
            if (depth > 64 || !active.Add(handle))
                throw new InvalidDataException(depth > 64 ? "Exported type nesting depth exceeded." : "Exported type nesting cycle.");
            try
            {
                ExportedType exported = Metadata.GetExportedType(handle);
                if (exported.Implementation.Kind == HandleKind.ExportedType)
                    return ExportedTypeName((ExportedTypeHandle)exported.Implementation, active, depth + 1) + "+" +
                        Metadata.GetString(exported.Name);
                return TypeName(exported.Namespace, exported.Name);
            }
            finally { active.Remove(handle); }
        }

        private bool TryGetForwarderTarget(ExportedTypeHandle handle,
            HashSet<ExportedTypeHandle> active, int depth, out string targetIdentity)
        {
            targetIdentity = string.Empty;
            if (depth > 64 || !active.Add(handle)) return false;
            try
            {
                ExportedType exported = Metadata.GetExportedType(handle);
                if (exported.Implementation.Kind == HandleKind.AssemblyReference)
                {
                    AssemblyReference reference = Metadata.GetAssemblyReference(
                        (AssemblyReferenceHandle)exported.Implementation);
                    targetIdentity = AssemblyIdentity(Metadata.GetString(reference.Name), reference.Version,
                        reference.Culture.IsNil ? "neutral" : Metadata.GetString(reference.Culture),
                        PublicKeyToken(Metadata.GetBlobBytes(reference.PublicKeyOrToken),
                            (reference.Flags & AssemblyFlags.PublicKey) != 0));
                    return true;
                }
                if (exported.Implementation.Kind == HandleKind.ExportedType)
                    return TryGetForwarderTarget((ExportedTypeHandle)exported.Implementation,
                        active, depth + 1, out targetIdentity);
                return false;
            }
            finally { active.Remove(handle); }
        }

        public void Dispose() { _pe?.Dispose(); _stream.Dispose(); }
    }

    private static string AssemblyIdentity(string name, Version version, string culture, string token) =>
        $"{name},Version={version},Culture={culture},PublicKeyToken={token}";

    // Runtime event providers serialize display identities with whitespace after commas;
    // PE metadata identities here are canonical compact strings. Normalize only separators.
    private static string CanonicalIdentity(string value)
    {
        string[] parts = value.Split(',');
        if (parts.Length < 2 || parts.Any(part => string.IsNullOrWhiteSpace(part) || part.Any(char.IsControl)))
            throw new InvalidDataException("Assembly identity is malformed.");
        return string.Join(',', parts.Select(part => part.Trim()));
    }

    private static string PublicKeyToken(byte[] keyOrToken, bool hasFullPublicKey)
    {
        if (keyOrToken.Length == 0) return "null";
        if (!hasFullPublicKey) return Convert.ToHexStringLower(keyOrToken);
        byte[] hash = SHA1.HashData(keyOrToken);
        byte[] token = hash[^8..]; Array.Reverse(token);
        return Convert.ToHexStringLower(token);
    }
}

/// <summary>One DiagnosticOnly result. Roles are exact resolved Roslyn contract ancestries only.</summary>
public sealed record CSharpHlsAnalyzerPeRoleSetClassificationV2(
    string Schema, string Qualification, string Admission, string Path, string Sha256,
    IReadOnlyList<string> Roles, string Classification, string Reason,
    int DecodedGenericTypeSpecificationCount,
    IReadOnlyList<CSharpHlsAnalyzerPeUnresolvedEdgeV2> UnresolvedEdges, bool UnresolvedEdgesTruncated);

public sealed record CSharpHlsAnalyzerPeUnresolvedEdgeV2(
    string SourceAssemblyIdentity, string RootType, string Relation, string TargetMetadata, string Reason);
