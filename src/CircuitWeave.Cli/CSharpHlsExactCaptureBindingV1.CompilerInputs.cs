using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsExactCaptureBindingV1
{
    private static void CheckCompilerInputs(JsonElement inputs, JsonElement start, JsonElement result,
        string[] argv, Launch launch, byte[] capture, byte[] response, KernelReplay kernel,
        Func<string, long, bool> requireBytes)
    {
        static InvalidDataException Invalid(string field) => new("CWHLS3011: inconsistent compiler inventory: " + field);
        static string Text(JsonElement row, string key) => row.GetProperty(key).GetString() ?? throw Invalid(key);
        static long Number(JsonElement row, string key) => row.GetProperty(key).GetInt64();
        const int MiB = 1024 * 1024;
        string cwd = Text(start, "workingDirectory");
        string original = Text(start, "responseFilePath");
        if (!Path.IsPathFullyQualified(cwd) || !Path.IsPathFullyQualified(original) ||
            cwd != Text(start, "childWorkingDirectory") || argv.Length != Number(start, "argumentCount") ||
            !argv.SequenceEqual(start.GetProperty("arguments").EnumerateArray().Select(a => a.GetString())) ||
            argv.Count(a => a.StartsWith('@')) != 1 ||
            !argv.Any(a => a.Equals("/noconfig", StringComparison.OrdinalIgnoreCase) ||
                a.Equals("-noconfig", StringComparison.OrdinalIgnoreCase)) ||
            !string.Equals(Path.GetFullPath(argv.Single(a => a.StartsWith('@'))[1..], cwd), original,
                StringComparison.OrdinalIgnoreCase) || inputs.GetArrayLength() is < 2 or > 256)
            throw Invalid("launch");
        // Same UTF-16 command line as WindowsAppContainerV1.CommandLine.
        StringBuilder command = new();
        foreach (string value in argv.Prepend(Text(start, "targetExecutablePath")))
        {
            if (command.Length != 0) command.Append(' ');
            command.Append('"');
            int slashes = 0;
            foreach (char ch in value)
            {
                if (ch == '\\') { slashes++; continue; }
                command.Append('\\', ch == '"' ? 2 * slashes + 1 : slashes).Append(ch);
                slashes = 0;
            }
            command.Append('\\', 2 * slashes).Append('"');
            if (command.Length > 32766) throw Invalid("command size");
        }
        if (Convert.ToHexStringLower(SHA256.HashData(Encoding.Unicode.GetBytes(command.ToString()))) !=
            kernel.Processes[launch.ChildProcessKey].CommandLineSha256) throw Invalid("kernel command");
        string responsePath = Path.GetRelativePath(cwd, original).Replace('\\', '/');
        if (Path.IsPathRooted(responsePath) || responsePath.StartsWith("../", StringComparison.Ordinal))
        {
            string copy = Text(start, "responseCopyPath");
            if (!Path.IsPathFullyQualified(copy) || Path.GetFullPath(copy) != copy || Path.GetFullPath(original) != original ||
                !string.Equals(Path.GetDirectoryName(original), Path.GetDirectoryName(copy), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(original, copy, StringComparison.OrdinalIgnoreCase)) throw Invalid("external response");
            responsePath = "external-response/" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(original))) + ".rsp";
        }

        Dictionary<string, (string Kind, string Sha, long Length)> inventory = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, long> reads = new(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        bool responseFound = false;
        foreach (JsonElement row in inputs.EnumerateArray())
        {
            string path = Text(row, "relativePath").Replace('\\', '/');
            string kind = Text(row, "kind"), sha = Text(row, "sha256");
            long length = Number(row, "byteLength");
            if (!IsPortableArtifactPath(path) || path.Length > 4096 ||
                !inventory.TryAdd(path, (kind, sha, length)) || length is < 1 or > 64 * MiB ||
                (total += length) > 128 * MiB || Text(row, "beforeSha256") != sha || Text(row, "afterSha256") != sha ||
                Number(row, "beforeByteLength") != length || Number(row, "afterByteLength") != length ||
                Number(row, "beforeLastWriteFileTimeUtc") <= 0 ||
                Number(row, "beforeLastWriteFileTimeUtc") != Number(row, "afterLastWriteFileTimeUtc"))
                throw Invalid("file identity");
            long offset = 0;
            JsonElement ranges = row.GetProperty("readRanges");
            if (ranges.GetArrayLength() is < 1 or > 65536) throw Invalid("range count");
            foreach (JsonElement range in ranges.EnumerateArray())
            {
                long bytes = Number(range, "byteLength");
                if (Number(range, "offset") != offset || bytes <= 0 || bytes > length - offset) throw Invalid("range");
                offset += bytes;
            }
            if (offset != length || !reads.TryAdd(kind == "responseFile" ? original : Path.GetFullPath(path, cwd), length))
                throw Invalid("read coverage");
            if (kind == "responseFile")
            {
                if (responseFound || path != responsePath || sha != launch.ResponseSha256 || length != response.Length) throw Invalid("response");
                responseFound = true;
            }
            else if (!requireBytes(sha, length)) throw Invalid("retained bytes");
        }
        if (!responseFound) throw Invalid("missing response");
        var coverage = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (KernelCompletion read in kernel.Files.Where(f => f.Request.Key == launch.ChildProcessKey &&
            f.Request.Operation == "Read" && f.Status == 0 && f.Information > 0 && reads.ContainsKey(f.Request.Path))
            .OrderBy(f => f.Request.Offset))
        {
            string path = read.Request.Path;
            long offset = read.Request.Offset, prefix = coverage.GetValueOrDefault(path);
            if (offset < 0 || offset > prefix || read.Information > (ulong)(reads[path] - offset))
                throw Invalid("ETW read extent");
            coverage[path] = Math.Max(prefix, offset + (long)read.Information);
        }
        if (reads.Any(pair => coverage.GetValueOrDefault(pair.Key) != pair.Value)) throw Invalid("ETW child coverage");

        string text = new UTF8Encoding(false, true).GetString(response).TrimStart('\uFEFF');
        if (text.Contains('\0') || text.Contains("\\\"", StringComparison.Ordinal) ||
            text.Split(['\r', '\n']).Any(line => line.TrimStart().StartsWith('#'))) throw Invalid("response syntax");
        string[] expanded = CommandLineParser.SplitCommandLineIntoArguments(text, removeHashComments: true)
            .Take(8193).Select(a => a.Replace("\"", "")).ToArray();
        if (expanded.Length + argv.Length - 1 > 8192 || expanded.Any(a => a.StartsWith('@'))) throw Invalid("nested response");
        JsonElement leases = result.GetProperty("leasedResponseInputs");
        int index = 0;
        List<(string Kind, string Path, string Sha, long Length)> direct = [];
        foreach (string argument in argv.SelectMany(a => a.StartsWith('@') ? expanded : new[] { a }))
        {
            string kind = "source", value = argument;
            if (argument.StartsWith('/') || argument.StartsWith('-'))
            {
                int colon = argument.IndexOf(':');
                string option = argument[1..(colon < 0 ? argument.Length : colon)].ToLowerInvariant();
                kind = option switch
                {
                    "r" or "reference" => "metadataReference",
                    "a" or "analyzer" => "analyzer",
                    "additionalfile" => "additionalFile",
                    "analyzerconfig" => "analyzerConfig",
                    "embed" => "embeddedFile",
                    "noconfig" or "nologo" or "nostdlib" or "nostdlib+" or "unsafe-" or "checked-" or
                    "d" or "define" or "t" or "target" or "langversion" or "nullable" or "nullable+" or "nullable-" or
                    "out" or "refout" or "doc" or "pdb" or "generatedfilesout" or "warn" or "w" or "nowarn" or
                    "warnaserror" or "warnaserror+" or "warnaserror-" or "debug" or "debug+" or "debug-" or
                    "optimize" or "optimize+" or "optimize-" or "deterministic" or "deterministic+" or "utf8output" or
                    "fullpaths" or "errorreport" or "filealign" or "highentropyva" or "highentropyva+" or
                    "highentropyva-" or "reportanalyzer" or "preferreduilang" or "platform" => "",
                    _ => throw Invalid("unsupported switch")
                };
                if (kind == "") continue;
                if (colon < 0) throw Invalid("implicit input");
                value = argument[(colon + 1)..];
            }
            if (string.IsNullOrWhiteSpace(value) || value.IndexOfAny([';', ',', '*', '?', '"', '\0']) >= 0 ||
                kind == "metadataReference" && value.Contains('=') || index >= leases.GetArrayLength())
                throw Invalid("operand");
            string full = Path.GetFullPath(value, cwd);
            string relative = Path.GetRelativePath(cwd, full).Replace('\\', '/');
            JsonElement lease = leases[index++];
            if (!inventory.Remove(relative, out var item) || item.Kind != kind ||
                Text(lease, "Kind") != kind || Text(lease, "RelativePath") != relative ||
                Text(lease, "Sha256") != item.Sha || Number(lease, "Bytes") != item.Length)
                throw Invalid("leased operand");
            direct.Add((kind, full, item.Sha, item.Length));
        }
        if (index != leases.GetArrayLength() || inventory.Values.Any(i => i.Kind is not ("responseFile" or "analyzerDependency")))
            throw Invalid("unassigned input");
        using var document = JsonDocument.Parse(capture, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 48 });
        JsonElement root = document.RootElement;
        if (Text(root, "schema") != "circuitweave.8080-csc-input-capture/v1") throw Invalid("capture schema");
        foreach (var (kind, property) in new[] { ("source", "sourceInputs"), ("metadataReference", "metadataReferences"), ("analyzer", "analyzers") })
        {
            JsonElement rows = root.GetProperty(property);
            int ordinal = 0;
            foreach (var item in direct.Where(i => i.Kind == kind))
            {
                if (ordinal >= rows.GetArrayLength()) throw Invalid(property);
                JsonElement row = rows[ordinal++];
                if (!string.Equals(Text(row, "Path"), item.Path, StringComparison.OrdinalIgnoreCase) ||
                    Text(row, "Sha256") != item.Sha || Number(row, "bytes") != item.Length) throw Invalid(property);
            }
            if (ordinal != rows.GetArrayLength()) throw Invalid(property);
        }
    }
}
