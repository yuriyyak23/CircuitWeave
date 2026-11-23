using CircuitWeave.Frontend.Roslyn.Bridge;
using System.Reflection;

if (args.Length is < 3 or > 4)
{
    Console.Error.WriteLine("usage: <capture-directory> <expected-index-sha256> <expected-capture-root-sha256> [staged-output-directory]");
    return 2;
}

var result = HardwareBridgeCscCaptureImporterV2.Import(args[0], "index.json", args[1], args[2]);
if (result.Status != "UnqualifiedByteInventory" || result.Admission != "NotAdmitted" ||
    result.Commands != 5 || result.Inputs != 2218 || result.Chunks != 2241 ||
    result.ArgvBoundInputs != 2153 || result.InputBytes != 86_594_404 ||
    result.Inventory.Count(x => x.Kind == "csc-source") != 1191 ||
    result.Inventory.Count(x => x.Kind == "reference") != 887 ||
    result.Inventory.Count(x => x.Kind == "analyzer") != 50 ||
    result.Inventory.Count(x => x.Kind == "analyzer-config") != 10 ||
    result.Inventory.Count(x => x.Kind == "embedded") != 15 ||
    result.Inventory.Count(x => x.Kind == "generator-source") != 50 ||
    result.IndexSha256 != args[1] || result.CaptureRootSha256 != args[2])
    throw new InvalidOperationException("Current Golden capture inventory differs from expected pinned facts.");

Refuse("0".PadLeft(64, '0'), args[2], "wrong index pin");
Refuse(args[1], "0".PadLeft(64, '0'), "wrong capture root pin");
RefuseAlteredSchema();
RefuseAlteredChunk();
RefuseCrosswalkMismatch();
VerifyRawToStagedHandoff();
Console.WriteLine($"CORE Csc CAPTURE IMPORT + STAGED SOURCE PASS checks=13 commands={result.Commands} rows={result.Inputs} argvBoundInputs={result.ArgvBoundInputs} chunks={result.Chunks} bytes={result.InputBytes} status={result.Status} admission={result.Admission}");
return 0;

void Refuse(string indexPin, string rootPin, string name)
{
    try
    {
        HardwareBridgeCscCaptureImporterV2.Import(args[0], "index.json", indexPin, rootPin);
    }
    catch (InvalidDataException)
    {
        return;
    }
    throw new InvalidOperationException("Expected refusal: " + name);
}

void RefuseAlteredSchema()
{
    string scratch = CreateScratch();
    try
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(args[0], "index.json"));
        string json = System.Text.Encoding.UTF8.GetString(bytes);
        const string schema = "hybridcpu.hardwarebridge.csc-closure-index/v2";
        if (!json.Contains(schema, StringComparison.Ordinal)) throw new InvalidOperationException("Pinned fixture schema missing.");
        bytes = System.Text.Encoding.UTF8.GetBytes(json.Replace(schema,
            "hybridcpu.hardwarebridge.csc-closure-index/x2", StringComparison.Ordinal));
        string indexPath = Path.Combine(scratch, "index.json");
        File.WriteAllBytes(indexPath, bytes);
        string alteredIndexSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        try
        {
            HardwareBridgeCscCaptureImporterV2.Import(scratch, "index.json", alteredIndexSha, args[2]);
        }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected refusal: altered schema");
    }
    finally { RemoveScratch(scratch); }
}

void RefuseAlteredChunk()
{
    string scratch = CreateScratch();
    try
    {
        File.Copy(Path.Combine(args[0], "index.json"), Path.Combine(scratch, "index.json"));
        string chunkPath = Path.Combine(scratch, "chunk-00000000.bin");
        File.Copy(Path.Combine(args[0], "chunk-00000000.bin"), chunkPath);
        using (var stream = new FileStream(chunkPath, FileMode.Append, FileAccess.Write, FileShare.None))
            stream.WriteByte(0x5a);
        try
        {
            HardwareBridgeCscCaptureImporterV2.Import(scratch, "index.json", args[1], args[2]);
        }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected refusal: altered chunk bytes");
    }
    finally { RemoveScratch(scratch); }
}

void RefuseCrosswalkMismatch()
{
    var inputs = new[]
    {
        new HardwareBridgeCscCaptureImporterV2.Input("sources/a.cs", "csc-source", "node",
            "C:\\workspace\\src\\a.cs", "primary", 1, new string('a', 64))
    };
    var commands = new Dictionary<string, (string WorkingDirectory, string[] Argv)>
    {
        ["node"] = ("C:\\workspace", ["C:\\workspace\\src\\wrong.cs"])
    };
    MethodInfo method = typeof(HardwareBridgeCscCaptureImporterV2).GetMethod(
        "VerifyArgvInputCrosswalk", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Crosswalk verifier method missing.");
    try
    {
        _ = method.Invoke(null, [inputs, commands, CancellationToken.None]);
    }
    catch (TargetInvocationException error) when (error.InnerException is InvalidDataException)
    {
        return;
    }
    throw new InvalidOperationException("Expected refusal: argv row path mismatch");
}

void VerifyRawToStagedHandoff()
{
    string scratch = CreateScratch();
    try
    {
        string output = args.Length == 4 ? Path.GetFullPath(args[3]) : Path.Combine(scratch, "staged-v2");
        // Candidate-only Release selector from the pinned Golden scalar audit. This is
        // a transport fixture selector, not owner-approved Processor scope.
        var candidateRoots = new[]
        {
            new BridgeRootSelection("YAKSys_Hybrid_CPU.Core.ScalarAluOps", "AddWord",
                100669492, Array.Empty<string>(), Array.Empty<string>())
        };
        HardwareBridgeRawCaptureStagerV2.Result staged = HardwareBridgeRawCaptureStagerV2.Stage(
            args[0], "index.json", args[1], args[2], output, candidateRoots);
        if (staged.Status != "CandidateOnly" || staged.Admission != "NotAdmitted" ||
            staged.Inputs != result.Inputs || staged.InputBytes != result.InputBytes ||
            staged.CoreImportStatus != "Candidate" ||
            staged.CscClosureProfileStatus != "CandidateOnly" ||
            staged.RawIndexSha256 != args[1] || staged.RawCaptureRootSha256 != args[2])
            throw new InvalidOperationException("Raw-to-staged transport changed source evidence or promoted admission.");
        Console.WriteLine($"STAGED V2 CandidateOnly admission=NotAdmitted index={staged.StagedIndexSha256} closure={staged.StagedClosureSha256} map={staged.TransportMapSha256} cscProfile={staged.CscClosureProfileSha256} inputs={staged.Inputs} bytes={staged.InputBytes} workspace={staged.PublishedWorkspace}");

        byte[] index = File.ReadAllBytes(Path.Combine(output, "index.json"));
        BridgeV2IndexResult core = BridgeSegmentIndexImporterV2.Import(new(
            index, output, staged.StagedClosureSha256.ToUpperInvariant(),
            staged.StagedIndexSha256.ToUpperInvariant()));
        if (core.State != BridgeImportState.Candidate || core.Inputs?.Count != result.Inputs ||
            core.Roots?.Count != candidateRoots.Length ||
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(Path.Combine(output, "transport-map.json")))).ToLowerInvariant() != staged.TransportMapSha256 ||
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(Path.Combine(output, "csc-closure-profile.json")))).ToLowerInvariant() != staged.CscClosureProfileSha256)
            throw new InvalidOperationException("Core staged V2 independent import or transport crosswalk verification failed.");
        var stagedInputs = core.Inputs?.ToArray() ??
            throw new InvalidOperationException("Core V2 importer returned no staged inputs.");
        int stagedCscSources = stagedInputs.Count(x => x.Role == "source");
        int stagedGeneratedSources = stagedInputs.Count(x => x.Role == "generated-source");
        if (stagedCscSources != result.Inventory.Count(x => x.Kind == "csc-source") ||
            stagedGeneratedSources != result.Inventory.Count(x => x.Kind == "generator-source") ||
            stagedGeneratedSources != 50)
            throw new InvalidOperationException("Staged Core roles conflate Csc source operands with GeneratorDriver outputs.");
        BridgeV2StagedImportRequest request = new(output, "index.json",
            new(staged.StagedIndexSha256.ToUpperInvariant(), staged.StagedClosureSha256.ToUpperInvariant(), candidateRoots));
        BridgeV2IndexResult stagedSource = BridgeV2StagedSourceImporter.Import(request);
        if (stagedSource.State != BridgeImportState.Candidate || stagedSource.Inputs?.Count != result.Inputs ||
            stagedSource.Roots?.Count != candidateRoots.Length)
            throw new InvalidOperationException("Core staged-source wrapper rejected the independently converted package.");
        BridgeRootSelection[] wrongRoots =
        [candidateRoots[0] with { MethodName = "OwnerApprovalRequired" }];
        BridgeV2IndexResult wrongRoot = BridgeV2StagedSourceImporter.Import(request with
        { ReviewedPins = request.ReviewedPins with { ExpectedRoots = wrongRoots } });
        if (wrongRoot.State != BridgeImportState.Rejected || wrongRoot.Diagnostic.Code != "CWINT03_V2_ROOT_PIN")
            throw new InvalidOperationException("Core staged-source wrapper did not refuse a mismatched external root pin.");
        byte[] profileBytes = File.ReadAllBytes(Path.Combine(output, "csc-closure-profile.json"));
        try
        {
            _ = CscClosureProfileV1.Audit(output, profileBytes, new string('0', 64), index,
                staged.StagedIndexSha256, staged.StagedClosureSha256);
        }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Core Csc closure-profile auditor did not refuse a wrong independent profile pin.");
    }
    finally { RemoveScratch(scratch); }
}

string CreateScratch()
{
    string path = Path.Combine(Path.GetTempPath(), "cw-csc-capture-import-test-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(path);
    return path;
}

void RemoveScratch(string path)
{
    string full = Path.GetFullPath(path);
    string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!full.StartsWith(temp, StringComparison.OrdinalIgnoreCase) ||
        !Path.GetFileName(full).StartsWith("cw-csc-capture-import-test-", StringComparison.Ordinal))
        throw new InvalidOperationException("Refusing to remove unowned test scratch path.");
    Directory.Delete(full, recursive: true);
}
