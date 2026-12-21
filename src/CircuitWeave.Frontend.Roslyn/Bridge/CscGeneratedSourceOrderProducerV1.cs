using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Converts a SHA-pinned Core GeneratorDriver probe log into the existing generated
/// source-order manifest, then asks the independent Core audit to check every byte
/// row and the actual portable PDB order. This does not authenticate the process.
/// </summary>
public static class CscGeneratedSourceOrderProducerV1
{
    public const int MaxDriverLogBytes = 16 * 1024 * 1024;
    private const string ChecksumProducer = "Roslyn SourceText.GetChecksum output; observed digest width 20 bytes";
    private static readonly Regex DriverRowPattern = new(
        "^GEN-ROW (?<ordinal>[0-9]{3,5}) hint=(?<hint>[^\\s]+) generator=(?<generator>[^\\s]+) " +
        "textSha=(?<textSha>[0-9a-fA-F]{64}) checksum=(?<checksum>[0-9a-fA-F]{40}) " +
        "capturedSha=(?<capturedSha>[0-9a-fA-F]{64}) bytesEqual=(?<equal>True|False) " +
        "orderAtActualPdb=(?<pdb>True|False) syntaxPath=(?<path>.+)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex SummaryPattern = new(
        "^RESULT generated=(?<generated>[0-9]+) matchingCapturedBasenamesAndBytes=(?<matched>[0-9]+) " +
        "actualPdbPathOrderMatches=(?<pdbMatched>[0-9]+) actualPdbDocuments=(?<documents>[0-9]+) " +
        "status=(?<status>[A-Z_]+)$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex ParseSummaryPattern = new(
        "^parseDiagnostics=(?<diagnostics>[0-9]+) sourceOperands=[0-9]+ references=[0-9]+ " +
        "analyzers=[0-9]+ analyzerConfigs=[0-9]+ additionalFiles=[0-9]+$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex AnalyzerSummaryPattern = new(
        "^generatorCount=(?<generators>[0-9]+) analyzerLoadFailures=(?<failures>[0-9]+)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex DriverSummaryPattern = new(
        "^driverDiagnostics=(?<diagnostics>[0-9]+) generatorResults=(?<results>[0-9]+) generatedSources=(?<sources>[0-9]+)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly JsonSerializerOptions CanonicalJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public sealed record DriverRow(int DriverOrdinal, string HintName, string GeneratorDriverType,
        string SourceTextSha256, string SourceTextChecksum, string CapturedSha256,
        bool CapturedTextMatches, string SyntaxTreePath);

    public sealed record Produced(byte[] ManifestBytes, string ManifestSha256,
        CscGeneratedSourceOrderV1.Result Audit);

    /// <summary>Parse the bounded, externally SHA-pinned output from the C# driver probe.</summary>
    public static DriverRow[] ParseDriverLog(ReadOnlyMemory<byte> driverLogBytes,
        string expectedDriverLogSha256)
    {
        if (driverLogBytes.IsEmpty || driverLogBytes.Length > MaxDriverLogBytes ||
            !IsSha(expectedDriverLogSha256) || Hash(driverLogBytes.Span) != expectedDriverLogSha256.ToLowerInvariant())
            throw new InvalidDataException("GeneratorDriver log is absent, oversized or differs from its external SHA-256 pin.");

        string text;
        try { text = new UTF8Encoding(false, true).GetString(driverLogBytes.Span); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("GeneratorDriver log is not strict UTF-8.", ex); }
        if (text.IndexOf('\0') >= 0) throw new InvalidDataException("GeneratorDriver log contains NUL.");

        List<DriverRow> rows = new List<DriverRow>();
        int summaryCount = 0;
        int summaryGenerated = -1, summaryMatched = -1, summaryDocuments = -1;
        int parseSummaryCount = 0, parseDiagnostics = -1;
        int analyzerSummaryCount = 0, generatorCount = -1, analyzerLoadFailures = -1;
        int driverSummaryCount = 0, driverDiagnostics = -1, generatorResults = -1, generatedSources = -1;
        foreach (string line in text.Split('\n'))
        {
            string value = line.EndsWith('\r') ? line[..^1] : line;
            if (value.StartsWith("parseDiagnostics=", StringComparison.Ordinal))
            {
                Match match = ParseSummaryPattern.Match(value);
                if (!match.Success || ++parseSummaryCount != 1)
                    throw new InvalidDataException("GeneratorDriver log must contain exactly one valid parse summary.");
                parseDiagnostics = ParseNonNegative(match.Groups["diagnostics"].Value, "parse diagnostic count");
            }
            else if (value.StartsWith("generatorCount=", StringComparison.Ordinal))
            {
                Match match = AnalyzerSummaryPattern.Match(value);
                if (!match.Success || ++analyzerSummaryCount != 1)
                    throw new InvalidDataException("GeneratorDriver log must contain exactly one valid analyzer summary.");
                generatorCount = ParseNonNegative(match.Groups["generators"].Value, "generator count");
                analyzerLoadFailures = ParseNonNegative(match.Groups["failures"].Value, "analyzer load failure count");
            }
            else if (value.StartsWith("driverDiagnostics=", StringComparison.Ordinal))
            {
                Match match = DriverSummaryPattern.Match(value);
                if (!match.Success || ++driverSummaryCount != 1)
                    throw new InvalidDataException("GeneratorDriver log must contain exactly one valid driver summary.");
                driverDiagnostics = ParseNonNegative(match.Groups["diagnostics"].Value, "driver diagnostic count");
                generatorResults = ParseNonNegative(match.Groups["results"].Value, "generator result count");
                generatedSources = ParseNonNegative(match.Groups["sources"].Value, "generated source count");
            }
            else if (value.StartsWith("PARSE ", StringComparison.Ordinal) ||
                     value.StartsWith("ANALYZER-LOAD-FAIL ", StringComparison.Ordinal) ||
                     value.StartsWith("GEN-DIAG ", StringComparison.Ordinal))
            {
                throw new InvalidDataException("GeneratorDriver log contains a parse, analyzer-load or generator diagnostic row.");
            }
            else if (value.StartsWith("GEN-ROW ", StringComparison.Ordinal))
            {
                Match match = DriverRowPattern.Match(value);
                if (!match.Success) throw new InvalidDataException("Malformed GeneratorDriver row.");
                int ordinal = ParsePositive(match.Groups["ordinal"].Value, "driver ordinal") - 1;
                string syntaxPath = NormalizeRelative(match.Groups["path"].Value);
                string hint = match.Groups["hint"].Value;
                string generator = match.Groups["generator"].Value;
                if (ordinal != rows.Count || !ValidHint(hint) || !ValidRelativePath(syntaxPath) ||
                    generator.Length is < 1 or > 512 || !LeafName(syntaxPath).Equals(hint, StringComparison.Ordinal))
                    throw new InvalidDataException("GeneratorDriver rows are out of order or contain an invalid path/hint.");
                rows.Add(new(ordinal, hint, generator,
                    match.Groups["textSha"].Value.ToLowerInvariant(),
                    match.Groups["checksum"].Value.ToLowerInvariant(),
                    match.Groups["capturedSha"].Value.ToLowerInvariant(),
                    match.Groups["equal"].Value.Equals("True", StringComparison.OrdinalIgnoreCase), syntaxPath));
            }
            else if (value.StartsWith("RESULT ", StringComparison.Ordinal))
            {
                Match match = SummaryPattern.Match(value);
                if (!match.Success || ++summaryCount != 1)
                    throw new InvalidDataException("GeneratorDriver log must contain exactly one valid result summary.");
                summaryGenerated = ParseNonNegative(match.Groups["generated"].Value, "generated count");
                summaryMatched = ParseNonNegative(match.Groups["matched"].Value, "captured match count");
                summaryDocuments = ParseNonNegative(match.Groups["documents"].Value, "PDB document count");
                // The harness's path comparison is relative-vs-absolute and is not trusted here.
                if (match.Groups["status"].Value != "GENERATOR_BYTES_MATCH")
                    throw new InvalidDataException("GeneratorDriver log does not report byte-match completion.");
            }
        }

        if (parseSummaryCount != 1 || parseDiagnostics != 0 || analyzerSummaryCount != 1 ||
            generatorCount is < 1 or > 5000 || analyzerLoadFailures != 0 || driverSummaryCount != 1 ||
            driverDiagnostics != 0 || generatorResults != generatorCount || generatedSources != rows.Count ||
            summaryCount != 1 || rows.Count is < 1 or > 5000 || summaryGenerated != rows.Count ||
            summaryMatched != rows.Count || summaryDocuments != rows.Count || rows.Any(x => !x.CapturedTextMatches))
            throw new InvalidDataException("GeneratorDriver summary and ordered rows disagree or are incomplete.");
        return rows.ToArray();
    }

    /// <summary>
    /// Bind parsed driver outputs to one independently audited current Csc profile.
    /// This method verifies captured bytes and SourceText bytes before producing rows.
    /// </summary>
    public static CscGeneratedSourceOrderV1.Row[] BindRows(string ownedWorkspace,
        CscClosureProfileV1.Profile profile, IReadOnlyList<DriverRow> driverRows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(driverRows);
        if (driverRows.Count is < 1 or > 5000 || profile.Commands is null || profile.Files is null ||
            profile.Generated is null ||
            driverRows.Count != profile.Generated.Length)
            throw new InvalidDataException("Driver log must cover every current profile generated-source row exactly once.");
        CscClosureProfileV1.Command[] primaries = profile.Commands.Where(x => x.ProjectRole == "primary").ToArray();
        if (primaries.Length != 1) throw new InvalidDataException("Current Csc profile has no unique primary command.");
        CscClosureProfileV1.Command primary = primaries[0];
        if (profile.Generated.Any(x => x.NodeId != primary.NodeId))
            throw new InvalidDataException("Current generated-source profile spans a non-primary command.");

        Dictionary<string, CscClosureProfileV1.GeneratedEntry> generatedByHint = new Dictionary<string, CscClosureProfileV1.GeneratedEntry>(StringComparer.Ordinal);
        foreach (CscClosureProfileV1.GeneratedEntry generated in profile.Generated)
        {
            string hint = LeafName(generated.LogicalPath);
            if (string.IsNullOrEmpty(hint) || !generatedByHint.TryAdd(hint, generated))
                throw new InvalidDataException("Current Csc profile contains duplicate or invalid generated hints.");
        }
        Dictionary<int, CscClosureProfileV1.FileEntry> fileByOrdinal = profile.Files.ToDictionary(x => x.CoreRowOrdinal);
        string workspace = OwnedFileReader.ValidateWorkspace(ownedWorkspace);
        HashSet<string> usedHints = new HashSet<string>(StringComparer.Ordinal);
        CscGeneratedSourceOrderV1.Row[] result = new CscGeneratedSourceOrderV1.Row[driverRows.Count];
        long aggregate = 0;
        for (int i = 0; i < driverRows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DriverRow row = driverRows[i] ?? throw new InvalidDataException("Null GeneratorDriver row.");
            if (row.DriverOrdinal != i || !usedHints.Add(row.HintName) ||
                !generatedByHint.TryGetValue(row.HintName, out CscClosureProfileV1.GeneratedEntry? generated) ||
                !fileByOrdinal.TryGetValue(generated.CoreRowOrdinal, out CscClosureProfileV1.FileEntry? file) ||
                file.Kind != "generator-source" || file.NodeId != primary.NodeId ||
                generated.NodeId != primary.NodeId || file.LogicalPath != generated.LogicalPath ||
                file.CorePath != generated.CorePath || file.Bytes != generated.Bytes ||
                !EqSha(file.Sha256, generated.Sha256) || !EqSha(row.CapturedSha256, generated.Sha256) ||
                !PathEndsWith(generated.LogicalPath, row.SyntaxTreePath) ||
                !LeafName(row.SyntaxTreePath).Equals(row.HintName, StringComparison.Ordinal) ||
                !row.CapturedTextMatches || !ValidChecksum(row.SourceTextChecksum) ||
                !IsSha(row.SourceTextSha256))
                throw new InvalidDataException("GeneratorDriver output does not uniquely match a current captured generated-source row.");

            string path = Path.Combine(workspace, generated.CorePath.Replace('/', Path.DirectorySeparatorChar));
            byte[] captured = ReadBounded(path, generated.Bytes, cancellationToken);
            if (Hash(captured) != generated.Sha256) throw new InvalidDataException("Current generated-source bytes differ from the audited Csc profile.");
            int bom = captured.Length >= 3 && captured[0] == 0xEF && captured[1] == 0xBB && captured[2] == 0xBF ? 3 : 0;
            ReadOnlySpan<byte> sourceText = captured.AsSpan(bom);
            if (Hash(sourceText) != row.SourceTextSha256 || !IsStrictUtf8(sourceText))
                throw new InvalidDataException("Driver SourceText hash differs from current captured bytes after UTF-8 BOM handling.");
            aggregate = checked(aggregate + captured.Length);
            if (aggregate > 256L * 1024 * 1024) throw new InvalidDataException("Generated source aggregate exceeds the audit budget.");

            result[i] = new(i, row.GeneratorDriverType, row.HintName, row.SyntaxTreePath,
                row.SourceTextSha256, row.SourceTextChecksum, ChecksumProducer,
                generated.CoreRowOrdinal, generated.NodeId, generated.LogicalPath,
                generated.CorePath, generated.Bytes, generated.Sha256, bom,
                sourceText.Length, true);
        }
        if (!usedHints.SetEquals(generatedByHint.Keys))
            throw new InvalidDataException("GeneratorDriver log omits or adds generated-source outputs.");
        return result;
    }

    /// <summary>Build and independently audit a canonical candidate order manifest.</summary>
    public static Produced CreateCandidate(string ownedWorkspace,
        ReadOnlyMemory<byte> cscClosureProfileBytes, string expectedCscClosureProfileSha256,
        ReadOnlyMemory<byte> coreIndexBytes, string expectedCoreIndexSha256,
        string expectedCoreClosureSha256,
        ReadOnlyMemory<byte> driverLogBytes, string expectedDriverLogSha256,
        ReadOnlyMemory<byte> portablePdbBytes, string expectedPdbSha256,
        CancellationToken cancellationToken = default)
    {
        if (!IsSha(expectedPdbSha256)) throw new InvalidDataException("An external portable-PDB SHA-256 pin is required.");
        CscClosureProfileV1.Result profileAudit = CscClosureProfileV1.Audit(ownedWorkspace,
            cscClosureProfileBytes, expectedCscClosureProfileSha256,
            coreIndexBytes, expectedCoreIndexSha256, expectedCoreClosureSha256, cancellationToken);
        CscClosureProfileV1.Profile profile = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
            cscClosureProfileBytes.Span, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = false,
                UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
                RespectRequiredConstructorParameters = true
            }) ?? throw new InvalidDataException("Current Csc closure profile is missing.");
        DriverRow[] driverRows = ParseDriverLog(driverLogBytes, expectedDriverLogSha256);
        CscGeneratedSourceOrderV1.Row[] rows = BindRows(ownedWorkspace, profile, driverRows, cancellationToken);
        CscGeneratedSourceOrderV1.Manifest manifest = new(
            CscGeneratedSourceOrderV1.Schema, "candidate-only", "NotEstablished", "NotEstablished",
            "NotAdmitted", "6946ccab9d888f7dae0a4d8e18480f436138acd9",
            profile.HbIndexSha256.ToLowerInvariant(), profile.HbClosureRootSha256.ToLowerInvariant(),
            profileAudit.CoreIndexSha256.ToLowerInvariant(), profileAudit.CoreClosureSha256.ToLowerInvariant(),
            profileAudit.ProfileSha256.ToLowerInvariant(), expectedPdbSha256.ToLowerInvariant(),
            "Independent Core audit matched every driver row to current captured bytes and the pinned PDB document order.",
            expectedDriverLogSha256.ToLowerInvariant(), rows);
        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, CanonicalJson);
        string manifestSha = Hash(manifestBytes);
        CscGeneratedSourceOrderV1.Result audit = CscGeneratedSourceOrderV1.Audit(ownedWorkspace,
            cscClosureProfileBytes, expectedCscClosureProfileSha256,
            coreIndexBytes, expectedCoreIndexSha256, expectedCoreClosureSha256,
            manifestBytes, manifestSha, portablePdbBytes, expectedPdbSha256, cancellationToken);
        if (audit.Status != "CandidateOnly" || audit.Execution != "NotEstablished" ||
            audit.Provenance != "NotEstablished" || audit.Admission != "NotAdmitted")
            throw new InvalidDataException("Independent generated-order audit returned an unexpected authority claim.");
        return new(manifestBytes, manifestSha, audit);
    }

    private static byte[] ReadBounded(string path, long expectedBytes, CancellationToken cancellationToken)
    {
        if (expectedBytes is < 1 or > 16 * 1024 * 1024) throw new InvalidDataException("Generated row byte length is outside bounds.");
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.SequentialScan);
        if (stream.Length != expectedBytes) throw new InvalidDataException("Generated row file length changed.");
        byte[] bytes = new byte[(int)expectedBytes];
        int offset = 0;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new InvalidDataException("Generated row ended during read.");
            offset += read;
        }
        return bytes;
    }

    private static bool IsStrictUtf8(ReadOnlySpan<byte> bytes)
    {
        try { _ = new UTF8Encoding(false, true).GetString(bytes); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    private static bool ValidHint(string value) => value.Length is > 0 and <= 512 &&
        value.IndexOfAny(['/', '\\', ':', '\0', '\r', '\n']) < 0 && value is not ("." or "..");
    private static bool ValidRelativePath(string value) => value.Length is > 0 and <= 4096 &&
        !Path.IsPathRooted(value) && value.IndexOfAny([':', '\0', '\r', '\n']) < 0 &&
        value.Split('\\', '/').All(x => x.Length > 0 && x is not ("." or ".."));
    private static string NormalizeRelative(string path) => path.Replace('/', '\\');
    private static string LeafName(string path)
    {
        int separator = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        return path[(separator + 1)..];
    }
    private static bool PathEndsWith(string path, string suffix) =>
        path.Replace('/', '\\').EndsWith(suffix.Replace('/', '\\'), StringComparison.Ordinal);
    private static bool ValidChecksum(string value) => value.Length == 40 && value.All(Uri.IsHexDigit);
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool EqSha(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static int ParsePositive(string value, string name) =>
        int.TryParse(value, out int result) && result > 0 ? result : throw new InvalidDataException("Invalid " + name + ".");
    private static int ParseNonNegative(string value, string name) =>
        int.TryParse(value, out int result) && result >= 0 ? result : throw new InvalidDataException("Invalid " + name + ".");
}
