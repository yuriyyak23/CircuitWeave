// SPDX-License-Identifier: MIT
// EXT-04: bounded source-set admission shared by read-only slang/Verible adapters.
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Backend.Circt.External;

/// <summary>A local refusal; caller must not downgrade this to a successful HDL observation.</summary>
public sealed class HdlAnalysisRefusalException(string code, string reason)
    : InvalidOperationException(code + ": " + reason)
{
    public string Code { get; } = code;
}

/// <summary>
/// Frozen, hash-checked source closure in a pre-created, trusted snapshot.
/// A pinned digest is not a filesystem sandbox; operator must protect the snapshot against writes.
/// </summary>
public sealed class HdlSourceSnapshot
{
    private const int MaxFiles = 128;
    private const int MaxRoots = 16;
    private const int MaxDefines = 64;
    private const int MaxSourceBytes = 8 * 1024 * 1024;
    private const int MaxAggregateBytes = 32 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex Identifier = new(
        @"\A[A-Za-z_][A-Za-z_0-9$]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex Include = new(
        "^`include[ \\t]+\"(?<file>[A-Za-z0-9_./-]+)\"[ \\t]*$",
        RegexOptions.CultureInvariant);

    private readonly IReadOnlyDictionary<string, string> _sha;
    private readonly IReadOnlyDictionary<string, string> _texts;

    public HdlAnalysisInput Input { get; }
    public string Root => Input.SnapshotRoot;
    public IReadOnlyDictionary<string, string> Texts => _texts;

    private HdlSourceSnapshot(HdlAnalysisInput input,
        IReadOnlyDictionary<string, string> hashes, IReadOnlyDictionary<string, string> texts)
    {
        Input = input;
        _sha = hashes;
        _texts = texts;
    }

    public static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string Sha256(string text) => Sha256(Encoding.UTF8.GetBytes(text));

    public static string ManifestDigest(HdlAnalysisInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.SourceFiles is null || input.IncludeRoots is null ||
            input.Defines is null || input.SourceSha256 is null ||
            input.SourceFiles.Count is < 1 or > MaxFiles ||
            input.IncludeRoots.Count > MaxRoots ||
            input.Defines.Count > MaxDefines ||
            input.SourceSha256.Count is < 1 or > MaxFiles ||
            !Identifier.IsMatch(input.TopModule ?? ""))
            throw Refuse("CW-HDL-INPUT", "Invalid HDL source-set shape or top identifier.");

        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string source in input.SourceFiles)
            if (!ValidPath(source) || !seen.Add(source))
                throw Refuse("CW-HDL-PATH", "Duplicate or unsafe source path.");
        seen.Clear();
        foreach (string root in input.IncludeRoots)
            if (!ValidPath(root) || !seen.Add(root))
                throw Refuse("CW-HDL-PATH", "Duplicate or unsafe include root.");
        foreach ((string? key, string? value) in input.Defines)
            if (!Identifier.IsMatch(key) || value is null || value.Length > 128 ||
                value.Any(c => c < ' ' || c > '~') ||
                value.Contains("\"", StringComparison.Ordinal) ||
                value.Contains('`'))
                throw Refuse("CW-HDL-DEFINE", "Unsafe macro name/value.");
        foreach ((string? file, string? digest) in input.SourceSha256)
            if (!ValidPath(file) || !ValidHash(digest))
                throw Refuse("CW-HDL-PIN", "Invalid source path/hash.");
        foreach (string source in input.SourceFiles)
            if (!input.SourceSha256.ContainsKey(source))
                throw Refuse("CW-HDL-PIN", "Primary HDL source is not pinned.");

        // A versioned, length-framed canonical manifest over paths, ordered units, macros and pins.
        StringBuilder sb = new StringBuilder("cw-ext04-source-set/v1\n");
        static void Part(StringBuilder target, string value) =>
            target.Append(value.Length).Append(':').Append(value).Append('\n');
        Part(sb, input.TopModule);
        foreach (string p in input.SourceFiles) Part(sb, "src:" + p);
        foreach (string p in input.IncludeRoots) Part(sb, "inc:" + p);
        foreach (KeyValuePair<string, string> p in input.Defines.OrderBy(e => e.Key, StringComparer.Ordinal))
            Part(sb, "def:" + p.Key + "=" + p.Value);
        foreach (KeyValuePair<string, string> p in input.SourceSha256.OrderBy(e => e.Key, StringComparer.Ordinal))
            Part(sb, "sha:" + p.Key + "=" + p.Value);
        return Sha256(sb.ToString());
    }

    public static HdlSourceSnapshot Capture(HdlAnalysisInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        HdlAnalysisInput copy = input with
        {
            // ReadOnly* wrappers are essential: Input and Texts are publicly exposed.
            // An array/dictionary exposed via IReadOnly* can otherwise be downcast and
            // mutated AFTER manifest validation, changing what gets sent to the tool.
            SourceFiles = Array.AsReadOnly(input.SourceFiles?.ToArray() ?? []),
            IncludeRoots = Array.AsReadOnly(input.IncludeRoots?.ToArray() ?? []),
            Defines = new ReadOnlyDictionary<string, string>(
                input.Defines is null ? new Dictionary<string, string>(StringComparer.Ordinal) :
                input.Defines.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal)),
            SourceSha256 = new ReadOnlyDictionary<string, string>(
                input.SourceSha256 is null ? new Dictionary<string, string>(StringComparer.Ordinal) :
                input.SourceSha256.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal))
        };
        if (!ValidHash(copy.SourceSetDigest) ||
            !string.Equals(ManifestDigest(copy), copy.SourceSetDigest, StringComparison.Ordinal))
            throw Refuse("CW-HDL-STALE", "Source-set manifest digest mismatch.");
        if (string.IsNullOrWhiteSpace(copy.SnapshotRoot) ||
            !Path.IsPathFullyQualified(copy.SnapshotRoot) ||
            !string.Equals(copy.SnapshotRoot, Path.GetFullPath(copy.SnapshotRoot),
                StringComparison.Ordinal))
            throw Refuse("CW-HDL-ROOT", "Snapshot root must be canonical and absolute.");
        RequireNoSymlink(copy.SnapshotRoot, isDirectory: true);

        Dictionary<string, string> texts = new Dictionary<string, string>(StringComparer.Ordinal);
        long total = 0;
        foreach ((string? path, string? sha) in copy.SourceSha256)
        {
            string full = Absolute(copy.SnapshotRoot, path);
            RequireNoSymlink(full, isDirectory: false);
            // FileInfo.Length followed by File.ReadAllBytes is an unbounded
            // TOCTOU allocation if a file grows after stat. Bound the read itself.
            byte[] bytes = ReadBoundedFile(full);
            total += bytes.Length;
            if (total > MaxAggregateBytes)
                throw Refuse("CW-HDL-SIZE", "Source-set aggregate byte budget exceeded.");
            if (!string.Equals(Sha256(bytes), sha, StringComparison.Ordinal))
                throw Refuse("CW-HDL-STALE", "Pinned source bytes changed: " + path);
            try
            {
                string text = StrictUtf8.GetString(bytes);
                if (text.Contains('\0'))
                    throw Refuse("CW-HDL-INPUT", "NUL in source file.");
                texts.Add(path, text);
            }
            catch (DecoderFallbackException)
            {
                throw Refuse("CW-HDL-INPUT", "Source must be valid UTF-8.");
            }
        }
        foreach (string root in copy.IncludeRoots)
            RequireNoSymlink(Absolute(copy.SnapshotRoot, root), isDirectory: true);

        // Narrow, intentionally conservative preprocessor admission. No runtime macro-computed
        // includes, absolute/parent traversal, virtual filenames or unpinned include resolution.
        foreach ((string? source, string? text) in texts)
        {
            bool inBlockComment = false;
            foreach (string rawLine in text.Split('\n'))
            {
                // Comments cannot introduce a preprocessor include or virtual source
                // location. Keep quoted include operands, but ignore actual comments.
                string line = WithoutComments(rawLine, ref inBlockComment).Trim();
                if (line.Contains("`line", StringComparison.Ordinal))
                    throw Refuse("CW-HDL-DIRECTIVE", "Virtual line/file mappings are refused.");
                if (!line.Contains("`include", StringComparison.Ordinal)) continue;
                Match match = Include.Match(line);
                if (!match.Success)
                    throw Refuse("CW-HDL-INCLUDE", "Only literal full-line quoted includes are permitted.");
                string relativeInclude = match.Groups["file"].Value;
                if (!ValidPath(relativeInclude))
                    throw Refuse("CW-HDL-INCLUDE", "Unsafe include path.");
                string[] matches = copy.IncludeRoots
                    .Select(root => root + "/" + relativeInclude)
                    .Where(texts.ContainsKey).ToArray();
                if (matches.Length != 1)
                    throw Refuse("CW-HDL-INCLUDE", "Unpinned or ambiguous include in " + source);
            }
        }
        // Never leak mutable source text / pin dictionaries from a validated snapshot.
        return new HdlSourceSnapshot(copy, copy.SourceSha256,
            new ReadOnlyDictionary<string, string>(texts));
    }

    public void AssertUnchanged()
    {
        foreach ((string? relative, string? sha) in _sha)
        {
            string path = Absolute(Root, relative);
            RequireNoSymlink(path, isDirectory: false);
            string actual = Sha256(ReadBoundedFile(path));
            if (!string.Equals(actual, sha, StringComparison.Ordinal))
                throw Refuse("CW-HDL-STALE", "Source changed during HDL tool invocation.");
        }
    }

    public string Absolute(string relative) => Absolute(Root, relative);

    public string NormalizeReportedFile(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) throw Refuse("CW-HDL-MAP", "Empty tool filename.");
        string absolute;
        try
        {
            absolute = Path.GetFullPath(Path.IsPathFullyQualified(raw) ?
                raw : Path.Combine(Root, raw));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw Refuse("CW-HDL-MAP", "Malformed diagnostic filename.");
        }
        string relative = Path.GetRelativePath(Root, absolute).Replace('\\', '/');
        if (!ValidPath(relative) || !_sha.ContainsKey(relative))
            throw Refuse("CW-HDL-MAP", "Tool referenced a file outside pinned closure.");
        return relative;
    }

    public string HashOf(string relative) => _sha[relative];

    /// <summary>Reject invented/stale line and byte-column coordinates.</summary>
    public void RequireLocationInSource(string relative, int line, int column)
    {
        string[] lines = _texts[relative].Split('\n');
        if (line > lines.Length || column >
            Encoding.UTF8.GetByteCount(lines[line - 1].TrimEnd('\r')) + 1)
            throw Refuse("CW-HDL-MAP", "Diagnostic coordinates exceed the pinned source file.");
    }

    public static bool ValidHash(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static bool ValidPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 240 ||
            path.StartsWith('/') || path.Contains('\\') || path.Contains(':'))
            return false;
        string[] components = path.Split('/');
        return components.All(part =>
            part.Length > 0 && part != "." && part != ".." &&
            part.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
                or >= '0' and <= '9' or '_' or '-' or '.'));
    }

    // This is only a bounded comment scanner for the include-admission gate,
    // NOT a SystemVerilog parser or general macro expansion interpreter.
    private static string WithoutComments(string line, ref bool inBlock)
    {
        StringBuilder output = new StringBuilder(line.Length);
        bool inQuote = false;
        bool escaped = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            char next = i + 1 < line.Length ? line[i + 1] : '\0';
            if (inBlock)
            {
                if (ch == '*' && next == '/')
                {
                    inBlock = false;
                    i++;
                }
                continue;
            }
            if (inQuote)
            {
                output.Append(ch);
                if (escaped) escaped = false;
                else if (ch == '\\') escaped = true;
                else if (ch == '"') inQuote = false;
                continue;
            }
            if (ch == '/' && next == '/') break;
            if (ch == '/' && next == '*')
            {
                inBlock = true;
                i++;
                continue;
            }
            output.Append(ch);
            if (ch == '"') inQuote = true;
        }
        return output.ToString();
    }

    private static byte[] ReadBoundedFile(string full)
    {
        using FileStream stream = new FileStream(full, FileMode.Open, FileAccess.Read,
            FileShare.Read, 81_920, FileOptions.SequentialScan);
        if (stream.Length > MaxSourceBytes)
            throw Refuse("CW-HDL-SIZE", "Pinned input file exceeds byte budget.");
        using MemoryStream buffer = new MemoryStream((int)Math.Min(stream.Length, MaxSourceBytes));
        byte[] chunk = new byte[81_920];
        int read;
        while ((read = stream.Read(chunk)) != 0)
        {
            if (buffer.Length + read > MaxSourceBytes)
                throw Refuse("CW-HDL-SIZE", "Pinned input grew beyond byte budget during read.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static string Absolute(string root, string relative)
    {
        if (!ValidPath(relative)) throw Refuse("CW-HDL-PATH", "Invalid relative path.");
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) +
            Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw Refuse("CW-HDL-PATH", "Path escapes pinned root.");
        return full;
    }

    private static void RequireNoSymlink(string path, bool isDirectory)
    {
        if (isDirectory && !Directory.Exists(path) ||
            !isDirectory && !File.Exists(path))
            throw Refuse("CW-HDL-PATH", "Pinned file/directory unavailable.");
        string current = path;
        while (!string.IsNullOrEmpty(current))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw Refuse("CW-HDL-PATH", "Symlinks/reparse points forbidden in input paths.");
            current = Path.GetDirectoryName(current) ?? "";
        }
    }

    internal static HdlAnalysisRefusalException Refuse(string code, string reason) => new(code, reason);
}

/// <summary>Only a registered ToolBridge executes; all provider callers must pass explicit approval.</summary>
internal static class HdlToolProtocol
{
    public static void RequireApproval(bool approved)
    {
        if (!approved) throw HdlSourceSnapshot.Refuse("CW-HDL-APPROVAL",
            "Native HDL tool invocation requires explicit host/user approval.");
    }

    public static async Task<ToolInvocationResult> VersionAsync(
        IHardwareToolBridge bridge, HdlToolPin pin, string root, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pin.ToolId) || !HdlSourceSnapshot.ValidHash(pin.ExecutableSha256) ||
            string.IsNullOrWhiteSpace(pin.ExactVersionStdout) || pin.ExactVersionStdout.Length > 4096)
            throw HdlSourceSnapshot.Refuse("CW-HDL-TOOLPIN", "Missing binary SHA-256 or exact --version output pin.");
        ToolInvocationResult result = await InvokeAsync(bridge, pin,
            ["--version"], root, 4096, ct).ConfigureAwait(false);
        if (result.ExitCode != 0 ||
            !string.Equals(result.StandardOutput, pin.ExactVersionStdout,
                StringComparison.Ordinal))
            throw HdlSourceSnapshot.Refuse("CW-HDL-VERSION", "Native tool version output differs from approved pin.");
        return result;
    }

    public static async Task<ToolInvocationResult> InvokeAsync(
        IHardwareToolBridge bridge, HdlToolPin pin, IReadOnlyList<string> argv,
        string root, int maxOutput, CancellationToken ct)
    {
        ToolInvocationResult result = await bridge.InvokeAsync(
            new ToolInvocation(pin.ToolId, argv, root, TimeSpan.FromSeconds(45), maxOutput),
            ct).ConfigureAwait(false);
        if (!string.Equals(result.ToolId, pin.ToolId, StringComparison.Ordinal) ||
            !string.Equals(result.ExecutableSha256, pin.ExecutableSha256, StringComparison.Ordinal) ||
            result.OutputTruncated || result.StandardOutput is null || result.StandardError is null ||
            result.StandardOutput.Length > maxOutput || result.StandardError.Length > maxOutput)
            throw HdlSourceSnapshot.Refuse("CW-HDL-TOOLPIN", "Tool identity or bounded output check failed.");

        // A successful raw observation is not allowed without a correlatable audit.
        // Audit.InputSha256 is the existing ToolBridge invocation fingerprint;
        // never substitute the source set digest or a native exit code for it.
        ToolAuditRecord? audit = result.Audit;
        if (audit is null || !HdlSourceSnapshot.ValidHash(audit.InputSha256) ||
            !string.Equals(audit.ToolId, pin.ToolId, StringComparison.Ordinal) ||
            !string.Equals(audit.ExecutableSha256, result.ExecutableSha256, StringComparison.Ordinal) ||
            audit.StdoutSha256 != HdlSourceSnapshot.Sha256(result.StandardOutput) ||
            audit.StderrSha256 != HdlSourceSnapshot.Sha256(result.StandardError) ||
            audit.ExitCode != result.ExitCode ||
            audit.DiagnosticCode != (result.ExitCode == 0 ?
                ToolBridgeDiagnosticCodes.Success : ToolBridgeDiagnosticCodes.NonzeroExit) ||
            audit.OutputTruncated != result.OutputTruncated)
            throw HdlSourceSnapshot.Refuse("CW-HDL-AUDIT", "ToolBridge audit is missing or inconsistent.");
        return result;
    }

    public static (string? File, int? Line, int? Column) Location(
        HdlSourceSnapshot snapshot, string? location)
    {
        if (location is null) return (null, null, null);
        int end = location.LastIndexOf(':');
        int prev = end <= 0 ? -1 : location.LastIndexOf(':', end - 1);
        if (prev <= 0 || !int.TryParse(location.AsSpan(prev + 1, end - prev - 1),
                out int line) || !int.TryParse(location.AsSpan(end + 1), out int col) ||
            line < 1 || col < 1)
            throw HdlSourceSnapshot.Refuse("CW-HDL-MAP", "Malformed tool diagnostic location.");
        string relative = snapshot.NormalizeReportedFile(location[..prev]);
        snapshot.RequireLocationInSource(relative, line, col);
        return (relative, line, col);
    }
}
