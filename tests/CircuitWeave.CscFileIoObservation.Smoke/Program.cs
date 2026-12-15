using CircuitWeave.CscFileIoObservation.Smoke;
using System.Diagnostics;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Collections.Immutable;
using CircuitWeave.Frontend.Roslyn.Bridge;

if (args.Length == 1 && args[0] == "--appcontainer-identity-probe") return 0;
if (args.Length == 1 && args[0] == "--hosted-host-check")
    return RunHostedHostCheck();
if (args.Length == 1 && args[0] == "--hosted-etw-file-read-check")
    return await RunHostedEtwFileReadCheck();
if (args.Length == 3 && args[0] == "--appcontainer-file-read-probe")
{
    if (args[1].Length < 2 || args[1][0] != '@') return 2;
    byte[] responseBytes = File.ReadAllBytes(args[1][1..]);
    byte[] sourceBytes = File.ReadAllBytes(args[2]);
    return responseBytes.Length > 0 && sourceBytes.Length > 0 ? 0 : 3;
}

if (args.Length != 0 && args[0] == "--observe-csc-child")
{
    int separator = Array.IndexOf(args, "--", 1);
    if (separator < 6 || args.Length <= separator + 1 ||
        !int.TryParse(args[1], out int maximumMilliseconds) || maximumMilliseconds is <= 0 or > 120_000)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { status = "Refused", reason = "InvalidObserverArguments" }));
        return 2;
    }

    var childStart = new ProcessStartInfo(args[2])
    {
        WorkingDirectory = args[3],
        UseShellExecute = false
    };
    for (int i = separator + 1; i < args.Length; i++) childStart.ArgumentList.Add(args[i]);
    var invocation = new WindowsCscEtwInvocation(childStart, args[4],
        args.Skip(5).Take(separator - 5).ToArray(), TimeSpan.FromMilliseconds(maximumMilliseconds));
    WindowsCscEtwResult liveResult = await WindowsCscEtwObserver.ObserveLaunchedChildAsync(invocation);
    if (!liveResult.Accepted)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { status = "Refused", reason = liveResult.Refusal }));
        return 2;
    }
    Console.WriteLine(WindowsCscEtwObserver.SerializeAcceptedReceipt(liveResult));
    return 0;
}

int checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new InvalidOperationException("Csc file-I/O smoke: " + name);
}

const int parentPid = 4100;
const int cscPid = 4101;
const ulong parentProcessKey = 0xabc;
const ulong cscProcessKey = 0xdef;
string responsePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw", "csc.rsp"));
string sourcePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw", "GetLow.cs"));
var expectedInputs = new[]
{
    new ExpectedCompilerInput(responsePath, Sha("response"), 128),
    new ExpectedCompilerInput(sourcePath, Sha("source"), 256),
};

static string Sha(string value) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
using var stagedLineageImages = new TemporaryProcessImageFixture();
void CompleteValidRun(
    CscFileIoObservationReducer reducer,
    int child = cscPid,
    int expectedParent = parentPid,
    ulong expectedParentKey = parentProcessKey,
    ulong childKey = cscProcessKey)
{
    reducer.Observe(new ProcessStarted(child, expectedParent, childKey, expectedParentKey));
    reducer.Observe(new FileNameMapped(child, 1, responsePath));
    reducer.Observe(new FileOpened(child, 1));
    reducer.Observe(new FileRead(child, 1, 0, 64));
    reducer.Observe(new FileRead(child, 1, 0, 64)); // overlapping reads are permitted, but coverage is unioned
    reducer.Observe(new FileRead(child, 1, 64, 64));
    reducer.Observe(new FileNameMapped(child, 2, sourcePath));
    reducer.Observe(new FileOpened(child, 2));
    reducer.Observe(new FileRead(child, 2, 0, 256));
    reducer.Observe(new ProcessStopped(child, 0, childKey));
}
CscFileIoObservationReducer NewReducer(IReadOnlyList<ExpectedCompilerInput>? inputs = null) =>
    new(new CscFileIoObservationPolicy(parentPid, cscPid, inputs ?? expectedInputs, parentProcessKey));

// Exact child, parent and complete byte-range coverage are accepted; the projection only has allowlisted paths.
var valid = NewReducer();
valid.Observe(new ProcessStarted(9999, 1)); // unrelated process is discarded
valid.Observe(new FileNameMapped(9999, 99, Path.Combine(Path.GetTempPath(), "unrelated-secret.log")));
valid.Observe(new FileOpened(9999, 99));
valid.Observe(new FileRead(9999, 99, 0, 1));
CompleteValidRun(valid);
CscFileIoResult accepted = valid.Complete();
Check(accepted.Accepted && accepted.Receipt!.Inputs.Count == 2, "valid exact process and input set accepted");
CscFileIoReceipt acceptedReceipt = accepted.Receipt!;
Check(acceptedReceipt.ParentPid == parentPid && acceptedReceipt.CscPid == cscPid &&
    acceptedReceipt.IgnoredOtherProcessEvents == 4, "parent binding and unrelated PID filtering");
string serialized = CscFileIoObservationReducer.SerializeAcceptedReceipt(accepted);
Check(!serialized.Contains("unrelated-secret.log", StringComparison.Ordinal), "unrelated process paths never persisted");
Check(acceptedReceipt.Inputs.All(x => Path.IsPathFullyQualified(x.Path) && x.ReadBytes > 0),
    "receipt contains only normalized allowlisted input paths and observed reads");

// The first refused condition has no path value in the projection.
var unrelatedCscFile = NewReducer();
unrelatedCscFile.Observe(new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey));
unrelatedCscFile.Observe(new FileNameMapped(cscPid, 99, Path.Combine(Path.GetTempPath(), "compiler-runtime.dll")));
unrelatedCscFile.Observe(new FileOpened(cscPid, 99));
unrelatedCscFile.Observe(new FileRead(cscPid, 99, 0, 32));
unrelatedCscFile.Observe(new FileNameMapped(cscPid, 1, responsePath));
unrelatedCscFile.Observe(new FileOpened(cscPid, 1));
unrelatedCscFile.Observe(new FileRead(cscPid, 1, 0, 128));
unrelatedCscFile.Observe(new FileNameMapped(cscPid, 2, sourcePath));
unrelatedCscFile.Observe(new FileOpened(cscPid, 2));
unrelatedCscFile.Observe(new FileRead(cscPid, 2, 0, 256));
unrelatedCscFile.Observe(new ProcessStopped(cscPid, 0, cscProcessKey));
CscFileIoResult unrelatedResult = unrelatedCscFile.Complete();
Check(unrelatedResult.Accepted && !CscFileIoObservationReducer.SerializeAcceptedReceipt(unrelatedResult)
    .Contains("compiler-runtime.dll", StringComparison.Ordinal),
    "mapped but non-allowlisted compiler runtime reads are not persisted as source inputs");

var wrongParent = NewReducer();
wrongParent.Observe(new ProcessStarted(cscPid, parentPid + 1, cscProcessKey, parentProcessKey));
Check(wrongParent.Complete().Refusal == "CscParentMismatch", "child ancestry mismatch refused");

var missingProcessKey = NewReducer();
missingProcessKey.Observe(new ProcessStarted(cscPid, parentPid));
Check(missingProcessKey.Complete().Refusal == "CscProcessKeyMismatch",
    "required parent/child process start keys refused when absent");

var missingName = NewReducer();
missingName.Observe(new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey));
missingName.Observe(new FileOpened(cscPid, 77));
Check(missingName.Complete().Refusal == "UnmappedFileKeyOrPath", "missing FileKey path mapping refused");

var emptyName = NewReducer();
emptyName.Observe(new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey));
emptyName.Observe(new FileNameMapped(cscPid, 78, null));
Check(emptyName.Complete().Refusal == "UnmappedFileKeyOrPath", "missing path name event refused");

var eventLoss = NewReducer();
CompleteValidRun(eventLoss);
eventLoss.Observe(new KernelEventsLost(1));
Check(eventLoss.Complete().Refusal == "KernelEventsLost", "any kernel event loss refuses the observation");

var truncatedIoEvent = NewReducer();
CompleteValidRun(truncatedIoEvent);
truncatedIoEvent.Observe(new KernelTraceTruncated("FileIORead"));
Check(truncatedIoEvent.Complete().Refusal == "KernelEventPayloadTruncated",
    "truncated ETW file-read payload refuses the observation");

var mutatedInput = NewReducer();
mutatedInput.Observe(new CompilerInputMutationDetected(sourcePath, Sha("source"), 256,
    Sha("mutated-source"), 256));
Check(mutatedInput.Complete().Refusal == "CompilerInputMutatedDuringObservation",
    "changed allowlisted source SHA refuses the observation");

var unreadInput = NewReducer();
unreadInput.Observe(new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey));
unreadInput.Observe(new FileNameMapped(cscPid, 1, responsePath));
unreadInput.Observe(new FileOpened(cscPid, 1));
unreadInput.Observe(new FileRead(cscPid, 1, 0, 128));
unreadInput.Observe(new FileNameMapped(cscPid, 2, sourcePath));
unreadInput.Observe(new FileOpened(cscPid, 2));
unreadInput.Observe(new FileRead(cscPid, 2, 0, 128)); // only half the source range
unreadInput.Observe(new ProcessStopped(cscPid, 0, cscProcessKey));
Check(unreadInput.Complete().Refusal == "ExpectedInputReadCoverageIncomplete", "partial source read coverage refused");

var outOfRange = NewReducer();
outOfRange.Observe(new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey));
outOfRange.Observe(new FileNameMapped(cscPid, 1, responsePath));
outOfRange.Observe(new FileOpened(cscPid, 1));
outOfRange.Observe(new FileRead(cscPid, 1, 0, 129));
Check(outOfRange.Complete().Refusal == "FileReadRangeOutsideExpectedInput", "read beyond pinned input length refused");

var duplicateGap = NewReducer();
duplicateGap.Observe(new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey));
duplicateGap.Observe(new FileNameMapped(cscPid, 1, responsePath));
duplicateGap.Observe(new FileOpened(cscPid, 1));
duplicateGap.Observe(new FileRead(cscPid, 1, 0, 64));
duplicateGap.Observe(new FileRead(cscPid, 1, 0, 64)); // total bytes equal the file size, but second half is missing
duplicateGap.Observe(new FileNameMapped(cscPid, 2, sourcePath));
duplicateGap.Observe(new FileOpened(cscPid, 2));
duplicateGap.Observe(new FileRead(cscPid, 2, 0, 256));
duplicateGap.Observe(new ProcessStopped(cscPid, 0, cscProcessKey));
Check(duplicateGap.Complete().Refusal == "ExpectedInputReadCoverageIncomplete",
    "duplicate byte reads do not conceal an unread response range");

var nonzeroExit = NewReducer();
nonzeroExit.Observe(new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey));
nonzeroExit.Observe(new ProcessStopped(cscPid, 1, cscProcessKey));
Check(nonzeroExit.Complete().Refusal == "CscExitNotZero", "nonzero compiler exit refused");

// Test-only adapter mapping: no TraceEvent source/session is created by these vectors.
string executablePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "tool", "csc.exe"));
byte[] processPayloadPrefix = new byte[8 + sizeof(int)];
BinaryPrimitives.WriteUInt64LittleEndian(processPayloadPrefix, cscProcessKey);
BinaryPrimitives.WriteInt32LittleEndian(processPayloadPrefix.AsSpan(8), cscPid);
Check(TraceEventAdapterMapping.TryReadPayloadProcessId(2, 8, 64, processPayloadPrefix,
        out int payloadProcessId, out _) && payloadProcessId == cscPid,
    "process start uses payload PID, not the event-header PID");
Check(!TraceEventAdapterMapping.TryReadPayloadProcessId(1, 8, 64, processPayloadPrefix,
        out _, out string? unsupportedProcessVersion) &&
    unsupportedProcessVersion == "UnsupportedProcessEventPayload",
    "unsupported process event version refused");
long mappedCreationTime = 134_100_000_000_000_000;
var processIdentity = new CscProcessIdentityObservation(cscPid, parentPid,
    cscProcessKey, parentProcessKey, mappedCreationTime, executablePath);
Check(TraceEventAdapterMapping.TryMapProcessStart(processIdentity, cscPid, parentPid,
        parentProcessKey, mappedCreationTime, executablePath, out ProcessStarted? mappedProcess, out _) &&
    mappedProcess == new ProcessStarted(cscPid, parentPid, cscProcessKey, parentProcessKey),
    "process start mapping preserves child and parent unique keys");
Check(TraceEventAdapterMapping.TryMapProcessStop(processIdentity, cscPid, cscProcessKey,
        parentPid, executablePath, 0, out ProcessStopped? mappedStop, out _) &&
    mappedStop == new ProcessStopped(cscPid, 0, cscProcessKey),
    "process stop mapping preserves the bound child identity");
Check(!TraceEventAdapterMapping.TryMapProcessStop(processIdentity with { ProcessId = cscPid + 1 },
        cscPid, cscProcessKey, parentPid, executablePath, 0, out _, out string? badStopPid) &&
    badStopPid == "CscProcessStopIdentityMismatch", "process stop PID mismatch refused");
Check(!TraceEventAdapterMapping.TryMapProcessStop(processIdentity with { ProcessKey = cscProcessKey + 1 },
        cscPid, cscProcessKey, parentPid, executablePath, 0, out _, out string? badStopKey) &&
    badStopKey == "CscProcessStopIdentityMismatch", "process stop key mismatch refused");
Check(!TraceEventAdapterMapping.TryMapProcessStop(processIdentity with { ParentProcessId = parentPid + 1 },
        cscPid, cscProcessKey, parentPid, executablePath, 0, out _, out string? badStopParent) &&
    badStopParent == "CscProcessStopIdentityMismatch", "process stop parent PID mismatch refused");
Check(!TraceEventAdapterMapping.TryMapProcessStop(processIdentity with { ImagePath = Path.Combine(Path.GetTempPath(), "csc.exe") },
        cscPid, cscProcessKey, parentPid, executablePath, 0, out _, out string? badStopImage) &&
    badStopImage == "CscProcessStopIdentityMismatch", "process stop full image path mismatch refused");
Check(!TraceEventAdapterMapping.TryMapProcessStart(processIdentity with { ProcessId = cscPid + 1 },
        cscPid, parentPid, parentProcessKey, mappedCreationTime, executablePath, out _, out string? badPid) &&
    badPid == "CscProcessIdentityMismatch", "process start PID mismatch refused");
Check(!TraceEventAdapterMapping.TryMapProcessStart(processIdentity with { ParentProcessKey = parentProcessKey + 1 },
        cscPid, parentPid, parentProcessKey, mappedCreationTime, executablePath, out _, out string? badParentKey) &&
    badParentKey == "CscProcessIdentityMismatch", "process start parent key mismatch refused");
Check(!TraceEventAdapterMapping.TryMapProcessStart(processIdentity with { CreationTimeFileTimeUtc = mappedCreationTime + 1 },
        cscPid, parentPid, parentProcessKey, mappedCreationTime, executablePath, out _, out string? badCreationTime) &&
    badCreationTime == "CscProcessIdentityMismatch", "process start creation-time mismatch refused");
Check(!TraceEventAdapterMapping.TryMapProcessStart(processIdentity with { ImagePath = Path.Combine(Path.GetTempPath(), "csc.exe") },
        cscPid, parentPid, parentProcessKey, mappedCreationTime, executablePath, out _, out string? badImagePath) &&
    badImagePath == "CscProcessIdentityMismatch", "same-name executable at another full path refused");

// Host callback and normalized process-start delivery may race in either order.
long childCreationTime = 134_100_000_000_000_000;
var startBeforeCallback = new HostedChildCorrelation(parentPid, parentProcessKey, executablePath);
Check(startBeforeCallback.ObserveStart(new NormalizedProcessStart(cscPid, parentPid, cscProcessKey,
        parentProcessKey, childCreationTime, executablePath)) &&
    startBeforeCallback.BindHost(new HostedChildIdentity((uint)cscPid, childCreationTime)) &&
    startBeforeCallback.MatchedStart?.ProcessKey == cscProcessKey,
    "ETW process start before suspended-child callback binds PID plus creation time");
var callbackBeforeStart = new HostedChildCorrelation(parentPid, parentProcessKey, executablePath);
Check(callbackBeforeStart.BindHost(new HostedChildIdentity((uint)cscPid, childCreationTime)) &&
    callbackBeforeStart.ObserveStart(new NormalizedProcessStart(cscPid, parentPid, cscProcessKey,
        parentProcessKey, childCreationTime, executablePath)) &&
    callbackBeforeStart.MatchedStart?.ProcessKey == cscProcessKey,
    "suspended-child callback before ETW process start binds PID plus creation time");
var mismatchedCreation = new HostedChildCorrelation(parentPid, parentProcessKey, executablePath);
mismatchedCreation.BindHost(new HostedChildIdentity((uint)cscPid, childCreationTime));
Check(!mismatchedCreation.ObserveStart(new NormalizedProcessStart(cscPid, parentPid, cscProcessKey,
        parentProcessKey, childCreationTime + 1, executablePath)) &&
    mismatchedCreation.Refusal == "CscProcessIdentityMismatch",
    "host and ETW creation-time mismatch refused");
var missingHostedStart = new HostedChildCorrelation(parentPid, parentProcessKey, executablePath);
missingHostedStart.BindHost(new HostedChildIdentity((uint)cscPid, childCreationTime));
Check(missingHostedStart.MatchedStart is null, "missing ETW process start never binds a child key");
var mismatchedHostedPid = new HostedChildCorrelation(parentPid, parentProcessKey, executablePath);
mismatchedHostedPid.BindHost(new HostedChildIdentity((uint)cscPid + 1, childCreationTime));
mismatchedHostedPid.ObserveStart(new NormalizedProcessStart(cscPid, parentPid, cscProcessKey,
    parentProcessKey, childCreationTime, executablePath));
Check(mismatchedHostedPid.Refusal == "CscProcessIdentityMismatch", "host PID mismatch refused");

// Test-only root->MSBuild->Csc lineage: callback identity pins the root PID+creation time,
// each descendant must join by PID and unique parent key, and the final FileIO receipt
// must name the same Csc PID/key and its exact parent from that tree.
const int lineageRootPid = 5100;
const int lineageBuildPid = 5101;
const int lineageCscPid = 5102;
const ulong lineageRootKey = 0x5100;
const ulong lineageBuildKey = 0x5101;
const ulong lineageCscKey = 0x5102;
const long lineageRootCreation = 134_100_000_000_000_100;
ProcessImagePin lineageRootPin = stagedLineageImages.StageAndHash("dotnet.exe", "root image bytes");
ProcessImagePin lineageBuildPin = stagedLineageImages.StageAndHash("MSBuild.dll", "build image bytes");
ProcessImagePin lineageCscPin = stagedLineageImages.StageAndHash("csc.dll", "Csc image bytes");
string lineageRootImage = lineageRootPin.Path;
string lineageBuildImage = lineageBuildPin.Path;
string lineageCscImage = lineageCscPin.Path;
string lineageRootSha = lineageRootPin.Sha256;
string lineageCscSha = lineageCscPin.Sha256;
CscProcessLineagePolicy lineagePolicy = new(parentPid, parentProcessKey,
    lineageRootImage, lineageRootSha, lineageCscImage, lineageCscSha,
    MaximumProcesses: 8, MaximumDepth: 4);
CscProcessLineageReducer NewLineageReducer(int? callbackRootPid = null, long? callbackCreation = null)
{
    var reducer = new CscProcessLineageReducer(lineagePolicy);
    reducer.BindHostRoot(new HostedChildIdentity((uint)(callbackRootPid ?? lineageRootPid),
        callbackCreation ?? lineageRootCreation));
    return reducer;
}
void CompleteValidLineage(CscProcessLineageReducer reducer,
    int rootPid = lineageRootPid, int buildPid = lineageBuildPid, int compilerPid = lineageCscPid)
{
    reducer.ObserveStart(new NormalizedProcessStart(rootPid, parentPid, lineageRootKey,
        parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
    reducer.ObserveStart(new NormalizedProcessStart(buildPid, rootPid, lineageBuildKey,
        lineageRootKey, lineageRootCreation + 1, lineageBuildImage, lineageBuildPin.Sha256));
    reducer.ObserveStart(new NormalizedProcessStart(compilerPid, buildPid, lineageCscKey,
        lineageBuildKey, lineageRootCreation + 2, lineageCscImage, lineageCscSha));
    reducer.ObserveStop(new NormalizedProcessStop(compilerPid, lineageCscKey, 0));
    reducer.ObserveStop(new NormalizedProcessStop(buildPid, lineageBuildKey, 0));
    reducer.ObserveStop(new NormalizedProcessStop(rootPid, lineageRootKey, 0));
}

var validLineage = NewLineageReducer();
CompleteValidLineage(validLineage);
CscProcessLineageResult acceptedLineage = validLineage.Complete();
Check(acceptedLineage.Accepted && acceptedLineage.Receipt!.RootProcessId == lineageRootPid &&
      acceptedLineage.Receipt.RootCreationTimeFileTimeUtc == lineageRootCreation &&
      acceptedLineage.Receipt.CscProcessId == lineageCscPid &&
      acceptedLineage.Receipt.CscParentProcessId == lineageBuildPid &&
      acceptedLineage.Receipt.Processes.Select(process => process.Depth).SequenceEqual([0, 1, 2]),
    "root callback identity and bounded root-to-child-to-Csc lineage accepted");

var rootStartBeforeCallback = new CscProcessLineageReducer(lineagePolicy);
bool rootStartBuffered = rootStartBeforeCallback.ObserveStart(new NormalizedProcessStart(
    lineageRootPid, parentPid, lineageRootKey, parentProcessKey, lineageRootCreation,
    lineageRootImage, lineageRootPin.Sha256));
bool rootCallbackMatched = rootStartBeforeCallback.BindHostRoot(new HostedChildIdentity(
    (uint)lineageRootPid, lineageRootCreation));
rootStartBeforeCallback.ObserveStart(new NormalizedProcessStart(lineageBuildPid, lineageRootPid,
    lineageBuildKey, lineageRootKey, lineageRootCreation + 1, lineageBuildImage, lineageBuildPin.Sha256));
rootStartBeforeCallback.ObserveStart(new NormalizedProcessStart(lineageCscPid, lineageBuildPid,
    lineageCscKey, lineageBuildKey, lineageRootCreation + 2, lineageCscImage, lineageCscSha));
rootStartBeforeCallback.ObserveStop(new NormalizedProcessStop(lineageCscPid, lineageCscKey, 0));
rootStartBeforeCallback.ObserveStop(new NormalizedProcessStop(lineageBuildPid, lineageBuildKey, 0));
rootStartBeforeCallback.ObserveStop(new NormalizedProcessStop(lineageRootPid, lineageRootKey, 0));
Check(rootStartBuffered && rootCallbackMatched && rootStartBeforeCallback.Complete().Accepted,
    "ETW root start is buffered until suspended-child PID and creation callback identity arrive");

var rootStartCallbackMismatch = new CscProcessLineageReducer(lineagePolicy);
rootStartCallbackMismatch.ObserveStart(new NormalizedProcessStart(lineageRootPid, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
Check(!rootStartCallbackMismatch.BindHostRoot(new HostedChildIdentity(
        (uint)lineageRootPid, lineageRootCreation + 1)) &&
      rootStartCallbackMismatch.Refusal == "HostRootCreationIdentityMismatch",
    "buffered ETW root start with mismatched callback creation time is refused");

var duplicateUnboundRootStart = new CscProcessLineageReducer(lineagePolicy);
NormalizedProcessStart unboundRootStart = new(lineageRootPid, parentPid, lineageRootKey,
    parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256);
duplicateUnboundRootStart.ObserveStart(unboundRootStart);
Check(!duplicateUnboundRootStart.ObserveStart(unboundRootStart with { ProcessKey = lineageRootKey + 1 }) &&
      duplicateUnboundRootStart.Refusal == "DuplicateUnboundHostRootStart",
    "duplicate root starts before host callback are refused as ambiguous");

var wrongLineageRootPid = NewLineageReducer();
wrongLineageRootPid.ObserveStart(new NormalizedProcessStart(lineageRootPid + 1, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
Check(wrongLineageRootPid.Complete().Refusal == "HostRootPidMismatch",
    "root process PID mismatch against suspended-child callback refused");
var wrongLineageRootCreation = NewLineageReducer();
wrongLineageRootCreation.ObserveStart(new NormalizedProcessStart(lineageRootPid, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation + 1, lineageRootImage, lineageRootPin.Sha256));
Check(wrongLineageRootCreation.Complete().Refusal == "HostRootCreationIdentityMismatch",
    "root process creation-time mismatch against suspended-child callback refused");
var wrongLineageParentPid = NewLineageReducer();
wrongLineageParentPid.ObserveStart(new NormalizedProcessStart(lineageRootPid, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
wrongLineageParentPid.ObserveStart(new NormalizedProcessStart(lineageBuildPid, lineageRootPid + 1,
    lineageBuildKey, lineageRootKey, lineageRootCreation + 1, lineageBuildImage, lineageBuildPin.Sha256));
Check(wrongLineageParentPid.Complete().Refusal == "DescendantParentIdentityMismatch",
    "descendant parent PID mismatch with a known parent process key refused");
var wrongLineageParentKey = NewLineageReducer();
wrongLineageParentKey.ObserveStart(new NormalizedProcessStart(lineageRootPid, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
wrongLineageParentKey.ObserveStart(new NormalizedProcessStart(lineageBuildPid, lineageRootPid,
    lineageBuildKey, lineageRootKey + 1, lineageRootCreation + 1, lineageBuildImage, lineageBuildPin.Sha256));
Check(wrongLineageParentKey.Complete().Refusal == "DescendantParentIdentityMismatch",
    "descendant parent unique-key mismatch refused");
var wrongLineageCscParent = NewLineageReducer();
wrongLineageCscParent.ObserveStart(new NormalizedProcessStart(lineageRootPid, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
wrongLineageCscParent.ObserveStart(new NormalizedProcessStart(lineageBuildPid, lineageRootPid,
    lineageBuildKey, lineageRootKey, lineageRootCreation + 1, lineageBuildImage, lineageBuildPin.Sha256));
wrongLineageCscParent.ObserveStart(new NormalizedProcessStart(lineageCscPid, parentPid + 1,
    lineageCscKey, parentProcessKey + 1, lineageRootCreation + 2, lineageCscImage, lineageCscSha));
Check(wrongLineageCscParent.Complete().Refusal == "ExpectedCscDescendantNotObserved",
    "matching Csc image outside the pinned root parent chain is not accepted");

var wrongLineageImage = NewLineageReducer();
wrongLineageImage.ObserveStart(new NormalizedProcessStart(lineageRootPid, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
wrongLineageImage.ObserveStart(new NormalizedProcessStart(lineageBuildPid, lineageRootPid,
    lineageBuildKey, lineageRootKey, lineageRootCreation + 1, lineageBuildImage, lineageBuildPin.Sha256));
wrongLineageImage.ObserveStart(new NormalizedProcessStart(lineageCscPid, lineageBuildPid,
    lineageCscKey, lineageBuildKey, lineageRootCreation + 2, lineageCscImage, Sha("changed-csc-image")));
Check(wrongLineageImage.Complete().Refusal == "CscDescendantImagePinMismatch",
    "Csc descendant image SHA mismatch refused");
var ambiguousLineage = NewLineageReducer();
ambiguousLineage.ObserveStart(new NormalizedProcessStart(lineageRootPid, parentPid,
    lineageRootKey, parentProcessKey, lineageRootCreation, lineageRootImage, lineageRootPin.Sha256));
ambiguousLineage.ObserveStart(new NormalizedProcessStart(lineageBuildPid, lineageRootPid,
    lineageBuildKey, lineageRootKey, lineageRootCreation + 1, lineageBuildImage, lineageBuildPin.Sha256));
ambiguousLineage.ObserveStart(new NormalizedProcessStart(lineageCscPid, lineageBuildPid,
    lineageCscKey, lineageBuildKey, lineageRootCreation + 2, lineageCscImage, lineageCscSha));
ambiguousLineage.ObserveStart(new NormalizedProcessStart(lineageCscPid + 1, lineageBuildPid,
    lineageCscKey + 1, lineageBuildKey, lineageRootCreation + 3, lineageCscImage, lineageCscSha));
Check(ambiguousLineage.Complete().Refusal == "AmbiguousCscDescendantLineage",
    "multiple exact pinned Csc descendants in one root lineage refused");
var lostLineageEvents = NewLineageReducer();
lostLineageEvents.ObserveEventsLost(2);
Check(lostLineageEvents.Complete().Refusal == "KernelEventsLost",
    "lost process/file-I/O events refuse lineage evidence");
var truncatedLineageEvent = NewLineageReducer();
truncatedLineageEvent.ObserveTruncatedEvent("ProcessStart");
Check(truncatedLineageEvent.Complete().Refusal == "KernelEventPayloadTruncated",
    "truncated process event payload refuses lineage evidence");

var lineageReads = new CscFileIoObservationReducer(new CscFileIoObservationPolicy(
    lineageBuildPid, lineageCscPid, expectedInputs, lineageBuildKey));
CompleteValidRun(lineageReads, lineageCscPid, lineageBuildPid, lineageBuildKey, lineageCscKey);
CscFileIoResult acceptedLineageReads = lineageReads.Complete();
var candidateHostResult = new SyntheticHostOutcome("CandidateOnly", 0, false, false, true,
    true, true, true, true);
Check(HostedObservationAcceptance.TryAccept(acceptedLineage, acceptedLineageReads,
        candidateHostResult, out _),
    "exact Csc read receipt binds to the same descendant process and parent keys");
var wrongLineageReadPid = new CscFileIoObservationReducer(new CscFileIoObservationPolicy(
    lineageBuildPid, lineageCscPid + 1, expectedInputs, lineageBuildKey));
CompleteValidRun(wrongLineageReadPid, lineageCscPid + 1, lineageBuildPid, lineageBuildKey, lineageCscKey);
Check(!HostedObservationAcceptance.TryAccept(acceptedLineage, wrongLineageReadPid.Complete(),
        candidateHostResult, out string wrongLineageReadPidRefusal) &&
      wrongLineageReadPidRefusal == "CscReadObservationLineageMismatch",
    "Csc FileIO child PID mismatch with selected descendant refused");
var incompleteLineageReads = new CscFileIoObservationReducer(new CscFileIoObservationPolicy(
    lineageBuildPid, lineageCscPid, expectedInputs, lineageBuildKey));
incompleteLineageReads.Observe(new ProcessStarted(lineageCscPid, lineageBuildPid, lineageCscKey, lineageBuildKey));
incompleteLineageReads.Observe(new FileNameMapped(lineageCscPid, 31, responsePath));
incompleteLineageReads.Observe(new FileOpened(lineageCscPid, 31));
incompleteLineageReads.Observe(new FileRead(lineageCscPid, 31, 0, 128));
incompleteLineageReads.Observe(new FileNameMapped(lineageCscPid, 32, sourcePath));
incompleteLineageReads.Observe(new FileOpened(lineageCscPid, 32));
incompleteLineageReads.Observe(new FileRead(lineageCscPid, 32, 0, 128));
incompleteLineageReads.Observe(new ProcessStopped(lineageCscPid, 0, lineageCscKey));
Check(!HostedObservationAcceptance.TryAccept(acceptedLineage, incompleteLineageReads.Complete(),
        candidateHostResult, out string incompleteLineageRefusal) &&
      incompleteLineageRefusal == "ExpectedInputReadCoverageIncomplete",
    "incomplete exact-descendant Csc input read coverage refused");

var hostBoundForGate = new HostedChildCorrelation(parentPid, parentProcessKey, executablePath);
hostBoundForGate.BindHost(new HostedChildIdentity((uint)cscPid, childCreationTime));
hostBoundForGate.ObserveStart(new NormalizedProcessStart(cscPid, parentPid, cscProcessKey,
    parentProcessKey, childCreationTime, executablePath));
var syntheticHostSuccess = new SyntheticHostOutcome("CandidateOnly", 0, false, false, true, true, true, true, true);
Check(HostedObservationAcceptance.TryAccept(hostBoundForGate, accepted, syntheticHostSuccess, out _),
    "synthetic hosted outcome accepted only after correlated lifecycle, successful exit, and cleanup");
foreach (SyntheticHostOutcome failedHost in new[]
{
    syntheticHostSuccess with { Status = "Refused" },
    syntheticHostSuccess with { ExitCode = 1 },
    syntheticHostSuccess with { TimedOut = true },
    syntheticHostSuccess with { Cancelled = true },
    syntheticHostSuccess with { InputHashesStable = false },
    syntheticHostSuccess with { ProfileDeleted = false },
    syntheticHostSuccess with { JobClosed = false },
    syntheticHostSuccess with { AclsRestored = false },
    syntheticHostSuccess with { AliasRemoved = false }
})
    Check(!HostedObservationAcceptance.TryAccept(hostBoundForGate, accepted, failedHost, out _),
        "host refusal, cancel/timeout or incomplete cleanup never produces hosted acceptance");

var allowedPaths = expectedInputs.Select(input => input.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
Check(TraceEventAdapterMapping.TryMapFileIoRequest(cscPid, cscPid, 71, 8, responsePath,
        64, 64, isRead: true, allowedPaths, out KernelFileIoRequest? mappedRead, out _) &&
    mappedRead == new KernelFileIoRequest(cscPid, 71, 8, responsePath, 64, 64, true),
    "allowlisted read initiation mapping preserves IRP, file key and requested range");
Check(!TraceEventAdapterMapping.TryMapFileIoRequest(cscPid + 1, cscPid, 72, 8, responsePath,
        0, 64, isRead: true, allowedPaths, out _, out _), "unrelated process read discarded");
Check(!TraceEventAdapterMapping.TryMapFileIoRequest(cscPid, cscPid, 73, 8,
        Path.Combine(Path.GetTempPath(), "unrelated-secret.log"), 0, 64, isRead: true,
        allowedPaths, out _, out _), "non-allowlisted path discarded without projection");
Check(!TraceEventAdapterMapping.TryMapFileIoRequest(cscPid, cscPid, 0, 8, responsePath,
        0, 64, isRead: true, allowedPaths, out _, out string? invalidIrp) &&
    invalidIrp == "InvalidAllowlistedFileIoRequest", "zero IRP refused");
Check(!TraceEventAdapterMapping.TryMapFileIoRequest(cscPid, cscPid, 74, 8, null,
        0, 64, isRead: true, allowedPaths, out _, out string? missingPath) &&
    missingPath == "UnmappedCscFilePath", "missing Csc file path mapping refused");

var readRequest = new KernelFileIoRequest(cscPid, 75, 9, responsePath, 64, 64, true);
Check(TraceEventAdapterMapping.TryMapSuccessfulReadCompletion(readRequest,
        new KernelFileIoCompletion(cscPid, 75, 0, 32), out CompletedInputRead? completedRead, out _) &&
    completedRead == new CompletedInputRead(responsePath, 9, 64, 32),
    "successful operation end maps actual completed bytes");
Check(!TraceEventAdapterMapping.TryMapSuccessfulReadCompletion(readRequest,
        new KernelFileIoCompletion(cscPid, 75, unchecked((int)0xc0000005), 32), out _,
        out string? failedStatus) && failedStatus == "FileIoOperationFailed",
    "failed NTSTATUS refused");
Check(!TraceEventAdapterMapping.TryMapSuccessfulReadCompletion(readRequest,
        new KernelFileIoCompletion(cscPid + 1, 75, 0, 32), out _, out string? wrongProcess) &&
    wrongProcess == "FileIoCompletionMismatch", "completion process mismatch refused");
Check(!TraceEventAdapterMapping.TryMapSuccessfulReadCompletion(readRequest,
        new KernelFileIoCompletion(cscPid, 76, 0, 32), out _, out string? wrongIrp) &&
    wrongIrp == "FileIoCompletionMismatch", "completion IRP mismatch refused");
Check(!TraceEventAdapterMapping.TryMapSuccessfulReadCompletion(readRequest,
        new KernelFileIoCompletion(cscPid, 75, 0, 65), out _, out string? tooManyBytes) &&
    tooManyBytes == "InvalidFileIoCompletedByteCount", "completed byte count above request refused");
Check(!TraceEventAdapterMapping.TryMapSuccessfulReadCompletion(readRequest,
        new KernelFileIoCompletion(cscPid, 75, 0, 0), out _, out string? zeroBytes) &&
    zeroBytes == "InvalidFileIoCompletedByteCount", "zero-byte completion refused");

var irps = new OneToOneIrpCorrelator<KernelFileIoRequest>();
Check(irps.TryBegin(80, readRequest, out _), "unique tracked IRP begins");
Check(!irps.TryBegin(80, readRequest, out string? duplicateRequest) &&
    duplicateRequest == "ReusedOrAmbiguousFileIoIrp", "duplicate pending IRP request refused");
var irpsAfterCompletion = new OneToOneIrpCorrelator<KernelFileIoRequest>();
Check(irpsAfterCompletion.TryBegin(81, readRequest with { Irp = 81 }, out _) &&
    irpsAfterCompletion.TryComplete(81, out KernelFileIoRequest? correlated, out _) &&
    correlated == (readRequest with { Irp = 81 }), "IRP begin/end joins exactly once");
Check(!irpsAfterCompletion.TryComplete(81, out _, out string? duplicateCompletion) &&
    duplicateCompletion == "DuplicateOrStaleFileIoCompletion", "duplicate/stale IRP completion refused");
Check(!irpsAfterCompletion.TryBegin(81, readRequest with { Irp = 81 }, out string? reusedPointer) &&
    reusedPointer == "ReusedOrAmbiguousFileIoIrp", "sequential IRP pointer reuse refused");

Console.WriteLine($"Csc FileIO reducer and TraceEvent mapping: {checks} checks passed; no ETW session started; live observation remains NotRun.");
return 0;

#pragma warning disable CA1416 // Guarded by OperatingSystem.IsWindows() before calling the annotated host API.
static int RunHostedHostCheck()
{
    if (!OperatingSystem.IsWindows())
    {
        Console.WriteLine("SKIP native host callback smoke requires Windows; live ETW/Csc remains NotRun.");
        return 0;
    }

    string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
    if (!File.Exists(dotnet)) throw new FileNotFoundException("dotnet host required for the identity probe is unavailable.", dotnet);
    string assembly = System.Reflection.Assembly.GetEntryAssembly()?.Location ?? throw new InvalidOperationException("Smoke assembly path unavailable.");
    WindowsAppContainerProcessHostV1.SandboxLease lease = WindowsAppContainerProcessHostV1.CreateFreshSandbox();
    string tools = Path.Combine(lease.Path, "tools");
    string app = Path.Combine(lease.Path, "app");
    string output = Path.Combine(lease.Path, "output");
    Directory.CreateDirectory(output);
    Directory.CreateDirectory(tools);
    Directory.CreateDirectory(app);
    File.Copy(dotnet, Path.Combine(tools, "dotnet.exe"));
    string dotnetRoot = Path.GetDirectoryName(dotnet)!;
    string runtime = Path.Combine(dotnetRoot, "shared", "Microsoft.NETCore.App", Environment.Version.ToString());
    string fxrRoot = Path.Combine(dotnetRoot, "host", "fxr");
    if (!Directory.Exists(runtime) || !Directory.Exists(fxrRoot))
        throw new DirectoryNotFoundException("Matching .NET runtime and hostfxr are required for hosted smoke.");
    string fxr = Directory.GetDirectories(fxrRoot).OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase).First();
    CopyDirectory(fxr, Path.Combine(tools, "host", "fxr", Path.GetFileName(fxr)!));
    CopyDirectory(runtime, Path.Combine(tools, "shared", "Microsoft.NETCore.App", Environment.Version.ToString()));
    CopyDirectory(AppContext.BaseDirectory, app);
    string stagedAssembly = Path.Combine(app, Path.GetFileName(assembly));
    const ulong syntheticParentKey = 0xabc;
    const ulong syntheticChildKey = 0xdef;
    string stagedDotnet = Path.Combine(tools, "dotnet.exe");
    string response = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw", "synthetic.rsp"));
    string source = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw", "Synthetic.cs"));
    ExpectedCompilerInput[] inputs =
    [
        new(response, Convert.ToHexStringLower(SHA256.HashData("response"u8)), 8),
        new(source, Convert.ToHexStringLower(SHA256.HashData("source"u8)), 6)
    ];
    var correlation = new HostedChildCorrelation(Environment.ProcessId, syntheticParentKey, stagedDotnet);
    CscFileIoResult? replayed = null;

    // This injected launcher is the real host Run API. Its callback is the sole source
    // of the PID+creation-time identity; the fake normalized event source injects data.
    WindowsAppContainerProcessHostV1.Result Launch(Action<WindowsAppContainerProcessHostV1.SuspendedChildIdentity> onSuspended) =>
        WindowsAppContainerProcessHostV1.Run(new WindowsAppContainerProcessHostV1.Request(
            lease, stagedDotnet, [stagedAssembly, "--appcontainer-identity-probe"], tools,
            ImmutableDictionary<string, string>.Empty
                .Add("DOTNET_ROOT", tools)
                .Add("DOTNET_ROOT_X64", tools)
                .Add("DOTNET_MULTILEVEL_LOOKUP", "0")
                .Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
                .Add("TEMP", output)
                .Add("TMP", output),
            [new(tools), new(app)], [new(output)], 20, 256L << 20)
        {
            SuspendedChildCreated = onSuspended
        });

    WindowsAppContainerProcessHostV1.Result host = Launch(identity =>
    {
        if (!correlation.BindHost(new HostedChildIdentity(identity.ProcessId, identity.CreationTimeFileTimeUtc)))
            throw new InvalidOperationException("Host child identity did not bind.");
        var fakeEvents = new FakeNormalizedEventSource();
        replayed = fakeEvents.Replay(correlation, Environment.ProcessId, syntheticParentKey,
            syntheticChildKey, stagedDotnet, inputs);
    });
    string refusal = "HostLaunchDidNotReturnAnObservation";
    if (replayed is null || !HostedObservationAcceptance.TryAccept(correlation, replayed,
            new SyntheticHostOutcome(host.Status, host.ExitCode, host.TimedOut, false, true,
                host.AppContainerProfileDeleted, host.JobClosed, host.AclsRestored,
                host.ExternalWorkingDirectoryAliasRemoved), out refusal))
        throw new InvalidOperationException("Real host callback/result plus fake normalized replay refused: " +
            (replayed?.Refusal ?? refusal) + "; host=" + JsonSerializer.Serialize(host));
    lease.Close();
    Console.WriteLine("PASS WindowsAppContainerProcessHostV1.Run callback PID+creation-time binding, fake normalized lifecycle/read replay, exit, and cleanup; no ETW session or Csc semantic claim; live evidence NotRun.");
    return 0;

    static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        foreach (string directory in Directory.GetDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }
}

static async Task<int> RunHostedEtwFileReadCheck()
{
    if (!OperatingSystem.IsWindows())
    {
        Console.WriteLine("SKIP native host and kernel ETW smoke requires Windows; live ETW evidence remains NotRun.");
        return 0;
    }

    string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
    if (!File.Exists(dotnet)) throw new FileNotFoundException("dotnet host required for the hosted ETW probe is unavailable.", dotnet);
    string assembly = System.Reflection.Assembly.GetEntryAssembly()?.Location ??
        throw new InvalidOperationException("Smoke assembly path unavailable.");
    WindowsAppContainerProcessHostV1.SandboxLease lease = WindowsAppContainerProcessHostV1.CreateFreshSandbox();
    try
    {
        string tools = Path.Combine(lease.Path, "tools");
        string app = Path.Combine(lease.Path, "app");
        string input = Path.Combine(lease.Path, "input");
        string output = Path.Combine(lease.Path, "output");
        Directory.CreateDirectory(tools);
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
        File.Copy(dotnet, Path.Combine(tools, "dotnet.exe"));
        string dotnetRoot = Path.GetDirectoryName(dotnet)!;
        string runtime = Path.Combine(dotnetRoot, "shared", "Microsoft.NETCore.App", Environment.Version.ToString());
        string fxrRoot = Path.Combine(dotnetRoot, "host", "fxr");
        if (!Directory.Exists(runtime) || !Directory.Exists(fxrRoot))
            throw new DirectoryNotFoundException("Matching .NET runtime and hostfxr are required for hosted ETW smoke.");
        string fxr = Directory.GetDirectories(fxrRoot).OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase).First();
        CopyDirectory(fxr, Path.Combine(tools, "host", "fxr", Path.GetFileName(fxr)!));
        CopyDirectory(runtime, Path.Combine(tools, "shared", "Microsoft.NETCore.App", Environment.Version.ToString()));
        CopyDirectory(AppContext.BaseDirectory, app);

        string stagedAssembly = Path.Combine(app, Path.GetFileName(assembly));
        string stagedDotnet = Path.Combine(tools, "dotnet.exe");
        string response = Path.Combine(input, "probe.rsp");
        string source = Path.Combine(input, "Probe.cs");
        File.WriteAllText(response, "--bounded-hosted-read-probe", new System.Text.UTF8Encoding(false));
        File.WriteAllText(source, "internal static class Probe { }", new System.Text.UTF8Encoding(false));
        var startInfo = new ProcessStartInfo(stagedDotnet)
        {
            WorkingDirectory = tools,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(stagedAssembly);
        startInfo.ArgumentList.Add("--appcontainer-file-read-probe");
        startInfo.ArgumentList.Add("@" + response);
        startInfo.ArgumentList.Add(source);
        var invocation = new WindowsCscEtwInvocation(startInfo, response, [response, source], TimeSpan.FromSeconds(60));

        WindowsCscEtwResult observed = await WindowsCscEtwObserver.ObserveHostedChildAsync(invocation,
            (onSuspended, cancellation) => WindowsAppContainerProcessHostV1.Run(
                new WindowsAppContainerProcessHostV1.Request(
                    lease, stagedDotnet,
                    [stagedAssembly, "--appcontainer-file-read-probe", "@" + response, source],
                    tools,
                    ImmutableDictionary<string, string>.Empty
                        .Add("DOTNET_ROOT", tools)
                        .Add("DOTNET_ROOT_X64", tools)
                        .Add("DOTNET_MULTILEVEL_LOOKUP", "0")
                        .Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
                        .Add("TEMP", output)
                        .Add("TMP", output),
                    [new(tools), new(app), new(input)], [new(output)], 70, 256L << 20)
                {
                    CancellationToken = cancellation,
                    SuspendedChildCreated = onSuspended
                }));

        if (!observed.Accepted)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "Refused",
                reason = observed.Refusal ?? "HostedEtwObservationRefused",
                scope = "OptInSmokeOnly; no Csc; no semantic-consumption or qualification claim"
            }));
            return 2;
        }

        Console.WriteLine("PASS hosted child ETW read smoke: real AppContainer callback identity matched ETW PID+creation time and full executable path; " +
            "bounded allowlisted reads and cleanup verified. CandidateOnly; no Csc semantic-consumption or qualification claim.");
        Console.WriteLine(WindowsCscEtwObserver.SerializeAcceptedReceipt(observed));
        return 0;
    }
    finally
    {
        lease.Close();
    }

    static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        foreach (string directory in Directory.GetDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }
}
#pragma warning restore CA1416
