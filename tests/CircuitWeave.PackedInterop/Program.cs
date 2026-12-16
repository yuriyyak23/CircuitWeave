using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Reflection;
using CircuitWeave.Cli;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Studio.Integration;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidDataException(detail);
}
const string path = "owned/Pair.cs";
const string assembly = "PackedInterop";
byte[] source = """
    namespace Sample;
    public struct Cell { public uint Word; public void Bump() { Word++; } }
    public sealed class Pair { public Cell Left; public Cell Right; }
    public static class Logic
    {
        public static uint Step(Pair state, bool take)
        {
            if (take)
            {
                state.Left.Bump();
                return state.Left.Word;
            }
            state.Right.Word++;
            return state.Right.Word;
        }
        public static uint Throws(Pair state, bool take)
        {
            if (take) { state.Left.Word++; return state.Left.Word; }
            state.Right.Word++;
            throw new System.InvalidOperationException();
        }
        public static uint JoinAfter(Pair state, bool take)
        {
            if (take) state.Left.Bump();
            else state.Right.Word++;
            state.Left.Word = state.Left.Word ^ state.Right.Word;
            return state.Left.Word;
        }
    }
    """u8.ToArray();
var selection = new PackedStateSelectionV1(assembly, path, Sha(source),
    "M:Sample.Logic.Step(Sample.Pair,System.Boolean)", 0, RefKind.None, 64,
    [new("Left.Word", 0, 32), new("Right.Word", 32, 32)])
    { ReceiverDomain = PackedStateSelectionV1.NonNullSelectedPaths };
const string top = "PairStep";
const string semantic = "pair-step";
var outputs = new Dictionary<string, string> { ["Left.Word"] = "left_next", ["Right.Word"] = "right_next" };
var controls = outputs.Keys.ToDictionary(k => k, k => new HwPackedRegisterControl(new string('0', 32)));
var contract = new CSharpHlsPackedTransitionV1(CSharpHlsPackedTransitionV1.ObjectStateSchema, top, semantic,
    "clk", "reset", null, "en", selection, outputs, controls, "result");
byte[] companion = contract.SerializeCanonical();
var input = new CoreHlsRequestInputV2(assembly, "C:/fixture/project", path, [new(path, source)],
    [new("refs/core.dll", File.ReadAllBytes(typeof(object).Assembly.Location))], [],
    new("Sample.Logic", "Step", ["Sample.Pair", "System.Boolean"], "System.UInt32"),
    new(top, semantic, 64, "unsigned", "wrap", 1, 1), new("test-target", "generic"),
    new(CSharpHlsRequestReaderV2.BuildSdkVersion, "15.0", typeof(IOperation).Assembly.GetName().Version!.ToString()),
    new("fixture/repo", "0123456789abcdef0123456789abcdef01234567"), companion);
var written = CoreCSharpHlsRequestV2.Write(input);
var bytes = written.RequestBytes;
var pin = Sha(bytes);
Check(pin == written.Sha256, "HB request SHA");
var parsed = CSharpHlsRequestReaderV2.ReadForProduction(bytes, pin, out _);
Check(parsed.Status == "Ready", parsed.Code + " " + parsed.Message);
var envelope = CSharpHlsRequestEnvelopeReader.Read(bytes,
    new(StudioCSharpHlsCaptureRequestForm.DirectPacked, pin, Sha(companion), parsed.SnapshotDigest));
Check(envelope.Transition?.ModuleName == top && envelope.Transition.ReturnPort == "result", "Studio selector");
var frontend = new BoundedRoslynHardwareFrontend(parsed.Inputs!);
var throwingSelection = selection with
    { MethodDocumentationId = "M:Sample.Logic.Throws(Sample.Pair,System.Boolean)" };
var throwingProjection = frontend.AnalyzePackedState(throwingSelection);
Check(!throwingProjection.Accepted && throwingProjection.Refusal?.Contains(
    "Unsupported state CFG edge or recurrence.", StringComparison.Ordinal) == true,
    $"non-returning exceptional path must be refused: {throwingProjection.Refusal}");
var projection = frontend.AnalyzePackedState(selection);
Check(projection.Accepted, projection.Refusal ?? "No projection");
var ssa = projection.StateSsa!;
foreach (var e in ssa.Effects) Console.WriteLine($"{e.Location.StorageName} {e.Kind} {e.Before}->{e.After}");
Check(ssa.Joins.Length == 2 && ssa.ExitVersions.Count == 2, "independent joins");
foreach (var phi in ssa.Joins)
{
    var writes = ssa.Effects.Where(e => e.Location == phi.Location && e.Kind == PackedStateAccessKindV1.Write).ToArray();
    Check(phi.Incoming.Values.Order().SequenceEqual(new[] { 0, writes[0].After }) &&
        ssa.ExitVersions[phi.Location] == phi.Version, "multi-return location versions and exit join");
}
var joinedSelection = selection with
    { MethodDocumentationId = "M:Sample.Logic.JoinAfter(Sample.Pair,System.Boolean)" };
var joinedProjection = frontend.AnalyzePackedState(joinedSelection);
Check(joinedProjection.Accepted, joinedProjection.Refusal ?? "No post-join projection");
var joinedSsa = joinedProjection.StateSsa!;
Check(joinedSsa.Joins.Length == 2 && joinedSsa.ExitVersions.Count == 2, "post-branch joins");
foreach (var phi in joinedSsa.Joins)
{
    var writes = joinedSsa.Effects.Where(e => e.Location == phi.Location && e.Kind == PackedStateAccessKindV1.Write).ToArray();
    Check(phi.Incoming.Values.Order().SequenceEqual(new[] { 0, writes[0].After }) &&
        joinedSsa.Effects.Any(e => e.Location == phi.Location && e.Kind == PackedStateAccessKindV1.Read && e.Before == phi.Version) &&
        joinedSsa.ExitVersions[phi.Location] == (writes.Length == 1 ? phi.Version : writes[^1].After),
        "post-join location versions and reads");
}
Console.WriteLine($"Ready {pin} {parsed.SnapshotDigest}");
var root = Directory.CreateTempSubdirectory("cw-packed-").FullName;
Console.WriteLine(root);
var cli = Path.GetFullPath("src/CircuitWeave.Cli/bin/Release/net11.0/CircuitWeave.Cli.dll");
var image = Sha(File.ReadAllBytes(cli));
Check(image == Sha(File.ReadAllBytes(typeof(CSharpHlsRequestReaderV2).Assembly.Location)), "stale producer");
Check(File.Exists("src/CircuitWeave.Cli/CircuitWeave.Cli.csproj"), "Run from the Core repository root");
var sources = Directory.EnumerateDirectories("src", "CircuitWeave.*")
    .Where(dir => !Path.GetFileName(dir).StartsWith("CircuitWeave.Studio.", StringComparison.OrdinalIgnoreCase))
    .SelectMany(dir => Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
    .Select(p => p.Replace('\\', '/')).Where(p => !p.Contains("/obj/") && !p.Contains("/bin/"))
    .Order(StringComparer.Ordinal).Select(p => $"{Sha(File.ReadAllBytes(p))}  {p}\n");
var manifest = Encoding.UTF8.GetBytes(string.Concat(sources));
var snapshot = Sha(manifest);
File.WriteAllBytes(Path.Combine(root, "producer.sources"), manifest);
var request = Path.Combine(root, "request.json");
File.WriteAllBytes(request, bytes);
var workspace = Directory.CreateDirectory(Path.Combine(root, "output")).FullName;
byte[] Produce(int expectedExit, params string[] extra)
{
    var start = new System.Diagnostics.ProcessStartInfo("dotnet")
    { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    string[] command = [cli, "csharp-hls", "produce", "--request", request, "--request-sha256", Sha(File.ReadAllBytes(request)),
        "--workspace", workspace, "--producer-image-sha256", image, "--producer-source-snapshot-sha256", snapshot, .. extra];
    foreach (var arg in command) start.ArgumentList.Add(arg);
    using var process = System.Diagnostics.Process.Start(start)!;
    var error = process.StandardError.ReadToEndAsync();
    using var stdout = new MemoryStream();
    process.StandardOutput.BaseStream.CopyTo(stdout);
    process.WaitForExit();
    string stderr = error.GetAwaiter().GetResult();
    Check(process.ExitCode == expectedExit, stderr + Encoding.UTF8.GetString(stdout.ToArray()));
    return stdout.Length > 0 ? stdout.ToArray() : Encoding.UTF8.GetBytes(stderr);
}
var response = Produce(0);
File.WriteAllBytes(Path.Combine(root,"response.json"), response);
string[] WorkspaceState() => Directory.EnumerateFiles(workspace, "*", SearchOption.AllDirectories)
    .Select(file => Path.GetRelativePath(workspace, file).Replace('\\', '/') + "\t" +
        new FileInfo(file).Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + Sha(File.ReadAllBytes(file)))
    .Order(StringComparer.Ordinal).ToArray();
string[] previousPublication = WorkspaceState();
string sessionPath = Path.Combine(root, "session.json");
byte[] sessionBefore = "{\"sentinel\":\"preserve-prior-session\"}"u8.ToArray();
File.WriteAllBytes(sessionPath, sessionBefore);
string priorResultPath = Path.Combine(root, "policy.json");
byte[] resultBefore = "{\"sentinel\":\"preserve-prior-result\"}"u8.ToArray();
File.WriteAllBytes(priorResultPath, resultBefore);
var policy = Produce(2, "--validation-mode", "Prototype", "--run-policy-session", sessionPath,
    "--run-policy-result", priorResultPath);
Check(JsonDocument.Parse(policy).RootElement.GetProperty("code").GetString() == "CWHLS2010" &&
    previousPublication.Length > 0 && previousPublication.Any(entry => entry.StartsWith("studio.project.json\t", StringComparison.Ordinal)) &&
    WorkspaceState().SequenceEqual(previousPublication, StringComparer.Ordinal) &&
    File.ReadAllBytes(sessionPath).SequenceEqual(sessionBefore) &&
    File.ReadAllBytes(priorResultPath).SequenceEqual(resultBefore),
    "policy refusal preserves prior publication, session and result bytes");
string newResultPath = Path.Combine(root, "new-policy.json");
var policyNoCreate = Produce(2, "--validation-mode", "Prototype", "--run-policy-session", sessionPath,
    "--run-policy-result", newResultPath);
Check(JsonDocument.Parse(policyNoCreate).RootElement.GetProperty("code").GetString() == "CWHLS2010" &&
    WorkspaceState().SequenceEqual(previousPublication, StringComparer.Ordinal) &&
    File.ReadAllBytes(sessionPath).SequenceEqual(sessionBefore) && !File.Exists(newResultPath),
    "policy refusal creates no result and preserves the prior session/publication");
Console.WriteLine("PASS CWHLS2010 preserves existing workspace/session/result bytes and does not create a new result");
Console.WriteLine(Encoding.UTF8.GetString(response));
byte[] Artifact(string file) => File.ReadAllBytes(Directory.GetFiles(workspace, file, SearchOption.AllDirectories).Single());
var proof = Artifact("transition-provenance.json");
var expected = new StudioCSharpHlsTransitionExpectedV1(StudioCSharpHlsTransitionProfile.DirectPacked, pin,
    parsed.SnapshotDigest!, Sha(companion), image, snapshot, null, null, null, false);
var result = CSharpHlsTransitionResultReader.Read(0, response, proof, expected);
Check(result.EvidenceStatus == StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched &&
    !result.CanAdmitPublication && result.HwirSha256 == Sha(Artifact("transition.hwir.json")), "transition pins");
Console.WriteLine($"PASS producer={image} source={snapshot}");
using var stable = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(workspace, "studio.project.json")));
foreach (var entry in stable.RootElement.GetProperty("artifacts").EnumerateArray())
{
    var relative = entry.GetProperty("relativePath").GetString()!;
    Check(!Path.IsPathRooted(relative) && !relative.Contains(".."), "artifact path");
    var data = File.ReadAllBytes(Path.Combine(workspace, relative));
    Check(data.Length == entry.GetProperty("byteLength").GetInt64() &&
        Sha(data) == entry.GetProperty("sha256").GetString(), relative);
}
using var publishedIndex = JsonDocument.Parse(Artifact("csharp-hls-design-index.json"));
var publishedIndexRoot = publishedIndex.RootElement;
Check(publishedIndexRoot.GetProperty("schema").GetString() == CSharpHlsDesignIndexCodecV1.Schema,
    "packed publication uses the current design-index schema");
var locationMapBytes = Artifact(CSharpHlsRtlLocationMapCodecV1.FileName);
var locationMap = CSharpHlsRtlLocationMapCodecV1.Read(locationMapBytes);
Check(locationMap.SnapshotSha256 == parsed.SnapshotDigest &&
    locationMap.CompanionSha256 == Sha(companion) && locationMap.Roots.Count == 1 &&
    locationMap.Roots[0].RootId == publishedIndexRoot.GetProperty("roots")[0].GetProperty("rootId").GetString() &&
    locationMap.Roots[0].Status == "Unmapped",
    "packed v3 publication includes a canonical, identity-bound Unmapped RTL location map");
using var design = JsonDocument.Parse(Artifact("transition.hwir.json"));
Check(design.RootElement.GetProperty("topModule").GetString() == top, "HWIR top");
var nodes = design.RootElement.GetProperty("modules")[0].GetProperty("nodes").EnumerateArray()
    .ToDictionary(n => n.GetProperty("id").GetString()!);
var oracleTree = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(source),
    new CSharpParseOptions(LanguageVersion.Preview), path);
var trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
    throw new InvalidOperationException("Trusted platform assemblies are unavailable."))
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
var oracleCompilation = CSharpCompilation.Create("PackedInteropSourceOracle_" + Guid.NewGuid().ToString("N"),
    [oracleTree], trustedAssemblies.Select(assemblyPath => MetadataReference.CreateFromFile(assemblyPath)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
using var oraclePe = new MemoryStream();
var oracleEmit = oracleCompilation.Emit(oraclePe);
Check(oracleEmit.Success, "source oracle compilation: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
var oracleAssembly = Assembly.Load(oraclePe.ToArray());
var oracleCell = oracleAssembly.GetType("Sample.Cell", throwOnError: true)!;
var oraclePair = oracleAssembly.GetType("Sample.Pair", throwOnError: true)!;
var oracleStep = oracleAssembly.GetType("Sample.Logic", throwOnError: true)!.GetMethod("Step")!;
 (uint Left, uint Right, uint Result) RunSource(uint left, uint right, bool take)
{
    object MakeCell(uint word)
    {
        object cell = Activator.CreateInstance(oracleCell)!;
        oracleCell.GetField("Word")!.SetValue(cell, word);
        return cell;
    }
    object pair = Activator.CreateInstance(oraclePair)!;
    oraclePair.GetField("Left")!.SetValue(pair, MakeCell(left));
    oraclePair.GetField("Right")!.SetValue(pair, MakeCell(right));
    var result = (uint)oracleStep.Invoke(null, [pair, take])!;
    uint ReadWord(string fieldName)
    {
        object cell = oraclePair.GetField(fieldName)!.GetValue(pair)!;
        return (uint)oracleCell.GetField("Word")!.GetValue(cell)!;
    }
    return (ReadWord("Left"), ReadWord("Right"), result);
}
uint[] cases = [0, 1, 2, 0x80000000, uint.MaxValue];
foreach (uint left in cases)
foreach (uint right in cases)
foreach (bool take in new[] { false, true })
{
    uint Eval(string id)
    {
        if (id == "take") return take ? 1u : 0u;
        if (id == "packed_register_Left__Word") return left;
        if (id == "packed_register_Right__Word") return right;
        var node = nodes[id];
        if (node.TryGetProperty("bitPattern", out var bits)) return Convert.ToUInt32(bits.GetString(), 2);
        uint Arg(int ix) => Eval(node.GetProperty("operands")[ix].GetString()!);
        return node.GetProperty("opcode").GetString() switch
        {
            "add" => unchecked(Arg(0) + Arg(1)), "xor" => Arg(0) ^ Arg(1),
            "not" => Arg(0) ^ 1, "mux" => Arg(0) != 0 ? Arg(1) : Arg(2),
            _ => throw new InvalidDataException(id)
        };
    }
    uint Next(string port)
    {
        var drive = nodes.Values.Single(n => n.TryGetProperty("outputPort", out var p) && p.GetString() == port);
        return Eval(nodes[drive.GetProperty("value").GetString()!].GetProperty("nextValue").GetString()!);
    }
    uint nextRight = take ? right : unchecked(right + 1);
    uint nextLeft = take ? unchecked(left + 1) : left;
    uint resultValue = take ? nextLeft : nextRight;
    Check(Next("left_next") == nextLeft && Next("right_next") == nextRight && Next("result") == resultValue,
        $"multi-return state/result mixed {left} {right} {take}");
    var sourceResult = RunSource(left, right, take);
    Check(sourceResult == (Next("left_next"), Next("right_next"), Next("result")) &&
        sourceResult.Result == resultValue, "compiled source oracle differs from packed multi-return transition");
}
Check(!frontend.AnalyzePackedState(selection with { Fields = [new("Left.Word", 0, 32), new("Left.Word", 32, 32)] }).Accepted,
    "duplicate storage");
Check(!frontend.AnalyzePackedState(selection with { Fields = [new("Left.Word", 0, 32)] }).Accepted,
    "undeclared receiver");
var missingAttestation = CSharpHlsRequestReaderV2.SerializeCanonical(parsed.Request! with
    { SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations });
Check(CSharpHlsRequestReaderV2.ReadForProduction(missingAttestation, Sha(missingAttestation), out _).Code == "CWHLS1017",
    "generator attestation bypass");
var wrongReturn = CoreCSharpHlsRequestV2.Write(input with { Root = input.Root with { ReturnType = "System.Int32" } });
File.WriteAllBytes(request, wrongReturn.RequestBytes);
Check(JsonDocument.Parse(Produce(2)).RootElement.GetProperty("code").GetString() == "CWHLS2018", "incorrect CLR return");
File.WriteAllBytes(request, bytes);
Console.WriteLine($"PASS 50 HWIR vectors against independently compiled multi-return Pair.Step source={selection.SourceSha256}, artifact pins, duplicate and undeclared locations, CWHLS1017/2010/2018");
static void Refuses(Action read, string message)
{
    try { read(); }
    catch (InvalidDataException) { return; }
    throw new Exception(message);
}
Refuses(() => CSharpHlsTransitionResultReader.Read(0, response, proof, expected with { ProducerImageSha256 = new string('0',64) }),
    "wrong producer accepted");
Refuses(() => CSharpHlsRequestEnvelopeReader.Read(bytes,
    new(StudioCSharpHlsCaptureRequestForm.DirectPacked, new string('0',64), Sha(companion), parsed.SnapshotDigest)), "request replay");
var legacySource = """
    namespace Sample;
    public struct Cell { public uint Word; }
    public struct Pair { public Cell Left; public Cell Right; }
    public static class Logic
    {
        public static void Step(ref Pair state, bool take)
        {
            if (take) state.Left.Word++;
            else state.Right.Word++;
        }
    }
    """u8.ToArray();
foreach (int version in new[] { 1, 2, 3 })
{
    var descriptor = version == 3 ? contract : contract with
    {
        Schema = $"circuitweave.packed-transition/v{version}", ReturnPort = null,
        ResetBits = version == 1 ? new string('0', 32) : null,
        RegisterControls = version == 1 ? null : controls,
        Selection = selection with { StateRefKind = RefKind.Ref, ReceiverDomain = null,
            MethodDocumentationId = "M:Sample.Logic.Step(Sample.Pair@,System.Boolean)", SourceSha256 = Sha(legacySource) }
    };
    var payload = descriptor.SerializeCanonical();
    File.WriteAllBytes(Path.Combine(root, $"v{version}.json"), payload);
    var fixture = version == 3 ? input : input with
    {
        Sources = [new(path, legacySource)], Root = input.Root with { ReturnType = "System.Void" },
        CanonicalCompanionJson = payload
    };
    var valid = CoreCSharpHlsRequestV2.Write(fixture);
    var core = CSharpHlsRequestReaderV2.ReadForProduction(valid.RequestBytes, valid.Sha256, out _);
    Check(core.Status == "Ready", core.Message);
    var studio = CSharpHlsRequestEnvelopeReader.Read(valid.RequestBytes, new(StudioCSharpHlsCaptureRequestForm.DirectPacked,
        valid.Sha256, Sha(payload), core.SnapshotDigest));
    Check(studio.Transition?.PackedSchema == descriptor.Schema, "schema");
    void Reject(Action<System.Text.Json.Nodes.JsonObject> mutate)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(payload)!.AsObject();
        mutate(node);
        var bad = JsonSerializer.SerializeToUtf8Bytes(node);
        Refuses(() => CoreCSharpHlsRequestV2.Write(fixture with { CanonicalCompanionJson = bad }), "HB reset");
        var wire = CSharpHlsRequestReaderV2.SerializeCanonical(core.Request! with
            { Companion = new(Sha(bad), Convert.ToBase64String(bad)) });
        Check(CSharpHlsRequestReaderV2.ReadForProduction(wire, Sha(wire), out _).Code == "CWHLS1004", "Core reset");
        Refuses(() => CSharpHlsRequestEnvelopeReader.Read(wire,
            new(StudioCSharpHlsCaptureRequestForm.DirectPacked, Sha(wire), Sha(bad), core.SnapshotDigest)), "Studio reset");
    }
    Reject(n => n.Remove("resetBits"));
    Reject(n => n["resetBits"] = version == 1 ? null : new string('0', 32));
    Reject(n => { if (version == 1) n["resetBits"] = "0"; else n["registerControls"]!["Left.Word"]!["resetBits"] = "0"; });
    Console.WriteLine($"PASS v{version} {payload.Length} {Sha(payload)}");
}

// Non-null references may alias. Separate slices require independent value receivers.
var aliasSource = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(source).Replace("struct Cell", "sealed class Cell"));
var aliasSelection = selection with { SourceSha256 = Sha(aliasSource) };
var aliasRequest = CoreCSharpHlsRequestV2.Write(input with
{
    Sources = [new(path, aliasSource)],
    CanonicalCompanionJson = (contract with { Selection = aliasSelection }).SerializeCanonical()
});
var aliasInputs = CSharpHlsRequestReaderV2.ReadForProduction(aliasRequest.RequestBytes, aliasRequest.Sha256, out _);
Check(aliasInputs.Status == "Ready", aliasInputs.Message);
var alias = new BoundedRoslynHardwareFrontend(aliasInputs.Inputs!).AnalyzePackedState(aliasSelection);
Check(!alias.Accepted && alias.Refusal?.Contains("unique scalar field") == true, "unproven class disjointness");
Console.WriteLine("PASS possible reference alias refused");

// Malformed JSON must produce a refusal at the reader boundary.
foreach (string property in new[] { "semanticId", "selection", "outputPorts", "registerControls" })
{
    var descriptor = System.Text.Json.Nodes.JsonNode.Parse(companion)!.AsObject();
    descriptor[property] = null;
    byte[] malformed = JsonSerializer.SerializeToUtf8Bytes(descriptor);
    var wire = CSharpHlsRequestReaderV2.SerializeCanonical(parsed.Request! with
        { Companion = new(Sha(malformed), Convert.ToBase64String(malformed)) });
    var refusal = CSharpHlsRequestReaderV2.ReadForProduction(wire, Sha(wire), out _);
    Check(refusal.Status == "Refused", $"null {property} was accepted");
}
Console.WriteLine("PASS malformed packed null fields refused");

// The wire reader must enforce the same packed signature and timing profile as HB.
foreach (var altered in new[]
{
    parsed.Request! with { Root = parsed.Request.Root with { GenericArity = 1 } },
    parsed.Request! with { Intent = parsed.Request.Intent with { Overflow = "checked" } },
    parsed.Request! with { Intent = parsed.Request.Intent with { LatencyCycles = 2 } },
    parsed.Request! with { Intent = parsed.Request.Intent with { InitiationInterval = 2 } }
})
{
    byte[] wire = CSharpHlsRequestReaderV2.SerializeCanonical(altered);
    Check(CSharpHlsRequestReaderV2.ReadForProduction(wire, Sha(wire), out _).Status == "Refused",
        "invalid packed signature or timing accepted");
}
Console.WriteLine("PASS packed arity and timing refusals");

// A matching request and companion cannot authorize an invalid semantic identity.
foreach (string semanticId in new[] { "bad id", new string('x', 129), "bad/id" })
{
    var descriptor = System.Text.Json.Nodes.JsonNode.Parse(companion)!.AsObject();
    descriptor["semanticId"] = semanticId;
    byte[] payload = JsonSerializer.SerializeToUtf8Bytes(descriptor);
    var altered = parsed.Request! with
    {
        Intent = parsed.Request.Intent with { SemanticId = semanticId },
        Companion = new(Sha(payload), Convert.ToBase64String(payload))
    };
    byte[] wire = CSharpHlsRequestReaderV2.SerializeCanonical(altered);
    Check(CSharpHlsRequestReaderV2.ReadForProduction(wire, Sha(wire), out _).Code == "CWHLS1004",
        "invalid packed semantic identity did not reach the packed validator");
}
Console.WriteLine("PASS invalid packed semantic identities refused");
