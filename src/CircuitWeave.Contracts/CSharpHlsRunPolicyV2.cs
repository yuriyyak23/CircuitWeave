using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Contracts;

public enum CSharpHlsRunMode { Prototype, Engineering, Qualification }

public enum CSharpHlsEvidenceProfile { Standard, ExtendedLocal, StrictIndependent }

/// <summary>Requested policy for the opt-in v2 SDK entry point.</summary>
public sealed record CSharpHlsRunPolicyRequest(
    CSharpHlsRunMode Mode,
    CSharpHlsEvidenceProfile Profile = CSharpHlsEvidenceProfile.Standard,
    string RequirementsVersion = CSharpHlsRunPolicyRequest.CurrentRequirementsVersion,
    ImmutableArray<string> ProviderIds = default)
{
    public const string CurrentRequirementsVersion = "1";
}

public enum CSharpHlsPolicyRefusal
{
    InvalidPolicyRequest,
    UnsupportedPolicyRequirements,
    PolicyProviderUnavailable,
    AppliedRunAuthorityUnavailable
}

/// <summary>Frozen Local policy selection. Resolution grants no execution or publication authority.</summary>
public sealed class CSharpHlsResolvedLocalPolicy
{
    private CSharpHlsResolvedLocalPolicy(CSharpHlsRunPolicyRequest requested, ImmutableArray<string> observations)
    {
        (Requested, DeclaredObservations) = (requested, observations);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("schema", "circuitweave.csharp-hls-applied-run-policy/v2");
            json.WriteString("mode", requested.Mode.ToString());
            json.WriteString("profile", requested.Profile.ToString());
            json.WriteString("requirementsVersion", requested.RequirementsVersion);
            void Rows(string name, ImmutableArray<string> rows)
            {
                json.WriteStartArray(name);
                foreach (string row in rows) json.WriteStringValue(row);
                json.WriteEndArray();
            }
            Rows("providerIds", requested.ProviderIds);
            Rows("requiredChecks", RequiredChecks);
            Rows("declaredObservations", observations);
            json.WriteEndObject();
        }
        byte[] raw = buffer.ToArray();
        if (raw.Length > 65_536) throw new InvalidOperationException("Resolved policy exceeds the draft 1 bound.");
        DocumentBytes = ImmutableArray.CreateRange(raw);
        DocumentSha256 = Convert.ToHexStringLower(SHA256.HashData(raw));
    }

    public CSharpHlsRunPolicyRequest Requested { get; }
    public ImmutableArray<string> RequiredChecks => LocalRequiredChecks;

    private static readonly ImmutableArray<string> LocalRequiredChecks =
        ["csharp-semantics", "cfg-ssa-bir", "types-widths", "effect-order", "alias",
         "scheduling", "allocation", "interfaces", "identity", "integrity", "reuse",
         "cancellation", "isolation", "freshness"];
    public ImmutableArray<string> DeclaredObservations { get; }
    public ImmutableArray<byte> DocumentBytes { get; }
    public string DocumentSha256 { get; }

    /// <summary>Accept only bytes emitted by this version of the Local policy resolver.</summary>
    public static bool TryReadCanonical(ReadOnlySpan<byte> bytes, out CSharpHlsResolvedLocalPolicy? policy)
    {
        policy = null;
        if (bytes.Length is < 2 or > 65_536) return false;
        try
        {
            using var document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            string? modeText = root.GetProperty("mode").GetString();
            string? profileText = root.GetProperty("profile").GetString();
            if (!Enum.TryParse<CSharpHlsRunMode>(modeText, out var mode) || mode.ToString() != modeText ||
                !Enum.TryParse<CSharpHlsEvidenceProfile>(profileText, out var profile) || profile.ToString() != profileText)
                return false;
            static ImmutableArray<string> Rows(JsonElement root, string name)
            {
                var rows = root.GetProperty(name);
                if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 128)
                    throw new JsonException("Policy rows exceed bounds.");
                return rows.EnumerateArray().Select(value => value.GetString() ?? "").ToImmutableArray();
            }
            var request = new CSharpHlsRunPolicyRequest(mode, profile,
                root.GetProperty("requirementsVersion").GetString() ?? "", Rows(root, "providerIds"));
            if (!TryResolve(request, Rows(root, "declaredObservations"), out var resolved, out _) ||
                !bytes.SequenceEqual(resolved!.DocumentBytes.AsSpan()))
                return false;
            policy = resolved;
            return true;
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return false;
        }
    }

    /// <summary>The Host must apply environment and project restrictions before invoking this resolver.
    /// ExtendedLocal explicitly declares its additional observations; none are silently omitted.</summary>
    public static bool TryResolve(CSharpHlsRunPolicyRequest requested,
        ImmutableArray<string> declaredObservations, out CSharpHlsResolvedLocalPolicy? policy,
        out CSharpHlsPolicyRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(requested);
        policy = null;
        refusal = CSharpHlsPolicyRefusal.InvalidPolicyRequest;
        if (!Enum.IsDefined(requested.Mode) || !Enum.IsDefined(requested.Profile) ||
            requested.RequirementsVersion is not { Length: > 0 and <= 256 } ||
            requested.Mode == CSharpHlsRunMode.Prototype && requested.Profile == CSharpHlsEvidenceProfile.StrictIndependent)
            return false;
        static bool Valid(ImmutableArray<string> values) => values.IsDefaultOrEmpty ||
            values.Length <= 128 && values.All(value => value is { Length: > 0 and <= 256 } &&
                value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')) &&
            values.Distinct(StringComparer.Ordinal).Count() == values.Length;
        if (!Valid(requested.ProviderIds) || !Valid(declaredObservations)) return false;
        if (requested.RequirementsVersion != CSharpHlsRunPolicyRequest.CurrentRequirementsVersion)
        {
            refusal = CSharpHlsPolicyRefusal.UnsupportedPolicyRequirements;
            return false;
        }
        if (requested.Profile == CSharpHlsEvidenceProfile.StrictIndependent || !requested.ProviderIds.IsDefaultOrEmpty)
        {
            refusal = CSharpHlsPolicyRefusal.PolicyProviderUnavailable;
            return false;
        }
        var observations = declaredObservations.IsDefault ? [] : declaredObservations;
        if ((requested.Profile == CSharpHlsEvidenceProfile.Standard && !observations.IsEmpty) ||
            LocalRequiredChecks.Union(observations, StringComparer.Ordinal).Count() > 128)
            return false;

        var frozen = requested with { ProviderIds = [] };
        policy = new(frozen, observations);
        refusal = null;
        return true;
    }
}

/// <summary>Preflight outcome. Application details belong to an admitted execution receipt.</summary>
public sealed record CSharpHlsRunPolicyAssessment(
    CSharpHlsRunPolicyRequest? Requested,
    CSharpHlsPolicyRefusal Refusal)
{
    public CSharpHlsRunPolicyRequest? Applied => null;
}
