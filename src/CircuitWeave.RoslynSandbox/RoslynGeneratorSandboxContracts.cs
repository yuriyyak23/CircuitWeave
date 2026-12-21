using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;
using System.Text;

[assembly: InternalsVisibleTo("CircuitWeave.Frontend.Roslyn")]

namespace CircuitWeave.RoslynSandbox;

/// <summary>
/// Immutable, byte-oriented input to the isolated Roslyn generator stage. This contract
/// contains no host filesystem paths and does not authorize execution or admit its output.
/// </summary>
public sealed class RoslynGeneratorSandboxRequest
{
    public const string SchemaId = "circuitweave.roslyn-generator-sandbox-request/v4";
    public const long MaximumFrozenInputBytes = 512L * 1024 * 1024;

    public string Schema { get; }
    public RoslynSandboxBlob Profile { get; }
    public ImmutableArray<RoslynSandboxBlob> Sources { get; }
    public ImmutableArray<RoslynSandboxBlob> References { get; }
    public ImmutableArray<RoslynSandboxBlob> Analyzers { get; }
    /// <summary>Package compile images available only for resolving analyzer dependencies; never discovered as generators.</summary>
    public ImmutableArray<RoslynSandboxBlob> AnalyzerDependencies { get; }
    public ImmutableArray<RoslynSandboxBlob> AdditionalFiles { get; }
    public ImmutableArray<RoslynSandboxBlob> AnalyzerConfigs { get; }
    /// <summary>Exact Csc embedded-source payloads retained for later emit; not consumed by GeneratorDriver.</summary>
    public ImmutableArray<RoslynSandboxBlob> EmbeddedFiles { get; }
    public RoslynSandboxPin Roslyn { get; }
    public RoslynSandboxPin Runtime { get; }
    public RoslynSandboxPin Driver { get; }
    public RoslynSandboxLimits Limits { get; }
    public string RequestDigest { get; }

    public RoslynGeneratorSandboxRequest(
        RoslynSandboxBlob profile,
        IEnumerable<RoslynSandboxBlob> sources,
        IEnumerable<RoslynSandboxBlob> references,
        IEnumerable<RoslynSandboxBlob> analyzers,
        IEnumerable<RoslynSandboxBlob> additionalFiles,
        RoslynSandboxPin roslyn,
        RoslynSandboxPin runtime,
        RoslynSandboxPin driver,
        RoslynSandboxLimits limits,
        IEnumerable<RoslynSandboxBlob>? analyzerConfigs = null,
        IEnumerable<RoslynSandboxBlob>? embeddedFiles = null,
        IEnumerable<RoslynSandboxBlob>? analyzerDependencies = null)
    {
        Profile = CloneRequired(profile, "profile");
        long totalBytes = Profile.Length;
        if (Profile.Length > 1 * 1024 * 1024) Reject("Compiler profile exceeds 1 MiB.");
        Sources = Freeze(sources, "sources", 1, 2048, 16 * 1024 * 1024, ref totalBytes);
        References = Freeze(references, "references", 1, 2048, 64 * 1024 * 1024, ref totalBytes);
        Analyzers = Freeze(analyzers, "analyzers", 0, 256, 64 * 1024 * 1024, ref totalBytes);
        AnalyzerDependencies = Freeze(analyzerDependencies ?? [], "analyzer-dependencies", 0, 2048,
            32 * 1024 * 1024, ref totalBytes);
        AdditionalFiles = Freeze(additionalFiles, "additional", 0, 2048, 16 * 1024 * 1024, ref totalBytes);
        AnalyzerConfigs = Freeze(analyzerConfigs ?? [], "analyzer-configs", 0, 256, 4 * 1024 * 1024, ref totalBytes);
        EmbeddedFiles = Freeze(embeddedFiles ?? [], "embedded", 0, 256, 16 * 1024 * 1024, ref totalBytes);
        Roslyn = ValidatePin(roslyn, "Roslyn");
        Runtime = ValidatePin(runtime, "runtime");
        Driver = ValidatePin(driver, "sandbox driver");
        Limits = ValidateLimits(limits);
        ValidateCategory(Profile, "profile");
        ValidateCategory(Sources, "sources");
        ValidateCategory(References, "references");
        ValidateCategory(Analyzers, "analyzers");
        ValidateCategory(AnalyzerDependencies, "analyzer-dependencies");
        ValidateCategory(AdditionalFiles, "additional");
        ValidateCategory(AnalyzerConfigs, "analyzer-configs");
        ValidateCategory(EmbeddedFiles, "embedded");

        ImmutableArray<string> paths = ImmutableArray.Create(Profile)
            .AddRange(Sources).AddRange(References).AddRange(Analyzers).AddRange(AnalyzerDependencies)
            .AddRange(AdditionalFiles).AddRange(AnalyzerConfigs).AddRange(EmbeddedFiles)
            .Select(x => x.SandboxRelativePath).ToImmutableArray();
        if (paths.Distinct(StringComparer.Ordinal).Count() != paths.Length ||
            paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length)
            Reject("Input sandbox paths must be unique under ordinal and case-insensitive comparison.");

        Schema = SchemaId;
        RequestDigest = ComputeDigest();
    }

    private string ComputeDigest()
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Add(hash, SchemaId);
        Add(hash, Profile.SandboxRelativePath); Add(hash, Profile.Sha256);
        AddFiles(hash, Sources); AddFiles(hash, References); AddFiles(hash, Analyzers); AddFiles(hash, AnalyzerDependencies);
        AddFiles(hash, AdditionalFiles); AddFiles(hash, AnalyzerConfigs); AddFiles(hash, EmbeddedFiles);
        Add(hash, Roslyn.Id); Add(hash, Roslyn.Sha256);
        Add(hash, Runtime.Id); Add(hash, Runtime.Sha256);
        Add(hash, Driver.Id); Add(hash, Driver.Sha256);
        Add(hash, Limits.MaxCpuQuotaMicros.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(hash, Limits.MaxCpuPeriodMicros.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(hash, Limits.MaxMemoryBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(hash, Limits.MaxProcesses.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(hash, Limits.MaxWallTimeMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(hash, Limits.MaxGeneratedSourceCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(hash, Limits.MaxGeneratedSourceBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(hash, Limits.MaxOutputBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static void AddFiles(IncrementalHash hash, ImmutableArray<RoslynSandboxBlob> files)
    {
        Add(hash, files.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (RoslynSandboxBlob file in files)
        {
            Add(hash, file.SandboxRelativePath);
            Add(hash, file.Sha256);
            Add(hash, file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Add(hash, file.VirtualPath);
        }
    }

    private static void Add(IncrementalHash hash, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> length = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
        hash.AppendData(length);
        hash.AppendData(bytes);
    }

    private static RoslynSandboxBlob CloneRequired(RoslynSandboxBlob? blob, string name) =>
        blob is null ? throw new ArgumentNullException(name) :
            blob.Length is < 1 or > 1 * 1024 * 1024 ? throw new ArgumentException("Compiler profile must contain 1 byte to 1 MiB.", name) :
            blob;

    private static ImmutableArray<RoslynSandboxBlob> Freeze(IEnumerable<RoslynSandboxBlob>? values,
        string name, int minimum, int maximum, int maxFileBytes, ref long totalBytes)
    {
        if (values is null) Reject($"Missing {name} input collection.");
        ImmutableArray<RoslynSandboxBlob>.Builder copied = ImmutableArray.CreateBuilder<RoslynSandboxBlob>();
        foreach (RoslynSandboxBlob? item in values!.Take(maximum + 1))
        {
            if (item is null) throw new ArgumentException($"Null {name} entry.", name);
            if (copied.Count == maximum) Reject($"{name} count exceeds {maximum}.");
            if (item.Length > maxFileBytes || totalBytes > MaximumFrozenInputBytes - item.Length)
                Reject($"{name} file or aggregate frozen input bytes exceed the bound.");
            totalBytes += item.Length;
            // RoslynSandboxBlob owns a private immutable copy at construction and exposes
            // only CopyBytes(); retaining this value avoids duplicating large captures.
            copied.Add(item);
        }
        if (copied.Count < minimum) Reject($"{name} count is below {minimum}.");
        return copied.ToImmutableArray();
    }

    private static RoslynSandboxPin ValidatePin(RoslynSandboxPin? pin, string name)
    {
        if (pin is null || !ValidId(pin.Id) || !ValidSha(pin.Sha256))
            Reject($"Invalid or missing {name} pin.");
        return new RoslynSandboxPin(pin!.Id, pin.Sha256.ToLowerInvariant());
    }

    private static RoslynSandboxLimits ValidateLimits(RoslynSandboxLimits? value)
    {
        if (value is null || value.MaxCpuQuotaMicros is < 1_000 or > 8_000_000 ||
            value.MaxCpuPeriodMicros is < 1_000 or > 1_000_000 ||
            (decimal)value.MaxCpuQuotaMicros > (decimal)value.MaxCpuPeriodMicros * 8 ||
            value.MaxMemoryBytes is < 16L * 1024 * 1024 or > 8L * 1024 * 1024 * 1024 ||
            value.MaxProcesses is < 1 or > 4096 ||
            value.MaxWallTimeMilliseconds is < 1 or > 30 * 60 * 1000 ||
            value.MaxGeneratedSourceCount is < 1 or > 4096 ||
            value.MaxGeneratedSourceBytes is < 1 or > 256L * 1024 * 1024 ||
            value.MaxOutputBytes is < 1 or > 16L * 1024 * 1024)
            Reject("Sandbox resource/output limits are missing or outside reviewed bounds.");
        return value! with { };
    }

    private static void ValidateCategory(RoslynSandboxBlob file, string category)
    {
        if (!file.SandboxRelativePath.StartsWith(category + "/", StringComparison.Ordinal))
            Reject($"Input path must be rooted under the sandbox '{category}/' directory.");
    }

    private static void ValidateCategory(ImmutableArray<RoslynSandboxBlob> files, string category)
    {
        foreach (RoslynSandboxBlob file in files) ValidateCategory(file, category);
    }

    internal static bool ValidSha(string? sha) => sha is { Length: 64 } && sha.All(c =>
        c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    internal static bool ValidId(string? id) => id is { Length: > 0 and <= 128 } &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+');

    internal static void Reject(string message) => throw new ArgumentException(message);
}

/// <summary>One frozen file at a relative path inside a sandbox input mount.</summary>
public sealed class RoslynSandboxBlob
{
    private readonly ImmutableArray<byte> _bytes;
    public string SandboxRelativePath { get; }
    public string VirtualPath { get; }
    public string Sha256 { get; }
    public int Length => _bytes.Length;
    /// <summary>Returns a copy. Mutating the returned array cannot change the frozen request.</summary>
    public byte[] Bytes => _bytes.ToArray();

    public RoslynSandboxBlob(string sandboxRelativePath, ReadOnlySpan<byte> bytes, string sha256, string? virtualPath = null)
        : this(sandboxRelativePath, ImmutableArray.CreateRange(bytes.ToArray()), sha256, virtualPath)
    {
    }

    private RoslynSandboxBlob(string sandboxRelativePath, ImmutableArray<byte> bytes, string sha256, string? virtualPath)
    {
        if (!RoslynSandboxRequestPath.IsValid(sandboxRelativePath))
            throw new ArgumentException("A normalized, sandbox-relative path is required.", nameof(sandboxRelativePath));
        if (bytes.Length > 256 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(bytes), "Input file must not exceed 256 MiB.");
        if (bytes.IsDefault)
            throw new ArgumentException("Initialized immutable input bytes are required.", nameof(bytes));
        if (!RoslynGeneratorSandboxRequest.ValidSha(sha256))
            throw new ArgumentException("A SHA-256 pin is required.", nameof(sha256));
        _bytes = bytes;
        Sha256 = sha256.ToLowerInvariant();
        if (!string.Equals(ComputeSha256(_bytes.AsSpan()), Sha256, StringComparison.Ordinal))
            throw new ArgumentException("Input bytes do not match their SHA-256 pin.", nameof(sha256));
        SandboxRelativePath = sandboxRelativePath;
        VirtualPath = string.IsNullOrWhiteSpace(virtualPath) ? sandboxRelativePath : virtualPath;
        if (VirtualPath.Length > 32_768 || VirtualPath.Any(char.IsControl))
            throw new ArgumentException("Virtual path is empty, too long or contains control characters.", nameof(virtualPath));
    }

    internal static RoslynSandboxBlob FromFrozenImmutableArray(string sandboxRelativePath,
        ImmutableArray<byte> bytes, string sha256, string? virtualPath = null) =>
        new(sandboxRelativePath, bytes, sha256, virtualPath);

    internal byte[] CopyBytes() => _bytes.ToArray();

    public void WriteTo(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Write(_bytes.AsSpan());
    }

    internal static string ComputeSha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

/// <summary>A named, content-pinned host component. Ids are not filesystem paths.</summary>
public sealed record RoslynSandboxPin(string Id, string Sha256);

/// <summary>Hard requested upper bounds; the host must report actual enforced values.</summary>
public sealed record RoslynSandboxLimits(
    long MaxCpuQuotaMicros,
    long MaxCpuPeriodMicros,
    long MaxMemoryBytes,
    int MaxProcesses,
    int MaxWallTimeMilliseconds,
    int MaxGeneratedSourceCount,
    long MaxGeneratedSourceBytes,
    long MaxOutputBytes);

/// <summary>Generated output remains untrusted until Core validates the entire result.</summary>
public sealed class RoslynGeneratedSource
{
    private readonly byte[] _bytes;
    /// <summary>Generator-provided hint name preserved from GeneratorDriver.</summary>
    public string HintName { get; }
    public string Sha256 { get; }
    /// <summary>Assembly-qualified generator type identity reported by the sandbox worker.</summary>
    public string GeneratorTypeIdentity { get; }
    /// <summary>Sandbox-relative path of the analyzer assembly that contained this generator.</summary>
    public string AnalyzerPath { get; }
    /// <summary>SHA-256 of the exact analyzer assembly input in the frozen request.</summary>
    public string AnalyzerSha256 { get; }
    public int Length => _bytes.Length;
    public byte[] Bytes => _bytes.ToArray();

    public RoslynGeneratedSource(string hintName, ReadOnlySpan<byte> bytes, string sha256,
        string generatorTypeIdentity, string analyzerPath, string analyzerSha256)
    {
        if (!RoslynSandboxRequestPath.IsValidHintName(hintName))
            throw new ArgumentException("Generated hint name must be a safe relative name.", nameof(hintName));
        if (generatorTypeIdentity is not { Length: > 0 and <= 1024 } || generatorTypeIdentity.Any(char.IsControl) ||
            !RoslynSandboxRequestPath.IsValid(analyzerPath))
            throw new ArgumentException("Generated source requires a bounded generator identity and analyzer input path.");
        if (bytes.Length is < 1 or > 256 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(bytes));
        if (!RoslynGeneratorSandboxRequest.ValidSha(sha256))
            throw new ArgumentException("A SHA-256 pin is required.", nameof(sha256));
        if (!RoslynGeneratorSandboxRequest.ValidSha(analyzerSha256))
            throw new ArgumentException("An analyzer SHA-256 pin is required.", nameof(analyzerSha256));
        _bytes = bytes.ToArray();
        Sha256 = sha256.ToLowerInvariant();
        if (!string.Equals(RoslynSandboxBlob.ComputeSha256(_bytes), Sha256, StringComparison.Ordinal))
            throw new ArgumentException("Generated bytes do not match their SHA-256 pin.", nameof(sha256));
        HintName = hintName;
        GeneratorTypeIdentity = generatorTypeIdentity;
        AnalyzerPath = analyzerPath;
        AnalyzerSha256 = analyzerSha256.ToLowerInvariant();
    }

    internal byte[] CopyBytes() => _bytes.ToArray();
}

/// <summary>Raw result and host observations; neither alone is execution proof or admission.</summary>
public sealed class RoslynGeneratorSandboxResult
{
    public string RequestDigest { get; }
    public int ExitCode { get; }
    public bool TimedOut { get; }
    public bool Cancelled { get; }
    public string StandardOutputSha256 { get; }
    public string StandardErrorSha256 { get; }
    /// <summary>Untrusted, sanitized worker-stage marker; never execution or admission proof.</summary>
    public string? WorkerDiagnosticCode { get; }
    /// <summary>Untrusted exit status reported by the fixed supervisor for bubblewrap's child.</summary>
    public int? SandboxChildExitCode { get; }
    public ImmutableArray<RoslynGeneratedSource> GeneratedSources { get; }
    public RoslynSandboxIsolationReceipt Receipt { get; }

    public RoslynGeneratorSandboxResult(string requestDigest, int exitCode, bool timedOut, bool cancelled,
        string standardOutputSha256, string standardErrorSha256,
        IEnumerable<RoslynGeneratedSource> generatedSources, RoslynSandboxIsolationReceipt receipt,
        string? workerDiagnosticCode = null, int? sandboxChildExitCode = null)
    {
        if (!RoslynGeneratorSandboxRequest.ValidSha(requestDigest) ||
            !RoslynGeneratorSandboxRequest.ValidSha(standardOutputSha256) ||
            !RoslynGeneratorSandboxRequest.ValidSha(standardErrorSha256))
            throw new ArgumentException("Result digests must be SHA-256 values.");
        if (generatedSources is null) throw new ArgumentNullException(nameof(generatedSources));
        RoslynGeneratedSource[] outputs = generatedSources.Take(4097).Select(x => x is null
            ? throw new ArgumentException("Null generated source.", nameof(generatedSources))
            : new RoslynGeneratedSource(x.HintName, x.CopyBytes(), x.Sha256,
                x.GeneratorTypeIdentity, x.AnalyzerPath, x.AnalyzerSha256)).ToArray();
        if (outputs.Length > 4096 || outputs.Select(x => x.HintName).Distinct(StringComparer.Ordinal).Count() != outputs.Length ||
            outputs.Select(x => x.HintName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != outputs.Length)
            throw new ArgumentException("Generated source count or hint names are invalid.", nameof(generatedSources));
        RequestDigest = requestDigest.ToLowerInvariant();
        ExitCode = exitCode;
        TimedOut = timedOut;
        Cancelled = cancelled;
        StandardOutputSha256 = standardOutputSha256.ToLowerInvariant();
        StandardErrorSha256 = standardErrorSha256.ToLowerInvariant();
        if (workerDiagnosticCode is { Length: > 256 } ||
            workerDiagnosticCode is not null && workerDiagnosticCode.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':' or '=' or ';')))
            throw new ArgumentException("Worker diagnostic code is not a bounded sanitized token.", nameof(workerDiagnosticCode));
        WorkerDiagnosticCode = workerDiagnosticCode;
        if (sandboxChildExitCode is < 0 or > 255)
            throw new ArgumentOutOfRangeException(nameof(sandboxChildExitCode));
        SandboxChildExitCode = sandboxChildExitCode;
        GeneratedSources = outputs.ToImmutableArray();
        Receipt = receipt ?? throw new ArgumentNullException(nameof(receipt));
    }
}

/// <summary>
/// Host-reported isolation facts. This DTO is untrusted; callers must validate it and must
/// separately authenticate the supervisor/host before treating it as evidence.
/// </summary>
public sealed record RoslynSandboxIsolationReceipt(
    string Schema,
    string RequestDigest,
    string RoslynPinSha256,
    string RuntimePinSha256,
    string DriverPinSha256,
    string HostId,
    string KernelRelease,
    bool UserNamespace,
    bool ProcessNamespace,
    bool NetworkNamespace,
    bool IpcNamespace,
    bool UtsNamespace,
    bool MountNamespace,
    bool NestedUserNamespacesDisabled,
    bool NetworkDenied,
    bool InputsReadOnly,
    bool HostFilesystemsHidden,
    bool CapabilitiesDropped,
    bool CgroupV2,
    bool CgroupAttachedBeforeExec,
    bool DescendantsContained,
    bool DescendantsReaped,
    long CpuQuotaMicros,
    long CpuPeriodMicros,
    long MemoryMaxBytes,
    int PidsMax,
    long WallTimeMilliseconds,
    long OutputBytes,
    bool OutputBoundEnforced,
    bool OutputHashesVerified,
    bool Completed)
{
    /// <summary>True only when visible ancestors are combined with trusted host budget coverage.</summary>
    public bool CgroupHierarchyComplete { get; init; }
    /// <summary>Digest of the ordered cgroup ancestor identity and limit snapshot.</summary>
    public string CgroupHierarchySha256 { get; init; } = string.Empty;
    /// <summary>Digest of the externally host-pinned budget attestation covering hidden ancestors.</summary>
    public string HostBudgetAttestationSha256 { get; init; } = string.Empty;
    /// <summary>Most restrictive effective CPU quota across child, visible ancestors, and host attestation.</summary>
    public long EffectiveCpuQuotaMicros { get; init; }
    /// <summary>Period paired with <see cref="EffectiveCpuQuotaMicros"/>.</summary>
    public long EffectiveCpuPeriodMicros { get; init; }
    /// <summary>Most restrictive effective memory.max across child, visible ancestors, and host attestation.</summary>
    public long EffectiveMemoryMaxBytes { get; init; }
    /// <summary>Most restrictive effective pids.max across child, visible ancestors, and host attestation.</summary>
    public int EffectivePidsMax { get; init; }
    /// <summary>memory.current observed in the child cgroup at receipt time.</summary>
    public long MemoryCurrentBytes { get; init; } = -1;
    /// <summary>Child cgroup memory.events oom_kill counter before execution.</summary>
    public long MemoryOomKillEventsBefore { get; init; } = -1;
    /// <summary>Child cgroup memory.events oom_kill counter after execution.</summary>
    public long MemoryOomKillEventsAfter { get; init; } = -1;
}

/// <summary>
/// Structural validation only. It checks that returned data and reported controls match the
/// frozen request. It does not authenticate who issued the receipt, prove original execution,
/// or admit generated source; those require an independent trusted host and Core verifier.
/// </summary>
public static class RoslynSandboxReceiptVerifier
{
    public const string ReceiptSchema = "circuitweave.roslyn-generator-isolation-receipt/v2";

    public static RoslynSandboxValidation Validate(
        RoslynGeneratorSandboxRequest request, RoslynGeneratorSandboxResult result)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(result);
        ImmutableArray<string>.Builder failures = ImmutableArray.CreateBuilder<string>();
        RoslynSandboxIsolationReceipt receipt = result.Receipt;
        if (!string.Equals(request.RequestDigest, result.RequestDigest, StringComparison.Ordinal) ||
            !string.Equals(request.RequestDigest, receipt.RequestDigest, StringComparison.Ordinal))
            failures.Add("RequestDigestMismatch");
        if (receipt.Schema != ReceiptSchema ||
            !string.Equals(receipt.RoslynPinSha256, request.Roslyn.Sha256, StringComparison.Ordinal) ||
            !string.Equals(receipt.RuntimePinSha256, request.Runtime.Sha256, StringComparison.Ordinal) ||
            !string.Equals(receipt.DriverPinSha256, request.Driver.Sha256, StringComparison.Ordinal))
            failures.Add("ComponentPinMismatch");
        if (string.IsNullOrWhiteSpace(receipt.HostId) || string.IsNullOrWhiteSpace(receipt.KernelRelease))
            failures.Add("HostIdentityMissing");
        if (!(receipt.UserNamespace && receipt.ProcessNamespace && receipt.NetworkNamespace &&
              receipt.IpcNamespace && receipt.UtsNamespace && receipt.MountNamespace &&
              receipt.NestedUserNamespacesDisabled && receipt.NetworkDenied && receipt.InputsReadOnly &&
              receipt.HostFilesystemsHidden && receipt.CapabilitiesDropped && receipt.CgroupV2 &&
              receipt.CgroupAttachedBeforeExec && receipt.DescendantsContained && receipt.DescendantsReaped &&
              receipt.OutputBoundEnforced && receipt.OutputHashesVerified && receipt.Completed))
            failures.Add("IsolationControlMissing");
        if (receipt.CpuQuotaMicros is < 1_000 or > 8_000_000 ||
            receipt.CpuPeriodMicros is < 1_000 or > 1_000_000 ||
            (decimal)receipt.CpuQuotaMicros * request.Limits.MaxCpuPeriodMicros >
                (decimal)request.Limits.MaxCpuQuotaMicros * receipt.CpuPeriodMicros ||
            receipt.MemoryMaxBytes < 1 || receipt.MemoryMaxBytes > request.Limits.MaxMemoryBytes ||
            receipt.PidsMax < 1 || receipt.PidsMax > request.Limits.MaxProcesses ||
            receipt.WallTimeMilliseconds < 0 || receipt.WallTimeMilliseconds > request.Limits.MaxWallTimeMilliseconds ||
            receipt.OutputBytes < 0 || receipt.OutputBytes > request.Limits.MaxOutputBytes)
            failures.Add("EnforcedLimitMismatch");
        if (!receipt.CgroupHierarchyComplete ||
            !RoslynGeneratorSandboxRequest.ValidSha(receipt.CgroupHierarchySha256) ||
            !RoslynGeneratorSandboxRequest.ValidSha(receipt.HostBudgetAttestationSha256))
            failures.Add("CgroupHierarchyUnverified");
        if (receipt.EffectiveCpuQuotaMicros < 1 || receipt.EffectiveCpuPeriodMicros < 1 ||
            (decimal)receipt.EffectiveCpuQuotaMicros * receipt.CpuPeriodMicros >
                (decimal)receipt.CpuQuotaMicros * receipt.EffectiveCpuPeriodMicros ||
            (decimal)receipt.EffectiveCpuQuotaMicros * request.Limits.MaxCpuPeriodMicros >
                (decimal)request.Limits.MaxCpuQuotaMicros * receipt.EffectiveCpuPeriodMicros ||
            receipt.EffectiveMemoryMaxBytes < 1 ||
            receipt.EffectiveMemoryMaxBytes > receipt.MemoryMaxBytes ||
            receipt.EffectiveMemoryMaxBytes > request.Limits.MaxMemoryBytes ||
            receipt.EffectivePidsMax < 1 || receipt.EffectivePidsMax > receipt.PidsMax ||
            receipt.EffectivePidsMax > request.Limits.MaxProcesses ||
            receipt.MemoryCurrentBytes < 0 ||
            receipt.MemoryCurrentBytes > receipt.EffectiveMemoryMaxBytes ||
            receipt.MemoryOomKillEventsBefore < 0 || receipt.MemoryOomKillEventsAfter < 0 ||
            receipt.MemoryOomKillEventsAfter != receipt.MemoryOomKillEventsBefore)
            failures.Add("EffectiveCgroupBudgetMismatch");
        if (result.ExitCode != 0 || result.TimedOut || result.Cancelled)
            failures.Add("ExecutionDidNotCompleteSuccessfully");
        if (result.GeneratedSources.Length > request.Limits.MaxGeneratedSourceCount ||
            result.GeneratedSources.Sum(x => (long)x.Length) > request.Limits.MaxGeneratedSourceBytes)
            failures.Add("GeneratedOutputLimitExceeded");
        foreach (RoslynGeneratedSource source in result.GeneratedSources)
        {
            if (!RoslynSandboxRequestPath.IsValidHintName(source.HintName) ||
                !string.Equals(source.Sha256, RoslynSandboxBlob.ComputeSha256(source.CopyBytes()), StringComparison.Ordinal) ||
                !request.Analyzers.Any(analyzer => analyzer.SandboxRelativePath == source.AnalyzerPath &&
                    analyzer.Sha256 == source.AnalyzerSha256))
                failures.Add("GeneratedOutputHashOrPathMismatch");
        }
        return failures.Count == 0
            ? new RoslynSandboxValidation(false, ["ReceiptStructureValidButIssuerAndExecutionUnverified"])
            : new RoslynSandboxValidation(true, failures.ToImmutable());
    }
}

/// <summary>Validation state never implies a trusted receipt or source admission.</summary>
public sealed record RoslynSandboxValidation(bool Refused, ImmutableArray<string> Diagnostics)
{
    public bool StructurallyConsistent => !Refused;

    /// <summary>
    /// Structural validation checks pins and returned bytes only. It never authenticates
    /// the worker process or proves that GeneratorDriver returned these outputs.
    /// </summary>
    public string EvidenceLevel => "StructuralOnly";

    /// <summary>The worker frame and host receipt do not establish GeneratorDriver execution.</summary>
    public string Execution => "NotEstablished";

    /// <summary>Structural consistency is not a source-admission decision.</summary>
    public string Admission => "NotAdmitted";
}

internal static class RoslynSandboxRequestPath
{
    public static bool IsValid(string? path) => path is { Length: > 0 and <= 1024 } &&
        !path.StartsWith("/", StringComparison.Ordinal) && !path.Contains('\\') &&
        !path.Contains(':') && !path.Any(char.IsControl) &&
        path.Split('/').All(s => s.Length is > 0 and <= 255 && s is not "." and not "..") &&
        !path.Split('/').Any(s => s.EndsWith(' ') || s.EndsWith('.'));

    public static bool IsValidHintName(string? hint) => IsValid(hint) &&
        !hint!.StartsWith("/", StringComparison.Ordinal) && !hint.Contains(':');
}
