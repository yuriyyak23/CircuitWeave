using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Re-resolves one explicitly selected primary Csc command from an independently imported
/// Core V2 closure and audited Csc profile. Returned bytes remain CandidateOnly; this does
/// not invoke Roslyn, authenticate task execution, or admit GeneratorDriver output.
/// </summary>
public static class CscCandidateInputResolverV1
{
    public const string Schema = "circuitweave.csc-candidate-input-resolver/v1";
    public const long MaximumBytes = 512L * 1024 * 1024;
    public const int MaximumFiles = 4096;

    private static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public sealed record Request(
        string OwnedWorkspace,
        ReadOnlyMemory<byte> CoreIndexBytes,
        string ExpectedCoreIndexSha256,
        string ExpectedCoreClosureSha256,
        ReadOnlyMemory<byte> CscClosureProfileBytes,
        string ExpectedCscClosureProfileSha256,
        string PrimaryCommandNodeId);

    public sealed record ResolvedInput(
        int TokenOrdinal,
        int CoreRowOrdinal,
        string TokenKind,
        string Token,
        string CoreRole,
        string LogicalPath,
        string OriginalVirtualPath,
        string SandboxRelativePath,
        long ByteCount,
        string Sha256,
        ImmutableArray<byte> Bytes);

    public sealed record GeneratedWitness(
        int CoreRowOrdinal,
        string NodeId,
        string LogicalPath,
        string OriginalVirtualPath,
        long ByteCount,
        string Sha256,
        ImmutableArray<byte> Bytes);

    public sealed record CommandToken(int Ordinal, string Token, string Kind, int? CoreRowOrdinal);

    public sealed record Result(
        string Schema,
        string Status,
        string CommandNodeId,
        string ProjectRole,
        string CoreIndexSha256,
        string CoreClosureSha256,
        string CscClosureProfileSha256,
        ImmutableArray<ResolvedInput> Inputs,
        ImmutableArray<GeneratedWitness> GeneratedWitnesses,
        ImmutableArray<CommandToken> CommandTokens,
        string Execution,
        string Provenance,
        string Admission);

    public static Result Resolve(Request request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.PrimaryCommandNodeId) || request.PrimaryCommandNodeId.Length > 2048)
            throw new InvalidDataException("An explicit primary Csc command node id is required.");

        CscClosureProfileV1.Result audit = CscClosureProfileV1.Audit(
            request.OwnedWorkspace,
            request.CscClosureProfileBytes,
            request.ExpectedCscClosureProfileSha256,
            request.CoreIndexBytes,
            request.ExpectedCoreIndexSha256,
            request.ExpectedCoreClosureSha256,
            cancellationToken);
        if (audit.Status != "CandidateOnly" || audit.Execution != "NotEstablished" ||
            audit.Provenance != "NotEstablished" || audit.Admission != "NotAdmitted")
            throw new InvalidDataException("Csc closure profile audit did not return its required candidate-only state.");

        BridgeV2IndexResult imported = BridgeSegmentIndexImporterV2.Import(new(
            request.CoreIndexBytes,
            request.OwnedWorkspace,
            request.ExpectedCoreClosureSha256.ToUpperInvariant(),
            request.ExpectedCoreIndexSha256.ToUpperInvariant()), cancellationToken);
        if (imported.State != BridgeImportState.Candidate || imported.Inputs is null ||
            imported.IndexSha256?.Equals(request.ExpectedCoreIndexSha256, StringComparison.OrdinalIgnoreCase) != true ||
            imported.ClosureSha256?.Equals(request.ExpectedCoreClosureSha256, StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidDataException("Core V2 closure import failed: " + imported.Diagnostic.Code);

        CscClosureProfileV1.Profile profile = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
            request.CscClosureProfileBytes.Span, StrictJson) ??
            throw new InvalidDataException("Csc closure profile is missing.");
        CscClosureProfileV1.Command[] commands = profile.Commands
            .Where(command => command.NodeId == request.PrimaryCommandNodeId && command.ProjectRole == "primary")
            .ToArray();
        if (commands.Length != 1)
            throw new InvalidDataException("Selected Csc command must identify exactly one primary command.");
        CscClosureProfileV1.Command primary = commands[0];
        string root = OwnedFileReader.ValidateWorkspace(request.OwnedWorkspace);
        ImmutableArray<ResolvedInput>.Builder resolved = ImmutableArray.CreateBuilder<ResolvedInput>();
        long totalBytes = 0;
        foreach (CscClosureProfileV1.CommandToken token in primary.Argv.OrderBy(token => token.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (token.CoreRowOrdinal is not int rowOrdinal || token.Kind is not
                ("source" or "reference" or "analyzer" or "analyzer-config" or "additional" or "embedded" or "source-link" or "app-config"))
                continue;
            if (resolved.Count >= MaximumFiles)
                throw new InvalidDataException("Selected command exceeds the candidate input file bound.");
            CscClosureProfileV1.FileEntry file = ProfileFile(profile, rowOrdinal);
            BridgeCapturedInput coreRow = CoreRow(imported.Inputs, rowOrdinal);
            RequireJoinedRow(file, coreRow, token, primary, rowOrdinal);
            byte[] bytes = ReadPinned(root, file.CorePath, file.Bytes, file.Sha256, cancellationToken);
            totalBytes = checked(totalBytes + bytes.LongLength);
            if (totalBytes > MaximumBytes)
                throw new InvalidDataException("Selected command exceeds the frozen candidate byte bound.");
            resolved.Add(new(
                token.Ordinal,
                rowOrdinal,
                token.Kind,
                token.Token,
                coreRow.Role,
                file.LogicalPath,
                file.ObservedPath,
                SandboxPath(token.Kind, token.Ordinal, file.Sha256),
                bytes.LongLength,
                file.Sha256.ToLowerInvariant(),
                ImmutableArray.CreateRange(bytes)));
        }

        ImmutableArray<GeneratedWitness>.Builder witnesses = ImmutableArray.CreateBuilder<GeneratedWitness>();
        foreach (CscClosureProfileV1.GeneratedEntry generated in profile.Generated
                     .Where(entry => entry.NodeId == primary.NodeId)
                     .OrderBy(entry => entry.CoreRowOrdinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            CscClosureProfileV1.FileEntry file = ProfileFile(profile, generated.CoreRowOrdinal);
            BridgeCapturedInput coreRow = CoreRow(imported.Inputs, generated.CoreRowOrdinal);
            if (file.Kind != "generator-source" || coreRow.Role != "generated-source" ||
                file.NodeId != primary.NodeId || generated.Sha256 != file.Sha256 ||
                generated.Bytes != file.Bytes || generated.CorePath != file.CorePath ||
                generated.LogicalPath != file.LogicalPath)
                throw new InvalidDataException("Generated output witness is not a distinct, byte-pinned Core row.");
            byte[] bytes = ReadPinned(root, file.CorePath, file.Bytes, file.Sha256, cancellationToken);
            totalBytes = checked(totalBytes + bytes.LongLength);
            if (totalBytes > MaximumBytes)
                throw new InvalidDataException("Selected command and generated witnesses exceed the frozen byte bound.");
            witnesses.Add(new(generated.CoreRowOrdinal, generated.NodeId, generated.LogicalPath,
                file.ObservedPath, bytes.LongLength,
                file.Sha256.ToLowerInvariant(), ImmutableArray.CreateRange(bytes)));
        }

        if (resolved.Count == 0)
            throw new InvalidDataException("Selected primary command has no supported file-valued Csc inputs.");
        return new(Schema, "CandidateOnly", primary.NodeId, primary.ProjectRole,
            audit.CoreIndexSha256, audit.CoreClosureSha256, audit.ProfileSha256,
            resolved.ToImmutable(), witnesses.ToImmutable(),
            primary.Argv.OrderBy(token => token.Ordinal)
                .Select(token => new CommandToken(token.Ordinal, token.Token, token.Kind, token.CoreRowOrdinal))
                .ToImmutableArray(),
            "NotEstablished", "NotEstablished", "NotAdmitted");
    }

    private static CscClosureProfileV1.FileEntry ProfileFile(CscClosureProfileV1.Profile profile, int ordinal)
    {
        if ((uint)ordinal >= (uint)profile.Files.Length)
            throw new InvalidDataException("Csc token row ordinal is outside the audited profile.");
        return profile.Files[ordinal];
    }

    private static BridgeCapturedInput CoreRow(IReadOnlyList<BridgeCapturedInput> rows, int ordinal)
    {
        if ((uint)ordinal >= (uint)rows.Count)
            throw new InvalidDataException("Csc token row ordinal is outside the imported Core closure.");
        return rows[ordinal];
    }

    private static void RequireJoinedRow(CscClosureProfileV1.FileEntry file, BridgeCapturedInput row,
        CscClosureProfileV1.CommandToken token, CscClosureProfileV1.Command command, int rowOrdinal)
    {
        if (file.CoreRowOrdinal != rowOrdinal ||
            file.NodeId != command.NodeId || file.CorePath != row.RelativePath ||
            file.Bytes != row.Bytes || !file.Sha256.Equals(row.Sha256, StringComparison.OrdinalIgnoreCase) ||
            !TokenRoleMatches(token.Kind, file.Kind, row.Role))
            throw new InvalidDataException("Selected Csc token does not resolve to the same profile/Core row role and pin.");
    }

    private static bool TokenRoleMatches(string tokenKind, string fileKind, string coreRole) => tokenKind switch
    {
        "source" => fileKind == "csc-source" && coreRole == "source",
        "reference" => fileKind == "reference" && coreRole == "metadata-only",
        "analyzer" => fileKind == "analyzer" && coreRole == "metadata-only",
        "analyzer-config" => fileKind == "analyzer-config" && coreRole == "metadata-only",
        "additional" => fileKind == "additional-file" && coreRole == "metadata-only",
        "embedded" => fileKind == "embedded" && coreRole == "metadata-only",
        "source-link" => fileKind == "source-link" && coreRole == "metadata-only",
        "app-config" => fileKind == "app-config" && coreRole == "metadata-only",
        _ => false
    };

    private static byte[] ReadPinned(string root, string relativePath, long expectedBytes,
        string expectedSha256, CancellationToken cancellationToken)
    {
        // Empty source files are valid compiler inputs and have the standard SHA-256
        // of the empty byte sequence. Preserve them instead of silently dropping rows.
        if (expectedBytes is < 0 or > 64L * 1024 * 1024 || !IsSha(expectedSha256))
            throw new InvalidDataException("Candidate input exceeds its per-file bound or lacks a valid pin.");
        string fullPath = OwnedFileReader.Resolve(root, relativePath);
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        if (stream.Length != expectedBytes || stream.Length > int.MaxValue)
            throw new InvalidDataException("Candidate input length differs from the Core/profile row.");
        byte[] bytes = new byte[(int)stream.Length];
        int offset = 0;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new InvalidDataException("Candidate input shortened while being read.");
            offset += read;
        }
        if (stream.ReadByte() != -1 || stream.Length != expectedBytes ||
            !Sha(bytes).Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Frozen candidate bytes differ from the pinned profile/Core row.");
        if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Candidate input became a symlink/reparse point while being read.");
        return bytes;
    }

    private static string SandboxPath(string kind, int ordinal, string sha256)
    {
        string category = kind switch
        {
            "source" => "sources",
            "reference" => "references",
            "analyzer" => "analyzers",
            "analyzer-config" => "analyzer-configs",
            "additional" => "additional",
            "embedded" => "embedded",
            "source-link" => "source-link",
            "app-config" => "app-config",
            _ => throw new InvalidDataException("Unsupported file-valued Csc token kind.")
        };
        return $"{category}/{ordinal:D6}-{sha256[..16].ToLowerInvariant()}";
    }

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

}
