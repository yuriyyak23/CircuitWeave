using System.Collections.Immutable;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Experimental Windows AppContainer process launch for candidate replay probes.
/// A successful result proves only that this child process ran with the supplied
/// AppContainer profile and file grants on this host; it does not authorize admission.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsAppContainerProcessHostV1
{
    public const string Schema = "circuitweave.windows-appcontainer-process-host/v1";
    private const string RootMarker = ".cw-appcontainer-root-v1";
    private const int ErrorInsufficientBuffer = 122;
    private const int AttributeSecurityCapabilities = 0x00020009;
    private const uint CreateSuspended = 0x00000004;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const uint CreateNoWindow = 0x08000000;
    private const uint StartfUseShowWindow = 0x00000001;
    private const ushort SwHide = 0;
    private const uint WaitObject0 = 0;
    private const uint WaitTimeout = 258;
    private const uint JobObjectExtendedLimitInformation = 9;
    private const uint JobLimitActiveProcess = 0x00000008;
    private const uint JobLimitJobMemory = 0x00000200;
    private const uint JobLimitKillOnClose = 0x00002000;
    private const uint IoReparseTagMountPoint = 0xA0000003;
    private const uint FsctlGetReparsePoint = 0x000900A8;
    private const uint FsctlSetReparsePoint = 0x000900A4;
    private const uint FsctlDeleteReparsePoint = 0x000900AC;
    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileReadAttributes = 0x0080;
    private const uint FileShareRead = 1;
    private const uint OpenExisting = 3;
    private const uint FileStandardInfoClass = 1;
    private const uint SddlRevision1 = 1;
    private const int SeFileObject = 1;

    public sealed record DirectoryGrant(string Path);
    public sealed record DirectoryJunctionGrant(string LinkRelativePath, string TargetRelativePath);
    public sealed record FileWriteGrant(string Path);
    public sealed record ExternalWorkingDirectoryAliasGrant(string AliasPath, string TargetRelativePath);

    /// <summary>
    /// In-memory identity of a newly created process, captured while its primary thread
    /// is suspended and after it has been assigned to the host-owned job.
    /// </summary>
    public sealed record SuspendedChildIdentity(uint ProcessId, long CreationTimeFileTimeUtc);

    public sealed record Request(
        SandboxLease Sandbox,
        string ApplicationPath,
        ImmutableArray<string> Arguments,
        string WorkingDirectory,
        ImmutableDictionary<string, string> Environment,
        ImmutableArray<DirectoryGrant> ReadRoots,
        ImmutableArray<DirectoryGrant> WriteRoots,
        int TimeoutSeconds,
        long JobMemoryLimitBytes)
    {
        /// <summary>Cancellation stops the whole assigned Job Object and is always a refusal.</summary>
        public CancellationToken CancellationToken { get; init; }

        /// <summary>A bounded kill-on-close process tree; defaults to a single process.</summary>
        public int ActiveProcessLimit { get; init; } = 1;

        /// <summary>Exact sandbox-relative directory junctions allowed inside granted trees.</summary>
        public ImmutableArray<DirectoryJunctionGrant> DirectoryJunctions { get; init; } = [];

        /// <summary>Exact existing files writable by the AppContainer inside otherwise read-only roots.</summary>
        public ImmutableArray<FileWriteGrant> FileWriteGrants { get; init; } = [];

        /// <summary>
        /// A missing TEMP path alias whose only target is an ordinary sandbox directory covered by one
        /// read grant. The host creates and removes the junction around process execution; no ancestor
        /// receives list/write rights.
        /// </summary>
        public ExternalWorkingDirectoryAliasGrant? ExternalWorkingDirectoryAlias { get; init; }

        /// <summary>
        /// Optional synchronous host-owned hook for binding an already-armed observer to this
        /// suspended child. The hook runs after job assignment and before ResumeThread. If it
        /// throws, the job is terminated and the child is never resumed. The callback's identity
        /// object is not serialized; the result records its PID and creation FILETIME as scalars.
        /// </summary>
        public Action<SuspendedChildIdentity>? SuspendedChildCreated { get; init; }
    }

    public sealed record Result(
        string Schema,
        string Status,
        string Isolation,
        string Execution,
        string Admission,
        bool ProcessCreated,
        uint? CapabilityCountPassedToCreateProcess,
        bool ProcessAssignedToJob,
        bool ProcessResumed,
        uint? ProcessId,
        long? CreationTimeFileTimeUtc,
        string? ReadGrantSetSha256,
        string? WriteGrantSetSha256,
        int RequestedActiveProcessLimit,
        long RequestedJobMemoryLimitBytes,
        long RequestedTimeoutMilliseconds,
        int? AppliedActiveProcessLimit,
        long? AppliedJobMemoryLimitBytes,
        int? AppliedTimeoutMilliseconds,
        bool JobLimitsConfigured,
        bool Cancelled,
        int? ExitCode,
        bool TimedOut,
        bool AppContainerProfileDeleted,
        bool JobClosed,
        bool AclsRestored,
        bool ExternalWorkingDirectoryAliasRemoved,
        string? AppContainerSid,
        ImmutableArray<string> Diagnostics)
    {
        /// <summary>
        /// Returns true only for this host's complete successful candidate-process result.
        /// This is a local consistency check, not an authenticated receipt or semantic execution claim.
        /// </summary>
        public bool IsSuccessfulIsolatedCandidate() =>
            Status == "CandidateOnly" && Isolation == "AppContainerCapabilityFree" &&
            ProcessCreated && CapabilityCountPassedToCreateProcess == 0 && ProcessAssignedToJob && ProcessResumed &&
            ProcessId is > 0 && CreationTimeFileTimeUtc is > 0 &&
            IsDigest(ReadGrantSetSha256) && IsDigest(WriteGrantSetSha256) &&
            JobLimitsConfigured && AppliedActiveProcessLimit == RequestedActiveProcessLimit &&
            AppliedJobMemoryLimitBytes == RequestedJobMemoryLimitBytes &&
            AppliedTimeoutMilliseconds == RequestedTimeoutMilliseconds &&
            ExitCode == 0 && !TimedOut && !Cancelled &&
            AppContainerProfileDeleted && JobClosed && AclsRestored && ExternalWorkingDirectoryAliasRemoved;

        private static bool IsDigest(string? value) => value is { Length: 64 } &&
            value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    /// <summary>A fresh, direct TEMP child directory owned by this host's caller.</summary>
    public sealed class SandboxLease
    {
        internal SandboxLease(string root, string nonce, string privateAclSddl) { Root = root; Nonce = nonce; PrivateAclSddl = privateAclSddl; }
        internal string Root { get; }
        internal string Nonce { get; }
        internal string PrivateAclSddl { get; }
        internal bool Active { get; set; } = true;

        /// <summary>Path for staging; do not place user data in this disposable root.</summary>
        public string Path => Root;

        /// <summary>Closes the lease and removes its private marker; contents are retained.</summary>
        public void Close()
        {
            if (!Active) return;
            VerifyLease(this);
            File.Delete(System.IO.Path.Combine(Root, RootMarker));
            Active = false;
        }
    }

    private sealed record AclSnapshot(string Path, string Sddl, bool IsFile);

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityCapabilities
    {
        public IntPtr AppContainerSid;
        public IntPtr Capabilities;
        public uint CapabilityCount;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public uint cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public uint dwX;
        public uint dwY;
        public uint dwXSize;
        public uint dwYSize;
        public uint dwXCountChars;
        public uint dwYCountChars;
        public uint dwFillAttribute;
        public uint dwFlags;
        public ushort wShowWindow;
        public ushort cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public IntPtr lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeFileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;

        public readonly long ToInt64() => ((long)HighDateTime << 32) | LowDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobExtendedLimitInformation
    {
        public JobBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    /// <summary>Creates a unique direct child of the process TEMP directory.</summary>
    public static SandboxLease CreateFreshSandbox()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows AppContainer is available only on Windows.");
        string temp = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()));
        string root = System.IO.Path.Combine(temp, "cw-appcontainer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
                !System.IO.Path.GetDirectoryName(root)!.Equals(temp, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Fresh sandbox root is not an ordinary direct TEMP child.");
            EnsureOrdinaryAncestorChain(root);
            SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
                throw new InvalidDataException("Current Windows user SID is unavailable.");
            SecurityIdentifier system = new(WellKnownSidType.LocalSystemSid, null);
            DirectorySecurity privateAcl = new();
            privateAcl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            privateAcl.SetOwner(user);
            privateAcl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            privateAcl.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(root).SetAccessControl(privateAcl);
            string sddl = new DirectoryInfo(root).GetAccessControl(AccessControlSections.Access)
                .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            string nonce = Guid.NewGuid().ToString("N");
            File.WriteAllText(System.IO.Path.Combine(root, RootMarker), nonce, Encoding.ASCII);
            return new SandboxLease(root, nonce, sddl);
        }
        catch
        {
            try { Directory.Delete(root, recursive: true); } catch { }
            throw;
        }
    }

    /// <summary>
    /// Creates a capability-free AppContainer process, applies only the requested
    /// staging-root ACLs, assigns the suspended process to a kill-on-close job, then resumes it.
    /// </summary>
    public static Result Run(Request request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ImmutableArray<string>.Builder diagnostics = ImmutableArray.CreateBuilder<string>();
        IntPtr sid = IntPtr.Zero, attributeList = IntPtr.Zero, securityCapabilitiesPtr = IntPtr.Zero;
        IntPtr environmentBlock = IntPtr.Zero, job = IntPtr.Zero;
        ProcessInformation process = default;
        string profileName = "";
        string? sidText = null;
        int? exitCode = null;
        SuspendedChildIdentity? childIdentity = null;
        string? readGrantSetSha256 = null, writeGrantSetSha256 = null;
        int? appliedActiveProcessLimit = null, appliedTimeoutMilliseconds = null;
        long? appliedJobMemoryLimitBytes = null;
        bool timedOut = false, cancelled = false, profileDeleted = false, jobClosed = false, aclsRestored = true;
        bool externalAliasRemoved = true;
        string? externalAliasPath = null, externalAliasTarget = null;
        List<AclSnapshot> snapshots = new List<AclSnapshot>();
        bool processCreated = false, processAssignedToJob = false, processResumed = false, jobLimitsConfigured = false;
        uint? capabilityCountPassedToCreateProcess = null;

        try
        {
            ValidateRequest(request);
            (readGrantSetSha256, writeGrantSetSha256) = ComputeGrantSetSha256(request);
            request.CancellationToken.ThrowIfCancellationRequested();
            string root = System.IO.Path.GetFullPath(request.Sandbox.Root);
            profileName = "CircuitWeave.Candidate." + Guid.NewGuid().ToString("N");
            int createHr = Native.CreateAppContainerProfile(profileName, profileName,
                "Temporary CircuitWeave candidate process", IntPtr.Zero, 0, out sid);
            if (createHr != 0)
                throw new InvalidOperationException("CreateAppContainerProfile failed: HRESULT 0x" + createHr.ToString("X8"));
            sidText = SidText(sid);
            SecurityIdentifier packageSid = new SecurityIdentifier(sid);
            ApplySandboxPathAnchorGrant(request, packageSid, snapshots);
            ApplyGrantSnapshots(request, packageSid, snapshots);
            if (request.ExternalWorkingDirectoryAlias is not null)
            {
                externalAliasPath = System.IO.Path.GetFullPath(request.ExternalWorkingDirectoryAlias.AliasPath);
                externalAliasTarget = ResolveSandboxRelative(root, request.ExternalWorkingDirectoryAlias.TargetRelativePath);
                (externalAliasPath, externalAliasTarget) = CreateExternalWorkingDirectoryAlias(
                    request, packageSid, snapshots);
            }

            SecurityCapabilities securityCapabilities = new()
            {
                AppContainerSid = sid,
                Capabilities = IntPtr.Zero,
                CapabilityCount = 0,
                Reserved = 0
            };
            securityCapabilitiesPtr = Marshal.AllocHGlobal(Marshal.SizeOf<SecurityCapabilities>());
            Marshal.StructureToPtr(securityCapabilities, securityCapabilitiesPtr, false);
            nuint attributeBytes = 0;
            bool initial = Native.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref attributeBytes);
            if (initial || Marshal.GetLastWin32Error() != ErrorInsufficientBuffer || attributeBytes == 0)
                throw LastWin32("InitializeProcThreadAttributeList(size)");
            attributeList = Marshal.AllocHGlobal(checked((nint)attributeBytes));
            if (!Native.InitializeProcThreadAttributeList(attributeList, 1, 0, ref attributeBytes))
                throw LastWin32("InitializeProcThreadAttributeList");
            if (!Native.UpdateProcThreadAttribute(attributeList, 0,
                    new IntPtr(AttributeSecurityCapabilities), securityCapabilitiesPtr,
                    (nuint)Marshal.SizeOf<SecurityCapabilities>(), IntPtr.Zero, IntPtr.Zero))
                throw LastWin32("UpdateProcThreadAttribute(AppContainer)");

            job = Native.CreateJobObjectW(IntPtr.Zero, null);
            if (job == IntPtr.Zero) throw LastWin32("CreateJobObject");
            JobExtendedLimitInformation limits = new()
            {
                BasicLimitInformation = new JobBasicLimitInformation
                {
                    LimitFlags = JobLimitActiveProcess | JobLimitJobMemory | JobLimitKillOnClose,
                    ActiveProcessLimit = checked((uint)request.ActiveProcessLimit)
                },
                JobMemoryLimit = new UIntPtr(checked((ulong)request.JobMemoryLimitBytes))
            };
            if (!Native.SetInformationJobObject(job, JobObjectExtendedLimitInformation,
                    ref limits, (uint)Marshal.SizeOf<JobExtendedLimitInformation>()))
                throw LastWin32("SetInformationJobObject");
            jobLimitsConfigured = true;

            environmentBlock = BuildEnvironment(request);
            string commandLine = BuildCommandLine(request.ApplicationPath, request.Arguments);
            StartupInfoEx startup = new StartupInfoEx
            {
                StartupInfo = new StartupInfo
                {
                    cb = (uint)Marshal.SizeOf<StartupInfoEx>(),
                    dwFlags = StartfUseShowWindow,
                    wShowWindow = SwHide
                },
                lpAttributeList = attributeList
            };
            if (!Native.CreateProcessW(request.ApplicationPath, new StringBuilder(commandLine),
                    IntPtr.Zero, IntPtr.Zero, false,
                    CreateSuspended | CreateUnicodeEnvironment | ExtendedStartupInfoPresent | CreateNoWindow,
                    environmentBlock, request.WorkingDirectory, ref startup, out process))
                throw LastWin32("CreateProcessW(AppContainer)");
            processCreated = true;
            // Record the exact SECURITY_CAPABILITIES count passed through the startup attribute.
            // This is configured API input, not a readback of the child token or an authentication claim.
            capabilityCountPassedToCreateProcess = securityCapabilities.CapabilityCount;
            if (!Native.AssignProcessToJobObject(job, process.hProcess))
                throw LastWin32("AssignProcessToJobObject");
            processAssignedToJob = true;
            appliedActiveProcessLimit = request.ActiveProcessLimit;
            appliedJobMemoryLimitBytes = request.JobMemoryLimitBytes;
            SuspendedChildIdentity capturedIdentity = ReadSuspendedChildIdentity(process);
            childIdentity = capturedIdentity;
            if (request.SuspendedChildCreated is { } suspendedChildCreated)
            {
                try { suspendedChildCreated(capturedIdentity); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    throw new InvalidOperationException(
                        "Suspended child identity callback failed: " + ex.GetType().Name);
                }
            }
            if (Native.ResumeThread(process.hThread) == uint.MaxValue)
                throw LastWin32("ResumeThread");
            processResumed = true;
            appliedTimeoutMilliseconds = checked(request.TimeoutSeconds * 1000);

            Stopwatch elapsed = Stopwatch.StartNew();
            while (true)
            {
                if (request.CancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    diagnostics.Add("AppContainer process was cancelled; job was terminated.");
                    if (!Native.TerminateJobObject(job, 125))
                        diagnostics.Add("TerminateJobObject failed: " + LastWin32("TerminateJobObject").Message);
                    _ = Native.WaitForSingleObject(process.hProcess, 10_000);
                    throw new OperationCanceledException(request.CancellationToken);
                }
                int remaining = checked(request.TimeoutSeconds * 1000 - (int)elapsed.ElapsedMilliseconds);
                if (remaining <= 0)
                {
                    timedOut = true;
                    diagnostics.Add("AppContainer process exceeded timeout; job was terminated.");
                    if (!Native.TerminateJobObject(job, 124))
                        diagnostics.Add("TerminateJobObject failed: " + LastWin32("TerminateJobObject").Message);
                    _ = Native.WaitForSingleObject(process.hProcess, 10_000);
                    break;
                }
                uint wait = Native.WaitForSingleObject(process.hProcess, (uint)Math.Min(remaining, 100));
                if (wait == WaitTimeout) continue;
                if (wait != WaitObject0) throw LastWin32("WaitForSingleObject");
                if (!Native.GetExitCodeProcess(process.hProcess, out uint code))
                    throw LastWin32("GetExitCodeProcess");
                exitCode = unchecked((int)code);
                if (exitCode != 0) diagnostics.Add("AppContainer process exited with code " + exitCode + ".");
                break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            ArgumentException or InvalidOperationException or OverflowException or OperationCanceledException or
            System.ComponentModel.Win32Exception or PlatformNotSupportedException or
            SecurityException or NotSupportedException)
        {
            if (ex is OperationCanceledException && request.CancellationToken.IsCancellationRequested)
                cancelled = true;
            diagnostics.Add(ex.GetType().Name + ":" + ex.Message + (ex is Win32Exception win32 ? " (Win32 " + win32.NativeErrorCode + ")" : string.Empty));
        }
        finally
        {
            if (processCreated && !processResumed && job != IntPtr.Zero)
            {
                _ = Native.TerminateJobObject(job, 125);
                _ = Native.WaitForSingleObject(process.hProcess, 10_000);
            }
            if (process.hThread != IntPtr.Zero) Native.CloseHandle(process.hThread);
            if (process.hProcess != IntPtr.Zero) Native.CloseHandle(process.hProcess);
            if (job != IntPtr.Zero)
            {
                Native.CloseHandle(job); // KILL_ON_JOB_CLOSE is the final process-tree guard.
                jobClosed = true;
            }
            for (int i = snapshots.Count - 1; i >= 0; i--)
            {
                try { RestoreAcl(snapshots[i]); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    ArgumentException or SecurityException)
                {
                    aclsRestored = false;
                    diagnostics.Add("AclRestore:" + snapshots[i].Path + ":" + ex.Message);
                }
            }
            if (externalAliasPath is not null && externalAliasTarget is not null)
            {
                try
                {
                    if (PathEntryExists(externalAliasPath))
                    {
                        if ((File.GetAttributes(externalAliasPath) & FileAttributes.ReparsePoint) != 0)
                            RemoveCreatedExternalJunction(externalAliasPath, externalAliasTarget);
                        else if (!Native.RemoveDirectoryW(externalAliasPath))
                            throw LastWin32("RemoveDirectoryW(incomplete external alias)");
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    ArgumentException or SecurityException or System.ComponentModel.Win32Exception)
                {
                    externalAliasRemoved = false;
                    diagnostics.Add("ExternalWorkingDirectoryAliasCleanup:" + externalAliasPath + ":" + ex.Message);
                }
            }
            if (profileName.Length > 0)
            {
                int deleteHr = Native.DeleteAppContainerProfile(profileName);
                profileDeleted = deleteHr == 0;
                if (!profileDeleted) diagnostics.Add("DeleteAppContainerProfile failed: HRESULT 0x" + deleteHr.ToString("X8"));
            }
            if (sid != IntPtr.Zero) _ = Native.FreeSid(sid);
            if (environmentBlock != IntPtr.Zero) Marshal.FreeHGlobal(environmentBlock);
            if (securityCapabilitiesPtr != IntPtr.Zero) Marshal.FreeHGlobal(securityCapabilitiesPtr);
            if (attributeList != IntPtr.Zero)
            {
                Native.DeleteProcThreadAttributeList(attributeList);
                Marshal.FreeHGlobal(attributeList);
            }
        }

        bool passed = diagnostics.Count == 0 && processCreated && processAssignedToJob && processResumed &&
            childIdentity is not null && jobLimitsConfigured && appliedTimeoutMilliseconds is not null &&
            appliedActiveProcessLimit is not null && appliedJobMemoryLimitBytes is not null &&
            exitCode == 0 && !timedOut && !cancelled &&
            profileDeleted && jobClosed && aclsRestored && externalAliasRemoved;
        return new(Schema, passed ? "CandidateOnly" : "Refused",
            passed ? "AppContainerCapabilityFree" : "NotEstablished",
            "NotEstablished", "NotAdmitted", processCreated, capabilityCountPassedToCreateProcess,
            processAssignedToJob, processResumed,
            childIdentity?.ProcessId, childIdentity?.CreationTimeFileTimeUtc,
            readGrantSetSha256, writeGrantSetSha256,
            request.ActiveProcessLimit, request.JobMemoryLimitBytes, (long)request.TimeoutSeconds * 1000,
            appliedActiveProcessLimit, appliedJobMemoryLimitBytes, appliedTimeoutMilliseconds,
            jobLimitsConfigured, cancelled, exitCode, timedOut,
            profileDeleted, jobClosed, aclsRestored, externalAliasRemoved, sidText, diagnostics.ToImmutable());
    }

    /// <summary>
    /// Computes domain-separated hashes of the grant paths declared by this host request.
    /// This is a deterministic description of configured grants, not an enumeration of ambient
    /// operating-system permissions and not an authentication or isolation attestation.
    /// Read rows cover the sandbox traversal anchor, read/execute roots and declared read aliases;
    /// write rows cover Modify roots, exact-file writes, and junction aliases whose target is
    /// under a Modify root. Paths are absolute, separator-normalized, trimmed, and upper-cased
    /// using invariant Windows case semantics. Each sorted record is encoded as three UTF-8 fields
    /// (kind, path, target-or-empty), each preceded by a four-byte big-endian byte length. The
    /// domain includes the direction. These hashes do not enumerate ambient operating-system grants.
    /// </summary>
    public static (string ReadGrantSetSha256, string WriteGrantSetSha256) ComputeGrantSetSha256(Request request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Sandbox is null || request.ReadRoots.IsDefault || request.WriteRoots.IsDefault ||
            request.DirectoryJunctions.IsDefault || request.FileWriteGrants.IsDefault)
            throw new InvalidDataException("A sandbox and initialized grant collections are required to hash the declared grant set.");
        string root = NormalizeGrantPath(request.Sandbox.Root);
        List<(string Kind, string Path, string Target)> readRows =
        [
            ("sandbox-anchor-traverse-attributes-permissions", root, string.Empty)
        ];
        readRows.AddRange(request.ReadRoots.Select(grant =>
            ("directory-read-execute", NormalizeGrantPath(grant.Path), string.Empty)));
        List<(string Kind, string Path, string Target)> writeRows = request.WriteRoots.Select(grant =>
            ("directory-modify", NormalizeGrantPath(grant.Path), string.Empty)).ToList();
        writeRows.AddRange(request.FileWriteGrants.Select(grant =>
            ("file-modify", NormalizeGrantPath(grant.Path), string.Empty)));
        foreach (DirectoryJunctionGrant junction in request.DirectoryJunctions)
        {
            string link = NormalizeGrantPath(ResolveSandboxRelative(request.Sandbox.Root, junction.LinkRelativePath));
            string target = NormalizeGrantPath(ResolveSandboxRelative(request.Sandbox.Root, junction.TargetRelativePath));
            readRows.Add(("directory-junction-alias", link, target));
            if (request.WriteRoots.Any(grant => IsUnder(target, grant.Path)))
                writeRows.Add(("directory-junction-alias", link, target));
        }
        if (request.ExternalWorkingDirectoryAlias is { } alias)
        {
            readRows.Add(("external-working-directory-alias", NormalizeGrantPath(alias.AliasPath),
                NormalizeGrantPath(ResolveSandboxRelative(request.Sandbox.Root, alias.TargetRelativePath))));
            string temp = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()));
            string aliasPath = System.IO.Path.GetFullPath(alias.AliasPath);
            string current = System.IO.Path.GetDirectoryName(aliasPath) ??
                throw new InvalidDataException("External alias path has no parent directory.");
            int depth = 0;
            while (!current.Equals(temp, StringComparison.OrdinalIgnoreCase))
            {
                if (!IsUnder(current, temp) || ++depth > 64)
                    throw new InvalidDataException("External alias parent chain is outside TEMP or exceeds its bound.");
                readRows.Add(("external-alias-parent-traverse-attributes", NormalizeGrantPath(current), string.Empty));
                current = System.IO.Path.GetDirectoryName(current) ??
                    throw new InvalidDataException("External alias parent chain escaped TEMP.");
            }
        }
        return (HashGrantRows("read", readRows), HashGrantRows("write", writeRows));
    }

    private static string HashGrantRows(string direction, IEnumerable<(string Kind, string Path, string Target)> rows)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes("CircuitWeave/WindowsAppContainerProcessHost/GrantSet/v1\n" + direction + "\n"));
        foreach ((string kind, string path, string target) in rows
                     .OrderBy(row => row.Kind, StringComparer.Ordinal)
                     .ThenBy(row => row.Path, StringComparer.Ordinal)
                     .ThenBy(row => row.Target, StringComparer.Ordinal))
        {
            AppendField(kind);
            AppendField(path);
            AppendField(target);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());

        void AppendField(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }
    }

    private static string NormalizeGrantPath(string path) =>
        System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path))
            .Replace('\\', '/')
            .ToUpperInvariant();

    private static SuspendedChildIdentity ReadSuspendedChildIdentity(ProcessInformation process)
    {
        if (process.dwProcessId == 0 || process.hProcess == IntPtr.Zero ||
            !Native.GetProcessTimes(process.hProcess, out NativeFileTime creationTime,
                out _, out _, out _))
            throw LastWin32("GetProcessTimes(suspended child)");
        long creationFileTime = creationTime.ToInt64();
        if (creationFileTime <= 0)
            throw new InvalidDataException("Suspended child creation time was invalid.");
        return new(process.dwProcessId, creationFileTime);
    }

    private static void ValidateRequest(Request request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows AppContainer is required.");
        if (request.Sandbox is null || !request.Sandbox.Active) throw new InvalidDataException("An active fresh TEMP sandbox lease is required.");
        VerifyLease(request.Sandbox);
        string root = System.IO.Path.GetFullPath(request.Sandbox.Root);
        if (!System.IO.Path.IsPathFullyQualified(request.ApplicationPath) ||
            !System.IO.Path.IsPathFullyQualified(request.WorkingDirectory) ||
            !IsUnder(System.IO.Path.GetFullPath(request.ApplicationPath), root) ||
            !File.Exists(request.ApplicationPath))
            throw new InvalidDataException("Application must be an existing path inside the fresh sandbox.");
        if (request.ExternalWorkingDirectoryAlias is null)
        {
            if (!IsUnder(System.IO.Path.GetFullPath(request.WorkingDirectory), root) ||
                !Directory.Exists(request.WorkingDirectory))
                throw new InvalidDataException("Working directory must be an existing path inside the fresh sandbox.");
        }
        if (request.Arguments.IsDefault || request.Arguments.Length > 4096 ||
            request.Arguments.Any(value => value is null || value.Length > 32_768 || value.IndexOf('\0') >= 0))
            throw new InvalidDataException("Argument vector is malformed or outside supported bounds.");
        if (request.TimeoutSeconds is < 1 or > 600 || request.JobMemoryLimitBytes is < (64L << 20) or > (16L << 30) ||
            request.ActiveProcessLimit is < 1 or > 16)
            throw new InvalidDataException("Timeout, process-tree bound, or job memory limit is outside its supported bound.");
        if (request.ReadRoots.IsDefaultOrEmpty || request.WriteRoots.IsDefaultOrEmpty ||
            request.ReadRoots.Length + request.WriteRoots.Length > 64)
            throw new InvalidDataException("Explicit bounded read and write ACL roots are required.");
        if (request.DirectoryJunctions.IsDefault || request.DirectoryJunctions.Length > 32)
            throw new InvalidDataException("Explicit directory-junction grants are malformed or exceed their bound.");
        if (request.FileWriteGrants.IsDefault || request.FileWriteGrants.Length > 256)
            throw new InvalidDataException("Exact-file write grants are malformed or exceed their bound.");
        if (request.ExternalWorkingDirectoryAlias is not null)
            ValidateExternalWorkingDirectoryAlias(request, root);
        Dictionary<string, string> junctionTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DirectoryJunctionGrant junction in request.DirectoryJunctions)
        {
            string link = ResolveSandboxRelative(root, junction.LinkRelativePath);
            string target = ResolveSandboxRelative(root, junction.TargetRelativePath);
            if (link.Equals(target, StringComparison.OrdinalIgnoreCase) || IsUnder(link, target) || IsUnder(target, link) ||
                !junctionTargets.TryAdd(link, target))
                throw new InvalidDataException("Directory-junction grant is duplicate or creates an overlapping link/target pair.");
            if (!Directory.Exists(link) || !Directory.Exists(target) ||
                (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Directory-junction link and ordinary target must already exist inside the sandbox.");
            ValidateJunctionTarget(link, target);
            if (!request.ReadRoots.Any(grant => IsUnder(link, grant.Path)) ||
                request.WriteRoots.Any(grant => IsUnder(link, grant.Path)))
                throw new InvalidDataException("Directory junction must be inside a read-only grant tree, not a write grant tree.");
            if (!request.ReadRoots.Concat(request.WriteRoots).Any(grant => IsUnder(target, grant.Path)))
                throw new InvalidDataException("Directory-junction target must be covered by an explicit read or write grant root.");
            if (request.ReadRoots.Concat(request.WriteRoots).Any(grant =>
                    System.IO.Path.GetFullPath(grant.Path).TrimEnd(System.IO.Path.DirectorySeparatorChar)
                        .Equals(link, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A directory junction cannot itself be an ACL grant root.");
        }

        HashSet<string> discoveredJunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DirectoryGrant grant in request.ReadRoots.Concat(request.WriteRoots))
        {
            string path = System.IO.Path.GetFullPath(grant.Path);
            if (!IsUnder(path, root) || !Directory.Exists(path))
                throw new InvalidDataException("Every granted directory must exist inside the fresh TEMP sandbox.");
            EnsureNoUnlistedReparsePoint(path, root, junctionTargets, discoveredJunctions);
        }
        if (!discoveredJunctions.SetEquals(junctionTargets.Keys))
            throw new InvalidDataException("Every listed directory junction must occur exactly inside a granted read tree.");
        string[] grantPaths = request.ReadRoots.Concat(request.WriteRoots)
            .Select(grant => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(grant.Path)))
            .ToArray();
        for (int left = 0; left < grantPaths.Length; left++)
        for (int right = left + 1; right < grantPaths.Length; right++)
            if (IsUnder(grantPaths[left], grantPaths[right]) || IsUnder(grantPaths[right], grantPaths[left]))
                throw new InvalidDataException("Read and write ACL grant roots must be pairwise disjoint.");
        string effectiveWorkingDirectory = request.ExternalWorkingDirectoryAlias is null
            ? System.IO.Path.GetFullPath(request.WorkingDirectory)
            : ResolveSandboxRelative(root, request.ExternalWorkingDirectoryAlias.TargetRelativePath);
        if (!request.ReadRoots.Any(grant => IsUnder(request.ApplicationPath, grant.Path)) ||
            !request.ReadRoots.Any(grant => IsUnder(effectiveWorkingDirectory, grant.Path)))
            throw new InvalidDataException("The executable and effective current directory must be covered by explicit read grants.");
        if (junctionTargets.Keys.Any(link => request.ReadRoots.Concat(request.WriteRoots)
                .Any(grant => IsUnder(grant.Path, link))))
            throw new InvalidDataException("ACL grant roots cannot be nested beneath a listed junction.");
        HashSet<string> fileGrants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (FileWriteGrant fileGrant in request.FileWriteGrants)
        {
            string path = System.IO.Path.GetFullPath(fileGrant.Path);
            if (!IsUnder(path, root) || !fileGrants.Add(path))
                throw new InvalidDataException("Exact-file write grant is duplicate or outside the sandbox.");
            FileInfo info = new(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Exact-file write grant must name an existing ordinary file, not a reparse point.");
            if (request.WriteRoots.Any(grant => IsUnder(path, grant.Path)))
                throw new InvalidDataException("Exact-file write grant cannot overlap a writable directory grant.");
            string[] readOwners = request.ReadRoots
                .Where(grant => IsUnder(path, grant.Path))
                .Select(grant => System.IO.Path.GetFullPath(grant.Path)).ToArray();
            if (readOwners.Length != 1)
                throw new InvalidDataException("Exact-file write grant must be inside exactly one read-only grant root.");
            foreach (DirectoryJunctionGrant junction in request.DirectoryJunctions)
            {
                string link = ResolveSandboxRelative(root, junction.LinkRelativePath);
                string target = ResolveSandboxRelative(root, junction.TargetRelativePath);
                if (IsUnder(path, link) || IsUnder(path, target))
                    throw new InvalidDataException("Exact-file write grant cannot target a path inside or through a directory junction.");
            }
            ValidateSingleLinkOrdinaryFile(path);
        }
        if (request.FileWriteGrants.Length != 0)
            throw new InvalidDataException("Exact-file write grants are disabled: a same-user process can create a hard-link alias during the ACL grant lifetime.");
        foreach ((string name, string value) in request.Environment)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Contains('=') || name.IndexOfAny(['\0', '\r', '\n']) >= 0 ||
                value is null || value.Length > 8192 || value.IndexOf('\0') >= 0)
                throw new InvalidDataException("Sanitized environment contains an invalid variable.");
            if (name is not ("DOTNET_ROOT" or "DOTNET_ROOT_X64" or "DOTNET_MULTILEVEL_LOOKUP" or "DOTNET_STARTUP_HOOKS" or
                "DOTNET_CLI_TELEMETRY_OPTOUT" or "DOTNET_SKIP_FIRST_TIME_EXPERIENCE" or "DOTNET_CLI_HOME" or "NUGET_PACKAGES" or
                "USERPROFILE" or "APPDATA" or "LOCALAPPDATA" or "TEMP" or "TMP" or "PROGRAMFILES(X86)" or "PROGRAMFILES") &&
                !name.StartsWith("CW_", StringComparison.Ordinal))
                throw new InvalidDataException("Only explicit .NET runtime variables and CircuitWeave probe variables are allowed.");
            if (name is "DOTNET_CLI_HOME" or "NUGET_PACKAGES" or "USERPROFILE" or "APPDATA" or "LOCALAPPDATA" or "TEMP" or "TMP" or "PROGRAMFILES(X86)" or "PROGRAMFILES")
            {
                string path = System.IO.Path.GetFullPath(value);
                bool writeHome = name is "DOTNET_CLI_HOME" or "NUGET_PACKAGES" or "USERPROFILE" or "APPDATA" or "LOCALAPPDATA" or "TEMP" or "TMP";
                ImmutableArray<DirectoryGrant> grants = writeHome ? request.WriteRoots : request.ReadRoots;
                if (!IsUnder(path, root) || !Directory.Exists(path) || !grants.Any(grant => IsUnder(path, grant.Path)))
                    throw new InvalidDataException(name + " must resolve inside a matching explicit sandbox ACL grant.");
            }
            if (name == "DOTNET_STARTUP_HOOKS")
            {
                string path = System.IO.Path.GetFullPath(value);
                if (!System.IO.Path.IsPathFullyQualified(value) ||
                    !path.Equals(value, StringComparison.OrdinalIgnoreCase) || value.Contains(';') || value.Contains(','))
                    throw new InvalidDataException("DOTNET_STARTUP_HOOKS must name one canonical absolute assembly path.");
                if (!System.IO.File.Exists(path) ||
                    (System.IO.File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                    request.ReadRoots.Count(grant => IsUnder(path, grant.Path)) != 1)
                    throw new InvalidDataException("DOTNET_STARTUP_HOOKS must name one ordinary file under exactly one explicit read grant.");
                EnsureOrdinaryAncestorChain(path);
                ValidateSingleLinkOrdinaryFile(path);
            }
        }
    }

    private static void ValidateSingleLinkOrdinaryFile(string path)
    {
        using SafeFileHandle handle = Native.CreateFileW(path, FileReadAttributes, FileShareRead,
            IntPtr.Zero, OpenExisting, FileFlagOpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) throw LastWin32("CreateFileW(validate exact-file grant)");
        if (!Native.GetFileInformationByHandleEx(handle, FileStandardInfoClass,
                out Native.FileStandardInfo standardInfo, (uint)Marshal.SizeOf<Native.FileStandardInfo>()))
            throw LastWin32("GetFileInformationByHandleEx(FileStandardInfo)");
        if (standardInfo.Directory || standardInfo.NumberOfLinks != 1)
            throw new InvalidDataException("Exact-file write grant must be an ordinary file with exactly one hard link.");
        string finalPath = GetFinalPath(handle);
        if (!finalPath.Equals(System.IO.Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Exact-file write grant handle identity does not match the canonical requested path.");
        FileInfo byHandle = new FileInfo(finalPath);
        if (!byHandle.Exists || (byHandle.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("Exact-file write grant handle does not identify an ordinary file.");
    }

    private static string GetFinalPath(SafeFileHandle handle)
    {
        StringBuilder buffer = new StringBuilder(32768);
        uint length = Native.GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0 || length >= buffer.Capacity) throw LastWin32("GetFinalPathNameByHandleW");
        string result = buffer.ToString();
        if (result.StartsWith(@"\\?\", StringComparison.Ordinal)) result = result[4..];
        return System.IO.Path.GetFullPath(result);
    }

    private static void ValidateExternalWorkingDirectoryAlias(Request request, string root)
    {
        ExternalWorkingDirectoryAliasGrant alias = request.ExternalWorkingDirectoryAlias ??
            throw new InvalidDataException("External working-directory alias declaration is missing.");
        string temp = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()));
        string aliasPath = System.IO.Path.GetFullPath(alias.AliasPath);
        string cwd = System.IO.Path.GetFullPath(request.WorkingDirectory);
        if (!System.IO.Path.IsPathFullyQualified(alias.AliasPath) ||
            !aliasPath.Equals(alias.AliasPath.TrimEnd(System.IO.Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
            !aliasPath.Equals(cwd, StringComparison.OrdinalIgnoreCase) ||
            !IsUnder(aliasPath, temp) || aliasPath.Equals(temp, StringComparison.OrdinalIgnoreCase) ||
            IsUnder(aliasPath, root) || PathEntryExists(aliasPath))
            throw new InvalidDataException("External working-directory alias must be a canonical, missing path strictly under TEMP and outside the sandbox.");

        string parent = System.IO.Path.GetDirectoryName(aliasPath) ??
            throw new InvalidDataException("External working-directory alias has no parent directory.");
        if (!IsUnder(parent, temp) || !Directory.Exists(parent))
            throw new InvalidDataException("External working-directory alias parent must already exist under TEMP.");
        EnsureNoReparseAncestors(parent, temp);

        string target = ResolveSandboxRelative(root, alias.TargetRelativePath);
        if (!Directory.Exists(target) || target.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("External working-directory alias target must be an ordinary strict sandbox descendant.");
        string[] owners = request.ReadRoots.Where(grant => IsUnder(target, grant.Path))
            .Select(grant => System.IO.Path.GetFullPath(grant.Path)).ToArray();
        if (owners.Length != 1 || request.WriteRoots.Any(grant => IsUnder(target, grant.Path) || IsUnder(grant.Path, target)))
            throw new InvalidDataException("External working-directory alias target must be covered by exactly one read-only grant and no write grant.");
        foreach (DirectoryJunctionGrant junction in request.DirectoryJunctions)
        {
            string link = ResolveSandboxRelative(root, junction.LinkRelativePath);
            string junctionTarget = ResolveSandboxRelative(root, junction.TargetRelativePath);
            if (IsUnder(target, link) || IsUnder(link, target) ||
                IsUnder(target, junctionTarget) || IsUnder(junctionTarget, target))
                throw new InvalidDataException("External working-directory alias target cannot overlap a declared in-sandbox junction.");
        }
    }

    private static bool PathEntryExists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static void EnsureNoReparseAncestors(string directory, string root)
    {
        string fullRoot = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root));
        string current = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(directory));
        if (!IsUnder(current, fullRoot)) throw new InvalidDataException("Alias parent escaped TEMP.");
        while (true)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("External working-directory alias parent chain contains a reparse point.");
            if (current.Equals(fullRoot, StringComparison.OrdinalIgnoreCase)) break;
            current = System.IO.Path.GetDirectoryName(current) ??
                throw new InvalidDataException("Alias parent chain escaped TEMP.");
        }
    }

    private static void ApplyGrantSnapshots(Request request, SecurityIdentifier sid, List<AclSnapshot> snapshots)
    {
        if (request.FileWriteGrants.Length != 0)
            throw new InvalidDataException("Exact-file write grants are disabled: a same-user process can create a hard-link alias during the ACL grant lifetime.");
        foreach (DirectoryGrant grant in request.ReadRoots.Concat(request.WriteRoots)
                     .GroupBy(value => System.IO.Path.GetFullPath(value.Path), StringComparer.OrdinalIgnoreCase)
                     .Select(group => group.First()))
        {
            string path = System.IO.Path.GetFullPath(grant.Path);
            DirectorySecurity security = new();
            security.SetAccessRuleProtection(false, false);
            // Read the exact descriptor before any mutation so it can be restored on every exit.
            security = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access);
            string sddl = security.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            snapshots.Add(new(path, sddl, IsFile: false));
            bool writable = request.WriteRoots.Any(item => System.IO.Path.GetFullPath(item.Path)
                .Equals(path, StringComparison.OrdinalIgnoreCase));
            FileSystemRights rights = writable ? FileSystemRights.Modify : FileSystemRights.ReadAndExecute;
            security.AddAccessRule(new FileSystemAccessRule(sid, rights,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(path).SetAccessControl(security);
        }
    }

    private static void ApplySandboxPathAnchorGrant(Request request, SecurityIdentifier sid,
        List<AclSnapshot> snapshots)
    {
        // Core capture rejects reparse points by checking every path component. The AppContainer
        // root is intentionally private, so give this package SID only enough access to inspect
        // that exact directory's security descriptor, attributes and traverse it. Do not inherit
        // the rule and do not grant directory listing or data access. The original DACL is restored.
        string root = System.IO.Path.GetFullPath(request.Sandbox.Root);
        DirectorySecurity security = new DirectoryInfo(root).GetAccessControl(AccessControlSections.Access);
        snapshots.Add(new(root, security.GetSecurityDescriptorSddlForm(AccessControlSections.Access), IsFile: false));
        security.AddAccessRule(new FileSystemAccessRule(sid,
            FileSystemRights.Traverse | FileSystemRights.ReadAttributes | FileSystemRights.ReadPermissions,
            InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(root).SetAccessControl(security);
    }

    private static (string AliasPath, string TargetPath) CreateExternalWorkingDirectoryAlias(
        Request request, SecurityIdentifier sid, List<AclSnapshot> snapshots)
    {
        ExternalWorkingDirectoryAliasGrant grant = request.ExternalWorkingDirectoryAlias ??
            throw new InvalidDataException("External working-directory alias declaration is missing.");
        string root = System.IO.Path.GetFullPath(request.Sandbox.Root);
        string temp = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()));
        string aliasPath = System.IO.Path.GetFullPath(grant.AliasPath);
        string targetPath = ResolveSandboxRelative(root, grant.TargetRelativePath);
        string parent = System.IO.Path.GetDirectoryName(aliasPath) ??
            throw new InvalidDataException("External working-directory alias has no parent directory.");

        Stack<string> ancestors = new Stack<string>();
        string current = parent;
        int depth = 0;
        while (!current.Equals(temp, StringComparison.OrdinalIgnoreCase))
        {
            if (++depth > 64) throw new InvalidDataException("External alias parent chain exceeds the bounded depth.");
            ancestors.Push(current);
            current = System.IO.Path.GetDirectoryName(current) ??
                throw new InvalidDataException("External alias parent chain escaped TEMP.");
        }
        // Do not mutate the global TEMP DACL. The lowbox token must already be able to
        // traverse TEMP (for example through SeChangeNotifyPrivilege); only the unique
        // alias-parent chain receives temporary traverse/read-attributes ACEs.
        while (ancestors.Count > 0)
            AddExternalTraverseOnlyGrant(ancestors.Pop(), sid, snapshots);

        if (!Native.CreateDirectoryW(aliasPath, IntPtr.Zero))
            throw LastWin32("CreateDirectoryW(external working-directory alias)");
        bool junctionCreated = false;
        try
        {
            CreateMountPointJunction(aliasPath, targetPath);
            junctionCreated = true;
            ValidateJunctionTarget(aliasPath, targetPath);
            return (aliasPath, targetPath);
        }
        catch
        {
            if (junctionCreated)
            {
                try { RemoveCreatedExternalJunction(aliasPath, targetPath); } catch { }
            }
            else
            {
                try { Native.RemoveDirectoryW(aliasPath); } catch { }
            }
            throw;
        }
    }

    private static void AddExternalTraverseOnlyGrant(string path, SecurityIdentifier sid,
        List<AclSnapshot> snapshots)
    {
        DirectorySecurity security = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access);
        snapshots.Add(new(path, security.GetSecurityDescriptorSddlForm(AccessControlSections.Access), IsFile: false));
        // Traverse and read-attributes only: the package SID cannot list, create, delete, or modify TEMP entries.
        security.AddAccessRule(new FileSystemAccessRule(sid,
            FileSystemRights.Traverse | FileSystemRights.ReadAttributes, AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(security);
    }

    private static void CreateMountPointJunction(string link, string target)
    {
        string normalizedTarget = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(target));
        string substituteName = @"\??\" + normalizedTarget;
        string printName = normalizedTarget;
        byte[] substituteBytes = Encoding.Unicode.GetBytes(substituteName);
        byte[] printBytes = Encoding.Unicode.GetBytes(printName);
        // Mount-point PathBuffer stores the names as UTF-16 strings separated and terminated by NULs.
        byte[] pathBuffer = Encoding.Unicode.GetBytes(substituteName + "\0" + printName + "\0");
        int reparseDataLength = checked(8 + pathBuffer.Length);
        if (reparseDataLength > 16 * 1024 - 8)
            throw new InvalidDataException("External junction target exceeds the 16 KiB REPARSE_DATA_BUFFER bound.");
        byte[] reparse = new byte[8 + reparseDataLength];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(reparse.AsSpan(0, 4), IoReparseTagMountPoint);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(reparse.AsSpan(4, 2), checked((ushort)reparseDataLength));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(reparse.AsSpan(8, 2), 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(reparse.AsSpan(10, 2), checked((ushort)substituteBytes.Length));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(reparse.AsSpan(12, 2), checked((ushort)(substituteBytes.Length + sizeof(char))));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(reparse.AsSpan(14, 2), checked((ushort)printBytes.Length));
        pathBuffer.CopyTo(reparse.AsSpan(16));

        using SafeFileHandle handle = Native.CreateFileW(link, 0x40000000, 1 | 2 | 4, IntPtr.Zero, 3,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) throw LastWin32("CreateFileW(external junction)");
        if (!Native.DeviceIoControlInput(handle, FsctlSetReparsePoint, reparse,
                checked((uint)reparse.Length), IntPtr.Zero, 0, out _, IntPtr.Zero))
            throw LastWin32("FSCTL_SET_REPARSE_POINT(external junction)");
    }

    private static void RemoveCreatedExternalJunction(string aliasPath, string targetPath)
    {
        ValidateJunctionTarget(aliasPath, targetPath);
        byte[] delete = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(delete.AsSpan(0, 4), IoReparseTagMountPoint);
        using (SafeFileHandle handle = Native.CreateFileW(aliasPath, 0x40000000, 1 | 2 | 4, IntPtr.Zero, 3,
                   FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero))
        {
            if (handle.IsInvalid) throw LastWin32("CreateFileW(delete external junction)");
            if (!Native.DeviceIoControlInput(handle, FsctlDeleteReparsePoint, delete,
                    checked((uint)delete.Length), IntPtr.Zero, 0, out _, IntPtr.Zero))
                throw LastWin32("FSCTL_DELETE_REPARSE_POINT(external junction)");
        }
        if (!Native.RemoveDirectoryW(aliasPath)) throw LastWin32("RemoveDirectoryW(external junction)");
    }

    private static void RestoreAcl(AclSnapshot snapshot)
    {
        if (snapshot.IsFile)
        {
            FileSecurity fileSecurity = new FileSecurity();
            fileSecurity.SetSecurityDescriptorSddlForm(snapshot.Sddl, AccessControlSections.Access);
            new FileInfo(snapshot.Path).SetAccessControl(fileSecurity);
        }
        else
        {
            DirectorySecurity directorySecurity = new DirectorySecurity();
            directorySecurity.SetSecurityDescriptorSddlForm(snapshot.Sddl, AccessControlSections.Access);
            new DirectoryInfo(snapshot.Path).SetAccessControl(directorySecurity);
        }
    }

    private static IntPtr BuildEnvironment(Request request)
    {
        SortedDictionary<string, string> values = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            ["WINDIR"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            ["LOCALAPPDATA"] = System.IO.Path.Combine(request.Sandbox.Root, "local-app-data"),
            ["TEMP"] = System.IO.Path.Combine(request.Sandbox.Root, "temp"),
            ["USERPROFILE"] = System.IO.Path.Combine(request.Sandbox.Root, "user-profile"),
            ["TMP"] = System.IO.Path.Combine(request.Sandbox.Root, "temp"),
            ["PATH"] = Environment.GetFolderPath(Environment.SpecialFolder.System)
        };
        foreach ((string key, string value) in request.Environment) values[key] = value;
        // This is a host-owned boundary; a request cannot replace it with an arbitrary root.
        values[AppContainerPathBoundaryV1.SandboxRootEnvironmentVariable] =
            System.IO.Path.GetFullPath(request.Sandbox.Root);
        StringBuilder block = new StringBuilder();
        foreach ((string key, string value) in values) block.Append(key).Append('=').Append(value).Append('\0');
        block.Append('\0');
        return Marshal.StringToHGlobalUni(block.ToString());
    }

    private static void VerifyLease(SandboxLease lease)
    {
        string root = System.IO.Path.GetFullPath(lease.Root);
        string temp = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()));
        if (!lease.Active || !System.IO.Path.GetDirectoryName(root)!.Equals(temp, StringComparison.OrdinalIgnoreCase) ||
            (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Sandbox lease is stale, moved, or not a direct ordinary TEMP child.");
        EnsureOrdinaryAncestorChain(root);
        string actualAcl = new DirectoryInfo(root).GetAccessControl(AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        if (!actualAcl.Equals(lease.PrivateAclSddl, StringComparison.Ordinal))
            throw new InvalidDataException("Sandbox root ACL was altered after lease creation.");
        string marker = System.IO.Path.Combine(root, RootMarker);
        if (!File.Exists(marker) || (File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0 ||
            !File.ReadAllText(marker, Encoding.ASCII).Equals(lease.Nonce, StringComparison.Ordinal))
            throw new InvalidDataException("Fresh TEMP sandbox marker is missing or altered.");
    }

    private static void EnsureOrdinaryAncestorChain(string path)
    {
        FileSystemInfo? current = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        while (current is not null)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Sandbox path ancestry contains a reparse point: " + path);
            current = current switch
            {
                FileInfo file => file.Directory,
                DirectoryInfo directory => directory.Parent,
                _ => null
            };
        }
    }

    private static void EnsureNoUnlistedReparsePoint(string directory, string root,
        IReadOnlyDictionary<string, string> allowedJunctions, HashSet<string> discoveredJunctions)
    {
        string current = directory;
        while (IsUnder(current, root))
        {
            ValidateOrdinaryDirectoryOrListedJunction(current, allowedJunctions, discoveredJunctions);
            if (current.Equals(root, StringComparison.OrdinalIgnoreCase)) break;
            current = System.IO.Path.GetDirectoryName(current) ?? throw new InvalidDataException("Granted path escaped its sandbox root.");
        }
        Stack<string> pending = new Stack<string>();
        pending.Push(directory);
        while (pending.Count > 0)
        {
            string parent = pending.Pop();
            foreach (string entry in Directory.EnumerateFileSystemEntries(parent, "*", SearchOption.TopDirectoryOnly))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    ValidateOrdinaryDirectoryOrListedJunction(entry, allowedJunctions, discoveredJunctions);
                    continue; // Never traverse a reparse point, including a listed junction.
                }
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
            }
        }
    }

    private static void ValidateOrdinaryDirectoryOrListedJunction(string path,
        IReadOnlyDictionary<string, string> allowedJunctions, HashSet<string> discoveredJunctions)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return;
        string full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
        if (!allowedJunctions.TryGetValue(full, out string? target))
            throw new InvalidDataException("Granted tree contains an unlisted reparse point: " + full);
        ValidateJunctionTarget(full, target);
        discoveredJunctions.Add(full);
    }

    private static void ValidateJunctionTarget(string link, string expectedTarget)
    {
        using SafeFileHandle handle = Native.CreateFileW(link, 0x80, 1 | 2 | 4, IntPtr.Zero, 3,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) throw LastWin32("CreateFileW(directory junction)");
        byte[] reparseData = new byte[16 * 1024];
        if (!Native.DeviceIoControl(handle, FsctlGetReparsePoint, IntPtr.Zero, 0,
                reparseData, (uint)reparseData.Length, out uint returned, IntPtr.Zero) || returned < 8)
            throw LastWin32("FSCTL_GET_REPARSE_POINT");
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(reparseData) != IoReparseTagMountPoint)
            throw new InvalidDataException("Only directory mount-point junctions are allowed; symbolic links are refused.");
        DirectoryInfo linkInfo = new(link);
        FileSystemInfo? resolved = linkInfo.ResolveLinkTarget(returnFinalTarget: false);
        if (resolved is null || !System.IO.Path.GetFullPath(resolved.FullName).TrimEnd(System.IO.Path.DirectorySeparatorChar)
                .Equals(System.IO.Path.GetFullPath(expectedTarget).TrimEnd(System.IO.Path.DirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Directory junction resolved to a target other than its exact declared sandbox target.");
    }

    private static string ResolveSandboxRelative(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || System.IO.Path.IsPathRooted(relative) ||
            relative.IndexOfAny(['\0', '\r', '\n', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            relative.Replace('\\', '/').Split('/').Any(segment => segment is "" or "." or ".."))
            throw new InvalidDataException("Sandbox-relative junction path is malformed.");
        string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(root,
            relative.Replace('/', System.IO.Path.DirectorySeparatorChar).Replace('\\', System.IO.Path.DirectorySeparatorChar)));
        if (!IsUnder(full, root)) throw new InvalidDataException("Directory-junction path escaped the sandbox.");
        return System.IO.Path.TrimEndingDirectorySeparator(full);
    }

    private static bool IsUnder(string path, string root)
    {
        string full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
        string rootFull = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root));
        return full.Equals(rootFull, StringComparison.OrdinalIgnoreCase) ||
            full.StartsWith(rootFull + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildCommandLine(string executable, ImmutableArray<string> args) =>
        string.Join(" ", new[] { executable }.Concat(args).Select(QuoteWindowsArgument));

    private static string QuoteWindowsArgument(string value)
    {
        if (value.Length > 0 && !value.Any(char.IsWhiteSpace) && !value.Contains('"')) return value;
        StringBuilder result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            if (c == '"')
            {
                result.Append('\\', slashes * 2 + 1).Append('"');
                slashes = 0;
                continue;
            }
            result.Append('\\', slashes).Append(c);
            slashes = 0;
        }
        result.Append('\\', slashes * 2).Append('"');
        return result.ToString();
    }

    private static string SidText(IntPtr sid)
    {
        if (!Native.ConvertSidToStringSidW(sid, out IntPtr value)) throw LastWin32("ConvertSidToStringSidW");
        try { return Marshal.PtrToStringUni(value) ?? throw new InvalidDataException("AppContainer SID was empty."); }
        finally { _ = Native.LocalFree(value); }
    }

    private static Win32Exception LastWin32(string operation) =>
        new(Marshal.GetLastWin32Error(), operation + " failed.");

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct FileStandardInfo
        {
            internal long AllocationSize;
            internal long EndOfFile;
            internal uint NumberOfLinks;
            [MarshalAs(UnmanagedType.U1)] internal bool DeletePending;
            [MarshalAs(UnmanagedType.U1)] internal bool Directory;
        }

        [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetFileInformationByHandleEx(SafeFileHandle file, uint informationClass,
            out FileStandardInfo information, uint bufferSize);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path,
            uint pathLength, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateDirectoryW(string path, IntPtr securityAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RemoveDirectoryW(string path);

        [DllImport("userenv.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        internal static extern int CreateAppContainerProfile(string name, string displayName,
            string description, IntPtr capabilities, uint capabilityCount, out IntPtr appContainerSid);

        [DllImport("userenv.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        internal static extern int DeleteAppContainerProfile(string name);

        [DllImport("advapi32.dll", SetLastError = true)]
        internal static extern IntPtr FreeSid(IntPtr sid);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr stringSid);

        [DllImport("kernel32.dll")]
        internal static extern IntPtr LocalFree(IntPtr memory);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool InitializeProcThreadAttributeList(IntPtr attributeList,
            int attributeCount, uint flags, ref nuint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UpdateProcThreadAttribute(IntPtr attributeList, uint flags,
            IntPtr attribute, IntPtr value, nuint size, IntPtr previousValue, IntPtr returnSize);

        [DllImport("kernel32.dll")]
        internal static extern void DeleteProcThreadAttributeList(IntPtr attributeList);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateJobObjectW(IntPtr jobAttributes, string? name);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetInformationJobObject(IntPtr job, uint informationClass,
            ref JobExtendedLimitInformation information, uint informationLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateProcessW(string applicationName, StringBuilder commandLine,
            IntPtr processAttributes, IntPtr threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
            uint creationFlags, IntPtr environment, string currentDirectory,
            ref StartupInfoEx startupInfo, out ProcessInformation processInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint ResumeThread(IntPtr thread);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetProcessTimes(IntPtr process, out NativeFileTime creationTime,
            out NativeFileTime exitTime, out NativeFileTime kernelTime, out NativeFileTime userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateJobObject(IntPtr job, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        internal static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode,
            IntPtr inputBuffer, uint inputBufferSize, byte[] outputBuffer, uint outputBufferSize,
            out uint bytesReturned, IntPtr overlapped);

        [DllImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeviceIoControlInput(SafeFileHandle device, uint controlCode,
            byte[] inputBuffer, uint inputBufferSize, IntPtr outputBuffer, uint outputBufferSize,
            out uint bytesReturned, IntPtr overlapped);
    }
}
