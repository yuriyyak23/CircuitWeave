using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscGeneratedOutputCaptureRunJoinV2Fixtures
{
    private const string PinsSchema = "circuitweave.csharp-hls-csc-generated-output-capture-external-pins/v2";

    public static int Run()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "fixtures", "csc-generated-output-capture-v2");
        byte[] pinsBytes = File.ReadAllBytes(Path.Combine(source, "external-pins.json"));
        if (Sha(pinsBytes) != "e1e50b9b76c5355593d28cf7a8e1b9db0c301b4278b0f6da236ee44a234b6af2")
            throw new InvalidDataException("Shared V2 external pins fixture byte pin changed.");
        using JsonDocument pinsDocument = JsonDocument.Parse(pinsBytes);
        JsonElement pinsRoot = pinsDocument.RootElement;
        Match(Text(pinsRoot, "schema"), PinsSchema, "external pins schema");
        string fixtureTemp = Path.Combine(Environment.CurrentDirectory, "TempEnv",
            "csc-generated-output-v2-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixtureTemp);
        CopyDirectory(source, fixtureTemp);

        JsonElement positiveRow = pinsRoot.GetProperty("positive");
        byte[] positiveBytes = ReadPinnedFixture(fixtureTemp, positiveRow);
        CSharpHlsGeneratedOutputCaptureExpectedPinsV2 positive = ParseExpected(positiveRow, fixtureTemp);
        if (!CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV2.TryRead(positiveBytes, positive,
                out CSharpHlsGeneratedOutputCaptureDiagnosticResultV2? positiveResult, out string positiveError) ||
            positiveResult is not { Qualification: "DiagnosticOnly", Admission: "NotAdmitted",
                AcceptedZeroOutput: "NotEstablished", OutputInventoryStatus: "CapturedGeneratedBytesDiagnosticOnly",
                Files.Count: 1, TotalBytes: 87, CapturedFileSetCompleteness: "NotEstablished" } ||
            positiveResult.Files[0] is not { Path: "System.Text.Json.SourceGeneration/Generated.g.cs",
                ByteLength: 87, Sha256: "e31d25ce1f80982c45700acdbd869dc10930be16b82af811c352f688782f689c" })
            throw new InvalidDataException("Shared nonempty V2 fixture failed or was promoted: " + positiveError);

        JsonElement emptyRow = pinsRoot.GetProperty("empty");
        byte[] emptyBytes = ReadPinnedFixture(fixtureTemp, emptyRow);
        CSharpHlsGeneratedOutputCaptureExpectedPinsV2 empty = ParseExpected(emptyRow, fixtureTemp);
        if (!CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV2.TryRead(emptyBytes, empty,
                out CSharpHlsGeneratedOutputCaptureDiagnosticResultV2? emptyResult, out string emptyError) ||
            emptyResult is not { Qualification: "DiagnosticOnly", Admission: "NotAdmitted",
                AcceptedZeroOutput: "NotEstablished", OutputInventoryStatus: "EmptyDiagnosticInventory",
                Files.Count: 0, TotalBytes: 0, CapturedFileSetCompleteness: "NotEstablished" })
            throw new InvalidDataException("Shared empty V2 fixture was refused or treated as accepted zero-output: " + emptyError);

        Refuse(positiveBytes, positive with { RunId = "other-run" }, "run ID mismatch");
        Refuse(positiveBytes, positive with { NodeKey = "other-node" }, "node key mismatch");
        Refuse(positiveBytes, positive with { ProjectCaptureSha256 = Repeat('a') }, "project capture mismatch");
        Refuse(positiveBytes, positive with { CscInputsSha256 = Repeat('a') }, "Csc input mismatch");
        Refuse(positiveBytes, positive with { TargetInputReceiptSha256 = Repeat('a') }, "target input receipt mismatch");
        Refuse(positiveBytes, positive with { AnalyzerCrosswalkSha256 = Repeat('a') }, "analyzer crosswalk mismatch");
        Refuse(positiveBytes, positive with { ProbeProcessId = positive.ProbeProcessId + 1 }, "probe PID mismatch");
        Refuse(positiveBytes, positive with { CscProcessId = positive.CscProcessId + 1 }, "Csc PID mismatch");
        Refuse(positiveBytes, positive with { ChildCreationUtcFileTimeTicks = positive.ChildCreationUtcFileTimeTicks + 1 }, "child creation FILETIME mismatch");
        Refuse(positiveBytes, positive with { ExecutableSha256 = Repeat('a') }, "Csc image mismatch");
        Refuse(positiveBytes, positive with { ArgvSha256 = Repeat('a') }, "argv mismatch");
        Refuse(positiveBytes, positive with { ResponseSha256 = Repeat('a') }, "response mismatch");
        Refuse(positiveBytes, positive with { GeneratedFilesOutRoot = "elsewhere" }, "generated root mismatch");
        Refuse(positiveBytes, positive with { CaptureDirectory = "captured/elsewhere" }, "capture directory mismatch");
        Refuse(positiveBytes, positive with { CscExitCode = 1 }, "nonzero child exit expected pin");

        string original = Encoding.UTF8.GetString(positiveBytes);
        Refuse(Encoding.UTF8.GetBytes(original.Insert(1, "\"unknown\":true,")), RePin(positive, original.Insert(1, "\"unknown\":true,")), "unknown property");
        Refuse(Encoding.UTF8.GetBytes(original.Insert(1, "\"schema\":\"duplicate\",")), RePin(positive, original.Insert(1, "\"schema\":\"duplicate\",")), "duplicate property");
        Refuse(Encoding.UTF8.GetBytes(original.Replace(Schema, "circuitweave.csharp-hls-csc-generated-output-capture/v3", StringComparison.Ordinal)),
            RePin(positive, original.Replace(Schema, "circuitweave.csharp-hls-csc-generated-output-capture/v3", StringComparison.Ordinal)), "unknown schema version");
        const string legacyV1Text = "{\"schema\":\"hybridcpu.csc-generated-output-capture/v1\"}";
        byte[] legacyV1Bytes = Encoding.UTF8.GetBytes(legacyV1Text);
        Refuse(legacyV1Bytes, RePin(positive, legacyV1Text), "minimal legacy V1 schema (no auto-upgrade)");
        string traversal = original.Replace("captured/csc-output-001/System.Text.Json.SourceGeneration/Generated.g.cs",
            "captured/csc-output-001/../outside.g.cs", StringComparison.Ordinal);
        Refuse(Encoding.UTF8.GetBytes(traversal), RePin(positive, traversal), "captured path traversal");
        string duplicatePath = original.Replace(
            "\"files\": [\n    {", "\"files\": [\n    {\n      \"path\": \"System.Text.Json.SourceGeneration/Generated.g.cs\",\n      \"byteLength\": 87,\n      \"sha256\": \"e31d25ce1f80982c45700acdbd869dc10930be16b82af811c352f688782f689c\",\n      \"capturedPath\": \"captured/csc-output-001/System.Text.Json.SourceGeneration/Generated.g.cs\"\n    },\n    {", StringComparison.Ordinal);
        Refuse(Encoding.UTF8.GetBytes(duplicatePath), RePin(positive, duplicatePath), "duplicate captured file path");

        string sourceFile = Path.Combine(fixtureTemp, "captured", "csc-output-001", "System.Text.Json.SourceGeneration", "Generated.g.cs");
        byte[] originalFile = File.ReadAllBytes(sourceFile);
        try
        {
            byte[] changed = (byte[])originalFile.Clone();
            changed[0] ^= 0x01;
            File.WriteAllBytes(sourceFile, changed);
            if (CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV2.TryRead(positiveBytes, positive, out _, out _))
                throw new InvalidDataException("V2 reader accepted captured source bytes changed after receipt creation.");
        }
        finally { File.WriteAllBytes(sourceFile, originalFile); }

        byte[] changedReceipt = (byte[])positiveBytes.Clone();
        changedReceipt[^2] = changedReceipt[^2] == (byte)' ' ? (byte)'\n' : (byte)' ';
        Refuse(changedReceipt, positive, "receipt bytes changed without updated raw pin");
        Console.WriteLine($"PASS generated-output capture v2 reader: nonempty exact bytes and empty non-promotion; 23 refusal cases including legacy V1 no-auto-upgrade; shared fixture SHA={Sha(positiveBytes)}.");
        return 0;
    }

    private const string Schema = "circuitweave.csharp-hls-csc-generated-output-capture/v2";

    private static CSharpHlsGeneratedOutputCaptureExpectedPinsV2 ParseExpected(JsonElement row, string bundleRoot) => new(
        Text(row, "runId"), Text(row, "nodeKey"), Text(row, "projectCaptureSha256"), Text(row, "cscInputsSha256"),
        Text(row, "targetInputReceiptSha256"), Text(row, "analyzerCrosswalkSha256"), row.GetProperty("probeProcessId").GetInt32(),
        row.GetProperty("cscProcessId").GetInt32(), row.GetProperty("childCreationUtcFileTimeTicks").GetInt64(),
        row.GetProperty("cscExitCode").GetInt32(), Text(row, "executablePath"), Text(row, "executableSha256"),
        Text(row, "argvSha256"), Text(row, "responseSha256"), Text(row, "generatedFilesOutRoot"),
        Text(row, "captureDirectory"), Text(row, "receiptSha256"), row.GetProperty("receiptByteLength").GetInt32(), bundleRoot);

    private static byte[] ReadPinnedFixture(string root, JsonElement row)
    {
        string relative = Text(row, "receiptPath");
        if (relative.Contains('/') || relative.Contains('\\') || relative is "." or "..")
            throw new InvalidDataException("Fixture receipt path must be a leaf name.");
        byte[] bytes = File.ReadAllBytes(Path.Combine(root, relative));
        if (bytes.Length != row.GetProperty("receiptByteLength").GetInt32() || Sha(bytes) != Text(row, "receiptSha256"))
            throw new InvalidDataException("Shared V2 receipt fixture does not match external length/SHA pins.");
        return bytes;
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private static CSharpHlsGeneratedOutputCaptureExpectedPinsV2 RePin(
        CSharpHlsGeneratedOutputCaptureExpectedPinsV2 source, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return source with { ReceiptSha256 = Sha(bytes), ReceiptByteLength = bytes.Length };
    }

    private static void Refuse(byte[] bytes, CSharpHlsGeneratedOutputCaptureExpectedPinsV2 pins, string label)
    {
        if (CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV2.TryRead(bytes, pins, out _, out _))
            throw new InvalidDataException("V2 reader accepted " + label + ".");
    }

    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).GetString() ?? throw new InvalidDataException("Missing string: " + property);
    private static string Repeat(char value) => new(value, 64);
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Match(string actual, string expected, string label)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal)) throw new InvalidDataException("Fixture mismatch: " + label);
    }
}
