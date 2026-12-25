using System.Reflection;
using CircuitWeave.Cli;

internal static class EditorConfigProbeChecks
{
    public static void Run()
    {
        var type = typeof(CSharpHlsProjectCaptureV1);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var capture = type.GetMethod("CaptureEditorConfigProbes", flags)!;
        var verify = type.GetMethod("VerifyEditorConfigProbes", flags)!;
        string root = Directory.CreateTempSubdirectory("cw-editorconfig-probe-").FullName;
        try
        {
            string project = Path.Combine(root, "project");
            string nested = Path.Combine(project, "nested");
            Directory.CreateDirectory(nested);
            string source = Path.Combine(nested, "Input.cs");
            File.WriteAllText(source, "class Input {}");
            string config = Path.Combine(root, ".editorconfig");
            File.WriteAllText(config, "root = true\n");
            object Snapshot() => capture.Invoke(null, [project, new[] { source }])!;
            void Verify(object snapshot) => verify.Invoke(null, [snapshot]);
            void Refuse(object snapshot)
            {
                try { Verify(snapshot); }
                catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { return; }
                throw new InvalidOperationException("Changed editorconfig ancestry was accepted.");
            }
            object original = Snapshot();
            Verify(original);
            File.WriteAllText(config, "root = false\n");
            Refuse(original);
            object modified = Snapshot();
            Verify(modified);
            File.Delete(config);
            Refuse(modified);
            object absent = Snapshot();
            Verify(absent);
            File.WriteAllText(Path.Combine(project, ".editorconfig"), "root = true\n");
            Refuse(absent);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
