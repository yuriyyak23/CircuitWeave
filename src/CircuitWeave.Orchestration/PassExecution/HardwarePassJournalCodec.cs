using System.Security.Cryptography;
using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration.PassExecution;

/// <summary>
/// Canonical transport for CW-INT-07 pass observations. This is an integrity
/// check only: no pass equivalence, trusted source, or RTL acceptance is inferred.
/// </summary>
public static class HardwarePassJournalCodec
{
    public const string Schema = "cw-int/pass-journal/v1";
    private const int MaxJournalBytes = 16 * 1024 * 1024;
    private const int MaxEntries = 16_384;
    private const int MaxExactOptionsBytes = 16 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions Reader = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32
    };

    public static string CompletedStageMessage(HardwarePassExecutionJournal journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        Serialize(journal);
        return "Revalidated CW-INT-07 candidate pass journal " + journal.Sha256 +
            "; deterministic identity is not equivalence.";
    }

    /// <summary>Seal ordered records using exactly the original CW-INT-07 v1 bytes.</summary>
    public static HardwarePassExecutionJournal Seal(
        string originalDesignDigest, string postDesignDigest,
        IReadOnlyList<HardwareModulePassExecutionRecord> entries)
        => Seal(originalDesignDigest, postDesignDigest, entries, CancellationToken.None);

    private static HardwarePassExecutionJournal Seal(
        string originalDesignDigest, string postDesignDigest,
        IReadOnlyList<HardwareModulePassExecutionRecord> entries,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<HardwareModulePassExecutionRecord> frozen = Freeze(entries, cancellationToken);
        HardwarePassExecutionJournal candidate = new HardwarePassExecutionJournal(Schema,
            originalDesignDigest, postDesignDigest, frozen, "");
        Validate(candidate, checkHash: false);
        byte[] bytes = BodyBytes(candidate, cancellationToken);
        return candidate with { Sha256 = Hash(bytes, cancellationToken) };
    }

    /// <summary>Serialize a journal only when every declared field and hash agrees.</summary>
    public static byte[] Serialize(HardwarePassExecutionJournal journal)
        => Serialize(journal, CancellationToken.None);

    public static byte[] Serialize(HardwarePassExecutionJournal journal,
        CancellationToken cancellationToken)
    {
        // Use the same captured bytes for both hashing and return; never
        // reserialize mutable caller data after having checked another copy.
        ArgumentNullException.ThrowIfNull(journal);
        cancellationToken.ThrowIfCancellationRequested();
        HardwarePassExecutionJournal snapshot = journal with { Entries = Freeze(journal.Entries, cancellationToken) };
        cancellationToken.ThrowIfCancellationRequested();
        Validate(snapshot, checkHash: false);
        byte[] bytes = BodyBytes(snapshot, cancellationToken);
        if (!Sha(journal.Sha256) || Hash(bytes, cancellationToken) != journal.Sha256)
            throw Refuse("Journal SHA-256 is absent or differs from its canonical bytes.");
        return bytes;
    }

    // Capture bounded collections once. Records and strings are immutable,
    // while caller-provided list and dictionary implementations need not be.
    private static IReadOnlyList<HardwareModulePassExecutionRecord> Freeze(
        IReadOnlyList<HardwareModulePassExecutionRecord> entries,
        CancellationToken cancellationToken = default)
    {
        if (entries is null) throw Refuse("Missing journal entries.");
        List<HardwareModulePassExecutionRecord> result = [];
        foreach (HardwareModulePassExecutionRecord entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Count >= MaxEntries || entry?.ChildCanonicalDigests is null)
                throw Refuse("Journal entries exceed bounds or lack child digests.");
            SortedDictionary<string, string> children = new(StringComparer.Ordinal);
            string? previous = null;
            foreach (KeyValuePair<string, string> child in entry.ChildCanonicalDigests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (children.Count >= 128 || string.IsNullOrWhiteSpace(child.Key) ||
                    child.Key.Length > 256 || !Sha(child.Value) ||
                    previous is not null && StringComparer.Ordinal.Compare(previous, child.Key) >= 0)
                    throw Refuse("Child canonical digests are invalid or out of order.");
                children.Add(child.Key, child.Value);
                previous = child.Key;
            }
            if (entry.ExactOptions is null || entry.ExactOptions.Length > MaxExactOptionsBytes)
                throw Refuse("Exact options exceed the allowed bound.");
            result.Add(entry with { ChildCanonicalDigests =
                new ReadOnlyDictionary<string, string>(children) });
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// Strict bounded reader: rejects unknown/duplicate fields, noncanonical
    /// byte order, stale options, altered children and forged SHA-256.
    /// </summary>
    public static HardwarePassExecutionJournal Deserialize(ReadOnlySpan<byte> payload) =>
        Deserialize(payload, CancellationToken.None);

    public static HardwarePassExecutionJournal Deserialize(ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (payload.Length is < 16 or > MaxJournalBytes)
            throw Refuse("Journal payload is empty or exceeds the 16 MiB bound.");
        try
        {
            PreflightCollections(payload, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            using JsonDocument doc = JsonDocument.Parse(payload.ToArray(),
                new JsonDocumentOptions { AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32 });
            cancellationToken.ThrowIfCancellationRequested();
            JsonElement root = doc.RootElement;
            RequireFields(root, "schemaVersion", "originalDesignCanonicalDigest",
                "postDesignCanonicalDigest", "entries");
            CheckUniqueProperties(root);
            string schema = root.GetProperty("schemaVersion").GetString() ?? "";
            string original = root.GetProperty("originalDesignCanonicalDigest").GetString() ?? "";
            string post = root.GetProperty("postDesignCanonicalDigest").GetString() ?? "";
            JsonElement list = root.GetProperty("entries");
            if (list.ValueKind != JsonValueKind.Array ||
                list.GetArrayLength() is < 1 or > MaxEntries)
                throw Refuse("Journal entry count is outside the allowed bound.");
            HardwareModulePassExecutionRecord[]? entries =
                JsonSerializer.Deserialize<HardwareModulePassExecutionRecord[]>(
                    list.GetRawText(), Reader);
            cancellationToken.ThrowIfCancellationRequested();
            if (entries is null)
                throw Refuse("Journal entries could not be decoded.");
            HardwarePassExecutionJournal decoded = Seal(original, post, entries, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (schema != Schema || !payload.SequenceEqual(BodyBytes(decoded, cancellationToken)))
                throw Refuse("Journal bytes are not the exact canonical v1 encoding.");
            return decoded;
        }
        catch (HardwarePassExecutionException) { throw; }
        catch (Exception ex) when (ex is JsonException or ArgumentException or
            InvalidOperationException or NotSupportedException or FormatException)
        {
            throw Refuse("Malformed journal (" + ex.GetType().Name + ").");
        }
    }

    // Apply the existing collection limits before the DOM and typed records
    // are allocated. The full parser still owns schema and duplicate checks.
    private static void PreflightCollections(ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        Utf8JsonReader reader = new(payload, new JsonReaderOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 32
        });
        bool entriesProperty = false;
        bool childProperty = false;
        bool inEntries = false;
        bool inChildren = false;
        int entries = 0;
        int children = 0;
        int rootProperties = 0;
        int entryProperties = 0;
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            // A JSON escape uses at most six bytes per UTF-16 code unit.
            // Every accepted property name is at most 256 units, and every
            // accepted string value is bounded by the 16 KiB options limit.
            if (reader.TokenType == JsonTokenType.PropertyName &&
                reader.ValueSpan.Length > 6 * 256)
                throw Refuse("Journal property name exceeds the allowed bound.");
            if (reader.TokenType == JsonTokenType.String &&
                reader.ValueSpan.Length > 6 * MaxExactOptionsBytes)
                throw Refuse("Journal string exceeds the allowed bound.");
            if (reader.TokenType == JsonTokenType.Number &&
                reader.ValueSpan.Length > 11)
                throw Refuse("Journal numeric token exceeds the Int32 bound.");
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                if (reader.CurrentDepth == 1 &&
                    (++rootProperties > 4 || !(reader.ValueTextEquals("schemaVersion") ||
                        reader.ValueTextEquals("originalDesignCanonicalDigest") ||
                        reader.ValueTextEquals("postDesignCanonicalDigest") ||
                        reader.ValueTextEquals("entries"))))
                    throw Refuse("Unknown or excessive journal root property.");
                if (inEntries && reader.CurrentDepth == 3 &&
                    (++entryProperties > 14 || !(reader.ValueTextEquals("PassId") ||
                        reader.ValueTextEquals("Wave") || reader.ValueTextEquals("ModuleId") ||
                        reader.ValueTextEquals("CacheHit") || reader.ValueTextEquals("PlanOrdinal") ||
                        reader.ValueTextEquals("Mode") || reader.ValueTextEquals("Effects") ||
                        reader.ValueTextEquals("PassVersion") || reader.ValueTextEquals("ProfileId") ||
                        reader.ValueTextEquals("ExactOptions") || reader.ValueTextEquals("OptionsSha256") ||
                        reader.ValueTextEquals("OriginalCanonicalDigest") ||
                        reader.ValueTextEquals("PostCanonicalDigest") ||
                        reader.ValueTextEquals("ChildCanonicalDigests"))))
                    throw Refuse("Unknown or excessive journal entry property.");
                if (inChildren && reader.CurrentDepth == 4 && ++children > 128)
                    throw Refuse("Child canonical digests exceed the allowed bound.");
                entriesProperty = reader.CurrentDepth == 1 && reader.ValueTextEquals("entries");
                childProperty = inEntries && reader.CurrentDepth == 3 &&
                    reader.ValueTextEquals("ChildCanonicalDigests");
                continue;
            }
            if (reader.TokenType == JsonTokenType.StartObject &&
                !(reader.CurrentDepth == 0 || inEntries && reader.CurrentDepth == 2 ||
                  childProperty && reader.CurrentDepth == 3))
                throw Refuse("Unexpected journal object.");
            if (reader.TokenType == JsonTokenType.StartArray &&
                !(entriesProperty && reader.CurrentDepth == 1))
                throw Refuse("Unexpected journal array.");
            if (inEntries && reader.CurrentDepth == 2 && reader.TokenType == JsonTokenType.StartObject)
                entryProperties = 0;
            if (entriesProperty)
            {
                inEntries = reader.TokenType == JsonTokenType.StartArray;
                entries = 0;
                entriesProperty = false;
            }
            if (childProperty)
            {
                inChildren = reader.TokenType == JsonTokenType.StartObject;
                children = 0;
                childProperty = false;
            }
            if (inEntries && reader.CurrentDepth == 2 &&
                reader.TokenType is not (JsonTokenType.EndArray or JsonTokenType.EndObject) &&
                ++entries > MaxEntries)
                throw Refuse("Journal entry count exceeds the allowed bound.");
            if (inChildren && reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == 3)
                inChildren = false;
            if (inEntries && reader.TokenType == JsonTokenType.EndArray && reader.CurrentDepth == 1)
                inEntries = false;
        }
    }

    /// <summary>
    /// Bind the journal's *post* identity to real serialized HWIR; this never
    /// supplies a functional equivalence receipt for the original identity.
    /// </summary>
    public static void RequireCandidate(HardwarePassExecutionJournal journal,
        HwDesign candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        Serialize(journal);
        string actual;
        try
        {
            actual = new CanonicalHwirSerializer().ComputeSha256(
                candidate with { Evidence = [] });
        }
        catch (HwCanonicalException)
        {
            throw Refuse("Published candidate HWIR is not canonical.");
        }
        if (actual != journal.PostDesignCanonicalDigest)
            throw Refuse("Journal post-digest does not match the candidate HWIR bytes.");
    }

    /// <summary>
    /// Bind the journal's original identity to the exact canonical input bytes
    /// retained before pass execution. This is an identity check only.
    /// </summary>
    public static void RequireOriginal(HardwarePassExecutionJournal journal,
        ReadOnlySpan<byte> originalCanonicalBytes)
    {
        ArgumentNullException.ThrowIfNull(journal);
        Serialize(journal);
        if (originalCanonicalBytes.IsEmpty || originalCanonicalBytes.Length > 8 * 1024 * 1024)
            throw Refuse("Original canonical HWIR bytes are empty or exceed the codec bound.");
        try
        {
            CanonicalHwirSerializer codec = new CanonicalHwirSerializer();
            HwDesign original = codec.Deserialize(originalCanonicalBytes);
            string actual = codec.ComputeSha256(original);
            byte[] roundTrip = codec.Serialize(new HwValidatedDesign(original, actual, []));
            if (!originalCanonicalBytes.SequenceEqual(roundTrip) ||
                actual != journal.OriginalDesignCanonicalDigest)
                throw Refuse("Journal original digest does not match the retained canonical input bytes.");
        }
        catch (HardwarePassExecutionException) { throw; }
        catch (HwCanonicalException)
        {
            throw Refuse("Retained original HWIR bytes are not canonical.");
        }
    }

    private static byte[] BodyBytes(HardwarePassExecutionJournal journal,
        CancellationToken cancellationToken = default)
    {
        // Preserve the field order/casing of CW-INT-07's original journal v1:
        // the content digest is NOT embedded in its own content.
        using BoundedJournalStream stream = new(cancellationToken);
        JsonSerializer.Serialize(stream, new
        {
            schemaVersion = journal.SchemaVersion,
            originalDesignCanonicalDigest = journal.OriginalDesignCanonicalDigest,
            postDesignCanonicalDigest = journal.PostDesignCanonicalDigest,
            entries = journal.Entries
        });
        return stream.ToArray();
    }

    private sealed class BoundedJournalStream(CancellationToken cancellationToken) : MemoryStream
    {
        private void Check(int count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (count < 0 || Position > MaxJournalBytes - count)
                throw Refuse("Journal serialization exceeds the 16 MiB bound.");
        }
        public override void Write(byte[] buffer, int offset, int count)
        {
            Check(count);
            base.Write(buffer, offset, count);
        }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Check(buffer.Length);
            base.Write(buffer);
        }
        public override void WriteByte(byte value)
        {
            Check(1);
            base.WriteByte(value);
        }
    }

    private static void Validate(HardwarePassExecutionJournal? journal, bool checkHash)
    {
        if (journal is null || journal.SchemaVersion != Schema ||
            !Sha(journal.OriginalDesignCanonicalDigest) ||
            !Sha(journal.PostDesignCanonicalDigest) ||
            journal.Entries is null || journal.Entries.Count is < 1 or > MaxEntries)
            throw Refuse("Missing schema, canonical digests or ordered entries.");
        int plan = -1;
        string? priorModule = null;
        HardwareModulePassExecutionRecord? group = null;
        foreach (HardwareModulePassExecutionRecord? entry in journal.Entries)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.PassId) ||
                entry.PassId.Length > 128 || string.IsNullOrWhiteSpace(entry.ModuleId) ||
                entry.ModuleId.Length > 256 || string.IsNullOrWhiteSpace(entry.PassVersion) ||
                entry.PassVersion.Length > 128 || string.IsNullOrWhiteSpace(entry.ProfileId) ||
                entry.ProfileId.Length > 128 || entry.ExactOptions is null ||
                !ExactOptionsMatch(entry.ExactOptions, entry.OptionsSha256) ||
                !Sha(entry.OriginalCanonicalDigest) || !Sha(entry.PostCanonicalDigest) ||
                entry.ChildCanonicalDigests is null ||
                entry.ChildCanonicalDigests.Count > 128 ||
                entry.ChildCanonicalDigests.Any(k => string.IsNullOrWhiteSpace(k.Key) ||
                    k.Key.Length > 256 || !Sha(k.Value)) ||
                !Enum.IsDefined(entry.Mode) ||
                (entry.Effects & ~(HardwareModulePassEffects.ReadModule |
                    HardwareModulePassEffects.ReadChildren |
                    HardwareModulePassEffects.WriteModule |
                    HardwareModulePassEffects.MutateSharedState)) != 0 ||
                !entry.Effects.HasFlag(HardwareModulePassEffects.ReadModule) ||
                (entry.Effects.HasFlag(HardwareModulePassEffects.ReadChildren) &&
                    entry.Mode != HardwarePassDependencyMode.BottomUp) ||
                (entry.Mode != HardwarePassDependencyMode.Serial &&
                    entry.Effects.HasFlag(HardwareModulePassEffects.MutateSharedState)) ||
                entry.PassId.Any(char.IsControl) ||
                entry.ModuleId.Any(char.IsControl) ||
                entry.ProfileId.Any(char.IsControl) ||
                entry.Wave < 0)
                throw Refuse("Incomplete or contradictory pass execution entry.");

            if (entry.PlanOrdinal != plan)
            {
                if (entry.PlanOrdinal != plan + 1)
                    throw Refuse("Pass waves must have contiguous plan ordinals.");
                plan = entry.PlanOrdinal;
                group = entry;
                priorModule = null;
            }
            else if (group is null || group.PassId != entry.PassId ||
                group.PassVersion != entry.PassVersion ||
                group.ProfileId != entry.ProfileId ||
                group.ExactOptions != entry.ExactOptions ||
                group.OptionsSha256 != entry.OptionsSha256 ||
                group.Wave != entry.Wave || group.Mode != entry.Mode ||
                group.Effects != entry.Effects)
                throw Refuse("Mixed pass declarations inside one planned wave.");

            if (priorModule is not null &&
                StringComparer.Ordinal.Compare(priorModule, entry.ModuleId) >= 0)
                throw Refuse("Module IDs are duplicated or out of journal order.");
            priorModule = entry.ModuleId;
            if (!entry.Effects.HasFlag(HardwareModulePassEffects.ReadChildren) &&
                entry.ChildCanonicalDigests.Count != 0)
                throw Refuse("Non-child pass cannot declare child hash observations.");
            if (!entry.ChildCanonicalDigests.Keys.SequenceEqual(
                entry.ChildCanonicalDigests.Keys.Order(StringComparer.Ordinal),
                StringComparer.Ordinal))
                throw Refuse("Child canonical digests must be ordinal sorted.");
        }

        if (checkHash && (!Sha(journal.Sha256) ||
            Hash(BodyBytes(journal)) != journal.Sha256))
            throw Refuse("Journal SHA-256 is absent or differs from its canonical bytes.");
    }

    private static void RequireFields(JsonElement element, params string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            element.EnumerateObject().Select(p => p.Name)
                .Order(StringComparer.Ordinal)
                .SequenceEqual(expected.Order(StringComparer.Ordinal),
                    StringComparer.Ordinal) == false)
            throw Refuse("Unknown, missing or duplicate journal root property.");
    }

    private static void CheckUniqueProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!seen.Add(property.Name))
                    throw Refuse("Duplicate JSON property in journal.");
                CheckUniqueProperties(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement element in value.EnumerateArray())
                CheckUniqueProperties(element);
    }

    private static bool ExactOptionsMatch(string options, string? sha)
    {
        if (options.Length > MaxExactOptionsBytes || !Sha(sha)) return false;
        try
        {
            byte[] exact = StrictUtf8.GetBytes(options);
            return exact.Length <= MaxExactOptionsBytes && Hash(exact) == sha;
        }
        catch (EncoderFallbackException) { return false; }
    }

    private static bool Sha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static string Hash(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (!bytes.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(bytes.Length, 64 * 1024);
            hash.AppendData(bytes[..count]);
            bytes = bytes[count..];
        }
        cancellationToken.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
    private static HardwarePassExecutionException Refuse(string reason) =>
        new("P09E012", reason);
}
