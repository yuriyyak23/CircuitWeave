using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Verifies and scopes the host-created AppContainer root used as the lower bound
/// for Core's reparse-point walk. The host grants only non-inherited path/attribute
/// inspection on that exact root and restores its original DACL after the run.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class AppContainerPathBoundaryV1
{
    public const string SandboxRootEnvironmentVariable = "CW_APP_CONTAINER_SANDBOX_ROOT";

    private const int TokenIsAppContainer = 29;
    private const int TokenAppContainerSid = 31;
    private const int TokenInformationSizeLimit = 4096;
    private static readonly AsyncLocal<string?> CurrentRoot = new();

    [StructLayout(LayoutKind.Sequential)]
    private struct AppContainerInformation
    {
        public IntPtr TokenAppContainer;
    }

    /// <summary>
    /// Starts a per-invocation path-boundary scope. Outside AppContainer the caller
    /// keeps the full ancestor walk. Inside AppContainer a missing or invalid host
    /// boundary is a refusal rather than a weaker fallback.
    /// </summary>
    public static IDisposable BeginCaptureScope()
    {
        if (!OperatingSystem.IsWindows()) return EmptyScope.Instance;
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        IntPtr token = identity.Token;
        bool appContainer = ReadTokenBoolean(token, TokenIsAppContainer);
        if (!appContainer)
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SandboxRootEnvironmentVariable)))
                throw Refuse("A sandbox path boundary was supplied to a non-AppContainer process.");
            return EmptyScope.Instance;
        }

        string? configuredRoot = Environment.GetEnvironmentVariable(SandboxRootEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configuredRoot) || !Path.IsPathFullyQualified(configuredRoot))
            throw Refuse("AppContainer capture requires the host-issued sandbox root boundary.");

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configuredRoot));
        string? temp = Environment.GetEnvironmentVariable("TEMP");
        string? fullTemp = string.IsNullOrWhiteSpace(temp) || !Path.IsPathFullyQualified(temp)
            ? null : Path.GetFullPath(temp);
        // Windows may virtualize TEMP to a not-yet-created AppContainer profile path
        // beneath LOCALAPPDATA. Its normalized path must remain in the host root; each
        // actual project/tool/input path is separately checked before it is read.
        if (fullTemp is null || !IsSameOrUnder(root, fullTemp))
            throw Refuse("AppContainer TEMP is outside the host-issued sandbox root.");
        if (!Directory.Exists(root) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw Refuse("Host-issued sandbox root is missing or is a reparse point.");

        SecurityIdentifier packageSid = ReadAppContainerSid(token);
        VerifyAnchorAcl(root, identity.User ?? throw Refuse("AppContainer host owner SID is unavailable."), packageSid);

        string? previous = CurrentRoot.Value;
        CurrentRoot.Value = root;
        return new Scope(previous);
    }

    /// <summary>Checks path components through the verified boundary, then stops there.</summary>
    public static void EnsureNoReparse(string path, string diagnostic)
    {
        string fullPath = Path.GetFullPath(path);
        string? root = CurrentRoot.Value;
        if (root is not null && !IsSameOrUnder(root, fullPath))
            throw Refuse("Path escaped the host-issued AppContainer sandbox root: " + path);

        FileSystemInfo? current = Directory.Exists(fullPath) ? new DirectoryInfo(fullPath) : new FileInfo(fullPath);
        while (current is not null)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw Refuse("Reparse point detected; " + diagnostic + ": " + path);
            if (root is not null && current.FullName.Equals(root, StringComparison.OrdinalIgnoreCase)) return;
            current = current switch
            {
                FileInfo file => file.Directory,
                DirectoryInfo directory => directory.Parent,
                _ => null
            };
        }
        if (root is not null)
            throw Refuse("Path ancestry did not reach the host-issued AppContainer sandbox root: " + path);
    }

    /// <summary>Creates a unique scratch directory under the host-granted sandbox TEMP root.</summary>
    public static string CreateTemporaryDirectory(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix) || prefix.Length > 24 ||
            prefix.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-'))
            throw Refuse("Temporary directory prefix is malformed or outside bounds.");
        string? root = CurrentRoot.Value;
        string parent = root is null ? Path.GetTempPath() : Path.Combine(root, "temp");
        if (root is not null)
        {
            if (!Directory.Exists(parent)) throw Refuse("Host-granted sandbox TEMP root is missing.");
            EnsureNoReparse(parent, "Sandbox TEMP root contains a reparse point");
        }
        string path = Path.Combine(parent, prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        EnsureNoReparse(path, "Temporary evaluation path contains a reparse point");
        return path;
    }

    private static void VerifyAnchorAcl(string root, SecurityIdentifier owner, SecurityIdentifier packageSid)
    {
        DirectorySecurity security = new DirectoryInfo(root)
            .GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        AuthorizationRuleCollection rules = security.GetAccessRules(includeExplicit: true, includeInherited: true,
            targetType: typeof(SecurityIdentifier));
        FileSystemAccessRule[] actual = rules.Cast<FileSystemAccessRule>().ToArray();
        SecurityIdentifier system = new(WellKnownSidType.LocalSystemSid, null);
        FileSystemRights ownerRights = FileSystemRights.FullControl;
        InheritanceFlags inherited = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        bool OwnerRule(FileSystemAccessRule rule) => rule.IdentityReference.Equals(owner) &&
            rule.AccessControlType == AccessControlType.Allow && rule.FileSystemRights == ownerRights &&
            rule.InheritanceFlags == inherited && rule.PropagationFlags == PropagationFlags.None;
        bool SystemRule(FileSystemAccessRule rule) => rule.IdentityReference.Equals(system) &&
            rule.AccessControlType == AccessControlType.Allow && rule.FileSystemRights == ownerRights &&
            rule.InheritanceFlags == inherited && rule.PropagationFlags == PropagationFlags.None;
        FileSystemRights anchorRights = FileSystemRights.Traverse | FileSystemRights.ReadAttributes |
            FileSystemRights.ReadPermissions | FileSystemRights.Synchronize;
        bool AnchorRule(FileSystemAccessRule rule) => rule.IdentityReference.Equals(packageSid) &&
            rule.AccessControlType == AccessControlType.Allow && rule.FileSystemRights == anchorRights &&
            rule.InheritanceFlags == InheritanceFlags.None && rule.PropagationFlags == PropagationFlags.None;
        if (!security.AreAccessRulesProtected || !owner.Equals(security.GetOwner(typeof(SecurityIdentifier))) ||
            actual.Length != 3 || actual.Count(OwnerRule) != 1 || actual.Count(SystemRule) != 1 ||
            actual.Count(AnchorRule) != 1)
            throw Refuse("Sandbox root DACL is not the exact host-owned, package-scoped path-anchor ACL. " +
                $"protected={security.AreAccessRulesProtected}, owner={security.GetOwner(typeof(SecurityIdentifier))}, " +
                "rules=" + string.Join(";", actual.Select(rule =>
                    $"{rule.IdentityReference}:{rule.AccessControlType}:{rule.FileSystemRights}:{rule.InheritanceFlags}:{rule.PropagationFlags}")));
    }

    private static SecurityIdentifier ReadAppContainerSid(IntPtr token)
    {
        IntPtr buffer = ReadTokenInformation(token, TokenAppContainerSid);
        try
        {
            IntPtr sid = Marshal.PtrToStructure<AppContainerInformation>(buffer).TokenAppContainer;
            if (sid == IntPtr.Zero) throw Refuse("AppContainer token has no package SID.");
            return new SecurityIdentifier(sid);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static bool ReadTokenBoolean(IntPtr token, int informationClass)
    {
        IntPtr buffer = ReadTokenInformation(token, informationClass);
        try { return Marshal.ReadInt32(buffer) != 0; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static IntPtr ReadTokenInformation(IntPtr token, int informationClass)
    {
        _ = Native.GetTokenInformation(token, informationClass, IntPtr.Zero, 0, out uint required);
        if (required is 0 or > TokenInformationSizeLimit)
            throw Refuse("Windows token information size is outside the supported bound.");
        IntPtr buffer = Marshal.AllocHGlobal(checked((int)required));
        if (!Native.GetTokenInformation(token, informationClass, buffer, required, out uint returned) ||
            returned > required)
        {
            Marshal.FreeHGlobal(buffer);
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),
                "Could not read the current AppContainer token identity.");
        }
        return buffer;
    }

    private static bool IsSameOrUnder(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static InvalidDataException Refuse(string message) => new("CWHLS3014: " + message);

    private sealed class Scope(string? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CurrentRoot.Value = previous;
        }
    }

    private sealed class EmptyScope : IDisposable
    {
        public static EmptyScope Instance { get; } = new();
        public void Dispose() { }
    }

    private static class Native
    {
        [DllImport("advapi32.dll", SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass,
            IntPtr tokenInformation, uint tokenInformationLength, out uint returnLength);
    }
}
