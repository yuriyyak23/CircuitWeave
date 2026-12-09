using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Validates additive EventSource activity identifiers without pairing binder events.</summary>
internal static class CSharpHlsCscManagedLoadObservationV3
{
    public const string Schema = "circuitweave.csc-managed-assembly-load-observation/v3";
    private const int MaximumBinderEvents = 8192;
    private static readonly string[] EventProperties =
        ["eventId", "eventName", "payloadNames", "payloadValues", "activityId", "relatedActivityId"];

    public static bool IsV3(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("schema", out JsonElement schema) &&
        schema.ValueKind == JsonValueKind.String && schema.GetString() == Schema;

    public static void Validate(JsonElement root)
    {
        if (!IsV3(root) || !root.TryGetProperty("binderEvents", out JsonElement events) ||
            events.ValueKind != JsonValueKind.Array || events.GetArrayLength() > MaximumBinderEvents)
            throw new InvalidDataException("Managed-load observation v3 schema or binder-event collection is invalid.");

        foreach (JsonElement row in events.EnumerateArray())
        {
            ExactProperties(row, EventProperties);
            if (!row.TryGetProperty("eventId", out JsonElement eventId) || !eventId.TryGetInt32(out int id) ||
                id is not (290 or 291 or 292))
                throw new InvalidDataException("Binder event ID is unsupported.");
            if (!row.TryGetProperty("eventName", out JsonElement eventName) || eventName.ValueKind != JsonValueKind.String ||
                eventName.GetString() is not ("AssemblyLoadStart" or "AssemblyLoadStop" or "ResolutionAttempted"))
                throw new InvalidDataException("Binder event name is unsupported.");
            if (!row.TryGetProperty("payloadNames", out JsonElement names) || names.ValueKind != JsonValueKind.Array || names.GetArrayLength() > 32 ||
                !row.TryGetProperty("payloadValues", out JsonElement values) || values.ValueKind != JsonValueKind.Array ||
                names.GetArrayLength() != values.GetArrayLength())
                throw new InvalidDataException("Binder event payload arrays are invalid.");
            HashSet<string> uniqueNames = new(StringComparer.Ordinal);
            foreach (JsonElement name in names.EnumerateArray())
                if (name.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(name.GetString()) || !uniqueNames.Add(name.GetString()!))
                    throw new InvalidDataException("Binder event payload names are malformed or duplicated.");
            foreach (JsonElement value in values.EnumerateArray())
                if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                    throw new InvalidDataException("Binder event payload values must be strings or null.");
            ValidateActivityId(row.GetProperty("activityId"));
            ValidateActivityId(row.GetProperty("relatedActivityId"));
        }
    }

    private static void ValidateActivityId(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return;
        if (value.ValueKind != JsonValueKind.String || !Guid.TryParseExact(value.GetString(), "D", out Guid parsed) ||
            parsed == Guid.Empty || value.GetString() != parsed.ToString("D").ToLowerInvariant())
            throw new InvalidDataException("Binder activity ID must be null or a canonical nonempty lowercase GUID.");
    }

    private static void ExactProperties(JsonElement element, IReadOnlyCollection<string> expected)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Binder event row must be an object.");
        HashSet<string> allowed = new(expected, StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!allowed.Contains(property.Name) || !seen.Add(property.Name))
                throw new InvalidDataException("Binder event row has an unknown or duplicate property.");
        if (seen.Count != allowed.Count) throw new InvalidDataException("Binder event row is missing a required property.");
    }
}
