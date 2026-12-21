using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace CircuitWeave.Cli;

/// <summary>Bounded PE metadata classification. Output is diagnostic evidence only and is never admission evidence.</summary>
public static class CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1
{
    /// <summary>Fixed qualification assigned to every result.</summary>
    public const string Qualification = "DiagnosticOnly";
    /// <summary>Fixed admission status assigned to every result.</summary>
    public const string Admission = "NotAdmitted";
    /// <summary>Maximum bytes accepted for any PE image.</summary>
    public const int MaximumImageBytes = 64 * 1024 * 1024;
    /// <summary>Maximum dependency images accepted in the pinned closure.</summary>
    public const int MaximumClosureImages = 256;
    /// <summary>Maximum combined bytes accepted in the pinned dependency closure.</summary>
    public const long MaximumClosureBytes = 256L * 1024 * 1024;
    private const string DiagnosticAnalyzer = "Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer";
    private const string SourceGenerator = "Microsoft.CodeAnalysis.ISourceGenerator";
    private const string IncrementalGenerator = "Microsoft.CodeAnalysis.IIncrementalGenerator";

    /// <summary>Classifies one SHA-pinned image against the exact supplied, independently pinned dependency images.</summary>
    public static CSharpHlsAnalyzerPeRoleResult Classify(
        string path, ReadOnlyMemory<byte> image, string expectedSha256,
        IReadOnlyList<CSharpHlsAnalyzerPeClosureImage> pinnedClosure)
        => Classify(path, image, expectedSha256, pinnedClosure, []);

    /// <summary>Classifies against pinned images plus exact per-requester aliases backed by successful runtime bind events.</summary>
    public static CSharpHlsAnalyzerPeRoleResult Classify(
        string path, ReadOnlyMemory<byte> image, string expectedSha256,
        IReadOnlyList<CSharpHlsAnalyzerPeClosureImage> pinnedClosure,
        IReadOnlyList<CSharpHlsAnalyzerPeReferenceAlias> observedAliases)
    {
        string actualSha = Convert.ToHexStringLower(SHA256.HashData(image.Span));
        if (!IsSha(expectedSha256) || !string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
            return Result(path, actualSha, "Unknown", "InputShaMismatch");
        if (image.Length is < 128 or > MaximumImageBytes || pinnedClosure.Count > MaximumClosureImages || observedAliases.Count > 64)
            return Result(path, actualSha, "Unknown", "ImageOrClosureLimitExceeded");
        try
        {
            using Resolver resolver = new Resolver(pinnedClosure, observedAliases);
            using AssemblyImage root = resolver.Add(image.ToArray());
            if (!root.Valid) return Result(path, actualSha, "Unknown", "MalformedOrNonManagedPE");
            WalkState state = new WalkState();
            foreach (TypeDefinitionHandle type in root.Metadata.TypeDefinitions)
                WalkType(root, type, resolver, state, new HashSet<string>(StringComparer.Ordinal), 0);
            if (state.Diagnostic && state.Generator)
                return Result(path, actualSha, "Unknown", "ConflictingRoleEvidence");
            if (state.Diagnostic) return Result(path, actualSha, "DiagnosticAnalyzer", "ResolvedDiagnosticAnalyzerAncestry");
            if (state.Generator) return Result(path, actualSha, "SourceGenerator", "ResolvedSourceGeneratorInterfaceAncestry");
            return Result(path, actualSha, "Unknown", state.Unresolved ? "UnresolvedMetadataAncestry" : "NoRecognizedRoslynRole");
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        { return Result(path, actualSha, "Unknown", "MalformedOrUnresolvedMetadata"); }
    }

    private static void WalkType(AssemblyImage image, TypeDefinitionHandle handle, Resolver resolver,
        WalkState state, HashSet<string> active, int depth)
    {
        if (depth > 64) { state.Unresolved = true; return; }
        TypeDefinition type = image.Metadata.GetTypeDefinition(handle);
        string localName = image.TypeName(handle);
        if (!active.Add(image.Identity + "|" + localName)) { state.Unresolved = true; return; }
        try
        {
            foreach (InterfaceImplementationHandle ih in type.GetInterfaceImplementations())
                WalkEntity(image, image.Metadata.GetInterfaceImplementation(ih).Interface, resolver, state, active, depth + 1);
            if (!type.BaseType.IsNil)
                WalkEntity(image, type.BaseType, resolver, state, active, depth + 1);
        }
        finally { active.Remove(image.Identity + "|" + localName); }
    }

    private static void WalkEntity(AssemblyImage source, EntityHandle entity, Resolver resolver, WalkState state,
        HashSet<string> active, int depth)
    {
        if (depth > 64) { state.Unresolved = true; return; }
        if (entity.Kind == HandleKind.TypeDefinition)
        {
            WalkType(source, (TypeDefinitionHandle)entity, resolver, state, active, depth + 1);
            return;
        }
        if (entity.Kind != HandleKind.TypeReference) { state.Unresolved = true; return; }
        TypeReference reference = source.Metadata.GetTypeReference((TypeReferenceHandle)entity);
        string fullName = source.TypeName(reference.Namespace, reference.Name);
        if (fullName is "System.Object" or "System.ValueType" or "System.Enum" or "System.MulticastDelegate") return;
        if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
        { state.Unresolved = true; return; }
        if (reference.ResolutionScope.Kind != HandleKind.AssemblyReference)
        { state.Unresolved = true; return; }
        AssemblyReference ar = source.Metadata.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope);
        string assemblyIdentity = AssemblyIdentity(source.Metadata.GetString(ar.Name), ar.Version,
            ar.Culture.IsNil ? "neutral" : source.Metadata.GetString(ar.Culture),
            PublicKeyToken(source.Metadata.GetBlobBytes(ar.PublicKeyOrToken), (ar.Flags & AssemblyFlags.PublicKey) != 0));
        if (!resolver.TryResolve(source.Identity, assemblyIdentity, out AssemblyImage? target) || target is null || !target.Valid ||
            !target.TryFindType(fullName, out TypeDefinitionHandle targetType))
        { state.Unresolved = true; return; }
        if (fullName == DiagnosticAnalyzer) { state.Diagnostic = true; return; }
        if (fullName is SourceGenerator or IncrementalGenerator) { state.Generator = true; return; }
        WalkType(target, targetType, resolver, state, active, depth + 1);
    }

    private static CSharpHlsAnalyzerPeRoleResult Result(string path, string sha, string role, string reason) =>
        new(path, sha, role, reason, Qualification, Admission);

    private static bool IsSha(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);

    private sealed class WalkState { public bool Diagnostic; public bool Generator; public bool Unresolved; }

    private sealed class Resolver : IDisposable
    {
        private readonly Dictionary<string, AssemblyImage> _images = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<AssemblyImage> _ownedImages = [];
        public Resolver(IReadOnlyList<CSharpHlsAnalyzerPeClosureImage> closure, IReadOnlyList<CSharpHlsAnalyzerPeReferenceAlias> observedAliases)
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
                    string sha = Convert.ToHexStringLower(SHA256.HashData(item.Bytes.Span));
                    if (!IsSha(item.Sha256) || !string.Equals(sha, item.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Pinned closure image SHA-256 mismatch.");
                    AssemblyImage parsed = new(item.Bytes.ToArray());
                    if (!parsed.Valid || !_images.TryAdd(parsed.Identity, parsed))
                    {
                        parsed.Dispose();
                        throw new InvalidDataException("Pinned closure has a malformed or duplicate assembly identity.");
                    }
                    _ownedImages.Add(parsed);
                }
                HashSet<string> aliasKeys = new(StringComparer.Ordinal);
                foreach (CSharpHlsAnalyzerPeReferenceAlias alias in observedAliases)
                {
                    if (alias.EventId != 291 || !alias.Success ||
                        string.IsNullOrWhiteSpace(alias.RequestingAssemblyIdentity) ||
                        string.IsNullOrWhiteSpace(alias.RequestedAssemblyIdentity) ||
                        string.IsNullOrWhiteSpace(alias.TargetAssemblyIdentity) ||
                        string.IsNullOrWhiteSpace(alias.ResultPath) ||
                        alias.ResultByteLength < 128 ||
                        !IsSha(alias.TargetSha256) ||
                        !alias.ResultPath.Contains(Path.DirectorySeparatorChar) ||
                        !_images.TryGetValue(alias.TargetAssemblyIdentity, out AssemblyImage? target) || target is null ||
                        target.BytesLength != alias.ResultByteLength ||
                        !string.Equals(target.Sha256, alias.TargetSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Observed reference alias is malformed or its exact target image is not pinned.");
                    string key = AliasKey(alias.RequestingAssemblyIdentity, alias.RequestedAssemblyIdentity);
                    if (!aliasKeys.Add(key))
                        throw new InvalidDataException("Observed reference aliases contain a duplicate requester/request pair.");
                    _aliases.Add(key, target);
                }
            }
            catch { Dispose(); throw; }
        }
        public AssemblyImage Add(byte[] bytes) => new(bytes);
        private readonly Dictionary<string, AssemblyImage> _aliases = new(StringComparer.Ordinal);
        public bool TryResolve(string requestingIdentity, string identity, out AssemblyImage? image)
        {
            if (_images.TryGetValue(identity, out image)) return true;
            return _aliases.TryGetValue(AliasKey(requestingIdentity, identity), out image);
        }
        private static string AliasKey(string requester, string requested) => requester + "\0" + requested;
        public void Dispose() { foreach (AssemblyImage image in _ownedImages) image.Dispose(); }
    }

    private sealed class AssemblyImage : IDisposable
    {
        private readonly MemoryStream _stream;
        private readonly PEReader? _pe;
        public MetadataReader Metadata { get; } = null!;
        public bool Valid { get; }
        public string SimpleName { get; } = string.Empty;
        public string Identity { get; } = string.Empty;
        public long BytesLength { get; }
        public string Sha256 { get; }
        public AssemblyImage(byte[] bytes)
        {
            BytesLength = bytes.LongLength;
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
            _stream = new MemoryStream(bytes, writable: false);
            try
            {
                _pe = new PEReader(_stream);
                if (!_pe.HasMetadata) return;
                Metadata = _pe.GetMetadataReader();
                if (!Metadata.IsAssembly) return;
                AssemblyDefinition def = Metadata.GetAssemblyDefinition();
                SimpleName = Metadata.GetString(def.Name);
                string culture = def.Culture.IsNil ? "neutral" : Metadata.GetString(def.Culture);
                string token = PublicKeyToken(Metadata.GetBlobBytes(def.PublicKey), hasFullPublicKey: true);
                Identity = AssemblyIdentity(SimpleName, def.Version, culture, token);
                Valid = true;
            }
            catch { _pe?.Dispose(); _stream.Dispose(); throw; }
        }
        public string TypeName(TypeDefinitionHandle handle)
        {
            TypeDefinition type = Metadata.GetTypeDefinition(handle);
            return TypeName(type.Namespace, type.Name);
        }
        public string TypeName(StringHandle ns, StringHandle name)
        {
            string n = Metadata.GetString(name), space = ns.IsNil ? string.Empty : Metadata.GetString(ns);
            return space.Length == 0 ? n : space + "." + n;
        }
        public bool TryFindType(string fullName, out TypeDefinitionHandle result)
        {
            foreach (TypeDefinitionHandle handle in Metadata.TypeDefinitions)
                if (TypeName(handle) == fullName) { result = handle; return true; }
            result = default; return false;
        }
        public void Dispose() { _pe?.Dispose(); _stream.Dispose(); }
    }

    private static string AssemblyIdentity(string name, Version version, string culture, string token) =>
        $"{name},Version={version},Culture={culture},PublicKeyToken={token}";

    private static string PublicKeyToken(byte[] keyOrToken, bool hasFullPublicKey)
    {
        if (keyOrToken.Length == 0) return "null";
        if (!hasFullPublicKey) return Convert.ToHexStringLower(keyOrToken);
        byte[] hash = SHA1.HashData(keyOrToken);
        byte[] token = hash[^8..]; Array.Reverse(token);
        return Convert.ToHexStringLower(token);
    }
}

/// <summary>One externally SHA-pinned assembly image supplied as dependency context.</summary>
/// <param name="Name">Human-readable label retained for diagnostics.</param>
/// <param name="Bytes">Exact PE bytes for the dependency image.</param>
/// <param name="Sha256">Expected SHA-256 of those exact bytes.</param>
public sealed record CSharpHlsAnalyzerPeClosureImage(string Name, ReadOnlyMemory<byte> Bytes, string Sha256);

/// <summary>One exact AssemblyRef alias established by a successful runtime AssemblyLoadStop event for a particular requester.</summary>
/// <param name="EventId">Must be 291 (AssemblyLoadStop).</param>
/// <param name="Success">Must be true.</param>
/// <param name="RequestingAssemblyIdentity">Full identity of the analyzer/requester; aliases never apply to another assembly.</param>
/// <param name="RequestedAssemblyIdentity">Exact full AssemblyRef identity requested by that analyzer.</param>
/// <param name="TargetAssemblyIdentity">Exact full identity of the loaded result image.</param>
/// <param name="ResultPath">Path reported by the successful load event.</param>
/// <param name="ResultByteLength">Observed image length joined to the exact managed-load image row.</param>
/// <param name="TargetSha256">Observed image SHA-256 joined to the exact managed-load image row.</param>
public sealed record CSharpHlsAnalyzerPeReferenceAlias(int EventId, bool Success, string RequestingAssemblyIdentity,
    string RequestedAssemblyIdentity, string TargetAssemblyIdentity, string ResultPath, long ResultByteLength, string TargetSha256);

/// <summary>Diagnostic role result tied to the exact input image SHA-256.</summary>
/// <param name="Path">Caller-supplied image label.</param>
/// <param name="Sha256">Actual SHA-256 of the input bytes.</param>
/// <param name="Role">DiagnosticAnalyzer, SourceGenerator, or Unknown; support is never inferred.</param>
/// <param name="Reason">Bounded classification explanation.</param>
/// <param name="Qualification">Always DiagnosticOnly.</param>
/// <param name="Admission">Always NotAdmitted.</param>
public sealed record CSharpHlsAnalyzerPeRoleResult(string Path, string Sha256, string Role, string Reason,
    string Qualification, string Admission);
