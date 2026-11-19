using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;

namespace CircuitWeave.ToolBridge.External;

/// <summary>A complete, explicit, hashed input file; never a directory/glob or a fetched dependency.</summary>
public sealed record ExternalInputIdentity(string Role, string RelativePath,
    string Format, long SizeBytes, string Sha256);

/// <summary>Immutable data-only decision, NOT an execution permit or evidence of hardware equivalence.</summary>
public sealed class ExternalPlannedAction
{
    public string ProfileDigest { get; }
    public string ActionId { get; }
    public string CapabilityId { get; }
    public string ActionDigest { get; }
    public string ExpectedRunnerInvocationDigest { get; }
    public PinnedTool Pin { get; }
    public ExternalActionBudget Budget { get; }
    public ImmutableArray<ExternalInputIdentity> Inputs { get; }
    public ToolInvocation Invocation { get; }

    internal ExternalPlannedAction(ExternalToolProfile profile, ExternalActionDefinition action,
        ImmutableArray<ExternalInputIdentity> inputs, ToolInvocation invocation, string digest)
    {
        ProfileDigest = profile.Digest;
        ActionId = action.Id;
        CapabilityId = action.CapabilityId;
        ActionDigest = digest;
        Pin = profile.Pin;
        Budget = action.Budget;
        Inputs = inputs;
        Invocation = invocation;
        ExpectedRunnerInvocationDigest = ToolInvocationFingerprint.InvocationDigest(
            Pin.Id, Pin.ExecutablePath, Pin.Sha256, invocation.Arguments,
            invocation.WorkingDirectory, invocation.Environment ?? new Dictionary<string, string>(),
            invocation.Timeout, invocation.MaxCapturedCharacters);
    }
}

/// <summary>
/// Preflight/observation adapter for IHardwareToolBridge. Does not run a process itself.
/// CPU/RSS/kernel isolation is absent from the existing bridge: ExecuteApprovedAsync
/// must refuse instead of pretending that the declared bounds are enforced.
/// </summary>
public sealed class ExternalToolActionPlanner
{
    private readonly IHardwareToolBridge _bridge;

    public ExternalToolActionPlanner(IHardwareToolBridge existingBridge) =>
        _bridge = existingBridge ?? throw new ArgumentNullException(nameof(existingBridge));

    public async Task<ExternalPlannedAction> PlanAsync(ExternalToolProfile profile,
        string actionId, string workingDirectory, IEnumerable<ExternalInputIdentity> inputClosure,
        IReadOnlyDictionary<string, string>? environment = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(profile);
        if (!OperatingSystem.IsLinux() || profile.OperatingSystem != "linux")
            throw new ExternalToolRefusal("CW-EXT01-OS", "Only reviewed Linux tool profiles are supported.");
        ExternalActionDefinition action = profile.Actions.SingleOrDefault(a => a.Id == actionId)
            ?? throw new ExternalToolRefusal("CW-EXT01-CAP", "Unknown action/capability.");
        if (!profile.Capabilities.Any(c => c.CapabilityId == action.CapabilityId &&
            c.PlatformConstraint == "linux" && c.InputFormats.Contains(action.InputFormat) &&
            c.OutputFormats.Contains(action.OutputFormat)))
            throw new ExternalToolRefusal("CW-EXT01-CAP", "Unknown capability/format.");
        if (inputClosure is null)
            throw new ExternalToolRefusal("CW-EXT01-INPUT", "Missing input closure.");
        // Bound enumeration before materialization; an infinite/untrusted iterator must not hang preflight.
        ExternalInputIdentity[] inputs = inputClosure.Take(65).ToArray();
        if (inputs.Length is < 1 or > 64 || inputs.Any(f => f is null) ||
            inputs.Select(f => f.Role).Distinct(StringComparer.Ordinal).Count() != inputs.Length ||
            inputs.Any(f => f.SizeBytes is < 0 or > 64L * 1024 * 1024) ||
            inputs.Sum(f => f.SizeBytes) > 64L * 1024 * 1024)
            throw new ExternalToolRefusal("CW-EXT01-INPUT", "Closure size or role count rejected.");
        string cwd = RequireCanonicalDirectory(workingDirectory);
        foreach (ExternalInputIdentity? input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ExternalProfileRules.ValidId(input.Role) ||
                input.Format != action.InputFormat || !ExternalProfileRules.ValidSha(input.Sha256) ||
                input.SizeBytes is < 0 or > 64L * 1024 * 1024 ||
                !ValidRelativePath(input.RelativePath) ||
                ExternalProfileRules.IsScriptPath(input.RelativePath))
                throw new ExternalToolRefusal("CW-EXT01-INPUT", "Malformed input identity or forbidden script.");
            string absolute = Path.GetFullPath(Path.Combine(cwd, input.RelativePath));
            if (!IsUnder(cwd, absolute))
                throw new ExternalToolRefusal("CW-EXT01-INPUT", "Input leaves closed workspace.");
            RequireNoLinks(cwd, absolute);
            try
            {
                await using FileStream stream = ExternalLinuxInputFile.OpenRegularRead(cwd, input.RelativePath, input.SizeBytes);
                string hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken))
                    .ToLowerInvariant();
                if (stream.Position != input.SizeBytes || stream.Length != input.SizeBytes ||
                    !string.Equals(hash, input.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new ExternalToolRefusal("CW-EXT01-DRIFT", "Input length or bytes changed during read.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new ExternalToolRefusal("CW-EXT01-INPUT", "Input file unreadable or unavailable.");
            }
        }

        ImmutableArray<ExternalInputIdentity> ordered = inputs.OrderBy(f => f.Role, StringComparer.Ordinal)
            .Select(f => f with { Sha256 = f.Sha256.ToLowerInvariant() }).ToImmutableArray();
        Dictionary<string, string> substitutions = ordered.ToDictionary(f => "@input:" + f.Role,
            f => Path.Combine(cwd, f.RelativePath), StringComparer.Ordinal);
        HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
        ImmutableArray<string>.Builder argv = ImmutableArray.CreateBuilder<string>();
        foreach (string token in action.Argv)
        {
            if (token.StartsWith("@input:", StringComparison.Ordinal))
            {
                if (!substitutions.TryGetValue(token, out string? absolute) || !used.Add(token))
                    throw new ExternalToolRefusal("CW-EXT01-INPUT", "Unbound or duplicate input placeholder.");
                argv.Add(absolute);
            }
            else argv.Add(token);
        }
        if (used.Count != ordered.Length)
            throw new ExternalToolRefusal("CW-EXT01-INPUT", "All input identities must bind exactly once.");
        ImmutableSortedDictionary<string, string> env = ValidateEnvironment(environment);
        ToolInvocation invocation = new ToolInvocation(profile.Pin.Id, argv.ToImmutable(), cwd,
            action.Budget.WallTime, action.Budget.MaxCapturedCharacters, env);
        List<string> fields = new List<string> { profile.Digest, action.Id, action.CapabilityId,
            cwd, action.InputFormat, action.OutputFormat,
            action.Budget.WallTime.Ticks.ToString(CultureInfo.InvariantCulture),
            action.Budget.MaxCpuMilliseconds.ToString(CultureInfo.InvariantCulture),
            action.Budget.MaxResidentBytes.ToString(CultureInfo.InvariantCulture),
            action.Budget.MaxCapturedCharacters.ToString(CultureInfo.InvariantCulture),
            ordered.Length.ToString(CultureInfo.InvariantCulture) };
        foreach (ExternalInputIdentity? input in ordered)
        {
            fields.Add(input.Role);
            fields.Add(input.RelativePath);
            fields.Add(input.Format);
            fields.Add(input.SizeBytes.ToString(CultureInfo.InvariantCulture));
            fields.Add(input.Sha256);
        }
        fields.Add(invocation.Arguments.Count.ToString(CultureInfo.InvariantCulture));
        fields.AddRange(invocation.Arguments);
        fields.Add(env.Count.ToString(CultureInfo.InvariantCulture));
        foreach (KeyValuePair<string, string> pair in env)
        {
            fields.Add(pair.Key);
            fields.Add(pair.Value);
        }
        string digest = ExternalProfileRules.Digest("cw-ext01-action/v1", fields);
        return new ExternalPlannedAction(profile, action, ordered, invocation, digest);
    }

    /// <summary>
    /// Explicit approved-launch boundary. Revalidates frozen source bytes and the Linux
    /// executable pin AFTER approval, then refuses until a reviewed OS isolation driver
    /// can enforce every mandatory limit. Preflight alone is not an execution permit.
    /// </summary>
    public async Task<ExternalToolObservation> ExecuteApprovedAsync(ExternalPlannedAction plan,
        string approvedActionDigest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(plan.ActionDigest, approvedActionDigest, StringComparison.Ordinal))
            throw new ExternalToolRefusal("CW-EXT01-APPROVAL", "Approved digest does not match exact plan.");
        // Check actual bytes at the last possible approval boundary. These checks are
        // NOT atomic with an eventual exec and cannot replace fd-backed read-only mounts.
        await ApprovedExecutionPreflight.RevalidateAsync(plan, cancellationToken)
            .ConfigureAwait(false);
        // Do not invoke _bridge until an OS-specific driver has proven process-tree,
        // CPU/RSS, no-network, read-only mounts, output-file bounds and kill semantics.
        throw new ExternalToolRefusal("CW-EXT01-ISOLATION",
            "OS-enforced CPU/RSS, descendants, no-network and immutable input mounts are not attested.");
    }

    /// <summary>Verify runner audit and return only an untrusted raw process observation.</summary>
    public static ExternalToolObservation Observe(ExternalPlannedAction plan, ToolInvocationResult result)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(result);
        ToolAuditRecord? audit = result.Audit;
        if (result.ToolId != plan.Pin.Id ||
            !string.Equals(result.ExecutableSha256, plan.Pin.Sha256, StringComparison.OrdinalIgnoreCase) ||
            audit is null || audit.ToolId != plan.Pin.Id ||
            !string.Equals(audit.ExecutableSha256, plan.Pin.Sha256, StringComparison.OrdinalIgnoreCase) ||
            audit.InputSha256 != plan.ExpectedRunnerInvocationDigest ||
            audit.StdoutSha256 != ToolInvocationFingerprint.TextDigest(result.StandardOutput) ||
            audit.StderrSha256 != ToolInvocationFingerprint.TextDigest(result.StandardError) ||
            audit.ExitCode != result.ExitCode ||
            audit.OutputTruncated != result.OutputTruncated ||
            result.OutputTruncated || result.ExitCode != 0 ||
            audit.DiagnosticCode != ToolBridgeDiagnosticCodes.Success)
            throw new ExternalToolRefusal("CW-EXT01-OUTCOME",
                "Nonzero/truncated/mismatched/unaudited tool process is not admitted.");
        return new ExternalToolObservation(plan.CapabilityId, audit.InputSha256,
            result.ExitCode, result.OutputTruncated, [], ToolBridgeDiagnosticCodes.Success);
        // Empty artifact list intentionally: future output-file qualification must independently hash bytes.
    }

    private static ImmutableSortedDictionary<string, string> ValidateEnvironment(
        IReadOnlyDictionary<string, string>? environment)
    {
        ImmutableSortedDictionary<string, string>.Builder builder = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        if (environment is null) return builder.ToImmutable();
        if (environment.Count > 4)
            throw new ExternalToolRefusal("CW-EXT01-ENV", "Too many environment entries.");
        foreach (KeyValuePair<string, string> pair in environment)
        {
            bool allowed = pair.Key switch
            {
                "LANG" or "LC_ALL" => pair.Value is "C" or "POSIX" or "C.UTF-8" or "en_US.UTF-8",
                "TZ" => pair.Value is "UTC" or "Etc/UTC",
                "SOURCE_DATE_EPOCH" => pair.Value is { Length: > 0 and <= 20 } &&
                    pair.Value.All(char.IsAsciiDigit) &&
                    long.TryParse(pair.Value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
                _ => false
            };
            if (!allowed) throw new ExternalToolRefusal("CW-EXT01-ENV", "Environment not qualified.");
            builder.Add(pair.Key, pair.Value);
        }
        return builder.ToImmutable();
    }

    internal static string RequireCanonicalDirectory(string directory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) ||
                Path.GetFullPath(directory) != directory || !Directory.Exists(directory))
                throw new ExternalToolRefusal("CW-EXT01-PATH", "Canonical existing absolute directory required.");
            string cursor = directory;
            while (true)
            {
                if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                    throw new ExternalToolRefusal("CW-EXT01-PATH", "Directory symlink is forbidden.");
                DirectoryInfo? parent = Directory.GetParent(cursor);
                if (parent is null) break;
                cursor = parent.FullName;
            }
            return directory;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ExternalToolRefusal("CW-EXT01-PATH", "Invalid or inaccessible working directory.");
        }
    }

    private static bool ValidRelativePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.Length <= 4096 &&
        !path.Contains('\\') && !path.Contains('\0') && !path.Contains(':') &&
        !path.StartsWith('/') && !path.Contains("//", StringComparison.Ordinal) &&
        path.Split('/').All(part => part is not ("" or "." or ".."));

    internal static bool IsUnder(string directory, string file) =>
        file.StartsWith(directory.TrimEnd('/') + "/", StringComparison.Ordinal);

    internal static void RequireNoLinks(string root, string file)
    {
        try
        {
            string relative = Path.GetRelativePath(root, file);
            string cursor = root;
            foreach (string component in relative.Split('/'))
            {
                cursor = Path.Combine(cursor, component);
                if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                    throw new ExternalToolRefusal("CW-EXT01-PATH", "Input symlink is forbidden.");
            }
            if ((File.GetAttributes(file) & FileAttributes.Directory) != 0)
                throw new ExternalToolRefusal("CW-EXT01-INPUT", "Input must be a regular file.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ExternalToolRefusal("CW-EXT01-INPUT", "Missing, inaccessible or invalid input file.");
        }
    }
}
