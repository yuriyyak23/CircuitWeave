using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings;

/// <summary>Stable, machine-readable refusal from the v0.2 authoring boundary.</summary>
public sealed class HardwareManifestException(string code, string message)
    : Exception($"{code}: {message}")
{
    public string Code { get; } = code;
}

public static class HardwareManifestDiagnosticCodes
{
    public const string InvalidJson = "HWB0100";
    public const string UnknownField = "HWB0101";
    public const string DuplicateField = "HWB0102";
    public const string InvalidValue = "HWB0103";
    public const string DuplicateBinding = "HWB0104";
    public const string UnreadableInput = "HWB0105";
    public const string LossyDowngrade = "HWB0304";
}

/// <summary>
/// Strict parser for the repository's bindings.v0.2.schema.json subset.
/// Canonicalization is an *authoring identity*, never source resolution or proof.
/// No manifest status is elevated by this class.
/// </summary>
public static partial class HardwareManifestCodec
{
    private const int MaximumInputBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = CreateSerializerOptions();

    private static readonly Dictionary<string, string[]> Required = new(StringComparer.Ordinal)
    {
        ["root"] = ["schemaVersion", "generatorTargetFramework", "toolchain", "bindings"],
        ["toolchain"] = ["sdkPin", "languageVersion", "hardwareLanguageProfile", "backend"],
        ["binding"] = ["bindingId", "revision", "status", "source", "hardware", "implementation", "policy", "evidence"],
        ["source"] = ["repository", "commit", "path", "type", "member", "memberKind", "parameterTypes", "returnType", "genericArity"],
        ["hardware"] = ["moduleName", "kind", "semanticId"],
        ["implementation"] = ["kind"],
        ["policy"] = ["languageProfile", "target", "requiredLadder"],
        ["evidence"] = ["evidenceId", "digest", "level"]
    };

    private static readonly Dictionary<string, string[]> Optional = new(StringComparer.Ordinal)
    {
        ["binding"] = ["blockReason"],
        ["source"] = ["assembly", "sourceDigest", "symbolDigest"],
        ["hardware"] = ["resultWidth", "signedness", "overflow", "latencyCycles", "initiationInterval", "clock", "reset"],
        ["implementation"] = ["componentType", "providerId", "providerVersion", "moduleTop"]
    };

    public static HardwareBindingsManifest LoadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            FileInfo info = new FileInfo(path);
            if (info.Length > MaximumInputBytes)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Manifest exceeds the 4 MiB input limit.");
            return Parse(File.ReadAllText(path, new UTF8Encoding(false, true)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            throw new HardwareManifestException(HardwareManifestDiagnosticCodes.UnreadableInput,
                $"Cannot read manifest: {ex.Message}");
        }
    }

    public static HardwareBindingsManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (Encoding.UTF8.GetByteCount(json) > MaximumInputBytes)
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Manifest exceeds the 4 MiB input limit.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 64
            });
            ValidateObject(document.RootElement, "root", "$");
            HardwareBindingsManifest manifest = JsonSerializer.Deserialize<HardwareBindingsManifest>(
                document.RootElement.GetRawText(), Options)
                ?? throw new HardwareManifestException(HardwareManifestDiagnosticCodes.InvalidValue, "Null manifest.");
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (HardwareBindingEntry binding in manifest.Bindings)
                if (!ids.Add(binding.BindingId))
                    Fail(HardwareManifestDiagnosticCodes.DuplicateBinding, $"Repeated bindingId: {binding.BindingId}");
            return manifest;
        }
        catch (JsonException ex)
        {
            throw new HardwareManifestException(HardwareManifestDiagnosticCodes.InvalidJson,
                $"Malformed JSON or incompatible DTO: {ex.Message}");
        }
    }

    public static string CanonicalJson(HardwareBindingsManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        JsonElement element = JsonSerializer.SerializeToElement(manifest, Options);
        // Revalidate programmatic DTOs; never silently canonicalize invalid objects.
        _ = Parse(element.GetRawText());
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
            WriteCanonical(writer, element, "");
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string Sha256(HardwareBindingsManifest manifest) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CanonicalJson(manifest))))
            .ToLowerInvariant();

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value, string property)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty field in value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(field.Name);
                    WriteCanonical(writer, field.Value, field.Name);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                JsonElement[] items = value.EnumerateArray().ToArray();
                if (property == "bindings")
                    items = items.OrderBy(x => x.GetProperty("bindingId").GetString(), StringComparer.Ordinal).ToArray();
                foreach (JsonElement item in items)
                    WriteCanonical(writer, item, "");
                writer.WriteEndArray();
                break;
            case JsonValueKind.String: writer.WriteStringValue(value.GetString()); break;
            case JsonValueKind.Number: writer.WriteNumberValue(value.GetInt32()); break;
            case JsonValueKind.True: writer.WriteBooleanValue(true); break;
            case JsonValueKind.False: writer.WriteBooleanValue(false); break;
            default:
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Unexpected JSON kind in canonical manifest.");
                break;
        }
    }

    private static void ValidateObject(JsonElement value, string kind, string path)
    {
        if (value.ValueKind != JsonValueKind.Object)
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be an object.");
        HashSet<string> encountered = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty field in value.EnumerateObject())
        {
            string name = field.Name;
            if (!encountered.Add(name))
                Fail(HardwareManifestDiagnosticCodes.DuplicateField, $"Duplicate property {path}.{name}");
            if (!Required[kind].Contains(name, StringComparer.Ordinal) &&
                !(Optional.TryGetValue(kind, out string[]? others) && others.Contains(name, StringComparer.Ordinal)))
                Fail(HardwareManifestDiagnosticCodes.UnknownField, $"Unknown property {path}.{name}");
            ValidateField(field.Value, kind, name, path + "." + name);
        }
        foreach (string name in Required[kind])
            if (!encountered.Contains(name))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"Missing required property {path}.{name}");

        if (kind != "binding") return;
        string? status = value.GetProperty("status").GetString();
        if (status == "blocked" && !encountered.Contains("blockReason"))
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: blocked requires blockReason.");
        if (status == "verified" && value.GetProperty("evidence").GetArrayLength() == 0)
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: verified requires evidence (not proof of validity).");
    }

    private static void ValidateField(JsonElement value, string kind, string name, string path)
    {
        string? childKind = (kind, name) switch
        {
            ("root", "toolchain") => "toolchain",
            ("binding", "source") => "source",
            ("binding", "hardware") => "hardware",
            ("binding", "implementation") => "implementation",
            ("binding", "policy") => "policy",
            _ => null
        };
        if (childKind is not null)
        {
            ValidateObject(value, childKind, path);
            return;
        }

        if ((kind, name) is ("root", "bindings") or ("binding", "evidence"))
        {
            if (value.ValueKind != JsonValueKind.Array || (kind == "root" && value.GetArrayLength() == 0))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be a non-empty bindings array or evidence array.");
            string itemKind = kind == "root" ? "binding" : "evidence";
            int index = 0;
            HashSet<string> evidenceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement item in value.EnumerateArray())
            {
                ValidateObject(item, itemKind, $"{path}[{index++}]");
                if (itemKind == "evidence" && !evidenceIds.Add(item.GetProperty("evidenceId").GetString()!))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: duplicate evidenceId.");
            }
            return;
        }

        if ((kind, name) is ("source", "parameterTypes") or ("policy", "requiredLadder"))
        {
            if (value.ValueKind != JsonValueKind.Array ||
                (kind == "policy" && value.GetArrayLength() == 0))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be an array.");
            HashSet<string> unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement item in value.EnumerateArray())
            {
                string itemValue = RequiredString(item, path);
                if (kind == "policy" && !unique.Add(itemValue))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: duplicate required ladder level.");
            }
            return;
        }

        if (name is "revision" or "genericArity" or "resultWidth" or "latencyCycles" or "initiationInterval")
        {
            int minimum = name is "revision" or "resultWidth" or "initiationInterval" ? 1 : 0;
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number < minimum)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be an integer >= {minimum}.");
            return;
        }

        string text = RequiredString(value, path);
        string? choices = (kind, name) switch
        {
            ("root", "schemaVersion") => "hwbindings/v0.2",
            ("root", "generatorTargetFramework") => "net11.0",
            ("binding", "status") => "proposed|blocked|verified",
            ("source", "memberKind") => "type|field|method",
            ("hardware", "kind") => "combinational|clocked|memory|externalIp",
            ("hardware", "signedness") => "unsigned|signed|mixed",
            ("hardware", "overflow") => "wrap|checked|saturate",
            ("implementation", "kind") => "extracted|component|externalIp",
            _ => null
        };
        if (choices is not null && !choices.Split('|').Contains(text, StringComparer.Ordinal))
            Fail(kind == "root" && name == "schemaVersion"
                    ? HardwareBindingDiagnosticCodes.UnknownSchema : HardwareManifestDiagnosticCodes.InvalidValue,
                $"{path}: unsupported value '{text}'.");
        if (kind == "source" && name == "commit" && !IsLowerHex(text, 40))
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be a 40-character lowercase commit SHA.");
        if ((kind == "source" && name is "sourceDigest" or "symbolDigest") ||
            (kind == "evidence" && name == "digest"))
            if (!IsLowerHex(text, 64))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be a lowercase SHA-256 hex digest.");
        if (kind == "source" && name == "path" &&
            (text.StartsWith('/') || text.Contains('\\') ||
             text.Split('/').Any(segment => segment is "" or "." or "..")))
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be a normalized relative repository path.");
    }

    private static string RequiredString(JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be a non-empty string.");
        string text = value.GetString()!;
        if (!text.IsNormalized(NormalizationForm.FormC))
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be Unicode NFC normalized.");
        return text;
    }

    private static bool IsLowerHex(string value, int length) =>
        value.Length == length && value.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        JsonSerializerOptions result = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        result.Converters.Add(new JsonStringEnumConverter<HwBindingStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return result;
    }

    private static void Fail(string code, string reason) =>
        throw new HardwareManifestException(code, reason);
}


/// <summary>
/// Strict v0.3 authoring grammar. Separate from the frozen v0.2 Parse API.
/// JSON Schema covers shape; this validator additionally checks cross-field semantics.
/// </summary>
public static partial class HardwareManifestCodec
{
    public const string SchemaVersionV03 = "hwbindings/v0.3";
    public const string ManifestDigestDomainV03 = "CircuitWeave/bindings-manifest/v0.3\n";

    private static readonly Dictionary<string, string[]> RequiredV03 = new(StringComparer.Ordinal)
    {
        ["root03"] = ["schemaVersion", "generatorTargetFramework", "toolchain", "bindings"],
        ["binding03"] = ["bindingId", "revision", "status", "source", "hardware", "implementation", "policy", "evidence"],
        ["hardware03"] = ["moduleName", "kind", "semanticId", "ports", "latencyCycles", "initiationInterval", "overflow", "faults"],
        ["port03"] = ["name", "kind", "direction", "width", "signedness", "fourState"],
        ["clock03"] = ["signal", "edge"],
        ["reset03"] = ["signal", "polarity", "kind"],
        ["faults03"] = ["mode", "codes"],
        ["memory03"] = ["depth", "wordWidth", "readDuringWrite", "writeCollision", "ports"],
        ["memoryPort03"] = ["name", "mode", "addressPort"],
        ["channel03"] = ["name", "direction", "ordering", "validPort", "readyPort", "payloadPorts"]
    };
    private static readonly Dictionary<string, string[]> OptionalV03 = new(StringComparer.Ordinal)
    {
        ["binding03"] = ["blockReason"],
        ["hardware03"] = ["clock", "reset", "memory", "channels"],
        ["faults03"] = ["faultPort"],
        ["memoryPort03"] = ["dataInPort", "dataOutPort", "writeEnablePort"]
    };

    /// <summary>
    /// Version-discriminated, size-bounded UTF-8 file reader. The legacy LoadFile
    /// API deliberately retains its v0.2-only return type and semantics.
    /// </summary>
    public static VersionedHardwareBindingsManifest LoadFileVersioned(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            // File.ReadAllText auto-detects UTF-16/UTF-32 BOMs even when an explicit
            // encoding is passed. Read exact bytes to enforce UTF-8-only input.
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaximumInputBytes)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Manifest exceeds the 4 MiB limit.");
            byte[] bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Manifest grew beyond its bounded size.");
            UTF8Encoding utf8 = new UTF8Encoding(false, true);
            string decoded = utf8.GetString(bytes);
            // BOM-prefixed input is not canonical, and must not be auto-transcoded.
            if (decoded.Length > 0 && decoded[0] == (char)0xFEFF)
                Fail(HardwareManifestDiagnosticCodes.InvalidJson,
                    "UTF-8 BOM is not permitted in canonical versioned manifests.");
            return ParseVersioned(decoded);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            throw new HardwareManifestException(HardwareManifestDiagnosticCodes.UnreadableInput,
                $"Cannot read versioned manifest: {ex.Message}");
        }
    }

    /// <summary>Explicit v0.3-only loader; never silently downcasts to v0.2.</summary>
    public static HardwareBindingsManifestV03 LoadFileV03(string path)
    {
        VersionedHardwareBindingsManifest versioned = LoadFileVersioned(path);
        return versioned.V03 ?? throw new HardwareManifestException(
            HardwareBindingDiagnosticCodes.UnknownSchema,
            $"Expected {SchemaVersionV03}, got {versioned.SchemaVersion}.");
    }

    /// <summary>
    /// Every JSON object in v0.3 uses case-folded duplicate detection, including
    /// nested toolchain/source/policy/implementation/evidence objects shared with
    /// the frozen v0.2 parser. Detect before any unknown-field classification.
    /// </summary>
    private static void CheckCaseFoldedPropertiesV03(JsonElement element, string path)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty member in element.EnumerateObject())
            {
                if (!seen.Add(member.Name))
                    Fail(HardwareManifestDiagnosticCodes.DuplicateField,
                        $"Duplicate/case-folded property {path}.{member.Name}");
                CheckCaseFoldedPropertiesV03(member.Value, path + "." + member.Name);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement member in element.EnumerateArray())
                CheckCaseFoldedPropertiesV03(member, $"{path}[{index++}]");
        }
    }

    private static int StrictV03Utf8ByteCount(string json)
    {
        try
        {
            return new UTF8Encoding(false, true).GetByteCount(json);
        }
        catch (EncoderFallbackException ex)
        {
            throw new HardwareManifestException(HardwareManifestDiagnosticCodes.InvalidJson,
                $"Ill-formed UTF-16 input cannot be represented as canonical UTF-8: {ex.Message}");
        }
    }

    public static VersionedHardwareBindingsManifest ParseVersioned(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (StrictV03Utf8ByteCount(json) > MaximumInputBytes)
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Manifest exceeds the 4 MiB limit.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 64
            });
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                CheckCaseFoldedPropertiesV03(doc.RootElement, "$");
            JsonElement version = default;
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("schemaVersion", out version) ||
                version.ValueKind != JsonValueKind.String)
                Fail(HardwareBindingDiagnosticCodes.UnknownSchema, "Missing manifest schemaVersion.");
            return version.GetString() switch
            {
                "hwbindings/v0.2" => new("hwbindings/v0.2", Parse(json), null),
                SchemaVersionV03 => new(SchemaVersionV03, null, ParseV03(json)),
                _ => throw new HardwareManifestException(HardwareBindingDiagnosticCodes.UnknownSchema,
                    "Unsupported authoring schemaVersion.")
            };
        }
        catch (JsonException ex)
        {
            throw new HardwareManifestException(HardwareManifestDiagnosticCodes.InvalidJson, ex.Message);
        }
    }

    public static HardwareBindingsManifestV03 ParseV03(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (StrictV03Utf8ByteCount(json) > MaximumInputBytes)
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Manifest exceeds the 4 MiB limit.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 64
            });
            CheckCaseFoldedPropertiesV03(doc.RootElement, "$");
            ValidateObjectV03(doc.RootElement, "root03", "$");
            HardwareBindingsManifestV03 result = JsonSerializer.Deserialize<HardwareBindingsManifestV03>(
                doc.RootElement.GetRawText(), Options)
                ?? throw new HardwareManifestException(HardwareManifestDiagnosticCodes.InvalidValue, "Null v0.3 document.");
            ValidateSemanticsV03(result);
            return result;
        }
        catch (JsonException ex)
        {
            throw new HardwareManifestException(HardwareManifestDiagnosticCodes.InvalidJson,
                $"Malformed v0.3 JSON or incompatible DTO: {ex.Message}");
        }
    }

    public static string CanonicalJsonV03(HardwareBindingsManifestV03 manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        JsonElement data = JsonSerializer.SerializeToElement(manifest, Options);
        _ = ParseV03(data.GetRawText()); // Programmatic DTOs must pass exactly the same checks.
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
            WriteCanonical(writer, data, "");
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>A new digest domain, separate from the byte-for-byte legacy v0.2 SHA-256.</summary>
    public static string Sha256V03(HardwareBindingsManifestV03 manifest) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            ManifestDigestDomainV03 + CanonicalJsonV03(manifest))))
            .ToLowerInvariant();

    /// <summary>V0.2 cannot encode mandatory v0.3 ports/faults/protocol/timing; loss is fatal.</summary>
    public static HardwareBindingsManifest DowngradeV03(HardwareBindingsManifestV03 manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        _ = CanonicalJsonV03(manifest);
        throw new HardwareManifestException(HardwareManifestDiagnosticCodes.LossyDowngrade,
            "v0.2 lacks exact ports, faults, clock edge, reset kind/polarity, memory collisions and channels.");
    }

    private static void ValidateObjectV03(JsonElement value, string kind, string path)
    {
        if (value.ValueKind != JsonValueKind.Object)
            Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be an object.");
        HashSet<string> exact = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> folded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        JsonProperty[] members = value.EnumerateObject().ToArray();
        // Duplicate/case-folded keys win over unknown keys, independent of wire ordering.
        foreach (JsonProperty field in members)
            if (!exact.Add(field.Name) || !folded.Add(field.Name))
                Fail(HardwareManifestDiagnosticCodes.DuplicateField,
                    $"Duplicate/case-folded property {path}.{field.Name}");
        foreach (JsonProperty field in members)
        {
            string name = field.Name;
            if (!RequiredV03[kind].Contains(name, StringComparer.Ordinal) &&
                !(OptionalV03.TryGetValue(kind, out string[]? others) && others.Contains(name, StringComparer.Ordinal)))
                Fail(HardwareManifestDiagnosticCodes.UnknownField, $"Unknown v0.3 property {path}.{name}");
            ValidateFieldV03(field.Value, kind, name, path + "." + name);
        }
        foreach (string required in RequiredV03[kind])
            if (!exact.Contains(required))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"Missing required v0.3 property {path}.{required}");

        if (kind == "binding03")
        {
            string? status = value.GetProperty("status").GetString();
            if (status == "blocked" && !exact.Contains("blockReason"))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: blocked requires blockReason.");
            if (status == "verified" && value.GetProperty("evidence").GetArrayLength() == 0)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: verified needs evidence, not proof.");
        }
        if (kind == "hardware03")
        {
            string? hwKind = value.GetProperty("kind").GetString();
            bool sequential = hwKind is "clocked" or "memory" or "externalIp";
            if (sequential && (!exact.Contains("clock") || !exact.Contains("reset")))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: {hwKind} requires clock and reset.");
            if (!sequential && (exact.Contains("clock") || exact.Contains("reset")))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: combinational forbids clock/reset.");
            if ((hwKind == "memory") != exact.Contains("memory"))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: memory geometry must match kind.");
        }
        if (kind == "faults03")
        {
            bool none = value.GetProperty("mode").GetString() == "none";
            int count = value.GetProperty("codes").GetArrayLength();
            if ((none && (count != 0 || exact.Contains("faultPort"))) ||
                (!none && (count == 0 || !exact.Contains("faultPort"))))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: explicit fault port/codes required by mode.");
        }
        if (kind == "memoryPort03")
        {
            string? mode = value.GetProperty("mode").GetString();
            bool read = mode is "read" or "readWrite";
            bool write = mode is "write" or "readWrite";
            if (exact.Contains("dataOutPort") != read ||
                exact.Contains("dataInPort") != write ||
                exact.Contains("writeEnablePort") != write)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: memory port controls must match mode.");
        }
    }

    private static void ValidateFieldV03(JsonElement value, string kind, string name, string path)
    {
        string? child = (kind, name) switch
        {
            ("root03", "toolchain") => "toolchain",
            ("binding03", "source") => "source",
            ("binding03", "hardware") => "hardware03",
            ("binding03", "implementation") => "implementation",
            ("binding03", "policy") => "policy",
            ("hardware03", "clock") => "clock03",
            ("hardware03", "reset") => "reset03",
            ("hardware03", "faults") => "faults03",
            ("hardware03", "memory") => "memory03",
            _ => null
        };
        if (child is not null)
        {
            if (RequiredV03.ContainsKey(child)) ValidateObjectV03(value, child, path);
            else ValidateObject(value, child, path);
            return;
        }

        string? items = (kind, name) switch
        {
            ("root03", "bindings") => "binding03",
            ("binding03", "evidence") => "evidence",
            ("hardware03", "ports") => "port03",
            ("hardware03", "channels") => "channel03",
            ("memory03", "ports") => "memoryPort03",
            _ => null
        };
        if (items is not null)
        {
            if (value.ValueKind != JsonValueKind.Array ||
                ((kind, name) is ("root03", "bindings") or ("hardware03", "ports") or
                    ("memory03", "ports")) && value.GetArrayLength() == 0)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} requires a non-empty array.");
            int index = 0;
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement element in value.EnumerateArray())
            {
                if (RequiredV03.ContainsKey(items)) ValidateObjectV03(element, items, $"{path}[{index++}]");
                else ValidateObject(element, items, $"{path}[{index++}]");
                if (items == "evidence" && !ids.Add(element.GetProperty("evidenceId").GetString()!))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path}: duplicate evidence ID.");
            }
            return;
        }

        if ((kind, name) is ("faults03", "codes") or ("channel03", "payloadPorts"))
        {
            if (value.ValueKind != JsonValueKind.Array ||
                (kind == "channel03" && value.GetArrayLength() == 0))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be an array.");
            HashSet<string> distinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement item in value.EnumerateArray())
                if (!distinct.Add(RequiredString(item, path)))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} contains duplicates.");
            return;
        }
        if (name == "fourState" && kind == "port03")
        {
            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be boolean.");
            return;
        }
        if (name is "revision" or "width" or "latencyCycles" or "initiationInterval" or "depth" or "wordWidth")
        {
            int minimum = name == "latencyCycles" ? 0 : 1;
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) ||
                number < minimum)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"{path} must be an integer >= {minimum}.");
            return;
        }
        string text = RequiredString(value, path);
        string? choices = (kind, name) switch
        {
            ("root03", "schemaVersion") => SchemaVersionV03,
            ("root03", "generatorTargetFramework") => "net11.0",
            ("binding03", "status") => "proposed|blocked|verified",
            ("hardware03", "kind") => "combinational|clocked|memory|externalIp",
            ("hardware03", "overflow") => "wrap|checked|saturate|notApplicable",
            ("port03", "kind") => "data|clock|reset|channel|memory",
            ("port03", "direction") => "input|output|inOut",
            ("port03", "signedness") => "unsigned|signed",
            ("clock03", "edge") => "rising|falling",
            ("reset03", "polarity") => "activeHigh|activeLow",
            ("reset03", "kind") => "synchronous|asynchronous",
            ("faults03", "mode") => "none|trap|flag",
            ("memory03", "readDuringWrite") => "oldData|newData|noChange",
            ("memory03", "writeCollision") => "reject|firstPortWins|lastPortWins",
            ("memoryPort03", "mode") => "read|write|readWrite",
            ("channel03", "direction") => "source|sink",
            ("channel03", "ordering") => "inOrder|unordered",
            _ => null
        };
        if (choices is not null && !choices.Split('|').Contains(text, StringComparer.Ordinal))
            Fail(kind == "root03" && name == "schemaVersion"
                ? HardwareBindingDiagnosticCodes.UnknownSchema : HardwareManifestDiagnosticCodes.InvalidValue,
                $"{path}: invalid value '{text}'.");
    }

    private static void ValidateSemanticsV03(HardwareBindingsManifestV03 manifest)
    {
        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (HardwareBindingEntryV03 binding in manifest.Bindings)
        {
            if (!ids.Add(binding.BindingId))
                Fail(HardwareManifestDiagnosticCodes.DuplicateBinding, $"Repeated/case-folded bindingId {binding.BindingId}");
            HardwareBindingHardwareV03 hw = binding.Hardware;
            Dictionary<string, HardwareBindingPortV03> ports = new Dictionary<string, HardwareBindingPortV03>(StringComparer.OrdinalIgnoreCase);
            foreach (HardwareBindingPortV03 p in hw.Ports)
                if (!ports.TryAdd(p.Name, p))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, $"Binding {binding.BindingId}: colliding port names.");
            HardwareBindingPortV03 Lookup(string name, string direction, string kind, int? width = null)
            {
                if (!ports.TryGetValue(name, out HardwareBindingPortV03? p) || p.Direction != direction ||
                    p.Kind != kind || (width is not null && p.Width != width))
                    throw new HardwareManifestException(HardwareManifestDiagnosticCodes.InvalidValue,
                        $"Binding {binding.BindingId}: {name} is not a {direction} {kind} port with expected width.");
                return p;
            }
            if (hw.Clock is not null) Lookup(hw.Clock.Signal, "input", "clock", 1);
            if (hw.Reset is not null)
            {
                Lookup(hw.Reset.Signal, "input", "reset", 1);
                if (string.Equals(hw.Reset.Signal, hw.Clock?.Signal, StringComparison.OrdinalIgnoreCase))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Clock and reset must be distinct.");
            }
            if (hw.Overflow == "checked" &&
                (hw.Faults.Mode == "none" ||
                 !hw.Faults.Codes.Contains("overflow", StringComparer.Ordinal)))
                Fail(HardwareManifestDiagnosticCodes.InvalidValue,
                    $"Binding {binding.BindingId}: checked overflow requires explicit overflow fault signaling.");
            if (hw.Faults.Mode != "none") Lookup(hw.Faults.FaultPort!, "output", "data", 1);
            if (hw.Kind == "combinational" && hw.LatencyCycles != 0)
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Combinational bindings must have latency 0.");
            if (hw.Kind == "externalIp" && binding.Implementation.Kind != "externalIp")
                Fail(HardwareManifestDiagnosticCodes.InvalidValue, "External IP hardware requires externalIp implementation.");
            if (hw.Memory is { } mem)
            {
                int addrBits = 1;
                long capacity = 2;
                while (capacity < mem.Depth) { capacity <<= 1; addrBits++; }
                HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (HardwareBindingMemoryPortV03 port in mem.Ports)
                {
                    if (!names.Add(port.Name))
                        Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Duplicate/case-folded memory port.");
                    Lookup(port.AddressPort, "input", "memory", addrBits);
                    if (port.Mode != "read")
                    {
                        Lookup(port.DataInPort!, "input", "memory", mem.WordWidth);
                        Lookup(port.WriteEnablePort!, "input", "memory", 1);
                    }
                    if (port.Mode != "write")
                        Lookup(port.DataOutPort!, "output", "memory", mem.WordWidth);
                }
            }
            HashSet<string> channelNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (HardwareBindingChannelV03 channel in hw.Channels)
            {
                if (!channelNames.Add(channel.Name))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Duplicate/case-folded channel name.");
                bool source = channel.Direction == "source";
                Lookup(channel.ValidPort, source ? "output" : "input", "channel", 1);
                Lookup(channel.ReadyPort, source ? "input" : "output", "channel", 1);
                if (string.Equals(channel.ValidPort, channel.ReadyPort, StringComparison.OrdinalIgnoreCase))
                    Fail(HardwareManifestDiagnosticCodes.InvalidValue, "valid and ready ports must differ.");
                foreach (string payload in channel.PayloadPorts)
                {
                    if (string.Equals(payload, channel.ValidPort, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(payload, channel.ReadyPort, StringComparison.OrdinalIgnoreCase))
                        Fail(HardwareManifestDiagnosticCodes.InvalidValue, "Payload cannot alias handshake controls.");
                    Lookup(payload, source ? "output" : "input", "channel");
                }
            }
        }
    }
}
