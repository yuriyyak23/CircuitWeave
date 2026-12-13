using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.R0Receipt;

public static class R0ReceiptPolicy
{
    private static readonly JsonSerializerOptions CanonicalRowsJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public sealed record WorkflowRow(string Name, string[]? PushBranches, string Sha256);

    public static IReadOnlyList<WorkflowRow> AuditWorkflows(string root)
    {
        string workflows = Path.Combine(Path.GetFullPath(root), ".github", "workflows");
        string[] paths = Directory.Exists(workflows)
            ? Directory.GetFiles(workflows, "*.yml").Order(StringComparer.Ordinal).ToArray()
            : [];
        if (paths.Length == 0) throw new InvalidDataException("missing workflows");
        var rows = new List<WorkflowRow>();
        foreach (string path in paths)
        {
            byte[] bytes = File.ReadAllBytes(path);
            string content = new UTF8Encoding(false, true).GetString(bytes);
            string name = Path.GetFileName(path);
            string[]? branches = PushBranches(name, content);
            if (branches is not null && (!branches.Contains("master", StringComparer.Ordinal) ||
                branches.Contains("main", StringComparer.Ordinal) ||
                branches.Any(x => x.StartsWith("feat/", StringComparison.Ordinal) ||
                    x.StartsWith("fix/", StringComparison.Ordinal))))
                throw new InvalidDataException($"{name}: push must include master, not main/feature-only: [{string.Join(", ", branches)}]");
            AuditJobs(name, content);
            rows.Add(new(name, branches, Hash(bytes)));
        }
        string[] names = rows.Select(x => x.Name).ToArray();
        if (!names.Contains("net11-scaffold.yml", StringComparer.Ordinal) ||
            !names.Contains("cw-int-01-baseline.yml", StringComparer.Ordinal))
            throw new InvalidDataException("mandatory R0 workflow missing");
        return rows;
    }

    public static void ValidateStepRecord(JsonElement record)
    {
        if (record.ValueKind != JsonValueKind.Object) throw new InvalidDataException("step record must be an object");
        string? status = OptionalString(record, "status");
        if (status == "Passed")
        {
            int executed = OptionalInt(record, "stepsExecuted");
            if (executed < 1 || !record.TryGetProperty("commands", out JsonElement commands) ||
                commands.ValueKind != JsonValueKind.Array || commands.GetArrayLength() == 0 ||
                commands.EnumerateArray().Any(c => c.ValueKind != JsonValueKind.Object ||
                    !c.TryGetProperty("exitCode", out JsonElement exitCode) ||
                    exitCode.ValueKind != JsonValueKind.Number || !exitCode.TryGetInt32(out int code) || code != 0))
                throw new InvalidDataException("false green: zero steps, missing commands or nonzero exit");
        }
        if (OptionalString(record, "nativeStatus") == "Passed" &&
            (!record.TryGetProperty("nativeExecutionReceipt", out JsonElement native) || !IsTruthy(native)))
            throw new InvalidDataException("false green: skipped native tool presented as Passed");
    }

    public static void EnsureWorkspace(string root, string? golden, string output)
    {
        string core = Path.GetFullPath(root), receipt = Path.GetFullPath(output);
        EnsureRealDirectory(core, "invalid or symlinked Core root");
        if (HasReparseComponent(receipt)) throw new InvalidDataException("report output must be outside source worktrees and not a symlink");
        if (Under(receipt, core) || golden is not null && Under(receipt, Path.GetFullPath(golden)))
            throw new InvalidDataException("report output must be outside source worktrees and not a symlink");
        if (golden is not null)
        {
            string goldenPath = Path.GetFullPath(golden);
            EnsureRealDirectory(goldenPath, "Golden root must be a separate non-symlink directory");
            if (Under(goldenPath, core) || Under(core, goldenPath))
                throw new InvalidDataException("Golden root must be a separate non-symlink directory");
        }
    }

    public static object SourceSnapshot(string? golden)
    {
        if (golden is null) return new { status = "NotRun", reason = "Golden checkout not provided; no source-integrity claim" };
        string root = Path.GetFullPath(golden);
        var all = new List<string[]>();
        var sources = new List<string[]>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count != 0)
        {
            string directory = pending.Pop();
            foreach (string child in Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal))
            {
                if (Path.GetFileName(child) == ".git") continue;
                if (IsReparse(child)) throw new InvalidDataException("Golden source directory symlink refused");
                pending.Push(child);
            }
            foreach (string path in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
            {
                if (IsReparse(path)) throw new InvalidDataException("Golden file symlink refused");
                string relative = Path.GetRelativePath(root, path);
                string rel = relative.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
                string[] row = [rel, Hash(File.ReadAllBytes(path))];
                all.Add(row);
                if (Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase)) sources.Add(row);
            }
        }
        all.Sort((a, b) => StringComparer.Ordinal.Compare(a[0], b[0]));
        sources.Sort((a, b) => StringComparer.Ordinal.Compare(a[0], b[0]));
        if (sources.Count == 0) throw new InvalidDataException("Golden checkout contains no C# source files");
        byte[] sourceBytes = JsonSerializer.SerializeToUtf8Bytes(sources, CanonicalRowsJson);
        byte[] allBytes = JsonSerializer.SerializeToUtf8Bytes(all, CanonicalRowsJson);
        var fileHashes = sources.ToDictionary(x => x[0], x => x[1], StringComparer.Ordinal);
        return new { status = "Observed", fileCount = sources.Count, treeSha256 = Hash(sourceBytes), fileHashes,
            worktreeFileCount = all.Count, worktreeSha256 = Hash(allBytes) };
    }

    public static string[] CheckEvaluatedRefs(string root, ReadOnlyMemory<byte> raw)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(raw); }
        catch (JsonException ex) { throw new InvalidDataException("MSBuild did not return a strict JSON ProjectReference inventory", ex); }
        using (document)
        {
            JsonElement payload = document.RootElement;
            if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("Items", out JsonElement items) ||
                items.ValueKind != JsonValueKind.Object || !items.TryGetProperty("ProjectReference", out JsonElement refs) ||
                refs.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("missing MSBuild Items.ProjectReference array");
            string cliDirectory = Path.Combine(Path.GetFullPath(root), "src", "CircuitWeave.Cli");
            var invalid = new List<string>();
            foreach (JsonElement item in refs.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("Identity", out JsonElement identityElement) ||
                    identityElement.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("malformed ProjectReference item");
                string identity = identityElement.GetString()!;
                if (string.IsNullOrWhiteSpace(identity) || identity.Contains("$(", StringComparison.Ordinal) ||
                    identity.Contains('*') || identity.Contains('?')) throw new InvalidDataException("unexpanded or ambiguous ProjectReference identity");
                string path = Path.GetFullPath(Path.Combine(cliDirectory, identity.Replace('\\', Path.DirectorySeparatorChar)));
                if (HasReparseComponent(path)) invalid.Add("symlinked ProjectReference: " + identity);
                else if (!Under(path, Path.GetFullPath(root)) || !File.Exists(path)) invalid.Add(identity);
            }
            return invalid.ToArray();
        }
    }

    private static string[]? PushBranches(string name, string content)
    {
        string[] lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int on = Array.FindIndex(lines, x => x == "on:");
        if (on < 0) throw new InvalidDataException("workflow missing on:");
        var section = new List<string>();
        for (int i = on + 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.Length > 0 && line[0] != ' ' && line[0] != '#') break;
            section.Add(line);
        }
        int start = section.FindIndex(x => Regex.IsMatch(x, "^  push:\\s*$", RegexOptions.CultureInvariant));
        if (start < 0) return null;
        var block = new List<string>();
        for (int i = start + 1; i < section.Count; i++)
        {
            if (Regex.IsMatch(section[i], "^  [a-z_]+:", RegexOptions.CultureInvariant)) break;
            block.Add(section[i]);
        }
        Match inline = Regex.Match(string.Join('\n', block), "^    branches:\\s*\\[([^]]+)\\]", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        if (inline.Success) return inline.Groups[1].Value.Split(',').Select(Unquote).ToArray();
        int index = block.FindIndex(x => Regex.IsMatch(x, "^    branches:\\s*$", RegexOptions.CultureInvariant));
        if (index < 0) throw new InvalidDataException("push without explicit branch allowlist");
        return block.Skip(index + 1).Select(x => Regex.Match(x, "^      -\\s+(.+?)\\s*$"))
            .Where(x => x.Success).Select(x => Unquote(x.Groups[1].Value)).ToArray();
    }

    private static void AuditJobs(string name, string content)
    {
        Match header = Regex.Match(content, "^jobs:[ \\t]*(?:#.*)?(?:\\r?\\n|$)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        if (!header.Success) throw new InvalidDataException($"{name}: workflow missing jobs:");
        string jobs = content[(header.Index + header.Length)..];
        MatchCollection matches = Regex.Matches(jobs,
            "^  ([\\w-]+):\\s*\\n(.*?)(?=^  [\\w-]+:\\s*\\n|\\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant);
        if (matches.Count == 0) throw new InvalidDataException($"{name}: workflow has no jobs");
        foreach (Match job in matches)
        {
            string block = job.Groups[2].Value;
            if (!Regex.IsMatch(block, "^    (steps:|uses:)", RegexOptions.Multiline | RegexOptions.CultureInvariant))
                throw new InvalidDataException($"{name}/{job.Groups[1].Value}: job without steps or reusable workflow");
            if (Regex.IsMatch(block, "^    steps:\\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant) &&
                !Regex.IsMatch(block, "^      - ", RegexOptions.Multiline | RegexOptions.CultureInvariant))
                throw new InvalidDataException($"{name}/{job.Groups[1].Value}: empty steps");
        }
    }

    private static int OptionalInt(JsonElement element, string property) => element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out JsonElement value) && value.TryGetInt32(out int result) ? result : 0;
    private static string? OptionalString(JsonElement element, string property) => element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static string Unquote(string value) => value.Trim().Trim('"', '\'');
    private static bool IsTruthy(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.False => false,
        JsonValueKind.String => !string.IsNullOrEmpty(value.GetString()),
        JsonValueKind.Number => value.TryGetDouble(out double number) && number != 0,
        _ => true
    };
    private static string Hash(ReadOnlySpan<byte> value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    private static bool IsReparse(string path) => File.Exists(path) || Directory.Exists(path)
        ? (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 : false;
    private static bool HasReparseComponent(string path)
    {
        string? current = Path.GetFullPath(path);
        while (current is not null)
        {
            if (IsReparse(current)) return true;
            current = Path.GetDirectoryName(current);
        }
        return false;
    }
    private static void EnsureRealDirectory(string path, string message)
    {
        if (!Directory.Exists(path) || HasReparseComponent(path)) throw new InvalidDataException(message);
    }
    private static bool Under(string path, string parent)
    {
        string fullPath = ResolveExistingPrefix(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string fullParent = ResolveExistingPrefix(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return StringComparer.OrdinalIgnoreCase.Equals(fullPath, fullParent) ||
            fullPath.StartsWith(fullParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveExistingPrefix(string path)
    {
        string full = Path.GetFullPath(path);
        string? current = full;
        var suffix = new Stack<string>();
        while (current is not null && !File.Exists(current) && !Directory.Exists(current))
        {
            string? name = Path.GetFileName(current);
            if (!string.IsNullOrEmpty(name)) suffix.Push(name);
            current = Path.GetDirectoryName(current);
        }
        string resolved = current is null ? full : Path.GetFullPath(current);
        while (suffix.Count != 0) resolved = Path.Combine(resolved, suffix.Pop());
        return resolved;
    }
}
