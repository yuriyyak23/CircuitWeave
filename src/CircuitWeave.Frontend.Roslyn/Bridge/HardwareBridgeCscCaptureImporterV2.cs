using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Core-owned byte verifier for HardwareBridge's raw segmented Csc capture format.
/// This returns an unqualified compiler-input inventory only. It does not assign
/// source ownership, authorize Processor roots, or admit source facts.
/// </summary>
public static class HardwareBridgeCscCaptureImporterV2
{
    public const string Schema = "hybridcpu.hardwarebridge.csc-closure-index/v2";
    public const int MaxIndexBytes = 4 * 1024 * 1024;
    public const int MaxRows = 8192;
    public const int MaxChunks = 8192;
    public const int MaxCommands = 100;
    public const long MaxWorkspaceBytes = 512L * 1024 * 1024;

    public sealed record Input(string LogicalPath, string Kind, string NodeId,
        string ObservedPath, string Role, long Bytes, string Sha256);
    public sealed record Result(string Status, string IndexSha256, string CaptureRootSha256,
        int Commands, int Inputs, int Chunks, int ArgvBoundInputs, long InputBytes,
        IReadOnlyList<Input> Inventory, string Admission);

    /// <summary>
    /// Independently reads every current chunk under an owned workspace. Both pins
    /// are caller supplied and compared with the actual index; no claim inside the
    /// capture is treated as authority.
    /// </summary>
    public static Result Import(string ownedWorkspace, string indexRelativePath,
        string expectedIndexSha256, string expectedCaptureRootSha256,
        CancellationToken cancellationToken = default)
    {
        if (!IsSha(expectedIndexSha256) || !IsSha(expectedCaptureRootSha256))
            throw new InvalidDataException("Independent index and capture-root SHA-256 pins are required.");
        string workspace = OwnedFileReader.ValidateWorkspace(ownedWorkspace);
        string relativeIndex = BridgeSidecarImporterV1.SafeRelativePath(indexRelativePath);
        string indexPath = OwnedFileReader.Resolve(workspace, relativeIndex);
        byte[] indexBytes = ReadBounded(indexPath, MaxIndexBytes, cancellationToken);
        string indexSha = Hash(indexBytes);
        if (!FixedEquals(indexSha, expectedIndexSha256))
            throw new InvalidDataException("Capture index differs from the independent index pin.");

        using JsonDocument document = JsonDocument.Parse(indexBytes, new JsonDocumentOptions
        { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        ValidateUniqueJsonObjectProperties(root);
        RequireObjectFields(root, "chunkSizeLimit", "closureRootSha256", "commands", "disposition",
            "entries", "graphSha256", "observationSha256", "schema");
        if (root.GetProperty("schema").GetString() != Schema ||
            root.GetProperty("disposition").GetString() != "unqualified-software-observation" ||
            root.GetProperty("chunkSizeLimit").GetInt32() != 1_048_576)
            throw new InvalidDataException("Unsupported HardwareBridge Csc capture schema or disposition.");
        if (!CanonicalEquals(indexBytes, root))
            throw new InvalidDataException("Capture index is not canonical sorted compact UTF-8 JSON.");

        string embeddedRoot = RequiredSha(root, "closureRootSha256");
        byte[] payload = CanonicalizeWithoutProperty(root, "closureRootSha256");
        if (!FixedEquals(Hash(payload), embeddedRoot) ||
            !FixedEquals(embeddedRoot, expectedCaptureRootSha256))
            throw new InvalidDataException("Capture closure root differs from its independently recomputed pin.");
        _ = RequiredSha(root, "graphSha256");
        _ = RequiredSha(root, "observationSha256");

        JsonElement commands = root.GetProperty("commands");
        if (commands.ValueKind != JsonValueKind.Array || commands.GetArrayLength() is < 1 or > MaxCommands)
            throw new InvalidDataException("Csc command inventory is missing or outside bounds.");
        Dictionary<string, string> commandRoles = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, (string WorkingDirectory, string[] Argv)> commandArguments = new Dictionary<string, (string WorkingDirectory, string[] Argv)>(StringComparer.Ordinal);
        string? previousCommand = null;
        foreach (JsonElement command in commands.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireObjectFields(command, "argv", "argvSha256", "generatorOutputDirectory",
                "globalProperties", "nodeId", "projectRole", "workingDirectory");
            string node = RequiredString(command, "nodeId", 8192);
            string role = RequiredString(command, "projectRole", 32);
            if (role is not ("primary" or "owned-body" or "metadata-only") ||
                previousCommand is not null && string.CompareOrdinal(previousCommand, node) >= 0 ||
                !commandRoles.TryAdd(node, role))
                throw new InvalidDataException("Csc command identities or roles are duplicate, unordered, or invalid.");
            previousCommand = node;
            JsonElement argv = command.GetProperty("argv");
            if (argv.ValueKind != JsonValueKind.Array || argv.GetArrayLength() is < 1 or > 20_000)
                throw new InvalidDataException("Csc argv is missing or outside bounds.");
            if (argv.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String))
                throw new InvalidDataException("Csc argv token is not text.");
            string actualArgv = Hash(Canonicalize(argv));
            if (!FixedEquals(actualArgv, RequiredSha(command, "argvSha256")))
                throw new InvalidDataException("Ordered Csc argv differs from its digest.");
            string workingDirectory = RequiredString(command, "workingDirectory", 32768);
            if (!IsAbsoluteObservedPath(workingDirectory))
                throw new InvalidDataException("Csc working directory is not absolute.");
            commandArguments.Add(node, (workingDirectory,
                argv.EnumerateArray().Select(x => x.GetString()!).ToArray()));
        }
        if (commandRoles.Values.Count(role => role == "primary") != 1)
            throw new InvalidDataException("Csc command inventory must contain exactly one primary command.");

        JsonElement entries = root.GetProperty("entries");
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() is < 1 or > MaxRows)
            throw new InvalidDataException("Csc input inventory is missing or outside bounds.");
        List<Input> inventory = new List<Input>(entries.GetArrayLength());
        HashSet<string> seenChunks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenRows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> expectedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { relativeIndex };
        List<(string Path, string Sha, long Bytes)> verifiedChunks = new List<(string Path, string Sha, long Bytes)>();
        string indexDirectoryRelative = Path.GetDirectoryName(relativeIndex)?.Replace('\\', '/') ?? "";
        string indexDirectoryFull = Path.GetDirectoryName(indexPath)!;
        string? previousRow = null;
        int chunkCount = 0;
        long total = 0;
        foreach (JsonElement row in entries.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireObjectFields(row, "bytes", "chunks", "kind", "logicalPath", "nodeId", "path", "role", "sha256");
            string kind = RequiredString(row, "kind", 64);
            string logical = RequiredString(row, "logicalPath", 4096);
            string node = RequiredString(row, "nodeId", 8192);
            string observed = RequiredString(row, "path", 32768);
            string role = RequiredString(row, "role", 32);
            long bytes = row.GetProperty("bytes").GetInt64();
            string digest = RequiredSha(row, "sha256");
            string identity = node + "\n" + kind + "\n" + logical;
            bool hasCommand = commandRoles.TryGetValue(node, out string? commandRole);
            if (kind is not ("csc-source" or "generator-source" or "reference" or "analyzer" or
                    "analyzer-config" or "additional-file" or "source-link" or "app-config" or
                    "embedded" or "csc-binary" or "project" or "assets"))
                throw new InvalidDataException("Unsupported Csc input kind.");
            _ = BridgeSidecarImporterV1.SafeRelativePath(logical);
            if (!IsAbsoluteObservedPath(observed))
                throw new InvalidDataException("Observed Csc input path is not absolute or contains control characters.");
            if (previousRow is not null && string.CompareOrdinal(previousRow, identity) >= 0 ||
                !seenRows.Add(identity) || !hasCommand ||
                role is not ("primary" or "owned-body" or "metadata-only") || bytes < 0 ||
                ((kind is "csc-source" or "generator-source") ? role != commandRole : role != "metadata-only"))
                throw new InvalidDataException("Csc input row order, role, command identity, or size is invalid.");
            previousRow = identity;
            JsonElement parts = row.GetProperty("chunks");
            if (parts.ValueKind != JsonValueKind.Array || parts.GetArrayLength() > MaxChunks ||
                (bytes == 0 ? parts.GetArrayLength() != 0 : parts.GetArrayLength() == 0))
                throw new InvalidDataException("Csc input chunk list is missing or outside bounds.");
            using IncrementalHash fileHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long fileBytes = 0;
            foreach (JsonElement part in parts.EnumerateArray())
            {
                RequireObjectFields(part, "bytes", "name", "sha256");
                string name = RequiredString(part, "name", 64);
                long partBytes = part.GetProperty("bytes").GetInt64();
                string partSha = RequiredSha(part, "sha256");
                string expectedName = $"chunk-{chunkCount:D8}.bin";
                if (partBytes is < 1 or > 1_048_576 || name != expectedName ||
                    !seenChunks.Add(name))
                    throw new InvalidDataException("Csc chunks are missing, duplicated, reordered, or oversized.");
                string relativeChunk = indexDirectoryRelative.Length == 0 ? name : indexDirectoryRelative + "/" + name;
                if (!expectedFiles.Add(relativeChunk)) throw new InvalidDataException("Duplicate Csc chunk path.");
                string fullPath = OwnedFileReader.Resolve(workspace, relativeChunk);
                string actualSha = HashFile(fullPath, fileHash, cancellationToken, out long actualBytes);
                if (actualBytes != partBytes || !FixedEquals(actualSha, partSha))
                    throw new InvalidDataException("Csc chunk bytes differ from their independent length/SHA pins.");
                verifiedChunks.Add((relativeChunk, partSha, partBytes));
                fileBytes = checked(fileBytes + actualBytes);
                chunkCount++;
                if (chunkCount > MaxChunks) throw new InvalidDataException("Csc capture chunk count exceeds bound.");
            }
            string actualFileSha = Convert.ToHexString(fileHash.GetHashAndReset()).ToLowerInvariant();
            if (fileBytes != bytes || !FixedEquals(actualFileSha, digest))
                throw new InvalidDataException($"Csc file bytes differ from their independently recomputed SHA-256: {logical} ({fileBytes}/{bytes}, {actualFileSha}/{digest}).");
            if (bytes == 0 && kind is not ("csc-source" or "generator-source"))
                throw new InvalidDataException("Only source inputs may be empty.");
            total = checked(total + bytes);
            if (total > MaxWorkspaceBytes) throw new InvalidDataException("Csc capture exceeds Core workspace byte bound.");
            inventory.Add(new(logical, kind, node, observed, role, bytes, digest));
        }

        int argvBoundInputs = VerifyArgvInputCrosswalk(inventory, commandArguments, cancellationToken);

        HashSet<string> actualFiles = Directory.EnumerateFiles(indexDirectoryFull, "*", SearchOption.TopDirectoryOnly)
            .Select(path => Path.GetRelativePath(workspace, path).Replace('\\', '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Directory.EnumerateDirectories(indexDirectoryFull, "*", SearchOption.TopDirectoryOnly).Any() ||
            !actualFiles.SetEquals(expectedFiles))
            throw new InvalidDataException("Capture workspace has extra or missing files in the indexed bundle.");
        foreach ((string path, string sha, long length) in verifiedChunks)
            OwnedFileReader.Verify(OwnedFileReader.Resolve(workspace, path), sha.ToUpperInvariant(), length, cancellationToken);
        OwnedFileReader.Verify(indexPath, indexSha.ToUpperInvariant(), indexBytes.Length, cancellationToken);

        return new("UnqualifiedByteInventory", indexSha, embeddedRoot, commandRoles.Count,
            inventory.Count, chunkCount, argvBoundInputs, total, inventory.AsReadOnly(), "NotAdmitted");
    }

    private static int VerifyArgvInputCrosswalk(IReadOnlyList<Input> inventory,
        IReadOnlyDictionary<string, (string WorkingDirectory, string[] Argv)> commands,
        CancellationToken cancellationToken)
    {
        Dictionary<(string Node, string Kind, string Path), Queue<int>> indexedInputs = new Dictionary<(string Node, string Kind, string Path), Queue<int>>();
        for (int i = 0; i < inventory.Count; i++)
        {
            Input input = inventory[i];
            if (!IsArgvInputKind(input.Kind)) continue;
            string path = NormalizeObservedPath(input.ObservedPath);
            (string NodeId, string Kind, string path) key = (input.NodeId, input.Kind, path);
            if (!indexedInputs.TryGetValue(key, out Queue<int>? rows))
                indexedInputs.Add(key, rows = new Queue<int>());
            rows.Enqueue(i);
        }

        int consumedRows = 0;
        foreach ((string nodeId, (string workingDirectory, string[] argv)) in commands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (string token in argv)
            {
                if (!TryClassifyArgvInput(token, out string kind, out string candidatePath))
                {
                    if (!IsSupportedNonInputSwitch(token))
                        throw new InvalidDataException("Csc argv contains an unclassified token outside the captured input contract.");
                    continue;
                }
                string normalized = NormalizeArgumentPath(candidatePath, workingDirectory);
                (string nodeId, string kind, string normalized) key = (nodeId, kind, normalized);
                if (!indexedInputs.TryGetValue(key, out Queue<int>? rows) || rows.Count == 0)
                    throw new InvalidDataException("Csc argv file operand has no matching independently captured input row.");
                _ = rows.Dequeue();
                consumedRows++;
            }
        }
        int mappedRows = inventory.Count(input => IsArgvInputKind(input.Kind));
        if (indexedInputs.Values.Any(queue => queue.Count != 0) || consumedRows != mappedRows)
            throw new InvalidDataException("Captured Csc argv and file-valued input rows differ in path or multiplicity.");
        return consumedRows;
    }

    internal static bool TryClassifyArgvInput(string token, out string kind, out string path)
    {
        foreach ((string Prefix, string Kind) mapping in new[]
        {
            ("/reference:", "reference"), ("/r:", "reference"),
            ("/analyzer:", "analyzer"), ("/analyzerconfig:", "analyzer-config"),
            ("/additionalfile:", "additional-file"), ("/embed:", "embedded"),
            ("/sourcelink:", "source-link"), ("/appconfig:", "app-config")
        })
        {
            if (!token.StartsWith(mapping.Prefix, StringComparison.OrdinalIgnoreCase)) continue;
            kind = mapping.Kind;
            path = token[mapping.Prefix.Length..];
            if (path.Length == 0) throw new InvalidDataException("Empty Csc file operand.");
            return true;
        }
        if (token.Length > 0 && token[0] is not ('/' or '-') &&
            (Path.IsPathFullyQualified(token) || IsWindowsAbsolutePath(token) ||
             !token.Contains(':', StringComparison.Ordinal)))
        {
            kind = "csc-source";
            path = token;
            return true;
        }
        kind = string.Empty;
        path = string.Empty;
        return false;
    }

    private static bool IsArgvInputKind(string kind) =>
        kind is "csc-source" or "reference" or "analyzer" or "analyzer-config" or
            "additional-file" or "embedded" or "source-link" or "app-config";

    private static bool IsSupportedNonInputSwitch(string token)
    {
        if (token.Length < 2 || token[0] is not ('/' or '-')) return false;
        int colon = token.IndexOf(':');
        string name = (colon < 0 ? token : token[..colon]).TrimEnd('+', '-');
        return name.ToLowerInvariant() is
            "/checked" or "/debug" or "/define" or "/deterministic" or "/errorreport" or
            "/features" or "/filealign" or "/fullpaths" or "/generatedfilesout" or
            "/highentropyva" or "/langversion" or "/nostdlib" or "/nowarn" or
            "/nullable" or "/optimize" or "/out" or "/pathmap" or "/refout" or
            "/target" or "/unsafe" or "/utf8output" or "/warn" or "/warnaserror";
    }

    internal static string NormalizeArgumentPath(string path, string workingDirectory)
    {
        if (IsWindowsAbsolutePath(workingDirectory))
        {
            if (!IsWindowsAbsolutePath(path) && path.Contains(':', StringComparison.Ordinal))
                throw new InvalidDataException("Drive-relative or alternate-stream argv path is unsupported.");
            string combinedWindows = IsWindowsAbsolutePath(path)
                ? path : workingDirectory.TrimEnd('\\', '/') + "/" + path;
            return NormalizeWindowsAbsolutePath(combinedWindows);
        }
        string combined = Path.IsPathFullyQualified(path) ? path : Path.Combine(workingDirectory, path);
        return NormalizeObservedPath(Path.GetFullPath(combined));
    }

    internal static string NormalizeObservedPath(string path) => IsWindowsAbsolutePath(path)
        ? NormalizeWindowsAbsolutePath(path)
        : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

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
                throw new InvalidDataException("Malformed UNC path in Csc capture.");
            root = "//" + unc[0] + "/" + unc[1];
            remainder = string.Join('/', unc.Skip(2));
        }
        else throw new InvalidDataException("Malformed Windows absolute path in Csc capture.");

        List<string> segments = new List<string>();
        foreach (string segment in remainder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (segments.Count == 0) throw new InvalidDataException("Windows path escapes its volume/share root.");
                segments.RemoveAt(segments.Count - 1);
            }
            else segments.Add(segment);
        }
        string normalized = root + (root.EndsWith('/') || segments.Count == 0 ? "" : "/") + string.Join('/', segments);
        return normalized.ToUpperInvariant();
    }

    private static byte[] ReadBounded(string path, int maximum, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximum) throw new InvalidDataException("Capture index exceeds byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Capture index changed while being read.");
        return bytes;
    }

    private static string HashFile(string path, IncrementalHash fileHash,
        CancellationToken cancellationToken, out long total)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        using IncrementalHash chunkHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(65_536);
        total = 0;
        long expectedLength = stream.Length;
        if (expectedLength is < 1 or > 1_048_576) throw new InvalidDataException("Csc chunk exceeds byte bound.");
        try
        {
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                total = checked(total + read);
                if (total > expectedLength) throw new InvalidDataException("Csc chunk grew while being read.");
                chunkHash.AppendData(buffer, 0, read);
                fileHash.AppendData(buffer, 0, read);
            }
            if (total != expectedLength) throw new InvalidDataException("Csc chunk changed while being read.");
            return Convert.ToHexString(chunkHash.GetHashAndReset()).ToLowerInvariant();
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static byte[] CanonicalizeWithoutProperty(JsonElement source, string excluded)
    {
        StringBuilder builder = new StringBuilder("{");
        bool first = true;
        foreach (JsonProperty property in source.EnumerateObject().Where(p => p.Name != excluded).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (!first) builder.Append(',');
            first = false;
            AppendString(builder, property.Name);
            builder.Append(':');
            AppendCanonical(builder, property.Value);
        }
        builder.Append('}');
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private static byte[] Canonicalize(JsonElement element)
    {
        StringBuilder builder = new StringBuilder();
        AppendCanonical(builder, element);
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private static void AppendCanonical(StringBuilder builder, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                builder.Append('{');
                bool firstProperty = true;
                foreach (JsonProperty p in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (!firstProperty) builder.Append(',');
                    firstProperty = false;
                    AppendString(builder, p.Name);
                    builder.Append(':');
                    AppendCanonical(builder, p.Value);
                }
                builder.Append('}'); break;
            case JsonValueKind.Array:
                builder.Append('[');
                bool firstItem = true;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    if (!firstItem) builder.Append(',');
                    firstItem = false;
                    AppendCanonical(builder, item);
                }
                builder.Append(']'); break;
            case JsonValueKind.String: AppendString(builder, element.GetString()!); break;
            case JsonValueKind.Number:
                if (!element.TryGetInt64(out long number)) throw new InvalidDataException("Only integer numbers are supported in Csc capture JSON.");
                builder.Append(number.ToString(System.Globalization.CultureInfo.InvariantCulture)); break;
            case JsonValueKind.True: builder.Append("true"); break;
            case JsonValueKind.False: builder.Append("false"); break;
            case JsonValueKind.Null: builder.Append("null"); break;
            default: throw new InvalidDataException("Unsupported JSON token in Csc capture.");
        }
    }

    private static void AppendString(StringBuilder builder, string value)
    {
        builder.Append('"');
        foreach (Rune rune in value.EnumerateRunes())
        {
            int scalar = rune.Value;
            switch (scalar)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\t': builder.Append("\\t"); break;
                case '\n': builder.Append("\\n"); break;
                case '\f': builder.Append("\\f"); break;
                case '\r': builder.Append("\\r"); break;
                default:
                    if (scalar < 0x20 || scalar > 0x7e)
                    {
                        if (scalar <= 0xffff) AppendUnicodeEscape(builder, scalar);
                        else
                        {
                            int valueAbove = scalar - 0x10000;
                            AppendUnicodeEscape(builder, 0xd800 + (valueAbove >> 10));
                            AppendUnicodeEscape(builder, 0xdc00 + (valueAbove & 0x3ff));
                        }
                    }
                    else builder.Append((char)scalar);
                    break;
            }
        }
        builder.Append('"');
    }

    private static void AppendUnicodeEscape(StringBuilder builder, int value) =>
        builder.Append("\\u").Append(value.ToString("x4", System.Globalization.CultureInfo.InvariantCulture));

    private static void ValidateUniqueJsonObjectProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate JSON property is not allowed.");
                ValidateUniqueJsonObjectProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray()) ValidateUniqueJsonObjectProperties(item);
        }
        else if (element.ValueKind == JsonValueKind.String && element.GetString()!.Any(char.IsControl))
            throw new InvalidDataException("Control characters are not allowed in Csc capture text fields.");
    }

    private static bool CanonicalEquals(byte[] raw, JsonElement element)
    {
        byte[] canonical = Canonicalize(element);
        return raw.AsSpan().SequenceEqual(canonical) ||
            raw.Length == canonical.Length + 1 && raw[^1] == (byte)'\n' && raw.AsSpan(0, canonical.Length).SequenceEqual(canonical);
    }
    private static string RequiredString(JsonElement obj, string name, int max) =>
        obj.GetProperty(name).ValueKind == JsonValueKind.String && obj.GetProperty(name).GetString() is { Length: > 0 } value && value.Length <= max
            ? value : throw new InvalidDataException("Missing or oversized field " + name + ".");
    private static string RequiredSha(JsonElement obj, string name)
    {
        string value = RequiredString(obj, name, 64);
        if (!IsSha(value)) throw new InvalidDataException("Malformed SHA-256 field " + name + ".");
        return value.ToLowerInvariant();
    }
    private static void RequireObjectFields(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.EnumerateObject().Select(p => p.Name)
                .SequenceEqual(names.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Capture index has unknown, missing, duplicate, or noncanonical fields.");
    }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool IsSha(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool IsAbsoluteObservedPath(string value) =>
        value.IndexOfAny(['\r', '\n', '\0']) < 0 &&
        (Path.IsPathFullyQualified(value) ||
         value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/' ||
         value.StartsWith("\\\\", StringComparison.Ordinal));
    private static bool FixedEquals(string left, string right) =>
        left.Length == right.Length && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(left.ToLowerInvariant()),
            System.Text.Encoding.ASCII.GetBytes(right.ToLowerInvariant()));
}
