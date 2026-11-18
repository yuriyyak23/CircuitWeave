using System.Reflection;
using System.Text.Json;

static Type NeedType(Assembly assembly, string fullName) =>
    assembly.GetType(fullName, throwOnError: true)!;

static object? Get(Type type, object? instance, string name)
{
    var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
    if (property is not null) return property.GetValue(instance);
    var field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
    return field?.GetValue(instance) ?? throw new MissingMemberException(type.FullName, name);
}

static void Set(Type type, object instance, string name, object? value)
{
    var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
    if (property?.SetMethod is not null)
    {
        property.SetValue(instance, value);
        return;
    }
    var field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
    if (field is null) throw new MissingMemberException(type.FullName, name);
    field.SetValue(instance, value);
}

static Dictionary<string, object?> SerializableRecordValues(object instance)
{
    return instance.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .ToDictionary(property => property.Name, property =>
        {
            var value = property.GetValue(instance);
            if (value is null) return null;
            var valueType = value.GetType();
            return valueType.IsEnum ? Convert.ToByte(value) : value;
        }, StringComparer.Ordinal);
}

static object NewPolicy(Type type, ushort abiVersion, ulong fingerprint)
{
    var constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
        .OrderByDescending(candidate => candidate.GetParameters().Length).First();
    var values = constructor.GetParameters().Select(parameter =>
    {
        var parameterType = parameter.ParameterType;
        if (parameterType == typeof(ushort)) return (object)abiVersion;
        if (parameterType == typeof(ulong)) return fingerprint;
        if (parameterType.IsEnum) return Enum.ToObject(parameterType, 1);
        if (parameterType == typeof(bool)) return true;
        throw new InvalidOperationException($"Unsupported policy constructor field {parameterType.FullName}");
    }).ToArray();
    return constructor.Invoke(values);
}

if (args.Length != 1) throw new ArgumentException("Expected the captured Release HybridCPU_ISE.dll path.");
var modelAssemblyPath = Path.GetFullPath(args[0]);
var modelAssembly = Assembly.LoadFrom(modelAssemblyPath);

var registryType = NeedType(modelAssembly, "YAKSys_Hybrid_CPU.Arch.OpcodeRegistry");
var opcodes = (Array)Get(registryType, null, "Opcodes")!;
var isVector = registryType.GetMethods(BindingFlags.Public | BindingFlags.Static)
    .Single(method => method.Name == "IsVectorOp" && method.GetParameters()[0].ParameterType == typeof(uint));
var isConfigSingleton = registryType.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
    .Single(method => method.Name == "IsVectorConfigSystemSingletonOpcode" && method.GetParameters()[0].ParameterType == typeof(uint));
var requiresProjection = registryType.GetMethod("RequiresVectorPayloadProjection", BindingFlags.Public | BindingFlags.Static)!;

var enumType = modelAssembly.GetTypes().Single(type => type.IsEnum && type.FullName?.EndsWith("CPU_Core+InstructionsEnum", StringComparison.Ordinal) == true);
var vload = Convert.ToUInt32(Enum.Parse(enumType, "VLOAD"));
var vstore = Convert.ToUInt32(Enum.Parse(enumType, "VSTORE"));

var rawSlotType = NeedType(modelAssembly, "YAKSys_Hybrid_CPU.Core.Decoder.RawSlot");
var rawSlotConstructor = rawSlotType.GetConstructors().Single();
var instructionType = NeedType(modelAssembly, "HybridCPU_ISE.Arch.VLIW_Instruction");
var instruction = Activator.CreateInstance(instructionType)!;
var expectedFields = new Dictionary<string, object>
{
    ["PrimaryPointer"] = 0x0102030405060708UL,
    ["SecondaryPointer"] = 0x1112131415161718UL,
    ["StreamLength"] = 0x21222324U,
    ["Stride"] = (ushort)0x313,
    ["RowStride"] = (ushort)0x414,
    ["Indexed"] = true,
    ["Is2D"] = false,
    ["TailAgnostic"] = true,
    ["MaskAgnostic"] = false,
    ["Saturating"] = true,
    ["PredicateMask"] = (byte)0x51,
    ["DataType"] = (byte)0x62,
};
var inputFieldNames = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["PrimaryPointer"] = "DestSrc1Pointer",
    ["SecondaryPointer"] = "Src2Pointer",
    ["StreamLength"] = "StreamLength",
    ["Stride"] = "Stride",
    ["RowStride"] = "RowStride",
    ["Indexed"] = "Indexed",
    ["Is2D"] = "Is2D",
    ["TailAgnostic"] = "TailAgnostic",
    ["MaskAgnostic"] = "MaskAgnostic",
    ["Saturating"] = "Saturating",
    ["PredicateMask"] = "PredicateMask",
    ["DataType"] = "DataType",
};
foreach (var (payloadName, inputName) in inputFieldNames)
    Set(instructionType, instruction, inputName, expectedFields[payloadName]);

var descriptorType = NeedType(modelAssembly, "YAKSys_Hybrid_CPU.Arch.Generated.GeneratedIsaDescriptor");
var defaultDescriptor = Activator.CreateInstance(descriptorType)!;
var metadataType = NeedType(modelAssembly, "HybridCPU_ISE.Arch.InstructionSlotMetadata");
var metadataDefault = Get(metadataType, null, "Default")!;
var decoderType = NeedType(modelAssembly, "YAKSys_Hybrid_CPU.Core.Decoder.ExtensionPayloadDecoder");
var tryDecode = decoderType.GetMethod("TryDecode", BindingFlags.Public | BindingFlags.Static)!;
var payloadType = NeedType(modelAssembly, "YAKSys_Hybrid_CPU.Core.Pipeline.MicroOps.VectorInstructionPayload");

var checkedOpcodes = 0;
var selectorTrue = 0;
var productionSelected = 0;
var productionNotSelected = 0;
var registryOpcodeValues = new HashSet<uint>();
var registryMnemonics = new Dictionary<uint, string>();
var selectedOpcodeRows = new List<object>();
var registrySelected = 0;
foreach (var opcodeInfo in opcodes)
{
    var opcode = Convert.ToUInt32(Get(opcodeInfo!.GetType(), opcodeInfo, "OpCode"));
    registryOpcodeValues.Add(opcode);
    registryMnemonics[opcode] = (string)Get(opcodeInfo.GetType(), opcodeInfo, "Mnemonic")!;
    if ((bool)isVector.Invoke(null, [opcode])!) registrySelected++;
}

for (uint opcode = 0; opcode <= ushort.MaxValue; opcode++)
{
    var vector = (bool)isVector.Invoke(null, [opcode])!;
    var singleton = (bool)isConfigSingleton.Invoke(null, [opcode])!;
    var expectedSelection = !singleton && (vector || opcode == vload || opcode == vstore);
    var actualSelection = (bool)requiresProjection.Invoke(null, [opcode])!;
    if (actualSelection != expectedSelection)
        throw new InvalidOperationException($"Selector mismatch for opcode 0x{opcode:X4}: expected {expectedSelection}, actual {actualSelection}");

    var slot = rawSlotConstructor.Invoke([0, instruction, (ushort)opcode, 0UL, 0UL, 0UL, 0UL]);
    var invocation = new object?[] { slot, defaultDescriptor, metadataDefault, null, null };
    var returned = (bool)tryDecode.Invoke(null, invocation)!;
    if (!returned || invocation[4] is not null)
        throw new InvalidOperationException($"TryDecode did not return success/null failure for opcode 0x{opcode:X4}");

    if (expectedSelection)
    {
        selectorTrue++;
        productionSelected++;
        selectedOpcodeRows.Add(new { value = opcode, hex = $"0x{opcode:X4}", mnemonic = registryMnemonics.GetValueOrDefault(opcode, "<unregistered>") });
        var payload = invocation[3] ?? throw new InvalidOperationException($"Selected opcode 0x{opcode:X4} produced null payload");
        foreach (var (name, expected) in expectedFields)
        {
            var actual = Get(payloadType, payload, name);
            if (!Equals(expected, actual))
                throw new InvalidOperationException($"Payload field {name} mismatch for opcode 0x{opcode:X4}: {actual} != {expected}");
        }
        if (Get(payloadType, payload, "MatrixTileNumericPolicy") is not null ||
            Get(payloadType, payload, "MatrixTileLayoutPolicy") is not null)
            throw new InvalidOperationException("Null MatrixTile policies did not remain null in the projection.");
    }
    else
    {
        productionNotSelected++;
        if (invocation[3] is not null)
            throw new InvalidOperationException($"Non-selected opcode 0x{opcode:X4} produced a vector payload");
    }
    checkedOpcodes++;
}

if ((bool)requiresProjection.Invoke(null, [0x1_0000U])! ||
    (bool)requiresProjection.Invoke(null, [uint.MaxValue])!)
    throw new InvalidOperationException("Out-of-range unknown opcode unexpectedly selected.");

var firstSelected = registryOpcodeValues.FirstOrDefault(opcode => (bool)requiresProjection.Invoke(null, [opcode])!);
if (!registryOpcodeValues.Any(opcode => (bool)requiresProjection.Invoke(null, [opcode])!))
    throw new InvalidOperationException("Registry contains no selected vector payload opcode.");
var numericType = NeedType(modelAssembly, "YAKSys_Hybrid_CPU.CloseToHSL.Core.ISA.Instructions.NonVmx.Lanes00_03Vector.MatrixTile.MatrixTileNumericPolicy");
var layoutType = NeedType(modelAssembly, "YAKSys_Hybrid_CPU.CloseToHSL.Core.ISA.Instructions.NonVmx.Lanes00_03Vector.MatrixTile.MatrixTileLayoutPolicy");
var numericPolicy = NewPolicy(numericType, 0x1357, 0x0123456789ABCDEFUL);
var layoutPolicy = NewPolicy(layoutType, 0x2468, 0xFEDCBA9876543210UL);
var metadataWithPolicies = metadataDefault;
Set(metadataType, metadataWithPolicies, "MatrixTileNumericPolicy", numericPolicy);
Set(metadataType, metadataWithPolicies, "MatrixTileLayoutPolicy", layoutPolicy);
var policySlot = rawSlotConstructor.Invoke([0, instruction, (ushort)firstSelected, 0UL, 0UL, 0UL, 0UL]);
var policyInvocation = new object?[] { policySlot, defaultDescriptor, metadataWithPolicies, null, null };
if (!(bool)tryDecode.Invoke(null, policyInvocation)! || policyInvocation[4] is not null || policyInvocation[3] is null)
    throw new InvalidOperationException("Selected opcode failed while carrying MatrixTile policies.");
if (!Equals(Get(payloadType, policyInvocation[3], "MatrixTileNumericPolicy"), numericPolicy) ||
    !Equals(Get(payloadType, policyInvocation[3], "MatrixTileLayoutPolicy"), layoutPolicy))
    throw new InvalidOperationException("MatrixTile policies were not copied exactly.");

Console.WriteLine(JsonSerializer.Serialize(new
{
    status = "PASS_ACTIVE_RELEASE_SELECTOR_AND_PAYLOAD_PROJECTION",
    modelAssemblyPath,
    modelAssemblySha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(modelAssemblyPath))).ToLowerInvariant(),
    registeredOpcodeCount = opcodes.Length,
    registeredVectorOpcodeCount = registrySelected,
    checkedOpcodeValues = checkedOpcodes,
    selectedOpcodeValues = selectorTrue,
    nonSelectedOpcodeValues = productionNotSelected,
    outOfRangeUnknownOpcodesChecked = 2,
    projectedInstructionFields = expectedFields.Keys.Order(StringComparer.Ordinal).ToArray(),
    selectedOpcodes = selectedOpcodeRows.OrderBy(row => (uint)row.GetType().GetProperty("value")!.GetValue(row)!).ToArray(),
    projectedInstructionFieldCount = expectedFields.Count,
    nullablePoliciesChecked = 2,
    nonNullPolicyRoundTripChecks = 2,
    descriptorWasDefault = true,
    selectedProjectionSample = new
    {
        opcode = firstSelected,
        instruction = expectedFields,
        numericPolicy = SerializableRecordValues(numericPolicy),
        layoutPolicy = SerializableRecordValues(layoutPolicy),
    },
    modelConfiguration = "Release",
    goldenParity = "NOT_AVAILABLE_SOURCE_FILES_ABSENT_FROM_PINNED_GOLDEN",
}, new JsonSerializerOptions { WriteIndented = true }));
