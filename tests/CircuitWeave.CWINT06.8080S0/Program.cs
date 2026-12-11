using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static bool MatchesPinnedToolchain(JsonElement toolchain, string sdkVersion,
    string languageVersion, string roslynVersion) =>
    toolchain.GetProperty("SdkVersion").GetString() == sdkVersion &&
    toolchain.GetProperty("LanguageVersion").GetString() == languageVersion &&
    toolchain.GetProperty("HardwareLanguageProfile").GetString() == "hwp-scalar-v1" &&
    toolchain.GetProperty("BackendId").GetString() == "circt" &&
    toolchain.GetProperty("RoslynVersion").GetString() == roslynVersion &&
    toolchain.GetProperty("CirctVersion").ValueKind == JsonValueKind.Null;

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static void RequireNoReparsePath(string path, string role)
{
    string full = Path.GetFullPath(path);
    string root = Path.GetPathRoot(full) ?? throw new InvalidDataException("path has no volume root: " + role);
    string current = root;
    foreach (string segment in full[root.Length..].Split(
        [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
    {
        current = Path.Combine(current, segment);
        Require((File.GetAttributes(current) & FileAttributes.ReparsePoint) == 0,
            "reparse path component: " + role);
    }
}

static CSharpCompilation Compile(PinnedRoslynCandidateInputs input) =>
    (CSharpCompilation)typeof(PinnedRoslynCandidateInputs).GetMethod("Compile",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(input, [CancellationToken.None])!;

string? materializePath = null;
string? selectedRunPath = null;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--materialize-candidate-hwir")
    {
        Require(materializePath is null && i + 1 < args.Length,
            "--materialize-candidate-hwir requires exactly one output path");
        materializePath = args[++i];
        Require(!string.IsNullOrWhiteSpace(materializePath), "materialization output path is empty");
    }
    else
    {
        Require(selectedRunPath is null, "specify at most one retained run directory");
        selectedRunPath = args[i];
    }
}

Require(selectedRunPath is not null,
    "an explicit retained run directory is required; historical runs must be selected by path");
string runRoot = Path.GetFullPath(selectedRunPath!);
RequireNoReparsePath(runRoot, "run artifact root");
string runRootPrefix = runRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
bool IsOutsideRunRoot(string path)
{
    string full = Path.GetFullPath(path);
    return !full.Equals(runRoot, StringComparison.OrdinalIgnoreCase) &&
        !full.StartsWith(runRootPrefix, StringComparison.OrdinalIgnoreCase);
}
void MaterializeCandidateBytes(byte[] bytes, string outputPath)
{
    string full = Path.GetFullPath(outputPath);
    Require(IsOutsideRunRoot(full), "candidate HWIR output must be outside the selected run root");
    RequireNoReparsePath(Path.GetDirectoryName(full)!, "candidate HWIR output parent");
    Require(!File.Exists(full) && !Directory.Exists(full), "candidate HWIR output already exists");
    string temp = Path.Combine(Path.GetDirectoryName(full)!, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
    try
    {
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                   4096, FileOptions.WriteThrough))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        Require(!File.Exists(full) && !Directory.Exists(full), "candidate HWIR output appeared before atomic publication");
        File.Move(temp, full, overwrite: false);
    }
    finally
    {
        if (File.Exists(temp)) File.Delete(temp);
    }
}
void MaterializeCandidateSidecar(byte[] bytes, string outputPath)
{
    string full = Path.GetFullPath(outputPath);
    Require(IsOutsideRunRoot(full), "candidate HWIR sidecar must be outside the selected run root");
    RequireNoReparsePath(Path.GetDirectoryName(full)!, "candidate HWIR sidecar parent");
    Require(!File.Exists(full) && !Directory.Exists(full), "candidate HWIR sidecar already exists");
    string temp = Path.Combine(Path.GetDirectoryName(full)!, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
    try
    {
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                   4096, FileOptions.WriteThrough))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        Require(!File.Exists(full) && !Directory.Exists(full), "candidate HWIR sidecar appeared before atomic publication");
        File.Move(temp, full, overwrite: false);
    }
    finally
    {
        if (File.Exists(temp)) File.Delete(temp);
    }
}
byte[] ReadRunArtifact(string relativePath)
{
    string[] segments = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.None);
    Require(relativePath.Length is > 0 and <= 4096 && segments.Length > 0 &&
        segments.All(segment => segment.Length > 0 && segment is not ("." or "..") &&
            !segment.Contains(':') && !segment.Any(char.IsControl) &&
            segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0),
        "unsafe run artifact relative path: " + relativePath);
    string path = Path.GetFullPath(Path.Combine(runRoot, Path.Combine(segments)));
    Require(path.StartsWith(runRootPrefix, StringComparison.OrdinalIgnoreCase),
        "run artifact escaped its root: " + relativePath);
    RequireNoReparsePath(path, relativePath);
    return File.ReadAllBytes(path);
}
string runId = Path.GetFileName(runRoot);
byte[] manifestBytes = ReadRunArtifact("run-manifest.json");
using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
JsonElement manifest = manifestDoc.RootElement;
Require(manifest.GetProperty("runId").GetString() == runId, "run manifest ID does not match the selected directory");
Require(manifest.GetProperty("candidateHandoff").GetProperty("status").GetString() == "CandidateOnly" &&
        manifest.GetProperty("candidateHandoff").GetProperty("sourceRevision").GetString() == "NotEstablished",
    "candidate provenance must remain explicit");
JsonElement sdkCapturePin = manifest.GetProperty("sdkProjectCapture");
string sdkCapturePath = sdkCapturePin.GetProperty("path").GetString()!;
byte[] sdkCaptureBytes = ReadRunArtifact(sdkCapturePath);
Require(sdkCapturePath == "sdk-project-capture.json" &&
        sdkCaptureBytes.Length == sdkCapturePin.GetProperty("bytes").GetInt32() &&
        Sha(sdkCaptureBytes) == sdkCapturePin.GetProperty("sha256").GetString(),
    "SDK project capture differs from its exact run-manifest pin");
using JsonDocument sdkCaptureDoc = JsonDocument.Parse(sdkCaptureBytes);
Require(sdkCaptureDoc.RootElement.GetProperty("schemaVersion").GetString() ==
            "circuitweave.csharp-hls-sdk-project-capture/v7" &&
        sdkCaptureDoc.RootElement.GetProperty("status").GetString() == "CapturedSdkEvaluatedCompileItems",
    "SDK project capture does not have the expected captured v7 contract");
string sdkVersion = sdkCaptureDoc.RootElement.GetProperty("sdkVersion").GetString() ?? "";
Require(sdkVersion.Length is > 0 and <= 64 &&
        sdkVersion.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+'),
    "SDK version in the exact project capture is malformed");
byte[] receiptBytes = ReadRunArtifact("8080-build-receipt.json");
Require(Sha(receiptBytes) == manifest.GetProperty("buildReceipt").GetProperty("sha256").GetString(),
    "build receipt hash differs from the run manifest");
using (JsonDocument receipt = JsonDocument.Parse(receiptBytes))
    Require(receipt.RootElement.GetProperty("Status").GetString() == "CandidateOnly" &&
            receipt.RootElement.GetProperty("ExitCode").GetInt32() == 0 &&
            receipt.RootElement.GetProperty("cscInputsManifestSha256").GetString() ==
                manifest.GetProperty("cscInputs").GetProperty("sha256").GetString(),
        "build receipt does not bind successful build to this Csc input capture");
byte[] roslynResultBytes = ReadRunArtifact("roslyn-result.json");
JsonElement manifestRoslyn = manifest.GetProperty("roslynResult");
Require(manifestRoslyn.GetProperty("path").GetString() == "roslyn-result.json" &&
        Sha(roslynResultBytes) == manifestRoslyn.GetProperty("sha256").GetString(),
    "Roslyn result hash differs from the run manifest");
byte[]? roslynRequestBytes = null;
if (manifest.TryGetProperty("roslynRequest", out JsonElement manifestRequest) &&
    manifestRequest.ValueKind != JsonValueKind.Null)
{
    string requestPath = manifestRequest.GetProperty("path").GetString()!;
    roslynRequestBytes = ReadRunArtifact(requestPath);
    Require(requestPath == "roslyn-request.json" &&
            roslynRequestBytes.Length == manifestRequest.GetProperty("bytes").GetInt32() &&
            Sha(roslynRequestBytes) == manifestRequest.GetProperty("sha256").GetString(),
        "Roslyn request bytes differ from their run-manifest pin");
}
else if (File.Exists(Path.Combine(runRoot, "roslyn-request.json")))
{
    roslynRequestBytes = ReadRunArtifact("roslyn-request.json");
}
string selectedMethodSignature;
using (JsonDocument result = JsonDocument.Parse(roslynResultBytes))
{
    JsonElement resultRoot = result.RootElement;
    selectedMethodSignature = resultRoot.GetProperty("prototypeBinding").GetProperty("MethodSignature").GetString()!;
    Require(resultRoot.GetProperty("candidateStatus").GetString() == "CandidateOnly" &&
            (selectedMethodSignature is "GetLow(System.UInt16):System.Byte" or "GetValue(System.Byte,System.Byte):System.UInt16") &&
            resultRoot.GetProperty("cscInputsManifestSha256").GetString() ==
                manifest.GetProperty("cscInputs").GetProperty("sha256").GetString(),
        "same-run GetLow/GetValue Roslyn result or compiler-input binding is invalid");
}
using JsonDocument buildReceipt = JsonDocument.Parse(receiptBytes);
byte[] builtAssemblyBytes = ReadRunArtifact("emu8080.Core.dll");
Require(builtAssemblyBytes.Length == buildReceipt.RootElement.GetProperty("assemblyBytes").GetInt32() &&
        Sha(builtAssemblyBytes) == buildReceipt.RootElement.GetProperty("assemblySha256").GetString(),
    "isolated build assembly differs from its receipt pin");
Assembly builtAssembly = Assembly.Load(builtAssemblyBytes);

byte[] captureBytes = ReadRunArtifact("csc-inputs/csc-input-capture.json");
string captureSha = Sha(captureBytes);
Require(captureSha == manifest.GetProperty("cscInputs").GetProperty("sha256").GetString(),
    "Csc input capture hash differs from the run manifest");
using JsonDocument captureDoc = JsonDocument.Parse(captureBytes);
JsonElement capture = captureDoc.RootElement;
Require(capture.GetProperty("configuration").GetString() == "Release" &&
        capture.GetProperty("targetFramework").GetString() == "net11.0" &&
        capture.GetProperty("languageVersion").GetString() == "15.0" &&
        capture.GetProperty("outputType").GetString() == "Library",
    "unexpected 8080 Csc profile");

static List<(string Path, byte[] Bytes, string Sha256)> ReadRows(JsonElement rows, string artifactRoot)
{
    var result = new List<(string, byte[], string)>();
    string root = Path.GetFullPath(artifactRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    RequireNoReparsePath(root, "Csc input artifact root");
    foreach (JsonElement row in rows.EnumerateArray())
    {
        string path = row.GetProperty("Path").GetString()!;
        int length = row.GetProperty("bytes").GetInt32();
        string expected = row.GetProperty("Sha256").GetString()!;
        string[] segments = path.Replace('\\', '/').Split('/', StringSplitOptions.None);
        Require(path.Length is > 0 and <= 4096 && !Path.IsPathRooted(path) &&
            length > 0 && segments.Length > 0 && segments.All(segment => segment.Length > 0 &&
                segment is not ("." or "..") && !segment.Contains(':') && !segment.Any(char.IsControl) &&
                segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0),
            "input row has an unsafe relative path or byte length");
        string file = Path.GetFullPath(Path.Combine(root, Path.Combine(segments)));
        string prefix = root + Path.DirectorySeparatorChar;
        Require(file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "input path escaped run artifact root");
        RequireNoReparsePath(file, "captured Csc input: " + path);
        byte[] bytes = File.ReadAllBytes(file);
        Require(bytes.Length == length && Sha(bytes) == expected, "captured Csc input pin mismatch: " + path);
        result.Add((path, bytes, expected));
    }
    return result;
}

string runDirectory = Path.GetFullPath(runRoot);
string cscInputRoot = Path.Combine(runDirectory, "csc-inputs");
var sourceRows = ReadRows(capture.GetProperty("sourceInputs"), cscInputRoot);
var referenceRows = ReadRows(capture.GetProperty("metadataReferences"), cscInputRoot);
byte[] handoffBytes = ReadRunArtifact("candidate-handoff.json");
string handoffSha = Sha(handoffBytes);
JsonElement manifestHandoff = manifest.GetProperty("candidateHandoff");
Require(handoffBytes.Length == manifestHandoff.GetProperty("bytes").GetInt32() &&
        handoffSha == manifestHandoff.GetProperty("sha256").GetString(),
    "candidate handoff differs from its run-manifest byte pin");
var parsedHandoff = PrototypeCandidateHandoffV2Codec.Deserialize(handoffBytes);
using JsonDocument handoffResultDoc = JsonDocument.Parse(roslynResultBytes);
JsonElement handoffResult = handoffResultDoc.RootElement;
JsonElement handoffResultRef = handoffResult.GetProperty("candidateHandoff");
JsonElement prototypeBinding = handoffResult.GetProperty("prototypeBinding");
string currentUtilsSha = sourceRows.Single(row => row.Path == parsedHandoff.Binding.SourcePath).Sha256;
bool HandoffJoinMatches(string expectedRequestSha, byte[]? expectedRequestBytes) =>
    handoffResultRef.GetProperty("path").GetString() == "candidate-handoff.json" &&
    handoffResultRef.GetProperty("bytes").GetInt32() == handoffBytes.Length &&
    handoffResultRef.GetProperty("sha256").GetString() == handoffSha &&
    handoffResultRef.GetProperty("status").GetString() == "CandidateOnly" &&
    handoffResultRef.GetProperty("canonicalHwirStatus").GetString() == "NotRun" &&
    handoffResultRef.GetProperty("sourceRevision").GetString() == "NotEstablished" &&
    parsedHandoff.Candidate.CandidateDesignDigest == handoffResult.GetProperty("candidateDesignDigest").GetString() &&
    parsedHandoff.Binding.CandidateDesignDigest == handoffResult.GetProperty("candidateDesignDigest").GetString() &&
    parsedHandoff.Binding.RequestSha256 == expectedRequestSha &&
    (expectedRequestBytes is null || Sha(expectedRequestBytes) == expectedRequestSha) &&
    parsedHandoff.Binding.SourceSnapshotSha256 == prototypeBinding.GetProperty("SourceSnapshotSha256").GetString() &&
    parsedHandoff.Binding.SourceFileSha256 == currentUtilsSha &&
    parsedHandoff.Binding.SelectedSymbolSha256 == prototypeBinding.GetProperty("SelectedSymbolSha256").GetString() &&
    parsedHandoff.Binding.RoslynSymbolSha256 == prototypeBinding.GetProperty("RoslynSymbolSha256").GetString() &&
    parsedHandoff.Binding.SourcePath == sourceRows.Single(row => row.Path == parsedHandoff.Binding.SourcePath).Path &&
    parsedHandoff.Binding.DeclaringType == "emu8080.Core.Utils" &&
    parsedHandoff.Binding.MethodSignature == selectedMethodSignature &&
    parsedHandoff.Binding.SourceRevision == "NotEstablished" &&
    parsedHandoff.Binding.CanonicalHwirStatus == "NotRun";
string resultRequestSha = handoffResult.GetProperty("requestSha256").GetString()!;
Require(HandoffJoinMatches(resultRequestSha, roslynRequestBytes),
    "candidate handoff does not join to this run's request, exact source bytes, owned symbol, and non-promotable status");
if (roslynRequestBytes is not null)
{
    byte[] mutatedRequestBytes = (byte[])roslynRequestBytes.Clone();
    mutatedRequestBytes[0] ^= 1;
    Require(!HandoffJoinMatches(resultRequestSha, mutatedRequestBytes),
        "mutated request artifact bytes were not rejected by the same-run join");
}
Require(!HandoffJoinMatches(new string('0', 64), roslynRequestBytes),
    "candidate handoff with a mutated request SHA was not rejected by the same-run join");

// Optional materialization preserves the exact inner v0.1 encoding while retaining
// CandidateOnly status. This is intentionally not strict canonical-HWIR admission.
byte[] expectedCandidatePayloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(
    PrototypeCandidatePayloadV1Codec.Create(parsedHandoff.Candidate));
byte[] nestedCandidatePayloadBytes = Convert.FromBase64String(parsedHandoff.Handoff.CandidatePayloadBase64);
Require(expectedCandidatePayloadBytes.AsSpan().SequenceEqual(nestedCandidatePayloadBytes),
    "nested CandidatePayloadV1 bytes do not reproduce from the run-pinned candidate");
var decodedCandidatePayload = PrototypeCandidatePayloadV1Codec.Deserialize(nestedCandidatePayloadBytes);
byte[] innerHwirBytes = Convert.FromBase64String(decodedCandidatePayload.Artifact.PayloadBase64);
Require(innerHwirBytes.Length > 0 && innerHwirBytes.Length <= 8 * 1024 * 1024 &&
        Sha(innerHwirBytes) == decodedCandidatePayload.Artifact.PayloadSha256,
    "candidate inner HWIR byte length or raw SHA-256 differs from its payload pin");
HwDesign decodedCandidateDesign = new CanonicalHwirSerializer().Deserialize(innerHwirBytes);
HwPrototypeValidationResult revalidatedPrototype = new FailClosedHardwareIrValidator()
    .ValidatePrototypeCandidate(decodedCandidateDesign);
HwPrototypeValidatedDesign revalidatedCandidate = revalidatedPrototype.Validated ??
    throw new InvalidOperationException("decoded candidate HWIR failed Prototype semantic revalidation");
Require(revalidatedPrototype.Accepted && revalidatedCandidate.Status == "CandidateOnly" &&
        revalidatedCandidate.CandidateDesignDigest == parsedHandoff.Candidate.CandidateDesignDigest &&
        revalidatedCandidate.ProvenanceGaps.SequenceEqual(parsedHandoff.Candidate.ProvenanceGaps, StringComparer.Ordinal),
    "decoded candidate HWIR failed Prototype semantic revalidation or identity binding");
string canonicalDigest = new CanonicalHwirSerializer().ComputeSha256(decodedCandidateDesign);
string expectedCandidateDigest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
    "CircuitWeave/HWIR/prototype-candidate/v1\n" + canonicalDigest)));
Require(expectedCandidateDigest == revalidatedCandidate.CandidateDesignDigest &&
        canonicalDigest != Sha(innerHwirBytes) && revalidatedCandidate.CandidateDesignDigest != Sha(innerHwirBytes),
    "domain-separated canonical/candidate digests must match their distinct formulas and differ from raw byte SHA");
HwValidationResult strictResult = new FailClosedHardwareIrValidator().Validate(decodedCandidateDesign);
Require(!strictResult.Accepted && strictResult.Validated is null &&
        strictResult.Diagnostics.Any(d => d.Code == "HWI0301"),
    "Prototype candidate unexpectedly passed strict provenance validation");
if (materializePath is not null)
{
    string materializedFullPath = Path.GetFullPath(materializePath);
    string sidecarFullPath = materializedFullPath + ".candidate.json";
    Require(IsOutsideRunRoot(materializedFullPath),
        "materialization containment refusal assertion failed");
    Require(!IsOutsideRunRoot(Path.Combine(runRoot, "forbidden-candidate-hwir.json")),
        "materialization containment mutation was not rejected");
    Require(!File.Exists(sidecarFullPath) && !Directory.Exists(sidecarFullPath),
        "candidate HWIR sidecar destination already exists");
    byte[] sidecarBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.prototype-candidate-hwir-materialization/v1",
        candidateHwirV01Encoding = "PrototypeValidated/CandidateOnly",
        status = "CandidateOnly",
        sourceRevision = "NotEstablished",
        canonicalHwirStatus = "NotRun",
        byteLength = innerHwirBytes.Length,
        rawPayloadSha256 = Sha(innerHwirBytes),
        canonicalHwirSha256 = canonicalDigest,
        candidateDesignDigest = revalidatedCandidate.CandidateDesignDigest,
        runId,
        runManifestSha256 = Sha(manifestBytes),
        candidateHandoffSha256 = handoffSha,
        cscCaptureSha256 = captureSha,
        sourceFileSha256 = parsedHandoff.Binding.SourceFileSha256,
        methodSignature = parsedHandoff.Binding.MethodSignature,
        strictAdmission = "Refused",
        strictDiagnostic = "HWI0301"
    });
    MaterializeCandidateSidecar(sidecarBytes, sidecarFullPath);
    MaterializeCandidateBytes(innerHwirBytes, materializedFullPath);
    byte[] publishedBytes = File.ReadAllBytes(materializedFullPath);
    Require(publishedBytes.AsSpan().SequenceEqual(innerHwirBytes) && Sha(publishedBytes) == Sha(innerHwirBytes),
        "materialized candidate HWIR bytes differ from the run-pinned inner bytes");
    using (JsonDocument sidecar = JsonDocument.Parse(File.ReadAllBytes(sidecarFullPath)))
        Require(sidecar.RootElement.GetProperty("candidateHwirV01Encoding").GetString() == "PrototypeValidated/CandidateOnly" &&
                sidecar.RootElement.GetProperty("status").GetString() == "CandidateOnly" &&
                sidecar.RootElement.GetProperty("sourceRevision").GetString() == "NotEstablished" &&
                sidecar.RootElement.GetProperty("canonicalHwirStatus").GetString() == "NotRun" &&
                sidecar.RootElement.GetProperty("rawPayloadSha256").GetString() == Sha(publishedBytes),
        "materialization sidecar does not retain explicit CandidateOnly provenance and byte identity");
    bool overwriteRefused = false;
    try { MaterializeCandidateBytes(innerHwirBytes, materializedFullPath); }
    catch (InvalidOperationException e) when (e.Message.Contains("already exists", StringComparison.Ordinal))
    { overwriteRefused = true; }
    Require(overwriteRefused, "materialization overwrote an existing destination");
    bool sidecarOverwriteRefused = false;
    try { MaterializeCandidateSidecar(sidecarBytes, sidecarFullPath); }
    catch (InvalidOperationException e) when (e.Message.Contains("already exists", StringComparison.Ordinal))
    { sidecarOverwriteRefused = true; }
    Require(sidecarOverwriteRefused, "materialization overwrote an existing CandidateOnly sidecar");
}
var defines = capture.GetProperty("defines").EnumerateArray().Select(x => x.GetString()!)
    .OrderBy(x => x, StringComparer.Ordinal).ToArray();
string projectSha = capture.GetProperty("projectSha256").GetString()!;
var toolchain = new HwToolchainIdentity(sdkVersion, "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());
string primaryPath = parsedHandoff.Binding.SourcePath;
string utilsText = PinnedRoslynCandidateInputs.DecodeUtf8Source(
    sourceRows.Single(row => row.Path == primaryPath).Bytes);

CSharpCompilation oracleCompilation = CSharpCompilation.Create("Fresh8080S0IndependentOracle",
    sourceRows.Select(row => CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(row.Bytes),
        new CSharpParseOptions(LanguageVersion.CSharp15, preprocessorSymbols: defines), row.Path)),
    referenceRows.Select(row => MetadataReference.CreateFromImage(row.Bytes)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true,
        checkOverflow: false));
using MemoryStream oracleImage = new();
var oracleEmit = oracleCompilation.Emit(oracleImage);
Require(oracleEmit.Success, "independent C# oracle compilation failed: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());

var inputs = new PinnedRoslynCandidateInputs(primaryPath, "emu8080.Core", sourceRows, referenceRows,
    defines, configuration: "Release", targetFramework: "net11.0", projectSha256: projectSha,
    captureCoverage: "ProjectEvaluated", compileItemMode: "SdkDefaults", nullableMode: "disable",
    implicitUsingsMode: "disable", languageVersion: "15.0", outputType: "Library");
if (roslynRequestBytes is not null)
{
    using JsonDocument requestDoc = JsonDocument.Parse(roslynRequestBytes);
    JsonElement request = requestDoc.RootElement;
    JsonElement toolchainRequest = request.GetProperty("Toolchain");
    string[] ReadStrings(string property) => request.GetProperty(property).EnumerateArray()
        .Select(item => item.GetString() ?? throw new InvalidDataException(property + " contains a null value."))
        .ToArray();
    Require(ReadStrings("SourcePaths").SequenceEqual(sourceRows.Select(row => row.Path), StringComparer.Ordinal),
        "Roslyn request source paths differ from the exact Csc source capture");
    Require(ReadStrings("MetadataOnlyReferences").SequenceEqual(
        referenceRows.Select(row => "sha256:" + row.Sha256), StringComparer.Ordinal),
        "Roslyn request metadata companions differ from the exact Csc reference capture");
    string selectedMethod = "emu8080.Core.Utils." + selectedMethodSignature;
    Require(ReadStrings("OwnedBodyReferences").SequenceEqual([selectedMethod], StringComparer.Ordinal) &&
            ReadStrings("RootSelectors").SequenceEqual([selectedMethod], StringComparer.Ordinal),
        "Roslyn request does not select exactly the captured owned method");
    string languageVersion = capture.GetProperty("languageVersion").GetString()!;
    string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
    Require(MatchesPinnedToolchain(toolchainRequest, sdkVersion, languageVersion, roslynVersion),
        "Roslyn request toolchain differs from the pinned Csc/Roslyn profile");
    Require(!MatchesPinnedToolchain(toolchainRequest, sdkVersion + "-mutation",
            languageVersion, roslynVersion),
        "Roslyn request toolchain SDK mutation was not refused");
    Require(request.GetProperty("SourceInputsDigest").GetString() == inputs.ComputeInputsDigest(toolchain),
        "Roslyn request source-input digest does not recompute from exact Csc inputs and toolchain");
}

(PrototypeRoslynCandidateResult Candidate, HardwareBindingEntry Binding) BuildCandidate(
    string methodName, string selectorParameterTypes, string returnType, int width,
    Func<string, string>? mutate = null, bool isolatedRename = false)
{
    string sourcePath = primaryPath;
    List<(string Path, byte[] Bytes, string Sha256)> candidateSources;
    if (isolatedRename)
    {
        string[] parameterNames = selectorParameterTypes.Split(',');
        MethodDeclarationSyntax method = FindMethodExact(CSharpSyntaxTree.ParseText(utilsText), methodName,
            parameterNames, returnType);
        const string renamedName = "AlphaRenamedMethod";
        string renamedDeclaration = method.WithIdentifier(SyntaxFactory.Identifier(renamedName))
            .ToFullString();
        byte[] isolatedBytes = Encoding.UTF8.GetBytes("namespace emu8080.Core { public static class Utils {" +
            renamedDeclaration + "} }");
        sourcePath += ".renamed-synthetic.cs";
        candidateSources = [(sourcePath, isolatedBytes, Sha(isolatedBytes))];
        methodName = renamedName;
    }
    else
    {
        string changedText = mutate is null ? utilsText : mutate(utilsText);
        byte[] changedBytes = Encoding.UTF8.GetBytes(changedText);
        candidateSources = sourceRows.Select(row => row.Path == primaryPath
            ? (row.Path, changedBytes, Sha(changedBytes)) : row).ToList();
    }
    var candidateInputs = new PinnedRoslynCandidateInputs(sourcePath,
        "Fresh8080S0_" + methodName, candidateSources, referenceRows, defines,
        configuration: "ExplicitFilesOnly", languageVersion: "15.0", outputType: "Library");
    CSharpCompilation compilation = Compile(candidateInputs);
    Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (errors.Length != 0)
        throw new ArgumentException(string.Join(" | ", errors.Take(12).Select(d => d.ToString())));
    SpecialType ToSpecialType(string typeName) => typeName switch
    {
        "System.Byte" => SpecialType.System_Byte,
        "System.UInt16" => SpecialType.System_UInt16,
        _ => throw new InvalidOperationException("unexpected scalar type " + typeName)
    };
    IMethodSymbol[] exactMethods = compilation.GetTypeByMetadataName("emu8080.Core.Utils")!
        .GetMembers(methodName).OfType<IMethodSymbol>().Where(method =>
            method.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(
                selectorParameterTypes.Split(',').Select(ToSpecialType)) &&
            method.ReturnType.SpecialType == ToSpecialType(returnType)).ToArray();
    Require(exactMethods.Length == 1, "exact owned symbol did not resolve: " + methodName);
    HardwareBindingSource source = candidateInputs.DescribeSource("urn:circuitweave:candidate-run:" + runId,
        "NotEstablished", "emu8080.Core.Utils", methodName, selectorParameterTypes.Split(','), returnType);
    var binding = new HardwareBindingEntry
    {
        BindingId = "candidate-8080-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "8080-" + methodName,
            ModuleName = "candidate_8080_" + methodName.ToLowerInvariant(), ResultWidth = width,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    var candidate = new BoundedRoslynHardwareFrontend(candidateInputs)
        .ExtractPrototypeCandidate(candidateInputs.CreateRequest(toolchain, selector), binding);
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
        candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        candidate.Extraction.CandidateDesign is not null,
        "candidate lowering refused " + selector + ": " +
        string.Join(" | ", candidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return (candidate, binding);
}

MethodDeclarationSyntax FindMethod(SyntaxTree tree, string name)
{
    string[] parameterTypes = name is "GetHigh" or "ExtractHighOctet" or "GetLow" or "ExtractLowOctet"
        ? ["System.UInt16"] : ["System.Byte", "System.Byte"];
    string returnType = name is "GetHigh" or "ExtractHighOctet" or "GetLow" or "ExtractLowOctet"
        ? "System.Byte" : "System.UInt16";
    return FindMethodExact(tree, name, parameterTypes, returnType);
}

MethodDeclarationSyntax FindMethodExact(SyntaxTree tree, string name, string[] parameterTypes, string returnType)
{
    string[] syntaxParameterTypes = parameterTypes.Select(type => type switch
    {
        "System.Byte" => "byte",
        "System.UInt16" => "ushort",
        _ => throw new InvalidOperationException("unexpected syntax scalar " + type)
    }).ToArray();
    string syntaxReturnType = returnType switch
    {
        "System.Byte" => "byte",
        "System.UInt16" => "ushort",
        _ => throw new InvalidOperationException("unexpected syntax return scalar " + returnType)
    };
    return tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method =>
        method.Identifier.ValueText == name && method.ReturnType.ToString() == syntaxReturnType &&
        method.ParameterList.Parameters.Select(parameter => parameter.Type?.ToString())
            .SequenceEqual(syntaxParameterTypes));
}

HwDesign low = BuildCandidate("GetLow", "System.UInt16", "System.Byte", 8).Candidate.Extraction.CandidateDesign!;
HwDesign lowRenamed = BuildCandidate("GetLow", "System.UInt16", "System.Byte", 8,
    isolatedRename: true).Candidate.Extraction.CandidateDesign!;
Func<ushort, byte> lowOracle = oracleAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(m => m.Name == "GetLow" && m.GetParameters() is [{ ParameterType: var t }] &&
        t == typeof(ushort)).CreateDelegate<Func<ushort, byte>>();
Func<ushort, byte> builtLow = builtAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(m => m.Name == "GetLow" && m.GetParameters() is [{ ParameterType: var t }] &&
        t == typeof(ushort)).CreateDelegate<Func<ushort, byte>>();
for (int value = 0; value <= ushort.MaxValue; value++)
{
    ushort input = (ushort)value;
    byte expected = lowOracle(input);
    bool selectedRunCandidateMatches = selectedMethodSignature != "GetLow(System.UInt16):System.Byte" ||
        (byte)Evaluate(decodedCandidateDesign, input) == expected;
    Require((byte)Evaluate(low, input) == expected && (byte)Evaluate(lowRenamed, input) == expected &&
            builtLow(input) == expected && selectedRunCandidateMatches,
        $"GetLow mismatch at 0x{input:x4}");
}
HwDesign lowMask = BuildCandidate("GetLow", "System.UInt16", "System.Byte", 8,
    text => ReplaceMethod(text, "GetLow", "0xff", "0x7f")).Candidate.Extraction.CandidateDesign!;
Require((byte)Evaluate(lowMask, (ushort)0x0080) != lowOracle(0x0080), "GetLow mask mutation was not detected");
Require(CompileFails("GetLow", "System.UInt16", "System.Byte", 8,
        ReplaceMethod(utilsText, "GetLow", "(byte)", ""), "CS0266"),
    "removing GetLow narrowing must fail compilation with CS0266");

HwDesign high = BuildCandidate("GetHigh", "System.UInt16", "System.Byte", 8).Candidate.Extraction.CandidateDesign!;
HwDesign highRenamed = BuildCandidate("GetHigh", "System.UInt16", "System.Byte", 8, isolatedRename: true)
    .Candidate.Extraction.CandidateDesign!;
Func<ushort, byte> highOracle = oracleAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(m => m.Name == "GetHigh" && m.GetParameters() is [{ ParameterType: var t }] &&
        t == typeof(ushort)).CreateDelegate<Func<ushort, byte>>();
Func<ushort, byte> builtHigh = builtAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(m => m.Name == "GetHigh" && m.GetParameters() is [{ ParameterType: var t }] &&
        t == typeof(ushort)).CreateDelegate<Func<ushort, byte>>();
for (int value = 0; value <= ushort.MaxValue; value++)
{
    ushort input = (ushort)value;
    byte expected = highOracle(input);
    Require((byte)Evaluate(high, input) == expected && (byte)Evaluate(highRenamed, input) == expected &&
            builtHigh(input) == expected,
        $"GetHigh mismatch at 0x{input:x4}");
}
string MutateHigh(string find, string replace) => ReplaceMethod(utilsText, "GetHigh", find, replace);
HwDesign highShift = BuildCandidate("GetHigh", "System.UInt16", "System.Byte", 8,
    text => MutateHigh("value >> 8", "value >> 7")).Candidate.Extraction.CandidateDesign!;
HwDesign highMask = BuildCandidate("GetHigh", "System.UInt16", "System.Byte", 8,
    text => MutateHigh("0xff", "0x7f")).Candidate.Extraction.CandidateDesign!;
Require((byte)Evaluate(highShift, (ushort)0x0100) != highOracle(0x0100), "GetHigh shift mutation was not detected");
Require((byte)Evaluate(highMask, (ushort)0x8000) != highOracle(0x8000), "GetHigh mask mutation was not detected");
bool highNarrowRefused = CompileFails("GetHigh", "System.UInt16", "System.Byte", 8,
    MutateHigh("(byte)", ""), "CS0266");
Require(highNarrowRefused, "removing GetHigh narrowing must fail compilation with CS0266");

HwDesign join = BuildCandidate("GetValue", "System.Byte,System.Byte", "System.UInt16", 16)
    .Candidate.Extraction.CandidateDesign!;
HwDesign joinRenamed = BuildCandidate("GetValue", "System.Byte,System.Byte", "System.UInt16", 16,
    isolatedRename: true).Candidate.Extraction.CandidateDesign!;
Func<byte, byte, ushort> joinOracle = oracleAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(m => m.Name == "GetValue" && m.GetParameters() is
        [{ ParameterType: var a }, { ParameterType: var b }] && a == typeof(byte) && b == typeof(byte))
    .CreateDelegate<Func<byte, byte, ushort>>();
Func<byte, byte, ushort> builtJoin = builtAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(m => m.Name == "GetValue" && m.GetParameters() is
        [{ ParameterType: var a }, { ParameterType: var b }] && a == typeof(byte) && b == typeof(byte))
    .CreateDelegate<Func<byte, byte, ushort>>();
for (int highByte = 0; highByte <= byte.MaxValue; highByte++)
for (int lowByte = 0; lowByte <= byte.MaxValue; lowByte++)
{
    byte hi = (byte)highByte, lo = (byte)lowByte;
    ushort expected = joinOracle(hi, lo);
    bool selectedRunCandidateMatches = selectedMethodSignature != "GetValue(System.Byte,System.Byte):System.UInt16" ||
        (ushort)Evaluate(decodedCandidateDesign, hi, lo) == expected;
    Require((ushort)Evaluate(join, hi, lo) == expected && (ushort)Evaluate(joinRenamed, hi, lo) == expected &&
            builtJoin(hi, lo) == expected && selectedRunCandidateMatches,
        $"GetValue mismatch for hi=0x{hi:x2}, lo=0x{lo:x2}");
}
HwDesign joinShift = BuildCandidate("GetValue", "System.Byte,System.Byte", "System.UInt16", 16,
    text => ReplaceMethod(utilsText, "GetValue", "hi << 8", "hi << 7"))
    .Candidate.Extraction.CandidateDesign!;
HwDesign joinAnd = BuildCandidate("GetValue", "System.Byte,System.Byte", "System.UInt16", 16,
    text => ReplaceMethod(utilsText, "GetValue", " | lo", " & lo"))
    .Candidate.Extraction.CandidateDesign!;
HwDesign joinNarrow = BuildCandidate("GetValue", "System.Byte,System.Byte", "System.UInt16", 16,
    text => ReplaceMethod(utilsText, "GetValue", "(ushort)", "(byte)"))
    .Candidate.Extraction.CandidateDesign!;
Require((ushort)Evaluate(joinShift, (byte)1, (byte)0) != joinOracle(1, 0), "GetValue shift mutation not detected");
Require((ushort)Evaluate(joinAnd, (byte)1, (byte)1) != joinOracle(1, 1), "GetValue OR mutation not detected");
Require((ushort)Evaluate(joinNarrow, (byte)1, (byte)0) != joinOracle(1, 0), "GetValue width mutation not detected");
Require(CompileFails("GetValue", "System.Byte,System.Byte", "System.UInt16", 16,
        ReplaceMethod(utilsText, "GetValue", "(ushort)", ""), "CS0266"),
    "removing GetValue narrowing must fail compilation with CS0266");

Console.WriteLine($"8080 fresh S0 PASS run={runId} method={selectedMethodSignature} capture={captureSha} handoff={handoffSha}; exact source and owned-symbol joins passed; requestBytes={(roslynRequestBytes is null ? "NotRetained" : "VerifiedFromRunArtifact")}; typed request source/reference sets, owned/root selector, toolchain, and source-input digest match exact Csc capture; request-byte and wrong-request-SHA mutations refused; GetLow/GetHigh ushort domains=65536 each; GetValue byte-pair domain=65536; exact same-run candidate, independent C# oracle, and isolated build assembly agreed for the selected method; renamed-shape, mutation, and CS0266 checks passed; nested CandidatePayloadV1 byte reproduction and Prototype semantic revalidation passed; canonicalHwirSha256={canonicalDigest}; candidateDesignDigest={revalidatedCandidate.CandidateDesignDigest}; rawPayloadSha256={Sha(innerHwirBytes)}; strictValidation=Refused(HWI0301); materialized={(materializePath is null ? "NotRequested" : Path.GetFullPath(materializePath))}; candidateHwirV01Encoding=PrototypeValidated/CandidateOnly; sourceRevision=NotEstablished; runCanonicalHwirStatus=NotRun.");

bool CompileFails(string methodName, string parameterTypes, string returnType, int width,
    string changedUtils, string diagnosticCode)
{
    try { _ = BuildCandidate(methodName, parameterTypes, returnType, width, _ => changedUtils); }
    catch (ArgumentException e) when (e.Message.Contains(diagnosticCode, StringComparison.Ordinal)) { return true; }
    return false;
}

string ReplaceMethod(string source, string methodName, string find, string replace)
{
    MethodDeclarationSyntax method = FindMethod(CSharpSyntaxTree.ParseText(source), methodName);
    string declaration = source.Substring(method.SpanStart, method.Span.Length);
    Require(declaration.Contains(find, StringComparison.Ordinal), "mutation source fragment is absent: " + find);
    string changed = declaration.Replace(find, replace, StringComparison.Ordinal);
    return source[..method.SpanStart] + changed + source[(method.SpanStart + method.Span.Length)..];
}

static BigInteger Evaluate(HwDesign design, params BigInteger[] args)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
    Dictionary<string, HwBitVectorType> types = new(StringComparer.Ordinal);
    HwPortContract[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
    Require(inputs.Length == args.Length, "bad test interpreter input arity");
    for (int i = 0; i < inputs.Length; ++i)
    {
        values.Add(inputs[i].Name, args[i] & ((BigInteger.One << inputs[i].Type.Width) - 1));
        types.Add(inputs[i].Name, inputs[i].Type);
    }
    static BigInteger Signed(BigInteger bits, int width)
    {
        BigInteger mask = (BigInteger.One << width) - 1;
        bits &= mask;
        return (bits & (BigInteger.One << (width - 1))) != BigInteger.Zero
            ? bits - (BigInteger.One << width) : bits;
    }
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (a, bit) => a * 2 + (bit == '1' ? 1 : 0)));
                types.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode op:
            {
                BigInteger[] operands = op.Operands.Select(id => values[id]).ToArray();
                BigInteger bits = op.Opcode switch
                {
                    "and" => operands[0] & operands[1],
                    "or" => operands[0] | operands[1],
                    "shl32_mask5" => operands[0] << (int)(operands[1] & 31),
                    "lshr32_mask5" => operands[0] >> (int)(operands[1] & 31),
                    "ashr32_mask5" => Signed(operands[0], types[op.Operands[0]].Width) >>
                        (int)(operands[1] & 31),
                    "bitcast" or "trunc" or "zext" => operands[0],
                    _ => throw new InvalidOperationException("unsupported test opcode " + op.Opcode)
                };
                values.Add(op.Id, bits & ((BigInteger.One << op.ResultType.Width) - 1));
                types.Add(op.Id, op.ResultType);
                break;
            }
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidOperationException("unexpected node in scalar test interpreter");
        }
    }
    return values[module.Nodes.OfType<HwOutputDriveNode>().Single().Value];
}
