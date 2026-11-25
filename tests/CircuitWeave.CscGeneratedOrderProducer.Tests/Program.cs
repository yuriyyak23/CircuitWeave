using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Bridge;

int checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + label);
    checks++;
    Console.WriteLine("PASS: " + label);
}
void Refuse(Action action, string label)
{
    try { action(); }
    catch (InvalidDataException) { Check(true, label); return; }
    throw new InvalidOperationException("Expected refusal: " + label);
}

string workspace = Path.Combine(Path.GetTempPath(), "cw-generated-order-producer-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(workspace, "inputs"));
try
{
    byte[] text = Encoding.UTF8.GetBytes("namespace G;\r\ninternal sealed class A;\r\n");
    byte[] captured = [0xEF, 0xBB, 0xBF, .. text];
    string textSha = Hash(text), capturedSha = Hash(captured);
    File.WriteAllBytes(Path.Combine(workspace, "inputs", "A.g.cs"), captured);
    string log = "parseDiagnostics=0 sourceOperands=1 references=1 analyzers=1 analyzerConfigs=1 additionalFiles=0\r\n" +
        "generatorCount=1 analyzerLoadFailures=0\r\n" +
        "driverDiagnostics=0 generatorResults=1 generatedSources=1\r\n" +
        Row(1, "A.g.cs", textSha, "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", capturedSha,
            @"G\Gen\A.g.cs") + "\r\n" +
        "RESULT generated=1 matchingCapturedBasenamesAndBytes=1 actualPdbPathOrderMatches=0 actualPdbDocuments=1 status=GENERATOR_BYTES_MATCH\r\n";
    byte[] logBytes = Encoding.UTF8.GetBytes(log);
    string logSha = Hash(logBytes);
    CscGeneratedSourceOrderProducerV1.DriverRow[] parsed =
        CscGeneratedSourceOrderProducerV1.ParseDriverLog(logBytes, logSha);
    Check(parsed.Length == 1 && parsed[0].DriverOrdinal == 0 && parsed[0].SyntaxTreePath == @"G\Gen\A.g.cs",
        "strict sample GeneratorDriver log parse");

    var file = new CscClosureProfileV1.FileEntry(7, "node-primary", "generator-source", "generated",
        "generated/G/Gen/A.g.cs", Path.Combine(workspace, "inputs", "A.g.cs"), "inputs/A.g.cs",
        "generated-source", captured.Length, capturedSha);
    var generated = new CscClosureProfileV1.GeneratedEntry("node-primary", 7,
        "generated/G/Gen/A.g.cs", "inputs/A.g.cs", captured.Length, capturedSha);
    var command = new CscClosureProfileV1.Command("node-primary", "primary", workspace, null,
        "0000000000000000000000000000000000000000000000000000000000000000", []);
    var profile = new CscClosureProfileV1.Profile(CscClosureProfileV1.Schema, "candidate-only",
        "0000000000000000000000000000000000000000000000000000000000000000",
        "0000000000000000000000000000000000000000000000000000000000000000",
        "0000000000000000000000000000000000000000000000000000000000000000",
        "0000000000000000000000000000000000000000000000000000000000000000",
        [command], [file], [generated], [],
        new("NotEstablished", "NotEstablished", "NotAdmitted"));
    CscGeneratedSourceOrderV1.Row[] bound = CscGeneratedSourceOrderProducerV1.BindRows(workspace, profile, parsed);
    Check(bound.Length == 1 && bound[0].CoreRowOrdinal == 7 && bound[0].CapturedSha256 == capturedSha &&
        bound[0].Utf8BomBytes == 3 && bound[0].PdbOrderMatched,
        "driver row binds to current profile row and captured BOM bytes");
    Check(CscGeneratedSourceOrderV1.NormalizeObservedPath(@"\\?\c:\obj\generated\A.g.cs") ==
        "C:/obj/generated/A.g.cs", "extended DOS-volume PDB path normalizes to the captured drive path");
    Refuse(() => CscGeneratedSourceOrderV1.NormalizeObservedPath(@"\\?\UNC\server\share\A.g.cs"),
        "extended UNC PDB path refused");
    Refuse(() => CscGeneratedSourceOrderV1.NormalizeObservedPath(@"\\.\C:\obj\A.g.cs"),
        "device namespace PDB path refused");
    Refuse(() => CscGeneratedSourceOrderV1.NormalizeObservedPath(@"\??\C:\obj\A.g.cs"),
        "NT object-manager device path refused");
    Refuse(() => CscGeneratedSourceOrderV1.NormalizeObservedPath(@"\\server\share\A.g.cs"),
        "UNC PDB path refused");
    Refuse(() => CscGeneratedSourceOrderV1.NormalizeObservedPath(@"\\?\Volume{abc}\A.g.cs"),
        "non-DOS volume namespace PDB path refused");
    Refuse(() => CscGeneratedSourceOrderV1.NormalizeObservedPath("//?/C"),
        "malformed extended path refused");

    Refuse(() => CscGeneratedSourceOrderProducerV1.ParseDriverLog(logBytes, Wrong(logSha)),
        "stale external driver-log pin rejected");
    byte[] alteredChecksum = Encoding.UTF8.GetBytes(log.Replace("a1b2c3d4e5f60718293a4b5c6d7e8f9012345678",
        "b1b2c3d4e5f60718293a4b5c6d7e8f9012345678", StringComparison.Ordinal));
    Refuse(() => CscGeneratedSourceOrderProducerV1.ParseDriverLog(alteredChecksum, logSha),
        "altered SourceText checksum rejected by external log pin");

    RefuseLog(log.Replace("parseDiagnostics=0", "parseDiagnostics=1", StringComparison.Ordinal),
        "nonzero parse diagnostics rejected");
    RefuseLog(log.Replace("analyzerLoadFailures=0", "analyzerLoadFailures=1", StringComparison.Ordinal),
        "analyzer load failures rejected");
    RefuseLog(log.Replace("driverDiagnostics=0", "driverDiagnostics=1", StringComparison.Ordinal),
        "nonzero generator diagnostics rejected");
    RefuseLog(log.Replace("generatorResults=1", "generatorResults=2", StringComparison.Ordinal),
        "generator result count mismatch rejected");
    RefuseLog(log.Replace("parseDiagnostics=0 sourceOperands=1 references=1 analyzers=1 analyzerConfigs=1 additionalFiles=0\r\n", string.Empty, StringComparison.Ordinal),
        "missing parse diagnostics summary rejected");

    Refuse(() => CscGeneratedSourceOrderProducerV1.BindRows(workspace, profile,
        [parsed[0] with { CapturedSha256 = Wrong(capturedSha) }]), "altered captured hash rejected");
    Refuse(() => CscGeneratedSourceOrderProducerV1.BindRows(workspace, profile,
        [parsed[0] with { SourceTextSha256 = Wrong(textSha) }]), "altered generated text hash rejected");

    string duplicate = Row(1, "A.g.cs", textSha, "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", capturedSha,
        @"G\Gen\A.g.cs") + "\n" +
        Row(1, "A.g.cs", textSha, "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", capturedSha,
            @"G\Gen\A.g.cs") + "\n" + Summary(2);
    Refuse(() => CscGeneratedSourceOrderProducerV1.ParseDriverLog(Encoding.UTF8.GetBytes(duplicate), Hash(Encoding.UTF8.GetBytes(duplicate))),
        "duplicate or non-increasing ordinal refused");

    string missing = Summary(1);
    Refuse(() => CscGeneratedSourceOrderProducerV1.ParseDriverLog(Encoding.UTF8.GetBytes(missing), Hash(Encoding.UTF8.GetBytes(missing))),
        "missing row refused");

    string extra = log.Replace(Summary(1), Row(2, "B.g.cs", textSha,
        "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", capturedSha, @"G\Gen\B.g.cs") + "\n" + Summary(1), StringComparison.Ordinal);
    Refuse(() => CscGeneratedSourceOrderProducerV1.ParseDriverLog(Encoding.UTF8.GetBytes(extra), Hash(Encoding.UTF8.GetBytes(extra))),
        "extra row refused by summary cardinality");

    if (args.Length > 0)
    {
        if (args.Length != 12 || args[0] != "--actual")
            throw new ArgumentException("Expected --actual workspace profile profileSha coreIndex coreIndexSha coreClosureSha driverLog driverLogSha pdb pdbSha outputPath.");
        byte[] profileBytes = File.ReadAllBytes(args[2]);
        byte[] indexBytes = File.ReadAllBytes(args[4]);
        byte[] driverLogBytes = File.ReadAllBytes(args[7]);
        byte[] pdbBytes = File.ReadAllBytes(args[9]);
        CscGeneratedSourceOrderProducerV1.Produced produced = CscGeneratedSourceOrderProducerV1.CreateCandidate(
            args[1], profileBytes, args[3], indexBytes, args[5], args[6],
            driverLogBytes, args[8], pdbBytes, args[10]);
        Refuse(() => CscGeneratedSourceOrderProducerV1.CreateCandidate(args[1], profileBytes, args[3],
            indexBytes, Wrong(args[5]), args[6], driverLogBytes, args[8], pdbBytes, args[10]),
            "stale external Core-index pin rejected");
        Refuse(() => CscGeneratedSourceOrderProducerV1.CreateCandidate(args[1], profileBytes, args[3],
            indexBytes, args[5], Wrong(args[6]), driverLogBytes, args[8], pdbBytes, args[10]),
            "stale external Core-closure pin rejected");
        Refuse(() => CscGeneratedSourceOrderProducerV1.CreateCandidate(args[1], profileBytes, args[3],
            indexBytes, args[5], args[6], driverLogBytes, Wrong(args[8]), pdbBytes, args[10]),
            "stale external driver-log pin rejected during production");
        Refuse(() => CscGeneratedSourceOrderProducerV1.CreateCandidate(args[1], profileBytes, args[3],
            indexBytes, args[5], args[6], driverLogBytes, args[8], pdbBytes, Wrong(args[10])),
            "stale external PDB pin rejected during production");
        string outputPath = Path.GetFullPath(args[11]);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.WriteAllBytes(outputPath, produced.ManifestBytes);
        Console.WriteLine($"ACTUAL CANDIDATE manifest={outputPath} sha256={produced.ManifestSha256} generated={produced.Audit.GeneratedSources} pdb={produced.Audit.PdbGeneratedDocuments} admission={produced.Audit.Admission}");
    }

    Console.WriteLine($"CSC GENERATED ORDER PRODUCER PASS checks={checks} authority=CandidateOnly/NotAdmitted");

    void RefuseLog(string candidate, string label)
    {
        byte[] candidateBytes = Encoding.UTF8.GetBytes(candidate);
        Refuse(() => CscGeneratedSourceOrderProducerV1.ParseDriverLog(candidateBytes, Hash(candidateBytes)), label);
    }
}
finally
{
    Directory.Delete(workspace, recursive: true);
}

static string Row(int ordinal, string hint, string textSha, string checksum, string capturedSha, string syntaxPath) =>
    $"GEN-ROW {ordinal:D3} hint={hint} generator=Microsoft.CodeAnalysis.IncrementalGeneratorWrapper textSha={textSha} checksum={checksum} capturedSha={capturedSha} bytesEqual=True orderAtActualPdb=False syntaxPath={syntaxPath}";
static string Summary(int count) =>
    $"RESULT generated={count} matchingCapturedBasenamesAndBytes={count} actualPdbPathOrderMatches=0 actualPdbDocuments={count} status=GENERATOR_BYTES_MATCH";
static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static string Wrong(string hash) => (hash[0] == '0' ? "1" : "0") + hash[1..];
