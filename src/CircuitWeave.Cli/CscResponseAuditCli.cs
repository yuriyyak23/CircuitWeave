using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

/// <summary>
/// Explicit candidate-only launcher for the isolated SDK Roslyn response audit.
/// All executable and input pins come from the caller; success never grants admission.
/// </summary>
internal static class CscResponseAuditCli
{
    private const string RequiredSdk = "11.0.100-rc.2.26504.105";
    private const string RequiredRuntime = "11.0.0-rc.2.26504.105";
    private const int MaxText = 1024 * 1024;
    private const int MaxExecutionManifest = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions ManifestJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                throw new InvalidDataException("CW-RSP01: Windows Csc response path semantics are required.");
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] required = ["--workspace", "--manifest", "--manifest-sha256", "--origin-map",
                "--origin-map-sha256", "--tool", "--tool-sha256", "--dotnet", "--dotnet-sha256",
                "--roslyn-sha256", "--csharp-sha256", "--execution-manifest",
                "--execution-manifest-sha256"];
            for (int i = 2; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) ||
                    !values.TryAdd(args[i], args[i + 1]) || string.IsNullOrWhiteSpace(args[i + 1]))
                    throw new InvalidDataException("CW-RSP01: unknown, empty, repeated or incomplete option.");
            }
            if (required.Any(key => !values.ContainsKey(key)))
                throw new InvalidDataException("CW-RSP01: all external tool and input pins are required.");
            foreach (string key in required.Where(key => key.EndsWith("sha256", StringComparison.Ordinal)))
                RequireSha(values[key], key);

            string workspace = Canonical(values["--workspace"], directory: true);
            string manifest = Canonical(values["--manifest"], directory: false);
            string mapping = Canonical(values["--origin-map"], directory: false);
            string tool = Canonical(values["--tool"], directory: false);
            string dotnet = Canonical(values["--dotnet"], directory: false);
            VerifyFile(tool, values["--tool-sha256"], 64 * 1024 * 1024);
            VerifyFile(dotnet, values["--dotnet-sha256"], 64 * 1024 * 1024);
            VerifyFile(manifest, values["--manifest-sha256"], 8 * 1024 * 1024);
            VerifyFile(mapping, values["--origin-map-sha256"], 8 * 1024 * 1024);
            string toolDirectory = Path.GetDirectoryName(tool)!;
            VerifyFile(Path.Combine(toolDirectory, "Microsoft.CodeAnalysis.dll"), values["--roslyn-sha256"], 32 * 1024 * 1024);
            VerifyFile(Path.Combine(toolDirectory, "Microsoft.CodeAnalysis.CSharp.dll"), values["--csharp-sha256"], 32 * 1024 * 1024);
            string hostRoot = Path.GetDirectoryName(dotnet)!;
            string runtimeDirectory = Path.Combine(hostRoot, "shared", "Microsoft.NETCore.App", RequiredRuntime);
            string hostFxrDirectory = Path.Combine(hostRoot, "host", "fxr", RequiredRuntime);
            if (!Directory.Exists(Path.Combine(hostRoot, "sdk", RequiredSdk)) ||
                !Directory.Exists(runtimeDirectory) || !Directory.Exists(hostFxrDirectory))
                throw new InvalidDataException("CW-RSP01: exact audited SDK and runtime must be installed beside the pinned host.");
            string executionManifest = Canonical(values["--execution-manifest"], directory: false);
            ExecutionBundle bundle = ReadExecutionBundle(executionManifest, values["--execution-manifest-sha256"]);
            VerifyExactDirectory(bundle.ToolFiles, toolDirectory, "tool");
            VerifyExactDirectory(bundle.RuntimeFiles.Where(f => f.Scope == "runtime").ToArray(), runtimeDirectory, "runtime");
            VerifyExactDirectory(bundle.RuntimeFiles.Where(f => f.Scope == "hostfxr").ToArray(), hostFxrDirectory, "hostfxr");
            if (bundle.DotnetSha256 != values["--dotnet-sha256"] ||
                bundle.SdkVersion != RequiredSdk || bundle.RuntimeVersion != RequiredRuntime)
                throw new InvalidDataException("CW-RSP01: execution bundle version or host pin differs.");
            VerifyToolRuntimeConfig(Path.Combine(toolDirectory, Path.GetFileNameWithoutExtension(tool) + ".runtimeconfig.json"));

            // These variables can inject managed/native code, alter dependency resolution, or
            // redirect profiling. Refuse inherited values before creating the child process.
            string[] prohibitedEnvironment = ["DOTNET_STARTUP_HOOKS", "DOTNET_ADDITIONAL_DEPS",
                "DOTNET_SHARED_STORE", "CORECLR_ENABLE_PROFILING", "CORECLR_PROFILER",
                "CORECLR_PROFILER_PATH", "CORECLR_PROFILER_PATH_32", "CORECLR_PROFILER_PATH_64",
                "COR_ENABLE_PROFILING", "COR_PROFILER", "COR_PROFILER_PATH"];
            foreach (string name in prohibitedEnvironment)
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
                    throw new InvalidDataException("CW-RSP01: process injection/profiling environment is set: " + name + ".");
            // CoreCLR also accepts runtime and profiler switches through COMPlus_*.
            // Unlike DOTNET_ these were not removed from the child environment, allowing
            // inherited COMPlus_Profiler/COMPlus_ProfilerPath to load caller-selected code.
            string[] inheritedComPlus = Environment.GetEnvironmentVariables().Keys
                .Cast<string>().Where(k => k.StartsWith("COMPlus_", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (inheritedComPlus.Length != 0)
                throw new InvalidDataException("CW-RSP01: process injection/runtime environment is set: " + inheritedComPlus[0] + ".");

            ProcessStartInfo start = new ProcessStartInfo(dotnet)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = toolDirectory
            };
            foreach (string name in start.Environment.Keys.Where(k => k.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ||
                         k.StartsWith("CORECLR_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("COR_", StringComparison.OrdinalIgnoreCase) ||
                         k.StartsWith("COMPlus_", StringComparison.OrdinalIgnoreCase)).ToArray())
                start.Environment.Remove(name);
            start.ArgumentList.Add(tool);
            foreach (string value in new[] { workspace, manifest, values["--manifest-sha256"], mapping,
                         values["--origin-map-sha256"], values["--roslyn-sha256"], values["--csharp-sha256"] })
                start.ArgumentList.Add(value);
            // The caller chooses a pinned host. These variables keep host selection tied to
            // the host's installation root; they do not attest that the runtime files are trusted.
            start.Environment["DOTNET_ROOT"] = hostRoot;
            start.Environment["DOTNET_ROOT_X64"] = hostRoot;
            start.Environment["DOTNET_ROLL_FORWARD"] = "Disable";
            start.Environment["DOTNET_ROLL_FORWARD_TO_PRERELEASE"] = "0";

            using Process process = new Process { StartInfo = start };
            if (!process.Start()) throw new InvalidOperationException("CW-RSP01: SDK audit process did not start.");
            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            Task<string> stdoutTask = ReadBoundedAsync(process.StandardOutput, timeout.Token);
            Task<string> stderrTask = ReadBoundedAsync(process.StandardError, timeout.Token);
            _ = stdoutTask.ContinueWith(task => KillIfRunning(process), CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            _ = stderrTask.ContinueWith(task => KillIfRunning(process), CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw new InvalidDataException("CW-RSP01: SDK response audit timed out or exceeded output budget.");
            }
            string stdout = await stdoutTask.ConfigureAwait(false);
            string stderr = await stderrTask.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                Console.Error.WriteLine("CW-RSP01: candidate preflight refused (exit " + process.ExitCode + ").");
                if (stderr.Length != 0) Console.Error.WriteLine(stderr);
                return 2;
            }
            using JsonDocument result = JsonDocument.Parse(stdout, new JsonDocumentOptions { MaxDepth = 16 });
            RequireStrictAuditResult(result.RootElement, values["--manifest-sha256"]);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.cli-csc-response-preflight/v1",
                status = "CandidateOnly",
                audit = result.RootElement,
                outputPaths = result.RootElement.GetProperty("OutputPaths").GetString(),
                executionCustody = "CallerApprovedExternalPinsRequired; SHA-256 equality does not itself authorize code execution.",
                trust = "Response and input byte inventory preflight only. PE/PDB mapped paths and generated directory/indexed-path containment are compared; generated-set completeness, generated byte lineage, ref-output mapping, Csc execution attestation, source admission, ownership, independent re-emit and RTL acceptance are not established."
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or JsonException or CryptographicException or
            System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine("CW-RSP01: fail-closed (" + ex.GetType().Name + "): " + ex.Message);
            return 2;
        }
    }

    private static string Canonical(string path, bool directory)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path)
            throw new InvalidDataException("CW-RSP01: canonical absolute path required.");
        for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
            if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("CW-RSP01: linked path refused.");
        if (directory != Directory.Exists(path)) throw new InvalidDataException("CW-RSP01: input kind mismatch.");
        return path;
    }

    private static void VerifyFile(string path, string expected, long limit) =>
        VerifyFile(path, expected, limit, "CW-RSP01: executable or input differs from external SHA-256.");

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        char[] buffer = new char[8192];
        StringBuilder result = new System.Text.StringBuilder();
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0) return result.ToString();
            if (result.Length + read > MaxText)
                throw new InvalidDataException("CW-RSP01: SDK audit output exceeded budget.");
            result.Append(buffer, 0, read);
        }
    }

    private static void KillIfRunning(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private static void RequireSha(string value, string option)
    {
        if (value.Length != 64 || value.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("CW-RSP01: lowercase SHA-256 required for " + option + ".");
    }

    private static ExecutionBundle ReadExecutionBundle(string path, string expectedSha)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > MaxExecutionManifest)
            throw new InvalidDataException("CW-RSP01: execution manifest exceeds byte budget.");
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || Convert.ToHexStringLower(SHA256.HashData(bytes)) != expectedSha)
            throw new InvalidDataException("CW-RSP01: execution manifest pin mismatch.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        RejectDuplicateFields(document.RootElement);
        ExecutionBundle bundle = JsonSerializer.Deserialize<ExecutionBundle>(bytes, ManifestJson)
            ?? throw new InvalidDataException("CW-RSP01: missing execution bundle manifest.");
        if (bundle.Schema != "circuitweave.csc-response-execution-bundle/v1" ||
            bundle.ToolFiles is not { Length: >= 4 and <= 128 } ||
            bundle.RuntimeFiles is not { Length: >= 8 and <= 512 } ||
            bundle.ToolFiles.Any(f => f is null || f.Scope != "tool") ||
            bundle.RuntimeFiles.Any(f => f is null || f.Scope is not ("runtime" or "hostfxr")) ||
            bundle.RuntimeFiles.Select(f => f.Scope).Distinct(StringComparer.Ordinal).Count() != 2 ||
            !bundle.ToolFiles.Concat(bundle.RuntimeFiles).All(f => f is not null &&
                !string.IsNullOrWhiteSpace(f.Name) && Path.GetFileName(f.Name) == f.Name &&
                f.Name is not ("." or "..") && f.Bytes is > 0 and <= 128L * 1024 * 1024 && IsSha(f.Sha256)) ||
            !IsSha(bundle.DotnetSha256))
            throw new InvalidDataException("CW-RSP01: malformed execution bundle manifest.");
        return bundle;
    }

    private static void VerifyExactDirectory(ExecutionFile[] expected, string directory, string scope)
    {
        if (expected.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != expected.Length)
            throw new InvalidDataException("CW-RSP01: duplicate execution file in " + scope + " pin.");
        string[] actual = Directory.GetFiles(directory, "*", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
        string[] names = expected.Select(f => f.Name).Order(StringComparer.Ordinal).ToArray();
        if (!actual.SequenceEqual(names, StringComparer.Ordinal))
            throw new InvalidDataException("CW-RSP01: execution bundle file set differs in " + scope + ".");
        foreach (ExecutionFile file in expected)
            VerifyFile(Path.Combine(directory, file.Name), file.Sha256, file.Bytes, "CW-RSP01: execution file differs in " + scope + ".");
    }

    private static void VerifyToolRuntimeConfig(string path)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { MaxDepth = 8 });
        RejectDuplicateFields(document.RootElement);
        JsonElement framework = document.RootElement.GetProperty("runtimeOptions").GetProperty("framework");
        if (framework.GetProperty("name").GetString() != "Microsoft.NETCore.App" ||
            framework.GetProperty("version").GetString() != RequiredRuntime)
            throw new InvalidDataException("CW-RSP01: tool runtimeconfig requests a different runtime.");
    }

    private static void RequireStrictAuditResult(JsonElement result, string manifestSha256)
    {
        RejectDuplicateFields(result);
        if (result.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("CW-RSP01: audit result is not a JSON object.");
        string[] expected = ["Status", "Arguments", "Sources", "References", "Analyzers",
            "AnalyzerConfigs", "Additional", "Embedded", "ResponseSemantics", "Execution",
            "InputCompleteness", "Ownership", "OutputPaths"];
        string[] actual = result.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        if (!actual.SequenceEqual(expected.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("CW-RSP01: audit result has missing or unknown fields.");
        if (result.GetProperty("Status").GetString() != "CandidateOnly")
            throw new InvalidDataException("CW-RSP01: audit result status is not candidate-only.");
        _ = manifestSha256; // the tool result schema intentionally does not echo caller pins.
        if (result.GetProperty("ResponseSemantics").GetString() != "PathsAndRoleGroupOrderMatched" ||
            result.GetProperty("Execution").GetString() != "NotEstablished" ||
            result.GetProperty("InputCompleteness").GetString() != "NotEstablished" ||
            result.GetProperty("Ownership").GetString() != "NotEstablished" ||
            !ValidOutputPathStatus(result.GetProperty("OutputPaths").GetString()))
            throw new InvalidDataException("CW-RSP01: audit result scope does not preserve required unestablished statuses.");
        int arguments = result.GetProperty("Arguments").GetInt32();
        int sources = result.GetProperty("Sources").GetInt32();
        int references = result.GetProperty("References").GetInt32();
        int analyzers = result.GetProperty("Analyzers").GetInt32();
        int configs = result.GetProperty("AnalyzerConfigs").GetInt32();
        int additional = result.GetProperty("Additional").GetInt32();
        int embedded = result.GetProperty("Embedded").GetInt32();
        if (!(arguments is >= 1 and <= 20_000 && sources is >= 1 and <= 10_000 &&
            references is >= 1 and <= 10_000 && analyzers is >= 0 and <= 256 &&
            configs is >= 0 and <= 256 && additional is >= 0 and <= 256 && embedded is >= 0 and <= 256))
            throw new InvalidDataException("CW-RSP01: audit result counts are outside bounds.");
    }

    private static bool ValidOutputPathStatus(string? value)
    {
        if (value is null) return false;
        string[] parts = value.Split(';');
        return parts.Length == 4 && parts[0] == "PePdbPathsMatched" &&
            parts[1] is "GeneratedDirectoryMatched" or "GeneratedDirectoryNotCompared" &&
            parts[2] is "RefOutputNotCompared" or "NoRefOutputRequested" or "RefOutputPathAndBytesPinned" &&
            parts[3] == "GeneratedFileSetNotCompared";
    }

    private static void VerifyFile(string path, string expected, long limit, string error)
    {
        Canonical(path, directory: false);
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = stream.Length;
        if (length is < 1 || length > limit)
            throw new InvalidDataException("CW-RSP01: pinned file size is outside budget.");
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[64 * 1024];
        long remaining = length;
        while (remaining > 0)
        {
            int read = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
            if (read == 0) throw new InvalidDataException("CW-RSP01: pinned file shrank while hashing.");
            hash.AppendData(buffer, 0, read);
            remaining -= read;
        }
        if (stream.ReadByte() != -1) throw new InvalidDataException("CW-RSP01: pinned file grew while hashing.");
        string actual = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (!string.Equals(actual, expected, StringComparison.Ordinal)) throw new InvalidDataException(error);
    }

    private static bool IsSha(string value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static void RejectDuplicateFields(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in node.EnumerateObject())
            {
                if (!fields.Add(property.Name)) throw new InvalidDataException("CW-RSP01: duplicate execution manifest property.");
                RejectDuplicateFields(property.Value);
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in node.EnumerateArray()) RejectDuplicateFields(child);
    }

    private sealed record ExecutionFile(string Scope, string Name, long Bytes, string Sha256);
    private sealed record ExecutionBundle(string Schema, string SdkVersion, string RuntimeVersion,
        string DotnetSha256, ExecutionFile[] ToolFiles, ExecutionFile[] RuntimeFiles);
}
