using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.CscFileIoObservation.Smoke;

internal sealed record ExpectedCompilerInput(string Path, string Sha256, long Bytes);

internal sealed record CscFileIoObservationPolicy(
    int ExpectedParentPid,
    int ExpectedCscPid,
    IReadOnlyList<ExpectedCompilerInput> Inputs,
    ulong ExpectedParentProcessKey = 0);

internal abstract record KernelObservation;
internal sealed record ProcessStarted(
    int ProcessId,
    int ParentProcessId,
    ulong ProcessKey = 0,
    ulong ParentProcessKey = 0) : KernelObservation;
internal sealed record ProcessStopped(int ProcessId, int ExitCode, ulong ProcessKey = 0) : KernelObservation;
internal sealed record FileNameMapped(int ProcessId, ulong FileKey, string? FullPath) : KernelObservation;
internal sealed record FileOpened(int ProcessId, ulong FileKey) : KernelObservation;
internal sealed record FileRead(int ProcessId, ulong FileKey, long Offset, long BytesRead) : KernelObservation;
internal sealed record KernelEventsLost(int Count) : KernelObservation;
internal sealed record KernelTraceTruncated(string EventName) : KernelObservation;
internal sealed record CompilerInputMutationDetected(
    string Path,
    string BeforeSha256,
    long BeforeBytes,
    string AfterSha256,
    long AfterBytes) : KernelObservation;

internal sealed record ObservedCompilerInput(
    string Path,
    string Sha256,
    long ExpectedBytes,
    long ReadBytes,
    int OpenCount,
    int ReadCount);

internal sealed record CscFileIoReceipt(
    string Schema,
    int ParentPid,
    int CscPid,
    ulong ParentProcessKey,
    ulong CscProcessKey,
    int ExitCode,
    IReadOnlyList<ObservedCompilerInput> Inputs,
    int MatchedFileEvents,
    int IgnoredOtherProcessEvents);

internal sealed record CscFileIoResult(CscFileIoReceipt? Receipt, string? Refusal)
{
    public bool Accepted => Receipt is not null && Refusal is null;
}

/// <summary>
/// Pure reducer for already-normalized kernel Process/FileIO observations.
/// It is not an ETW collector and does not prove that the event source is trustworthy.
/// </summary>
internal sealed class CscFileIoObservationReducer
{
    private const string ReceiptSchema = "circuitweave.csharp-hls-csc-fileio-observation/v2";
    private static readonly Regex ShaPattern = new("\\A[0-9a-f]{64}\\z", RegexOptions.CultureInvariant);

    private readonly int _parentPid;
    private readonly int _cscPid;
    private readonly ulong _parentProcessKey;
    private readonly Dictionary<string, ExpectedCompilerInput> _expectedByPath;
    private readonly Dictionary<string, InputProgress> _progressByPath;
    private readonly Dictionary<ulong, string> _fileKeyToAllowedPath = [];
    private readonly HashSet<ulong> _ignoredFileKeys = [];
    private readonly HashSet<ulong> _openedFileKeys = [];
    private string? _refusal;
    private bool _childStarted;
    private bool _childStopped;
    private int? _exitCode;
    private ulong _cscProcessKey;
    private int _matchedFileEvents;
    private int _ignoredOtherProcessEvents;
    private int _eventsLost;

    public CscFileIoObservationReducer(CscFileIoObservationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (policy.ExpectedParentPid <= 0 || policy.ExpectedCscPid <= 0 ||
            policy.ExpectedParentPid == policy.ExpectedCscPid || policy.Inputs.Count == 0)
            throw new ArgumentException("The observation policy has invalid process identity or no inputs.", nameof(policy));

        _parentPid = policy.ExpectedParentPid;
        _cscPid = policy.ExpectedCscPid;
        _parentProcessKey = policy.ExpectedParentProcessKey;
        _expectedByPath = new Dictionary<string, ExpectedCompilerInput>(StringComparer.OrdinalIgnoreCase);
        _progressByPath = new Dictionary<string, InputProgress>(StringComparer.OrdinalIgnoreCase);
        foreach (ExpectedCompilerInput input in policy.Inputs)
        {
            if (string.IsNullOrWhiteSpace(input.Path) || input.Bytes <= 0 || !ShaPattern.IsMatch(input.Sha256))
                throw new ArgumentException("Every input requires a path, positive byte length and lowercase SHA-256.", nameof(policy));
            string path = NormalizePath(input.Path);
            var normalized = input with { Path = path };
            if (!_expectedByPath.TryAdd(path, normalized))
                throw new ArgumentException("The input allowlist contains duplicate normalized paths.", nameof(policy));
            _progressByPath.Add(path, new InputProgress(normalized));
        }
    }

    public void Observe(KernelObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (_refusal is not null) return;

        switch (observation)
        {
            case KernelEventsLost lost:
                if (lost.Count < 0)
                    Refuse("InvalidEventLossCount");
                else if (lost.Count > 0)
                {
                    _eventsLost = checked(_eventsLost + lost.Count);
                    Refuse("KernelEventsLost");
                }
                break;

            case KernelTraceTruncated truncated:
                if (string.IsNullOrWhiteSpace(truncated.EventName)) Refuse("InvalidTruncatedEventName");
                else Refuse("KernelEventPayloadTruncated");
                break;

            case CompilerInputMutationDetected mutation:
                if (string.IsNullOrWhiteSpace(mutation.Path) ||
                    !ShaPattern.IsMatch(mutation.BeforeSha256) || !ShaPattern.IsMatch(mutation.AfterSha256) ||
                    mutation.BeforeBytes <= 0 || mutation.AfterBytes <= 0)
                {
                    Refuse("InvalidCompilerInputMutationRecord");
                    break;
                }
                string mutationPath;
                try { mutationPath = NormalizePath(mutation.Path); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    Refuse("InvalidCompilerInputMutationPath");
                    break;
                }
                if (!_expectedByPath.TryGetValue(mutationPath, out ExpectedCompilerInput? expectedMutation))
                    Refuse("CompilerInputMutationOutsideAllowlist");
                else if (!StringComparer.Ordinal.Equals(mutation.BeforeSha256, expectedMutation.Sha256) ||
                         mutation.BeforeBytes != expectedMutation.Bytes)
                    Refuse("CompilerInputMutationPreconditionMismatch");
                else if (StringComparer.Ordinal.Equals(mutation.AfterSha256, expectedMutation.Sha256) &&
                         mutation.AfterBytes == expectedMutation.Bytes)
                    Refuse("CompilerInputMutationNotObserved");
                else
                    Refuse("CompilerInputMutatedDuringObservation");
                break;

            case ProcessStarted started:
                if (started.ProcessId != _cscPid)
                {
                    _ignoredOtherProcessEvents++;
                    break;
                }
                if (_childStarted || _childStopped)
                    Refuse("DuplicateCscProcessStart");
                else if (started.ParentProcessId != _parentPid)
                    Refuse("CscParentMismatch");
                else if (_parentProcessKey != 0 &&
                         (started.ProcessKey == 0 || started.ParentProcessKey != _parentProcessKey))
                    Refuse("CscProcessKeyMismatch");
                else
                {
                    _childStarted = true;
                    _cscProcessKey = started.ProcessKey;
                }
                break;

            case ProcessStopped stopped:
                if (stopped.ProcessId != _cscPid)
                {
                    _ignoredOtherProcessEvents++;
                    break;
                }
                if (!_childStarted || _childStopped)
                    Refuse("CscProcessStopWithoutUniqueStart");
                else if (_cscProcessKey != 0 && stopped.ProcessKey != _cscProcessKey)
                    Refuse("CscProcessKeyMismatch");
                else
                {
                    _childStopped = true;
                    _exitCode = stopped.ExitCode;
                    if (stopped.ExitCode != 0) Refuse("CscExitNotZero");
                }
                break;

            case FileNameMapped name:
                if (!IsCscEvent(name.ProcessId)) break;
                if (!_childStarted || _childStopped)
                    Refuse("FileEventOutsideCscLifetime");
                else if (name.FileKey == 0 || string.IsNullOrWhiteSpace(name.FullPath))
                    Refuse("UnmappedFileKeyOrPath");
                else
                {
                    string path = NormalizePath(name.FullPath);
                    if (!_expectedByPath.ContainsKey(path))
                    {
                        if (_fileKeyToAllowedPath.ContainsKey(name.FileKey))
                            Refuse("FileKeyPathChanged");
                        else
                            _ignoredFileKeys.Add(name.FileKey);
                    }
                    else if (_fileKeyToAllowedPath.TryGetValue(name.FileKey, out string? prior) &&
                             !StringComparer.OrdinalIgnoreCase.Equals(prior, path))
                        Refuse("FileKeyPathChanged");
                    else
                    {
                        _ignoredFileKeys.Remove(name.FileKey);
                        _fileKeyToAllowedPath[name.FileKey] = path;
                        _matchedFileEvents++;
                    }
                }
                break;

            case FileOpened opened:
                if (!IsCscEvent(opened.ProcessId)) break;
                if (!TryResolveFileKey(opened.FileKey, out string? openPath)) break;
                if (!_childStarted || _childStopped)
                    Refuse("FileEventOutsideCscLifetime");
                else
                {
                    _openedFileKeys.Add(opened.FileKey);
                    _progressByPath[openPath!].OpenCount++;
                    _matchedFileEvents++;
                }
                break;

            case FileRead read:
                if (!IsCscEvent(read.ProcessId)) break;
                if (read.Offset < 0 || read.BytesRead <= 0)
                    Refuse("InvalidFileReadLength");
                else if (!TryResolveFileKey(read.FileKey, out string? readPath)) break;
                else if (!_openedFileKeys.Contains(read.FileKey))
                    Refuse("FileReadWithoutOpen");
                else if (!_childStarted || _childStopped)
                    Refuse("FileEventOutsideCscLifetime");
                else
                {
                    InputProgress progress = _progressByPath[readPath!];
                    long readEnd;
                    try { readEnd = checked(read.Offset + read.BytesRead); }
                    catch (OverflowException)
                    {
                        Refuse("InvalidFileReadRange");
                        break;
                    }
                    if (readEnd > progress.Expected.Bytes)
                    {
                        Refuse("FileReadRangeOutsideExpectedInput");
                        break;
                    }
                    progress.AddReadRange(read.Offset, readEnd);
                    progress.ReadBytes = checked(progress.ReadBytes + read.BytesRead);
                    progress.ReadCount++;
                    _matchedFileEvents++;
                }
                break;

            default:
                Refuse("UnknownKernelObservation");
                break;
        }
    }

    public CscFileIoResult Complete()
    {
        if (_refusal is not null) return new CscFileIoResult(null, _refusal);
        if (_eventsLost != 0) return new CscFileIoResult(null, "KernelEventsLost");
        if (!_childStarted || !_childStopped || _exitCode is null)
            return new CscFileIoResult(null, "CscProcessLifecycleIncomplete");
        if (_exitCode != 0) return new CscFileIoResult(null, "CscExitNotZero");
        if (_progressByPath.Values.Any(x => x.OpenCount == 0 || x.ReadCount == 0 || !x.HasCompleteReadCoverage))
            return new CscFileIoResult(null, "ExpectedInputReadCoverageIncomplete");

        ObservedCompilerInput[] inputs = _progressByPath.Values
            .OrderBy(x => x.Expected.Path, StringComparer.OrdinalIgnoreCase)
            .Select(x => new ObservedCompilerInput(x.Expected.Path, x.Expected.Sha256,
                x.Expected.Bytes, x.ReadBytes, x.OpenCount, x.ReadCount))
            .ToArray();
        return new CscFileIoResult(new CscFileIoReceipt(ReceiptSchema, _parentPid, _cscPid,
            _parentProcessKey, _cscProcessKey,
            _exitCode.Value, inputs, _matchedFileEvents, _ignoredOtherProcessEvents), null);
    }

    public static string SerializeAcceptedReceipt(CscFileIoResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Accepted) throw new InvalidOperationException("Refused observations have no serializable receipt.");
        return JsonSerializer.Serialize(result.Receipt);
    }

    private bool IsCscEvent(int processId)
    {
        if (processId == _cscPid) return true;
        _ignoredOtherProcessEvents++;
        return false;
    }

    private bool TryResolveFileKey(ulong fileKey, out string? path)
    {
        path = null;
        if (_ignoredFileKeys.Contains(fileKey)) return false;
        if (fileKey == 0 || !_fileKeyToAllowedPath.TryGetValue(fileKey, out path))
        {
            Refuse("UnmappedFileKeyOrPath");
            return false;
        }
        return true;
    }

    private void Refuse(string reason) => _refusal ??= reason;

    private static string NormalizePath(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private sealed class InputProgress(ExpectedCompilerInput expected)
    {
        private readonly SortedDictionary<long, long> _ranges = [];
        public ExpectedCompilerInput Expected { get; } = expected;
        public long ReadBytes { get; set; }
        public int OpenCount { get; set; }
        public int ReadCount { get; set; }

        public bool HasCompleteReadCoverage
        {
            get
            {
                long coveredThrough = 0;
                foreach ((long start, long end) in _ranges)
                {
                    if (start > coveredThrough) return false;
                    if (end > coveredThrough) coveredThrough = end;
                    if (coveredThrough >= Expected.Bytes) return true;
                }
                return coveredThrough >= Expected.Bytes;
            }
        }

        public void AddReadRange(long start, long end)
        {
            if (start < 0 || end <= start || end > Expected.Bytes)
                throw new ArgumentOutOfRangeException(nameof(start));
            if (_ranges.TryGetValue(start, out long priorEnd) && priorEnd == end) return;
            _ranges[start] = Math.Max(_ranges.GetValueOrDefault(start), end);
            var adjacent = _ranges.Where(pair => pair.Key <= end && pair.Value >= start).ToArray();
            if (adjacent.Length <= 1) return;
            long mergedStart = adjacent.Min(pair => pair.Key);
            long mergedEnd = adjacent.Max(pair => pair.Value);
            foreach ((long key, _) in adjacent) _ranges.Remove(key);
            _ranges[mergedStart] = mergedEnd;
        }
    }
}
