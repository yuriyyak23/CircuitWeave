using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscGeneratedOutputCaptureRunJoinV1Fixtures
{
    public static int Run(string runDirectory, string expectedRunManifestSha256)
    {
        string fullRunDirectory = Path.GetFullPath(runDirectory);
        byte[] manifestBytes = File.ReadAllBytes(Path.Combine(fullRunDirectory, "run-manifest.json"));
        if (Sha(manifestBytes) != expectedRunManifestSha256)
            throw new InvalidDataException("Run manifest does not match the independently supplied SHA-256 pin.");
        using JsonDocument manifestDocument = JsonDocument.Parse(manifestBytes);
        JsonElement manifest = manifestDocument.RootElement;
        string runId = Text(manifest, "runId");
        JsonElement projectPin = manifest.GetProperty("sdkProjectCapture");
        JsonElement cscInputPin = manifest.GetProperty("cscInputs");
        JsonElement cscArgvPin = manifest.GetProperty("cscArgv");
        JsonElement launchPin = manifest.GetProperty("cscLaunchObservation");
        JsonElement launchLogPin = manifest.GetProperty("cscLaunchObservationLog");
        JsonElement buildReceiptPin = manifest.GetProperty("buildReceipt");
        JsonElement outputCapturePin = manifest.GetProperty("generatedOutputCapture").GetProperty("receipt");
        JsonElement attemptedOutputCapturePin = manifest.GetProperty("generatedOutputCapture").GetProperty("attemptedReceipt");

        byte[] projectCapture = ReadPinned(projectPin, "bytes", fullRunDirectory);
        byte[] cscInputs = ReadPinned(cscInputPin, "bytes", fullRunDirectory);
        _ = ReadPinned(cscArgvPin, "bytes", fullRunDirectory);
        byte[] launchBytes = ReadPinned(launchPin, "bytes", fullRunDirectory);
        byte[] launchLogBytes = ReadPinned(launchLogPin, "bytes", fullRunDirectory);
        byte[] buildReceiptBytes = ReadPinned(buildReceiptPin, "bytes", fullRunDirectory);
        byte[] receiptBytes = ReadPinned(outputCapturePin, "bytes", fullRunDirectory);
        byte[] attemptedReceiptBytes = ReadPinned(attemptedOutputCapturePin, "bytes", fullRunDirectory);
        if (!receiptBytes.AsSpan().SequenceEqual(attemptedReceiptBytes))
            throw new InvalidDataException("Persisted receipt differs from the external attempted-receipt copy.");

        using JsonDocument launchDocument = JsonDocument.Parse(launchBytes);
        JsonElement launchObservation = launchDocument.RootElement;
        string cscProcessObservation = Text(launchObservation, "cscProcessObservation");
        if (Text(launchObservation, "status") != "PinnedLaunchObserved" ||
            cscProcessObservation is not ("NotRun" or "DiagnosticOnlyManagedAssemblyLoadsObserved"))
            throw new InvalidDataException("The run's Csc launch observation does not have the expected bounded diagnostic status.");
        if (cscProcessObservation == "DiagnosticOnlyManagedAssemblyLoadsObserved")
        {
            JsonElement loadPin = manifest.GetProperty("cscManagedAssemblyLoadObservation");
            JsonElement joinedLoad = launchObservation.GetProperty("managedAssemblyLoadObservation");
            if (Text(joinedLoad, "path") != Text(loadPin, "path") ||
                Text(joinedLoad, "sha256") != Text(loadPin, "sha256") ||
                joinedLoad.GetProperty("bytes").GetInt64() != loadPin.GetProperty("bytes").GetInt64() ||
                joinedLoad.GetProperty("processId").GetInt32() != loadPin.GetProperty("processId").GetInt32())
                throw new InvalidDataException("The Csc launch observation's managed-load attachment does not match the run manifest.");
        }

        JsonElement[] probeRows = Encoding.UTF8.GetString(launchLogBytes).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line =>
            {
                using JsonDocument row = JsonDocument.Parse(line);
                return row.RootElement.Clone();
            }).ToArray();
        if (probeRows.Length != 3 || Text(probeRows[0], "record") != "launch" ||
            Text(probeRows[1], "record") != "response-snapshot" || Text(probeRows[2], "record") != "result")
            throw new InvalidDataException("Expected exactly ordered HB launch/response/result observation rows.");
        JsonElement launch = probeRows[0];
        JsonElement response = probeRows[1];
        JsonElement result = probeRows[2];
        string[] childArguments = launch.GetProperty("arguments").EnumerateArray()
            .Select(value => value.GetString() ?? throw new InvalidDataException("Null Csc argument in launch observation."))
            .ToArray();
        string childArgvSha = Sha(JsonSerializer.SerializeToUtf8Bytes(childArguments));
        string cscPath = Text(launch, "targetExecutablePath");
        string generatedRoot;
        string captureDirectory;
        using (JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes))
        {
            generatedRoot = Text(receiptDocument.RootElement, "generatedFilesOutRoot");
            captureDirectory = Text(receiptDocument.RootElement, "captureDirectory");
        }

        string receiptSha = Sha(receiptBytes);
        string projectCaptureSha = Text(projectPin, "sha256");
        string projectNodeId = "capture-root:" + projectCaptureSha;
        using (JsonDocument hostReceiptDocument = JsonDocument.Parse(buildReceiptBytes))
        {
            JsonElement hostReceipt = hostReceiptDocument.RootElement;
            JsonElement hostOutputReceipt = hostReceipt.GetProperty("generatedOutputCaptureReceipt");
            if (Text(hostReceipt, "Status") != "CandidateOnly" || Text(hostReceipt, "Execution") != "NotEstablished" ||
                Text(hostReceipt, "Admission") != "NotAdmitted" || hostReceipt.GetProperty("ExitCode").GetInt32() != 0 ||
                !hostReceipt.GetProperty("AppContainerProfileDeleted").GetBoolean() ||
                !hostReceipt.GetProperty("JobClosed").GetBoolean() || !hostReceipt.GetProperty("AclsRestored").GetBoolean() ||
                Text(hostReceipt, "cscInputsManifestSha256") != Text(cscInputPin, "sha256") ||
                Text(hostReceipt, "cscArgvSha256") != Text(cscArgvPin, "sha256") ||
                Text(hostReceipt, "sdkProjectCaptureSha256") != projectCaptureSha ||
                hostReceipt.GetProperty("cscLoadChildPid").GetInt32() != result.GetProperty("childPid").GetInt32() ||
                Text(hostOutputReceipt, "sha256") != receiptSha || Text(hostReceipt, "acceptedZeroOutput") != "NotEstablished" ||
                Text(hostReceipt, "generatorCallbackObservation") != "NotEstablished")
                throw new InvalidDataException("The retained AppContainer build receipt does not bind this Csc child, capture and output receipt.");
        }
        string receiptRelativePath = Text(outputCapturePin, "path");
        CSharpHlsGeneratedOutputCaptureExpectedPinsV1 expected = new(
            runId,
            projectNodeId,
            projectCaptureSha,
            Text(cscInputPin, "sha256"),
            Text(cscArgvPin, "sha256"),
            childArgvSha,
            Text(launch, "targetExecutableSha256"),
            Text(response, "responseSha256"),
            receiptSha,
            receiptBytes.Length,
            launch.GetProperty("probePid").GetInt32(),
            result.GetProperty("childPid").GetInt32(),
            result.GetProperty("childExitCode").GetInt32(),
            cscPath,
            generatedRoot,
            captureDirectory);

        if (!CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV1.TryRead(receiptBytes, expected,
                out CSharpHlsGeneratedOutputCaptureDiagnosticResultV1? verified, out string error) ||
            verified is not { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", AcceptedZeroOutput: "NotEstablished", GeneratedFileCount: 0,
                ScopeDisposition: "ReceiptMatchedExternalPins;PidOnlyNoCreationTime;FilesystemNotReobserved;RunBindingMustBeEstablishedByCaller" })
            throw new InvalidDataException("Fresh-run HB receipt did not verify as diagnostic-only: " + error);

        if (!CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV1.TryRead(receiptBytes,
                expected with { RunId = "other-run" }, out CSharpHlsGeneratedOutputCaptureDiagnosticResultV1? callerContextOnly, out _) ||
            callerContextOnly is not { CallerRunId: "other-run", CallerProjectNodeId: var callerNode,
                AcceptedZeroOutput: "NotEstablished", Admission: "NotAdmitted" } || callerNode != expected.ProjectNodeId)
            throw new InvalidDataException("The reader must expose the run ID as caller context without implying it was carried by HB v1.");
        Refuse(receiptBytes, expected with { CscProcessId = expected.CscProcessId + 1 }, "wrong pinned child PID");
        byte[] changedReceipt = (byte[])receiptBytes.Clone();
        changedReceipt[^2] = changedReceipt[^2] == (byte)' ' ? (byte)'\n' : (byte)' ';
        Refuse(changedReceipt, expected, "receipt bytes changed without updated pin");

        string receiptText = Encoding.UTF8.GetString(receiptBytes);
        byte[] unknownField = Encoding.UTF8.GetBytes(receiptText.Insert(1, "\"unreviewed\":true,"));
        Refuse(unknownField, RePin(expected, unknownField), "unknown property");
        byte[] duplicateProperty = Encoding.UTF8.GetBytes(receiptText.Insert(1, "\"schema\":\"duplicate\","));
        Refuse(duplicateProperty, RePin(expected, duplicateProperty), "duplicate property");
        string captureJson = JsonSerializer.Serialize(captureDirectory.Replace('\\', '/'));
        string nonemptyText = Regex.Replace(receiptText, "\\\"files\\\"\\s*:\\s*\\[\\s*\\]",
            "\"files\":[{\"path\":\"Generated.cs\",\"bytes\":1,\"sha256\":\"" + new string('a', 64) + "\",\"capturedPath\":" + captureJson + "}]",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        byte[] nonempty = Encoding.UTF8.GetBytes(nonemptyText);
        if (nonempty.AsSpan().SequenceEqual(receiptBytes))
            throw new InvalidDataException("Could not apply nonempty-file mutation to fresh HB receipt.");
        Refuse(nonempty, RePin(expected, nonempty), "nonempty generated-output inventory");

        Console.WriteLine($"PASS fresh-run HB generated-output receipt join: run={runId}; manifest={Sha(manifestBytes)}; hostReceipt={Sha(buildReceiptBytes)}; projectNode={projectNodeId}; project={Sha(projectCapture)}; cscInputs={Sha(cscInputs)}; receipt={receiptSha}; child={expected.CscProcessId}; bytes=0; DiagnosticOnly/NotAdmitted; PID-only/filesystem-not-reobserved; acceptedZeroOutput=NotEstablished.");
        return 0;
    }

    private static byte[] ReadPinned(JsonElement pin, string bytesField, string root)
    {
        string relative = Text(pin, "path");
        if (Path.IsPathRooted(relative) || relative.Split(['/', '\\']).Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Run manifest artifact path is unsafe.");
        string path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Run manifest artifact escaped its directory.");
        byte[] bytes = File.ReadAllBytes(path);
        if ((pin.TryGetProperty(bytesField, out JsonElement expectedLength) && bytes.LongLength != expectedLength.GetInt64()) ||
            Sha(bytes) != Text(pin, "sha256"))
            throw new InvalidDataException("Run-manifest artifact pin mismatch: " + relative);
        return bytes;
    }

    private static CSharpHlsGeneratedOutputCaptureExpectedPinsV1 RePin(
        CSharpHlsGeneratedOutputCaptureExpectedPinsV1 source, byte[] bytes) => source with
        { ReceiptSha256 = Sha(bytes), ReceiptByteLength = bytes.Length };

    private static void Refuse(byte[] bytes, CSharpHlsGeneratedOutputCaptureExpectedPinsV1 pins, string label)
    {
        if (CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV1.TryRead(bytes, pins, out _, out _))
            throw new InvalidDataException("Fresh-run generated-output reader accepted " + label + ".");
    }

    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).GetString() ?? throw new InvalidDataException("Missing string: " + property);
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
