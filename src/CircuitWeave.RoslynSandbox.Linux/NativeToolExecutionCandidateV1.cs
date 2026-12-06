using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.RoslynSandbox.Linux;

/// <summary>
/// Describes a bounded native-tool invocation. This contract does not launch a tool and a
/// successful check is not execution approval or an isolation qualification.
/// </summary>
public sealed record NativeToolExecutionPlanV1(
    string Schema,
    string RunId,
    string ToolId,
    string ExecutablePath,
    string ExecutableRoot,
    string ExecutableSha256,
    string WorkingDirectory,
    string WorkRoot,
    string InputPath,
    string InputSha256,
    string OutputPath,
    long MaximumOutputBytes,
    int MaximumDurationMilliseconds,
    long MaximumCpuQuotaMicros,
    long MaximumMemoryBytes,
    int MaximumProcessCount);

/// <summary>Externally pinned claims about the isolation host for one exact plan.</summary>
public sealed record NativeToolIsolationAttestationV1(
    string Schema,
    string RunId,
    string PlanSha256,
    string DriverId,
    string DriverSha256,
    long CpuQuotaMicros,
    long MemoryMaxBytes,
    int PidsMax,
    long MaximumOutputBytes,
    int MaximumDurationMilliseconds,
    bool NetworkDenied,
    bool InputsReadOnly,
    bool DescendantsContained,
    bool CleanupQuarantineAvailable,
    string ObservedUtc,
    string ExpiresUtc);

/// <summary>A bounded, run-bound report from a native executor; it is not self-authenticating.</summary>
public sealed record NativeToolExecutionReceiptV1(
    string Schema,
    string RunId,
    string PlanSha256,
    string AttestationSha256,
    string ExecutableSha256,
    string InputSha256,
    string OutputSha256,
    long OutputBytes,
    int ExitCode,
    int ElapsedMilliseconds,
    bool NetworkDenied,
    bool InputsReadOnly,
    bool DescendantsReaped,
    bool CleanupSucceeded,
    string Status);

/// <summary>
/// Pins that must come from reviewed deployment/verification configuration, not from a plan or
/// receipt. The API only compares bytes to these pins; it does not authenticate their authority.
/// </summary>
public sealed record NativeToolExecutionTrustedPinsV1(
    string IsolationDriverId,
    string IsolationDriverSha256,
    string AttestationSha256,
    string ReceiptSha256,
    int MaximumReceiptBytes = 16 * 1024);

/// <summary>Opaque result produced only after exact plan and attestation validation.</summary>
public sealed class NativeToolExecutionPlanValidationV1
{
    internal NativeToolExecutionPlanValidationV1(string planSha256, string attestationSha256,
        NativeToolExecutionPlanV1 plan, NativeToolIsolationAttestationV1 attestation)
    {
        PlanSha256 = planSha256;
        AttestationSha256 = attestationSha256;
        Plan = plan;
        Attestation = attestation;
    }

    /// <summary>Canonical plan digest.</summary>
    public string PlanSha256 { get; }
    /// <summary>Externally pinned attestation digest.</summary>
    public string AttestationSha256 { get; }
    /// <summary>Validated immutable plan.</summary>
    public NativeToolExecutionPlanV1 Plan { get; }
    /// <summary>Validated, externally pinned isolation claims.</summary>
    public NativeToolIsolationAttestationV1 Attestation { get; }
}

/// <summary>
/// Fail-closed plan and receipt checks for a future CW-INT-14 executor. There is deliberately no
/// Process.Start, ToolBridge call, or RTL publication API in this type.
/// </summary>
public static class NativeToolExecutionCandidateVerifierV1
{
    /// <summary>Versioned plan schema identifier.</summary>
    public const string PlanSchema = "circuitweave.native-tool-execution-plan/v1";
    /// <summary>Versioned isolation attestation schema identifier.</summary>
    public const string AttestationSchema = "circuitweave.native-tool-isolation-attestation/v1";
    /// <summary>Versioned execution receipt schema identifier.</summary>
    public const string ReceiptSchema = "circuitweave.native-tool-execution-receipt/v1";
    private const long MaximumOutputLimit = 1L << 30;
    private const int MaximumDurationLimit = 15 * 60 * 1000;
    private const long MaximumCpuQuotaLimitMicros = 64_000_000;
    private const long MaximumMemoryLimitBytes = 16L << 30;
    private const int MaximumProcessCountLimit = 4096;
    private static readonly TimeSpan MaximumAttestationLifetime = TimeSpan.FromMinutes(15);
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false
    };

    /// <summary>Validates exact plan, executable, input, and externally pinned attestation bytes.</summary>
    public static NativeToolExecutionPlanValidationV1 ValidatePlan(
        NativeToolExecutionPlanV1 plan,
        ReadOnlySpan<byte> attestationBytes,
        NativeToolExecutionTrustedPinsV1 trustedPins)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(trustedPins);
        ValidateTrustedPins(trustedPins, requireReceiptPin: false);
        if (plan.Schema != PlanSchema || !Token(plan.RunId, 128) || !Token(plan.ToolId, 128) ||
            !Sha256(plan.ExecutableSha256) || !Sha256(plan.InputSha256) ||
            plan.MaximumOutputBytes is < 1 or > MaximumOutputLimit ||
            plan.MaximumDurationMilliseconds is < 1 or > MaximumDurationLimit ||
            plan.MaximumCpuQuotaMicros is < 1_000 or > MaximumCpuQuotaLimitMicros ||
            plan.MaximumMemoryBytes is < 1 or > MaximumMemoryLimitBytes ||
            plan.MaximumProcessCount is < 1 or > MaximumProcessCountLimit)
            throw Refuse("PlanFieldsInvalid");

        string executableRoot = ExistingDirectory(plan.ExecutableRoot);
        string workRoot = ExistingDirectory(plan.WorkRoot);
        string executablePath = ExistingFile(plan.ExecutablePath);
        string inputPath = ExistingFile(plan.InputPath);
        string workingDirectory = ExistingDirectory(plan.WorkingDirectory);
        string outputPath = CanonicalPath(plan.OutputPath);
        EnsureNoReparse(Path.GetPathRoot(executableRoot)!, executableRoot);
        EnsureNoReparse(Path.GetPathRoot(workRoot)!, workRoot);
        RequireContained(executableRoot, executablePath);
        RequireContained(workRoot, workingDirectory);
        RequireContained(workRoot, inputPath);
        RequireContained(workRoot, outputPath);
        EnsureNoReparse(executableRoot, executablePath);
        EnsureNoReparse(workRoot, workingDirectory);
        EnsureNoReparse(workRoot, inputPath);
        EnsureNoReparse(workRoot, Path.GetDirectoryName(outputPath)!);
        if (File.Exists(outputPath) || Directory.Exists(outputPath)) throw Refuse("OutputAlreadyExists");

        RequireHash(executablePath, plan.ExecutableSha256, "ExecutablePinMismatch");
        RequireHash(inputPath, plan.InputSha256, "InputPinMismatch");

        if (attestationBytes.IsEmpty || attestationBytes.Length > 64 * 1024)
            throw Refuse("AttestationMissingOrOversized");
        string attestationSha = Hash(attestationBytes);
        if (!FixedEquals(attestationSha, trustedPins.AttestationSha256))
            throw Refuse("AttestationPinMismatch");
        NativeToolIsolationAttestationV1 attestation = DeserializeCanonical<NativeToolIsolationAttestationV1>(attestationBytes);
        string planSha = Hash(CanonicalBytes(plan));
        ValidateAttestation(plan, attestation, trustedPins, planSha, DateTimeOffset.UtcNow);
        return new NativeToolExecutionPlanValidationV1(planSha, attestationSha, plan, attestation);
    }

    /// <summary>
    /// Validates a receipt against external receipt/attestation pins and exact on-disk bytes.
    /// Caller must supply the externally approved receipt digest; receipt contents alone confer no trust.
    /// </summary>
    public static NativeToolExecutionReceiptV1 ValidateReceipt(
        NativeToolExecutionPlanValidationV1 validatedPlan,
        ReadOnlySpan<byte> receiptBytes,
        NativeToolExecutionTrustedPinsV1 trustedPins)
    {
        ArgumentNullException.ThrowIfNull(validatedPlan);
        ArgumentNullException.ThrowIfNull(trustedPins);
        ValidateTrustedPins(trustedPins, requireReceiptPin: true);
        if (!FixedEquals(trustedPins.AttestationSha256, validatedPlan.AttestationSha256) ||
            trustedPins.IsolationDriverId != validatedPlan.Attestation.DriverId ||
            !FixedEquals(trustedPins.IsolationDriverSha256, validatedPlan.Attestation.DriverSha256))
            throw Refuse("TrustedPinsChangedAfterPlanValidation");
        if (receiptBytes.IsEmpty || receiptBytes.Length > trustedPins.MaximumReceiptBytes)
            throw Refuse("ReceiptMissingOrOversized");
        string receiptSha = Hash(receiptBytes);
        if (!FixedEquals(receiptSha, trustedPins.ReceiptSha256)) throw Refuse("ReceiptPinMismatch");
        NativeToolExecutionReceiptV1 receipt = DeserializeCanonical<NativeToolExecutionReceiptV1>(receiptBytes);
        NativeToolExecutionPlanV1 plan = validatedPlan.Plan;
        if (receipt.Schema != ReceiptSchema || receipt.Status != "Completed" || receipt.ExitCode != 0 ||
            receipt.RunId != plan.RunId || !FixedEquals(receipt.PlanSha256, validatedPlan.PlanSha256) ||
            !FixedEquals(receipt.AttestationSha256, validatedPlan.AttestationSha256) ||
            !FixedEquals(receipt.ExecutableSha256, plan.ExecutableSha256) ||
            !FixedEquals(receipt.InputSha256, plan.InputSha256) ||
            receipt.OutputBytes < 0 || receipt.OutputBytes > plan.MaximumOutputBytes ||
            receipt.ElapsedMilliseconds < 0 || receipt.ElapsedMilliseconds > plan.MaximumDurationMilliseconds ||
            !receipt.NetworkDenied || !receipt.InputsReadOnly || !receipt.DescendantsReaped || !receipt.CleanupSucceeded ||
            !Sha256(receipt.OutputSha256))
            throw Refuse("ReceiptScopeOrOutcomeMismatch");

        string executablePath = ExistingFile(plan.ExecutablePath);
        string inputPath = ExistingFile(plan.InputPath);
        string outputPath = ExistingFile(plan.OutputPath);
        EnsureNoReparse(ExistingDirectory(plan.ExecutableRoot), executablePath);
        EnsureNoReparse(ExistingDirectory(plan.WorkRoot), inputPath);
        EnsureNoReparse(ExistingDirectory(plan.WorkRoot), outputPath);
        RequireHash(executablePath, plan.ExecutableSha256, "ExecutableChangedAfterRun");
        RequireHash(inputPath, plan.InputSha256, "InputChangedAfterRun");
        var output = new FileInfo(outputPath);
        if (output.Length != receipt.OutputBytes || output.Length > plan.MaximumOutputBytes)
            throw Refuse("OutputSizeMismatch");
        RequireHash(outputPath, receipt.OutputSha256, "OutputHashMismatch");
        return receipt;
    }

    /// <summary>Produces canonical bytes for owner-controlled fixture and receipt workflows.</summary>
    public static byte[] SerializeCanonical<T>(T value) where T : notnull => CanonicalBytes(value);

    private static void ValidateAttestation(NativeToolExecutionPlanV1 plan,
        NativeToolIsolationAttestationV1 value, NativeToolExecutionTrustedPinsV1 pins, string planSha,
        DateTimeOffset validationTimeUtc)
    {
        if (value.Schema != AttestationSchema || value.RunId != plan.RunId ||
            !FixedEquals(value.PlanSha256, planSha) || value.DriverId != pins.IsolationDriverId ||
            !FixedEquals(value.DriverSha256, pins.IsolationDriverSha256) ||
            value.CpuQuotaMicros is < 1_000 || value.CpuQuotaMicros > plan.MaximumCpuQuotaMicros ||
            value.MemoryMaxBytes is < 1 || value.MemoryMaxBytes > plan.MaximumMemoryBytes ||
            value.PidsMax is < 1 || value.PidsMax > plan.MaximumProcessCount ||
            value.MaximumOutputBytes is < 1 || value.MaximumOutputBytes > plan.MaximumOutputBytes ||
            value.MaximumDurationMilliseconds is < 1 || value.MaximumDurationMilliseconds > plan.MaximumDurationMilliseconds ||
            !value.NetworkDenied || !value.InputsReadOnly || !value.DescendantsContained ||
            !value.CleanupQuarantineAvailable)
            throw Refuse("AttestationScopeOrControlsMismatch");
        if (!DateTimeOffset.TryParse(value.ObservedUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out DateTimeOffset observed) ||
            !DateTimeOffset.TryParse(value.ExpiresUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out DateTimeOffset expires) ||
            observed > validationTimeUtc || expires < validationTimeUtc || expires <= observed ||
            expires - observed > MaximumAttestationLifetime ||
            expires - validationTimeUtc < TimeSpan.FromMilliseconds(plan.MaximumDurationMilliseconds))
            throw Refuse("AttestationStaleOrInvalid");
    }

    private static void ValidateTrustedPins(NativeToolExecutionTrustedPinsV1 pins, bool requireReceiptPin)
    {
        if (!Token(pins.IsolationDriverId, 128) || !Sha256(pins.IsolationDriverSha256) ||
            !Sha256(pins.AttestationSha256) || (requireReceiptPin && !Sha256(pins.ReceiptSha256)) ||
            pins.MaximumReceiptBytes is < 1 or > 64 * 1024)
            throw Refuse("TrustedPinsInvalid");
    }

    private static T DeserializeCanonical<T>(ReadOnlySpan<byte> bytes) where T : class
    {
        try
        {
            T value = JsonSerializer.Deserialize<T>(bytes, StrictJson) ?? throw Refuse("JsonNull");
            if (!bytes.SequenceEqual(CanonicalBytes(value))) throw Refuse("JsonNotCanonical");
            return value;
        }
        catch (JsonException) { throw Refuse("JsonMalformed"); }
    }

    private static byte[] CanonicalBytes<T>(T value) where T : notnull => JsonSerializer.SerializeToUtf8Bytes(value, StrictJson);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static string HashFile(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    private static void RequireHash(string path, string expected, string reason)
    {
        if (!FixedEquals(HashFile(path), expected)) throw Refuse(reason);
    }
    private static bool FixedEquals(string left, string right) =>
        left.Length == right.Length && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(left.ToLowerInvariant()),
            System.Text.Encoding.ASCII.GetBytes(right.ToLowerInvariant()));
    private static bool Sha256(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    private static bool Token(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= maximum && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    private static string ExistingDirectory(string path)
    {
        string canonical = CanonicalPath(path);
        if (!Directory.Exists(canonical)) throw Refuse("RequiredDirectoryMissing");
        return canonical;
    }
    private static string ExistingFile(string path)
    {
        string canonical = CanonicalPath(path);
        if (!File.Exists(canonical)) throw Refuse("RequiredFileMissing");
        return canonical;
    }
    private static string CanonicalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) throw Refuse("PathNotAbsolute");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    private static void RequireContained(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, PathComparison) ||
            relative.StartsWith(".." + Path.AltDirectorySeparatorChar, PathComparison))
            throw Refuse("PathEscapesBoundedRoot");
    }
    private static void EnsureNoReparse(string root, string path)
    {
        RequireContained(root, path);
        string current = path;
        while (true)
        {
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw Refuse("ReparsePointInBoundedPath");
            if (PathEquals(current, root)) return;
            string? parent = Directory.GetParent(current)?.FullName;
            if (parent is null) throw Refuse("PathAncestryIncomplete");
            current = parent;
        }
    }
    private static bool PathEquals(string left, string right) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), PathComparison);
    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static InvalidOperationException Refuse(string reason) => new("CW-NATIVE-CANDIDATE-" + reason);
}
