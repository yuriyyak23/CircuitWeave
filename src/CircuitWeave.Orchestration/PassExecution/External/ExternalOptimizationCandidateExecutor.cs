using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration.PassExecution.External;

/// <summary>Only fixed, reviewed optimization profiles are supported. Never evaluate a workspace script.</summary>
public enum ExternalOptimizerKind { Circt, Yosys, Abc }

/// <summary>The executable is registered and SHA-256 checked by the existing ToolBridge.</summary>
public sealed record ExternalOptimizerPin(
    ExternalOptimizerKind Kind, string ToolId, string Revision,
    string ExecutableSha256, string VersionOutputSha256, string TargetSha256);

/// <summary>
/// Opaque, pre-qualified module-local EDA input. Its contents are NOT derived from or
/// admitted as CircuitWeave HWIR by this adapter. The gate must qualify source closure.
/// </summary>
public sealed record ExternalOptimizationSource(
    string ModuleId, string Top, string Text, string Sha256, string DesignSha256);

/// <summary>
/// An independently qualified upstream producer must authorize source closure, imports,
/// includes, macros and top/module association. No production gate is supplied by EXT16.
/// </summary>
public interface IExternalOptimizationSourceGate
{
    string QualificationSha256 { get; }
    bool Authorize(HwDesign design, HwModule module, ExternalOptimizationSource source);
}

/// <summary>
/// Optional independent *negative* oracle. A non-refutation is never proof of equivalence.
/// A future positive proof provider belongs to the independent verification authority.
/// </summary>
public interface IExternalNetlistRefutationOracle
{
    Task<bool> RefutesAsync(string reference, string candidate, CancellationToken cancellationToken);
}

public enum ExternalOptimizationAssessment { ByteIdentical, Unproven }

/// <summary>Candidate-only textual output; neither accepted HWIR nor certified RTL.</summary>
public sealed record ExternalOptimizationCandidate(
    string ModuleId, string CacheKey, string InputSha256, string OutputSha256,
    string ExecutableSha256, string DesignSha256, string OutputText,
    ExternalOptimizationAssessment Assessment, bool CacheHit)
{
    // A raw process exit is recorded for audit only, never as equivalence evidence.
    public int ToolExitCode { get; init; }
    public string? ToolAuditSha256 { get; init; }
}

public sealed record ExternalOptimizationRun(
    HardwarePassRunResult PassRun, IReadOnlyList<ExternalOptimizationCandidate> Candidates);

/// <summary>Never confuse this candidate-only byte cache with P09's qualified HWIR module cache.</summary>
public interface IExternalOptimizationCandidateCache
{
    bool TryGet(string key, out ExternalOptimizationCandidate? candidate);
    void Put(string key, ExternalOptimizationCandidate candidate);
}

public sealed class BoundedExternalOptimizationCandidateCache : IExternalOptimizationCandidateCache
{
    private readonly int _limit;
    private readonly long _maxTotalUtf8Bytes;
    private readonly Dictionary<string, (ExternalOptimizationCandidate Candidate, int Bytes)> _entries =
        new(StringComparer.Ordinal);
    private readonly object _sync = new();
    private long _usedBytes;

    // Entry count alone is not a memory budget: each candidate can occupy 8 MiB.
    public BoundedExternalOptimizationCandidateCache(
        int maxEntries = 128, long maxTotalUtf8Bytes = 32L * 1024 * 1024)
    {
        if (maxEntries is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(maxEntries));
        if (maxTotalUtf8Bytes is < 1 or > 1024L * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(maxTotalUtf8Bytes));
        _limit = maxEntries;
        _maxTotalUtf8Bytes = maxTotalUtf8Bytes;
    }

    public int Count { get { lock (_sync) return _entries.Count; } }
    public long TotalUtf8Bytes { get { lock (_sync) return _usedBytes; } }

    public bool TryGet(string key, out ExternalOptimizationCandidate? candidate)
    {
        lock (_sync)
        {
            if (_entries.TryGetValue(key, out (ExternalOptimizationCandidate Candidate, int Bytes) entry))
            {
                candidate = entry.Candidate;
                return true;
            }
            candidate = null;
            return false;
        }
    }

    public void Put(string key, ExternalOptimizationCandidate candidate)
    {
        if (candidate?.OutputText is null || key != candidate.CacheKey)
            throw new ArgumentException("Candidate cache key mismatch or absent output.", nameof(candidate));
        int bytes;
        try { bytes = new UTF8Encoding(false, true).GetByteCount(candidate.OutputText); }
        catch (EncoderFallbackException)
        {
            throw new HardwarePassExecutionException("EXT16E006", "Candidate contains invalid UTF-8 text.");
        }
        if (bytes is < 1 or > 8 * 1024 * 1024 || bytes > _maxTotalUtf8Bytes)
            throw new HardwarePassExecutionException("EXT16E006", "Candidate exceeds bounded cache byte budget.");

        lock (_sync)
        {
            if (_entries.Remove(key, out (ExternalOptimizationCandidate Candidate, int Bytes) old))
                _usedBytes -= old.Bytes;
            while (_entries.Count >= _limit || _usedBytes > _maxTotalUtf8Bytes - bytes)
            {
                string victim = _entries.Keys.Order(StringComparer.Ordinal).First();
                _usedBytes -= _entries[victim].Bytes;
                _entries.Remove(victim);
            }
            _entries.Add(key, (candidate with { CacheHit = false }, bytes));
            _usedBytes += bytes;
        }
    }
}

/// <summary>
/// Execute fixed CIRCT/Yosys/ABC profiles using ToolBridge as a read-only P09 pass.
/// Candidate outputs are published only if the entire deterministic wave succeeds.
/// No accepted HWIR is changed, and P09's HWIR cache is deliberately disabled.
/// </summary>
public sealed class ExternalOptimizationCandidateExecutor
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private const UnixFileMode PrivateWorkspaceMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly IReadOnlyDictionary<string, string> FixedEnvironment =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LANG"] = "C",
            ["LC_ALL"] = "C",
            ["TZ"] = "UTC",
            ["SOURCE_DATE_EPOCH"] = "0"
        };
    private const int MaximumInputBytes = 2 * 1024 * 1024;
    private const int MaximumOutputBytes = 8 * 1024 * 1024;
    private readonly IHardwareToolBridge _bridge;
    private readonly IExternalOptimizationSourceGate _gate;
    private readonly IExternalNetlistRefutationOracle? _oracle;
    private readonly IExternalOptimizationCandidateCache? _cache;

    public ExternalOptimizationCandidateExecutor(
        IHardwareToolBridge bridge, IExternalOptimizationSourceGate gate,
        IExternalNetlistRefutationOracle? oracle = null,
        IExternalOptimizationCandidateCache? cache = null)
    {
        _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _oracle = oracle;
        _cache = cache;
    }

    public async Task<ExternalOptimizationRun> RunAsync(
        HwDesign design, IReadOnlyList<ExternalOptimizationSource> sources,
        ExternalOptimizerPin pin, string emptyWorkspace, TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(pin);
        if (!OperatingSystem.IsLinux())
            throw Refuse("EXT16E001", "Only the pinned Linux ToolBridge host is eligible.");
        if (!Enum.IsDefined(pin.Kind) || !SafeId(pin.ToolId) ||
            !SafeId(pin.Revision) || !Sha(pin.ExecutableSha256) ||
            !Sha(pin.VersionOutputSha256) || !Sha(pin.TargetSha256) ||
            !Sha(_gate.QualificationSha256) ||
            timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(5))
            throw Refuse("EXT16E001", "Tool identity, source gate, target and budgets need exact pins.");
        if (string.IsNullOrWhiteSpace(emptyWorkspace) ||
            !Path.IsPathFullyQualified(emptyWorkspace) ||
            Path.GetFullPath(emptyWorkspace) != emptyWorkspace ||
            !Directory.Exists(emptyWorkspace) ||
            Directory.EnumerateFileSystemEntries(emptyWorkspace).Any() ||
            (File.GetAttributes(emptyWorkspace) & FileAttributes.ReparsePoint) != 0 ||
            File.GetUnixFileMode(emptyWorkspace) != PrivateWorkspaceMode)
            throw Refuse("EXT16E001",
                "A pre-existing empty, canonical non-link workspace with mode 0700 is required.");
        if (design.Modules is null || sources.Count != design.Modules.Count ||
            sources.Any(s => s is null) ||
            sources.GroupBy(s => s.ModuleId, StringComparer.Ordinal).Any(g => g.Count() != 1))
            throw Refuse("EXT16E002", "Exactly one module-local input per design module is required.");

        // Freeze complete HWIR before awaiting a tool. The caller may edit its own
        // arrays while the version probe runs; P09 must never observe those edits.
        string designDigest;
        HwDesign frozenDesign;
        HwDesign gateDesign;
        CanonicalHwirSerializer canonicalizer = new CanonicalHwirSerializer();
        try
        {
            designDigest = canonicalizer.ComputeSha256(design);
            byte[] bytes = canonicalizer.Serialize(new HwValidatedDesign(design, designDigest, []));
            frozenDesign = canonicalizer.Deserialize(bytes);
            gateDesign = canonicalizer.Deserialize(bytes);
            if (canonicalizer.ComputeSha256(frozenDesign) != designDigest)
                throw Refuse("EXT16E002", "Canonical round-trip changed the HWIR identity.");
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            throw Refuse("EXT16E002", "HWIR canonical identity refused the supplied design.");
        }
        Dictionary<string, ExternalOptimizationSource> sourceMap = sources.ToDictionary(s => s.ModuleId, StringComparer.Ordinal);
        (string ProfileId, string Extension, string[] VersionArgs) spec = Profile(pin.Kind);
        string pinsDigest = Digest("EXT16/pins/v1", pin.Kind.ToString(), pin.ToolId,
            pin.Revision, pin.ExecutableSha256, pin.VersionOutputSha256,
            pin.TargetSha256, _gate.QualificationSha256, spec.ProfileId,
            string.Join("\u001f", spec.VersionArgs),
            "LANG=C;LC_ALL=C;TZ=UTC;SOURCE_DATE_EPOCH=0");
        foreach (HwModule? module in gateDesign.Modules)
        {
            if (module is null || !sourceMap.TryGetValue(module.Id, out ExternalOptimizationSource? source) ||
                module.Instances.Count != 0 || module.Nodes.OfType<HwInstanceNode>().Any() ||
                !SafeTop(source.Top) || source.ModuleId != module.Id ||
                source.DesignSha256 != designDigest || !Sha(source.Sha256) ||
                source.Text is null || source.Text.Contains('\0'))
                throw Refuse("EXT16E002", "Unsupported hierarchy, source identity or unqualified top.");
            byte[] bytes;
            try { bytes = StrictUtf8.GetBytes(source.Text); }
            catch (EncoderFallbackException)
            {
                throw Refuse("EXT16E002", "Source contains an invalid UTF-16 surrogate.");
            }
            if (bytes.Length is < 1 or > MaximumInputBytes || Hash(bytes) != source.Sha256)
                throw Refuse("EXT16E002", "Source bytes or declared digest were refused.");
            bool authorized;
            try { authorized = _gate.Authorize(gateDesign, module, source); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw Refuse("EXT16E002", "Source gate failed (" + ex.GetType().Name + ").");
            }
            if (!authorized)
                throw Refuse("EXT16E002", "Source closure was not independently authorized.");
        }

        try
        {
            if (canonicalizer.ComputeSha256(gateDesign) != designDigest)
                throw Refuse("EXT16E002", "Source gate mutated its isolated HWIR input.");
        }
        catch (HwCanonicalException)
        {
            throw Refuse("EXT16E002", "Source gate corrupted its isolated HWIR input.");
        }

        // A version probe is mandatory even if all candidate outputs will hit the cache.
        ToolInvocationResult version = await _bridge.InvokeAsync(
            new ToolInvocation(pin.ToolId, spec.VersionArgs, emptyWorkspace, timeout,
                MaxCapturedCharacters: 16_384, Environment: FixedEnvironment), cancellationToken).ConfigureAwait(false);
        RequireToolResult(version, pin);
        if (string.IsNullOrWhiteSpace(version.StandardOutput) ||
            Hash(Encoding.UTF8.GetBytes(version.StandardOutput)) != pin.VersionOutputSha256)
            throw Refuse("EXT16E003", "Tool revision output digest mismatched the pin.");
        if (File.GetUnixFileMode(emptyWorkspace) != PrivateWorkspaceMode ||
            Directory.EnumerateFileSystemEntries(emptyWorkspace).Any())
            throw Refuse("EXT16E004",
                "Version probe modified the private workspace or left side effects.");

        ConcurrentDictionary<string, ExternalOptimizationCandidate> outcomes = new ConcurrentDictionary<string, ExternalOptimizationCandidate>(StringComparer.Ordinal);
        ConcurrentDictionary<string, int> attempts = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        ConcurrentDictionary<string, ExternalOptimizationCandidate> pending = new ConcurrentDictionary<string, ExternalOptimizationCandidate>(StringComparer.Ordinal);
        string optionsDigest = Digest("EXT16/pass-options/v1", pinsDigest, designDigest,
            timeout.Ticks.ToString(CultureInfo.InvariantCulture));

        async Task<HwModule> Worker(HardwareModulePassContext ctx, CancellationToken token)
        {
            ExternalOptimizationSource source = sourceMap[ctx.ModuleId];
            (string? Script, IReadOnlyList<string> Arguments) command = Command(pin.Kind, source.Top);
            string commandDigest = Digest("EXT16/profile-flags/v1",
                string.Join("\u001f", command.Arguments), command.Script ?? "");
            string key = Digest("EXT16/candidate-cache/v1", pinsDigest, designDigest,
                ctx.ModuleId, source.Top, source.Sha256, optionsDigest, commandDigest);
            ExternalOptimizationCandidate candidate;
            if (_cache is not null && _cache.TryGet(key, out ExternalOptimizationCandidate? hit))
            {
                if (hit?.OutputText is null || hit.ModuleId != ctx.ModuleId ||
                    hit.CacheKey != key || hit.InputSha256 != source.Sha256 ||
                    hit.DesignSha256 != designDigest ||
                    hit.ExecutableSha256 != pin.ExecutableSha256 ||
                    !Sha(hit.OutputSha256) || hit.ToolExitCode != 0 ||
                    (hit.ToolAuditSha256 is not null && !Sha(hit.ToolAuditSha256)))
                    throw Refuse("EXT16E006", "Candidate cache identity or pin mismatch.");
                byte[] cachedBytes;
                try { cachedBytes = StrictUtf8.GetBytes(hit.OutputText); }
                catch (EncoderFallbackException)
                {
                    throw Refuse("EXT16E006", "Cached output contains malformed Unicode.");
                }
                if (cachedBytes.Length is < 1 or > MaximumOutputBytes ||
                    Hash(cachedBytes) != hit.OutputSha256 ||
                    hit.Assessment != (hit.OutputSha256 == source.Sha256 ?
                        ExternalOptimizationAssessment.ByteIdentical :
                        ExternalOptimizationAssessment.Unproven))
                    throw Refuse("EXT16E006", "Candidate cache payload or assessment is corrupt.");
                if (_oracle is not null &&
                    await _oracle.RefutesAsync(source.Text, hit.OutputText, token).ConfigureAwait(false))
                    throw Refuse("EXT16E007", "Independent negative oracle refuted a cached candidate.");
                candidate = hit with { CacheHit = true };
            }
            else
            {
                int index = attempts.AddOrUpdate(ctx.ModuleId, 1, (_, old) => old + 1);
                string directory = Path.Combine(emptyWorkspace, key + "-" +
                    index.ToString("D2", CultureInfo.InvariantCulture));
                if (Directory.Exists(directory) || File.Exists(directory))
                    throw Refuse("EXT16E004", "A candidate materialization path already exists.");
                Directory.CreateDirectory(directory);
                File.SetUnixFileMode(directory, PrivateWorkspaceMode);
                string inputPath = Path.Combine(directory, "input." + spec.Extension);
                string outputPath = Path.Combine(directory, "candidate." + spec.Extension);
                await File.WriteAllBytesAsync(inputPath, StrictUtf8.GetBytes(source.Text), token)
                    .ConfigureAwait(false);
                string scriptPath = Path.Combine(directory, "optimize.ys");
                if (command.Script is not null)
                    await File.WriteAllTextAsync(scriptPath,
                        command.Script, StrictUtf8, token).ConfigureAwait(false);

                ToolInvocationResult result = await _bridge.InvokeAsync(
                    new ToolInvocation(pin.ToolId, command.Arguments, directory, timeout,
                        MaxCapturedCharacters: 262_144, Environment: FixedEnvironment), token).ConfigureAwait(false);
                RequireToolResult(result, pin);
                // The generated script is an actual execution input and part of the
                // candidate key. Detect tool-side rewriting, not only RTL mutations.
                if (command.Script is not null &&
                    (!File.Exists(scriptPath) ||
                     (File.GetAttributes(scriptPath) & FileAttributes.ReparsePoint) != 0 ||
                     Hash(await File.ReadAllBytesAsync(scriptPath, token).ConfigureAwait(false)) !=
                     Hash(StrictUtf8.GetBytes(command.Script))))
                    throw Refuse("EXT16E005", "Generated tool script was modified or replaced.");
                if ((File.GetAttributes(inputPath) & FileAttributes.ReparsePoint) != 0 ||
                    Hash(await File.ReadAllBytesAsync(inputPath, token).ConfigureAwait(false)) !=
                    source.Sha256 || !File.Exists(outputPath) ||
                    (File.GetAttributes(outputPath) & FileAttributes.ReparsePoint) != 0)
                    throw Refuse("EXT16E005", "Source mutated or missing/link candidate output.");
                long size = new FileInfo(outputPath).Length;
                if (size is < 1 or > MaximumOutputBytes)
                    throw Refuse("EXT16E005", "Candidate output absent or outside byte budget.");
                byte[] outputBytes = await File.ReadAllBytesAsync(outputPath, token).ConfigureAwait(false);
                if (outputBytes.Length is < 1 or > MaximumOutputBytes)
                    throw Refuse("EXT16E005", "Candidate byte budget violated.");
                string text;
                try { text = StrictUtf8.GetString(outputBytes); }
                catch (DecoderFallbackException)
                {
                    throw Refuse("EXT16E005", "Tool produced non-UTF8 candidate bytes.");
                }
                if (text.Contains('\0'))
                    throw Refuse("EXT16E005", "Tool produced a non-text candidate.");
                string outputHash = Hash(outputBytes);
                if (_oracle is not null &&
                    await _oracle.RefutesAsync(source.Text, text, token).ConfigureAwait(false))
                    throw Refuse("EXT16E007", "Independent negative oracle refuted the candidate.");
                candidate = new ExternalOptimizationCandidate(ctx.ModuleId, key,
                    source.Sha256, outputHash, pin.ExecutableSha256, designDigest,
                    text, outputHash == source.Sha256 ?
                        ExternalOptimizationAssessment.ByteIdentical :
                        ExternalOptimizationAssessment.Unproven, false)
                {
                    ToolExitCode = result.ExitCode,
                    ToolAuditSha256 = result.Audit?.DeterministicDigest
                };
                pending.TryAdd(key, candidate);
            }

            if (outcomes.TryGetValue(ctx.ModuleId, out ExternalOptimizationCandidate? previous))
            {
                if (candidate.OutputSha256 != previous.OutputSha256 ||
                    candidate.OutputText != previous.OutputText)
                    throw Refuse("EXT16E008", "Replayed EDA output is nondeterministic.");
            }
            else if (!outcomes.TryAdd(ctx.ModuleId, candidate))
                throw Refuse("EXT16E008", "Concurrent module replay collision.");
            // No external optimizer is allowed to replace accepted HWIR.
            return ctx.Module;
        }

        ExecutableHardwareModulePass pass = new ExecutableHardwareModulePass(
            new HardwarePassDefinition("ext16-" + pin.Kind.ToString().ToLowerInvariant(),
                HardwarePassDependencyMode.FullyParallel),
            "ext16/v1/" + pin.Revision, optionsDigest, HardwareModulePassEffects.ReadModule,
            Worker);
        // P09 HWIR cache cannot contain side-channel EDA candidate artifacts.
        HardwarePassRunResult run = await new DeterministicHardwarePassExecutor().RunAsync(
            frozenDesign, [pass], new HardwarePassRunOptions(MaxConcurrency: 1,
                ReplayPurePasses: true, WorkerTimeout: timeout), cache: null,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        // Read-only EXT16 must be exactly the canonical original, except P09's
        // documented evidence invalidation. No EDA output is admitted as HWIR.
        string expectedDigest = canonicalizer.ComputeSha256(frozenDesign with { Evidence = [] });
        if (canonicalizer.ComputeSha256(run.CandidateDesign) != expectedDigest)
            throw Refuse("EXT16E009", "P09 candidate unexpectedly changed canonical HWIR.");
        if (File.GetUnixFileMode(emptyWorkspace) != PrivateWorkspaceMode)
            throw Refuse("EXT16E004", "Candidate execution changed workspace permissions.");
        foreach (KeyValuePair<string, ExternalOptimizationCandidate> entry in pending.OrderBy(p => p.Key, StringComparer.Ordinal))
            _cache?.Put(entry.Key, entry.Value);
        return new ExternalOptimizationRun(run, outcomes.Values
            .OrderBy(c => c.ModuleId, StringComparer.Ordinal).ToArray());
    }

    private static (string ProfileId, string Extension, string[] VersionArgs) Profile(
        ExternalOptimizerKind kind) => kind switch
    {
        ExternalOptimizerKind.Circt => ("circt-opt/canonicalize-cse/v1", "mlir", ["--version"]),
        ExternalOptimizerKind.Yosys => ("yosys/read-proc-opt-write/v1", "v", ["-V"]),
        ExternalOptimizerKind.Abc => ("abc/read-strash-dc2-write/v1", "blif", ["-c", "version"]),
        _ => throw Refuse("EXT16E001", "Unsupported optimizer kind.")
    };

    // Both argv and script bytes are part of the candidate cache key. A code change
    // to flags therefore invalidates old candidate bytes without depending on a
    // manually bumped pass label.
    private static (string? Script, IReadOnlyList<string> Arguments) Command(
        ExternalOptimizerKind kind, string top) => kind switch
    {
        ExternalOptimizerKind.Yosys =>
            ("read_verilog -sv input.v\nhierarchy -check -top " + top +
             "\nproc\nopt\nwrite_verilog -noattr candidate.v\n",
             new string[] { "-Q", "-T", "-s", "optimize.ys" }),
        ExternalOptimizerKind.Abc =>
            (null, new string[] { "-c",
                "read_blif input.blif; strash; dc2; write_blif candidate.blif" }),
        ExternalOptimizerKind.Circt =>
            (null, new string[] { "input.mlir", "--canonicalize", "--cse",
                "-o", "candidate.mlir" }),
        _ => throw Refuse("EXT16E001", "Unsupported optimizer kind.")
    };

    private static void RequireToolResult(ToolInvocationResult result, ExternalOptimizerPin pin)
    {
        if (result is null || result.ToolId != pin.ToolId ||
            result.ExecutableSha256 != pin.ExecutableSha256)
            throw Refuse("EXT16E003", "ToolBridge executable pin/identity mismatched.");
        if (!result.Succeeded)
            throw Refuse("EXT16E005", "Tool exited nonzero or truncated diagnostic output.");
    }

    private static bool Sha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool SafeId(string? value) => value is { Length: > 0 and <= 128 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');
    private static bool SafeTop(string? value) => value is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string Digest(params string[] values)
    {
        using MemoryStream stream = new MemoryStream();
        foreach (string value in values)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            stream.Write(length);
            stream.Write(bytes);
        }
        return Hash(stream.ToArray());
    }

    private static HardwarePassExecutionException Refuse(string code, string reason) =>
        new(code, reason);
}
