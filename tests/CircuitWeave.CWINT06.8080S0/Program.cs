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

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static CSharpCompilation Compile(PinnedRoslynCandidateInputs input) =>
    (CSharpCompilation)typeof(PinnedRoslynCandidateInputs).GetMethod("Compile",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(input, [CancellationToken.None])!;

string runRoot = Path.GetFullPath(args.Length == 1 ? args[0] : Path.Combine(
    Environment.CurrentDirectory, "artifacts/csharp-hls/runs/20261208T022426156Z-973800d8d93a490ab177a340ba100dd8"));
string runId = Path.GetFileName(runRoot);
byte[] manifestBytes = File.ReadAllBytes(Path.Combine(runRoot, "run-manifest.json"));
using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
JsonElement manifest = manifestDoc.RootElement;
Require(manifest.GetProperty("runId").GetString() == runId, "run manifest ID does not match the selected directory");
Require(manifest.GetProperty("candidateHandoff").GetProperty("status").GetString() == "CandidateOnly" &&
        manifest.GetProperty("candidateHandoff").GetProperty("sourceRevision").GetString() == "NotEstablished",
    "candidate provenance must remain explicit");
byte[] receiptBytes = File.ReadAllBytes(Path.Combine(runRoot, "8080-build-receipt.json"));
Require(Sha(receiptBytes) == manifest.GetProperty("buildReceipt").GetProperty("sha256").GetString(),
    "build receipt hash differs from the run manifest");
using (JsonDocument receipt = JsonDocument.Parse(receiptBytes))
    Require(receipt.RootElement.GetProperty("Status").GetString() == "CandidateOnly" &&
            receipt.RootElement.GetProperty("ExitCode").GetInt32() == 0 &&
            receipt.RootElement.GetProperty("cscInputsManifestSha256").GetString() ==
                manifest.GetProperty("cscInputs").GetProperty("sha256").GetString(),
        "build receipt does not bind successful build to this Csc input capture");
byte[] roslynResultBytes = File.ReadAllBytes(Path.Combine(runRoot, "roslyn-result.json"));
Require(Sha(roslynResultBytes) == manifest.GetProperty("roslynResult").GetProperty("sha256").GetString(),
    "Roslyn result hash differs from the run manifest");
using (JsonDocument result = JsonDocument.Parse(roslynResultBytes))
    Require(result.RootElement.GetProperty("candidateStatus").GetString() == "CandidateOnly" &&
            result.RootElement.GetProperty("prototypeBinding").GetProperty("MethodSignature").GetString() ==
                "GetLow(System.UInt16):System.Byte" &&
            result.RootElement.GetProperty("cscInputsManifestSha256").GetString() ==
                manifest.GetProperty("cscInputs").GetProperty("sha256").GetString(),
        "same-run GetLow Roslyn result or compiler-input binding is invalid");
using JsonDocument buildReceipt = JsonDocument.Parse(receiptBytes);
byte[] builtAssemblyBytes = File.ReadAllBytes(Path.Combine(runRoot, "emu8080.Core.dll"));
Require(builtAssemblyBytes.Length == buildReceipt.RootElement.GetProperty("assemblyBytes").GetInt32() &&
        Sha(builtAssemblyBytes) == buildReceipt.RootElement.GetProperty("assemblySha256").GetString(),
    "isolated build assembly differs from its receipt pin");
Assembly builtAssembly = Assembly.Load(builtAssemblyBytes);

string capturePath = Path.Combine(runRoot, "csc-inputs/csc-input-capture.json");
byte[] captureBytes = File.ReadAllBytes(capturePath);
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
    foreach (JsonElement row in rows.EnumerateArray())
    {
        string path = row.GetProperty("Path").GetString()!;
        int length = row.GetProperty("bytes").GetInt32();
        string expected = row.GetProperty("Sha256").GetString()!;
        string file = Path.GetFullPath(Path.Combine(artifactRoot,
            path.Replace('/', Path.DirectorySeparatorChar)));
        string prefix = Path.GetFullPath(artifactRoot) + Path.DirectorySeparatorChar;
        Require(file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "input path escaped run artifact root");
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
var defines = capture.GetProperty("defines").EnumerateArray().Select(x => x.GetString()!)
    .OrderBy(x => x, StringComparer.Ordinal).ToArray();
string projectSha = capture.GetProperty("projectSha256").GetString()!;
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());
const string primaryPath = "emu8080.Core/Utils.cs";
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
        string renamedDeclaration = method.ToFullString();
        string renamedName = methodName switch
        {
            "GetHigh" => "ExtractHighOctet",
            "GetLow" => "ExtractLowOctet",
            "GetValue" => "CombineBytes",
            _ => throw new InvalidOperationException("unexpected rename profile " + methodName)
        };
        renamedDeclaration = renamedDeclaration.Replace(methodName, renamedName, StringComparison.Ordinal);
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
    Require((byte)Evaluate(low, input) == expected && (byte)Evaluate(lowRenamed, input) == expected &&
            builtLow(input) == expected,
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
    Require((ushort)Evaluate(join, hi, lo) == expected && (ushort)Evaluate(joinRenamed, hi, lo) == expected &&
            builtJoin(hi, lo) == expected,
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

Console.WriteLine($"8080 fresh S0 PASS run={runId} capture={captureSha} sources={sourceRows.Count} refs={referenceRows.Count}; GetLow/GetHigh ushort domains=65536 each; GetValue byte-pair domain=65536; candidate, independent C# oracle, and isolated build assembly agreed; renamed-shape, mutation, and CS0266 checks passed; CandidateOnly/sourceRevision=NotEstablished.");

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
