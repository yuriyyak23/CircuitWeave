using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;

if (args.Length != 2)
{
    Console.Error.WriteLine("usage: VectorPayloadSelectorHwir <selector-and-projection-probe.json> <receipt.json>");
    return 2;
}

using JsonDocument probe = JsonDocument.Parse(File.ReadAllBytes(args[0]));
JsonElement root = probe.RootElement;
ushort[] selected = root.GetProperty("selectedOpcodes").EnumerateArray()
    .Select(x => x.GetProperty("value").GetUInt16()).Order().ToArray();
string probeSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))).ToLowerInvariant();
if (selected.Length != 71 || selected.Distinct().Count() != selected.Length ||
    root.GetProperty("checkedOpcodeValues").GetInt32() != 65536 ||
    root.GetProperty("modelAssemblySha256").GetString() != "2d535c66bcdaebd882b34782c4f94b2eba2016c089bf3f191a6d745637d38e9e" ||
    root.GetProperty("modelConfiguration").GetString() != "Release" ||
    !root.TryGetProperty("selectedProjectionSample", out _))
    throw new InvalidDataException("Pinned selector probe has unexpected exhaustive domain or opcode cardinality.");

const string producer = "HybridCPU ISE";
const string modelCommit = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
const string modelPath = "HybridCPU_ISE/CloseToHSL/Core/Decoder/DeclarativeDecoderStages.cs";
const string assembly = "HybridCPU_ISE";
const string type = "YAKSys_Hybrid_CPU.Core.Decoder.ExtensionPayloadDecoder";
const string member = "TryDecode";
HwSourceOrigin Origin(string sourcePath, string sourceType, string sourceMember, int line = 802, int column = 14) => new(
    producer, modelCommit, sourcePath, assembly, sourceType, sourceMember,
    Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
        $"{producer}|{modelCommit}|{sourcePath}|{assembly}|{sourceType}|{sourceMember}"))).ToLowerInvariant(),
    HwSourceRole.Primary, line, column);

HwBitVectorType u16 = new(16), bit = new(1);
var instructionFields = new (string Name, int Width)[]
{
    ("primary_pointer", 64), ("secondary_pointer", 64), ("stream_length", 32),
    ("stride", 16), ("row_stride", 16), ("indexed", 1), ("is_2d", 1),
    ("tail_agnostic", 1), ("mask_agnostic", 1), ("saturating", 1),
    ("predicate_mask", 8), ("data_type", 8)
};
var numericFields = new (string Name, int Width)[]
{
    ("abi_version", 16), ("profile_id", 8), ("element_type", 8), ("accumulator_type", 8),
    ("publish_format", 8), ("signedness", 8), ("widening_rule", 8), ("multiply_rule", 8),
    ("add_rule", 8), ("rounding_mode", 8), ("saturation_mode", 8), ("overflow_mode", 8),
    ("nan_policy", 8), ("infinity_policy", 8), ("denormal_policy", 8),
    ("reproducibility_mode", 8), ("exception_policy", 8), ("fingerprint", 64)
};
var layoutFields = new (string Name, int Width)[]
{
    ("abi_version", 16), ("profile_id", 8), ("operation_kind", 8), ("source_addressing", 8),
    ("secondary_addressing", 8), ("destination_addressing", 8), ("k_iteration_order", 8),
    ("transpose_permutation", 8), ("transpose_alias_policy", 8), ("fingerprint", 64)
};
List<HwPortContract> ports = [new("opcode", HwPortDirection.Input, u16), new("payload_valid", HwPortDirection.Output, bit)];
foreach ((string name, int width) in instructionFields)
{
    ports.Add(new HwPortContract($"{name}_in", HwPortDirection.Input, new HwBitVectorType(width)));
    ports.Add(new HwPortContract($"{name}_out", HwPortDirection.Output, new HwBitVectorType(width)));
}
foreach ((string prefix, (string Name, int Width)[] fields) in new[] { ("numeric_policy", numericFields), ("layout_policy", layoutFields) })
{
    ports.Add(new HwPortContract($"{prefix}_valid_in", HwPortDirection.Input, bit));
    ports.Add(new HwPortContract($"{prefix}_valid_out", HwPortDirection.Output, bit));
    foreach ((string name, int width) in fields)
    {
        ports.Add(new HwPortContract($"{prefix}_{name}_in", HwPortDirection.Input, new HwBitVectorType(width)));
        ports.Add(new HwPortContract($"{prefix}_{name}_out", HwPortDirection.Output, new HwBitVectorType(width)));
    }
}
List<HwNode> nodes = [];
string[] equals = new string[selected.Length];
for (int i = 0; i < selected.Length; i++)
{
    string id = $"opcode_eq_{selected[i]:X4}";
    equals[i] = id;
    nodes.Add(new HwConstantNode($"opcode_const_{selected[i]:X4}", u16,
        Convert.ToString(selected[i], 2).PadLeft(16, '0'), Origin(modelPath, type, member)));
    nodes.Add(new HwOperationNode(id, "eq", ["opcode", $"opcode_const_{selected[i]:X4}"], bit,
        Origin: Origin(modelPath, type, member)));
}
List<string> terms = equals.ToList();
int reduction = 0;
while (terms.Count > 1)
{
    List<string> next = [];
    for (int i = 0; i < terms.Count; i += 2)
    {
        if (i + 1 == terms.Count) { next.Add(terms[i]); continue; }
        string id = $"selector_or_{reduction++:D3}";
        nodes.Add(new HwOperationNode(id, "or", [terms[i], terms[i + 1]], bit,
            Origin: Origin(modelPath, type, member)));
        next.Add(id);
    }
    terms = next;
}
nodes.Add(new HwOutputDriveNode("drive_payload_valid", "payload_valid", terms[0], Origin(modelPath, type, member)));
foreach ((string name, _) in instructionFields)
{
    var location = name switch
    {
        "primary_pointer" => (810, 30), "secondary_pointer" => (811, 30), "stream_length" => (812, 30),
        "stride" => (813, 30), "row_stride" => (814, 30), "indexed" => (815, 30), "is_2d" => (816, 30),
        "tail_agnostic" => (817, 30), "mask_agnostic" => (818, 30), "saturating" => (819, 30),
        "predicate_mask" => (820, 30), "data_type" => (821, 30), _ => throw new InvalidDataException(name)
    };
    nodes.Add(new HwOutputDriveNode($"drive_{name}", $"{name}_out", $"{name}_in", Origin(modelPath, type, member, location.Item1, location.Item2)));
}
foreach ((string prefix, (string Name, int Width)[] fields) in new[] { ("numeric_policy", numericFields), ("layout_policy", layoutFields) })
{
    string validId = $"{prefix}_valid_and_selector";
    int line = prefix == "numeric_policy" ? 823 : 824;
    nodes.Add(new HwOperationNode(validId, "and", [terms[0], $"{prefix}_valid_in"], bit,
        Origin: Origin(modelPath, type, member, line, 13)));
    nodes.Add(new HwOutputDriveNode($"drive_{prefix}_valid", $"{prefix}_valid_out", validId, Origin(modelPath, type, member, line, 13)));
    foreach ((string name, _) in fields)
        nodes.Add(new HwOutputDriveNode($"drive_{prefix}_{name}", $"{prefix}_{name}_out", $"{prefix}_{name}_in", Origin(modelPath, type, member, line, 13)));
}

HwPortContract[] portArray = ports.ToArray();
HwHardwareContract contract = new("hybridcpu.extension-payload-projection.active.v1",
    HwModuleKind.Combinational, portArray, new HwTimingContract(0, 1));
HwModule module = new("extension_payload_projection", "ExtensionPayloadProjection", portArray, nodes, [],
    contract, Origin(modelPath, type, member, 795, 24));
HwDesign design = new("hwir/v0.1", module.Id, [module],
    new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "CircuitWeave.HWIR"), []);
HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(design);
if (!validation.Accepted || validation.Validated is null)
    throw new InvalidOperationException(string.Join("\n", validation.Diagnostics.Select(x => $"{x.Code}: {x.Message}")));
CanonicalHwirSerializer serializer = new();
byte[] canonical = serializer.Serialize(validation.Validated);
HwDesign roundTrip = serializer.Deserialize(canonical);
if (serializer.ComputeSha256(roundTrip) != validation.Validated.CanonicalDigest)
    throw new InvalidDataException("Canonical HWIR round-trip digest mismatch.");
HardwareMlirModule mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(validation.Validated,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));

Dictionary<string, BigInteger> constants = nodes.OfType<HwConstantNode>()
    .ToDictionary(x => x.Id, x => new BigInteger(Convert.ToInt64(x.BitPattern, 2)), StringComparer.Ordinal);
Dictionary<string, HwOperationNode> ops = nodes.OfType<HwOperationNode>().ToDictionary(x => x.Id, StringComparer.Ordinal);
Dictionary<string, string> outputValues = nodes.OfType<HwOutputDriveNode>().ToDictionary(x => x.OutputPort, x => x.Value, StringComparer.Ordinal);
Dictionary<string, BigInteger> Evaluate(ushort opcode, int salt, JsonElement? projectionSample = null)
{
    Dictionary<string, BigInteger> values = new(constants, StringComparer.Ordinal) { ["opcode"] = opcode };
    foreach ((string name, int width) in instructionFields)
        values[$"{name}_in"] = Sample(width, name, opcode, salt);
    foreach ((string prefix, (string Name, int Width)[] fields) in new[] { ("numeric_policy", numericFields), ("layout_policy", layoutFields) })
    {
        values[$"{prefix}_valid_in"] = ((opcode + salt + (prefix == "numeric_policy" ? 1 : 0)) & 1);
        foreach ((string name, int width) in fields)
            values[$"{prefix}_{name}_in"] = Sample(width, prefix + name, opcode, salt);
    }
    if (projectionSample is JsonElement sample)
    {
        var instructionNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["primary_pointer"] = "PrimaryPointer", ["secondary_pointer"] = "SecondaryPointer",
            ["stream_length"] = "StreamLength", ["stride"] = "Stride", ["row_stride"] = "RowStride",
            ["indexed"] = "Indexed", ["is_2d"] = "Is2D", ["tail_agnostic"] = "TailAgnostic",
            ["mask_agnostic"] = "MaskAgnostic", ["saturating"] = "Saturating",
            ["predicate_mask"] = "PredicateMask", ["data_type"] = "DataType"
        };
        foreach ((string port, string property) in instructionNames)
            values[$"{port}_in"] = JsonBits(sample.GetProperty("instruction").GetProperty(property), port == "indexed" || port == "is_2d" || port == "tail_agnostic" || port == "mask_agnostic" || port == "saturating" ? 1 : instructionFields.Single(x => x.Name == port).Width);
        foreach ((string prefix, (string Name, int Width)[] fields) in new[] { ("numeric_policy", numericFields), ("layout_policy", layoutFields) })
        {
            JsonElement policy = sample.GetProperty(prefix == "numeric_policy" ? "numericPolicy" : "layoutPolicy");
            values[$"{prefix}_valid_in"] = BigInteger.One;
            foreach ((string name, int width) in fields)
            {
                string property = string.Concat(name.Split('_').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
                if (name == "nan_policy") property = "NaNPolicy";
                values[$"{prefix}_{name}_in"] = JsonBits(policy.GetProperty(property), width);
            }
        }
    }
    foreach (HwOperationNode op in ops.Values)
    {
        BigInteger a = values[op.Operands[0]], b = values.Count > 0 && op.Operands.Count > 1 ? values[op.Operands[1]] : BigInteger.Zero;
        values[op.Id] = op.Opcode switch
        {
            "eq" => a == b ? BigInteger.One : BigInteger.Zero,
            "or" => (a | b) & BigInteger.One,
            "and" => (a & b) & BigInteger.One,
            _ => throw new NotSupportedException(op.Opcode)
        };
    }
    return values;
}
static BigInteger JsonBits(JsonElement value, int width)
{
    BigInteger parsed = value.ValueKind switch
    {
        JsonValueKind.True => BigInteger.One,
        JsonValueKind.False => BigInteger.Zero,
        JsonValueKind.Number => new BigInteger(value.GetUInt64()),
        _ => throw new InvalidDataException($"Unexpected serialized hardware field kind {value.ValueKind}.")
    };
    if (parsed < 0 || parsed >= (BigInteger.One << width)) throw new InvalidDataException($"Serialized field exceeds {width}-bit ABI width.");
    return parsed;
}
BigInteger Sample(int width, string label, ushort opcode, int salt)
{
    byte[] hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{label}|{opcode}|{salt}"));
    BigInteger value = new(hash, isUnsigned: true, isBigEndian: true);
    return value & ((BigInteger.One << width) - 1);
}
int compared = 0;
int fieldwiseChecks = 0;
foreach (ushort opcode in Enumerable.Range(0, 65536).Select(x => (ushort)x))
{
    bool expected = Array.BinarySearch(selected, opcode) >= 0;
    for (int salt = 0; salt < 2; salt++)
    {
        Dictionary<string, BigInteger> values = Evaluate(opcode, salt);
        if ((values[terms[0]] != BigInteger.Zero) != expected) throw new InvalidDataException($"Selector HWIR mismatch at 0x{opcode:X4}.");
        if (expected)
        {
            foreach ((string name, _) in instructionFields)
            {
                if (values[outputValues[$"{name}_out"]] != values[$"{name}_in"])
                    throw new InvalidDataException($"Payload field projection mismatch: {name}, opcode 0x{opcode:X4}.");
                fieldwiseChecks++;
            }
            foreach ((string prefix, (string Name, int Width)[] fields) in new[] { ("numeric_policy", numericFields), ("layout_policy", layoutFields) })
            {
                BigInteger validExpected = values[$"{prefix}_valid_in"];
                if (values[outputValues[$"{prefix}_valid_out"]] != validExpected)
                    throw new InvalidDataException($"Policy validity projection mismatch: {prefix}, opcode 0x{opcode:X4}.");
                foreach ((string name, _) in fields)
                {
                    if (validExpected != BigInteger.Zero && values[outputValues[$"{prefix}_{name}_out"]] != values[$"{prefix}_{name}_in"])
                        throw new InvalidDataException($"Policy field projection mismatch: {prefix}.{name}, opcode 0x{opcode:X4}.");
                    if (validExpected != BigInteger.Zero) fieldwiseChecks++;
                }
            }
        }
        else if (values[outputValues["numeric_policy_valid_out"]] != BigInteger.Zero ||
                 values[outputValues["layout_policy_valid_out"]] != BigInteger.Zero)
            throw new InvalidDataException($"Unselected opcode exposed a policy at 0x{opcode:X4}.");
        compared++;
    }
}
JsonElement sourceSample = root.GetProperty("selectedProjectionSample");
ushort sampleOpcode = sourceSample.GetProperty("opcode").GetUInt16();
if (Array.BinarySearch(selected, sampleOpcode) < 0)
    throw new InvalidDataException("Captured C# projection sample opcode is not selected.");
Dictionary<string, BigInteger> exactModelValues = Evaluate(sampleOpcode, 99, sourceSample);
foreach ((string port, string property) in new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["primary_pointer"] = "PrimaryPointer", ["secondary_pointer"] = "SecondaryPointer",
    ["stream_length"] = "StreamLength", ["stride"] = "Stride", ["row_stride"] = "RowStride",
    ["indexed"] = "Indexed", ["is_2d"] = "Is2D", ["tail_agnostic"] = "TailAgnostic",
    ["mask_agnostic"] = "MaskAgnostic", ["saturating"] = "Saturating",
    ["predicate_mask"] = "PredicateMask", ["data_type"] = "DataType"
})
    if (exactModelValues[outputValues[$"{port}_out"]] != JsonBits(sourceSample.GetProperty("instruction").GetProperty(property), instructionFields.Single(x => x.Name == port).Width))
        throw new InvalidDataException($"HWIR differs from actual C# projected payload field {property}.");
foreach ((string prefix, (string Name, int Width)[] fields) in new[] { ("numeric_policy", numericFields), ("layout_policy", layoutFields) })
{
    JsonElement policy = sourceSample.GetProperty(prefix == "numeric_policy" ? "numericPolicy" : "layoutPolicy");
    if (exactModelValues[outputValues[$"{prefix}_valid_out"]] != BigInteger.One) throw new InvalidDataException($"HWIR lost actual C# {prefix} presence.");
    foreach ((string name, int width) in fields)
    {
        string property = name == "nan_policy" ? "NaNPolicy" : string.Concat(name.Split('_').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        if (exactModelValues[outputValues[$"{prefix}_{name}_out"]] != JsonBits(policy.GetProperty(property), width))
            throw new InvalidDataException($"HWIR differs from actual C# projected field {prefix}.{property}.");
    }
}

string outPath = args[1];
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
string snapshotPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath))!, "payload-projection-hwir.canonical.json");
File.WriteAllBytes(snapshotPath, canonical);
string mlirPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath))!, "payload-projection.mlir");
File.WriteAllText(mlirPath, mlir.Text, new System.Text.UTF8Encoding(false));
string sourceMapPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath))!, "payload-projection-hwir-source-map.json");
File.WriteAllText(sourceMapPath, JsonSerializer.Serialize(new
{
    schema = "circuitweave.processor.hwir-source-map.v1",
    moduleId = module.Id,
    symbols = new[]
    {
        new { symbolId = "M:YAKSys_Hybrid_CPU.Core.Decoder.ExtensionPayloadDecoder.TryDecode(YAKSys_Hybrid_CPU.Core.Decoder.RawSlot@,YAKSys_Hybrid_CPU.Arch.Generated.GeneratedIsaDescriptor@,HybridCPU_ISE.Arch.InstructionSlotMetadata,System.Nullable{YAKSys_Hybrid_CPU.Core.Pipeline.MicroOps.VectorInstructionPayload}@,YAKSys_Hybrid_CPU.Core.Decoder.DecodeFailure@)", role = "primary", modelCommit,
            modelPath, line = 795, column = 24, sourceSha256 = "011180c77eb0f82795a8e36abacd560d35bcf91a2a771b630fd93f7a51c226f2" },
        new { symbolId = "M:YAKSys_Hybrid_CPU.Arch.OpcodeRegistry.RequiresVectorPayloadProjection(System.UInt32)", role = "dependency-body", modelCommit,
            modelPath = "HybridCPU_ISE/NonRTL/Arch/OpcodeInfo.Registry.Helpers.cs", line = 110, column = 28,
            sourceSha256 = "b66a11990d893dfa7685e8c7ab187b9ee476096826f2e8161f1f8356e6d6d642" }
    },
    dependencySources = new[]
    {
        new { path = "HybridCPU_ISE/NonRTL/Arch/OpcodeInfo.Registry.Data.cs", sha256 = "e1745d6b10bbb7863e2f9b65447a2bb2d7bf815ebc835a2d49294a3bec4af31e" },
        new { path = "HybridCPU_ISE/NonRTL/Arch/OpcodeInfo.Types.cs", sha256 = "412e1a5229f5cf0faae3a23f12e0dc127efe610bb6a64a4c48d909963c547b4d" },
        new { path = "HybridCPU_ISE/NonRTL/Arch/Generated/GeneratedIsaShadowCatalog.g.cs", sha256 = "ab05dd1612a8abd41a5c6ca2b39b715d410191319d5107fd528dfb2b1d5fa8eb" },
        new { path = "HybridCPU_ISE/NonRTL/Arch/Generated/GeneratedIsaOpcodeValues.g.cs", sha256 = "4ad1d049514cbb2f95290c7aeb16466d99fec5d7fa3950cf38f8322783185fa6" },
        new { path = "HybridCPU_ISE/NonRTL/Arch/Compat/VLIW_Instruction.Layout.cs", sha256 = "f1a2aab26e1360ee6192de3405c130dd5a19aa3d7c4f4f55769bbdc6b295dc2c" },
        new { path = "HybridCPU_ISE/NonRTL/Arch/Compat/VLIW_Instruction.Flags.cs", sha256 = "e4aa10d3a79bb9dbda1d9543b79e1da00f5896db9a353e2b12cf2a0141fe4907" },
        new { path = "HybridCPU_ISE/CloseToHSL/Core/Contracts/CompilerTransport/InstructionSlotMetadata.cs", sha256 = "a5471ca3fea536b1cc80a90d6fddf4c13fa6b3ea668c2de6d349a2c7f98f6986" },
        new { path = "HybridCPU_ISE/CloseToHSL/Core/Pipeline/MicroOps/IR/InstructionIR.cs", sha256 = "f4fe76b86b0b69da7e03fedf2c0ec9b2d07f513fa894a4838f07dc01b3d9a428" },
        new { path = "HybridCPU_ISE/CloseToHSL/Core/ISA/Instructions/NonVmx/Lanes00_03Vector/MatrixTile/MatrixTileNumericPolicyAbi.cs", sha256 = "c1e6b4b9b48c9acec6ff773fce5798a453b84e1f8181a05d574074980b2698e9" },
        new { path = "HybridCPU_ISE/CloseToHSL/Core/ISA/Instructions/NonVmx/Lanes00_03Vector/MatrixTile/MatrixTileLayoutPolicyAbi.cs", sha256 = "980149fd25a5a8a54b9222bcc9a2ea0850ff139172d5e98a093b547a435a919d" }
    },
    releaseCscSourceInputCount = 12,
    descriptorParameterUsed = false,
    allNodesCarryPrimaryOrigin = true
}, new JsonSerializerOptions { WriteIndented = true }) + "\n");
var receipt = new
{
    schema = "circuitweave.processor.vector-payload-projection-hwir-receipt.v2",
    status = "PASS_ACTIVE_DIRTY_FULL_PAYLOAD_AND_POLICY_PROJECTION_Hwir_AND_EXHAUSTIVE_16BIT_CHECK",
    sourceModelCommit = modelCommit,
    sourceModelWorkingTreeDirty = true,
    sourceBytesCapturedInReleaseCscClosure = true,
    pinnedGoldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9",
    pinnedGoldenSelectorSourcesPresent = false,
    sourceModelPath = modelPath,
    sourceInputSha256 = "011180c77eb0f82795a8e36abacd560d35bcf91a2a771b630fd93f7a51c226f2",
    selectorHelperSha256 = "b66a11990d893dfa7685e8c7ab187b9ee476096826f2e8161f1f8356e6d6d642",
    selectorProbePath = Path.GetFullPath(args[0]),
    selectorProbeSha256 = probeSha,
    capturedReleaseAssemblySha256 = root.GetProperty("modelAssemblySha256").GetString(),
    independentSourceProjectionReceipt = "artifacts/processor-20261114/vector-payload-projection-active-v1/receipt.json",
    independentSourceProjectionReceiptSha256 = "89e528f7a49f9460c11cc64d37292b1160206b9737e6e5d04d97e11eb3e5cd5d",
    selectedOpcodeCount = selected.Length,
    inputDomainSize = compared,
    validatorAccepted = validation.Accepted,
    validatorDiagnostics = validation.Diagnostics,
    canonicalDigest = validation.Validated.CanonicalDigest,
    canonicalSha256 = Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant(),
    canonicalSnapshotPath = Path.GetFullPath(snapshotPath),
    canonicalSnapshotSha256 = Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant(),
    mlirPath = Path.GetFullPath(mlirPath),
    mlirSha256 = mlir.ContentDigest,
    mlirFileSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(mlirPath))).ToLowerInvariant(),
    sourceMapPath = Path.GetFullPath(sourceMapPath),
    sourceMapSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sourceMapPath))).ToLowerInvariant(),
    canonicalRoundTrip = true,
    independentlyEvaluatedInputs = compared,
    independentExpected = "selected opcode set exhaustively reflected from active Release decoder; graph fieldwise checks and one exact projection vector compared with reflected C# record outputs",
    nodeCount = nodes.Count,
    portCount = portArray.Length,
    instructionFieldCount = instructionFields.Length,
    numericPolicyFieldCount = numericFields.Length,
    layoutPolicyFieldCount = layoutFields.Length,
    fieldwiseProjectionChecks = fieldwiseChecks,
    exactCSharpProjectionSampleChecks = instructionFields.Length + numericFields.Length + layoutFields.Length + 2,
    moduleId = module.Id,
    instanceIds = Array.Empty<string>(),
    limitations = new[]
    {
        "Active dirty source only; selector files are absent from pinned Golden.",
        "HWIR represents nullable policy presence as valid sidebands and enumerated fields as source-width bytes; it does not validate policy values or execute MatrixTile.",
        "RTL still not emitted; no clock/cycle semantics and no Studio load."
    }
};
File.WriteAllText(outPath, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine($"PASS payload-projection-HWIR nodes={nodes.Count} ports={portArray.Length} opcodes={selected.Length} exhaustive={compared} canonical={validation.Validated.CanonicalDigest}");
return 0;
