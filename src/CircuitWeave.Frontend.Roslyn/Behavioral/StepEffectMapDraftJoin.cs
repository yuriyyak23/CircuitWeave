using System.Text;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn;

internal static class StepEffectMapDraftJoin
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly string[] Aliases = ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"];

    internal static bool Matches(ReadOnlyMemory<byte> bytes, StepMemoryBirProjection projection,
        string boundarySha256, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(projection);
        token.ThrowIfCancellationRequested();
        if (bytes.IsEmpty || bytes.Length > 65536 || projection.Effects.Length != 4 || !Hash(boundarySha256) || !Hash(projection.ImageSha256))
            return false;
        try
        {
            _ = Utf8.GetCharCount(bytes.Span);
            var reader = new Utf8JsonReader(bytes.Span, new JsonReaderOptions { MaxDepth = 4 });
            Expect(ref reader, JsonTokenType.StartObject);
            Field(ref reader, "schema", "circuitweave.step-schedule-effect-map/v1-draft");
            Field(ref reader, "boundarySha256", boundarySha256);
            Field(ref reader, "imageSha256", projection.ImageSha256);
            Field(ref reader, "sourceRegionId", projection.SourceRegionId);
            Field(ref reader, "backingRegionId", projection.BackingRegionId);
            Name(ref reader, "effects"); Expect(ref reader, JsonTokenType.StartArray);
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                var effect = projection.Effects[i];
                Expect(ref reader, JsonTokenType.StartObject);
                Name(ref reader, "ordinal"); if (Number(ref reader) != i) return false;
                if (effect.OperationId != Aliases[i] || effect.InputVersion != "mem_v0" ||
                    (i < 3 ? effect.OutputVersion is not null : effect.OutputVersion != "mem_v1") ||
                    !Hash(effect.SourceSha256)) return false;
                Field(ref reader, "alias", effect.OperationId);
                Field(ref reader, "sourceEffectId", effect.SourceEffectId);
                Field(ref reader, "blockId", effect.BlockId);
                Name(ref reader, "effectOrder"); if (Number(ref reader) != effect.EffectOrder) return false;
                Field(ref reader, "indexValueId", effect.IndexValueId);
                Field(ref reader, "dataValueId", effect.DataValueId);
                Field(ref reader, "inputVersion", effect.InputVersion);
                Name(ref reader, "outputVersion");
                if (i < 3) Expect(ref reader, JsonTokenType.Null); else if (String(ref reader) != effect.OutputVersion) return false;
                Field(ref reader, "sourcePath", effect.SourcePath);
                Name(ref reader, "sourceStart"); int start = Number(ref reader);
                Name(ref reader, "sourceLength"); int length = Number(ref reader);
                if (start != effect.SourceStart || length != effect.SourceLength || length == 0 || start > int.MaxValue - length) return false;
                Field(ref reader, "sourceSha256", effect.SourceSha256);
                Expect(ref reader, JsonTokenType.EndObject);
            }
            Expect(ref reader, JsonTokenType.EndArray); Expect(ref reader, JsonTokenType.EndObject);
            token.ThrowIfCancellationRequested();
            return !reader.Read() && reader.BytesConsumed == bytes.Length && NoWhitespace(bytes.Span);
        }
        catch (Exception e) when (e is JsonException or DecoderFallbackException or EncoderFallbackException or InvalidOperationException or FormatException or OverflowException) { return false; }
    }

    private static void Expect(ref Utf8JsonReader r, JsonTokenType type)
    { if (!r.Read() || r.TokenType != type) throw new FormatException(); }
    private static void Name(ref Utf8JsonReader r, string name)
    { Expect(ref r, JsonTokenType.PropertyName); if (!r.ValueSpan.SequenceEqual(Utf8.GetBytes(name))) throw new FormatException(); }
    private static void Field(ref Utf8JsonReader r, string name, string expected)
    { Name(ref r, name); if (String(ref r) != expected) throw new FormatException(); }
    private static int Number(ref Utf8JsonReader r)
    {
        Expect(ref r, JsonTokenType.Number); var s = r.ValueSpan;
        if (s.IsEmpty || (s.Length > 1 && s[0] == (byte)'0')) throw new FormatException();
        foreach (byte b in s) if (b < '0' || b > '9') throw new FormatException();
        return r.GetInt32();
    }
    private static string String(ref Utf8JsonReader r)
    {
        Expect(ref r, JsonTokenType.String); var s = r.ValueSpan;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\') continue;
            if (++i >= s.Length) throw new FormatException();
            if (s[i] == '"' || s[i] == '\\') continue;
            if (s[i] != 'u' || i + 4 >= s.Length || s[i + 1] != '0' || s[i + 2] != '0' ||
                !Hex(s[i + 3]) || !Hex(s[i + 4]) || s[i + 3] > '1') throw new FormatException();
            i += 4;
        }
        string value = r.GetString() ?? throw new FormatException();
        if (Utf8.GetByteCount(value) > 4096) throw new FormatException();
        return value;
    }
    private static bool Hex(byte b) => (b >= '0' && b <= '9') || (b >= 'a' && b <= 'f');
    private static bool Hash(string s) => s is not null && s.Length == 64 && s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
    private static bool NoWhitespace(ReadOnlySpan<byte> bytes)
    {
        bool inside = false, escaped = false;
        foreach (byte b in bytes)
        {
            if (inside) { if (escaped) escaped = false; else if (b == '\\') escaped = true; else if (b == '"') inside = false; }
            else if (b == '"') inside = true;
            else if (b == ' ' || b == '\t' || b == '\r' || b == '\n') return false;
        }
        return true;
    }
}
