using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.IP;

/// <summary>Strict, no-network, exact-version local provider manifest codec.
/// Duplicate/unknown JSON fields, floating pins and unpinned targets are rejected.</summary>
public static class IpLocalManifestCodec
{
    public const string Schema = "cwip.local/v1";
    private const string ManifestDomain = "CircuitWeave/IP/local-manifest/v1\n";
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        NumberHandling = JsonNumberHandling.Strict,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static IpLocalManifest Parse(string json)
    {
        if (json is null || Encoding.UTF8.GetByteCount(json) > 1_048_576)
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "Local manifest is null or exceeds the 1 MiB input limit.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            DetectDuplicateKeys(document.RootElement);
            RequireExplicitContractFields(document.RootElement);
            IpLocalManifest result = JsonSerializer.Deserialize<IpLocalManifest>(json, JsonOptions)
                ?? throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest, "Null local manifest.");
            Validate(result);
            return result;
        }
        catch (IpQualificationException) { throw; }
        catch (JsonException error)
        {
            throw new IpQualificationException(
                error.Message.Contains("mapped", StringComparison.OrdinalIgnoreCase)
                    ? IpDiagnosticCodes.UnknownField : IpDiagnosticCodes.InvalidManifest,
                "Invalid local manifest JSON: " + error.Message);
        }
    }

    internal static void DetectDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> known = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty member in element.EnumerateObject())
            {
                if (!known.Add(member.Name))
                    throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                        "Duplicate JSON property: " + member.Name);
                DetectDuplicateKeys(member.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray()) DetectDuplicateKeys(child);
    }

    // System.Text.Json accepts missing positional record arguments by supplying
    // their CLR/default-constructor values. Those defaults can silently turn a
    // missing overflow, signedness or clock policy into a different contract.
    // Every semantic field must therefore be present, including explicit nulls.
    internal static void RequireFields(JsonElement element, string path, params string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "Expected JSON object at " + path);
        foreach (string field in fields)
            if (!element.TryGetProperty(field, out _))
                throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                    "Missing explicit contract field: " + path + "." + field);
    }

    internal static JsonElement RequireArray(JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.Array)
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "Expected JSON array at " + path);
        return value;
    }

    private static void RequireExplicitContractFields(JsonElement root)
    {
        RequireFields(root, "$", "schemaVersion", "provider", "version", "coreId",
            "topModule", "licenseSpdx", "contract", "sourceDigest",
            "dependencies", "target", "evidencePins");
        JsonElement contract = root.GetProperty("contract");
        RequireFields(contract, "$.contract", "semanticId", "kind", "ports",
            "timing", "reset", "memory", "overflow", "faults");
        JsonElement timing = contract.GetProperty("timing");
        RequireFields(timing, "$.contract.timing", "latencyCycles",
            "initiationInterval", "clockDomain");
        foreach (JsonElement port in RequireArray(contract.GetProperty("ports"), "$.contract.ports").EnumerateArray())
        {
            RequireFields(port, "$.contract.ports[]", "name", "direction", "type",
                "kind", "clockDomain");
            RequireFields(port.GetProperty("type"), "$.contract.ports[].type",
                "width", "signedness", "fourState");
        }
        JsonElement reset = contract.GetProperty("reset");
        if (reset.ValueKind != JsonValueKind.Null)
            RequireFields(reset, "$.contract.reset", "signal", "kind", "polarity", "value");
        JsonElement memory = contract.GetProperty("memory");
        if (memory.ValueKind != JsonValueKind.Null)
            RequireFields(memory, "$.contract.memory", "depth", "wordWidth", "readPorts",
                "writePorts", "readLatency", "readDuringWrite", "clockDomain", "byteEnable");
        RequireFields(root.GetProperty("target"), "$.target", "name", "family",
            "backend", "technology", "toolchainDigest");
        foreach (JsonElement dep in RequireArray(root.GetProperty("dependencies"), "$.dependencies").EnumerateArray())
            RequireFields(dep, "$.dependencies[]", "id", "version", "sha256");
        foreach (JsonElement proof in RequireArray(root.GetProperty("evidencePins"), "$.evidencePins").EnumerateArray())
            RequireFields(proof, "$.evidencePins[]", "evidenceId", "digest", "level",
                "sourceDigest", "hwirDigest", "rtlDigest", "toolchainDigest");
    }

    public static string CanonicalJson(IpLocalManifest manifest)
    {
        Validate(manifest);
        HwHardwareContract contract = manifest.Contract with
        {
            Ports = manifest.Contract.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray()
        };
        IpLocalManifest normalized = manifest with
        {
            Contract = contract,
            Dependencies = manifest.Dependencies.OrderBy(d => d.Id, StringComparer.Ordinal).ToArray(),
            EvidencePins = manifest.EvidencePins.OrderBy(e => e.EvidenceId, StringComparer.Ordinal).ToArray()
        };
        return JsonSerializer.Serialize(normalized, JsonOptions);
    }

    public static string Digest(IpLocalManifest manifest) => IpDigest.Sha256(ManifestDomain + CanonicalJson(manifest));

    /// <summary>Hashes the real, caller-supplied local artifact bytes. No filesystem or network
    /// resolution is implicit. Both IDs and exact dependency versions are verified.</summary>
    public static void VerifyArtifacts(IpLocalManifest manifest, IpLocalArtifactBundle? artifacts)
    {
        Validate(manifest);
        if (artifacts is null || artifacts.SourceBytes.Length == 0 ||
            artifacts.SourceBytes.Length > 67_108_864)
            throw new IpQualificationException(IpDiagnosticCodes.SourceMismatch,
                "Source payload is absent or outside bounded local artifact limits.");
        if (IpDigest.Sha256(artifacts.SourceBytes.Span) != manifest.SourceDigest)
            throw new IpQualificationException(IpDiagnosticCodes.SourceMismatch,
                "Real local source bytes do not match the pinned SHA-256.");
        if (artifacts.Dependencies is null ||
            artifacts.Dependencies.Count != manifest.Dependencies.Count ||
            artifacts.Dependencies.Any(d => d is null || !IpDigest.Token(d.Id) ||
                !IpDigest.ExactVersion(d.Version)) ||
            artifacts.Dependencies.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() !=
                artifacts.Dependencies.Count)
            throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                "Dependency payload count/ID/version set is not exactly pinned.");
        long total = artifacts.SourceBytes.Length;
        foreach (IpDependencyPin? pin in manifest.Dependencies.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            IpDependencyPayload? payload = artifacts.Dependencies.SingleOrDefault(d => d.Id == pin.Id);
            if (payload is null || payload.Version != pin.Version ||
                payload.Bytes.Length == 0 || payload.Bytes.Length > 67_108_864)
                throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                    "Missing, wrong-version or unbounded local dependency payload: " + pin.Id);
            total += payload.Bytes.Length;
            if (total > 67_108_864 || IpDigest.Sha256(payload.Bytes.Span) != pin.Sha256)
                throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                    "Local dependency bytes disagree with pinned SHA-256: " + pin.Id);
        }
    }

    public static void Validate(IpLocalManifest manifest)
    {
        if (manifest is null || manifest.SchemaVersion != Schema ||
            manifest.Provider != "local-manifest" || !IpDigest.Token(manifest.CoreId) ||
            !IpDigest.Token(manifest.TopModule) || !IpDigest.ExactVersion(manifest.Version))
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "Requires schema cwip.local/v1, local-manifest, exact numeric X.Y.Z version, coreId and topModule.");
        if (!IpDigest.Valid(manifest.SourceDigest))
            throw new IpQualificationException(IpDiagnosticCodes.InvalidDigest, "Invalid source SHA-256 pin.");
        if (!IpLicensePolicy.IsAllowed(manifest.LicenseSpdx))
            throw new IpQualificationException(IpDiagnosticCodes.UnknownLicense, "Unknown or unapproved SPDX identifier.");
        if (manifest.Target is null || !IpDigest.Token(manifest.Target.Name) ||
            !IpDigest.Token(manifest.Target.Family) || !IpDigest.Token(manifest.Target.Backend) ||
            !IpDigest.Token(manifest.Target.Technology) || !IpDigest.Valid(manifest.Target.ToolchainDigest))
            throw new IpQualificationException(IpDiagnosticCodes.UnsupportedTarget,
                "Target name/family/backend/technology and exact toolchain SHA-256 are mandatory.");
        if (manifest.Contract is null || !IpDigest.Token(manifest.Contract.SemanticId) ||
            manifest.Contract.Ports is null || manifest.Contract.Timing is null ||
            manifest.Contract.Ports.Count > 256 ||
            !Enum.IsDefined(manifest.Contract.Kind) || !Enum.IsDefined(manifest.Contract.Overflow) ||
            !Enum.IsDefined(manifest.Contract.Faults) ||
            manifest.Contract.Timing.LatencyCycles < 0 || manifest.Contract.Timing.InitiationInterval < 1 ||
            manifest.Contract.Ports.Any(p => p is null || !IpDigest.Token(p.Name) ||
                p.Type is null || p.Type.Width < 1 || p.Type.Width > 4096 ||
                !Enum.IsDefined(p.Direction) || !Enum.IsDefined(p.Kind) ||
                !Enum.IsDefined(p.Type.Signedness) ||
                (p.ClockDomain is not null && !IpDigest.Token(p.ClockDomain))) ||
            (manifest.Contract.Timing.ClockDomain is not null &&
                !IpDigest.Token(manifest.Contract.Timing.ClockDomain)) ||
            (manifest.Contract.Reset is { } reset &&
                (!IpDigest.Token(reset.Signal) || !Enum.IsDefined(reset.Kind) ||
                 !Enum.IsDefined(reset.Polarity) || string.IsNullOrEmpty(reset.Value) ||
                 reset.Value.Length > 4096)) ||
            (manifest.Contract.Memory is { } memory &&
                (memory.Depth < 1 || memory.WordWidth < 1 || memory.WordWidth > 4096 ||
                 memory.ReadPorts < 0 || memory.WritePorts < 0 ||
                 memory.ReadPorts + (long)memory.WritePorts < 1 ||
                 memory.ReadLatency < 0 || !Enum.IsDefined(memory.ReadDuringWrite) ||
                 (memory.ClockDomain is not null && !IpDigest.Token(memory.ClockDomain)))) ||
            manifest.Contract.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != manifest.Contract.Ports.Count)
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "Malformed functional, temporal or typed port contract.");
        if (manifest.Dependencies is null || manifest.Dependencies.Count > 256 ||
            manifest.Dependencies.Any(d => d is null || !IpDigest.Token(d.Id) ||
                !IpDigest.ExactVersion(d.Version) || !IpDigest.Valid(d.Sha256)) ||
            manifest.Dependencies.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != manifest.Dependencies.Count)
            throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                "Dependencies require distinct IDs and exact version/SHA-256 pins.");
        if (manifest.EvidencePins is null || manifest.EvidencePins.Count > 128 ||
            manifest.EvidencePins.Any(e => e is null || !IpDigest.Token(e.EvidenceId) ||
                !IpDigest.Valid(e.Digest) || !IpDigest.Valid(e.SourceDigest) ||
                !IpDigest.Valid(e.HwirDigest) || !IpDigest.Valid(e.RtlDigest) ||
                !IpDigest.Valid(e.ToolchainDigest) || !Enum.IsDefined(e.Level)) ||
            manifest.EvidencePins.Select(e => e.EvidenceId).Distinct(StringComparer.Ordinal).Count() != manifest.EvidencePins.Count)
            throw new IpQualificationException(IpDiagnosticCodes.EvidenceMismatch,
                "Evidence pins require distinct IDs and complete digest/link fields.");
        if (manifest.EvidencePins.Any(e =>
            e.SourceDigest != manifest.SourceDigest || e.ToolchainDigest != manifest.Target.ToolchainDigest))
            throw new IpQualificationException(IpDiagnosticCodes.EvidenceMismatch,
                "Evidence source and toolchain pins must match the manifest.");
    }
}

public static class IpLicensePolicy
{
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    { "MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "ISC", "CC0-1.0" };
    public static bool IsAllowed(string? spdx) => spdx is not null && Allowed.Contains(spdx);
}

internal static class IpDigest
{
    public static bool Valid(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static bool Token(string? value) => value is { Length: > 0 and <= 128 } &&
        value.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_' or ':' or '/');
    public static bool ExactVersion(string? value)
    {
        if (value is null) return false;
        string[] parts = value.Split('.');
        return parts.Length == 3 && parts.All(p =>
            p.Length > 0 && p.All(c => c is >= '0' and <= '9') &&
            (p.Length == 1 || p[0] != '0') && int.TryParse(p, out _));
    }
    public static string Sha256(string content) => Sha256(Encoding.UTF8.GetBytes(content));
    public static string Sha256(ReadOnlySpan<byte> content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}

public static class IpProviderLockCodec
{
    public const string Schema = "cwip.provider-lock/v1";
    private const string LockDomain = "CircuitWeave/IP/provider-lock/v1\n";

    public static IpQualifiedProviderLock Create(IpLocalManifest manifest,
        IReadOnlyList<HwEvidenceReference> evidence)
    {
        IpLocalManifestCodec.Validate(manifest);
        if (evidence is null || evidence.Count == 0 || manifest.EvidencePins.Count == 0)
            throw new IpQualificationException(IpDiagnosticCodes.EvidenceRequired,
                "Provider lock requires explicit evidence; a metadata-only digest is not a qualified lock.");
        if (evidence.Count != manifest.EvidencePins.Count ||
            evidence.Any(e => e is null || e.Level < HwProofLevel.Functional) ||
            !evidence.OrderBy(e => e.EvidenceId, StringComparer.Ordinal)
                .SequenceEqual(manifest.EvidencePins.OrderBy(e => e.EvidenceId, StringComparer.Ordinal)))
            throw new IpQualificationException(IpDiagnosticCodes.EvidenceMismatch,
                "Provider lock requires exactly the verified evidence references pinned in the manifest.");
        return new IpQualifiedProviderLock(Schema, IpLocalManifestCodec.Digest(manifest),
            new HardwareIpProviderLock(manifest.Provider, manifest.Version, manifest.CoreId,
                manifest.SourceDigest, manifest.LicenseSpdx,
                Array.AsReadOnly(manifest.Dependencies.OrderBy(d => d.Id, StringComparer.Ordinal)
                    .Select(d => d.Sha256).ToArray())),
            manifest.Target,
            Array.AsReadOnly(manifest.Dependencies.OrderBy(d => d.Id, StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(evidence.OrderBy(e => e.EvidenceId, StringComparer.Ordinal).ToArray()));
    }

    /// <summary>Strict replay of a persisted provider lock. No implicit CLR defaults
    /// or mutable deserialized lists may become trusted provider pin metadata.</summary>
    public static IpQualifiedProviderLock Parse(string json)
    {
        if (json is null || Encoding.UTF8.GetByteCount(json) > 1_048_576)
            throw new IpQualificationException(IpDiagnosticCodes.LockMismatch,
                "Provider lock is null or exceeds the 1 MiB JSON limit.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            JsonElement root = document.RootElement;
            IpLocalManifestCodec.DetectDuplicateKeys(root);
            IpLocalManifestCodec.RequireFields(root, "$", "schemaVersion", "manifestDigest",
                "provider", "target", "dependencies", "evidence");
            JsonElement provider = root.GetProperty("provider");
            IpLocalManifestCodec.RequireFields(provider, "$.provider",
                "provider", "version", "coreId", "sourceDigest", "licenseSpdx",
                "dependencyDigests");
            IpLocalManifestCodec.RequireArray(provider.GetProperty("dependencyDigests"),
                "$.provider.dependencyDigests");
            IpLocalManifestCodec.RequireFields(root.GetProperty("target"), "$.target",
                "name", "family", "backend", "technology", "toolchainDigest");
            foreach (JsonElement dep in IpLocalManifestCodec.RequireArray(
                root.GetProperty("dependencies"), "$.dependencies").EnumerateArray())
                IpLocalManifestCodec.RequireFields(dep, "$.dependencies[]",
                    "id", "version", "sha256");
            foreach (JsonElement item in IpLocalManifestCodec.RequireArray(
                root.GetProperty("evidence"), "$.evidence").EnumerateArray())
                IpLocalManifestCodec.RequireFields(item, "$.evidence[]", "evidenceId",
                    "digest", "level", "sourceDigest", "hwirDigest", "rtlDigest",
                    "toolchainDigest");
            IpQualifiedProviderLock parsed = JsonSerializer.Deserialize<IpQualifiedProviderLock>(json, IpLocalManifestCodec.JsonOptions)
                ?? throw new IpQualificationException(IpDiagnosticCodes.LockMismatch, "Null provider lock.");
            _ = CanonicalJson(parsed); // exact fields, dependency linkage, proof levels
            return parsed with
            {
                Provider = parsed.Provider with
                {
                    DependencyDigests = Array.AsReadOnly(parsed.Provider.DependencyDigests.ToArray())
                },
                Dependencies = Array.AsReadOnly(parsed.Dependencies.ToArray()),
                Evidence = Array.AsReadOnly(parsed.Evidence.ToArray())
            };
        }
        catch (IpQualificationException error)
        {
            // Lock replay uses one stable diagnostic family, distinct from manifest parsing.
            throw new IpQualificationException(IpDiagnosticCodes.LockMismatch,
                "Malformed provider lock: " + error.Message);
        }
        catch (JsonException error)
        {
            throw new IpQualificationException(IpDiagnosticCodes.LockMismatch,
                "Invalid provider lock JSON: " + error.Message);
        }
    }

    public static string CanonicalJson(IpQualifiedProviderLock value)
    {
        if (value is null || value.SchemaVersion != Schema || !IpDigest.Valid(value.ManifestDigest) ||
            value.Provider is null || value.Provider.DependencyDigests is null ||
            value.Target is null || value.Dependencies is null || value.Evidence is null ||
            value.Dependencies.Count > 256 || value.Evidence.Count > 128 ||
            value.Provider.DependencyDigests.Count > 256 ||
            value.Dependencies.Any(d => d is null) || value.Evidence.Any(e => e is null))
            throw new IpQualificationException(IpDiagnosticCodes.LockMismatch, "Malformed provider lock.");
        IpDependencyPin[] dependencies = value.Dependencies.OrderBy(d => d.Id, StringComparer.Ordinal).ToArray();
        HwEvidenceReference[] evidence = value.Evidence.OrderBy(e => e.EvidenceId, StringComparer.Ordinal).ToArray();
        if (!IpDigest.Token(value.Provider.Provider) ||
            !IpDigest.Token(value.Provider.CoreId) ||
            !IpDigest.ExactVersion(value.Provider.Version) ||
            !IpDigest.Valid(value.Provider.SourceDigest) ||
            !IpLicensePolicy.IsAllowed(value.Provider.LicenseSpdx) ||
            !IpDigest.Token(value.Target.Name) || !IpDigest.Token(value.Target.Family) ||
            !IpDigest.Token(value.Target.Backend) || !IpDigest.Token(value.Target.Technology) ||
            !IpDigest.Valid(value.Target.ToolchainDigest) ||
            dependencies.Any(d => d is null || !IpDigest.Token(d.Id) ||
                !IpDigest.ExactVersion(d.Version) || !IpDigest.Valid(d.Sha256)) ||
            dependencies.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != dependencies.Length ||
            evidence.Length == 0 ||
            evidence.Any(e => e is null || !IpDigest.Token(e.EvidenceId) ||
                !IpDigest.Valid(e.Digest) || !IpDigest.Valid(e.SourceDigest) ||
                !IpDigest.Valid(e.HwirDigest) || !IpDigest.Valid(e.RtlDigest) ||
                !IpDigest.Valid(e.ToolchainDigest) || e.Level < HwProofLevel.Functional ||
                !Enum.IsDefined(e.Level) ||
                e.SourceDigest != value.Provider.SourceDigest ||
                e.ToolchainDigest != value.Target.ToolchainDigest) ||
            evidence.Select(e => e.EvidenceId).Distinct(StringComparer.Ordinal).Count() != evidence.Length ||
            !value.Provider.DependencyDigests.SequenceEqual(
                dependencies.Select(d => d.Sha256), StringComparer.Ordinal))
            throw new IpQualificationException(IpDiagnosticCodes.LockMismatch,
                "Provider lock has duplicate, invalid or inconsistent dependency/evidence pins.");
        return JsonSerializer.Serialize(value with
        {
            Dependencies = dependencies,
            Evidence = evidence
        }, IpLocalManifestCodec.JsonOptions);
    }

    public static string Digest(IpQualifiedProviderLock value) => IpDigest.Sha256(LockDomain + CanonicalJson(value));

    public static void Verify(IpQualifiedProviderLock actual, string digest,
        IpLocalManifest manifest, IReadOnlyList<HwEvidenceReference> evidence)
    {
        IpQualifiedProviderLock expected = Create(manifest, evidence);
        if (!IpDigest.Valid(digest) || CanonicalJson(actual) != CanonicalJson(expected) ||
            Digest(expected) != digest)
            throw new IpQualificationException(IpDiagnosticCodes.LockMismatch,
                "Provider lock differs from the exact manifest, target, dependencies or evidence.");
    }
}

internal static class IpCompatibilityEngine
{
    public static HardwareIpCompatibility Compare(HwHardwareContract? expected,
        HardwareIpCandidate? candidate, HwTargetDescription? target,
        IReadOnlyList<HwEvidenceReference>? evidence, IHardwareIpEvidenceAuthority? authority)
    {
        List<HwDiagnostic> diagnostics = new List<HwDiagnostic>();
        bool functional = true, temporal = true, structural = true, technology = true, license = true, verified = true;
        void Reject(string code, string reason, string category)
        {
            diagnostics.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, reason));
            switch (category)
            {
                case "functional": functional = false; break;
                case "temporal": temporal = false; break;
                case "structural": structural = false; break;
                case "technology": technology = false; break;
                case "license": license = false; break;
                case "evidence": verified = false; break;
            }
        }
        if (expected is null || candidate is null || target is null ||
            candidate.ProvidedContract is null || candidate.ProvidedContract.Ports is null ||
            expected.Ports is null || candidate.ProvidedContract.Timing is null || expected.Timing is null)
        {
            Reject(IpDiagnosticCodes.InvalidManifest, "Null or incomplete contract.", "structural");
            return new(false, false, false, false, false, false, diagnostics);
        }

        HwHardwareContract provided = candidate.ProvidedContract;
        // Reject malformed caller-owned objects before traversing ports in
        // protocol checks. Null items are possible at runtime despite C# NRT.
        if (expected.Ports.Count > 256 || provided.Ports.Count > 256 ||
            expected.Ports.Any(p => p is null || p.Type is null) ||
            provided.Ports.Any(p => p is null || p.Type is null))
        {
            Reject(IpDiagnosticCodes.PortMismatch, "Null port or port type.", "structural");
            return new(false, false, false, false, false, false, diagnostics);
        }
        if (!string.Equals(expected.SemanticId, provided.SemanticId, StringComparison.Ordinal) ||
            expected.Kind != provided.Kind || expected.Overflow != provided.Overflow ||
            expected.Faults != provided.Faults)
            Reject(IpDiagnosticCodes.SemanticMismatch,
                "Semantic ID, module kind, overflow and fault policy must match exactly.", "functional");

        if (expected.Ports.Any(p => p is null || p.Type is null || p.Type.Width < 1) ||
            provided.Ports.Any(p => p is null || p.Type is null || p.Type.Width < 1) ||
            expected.Ports.Any(p => p.Direction == HwPortDirection.InOut ||
                p.Type.FourState || p.Type.Signedness == HwSignedness.Mixed) ||
            provided.Ports.Any(p => p.Direction == HwPortDirection.InOut ||
                p.Type.FourState || p.Type.Signedness == HwSignedness.Mixed) ||
            !expected.Ports.Any(p => p.Direction == HwPortDirection.Output) ||
            !provided.Ports.Any(p => p.Direction == HwPortDirection.Output) ||
            expected.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != expected.Ports.Count ||
            provided.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != provided.Ports.Count ||
            expected.Ports.Count != provided.Ports.Count ||
            !expected.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)
                .SequenceEqual(provided.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)))
            Reject(IpDiagnosticCodes.PortMismatch,
                "Full named port direction/type/width/signedness/four-state/kind/clock-domain mismatch.", "structural");

        if (expected.Timing != provided.Timing ||
            expected.Timing.LatencyCycles < 0 || expected.Timing.InitiationInterval < 1)
            Reject(IpDiagnosticCodes.TimingMismatch,
                "Latency, initiation interval and clock domain mismatch.", "temporal");
        if (expected.Reset != provided.Reset)
            Reject(IpDiagnosticCodes.ResetMismatch,
                "Reset signal, synchrony, polarity or reset value mismatch.", "temporal");
        if (expected.Memory != provided.Memory)
            Reject(IpDiagnosticCodes.MemoryMismatch,
                "Memory depth/width/ports/latency/RDW/byte-enable/clock mismatch.", "temporal");

        if (expected.Ports.Any(p => p.Kind == HwSignalKind.Channel) ||
            provided.Ports.Any(p => p.Kind == HwSignalKind.Channel))
            Reject(IpDiagnosticCodes.UnrepresentableHandshake,
                "HwHardwareContract has no handshake/backpressure protocol definition.", "temporal");
        if (expected.Kind != HwModuleKind.Combinational || provided.Kind != HwModuleKind.Combinational ||
            expected.Ports.Any(p => p.Kind is HwSignalKind.Clock or HwSignalKind.Reset) ||
            provided.Ports.Any(p => p.Kind is HwSignalKind.Clock or HwSignalKind.Reset) ||
            expected.Ports.Any(p => p.ClockDomain is not null) ||
            provided.Ports.Any(p => p.ClockDomain is not null) ||
            expected.Reset is not null || provided.Reset is not null ||
            expected.Timing.ClockDomain is not null || provided.Timing.ClockDomain is not null)
            Reject(IpDiagnosticCodes.UnrepresentableClockEdge,
                "Clock edge and reset-to-clock relation are absent from current shared contract.", "temporal");
        if (expected.Memory is not null || provided.Memory is not null ||
            expected.Ports.Any(p => p.Kind == HwSignalKind.Memory) ||
            provided.Ports.Any(p => p.Kind == HwSignalKind.Memory))
            Reject(IpDiagnosticCodes.UnrepresentableCollision,
                "RAM port collision priority/order is not encoded in the current contract.", "temporal");
        if (expected.Kind == HwModuleKind.Combinational &&
            (expected.Timing.LatencyCycles != 0 || expected.Timing.InitiationInterval != 1))
            Reject(IpDiagnosticCodes.TimingMismatch,
                "Current local profile admits only zero-cycle II=1 combinational IP.", "temporal");

        IpCandidateQualification? qualification = candidate.Qualification;
        IpLocalManifest? manifest = qualification?.Manifest;
        if (manifest is null || qualification is null)
            Reject(IpDiagnosticCodes.ManifestMismatch, "Candidate lacks a verified local manifest pin.", "structural");
        else
        {
            try
            {
                string canonicalDigest = IpLocalManifestCodec.Digest(manifest);
                if (qualification.ManifestDigest != canonicalDigest ||
                    candidate.Provider != manifest.Provider || candidate.Version != manifest.Version ||
                    candidate.CoreId != manifest.CoreId || candidate.TopModule != manifest.TopModule ||
                    JsonSerializer.Serialize(provided with
                    {
                        Ports = provided.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray()
                    }, IpLocalManifestCodec.JsonOptions) !=
                        JsonSerializer.Serialize(manifest.Contract with
                        {
                            Ports = manifest.Contract.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray()
                        }, IpLocalManifestCodec.JsonOptions))
                    Reject(IpDiagnosticCodes.ManifestMismatch,
                        "Provider/core/version/top/contract or canonical manifest digest changed.", "structural");
            }
            catch (IpQualificationException error)
            {
                Reject(error.Code, error.Message, "structural");
                // Never reuse an invalid manifest in later dependency, target
                // or evidence loops (which would otherwise throw NRE).
                manifest = null;
            }
        }
        if (!IpDigest.Valid(candidate.SourceDigest) || manifest is null ||
            candidate.SourceDigest != manifest.SourceDigest)
            Reject(IpDiagnosticCodes.SourceMismatch, "Source SHA-256 is missing or stale.", "structural");
        if (manifest is null || candidate.Dependencies is null ||
            !candidate.Dependencies.SequenceEqual(
                manifest.Dependencies.OrderBy(d => d.Id, StringComparer.Ordinal).Select(d => d.Sha256),
                StringComparer.Ordinal))
            Reject(IpDiagnosticCodes.DependencyMismatch,
                "Exact dependency version/digest pins differ from the catalog.", "structural");
        if (manifest is null || !IpLicensePolicy.IsAllowed(candidate.LicenseSpdx) ||
            candidate.LicenseSpdx != manifest.LicenseSpdx)
            Reject(IpDiagnosticCodes.UnknownLicense, "SPDX ID is not explicitly approved/pinned.", "license");

        if (manifest is null || target.Technology is null || target.ToolchainDigest is null ||
            !IpDigest.Valid(target.ToolchainDigest) ||
            new IpTargetPin(target.Name, target.Family, target.Backend,
                target.Technology ?? "", target.ToolchainDigest ?? "") != manifest.Target)
            Reject(IpDiagnosticCodes.UnsupportedTarget,
                "Exact target name/family/backend/technology/toolchain digest mismatch.", "technology");

        if (manifest is null || evidence is null || evidence.Count == 0 ||
            manifest.EvidencePins.Count == 0)
            Reject(IpDiagnosticCodes.EvidenceRequired, "Explicit external evidence is required.", "evidence");
        else if (evidence.Count > 128 || evidence.Any(e => e is null))
            Reject(IpDiagnosticCodes.EvidenceMismatch,
                "Null or over-budget proof entry in externally provided evidence.", "evidence");
        else
        {
            HwEvidenceReference[] ordered = evidence.OrderBy(e => e.EvidenceId, StringComparer.Ordinal).ToArray();
            if (ordered.Length != manifest.EvidencePins.Count ||
                !ordered.SequenceEqual(manifest.EvidencePins.OrderBy(e => e.EvidenceId, StringComparer.Ordinal)) ||
                ordered.Any(e => !IpDigest.Valid(e.Digest) || !IpDigest.Valid(e.HwirDigest) ||
                    !IpDigest.Valid(e.RtlDigest) || e.SourceDigest != candidate.SourceDigest ||
                    e.ToolchainDigest != target.ToolchainDigest ||
                    e.Level < HwProofLevel.Functional))
                Reject(IpDiagnosticCodes.EvidenceMismatch,
                    "Proof level or exact evidence/source/HWIR/RTL/toolchain linkage mismatch.", "evidence");
            // Never send malformed or ineligible metadata to an external proof
            // authority. Its output is not needed once any other gate has failed.
            bool attested = authority is not null &&
                functional && temporal && structural && technology && license &&
                verified;
            if (attested)
            {
                try { attested = ordered.All(e => authority!.IsVerified(e, manifest, target)); }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    attested = false; // Authority/tool failure never grants qualification.
                }
            }
            if (!attested)
                Reject(IpDiagnosticCodes.EvidenceUnverified,
                    "Independent evidence authority did not verify the evidence payload.", "evidence");
        }

        return new(functional, temporal, structural, technology, license, verified,
            diagnostics.AsReadOnly());
    }
}
