using System.Collections.Immutable;
using System.Diagnostics;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Windows-only, candidate-scoped replay of one frozen Csc command. This does not attest
/// the historical task execution, establish provenance, or authorize Core admission.
/// </summary>
public static class CscCandidateReplayRunnerV1
{
    public const string Schema = "circuitweave.csc-candidate-replay/v1";
    public const string ExpectedOutputSchema = "circuitweave.csc-replay-expected-outputs/v1";
    public const string RelocatedMode = "RelocatedCandidate";
    public const string ExactSandboxPathMode = "ExactSandboxPaths";
    private const long MaximumInputBytes = 512L * 1024 * 1024;
    private const int MaximumOutputCount = 4096;
    private const int MaximumOutputBytes = 1024 * 1024 * 1024;
    private const int MaximumLogCharacters = 4 * 1024 * 1024;

    public sealed record ExpectedOutput(string Role, string RelativePath, long Bytes, string Sha256);
    public sealed record DirectoryRedirect(string LinkRelativePath, string TargetRelativePath);
    public sealed record ExpectedOutputSet(string Schema, ImmutableArray<ExpectedOutput> Files);
    public sealed record Request(
        CscCandidateInputResolverV1.Result Candidate,
        CscReemitProfileAuditV1.Profile ReemitProfile,
        string CompilerPath,
        string CompilerSha256,
        string DotnetHostPath,
        string DotnetHostSha256,
        string OutputDirectory,
        ExpectedOutputSet ExpectedOutputs,
        string ExpectedOutputsSha256,
        int TimeoutSeconds,
        CancellationToken CancellationToken = default)
    {
        public string ReplayMode { get; init; } = RelocatedMode;
        public string WorkingDirectoryRelativePath { get; init; } = "";
        public string GeneratedOutputDirectoryRelativePath { get; init; } = "";
        public ImmutableArray<DirectoryRedirect> DirectoryRedirects { get; init; } = [];
    }
    public sealed record Result(
        string Schema,
        string Status,
        string IndependentReplay,
        string Execution,
        string Provenance,
        string Admission,
        string Scope,
        string? CompilerSha256,
        string? DotnetHostSha256,
        int? ExitCode,
        int ComparedOutputs,
        string? OutputManifestSha256,
        string StandardOutput,
        string StandardError,
        ImmutableArray<string> Diagnostics,
        string OutputDirectory,
        bool JunctionCleanupCompleted);

    private sealed record PathMap(string From, string To);
    private sealed record PlannedInput(CscCandidateInputResolverV1.ResolvedInput Input, string Path);

    private sealed class DirectoryJunctionSet(string root)
    {
        private readonly List<string> _links = [];
        private readonly string _root = Path.GetFullPath(root);

        public void Create(string linkRelativePath, string targetRelativePath)
        {
            string link = SafeUnder(_root, linkRelativePath);
            string target = SafeUnder(_root, targetRelativePath);
            if (!Directory.Exists(target) || (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Junction target must be an existing ordinary directory inside the fixture root.");
            if (Directory.Exists(link) || File.Exists(link))
                throw new InvalidDataException("Junction link path already exists inside the fixture root.");
            string? parent = Path.GetDirectoryName(link);
            if (parent is null || !IsUnderWindowsPrefix(parent, _root, out _))
                throw new InvalidDataException("Junction link parent escaped the fixture root.");
            Directory.CreateDirectory(parent);
            Directory.CreateDirectory(link);
            try
            {
                SetMountPointJunction(link, target);
                _links.Add(link);
            }
            catch
            {
                try { Directory.Delete(link, recursive: false); } catch { }
                throw;
            }
        }

        public ImmutableArray<string> Cleanup()
        {
            ImmutableArray<string>.Builder errors = ImmutableArray.CreateBuilder<string>();
            for (int index = _links.Count - 1; index >= 0; index--)
            {
                string link = _links[index];
                try
                {
                    if (!Directory.Exists(link)) continue;
                    if ((File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0)
                        throw new IOException("Tracked junction lost its reparse-point attribute.");
                    DeleteMountPointJunction(link);
                    Directory.Delete(link, recursive: false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.ComponentModel.Win32Exception or ArgumentException)
                {
                    errors.Add(Path.GetRelativePath(_root, link) + ":" + ex.GetType().Name + ":" + ex.Message);
                }
            }
            if (errors.Count == 0) _links.Clear();
            return errors.ToImmutable();
        }
    }

    /// <summary>Canonical bytes used for the externally pinned expected-output set.</summary>
    public static byte[] SerializeExpectedOutputSet(ExpectedOutputSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (set.Schema != ExpectedOutputSchema || set.Files.IsDefault)
            throw new InvalidDataException("Expected-output set schema or rows are invalid.");
        var rows = set.Files.OrderBy(row => row.Role, StringComparer.Ordinal)
            .ThenBy(row => row.RelativePath, StringComparer.Ordinal)
            .Select(row => new { row.Role, row.RelativePath, row.Bytes, Sha256 = row.Sha256.ToLowerInvariant() });
        return JsonSerializer.SerializeToUtf8Bytes(new { Schema = set.Schema, Files = rows });
    }

    public static string ComputeExpectedOutputSetSha256(ExpectedOutputSet set) =>
        Hash(SerializeExpectedOutputSet(set));

    public static Result Run(Request request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string output = request.OutputDirectory;
        string? compilerSha = null, hostSha = null;
        int? exitCode = null;
        string stdout = "", stderr = "";
        ImmutableArray<string>.Builder diagnostics = ImmutableArray.CreateBuilder<string>();
        int compared = 0;
        string? expectedSetSha = null;
        string root = output;
        DirectoryJunctionSet? junctions = null;
        bool junctionCleanupCompleted = true;
        try
        {
            ValidateRequest(request);
            if (!OperatingSystem.IsWindows())
                throw new InvalidDataException("Replay requires a Windows host; no Linux replay is supported by this slice.");

            string compiler = ValidatePinnedFile(request.CompilerPath, request.CompilerSha256, ".dll", out compilerSha);
            string host = ValidatePinnedFile(request.DotnetHostPath, request.DotnetHostSha256, ".exe", out hostSha);
            byte[] expectedBytes = SerializeExpectedOutputSet(request.ExpectedOutputs);
            expectedSetSha = Hash(expectedBytes);
            if (!FixedHex(expectedSetSha, request.ExpectedOutputsSha256))
                throw new InvalidDataException("Expected-output manifest differs from its external SHA-256 pin.");

            root = ValidateNewDirectTempDirectory(request.OutputDirectory);
            ImmutableArray<PlannedInput> planned = request.ReplayMode == ExactSandboxPathMode
                ? PlanExactPathInputs(request.Candidate, root, request.DirectoryRedirects)
                : PlanInputs(request.Candidate, request.ReemitProfile, root);
        string generatedDirectory = request.ReplayMode == ExactSandboxPathMode
                ? SafeUnder(root, request.GeneratedOutputDirectoryRelativePath)
                : GeneratedDirectory(request.ReemitProfile, root);
            string[] compilerRoles = ["compiler-pe", "compiler-pdb", "compiler-refout"];
            foreach (string role in compilerRoles)
                if (request.ExpectedOutputs.Files.Count(row => row.Role == role) != 1)
                    throw new InvalidDataException("Expected output set must contain exactly one " + role + " row.");
            if (request.ExpectedOutputs.Files.Any(row => row.Role is not
                    ("compiler-pe" or "compiler-pdb" or "compiler-refout" or "generator-source")))
                throw new InvalidDataException("Expected output set contains an unsupported output role.");
            bool hasAnalyzers = request.Candidate.Inputs.Any(input => input.TokenKind == "analyzer");
            bool hasGeneratedRows = request.ExpectedOutputs.Files.Any(row => row.Role == "generator-source");
            if (hasAnalyzers && !hasGeneratedRows)
                throw new InvalidDataException("Analyzer inputs require externally pinned generator-source output rows.");

            string peRelative = One(request.ExpectedOutputs, "compiler-pe").RelativePath;
            string pdbRelative = One(request.ExpectedOutputs, "compiler-pdb").RelativePath;
            string refoutRelative = One(request.ExpectedOutputs, "compiler-refout").RelativePath;
            if (!string.Equals(Path.ChangeExtension(peRelative, ".pdb"), pdbRelative, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Portable PDB output must be adjacent to /out with the same base filename.");
            ValidateDirectoryStillNew(root);
            CreateDirectoryExclusive(root);
            foreach (PlannedInput item in planned)
                WriteExclusive(item.Path, item.Input.Bytes.AsSpan(), item.Input.Sha256);
            Directory.CreateDirectory(generatedDirectory);
            IEnumerable<string?> expectedDirectories = request.ExpectedOutputs.Files
                .Where(row => row.Role is "compiler-pe" or "compiler-pdb" or "compiler-refout")
                .Select(row => Path.GetDirectoryName(Path.Combine(root, SafeRelative(row.RelativePath))))
                .Where(path => path is not null).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (string? directory in expectedDirectories)
                if (directory is not null && !Directory.Exists(directory)) Directory.CreateDirectory(directory);

            if (request.ReplayMode == ExactSandboxPathMode)
            {
                junctions = new DirectoryJunctionSet(root);
                foreach (DirectoryRedirect redirect in request.DirectoryRedirects)
                    junctions.Create(redirect.LinkRelativePath, redirect.TargetRelativePath);
            }

            string[] arguments = BuildArguments(request.Candidate, request.ReemitProfile, planned,
                root, generatedDirectory, compilerRoles.ToDictionary(role => role,
                    role => SafeUnder(root, One(request.ExpectedOutputs, role).RelativePath), StringComparer.Ordinal),
                request.ReplayMode == ExactSandboxPathMode);
            string toolBefore = HashFile(compiler);
            string hostBefore = HashFile(host);
            if (!FixedHex(toolBefore, request.CompilerSha256) || !FixedHex(hostBefore, request.DotnetHostSha256))
                throw new InvalidDataException("Pinned compiler or .NET host changed before launch.");

            ProcessStartInfo start = new ProcessStartInfo
            {
                FileName = host,
                WorkingDirectory = request.ReplayMode == ExactSandboxPathMode
                    ? SafeUnder(root, request.WorkingDirectoryRelativePath) : root,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.ArgumentList.Add(compiler);
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using Process process = new Process { StartInfo = start };
            if (!process.Start()) throw new InvalidOperationException("Csc replay process did not start.");
            Task<string> stdoutTask = ReadBoundedAsync(process.StandardOutput, MaximumLogCharacters);
            Task<string> stderrTask = ReadBoundedAsync(process.StandardError, MaximumLogCharacters);
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(request.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(request.TimeoutSeconds));
            try
            {
                process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                process.WaitForExit();
                if (request.CancellationToken.IsCancellationRequested)
                    throw new OperationCanceledException("Replay was cancelled by the caller.", request.CancellationToken);
                throw new TimeoutException("Pinned Csc replay exceeded its bounded timeout.");
            }
            exitCode = process.ExitCode;
            stdout = stdoutTask.GetAwaiter().GetResult();
            stderr = stderrTask.GetAwaiter().GetResult();
            string toolAfter = HashFile(compiler);
            string hostAfter = HashFile(host);
            if (!FixedHex(toolAfter, request.CompilerSha256) || !FixedHex(hostAfter, request.DotnetHostSha256))
                throw new InvalidDataException("Pinned compiler or .NET host changed during replay.");
            if (exitCode != 0)
                throw new InvalidDataException("Pinned Csc replay exited with code " + exitCode + ".");

            if (junctions is not null)
            {
                ImmutableArray<string> cleanupErrors = junctions.Cleanup();
                junctions = null;
                if (!cleanupErrors.IsEmpty)
                {
                    junctionCleanupCompleted = false;
                    throw new IOException("Temporary path junction cleanup failed: " + string.Join(";", cleanupErrors));
                }
            }

            CompareOutputs(root, generatedDirectory, request.ExpectedOutputs, out compared);
            return new(Schema, "CandidateOnly", "Passed", "NotEstablished", "NotEstablished",
                "NotAdmitted", "ExactReplayOfSuppliedFrozenInputsOnly", toolAfter, hostAfter,
                exitCode, compared, expectedSetSha, stdout, stderr, [], root, junctionCleanupCompleted);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            ArgumentException or InvalidOperationException or JsonException or FormatException or
            OverflowException or TimeoutException or OperationCanceledException or
            System.ComponentModel.Win32Exception or BadImageFormatException)
        {
            diagnostics.Add(ex.GetType().Name + ":" + ex.Message);
            if (junctions is not null)
            {
                ImmutableArray<string> cleanupErrors = junctions.Cleanup();
                junctions = null;
                if (!cleanupErrors.IsEmpty)
                {
                    junctionCleanupCompleted = false;
                    diagnostics.AddRange(cleanupErrors.Select(error => "JunctionCleanup:" + error));
                }
            }
            return new(Schema, "Refused", "NotPassed", "NotEstablished", "NotEstablished",
                "NotAdmitted", "NoAuthorityOrHistoricalExecutionClaim", compilerSha, hostSha,
                exitCode, compared, expectedSetSha, stdout, stderr, diagnostics.ToImmutable(), output,
                junctionCleanupCompleted);
        }
        finally
        {
            if (junctions is not null)
            {
                ImmutableArray<string> cleanupErrors = junctions.Cleanup();
                if (!cleanupErrors.IsEmpty) junctionCleanupCompleted = false;
            }
        }
    }

    private static void ValidateRequest(Request request)
    {
        if (request.Candidate is null || request.ReemitProfile is null || request.ExpectedOutputs is null)
            throw new InvalidDataException("Candidate, audited profile and externally pinned outputs are required.");
        if (request.Candidate.Schema != CscCandidateInputResolverV1.Schema ||
            request.Candidate.Status != "CandidateOnly" || request.Candidate.ProjectRole != "primary" ||
            request.Candidate.Execution != "NotEstablished" || request.Candidate.Provenance != "NotEstablished" ||
            request.Candidate.Admission != "NotAdmitted")
            throw new InvalidDataException("Resolver result is not a primary candidate-only frozen input set.");
        if (request.ReemitProfile.Schema != CscReemitProfileAuditV1.Schema ||
            request.ReemitProfile.Status != "CandidateOnly" || request.ReemitProfile.Scope != "MappingOnly" ||
            request.ReemitProfile.Execution != "NotRun" || request.ReemitProfile.IndependentReplay != "NotRun" ||
            request.ReemitProfile.CompositionAuthorized || request.ReemitProfile.Admission != "NotAdmitted" ||
            request.ReemitProfile.CommandNodeId != request.Candidate.CommandNodeId ||
            request.ReemitProfile.CoreIndexSha256 != request.Candidate.CoreIndexSha256 ||
            request.ReemitProfile.CoreClosureSha256 != request.Candidate.CoreClosureSha256 ||
            request.ReemitProfile.CscClosureProfileSha256 != request.Candidate.CscClosureProfileSha256)
            throw new InvalidDataException("Re-emission profile is stale, unauthorized or not mapping-only.");
        if (request.ExpectedOutputs.Schema != ExpectedOutputSchema || request.ExpectedOutputs.Files.IsDefaultOrEmpty ||
            request.ExpectedOutputs.Files.Length > MaximumOutputCount)
            throw new InvalidDataException("Expected output set is absent or exceeds its row bound.");
        if (request.TimeoutSeconds is < 1 or > 600 || !IsSha(request.CompilerSha256) || !IsSha(request.DotnetHostSha256) ||
            !IsSha(request.ExpectedOutputsSha256) || !Path.IsPathFullyQualified(request.CompilerPath) ||
            !Path.IsPathFullyQualified(request.DotnetHostPath) || !Path.IsPathFullyQualified(request.OutputDirectory))
            throw new InvalidDataException("Pinned tool paths, hashes, output directory or timeout are invalid.");
        if (request.ReplayMode is not (RelocatedMode or ExactSandboxPathMode))
            throw new InvalidDataException("Unsupported candidate replay mode.");
        if (request.ReplayMode == ExactSandboxPathMode)
        {
            _ = SafeRelative(request.WorkingDirectoryRelativePath);
            _ = SafeRelative(request.GeneratedOutputDirectoryRelativePath);
            if (request.DirectoryRedirects.IsDefaultOrEmpty || request.DirectoryRedirects.Length > 32)
                throw new InvalidDataException("Exact-path mode requires a bounded set of test-only directory redirects.");
            List<string> linkRoots = new List<string>();
            foreach (DirectoryRedirect redirect in request.DirectoryRedirects)
            {
                string link = SafeRelative(redirect.LinkRelativePath);
                string target = SafeRelative(redirect.TargetRelativePath);
                if (link.Equals(target, StringComparison.OrdinalIgnoreCase) ||
                    linkRoots.Any(existing => IsSameOrUnder(link, existing) || IsSameOrUnder(existing, link)))
                    throw new InvalidDataException("Exact-path redirect links must be unique and non-overlapping.");
                linkRoots.Add(link);
            }
            string root = Path.GetFullPath(request.OutputDirectory);
            foreach (CscReemitProfileAuditV1.Option option in request.ReemitProfile.OrderedOptions
                         .Where(option => option.Name is "/out" or "/refout" or "/generatedfilesout"))
                _ = SafeRelative(ValueOf(option.RawToken, option.Name));
            PathMap[] maps = ParsePathMaps(request.ReemitProfile.OrderedOptions
                .Single(option => option.Name == "/pathmap").Value);
            if (maps.Any(map => !IsUnderWindowsPrefix(map.From, root, out _)))
                throw new InvalidDataException("Exact-path /pathmap prefixes must stay inside the fresh TEMP fixture root.");
        }
        long inputBytes = 0;
        HashSet<int> ordinals = new HashSet<int>();
        foreach (CscCandidateInputResolverV1.ResolvedInput input in request.Candidate.Inputs)
        {
            if (input.TokenOrdinal < 0 || input.ByteCount < 0 || input.ByteCount != input.Bytes.Length ||
                !ordinals.Add(input.TokenOrdinal) || !IsSha(input.Sha256) ||
                Hash(input.Bytes.AsSpan()) != input.Sha256.ToLowerInvariant() ||
                !SafeRelative(input.SandboxRelativePath).Equals(input.SandboxRelativePath.Replace('/', Path.DirectorySeparatorChar), StringComparison.Ordinal))
                throw new InvalidDataException("Resolver input row is stale, duplicated or unsafe.");
            inputBytes = checked(inputBytes + input.ByteCount);
            if (inputBytes > MaximumInputBytes) throw new InvalidDataException("Frozen Csc inputs exceed byte bound.");
        }
        HashSet<string> outputKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expectedBytes = 0;
        foreach (ExpectedOutput row in request.ExpectedOutputs.Files)
        {
            if (string.IsNullOrWhiteSpace(row.Role) || row.Bytes < 0 || !IsSha(row.Sha256) ||
                SafeRelative(row.RelativePath) != row.RelativePath.Replace('/', Path.DirectorySeparatorChar) ||
                !outputKeys.Add(row.Role + "\0" + row.RelativePath))
                throw new InvalidDataException("Expected output row is malformed or duplicated.");
            expectedBytes = checked(expectedBytes + row.Bytes);
            if (expectedBytes > MaximumOutputBytes) throw new InvalidDataException("Expected Csc outputs exceed byte bound.");
        }
    }

    private static bool IsSameOrUnder(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(prefix.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static ImmutableArray<PlannedInput> PlanInputs(CscCandidateInputResolverV1.Result candidate,
        CscReemitProfileAuditV1.Profile profile, string root)
    {
        CscCandidateInputResolverV1.CommandToken[] tokens = candidate.CommandTokens.OrderBy(token => token.Ordinal).ToArray();
        if (tokens.Length == 0 || tokens.Where((token, index) => token.Ordinal != index).Any())
            throw new InvalidDataException("Csc command token ordering is not contiguous.");
        if (!profile.OrderedOptions.Select(option => option.Ordinal).SequenceEqual(tokens
                .Where(token => token.Kind == "option").Select(token => token.Ordinal)))
            throw new InvalidDataException("Audited option set does not cover the exact ordered command tokens.");
        Dictionary<int, CscCandidateInputResolverV1.ResolvedInput> inputByToken = candidate.Inputs.ToDictionary(input => input.TokenOrdinal);
        foreach (CscCandidateInputResolverV1.CommandToken? token in tokens.Where(token => token.Kind != "option"))
            if (token.CoreRowOrdinal is null || !inputByToken.TryGetValue(token.Ordinal, out CscCandidateInputResolverV1.ResolvedInput? input) ||
                input.CoreRowOrdinal != token.CoreRowOrdinal || input.TokenKind != token.Kind || input.Token != token.Token)
                throw new InvalidDataException("A non-option argv token is not bound to its exact frozen input row.");
        if (inputByToken.Count != tokens.Count(token => token.Kind != "option"))
            throw new InvalidDataException("Resolver contains unbound or extra Csc input rows.");

        CscReemitProfileAuditV1.Option? pathMapOption = profile.OrderedOptions.SingleOrDefault(option => option.Name == "/pathmap");
        CscReemitProfileAuditV1.Option? generatedOption = profile.OrderedOptions.SingleOrDefault(option => option.Name == "/generatedfilesout");
        PathMap[] maps = pathMapOption is null ? [] : ParsePathMaps(pathMapOption.Value);
        ImmutableArray<PlannedInput>.Builder planned = ImmutableArray.CreateBuilder<PlannedInput>();
        HashSet<string> usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string mappedRoot = Path.Combine(root, "mapped-inputs");
        for (int i = 0; i < maps.Length; i++)
        {
            maps[i] = maps[i] with { From = maps[i].From, To = maps[i].To };
        }
        foreach (CscCandidateInputResolverV1.ResolvedInput? input in candidate.Inputs.OrderBy(input => input.TokenOrdinal))
        {
            string relative;
            if (input.TokenKind == "source")
            {
                string original = CanonicalWindowsPath(input.OriginalVirtualPath);
                int selected = -1, selectedLength = -1;
                for (int i = 0; i < maps.Length; i++)
                {
                    if (IsUnderWindowsPrefix(original, maps[i].From, out string suffix) && maps[i].From.Length > selectedLength)
                    { selected = i; selectedLength = maps[i].From.Length; relative = suffix; }
                }
                if (selected < 0)
                    throw new InvalidDataException("Source replay requires a /pathmap prefix covering every frozen source so PDB document identities can be preserved.");
                _ = IsUnderWindowsPrefix(original, maps[selected].From, out relative!);
                relative = SafeRelative(relative);
                string path = Path.Combine(mappedRoot, selected.ToString(System.Globalization.CultureInfo.InvariantCulture), relative);
                if (!usedPaths.Add(path)) throw new InvalidDataException("Two source rows map to the same replay path.");
                planned.Add(new(input, path));
                continue;
            }
            string folder = Path.Combine("inputs", input.TokenKind,
                input.TokenOrdinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // Keep the captured operand leaf. Some compilers include reference paths in
            // deterministic metadata inputs; the ordinal directory isolates collisions.
            string leaf = SafeLeaf(input.OriginalVirtualPath);
            relative = Path.Combine(folder, leaf);
            string otherPath = SafeUnder(root, relative);
            if (!usedPaths.Add(otherPath)) throw new InvalidDataException("Two non-source rows map to the same replay path.");
            planned.Add(new(input, otherPath));
        }

        if (generatedOption is not null)
        {
            string oldGenerated = ValueOf(generatedOption.RawToken, "/generatedfilesout");
            bool covered = maps.Any(map => IsUnderWindowsPrefix(CanonicalWindowsPath(oldGenerated), map.From, out _));
            if (!covered) throw new InvalidDataException("Generated-output directory is outside all /pathmap prefixes; exact PDB replay cannot be preserved.");
        }
        if (maps.Length == 0)
            throw new InvalidDataException("Exact portable-PDB replay requires at least one pinned /pathmap prefix.");
        return planned.ToImmutable();
    }

    private static ImmutableArray<PlannedInput> PlanExactPathInputs(CscCandidateInputResolverV1.Result candidate,
        string root, ImmutableArray<DirectoryRedirect> redirects)
    {
        string[][] redirectPaths = redirects.Select(redirect => new[]
        {
            SafeUnder(root, redirect.LinkRelativePath), SafeUnder(root, redirect.TargetRelativePath)
        }).ToArray();
        ImmutableArray<PlannedInput>.Builder output = ImmutableArray.CreateBuilder<PlannedInput>();
        HashSet<string> targetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CscCandidateInputResolverV1.ResolvedInput input in candidate.Inputs.OrderBy(row => row.TokenOrdinal))
        {
            string rawPath;
            if (input.TokenKind == "source") rawPath = input.Token;
            else
            {
                int colon = input.Token.IndexOf(':');
                if (colon < 2) throw new InvalidDataException("Exact-path file input token has no option path prefix.");
                rawPath = input.Token[(colon + 1)..];
            }
            string absolute = CanonicalWindowsPath(rawPath);
            if (!CanonicalWindowsPath(input.OriginalVirtualPath).Equals(absolute, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Exact-path original virtual input path differs from captured argv.");
            int selected = -1, selectedLength = -1;
            string suffix = "";
            for (int index = 0; index < redirectPaths.Length; index++)
                if (IsUnderWindowsPrefix(absolute, redirectPaths[index][0], out string candidateSuffix) &&
                    redirectPaths[index][0].Length > selectedLength)
                { selected = index; selectedLength = redirectPaths[index][0].Length; suffix = candidateSuffix; }
            if (selected < 0 || string.IsNullOrEmpty(suffix))
                throw new InvalidDataException("Exact-path input is outside all test-owned directory junction roots.");
            string target = SafeUnder(root, Path.Combine(redirects[selected].TargetRelativePath, SafeRelative(suffix)));
            if (!targetPaths.Add(target)) throw new InvalidDataException("Exact-path input rows map to the same fixture file.");
            output.Add(new(input, target));
        }
        return output.ToImmutable();
    }

    private static string[] BuildArguments(CscCandidateInputResolverV1.Result candidate,
        CscReemitProfileAuditV1.Profile profile, ImmutableArray<PlannedInput> planned,
        string root, string generatedDirectory, IReadOnlyDictionary<string, string> outputPaths,
        bool preserveExactTokens)
    {
        if (preserveExactTokens) return candidate.CommandTokens.OrderBy(token => token.Ordinal)
            .Select(token => token.Token).ToArray();
        Dictionary<int, string> inputPaths = planned.ToDictionary(item => item.Input.TokenOrdinal, item => item.Path);
        PathMap[] maps = ParsePathMaps(profile.OrderedOptions.Single(option => option.Name == "/pathmap").Value);
        string mappedRoot = Path.Combine(root, "mapped-inputs");
        string[] arguments = new string[candidate.CommandTokens.Length];
        foreach (CscCandidateInputResolverV1.CommandToken? token in candidate.CommandTokens.OrderBy(token => token.Ordinal))
        {
            if (token.Kind != "option")
            {
                if (!inputPaths.TryGetValue(token.Ordinal, out string? inputPath))
                    throw new InvalidDataException("Frozen input token has no materialized replay path.");
                if (token.Kind == "source") arguments[token.Ordinal] = inputPath;
                else
                {
                    int colon = token.Token.IndexOf(':');
                    if (colon < 2) throw new InvalidDataException("File operand token has no supported option prefix.");
                    arguments[token.Ordinal] = token.Token[..(colon + 1)] + inputPath;
                }
                continue;
            }
            CscReemitProfileAuditV1.Option option = profile.OrderedOptions.Single(value => value.Ordinal == token.Ordinal);
            string replacement = option.Name switch
            {
                "/out" => "out:" + outputPaths["compiler-pe"],
                "/refout" => "refout:" + outputPaths["compiler-refout"],
                "/generatedfilesout" => "generatedfilesout:" + generatedDirectory,
                "/pathmap" => "pathmap:" + string.Join(';', maps.Select((map, index) =>
                    Path.Combine(mappedRoot, index.ToString(System.Globalization.CultureInfo.InvariantCulture)) + "=" + map.To)),
                _ => token.Token
            };
            if (option.Name is "/out" or "/refout" or "/generatedfilesout" or "/pathmap")
                replacement = "/" + replacement;
            arguments[token.Ordinal] = replacement;
        }
        return arguments;
    }

    private static void CompareOutputs(string root, string generatedDirectory, ExpectedOutputSet expected, out int compared)
    {
        compared = 0;
        List<string> mismatches = new List<string>();
        foreach (ExpectedOutput row in expected.Files.Where(row => row.Role != "generator-source"))
        {
            string path = SafeUnder(root, row.RelativePath);
            if (!File.Exists(path)) { mismatches.Add(row.Role + ":Missing"); continue; }
            try { VerifyFile(path, row.Bytes, row.Sha256, row.Role); compared++; }
            catch (InvalidDataException) { mismatches.Add(row.Role + ":BytesDiffer"); }
        }
        ExpectedOutput[] expectedGenerated = expected.Files.Where(row => row.Role == "generator-source").ToArray();
        string[] actualGenerated = Directory.Exists(generatedDirectory)
            ? Directory.GetFiles(generatedDirectory, "*", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal).ToArray()
            : [];
        Dictionary<string, ExpectedOutput> expectedByPath = expectedGenerated.ToDictionary(row => SafeRelative(row.RelativePath), StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenGenerated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in actualGenerated)
        {
            string relative = Path.GetRelativePath(generatedDirectory, file);
            if (!expectedByPath.TryGetValue(relative, out ExpectedOutput? row))
            { mismatches.Add("generator-source:Unexpected:" + relative); continue; }
            seenGenerated.Add(relative);
            try { VerifyFile(file, row.Bytes, row.Sha256, row.Role + ":" + relative); compared++; }
            catch (InvalidDataException) { mismatches.Add("generator-source:BytesDiffer:" + relative); }
        }
        foreach (ExpectedOutput row in expectedGenerated)
            if (!seenGenerated.Contains(SafeRelative(row.RelativePath))) mismatches.Add("generator-source:Missing:" + row.RelativePath);
        if (mismatches.Count > 0)
            throw new InvalidDataException("Compiler output rows differ from external pins: " + string.Join(",", mismatches));
    }

    private static string GeneratedDirectory(CscReemitProfileAuditV1.Profile profile, string root)
    {
        CscReemitProfileAuditV1.Option? generatedOption = profile.OrderedOptions
            .SingleOrDefault(option => option.Name == "/generatedfilesout");
        if (generatedOption is null) return Path.Combine(root, "generated");
        PathMap[] maps = ParsePathMaps(profile.OrderedOptions.Single(option => option.Name == "/pathmap").Value);
        string original = CanonicalWindowsPath(ValueOf(generatedOption.RawToken, "/generatedfilesout"));
        int selected = -1, selectedLength = -1;
        string suffix = "";
        for (int i = 0; i < maps.Length; i++)
            if (IsUnderWindowsPrefix(original, maps[i].From, out string candidateSuffix) && maps[i].From.Length > selectedLength)
            { selected = i; selectedLength = maps[i].From.Length; suffix = candidateSuffix; }
        if (selected < 0 || string.IsNullOrEmpty(suffix))
            throw new InvalidDataException("Generated-output directory cannot be relocated under its exact /pathmap prefix.");
        string relative = Path.Combine("mapped-inputs", selected.ToString(System.Globalization.CultureInfo.InvariantCulture),
            SafeRelative(suffix));
        return SafeUnder(root, relative);
    }

    private static void VerifyFile(string path, long expectedBytes, string expectedSha, string role)
    {
        FileInfo info = new(path);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length != expectedBytes ||
            !FixedHex(HashFile(path), expectedSha))
            throw new InvalidDataException("Compiler output differs from its pinned expected row: " + role);
    }

    private static string ValidatePinnedFile(string path, string expectedSha, string extension, out string observedSha)
    {
        if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pinned tool path has an invalid extension or is not absolute.");
        string full = Path.GetFullPath(path);
        FileInfo info = new(full);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Pinned tool is missing or is a reparse point.");
        observedSha = HashFile(full);
        if (!FixedHex(observedSha, expectedSha)) throw new InvalidDataException("Pinned tool SHA-256 mismatch: " + full);
        return full;
    }

    private static string ValidateNewDirectTempDirectory(string path)
    {
        string full = Path.GetFullPath(path);
        string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetDirectoryName(full), temp, StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(full) || File.Exists(full))
            throw new InvalidDataException("Output must be a fresh direct child of TEMP.");
        return full;
    }

    private static void ValidateDirectoryStillNew(string path)
    {
        if (Directory.Exists(path) || File.Exists(path)) throw new InvalidDataException("Output directory appeared after validation.");
    }

    private static void CreateDirectoryExclusive(string path)
    {
        if (!CreateDirectoryW(path, IntPtr.Zero))
            throw new IOException("Could not exclusively create replay output directory (Win32 " + System.Runtime.InteropServices.Marshal.GetLastWin32Error() + ").");
    }

    private static void WriteExclusive(string path, ReadOnlySpan<byte> bytes, string expectedSha)
    {
        string full = Path.GetFullPath(path);
        string parent = Path.GetDirectoryName(full) ?? throw new InvalidDataException("Input path has no parent directory.");
        Directory.CreateDirectory(parent);
        using (FileStream stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        if (!FixedHex(HashFile(full), expectedSha)) throw new IOException("Materialized input bytes failed hash recheck.");
    }

    private static string SafeUnder(string root, string relative)
    {
        string safe = SafeRelative(relative);
        string full = Path.GetFullPath(Path.Combine(root, safe));
        string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Path escaped replay output root.");
        return full;
    }

    private static string SafeRelative(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) ||
            relative.IndexOfAny(['\0', '\r', '\n', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            relative.Replace('\\', '/').Split('/').Any(segment => segment is "" or "." or ".."))
            throw new InvalidDataException("Relative replay path is malformed or unsafe.");
        return relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
    }

    private static string SafeLeaf(string path)
    {
        string leaf = Path.GetFileName(path.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(leaf) || leaf is "." or ".." || leaf.IndexOfAny(['\0', '\r', '\n', ':']) >= 0)
            throw new InvalidDataException("Input original path has no safe file leaf.");
        return leaf;
    }

    private static PathMap[] ParsePathMaps(string value)
    {
        string[] entries = value.Split(';', StringSplitOptions.None);
        if (entries.Length == 0 || entries.Length > 64) throw new InvalidDataException("Csc /pathmap exceeds its bounded entry count.");
        List<PathMap> output = new List<PathMap>();
        foreach (string entry in entries)
        {
            int equals = entry.IndexOf('=');
            if (equals <= 0 || equals == entry.Length - 1) throw new InvalidDataException("Csc /pathmap entry is malformed.");
            string from = CanonicalWindowsPath(entry[..equals]);
            string to = entry[(equals + 1)..];
            if (to.IndexOfAny(['\0', '\r', '\n', ';']) >= 0 || output.Any(item => item.From.Equals(from, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Csc /pathmap has an unsafe or duplicate prefix.");
            output.Add(new(from, to));
        }
        return output.ToArray();
    }

    private static bool IsUnderWindowsPrefix(string path, string prefix, out string suffix)
    {
        string canonical = CanonicalWindowsPath(path);
        string root = prefix.TrimEnd('\\');
        if (canonical.Equals(root, StringComparison.OrdinalIgnoreCase)) { suffix = ""; return true; }
        string withSeparator = root + "\\";
        if (canonical.StartsWith(withSeparator, StringComparison.OrdinalIgnoreCase))
        { suffix = canonical[withSeparator.Length..]; return true; }
        suffix = "";
        return false;
    }

    private static string CanonicalWindowsPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || path.IndexOfAny(['\0', '\r', '\n']) >= 0 ||
            !Path.IsPathFullyQualified(path)) throw new InvalidDataException("Csc path is not an absolute bounded path.");
        return Path.GetFullPath(path).TrimEnd('\\');
    }

    private static string ValueOf(string rawToken, string option)
    {
        string prefix = option + ":";
        if (!rawToken.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || rawToken.Length == prefix.Length)
            throw new InvalidDataException("Csc output option token differs from its audited option.");
        return rawToken[prefix.Length..];
    }

    private static ExpectedOutput One(ExpectedOutputSet set, string role) =>
        set.Files.Single(row => row.Role == role);

    private static string HashFile(string path)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool FixedHex(string observed, string expected) =>
        IsSha(expected) && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(observed), Convert.FromHexString(expected));

    private static async Task<string> ReadBoundedAsync(StreamReader reader, int maximumCharacters)
    {
        char[] buffer = new char[8192];
        StringBuilder output = new System.Text.StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            if (output.Length + read > maximumCharacters) throw new InvalidDataException("Csc output log exceeded its character bound.");
            output.Append(buffer, 0, read);
        }
        return output.ToString();
    }

    private static void SetMountPointJunction(string link, string target)
    {
        string substituteName = @"\??\" + Path.GetFullPath(target).TrimEnd('\\');
        string printName = Path.GetFullPath(target).TrimEnd('\\');
        byte[] substitute = Encoding.Unicode.GetBytes(substituteName);
        byte[] print = Encoding.Unicode.GetBytes(printName);
        int dataLength = checked(8 + substitute.Length + 2 + print.Length + 2);
        if (dataLength > ushort.MaxValue) throw new InvalidDataException("Junction target path exceeds reparse buffer bound.");
        byte[] buffer = new byte[8 + dataLength];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), IoReparseTagMountPoint);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), (ushort)dataLength);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(8, 2), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10, 2), (ushort)substitute.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), checked((ushort)(substitute.Length + 2)));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14, 2), (ushort)print.Length);
        substitute.CopyTo(buffer, 16);
        print.CopyTo(buffer, 16 + substitute.Length + 2);
        using SafeFileHandle handle = OpenReparseDirectory(link);
        if (!DeviceIoControl(handle, FsctlSetReparsePoint, buffer, (uint)buffer.Length,
                IntPtr.Zero, 0, out _, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not create temporary directory junction.");
    }

    private static void DeleteMountPointJunction(string link)
    {
        byte[] buffer = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), IoReparseTagMountPoint);
        using SafeFileHandle handle = OpenReparseDirectory(link);
        if (!DeviceIoControl(handle, FsctlDeleteReparsePoint, buffer, (uint)buffer.Length,
                IntPtr.Zero, 0, out _, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not remove temporary directory junction.");
    }

    private static SafeFileHandle OpenReparseDirectory(string path)
    {
        SafeFileHandle handle = CreateFileW(path, GenericWrite, ShareRead | ShareWrite | ShareDelete,
            IntPtr.Zero, OpenExisting, FileFlagBackupSemantics | FileFlagOpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new System.ComponentModel.Win32Exception(error, "Could not open temporary junction path.");
        }
        return handle;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
        SetLastError = true, ExactSpelling = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool CreateDirectoryW(string path, IntPtr securityAttributes);

    private const uint IoReparseTagMountPoint = 0xA0000003;
    private const uint FsctlSetReparsePoint = 0x000900A4;
    private const uint FsctlDeleteReparsePoint = 0x000900AC;
    private const uint GenericWrite = 0x40000000;
    private const uint ShareRead = 1;
    private const uint ShareWrite = 2;
    private const uint ShareDelete = 4;
    private const uint OpenExisting = 3;
    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const uint FileFlagBackupSemantics = 0x02000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode,
        byte[] inputBuffer, uint inputBufferSize, IntPtr outputBuffer, uint outputBufferSize,
        out uint bytesReturned, IntPtr overlapped);
}
