using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Independently joins a caller-pinned GeneratorDriver output-order witness to the
/// captured generated-source rows and actual portable PDB document order. This is
/// content/order evidence only; it does not authenticate the driver process or receipt.
/// </summary>
public static class CscGeneratedSourceOrderV1
{
    /// <summary>Strict version identifier for the generated-source driver-order manifest.</summary>
    public const string Schema = "circuitweave.csc-generated-source-driver-order/v1";
    /// <summary>Maximum UTF-8 manifest size accepted by the independent Core audit.</summary>
    public const int MaxManifestBytes = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    /// <summary>One ordered GeneratorDriver output joined to its exact Core capture row.</summary>
    /// <param name="DriverOrdinal">Zero-based driver output order.</param>
    /// <param name="GeneratorDriverType">Driver-reported generator wrapper type.</param>
    /// <param name="HintName">Generator hint name.</param>
    /// <param name="SyntaxTreePath">Driver-reported generated syntax-tree path.</param>
    /// <param name="SourceTextSha256">SHA-256 of generated UTF-8 text after declared BOM removal.</param>
    /// <param name="SourceTextChecksum">Opaque checksum value returned by Roslyn SourceText.</param>
    /// <param name="ChecksumProducer">Description of the API that returned the checksum value.</param>
    /// <param name="CoreRowOrdinal">Ordinal in the independently imported Core V2 index.</param>
    /// <param name="NodeId">Captured Csc project/node identifier.</param>
    /// <param name="LogicalPath">Captured logical generated-source path.</param>
    /// <param name="CorePath">Relative path to the generated-source bytes in the staged workspace.</param>
    /// <param name="CapturedBytes">Exact captured generated-source byte length.</param>
    /// <param name="CapturedSha256">SHA-256 of exact captured generated-source bytes.</param>
    /// <param name="Utf8BomBytes">Number of leading UTF-8 BOM bytes declared and checked.</param>
    /// <param name="SourceTextBytes">Length after removing the declared BOM.</param>
    /// <param name="PdbOrderMatched">Recorded comparison result; actual order is independently re-read from the PDB.</param>
    public sealed record Row(int DriverOrdinal, string GeneratorDriverType, string HintName,
        string SyntaxTreePath, string SourceTextSha256, string SourceTextChecksum,
        string ChecksumProducer,
        int CoreRowOrdinal, string NodeId, string LogicalPath, string CorePath,
        long CapturedBytes, string CapturedSha256, int Utf8BomBytes,
        long SourceTextBytes, bool PdbOrderMatched);

    /// <summary>Externally pinned claim set joined to the captured profile and portable PDB.</summary>
    /// <param name="Schema">Manifest schema identifier.</param>
    /// <param name="Disposition">Candidate disposition; no authority is implied.</param>
    /// <param name="Execution">Execution claim, required to remain NotEstablished.</param>
    /// <param name="Provenance">Provenance claim, required to remain NotEstablished.</param>
    /// <param name="Admission">Admission claim, required to remain NotAdmitted.</param>
    /// <param name="GoldenCommit">Pinned Golden source commit.</param>
    /// <param name="CaptureIndexSha256">Raw capture index SHA-256.</param>
    /// <param name="CaptureRootSha256">Raw capture closure root SHA-256.</param>
    /// <param name="CoreIndexSha256">Staged Core V2 index SHA-256.</param>
    /// <param name="CoreClosureSha256">Staged Core V2 closure SHA-256.</param>
    /// <param name="CscClosureProfileSha256">Csc closure profile SHA-256.</param>
    /// <param name="PdbSha256">Pinned portable PDB SHA-256.</param>
    /// <param name="PdbDocumentOrderComparison">Human-readable scope of the recorded PDB order comparison.</param>
    /// <param name="DriverRunLogSha256">Retained driver run log SHA-256.</param>
    /// <param name="Rows">Driver-ordered generated-source rows.</param>
    public sealed record Manifest(string Schema, string Disposition, string Execution,
        string Provenance, string Admission, string GoldenCommit,
        string CaptureIndexSha256, string CaptureRootSha256, string CoreIndexSha256,
        string CoreClosureSha256, string CscClosureProfileSha256, string PdbSha256,
        string PdbDocumentOrderComparison, string DriverRunLogSha256, Row[] Rows);

    /// <summary>Bounded result of the independent row and PDB order audit.</summary>
    /// <param name="Status">Candidate-only validation result.</param>
    /// <param name="ManifestSha256">Externally pinned order manifest digest.</param>
    /// <param name="CscClosureProfileSha256">Audited Csc closure profile digest.</param>
    /// <param name="PdbSha256">Audited portable PDB digest.</param>
    /// <param name="GeneratedSources">Number of joined generated-source outputs.</param>
    /// <param name="PdbGeneratedDocuments">Number of generated document records validated in the PDB.</param>
    /// <param name="Execution">Execution remains NotEstablished.</param>
    /// <param name="Provenance">Provenance remains NotEstablished.</param>
    /// <param name="Admission">Admission remains NotAdmitted.</param>
    public sealed record Result(string Status, string ManifestSha256,
        string CscClosureProfileSha256, string PdbSha256, int GeneratedSources,
        int PdbGeneratedDocuments, string Execution, string Provenance, string Admission);

    /// <summary>
    /// Validates the externally pinned order manifest, the staged Csc closure profile,
    /// every generated-source byte row, and generated-document order in the exact PDB bytes.
    /// </summary>
    public static Result Audit(string workspace,
        ReadOnlyMemory<byte> cscClosureProfileBytes, string expectedCscClosureProfileSha256,
        ReadOnlyMemory<byte> coreIndexBytes, string expectedCoreIndexSha256,
        string expectedCoreClosureSha256,
        ReadOnlyMemory<byte> orderManifestBytes, string expectedOrderManifestSha256,
        ReadOnlyMemory<byte> portablePdbBytes, string expectedPdbSha256,
        CancellationToken cancellationToken = default)
    {
        if (orderManifestBytes.IsEmpty || orderManifestBytes.Length > MaxManifestBytes ||
            !IsSha(expectedOrderManifestSha256) || Hash(orderManifestBytes.Span) != expectedOrderManifestSha256.ToLowerInvariant())
            throw new InvalidDataException("Generated-source order manifest is absent, oversized or differs from its external pin.");
        if (portablePdbBytes.IsEmpty || portablePdbBytes.Length > 32 * 1024 * 1024 ||
            !IsSha(expectedPdbSha256) || Hash(portablePdbBytes.Span) != expectedPdbSha256.ToLowerInvariant())
            throw new InvalidDataException("Portable PDB bytes are absent, oversized or differ from their external pin.");

        CscClosureProfileV1.Result profileAudit = CscClosureProfileV1.Audit(workspace,
            cscClosureProfileBytes, expectedCscClosureProfileSha256, coreIndexBytes,
            expectedCoreIndexSha256, expectedCoreClosureSha256, cancellationToken);
        if (profileAudit.Status != "CandidateOnly" || profileAudit.Admission != "NotAdmitted")
            throw new InvalidDataException("Csc closure profile did not independently import as a non-admitted candidate.");

        CheckDuplicates(orderManifestBytes.Span);
        using JsonDocument document = JsonDocument.Parse(orderManifestBytes.ToArray(),
            new JsonDocumentOptions { MaxDepth = 24, AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow });
        Manifest manifest = JsonSerializer.Deserialize<Manifest>(orderManifestBytes.ToArray(), Json) ??
            throw new InvalidDataException("Generated-source order manifest is missing.");
        if (manifest.Schema != Schema || manifest.Disposition != "candidate-only" ||
            manifest.Execution != "NotEstablished" || manifest.Provenance != "NotEstablished" ||
            manifest.Admission != "NotAdmitted" ||
            manifest.GoldenCommit != "6946ccab9d888f7dae0a4d8e18480f436138acd9" ||
            manifest.CaptureIndexSha256 != ReadProfileIndexPin(cscClosureProfileBytes) ||
            manifest.CaptureRootSha256 != ReadProfileRootPin(cscClosureProfileBytes) ||
            manifest.CoreIndexSha256 != profileAudit.CoreIndexSha256 ||
            manifest.CoreClosureSha256 != profileAudit.CoreClosureSha256 ||
            manifest.CscClosureProfileSha256 != profileAudit.ProfileSha256 ||
            manifest.PdbSha256 != expectedPdbSha256.ToLowerInvariant() ||
            !IsSha(manifest.DriverRunLogSha256) ||
            string.IsNullOrWhiteSpace(manifest.PdbDocumentOrderComparison))
            throw new InvalidDataException("Generated-source order manifest pins, schema or trust claims disagree.");

        CscClosureProfileV1.Profile profile = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
            cscClosureProfileBytes.ToArray(), new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = false,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                RespectRequiredConstructorParameters = true
            }) ?? throw new InvalidDataException("Csc closure profile is missing.");
        CscClosureProfileV1.GeneratedEntry[] generatedRows = profile.Generated;
        Row[] rows = manifest.Rows ?? throw new InvalidDataException("Generated-source rows are missing.");
        if (rows.Length is < 1 or > 5000 || rows.Length != generatedRows.Length)
            throw new InvalidDataException("Driver order manifest must cover every captured generated source exactly once.");

        HashSet<int> seenOrdinals = new HashSet<int>();
        Dictionary<int, CscClosureProfileV1.GeneratedEntry> generatedByOrdinal = generatedRows.ToDictionary(x => x.CoreRowOrdinal);
        Dictionary<int, CscClosureProfileV1.FileEntry> fileByOrdinal = profile.Files.ToDictionary(x => x.CoreRowOrdinal);
        List<string> expectedPdbPaths = new List<string>(rows.Length);
        HashSet<string> expectedSyntaxPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Row row = rows[i] ?? throw new InvalidDataException("Null generated-source order row.");
            if (row.DriverOrdinal != i || row.CoreRowOrdinal < 0 ||
                !seenOrdinals.Add(row.CoreRowOrdinal) ||
                !generatedByOrdinal.TryGetValue(row.CoreRowOrdinal, out CscClosureProfileV1.GeneratedEntry? generated) ||
                !fileByOrdinal.TryGetValue(row.CoreRowOrdinal, out CscClosureProfileV1.FileEntry? file) ||
                file.Kind != "generator-source" || file.NodeId != row.NodeId ||
                generated.NodeId != row.NodeId || generated.LogicalPath != row.LogicalPath ||
                generated.CorePath != row.CorePath || file.LogicalPath != row.LogicalPath ||
                file.CorePath != row.CorePath || file.Bytes != row.CapturedBytes ||
                generated.Bytes != row.CapturedBytes || file.Sha256 != row.CapturedSha256 ||
                generated.Sha256 != row.CapturedSha256 || !IsSha(row.CapturedSha256) ||
                !IsSha(row.SourceTextSha256) || !ValidHexChecksum(row.SourceTextChecksum) ||
                row.ChecksumProducer != "Roslyn SourceText.GetChecksum output; observed digest width 20 bytes" ||
                row.GeneratorDriverType.Length is < 1 or > 512 ||
                !ValidRelativePath(row.SyntaxTreePath) || !ValidHint(row.HintName) ||
                !PathEndsWith(row.LogicalPath, row.SyntaxTreePath) ||
                !PathFileName(row.SyntaxTreePath).Equals(row.HintName, StringComparison.Ordinal) ||
                row.Utf8BomBytes is not (0 or 3) ||
                row.SourceTextBytes != row.CapturedBytes - row.Utf8BomBytes ||
                !row.PdbOrderMatched || !expectedSyntaxPaths.Add(NormalizeRelative(row.SyntaxTreePath)))
                throw new InvalidDataException("Driver output order row is missing, duplicated or differs from its captured generated-source row.");

            string stagedPath = Path.Combine(workspace, row.CorePath.Replace('/', Path.DirectorySeparatorChar));
            byte[] captured = ReadBounded(stagedPath, row.CapturedBytes, cancellationToken);
            if (Hash(captured) != row.CapturedSha256 ||
                row.Utf8BomBytes == 3 && !(captured.Length >= 3 && captured[0] == 0xEF &&
                    captured[1] == 0xBB && captured[2] == 0xBF))
                throw new InvalidDataException("Captured generated source differs from its independently pinned Core row.");
            ReadOnlySpan<byte> sourceText = captured.AsSpan(row.Utf8BomBytes);
            if (Hash(sourceText) != row.SourceTextSha256 || !ValidUtf8(sourceText))
                throw new InvalidDataException("Generated SourceText bytes differ from captured content after the declared BOM handling.");
            totalBytes = checked(totalBytes + captured.Length);
            if (totalBytes > 256L * 1024 * 1024)
                throw new InvalidDataException("Generated source aggregate byte budget exceeded.");
            expectedPdbPaths.Add(file.ObservedPath);
        }
        if (!seenOrdinals.SetEquals(generatedRows.Select(x => x.CoreRowOrdinal)))
            throw new InvalidDataException("Driver order manifest omits a captured generated-source row.");

        CscClosureProfileV1.Command primary = profile.Commands.SingleOrDefault(x => x.ProjectRole == "primary") ??
            throw new InvalidDataException("Csc closure profile has no unique primary command.");
        if (generatedRows.Any(x => x.NodeId != primary.NodeId))
            throw new InvalidDataException("Generated-source order manifest spans a non-primary Csc command.");
        string[] expectedPrimaryDocuments = profile.Files
            .Where(x => x.NodeId == primary.NodeId && x.Kind is "csc-source" or "generator-source")
            .Select(x => NormalizeObservedPath(x.ObservedPath)).ToArray();
        if (expectedPrimaryDocuments.Length != expectedPrimaryDocuments.Distinct(StringComparer.Ordinal).Count())
            throw new InvalidDataException("Primary Csc closure has duplicate source document paths.");
        string[] pdbDocuments = ReadPdbDocuments(portablePdbBytes.Span, cancellationToken);
        if (pdbDocuments.Length != expectedPrimaryDocuments.Length ||
            !pdbDocuments.ToHashSet(StringComparer.Ordinal).SetEquals(expectedPrimaryDocuments))
            throw new InvalidDataException("Pinned PDB source document set differs from the primary Csc source and generated-source closure.");
        HashSet<string> generatedPdbPathSet = expectedPdbPaths.Select(NormalizeObservedPath).ToHashSet(StringComparer.Ordinal);
        string[] pdbGeneratedOrder = pdbDocuments.Where(generatedPdbPathSet.Contains).ToArray();
        string[] expectedOrder = expectedPdbPaths.Select(NormalizeObservedPath).ToArray();
        if (!pdbGeneratedOrder.SequenceEqual(expectedOrder, StringComparer.Ordinal))
            throw new InvalidDataException("Driver output order differs from generated-source document order in the pinned PDB.");

        return new("CandidateOnly", expectedOrderManifestSha256.ToLowerInvariant(),
            profileAudit.ProfileSha256, expectedPdbSha256.ToLowerInvariant(), rows.Length,
            pdbGeneratedOrder.Length, "NotEstablished", "NotEstablished", "NotAdmitted");
    }

    private static string ReadProfileIndexPin(ReadOnlyMemory<byte> bytes)
    {
        using JsonDocument d = JsonDocument.Parse(bytes);
        return d.RootElement.GetProperty("HbIndexSha256").GetString()!.ToLowerInvariant();
    }

    private static string ReadProfileRootPin(ReadOnlyMemory<byte> bytes)
    {
        using JsonDocument d = JsonDocument.Parse(bytes);
        return d.RootElement.GetProperty("HbClosureRootSha256").GetString()!.ToLowerInvariant();
    }

    private static string[] ReadPdbDocuments(ReadOnlySpan<byte> pdbBytes,
        CancellationToken cancellationToken)
    {
        using MemoryStream stream = new(pdbBytes.ToArray(), writable: false);
        using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbStream(stream);
        MetadataReader reader = provider.GetMetadataReader();
        List<string> found = new List<string>(reader.Documents.Count);
        foreach (DocumentHandle handle in reader.Documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            found.Add(NormalizeObservedPath(reader.GetString(reader.GetDocument(handle).Name)));
        }
        if (found.Distinct(StringComparer.Ordinal).Count() != found.Count)
            throw new InvalidDataException("Pinned PDB contains duplicate source document paths.");
        return found.ToArray();
    }

    private static byte[] ReadBounded(string path, long expectedBytes, CancellationToken cancellationToken)
    {
        if (expectedBytes is < 1 or > 16 * 1024 * 1024)
            throw new InvalidDataException("Generated source row exceeds the per-file read limit.");
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.SequentialScan);
        if (stream.Length != expectedBytes) throw new InvalidDataException("Generated source byte length changed.");
        byte[] bytes = new byte[(int)expectedBytes];
        int offset = 0;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new InvalidDataException("Generated source ended during read.");
            offset += read;
        }
        if (stream.ReadByte() != -1 || stream.Length != expectedBytes)
            throw new InvalidDataException("Generated source changed during read.");
        return bytes;
    }

    private static bool ValidUtf8(ReadOnlySpan<byte> bytes)
    {
        try { _ = new System.Text.UTF8Encoding(false, true).GetString(bytes); return true; }
        catch (System.Text.DecoderFallbackException) { return false; }
    }

    private static bool PathEndsWith(string fullPath, string relativeSuffix) =>
        NormalizeRelative(fullPath).EndsWith("/" + NormalizeRelative(relativeSuffix), StringComparison.OrdinalIgnoreCase);

    private static string PathFileName(string path) => NormalizeRelative(path).Split('/').Last();

    private static string NormalizeRelative(string value) => value.Replace('\\', '/').TrimStart('/');

    private static bool ValidRelativePath(string value) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 2048 && !value.StartsWith('/') && !value.Contains(':') &&
        NormalizeRelative(value).Split('/').All(x => x.Length > 0 && x is not ("." or ".."));

    private static bool ValidHint(string value) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 512 && !value.Contains('/') && !value.Contains('\\') &&
        value is not ("." or "..");

    private static bool ValidHexChecksum(string value) => value is { Length: 40 or 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    /// <summary>
    /// Normalizes Windows observed paths for portable-PDB comparison. Windows may
    /// serialize a DOS volume path with the extended <c>\\?\</c> prefix; only that
    /// exact form is folded to its equivalent drive-absolute path. Device and UNC
    /// namespaces are rejected because they do not identify the captured DOS path.
    /// </summary>
    public static string NormalizeObservedPath(string value)
    {
        if (string.IsNullOrEmpty(value) || value.IndexOfAny(['\0', '\r', '\n']) >= 0)
            throw new InvalidDataException("Observed PDB path is empty or contains a forbidden character.");
        string path = value.Replace('\\', '/');
        if (path.StartsWith("/??/", StringComparison.Ordinal) ||
            path.StartsWith("/Device/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/GLOBALROOT/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("NT device namespace PDB paths are not supported.");
        if (path.StartsWith("//?", StringComparison.Ordinal) || path.StartsWith("//.", StringComparison.Ordinal))
        {
            if (!path.StartsWith("//?/", StringComparison.Ordinal) || path.Length < 7 ||
                !char.IsAsciiLetter(path[4]) || path[5] != ':' || path[6] != '/')
                throw new InvalidDataException("Only an extended DOS drive-absolute PDB path is supported.");
            path = path[4..];
        }
        else if (path.StartsWith("//", StringComparison.Ordinal))
        {
            throw new InvalidDataException("UNC PDB document paths are outside the captured DOS-volume contract.");
        }
        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '/')
            return char.ToUpperInvariant(path[0]) + path[1..];
        return path;
    }

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void CheckDuplicates(ReadOnlySpan<byte> bytes)
    {
        using JsonDocument d = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 24 });
        Visit(d.RootElement);
        static void Visit(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> fields = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty p in e.EnumerateObject())
                {
                    if (!fields.Add(p.Name)) throw new InvalidDataException("Duplicate field in generated-source order manifest.");
                    Visit(p.Value);
                }
            }
            else if (e.ValueKind == JsonValueKind.Array)
                foreach (JsonElement child in e.EnumerateArray()) Visit(child);
        }
    }
}
