using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Independently re-reads a candidate HardwareBridge Csc closure profile bound to a
/// Core V2 index. This validates current byte/ordinal claims only; it is not an
/// execution witness, provenance attestation, or compiler admission.
/// </summary>
public static class CscClosureProfileV1
{
    public const string Schema = "hybridcpu.hardwarebridge.csc-closure-profile/v1";
    public const int MaxProfileBytes = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };
    // The Bridge producer hashes json.dumps(argv, ensure_ascii=False). Match its
    // UTF-8 bytes exactly, including non-ASCII paths, instead of STJ's safe default.
    private static readonly JsonSerializerOptions ArgvJson = new()
    { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public sealed record CommandToken(int Ordinal, string Token, string Kind, int? CoreRowOrdinal);
    public sealed record Command(string NodeId, string ProjectRole, string WorkingDirectory,
        string? GeneratorOutputDirectory, string ArgvSha256, CommandToken[] Argv);
    public sealed record FileEntry(int CoreRowOrdinal, string NodeId, string Kind, string SourceRole,
        string LogicalPath, string ObservedPath, string CorePath, string Role, long Bytes, string Sha256);
    public sealed record GeneratedEntry(string NodeId, int CoreRowOrdinal, string LogicalPath,
        string CorePath, long Bytes, string Sha256);
    public sealed record Toolchain(string NodeId, string CompilerSha256, string ProjectSha256,
        string? AssetsSha256);
    public sealed record Claims(string Execution, string Provenance, string Admission);
    public sealed record Profile(string Schema, string Disposition, string HbClosureRootSha256,
        string HbIndexSha256, string CoreIndexSha256, string CoreClosureSha256,
        Command[] Commands, FileEntry[] Files, GeneratedEntry[] Generated,
        Toolchain[] Toolchains, Claims Claims);
    public sealed record Result(string Status, string ProfileSha256, string CoreIndexSha256,
        string CoreClosureSha256, int Commands, int Files, int GeneratedFiles,
        string Execution, string Provenance, string Admission);

    /// <summary>Validate an externally pinned sidecar against a separately imported Core V2 closure.</summary>
    public static Result Audit(string workspace, ReadOnlyMemory<byte> profileBytes,
        string expectedProfileSha256, ReadOnlyMemory<byte> coreIndexBytes,
        string expectedCoreIndexSha256, string expectedCoreClosureSha256,
        CancellationToken cancellationToken = default)
    {
        if (profileBytes.IsEmpty || profileBytes.Length > MaxProfileBytes ||
            !IsSha(expectedProfileSha256) || Hash(profileBytes.Span) != expectedProfileSha256.ToLowerInvariant())
            throw new InvalidDataException("Csc profile is empty, oversized or differs from independent SHA-256 pin.");
        if (!IsSha(expectedCoreIndexSha256) || !IsSha(expectedCoreClosureSha256))
            throw new InvalidDataException("External Core index and closure SHA-256 pins are required.");
        CheckDuplicates(profileBytes.Span);
        using JsonDocument profileDoc = JsonDocument.Parse(profileBytes.ToArray(), new JsonDocumentOptions
        { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        RequireCanonical(profileBytes.Span, profileDoc.RootElement);
        Profile profile = JsonSerializer.Deserialize<Profile>(profileBytes.ToArray(), Json) ??
            throw new InvalidDataException("Missing Csc profile.");
        if (profile.Schema != Schema || profile.Disposition != "candidate-only" ||
            !IsSha(profile.HbClosureRootSha256) || !IsSha(profile.HbIndexSha256) ||
            profile.CoreIndexSha256 != expectedCoreIndexSha256.ToLowerInvariant() ||
            profile.CoreClosureSha256 != expectedCoreClosureSha256.ToLowerInvariant() ||
            profile.Claims is not { Execution: "NotEstablished", Provenance: "NotEstablished", Admission: "NotAdmitted" })
            throw new InvalidDataException("Profile pins, schema, disposition or trust claims are invalid.");

        BridgeV2IndexResult imported = BridgeSegmentIndexImporterV2.Import(new(
            coreIndexBytes, workspace, expectedCoreClosureSha256.ToUpperInvariant(),
            expectedCoreIndexSha256.ToUpperInvariant()), cancellationToken);
        if (imported.State != BridgeImportState.Candidate || imported.Inputs is null ||
            imported.IndexSha256?.Equals(expectedCoreIndexSha256, StringComparison.OrdinalIgnoreCase) != true ||
            imported.ClosureSha256?.Equals(expectedCoreClosureSha256, StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidDataException("Core V2 closure import failed: " + imported.Diagnostic.Code);

        if (profile.Commands is not { Length: >= 1 and <= 100 } || profile.Commands.Any(x => x is null) ||
            profile.Files is not { Length: >= 1 and <= BridgeSegmentIndexImporterV2.MaxRows } ||
            profile.Generated is null || profile.Generated.Length > 5000 ||
            profile.Toolchains is not { Length: >= 1 and <= 100 } || profile.Toolchains.Any(x => x is null))
            throw new InvalidDataException("Profile collections exceed supported bounds or are absent.");

        IReadOnlyList<BridgeCapturedInput> rows = imported.Inputs;
        if (profile.Files.Length != rows.Count)
            throw new InvalidDataException("Profile does not cover every imported Core row exactly once.");
        HashSet<int> fileRows = new HashSet<int>();
        HashSet<string> corePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < profile.Files.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileEntry row = profile.Files[i] ?? throw new InvalidDataException("Null profile file row.");
            if (row.CoreRowOrdinal != i || !fileRows.Add(row.CoreRowOrdinal) ||
                !StringComparer.Ordinal.Equals(row.CorePath, rows[i].RelativePath) ||
                !row.Sha256.Equals(rows[i].Sha256, StringComparison.OrdinalIgnoreCase) || row.Bytes != rows[i].Bytes ||
                !corePaths.Add(row.CorePath) || !ValidToken(row.NodeId) || !ValidToken(row.Kind) ||
                !ValidToken(row.SourceRole) || !ValidPath(row.LogicalPath) || !ValidPath(row.CorePath) ||
                !ValidToken(row.Role) || !IsAbsoluteObservedPath(row.ObservedPath))
                throw new InvalidDataException("Profile file row order, ordinal, path or bytes differ from imported Core closure.");
            if (!RoleConsistent(row.Role, rows[i].Role, row.Kind))
                throw new InvalidDataException("Profile semantic file role disagrees with Core V2 role.");
        }

        if (profile.Commands.Select(x => x.NodeId).Distinct(StringComparer.Ordinal).Count() != profile.Commands.Length ||
            profile.Commands.Select(x => x.NodeId).SequenceEqual(profile.Commands.Select(x => x.NodeId).Order(StringComparer.Ordinal), StringComparer.Ordinal) is false ||
            profile.Toolchains.Select(x => x.NodeId).Distinct(StringComparer.Ordinal).Count() != profile.Toolchains.Length ||
            !profile.Commands.Select(x => x.NodeId).ToHashSet(StringComparer.Ordinal)
                .SetEquals(profile.Toolchains.Select(x => x.NodeId)))
            throw new InvalidDataException("Duplicate, unordered or incomplete command/toolchain identities.");
        foreach (Toolchain toolchain in profile.Toolchains)
            if (toolchain is null || !ValidToken(toolchain.NodeId) ||
                !IsSha(toolchain.CompilerSha256) || !IsSha(toolchain.ProjectSha256) ||
                toolchain.AssetsSha256 is not null && !IsSha(toolchain.AssetsSha256))
                throw new InvalidDataException("Malformed or unpinned Csc toolchain identity.");
        HashSet<int> argvBoundRows = new HashSet<int>();
        foreach (Command command in profile.Commands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ValidToken(command.NodeId) || command.ProjectRole is not ("primary" or "owned-body" or "metadata-only") ||
                !IsAbsoluteObservedPath(command.WorkingDirectory) ||
                command.GeneratorOutputDirectory is not null &&
                    !IsAbsoluteObservedPath(command.GeneratorOutputDirectory) ||
                !IsSha(command.ArgvSha256) || command.Argv is not { Length: >= 1 and <= 20000 } ||
                command.Argv.Any(x => x is null) ||
                command.Argv.Select(x => x.Ordinal).Where((n, i) => n != i).Any())
                throw new InvalidDataException("Malformed Csc command or argv ordering.");
            long argvChars = 0;
            foreach (CommandToken token in command.Argv)
            {
                if (token is null || string.IsNullOrEmpty(token.Token) || token.Token.Length > 32768 ||
                    token.Token.IndexOfAny(['\r', '\n', '\0']) >= 0 || !ValidToken(token.Kind) ||
                    token.CoreRowOrdinal is int ordinal && (ordinal < 0 || ordinal >= rows.Count))
                    throw new InvalidDataException("Malformed Csc argv token or row reference.");
                argvChars = checked(argvChars + token.Token.Length);
                if (argvChars > 1024 * 1024) throw new InvalidDataException("Csc argv byte budget exceeded.");
                if (token.CoreRowOrdinal is int rowOrdinal)
                {
                    if (!argvBoundRows.Add(rowOrdinal))
                        throw new InvalidDataException("Core input row is referenced by multiple Csc argv operands.");
                    FileEntry file = profile.Files[rowOrdinal];
                    if (file.NodeId != command.NodeId || !TokenMatchesKind(token.Kind, file.Kind))
                        throw new InvalidDataException("Csc argv token resolves to another command or input kind.");
                    if (!TokenPathMatches(token.Token, token.Kind, command.WorkingDirectory, file.ObservedPath))
                        throw new InvalidDataException("Csc argv path token does not resolve to its mapped observed input path.");
                }
                else if (token.Kind is "source" or "reference" or "analyzer" or "analyzer-config" or "additional" or "embedded" or "source-link" or "app-config")
                    throw new InvalidDataException("File-valued Csc argument has no Core row ordinal.");
            }
            string argvSha = Hash(JsonSerializer.SerializeToUtf8Bytes(
                command.Argv.Select(x => x.Token).ToArray(), ArgvJson));
            if (!argvSha.Equals(command.ArgvSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Ordered Csc argv tokens differ from their digest.");
        }
        for (int i = 0; i < profile.Files.Length; i++)
        {
            FileEntry row = profile.Files[i];
            if (row.Kind is "csc-source" or "reference" or "analyzer" or "analyzer-config" or "additional-file" or "embedded" or "source-link" or "app-config" &&
                !argvBoundRows.Contains(i))
                throw new InvalidDataException("Csc input row is not bound from an ordered argv operand.");
        }
        HashSet<int> generatedOrdinals = new HashSet<int>();
        foreach (GeneratedEntry generated in profile.Generated)
        {
            if (generated is null || generated.CoreRowOrdinal < 0 || generated.CoreRowOrdinal >= rows.Count ||
                !generatedOrdinals.Add(generated.CoreRowOrdinal) ||
                !corePaths.Contains(generated.CorePath) || !ValidToken(generated.NodeId) ||
                !ValidPath(generated.LogicalPath) ||
                !StringComparer.Ordinal.Equals(generated.CorePath, rows[generated.CoreRowOrdinal].RelativePath) ||
                !generated.Sha256.Equals(rows[generated.CoreRowOrdinal].Sha256, StringComparison.OrdinalIgnoreCase) ||
                generated.Bytes != rows[generated.CoreRowOrdinal].Bytes ||
                profile.Files[generated.CoreRowOrdinal].Kind != "generator-source" ||
                profile.Files[generated.CoreRowOrdinal].NodeId != generated.NodeId)
                throw new InvalidDataException("Generated source row is missing, altered or does not bind to Core bytes.");
        }
        if (generatedOrdinals.Count != profile.Files.Count(x => x.Kind == "generator-source"))
            throw new InvalidDataException("Profile omits one or more generated source rows.");

        return new("CandidateOnly", expectedProfileSha256.ToLowerInvariant(),
            expectedCoreIndexSha256.ToLowerInvariant(), expectedCoreClosureSha256.ToLowerInvariant(),
            profile.Commands.Length, profile.Files.Length, profile.Generated.Length,
            "NotEstablished", "NotEstablished", "NotAdmitted");
    }

    private static bool RoleConsistent(string semantic, string core, string kind) =>
        core switch
        {
            // Core v2 collapses producer primary/generated ownership into the
            // transport role plus an explicit generated-source role. Keep the actual
            // Csc operands distinct from GeneratorDriver outputs in the Core index.
            "source" => semantic == "source" && kind == "csc-source",
            "generated-source" => semantic == "generated-source" && kind == "generator-source",
            "owned-body" => semantic == "owned-body" && kind == "csc-source",
            "metadata-only" => semantic == "metadata-only" && kind is not ("csc-source" or "generator-source"),
            "compiler-pe" => semantic == "pe-output" && kind == "compiler-pe",
            "compiler-pdb" => semantic == "pdb-output" && kind == "compiler-pdb",
            _ => false
        };

    private static bool TokenMatchesKind(string tokenKind, string fileKind) => tokenKind switch
    {
        "source" => fileKind == "csc-source",
        "reference" => fileKind == "reference",
        "analyzer" => fileKind == "analyzer",
        "analyzer-config" => fileKind == "analyzer-config",
        "additional" => fileKind == "additional-file",
        "source-link" => fileKind == "source-link",
        "app-config" => fileKind == "app-config",
        "embedded" => fileKind == "embedded",
        _ => false
    };

    private static bool TokenPathMatches(string token, string kind, string workingDirectory, string observedPath)
    {
        string candidate = token;
        if (kind is "reference" or "analyzer" or "analyzer-config" or "additional" or "embedded" or "source-link" or "app-config")
        {
            int colon = token.IndexOf(':');
            string[] prefixes = kind switch
            {
                "reference" => ["/reference", "/r"],
                "analyzer" => ["/analyzer"],
                "analyzer-config" => ["/analyzerconfig"],
                "additional" => ["/additionalfile"],
                "embedded" => ["/embed"],
                "source-link" => ["/sourcelink"],
                _ => ["/appconfig"]
            };
            if (colon < 0 || !prefixes.Contains(token[..colon], StringComparer.OrdinalIgnoreCase)) return false;
            candidate = token[(colon + 1)..];
        }
        return string.Equals(NormalizeObservedPath(candidate, workingDirectory),
            NormalizeObservedPath(observedPath, workingDirectory), StringComparison.Ordinal);
    }

    private static bool IsAbsoluteObservedPath(string value)
    {
        if (Path.IsPathFullyQualified(value)) return true;
        if (!IsWindowsAbsolutePath(value)) return false;
        try { _ = NormalizeWindowsAbsolutePath(value); return true; }
        catch (InvalidDataException) { return false; }
    }

    private static string NormalizeObservedPath(string path, string workingDirectory)
    {
        if (IsWindowsAbsolutePath(workingDirectory))
        {
            if (!IsWindowsAbsolutePath(path) && path.Contains(':', StringComparison.Ordinal))
                throw new InvalidDataException("Drive-relative Csc profile path is unsupported.");
            string combined = IsWindowsAbsolutePath(path) ? path :
                workingDirectory.TrimEnd('\\', '/') + "/" + path;
            return NormalizeWindowsAbsolutePath(combined);
        }
        string full = Path.IsPathFullyQualified(path) ? path : Path.Combine(workingDirectory, path);
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(full));
    }

    private static bool IsWindowsAbsolutePath(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/' ||
        path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal);

    private static string NormalizeWindowsAbsolutePath(string path)
    {
        string slashPath = path.Replace('\\', '/');
        string root;
        string remainder;
        if (slashPath.Length >= 3 && char.IsAsciiLetter(slashPath[0]) && slashPath[1] == ':' && slashPath[2] == '/')
        {
            root = char.ToUpperInvariant(slashPath[0]) + ":/";
            remainder = slashPath[3..];
        }
        else if (slashPath.StartsWith("//", StringComparison.Ordinal))
        {
            string[] unc = slashPath[2..].Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (unc.Length < 2 || unc[0] is "." or ".." || unc[1] is "." or "..")
                throw new InvalidDataException("Malformed UNC path in Csc profile.");
            root = "//" + unc[0] + "/" + unc[1];
            remainder = string.Join('/', unc.Skip(2));
        }
        else throw new InvalidDataException("Malformed Windows absolute path in Csc profile.");

        List<string> segments = new List<string>();
        foreach (string segment in remainder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (segments.Count == 0) throw new InvalidDataException("Windows Csc profile path escapes its root.");
                segments.RemoveAt(segments.Count - 1);
            }
            else segments.Add(segment);
        }
        return (root + (root.EndsWith('/') || segments.Count == 0 ? "" : "/") + string.Join('/', segments))
            .ToUpperInvariant();
    }

    private static bool ValidPath(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 2048 &&
        !Path.IsPathRooted(value) && !value.Contains('\\') && !value.Contains(':') &&
        value.Split('/').All(x => x.Length != 0 && x is not ("." or ".."));
    private static bool ValidToken(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 2048 &&
        value.IndexOfAny(['\r', '\n', '\0']) < 0;
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Hash(ReadOnlySpan<byte> value) => Convert.ToHexStringLower(SHA256.HashData(value));

    private static void CheckDuplicates(ReadOnlySpan<byte> bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
        Visit(doc.RootElement);
        static void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> fields = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty property in element.EnumerateObject())
                { if (!fields.Add(property.Name)) throw new InvalidDataException("Duplicate sidecar property."); Visit(property.Value); }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (JsonElement item in element.EnumerateArray()) Visit(item);
        }
    }

    private static void RequireCanonical(ReadOnlySpan<byte> bytes, JsonElement root)
    {
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(root);
        if (bytes.Length != canonical.Length || !bytes.SequenceEqual(canonical))
            throw new InvalidDataException("Csc closure profile JSON is not canonical compact UTF-8.");
    }
}
