using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using CircuitWeave.Cli;

internal static class EditorConfigAccessChecks
{
    public static void Run()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The editorconfig access test requires Windows ACLs.");

        var type = typeof(CSharpHlsProjectCaptureV1);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var capture = type.GetMethod("CaptureEditorConfigProbes", flags)!;
        var verify = type.GetMethod("VerifyEditorConfigProbes", flags)!;
        string root = Directory.CreateTempSubdirectory("cw-editorconfig-access-").FullName;
        try
        {
            string project = Path.Combine(root, "project");
            Directory.CreateDirectory(project);
            string source = Path.Combine(project, "Input.cs");
            File.WriteAllText(source, "class Input {}");
            string config = Path.Combine(root, ".editorconfig");
            File.WriteAllText(config, "root = true\n");
            object snapshot = capture.Invoke(null, [project, new[] { source }])!;
            verify.Invoke(null, [snapshot]);

            var file = new FileInfo(config);
            FileSecurity original = file.GetAccessControl();
            FileSecurity denied = file.GetAccessControl();
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            SecurityIdentifier sid = identity.User ?? throw new InvalidOperationException("Missing user SID.");
            denied.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.ReadData,
                AccessControlType.Deny));
            try
            {
                file.SetAccessControl(denied);
                try
                {
                    File.ReadAllBytes(config);
                    throw new InvalidOperationException("The test ACL did not deny file read.");
                }
                catch (UnauthorizedAccessException) { }

                static void Denies(MethodInfo method, object?[] arguments)
                {
                    try { method.Invoke(null, arguments); }
                    catch (TargetInvocationException error) when (error.InnerException is UnauthorizedAccessException)
                    { return; }
                    throw new InvalidOperationException("An inaccessible ancestor editorconfig was accepted.");
                }
                Denies(capture, [project, new[] { source }]);
                Denies(verify, [snapshot]);
            }
            finally
            {
                denied.RemoveAccessRuleSpecific(new FileSystemAccessRule(sid, FileSystemRights.ReadData,
                    AccessControlType.Deny));
                file.SetAccessControl(denied);
            }
            verify.Invoke(null, [snapshot]);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
