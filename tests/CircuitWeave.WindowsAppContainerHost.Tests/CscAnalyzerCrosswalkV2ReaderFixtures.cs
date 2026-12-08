using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscAnalyzerCrosswalkV2ReaderFixtures
{
    public static void Run()
    {
        byte[][] payloads = [[1, 2, 3], [4, 5, 6, 7], [8, 9]];
        string[] paths = ["analyzers/diagnostic.dll", "analyzers/generator.dll", "analyzers/support.dll"];
        CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin[] expectedRows = payloads.Select((bytes, index) =>
            new CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin(paths[index], bytes.Length,
                Convert.ToHexStringLower(SHA256.HashData(bytes)))).ToArray();
        CSharpHlsCscAnalyzerCrosswalkV2Pins pins = new(
            "fixture-run-001", Sha("run"), "project-node-001", Sha("project"), Sha("csc-input"), Sha("argv"), Sha("launch"));

        string fixturePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "csc-analyzer-crosswalk-v2", "positive-diagnostic.json");
        byte[] valid = File.ReadAllBytes(fixturePath);
        string validSha = Sha(valid);
        if (!CSharpHlsCscAnalyzerCrosswalkV2DiagnosticReader.TryRead(valid, validSha, pins, expectedRows,
                out CSharpHlsCscAnalyzerCrosswalkV2DiagnosticResult? result, out string error))
            throw new InvalidDataException("Valid shared crosswalk fixture was refused: " + error);
        if (result is null || result.Qualification != "DiagnosticOnly" || result.Admission != "NotAdmitted" ||
            result.DependencyClosure != "NotEstablished" || result.CscAnalyzerRowsCoverage != "Complete" ||
            result.EvaluatedProjectAnalyzerCoverage != "Incomplete" || result.AnalyzerRowCount != 3 ||
            !result.RoleAssertionsStructurallyBound)
            throw new InvalidDataException("Valid crosswalk fixture did not remain diagnostic-only and not admitted.");

        ExpectRefusal(Replace(valid, "\"role\": \"SourceGenerator\"", "\"role\": \"UnknownRole\""), pins, expectedRows,
            "Unknown role");
        ExpectRefusal(Replace(valid, "\"dependencyClosure\": \"NotEstablished\"", "\"dependencyClosure\": \"StaticAssemblyRefOnly\""), pins, expectedRows,
            "Dependency closure promotion");
        ExpectRefusal(Replace(valid, "\"qualification\": \"DiagnosticOnly\"", "\"qualification\": \"Qualification\""), pins, expectedRows,
            "Qualification promotion");
        ExpectRefusal(Replace(valid, "\"admission\": \"NotAdmitted\"", "\"admission\": \"Accepted\""), pins, expectedRows,
            "Admission promotion");
        ExpectRefusal(Replace(valid, "\"qualification\": \"DiagnosticOnly\"", "\"Qualification\": \"DiagnosticOnly\""), pins, expectedRows,
            "Property-name casing mutation");
        ExpectRefusal(Replace(valid, "\"ordinal\": 1", "\"ordinal\": 0"), pins, expectedRows,
            "Duplicate ordinal");
        ExpectRefusal(Replace(valid, "\"projectCaptureSha256\": \"" + pins.ProjectCaptureSha256 + "\"",
            "\"projectCaptureSha256\": \"" + Sha("mutated-project") + "\""), pins, expectedRows,
            "Project capture pin mutation");
        ExpectRefusal(Replace(valid, "\"path\": \"analyzers/generator.dll\"", "\"path\": \"../generator.dll\""), pins, expectedRows,
            "Path escape");
        byte[] duplicateProperty = Replace(valid, "\"qualification\": \"DiagnosticOnly\"",
            "\"qualification\": \"DiagnosticOnly\", \"qualification\": \"DiagnosticOnly\"");
        ExpectRefusal(duplicateProperty, pins, expectedRows, "Duplicate JSON property");
        byte[] extraContent = valid.Concat(" {}"u8.ToArray()).ToArray();
        ExpectRefusal(extraContent, pins, expectedRows, "Trailing JSON content");
        ExpectRefusal(valid, pins, expectedRows, "External document digest mutation", Sha("wrong-external-document-pin"));
    }

    public static void RunFreshRun(string crosswalkPath, string runRoot)
    {
        string fullRunRoot = Path.GetFullPath(runRoot);
        byte[] manifestBytes = ReadUnder(fullRunRoot, "run-manifest.json");
        using JsonDocument manifest = JsonDocument.Parse(manifestBytes);
        JsonElement run = manifest.RootElement;
        string runId = String(run, "runId");
        string projectPath = ResolveManifestArtifact(fullRunRoot, run, "sdkProjectCapture");
        string cscInputsPath = ResolveManifestArtifact(fullRunRoot, run, "cscInputs");
        string argvPath = ResolveManifestArtifact(fullRunRoot, run, "cscArgv");
        string launchPath = ResolveManifestArtifact(fullRunRoot, run, "cscLaunchObservation");
        string v1CrosswalkPath = ResolveManifestArtifact(fullRunRoot, run, "cscAnalyzerCrosswalk");

        using JsonDocument project = JsonDocument.Parse(File.ReadAllBytes(projectPath));
        string projectSha = String(project.RootElement, "projectSha256");
        CSharpHlsCscAnalyzerCrosswalkV2Pins pins = new(
            runId, Sha(manifestBytes), "capture-root:" + projectSha,
            HashFile(projectPath), HashFile(cscInputsPath), HashFile(argvPath), HashFile(launchPath));

        using JsonDocument cscInputs = JsonDocument.Parse(File.ReadAllBytes(cscInputsPath));
        JsonElement cscRows = cscInputs.RootElement.GetProperty("analyzers");
        using JsonDocument v1Crosswalk = JsonDocument.Parse(File.ReadAllBytes(v1CrosswalkPath));
        JsonElement v1Rows = v1Crosswalk.RootElement.GetProperty("generatorInputs").GetProperty("Analyzers");
        if (cscRows.GetArrayLength() != v1Rows.GetArrayLength())
            throw new InvalidDataException("Fresh-run v1 crosswalk analyzer count differs from the Csc input capture.");

        CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin[] expectedRows = new CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin[cscRows.GetArrayLength()];
        for (int index = 0; index < expectedRows.Length; index++)
        {
            JsonElement row = cscRows[index];
            string path = String(row, "Path");
            long byteLength = row.GetProperty("bytes").GetInt64();
            string sha = String(row, "Sha256");
            string pinnedBytesPath = ResolveSafeRelative(Path.GetDirectoryName(cscInputsPath)!, path);
            byte[] analyzerBytes = File.ReadAllBytes(pinnedBytesPath);
            if (analyzerBytes.LongLength != byteLength || Sha(analyzerBytes) != sha.ToLowerInvariant())
                throw new InvalidDataException("Fresh-run analyzer bytes differ from the Csc input capture at ordinal " + index + ".");

            JsonElement roleRow = v1Rows[index];
            if (String(roleRow, "CscPath") != path || roleRow.GetProperty("ByteLength").GetInt64() != byteLength ||
                String(roleRow, "Sha256") != sha || String(roleRow, "Classification") != "DiagnosticAnalyzer" &&
                String(roleRow, "Classification") != "SourceGenerator" &&
                String(roleRow, "Classification") != "GeneratorSupportDependency")
                throw new InvalidDataException("Fresh-run v1 role assertion differs from the exact Csc row at ordinal " + index + ".");
            expectedRows[index] = new(path, byteLength, sha.ToLowerInvariant());
        }

        string fullCrosswalkPath = Path.GetFullPath(crosswalkPath);
        byte[] crosswalkBytes = File.ReadAllBytes(fullCrosswalkPath);
        string crosswalkSha = Sha(crosswalkBytes);
        string receiptPath = Path.Combine(Path.GetDirectoryName(fullCrosswalkPath)!, "diagnostic-receipt.json");
        using JsonDocument receipt = JsonDocument.Parse(File.ReadAllBytes(receiptPath));
        JsonElement receiptRoot = receipt.RootElement;
        JsonElement receiptCrosswalk = receiptRoot.GetProperty("crosswalk");
        if (String(receiptRoot, "qualification") != "DiagnosticOnly" || String(receiptRoot, "admission") != "NotAdmitted" ||
            String(receiptCrosswalk, "path") != Path.GetFileName(fullCrosswalkPath) ||
            receiptCrosswalk.GetProperty("byteLength").GetInt64() != crosswalkBytes.LongLength ||
            String(receiptCrosswalk, "sha256") != crosswalkSha)
            throw new InvalidDataException("Diagnostic receipt does not pin the fresh-run v2 crosswalk bytes.");

        if (!CSharpHlsCscAnalyzerCrosswalkV2DiagnosticReader.TryRead(crosswalkBytes, crosswalkSha, pins, expectedRows,
                out CSharpHlsCscAnalyzerCrosswalkV2DiagnosticResult? result, out string error))
            throw new InvalidDataException("Fresh-run v2 crosswalk was refused: " + error);
        if (result is null || result.CscAnalyzerRowsCoverage != "Complete" ||
            result.EvaluatedProjectAnalyzerCoverage != "Incomplete" || result.DependencyClosure != "NotEstablished" ||
            result.Qualification != "DiagnosticOnly" || result.Admission != "NotAdmitted" || result.AnalyzerRowCount != 10)
            throw new InvalidDataException("Fresh-run v2 crosswalk changed a pinned diagnostic status or row count.");
    }

    private static void ExpectRefusal(byte[] bytes,
        CSharpHlsCscAnalyzerCrosswalkV2Pins pins,
        IReadOnlyList<CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin> rows, string label,
        string? expectedDocumentSha = null)
    {
        expectedDocumentSha ??= Sha(bytes);
        if (CSharpHlsCscAnalyzerCrosswalkV2DiagnosticReader.TryRead(bytes, expectedDocumentSha, pins, rows,
                out _, out _))
            throw new InvalidDataException("Csc analyzer crosswalk v2 fixture did not refuse: " + label + ".");
    }

    private static byte[] Replace(byte[] bytes, string search, string replace)
    {
        string json = Encoding.UTF8.GetString(bytes);
        if (!json.Contains(search, StringComparison.Ordinal))
            throw new InvalidDataException("Crosswalk fixture mutation token was not found: " + search);
        return Encoding.UTF8.GetBytes(json.Replace(search, replace, StringComparison.Ordinal));
    }

    private static string Sha(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Sha(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private static string HashFile(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static byte[] ReadUnder(string root, string relative) => File.ReadAllBytes(ResolveSafeRelative(root, relative));

    private static string ResolveManifestArtifact(string runRoot, JsonElement manifest, string name)
    {
        JsonElement pin = manifest.GetProperty(name);
        string relative = String(pin, "path");
        string path = ResolveSafeRelative(runRoot, relative);
        string actualSha = HashFile(path);
        if (!string.Equals(actualSha, String(pin, "sha256"), StringComparison.Ordinal))
            throw new InvalidDataException("Fresh-run manifest artifact SHA mismatch: " + name);
        if (pin.TryGetProperty("bytes", out JsonElement bytes) && new FileInfo(path).Length != bytes.GetInt64())
            throw new InvalidDataException("Fresh-run manifest artifact length mismatch: " + name);
        return path;
    }

    private static string ResolveSafeRelative(string root, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Split(['/', '\\']).Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Fresh-run relative path is unsafe.");
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string fullPath = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Fresh-run path escapes its root.");
        return fullPath;
    }

    private static string String(JsonElement element, string property) =>
        element.GetProperty(property).GetString() ?? throw new InvalidDataException("Required string is null: " + property);
}
