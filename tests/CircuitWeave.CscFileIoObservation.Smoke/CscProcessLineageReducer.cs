using System.Security.Cryptography;

namespace CircuitWeave.CscFileIoObservation.Smoke;

internal sealed record ProcessImagePin(string Path, string Sha256);

/// <summary>Temporary synthetic image files whose exact bytes are hashed before event replay.</summary>
internal sealed class TemporaryProcessImageFixture : IDisposable
{
    private readonly string _root;
    private bool _disposed;

    public TemporaryProcessImageFixture()
    {
        _root = Path.Combine(Path.GetTempPath(), "cw-csc-lineage-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public ProcessImagePin StageAndHash(string fileName, string contents)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName ||
            string.IsNullOrEmpty(contents))
            throw new ArgumentException("A leaf filename and nonempty synthetic image bytes are required.");

        string path = Path.Combine(_root, fileName);
        File.WriteAllBytes(path, System.Text.Encoding.UTF8.GetBytes(contents));
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        string sha256 = Convert.ToHexStringLower(SHA256.HashData(stream));
        return new ProcessImagePin(Path.GetFullPath(path), sha256);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}

internal sealed record CscProcessLineagePolicy(
    int ExpectedRootParentPid,
    ulong ExpectedRootParentProcessKey,
    string ExpectedRootImagePath,
    string ExpectedRootImageSha256,
    string ExpectedCscImagePath,
    string ExpectedCscImageSha256,
    int MaximumProcesses = 32,
    int MaximumDepth = 8);

internal sealed record CscLineageProcess(
    int ProcessId,
    ulong ProcessKey,
    int ParentProcessId,
    ulong ParentProcessKey,
    long CreationTimeFileTimeUtc,
    int Depth,
    string ImagePath,
    string? ImageSha256,
    int? ExitCode);

internal sealed record CscProcessLineageReceipt(
    string Schema,
    int RootProcessId,
    long RootCreationTimeFileTimeUtc,
    ulong RootProcessKey,
    int CscProcessId,
    ulong CscProcessKey,
    int CscParentProcessId,
    ulong CscParentProcessKey,
    IReadOnlyList<CscLineageProcess> Processes);

internal sealed record CscProcessLineageResult(CscProcessLineageReceipt? Receipt, string? Refusal)
{
    public bool Accepted => Receipt is not null && Refusal is null;
}

/// <summary>
/// Pure test-only reducer for a suspended host root and a bounded descendant process tree.
/// It consumes normalized identities; it neither starts ETW nor proves collector trust.
/// </summary>
internal sealed class CscProcessLineageReducer
{
    private const string ReceiptSchema = "circuitweave.test-only.csc-process-lineage/v1";
    private const int MaximumAllowedProcesses = 256;
    private const int MaximumAllowedDepth = 16;
    private readonly CscProcessLineagePolicy _policy;
    private readonly string _rootImagePath;
    private readonly string _rootImageSha256;
    private readonly string _cscImagePath;
    private readonly string _cscImageSha256;
    private readonly Dictionary<int, MutableProcess> _byPid = [];
    private readonly Dictionary<ulong, MutableProcess> _byKey = [];
    private HostedChildIdentity? _hostRoot;
    private NormalizedProcessStart? _pendingRootStart;
    private MutableProcess? _root;
    private MutableProcess? _csc;
    private string? _refusal;
    private int _eventsLost;
    private bool _truncated;

    public CscProcessLineageReducer(CscProcessLineagePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (policy.ExpectedRootParentPid <= 0 || policy.ExpectedRootParentProcessKey == 0 ||
            policy.MaximumProcesses is < 2 or > MaximumAllowedProcesses ||
            policy.MaximumDepth is < 1 or > MaximumAllowedDepth)
            throw new ArgumentException("The process-lineage policy has invalid parent identity or bounds.", nameof(policy));

        _rootImagePath = NormalizeImagePath(policy.ExpectedRootImagePath);
        _cscImagePath = NormalizeImagePath(policy.ExpectedCscImagePath);
        _rootImageSha256 = ValidateSha(policy.ExpectedRootImageSha256, nameof(policy.ExpectedRootImageSha256));
        _cscImageSha256 = ValidateSha(policy.ExpectedCscImageSha256, nameof(policy.ExpectedCscImageSha256));
        if (StringComparer.OrdinalIgnoreCase.Equals(_rootImagePath, _cscImagePath))
            throw new ArgumentException("Root and compiler image pins must identify different paths.", nameof(policy));
        _policy = policy;
    }

    public string? Refusal => _refusal;

    /// <summary>Bind the callback identity captured while the host root is still suspended.</summary>
    public bool BindHostRoot(HostedChildIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (_refusal is not null) return false;
        if (identity.ProcessId == 0 || identity.CreationTimeFileTimeUtc <= 0 || _hostRoot is not null)
            return Refuse("HostRootIdentityInvalidOrDuplicate");
        _hostRoot = identity;
        if (_pendingRootStart is null) return true;
        NormalizedProcessStart pending = _pendingRootStart;
        _pendingRootStart = null;
        return AddHostRoot(pending);
    }

    public bool ObserveStart(NormalizedProcessStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (_refusal is not null) return false;
        if (start.ProcessId <= 0 || start.ProcessKey == 0 || start.ParentProcessId <= 0 ||
            start.ParentProcessKey == 0 || start.CreationTimeFileTimeUtc <= 0)
            return Refuse("ProcessIdentityUnavailable");

        string imagePath;
        string? imageSha256;
        try
        {
            imagePath = NormalizeImagePath(start.ImagePath);
            imageSha256 = start.ImageSha256 is null ? null : ValidateSha(start.ImageSha256, nameof(start.ImageSha256));
        }
        catch (ArgumentException)
        {
            return Refuse("ProcessImageIdentityInvalid");
        }

        bool expectedRootCandidate = start.ParentProcessId == _policy.ExpectedRootParentPid &&
            start.ParentProcessKey == _policy.ExpectedRootParentProcessKey &&
            StringComparer.OrdinalIgnoreCase.Equals(imagePath, _rootImagePath);
        if (expectedRootCandidate)
        {
            // The process-start event can be delivered before the host returns its
            // suspended-child callback identity. Buffer one pinned candidate until
            // PID and creation time can be matched; never admit it on ETW identity alone.
            if (_hostRoot is null)
            {
                if (_pendingRootStart is not null) return Refuse("DuplicateUnboundHostRootStart");
                _pendingRootStart = start with { ImagePath = imagePath, ImageSha256 = imageSha256 };
                return true;
            }
            if (start.ProcessId != checked((int)_hostRoot.ProcessId)) return Refuse("HostRootPidMismatch");
        }

        if (_hostRoot is not null && start.ProcessId == checked((int)_hostRoot.ProcessId))
        {
            return AddHostRoot(start with { ImagePath = imagePath, ImageSha256 = imageSha256 });
        }

        // Events outside the callback-bound root tree are intentionally discarded.
        if (!_byKey.TryGetValue(start.ParentProcessKey, out MutableProcess? parent))
        {
            if (_byPid.TryGetValue(start.ParentProcessId, out MutableProcess? samePid) &&
                samePid.ProcessKey != start.ParentProcessKey)
                return Refuse("DescendantParentIdentityMismatch");
            return true;
        }
        if (parent.ProcessId != start.ParentProcessId || parent.ExitCode is not null)
            return Refuse("DescendantParentIdentityMismatch");

        int depth = parent.Depth + 1;
        if (depth > _policy.MaximumDepth) return Refuse("ProcessLineageDepthLimitExceeded");

        string cscFileName = Path.GetFileName(_cscImagePath);
        bool sameCompilerName = StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileName(imagePath), cscFileName);
        bool isCsc = StringComparer.OrdinalIgnoreCase.Equals(imagePath, _cscImagePath);
        if (sameCompilerName && !isCsc) return Refuse("CscDescendantImagePathMismatch");
        if (isCsc)
        {
            if (!StringComparer.Ordinal.Equals(imageSha256, _cscImageSha256))
                return Refuse(imageSha256 is null ? "CscDescendantImagePinMissing" : "CscDescendantImagePinMismatch");
            if (_csc is not null) return Refuse("AmbiguousCscDescendantLineage");
        }
        return Add(start, imagePath, imageSha256, depth, isRoot: false, isCsc);
    }

    public bool ObserveStop(NormalizedProcessStop stop)
    {
        ArgumentNullException.ThrowIfNull(stop);
        if (_refusal is not null) return false;
        if (stop.ProcessId <= 0 || stop.ProcessKey == 0) return Refuse("ProcessStopIdentityUnavailable");
        if (!_byKey.TryGetValue(stop.ProcessKey, out MutableProcess? process))
        {
            if (_byPid.TryGetValue(stop.ProcessId, out MutableProcess? samePid))
                return Refuse("ProcessStopIdentityMismatch");
            return true;
        }
        if (process.ProcessId != stop.ProcessId) return Refuse("ProcessStopIdentityMismatch");
        if (process.ExitCode is not null) return Refuse("DuplicateProcessStop");
        if (_byPid.Values.Any(candidate => candidate.ParentProcessKey == process.ProcessKey && candidate.ExitCode is null))
            return Refuse("DescendantOutlivedParent");
        process.ExitCode = stop.ExitCode;
        if (stop.ExitCode != 0) return Refuse(process.IsCsc ? "CscExitNotZero" : "LineageProcessExitNotZero");
        return true;
    }

    public bool ObserveEventsLost(int count)
    {
        if (_refusal is not null) return false;
        if (count < 0) return Refuse("InvalidEventLossCount");
        if (count == 0) return true;
        _eventsLost = checked(_eventsLost + count);
        return Refuse("KernelEventsLost");
    }

    public bool ObserveTruncatedEvent(string eventName)
    {
        if (_refusal is not null) return false;
        if (string.IsNullOrWhiteSpace(eventName)) return Refuse("InvalidTruncatedEventName");
        _truncated = true;
        return Refuse("KernelEventPayloadTruncated");
    }

    public CscProcessLineageResult Complete()
    {
        if (_refusal is not null) return new CscProcessLineageResult(null, _refusal);
        if (_eventsLost != 0) return new CscProcessLineageResult(null, "KernelEventsLost");
        if (_truncated) return new CscProcessLineageResult(null, "KernelEventPayloadTruncated");
        if (_hostRoot is null || _root is null || _csc is null)
            return new CscProcessLineageResult(null, "ExpectedCscDescendantNotObserved");
        if (_byPid.Count < 2 || _byPid.Count > _policy.MaximumProcesses)
            return new CscProcessLineageResult(null, "ProcessLineageBoundsInvalid");
        if (_byPid.Values.Any(process => process.ExitCode is null))
            return new CscProcessLineageResult(null, "ProcessLineageLifecycleIncomplete");
        if (_byPid.Values.Any(process => process.ExitCode != 0))
            return new CscProcessLineageResult(null, "LineageProcessExitNotZero");

        CscLineageProcess[] processes = _byPid.Values
            .OrderBy(process => process.Depth)
            .ThenBy(process => process.ProcessId)
            .Select(process => process.Project())
            .ToArray();
        return new CscProcessLineageResult(new CscProcessLineageReceipt(
            ReceiptSchema,
            _root.ProcessId,
            _root.CreationTimeFileTimeUtc,
            _root.ProcessKey,
            _csc.ProcessId,
            _csc.ProcessKey,
            _csc.ParentProcessId,
            _csc.ParentProcessKey,
            processes), null);
    }

    private bool Add(
        NormalizedProcessStart start,
        string imagePath,
        string? imageSha256,
        int depth,
        bool isRoot,
        bool isCsc)
    {
        if (_byPid.Count >= _policy.MaximumProcesses) return Refuse("ProcessLineageCountLimitExceeded");
        if (_byPid.ContainsKey(start.ProcessId) || _byKey.ContainsKey(start.ProcessKey))
            return Refuse("AmbiguousProcessIdentityReuse");

        MutableProcess process = new(start, imagePath, imageSha256, depth, isRoot, isCsc);
        _byPid.Add(process.ProcessId, process);
        _byKey.Add(process.ProcessKey, process);
        if (isRoot) _root = process;
        if (isCsc) _csc = process;
        return true;
    }

    private bool AddHostRoot(NormalizedProcessStart start)
    {
        if (_hostRoot is null) return Refuse("HostRootIdentityMissing");
        if (_root is not null) return Refuse("DuplicateHostRootStart");
        if (start.ProcessId != checked((int)_hostRoot.ProcessId)) return Refuse("HostRootPidMismatch");
        if (start.ParentProcessId != _policy.ExpectedRootParentPid ||
            start.ParentProcessKey != _policy.ExpectedRootParentProcessKey)
            return Refuse("HostRootParentIdentityMismatch");
        if (start.CreationTimeFileTimeUtc != _hostRoot.CreationTimeFileTimeUtc)
            return Refuse("HostRootCreationIdentityMismatch");
        if (!StringComparer.OrdinalIgnoreCase.Equals(start.ImagePath, _rootImagePath))
            return Refuse("HostRootImagePathMismatch");
        if (!StringComparer.Ordinal.Equals(start.ImageSha256, _rootImageSha256))
            return Refuse("HostRootImagePinMismatch");
        return Add(start, _rootImagePath, start.ImageSha256, depth: 0, isRoot: true, isCsc: false);
    }

    private bool Refuse(string reason)
    {
        _refusal ??= reason;
        return false;
    }

    private static string NormalizeImagePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("A fully qualified process image path is required.", nameof(path));
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Replace('/', '\\')));
    }

    private static string ValidateSha(string sha256, string parameterName)
    {
        if (sha256.Length != 64 || sha256.Any(character =>
                character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            throw new ArgumentException("A lowercase SHA-256 pin is required.", parameterName);
        return sha256;
    }

    private sealed class MutableProcess(
        NormalizedProcessStart start,
        string imagePath,
        string? imageSha256,
        int depth,
        bool isRoot,
        bool isCsc)
    {
        public int ProcessId { get; } = start.ProcessId;
        public ulong ProcessKey { get; } = start.ProcessKey;
        public int ParentProcessId { get; } = start.ParentProcessId;
        public ulong ParentProcessKey { get; } = start.ParentProcessKey;
        public long CreationTimeFileTimeUtc { get; } = start.CreationTimeFileTimeUtc;
        public int Depth { get; } = depth;
        public string ImagePath { get; } = imagePath;
        public string? ImageSha256 { get; } = imageSha256;
        public bool IsRoot { get; } = isRoot;
        public bool IsCsc { get; } = isCsc;
        public int? ExitCode { get; set; }

        public CscLineageProcess Project() => new(ProcessId, ProcessKey, ParentProcessId, ParentProcessKey,
            CreationTimeFileTimeUtc, Depth, ImagePath, ImageSha256, ExitCode);
    }
}
