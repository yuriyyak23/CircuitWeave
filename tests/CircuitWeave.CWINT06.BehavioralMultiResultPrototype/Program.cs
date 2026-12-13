using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;

const string fixture = """
public static class Fixture
{
    public static (byte Result, bool Carry, bool AuxCarry, bool Zero, bool Sign, bool Parity)
        AddWithFlags(byte a, byte b, bool carryIn) =>
        (
            (byte)(a + b + (carryIn ? 1 : 0)),
            a + b + (carryIn ? 1 : 0) > 255,
            (a & 15) + (b & 15) + (carryIn ? 1 : 0) > 15,
            (byte)(a + b + (carryIn ? 1 : 0)) == 0,
            ((byte)(a + b + (carryIn ? 1 : 0)) & 128) != 0,
            ((((int)(byte)(a + b + (carryIn ? 1 : 0))) ^
              ((int)(byte)(a + b + (carryIn ? 1 : 0)) >> 1) ^
              ((int)(byte)(a + b + (carryIn ? 1 : 0)) >> 2) ^
              ((int)(byte)(a + b + (carryIn ? 1 : 0)) >> 3) ^
              ((int)(byte)(a + b + (carryIn ? 1 : 0)) >> 4) ^
              ((int)(byte)(a + b + (carryIn ? 1 : 0)) >> 5) ^
              ((int)(byte)(a + b + (carryIn ? 1 : 0)) >> 6) ^
              ((int)(byte)(a + b + (carryIn ? 1 : 0)) >> 7)) & 1) == 0
        );

    public static (byte Result, bool Carry) WithUnusedMiddle(byte a, ushort unusedMiddle, byte b) =>
        ((byte)(a + b), a + b > 255);

    public static (byte Result, bool Carry) Effectful(byte a, byte b) =>
        (Touch(a + b), false);

    public static byte Touch(int value) => (byte)value;

    public readonly struct Wrapped
    {
        public static Wrapped operator +(Wrapped left, Wrapped right) => left;
        public static bool operator >(Wrapped left, Wrapped right) => false;
        public static bool operator <(Wrapped left, Wrapped right) => false;
    }

    public static (int Result, bool Carry) UnsupportedNonScalar(Wrapped a, Wrapped b) =>
        (a + b > a ? 1 : 0, false);
}
""";

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static CSharpCompilation Compile(string source, out byte[] pe)
{
    var tree = CSharpSyntaxTree.ParseText(source,
        new CSharpParseOptions(LanguageVersion.Preview), path: "SyntheticMultiResultFixture.cs");
    string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
        throw new InvalidOperationException("Trusted platform assembly list is unavailable."))
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    MetadataReference[] references = referencePaths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    CSharpCompilation compilation = CSharpCompilation.Create("SyntheticMultiResultFixture",
        [tree], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release, checkOverflow: false));
    using var stream = new MemoryStream();
    EmitResult result = compilation.Emit(stream);
    Diagnostic[] errors = result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
    Require(result.Success, "Synthetic fixture failed to compile: " + string.Join(" | ", errors.Select(e => e.ToString())));
    pe = stream.ToArray();
    return compilation;
}

static IMethodSymbol Method(CSharpCompilation compilation, string name) =>
    compilation.GetTypeByMetadataName("Fixture")!.GetMembers(name).OfType<IMethodSymbol>().Single();

static ulong[] Evaluate(BehavioralMultiResultFunction function, params ulong[] arguments)
{
    var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Instructions)
    {
        ulong Operand(int index) => values[instruction.Operands[index]];
        ulong Mask(int width) => width == 64 ? ulong.MaxValue : (1UL << width) - 1;
        BigInteger Signed(ulong bits, BehavioralScalarType type) =>
            type.IsSigned && (bits & (1UL << (type.Width - 1))) != 0
                ? new BigInteger(bits) - (BigInteger.One << type.Width) : new BigInteger(bits);
        ulong result = instruction.Opcode switch
        {
            BehavioralOpcode.Argument => arguments[instruction.ArgumentOrdinal!.Value],
            BehavioralOpcode.Constant => (ulong)instruction.ConstantBits!.Value,
            BehavioralOpcode.Copy => Operand(0),
            BehavioralOpcode.Convert => Operand(0),
            BehavioralOpcode.Add => (ulong)((Signed(Operand(0), TypeOf(function, instruction.Operands[0])) +
                Signed(Operand(1), TypeOf(function, instruction.Operands[1]))) & Mask(instruction.Type.Width)),
            BehavioralOpcode.Subtract => (ulong)((Signed(Operand(0), TypeOf(function, instruction.Operands[0])) -
                Signed(Operand(1), TypeOf(function, instruction.Operands[1]))) & Mask(instruction.Type.Width)),
            BehavioralOpcode.Multiply => (ulong)((Signed(Operand(0), TypeOf(function, instruction.Operands[0])) *
                Signed(Operand(1), TypeOf(function, instruction.Operands[1]))) & Mask(instruction.Type.Width)),
            BehavioralOpcode.ShiftLeft => (Operand(0) << (int)(Operand(1) &
                (instruction.Type.Width == 64 ? 63UL : 31UL))) & Mask(instruction.Type.Width),
            BehavioralOpcode.ShiftRight => TypeOf(function, instruction.Operands[0]).IsSigned
                ? (ulong)(Signed(Operand(0), TypeOf(function, instruction.Operands[0])) >>
                    (int)(Operand(1) & (instruction.Type.Width == 64 ? 63UL : 31UL))) & Mask(instruction.Type.Width)
                : Operand(0) >> (int)(Operand(1) & (instruction.Type.Width == 64 ? 63UL : 31UL)),
            BehavioralOpcode.BitwiseAnd => Operand(0) & Operand(1),
            BehavioralOpcode.BitwiseOr => Operand(0) | Operand(1),
            BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
            BehavioralOpcode.Equal => Operand(0) == Operand(1) ? 1UL : 0UL,
            BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? 1UL : 0UL,
            BehavioralOpcode.LessThan => Signed(Operand(0), TypeOf(function, instruction.Operands[0])) <
                Signed(Operand(1), TypeOf(function, instruction.Operands[1])) ? 1UL : 0UL,
            BehavioralOpcode.LessThanOrEqual => Signed(Operand(0), TypeOf(function, instruction.Operands[0])) <=
                Signed(Operand(1), TypeOf(function, instruction.Operands[1])) ? 1UL : 0UL,
            BehavioralOpcode.GreaterThan => Signed(Operand(0), TypeOf(function, instruction.Operands[0])) >
                Signed(Operand(1), TypeOf(function, instruction.Operands[1])) ? 1UL : 0UL,
            BehavioralOpcode.GreaterThanOrEqual => Signed(Operand(0), TypeOf(function, instruction.Operands[0])) >=
                Signed(Operand(1), TypeOf(function, instruction.Operands[1])) ? 1UL : 0UL,
            BehavioralOpcode.UnaryPlus => Operand(0),
            BehavioralOpcode.Negate => (ulong)(-Signed(Operand(0), TypeOf(function, instruction.Operands[0])) & Mask(instruction.Type.Width)),
            BehavioralOpcode.OnesComplement => ~Operand(0) & Mask(instruction.Type.Width),
            BehavioralOpcode.LogicalNot => Operand(0) == 0 ? 1UL : 0UL,
            BehavioralOpcode.Select => Operand(0) != 0 ? Operand(1) : Operand(2),
            _ => throw new InvalidOperationException("Unsupported evaluator opcode: " + instruction.Opcode)
        };
        values.Add(instruction.Result, result & Mask(instruction.Type.Width));
    }
    return function.Outputs.Select(output => values[output.Value]).ToArray();
}

static BehavioralScalarType TypeOf(BehavioralMultiResultFunction function, string value)
{
    BehavioralInstruction instruction = function.Instructions.Single(item => item.Result == value);
    return instruction.Type;
}

static bool Validate(BehavioralMultiResultFunction function, out string? reason) =>
    new BehavioralMultiResultIrValidator().Validate(function, out reason);

static HwBitVectorType HwType(BehavioralScalarType type)
{
    bool known = type.ClrType switch
    {
        "bool" or "global::System.Boolean" => type.Width == 1 && !type.IsSigned && type.IsBoolean,
        "byte" or "global::System.Byte" => type.Width == 8 && !type.IsSigned && !type.IsBoolean,
        "sbyte" or "global::System.SByte" => type.Width == 8 && type.IsSigned && !type.IsBoolean,
        "short" or "global::System.Int16" => type.Width == 16 && type.IsSigned && !type.IsBoolean,
        "ushort" or "global::System.UInt16" or "char" or "global::System.Char" =>
            type.Width == 16 && !type.IsSigned && !type.IsBoolean,
        "int" or "global::System.Int32" => type.Width == 32 && type.IsSigned && !type.IsBoolean,
        "uint" or "global::System.UInt32" => type.Width == 32 && !type.IsSigned && !type.IsBoolean,
        "long" or "global::System.Int64" => type.Width == 64 && type.IsSigned && !type.IsBoolean,
        "ulong" or "global::System.UInt64" => type.Width == 64 && !type.IsSigned && !type.IsBoolean,
        _ => false
    };
    if (!known) throw new InvalidDataException("Synthetic HWIR bridge refused an unknown CLR scalar type.");
    return new HwBitVectorType(type.Width, type.IsSigned ? HwSignedness.Signed : HwSignedness.Unsigned);
}

static HwDesign MapToHwir(BehavioralMultiResultFunction function, string[] inputPorts,
    (int Ordinal, string ReturnName, string PortName, HwBitVectorType Type)[] outputBindings,
    string fixtureSha256)
{
    Require(Validate(function, out string? validationReason),
        "BIR bridge input failed validation: " + validationReason);
    if (inputPorts.Length != function.Parameters.Count ||
        inputPorts.Any(string.IsNullOrWhiteSpace) ||
        inputPorts.Distinct(StringComparer.Ordinal).Count() != inputPorts.Length ||
        outputBindings.Length != function.Outputs.Count ||
        outputBindings.Select(binding => binding.PortName).Any(string.IsNullOrWhiteSpace) ||
        outputBindings.Select(binding => binding.PortName).Distinct(StringComparer.Ordinal).Count() != outputBindings.Length ||
        inputPorts.Intersect(outputBindings.Select(binding => binding.PortName), StringComparer.Ordinal).Any())
        throw new InvalidDataException("Explicit ordered HWIR port bindings are absent, duplicated or miscounted.");

    var ports = new List<HwPortContract>();
    for (int i = 0; i < inputPorts.Length; i++)
        ports.Add(new(inputPorts[i], HwPortDirection.Input, HwType(function.Parameters[i])));
    for (int i = 0; i < outputBindings.Length; i++)
    {
        var binding = outputBindings[i];
        BehavioralMultiResultOutput output = function.Outputs[i];
        if (binding.Ordinal != i || output.Ordinal != i || binding.ReturnName != output.Name ||
            binding.Type != HwType(output.Type))
            throw new InvalidDataException("Explicit output binding ordinal/name/type differs from the exact BIR result.");
        ports.Add(new(binding.PortName, HwPortDirection.Output, binding.Type));
    }

    var nodes = new List<HwNode>();
    var signalByValue = new Dictionary<string, string>(StringComparer.Ordinal);
    var typeByValue = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
    BehavioralInstruction[] arguments = function.Instructions
        .Where(instruction => instruction.Opcode == BehavioralOpcode.Argument)
        .OrderBy(instruction => instruction.ArgumentOrdinal).ToArray();
    if (arguments.Any(instruction => instruction.ArgumentOrdinal is not int ordinal || ordinal < 0 ||
            ordinal >= function.Parameters.Count || instruction.Type != function.Parameters[ordinal]) ||
        arguments.Select(instruction => instruction.ArgumentOrdinal).Distinct().Count() != arguments.Length)
        throw new InvalidDataException("BIR argument ordinals are invalid, duplicated or mistyped.");

    foreach (BehavioralInstruction instruction in function.Instructions)
    {
        HwBitVectorType outputType = HwType(instruction.Type);
        if (instruction.Opcode == BehavioralOpcode.Argument)
        {
            int ordinal = instruction.ArgumentOrdinal ?? throw new InvalidDataException("Argument ordinal is missing.");
            if (ordinal >= inputPorts.Length || instruction.Type != function.Parameters[ordinal])
                throw new InvalidDataException("Argument ordinal/type does not match the ordered HWIR input list.");
            signalByValue.Add(instruction.Result, inputPorts[ordinal]);
            typeByValue.Add(instruction.Result, instruction.Type);
            continue;
        }

        string[] operands = instruction.Operands.Select(operand => signalByValue.TryGetValue(operand, out string? signal)
            ? signal : throw new InvalidDataException("BIR value is not available in topological order.")).ToArray();
        BehavioralScalarType[] operandTypes = instruction.Operands.Select(operand => typeByValue[operand]).ToArray();
        if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus)
        {
            if (operands.Length != 1 || operandTypes[0] != instruction.Type)
                throw new InvalidDataException("BIR copy/unary-plus type does not match its operand.");
            signalByValue.Add(instruction.Result, operands[0]);
            typeByValue.Add(instruction.Result, instruction.Type);
            continue;
        }

        HwOperationNode AddOperation(string id, string opcode, string[] args, HwBitVectorType type) =>
            new(id, opcode, args, type, HwOverflowMode.Wrap, HwFaultSemantics.None);
        string signalId = instruction.Result;
        switch (instruction.Opcode)
        {
            case BehavioralOpcode.Constant:
            {
                if (instruction.ConstantBits is not { } raw || instruction.Operands.Count != 0)
                    throw new InvalidDataException("Malformed BIR constant.");
                BigInteger modulus = BigInteger.One << outputType.Width;
                BigInteger normalized = ((raw % modulus) + modulus) % modulus;
                string pattern = string.Empty;
                for (int bit = outputType.Width - 1; bit >= 0; bit--)
                    pattern += ((normalized >> bit) & BigInteger.One) == BigInteger.One ? '1' : '0';
                nodes.Add(new HwConstantNode(signalId, outputType, pattern));
                break;
            }
            case BehavioralOpcode.Convert:
            {
                if (operands.Length != 1 || instruction.ConversionKind is not { } conversion)
                    throw new InvalidDataException("Malformed BIR conversion.");
                string opcode = conversion switch
                {
                    BehavioralConversionKind.SignExtend => "sext",
                    BehavioralConversionKind.ZeroExtend => "zext",
                    BehavioralConversionKind.Truncate => "trunc",
                    BehavioralConversionKind.Reinterpret => "bitcast",
                    _ => throw new InvalidDataException("Unsupported BIR conversion.")
                };
                if ((conversion is BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.SignExtend) &&
                    operandTypes[0].IsSigned != instruction.Type.IsSigned)
                {
                    HwBitVectorType extendedType = new(outputType.Width,
                        conversion == BehavioralConversionKind.SignExtend ? HwSignedness.Signed : HwSignedness.Unsigned);
                    string extendedId = signalId + "_extended";
                    nodes.Add(AddOperation(extendedId, opcode, operands, extendedType));
                    nodes.Add(AddOperation(signalId, "bitcast", [extendedId], outputType));
                }
                else
                    nodes.Add(AddOperation(signalId, opcode, operands, outputType));
                break;
            }
            case BehavioralOpcode.Add:
            case BehavioralOpcode.Subtract:
            case BehavioralOpcode.Multiply:
            case BehavioralOpcode.BitwiseAnd:
            case BehavioralOpcode.BitwiseOr:
            case BehavioralOpcode.BitwiseXor:
            {
                if (operands.Length != 2 || operandTypes.Any(type => HwType(type) != outputType))
                    throw new InvalidDataException("Binary BIR opcode has mismatched typed operands.");
                string opcode = instruction.Opcode switch
                {
                    BehavioralOpcode.Add => "add",
                    BehavioralOpcode.Subtract => "sub",
                    BehavioralOpcode.Multiply => "mul",
                    BehavioralOpcode.BitwiseAnd => "and",
                    BehavioralOpcode.BitwiseOr => "or",
                    BehavioralOpcode.BitwiseXor => "xor",
                    _ => throw new InvalidDataException("Unsupported BIR binary opcode.")
                };
                nodes.Add(AddOperation(signalId, opcode, operands, outputType));
                break;
            }
            case BehavioralOpcode.Equal:
            case BehavioralOpcode.NotEqual:
            case BehavioralOpcode.LessThan:
            case BehavioralOpcode.LessThanOrEqual:
            case BehavioralOpcode.GreaterThan:
            case BehavioralOpcode.GreaterThanOrEqual:
            {
                if (operands.Length != 2 || outputType != new HwBitVectorType(1) ||
                    HwType(operandTypes[0]) != HwType(operandTypes[1]))
                    throw new InvalidDataException("BIR comparison has mismatched operands or result type.");
                string? compareOpcode = null;
                string[] compareOperands = operands;
                bool invert = false;
                if (instruction.Opcode == BehavioralOpcode.Equal) compareOpcode = "eq";
                else if (instruction.Opcode == BehavioralOpcode.NotEqual) { compareOpcode = "eq"; invert = true; }
                else
                {
                    compareOpcode = operandTypes[0].IsSigned ? "lt_signed" : "lt_unsigned";
                    if (instruction.Opcode is BehavioralOpcode.GreaterThan or BehavioralOpcode.LessThanOrEqual)
                        compareOperands = [operands[1], operands[0]];
                    invert = instruction.Opcode is BehavioralOpcode.LessThanOrEqual or BehavioralOpcode.GreaterThanOrEqual;
                }
                if (invert)
                {
                    string intermediate = signalId + "_cmp";
                    nodes.Add(AddOperation(intermediate, compareOpcode, compareOperands, outputType));
                    nodes.Add(AddOperation(signalId, "not", [intermediate], outputType));
                }
                else nodes.Add(AddOperation(signalId, compareOpcode, compareOperands, outputType));
                break;
            }
            case BehavioralOpcode.ShiftLeft:
            case BehavioralOpcode.ShiftRight:
            {
                if (operands.Length != 2 || outputType.Width != 32 || operandTypes.Any(type => HwType(type) != outputType))
                    throw new InvalidDataException("Only well-typed 32-bit C# shift nodes are mapped in this fixture profile.");
                string opcode = instruction.Opcode == BehavioralOpcode.ShiftLeft ? "shl32_mask5" :
                    operandTypes[0].IsSigned ? "ashr32_mask5" : "lshr32_mask5";
                if (outputType.Signedness == HwSignedness.Signed)
                {
                    HwBitVectorType unsigned32 = new(32, HwSignedness.Unsigned);
                    string lhs = signalId + "_lhs_bits";
                    string rhs = signalId + "_rhs_bits";
                    string shifted = signalId + "_shifted_bits";
                    nodes.Add(AddOperation(lhs, "bitcast", [operands[0]], unsigned32));
                    nodes.Add(AddOperation(rhs, "bitcast", [operands[1]], unsigned32));
                    nodes.Add(AddOperation(shifted, opcode, [lhs, rhs], unsigned32));
                    nodes.Add(AddOperation(signalId, "bitcast", [shifted], outputType));
                }
                else nodes.Add(AddOperation(signalId, opcode, operands, outputType));
                break;
            }
            case BehavioralOpcode.OnesComplement:
            case BehavioralOpcode.LogicalNot:
            {
                if (operands.Length != 1 || operandTypes[0] != instruction.Type)
                    throw new InvalidDataException("BIR unary not node has a mismatched operand.");
                nodes.Add(AddOperation(signalId, "not", operands, outputType));
                break;
            }
            case BehavioralOpcode.Select:
            {
                if (operands.Length != 3 || operandTypes[0] is not { IsBoolean: true, Width: 1 } ||
                    operandTypes[1] != instruction.Type || operandTypes[2] != instruction.Type)
                    throw new InvalidDataException("BIR select node has mismatched condition/value types.");
                nodes.Add(AddOperation(signalId, "mux", operands, outputType));
                break;
            }
            case BehavioralOpcode.Negate:
            {
                if (operands.Length != 1 || operandTypes[0] != instruction.Type)
                    throw new InvalidDataException("BIR negate node has a mismatched operand.");
                string zeroId = signalId + "_zero";
                nodes.Add(new HwConstantNode(zeroId, outputType, new string('0', outputType.Width)));
                nodes.Add(AddOperation(signalId, "sub", [zeroId, operands[0]], outputType));
                break;
            }
            default:
                throw new InvalidDataException("Synthetic HWIR bridge refuses unsupported BIR opcode: " + instruction.Opcode);
        }
        signalByValue.Add(instruction.Result, signalId);
        typeByValue.Add(instruction.Result, instruction.Type);
    }

    foreach (var binding in outputBindings)
    {
        BehavioralMultiResultOutput output = function.Outputs[binding.Ordinal];
        if (!signalByValue.TryGetValue(output.Value, out string? value))
            throw new InvalidDataException("Bound BIR output value was not emitted.");
        nodes.Add(new HwOutputDriveNode("drive_" + binding.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
            binding.PortName, value));
    }

    string semanticId = "synthetic-only." + function.ExactSymbol;
    HwHardwareContract contract = new(semanticId, HwModuleKind.Combinational, ports,
        new HwTimingContract(0, 1), Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None);
    var origin = new HwSourceOrigin("synthetic-only", new string('0', 40),
        "synthetic/AddWithFlags.cs", "SyntheticMultiResultFixture", "Fixture", "AddWithFlags",
        fixtureSha256, HwSourceRole.Primary);
    var module = new HwModule("synthetic_alu", "synthetic_alu", ports, nodes, [], contract, origin);
    var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "synthetic-test", "5.12.0.0");
    return new HwDesign("hwir/v0.1", module.Id, [module], toolchain, []);
}

static Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> CompileHwirEvaluator(HwModule module)
{
    HwConstantNode[] constants = module.Nodes.OfType<HwConstantNode>().ToArray();
    HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
    HwOutputDriveNode[] drivers = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
    var typeBySignal = module.Ports.ToDictionary(port => port.Name, port => port.Type, StringComparer.Ordinal);
    foreach (HwConstantNode constant in constants) typeBySignal.Add(constant.Id, constant.Type);
    foreach (HwOperationNode operation in operations) typeBySignal.Add(operation.Id, operation.ResultType);
    ulong Mask(int width) => width == 64 ? ulong.MaxValue : (1UL << width) - 1;
    long Signed(ulong bits, HwBitVectorType type)
    {
        if (type.Signedness != HwSignedness.Signed || type.Width == 64) return unchecked((long)bits);
        ulong sign = 1UL << (type.Width - 1);
        return (bits & sign) == 0 ? (long)bits : unchecked((long)(bits | (ulong.MaxValue << type.Width)));
    }
    return inputs =>
    {
        var values = new Dictionary<string, ulong>(inputs, StringComparer.Ordinal);
        foreach (HwConstantNode constant in constants)
        {
            values.Add(constant.Id, Convert.ToUInt64(constant.BitPattern, 2));
        }
        foreach (HwOperationNode operation in operations)
        {
            ulong Operand(int index) => values[operation.Operands[index]];
            HwBitVectorType OperandType(int index) => typeBySignal[operation.Operands[index]];
            long signedLeft = operation.Operands.Count > 0 ? Signed(Operand(0), OperandType(0)) : 0;
            long signedRight = operation.Operands.Count > 1 ? Signed(Operand(1), OperandType(1)) : 0;
            ulong result = operation.Opcode switch
            {
                "add" => unchecked((ulong)(signedLeft + signedRight)) & Mask(operation.ResultType.Width),
                "sub" => unchecked((ulong)(signedLeft - signedRight)) & Mask(operation.ResultType.Width),
                "mul" => unchecked((ulong)(signedLeft * signedRight)) & Mask(operation.ResultType.Width),
                "and" => Operand(0) & Operand(1),
                "or" => Operand(0) | Operand(1),
                "xor" => Operand(0) ^ Operand(1),
                "eq" => Operand(0) == Operand(1) ? 1UL : 0UL,
                "lt_signed" => signedLeft < signedRight ? 1UL : 0UL,
                "lt_unsigned" => Operand(0) < Operand(1) ? 1UL : 0UL,
                "not" => ~Operand(0) & Mask(operation.ResultType.Width),
                "mux" => Operand(0) != 0 ? Operand(1) : Operand(2),
                "zext" or "trunc" or "bitcast" => Operand(0),
                "sext" => unchecked((ulong)Signed(Operand(0), OperandType(0))),
                "shl32_mask5" => (Operand(0) << (int)(Operand(1) & 31)) & Mask(32),
                "lshr32_mask5" => Operand(0) >> (int)(Operand(1) & 31),
                "ashr32_mask5" => (ulong)((int)(uint)Operand(0) >> (int)(Operand(1) & 31)) & Mask(32),
                _ => throw new InvalidOperationException("Unsupported mapped HWIR opcode: " + operation.Opcode)
            };
            values.Add(operation.Id, result & Mask(operation.ResultType.Width));
        }
        return drivers.ToDictionary(drive => drive.OutputPort, drive => values[drive.Value], StringComparer.Ordinal);
    };
}

if (args.Length > 2) throw new ArgumentException("At most two output paths are supported: PE bytes, then canonical HWIR bytes.");
CSharpCompilation compilation = Compile(fixture, out byte[] fixturePe);
if (args.Length > 0) File.WriteAllBytes(args[0], fixturePe);
IMethodSymbol method = Method(compilation, "AddWithFlags");
BehavioralMultiResultBuildResult built = new RoslynBehavioralMultiResultBuilder().Build(compilation, method);
Require(built.Accepted, "Expected tuple method to lower: " + built.RefusalCode + " " + built.RefusalReason);
BehavioralMultiResultFunction function = built.Function!;
Require(function.Outputs.Select(output => (output.Ordinal, output.Name)).SequenceEqual(
        [(0, "Result"), (1, "Carry"), (2, "AuxCarry"), (3, "Zero"), (4, "Sign"), (5, "Parity")]),
    "Declared tuple ordinal/name binding changed.");
var instructionById = function.Instructions.ToDictionary(instruction => instruction.Result, StringComparer.Ordinal);
bool bytePromotion = function.Instructions.Any(instruction => instruction.Opcode == BehavioralOpcode.Convert &&
    instruction.ConversionKind == BehavioralConversionKind.ZeroExtend && instruction.Type.Width == 32 &&
    instruction.Operands.Count == 1 && instructionById[instruction.Operands[0]].Type.Width == 8 &&
    !instructionById[instruction.Operands[0]].Type.IsSigned);
bool resultNarrowing = function.Instructions.Any(instruction => instruction.Opcode == BehavioralOpcode.Convert &&
    instruction.ConversionKind == BehavioralConversionKind.Truncate && instruction.Type.Width == 8 &&
    instruction.Operands.Count == 1 && instructionById[instruction.Operands[0]].Type.Width == 32);
Require(bytePromotion && resultNarrowing && function.Instructions.Any(instruction =>
        instruction.Opcode == BehavioralOpcode.Add && instruction.Type.Width == 32),
    "C# byte integral promotion to Int32, arithmetic width, or explicit truncation was not preserved.");
Require(Validate(function, out string? reason), "Generated multi-result graph failed validation: " + reason);

string fixtureHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fixture)));
string[] orderedInputPorts = ["a", "b", "carry_in"];
(int Ordinal, string ReturnName, string PortName, HwBitVectorType Type)[] orderedOutputBindings =
[
    (0, "Result", "result", new HwBitVectorType(8)),
    (1, "Carry", "cy", new HwBitVectorType(1)),
    (2, "AuxCarry", "ac", new HwBitVectorType(1)),
    (3, "Zero", "z", new HwBitVectorType(1)),
    (4, "Sign", "s", new HwBitVectorType(1)),
    (5, "Parity", "p", new HwBitVectorType(1))
];
HwDesign hwirDesign = MapToHwir(function, orderedInputPorts, orderedOutputBindings, fixtureHash);
var hwirValidator = new FailClosedHardwareIrValidator();
HwValidationResult hwirValidation = hwirValidator.Validate(hwirDesign);
Require(hwirValidation.Accepted && hwirValidation.Validated is not null,
    "Mapped synthetic multi-output HWIR did not validate: " +
    string.Join(", ", hwirValidation.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
var canonicalSerializer = new CanonicalHwirSerializer();
byte[] canonicalHwirBytes = canonicalSerializer.Serialize(hwirValidation.Validated!);
if (args.Length > 1) File.WriteAllBytes(args[1], canonicalHwirBytes);
HwDesign decodedHwir = canonicalSerializer.Deserialize(canonicalHwirBytes);
HwValidationResult decodedValidation = hwirValidator.Validate(decodedHwir);
Require(decodedValidation.Accepted && decodedValidation.Validated is not null &&
        canonicalSerializer.Serialize(decodedValidation.Validated).AsSpan().SequenceEqual(canonicalHwirBytes),
    "Mapped synthetic HWIR canonical v0.1 did not round-trip and revalidate byte-identically.");

IMethodSymbol unusedMiddleMethod = Method(compilation, "WithUnusedMiddle");
BehavioralMultiResultBuildResult unusedMiddleBuilt = new RoslynBehavioralMultiResultBuilder()
    .Build(compilation, unusedMiddleMethod);
Require(unusedMiddleBuilt.Accepted,
    "Expected named-tuple method with an unused middle parameter to lower: " +
    unusedMiddleBuilt.RefusalCode + " " + unusedMiddleBuilt.RefusalReason);
BehavioralMultiResultFunction unusedMiddleFunction = unusedMiddleBuilt.Function!;
Require(unusedMiddleFunction.Parameters.Count == 3 &&
        unusedMiddleFunction.Instructions.Where(instruction => instruction.Opcode == BehavioralOpcode.Argument)
            .Select(instruction => instruction.ArgumentOrdinal).Order().SequenceEqual([0, 2]),
    "Unused formal parameter should remain in the signature without inventing a BIR Argument instruction.");
string[] unusedMiddleInputPorts = ["a", "unused_middle", "b"];
(int Ordinal, string ReturnName, string PortName, HwBitVectorType Type)[] unusedMiddleOutputBindings =
[
    (0, "Result", "result", new HwBitVectorType(8)),
    (1, "Carry", "cy", new HwBitVectorType(1))
];
HwDesign unusedMiddleDesign = MapToHwir(unusedMiddleFunction, unusedMiddleInputPorts,
    unusedMiddleOutputBindings, fixtureHash);
HwValidationResult unusedMiddleValidation = hwirValidator.Validate(unusedMiddleDesign);
Require(unusedMiddleValidation.Accepted && unusedMiddleValidation.Validated is not null,
    "Unused-middle-input HWIR did not validate: " +
    string.Join(", ", unusedMiddleValidation.Diagnostics.Select(diagnostic =>
        diagnostic.Code + ":" + diagnostic.Message)));
HwModule unusedMiddleModule = unusedMiddleValidation.Validated!.Design.Modules.Single();
Require(unusedMiddleModule.Ports.Select(port => (port.Name, port.Direction, port.Type)).SequenceEqual(
        [("a", HwPortDirection.Input, new HwBitVectorType(8)),
         ("unused_middle", HwPortDirection.Input, new HwBitVectorType(16)),
         ("b", HwPortDirection.Input, new HwBitVectorType(8)),
         ("result", HwPortDirection.Output, new HwBitVectorType(8)),
         ("cy", HwPortDirection.Output, new HwBitVectorType(1))]),
    "HWIR must preserve every ordered formal input, including an unused one, with its exact type.");
byte[] unusedMiddleHwirBytes = canonicalSerializer.Serialize(unusedMiddleValidation.Validated!);
HwValidationResult unusedMiddleRoundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(unusedMiddleHwirBytes));
Require(unusedMiddleRoundTrip.Accepted && unusedMiddleRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(unusedMiddleRoundTrip.Validated).AsSpan().SequenceEqual(unusedMiddleHwirBytes),
    "Unused-middle-input HWIR canonical v0.1 did not round-trip and revalidate byte-identically.");

var swappedFlagBindings = orderedOutputBindings.ToArray();
swappedFlagBindings[1] = swappedFlagBindings[1] with { PortName = "ac" };
swappedFlagBindings[2] = swappedFlagBindings[2] with { PortName = "cy" };
HwDesign swappedFlagDesign = MapToHwir(function, orderedInputPorts, swappedFlagBindings, fixtureHash);
HwValidationResult swappedFlagValidation = hwirValidator.Validate(swappedFlagDesign);
Require(swappedFlagValidation.Accepted && swappedFlagValidation.Validated is not null,
    "Same-width carry/aux-carry misbinding should remain structurally valid for oracle detection.");

var permutedBindings = orderedOutputBindings.ToArray();
(permutedBindings[1], permutedBindings[2]) = (permutedBindings[2], permutedBindings[1]);
bool outputPermutationRefused = false;
try { _ = MapToHwir(function, orderedInputPorts, permutedBindings, fixtureHash); }
catch (InvalidDataException) { outputPermutationRefused = true; }
Require(outputPermutationRefused, "Permuted explicit output bindings were not refused.");

HwModule validHwirModule = hwirValidation.Validated!.Design.Modules.Single();
HwOutputDriveNode cyDriver = validHwirModule.Nodes.OfType<HwOutputDriveNode>()
    .Single(driver => driver.OutputPort == "cy");
HwModule invertedCarryModule = validHwirModule with
{
    Nodes = [.. validHwirModule.Nodes.Where(node => !ReferenceEquals(node, cyDriver)),
        new HwOperationNode("cy_inverted", "not", [cyDriver.Value], new HwBitVectorType(1)),
        cyDriver with { Value = "cy_inverted" }]
};
HwDesign invertedCarryDesign = hwirValidation.Validated.Design with { Modules = [invertedCarryModule] };
HwValidationResult invertedCarryValidation = hwirValidator.Validate(invertedCarryDesign);
Require(invertedCarryValidation.Accepted && invertedCarryValidation.Validated is not null,
    "Carry-polarity mutation should remain structurally valid for oracle detection.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateHwir =
    CompileHwirEvaluator(hwirValidation.Validated!.Design.Modules.Single());
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateSwappedHwir =
    CompileHwirEvaluator(swappedFlagValidation.Validated!.Design.Modules.Single());
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateInvertedCarryHwir =
    CompileHwirEvaluator(invertedCarryValidation.Validated!.Design.Modules.Single());
string[] outputNames = ["result", "cy", "ac", "z", "s", "p"];

Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(fixturePe));
var oracle = assembly.GetType("Fixture")!.GetMethod("AddWithFlags")!
    .CreateDelegate<Func<byte, byte, bool, (byte Result, bool Carry, bool AuxCarry, bool Zero, bool Sign, bool Parity)>>();
static (byte Result, bool Carry, bool AuxCarry, bool Zero, bool Sign, bool Parity) IndependentOracle(
    byte a, byte b, bool carryIn)
{
    int carry = carryIn ? 1 : 0;
    int total = a + b + carry;
    byte result = unchecked((byte)total);
    int nibbleTotal = (a & 15) + (b & 15) + carry;
    bool parity = (BitOperations.PopCount((uint)result) & 1) == 0;
    return (result, total > byte.MaxValue, nibbleTotal > 15, result == 0,
        (result & 0x80) != 0, parity);
}
long comparisons = 0;
bool swappedFlagMutationDetected = false;
bool invertedCarryMutationDetected = false;
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
for (int carryIn = 0; carryIn < 2; carryIn++)
{
    bool incoming = carryIn != 0;
    var expected = oracle((byte)a, (byte)b, incoming);
    var independent = IndependentOracle((byte)a, (byte)b, incoming);
    Require(expected == independent,
        $"Compiled fixture and independent ALU formula differ for {a},{b},{incoming}.");
    ulong[] actual = Evaluate(function, (ulong)a, (ulong)b, incoming ? 1UL : 0UL);
    ulong[] expectedBits = [expected.Result, expected.Carry ? 1UL : 0UL,
        expected.AuxCarry ? 1UL : 0UL, expected.Zero ? 1UL : 0UL,
        expected.Sign ? 1UL : 0UL, expected.Parity ? 1UL : 0UL];
    Require(actual.SequenceEqual(expectedBits),
        $"Tuple result/flags mismatch for {a},{b},{incoming}: got {string.Join(',', actual)} expected {string.Join(',', expectedBits)}.");

    var hwirInputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["a"] = (ulong)a, ["b"] = (ulong)b, ["carry_in"] = incoming ? 1UL : 0UL
    };
    IReadOnlyDictionary<string, ulong> hwirValues = evaluateHwir(hwirInputs);
    ulong[] actualHwir = outputNames.Select(name => hwirValues[name]).ToArray();
    Require(actualHwir.SequenceEqual(expectedBits),
        $"Canonical HWIR model mismatch for {a},{b},{incoming}: got {string.Join(',', actualHwir)} expected {string.Join(',', expectedBits)}.");
    IReadOnlyDictionary<string, ulong> swappedValues = evaluateSwappedHwir(hwirInputs);
    swappedFlagMutationDetected |= swappedValues["cy"] != expectedBits[1] || swappedValues["ac"] != expectedBits[2];
    IReadOnlyDictionary<string, ulong> invertedValues = evaluateInvertedCarryHwir(hwirInputs);
    invertedCarryMutationDetected |= invertedValues["cy"] != expectedBits[1];
    comparisons++;
}
Require(swappedFlagMutationDetected, "Exhaustive oracle did not detect the same-width Carry/AuxCarry output misbinding.");
Require(invertedCarryMutationDetected, "Exhaustive oracle did not detect the inverted Carry output.");

BehavioralMultiResultOutput[] reorderedOutputs =
[
    function.Outputs[1],
    function.Outputs[0]
];
BehavioralMultiResultFunction reordered = function with { Outputs = reorderedOutputs };
Require(!Validate(reordered, out _), "Output order mutation unexpectedly validated.");
BehavioralMultiResultFunction wrongType = function with
{
    Outputs = [function.Outputs[0] with { Type = function.Outputs[1].Type }, function.Outputs[1]]
};
Require(!Validate(wrongType, out _), "Output type mutation unexpectedly validated.");
BehavioralMultiResultFunction duplicateOrdinal = function with
{
    Outputs = [function.Outputs[0], function.Outputs[1] with { Ordinal = 0 }]
};
Require(!Validate(duplicateOrdinal, out _), "Duplicate output ordinal unexpectedly validated.");
int addIndex = function.Instructions.ToList().FindIndex(item => item.Opcode == BehavioralOpcode.Add);
Require(addIndex >= 0, "Expected the arithmetic candidate to contain Add.");
BehavioralMultiResultFunction arithmeticMutation = function with
{
    Instructions = function.Instructions.Select((instruction, index) => index == addIndex
            ? instruction with { Opcode = BehavioralOpcode.Subtract } : instruction).ToArray()
};
Require(Validate(arithmeticMutation, out _), "Semantically mutated graph should remain structurally well-typed.");
ulong[] mutated = Evaluate(arithmeticMutation, 1, 1, 1);
var originalAtBoundary = oracle(1, 1, true);
Require(!mutated.SequenceEqual([originalAtBoundary.Result, originalAtBoundary.Carry ? 1UL : 0UL,
        originalAtBoundary.AuxCarry ? 1UL : 0UL, originalAtBoundary.Zero ? 1UL : 0UL,
        originalAtBoundary.Sign ? 1UL : 0UL, originalAtBoundary.Parity ? 1UL : 0UL]),
    "Independent oracle failed to detect arithmetic mutation.");

BehavioralMultiResultBuildResult effectful = new RoslynBehavioralMultiResultBuilder()
    .Build(compilation, Method(compilation, "Effectful"));
Require(!effectful.Accepted && effectful.RefusalCode == "BMR0001",
    "Effectful tuple expression did not fail closed.");
BehavioralMultiResultBuildResult nonScalar = new RoslynBehavioralMultiResultBuilder()
    .Build(compilation, Method(compilation, "UnsupportedNonScalar"));
Require(!nonScalar.Accepted && nonScalar.RefusalCode == "BMR0001" &&
        nonScalar.RefusalReason!.Contains("named-tuple pure multi-result experiment profile", StringComparison.Ordinal),
    "Unsupported non-scalar parameter signature did not fail closed.");
CSharpCompilation foreignCompilation = Compile(fixture, out _);
BehavioralMultiResultBuildResult foreignSymbol = new RoslynBehavioralMultiResultBuilder()
    .Build(compilation, Method(foreignCompilation, "AddWithFlags"));
Require(!foreignSymbol.Accepted && foreignSymbol.RefusalCode == "BMR0001" &&
        foreignSymbol.RefusalReason!.Contains("outside the supplied compilation", StringComparison.Ordinal),
    "Foreign compilation syntax-tree ownership did not fail closed.");

DirectoryInfo? repository = new DirectoryInfo(Directory.GetCurrentDirectory());
while (repository is not null && !File.Exists(Path.Combine(repository.FullName,
           "src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarIr.cs"))) repository = repository.Parent;
Require(repository is not null, "Repository root could not be located for input pinning.");
string sourceHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(repository!.FullName,
    "src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralMultiResultIr.cs"))));
string builderHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(repository.FullName,
    "src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralMultiResultBuilder.cs"))));
Console.WriteLine($"SyntheticOnly BIR-to-canonical-HWIR 8080-style ALU tuple slice PASS; comparisons={comparisons}; outputs=result/CY/AC/Z/S/P; carryIn=true; byteToIntPromotion=ZeroExtend; resultNarrowing=Truncate; unusedMiddleFormalRetained=true; fixtureSha256={fixtureHash}; modelSha256={sourceHash}; builderSha256={builderHash}; PEBytes={fixturePe.Length}; PEHash={Convert.ToHexStringLower(SHA256.HashData(fixturePe))}; canonicalHwirBytes={canonicalHwirBytes.Length}; canonicalHwirRawSha256={Convert.ToHexStringLower(SHA256.HashData(canonicalHwirBytes))}; validatorDigest={hwirValidation.Validated.CanonicalDigest}; hwirSemanticMutationDetected=true; carryAuxOutputMisbindingDetected={swappedFlagMutationDetected}; invertedCarryDetected={invertedCarryMutationDetected}; outputOrder/type/ordinal/foreignSymbol refusals=true; effect/nonScalarSignature refusals=true; exactEmu8080Capture=NotRun; OpsADC=NotRun; RTL=NotRun; SourceToRTL=Unmapped; Studio=NotRun; disposition=SyntheticOnly.");
