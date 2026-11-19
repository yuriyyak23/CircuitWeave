using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings;

/// <summary>Stable fail-closed diagnostics for lock construction and freshness checks.</summary>
public sealed class HardwareBindingLockException(string code, string message)
    : Exception($"{code}: {message}")
{
    public string Code { get; } = code;
}

public static class HardwareBindingLockDiagnosticCodes
{
    public const string MissingResolution = "HWB0201";
    public const string IdentityMismatch = "HWB0202";
    public const string MissingOwnedBody = "HWB0203";
    public const string ContractMismatch = "HWB0204";
    public const string UnpinnedTarget = "HWB0205";
    public const string StaleLock = "HWB0206";
    public const string InvalidLock = "HWB0207";
    public const string UnsupportedBatchProfile = "HWB0208";
    public const string DuplicateSourceOrModule = "HWB0209";
}

/// <summary>
/// Canonical lock is a *snapshot* of explicitly admitted resolutions, not evidence of
/// their correctness. The real resolver must independently establish body ownership.
/// No accepted RTL or verified promotion follows from producing or parsing this lock.
/// </summary>
public static partial class HardwareBindingLockCodec
{
    public const string SchemaVersion = "hwbindings.lock/v0.1";
    // P01 owns authoring-only lock v0.2; this qualified multi snapshot is v0.3.
    public const string MultiBindingSchemaVersion = "hwbindings.lock/v0.3";
    public const string MultiBindingProfile = "hwp-scalar-multi-v1";
    private const int MaximumMultiBindings = 128;

    private static readonly JsonSerializerOptions Options = MakeOptions();

    public static HardwareBindingsLock Create(HardwareBindingsManifest manifest,
        IReadOnlyList<BindingResolutionResult> resolved, HwTargetDescription target)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(target);

        // Validates the authoring DTO as well as its schema.
        string manifestDigest = HardwareManifestCodec.Sha256(manifest);
        string toolchainDigest = ComputeToolchainDigest(manifest);



        if (string.IsNullOrWhiteSpace(target.Name) ||
            string.IsNullOrWhiteSpace(target.Family) ||
            string.IsNullOrWhiteSpace(target.Backend) ||
            target.Backend != manifest.Toolchain.Backend ||
            target.ToolchainDigest != toolchainDigest)
            Fail(HardwareBindingLockDiagnosticCodes.UnpinnedTarget,
                "Target must have name/family, matching backend and pinned toolchain SHA-256.");

        HardwareBindingEntry[] entries = manifest.Bindings.OrderBy(x => x.BindingId, StringComparer.Ordinal).ToArray();
        bool multi = manifest.Toolchain.HardwareLanguageProfile == MultiBindingProfile;
        if (!multi && manifest.Toolchain.HardwareLanguageProfile !=
                CircuitWeaveContractVersions.HardwareProfileScalar)
            Fail(HardwareBindingLockDiagnosticCodes.UnsupportedBatchProfile,
                "Only legacy scalar and explicitly versioned scalar-multi profiles can produce a semantic lock.");
        if (multi ? entries.Length is < 2 or > MaximumMultiBindings : entries.Length != 1)
            Fail(HardwareBindingLockDiagnosticCodes.UnsupportedBatchProfile,
                "Legacy lock requires one binding; multi v0.3 requires 2..128 entries under an explicit profile.");
        if (entries.Select(x => x.BindingId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Length)
            Fail(HardwareBindingLockDiagnosticCodes.DuplicateSourceOrModule,
                "Case-confusable binding IDs are not permitted.");
        HashSet<string> modules = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> symbols = new(StringComparer.Ordinal);
        if (resolved.Count != entries.Length ||
            resolved.GroupBy(x => x.Binding.BindingId, StringComparer.Ordinal).Any(g => g.Count() != 1))
            Fail(HardwareBindingLockDiagnosticCodes.MissingResolution,
                "Exactly one independent resolution is required for every binding.");

        Dictionary<string, BindingResolutionResult> byId = resolved.ToDictionary(x => x.Binding.BindingId, StringComparer.Ordinal);
        List<LockedBinding> locks = new List<LockedBinding>(entries.Length);
        List<object> closureRecords = new List<object>(entries.Length);
        foreach (HardwareBindingEntry? binding in entries)
        {
            if (!byId.TryGetValue(binding.BindingId, out BindingResolutionResult? result) ||
                JsonSerializer.Serialize(binding, Options) != JsonSerializer.Serialize(result.Binding, Options) ||
                result.Verdict != HwAdmissionVerdict.Admitted ||
                result.Diagnostics.Any(d => d.Severity == HwDiagnosticSeverity.Error) ||
                result.ResolvedSource is null || result.Contract is null)
                Fail(HardwareBindingLockDiagnosticCodes.MissingResolution,
                    $"Binding {binding.BindingId}: missing admitted resolution or contract.");

            if (binding.Policy.Target != target.Name ||
                binding.Policy.LanguageProfile != manifest.Toolchain.HardwareLanguageProfile)
                Fail(HardwareBindingLockDiagnosticCodes.UnpinnedTarget,
                    $"Binding {binding.BindingId}: language profile or target changed.");

            RequireIdentity(binding.Source, result.ResolvedSource, binding.BindingId);
            RequireContract(binding.Hardware, result.Contract, binding.BindingId);
            if (multi && (binding.Status == HwBindingStatus.Blocked ||
                binding.Source.MemberKind != "method" || binding.Source.GenericArity != 0 ||
                binding.Hardware.Kind != "combinational" ||
                binding.Hardware.Clock is not null || binding.Hardware.Reset is not null ||
                binding.Hardware.LatencyCycles != 0 || binding.Hardware.InitiationInterval != 1 ||
                binding.Implementation.Kind != "extracted" ||
                binding.Implementation.ProviderId is not null ||
                binding.Implementation.ProviderVersion is not null ||
                result.Contract.Kind != HwModuleKind.Combinational ||
                result.Contract.Memory is not null || result.Contract.Reset is not null))
                Fail(HardwareBindingLockDiagnosticCodes.UnsupportedBatchProfile,
                    $"Binding {binding.BindingId}: scalar-multi forbids state, memory, generic or external IP.");
            if (multi && (!modules.Add(binding.Hardware.ModuleName) ||
                !symbols.Add(result.ResolvedSource.SymbolDigest!)))
                Fail(HardwareBindingLockDiagnosticCodes.DuplicateSourceOrModule,
                    $"Binding {binding.BindingId}: repeated output module or exact source symbol.");

            HwSourceClosure? closure = result.OwnedSourceClosure;
            if (closure is null || !IsDigest(closure.PrimaryAssemblyDigest) ||
                !IsDigest(result.ResolvedSource.SourceDigest) ||
                !IsDigest(result.ResolvedSource.SymbolDigest) ||
                closure.BodyReferenceDigests is null ||
                closure.MetadataOnlyReferenceDigests is null ||
                closure.BodyReferenceDigests.Any(d => !IsDigest(d)) ||
                closure.MetadataOnlyReferenceDigests.Any(d => !IsDigest(d)) ||
                (multi && (!IsDigest(closure.PrimaryPdbDigest) ||
                    !IsDigest(closure.CompilerInputsDigest) ||
                    !IsDigest(closure.OwnedBodyGraphDigest))))
                Fail(HardwareBindingLockDiagnosticCodes.MissingOwnedBody,
                    $"Binding {binding.BindingId}: explicit owned source/assembly closure with SHA-256 is required.");

            // Body reference list must be exact and bounded; no implicit dependency discovery.
            if (closure.BodyReferenceDigests.Distinct(StringComparer.Ordinal).Count() !=
                closure.BodyReferenceDigests.Count ||
                closure.MetadataOnlyReferenceDigests.Distinct(StringComparer.Ordinal).Count() !=
                closure.MetadataOnlyReferenceDigests.Count ||
                closure.BodyReferenceDigests.Intersect(closure.MetadataOnlyReferenceDigests,
                    StringComparer.Ordinal).Any() ||
                closure.BodyReferenceDigests.Contains(closure.PrimaryAssemblyDigest, StringComparer.Ordinal) ||
                closure.MetadataOnlyReferenceDigests.Contains(closure.PrimaryAssemblyDigest, StringComparer.Ordinal))
                Fail(HardwareBindingLockDiagnosticCodes.MissingOwnedBody,
                    $"Binding {binding.BindingId}: repeated body reference digest.");

            // Keep v0.1 bytes and digests unchanged. Only explicit v0.3 multi
            // binds independently re-derived PE/PDB, Csc options and call graph.
            // Versioned closure records invalidate every parent, not just a selected ID.
            if (multi)
                closureRecords.Add(new
                {
                    binding.BindingId,
                    SourceDigest = result.ResolvedSource.SourceDigest,
                    SymbolDigest = result.ResolvedSource.SymbolDigest,
                    closure.PrimaryAssemblyDigest,
                    BodyReferenceDigests = closure.BodyReferenceDigests.Order(StringComparer.Ordinal).ToArray(),
                    MetadataOnlyReferenceDigests = closure.MetadataOnlyReferenceDigests.Order(StringComparer.Ordinal).ToArray(),
                    closure.PrimaryPdbDigest,
                    closure.CompilerInputsDigest,
                    closure.OwnedBodyGraphDigest
                });
            else
                closureRecords.Add(new
                {
                    binding.BindingId,
                    SourceDigest = result.ResolvedSource.SourceDigest,
                    SymbolDigest = result.ResolvedSource.SymbolDigest,
                    closure.PrimaryAssemblyDigest,
                    BodyReferenceDigests = closure.BodyReferenceDigests.Order(StringComparer.Ordinal).ToArray(),
                    MetadataOnlyReferenceDigests = closure.MetadataOnlyReferenceDigests.Order(StringComparer.Ordinal).ToArray()
                });

            // Only the actual resolved symbol digest is locked; no synthetic hash of a selector.
            locks.Add(new LockedBinding(binding.BindingId, result.ResolvedSource.SymbolDigest!,
                Hash("semantic-contract", result.Contract with
                {
                    Ports = result.Contract.Ports.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray()
                }),
                Hash("implementation", binding.Implementation),
                binding.Status.ToString().ToLowerInvariant()));
        }

        return new HardwareBindingsLock(multi ? MultiBindingSchemaVersion : SchemaVersion, manifestDigest,
            Hash("source-closure", closureRecords),
            toolchainDigest, Hash("target", target), locks);
    }

    /// <summary>Reproducible digest for a pinned authoring toolchain.</summary>
    public static string ComputeToolchainDigest(HardwareBindingsManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        _ = HardwareManifestCodec.Sha256(manifest);
        return Hash("toolchain", new
        {
            manifest.GeneratorTargetFramework,
            manifest.Toolchain.SdkPin,
            manifest.Toolchain.LanguageVersion,
            manifest.Toolchain.HardwareLanguageProfile,
            manifest.Toolchain.Backend
        });
    }

    /// <summary>Byte-identical replay; invalid source/contract inputs are always stale.</summary>
    public static void RequireCurrent(HardwareBindingsLock existing,
        HardwareBindingsManifest manifest, IReadOnlyList<BindingResolutionResult> resolved,
        HwTargetDescription target)
    {
        ArgumentNullException.ThrowIfNull(existing);
        try
        {
            HardwareBindingsLock expected = Create(manifest, resolved, target);
            if (CanonicalJson(existing) != CanonicalJson(expected))
                Fail(HardwareBindingLockDiagnosticCodes.StaleLock,
                    "Manifest, source, closure, contract, implementation, SDK or target no longer matches.");
        }
        catch (HardwareBindingLockException ex)
            when (ex.Code != HardwareBindingLockDiagnosticCodes.StaleLock)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.StaleLock,
                $"Freshness input is invalid: {ex.Code}.");
        }
        catch (HardwareManifestException ex)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.StaleLock,
                $"Manifest is no longer valid: {ex.Code}.");
        }
    }

    public static string CanonicalJson(HardwareBindingsLock value)
    {
        Validate(value);
        return Canonical(JsonSerializer.SerializeToElement(value with
        {
            Bindings = value.Bindings.OrderBy(x => x.BindingId, StringComparer.Ordinal).ToArray()
        }, Options));
    }

    public static string Sha256(HardwareBindingsLock value) =>
        Sha256Text(CanonicalJson(value));

    public static HardwareBindingsLock Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 32
            });
            CheckKeys(doc.RootElement, "root",
                ["schemaVersion", "manifestDigest", "sourceClosureDigest", "toolchainDigest", "targetDigest", "bindings"]);
            JsonElement children = doc.RootElement.GetProperty("bindings");
            if (children.ValueKind != JsonValueKind.Array)
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "bindings must be an array.");
            foreach (JsonElement child in children.EnumerateArray())
                CheckKeys(child, "binding",
                    ["bindingId", "sourceSymbolDigest", "semanticContractDigest", "implementationDigest", "status"]);
            HardwareBindingsLock? parsed = JsonSerializer.Deserialize<HardwareBindingsLock>(json, Options);
            if (parsed is null)
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Empty lock object.");
            Validate(parsed!);
            return parsed!;
        }
        catch (JsonException ex)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.InvalidLock, ex.Message);
        }
    }

    private static void CheckKeys(JsonElement obj, string kind, string[] fields)
    {
        if (obj.ValueKind != JsonValueKind.Object)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, $"{kind} must be object.");
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty prop in obj.EnumerateObject())
            if (!seen.Add(prop.Name) || !fields.Contains(prop.Name, StringComparer.Ordinal))
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock,
                    $"Unknown or duplicate {kind} property {prop.Name}.");
        if (seen.Count != fields.Length)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, $"{kind} missing required fields.");
    }

    private static void Validate(HardwareBindingsLock lockFile)
    {
        if ((lockFile.SchemaVersion == SchemaVersion && lockFile.Bindings?.Count != 1) ||
            (lockFile.SchemaVersion == MultiBindingSchemaVersion &&
                lockFile.Bindings?.Count is < 2 or > MaximumMultiBindings) ||
            lockFile.SchemaVersion is not (SchemaVersion or MultiBindingSchemaVersion) ||
            !IsDigest(lockFile.ManifestDigest) ||
            !IsDigest(lockFile.SourceClosureDigest) ||
            !IsDigest(lockFile.ToolchainDigest) ||
            !IsDigest(lockFile.TargetDigest) ||
            lockFile.Bindings is null || lockFile.Bindings.Count == 0)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Missing, unpinned or unsupported lock fields.");

        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> symbols = new(StringComparer.Ordinal);
        foreach (LockedBinding? entry in lockFile.Bindings)
            if (entry is null || string.IsNullOrWhiteSpace(entry.BindingId) ||
                !ids.Add(entry.BindingId) ||
                (lockFile.SchemaVersion == MultiBindingSchemaVersion &&
                    !symbols.Add(entry.SourceSymbolDigest)) ||
                !IsDigest(entry.SourceSymbolDigest) ||
                !IsDigest(entry.SemanticContractDigest) ||
                !IsDigest(entry.ImplementationDigest) ||
                entry.Status is not ("proposed" or "blocked" or "verified"))
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock,
                    "Malformed binding digest/status or duplicate binding ID.");
    }

    private static void RequireIdentity(HardwareBindingSource s, HwSourceSymbolIdentity actual, string id)
    {
        if (string.IsNullOrWhiteSpace(s.Assembly) ||
            !IsDigest(s.SourceDigest) || !IsDigest(s.SymbolDigest) ||
            s.Repository != actual.Repository || s.Commit != actual.Commit ||
            s.Path != actual.Path || s.Assembly != actual.Assembly ||
            s.Type != actual.DeclaringType || s.Member != actual.Member ||
            s.MemberKind != actual.MemberKind || s.ReturnType != actual.ReturnType ||
            s.GenericArity != actual.GenericArity ||
            !s.ParameterTypes.SequenceEqual(actual.ParameterTypes, StringComparer.Ordinal))
            Fail(HardwareBindingLockDiagnosticCodes.IdentityMismatch,
                $"Binding {id}: exact assembly/type/member/signature/body digest inputs required.");

        if (!string.Equals(s.SourceDigest, actual.SourceDigest, StringComparison.Ordinal) ||
            !string.Equals(s.SymbolDigest, actual.SymbolDigest, StringComparison.Ordinal))
            Fail(HardwareBindingDiagnosticCodes.StaleSource,
                $"Binding {id}: source/symbol digest changed.");
    }

    private static void RequireContract(HardwareBindingHardware declared, HwHardwareContract resolved, string id)
    {
        if (resolved.SemanticId != declared.SemanticId ||
            !Enum.TryParse<HwModuleKind>(declared.Kind, true, out HwModuleKind kind) ||
            resolved.Kind != kind || resolved.Ports is null ||
            resolved.Ports.Count == 0 ||
            resolved.Ports.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name) ||
                p.Type is null || p.Type.Width <= 0) ||
            resolved.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != resolved.Ports.Count ||
            resolved.Timing is null || resolved.Timing.LatencyCycles < 0 ||
            resolved.Timing.InitiationInterval < 1 ||
            (declared.LatencyCycles is not null && declared.LatencyCycles != resolved.Timing.LatencyCycles) ||
            (declared.InitiationInterval is not null &&
                declared.InitiationInterval != resolved.Timing.InitiationInterval) ||
            (declared.Clock is not null && declared.Clock != resolved.Timing.ClockDomain) ||
            (declared.Reset is not null && declared.Reset != resolved.Reset?.Signal) ||
            (kind is HwModuleKind.Clocked or HwModuleKind.Memory &&
                (string.IsNullOrWhiteSpace(resolved.Timing.ClockDomain))) ||
            (kind == HwModuleKind.Memory && resolved.Memory is null) ||
            resolved.Faults == HwFaultSemantics.Refused)
            Fail(HardwareBindingLockDiagnosticCodes.ContractMismatch,
                $"Binding {id}: incomplete or inconsistent typed hardware/timing contract.");

        if (declared.ResultWidth is int width &&
            !resolved.Ports.Any(p => p.Direction == HwPortDirection.Output && p.Type.Width == width))
            Fail(HardwareBindingLockDiagnosticCodes.ContractMismatch,
                $"Binding {id}: no output of declared width.");
        if (declared.Overflow is not null &&
            (!Enum.TryParse<HwOverflowMode>(
                declared.Overflow == "checked" ? "CheckedTrap" : declared.Overflow,
                true, out HwOverflowMode overflow) || overflow != resolved.Overflow))
            Fail(HardwareBindingLockDiagnosticCodes.ContractMismatch,
                $"Binding {id}: overflow semantics disagree.");
        if (declared.Signedness is not null &&
            (!Enum.TryParse<HwSignedness>(declared.Signedness, true, out HwSignedness signedness) ||
             !resolved.Ports.Any(p => p.Direction == HwPortDirection.Output &&
                 (declared.ResultWidth is null || p.Type.Width == declared.ResultWidth) &&
                 p.Type.Signedness == signedness)))
            Fail(HardwareBindingLockDiagnosticCodes.ContractMismatch,
                $"Binding {id}: result signedness disagrees.");
    }

    private static string Hash<T>(string domain, T data) =>
        Sha256Text("CircuitWeave/" + domain + "/v1\n" +
            Canonical(JsonSerializer.SerializeToElement(data, Options)));

    private static string Sha256Text(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static string Canonical(JsonElement element)
    {
        using MemoryStream bytes = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(bytes))
            WriteCanonical(writer, element);
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty member in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(member.Name);
                    WriteCanonical(writer, member.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in value.EnumerateArray())
                    WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static bool IsDigest(string? candidate) =>
        candidate is { Length: 64 } && candidate.All(ch =>
            ch is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static JsonSerializerOptions MakeOptions()
    {
        JsonSerializerOptions options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    private static void Fail(string code, string explanation) =>
        throw new HardwareBindingLockException(code, explanation);
}


/// <summary>
/// The v0.3 authoring-lock namespace does not change legacy v0.1 semantic-contract hashes.
/// A resolver-backed lock and this unqualified snapshot are deliberately different types.
/// </summary>
public static partial class HardwareBindingLockCodec
{
    public const string AuthoringLockSchemaVersionV03 = "hwbindings.lock/v0.2";
    public const string AuthoringQualificationV03 = "unqualified";
    public const string HardwareDigestDomainV03 = "CircuitWeave/bindings-hardware/v0.3\n";
    public const string AuthoringLockDigestDomainV03 = "CircuitWeave/bindings-authoring-lock/v0.2\n";

    public static HardwareBindingsContractLockV03 CreateAuthoringV03(HardwareBindingsManifestV03 manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        string manifestDigest = HardwareManifestCodec.Sha256V03(manifest);
        LockedBindingContractV03[] entries = manifest.Bindings
            .OrderBy(x => x.BindingId, StringComparer.Ordinal)
            .Select(x => new LockedBindingContractV03(x.BindingId, x.Revision,
                Sha256Text(HardwareDigestDomainV03 + Canonical(JsonSerializer.SerializeToElement(x.Hardware, Options)))))
            .ToArray();
        string contractDigest = ComputeAuthoringContractDigestV03(entries);
        return new HardwareBindingsContractLockV03(AuthoringLockSchemaVersionV03,
            HardwareManifestCodec.SchemaVersionV03, AuthoringQualificationV03,
            manifestDigest, contractDigest, entries);
    }

    // This invariant is structural self-consistency, not authentication/proof.
    // Order by bindingId as CreateAuthoringV03 did in the shipped digest domain.
    private static string ComputeAuthoringContractDigestV03(
        IReadOnlyList<LockedBindingContractV03> entries) =>
        Sha256Text(AuthoringLockDigestDomainV03 +
            Canonical(JsonSerializer.SerializeToElement(
                entries.OrderBy(x => x.BindingId, StringComparer.Ordinal).ToArray(), Options)));

    public static string CanonicalJsonV03(HardwareBindingsContractLockV03 authoring)
    {
        ValidateV03(authoring);
        return Canonical(JsonSerializer.SerializeToElement(authoring with
        {
            Bindings = authoring.Bindings.OrderBy(x => x.BindingId, StringComparer.Ordinal).ToArray()
        }, Options));
    }

    public static string Sha256V03(HardwareBindingsContractLockV03 authoring) =>
        Sha256Text(AuthoringLockDigestDomainV03 + CanonicalJsonV03(authoring));

    public static HardwareBindingsContractLockV03 ParseAuthoringV03(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (StrictVersionedLockByteCount(json) > 4 * 1024 * 1024)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Authoring lock exceeds the 4 MiB limit.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32
            });
            CheckKeysV03(doc.RootElement, "authoring lock",
                ["schemaVersion", "manifestSchemaVersion", "qualification", "manifestDigest", "contractDigest", "bindings"]);
            JsonElement bindings = doc.RootElement.GetProperty("bindings");
            if (bindings.ValueKind != JsonValueKind.Array)
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "bindings must be an array.");
            foreach (JsonElement entry in bindings.EnumerateArray())
                CheckKeysV03(entry, "authoring binding", ["bindingId", "revision", "hardwareDigest"]);
            HardwareBindingsContractLockV03? value = JsonSerializer.Deserialize<HardwareBindingsContractLockV03>(json, Options);
            if (value is null) Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Null authoring lock.");
            ValidateV03(value!);
            return value!;
        }
        catch (JsonException ex)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.InvalidLock, ex.Message);
        }
    }

    private static int StrictVersionedLockByteCount(string json)
    {
        try
        {
            return new UTF8Encoding(false, true).GetByteCount(json);
        }
        catch (EncoderFallbackException ex)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.InvalidLock,
                $"Ill-formed UTF-16 lock input: {ex.Message}");
        }
    }

    public static VersionedHardwareBindingsLock ParseVersioned(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (StrictVersionedLockByteCount(json) > 4 * 1024 * 1024)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Versioned lock exceeds the 4 MiB limit.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32
            });
            JsonElement version = default;
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("schemaVersion", out version) ||
                version.ValueKind != JsonValueKind.String)
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Missing lock schemaVersion.");
            return version.GetString() switch
            {
                SchemaVersion => new(SchemaVersion, Parse(json), null),
                MultiBindingSchemaVersion => new(MultiBindingSchemaVersion, null, null, Parse(json)),
                AuthoringLockSchemaVersionV03 => new(AuthoringLockSchemaVersionV03, null, ParseAuthoringV03(json)),
                _ => throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.InvalidLock,
                    "Unsupported lock schemaVersion.")
            };
        }
        catch (JsonException ex)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.InvalidLock, ex.Message);
        }
    }

    public static void RequireCurrentV03(HardwareBindingsContractLockV03 locked,
        HardwareBindingsManifestV03 manifest)
    {
        ArgumentNullException.ThrowIfNull(locked);
        ArgumentNullException.ThrowIfNull(manifest);
        try
        {
            if (CanonicalJsonV03(locked) != CanonicalJsonV03(CreateAuthoringV03(manifest)))
                Fail(HardwareBindingLockDiagnosticCodes.StaleLock, "V0.3 authoring source/hardware snapshot changed.");
        }
        catch (HardwareBindingLockException ex) when (ex.Code != HardwareBindingLockDiagnosticCodes.StaleLock)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.StaleLock,
                $"Invalid v0.3 lock: {ex.Code}");
        }
        catch (HardwareManifestException ex)
        {
            throw new HardwareBindingLockException(HardwareBindingLockDiagnosticCodes.StaleLock,
                $"Invalid v0.3 manifest: {ex.Code}");
        }
    }

    private static void CheckKeysV03(JsonElement obj, string context, string[] expected)
    {
        if (obj.ValueKind != JsonValueKind.Object)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, $"{context} must be an object.");
        HashSet<string> exact = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> folded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty property in obj.EnumerateObject())
        {
            if (!exact.Add(property.Name) || !folded.Add(property.Name) ||
                !expected.Contains(property.Name, StringComparer.Ordinal))
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock,
                    $"Unknown, duplicate or changed-case {context} property {property.Name}.");
        }
        if (exact.Count != expected.Length)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, $"{context} lacks required fields.");
    }

    private static void ValidateV03(HardwareBindingsContractLockV03 value)
    {
        if (value.SchemaVersion != AuthoringLockSchemaVersionV03 ||
            value.ManifestSchemaVersion != HardwareManifestCodec.SchemaVersionV03 ||
            value.Qualification != AuthoringQualificationV03 ||
            !IsDigest(value.ManifestDigest) || !IsDigest(value.ContractDigest) ||
            value.Bindings is null || value.Bindings.Count == 0)
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Invalid v0.3 schema, qualification or digests.");
        HashSet<string> unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (LockedBindingContractV03? entry in value.Bindings)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.BindingId) ||
                !entry.BindingId.IsNormalized(NormalizationForm.FormC) ||
                !unique.Add(entry.BindingId) || entry.Revision < 1 ||
                !IsDigest(entry.HardwareDigest))
                Fail(HardwareBindingLockDiagnosticCodes.InvalidLock, "Invalid or duplicate v0.3 lock binding.");
        }
        // The aggregate digest must match the embedded hardware entries, even if
        // callers only Parse/CanonicalJson this lock without invoking RequireCurrent.
        if (!string.Equals(value.ContractDigest,
                ComputeAuthoringContractDigestV03(value.Bindings), StringComparison.Ordinal))
            Fail(HardwareBindingLockDiagnosticCodes.InvalidLock,
                "Authoring contractDigest disagrees with canonical locked hardware entries.");
    }
}
