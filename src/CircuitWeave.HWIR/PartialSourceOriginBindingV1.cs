using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>Read-only projection of the ADR-0023 SourceTextOnly research sidecar. It cannot establish project/compiler identity or a source revision.</summary>
public sealed record PartialSourceOriginBindingV1(string Schema, string Status, string Scope, string RunId,
    string RunManifestSha256, string CscInputCaptureSha256, string Repository, string UpstreamCommit,
    string UpstreamArchiveSha256, string ProjectSha256, string TargetFramework, string Configuration,
    bool SdkClosureComplete, string GeneratedSourcesStatus, string SourceRevision,
    IReadOnlyList<PartialSourceOriginRowV1> SourceRows, IReadOnlyList<string> ExplicitGaps,
    string Disposition);

public sealed record PartialSourceOriginRowV1(string Path, string TargetRawSha256, string CapturedRawSha256,
    long CapturedByteLength, string UpstreamGitBlobSha256, bool TargetMatchesCapture,
    bool NormalizedTextMatchesUpstream);

/// <summary>Strict bounded reader only; there is intentionally no writer or status-promotion API.</summary>
public static class PartialSourceOriginBindingV1Reader
{
    public const string Schema = "circuitweave.m0-8080-partial-source-origin/v1";
    public const int MaxBytes = 32 * 1024;
    private const int MaxRows = 32;
    private const int MaxGaps = 32;

    public static PartialSourceOriginBindingV1 Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw Refuse("Sidecar size is outside bounds.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
            JsonElement root = doc.RootElement;
            Exact(root, "schema", "status", "scope", "runId", "bindings", "compilationIdentity", "explicitGaps", "disposition");
            JsonElement bindings = Property(root, "bindings");
            Exact(bindings, "runManifestSha256", "cscInputCaptureSha256", "priorUpstreamAssessmentSha256", "repository", "upstreamCommit", "upstreamArchiveSha256", "newlineNormalization", "sourceRows");
            JsonElement compilation = Property(root, "compilationIdentity");
            Exact(compilation, "projectSha256", "targetFramework", "configuration", "sdkClosureComplete", "generatedSourcesStatus", "sourceRevision");
            if (ReadString(root, "schema") != Schema || ReadString(root, "status") != "PartialSourceOriginVerified" ||
                ReadString(root, "scope") != "SourceTextOnly" || ReadString(root, "disposition") != "DoNotPromoteSourceRevisionOrCandidateOnly")
                throw Refuse("Unsupported schema or promotable disposition.");
            if (ReadString(bindings, "priorUpstreamAssessmentSha256").Length != 64 ||
                ReadString(bindings, "newlineNormalization").Length > 512)
                throw Refuse("Invalid upstream assessment or normalization declaration.");
            JsonElement rowsElement = Property(bindings, "sourceRows");
            if (rowsElement.ValueKind != JsonValueKind.Array || rowsElement.GetArrayLength() is 0 or > MaxRows)
                throw Refuse("Source row count is outside bounds.");
            List<PartialSourceOriginRowV1> rows = new List<PartialSourceOriginRowV1>();
            HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement row in rowsElement.EnumerateArray())
            {
                Exact(row, "path", "targetRawSha256", "capturedRawSha256", "capturedByteLength", "upstreamGitBlobSha256", "targetMatchesCapture", "normalizedTextMatchesUpstream");
                PartialSourceOriginRowV1 parsed = new PartialSourceOriginRowV1(ReadString(row, "path"), ReadDigest(row, "targetRawSha256"),
                    ReadDigest(row, "capturedRawSha256"), ReadInt64(row, "capturedByteLength"), ReadDigest(row, "upstreamGitBlobSha256"),
                    ReadBool(row, "targetMatchesCapture"), ReadBool(row, "normalizedTextMatchesUpstream"));
                if (!SafeRelativePath(parsed.Path) || !paths.Add(parsed.Path) || parsed.CapturedByteLength <= 0 ||
                    parsed.CapturedByteLength > 64L * 1024 * 1024 || parsed.TargetMatchesCapture != (parsed.TargetRawSha256 == parsed.CapturedRawSha256))
                    throw Refuse("Invalid, duplicate, or inconsistent source row.");
                rows.Add(parsed);
            }
            JsonElement gapsElement = Property(root, "explicitGaps");
            if (gapsElement.ValueKind != JsonValueKind.Array || gapsElement.GetArrayLength() is 0 or > MaxGaps)
                throw Refuse("Explicit gap list is required and bounded.");
            string[] gaps = gapsElement.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()! : throw Refuse("Gap must be text.")).ToArray();
            if (gaps.Any(g => string.IsNullOrWhiteSpace(g) || g.Length > 1024 || g.Any(char.IsControl))) throw Refuse("Invalid gap entry.");
            PartialSourceOriginBindingV1 value = new PartialSourceOriginBindingV1(Schema, "PartialSourceOriginVerified", "SourceTextOnly", ReadString(root, "runId"),
                ReadDigest(bindings, "runManifestSha256"), ReadDigest(bindings, "cscInputCaptureSha256"),
                ReadString(bindings, "repository"), ReadCommit(bindings, "upstreamCommit"), ReadDigest(bindings, "upstreamArchiveSha256"),
                ReadDigest(compilation, "projectSha256"), ReadBounded(compilation, "targetFramework", 128),
                ReadBounded(compilation, "configuration", 64), ReadBool(compilation, "sdkClosureComplete"),
                ReadBounded(compilation, "generatedSourcesStatus", 64), ReadString(compilation, "sourceRevision"), rows, gaps,
                "DoNotPromoteSourceRevisionOrCandidateOnly");
            if (!RunId(value.RunId) || !Repository(value.Repository) || value.SdkClosureComplete ||
                value.SourceRevision != "NotEstablished" || value.GeneratedSourcesStatus != "ObservedZeroForThisRun")
                throw Refuse("This reader accepts only the bounded non-promotable 8080 review disposition.");
            if (!gaps.Any(g => g.Contains("local overlay", StringComparison.OrdinalIgnoreCase)) ||
                !gaps.Any(g => g.Contains("closure", StringComparison.OrdinalIgnoreCase)))
                throw Refuse("Overlay and compiler-closure gaps must be explicit.");
            return value;
        }
        catch (JsonException ex) { throw Refuse("Malformed sidecar: " + ex.Message); }
        catch (InvalidOperationException ex) { throw Refuse("Malformed sidecar: " + ex.Message); }
    }

    private static JsonElement Property(JsonElement o, string n) => o.TryGetProperty(n, out JsonElement e) ? e : throw Refuse($"Missing {n}.");
    private static void Exact(JsonElement o, params string[] names) { if (o.ValueKind != JsonValueKind.Object || o.EnumerateObject().Count() != names.Length || names.Any(n => !o.TryGetProperty(n, out _))) throw Refuse("Unexpected or missing object properties."); }
    private static string ReadString(JsonElement o, string n) { JsonElement e = Property(o,n); return e.ValueKind == JsonValueKind.String ? e.GetString()! : throw Refuse($"{n} must be a string."); }
    private static string ReadBounded(JsonElement o,string n,int max) { string s =ReadString(o,n); if(string.IsNullOrWhiteSpace(s)||s.Length>max||s.Any(char.IsControl)) throw Refuse($"{n} outside bounds."); return s; }
    private static string ReadDigest(JsonElement o,string n) { string s =ReadString(o,n); if(s.Length!=64||s.Any(c=>c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))) throw Refuse($"{n} invalid SHA-256."); return s; }
    private static string ReadCommit(JsonElement o,string n) { string s =ReadString(o,n); if(s.Length!=40||s.Any(c=>!Uri.IsHexDigit(c))||s.Any(char.IsUpper)) throw Refuse("Invalid upstream commit."); return s; }
    private static long ReadInt64(JsonElement o,string n) { JsonElement e =Property(o,n); return e.TryGetInt64(out long v) ? v : throw Refuse($"{n} must be integer."); }
    private static bool ReadBool(JsonElement o,string n) { JsonElement e =Property(o,n); return e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetBoolean() : throw Refuse($"{n} must be boolean."); }
    private static bool SafeRelativePath(string p) => p.Length is > 0 and <= 512 && !p.StartsWith('/') && !p.Contains('\\') && p.Split('/').All(x => x.Length > 0 && x is not ("." or "..") && !x.Any(char.IsControl));
    private static bool RunId(string s) => s.Length is > 0 and <= 128 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static bool Repository(string s) => s == "https://github.com/mizrael/8080-emulator-net";
    private static HwCanonicalException Refuse(string m) => new("HWI0423", m);
}
