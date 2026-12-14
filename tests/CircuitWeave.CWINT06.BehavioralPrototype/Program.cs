using System.Reflection;
using System.Runtime.Loader;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static CSharpCompilation Compile(string source)
{
    string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    return CSharpCompilation.Create("BehavioralFixture", [CSharpSyntaxTree.ParseText(source, path: "fixture.cs")],
        paths.Select(path => MetadataReference.CreateFromFile(path)),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
}

static CSharpCompilation CompileExactSourceBytes(byte[] sourceBytes, string path, string assemblyName)
{
    using var stream = new MemoryStream(sourceBytes, writable: false);
    SourceText sourceText = SourceText.From(stream, Encoding.UTF8, SourceHashAlgorithm.Sha256);
    SyntaxTree syntaxTree = CSharpSyntaxTree.ParseText(sourceText, path: path);
    string[] paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    return CSharpCompilation.Create(assemblyName, [syntaxTree],
        paths.Select(referencePath => MetadataReference.CreateFromFile(referencePath)),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false));
}

static string FindRepositoryFile(params string[] relativePath)
{
    foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            string candidate = directory.FullName;
            foreach (string part in relativePath) candidate = Path.Combine(candidate, part);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
    }
    throw new FileNotFoundException("Could not find a pinned read-only repository source file.",
        Path.Combine(relativePath));
}

static IMethodSymbol Method(CSharpCompilation compilation, string name) =>
    compilation.GetTypeByMetadataName("Fixture.Exact")!.GetMembers(name).OfType<IMethodSymbol>().Single();

static IMethodSymbol ExactMethod(CSharpCompilation compilation, string name, SpecialType returnType, params SpecialType[] parameterTypes) =>
    compilation.GetTypeByMetadataName("Fixture.Exact")!.GetMembers(name).OfType<IMethodSymbol>()
        .Single(method => method.ReturnType.SpecialType == returnType &&
            method.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(parameterTypes));

static MemoryStream Emit(CSharpCompilation compilation)
{
    var image = new MemoryStream();
    Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# oracle compilation must emit successfully.");
    image.Position = 0;
    return image;
}

static MethodInfo LoadOracle(CSharpCompilation compilation, string name, SpecialType returnType, params SpecialType[] parameterTypes)
{
    using var image = new MemoryStream();
    Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# source oracle must emit: " + string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    Assembly assembly = Assembly.Load(image.ToArray());
    IMethodSymbol symbol = ExactMethod(compilation, name, returnType, parameterTypes);
    Type runtimeType = assembly.GetType("Fixture.Exact", throwOnError: true)!;
    Type RuntimeType(SpecialType type) => type switch
    {
        SpecialType.System_Boolean => typeof(bool),
        SpecialType.System_Byte => typeof(byte),
        SpecialType.System_SByte => typeof(sbyte),
        SpecialType.System_UInt16 => typeof(ushort),
        SpecialType.System_UInt32 => typeof(uint),
        SpecialType.System_UInt64 => typeof(ulong),
        SpecialType.System_Int32 => typeof(int),
        SpecialType.System_Int64 => typeof(long),
        _ => throw new InvalidOperationException($"Unsupported runtime oracle signature type {type}.")
    };
    MethodInfo method = runtimeType.GetMethod(name, BindingFlags.Public | BindingFlags.Static,
        binder: null, types: parameterTypes.Select(RuntimeType).ToArray(), modifiers: null)!;
    Require(method.ReturnType == RuntimeType(symbol.ReturnType.SpecialType), "Loaded oracle must match the exact Roslyn return type.");
    return method;
}

static MethodInfo LoadOracleForType(CSharpCompilation compilation, string typeMetadataName, string name,
    SpecialType returnType, params SpecialType[] parameterTypes)
{
    using var image = new MemoryStream();
    Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# source oracle must emit: " + string.Join(" | ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    Assembly assembly = Assembly.Load(image.ToArray());
    IMethodSymbol symbol = compilation.GetTypeByMetadataName(typeMetadataName)!.GetMembers(name)
        .OfType<IMethodSymbol>().Single(method => method.ReturnType.SpecialType == returnType &&
            method.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(parameterTypes));
    Type runtimeType = assembly.GetType(typeMetadataName, throwOnError: true)!;
    Type RuntimeType(SpecialType type) => type switch
    {
        SpecialType.System_Boolean => typeof(bool),
        SpecialType.System_Byte => typeof(byte),
        SpecialType.System_SByte => typeof(sbyte),
        SpecialType.System_UInt16 => typeof(ushort),
        SpecialType.System_UInt32 => typeof(uint),
        SpecialType.System_UInt64 => typeof(ulong),
        SpecialType.System_Int32 => typeof(int),
        SpecialType.System_Int64 => typeof(long),
        _ => throw new InvalidOperationException($"Unsupported runtime oracle signature type {type}.")
    };
    MethodInfo method = runtimeType.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
        binder: null, types: parameterTypes.Select(RuntimeType).ToArray(), modifiers: null)!;
    Require(method.ReturnType == RuntimeType(symbol.ReturnType.SpecialType), "Loaded oracle must match the exact Roslyn return type.");
    return method;
}

static BigInteger Masked(BigInteger value, int width) => value & ((BigInteger.One << width) - BigInteger.One);

static string SourceSha256(string source) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

static BigInteger EvaluateConversion(BehavioralScalarFunction function, object input)
{
    BehavioralInstruction argument = function.Instructions.Single(i => i.Opcode == BehavioralOpcode.Argument);
    BehavioralInstruction conversion = function.Instructions.Single(i => i.Opcode == BehavioralOpcode.Convert);
    Require(conversion.Operands.Single() == argument.Result, "Conversion must consume the exact argument value.");
    BigInteger value = input switch
    {
        sbyte n => n, byte n => n, short n => n, ushort n => n, char n => n,
        int n => n, uint n => n, long n => n, ulong n => n,
        _ => throw new InvalidOperationException("Unsupported test oracle input type.")
    };
    BehavioralScalarType sourceType = function.Parameters[argument.ArgumentOrdinal!.Value];
    BigInteger sourceBits = Masked(value, sourceType.Width);
    BigInteger result = conversion.ConversionKind switch
    {
        BehavioralConversionKind.SignExtend when sourceType.IsSigned &&
            (sourceBits & (BigInteger.One << (sourceType.Width - 1))) != 0 =>
                sourceBits - (BigInteger.One << sourceType.Width),
        BehavioralConversionKind.SignExtend or BehavioralConversionKind.ZeroExtend or
            BehavioralConversionKind.Truncate or BehavioralConversionKind.Reinterpret => sourceBits,
        _ => throw new InvalidOperationException("Unsupported BIR conversion kind.")
    };
    return Masked(result, function.ReturnType.Width);
}

static BigInteger RuntimeBits(object value, int width)
{
    BigInteger number = value switch
    {
        bool n => n ? BigInteger.One : BigInteger.Zero,
        sbyte n => n, byte n => n, short n => n, ushort n => n, char n => n,
        int n => n, uint n => n, long n => n, ulong n => n,
        _ => throw new InvalidOperationException("Unsupported C# oracle result type.")
    };
    return Masked(number, width);
}

static BigInteger SignedBits(BigInteger bits, BehavioralScalarType type)
{
    bits = Masked(bits, type.Width);
    return type.IsSigned && (bits & (BigInteger.One << (type.Width - 1))) != 0
        ? bits - (BigInteger.One << type.Width) : bits;
}

static BigInteger ShiftRightBits(BigInteger bits, BigInteger count, BehavioralScalarType type)
{
    int maskedCount = (int)(count & (type.Width - 1));
    BigInteger value = type.IsSigned ? SignedBits(bits, type) : Masked(bits, type.Width);
    return value >> maskedCount;
}

static BigInteger Evaluate(BehavioralScalarFunction function, params object[] inputs)
{
    Require(inputs.Length == function.Parameters.Count, "Evaluator input count must match the captured signature.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Instructions)
    {
        BigInteger Operand(int ordinal) => values[instruction.Operands[ordinal]];
        BigInteger result = instruction.Opcode switch
        {
            BehavioralOpcode.Argument => RuntimeBits(inputs[instruction.ArgumentOrdinal!.Value], instruction.Type.Width),
            BehavioralOpcode.Constant => instruction.ConstantBits!.Value,
            BehavioralOpcode.Copy => Operand(0),
            BehavioralOpcode.Convert => instruction.ConversionKind switch
            {
                BehavioralConversionKind.SignExtend => SignedBits(Operand(0),
                    function.Instructions.Single(value => value.Result == instruction.Operands[0]).Type),
                BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.Truncate or
                    BehavioralConversionKind.Reinterpret => Operand(0),
                _ => throw new InvalidOperationException("Unknown BIR conversion kind.")
            },
            BehavioralOpcode.Add => Operand(0) + Operand(1),
            BehavioralOpcode.Subtract => Operand(0) - Operand(1),
            BehavioralOpcode.Multiply => Operand(0) * Operand(1),
            BehavioralOpcode.ShiftLeft => Operand(0) << (int)(Operand(1) & (instruction.Type.Width - 1)),
            BehavioralOpcode.ShiftRight => ShiftRightBits(Operand(0), Operand(1), instruction.Type),
            BehavioralOpcode.BitwiseAnd => Operand(0) & Operand(1),
            BehavioralOpcode.BitwiseOr => Operand(0) | Operand(1),
            BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
            BehavioralOpcode.Equal => Operand(0) == Operand(1) ? BigInteger.One : BigInteger.Zero,
            BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? BigInteger.One : BigInteger.Zero,
            BehavioralOpcode.LessThan => Compare(0, 1, (left, right) => left < right),
            BehavioralOpcode.LessThanOrEqual => Compare(0, 1, (left, right) => left <= right),
            BehavioralOpcode.GreaterThan => Compare(0, 1, (left, right) => left > right),
            BehavioralOpcode.GreaterThanOrEqual => Compare(0, 1, (left, right) => left >= right),
            BehavioralOpcode.UnaryPlus => Operand(0),
            BehavioralOpcode.Negate => -Operand(0),
            BehavioralOpcode.OnesComplement => ~Operand(0),
            BehavioralOpcode.LogicalNot => Operand(0).IsZero ? BigInteger.One : BigInteger.Zero,
            BehavioralOpcode.Select => Operand(0).IsZero ? Operand(2) : Operand(1),
            _ => throw new InvalidOperationException($"Unsupported test evaluator opcode {instruction.Opcode}.")
        };
        values.Add(instruction.Result, Masked(result, instruction.Type.Width));

        BigInteger Compare(int leftIndex, int rightIndex, Func<BigInteger, BigInteger, bool> predicate)
        {
            BehavioralScalarType operandType = function.Instructions.Single(value => value.Result == instruction.Operands[leftIndex]).Type;
            BigInteger left = operandType.IsSigned ? SignedBits(Operand(leftIndex), operandType) : Operand(leftIndex);
            BigInteger right = operandType.IsSigned ? SignedBits(Operand(rightIndex), operandType) : Operand(rightIndex);
            return predicate(left, right) ? BigInteger.One : BigInteger.Zero;
        }
    }
    return values[function.ReturnValue];
}

static Func<ulong[], ulong> CompileFastPureAssignmentCfg(BehavioralScalarControlFlowFunction function)
{
    var slots = new Dictionary<string, int>(StringComparer.Ordinal);
    var types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
    foreach (BehavioralInstruction instruction in function.Blocks.SelectMany(block => block.Instructions))
    {
        slots.Add(instruction.Result, slots.Count);
        types.Add(instruction.Result, instruction.Type);
    }
    foreach (BehavioralBlockArgument merge in function.BlockArguments)
    {
        slots.Add(merge.Id, slots.Count);
        types.Add(merge.Id, merge.Type);
    }
    var values = new ulong[slots.Count];
    var blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
    var mergesByBlock = function.BlockArguments.GroupBy(merge => merge.BlockId)
        .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

    static ulong Mask(int width) => width == 64 ? ulong.MaxValue : (1UL << width) - 1;
    static long Signed(ulong bits, int width)
    {
        if (width == 64) return unchecked((long)bits);
        ulong mask = Mask(width);
        ulong sign = 1UL << (width - 1);
        return (bits & sign) == 0 ? (long)(bits & mask) : unchecked((long)(bits | ~mask));
    }

    return inputs =>
    {
        if (inputs.Length != function.Parameters.Count)
            throw new InvalidOperationException("Fast CFG evaluator input count must match the captured signature.");
        Array.Clear(values);
        string blockId = function.EntryBlock;
        string? predecessorId = null;
        for (int step = 0; step < function.Blocks.Count; step++)
        {
            BehavioralBasicBlock block = blocks[blockId];
            if (predecessorId is not null && mergesByBlock.TryGetValue(blockId, out BehavioralBlockArgument[]? merges))
                foreach (BehavioralBlockArgument merge in merges)
                    values[slots[merge.Id]] = values[slots[merge.IncomingByPredecessor[predecessorId]]];

            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                ulong Operand(int ordinal) => values[slots[instruction.Operands[ordinal]]];
                ulong result = instruction.Opcode switch
                {
                    BehavioralOpcode.Argument => inputs[instruction.ArgumentOrdinal!.Value],
                    BehavioralOpcode.Constant => unchecked((ulong)(instruction.ConstantBits!.Value & (BigInteger)Mask(instruction.Type.Width))),
                    BehavioralOpcode.Copy => Operand(0),
                    BehavioralOpcode.Convert => instruction.ConversionKind switch
                    {
                        BehavioralConversionKind.SignExtend => unchecked((ulong)Signed(
                            Operand(0), types[instruction.Operands[0]].Width)),
                        BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.Truncate or
                            BehavioralConversionKind.Reinterpret => Operand(0),
                        _ => throw new InvalidOperationException("Fast CFG evaluator found an unknown conversion.")
                    },
                    BehavioralOpcode.Add => unchecked(Operand(0) + Operand(1)),
                    BehavioralOpcode.Subtract => unchecked(Operand(0) - Operand(1)),
                    BehavioralOpcode.Multiply => unchecked(Operand(0) * Operand(1)),
                    BehavioralOpcode.ShiftLeft => Operand(0) << (int)(Operand(1) & (ulong)(instruction.Type.Width - 1)),
                    BehavioralOpcode.ShiftRight => instruction.Type.IsSigned
                        ? unchecked((ulong)(Signed(Operand(0), instruction.Type.Width) >> (int)(Operand(1) & (ulong)(instruction.Type.Width - 1))))
                        : Operand(0) >> (int)(Operand(1) & (ulong)(instruction.Type.Width - 1)),
                    BehavioralOpcode.BitwiseAnd => Operand(0) & Operand(1),
                    BehavioralOpcode.BitwiseOr => Operand(0) | Operand(1),
                    BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
                    BehavioralOpcode.Equal => Operand(0) == Operand(1) ? 1UL : 0UL,
                    BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? 1UL : 0UL,
                    BehavioralOpcode.LessThan => Compare(0, 1, (left, right) => left < right),
                    BehavioralOpcode.LessThanOrEqual => Compare(0, 1, (left, right) => left <= right),
                    BehavioralOpcode.GreaterThan => Compare(0, 1, (left, right) => left > right),
                    BehavioralOpcode.GreaterThanOrEqual => Compare(0, 1, (left, right) => left >= right),
                    BehavioralOpcode.UnaryPlus => Operand(0),
                    BehavioralOpcode.Negate => unchecked(0UL - Operand(0)),
                    BehavioralOpcode.OnesComplement => ~Operand(0),
                    BehavioralOpcode.LogicalNot => Operand(0) == 0 ? 1UL : 0UL,
                    BehavioralOpcode.Select => Operand(0) == 0 ? Operand(2) : Operand(1),
                    _ => throw new InvalidOperationException("Fast CFG evaluator found an unsupported opcode: " + instruction.Opcode)
                };
                values[slots[instruction.Result]] = result & Mask(instruction.Type.Width);

                ulong Compare(int leftIndex, int rightIndex, Func<long, long, bool> predicate)
                {
                    BehavioralScalarType operandType = types[instruction.Operands[leftIndex]];
                    ulong leftBits = Operand(leftIndex), rightBits = Operand(rightIndex);
                    bool less = operandType.IsSigned
                        ? predicate(Signed(leftBits, operandType.Width), Signed(rightBits, operandType.Width))
                        : predicate(unchecked((long)leftBits), unchecked((long)rightBits));
                    return less ? 1UL : 0UL;
                }
            }

            switch (block.Terminator)
            {
                case { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target }:
                    predecessorId = block.Id;
                    blockId = target;
                    break;
                case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition,
                    TrueTarget: { } trueTarget, FalseTarget: { } falseTarget }:
                    predecessorId = block.Id;
                    blockId = values[slots[condition]] != 0 ? trueTarget : falseTarget;
                    break;
                case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } returnValue }:
                    return values[slots[returnValue]] & Mask(function.ReturnType.Width);
                default:
                    throw new InvalidOperationException("Fast CFG evaluator found an unsupported terminator.");
            }
        }
        throw new InvalidOperationException("Fast CFG evaluator exceeded the acyclic block bound.");
    };
}

const string Good = """
    namespace Fixture;
    public static class Exact
    {
        public static uint Add(uint left, uint right) => left + right;
        public static bool Less(uint left, uint right) => left < right;
        public static uint Reverse(uint a, uint b) => b - a;
        public static uint UnusedFirst(uint unused, uint used) => used;
        public static uint UnusedLast(uint used, uint unused) => used;
    }
    """;
const string RightShift = """
    namespace Fixture;
    public static class Exact
    {
        public static int Signed32(int value, int count) => value >> count;
        public static long Signed64(long value, int count) => value >> count;
        public static uint Unsigned32(uint value, int count) => value >> count;
        public static ulong Unsigned64(ulong value, int count) => value >> count;
    }
    """;
const string Branch = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft) return left;
            else return right;
        }
    }
    """;
const string BranchReturnReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            if (!chooseLeft) return right;
            return left;
        }
    }
    """;
const string DirectBranchLocalLeaves = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft)
            {
                byte result = left;
                return result;
            }
            byte result = right;
            return result;
        }
    }
    """;
const string DirectBranchEntryOperation = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            byte result = left;
            if (chooseLeft) return result;
            return right;
        }
    }
    """;
const string DirectBranchUnsupported = """
    namespace Fixture;
    public static class Exact
    {
        private static byte Identity(byte value) => value;
        public static byte Call(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft && Identity(left) > 0) return left;
            return right;
        }
        public static byte Fault(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft && left / right > 0) return left;
            return right;
        }
    }
    """;
const string DirectBranchShortCircuit = """
    namespace Fixture;
    public static class Exact
    {
        public static byte ShortCircuitAnd(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft && left > 0) return left;
            return right;
        }
        public static byte ShortCircuitOr(bool chooseLeft, byte left, byte right)
        {
            if (!chooseLeft || left <= 0) return right;
            return left;
        }
    }
    """;
const string DirectBranchNestedDag = """
    namespace Fixture;
    public static class Exact
    {
        public static byte ChooseNested(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft) return unchecked((byte)(left + 1));
            if (left > right) return unchecked((byte)(right ^ 0x55));
            return unchecked((byte)(right - 3));
        }
    }
    """;
const string NestedAssignmentJoin = """
    namespace Fixture;
    public static class Exact
    {
        public static byte ChooseAssigned(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = unchecked((byte)(left + 1));
            else if (left > right) result = unchecked((byte)(right ^ 0x55));
            else result = unchecked((byte)(right - 3));
            return result;
        }
    }
    """;
const string NestedAssignmentJoinReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static byte ChooseAssignedReordered(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (!chooseLeft)
            {
                if (left <= right) result = unchecked((byte)(right - 3));
                else result = unchecked((byte)(right ^ 0x55));
            }
            else result = unchecked((byte)(left + 1));
            return result;
        }
    }
    """;
const string TwoDiamondComposition = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Compose(bool first, bool second, byte left, byte right)
        {
            byte stage;
            if (first) stage = unchecked((byte)(left + 1));
            else stage = unchecked((byte)(right ^ 0x55));
            byte result;
            if (second) result = unchecked((byte)(stage + 2));
            else result = unchecked((byte)(stage - 3));
            return result;
        }
    }
    """;
const string ThreeWayMergePruned = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Select(bool first, bool second, byte left, byte right)
        {
            byte stable = left;
            byte selected;
            if (first) selected = unchecked((byte)(left + 1));
            else if (second) selected = unchecked((byte)(right ^ 0x55));
            else selected = unchecked((byte)(left + 1));
            if (selected == stable) return unchecked((byte)(selected ^ 0x33));
            return unchecked((byte)(selected + 2));
        }
    }
    """;
const string TwoDiamondCompositionReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static byte ComposeRenamed(bool first, bool second, byte lhs, byte rhs)
        {
            byte intermediate;
            if (!first) intermediate = unchecked((byte)(rhs ^ 0x55));
            else intermediate = unchecked((byte)(lhs + 1));
            byte output;
            if (!second) output = unchecked((byte)(intermediate - 3));
            else output = unchecked((byte)(intermediate + 2));
            return output;
        }
    }
    """;
const string TwoDiamondRepeatedArmWrite = "namespace Fixture; public static class Exact { public static int SelectComposed(bool outer, bool inner, sbyte left, sbyte right) { int first; int second; if (outer) { first = left + 1; first = right + 2; second = left + 3; } else { first = right + 4; second = left + 5; } if (inner == (first > 0)) { second = second + first; } else { second = second - first; } return first + second; } }";
const string TwoDiamondCompositionCall = """
    namespace Fixture;
    public static class Exact
    {
        private static byte Identity(byte value) => value;
        public static byte Compose(bool first, bool second, byte left, byte right)
        {
            byte stage;
            if (first) stage = unchecked((byte)(left + 1));
            else stage = unchecked((byte)(right ^ 0x55));
            byte result;
            if (second) result = Identity(unchecked((byte)(stage + 2)));
            else result = unchecked((byte)(stage - 3));
            return result;
        }
    }
    """;
const string TwoDiamondCompositionChecked = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Compose(bool first, bool second, byte left, byte right)
        {
            byte stage;
            if (first) stage = unchecked((byte)(left + 1));
            else stage = unchecked((byte)(right ^ 0x55));
            byte result;
            if (second) result = checked((byte)(stage + 2));
            else result = unchecked((byte)(stage - 3));
            return result;
        }
    }
    """;
const string TwoDiamondCompositionEffect = """
    namespace Fixture;
    public static class Exact
    {
        private static byte observed;
        public static byte Compose(bool first, bool second, byte left, byte right)
        {
            byte stage;
            if (first) stage = unchecked((byte)(left + 1));
            else stage = unchecked((byte)(right ^ 0x55));
            byte result;
            if (second) { observed++; result = unchecked((byte)(stage + 2)); }
            else result = unchecked((byte)(stage - 3));
            return result;
        }
    }
    """;
const string TwoDiamondCompositionMissingDefinition = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Compose(bool first, bool second, byte left, byte right)
        {
            byte stage;
            if (first) stage = unchecked((byte)(left + 1));
            byte result;
            if (second) result = unchecked((byte)(stage + 2));
            else result = unchecked((byte)(stage - 3));
            return result;
        }
    }
    """;
const string AssignmentCfgEarlyReturn = """
    namespace Fixture;
    public static class Exact
    {
        public static byte SelectEarly(bool outer, bool inner, byte left, byte right)
        {
            byte result;
            if (outer)
            {
                if (inner) return unchecked((byte)(left + 1));
                result = unchecked((byte)(right + 2));
            }
            else result = unchecked((byte)(left ^ 3));
            return result;
        }
    }
    """;
const string AssignmentCfgEarlyReturnReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static byte SelectEarlyReordered(bool outer, bool inner, byte left, byte right)
        {
            byte result;
            if (!outer) result = unchecked((byte)(left ^ 3));
            else
            {
                if (!inner) result = unchecked((byte)(right + 2));
                else return unchecked((byte)(left + 1));
            }
            return result;
        }
    }
    """;
const string AssignmentCfgLocalEarlyReturns = """
    namespace Fixture;
    public static class Exact
    {
        public static byte SelectLocal(bool chooseLeft, byte left, byte right)
        {
            if (chooseLeft)
            {
                byte selected = unchecked((byte)(left + 1));
                return selected;
            }
            byte fallback = unchecked((byte)(right ^ 3));
            return fallback;
        }
    }
    """;
const string AssignmentCfgLocalEarlyReturnsReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static byte SelectLocalReordered(bool chooseLeft, byte left, byte right)
        {
            if (!chooseLeft)
            {
                byte fallback = unchecked((byte)(right ^ 3));
                return fallback;
            }
            byte selected = unchecked((byte)(left + 1));
            return selected;
        }
    }
    """;
const string AssignmentCfgLoop = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Loop(bool execute, byte value)
        {
            bool keepGoing = execute;
            byte result = value;
            while (keepGoing)
            {
                keepGoing = false;
                result = unchecked((byte)(result + 1));
            }
            return result;
        }
    }
    """;
const string NestedAssignmentJoinCall = """
    namespace Fixture;
    public static class Exact
    {
        private static byte Identity(byte value) => value;
        public static byte ChooseAssigned(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = unchecked((byte)(left + 1));
            else if (left > right) result = unchecked((byte)(right ^ 0x55));
            else result = Identity(right);
            return result;
        }
    }
    """;
const string NestedAssignmentJoinMissingWrite = """
    namespace Fixture;
    public static class Exact
    {
        public static byte ChooseAssigned(bool chooseLeft, byte left, byte right)
        {
            byte result = 7;
            if (chooseLeft) result = unchecked((byte)(left + 1));
            else if (left > right) result = unchecked((byte)(right ^ 0x55));
            return result;
        }
    }
    """;
const string BranchJoin = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = unchecked((byte)(left + 1));
            else result = right;
            return result;
        }
    }
    """;
const string BranchJoinReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static byte Choose(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (!chooseLeft) result = right;
            else result = unchecked((byte)(left + 1));
            return result;
        }
    }
    """;
const string TwoLocalBranchJoin = """
    namespace Fixture;
    public static class Exact
    {
        public static int SelectBoth(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first;
            sbyte second;
            if (chooseLeft) { first = left; second = right; }
            else { first = right; second = left; }
            return first - second;
        }
    }
    """;
const string SameIncomingAssignmentJoin = """
    namespace Fixture;
    public static class Exact
    {
        public static byte SelectSame(bool chooseLeft, byte left, byte unused)
        {
            byte selected;
            if (chooseLeft) { selected = left; }
            else { selected = left; }
            return selected;
        }
    }
    """;
const string TwoLocalBranchJoinReordered = """
    namespace Fixture;
    public static class Exact
    {
        public static int SelectBoth(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first;
            sbyte second;
            if (!chooseLeft) { second = left; first = right; }
            else { second = right; first = left; }
            return first - second;
        }
    }
    """;
const string TwoLocalBranchJoinReassigned = """
    namespace Fixture;
    public static class Exact
    {
        public static int SelectBoth(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second; sbyte saved;
            if (chooseLeft) { saved = left; first = saved; saved = right; second = saved; }
            else { saved = right; first = saved; saved = left; second = saved; }
            return first - second;
        }
    }
    """;
const string TwoLocalBranchJoinSsaVersion = """
    namespace Fixture;
    public static class Exact
    {
        public static int SelectBoth(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second; sbyte saved;
            if (chooseLeft) { saved = left; saved = (sbyte)(saved + right); first = saved; saved = right; second = saved; }
            else { saved = right; saved = (sbyte)(saved + left); first = saved; saved = left; second = saved; }
            return first - second;
        }
    }
    """;
const string BuildSignatureRefusalFixture = """
    namespace Fixture;
    public class Exact
    {
        public byte Instance(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = left; else result = right;
            return result;
        }
        public static T Generic<T>(T value) => value;
        public static byte RefParameter(ref byte value) => value;
        public static object UnsupportedReturn(bool chooseLeft, byte left, byte right) => chooseLeft ? (object)left : right;
        public static byte UnsupportedParameter(bool chooseLeft, decimal value) => chooseLeft ? (byte)value : (byte)0;
        public static byte Supported(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = left; else result = right;
            return result;
        }
        public static byte TooManyParameters(bool chooseLeft, byte p01, byte p02, byte p03, byte p04, byte p05, byte p06, byte p07, byte p08, byte p09, byte p10, byte p11, byte p12, byte p13, byte p14, byte p15, byte p16) => chooseLeft ? p01 : p02;
    }
    """;
const string BuildStaticAbstractInterfaceFixture = """
    namespace Fixture;
    public interface Exact
    {
        static abstract byte Select(bool chooseLeft, byte left, byte right);
    }
    """;
const string BuildStaticVirtualInterfaceFixture = """
    namespace Fixture;
    public interface Exact
    {
        static virtual byte Select(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = left; else result = right;
            return result;
        }
    }
    """;
const string BuildAsyncSignatureFixture = """
    namespace Fixture;
    public static class Exact
    {
        public static async System.Threading.Tasks.Task<byte> Select(bool chooseLeft, byte left, byte right)
        {
            await System.Threading.Tasks.Task.Yield();
            byte result;
            if (chooseLeft) result = left; else result = right;
            return result;
        }
    }
    """;
const string SingleLocalReturnExpressionFixture = "namespace Fixture; public static class Exact { public static byte Select(bool chooseLeft, byte left, byte right) { byte result; if (chooseLeft) { result = left; } else { result = right; } return unchecked((byte)(result + 1)); } }";
const string EffectfulArmUpdateFixture = "namespace Fixture; public static class Exact { public static byte Select(bool chooseLeft, byte left, byte right) { byte result; if (chooseLeft) { result = left; result++; } else { result = right; result++; } return result; } }";
const string NonLocalBranchAssignmentFixture = "namespace Fixture; public static class Exact { private static byte Sink; public static byte Select(bool chooseLeft, byte left, byte right) { byte result; if (chooseLeft) { Sink = left; result = left; } else { Sink = right; result = right; } return result; } }";
const string NoReturnLiveLocalFixture = "namespace Fixture; public static class Exact { public static byte Select(bool chooseLeft, byte left, byte right) { byte unused; if (chooseLeft) { unused = left; } else { unused = right; } return left; } }";
const string PartialMethodDeclarationFixture = "namespace Fixture; public static partial class Exact { public static partial byte Select(bool chooseLeft, byte left, byte right); }";
const string PartialMethodImplementationFixture = "namespace Fixture; public static partial class Exact { public static partial byte Select(bool chooseLeft, byte left, byte right) { byte result; if (chooseLeft) { result = left; } else { result = right; } return result; } }";
const string LocalFunctionOwnershipFixture = "namespace Fixture; public static class Exact { public static byte Host(bool chooseLeft, byte left, byte right) { static byte Pick(bool chooseLeft, byte left, byte right) { if (chooseLeft) return left; return right; } return Pick(chooseLeft, left, right); } }";
const string TwoLocalBranchJoinUnsupported = """
    namespace Fixture;
    public static class Exact
    {
        private static sbyte Identity(sbyte value) => value;
        public static int Missing(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = left; second = right; }
            else { second = left; }
            return first - second;
        }
        public static int Duplicate(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = left; second = right; }
            else { first = right; first = left; }
            return first - second;
        }
        public static int CallInArm(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = Identity(left); second = right; }
            else { first = right; second = left; }
            return first - second;
        }
        public static int FaultInArm(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = (sbyte)(left / right); second = right; }
            else { first = right; second = left; }
            return first - second;
        }
        public static int CheckedInArm(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            if (chooseLeft) { first = checked((sbyte)(left + right)); second = right; }
            else { first = right; second = left; }
            return first - second;
        }
        public static int Loop(bool chooseLeft, sbyte left, sbyte right)
        {
            sbyte first; sbyte second;
            for (int i = 0; i < 1; i++) { }
            if (chooseLeft) { first = left; second = right; }
            else { first = right; second = left; }
            return first - second;
        }
    }
    """;
const string FixedDiamondRepeatedArmWrite = "namespace Fixture; public static class Exact { public static int SelectRepeatedWrite(bool condition, sbyte left, sbyte right) { int first; int second; if (condition) { first = left + 1; first = right + 2; second = left + 3; } else { first = right + 4; second = left + 5; } return first + second; } }";
const string FixedDiamondRepeatedFalseArmWrite = "namespace Fixture; public static class Exact { public static int SelectRepeatedFalseWrite(bool condition, sbyte left, sbyte right) { int first; int second; if (condition) { first = left + 1; second = right + 3; } else { first = right + 4; first = left + 2; second = left + 5; } return first + second; } }";
const string BranchUnsupported = """
    namespace Fixture;
    public static class Exact
    {
        private static byte Identity(byte value) => value;
        public static byte CallInArm(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = Identity(left);
            else result = right;
            return result;
        }
        public static byte FaultInArm(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft) result = unchecked((byte)(left / right));
            else result = right;
            return result;
        }
        public static byte ShortCircuit(bool chooseLeft, byte left, byte right)
        {
            byte result;
            if (chooseLeft && left > 0) result = left;
            else result = right;
            return result;
        }
    }
    """;
const string Conditional = """
    namespace Fixture;
    public static class Exact
    {
        public static uint Select(bool chooseLeft, uint left, uint right) => chooseLeft ? left : right;
        public static uint Nested(bool choose, uint a, uint b, uint c) => choose ? a + b : c;
    }
    """;
const string ConditionalWithUnselectedEffects = """
    namespace Fixture;
    public static class Exact
    {
        private static uint Call(uint value) => value;
        public static uint CallInUnselectedArm(uint safe) => false ? Call(safe) : safe;
        public static uint FaultInUnselectedArm(uint safe) => false ? 1u / 0u : safe;
    }
    """;
const string Checked = """
    namespace Fixture;
    public static class Exact
    {
        public static uint Add(uint left, uint right) => checked(left + right);
    }
    """;
const string Overloaded = """
    namespace Fixture;
    public readonly struct Scalar
    {
        public static Scalar operator +(Scalar left, Scalar right) => left;
    }
    public static class Exact { public static Scalar Add(Scalar left, Scalar right) => left + right; }
    """;
const string IntegralConversions = """
    namespace Fixture;
    public static class Exact
    {
        public static byte LowByte(ushort value) => (byte)value;
        public static byte LowSignedByte(int value) => unchecked((byte)value);
        public static uint ZeroExtend(byte value) => (uint)value;
        public static uint CharZeroExtend(char value) => (uint)value;
        public static int SignExtend(sbyte value) => (int)value;
        public static ushort SignedToUnsigned(sbyte value) => (ushort)value;
        public static long UnsignedToSignedWider(uint value) => (long)value;
        public static uint Reinterpret(int value) => unchecked((uint)value);
        public static byte CheckedNarrow(int value) => checked((byte)value);
    }
    """;
const string ShapeExpression = """
    namespace Fixture;
    public static class Exact
    {
        public static int ShapeOne(int left, int right) => (left <= right) ? unchecked(-(left + right)) : (~right);
    }
    """;
const string ShapeParenthesizedLocals = """
    namespace Fixture;
    public static class Exact
    {
        public static int Pick(int first, int second)
        {
            int sum = unchecked(first + second);
            int negated = -sum;
            int inverted = ~second;
            return ((first <= second) ? (negated) : (inverted));
        }
    }
    """;
const string ShapeReassignmentAndOverload = """
    namespace Fixture;
    public static class Exact
    {
        public static int Select(int lhs, int rhs)
        {
            int result = ~rhs;
            result = lhs <= rhs ? unchecked(-(lhs + rhs)) : result;
            return result;
        }
        public static long Select(long lhs, long rhs) => lhs <= rhs ? -(lhs + rhs) : ~rhs;
    }
    """;
const string GetValueSource = """
    namespace Fixture;
    public static class Exact
    {
        private static byte _state;
        private static byte Touch(byte value) { _state = value; return value; }
        public static ushort GetValue(byte hi, byte lo) => unchecked((ushort)((hi << 8) | lo));
        public static ushort GetValue(ushort hi, byte lo) => unchecked((ushort)((hi << 8) | lo));
        public static ushort GetValueRenamed(byte upper, byte lower) => (ushort)((upper << 8) | lower);
        public static ushort GetValueCall(byte hi, byte lo) => (ushort)((Touch(hi) << 8) | lo);
        public static ushort GetValueChecked(byte hi, byte lo) => checked((ushort)((hi << 8) | lo));
        public static int ShiftLeftMask(int value, int count) => value << count;
        public static long ShiftLeftMask(long value, int count) => value << count;
    }
    """;
const string GetValueWrongSignatureSource = """
    namespace Fixture;
    public static class Exact
    {
        public static ushort GetValue(ushort hi, byte lo) => unchecked((ushort)((hi << 8) | lo));
    }
    """;

var builder = new RoslynBehavioralScalarBuilder();
var addCompilation = Compile(Good);
Require(!addCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "Positive fixture must compile.");
var add = builder.Build(addCompilation, Method(addCompilation, "Add"));
Require(add.Accepted && add.Function is { BlockCount: 1, GraphNodeCount: 3 } graph &&
    graph.Parameters.Count == 2 && graph.ReturnType is { Width: 32, IsSigned: false } &&
    graph.Instructions.All(i => !string.IsNullOrEmpty(i.Origin.Path)), $"Pure uint addition must form typed BIR: {add.RefusalCode} {add.RefusalReason}.");
var less = builder.Build(addCompilation, Method(addCompilation, "Less"));
Require(less.Accepted && less.Function!.ReturnType is { IsBoolean: true, Width: 1 }, "Boolean comparison must have i1 result.");
var rightShiftCompilation = Compile(RightShift);
Require(!rightShiftCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "The built-in signed and unsigned right-shift source profile must compile.");
int rightShiftCases = 0;
int[] rightShiftCounts = [-65, -64, -63, -33, -32, -31, -1, 0, 1, 30, 31, 32, 33, 62, 63, 64, 65];
void CheckRightShift(string name, SpecialType resultType, SpecialType operandType, object[] values)
{
    IMethodSymbol symbol = ExactMethod(rightShiftCompilation, name, resultType, operandType, SpecialType.System_Int32);
    BehavioralIrResult result = builder.Build(rightShiftCompilation, symbol);
    Require(result.Accepted && result.Function is { } function && function.Instructions.Any(instruction =>
            instruction.Opcode == BehavioralOpcode.ShiftRight && instruction.Type.Width is 32 or 64),
        $"Generic scalar right shift must lower for {name}: {result.RefusalCode} {result.RefusalReason}.");
    MethodInfo oracle = LoadOracle(rightShiftCompilation, name, resultType, operandType, SpecialType.System_Int32);
    foreach (object value in values)
    foreach (int count in rightShiftCounts)
    {
        BigInteger expected = RuntimeBits(oracle.Invoke(null, [value, count])!, result.Function!.ReturnType.Width);
        BigInteger actual = Evaluate(result.Function!, value, count);
        Require(actual == expected,
            $"C# signedness/count-masked right-shift mismatch for {name} value {value} count {count}: {actual} != {expected}.");
        rightShiftCases++;
    }
}
CheckRightShift("Signed32", SpecialType.System_Int32, SpecialType.System_Int32,
    [int.MinValue, int.MinValue + 1, -1, 0, 1, int.MaxValue]);
CheckRightShift("Signed64", SpecialType.System_Int64, SpecialType.System_Int64,
    [long.MinValue, long.MinValue + 1, -1L, 0L, 1L, long.MaxValue]);
CheckRightShift("Unsigned32", SpecialType.System_UInt32, SpecialType.System_UInt32,
    [0u, 1u, 0x7fff_ffffu, 0x8000_0000u, uint.MaxValue]);
CheckRightShift("Unsigned64", SpecialType.System_UInt64, SpecialType.System_UInt64,
    [0UL, 1UL, 0x7fff_ffff_ffff_ffffUL, 0x8000_0000_0000_0000UL, ulong.MaxValue]);
Console.WriteLine($"BIR generic right shift PASS: signed/arithmetic and unsigned/logical widths 32/64; {rightShiftCases} oracle vectors over masked positive, negative, and oversized counts; source SHA-256 {SourceSha256(RightShift)}.");
foreach (string name in new[] { "Reverse", "UnusedFirst", "UnusedLast" })
{
    var mapped = builder.Build(addCompilation, Method(addCompilation, name));
    Require(mapped.Accepted && mapped.Function!.Instructions.Where(i => i.Opcode == BehavioralOpcode.Argument)
        .All(i => i.ArgumentOrdinal is >= 0 and < 2), $"Argument identity must retain signature ordinal for {name}.");
    if (name == "Reverse")
        Require(mapped.Function!.Instructions.Single(i => i.Opcode == BehavioralOpcode.Subtract).Operands.Select(id =>
            mapped.Function.Instructions.Single(n => n.Result == id).ArgumentOrdinal).SequenceEqual(new int?[] { 1, 0 }),
            "Reverse argument use order must remain distinct from signature order.");
}

var branchCompilation = Compile(Branch);
var branchSymbol = ExactMethod(branchCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(Branch) == "235db3bcb350586a0de076b64a381568bd0a73c3025db984a9765179e706c063" &&
    branchSymbol.Name == "Choose" && branchSymbol.ContainingType.ToDisplayString() == "Fixture.Exact" &&
    branchSymbol.ReturnType.SpecialType == SpecialType.System_Byte &&
    branchSymbol.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(new[]
        { SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte }),
    $"The statement-if fixture source and exact owned symbol must remain pinned: {SourceSha256(Branch)} / {branchSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.");
var branchRefusal = builder.Build(branchCompilation, branchSymbol);
Require(!branchRefusal.Accepted && branchRefusal.RefusalCode == "BIR0005",
    "Roslyn statement-if lowering remains refused: no CFG adapter is claimed.");
var directBranchBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var directBranchResult = directBranchBuilder.BuildDirectBranchReturns(branchCompilation, branchSymbol);
Require(directBranchResult.Accepted, $"The bounded pure direct-return CFG profile must lower: {directBranchResult.RefusalCode} {directBranchResult.RefusalReason}.");
Require(directBranchResult.Function!.ExactSymbol == branchSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) &&
    directBranchResult.Function.SemanticTextSha256 == SourceSha256(Branch),
    "Direct-return lowering must retain exact symbol identity and the diagnostic text digest.");
var genericDirectBranchResult = directBranchBuilder.BuildPureAssignmentCfg(branchCompilation, branchSymbol);
Require(genericDirectBranchResult.Accepted,
    $"The shared pure-assignment CFG path must accept the same direct-return source: {genericDirectBranchResult.RefusalCode} {genericDirectBranchResult.RefusalReason}.");
Require(genericDirectBranchResult.Function!.ExactSymbol == directBranchResult.Function.ExactSymbol &&
    genericDirectBranchResult.Function.SemanticTextSha256 == directBranchResult.Function.SemanticTextSha256 &&
    genericDirectBranchResult.Function.Parameters.SequenceEqual(directBranchResult.Function.Parameters) &&
    genericDirectBranchResult.Function.ReturnType == directBranchResult.Function.ReturnType &&
    genericDirectBranchResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) ==
        directBranchResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) &&
    genericDirectBranchResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) ==
        directBranchResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) &&
    genericDirectBranchResult.Function.BlockArguments.Count == directBranchResult.Function.BlockArguments.Count,
    "Shared and specialized lowering must preserve the same exact source identity, typed signature, predicates, return leaves and merge arity.");
var directLocalCompilation = Compile(DirectBranchLocalLeaves);
var directLocalSymbol = ExactMethod(directLocalCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
string directLocalSourceHash = SourceSha256(DirectBranchLocalLeaves);
Require(directLocalSourceHash == "e4134f45323a1ae60a5b9bce6aae803d2631390f78be9e4c074695da991fc10f",
    $"The definitely-assigned local-leaf direct-return source bytes must be pinned: {directLocalSourceHash}.");
var specializedDirectLocalResult = directBranchBuilder.BuildDirectBranchReturns(directLocalCompilation, directLocalSymbol);
var sharedDirectLocalResult = directBranchBuilder.BuildPureAssignmentCfg(directLocalCompilation, directLocalSymbol);
Console.WriteLine($"BIR direct-return local-leaf profile SHA256={directLocalSourceHash}; symbol={directLocalSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; specialized={specializedDirectLocalResult.RefusalCode ?? "Accepted"}/{specializedDirectLocalResult.RefusalReason ?? ""}; shared={sharedDirectLocalResult.RefusalCode ?? "Accepted"}/{sharedDirectLocalResult.RefusalReason ?? ""}; sharedBlocks={sharedDirectLocalResult.Function?.Blocks.Count ?? 0}; sharedBlockArguments={sharedDirectLocalResult.Function?.BlockArguments.Count ?? 0}.");
Require(!specializedDirectLocalResult.Accepted && specializedDirectLocalResult.RefusalCode == "BIRCFG0001" &&
        specializedDirectLocalResult.RefusalReason == "Only empty-operation Roslyn CFG blocks are supported by the pure branch-return profile.",
    $"The specialized direct-return compatibility guard must retain its bounded profile refusal for local leaves: {specializedDirectLocalResult.RefusalCode} {specializedDirectLocalResult.RefusalReason}.");
Require(sharedDirectLocalResult.Accepted && sharedDirectLocalResult.Function is not null,
    $"The shared CFG must independently lower definitely-assigned local leaves: {sharedDirectLocalResult.RefusalCode} {sharedDirectLocalResult.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(sharedDirectLocalResult.Function!, out string? directLocalValidationError),
    $"The shared CFG local-leaf form must validate: {directLocalValidationError}.");
Require(sharedDirectLocalResult.Function!.ExactSymbol == directLocalSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) &&
        sharedDirectLocalResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 1 &&
        sharedDirectLocalResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) == 2,
    "The shared CFG local-leaf form must retain one decision and both terminal return leaves for the exact symbol.");
Console.WriteLine($"BIR direct-return local-leaf diagnostic PASS: specialized guard refusal retained; shared CFG accepted exact pinned form; source SHA-256 {directLocalSourceHash}; no call-site migration.");
var directEntryOperationCompilation = Compile(DirectBranchEntryOperation);
var directEntryOperationSymbol = ExactMethod(directEntryOperationCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
string directEntryOperationSourceHash = SourceSha256(DirectBranchEntryOperation);
Require(directEntryOperationSourceHash == "79da9efc1fe5efb8aa72b97d495e00051dbc7272bf2652df888f142afb82811e",
    $"The entry-operation direct-return source bytes must be pinned: {directEntryOperationSourceHash}.");
var specializedEntryOperationResult = directBranchBuilder.BuildDirectBranchReturns(
    directEntryOperationCompilation, directEntryOperationSymbol);
Require(!specializedEntryOperationResult.Accepted && specializedEntryOperationResult.RefusalCode == "BIRCFG0001" &&
        specializedEntryOperationResult.RefusalReason == "Only empty-operation Roslyn CFG blocks are supported by the pure branch-return profile.",
    $"The established direct-branch refusal must remain exact when the entry/condition block has an operation: {specializedEntryOperationResult.RefusalCode} {specializedEntryOperationResult.RefusalReason}.");
var sharedEntryOperationResult = directBranchBuilder.BuildPureAssignmentCfg(
    directEntryOperationCompilation, directEntryOperationSymbol);
Require(sharedEntryOperationResult.Accepted && sharedEntryOperationResult.Function is not null,
    $"The shared pure-assignment CFG route must accept the pinned entry-operation diamond: {sharedEntryOperationResult.RefusalCode} {sharedEntryOperationResult.RefusalReason}.");
Require(new BehavioralScalarIrValidator().Validate(sharedEntryOperationResult.Function!, out string? entryOperationValidationError),
    $"The shared entry-operation CFG must validate: {entryOperationValidationError}.");
MethodInfo directEntryOperationOracle = LoadOracle(directEntryOperationCompilation, "Choose",
    SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Func<ulong[], ulong> directEntryOperationFast = CompileFastPureAssignmentCfg(sharedEntryOperationResult.Function!);
int directEntryOperationCases = 0;
for (int choose = 0; choose <= 1; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    ulong[] inputs = [(ulong)choose, (ulong)left, (ulong)right];
    ulong expected = (byte)directEntryOperationOracle.Invoke(null, [(bool)(choose != 0), (byte)left, (byte)right])!;
    Require(directEntryOperationFast(inputs) == expected,
        $"Entry-operation shared CFG disagreed with the compiled C# oracle at choose={choose}, left={left}, right={right}.");
    directEntryOperationCases++;
}
Require(directEntryOperationCases == 2 * 256 * 256,
    "The entry-operation shared CFG comparison must cover the complete bool × byte × byte domain.");
Console.WriteLine($"BIR direct-return entry-operation profile PASS: legacy refusal BIRCFG0001 preserved; shared validated CFG exhaustive oracle cases={directEntryOperationCases}; source SHA-256 {directEntryOperationSourceHash}.");
var directReorderedCompilation = Compile(BranchReturnReordered);
var directReorderedSymbol = ExactMethod(directReorderedCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(BranchReturnReordered) == "e49cc31f34347d75d0b183016ca1e4a30375004888e44a19ee409aad25f7cb0a",
    $"The reordered direct-return source bytes must be pinned: {SourceSha256(BranchReturnReordered)}.");
var directReorderedResult = directBranchBuilder.BuildDirectBranchReturns(directReorderedCompilation, directReorderedSymbol);
Require(directReorderedResult.Accepted,
    $"Equivalent inverted direct-return CFG must use the same lowering entry point: {directReorderedResult.RefusalCode} {directReorderedResult.RefusalReason}.");
var genericDirectReorderedResult = directBranchBuilder.BuildPureAssignmentCfg(directReorderedCompilation, directReorderedSymbol);
Require(genericDirectReorderedResult.Accepted,
    $"The shared pure-assignment CFG path must accept the same reordered direct-return source: {genericDirectReorderedResult.RefusalCode} {genericDirectReorderedResult.RefusalReason}.");
Require(genericDirectReorderedResult.Function!.ExactSymbol == directReorderedResult.Function!.ExactSymbol &&
    genericDirectReorderedResult.Function.SemanticTextSha256 == directReorderedResult.Function.SemanticTextSha256 &&
    genericDirectReorderedResult.Function.Parameters.SequenceEqual(directReorderedResult.Function.Parameters) &&
    genericDirectReorderedResult.Function.ReturnType == directReorderedResult.Function.ReturnType &&
    genericDirectReorderedResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) ==
        directReorderedResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) &&
    genericDirectReorderedResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) ==
        directReorderedResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) &&
    genericDirectReorderedResult.Function.BlockArguments.Count == directReorderedResult.Function.BlockArguments.Count,
    "Shared and specialized lowering must preserve the reordered source's typed signature, predicates, return leaves and merge arity.");
var unsupportedDirectCompilation = Compile(DirectBranchUnsupported);
Require(SourceSha256(DirectBranchUnsupported) == "ea058b340ed447e772ccefa252a8b7261ad5e70ecdaa024292e1320c5efb0dbc",
    $"The direct-return negative source corpus bytes must be pinned: {SourceSha256(DirectBranchUnsupported)}.");
foreach (string unsupportedName in new[] { "Call", "Fault" })
{
    var unsupportedSymbol = ExactMethod(unsupportedDirectCompilation, unsupportedName, SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
    var unsupportedResult = directBranchBuilder.BuildDirectBranchReturns(unsupportedDirectCompilation, unsupportedSymbol);
    var genericUnsupportedResult = directBranchBuilder.BuildPureAssignmentCfg(unsupportedDirectCompilation, unsupportedSymbol);
    string expectedReason = unsupportedName switch
    {
        "Call" => "Unsupported operation kind Invocation.",
        "Fault" => "Unsupported binary operation, overload, or mixed-width operands.",
        _ => throw new InvalidOperationException($"Unexpected pinned direct-return refusal case: {unsupportedName}.")
    };
    Require(!unsupportedResult.Accepted && unsupportedResult.RefusalCode == "BIRCFG0001" &&
        unsupportedResult.RefusalReason == expectedReason &&
        !genericUnsupportedResult.Accepted && genericUnsupportedResult.RefusalCode == unsupportedResult.RefusalCode &&
        genericUnsupportedResult.RefusalReason == expectedReason,
        $"Direct-return calls and partial operations must refuse explicitly: {unsupportedName}.");
}
Console.WriteLine("BIR direct-return refusal reason parity PASS: pinned Call and Fault rejected by specialized and shared CFG with exact reason strings.");
var shortCircuitCompilation = Compile(DirectBranchShortCircuit);
Require(SourceSha256(DirectBranchShortCircuit) == "549a7b3437f50ec9303a1b99634be490d2631012c201f488d02769f3c5498a30",
    $"The direct-return short-circuit source bytes must be pinned: {SourceSha256(DirectBranchShortCircuit)}.");
var shortCircuitAndSymbol = ExactMethod(shortCircuitCompilation, "ShortCircuitAnd", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var shortCircuitOrSymbol = ExactMethod(shortCircuitCompilation, "ShortCircuitOr", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var shortCircuitAndResult = directBranchBuilder.BuildDirectBranchReturns(shortCircuitCompilation, shortCircuitAndSymbol);
var shortCircuitOrResult = directBranchBuilder.BuildDirectBranchReturns(shortCircuitCompilation, shortCircuitOrSymbol);
var genericShortCircuitAndResult = directBranchBuilder.BuildPureAssignmentCfg(shortCircuitCompilation, shortCircuitAndSymbol);
var genericShortCircuitOrResult = directBranchBuilder.BuildPureAssignmentCfg(shortCircuitCompilation, shortCircuitOrSymbol);
Require(shortCircuitAndResult.Accepted && shortCircuitOrResult.Accepted &&
        genericShortCircuitAndResult.Accepted && genericShortCircuitOrResult.Accepted,
    $"Pure short-circuit direct-return CFGs must preserve their conditional edges: AND={shortCircuitAndResult.RefusalCode} {shortCircuitAndResult.RefusalReason}; OR={shortCircuitOrResult.RefusalCode} {shortCircuitOrResult.RefusalReason}.");
foreach ((string Name, BehavioralScalarControlFlowFunction Function) shortCircuit in new[]
{
    ("AND-specialized", shortCircuitAndResult.Function!), ("OR-specialized", shortCircuitOrResult.Function!),
    ("AND-shared", genericShortCircuitAndResult.Function!), ("OR-shared", genericShortCircuitOrResult.Function!)
})
{
    BehavioralBasicBlock[] predicates = shortCircuit.Function.Blocks
        .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
    Require(predicates.Length >= 2 && predicates.Select(block => block.Terminator.Condition).Distinct().Count() >= 2,
        $"Short-circuit {shortCircuit.Name} must retain separate first and RHS predicate blocks.");
}
var nestedDagCompilation = Compile(DirectBranchNestedDag);
Require(SourceSha256(DirectBranchNestedDag) == "a1a906a3ce18c7b758b4ee991d78c1282f911184bb235b4288cd162b4ca15cac",
    $"The composed three-return DAG source bytes must be pinned: {SourceSha256(DirectBranchNestedDag)}.");
var nestedDagSymbol = ExactMethod(nestedDagCompilation, "ChooseNested", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nestedDagResult = directBranchBuilder.BuildDirectBranchReturns(nestedDagCompilation, nestedDagSymbol);
Require(nestedDagResult.Accepted,
    $"The bounded nested pure branch-return DAG must lower compositionally: {nestedDagResult.RefusalCode} {nestedDagResult.RefusalReason}.");
var genericNestedDagResult = directBranchBuilder.BuildPureAssignmentCfg(nestedDagCompilation, nestedDagSymbol);
Require(genericNestedDagResult.Accepted,
    $"The shared pure-assignment CFG path must accept the same nested direct-return DAG: {genericNestedDagResult.RefusalCode} {genericNestedDagResult.RefusalReason}.");
Require(nestedDagResult.Function!.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) == 3 &&
        nestedDagResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 2 &&
        genericNestedDagResult.Function!.ExactSymbol == nestedDagResult.Function.ExactSymbol &&
        genericNestedDagResult.Function.SemanticTextSha256 == nestedDagResult.Function.SemanticTextSha256 &&
        genericNestedDagResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) == 3 &&
        genericNestedDagResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 2,
    "The nested DAG must preserve both predicates and all three direct-return leaves.");
var nestedAssignmentCompilation = Compile(NestedAssignmentJoin);
var nestedAssignmentSymbol = ExactMethod(nestedAssignmentCompilation, "ChooseAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(NestedAssignmentJoin) == "725a011ca71099f2d108c07007b3e782335dd8fb26e406e1246b86ace73fb1a1",
    $"The composed nested assignment source bytes must be pinned: {SourceSha256(NestedAssignmentJoin)}.");
var nestedAssignmentBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var nestedAssignmentResult = nestedAssignmentBuilder.BuildNestedAssignmentJoin(nestedAssignmentCompilation, nestedAssignmentSymbol);
Require(nestedAssignmentResult.Accepted,
    $"The bounded nested assignment-join must lower: {nestedAssignmentResult.RefusalCode} {nestedAssignmentResult.RefusalReason}.");
var sharedNestedAssignmentPairResult = nestedAssignmentBuilder.BuildPureAssignmentCfg(
    nestedAssignmentCompilation, nestedAssignmentSymbol);
Require(sharedNestedAssignmentPairResult.Accepted,
    $"The shared CFG must accept the exact specialized nested-assignment source: {sharedNestedAssignmentPairResult.RefusalCode} {sharedNestedAssignmentPairResult.RefusalReason}.");
Require(nestedAssignmentResult.Function!.Blocks.Count == 6 &&
        nestedAssignmentResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 2 &&
        nestedAssignmentResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) == 3 &&
        nestedAssignmentResult.Function.BlockArguments.Count == 1 &&
        nestedAssignmentResult.Function.BlockArguments[0].IncomingByPredecessor.Count == 3,
    "The nested assignment profile must preserve two predicates, three assignment leaves and all three merge inputs.");
Require(sharedNestedAssignmentPairResult.Function!.ExactSymbol == nestedAssignmentResult.Function.ExactSymbol &&
        sharedNestedAssignmentPairResult.Function.SemanticTextSha256 == nestedAssignmentResult.Function.SemanticTextSha256 &&
        sharedNestedAssignmentPairResult.Function.Parameters.SequenceEqual(nestedAssignmentResult.Function.Parameters) &&
        sharedNestedAssignmentPairResult.Function.ReturnType == nestedAssignmentResult.Function.ReturnType &&
        sharedNestedAssignmentPairResult.Function.Blocks.Count == nestedAssignmentResult.Function.Blocks.Count &&
        sharedNestedAssignmentPairResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 2 &&
        sharedNestedAssignmentPairResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) == 3 &&
        sharedNestedAssignmentPairResult.Function.BlockArguments.Count == 1 &&
        sharedNestedAssignmentPairResult.Function.BlockArguments[0].IncomingByPredecessor.Count == 3 &&
        HasNestedThreeLeafAssignmentGraph(nestedAssignmentResult.Function) &&
        HasNestedThreeLeafAssignmentGraph(sharedNestedAssignmentPairResult.Function) &&
        new BehavioralScalarIrValidator().Validate(nestedAssignmentResult.Function, out _) &&
        new BehavioralScalarIrValidator().Validate(sharedNestedAssignmentPairResult.Function, out _),
    "The paired original nested-assignment paths must preserve exact identity, typed signature, two-condition/three-leaf topology, predecessor mapping, merge arity and validator acceptance.");
var nestedAssignmentOracle = LoadOracle(nestedAssignmentCompilation, "ChooseAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var genericNestedAssignmentBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var genericNestedAssignmentResult = genericNestedAssignmentBuilder.BuildPureAssignmentCfg(
    nestedAssignmentCompilation, nestedAssignmentSymbol);
Require(genericNestedAssignmentResult.Accepted,
    $"The generic assignment CFG entry point must lower the held-out nested assignment topology: {genericNestedAssignmentResult.RefusalCode} {genericNestedAssignmentResult.RefusalReason}.");
Require(genericNestedAssignmentResult.Function!.Blocks.Count == 6 &&
        genericNestedAssignmentResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 2 &&
        genericNestedAssignmentResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) == 3 &&
        genericNestedAssignmentResult.Function.BlockArguments.Count == 1 &&
        genericNestedAssignmentResult.Function.BlockArguments[0].IncomingByPredecessor.Count == 3,
    "The generic assignment CFG must retain both nested predicates and all three assignment predecessors at the join.");
string genericNestedRenamedSource = NestedAssignmentJoinReordered
    .Replace("ChooseAssignedReordered", "ChooseRenamedAssigned", StringComparison.Ordinal)
    .Replace("chooseLeft", "takeFirst", StringComparison.Ordinal)
    .Replace("left", "lhs", StringComparison.Ordinal)
    .Replace("right", "rhs", StringComparison.Ordinal)
    .Replace("result", "selected", StringComparison.Ordinal);
var genericNestedAssignmentReorderedCompilation = Compile(genericNestedRenamedSource);
var genericNestedAssignmentReorderedSymbol = ExactMethod(genericNestedAssignmentReorderedCompilation,
    "ChooseRenamedAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var genericNestedAssignmentReorderedResult = genericNestedAssignmentBuilder.BuildPureAssignmentCfg(
    genericNestedAssignmentReorderedCompilation, genericNestedAssignmentReorderedSymbol);
Require(genericNestedAssignmentReorderedResult.Accepted,
    $"The generic assignment CFG entry point must lower the alpha-renamed, inverted-predicate topology: {genericNestedAssignmentReorderedResult.RefusalCode} {genericNestedAssignmentReorderedResult.RefusalReason}.");
var genericNestedAssignmentReorderedOracle = LoadOracle(genericNestedAssignmentReorderedCompilation,
    "ChooseRenamedAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
string genericNestedCallSource = NestedAssignmentJoin
    .Replace("namespace Fixture;", "namespace Fixture; public static class Helpers { public static byte Identity(byte value) => value; }", StringComparison.Ordinal)
    .Replace("result = unchecked((byte)(right - 3));", "result = Helpers.Identity(right);", StringComparison.Ordinal);
var genericNestedCallCompilation = Compile(genericNestedCallSource);
Require(!genericNestedAssignmentBuilder.BuildPureAssignmentCfg(genericNestedCallCompilation,
        ExactMethod(genericNestedCallCompilation, "ChooseAssigned", SpecialType.System_Byte,
            SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)).Accepted,
    "The generic nested assignment profile must refuse an effect-capable call in a leaf.");
string genericNestedCheckedSource = NestedAssignmentJoin
    .Replace("unchecked((byte)(left + 1))", "checked((byte)(left + 1))", StringComparison.Ordinal);
Require(SourceSha256(genericNestedCheckedSource) == "acbbfba6aa12e4e9c8a8b3f36fe75edd3e56f3c3c725bd5e9ae7e63e2b17344d",
    $"The nested-assignment checked-conversion refusal source bytes must be pinned: {SourceSha256(genericNestedCheckedSource)}.");
var genericNestedCheckedCompilation = Compile(genericNestedCheckedSource);
var genericNestedCheckedSymbol = ExactMethod(genericNestedCheckedCompilation, "ChooseAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var legacyNestedCheckedRefusal = nestedAssignmentBuilder.BuildNestedAssignmentJoin(
    genericNestedCheckedCompilation, genericNestedCheckedSymbol);
var sharedNestedCheckedRefusal = nestedAssignmentBuilder.BuildPureAssignmentCfg(
    genericNestedCheckedCompilation, genericNestedCheckedSymbol);
Require(!legacyNestedCheckedRefusal.Accepted && !sharedNestedCheckedRefusal.Accepted &&
        legacyNestedCheckedRefusal.RefusalCode == "BIRCFG0001" &&
        legacyNestedCheckedRefusal.RefusalCode == sharedNestedCheckedRefusal.RefusalCode &&
        legacyNestedCheckedRefusal.RefusalReason == "Unsupported operation kind Conversion." &&
        sharedNestedCheckedRefusal.RefusalReason == "Unsupported operation kind Conversion.",
    $"Checked-conversion refusal must preserve exact reasons across nested-assignment paths: specialized={legacyNestedCheckedRefusal.RefusalCode}/{legacyNestedCheckedRefusal.RefusalReason}, shared={sharedNestedCheckedRefusal.RefusalCode}/{sharedNestedCheckedRefusal.RefusalReason}.");
string genericNestedMissingDefSource = NestedAssignmentJoinMissingWrite
    .Replace("byte result = 7;", "byte result;", StringComparison.Ordinal);
var genericNestedMissingDefCompilation = Compile(genericNestedMissingDefSource);
Require(genericNestedMissingDefCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Id == "CS0165") &&
        !genericNestedAssignmentBuilder.BuildPureAssignmentCfg(genericNestedMissingDefCompilation,
            ExactMethod(genericNestedMissingDefCompilation, "ChooseAssigned", SpecialType.System_Byte,
                SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)).Accepted,
    "The generic nested assignment profile must refuse a merge whose C# local is not definitely assigned.");
string genericNestedComparisonMutationSource = genericNestedRenamedSource
    .Replace("lhs <= rhs", "lhs < rhs", StringComparison.Ordinal);
var genericNestedComparisonMutationCompilation = Compile(genericNestedComparisonMutationSource);
var genericNestedComparisonMutationSymbol = ExactMethod(genericNestedComparisonMutationCompilation,
    "ChooseRenamedAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var genericNestedComparisonMutationResult = genericNestedAssignmentBuilder.BuildPureAssignmentCfg(
    genericNestedComparisonMutationCompilation, genericNestedComparisonMutationSymbol);
Require(genericNestedComparisonMutationResult.Accepted,
    "The generic nested equality-boundary mutation must remain a well-typed diagnostic input.");
bool genericNestedComparisonMutationDiverged = false;
int genericNestedAssignmentOracleCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    object[] inputs = [choose != 0, (byte)left, (byte)right];
    byte expected = (byte)nestedAssignmentOracle.Invoke(null, inputs)!;
    Require(EvaluatePureAssignmentCfg(genericNestedAssignmentResult.Function!, inputs) == expected,
        $"Generic nested assignment CFG mismatch at ({choose != 0}, {left}, {right}).");
    Require(EvaluatePureAssignmentCfg(genericNestedAssignmentReorderedResult.Function!, inputs) ==
            (byte)genericNestedAssignmentReorderedOracle.Invoke(null, inputs)!,
        $"Generic reordered nested assignment CFG mismatch at ({choose != 0}, {left}, {right}).");
    genericNestedComparisonMutationDiverged |= EvaluatePureAssignmentCfg(
        genericNestedComparisonMutationResult.Function!, inputs) !=
        (byte)genericNestedAssignmentReorderedOracle.Invoke(null, inputs)!;
    genericNestedAssignmentOracleCases++;
}
Require(genericNestedAssignmentOracleCases == 131_072 && genericNestedComparisonMutationDiverged,
    "Generic nested and inverted assignment CFGs must match independent exhaustive C# oracles and expose the equality-boundary mutation.");
Console.WriteLine($"BIR-CFG generic nested assignment PASS: topology-independent nested three-leaf join and alpha-renamed/inverted source each matched {genericNestedAssignmentOracleCases} bool × byte × byte oracle vectors; equality-boundary mutation detected; call, checked conversion and definite-assignment refusals checked.");

Require(SourceSha256(TwoDiamondComposition) == "da5638501c30d82d7c1c84885608147b9a681215b7c9de6196f061d3369fbcc8" &&
        SourceSha256(TwoDiamondCompositionReordered) == "8f38e91bce1228d50fe1d51132c0aa9fddcf6e319a31b9946cebdf13b5b891da",
    $"The two-diamond source forms must remain byte-pinned: {SourceSha256(TwoDiamondComposition)} / {SourceSha256(TwoDiamondCompositionReordered)}.");
var twoDiamondCompilation = Compile(TwoDiamondComposition);
var twoDiamondSymbol = ExactMethod(twoDiamondCompilation, "Compose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var twoDiamondBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var twoDiamondResult = twoDiamondBuilder.BuildPureAssignmentCfg(twoDiamondCompilation, twoDiamondSymbol);
Require(twoDiamondResult.Accepted,
    $"The generic assignment CFG must lower the composed two-diamond topology: {twoDiamondResult.RefusalCode} {twoDiamondResult.RefusalReason}.");
BehavioralScalarControlFlowFunction twoDiamondFunction = twoDiamondResult.Function!;
BehavioralBasicBlock[] twoDiamondConditionBlocks = twoDiamondFunction.Blocks
    .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
BehavioralBasicBlock twoDiamondReturnBlock = twoDiamondFunction.Blocks
    .Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return);
Require(twoDiamondFunction.Blocks.Count == 7 && twoDiamondConditionBlocks.Length == 2 &&
        twoDiamondFunction.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) == 4 &&
        twoDiamondFunction.BlockArguments.Count == 2,
    $"The two-diamond graph must retain 7 blocks, two conditional branches, four arm-to-join edges, and two typed merges; observed blocks={twoDiamondFunction.Blocks.Count}, conditionals={twoDiamondConditionBlocks.Length}, branches={twoDiamondFunction.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch)}, merges={twoDiamondFunction.BlockArguments.Count}.");
BehavioralBlockArgument twoDiamondFirstMerge = twoDiamondFunction.BlockArguments
    .Single(merge => twoDiamondConditionBlocks.Any(block => block.Id == merge.BlockId));
BehavioralBlockArgument twoDiamondFinalMerge = twoDiamondFunction.BlockArguments
    .Single(merge => merge.BlockId == twoDiamondReturnBlock.Id);
HashSet<string> ExactPredecessors(string target) => twoDiamondFunction.Blocks
    .Where(block => block.Terminator.TrueTarget == target || block.Terminator.FalseTarget == target)
    .Select(block => block.Id).ToHashSet(StringComparer.Ordinal);
foreach (BehavioralBlockArgument merge in new[] { twoDiamondFirstMerge, twoDiamondFinalMerge })
{
    HashSet<string> predecessors = ExactPredecessors(merge.BlockId);
    Require(merge.IncomingByPredecessor.Count == 2 && predecessors.Count == 2 &&
            predecessors.SetEquals(merge.IncomingByPredecessor.Keys),
        $"Two-diamond merge {merge.Id} must have exact predecessor-keyed inputs, not merely two values.");
}
BehavioralBasicBlock twoDiamondSecondCondition = twoDiamondConditionBlocks
    .Single(block => block.Id == twoDiamondFirstMerge.BlockId);
string[] twoDiamondSecondArms = [twoDiamondSecondCondition.Terminator.TrueTarget!, twoDiamondSecondCondition.Terminator.FalseTarget!];
Require(twoDiamondSecondArms.All(armId => twoDiamondFunction.Blocks.Single(block => block.Id == armId)
            .Instructions.Any(instruction => instruction.Operands.Contains(twoDiamondFirstMerge.Id, StringComparer.Ordinal))) &&
        twoDiamondFinalMerge.IncomingByPredecessor.All(pair => twoDiamondFunction.Blocks.Single(block => block.Id == pair.Key)
            .Instructions.Any(instruction => instruction.Result == pair.Value)),
    "The first typed merge must feed both arms of the second diamond, whose values reach the exact second merge.");
var twoDiamondOracleMethod = LoadOracle(twoDiamondCompilation, "Compose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var twoDiamondOracle = twoDiamondOracleMethod.CreateDelegate<Func<bool, bool, byte, byte, byte>>();
var twoDiamondFast = CompileFastPureAssignmentCfg(twoDiamondFunction);
var twoDiamondReorderedCompilation = Compile(TwoDiamondCompositionReordered);
var twoDiamondReorderedSymbol = ExactMethod(twoDiamondReorderedCompilation, "ComposeRenamed", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var twoDiamondReorderedResult = twoDiamondBuilder.BuildPureAssignmentCfg(twoDiamondReorderedCompilation,
    twoDiamondReorderedSymbol);
Require(twoDiamondReorderedResult.Accepted,
    $"The alpha-renamed/inverted two-diamond source must use the same CFG entry point: {twoDiamondReorderedResult.RefusalCode} {twoDiamondReorderedResult.RefusalReason}.");
var twoDiamondReorderedOracleMethod = LoadOracle(twoDiamondReorderedCompilation, "ComposeRenamed", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var twoDiamondReorderedOracle = twoDiamondReorderedOracleMethod.CreateDelegate<Func<bool, bool, byte, byte, byte>>();
var twoDiamondReorderedFast = CompileFastPureAssignmentCfg(twoDiamondReorderedResult.Function!);
ulong[] twoDiamondInputs = new ulong[4];
long twoDiamondOracleCases = 0;
for (int first = 0; first < 2; first++)
for (int second = 0; second < 2; second++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    bool firstCondition = first != 0, secondCondition = second != 0;
    byte leftByte = (byte)left, rightByte = (byte)right;
    twoDiamondInputs[0] = firstCondition ? 1UL : 0UL;
    twoDiamondInputs[1] = secondCondition ? 1UL : 0UL;
    twoDiamondInputs[2] = leftByte;
    twoDiamondInputs[3] = rightByte;
    byte expected = twoDiamondOracle(firstCondition, secondCondition, leftByte, rightByte);
    byte modeled = (byte)twoDiamondFast(twoDiamondInputs);
    if (modeled != expected)
        throw new InvalidOperationException($"Two-diamond generic CFG oracle mismatch at ({firstCondition}, {secondCondition}, {left}, {right}): {modeled} != {expected}.");
    byte reorderedExpected = twoDiamondReorderedOracle(firstCondition, secondCondition, leftByte, rightByte);
    byte reorderedModeled = (byte)twoDiamondReorderedFast(twoDiamondInputs);
    if (reorderedModeled != reorderedExpected)
        throw new InvalidOperationException($"Alpha-renamed/inverted two-diamond generic CFG mismatch at ({firstCondition}, {secondCondition}, {left}, {right}): {reorderedModeled} != {reorderedExpected}.");
    twoDiamondOracleCases++;
}
Require(twoDiamondOracleCases == 262_144,
    "Both two-diamond forms must cover the exhaustive bool × bool × byte × byte input domain.");
var twoDiamondEdgeMutationCompilation = Compile(TwoDiamondComposition.Replace(
    "if (first)", "if (!first)", StringComparison.Ordinal));
var twoDiamondEdgeMutationResult = twoDiamondBuilder.BuildPureAssignmentCfg(twoDiamondEdgeMutationCompilation,
    ExactMethod(twoDiamondEdgeMutationCompilation, "Compose", SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte));
Require(twoDiamondEdgeMutationResult.Accepted,
    "The source-level edge mutation must remain a well-typed generic CFG input.");
var twoDiamondEdgeMutationOracle = LoadOracle(twoDiamondEdgeMutationCompilation, "Compose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)
    .CreateDelegate<Func<bool, bool, byte, byte, byte>>();
var twoDiamondEdgeMutationFast = CompileFastPureAssignmentCfg(twoDiamondEdgeMutationResult.Function!);
var twoDiamondConstantMutationCompilation = Compile(TwoDiamondComposition.Replace(
    "right ^ 0x55", "right ^ 0x54", StringComparison.Ordinal));
var twoDiamondConstantMutationResult = twoDiamondBuilder.BuildPureAssignmentCfg(twoDiamondConstantMutationCompilation,
    ExactMethod(twoDiamondConstantMutationCompilation, "Compose", SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte));
Require(twoDiamondConstantMutationResult.Accepted,
    "The source-level constant mutation must remain a well-typed generic CFG input.");
var twoDiamondConstantMutationFast = CompileFastPureAssignmentCfg(twoDiamondConstantMutationResult.Function!);
Require(twoDiamondEdgeMutationFast([1, 1, 0, 1]) != twoDiamondOracle(true, true, 0, 1) &&
        twoDiamondEdgeMutationOracle(true, true, 0, 1) != twoDiamondOracle(true, true, 0, 1) &&
        twoDiamondConstantMutationFast([0, 1, 0, 0]) != twoDiamondOracle(false, true, 0, 0),
    "The source-level edge and constant mutations must diverge from the independent base-source oracle.");
var twoDiamondStaleValues = twoDiamondFunction.Blocks.SelectMany(block => block.Instructions)
    .Where(instruction => instruction.Opcode == BehavioralOpcode.Argument).ToArray();
string twoDiamondStaleArgument = twoDiamondStaleValues.Single(instruction => instruction.ArgumentOrdinal == 3).Result;
BehavioralBasicBlock twoDiamondMutationArm = twoDiamondFunction.Blocks.Single(block =>
    block.Id == twoDiamondSecondCondition.Terminator.TrueTarget &&
    block.Instructions.Any(instruction => instruction.Operands.Contains(twoDiamondFirstMerge.Id, StringComparer.Ordinal)));
BehavioralInstruction twoDiamondMutationConsumer = twoDiamondMutationArm.Instructions
    .Single(instruction => instruction.Operands.Contains(twoDiamondFirstMerge.Id, StringComparer.Ordinal));
BehavioralInstruction twoDiamondStaleConsumer = twoDiamondMutationConsumer with
{
    Operands = twoDiamondMutationConsumer.Operands.Select(operand => operand == twoDiamondFirstMerge.Id
        ? twoDiamondStaleArgument : operand).ToArray()
};
BehavioralScalarControlFlowFunction twoDiamondStaleMutation = twoDiamondFunction with
{
    Blocks = twoDiamondFunction.Blocks.Select(block => block.Id == twoDiamondMutationArm.Id
        ? block with { Instructions = block.Instructions.Select(instruction => instruction == twoDiamondMutationConsumer
            ? twoDiamondStaleConsumer : instruction).ToArray() }
        : block).ToArray()
};
Require(new BehavioralScalarIrValidator().Validate(twoDiamondStaleMutation, out _),
    "Replacing the first merge operand with a same-typed dominating parameter must remain structurally valid.");
var twoDiamondStaleFast = CompileFastPureAssignmentCfg(twoDiamondStaleMutation);
Require((byte)twoDiamondStaleFast([1, 1, 7, 3]) != twoDiamondOracle(true, true, 7, 3),
    "The well-typed stale-SSA mutation must diverge from the independent C# oracle.");
foreach ((string Name, string Source) in new[]
{
    ("call", TwoDiamondCompositionCall), ("checked", TwoDiamondCompositionChecked),
    ("effect", TwoDiamondCompositionEffect), ("definite assignment", TwoDiamondCompositionMissingDefinition)
})
{
    CSharpCompilation refusalCompilation = Compile(Source);
    IMethodSymbol refusalSymbol = ExactMethod(refusalCompilation, "Compose", SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
    if (Name == "definite assignment")
        Require(refusalCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Id == "CS0165"),
            "The two-diamond definite-assignment negative must retain C# CS0165.");
    Require(!twoDiamondBuilder.BuildPureAssignmentCfg(refusalCompilation, refusalSymbol).Accepted,
        $"The two-diamond generic profile must refuse {Name} semantics.");
}
Console.WriteLine($"BIR-CFG two-diamond composition PASS: two predecessor-indexed joins, first merge feeds both second arms, two source forms each matched {twoDiamondOracleCases} bool × bool × byte × byte vectors; source SHA-256 {SourceSha256(TwoDiamondComposition)} / {SourceSha256(TwoDiamondCompositionReordered)}; edge/constant and valid stale-SSA mutations detected; call/checked/effect/definite-assignment refusals checked.");

Require(SourceSha256(TwoDiamondRepeatedArmWrite) == "1339b139e4e085df2072ab0860df19deca9a792b4ba7f79b4ef1bca8e7f78009",
    $"The composed two-diamond repeated-write fixture bytes must be pinned: {SourceSha256(TwoDiamondRepeatedArmWrite)}.");
var twoDiamondRepeatedWriteCompilation = CompileExactSourceBytes(Encoding.UTF8.GetBytes(TwoDiamondRepeatedArmWrite),
    "fixtures/TwoDiamondRepeatedArmWrite.cs", "TwoDiamondRepeatedArmWrite");
Require(twoDiamondRepeatedWriteCompilation.GetDiagnostics().All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error),
    "The pinned composed repeated-write source must compile cleanly.");
var twoDiamondRepeatedWriteSymbol = ExactMethod(twoDiamondRepeatedWriteCompilation, "SelectComposed", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
SyntaxNode twoDiamondRepeatedWriteDeclaration = twoDiamondRepeatedWriteSymbol.DeclaringSyntaxReferences.Single().GetSyntax();
IMethodBodyOperation twoDiamondRepeatedWriteBody = (IMethodBodyOperation)twoDiamondRepeatedWriteCompilation
    .GetSemanticModel(twoDiamondRepeatedWriteDeclaration.SyntaxTree).GetOperation(twoDiamondRepeatedWriteDeclaration)!;
ControlFlowGraph twoDiamondRepeatedWriteRoslyn = ControlFlowGraph.Create(twoDiamondRepeatedWriteBody);
BasicBlock[] twoDiamondRepeatedWriteRoslynConditions = twoDiamondRepeatedWriteRoslyn.Blocks
    .Where(block => block.BranchValue is not null &&
        block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
        block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular).OrderBy(block => block.Ordinal).ToArray();
Require(twoDiamondRepeatedWriteRoslyn.Blocks.Length == 9 &&
        twoDiamondRepeatedWriteRoslyn.Blocks.Count(block => block.Kind == BasicBlockKind.Entry) == 1 &&
        twoDiamondRepeatedWriteRoslyn.Blocks.Count(block => block.Kind == BasicBlockKind.Exit) == 1 &&
        twoDiamondRepeatedWriteRoslynConditions.Length == 2,
    $"The composed source must form the exact 9-block Roslyn graph with entry/exit and two ordinary conditional blocks; blocks={twoDiamondRepeatedWriteRoslyn.Blocks.Length}, conditions={twoDiamondRepeatedWriteRoslynConditions.Length}.");
BasicBlock twoDiamondRepeatedWriteFirstCondition = twoDiamondRepeatedWriteRoslynConditions[0];
BasicBlock twoDiamondRepeatedWriteSecondCondition = twoDiamondRepeatedWriteRoslynConditions[1];
BasicBlock[] twoDiamondRepeatedWriteFirstArms = [
    twoDiamondRepeatedWriteFirstCondition.FallThroughSuccessor!.Destination!,
    twoDiamondRepeatedWriteFirstCondition.ConditionalSuccessor!.Destination!];
BasicBlock[] twoDiamondRepeatedWriteSecondArms = [
    twoDiamondRepeatedWriteSecondCondition.FallThroughSuccessor!.Destination!,
    twoDiamondRepeatedWriteSecondCondition.ConditionalSuccessor!.Destination!];
BasicBlock twoDiamondRepeatedWriteReturn = twoDiamondRepeatedWriteRoslyn.Blocks.Single(block =>
    block.BranchValue is not null && block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return);
int[] twoDiamondRepeatedWriteMiddlePredecessors = twoDiamondRepeatedWriteSecondCondition.Predecessors
    .Where(predecessor => predecessor.Source is not null).Select(predecessor => predecessor.Source!.Ordinal).Order().ToArray();
int[] twoDiamondRepeatedWriteReturnPredecessors = twoDiamondRepeatedWriteReturn.Predecessors
    .Where(predecessor => predecessor.Source is not null).Select(predecessor => predecessor.Source!.Ordinal).Order().ToArray();
Require(twoDiamondRepeatedWriteFirstArms.All(arm => arm.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
            ReferenceEquals(arm.FallThroughSuccessor.Destination, twoDiamondRepeatedWriteSecondCondition)) &&
        twoDiamondRepeatedWriteMiddlePredecessors.SequenceEqual(twoDiamondRepeatedWriteFirstArms.Select(arm => arm.Ordinal).Order()) &&
        twoDiamondRepeatedWriteSecondArms.All(arm => arm.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
            ReferenceEquals(arm.FallThroughSuccessor.Destination, twoDiamondRepeatedWriteReturn)) &&
        twoDiamondRepeatedWriteReturnPredecessors.SequenceEqual(twoDiamondRepeatedWriteSecondArms.Select(arm => arm.Ordinal).Order()) &&
        twoDiamondRepeatedWriteSecondCondition.BranchValue!.Syntax.ToString().Contains("first", StringComparison.Ordinal),
    "Roslyn must expose two sequential diamonds with exact two-arm predecessor sets, and the later predicate must read the first diamond's merged local.");
var twoDiamondRepeatedWriteLegacy = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(twoDiamondRepeatedWriteCompilation, twoDiamondRepeatedWriteSymbol);
var twoDiamondRepeatedWriteShared = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(twoDiamondRepeatedWriteCompilation, twoDiamondRepeatedWriteSymbol);
Require(!twoDiamondRepeatedWriteLegacy.Accepted &&
        twoDiamondRepeatedWriteLegacy.RefusalCode == "BIRCFG0001" &&
        twoDiamondRepeatedWriteLegacy.RefusalReason == "Roslyn CFG is outside the single-condition, two-arm, one-join profile." &&
        twoDiamondRepeatedWriteShared.Accepted && twoDiamondRepeatedWriteShared.Function is { } twoDiamondRepeatedWriteFunction &&
        new BehavioralScalarIrValidator().Validate(twoDiamondRepeatedWriteFunction, out _),
    $"The fixed-diamond entry point must refuse this composed topology at its exact six-block gate while shared CFG accepts and validates it: legacy={twoDiamondRepeatedWriteLegacy.RefusalCode}/{twoDiamondRepeatedWriteLegacy.RefusalReason}; shared={twoDiamondRepeatedWriteShared.RefusalCode}/{twoDiamondRepeatedWriteShared.RefusalReason}.");
BehavioralScalarControlFlowFunction twoDiamondRepeatedWriteFunctionValue = twoDiamondRepeatedWriteShared.Function!;
BehavioralBasicBlock[] twoDiamondRepeatedWriteBIRConditions = twoDiamondRepeatedWriteFunctionValue.Blocks
    .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
Require(twoDiamondRepeatedWriteFunctionValue.Blocks.Count == 7 && twoDiamondRepeatedWriteBIRConditions.Length == 2 &&
        twoDiamondRepeatedWriteFunctionValue.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) == 4 &&
        twoDiamondRepeatedWriteFunctionValue.BlockArguments.Count == 3,
    $"Shared BIR must retain two sequential diamonds, four arm edges and three predecessor-indexed merges; blocks={twoDiamondRepeatedWriteFunctionValue.Blocks.Count}, conditions={twoDiamondRepeatedWriteBIRConditions.Length}, merges={twoDiamondRepeatedWriteFunctionValue.BlockArguments.Count}.");
BehavioralBasicBlock twoDiamondRepeatedWriteSecondBIRCondition = twoDiamondRepeatedWriteBIRConditions
    .Single(block => twoDiamondRepeatedWriteFunctionValue.BlockArguments.Count(argument => argument.BlockId == block.Id) == 2);
BehavioralBlockArgument[] twoDiamondRepeatedWriteFirstMerges = twoDiamondRepeatedWriteFunctionValue.BlockArguments
    .Where(argument => argument.BlockId == twoDiamondRepeatedWriteSecondBIRCondition.Id).ToArray();
BehavioralBlockArgument twoDiamondRepeatedWriteFirstValueMerge = twoDiamondRepeatedWriteFirstMerges.Single(argument =>
    twoDiamondRepeatedWriteSecondBIRCondition.Instructions.Any(instruction =>
        instruction.Opcode == BehavioralOpcode.GreaterThan && instruction.Operands.Contains(argument.Id, StringComparer.Ordinal)));
BehavioralBlockArgument twoDiamondRepeatedWriteFirstSecondMerge = twoDiamondRepeatedWriteFirstMerges
    .Single(argument => argument.Id != twoDiamondRepeatedWriteFirstValueMerge.Id);
BehavioralBasicBlock[] twoDiamondRepeatedWriteSecondBIRArms = [
    twoDiamondRepeatedWriteSecondBIRCondition.Terminator.TrueTarget is { } twoDiamondTrueTarget
        ? twoDiamondRepeatedWriteFunctionValue.Blocks.Single(block => block.Id == twoDiamondTrueTarget)
        : throw new InvalidOperationException("Composed CFG true arm is missing."),
    twoDiamondRepeatedWriteSecondBIRCondition.Terminator.FalseTarget is { } twoDiamondFalseTarget
        ? twoDiamondRepeatedWriteFunctionValue.Blocks.Single(block => block.Id == twoDiamondFalseTarget)
        : throw new InvalidOperationException("Composed CFG false arm is missing.")];
Require(twoDiamondRepeatedWriteSecondBIRCondition.Instructions.Any(instruction =>
            instruction.Opcode == BehavioralOpcode.Equal &&
            instruction.Operands.Any(operand => twoDiamondRepeatedWriteSecondBIRCondition.Instructions.Any(inner =>
                inner.Opcode == BehavioralOpcode.GreaterThan && inner.Result == operand &&
                inner.Operands.Contains(twoDiamondRepeatedWriteFirstValueMerge.Id, StringComparer.Ordinal)))) &&
        twoDiamondRepeatedWriteSecondBIRArms.All(arm => arm.Instructions.Any(instruction =>
            instruction.Operands.Contains(twoDiamondRepeatedWriteFirstValueMerge.Id, StringComparer.Ordinal) &&
            instruction.Operands.Contains(twoDiamondRepeatedWriteFirstSecondMerge.Id, StringComparer.Ordinal))),
    "The first diamond's two merges must feed the later condition and both arms, while preserving return-live values.");
BehavioralBlockArgument twoDiamondRepeatedWriteFinalMerge = twoDiamondRepeatedWriteFunctionValue.BlockArguments
    .Single(argument => argument.BlockId == twoDiamondRepeatedWriteFunctionValue.Blocks
        .Single(block => block.Terminator.Kind == BehavioralTerminatorKind.Return).Id);
HashSet<string> twoDiamondRepeatedWriteBIRPredecessors(string target) =>
    twoDiamondRepeatedWriteFunctionValue.Blocks
        .Where(block => block.Terminator.TrueTarget == target || block.Terminator.FalseTarget == target)
        .Select(block => block.Id).ToHashSet(StringComparer.Ordinal);
foreach (BehavioralBlockArgument merge in new[]
{
    twoDiamondRepeatedWriteFirstValueMerge, twoDiamondRepeatedWriteFirstSecondMerge, twoDiamondRepeatedWriteFinalMerge
})
{
    HashSet<string> predecessors = twoDiamondRepeatedWriteBIRPredecessors(merge.BlockId);
    Require(merge.IncomingByPredecessor.Count == 2 && predecessors.Count == 2 &&
            predecessors.SetEquals(merge.IncomingByPredecessor.Keys),
        $"Composed merge {merge.Id} must map exactly its two direct CFG predecessors.");
}
MethodInfo twoDiamondRepeatedWriteOracleMethod = LoadOracle(twoDiamondRepeatedWriteCompilation, "SelectComposed",
    SpecialType.System_Int32, SpecialType.System_Boolean, SpecialType.System_Boolean,
    SpecialType.System_SByte, SpecialType.System_SByte);
var twoDiamondRepeatedWriteOracle = twoDiamondRepeatedWriteOracleMethod
    .CreateDelegate<Func<bool, bool, sbyte, sbyte, int>>();
string twoDiamondFirstWriteWinsSource = TwoDiamondRepeatedArmWrite
    .Replace("first = right + 2;", "first = left + 1;", StringComparison.Ordinal);
Require(twoDiamondFirstWriteWinsSource != TwoDiamondRepeatedArmWrite,
    "The composed last-write mutant must replace the second assignment in the pinned first diamond.");
CSharpCompilation twoDiamondFirstWriteWinsCompilation = CompileExactSourceBytes(
    Encoding.UTF8.GetBytes(twoDiamondFirstWriteWinsSource), "fixtures/TwoDiamondFirstWriteWins.cs", "TwoDiamondFirstWriteWins");
var twoDiamondFirstWriteWinsOracle = LoadOracle(twoDiamondFirstWriteWinsCompilation, "SelectComposed",
    SpecialType.System_Int32, SpecialType.System_Boolean, SpecialType.System_Boolean,
    SpecialType.System_SByte, SpecialType.System_SByte).CreateDelegate<Func<bool, bool, sbyte, sbyte, int>>();
var twoDiamondRepeatedWriteFast = CompileFastPureAssignmentCfg(twoDiamondRepeatedWriteFunctionValue);
long twoDiamondRepeatedWriteCases = 0;
bool twoDiamondRepeatedWriteDistinguishesFirstWrite = false;
for (int outer = 0; outer < 2; outer++)
for (int inner = 0; inner < 2; inner++)
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
{
    bool outerCondition = outer != 0, innerCondition = inner != 0;
    sbyte leftValue = (sbyte)left, rightValue = (sbyte)right;
    int expected = twoDiamondRepeatedWriteOracle(outerCondition, innerCondition, leftValue, rightValue);
    int firstWriteWins = twoDiamondFirstWriteWinsOracle(outerCondition, innerCondition, leftValue, rightValue);
    ulong[] bits = [outerCondition ? 1UL : 0UL, innerCondition ? 1UL : 0UL,
        unchecked((byte)leftValue), unchecked((byte)rightValue)];
    BigInteger modeled = SignedBits(twoDiamondRepeatedWriteFast(bits), twoDiamondRepeatedWriteFunctionValue.ReturnType);
    Require(modeled == expected,
        $"Composed two-diamond shared CFG mismatch at ({outerCondition}, {innerCondition}, {left}, {right}): modeled={modeled}, C#={expected}.");
    twoDiamondRepeatedWriteDistinguishesFirstWrite |= expected != firstWriteWins;
    twoDiamondRepeatedWriteCases++;
}
Require(twoDiamondRepeatedWriteCases == 262_144 && twoDiamondRepeatedWriteDistinguishesFirstWrite,
    $"The composed two-diamond source must exhaust bool × bool × sbyte × sbyte and distinguish first-write from last-write semantics; cases={twoDiamondRepeatedWriteCases}, mutationDistinguished={twoDiamondRepeatedWriteDistinguishesFirstWrite}.");
Console.WriteLine($"BIR-CFG composed two-diamond repeated-write PASS: exact Roslyn 9-block graph, shared BIR 7-block/two-conditional/three-merge graph; legacy Build exact topology refusal; exhaustive {twoDiamondRepeatedWriteCases} bool × bool × sbyte × sbyte oracle vectors; first-write mutant detected; source SHA-256 {SourceSha256(TwoDiamondRepeatedArmWrite)}.");

string threeWayMergeSha = SourceSha256(ThreeWayMergePruned);
Require(threeWayMergeSha == "4e5b650094d29c3b68006115ef0d325885537ad8a48577c3cbb3e27d7b4b7ee7",
    $"The three-way merge fixture must remain byte-pinned: {threeWayMergeSha}.");
var threeWayCompilation = CompileExactSourceBytes(Encoding.UTF8.GetBytes(ThreeWayMergePruned),
    "fixtures/ThreeWayMergePruned.cs", "ThreeWayMergePruned");
IMethodSymbol threeWaySymbol = ExactMethod(threeWayCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var threeWayBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var threeWayResult = threeWayBuilder.BuildPureAssignmentCfg(threeWayCompilation, threeWaySymbol);
Require(threeWayResult.Accepted,
    $"The bounded three-way merge source must lower: {threeWayResult.RefusalCode} {threeWayResult.RefusalReason}.");
BehavioralScalarControlFlowFunction threeWayFunction = threeWayResult.Function!;
BehavioralBlockArgument threeWayMerge = threeWayFunction.BlockArguments.Single();
BehavioralBasicBlock threeWayJoin = threeWayFunction.Blocks.Single(block => block.Id == threeWayMerge.BlockId);
HashSet<string> threeWayPredecessors = threeWayFunction.Blocks
    .Where(block => block.Terminator.TrueTarget == threeWayJoin.Id || block.Terminator.FalseTarget == threeWayJoin.Id)
    .Select(block => block.Id).ToHashSet(StringComparer.Ordinal);
Require(threeWayPredecessors.Count == 3 && threeWayMerge.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal)
        .SetEquals(threeWayPredecessors) && threeWayMerge.IncomingByPredecessor.Values.Distinct(StringComparer.Ordinal).Count() == 3,
    "Three-way join must carry exact predecessor-keyed inputs, while the unchanged dominating `stable` local is pruned.");
var threeWayOracle = LoadOracle(threeWayCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)
    .CreateDelegate<Func<bool, bool, byte, byte, byte>>();
var threeWayFast = CompileFastPureAssignmentCfg(threeWayFunction);
long threeWayCases = 0;
for (int first = 0; first < 2; first++)
for (int second = 0; second < 2; second++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    bool firstCondition = first != 0, secondCondition = second != 0;
    ulong[] inputs = [firstCondition ? 1UL : 0UL, secondCondition ? 1UL : 0UL, (byte)left, (byte)right];
    byte expected = threeWayOracle(firstCondition, secondCondition, (byte)left, (byte)right);
    byte actual = (byte)threeWayFast(inputs);
    if (actual != expected)
        throw new InvalidOperationException($"Three-way CFG oracle mismatch at ({firstCondition}, {secondCondition}, {left}, {right}): {actual} != {expected}.");
    threeWayCases++;
}
Require(threeWayCases == 262_144, "The three-way merge must cover every bool × bool × byte × byte input.");
BehavioralBasicBlock rightArm = threeWayFunction.Blocks.Single(block => block.Instructions.Any(instruction =>
    instruction.Opcode == BehavioralOpcode.BitwiseXor && instruction.Operands.Any(operand =>
        threeWayFunction.Blocks.SelectMany(candidate => candidate.Instructions).Any(argument =>
            argument.Result == operand && argument.Opcode == BehavioralOpcode.Constant && argument.ConstantBits == 0x55))));
string rightInput = threeWayFunction.Blocks.SelectMany(block => block.Instructions)
    .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 3).Result;
BehavioralBlockArgument threeWayMutatedMerge = threeWayMerge with
{
    IncomingByPredecessor = threeWayMerge.IncomingByPredecessor.ToDictionary(pair => pair.Key,
        pair => pair.Key == rightArm.Id ? rightInput : pair.Value, StringComparer.Ordinal)
};
BehavioralScalarControlFlowFunction threeWayMutation = threeWayFunction with
{
    BlockArguments = [threeWayMutatedMerge]
};
Require(new BehavioralScalarIrValidator().Validate(threeWayMutation, out _),
    "A same-typed predecessor-edge mutation must remain structurally valid.");
Require((byte)CompileFastPureAssignmentCfg(threeWayMutation)([0, 1, 7, 9]) != threeWayOracle(false, true, 7, 9),
    "The three-way incoming-edge mutation must diverge from the independent C# oracle.");
string threeWayCallSource = ThreeWayMergePruned.Replace("public static byte Select", "private static byte Identity(byte value) => value;\n        public static byte Select", StringComparison.Ordinal)
    .Replace("right ^ 0x55", "Identity(right ^ 0x55)", StringComparison.Ordinal);
CSharpCompilation threeWayCallCompilation = Compile(threeWayCallSource);
Require(!threeWayBuilder.BuildPureAssignmentCfg(threeWayCallCompilation,
    ExactMethod(threeWayCallCompilation,
        "Select", SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Boolean,
        SpecialType.System_Byte, SpecialType.System_Byte)).Accepted,
    "The three-way profile must refuse an unsupported call in a branch arm.");
Console.WriteLine($"BIR-CFG three-way merge PASS: exact three-predecessor selected-value merge, unchanged dominating local pruned, exhaustive {threeWayCases} bool × bool × byte × byte oracle vectors; incoming-edge mutation detected; unsupported call refused; source SHA-256 {threeWayMergeSha}.");

string threeWayReferencePath = FindRepositoryFile("samples", "U4", "S1", "BranchMergeThreeWayReferenceProject", "Program.cs");
byte[] threeWayReferenceBytes = File.ReadAllBytes(threeWayReferencePath);
string threeWayReferenceSha = Convert.ToHexStringLower(SHA256.HashData(threeWayReferenceBytes));
Require(threeWayReferenceBytes.Length == 2755 && threeWayReferenceSha == "fc32d39d49c761e9a4878da920a4c482d7823be301b9ea45a9284a0fe54e3751",
    $"The non-8080 three-way reference must retain its exact source byte pin: {threeWayReferenceBytes.Length}/{threeWayReferenceSha}.");
var threeWayReferenceCompilation = CompileExactSourceBytes(threeWayReferenceBytes,
    "samples/U4/S1/BranchMergeThreeWayReferenceProject/Program.cs", "BranchMergeThreeWayReferenceProject");
INamedTypeSymbol threeWayReferenceType = threeWayReferenceCompilation.GetTypeByMetadataName("ThreeWayBranchMergeReference")!;
IMethodSymbol threeWayReferenceSymbol = threeWayReferenceType.GetMembers("Evaluate").OfType<IMethodSymbol>().Single(method =>
    method.IsStatic && method.DeclaredAccessibility == Accessibility.Public &&
    method.ReturnType.SpecialType == SpecialType.System_Byte && method.Parameters.Select(parameter => parameter.Type.SpecialType)
        .SequenceEqual(new[] { SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte }));
var threeWayReferenceResult = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(
    threeWayReferenceCompilation, threeWayReferenceSymbol);
Require(threeWayReferenceResult.Accepted,
    $"The exact-byte non-8080 three-way method must lower: {threeWayReferenceResult.RefusalCode} {threeWayReferenceResult.RefusalReason}.");
BehavioralScalarControlFlowFunction threeWayReferenceFunction = threeWayReferenceResult.Function!;
BehavioralBlockArgument threeWayReferenceMerge = threeWayReferenceFunction.BlockArguments.Single();
HashSet<string> threeWayReferencePredecessors = threeWayReferenceFunction.Blocks
    .Where(block => block.Terminator.TrueTarget == threeWayReferenceMerge.BlockId ||
        block.Terminator.FalseTarget == threeWayReferenceMerge.BlockId)
    .Select(block => block.Id).ToHashSet(StringComparer.Ordinal);
Require(threeWayReferencePredecessors.Count == 3 && threeWayReferenceMerge.IncomingByPredecessor.Count == 3 &&
        threeWayReferencePredecessors.SetEquals(threeWayReferenceMerge.IncomingByPredecessor.Keys) &&
        threeWayReferenceFunction.BlockArguments.Count == 1,
    "The non-8080 reference must retain the exact three-predecessor join and prune its shared dominating local.");
var threeWayReferenceOracle = LoadOracleForType(threeWayReferenceCompilation, "ThreeWayBranchMergeReference", "Evaluate",
    SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)
    .CreateDelegate<Func<bool, bool, byte, byte, byte>>();
var threeWayReferenceFast = CompileFastPureAssignmentCfg(threeWayReferenceFunction);
BehavioralBasicBlock threeWayReferenceFoldArm = threeWayReferenceFunction.Blocks.Single(block => block.Instructions.Any(instruction =>
    instruction.Opcode == BehavioralOpcode.BitwiseXor && instruction.Operands.Any(operand =>
        threeWayReferenceFunction.Blocks.SelectMany(candidate => candidate.Instructions).Any(constant =>
            constant.Result == operand && constant.Opcode == BehavioralOpcode.Constant && constant.ConstantBits == 0xA7))));
string threeWayReferenceRightInput = threeWayReferenceFunction.Blocks.SelectMany(block => block.Instructions)
    .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 3).Result;
BehavioralBlockArgument threeWayReferenceMutatedMerge = threeWayReferenceMerge with
{
    IncomingByPredecessor = threeWayReferenceMerge.IncomingByPredecessor.ToDictionary(pair => pair.Key,
        pair => pair.Key == threeWayReferenceFoldArm.Id ? threeWayReferenceRightInput : pair.Value, StringComparer.Ordinal)
};
BehavioralScalarControlFlowFunction threeWayReferenceMutation = threeWayReferenceFunction with
{
    BlockArguments = [threeWayReferenceMutatedMerge]
};
Require(new BehavioralScalarIrValidator().Validate(threeWayReferenceMutation, out _),
    "The non-8080 same-typed merge-edge mutation must remain structurally valid.");
var threeWayReferenceMutationFast = CompileFastPureAssignmentCfg(threeWayReferenceMutation);
long threeWayReferenceCases = 0;
bool threeWayReferenceMutationDetected = false;
for (int first = 0; first < 2; first++)
for (int second = 0; second < 2; second++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    bool useSum = first != 0, useFold = second != 0;
    ulong[] inputs = [useSum ? 1UL : 0UL, useFold ? 1UL : 0UL, (byte)left, (byte)right];
    byte expected = threeWayReferenceOracle(useSum, useFold, (byte)left, (byte)right);
    byte actual = (byte)threeWayReferenceFast(inputs);
    if (actual != expected)
        throw new InvalidOperationException($"Non-8080 three-way oracle mismatch at ({useSum}, {useFold}, {left}, {right}): {actual} != {expected}.");
    threeWayReferenceMutationDetected |= (byte)threeWayReferenceMutationFast(inputs) != expected;
    threeWayReferenceCases++;
}
Require(threeWayReferenceCases == 262_144 && threeWayReferenceMutationDetected,
    "The non-8080 three-way route must match all byte vectors and expose its structurally valid edge mutation.");
IMethodSymbol checkedOverflowSymbol = threeWayReferenceType.GetMembers("CheckedOverflowRefusal").OfType<IMethodSymbol>().Single(method =>
    method.ReturnType.SpecialType == SpecialType.System_Byte && method.Parameters.Select(parameter => parameter.Type.SpecialType)
        .SequenceEqual(new[] { SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte }));
Require(!new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(threeWayReferenceCompilation,
    checkedOverflowSymbol).Accepted,
    "The exact-byte sample's checked narrowing variant must be rejected by the bounded profile.");
Console.WriteLine($"BIR-CFG non-8080 three-way pair PASS: exact source SHA-256 {threeWayReferenceSha}; {threeWayReferenceCases} bool × bool × byte × byte oracle vectors matched; same-typed edge mutation detected; checked-overflow variant refused.");

string non8080ReferencePath = FindRepositoryFile("samples", "U4", "S1", "BranchMergeReferenceProject", "Program.cs");
byte[] non8080ReferenceBytes = File.ReadAllBytes(non8080ReferencePath);
string non8080ReferenceSha256 = Convert.ToHexStringLower(SHA256.HashData(non8080ReferenceBytes));
Require(non8080ReferenceBytes.Length == 1923 &&
        non8080ReferenceSha256 == "840f42417f3e2107c39ae8164e5faf82a2eca8eb476da8a1c9f71431ff68c18d",
    $"The read-only non-8080 reference source must retain its exact 1,923-byte pin: {non8080ReferenceBytes.Length}/{non8080ReferenceSha256}.");
var non8080Compilation = CompileExactSourceBytes(non8080ReferenceBytes,
    "samples/U4/S1/BranchMergeReferenceProject/Program.cs", "BranchMergeReferenceProject");
INamedTypeSymbol non8080Type = non8080Compilation.GetTypeByMetadataName("BranchMergeReference")!;
IMethodSymbol non8080Symbol = non8080Type.GetMembers("Evaluate").OfType<IMethodSymbol>().Single(method =>
    method.IsStatic && method.DeclaredAccessibility == Accessibility.Private &&
    method.ReturnType.SpecialType == SpecialType.System_Byte &&
    method.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(new[]
        { SpecialType.System_SByte, SpecialType.System_Byte, SpecialType.System_Byte }));
var non8080Result = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(non8080Compilation,
    non8080Symbol);
Require(non8080Result.Accepted,
    $"The exact-byte non-8080 reference method must fit the bounded CFG profile or report this refusal: {non8080Result.RefusalCode} {non8080Result.RefusalReason}.");
BehavioralScalarControlFlowFunction non8080Function = non8080Result.Function!;
BehavioralBlockArgument non8080Merge = non8080Function.BlockArguments.Single();
HashSet<string> non8080Predecessors = non8080Function.Blocks
    .Where(block => block.Terminator.TrueTarget == non8080Merge.BlockId ||
        block.Terminator.FalseTarget == non8080Merge.BlockId)
    .Select(block => block.Id).ToHashSet(StringComparer.Ordinal);
Require(non8080Function.Blocks.Count == 4 &&
        non8080Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 1 &&
        non8080Merge.IncomingByPredecessor.Count == 2 &&
        non8080Predecessors.Count == 2 && non8080Predecessors.SetEquals(non8080Merge.IncomingByPredecessor.Keys),
    "The non-8080 method must lower as one two-arm diamond with one exact typed predecessor merge.");
var non8080Oracle = LoadOracleForType(non8080Compilation, "BranchMergeReference", "Evaluate", SpecialType.System_Byte,
    SpecialType.System_SByte, SpecialType.System_Byte, SpecialType.System_Byte)
    .CreateDelegate<Func<sbyte, byte, byte, byte>>();
var non8080EdgeMutation = LoadOracleForType(non8080Compilation, "BranchMergeReference", "MutatedEdges", SpecialType.System_Byte,
    SpecialType.System_SByte, SpecialType.System_Byte, SpecialType.System_Byte)
    .CreateDelegate<Func<sbyte, byte, byte, byte>>();
var non8080SignednessMutation = LoadOracleForType(non8080Compilation, "BranchMergeReference", "MutatedSignedness", SpecialType.System_Byte,
    SpecialType.System_Byte, SpecialType.System_Byte, SpecialType.System_Byte)
    .CreateDelegate<Func<byte, byte, byte, byte>>();
var non8080Fast = CompileFastPureAssignmentCfg(non8080Function);
ulong[] non8080Inputs = new ulong[3];
long non8080OracleCases = 0, non8080EdgeMutationMismatches = 0, non8080SignednessMutationMismatches = 0;
for (int conditionBits = 0; conditionBits < 256; conditionBits++)
{
    sbyte condition = unchecked((sbyte)conditionBits);
    for (int left = 0; left < 256; left++)
    for (int right = 0; right < 256; right++)
    {
        byte leftByte = (byte)left, rightByte = (byte)right;
        byte expected = non8080Oracle(condition, leftByte, rightByte);
        non8080Inputs[0] = unchecked((byte)condition);
        non8080Inputs[1] = leftByte;
        non8080Inputs[2] = rightByte;
        byte modeled = (byte)non8080Fast(non8080Inputs);
        if (modeled != expected)
            throw new InvalidOperationException($"Exact-byte non-8080 generic CFG oracle mismatch at ({condition}, {leftByte}, {rightByte}): {modeled} != {expected}.");
        non8080EdgeMutationMismatches += non8080EdgeMutation(condition, leftByte, rightByte) != expected ? 1 : 0;
        non8080SignednessMutationMismatches += non8080SignednessMutation((byte)conditionBits, leftByte, rightByte) != expected ? 1 : 0;
        non8080OracleCases++;
    }
}
Require(non8080OracleCases == 16_777_216 && non8080EdgeMutationMismatches > 0 &&
        non8080SignednessMutationMismatches > 0,
    "The exact-byte non-8080 generic CFG must pass the full 256³ oracle domain and detect both pinned mutation methods.");
Console.WriteLine($"BIR-CFG non-8080 pair PASS: exact source SHA-256 {non8080ReferenceSha256}; {non8080OracleCases} sbyte × byte × byte oracle vectors matched; swapped-edge mutant mismatches={non8080EdgeMutationMismatches}; unsigned-condition mutant mismatches={non8080SignednessMutationMismatches}.");

Require(SourceSha256(AssignmentCfgEarlyReturn) == "49c49af767589f1ca3dd57fa58f0b9b9e39c0a4556b47fa8df9ce87f496812e3" &&
        SourceSha256(AssignmentCfgEarlyReturnReordered) == "89013590183c0144abd52a1ff39753489f634ce2b873e837479a645b43bb7ea1",
    $"Generic early-return assignment source bytes must be pinned: {SourceSha256(AssignmentCfgEarlyReturn)} / {SourceSha256(AssignmentCfgEarlyReturnReordered)}.");
var assignmentCfgCompilation = Compile(AssignmentCfgEarlyReturn);
var assignmentCfgSymbol = ExactMethod(assignmentCfgCompilation, "SelectEarly", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var assignmentCfgBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var assignmentCfgResult = assignmentCfgBuilder.BuildPureAssignmentCfg(assignmentCfgCompilation, assignmentCfgSymbol);
Require(assignmentCfgResult.Accepted,
    $"Generic bounded assignment CFG must lower the early-return plus join topology: {assignmentCfgResult.RefusalCode} {assignmentCfgResult.RefusalReason}.");
Require(assignmentCfgResult.Function!.Blocks.Count >= 5 &&
        assignmentCfgResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) == 2 &&
        assignmentCfgResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) == 2 &&
        assignmentCfgResult.Function.BlockArguments.Count == 1 &&
        assignmentCfgResult.Function.BlockArguments[0].IncomingByPredecessor.Count == 2,
    "The generic assignment CFG must retain two predicates, an early return, and an exact two-predecessor merge.");
var assignmentCfgOracle = LoadOracle(assignmentCfgCompilation, "SelectEarly", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var assignmentCfgReorderedCompilation = Compile(AssignmentCfgEarlyReturnReordered);
var assignmentCfgReorderedSymbol = ExactMethod(assignmentCfgReorderedCompilation, "SelectEarlyReordered", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var assignmentCfgReorderedResult = assignmentCfgBuilder.BuildPureAssignmentCfg(assignmentCfgReorderedCompilation,
    assignmentCfgReorderedSymbol);
Require(assignmentCfgReorderedResult.Accepted,
    $"The same generic CFG entry point must lower the inverted/reordered source shape: {assignmentCfgReorderedResult.RefusalCode} {assignmentCfgReorderedResult.RefusalReason}.");
var assignmentCfgReorderedOracle = LoadOracle(assignmentCfgReorderedCompilation, "SelectEarlyReordered", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var assignmentCfgFunction = assignmentCfgResult.Function!;
BehavioralBlockArgument assignmentCfgMerge = assignmentCfgFunction.BlockArguments.Single();
var assignmentCfgMutatedIncoming = new Dictionary<string, string>(assignmentCfgMerge.IncomingByPredecessor, StringComparer.Ordinal);
string assignmentCfgLeft = assignmentCfgFunction.Blocks.Single(block => block.Id == assignmentCfgFunction.EntryBlock).Instructions
    .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 2).Result;
string assignmentCfgFirstPred = assignmentCfgMutatedIncoming.Keys.Order(StringComparer.Ordinal).First();
assignmentCfgMutatedIncoming[assignmentCfgFirstPred] = assignmentCfgLeft;
var assignmentCfgStaleMutation = assignmentCfgFunction with
    { BlockArguments = [assignmentCfgMerge with { IncomingByPredecessor = assignmentCfgMutatedIncoming }] };
Require(new BehavioralScalarIrValidator().Validate(assignmentCfgStaleMutation, out _),
    "A same-typed dominating-value mutation in a generic block argument remains structurally valid for semantic oracle detection.");
var assignmentCfgMissingIncoming = new Dictionary<string, string>(assignmentCfgMerge.IncomingByPredecessor, StringComparer.Ordinal);
assignmentCfgMissingIncoming.Remove(assignmentCfgFirstPred);
Require(!new BehavioralScalarIrValidator().Validate(assignmentCfgFunction with
        { BlockArguments = [assignmentCfgMerge with { IncomingByPredecessor = assignmentCfgMissingIncoming }] }, out _),
    "Generic block arguments must refuse a missing direct predecessor key.");
var assignmentCfgCycle = assignmentCfgFunction with { Blocks = [.. assignmentCfgFunction.Blocks.Select(block =>
    block.Terminator.Kind == BehavioralTerminatorKind.Branch
        ? block with { Terminator = block.Terminator with { TrueTarget = assignmentCfgFunction.EntryBlock } }
        : block)] };
Require(!new BehavioralScalarIrValidator().Validate(assignmentCfgCycle, out _),
    "Generic block-argument validation must refuse a cycle/backedge.");
var assignmentCfgOrphan = assignmentCfgFunction with { Blocks = [.. assignmentCfgFunction.Blocks,
    new BehavioralBasicBlock("orphan", [], new(BehavioralTerminatorKind.Return, null, null, null, assignmentCfgLeft))] };
Require(!new BehavioralScalarIrValidator().Validate(assignmentCfgOrphan, out _),
    "Generic block-argument validation must refuse an unreachable block.");
var assignmentCfgWrongPredKey = new Dictionary<string, string>(assignmentCfgMerge.IncomingByPredecessor, StringComparer.Ordinal);
assignmentCfgWrongPredKey[assignmentCfgFirstPred] = assignmentCfgWrongPredKey[assignmentCfgFirstPred];
assignmentCfgWrongPredKey["not-a-predecessor"] = assignmentCfgWrongPredKey[assignmentCfgFirstPred];
assignmentCfgWrongPredKey.Remove(assignmentCfgMerge.IncomingByPredecessor.Keys
    .Single(key => key != assignmentCfgFirstPred));
Require(!new BehavioralScalarIrValidator().Validate(assignmentCfgFunction with
        { BlockArguments = [assignmentCfgMerge with { IncomingByPredecessor = assignmentCfgWrongPredKey }] }, out _),
    "Generic block arguments must refuse a key set that substitutes a non-predecessor.");
Require(!new BehavioralScalarIrValidator().Validate(assignmentCfgFunction with
        { BlockArguments = [assignmentCfgMerge with { Type = new("ushort", 16, false, false) }] }, out _),
    "Generic block arguments must refuse a merge type that differs from its incoming values.");
Require(!new BehavioralScalarIrValidator().Validate(assignmentCfgFunction with
        { BlockArguments = [assignmentCfgMerge with { Id = assignmentCfgLeft }] }, out _),
    "Generic block arguments must refuse an SSA identity colliding with an instruction definition.");
string assignmentCfgCallSource = AssignmentCfgEarlyReturn
    .Replace("namespace Fixture;", "namespace Fixture; public static class Helpers { public static byte Identity(byte value) => value; }", StringComparison.Ordinal)
    .Replace("result = unchecked((byte)(right + 2));", "result = Helpers.Identity(right);", StringComparison.Ordinal);
var assignmentCfgCallCompilation = Compile(assignmentCfgCallSource);
Require(!assignmentCfgCallCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) &&
        !assignmentCfgBuilder.BuildPureAssignmentCfg(assignmentCfgCallCompilation,
            ExactMethod(assignmentCfgCallCompilation, "SelectEarly", SpecialType.System_Byte,
                SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)).Accepted,
    "Calls in a generic assignment block must refuse despite a valid exact method symbol.");
string assignmentCfgCheckedSource = AssignmentCfgEarlyReturn
    .Replace("unchecked((byte)(left + 1))", "checked((byte)(left + 1))", StringComparison.Ordinal);
var assignmentCfgCheckedCompilation = Compile(assignmentCfgCheckedSource);
Require(!assignmentCfgBuilder.BuildPureAssignmentCfg(assignmentCfgCheckedCompilation,
        ExactMethod(assignmentCfgCheckedCompilation, "SelectEarly", SpecialType.System_Byte,
            SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)).Accepted,
    "Checked conversions in a generic branch-return block must refuse.");
string assignmentCfgMissingWriteSource = AssignmentCfgEarlyReturn
    .Replace("byte result;", "byte result;", StringComparison.Ordinal)
    .Replace("if (inner) return unchecked((byte)(left + 1));", "if (inner) return unchecked((byte)(left + 1));", StringComparison.Ordinal)
    .Replace("else result = unchecked((byte)(left ^ 3));", "else if (outer) result = unchecked((byte)(left ^ 3));", StringComparison.Ordinal);
var assignmentCfgMissingWriteCompilation = Compile(assignmentCfgMissingWriteSource);
Require(assignmentCfgMissingWriteCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Id == "CS0165") &&
        !assignmentCfgBuilder.BuildPureAssignmentCfg(assignmentCfgMissingWriteCompilation,
            ExactMethod(assignmentCfgMissingWriteCompilation, "SelectEarly", SpecialType.System_Byte,
                SpecialType.System_Boolean, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte)).Accepted,
    "A non-definitely-assigned local reaching a join must refuse; the C# definite-assignment diagnostic remains observable.");
var assignmentCfgLoopCompilation = Compile(AssignmentCfgLoop);
var assignmentCfgLoopSymbol = ExactMethod(assignmentCfgLoopCompilation, "Loop", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte);
SyntaxNode assignmentCfgLoopDeclaration = assignmentCfgLoopSymbol.DeclaringSyntaxReferences.Single().GetSyntax();
IMethodBodyOperation assignmentCfgLoopBody = (IMethodBodyOperation)assignmentCfgLoopCompilation
    .GetSemanticModel(assignmentCfgLoopDeclaration.SyntaxTree).GetOperation(assignmentCfgLoopDeclaration)!;
ControlFlowGraph assignmentCfgLoopRoslyn = ControlFlowGraph.Create(assignmentCfgLoopBody);
Require(assignmentCfgLoopCompilation.GetDiagnostics().All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error) &&
        assignmentCfgLoopRoslyn.Blocks.Any(block => new[] { block.FallThroughSuccessor, block.ConditionalSuccessor }
            .Any(branch => branch is { Semantics: ControlFlowBranchSemantics.Regular,
                Destination: { } destination } && destination.Ordinal <= block.Ordinal)) &&
        !assignmentCfgBuilder.BuildPureAssignmentCfg(assignmentCfgLoopCompilation, assignmentCfgLoopSymbol).Accepted,
    "A real Roslyn loop backedge must be visible and refused by the pure assignment CFG profile.");
bool assignmentCfgDivergedMutation = false;
int assignmentCfgCases = 0;
for (int outer = 0; outer < 2; outer++)
for (int inner = 0; inner < 2; inner++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    object[] inputs = [outer != 0, inner != 0, (byte)left, (byte)right];
    byte expected = (byte)assignmentCfgOracle.Invoke(null, inputs)!;
    Require(EvaluatePureAssignmentCfg(assignmentCfgFunction, inputs) == expected,
        $"Generic assignment CFG mismatch at ({outer != 0}, {inner != 0}, {left}, {right}).");
    assignmentCfgDivergedMutation |= EvaluatePureAssignmentCfg(assignmentCfgStaleMutation, inputs) != expected;
    Require(EvaluatePureAssignmentCfg(assignmentCfgReorderedResult.Function!, inputs) ==
        (byte)assignmentCfgReorderedOracle.Invoke(null, inputs)!,
        $"Reordered generic assignment CFG mismatch at ({outer != 0}, {inner != 0}, {left}, {right}).");
    assignmentCfgCases++;
}
Require(assignmentCfgDivergedMutation && assignmentCfgCases == 262_144,
    "Both generic source shapes must exhaust bool × bool × byte × byte oracles and expose a same-typed stale-input mutation.");
var localAssignmentCfgCompilation = Compile(AssignmentCfgLocalEarlyReturns);
var localAssignmentCfgSymbol = ExactMethod(localAssignmentCfgCompilation, "SelectLocal", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var localAssignmentCfgResult = assignmentCfgBuilder.BuildPureAssignmentCfg(localAssignmentCfgCompilation, localAssignmentCfgSymbol);
Require(localAssignmentCfgResult.Accepted && localAssignmentCfgResult.Function!.BlockArguments.Count == 0 &&
        localAssignmentCfgResult.Function.Blocks.Count >= 3 &&
        localAssignmentCfgResult.Function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) == 2,
    $"Generic assignment lowering must preserve branch-local SSA values through separate returns: {localAssignmentCfgResult.RefusalCode} {localAssignmentCfgResult.RefusalReason}.");
var localAssignmentCfgOracle = LoadOracle(localAssignmentCfgCompilation, "SelectLocal", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var localAssignmentCfgReorderedCompilation = Compile(AssignmentCfgLocalEarlyReturnsReordered);
var localAssignmentCfgReorderedSymbol = ExactMethod(localAssignmentCfgReorderedCompilation, "SelectLocalReordered",
    SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var localAssignmentCfgReorderedResult = assignmentCfgBuilder.BuildPureAssignmentCfg(localAssignmentCfgReorderedCompilation,
    localAssignmentCfgReorderedSymbol);
Require(localAssignmentCfgReorderedResult.Accepted && localAssignmentCfgReorderedResult.Function!.BlockArguments.Count == 0,
    $"The generic assignment entry point must lower an inverted branch-local source shape: {localAssignmentCfgReorderedResult.RefusalCode} {localAssignmentCfgReorderedResult.RefusalReason}.");
var localAssignmentCfgReorderedOracle = LoadOracle(localAssignmentCfgReorderedCompilation, "SelectLocalReordered",
    SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(AssignmentCfgLocalEarlyReturns) == "4783d22f49c50df8fbfe824e702c5a0f3810e486a6e21da4406768964b567ca3" &&
        SourceSha256(AssignmentCfgLocalEarlyReturnsReordered) == "a0e6e43a7507282766e8f8e4a2a04395a1ed200fa070ca62d071db63386b0111",
    $"Generic local early-return source bytes must be pinned: {SourceSha256(AssignmentCfgLocalEarlyReturns)} / {SourceSha256(AssignmentCfgLocalEarlyReturnsReordered)}.");
int localAssignmentCfgCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left < 256; left++)
for (int right = 0; right < 256; right++)
{
    object[] inputs = [choose != 0, (byte)left, (byte)right];
    Require(EvaluatePureAssignmentCfg(localAssignmentCfgResult.Function!, inputs) ==
            (byte)localAssignmentCfgOracle.Invoke(null, inputs)!,
        "Generic branch-local assignments before distinct return blocks must match the independent C# oracle.");
    Require(EvaluatePureAssignmentCfg(localAssignmentCfgReorderedResult.Function!, inputs) ==
            (byte)localAssignmentCfgReorderedOracle.Invoke(null, inputs)!,
        "Reordered generic branch-local assignments before distinct return blocks must match the independent C# oracle.");
    localAssignmentCfgCases++;
}
Require(localAssignmentCfgCases == 131_072,
    "The two generic branch-local source shapes must exhaust bool × byte × byte input combinations.");
Require(!new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2)
        .BuildPureAssignmentCfg(assignmentCfgCompilation, assignmentCfgSymbol).Accepted,
    "Generic CFG lowering must fail closed at the instruction budget.");
bool assignmentCfgCancelled = false;
try { _ = assignmentCfgBuilder.BuildPureAssignmentCfg(assignmentCfgCompilation, assignmentCfgSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { assignmentCfgCancelled = true; }
Require(assignmentCfgCancelled, "Pre-cancelled generic CFG lowering must stop promptly.");
Console.WriteLine($"BIR-CFG generic assignment PASS: early-return + two-predecessor merge and inverted/reordered equivalent shapes × {assignmentCfgCases} bool × bool × byte × byte vectors each; separate branch-local SSA and inverted/reordered shapes × {localAssignmentCfgCases} bool × byte × byte vectors each; exact predecessor keys, type, identity, edge, cycle, unreachable, stale-SSA oracle mutation, call/checked/definite-assignment/source-loop refusals, budget and cancellation checked; source SHA {SourceSha256(AssignmentCfgEarlyReturn)} / {SourceSha256(AssignmentCfgEarlyReturnReordered)} / {SourceSha256(AssignmentCfgLocalEarlyReturns)} / {SourceSha256(AssignmentCfgLocalEarlyReturnsReordered)} / {SourceSha256(AssignmentCfgLoop)}.");
Require(SourceSha256(NestedAssignmentJoinReordered) == "4f54359938fe8a0710855fe61102a8b1a6aaafa2d5ae6fd917ff0a20564aa27c",
    $"The inverted-predicate equivalent assignment-join source bytes must be pinned: {SourceSha256(NestedAssignmentJoinReordered)}.");
var nestedAssignmentReorderedCompilation = Compile(NestedAssignmentJoinReordered);
var nestedAssignmentReorderedSymbol = ExactMethod(nestedAssignmentReorderedCompilation, "ChooseAssignedReordered",
    SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nestedAssignmentReorderedResult = nestedAssignmentBuilder.BuildNestedAssignmentJoin(
    nestedAssignmentReorderedCompilation, nestedAssignmentReorderedSymbol);
Require(nestedAssignmentReorderedResult.Accepted,
    $"The inverted-predicate equivalent assignment-join must lower: {nestedAssignmentReorderedResult.RefusalCode} {nestedAssignmentReorderedResult.RefusalReason}.");
var sharedNestedAssignmentReorderedResult = nestedAssignmentBuilder.BuildPureAssignmentCfg(
    nestedAssignmentReorderedCompilation, nestedAssignmentReorderedSymbol);
Require(sharedNestedAssignmentReorderedResult.Accepted &&
        sharedNestedAssignmentReorderedResult.Function!.ExactSymbol == nestedAssignmentReorderedResult.Function!.ExactSymbol &&
        sharedNestedAssignmentReorderedResult.Function.SemanticTextSha256 == nestedAssignmentReorderedResult.Function.SemanticTextSha256 &&
        sharedNestedAssignmentReorderedResult.Function.Parameters.SequenceEqual(nestedAssignmentReorderedResult.Function.Parameters) &&
        sharedNestedAssignmentReorderedResult.Function.ReturnType == nestedAssignmentReorderedResult.Function.ReturnType &&
        sharedNestedAssignmentReorderedResult.Function.Blocks.Count == nestedAssignmentReorderedResult.Function.Blocks.Count &&
        sharedNestedAssignmentReorderedResult.Function.BlockArguments.Count == nestedAssignmentReorderedResult.Function.BlockArguments.Count &&
        HasNestedThreeLeafAssignmentGraph(nestedAssignmentReorderedResult.Function!) &&
        HasNestedThreeLeafAssignmentGraph(sharedNestedAssignmentReorderedResult.Function) &&
        new BehavioralScalarIrValidator().Validate(nestedAssignmentReorderedResult.Function, out _) &&
        new BehavioralScalarIrValidator().Validate(sharedNestedAssignmentReorderedResult.Function, out _),
    "Shared CFG lowering must preserve the specialized reordered source's identity, typed signature, two-condition/three-leaf topology, predecessor mapping, merge arity and validation.");
var nestedAssignmentReorderedOracle = LoadOracle(nestedAssignmentReorderedCompilation, "ChooseAssignedReordered",
    SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(NestedAssignmentJoinCall) == "b06a76683539f5cad95c98488f10147ebd02639c3d93ca69cad7f5765ca4007a",
    $"The nested-assignment call refusal source bytes must be pinned: {SourceSha256(NestedAssignmentJoinCall)}.");
var nestedAssignmentCallCompilation = Compile(NestedAssignmentJoinCall);
var nestedAssignmentCallSymbol = ExactMethod(nestedAssignmentCallCompilation, "ChooseAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nestedAssignmentCallRefusal = nestedAssignmentBuilder.BuildNestedAssignmentJoin(
    nestedAssignmentCallCompilation, nestedAssignmentCallSymbol);
var sharedNestedAssignmentCallRefusal = nestedAssignmentBuilder.BuildPureAssignmentCfg(
    nestedAssignmentCallCompilation, nestedAssignmentCallSymbol);
Require(!nestedAssignmentCallRefusal.Accepted && !sharedNestedAssignmentCallRefusal.Accepted &&
        nestedAssignmentCallRefusal.RefusalCode == "BIRCFG0001" &&
        nestedAssignmentCallRefusal.RefusalCode == sharedNestedAssignmentCallRefusal.RefusalCode &&
        nestedAssignmentCallRefusal.RefusalReason == "Unsupported operation kind Invocation." &&
        sharedNestedAssignmentCallRefusal.RefusalReason == "Unsupported operation kind Invocation.",
    $"Nested-assignment call refusal must preserve exact reasons across paths: specialized={nestedAssignmentCallRefusal.RefusalCode}/{nestedAssignmentCallRefusal.RefusalReason}, shared={sharedNestedAssignmentCallRefusal.RefusalCode}/{sharedNestedAssignmentCallRefusal.RefusalReason}.");
Require(SourceSha256(NestedAssignmentJoinMissingWrite) == "056c196011352f90a18f72dec4c8397f5ec27838bca9c7a687bc2dc796edd7eb",
    $"The nested-assignment missing-write refusal source bytes must be pinned: {SourceSha256(NestedAssignmentJoinMissingWrite)}.");
var nestedAssignmentMissingCompilation = Compile(NestedAssignmentJoinMissingWrite);
var nestedAssignmentMissingSymbol = ExactMethod(nestedAssignmentMissingCompilation, "ChooseAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nestedAssignmentMissingRefusal = nestedAssignmentBuilder.BuildNestedAssignmentJoin(
    nestedAssignmentMissingCompilation, nestedAssignmentMissingSymbol);
var sharedNestedAssignmentMissingResult = nestedAssignmentBuilder.BuildPureAssignmentCfg(
    nestedAssignmentMissingCompilation, nestedAssignmentMissingSymbol);
Require(!nestedAssignmentCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) &&
        !nestedAssignmentMissingCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) &&
        !nestedAssignmentMissingRefusal.Accepted && !sharedNestedAssignmentMissingResult.Accepted &&
        nestedAssignmentMissingRefusal.RefusalCode == "BIRCFG0001" &&
        nestedAssignmentMissingRefusal.RefusalReason == "Roslyn CFG is outside the exact three-leaf nested assignment-join profile." &&
        sharedNestedAssignmentMissingResult.RefusalCode == "BIRCFG0001" &&
        sharedNestedAssignmentMissingResult.RefusalReason == "Unsupported operation kind Conversion.",
    $"The pinned entry-initialized partial-write source must preserve its distinct exact refusal profiles: legacy={nestedAssignmentMissingRefusal.RefusalCode}/{nestedAssignmentMissingRefusal.RefusalReason}; shared={sharedNestedAssignmentMissingResult.RefusalCode}/{sharedNestedAssignmentMissingResult.RefusalReason}.");
Console.WriteLine($"BIR nested-assignment partial-write refusal delta (no lowering/oracle): legacy={nestedAssignmentMissingRefusal.RefusalCode}/{nestedAssignmentMissingRefusal.RefusalReason}; shared={sharedNestedAssignmentMissingResult.RefusalCode}/{sharedNestedAssignmentMissingResult.RefusalReason}; no Missing/definite-assignment guard claim.");
string nestedAssignmentFaultSource = NestedAssignmentJoin.Replace(
    "right ^ 0x55", "right / (right - 1)", StringComparison.Ordinal);
Require(SourceSha256(nestedAssignmentFaultSource) == "f9e3f29cd4e86781fa61f31be989a03e7fbb272d0ad56d595d33229c30e648b2",
    $"The nested-assignment fault refusal source bytes must be pinned: {SourceSha256(nestedAssignmentFaultSource)}.");
var nestedAssignmentFaultCompilation = Compile(nestedAssignmentFaultSource);
var nestedAssignmentFaultSymbol = ExactMethod(nestedAssignmentFaultCompilation, "ChooseAssigned", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nestedAssignmentFaultRefusal = nestedAssignmentBuilder.BuildNestedAssignmentJoin(
    nestedAssignmentFaultCompilation, nestedAssignmentFaultSymbol);
var sharedNestedAssignmentFaultRefusal = nestedAssignmentBuilder.BuildPureAssignmentCfg(
    nestedAssignmentFaultCompilation, nestedAssignmentFaultSymbol);
Require(!nestedAssignmentFaultCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) &&
        !nestedAssignmentFaultRefusal.Accepted && !sharedNestedAssignmentFaultRefusal.Accepted &&
        nestedAssignmentFaultRefusal.RefusalCode == "BIRCFG0001" &&
        nestedAssignmentFaultRefusal.RefusalCode == sharedNestedAssignmentFaultRefusal.RefusalCode &&
        nestedAssignmentFaultRefusal.RefusalReason == "Unsupported binary operation, overload, or mixed-width operands." &&
        sharedNestedAssignmentFaultRefusal.RefusalReason == "Unsupported binary operation, overload, or mixed-width operands.",
    $"Faulting nested-leaf division must preserve exact refusal reasons across both paths: legacy={nestedAssignmentFaultRefusal.RefusalCode}/{nestedAssignmentFaultRefusal.RefusalReason}, shared={sharedNestedAssignmentFaultRefusal.RefusalCode}/{sharedNestedAssignmentFaultRefusal.RefusalReason}.");
Console.WriteLine("BIR nested-assignment refusal reason parity PASS: pinned Call, checked Conversion, and fault-capable division preserve exact specialized/shared reasons.");
var nestedAssignmentBudgetBuilder = new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2);
var nestedAssignmentBudgetRefusal = nestedAssignmentBudgetBuilder.BuildNestedAssignmentJoin(
    nestedAssignmentCompilation, nestedAssignmentSymbol);
var sharedNestedAssignmentBudgetRefusal = nestedAssignmentBudgetBuilder.BuildPureAssignmentCfg(
    nestedAssignmentCompilation, nestedAssignmentSymbol);
Require(!nestedAssignmentBudgetRefusal.Accepted && !sharedNestedAssignmentBudgetRefusal.Accepted &&
        nestedAssignmentBudgetRefusal.RefusalCode == sharedNestedAssignmentBudgetRefusal.RefusalCode &&
        nestedAssignmentBudgetRefusal.RefusalReason == sharedNestedAssignmentBudgetRefusal.RefusalReason,
    $"Nested-assignment instruction-budget refusal must match exactly: legacy={nestedAssignmentBudgetRefusal.RefusalCode}/{nestedAssignmentBudgetRefusal.RefusalReason}, shared={sharedNestedAssignmentBudgetRefusal.RefusalCode}/{sharedNestedAssignmentBudgetRefusal.RefusalReason}.");
bool nestedAssignmentLegacyCancelled = false;
bool nestedAssignmentSharedCancelled = false;
try { _ = nestedAssignmentBuilder.BuildNestedAssignmentJoin(nestedAssignmentCompilation, nestedAssignmentSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { nestedAssignmentLegacyCancelled = true; }
try { _ = nestedAssignmentBuilder.BuildPureAssignmentCfg(nestedAssignmentCompilation, nestedAssignmentSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { nestedAssignmentSharedCancelled = true; }
Require(nestedAssignmentLegacyCancelled && nestedAssignmentSharedCancelled,
    "Nested-assignment cancellation must propagate from both the specialized wrapper and shared path.");
var branchJoinCompilation = Compile(BranchJoin);
var branchJoinSymbol = ExactMethod(branchJoinCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(BranchJoin) == "27eb70e83dc516b53931110ad50767b149cdb4541ab7adaf960641f43f331dbc",
    $"The Roslyn CFG assignment-join fixture bytes must remain pinned: {SourceSha256(BranchJoin)}.");
var sourceCfgResult = new RoslynBehavioralScalarControlFlowBuilder().Build(branchJoinCompilation, branchJoinSymbol);
Require(sourceCfgResult.Accepted, $"The exact Roslyn CFG assignment-join profile must lower: {sourceCfgResult.RefusalCode} {sourceCfgResult.RefusalReason}.");
// Build now retains its exact-profile guards but delegates construction to the shared CFG path.
// The old-vs-shared implementation baseline is preserved separately; current checks use the C# oracle.
var sameIncomingCompilation = Compile(SameIncomingAssignmentJoin);
string sameIncomingSourceHash = SourceSha256(SameIncomingAssignmentJoin);
Require(sameIncomingSourceHash == "448703e36c6431bd7c8e274be5bffe1b930b7449ca5dea5f89d0f70d58685d9f",
    $"Same-incoming fixed-diamond source bytes must remain pinned: {sameIncomingSourceHash}.");
var sameIncomingSymbol = ExactMethod(sameIncomingCompilation, "SelectSame", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var sameIncomingResult = new RoslynBehavioralScalarControlFlowBuilder().Build(sameIncomingCompilation, sameIncomingSymbol);
BehavioralScalarControlFlowFunction sameIncomingFunction = sameIncomingResult.Function ??
    throw new InvalidOperationException($"Same-incoming fixed-diamond refused: {sameIncomingResult.RefusalCode}/{sameIncomingResult.RefusalReason}.");
Require(sameIncomingResult.Accepted && sameIncomingFunction.Blocks.Count == 4 &&
        sameIncomingFunction.BlockArguments.Count == 0 &&
        new BehavioralScalarIrValidator().Validate(sameIncomingFunction, out _),
    $"A fixed-diamond assignment with identical incoming SSA values must use the shared CFG without an unnecessary merge: {sameIncomingResult.RefusalCode}/{sameIncomingResult.RefusalReason}.");
MethodInfo sameIncomingOracle = LoadOracle(sameIncomingCompilation, "SelectSame", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
int sameIncomingOracleCases = 0;
for (int choose = 0; choose <= 1; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int unused = 0; unused <= byte.MaxValue; unused++)
{
    bool predicate = choose != 0;
    byte expected = (byte)sameIncomingOracle.Invoke(null, [predicate, (byte)left, (byte)unused])!;
    byte modeled = EvaluateDirectCfg(sameIncomingFunction, predicate, (byte)left, (byte)unused);
    Require(modeled == expected,
        $"Same-incoming shared CFG diverged for ({predicate}, {left}, {unused}): modeled={modeled}, C#={expected}.");
    sameIncomingOracleCases++;
}
Require(sameIncomingOracleCases == 131_072,
    $"Same-incoming shared CFG must cover every bool × byte × byte input; found {sameIncomingOracleCases}.");
Console.WriteLine($"BIR-CFG fixed-diamond same-incoming prune PASS: {sameIncomingOracleCases} compiled-C# oracle vectors; merge count={sameIncomingFunction.BlockArguments.Count}; source SHA-256={sameIncomingSourceHash}.");
var genericOnlyNestedWrapperRefusal = nestedAssignmentBuilder.BuildNestedAssignmentJoin(branchJoinCompilation, branchJoinSymbol);
var genericOnlySharedResult = nestedAssignmentBuilder.BuildPureAssignmentCfg(branchJoinCompilation, branchJoinSymbol);
Require(!genericOnlyNestedWrapperRefusal.Accepted && genericOnlyNestedWrapperRefusal.RefusalCode == "BIRCFG0001" &&
        genericOnlySharedResult.Accepted,
    $"A generic-only two-arm assignment CFG must remain shared-path accepted but refused by the legacy exact-shape wrapper: legacy={genericOnlyNestedWrapperRefusal.RefusalCode}/{genericOnlyNestedWrapperRefusal.RefusalReason}, shared={genericOnlySharedResult.RefusalCode}.");
var genericOnlyDirectWrapperRefusal = directBranchBuilder.BuildDirectBranchReturns(branchJoinCompilation, branchJoinSymbol);
var genericOnlyDirectSharedResult = directBranchBuilder.BuildPureAssignmentCfg(branchJoinCompilation, branchJoinSymbol);
Require(!genericOnlyDirectWrapperRefusal.Accepted && genericOnlyDirectWrapperRefusal.RefusalCode == "BIRCFG0001" &&
        genericOnlyDirectWrapperRefusal.RefusalReason == "Only empty-operation Roslyn CFG blocks are supported by the pure branch-return profile." &&
        genericOnlyDirectSharedResult.Accepted,
    $"A generic-only assignment CFG must remain refused by the exact direct-return wrapper while the shared path accepts it: legacy={genericOnlyDirectWrapperRefusal.RefusalCode}/{genericOnlyDirectWrapperRefusal.RefusalReason}, shared={genericOnlyDirectSharedResult.RefusalCode}.");
var sourceCfgSharedPairResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(branchJoinCompilation, branchJoinSymbol);
Require(sourceCfgSharedPairResult.Accepted && HasEquivalentAssignmentDiamondProfile(
        sourceCfgResult.Function!, sourceCfgSharedPairResult.Function!, expectedMergeArity: 1),
    $"The current one-local legacy Build path and shared path must preserve the same validated diamond profile: shared={sourceCfgSharedPairResult.RefusalCode} {sourceCfgSharedPairResult.RefusalReason}.");
Require(sourceCfgResult.Function!.ExactSymbol == branchJoinSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) &&
    sourceCfgResult.Function.SemanticTextSha256 == SourceSha256(BranchJoin),
    "Source-lowered CFG must retain the exact owned symbol and semantic-text digest for its pinned source tree.");
var twoLocalJoinCompilation = Compile(TwoLocalBranchJoin);
Require(SourceSha256(TwoLocalBranchJoin) == "dc5681ade1ec49f6fae79f8819f46d4409c48d47ba3fedf22c1482bb17c7497c",
    $"Two-local join source bytes must be pinned: {SourceSha256(TwoLocalBranchJoin)}.");
var twoLocalJoinSymbol = ExactMethod(twoLocalJoinCompilation, "SelectBoth", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var twoLocalJoinResult = new RoslynBehavioralScalarControlFlowBuilder().Build(twoLocalJoinCompilation, twoLocalJoinSymbol);
Require(twoLocalJoinResult.Accepted,
    $"Two-local Roslyn assignment join must lower: {twoLocalJoinResult.RefusalCode} {twoLocalJoinResult.RefusalReason}.");
var twoLocalJoinSharedResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(twoLocalJoinCompilation, twoLocalJoinSymbol);
Require(twoLocalJoinSharedResult.Accepted && HasEquivalentAssignmentDiamondProfile(
        twoLocalJoinResult.Function!, twoLocalJoinSharedResult.Function!, expectedMergeArity: 2),
    $"Fixed-diamond Build-wrapper/shared entry points must preserve signature, joins, predecessors and validation: shared={twoLocalJoinSharedResult.RefusalCode} {twoLocalJoinSharedResult.RefusalReason}.");
Require(twoLocalJoinResult.Function!.BlockArguments.Count == 2 &&
        twoLocalJoinResult.Function.BlockArguments.All(argument =>
            twoLocalJoinResult.Function.Blocks.Single(block => block.Id == "join").Instructions.Any(instruction =>
                instruction.Operands.Contains(argument.Id, StringComparer.Ordinal))) &&
        twoLocalJoinResult.Function.Blocks.Single(block => block.Id == "join").Instructions.Any(instruction =>
            instruction.Opcode == BehavioralOpcode.Subtract),
    "Two distinct typed block arguments must both feed the pure subtract return expression.");
var twoLocalReorderedCompilation = Compile(TwoLocalBranchJoinReordered);
Require(SourceSha256(TwoLocalBranchJoinReordered) == "25f8360fc0b3eab058cb9119047244a22a0e750ed63631576827032f67265e54",
    $"Reordered two-local join source bytes must be pinned: {SourceSha256(TwoLocalBranchJoinReordered)}.");
var twoLocalReorderedSymbol = ExactMethod(twoLocalReorderedCompilation, "SelectBoth", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var twoLocalReorderedResult = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(twoLocalReorderedCompilation, twoLocalReorderedSymbol);
Require(twoLocalReorderedResult.Accepted && twoLocalReorderedResult.Function!.BlockArguments.Count == 2,
    $"Equivalent inverted-condition/ordered-write shape must lower with the same bounded entry point: {twoLocalReorderedResult.RefusalCode} {twoLocalReorderedResult.RefusalReason}.");
var twoLocalReorderedSharedResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(twoLocalReorderedCompilation, twoLocalReorderedSymbol);
Require(twoLocalReorderedSharedResult.Accepted && HasEquivalentAssignmentDiamondProfile(
        twoLocalReorderedResult.Function!, twoLocalReorderedSharedResult.Function!, expectedMergeArity: 2),
    $"Reordered fixed-diamond Build-wrapper/shared entry points must preserve signature, joins, predecessors and validation: shared={twoLocalReorderedSharedResult.RefusalCode} {twoLocalReorderedSharedResult.RefusalReason}.");
Require(SourceSha256(TwoLocalBranchJoinReassigned) == "44c29acc32412698a32a1864810ca1cdd049bed08e77543b697905c1f372e3d3",
    $"Two-local reassignment source bytes must be pinned: {SourceSha256(TwoLocalBranchJoinReassigned)}.");
var twoLocalReassignedCompilation = Compile(TwoLocalBranchJoinReassigned);
var twoLocalReassignedSymbol = ExactMethod(twoLocalReassignedCompilation, "SelectBoth", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var twoLocalReassignedResult = new RoslynBehavioralScalarControlFlowBuilder().Build(twoLocalReassignedCompilation, twoLocalReassignedSymbol);
Require(twoLocalReassignedResult.Accepted && twoLocalReassignedResult.Function!.BlockArguments.Count == 2,
    $"Sequential temporary and reassignment shape must lower: {twoLocalReassignedResult.RefusalCode} {twoLocalReassignedResult.RefusalReason}");
var twoLocalReassignedSharedResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(twoLocalReassignedCompilation, twoLocalReassignedSymbol);
Require(twoLocalReassignedSharedResult.Accepted &&
        twoLocalReassignedSharedResult.Function!.ExactSymbol == twoLocalReassignedResult.Function!.ExactSymbol &&
        twoLocalReassignedSharedResult.Function.SemanticTextSha256 == twoLocalReassignedResult.Function.SemanticTextSha256 &&
        twoLocalReassignedSharedResult.Function.Parameters.SequenceEqual(twoLocalReassignedResult.Function.Parameters) &&
        twoLocalReassignedSharedResult.Function.ReturnType == twoLocalReassignedResult.Function.ReturnType &&
        HasEquivalentAssignmentDiamondProfile(twoLocalReassignedResult.Function!,
            twoLocalReassignedSharedResult.Function, expectedMergeArity: 2, allowDeadMerges: true) &&
        twoLocalReassignedSharedResult.Function.BlockArguments.All(argument =>
            argument.IncomingByPredecessor.Count == 2 &&
            twoLocalReassignedSharedResult.Function.Blocks.Single(block => block.Id == argument.BlockId).Terminator.Kind == BehavioralTerminatorKind.Return) &&
        new BehavioralScalarIrValidator().Validate(twoLocalReassignedSharedResult.Function, out _),
    $"Shared reassignment lowering must preserve exact identity/signature and validated two-value joins even if topology is not isomorphic: {twoLocalReassignedSharedResult.RefusalCode} {twoLocalReassignedSharedResult.RefusalReason}.");
Require(SourceSha256(FixedDiamondRepeatedArmWrite) == "e614b7f36930ab3dc740b79177fffae786e0e6961a1b0b79f671bcf6fb1f55e9",
    $"The fixed-diamond repeated-arm-write source bytes must be pinned: {SourceSha256(FixedDiamondRepeatedArmWrite)}.");
var repeatedArmWriteCompilation = Compile(FixedDiamondRepeatedArmWrite);
Require(repeatedArmWriteCompilation.GetDiagnostics().All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error),
    "The pinned fixed-diamond repeated-arm-write source must compile cleanly.");
var repeatedArmWriteSymbol = ExactMethod(repeatedArmWriteCompilation, "SelectRepeatedWrite", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var repeatedArmWriteLegacy = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(repeatedArmWriteCompilation, repeatedArmWriteSymbol);
var repeatedArmWriteShared = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(repeatedArmWriteCompilation, repeatedArmWriteSymbol);
Require(repeatedArmWriteLegacy.Accepted && repeatedArmWriteLegacy.Function!.BlockArguments.Count == 2 &&
        repeatedArmWriteShared.Accepted && HasEquivalentAssignmentDiamondProfile(
            repeatedArmWriteLegacy.Function, repeatedArmWriteShared.Function!, expectedMergeArity: 2) &&
        new BehavioralScalarIrValidator().Validate(repeatedArmWriteLegacy.Function, out _) &&
        new BehavioralScalarIrValidator().Validate(repeatedArmWriteShared.Function!, out _),
    $"Both fixed-diamond paths must accept and validate two return-live merges when one arm writes a local twice: legacy={repeatedArmWriteLegacy.RefusalCode}/{repeatedArmWriteLegacy.RefusalReason}; shared={repeatedArmWriteShared.RefusalCode}/{repeatedArmWriteShared.RefusalReason}.");
var repeatedArmWriteLegacyFast = CompileFastPureAssignmentCfg(repeatedArmWriteLegacy.Function!);
var repeatedArmWriteSharedFast = CompileFastPureAssignmentCfg(repeatedArmWriteShared.Function!);
MethodInfo repeatedArmWriteOracle = LoadOracle(repeatedArmWriteCompilation, "SelectRepeatedWrite", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
string firstWriteWinsMutationSource = FixedDiamondRepeatedArmWrite
    .Replace("first = right + 2;", "first = left + 1;", StringComparison.Ordinal);
Require(firstWriteWinsMutationSource != FixedDiamondRepeatedArmWrite,
    "The last-write-wins mutation must replace the second assignment in the pinned fixture.");
var firstWriteWinsMutationCompilation = CompileExactSourceBytes(
    Encoding.UTF8.GetBytes(firstWriteWinsMutationSource), "fixture-first-write-wins.cs", "BehavioralFixture.FirstWriteWinsMutation");
MethodInfo firstWriteWinsMutationOracle = LoadOracle(firstWriteWinsMutationCompilation, "SelectRepeatedWrite", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
int repeatedArmWriteOracleCases = 0;
bool repeatedArmWriteDistinguishesLastWrite = false;
for (int choose = 0; choose <= 1; choose++)
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
{
    bool condition = choose != 0;
    object[] oracleInputs = [condition, (sbyte)left, (sbyte)right];
    int expected = (int)repeatedArmWriteOracle.Invoke(null, oracleInputs)!;
    int firstWriteWins = (int)firstWriteWinsMutationOracle.Invoke(null, oracleInputs)!;
    repeatedArmWriteDistinguishesLastWrite |= expected != firstWriteWins;
    ulong[] bits = [(ulong)choose, unchecked((byte)left), unchecked((byte)right)];
    BigInteger legacyModeled = SignedBits(repeatedArmWriteLegacyFast(bits), repeatedArmWriteLegacy.Function!.ReturnType);
    BigInteger sharedModeled = SignedBits(repeatedArmWriteSharedFast(bits), repeatedArmWriteShared.Function!.ReturnType);
    Require(legacyModeled == expected && sharedModeled == expected && legacyModeled == sharedModeled,
        $"Fixed-diamond repeated-arm-write paths must preserve last-assignment semantics at ({condition}, {left}, {right}): legacy={legacyModeled}, shared={sharedModeled}, C#={expected}.");
    repeatedArmWriteOracleCases++;
}
Require(repeatedArmWriteOracleCases == 131_072 && repeatedArmWriteDistinguishesLastWrite,
    $"The pinned repeated-arm-write pair must exhaust bool × sbyte × sbyte and distinguish last-write-wins from the first-write mutant; cases={repeatedArmWriteOracleCases}, mutationDistinguished={repeatedArmWriteDistinguishesLastWrite}.");
Require(SourceSha256(FixedDiamondRepeatedFalseArmWrite) == "34b1463ff0510e4dd6ccf807c2a2055a53682ca2a61cd5fc212135b7b2459f45",
    $"The fixed-diamond repeated-false-arm-write source bytes must be pinned: {SourceSha256(FixedDiamondRepeatedFalseArmWrite)}.");
var repeatedFalseArmWriteCompilation = Compile(FixedDiamondRepeatedFalseArmWrite);
Require(repeatedFalseArmWriteCompilation.GetDiagnostics().All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error),
    "The pinned fixed-diamond repeated-false-arm-write source must compile cleanly.");
var repeatedFalseArmWriteSymbol = ExactMethod(repeatedFalseArmWriteCompilation, "SelectRepeatedFalseWrite", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var repeatedFalseArmWriteLegacy = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(repeatedFalseArmWriteCompilation, repeatedFalseArmWriteSymbol);
var repeatedFalseArmWriteShared = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(repeatedFalseArmWriteCompilation, repeatedFalseArmWriteSymbol);
Require(repeatedFalseArmWriteLegacy.Accepted && repeatedFalseArmWriteLegacy.Function!.BlockArguments.Count == 2 &&
        repeatedFalseArmWriteShared.Accepted && HasEquivalentAssignmentDiamondProfile(
            repeatedFalseArmWriteLegacy.Function, repeatedFalseArmWriteShared.Function!, expectedMergeArity: 2) &&
        new BehavioralScalarIrValidator().Validate(repeatedFalseArmWriteLegacy.Function, out _) &&
        new BehavioralScalarIrValidator().Validate(repeatedFalseArmWriteShared.Function!, out _),
    $"Both fixed-diamond paths must accept and validate two return-live merges when the false arm writes a local twice: legacy={repeatedFalseArmWriteLegacy.RefusalCode}/{repeatedFalseArmWriteLegacy.RefusalReason}; shared={repeatedFalseArmWriteShared.RefusalCode}/{repeatedFalseArmWriteShared.RefusalReason}.");
var repeatedFalseArmWriteLegacyFast = CompileFastPureAssignmentCfg(repeatedFalseArmWriteLegacy.Function!);
var repeatedFalseArmWriteSharedFast = CompileFastPureAssignmentCfg(repeatedFalseArmWriteShared.Function!);
MethodInfo repeatedFalseArmWriteOracle = LoadOracle(repeatedFalseArmWriteCompilation, "SelectRepeatedFalseWrite", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
string falseArmFirstWriteWinsMutationSource = FixedDiamondRepeatedFalseArmWrite
    .Replace("first = left + 2;", "first = right + 4;", StringComparison.Ordinal);
Require(falseArmFirstWriteWinsMutationSource != FixedDiamondRepeatedFalseArmWrite,
    "The false-arm last-write mutation must replace the second assignment in the pinned fixture.");
var falseArmFirstWriteWinsMutationCompilation = CompileExactSourceBytes(
    Encoding.UTF8.GetBytes(falseArmFirstWriteWinsMutationSource), "fixture-false-arm-first-write-wins.cs", "BehavioralFixture.FalseArmFirstWriteWinsMutation");
MethodInfo falseArmFirstWriteWinsMutationOracle = LoadOracle(falseArmFirstWriteWinsMutationCompilation, "SelectRepeatedFalseWrite", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
int repeatedFalseArmWriteOracleCases = 0;
bool repeatedFalseArmWriteDistinguishesLastWrite = false;
for (int choose = 0; choose <= 1; choose++)
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
{
    bool condition = choose != 0;
    object[] oracleInputs = [condition, (sbyte)left, (sbyte)right];
    int expected = (int)repeatedFalseArmWriteOracle.Invoke(null, oracleInputs)!;
    int firstWriteWins = (int)falseArmFirstWriteWinsMutationOracle.Invoke(null, oracleInputs)!;
    repeatedFalseArmWriteDistinguishesLastWrite |= expected != firstWriteWins;
    ulong[] bits = [(ulong)choose, unchecked((byte)left), unchecked((byte)right)];
    BigInteger legacyModeled = SignedBits(repeatedFalseArmWriteLegacyFast(bits), repeatedFalseArmWriteLegacy.Function!.ReturnType);
    BigInteger sharedModeled = SignedBits(repeatedFalseArmWriteSharedFast(bits), repeatedFalseArmWriteShared.Function!.ReturnType);
    Require(legacyModeled == expected && sharedModeled == expected && legacyModeled == sharedModeled,
        $"Fixed-diamond false-arm repeated-write paths must preserve last-assignment semantics at ({condition}, {left}, {right}): legacy={legacyModeled}, shared={sharedModeled}, C#={expected}.");
    repeatedFalseArmWriteOracleCases++;
}
Require(repeatedFalseArmWriteOracleCases == 131_072 && repeatedFalseArmWriteDistinguishesLastWrite,
    $"The pinned false-arm repeated-write pair must exhaust bool × sbyte × sbyte and distinguish last-write-wins from the first-write mutant; cases={repeatedFalseArmWriteOracleCases}, mutationDistinguished={repeatedFalseArmWriteDistinguishesLastWrite}.");
Require(SourceSha256(TwoLocalBranchJoinSsaVersion) == "d4348b372626672ddd6ad7cb97377ff981df368d9a7fb0f290d1be5c996e4979",
    $"Two-local prior-SSA-version source bytes must be pinned: {SourceSha256(TwoLocalBranchJoinSsaVersion)}.");
var twoLocalSsaVersionCompilation = Compile(TwoLocalBranchJoinSsaVersion);
var twoLocalSsaVersionSymbol = ExactMethod(twoLocalSsaVersionCompilation, "SelectBoth", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var twoLocalSsaVersionResult = new RoslynBehavioralScalarControlFlowBuilder().Build(
    twoLocalSsaVersionCompilation, twoLocalSsaVersionSymbol);
Require(twoLocalSsaVersionResult.Accepted,
    $"The reassignment RHS must lower against its preceding SSA version: {twoLocalSsaVersionResult.RefusalCode} {twoLocalSsaVersionResult.RefusalReason}");
var twoLocalSsaVersionSharedResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(twoLocalSsaVersionCompilation, twoLocalSsaVersionSymbol);
Require(twoLocalSsaVersionSharedResult.Accepted && HasEquivalentAssignmentDiamondProfile(
        twoLocalSsaVersionResult.Function!, twoLocalSsaVersionSharedResult.Function!,
        expectedMergeArity: 2, allowDeadMerges: true),
    $"Prior-SSA-version Build-wrapper/shared entry points must preserve signature, joins, predecessors and validation: shared={twoLocalSsaVersionSharedResult.RefusalCode} {twoLocalSsaVersionSharedResult.RefusalReason}.");
string MergeArityFixture(int count)
{
    string[] names = Enumerable.Range(0, count).Select(index => "v" + index).ToArray();
    string declarations = string.Join(" ", names.Select(name => $"byte {name};"));
    string trueAssignments = string.Join(" ", names.Select((name, index) => $"{name} = {(index % 2 == 0 ? "left" : "right")};"));
    string falseAssignments = string.Join(" ", names.Select((name, index) => $"{name} = {(index % 2 == 0 ? "right" : "left")};"));
    string result = string.Join(" ^ ", names);
    return $"namespace Fixture; public static class Exact {{ public static byte Select(bool chooseLeft, byte left, byte right) {{ {declarations} if (chooseLeft) {{ {trueAssignments} }} else {{ {falseAssignments} }} return unchecked((byte)({result})); }} }}";
}
Require(SourceSha256(BuildSignatureRefusalFixture) == "4a6f4052c8252de8ed4659b91e8dee43727e530629c5e244e0067ffafcdbe46a",
    $"Build signature/config refusal fixture bytes must remain pinned: {SourceSha256(BuildSignatureRefusalFixture)}.");
var buildSignatureCompilation = Compile(BuildSignatureRefusalFixture);
var buildSupportedSymbol = ExactMethod(buildSignatureCompilation, "Supported", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var invalidBuildConfigurations = new (string Name, RoslynBehavioralScalarControlFlowBuilder Builder)[]
{
    ("maxInstructions=0", new(maxInstructions: 0)),
    ("maxInstructions=4097", new(maxInstructions: 4097)),
    ("maxParameters=-1", new(maxParameters: -1)),
    ("maxParameters=65", new(maxParameters: 65))
};
foreach ((string configurationName, RoslynBehavioralScalarControlFlowBuilder invalidBuilder) in invalidBuildConfigurations)
{
    var legacyResult = invalidBuilder.Build(buildSignatureCompilation, buildSupportedSymbol);
    var sharedResult = invalidBuilder.BuildPureAssignmentCfg(buildSignatureCompilation, buildSupportedSymbol);
    var directReturnResult = invalidBuilder.BuildDirectBranchReturns(buildSignatureCompilation, buildSupportedSymbol);
    Require(!legacyResult.Accepted && legacyResult.RefusalCode == "BIRCFG0001" &&
            legacyResult.RefusalReason == "Method signature is outside the bounded scalar CFG experiment." &&
            !sharedResult.Accepted && sharedResult.RefusalCode == legacyResult.RefusalCode &&
            sharedResult.RefusalReason == "Method signature is outside the bounded pure assignment CFG experiment." &&
            !directReturnResult.Accepted && directReturnResult.RefusalCode == legacyResult.RefusalCode &&
            directReturnResult.RefusalReason == "Method signature is outside the bounded scalar direct-return CFG experiment.",
        $"Invalid builder bounds must refuse through all CFG paths ({configurationName}); legacy={legacyResult.RefusalCode}/{legacyResult.RefusalReason}; shared={sharedResult.RefusalCode}/{sharedResult.RefusalReason}; direct-return={directReturnResult.RefusalCode}/{directReturnResult.RefusalReason}.");
}
var buildSignatureRefusalCases = new (string Name, IMethodSymbol Symbol)[]
{
    ("instance method", Method(buildSignatureCompilation, "Instance")),
    ("generic method", Method(buildSignatureCompilation, "Generic")),
    ("ref parameter", Method(buildSignatureCompilation, "RefParameter")),
    ("unsupported return type", Method(buildSignatureCompilation, "UnsupportedReturn")),
    ("unsupported parameter type", Method(buildSignatureCompilation, "UnsupportedParameter")),
    ("parameter count above default bound", Method(buildSignatureCompilation, "TooManyParameters"))
};
foreach ((string signatureCase, IMethodSymbol signatureSymbol) in buildSignatureRefusalCases)
{
    var legacyResult = new RoslynBehavioralScalarControlFlowBuilder().Build(buildSignatureCompilation, signatureSymbol);
    var sharedResult = new RoslynBehavioralScalarControlFlowBuilder()
        .BuildPureAssignmentCfg(buildSignatureCompilation, signatureSymbol);
    var directReturnResult = new RoslynBehavioralScalarControlFlowBuilder()
        .BuildDirectBranchReturns(buildSignatureCompilation, signatureSymbol);
    Require(!legacyResult.Accepted && legacyResult.RefusalCode == "BIRCFG0001" &&
            legacyResult.RefusalReason == "Method signature is outside the bounded scalar CFG experiment." &&
            !sharedResult.Accepted && sharedResult.RefusalCode == legacyResult.RefusalCode &&
            sharedResult.RefusalReason == "Method signature is outside the bounded pure assignment CFG experiment." &&
            !directReturnResult.Accepted && directReturnResult.RefusalCode == legacyResult.RefusalCode &&
            directReturnResult.RefusalReason == "Method signature is outside the bounded scalar direct-return CFG experiment.",
        $"Unsupported signature must fail closed through all CFG paths ({signatureCase}); legacy={legacyResult.RefusalCode}/{legacyResult.RefusalReason}; shared={sharedResult.RefusalCode}/{sharedResult.RefusalReason}; direct-return={directReturnResult.RefusalCode}/{directReturnResult.RefusalReason}.");
}
var buildSpecialSignatureCases = new (string Name, string Source, Func<IMethodSymbol, bool> HasTargetFlag, string ExpectedSha256)[]
{
    ("static abstract interface", BuildStaticAbstractInterfaceFixture,
        method => method.IsStatic && method.IsAbstract, "cb08fccc1bfb8351af05effac38e9ae3f8a189e1500092094638ac017c6baf03"),
    ("static virtual interface", BuildStaticVirtualInterfaceFixture,
        method => method.IsStatic && method.IsVirtual && !method.IsAbstract, "ef77055a2bf0259f7ed103b33e4208365303cf1ba9376c43b98723828a69b101"),
    ("async Task return", BuildAsyncSignatureFixture,
        method => method.IsStatic && method.IsAsync, "9888a692f0b5e75ff941fa7b2f2b33e9fec306b21942c3d71ab93588c679a724")
};
foreach ((string specialSignatureName, string specialSignatureSource, Func<IMethodSymbol, bool> hasTargetFlag, string expectedSha256) in buildSpecialSignatureCases)
{
    string actualSha256 = SourceSha256(specialSignatureSource);
    Require(actualSha256 == expectedSha256,
        $"The {specialSignatureName} signature fixture must remain byte-pinned: {actualSha256}.");
    var specialSignatureCompilation = Compile(specialSignatureSource);
    var specialSignatureSymbol = Method(specialSignatureCompilation, "Select");
    Require(hasTargetFlag(specialSignatureSymbol),
        $"The {specialSignatureName} fixture must expose its intended Roslyn symbol flags: {specialSignatureSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.");
    var legacyResult = new RoslynBehavioralScalarControlFlowBuilder().Build(specialSignatureCompilation, specialSignatureSymbol);
    var sharedResult = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(specialSignatureCompilation, specialSignatureSymbol);
    var directReturnResult = new RoslynBehavioralScalarControlFlowBuilder()
        .BuildDirectBranchReturns(specialSignatureCompilation, specialSignatureSymbol);
    Require(!legacyResult.Accepted && legacyResult.RefusalCode == "BIRCFG0001" &&
            legacyResult.RefusalReason == "Method signature is outside the bounded scalar CFG experiment." &&
            !sharedResult.Accepted && sharedResult.RefusalCode == legacyResult.RefusalCode &&
            sharedResult.RefusalReason == "Method signature is outside the bounded pure assignment CFG experiment." &&
            !directReturnResult.Accepted && directReturnResult.RefusalCode == legacyResult.RefusalCode &&
            directReturnResult.RefusalReason == "Method signature is outside the bounded scalar direct-return CFG experiment.",
        $"The {specialSignatureName} method profile must fail closed through all paths: legacy={legacyResult.RefusalCode}/{legacyResult.RefusalReason}; shared={sharedResult.RefusalCode}/{sharedResult.RefusalReason}; direct-return={directReturnResult.RefusalCode}/{directReturnResult.RefusalReason}.");
}
var symbolMismatchCompilation = buildSignatureCompilation.WithAssemblyName("BehavioralFixture.SymbolMismatch");
var foreignButSameTreeSymbol = Method(symbolMismatchCompilation, "Supported");
var legacySymbolMismatch = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(buildSignatureCompilation, foreignButSameTreeSymbol);
var sharedSymbolMismatch = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(buildSignatureCompilation, foreignButSameTreeSymbol);
var directReturnSymbolMismatch = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(buildSignatureCompilation, foreignButSameTreeSymbol);
Require(!legacySymbolMismatch.Accepted && legacySymbolMismatch.RefusalCode == "BIRCFG0001" &&
        legacySymbolMismatch.RefusalReason == "Declaration does not resolve to the exact supplied method symbol." &&
        !sharedSymbolMismatch.Accepted && sharedSymbolMismatch.RefusalCode == legacySymbolMismatch.RefusalCode &&
        sharedSymbolMismatch.RefusalReason == "Declaration does not resolve to the exact supplied method symbol." &&
        !directReturnSymbolMismatch.Accepted && directReturnSymbolMismatch.RefusalCode == legacySymbolMismatch.RefusalCode &&
        directReturnSymbolMismatch.RefusalReason == "Declaration does not resolve to the exact supplied method symbol.",
    $"A symbol supplied by a distinct compilation over the same syntax tree must refuse as non-owned in all paths; legacy={legacySymbolMismatch.RefusalCode}/{legacySymbolMismatch.RefusalReason}; shared={sharedSymbolMismatch.RefusalCode}/{sharedSymbolMismatch.RefusalReason}; direct-return={directReturnSymbolMismatch.RefusalCode}/{directReturnSymbolMismatch.RefusalReason}.");
Console.WriteLine($"BIR-CFG direct-return profile foreign-symbol refusal: {directReturnSymbolMismatch.RefusalCode}/{directReturnSymbolMismatch.RefusalReason}.");

INamedTypeSymbol metadataBitOperations = buildSignatureCompilation.GetTypeByMetadataName("System.Numerics.BitOperations")
    ?? throw new InvalidOperationException("The pinned .NET reference set must expose System.Numerics.BitOperations.");
IMethodSymbol metadataPopCount = metadataBitOperations.GetMembers("PopCount").OfType<IMethodSymbol>()
    .Single(method => method.IsStatic && method.Parameters.Length == 1 &&
        method.Parameters[0].Type.SpecialType == SpecialType.System_UInt32 &&
        method.ReturnType.SpecialType == SpecialType.System_Int32);
Require(metadataPopCount.DeclaringSyntaxReferences.Length == 0,
    $"The metadata-only guard probe must have zero source declarations: {metadataPopCount.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; refs={metadataPopCount.DeclaringSyntaxReferences.Length}.");
var legacyMetadataSymbol = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(buildSignatureCompilation, metadataPopCount);
var sharedMetadataSymbol = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(buildSignatureCompilation, metadataPopCount);
Require(!legacyMetadataSymbol.Accepted && legacyMetadataSymbol.RefusalCode == "BIRCFG0001" &&
        legacyMetadataSymbol.RefusalReason == "Method signature is outside the bounded scalar CFG experiment." &&
        !sharedMetadataSymbol.Accepted && sharedMetadataSymbol.RefusalCode == "BIRCFG0001" &&
        sharedMetadataSymbol.RefusalReason == "Method signature is outside the bounded pure assignment CFG experiment.",
    $"A scalar metadata method with no owned source declaration must hit the exact bounded-signature refusal in both paths: legacy={legacyMetadataSymbol.RefusalCode}/{legacyMetadataSymbol.RefusalReason}; shared={sharedMetadataSymbol.RefusalCode}/{sharedMetadataSymbol.RefusalReason}.");
var directReturnMetadataSymbol = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(buildSignatureCompilation, metadataPopCount);
Require(!directReturnMetadataSymbol.Accepted && directReturnMetadataSymbol.RefusalCode == "BIRCFG0001" &&
        directReturnMetadataSymbol.RefusalReason == "Method signature is outside the bounded scalar direct-return CFG experiment.",
    $"A metadata-only method with zero owned source declarations must hit the direct-return bounded-signature guard: {directReturnMetadataSymbol.RefusalCode}/{directReturnMetadataSymbol.RefusalReason}.");
Console.WriteLine($"BIR-CFG direct-return profile metadata ownership refusal: {directReturnMetadataSymbol.RefusalCode}/{directReturnMetadataSymbol.RefusalReason}.");
string directReturnBlockBudgetBody = string.Join(" ", Enumerable.Repeat("if (chooseLeft) return left;", 32));
string directReturnBlockBudgetSource = $"namespace Fixture; public static class Exact {{ public static byte Select(bool chooseLeft, byte left, byte right) {{ {directReturnBlockBudgetBody} return right; }} }}";
Require(SourceSha256(directReturnBlockBudgetSource) == "d2dd20f8fa132cf643cf4c15c8427950a0f257b3b7762f31d1a54f7aa5fd5cbe",
    $"Direct-return block-budget source bytes must remain pinned: {SourceSha256(directReturnBlockBudgetSource)}.");
var directReturnBlockBudgetCompilation = Compile(directReturnBlockBudgetSource);
var directReturnBlockBudgetSymbol = ExactMethod(directReturnBlockBudgetCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
SyntaxReference directReturnBlockBudgetDeclaration = directReturnBlockBudgetSymbol.DeclaringSyntaxReferences.Single();
var directReturnBlockBudgetMethodSyntax = (Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax)
    directReturnBlockBudgetDeclaration.GetSyntax();
var directReturnBlockBudgetBodyOperation = (IMethodBodyOperation)directReturnBlockBudgetCompilation
    .GetSemanticModel(directReturnBlockBudgetDeclaration.SyntaxTree).GetOperation(directReturnBlockBudgetMethodSyntax)!;
ControlFlowGraph directReturnBlockBudgetCfg = ControlFlowGraph.Create(directReturnBlockBudgetBodyOperation);
int directReturnOrdinaryBlockCount = directReturnBlockBudgetCfg.Blocks.Count(block => block.Kind == BasicBlockKind.Block);
Require(directReturnOrdinaryBlockCount > 64,
    $"The direct-return block-budget fixture must exceed the 64-ordinary-block gate: {directReturnOrdinaryBlockCount}.");
var directReturnBlockBudgetRefusal = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(directReturnBlockBudgetCompilation, directReturnBlockBudgetSymbol);
Require(!directReturnBlockBudgetRefusal.Accepted && directReturnBlockBudgetRefusal.RefusalCode == "BIRCFG0001" &&
        directReturnBlockBudgetRefusal.RefusalReason == "Roslyn CFG exceeds the 64-block pure branch-return budget.",
    $"An exact owned direct-return CFG beyond the block budget must preserve its exact refusal: {directReturnBlockBudgetRefusal.RefusalCode}/{directReturnBlockBudgetRefusal.RefusalReason}; blocks={directReturnOrdinaryBlockCount}.");
Console.WriteLine($"BIR-CFG direct-return profile block budget refusal: ordinaryBlocks={directReturnOrdinaryBlockCount}; {directReturnBlockBudgetRefusal.RefusalCode}/{directReturnBlockBudgetRefusal.RefusalReason}.");
const string directReturnCycleSource = "namespace Fixture; public static class Exact { public static byte Loop(bool choose, byte value) { if (choose) goto Spin; return value; Spin: goto Spin; } }";
Require(SourceSha256(directReturnCycleSource) == "00d096bca682b89bef26d557dc6ec367c24771f0e013aadcf5a6703affe62c40",
    $"Direct-return cycle source bytes must remain pinned: {SourceSha256(directReturnCycleSource)}.");
var directReturnCycleCompilation = Compile(directReturnCycleSource);
var directReturnCycleSymbol = ExactMethod(directReturnCycleCompilation, "Loop", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte);
SyntaxReference directReturnCycleDeclaration = directReturnCycleSymbol.DeclaringSyntaxReferences.Single();
var directReturnCycleMethodSyntax = (Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax)
    directReturnCycleDeclaration.GetSyntax();
var directReturnCycleBodyOperation = (IMethodBodyOperation)directReturnCycleCompilation
    .GetSemanticModel(directReturnCycleDeclaration.SyntaxTree).GetOperation(directReturnCycleMethodSyntax)!;
ControlFlowGraph directReturnCycleCfg = ControlFlowGraph.Create(directReturnCycleBodyOperation);
bool directReturnHasSelfLoop = directReturnCycleCfg.Blocks.Any(block =>
    block.Kind == BasicBlockKind.Block &&
    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
    ReferenceEquals(block.FallThroughSuccessor.Destination, block));
bool directReturnHasConditionalSplit = directReturnCycleCfg.Blocks.Any(block =>
    block.Kind == BasicBlockKind.Block && block.BranchValue is not null &&
    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
    block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
    block.FallThroughSuccessor.Destination is { } fallthrough &&
    block.ConditionalSuccessor.Destination is { } conditional && !ReferenceEquals(fallthrough, conditional));
Require(directReturnHasSelfLoop && directReturnHasConditionalSplit,
    $"The direct-return cycle fixture must expose a pure conditional split and reachable ordinary self-loop: split={directReturnHasConditionalSplit}, selfLoop={directReturnHasSelfLoop}.");
var directReturnCycleRefusal = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(directReturnCycleCompilation, directReturnCycleSymbol);
Require(!directReturnCycleRefusal.Accepted && directReturnCycleRefusal.RefusalCode == "BIRCFG0001" &&
        directReturnCycleRefusal.RefusalReason == "Pure branch-return CFG must be fully reachable and acyclic.",
    $"A supported direct-return topology containing a cycle must refuse at the reachability/acyclicity guard: {directReturnCycleRefusal.RefusalCode}/{directReturnCycleRefusal.RefusalReason}.");
Console.WriteLine($"BIR-CFG direct-return profile cycle refusal: {directReturnCycleRefusal.RefusalCode}/{directReturnCycleRefusal.RefusalReason}.");
const string directReturnNoTerminalSource = "namespace Fixture; public static class Exact { public static byte Spin(bool choose) { if (choose) goto Left; goto Right; Left: goto Left; Right: goto Right; } }";
Require(SourceSha256(directReturnNoTerminalSource) == "cd1f61a193b19c209413d00dbc6674b589f410ace44f219b5300a874de12e144",
    $"Direct-return no-terminal source bytes must remain pinned: {SourceSha256(directReturnNoTerminalSource)}.");
var directReturnNoTerminalCompilation = Compile(directReturnNoTerminalSource);
Require(!directReturnNoTerminalCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "The exact non-returning goto-cycle method must compile without errors.");
var directReturnNoTerminalSymbol = ExactMethod(directReturnNoTerminalCompilation, "Spin", SpecialType.System_Byte,
    SpecialType.System_Boolean);
SyntaxReference directReturnNoTerminalDeclaration = directReturnNoTerminalSymbol.DeclaringSyntaxReferences.Single();
var directReturnNoTerminalMethodSyntax = (Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax)
    directReturnNoTerminalDeclaration.GetSyntax();
var directReturnNoTerminalBodyOperation = (IMethodBodyOperation)directReturnNoTerminalCompilation
    .GetSemanticModel(directReturnNoTerminalDeclaration.SyntaxTree).GetOperation(directReturnNoTerminalMethodSyntax)!;
ControlFlowGraph directReturnNoTerminalCfg = ControlFlowGraph.Create(directReturnNoTerminalBodyOperation);
BasicBlock noTerminalEntry = directReturnNoTerminalCfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
BasicBlock noTerminalExit = directReturnNoTerminalCfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
BasicBlock[] noTerminalBlocks = directReturnNoTerminalCfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block).ToArray();
BasicBlock? noTerminalFirst = noTerminalEntry.FallThroughSuccessor?.Destination;
bool noTerminalHasSplit = noTerminalBlocks.Any(block => block.BranchValue is not null &&
    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
    block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
    block.FallThroughSuccessor.Destination is { Kind: BasicBlockKind.Block } fallthrough &&
    block.ConditionalSuccessor.Destination is { Kind: BasicBlockKind.Block } conditional &&
    !ReferenceEquals(fallthrough, conditional));
int noTerminalSelfLoopCount = noTerminalBlocks.Count(block =>
    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
    ReferenceEquals(block.FallThroughSuccessor.Destination, block));
int noTerminalEdgeCount = noTerminalBlocks.Sum(block =>
    (block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular ? 1 : 0) +
    (block.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular ? 1 : 0));
Require(noTerminalFirst is not null && noTerminalFirst.Kind == BasicBlockKind.Block &&
        noTerminalFirst.Predecessors.Length == 1 && ReferenceEquals(noTerminalFirst.Predecessors[0].Source, noTerminalEntry) &&
        noTerminalExit.Predecessors.Length == 0 && noTerminalBlocks.All(block => block.Operations.Length == 0) &&
        noTerminalBlocks.Length <= 64 && noTerminalEdgeCount <= 128 && noTerminalHasSplit && noTerminalSelfLoopCount >= 2,
    $"The no-terminal-return fixture must reach the dedicated missing-return guard with bounded pure CFG topology: blocks={noTerminalBlocks.Length}, edges={noTerminalEdgeCount}, exitPreds={noTerminalExit.Predecessors.Length}, split={noTerminalHasSplit}, selfLoops={noTerminalSelfLoopCount}.");
var directReturnNoTerminalRefusal = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(directReturnNoTerminalCompilation, directReturnNoTerminalSymbol);
Require(!directReturnNoTerminalRefusal.Accepted && directReturnNoTerminalRefusal.RefusalCode == "BIRCFG0001" &&
        directReturnNoTerminalRefusal.RefusalReason == "Pure branch-return CFG exceeds 128 edges or has no terminal return.",
    $"An exact owned pure branch CFG without a terminal return must preserve its exact bounded refusal: {directReturnNoTerminalRefusal.RefusalCode}/{directReturnNoTerminalRefusal.RefusalReason}; blocks={noTerminalBlocks.Length}; edges={noTerminalEdgeCount}.");
Console.WriteLine($"BIR-CFG direct-return profile no-terminal refusal: blocks={noTerminalBlocks.Length}; edges={noTerminalEdgeCount}; exitPreds={noTerminalExit.Predecessors.Length}; selfLoops={noTerminalSelfLoopCount}; {directReturnNoTerminalRefusal.RefusalCode}/{directReturnNoTerminalRefusal.RefusalReason}; no runtime semantics claimed for diverging source.");
const string directReturnFirstBlockBackedgeSource = "namespace Fixture; public static class Exact { public static byte Loop(bool choose, byte value) { Again: if (choose) goto Again; return value; } }";
Require(SourceSha256(directReturnFirstBlockBackedgeSource) == "5efad533a772b6262fd5c48fa9db2e61b0038224e1518d4a2e69cd4abe500e82",
    $"Direct-return first-block-backedge source bytes must remain pinned: {SourceSha256(directReturnFirstBlockBackedgeSource)}.");
var directReturnFirstBlockBackedgeCompilation = Compile(directReturnFirstBlockBackedgeSource);
Require(!directReturnFirstBlockBackedgeCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "The exact first-block-backedge source must compile without errors.");
var directReturnFirstBlockBackedgeSymbol = ExactMethod(directReturnFirstBlockBackedgeCompilation, "Loop",
    SpecialType.System_Byte, SpecialType.System_Boolean, SpecialType.System_Byte);
SyntaxReference directReturnFirstBlockBackedgeDeclaration = directReturnFirstBlockBackedgeSymbol.DeclaringSyntaxReferences.Single();
var directReturnFirstBlockBackedgeMethodSyntax = (Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax)
    directReturnFirstBlockBackedgeDeclaration.GetSyntax();
var directReturnFirstBlockBackedgeBodyOperation = (IMethodBodyOperation)directReturnFirstBlockBackedgeCompilation
    .GetSemanticModel(directReturnFirstBlockBackedgeDeclaration.SyntaxTree).GetOperation(directReturnFirstBlockBackedgeMethodSyntax)!;
ControlFlowGraph directReturnFirstBlockBackedgeCfg = ControlFlowGraph.Create(directReturnFirstBlockBackedgeBodyOperation);
BasicBlock firstBackedgeEntry = directReturnFirstBlockBackedgeCfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
BasicBlock firstBackedgeExit = directReturnFirstBlockBackedgeCfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
BasicBlock[] firstBackedgeBlocks = directReturnFirstBlockBackedgeCfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block).ToArray();
BasicBlock? firstBackedgeBlock = firstBackedgeEntry.FallThroughSuccessor?.Destination;
bool firstBlockHasSelfBackedge = firstBackedgeBlock is not null &&
    ((firstBackedgeBlock.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
      ReferenceEquals(firstBackedgeBlock.FallThroughSuccessor.Destination, firstBackedgeBlock)) ||
     (firstBackedgeBlock.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Regular &&
      ReferenceEquals(firstBackedgeBlock.ConditionalSuccessor.Destination, firstBackedgeBlock)));
bool firstBlockHasDirectReturnSuccessor = firstBackedgeBlocks.Any(block =>
    block.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return &&
    ReferenceEquals(block.FallThroughSuccessor.Destination, firstBackedgeExit) && block.BranchValue is not null);
Require(firstBackedgeBlocks.Length == 2 && firstBackedgeBlock is not null &&
        firstBackedgeBlock.Kind == BasicBlockKind.Block && firstBackedgeBlock.Predecessors.Length == 2 &&
        firstBackedgeBlock.Predecessors.Any(predecessor => ReferenceEquals(predecessor.Source, firstBackedgeEntry)) &&
        firstBackedgeBlock.Predecessors.Any(predecessor => ReferenceEquals(predecessor.Source, firstBackedgeBlock)) &&
        firstBlockHasSelfBackedge && firstBlockHasDirectReturnSuccessor && firstBackedgeExit.Predecessors.Length == 1,
    $"The CFG must expose an Entry and self predecessor on its first ordinary block plus a terminal return edge: blocks={firstBackedgeBlocks.Length}, firstPreds={firstBackedgeBlock?.Predecessors.Length}, exitPreds={firstBackedgeExit.Predecessors.Length}, selfBackedge={firstBlockHasSelfBackedge}, directReturn={firstBlockHasDirectReturnSuccessor}.");
var directReturnFirstBlockBackedgeRefusal = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(directReturnFirstBlockBackedgeCompilation, directReturnFirstBlockBackedgeSymbol);
Require(!directReturnFirstBlockBackedgeRefusal.Accepted &&
        directReturnFirstBlockBackedgeRefusal.RefusalCode == "BIRCFG0001" &&
        directReturnFirstBlockBackedgeRefusal.RefusalReason == "Roslyn entry/exit topology is outside the pure branch-return profile.",
    $"A direct-return CFG whose first ordinary block has a backedge must preserve the early topology refusal: {directReturnFirstBlockBackedgeRefusal.RefusalCode}/{directReturnFirstBlockBackedgeRefusal.RefusalReason}.");
Console.WriteLine($"BIR-CFG direct-return profile first-block backedge refusal: blocks={firstBackedgeBlocks.Length}; firstPreds={firstBackedgeBlock!.Predecessors.Length}; exitPreds={firstBackedgeExit.Predecessors.Length}; selfBackedge={firstBlockHasSelfBackedge}; directReturn={firstBlockHasDirectReturnSuccessor}; {directReturnFirstBlockBackedgeRefusal.RefusalCode}/{directReturnFirstBlockBackedgeRefusal.RefusalReason}.");
const string directReturnUserTruthOperatorSource = "namespace Fixture; public struct Probe { public static int Calls; public static bool Value; public static bool operator true(Probe value) { Calls++; return Value; } public static bool operator false(Probe value) { Calls++; return !Value; } } public static class Exact { public static byte Choose(byte left, byte right) { if (new Probe()) return left; return right; } }";
Require(SourceSha256(directReturnUserTruthOperatorSource) == "678179233d12d6da9a9a2ee3e32ef4e16ee799fa2fb0e75d63dbb4cc05df70c9",
    $"Direct-return user-defined truth-operator source bytes must remain pinned: {SourceSha256(directReturnUserTruthOperatorSource)}.");
var directReturnUserTruthOperatorCompilation = Compile(directReturnUserTruthOperatorSource);
Require(!directReturnUserTruthOperatorCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "The exact user-defined truth-operator fixture must compile without errors.");
var directReturnUserTruthOperatorSymbol = ExactMethod(directReturnUserTruthOperatorCompilation, "Choose",
    SpecialType.System_Byte, SpecialType.System_Byte, SpecialType.System_Byte);
Require(directReturnUserTruthOperatorSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ==
        "Fixture.Exact.Choose(byte, byte)",
    "The user-defined truth-operator probe must resolve the exact owned scalar method.");
SyntaxReference directReturnUserTruthOperatorDeclaration = directReturnUserTruthOperatorSymbol.DeclaringSyntaxReferences.Single();
var directReturnUserTruthOperatorMethodSyntax =
    (Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax)directReturnUserTruthOperatorDeclaration.GetSyntax();
var directReturnUserTruthOperatorBody = (IMethodBodyOperation)directReturnUserTruthOperatorCompilation
    .GetSemanticModel(directReturnUserTruthOperatorDeclaration.SyntaxTree).GetOperation(directReturnUserTruthOperatorMethodSyntax)!;
ControlFlowGraph directReturnUserTruthOperatorCfg = ControlFlowGraph.Create(directReturnUserTruthOperatorBody);
BasicBlock userTruthEntry = directReturnUserTruthOperatorCfg.Blocks.Single(block => block.Kind == BasicBlockKind.Entry);
BasicBlock userTruthExit = directReturnUserTruthOperatorCfg.Blocks.Single(block => block.Kind == BasicBlockKind.Exit);
BasicBlock[] userTruthBlocks = directReturnUserTruthOperatorCfg.Blocks.Where(block => block.Kind == BasicBlockKind.Block)
    .OrderBy(block => block.Ordinal).ToArray();
BasicBlock? userTruthConditionBlock = userTruthBlocks.SingleOrDefault(block => block.ConditionalSuccessor is not null);
IOperation? userTruthPredicate = userTruthConditionBlock?.BranchValue;
IUnaryOperation? userTruthUnary = userTruthPredicate as IUnaryOperation;
Require(userTruthBlocks.Length == 3 && userTruthConditionBlock is not null &&
        userTruthConditionBlock.Predecessors.Length == 1 &&
        ReferenceEquals(userTruthConditionBlock.Predecessors[0].Source, userTruthEntry) &&
        userTruthPredicate is not null && userTruthPredicate.Type?.SpecialType == SpecialType.System_Boolean &&
        userTruthUnary?.OperatorKind == UnaryOperatorKind.True &&
        userTruthUnary.OperatorMethod is not null && userTruthUnary.OperatorMethod.Name == "op_True" &&
        userTruthUnary.OperatorMethod.ContainingType.ToDisplayString() == "Fixture.Probe" &&
        userTruthUnary.Operand.Type?.ToDisplayString() == "Fixture.Probe" &&
        userTruthUnary.OperatorMethod.ReturnType.SpecialType == SpecialType.System_Boolean &&
        userTruthConditionBlock.FallThroughSuccessor is
            { Semantics: ControlFlowBranchSemantics.Regular, Destination: { } userTruthFallThroughTarget } &&
        userTruthConditionBlock.ConditionalSuccessor is
            { Semantics: ControlFlowBranchSemantics.Regular, Destination: { } userTruthConditionalTarget } &&
        !ReferenceEquals(userTruthFallThroughTarget, userTruthConditionalTarget),
    $"Roslyn must expose one bool-typed `op_True` unary predicate and two distinct regular branch targets; blocks={userTruthBlocks.Length}; predicateKind={userTruthPredicate?.Kind}; predicateType={userTruthPredicate?.Type?.ToDisplayString()}; operator={userTruthUnary?.OperatorMethod?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}.");
BasicBlock[] userTruthReturnBlocks = userTruthBlocks.Where(block =>
    block.FallThroughSuccessor is
        { Semantics: ControlFlowBranchSemantics.Return, Destination: { } returnDestination } &&
    ReferenceEquals(returnDestination, userTruthExit) && block.BranchValue is not null).ToArray();
Require(userTruthReturnBlocks.Length == 2 && userTruthExit.Predecessors.Length == 2 &&
        userTruthExit.Predecessors.All(predecessor => predecessor.Source is { } source && userTruthReturnBlocks.Contains(source)),
    $"Both direct return leaves must reach Roslyn Exit; returns={userTruthReturnBlocks.Length}; exitPredecessors={userTruthExit.Predecessors.Length}.");
var directReturnUserTruthOperatorRefusal = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(directReturnUserTruthOperatorCompilation, directReturnUserTruthOperatorSymbol);
Require(!directReturnUserTruthOperatorRefusal.Accepted &&
        directReturnUserTruthOperatorRefusal.RefusalCode == "BIRCFG0001" &&
        directReturnUserTruthOperatorRefusal.RefusalReason == "Unsupported operation kind Unary.",
    $"The direct-return builder must refuse the user-defined truth operator before lowering: {directReturnUserTruthOperatorRefusal.RefusalCode}/{directReturnUserTruthOperatorRefusal.RefusalReason}.");
var sharedUserTruthOperatorRefusal = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(directReturnUserTruthOperatorCompilation, directReturnUserTruthOperatorSymbol);
Require(!sharedUserTruthOperatorRefusal.Accepted &&
        sharedUserTruthOperatorRefusal.RefusalCode == directReturnUserTruthOperatorRefusal.RefusalCode &&
        sharedUserTruthOperatorRefusal.RefusalReason == directReturnUserTruthOperatorRefusal.RefusalReason &&
        sharedUserTruthOperatorRefusal.RefusalCode == "BIRCFG0001" &&
        sharedUserTruthOperatorRefusal.RefusalReason == "Unsupported operation kind Unary.",
    $"The specialized and shared CFGs must preserve this exact effectful user-defined truth-operator refusal: specialized={directReturnUserTruthOperatorRefusal.RefusalCode}/{directReturnUserTruthOperatorRefusal.RefusalReason}; shared={sharedUserTruthOperatorRefusal.RefusalCode}/{sharedUserTruthOperatorRefusal.RefusalReason}.");
Console.WriteLine($"BIR-CFG specialized/shared user-defined truth-operator refusal pair PASS: specialized={directReturnUserTruthOperatorRefusal.RefusalCode}/{directReturnUserTruthOperatorRefusal.RefusalReason}; shared={sharedUserTruthOperatorRefusal.RefusalCode}/{sharedUserTruthOperatorRefusal.RefusalReason}; refused method was not lowered.");
AssemblyLoadContext userTruthOracleContext = new("BIR-direct-user-truth-operator-oracle", isCollectible: true);
Assembly userTruthOracleAssembly = userTruthOracleContext.LoadFromStream(Emit(directReturnUserTruthOperatorCompilation));
Type userTruthProbeType = userTruthOracleAssembly.GetType("Fixture.Probe", throwOnError: true)!;
Type userTruthExactType = userTruthOracleAssembly.GetType("Fixture.Exact", throwOnError: true)!;
FieldInfo userTruthCallsField = userTruthProbeType.GetField("Calls", BindingFlags.Public | BindingFlags.Static)!;
FieldInfo userTruthValueField = userTruthProbeType.GetField("Value", BindingFlags.Public | BindingFlags.Static)!;
MethodInfo userTruthOracleMethod = userTruthExactType.GetMethod("Choose", BindingFlags.Public | BindingFlags.Static,
    binder: null, types: [typeof(byte), typeof(byte)], modifiers: null)!;
var userTruthOracleOutcomes = new List<string>();
foreach (bool truthValue in new[] { false, true })
{
    userTruthValueField.SetValue(null, truthValue);
    userTruthCallsField.SetValue(null, 0);
    byte result = (byte)userTruthOracleMethod.Invoke(null, [(byte)17, (byte)29])!;
    int observedCalls = (int)userTruthCallsField.GetValue(null)!;
    Require(result == (truthValue ? (byte)17 : (byte)29) && observedCalls == 1,
        $"The independent compiled-C# oracle must execute the observable op_True once and select its corresponding direct return: value={truthValue}; result={result}; calls={observedCalls}.");
    userTruthOracleOutcomes.Add($"opTrue={truthValue},result={result},calls={observedCalls}");
}
Console.WriteLine($"BIR-CFG direct-return user-defined truth-operator refusal: blocks={userTruthBlocks.Length}; predicateKind={userTruthPredicate!.Kind}; predicateType={userTruthPredicate.Type!.ToDisplayString()}; operator={userTruthUnary!.OperatorMethod!.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; returnEdges={userTruthReturnBlocks.Length}; {directReturnUserTruthOperatorRefusal.RefusalCode}/{directReturnUserTruthOperatorRefusal.RefusalReason}; independent compiled-C# outcomes={string.Join(';', userTruthOracleOutcomes)}; refused method was not lowered.");
userTruthOracleContext.Unload();
string BuildArmOperationBoundFixture()
{
    string MethodBody(string name, int assignments, string left, string right)
    {
        string leftWrites = string.Join(" ", Enumerable.Repeat($"result = {left};", assignments));
        string rightWrites = string.Join(" ", Enumerable.Repeat($"result = {right};", assignments));
        return $"public static byte {name}(bool chooseLeft, byte left, byte right) {{ byte result; if (chooseLeft) {{ {leftWrites} }} else {{ {rightWrites} }} return result; }}";
    }
    return $"namespace Fixture; public static class Exact {{ {MethodBody("Select16", 16, "left", "right")} {MethodBody("Select17", 17, "left", "right")} }}";
}
string buildArmOperationFixture = BuildArmOperationBoundFixture();
Require(SourceSha256(buildArmOperationFixture) == "e2bbfc93c2a38a485ac5e10d9df06450beb451b5a2da1088edccffb2bcdb24b4",
    $"The 16/17 arm-operation boundary source bytes must be pinned: {SourceSha256(buildArmOperationFixture)}.");
var buildArmOperationCompilation = Compile(buildArmOperationFixture);
var arm16Symbol = ExactMethod(buildArmOperationCompilation, "Select16", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var arm16Legacy = new RoslynBehavioralScalarControlFlowBuilder().Build(buildArmOperationCompilation, arm16Symbol);
var arm16Shared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(buildArmOperationCompilation, arm16Symbol);
Require(arm16Legacy.Accepted && arm16Shared.Accepted,
    $"The exact 16-operation-per-arm legacy boundary must remain accepted by both entry points: legacy={arm16Legacy.RefusalCode}/{arm16Legacy.RefusalReason}; shared={arm16Shared.RefusalCode}/{arm16Shared.RefusalReason}.");
var arm17Symbol = ExactMethod(buildArmOperationCompilation, "Select17", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var arm17Legacy = new RoslynBehavioralScalarControlFlowBuilder().Build(buildArmOperationCompilation, arm17Symbol);
var arm17Shared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(buildArmOperationCompilation, arm17Symbol);
Require(!arm17Legacy.Accepted && arm17Legacy.RefusalCode == "BIRCFG0001" &&
        arm17Legacy.RefusalReason == "True/false CFG arms must each have one to sixteen operations and a direct edge to the join." &&
        arm17Shared.Accepted,
    $"The legacy profile must refuse 17 operations per arm while shared CFG may accept beyond that legacy bound: legacy={arm17Legacy.RefusalCode}/{arm17Legacy.RefusalReason}; shared={arm17Shared.RefusalCode}/{arm17Shared.RefusalReason}.");
Console.WriteLine($"BIR-CFG legacy Build profile boundary arm operations: 16=accepted, 17=Build {arm17Legacy.RefusalCode}/shared accepted.");

Require(SourceSha256(SingleLocalReturnExpressionFixture) == "e0f483b66046f3babfe611ded154756d4e7e78c6ad1aff5b9cd6f0d01a030f04",
    $"Single-local return-expression fixture bytes must be pinned: {SourceSha256(SingleLocalReturnExpressionFixture)}.");
var returnExpressionCompilation = Compile(SingleLocalReturnExpressionFixture);
var returnExpressionSymbol = ExactMethod(returnExpressionCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var returnExpressionLegacy = new RoslynBehavioralScalarControlFlowBuilder().Build(returnExpressionCompilation, returnExpressionSymbol);
var returnExpressionShared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(returnExpressionCompilation, returnExpressionSymbol);
Require(!returnExpressionLegacy.Accepted && returnExpressionLegacy.RefusalCode == "BIRCFG0001" &&
        returnExpressionLegacy.RefusalReason == "The one-local compatibility form must directly return its exact merged local." &&
        returnExpressionShared.Accepted && returnExpressionShared.Function is not null &&
        new BehavioralScalarIrValidator().Validate(returnExpressionShared.Function, out _),
    $"The single-local legacy compatibility profile must refuse a return expression while the shared CFG may accept it: legacy={returnExpressionLegacy.RefusalCode}/{returnExpressionLegacy.RefusalReason}; shared={returnExpressionShared.RefusalCode}/{returnExpressionShared.RefusalReason}.");
MethodInfo returnExpressionOracleMethod = LoadOracle(returnExpressionCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var returnExpressionOracle = returnExpressionOracleMethod.CreateDelegate<Func<bool, byte, byte, byte>>();
Func<ulong[], ulong> returnExpressionFast = CompileFastPureAssignmentCfg(returnExpressionShared.Function!);
long returnExpressionOracleCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = byte.MinValue; left <= byte.MaxValue; left++)
for (int right = byte.MinValue; right <= byte.MaxValue; right++)
{
    byte expected = returnExpressionOracle(choose != 0, (byte)left, (byte)right);
    ulong actual = returnExpressionFast([unchecked((ulong)choose), unchecked((ulong)left), unchecked((ulong)right)]);
    Require(actual == expected,
        $"Shared CFG return-expression mismatch for ({choose != 0}, {left}, {right}): {actual} != {expected}.");
    returnExpressionOracleCases++;
}
Require(returnExpressionOracleCases == 131_072,
    "The shared single-local return-expression CFG must match the independent C# oracle over bool × byte × byte.");
Console.WriteLine($"BIR-CFG legacy Build profile boundary single-local return expression: exact Build refusal preserved; validated shared CFG matched {returnExpressionOracleCases} independent C# oracle vectors.");

Require(SourceSha256(EffectfulArmUpdateFixture) == "ca6a6f589e867e4d90323bb3989b6d63850f767cad6f5bab415910973a086fcd",
    $"Effectful arm-update fixture bytes must be pinned: {SourceSha256(EffectfulArmUpdateFixture)}.");
var effectfulArmCompilation = Compile(EffectfulArmUpdateFixture);
var effectfulArmSymbol = ExactMethod(effectfulArmCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var effectfulArmLegacy = new RoslynBehavioralScalarControlFlowBuilder().Build(effectfulArmCompilation, effectfulArmSymbol);
var effectfulArmShared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(effectfulArmCompilation, effectfulArmSymbol);
Require(!effectfulArmLegacy.Accepted && effectfulArmLegacy.RefusalCode == "BIRCFG0001" &&
        effectfulArmLegacy.RefusalReason == "Each arm operation must be an exact-type pure scalar local assignment." &&
        !effectfulArmShared.Accepted && effectfulArmShared.RefusalCode == "BIRCFG0001" &&
        effectfulArmShared.RefusalReason == "CFG statements must be pure scalar local declarations or exact local assignments.",
    $"An increment side effect in a branch arm must remain fail-closed in both paths: legacy={effectfulArmLegacy.RefusalCode}/{effectfulArmLegacy.RefusalReason}; shared={effectfulArmShared.RefusalCode}/{effectfulArmShared.RefusalReason}.");

Require(SourceSha256(NonLocalBranchAssignmentFixture) == "a767ce298660e10d271e5e2fdfedb8b7f6c39603de871ed66aa305dd27dbcf5c",
    $"Non-local branch assignment fixture bytes must be pinned: {SourceSha256(NonLocalBranchAssignmentFixture)}.");
var nonLocalBranchCompilation = Compile(NonLocalBranchAssignmentFixture);
var nonLocalBranchSymbol = ExactMethod(nonLocalBranchCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nonLocalBranchLegacy = new RoslynBehavioralScalarControlFlowBuilder().Build(nonLocalBranchCompilation, nonLocalBranchSymbol);
var nonLocalBranchShared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(nonLocalBranchCompilation, nonLocalBranchSymbol);
Require(!nonLocalBranchLegacy.Accepted && nonLocalBranchLegacy.RefusalCode == "BIRCFG0001" &&
        nonLocalBranchLegacy.RefusalReason == "Each arm operation must be an exact-type pure scalar local assignment." &&
        !nonLocalBranchShared.Accepted && nonLocalBranchShared.RefusalCode == "BIRCFG0001" &&
        nonLocalBranchShared.RefusalReason == "CFG statements must be pure scalar local declarations or exact local assignments.",
    $"A field assignment in a diamond arm must be rejected as a non-local write through both paths: legacy={nonLocalBranchLegacy.RefusalCode}/{nonLocalBranchLegacy.RefusalReason}; shared={nonLocalBranchShared.RefusalCode}/{nonLocalBranchShared.RefusalReason}.");

Require(SourceSha256(NoReturnLiveLocalFixture) == "8ec1a0c440c9163298b28ff3fe54e8c19e8d9b390f65f28d3d0a82186692b2d7",
    $"No-return-live-local fixture bytes must be pinned: {SourceSha256(NoReturnLiveLocalFixture)}.");
var noReturnLiveLocalCompilation = Compile(NoReturnLiveLocalFixture);
var noReturnLiveLocalSymbol = ExactMethod(noReturnLiveLocalCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var noReturnLiveLegacy = new RoslynBehavioralScalarControlFlowBuilder().Build(noReturnLiveLocalCompilation, noReturnLiveLocalSymbol);
var noReturnLiveShared = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(noReturnLiveLocalCompilation, noReturnLiveLocalSymbol);
Require(!noReturnLiveLegacy.Accepted && noReturnLiveLegacy.RefusalCode == "BIRCFG0001" &&
        noReturnLiveLegacy.RefusalReason == "Join return must reference one to eight exact-type scalar locals." &&
        noReturnLiveShared.Accepted && noReturnLiveShared.Function is not null &&
        new BehavioralScalarIrValidator().Validate(noReturnLiveShared.Function, out _),
    $"The legacy profile must preserve the exact refusal for a diamond with no return-live local while shared CFG accepts and validates it: legacy={noReturnLiveLegacy.RefusalCode}/{noReturnLiveLegacy.RefusalReason}; shared={noReturnLiveShared.RefusalCode}/{noReturnLiveShared.RefusalReason}.");
MethodInfo noReturnLiveOracleMethod = LoadOracle(noReturnLiveLocalCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var noReturnLiveOracle = noReturnLiveOracleMethod.CreateDelegate<Func<bool, byte, byte, byte>>();
Func<ulong[], ulong> noReturnLiveFast = CompileFastPureAssignmentCfg(noReturnLiveShared.Function!);
long noReturnLiveOracleCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = byte.MinValue; left <= byte.MaxValue; left++)
for (int right = byte.MinValue; right <= byte.MaxValue; right++)
{
    byte expected = noReturnLiveOracle(choose != 0, (byte)left, (byte)right);
    ulong actual = noReturnLiveFast([unchecked((ulong)choose), unchecked((ulong)left), unchecked((ulong)right)]);
    Require(actual == expected,
        $"Shared CFG no-return-live-local mismatch for ({choose != 0}, {left}, {right}): {actual} != {expected}.");
    noReturnLiveOracleCases++;
}
Require(noReturnLiveOracleCases == 131_072,
    "The shared no-return-live-local CFG must match the independent C# oracle over bool × byte × byte.");
Console.WriteLine($"BIR-CFG legacy Build profile boundary no return-live local: exact Build refusal preserved; validated shared CFG matched {noReturnLiveOracleCases} independent C# oracle vectors.");

Require(SourceSha256(PartialMethodDeclarationFixture) == "1ceea239ac20bf7af2b23e0cec44ba24ca2c68dc473255e955beb4960a043867" &&
        SourceSha256(PartialMethodImplementationFixture) == "7fb603e9fa1906e743e9d21f86922a3d7b225e17a2e429e4a358c2c1a9fc7451",
    $"Partial-method declaration/implementation source bytes must be pinned: {SourceSha256(PartialMethodDeclarationFixture)}/{SourceSha256(PartialMethodImplementationFixture)}.");
var partialMethodCompilation = Compile(PartialMethodDeclarationFixture).AddSyntaxTrees(
    CSharpSyntaxTree.ParseText(PartialMethodImplementationFixture, path: "implementation.cs"));
var partialMethodSymbol = Method(partialMethodCompilation, "Select");
IMethodSymbol partialDefinition = partialMethodSymbol.PartialDefinitionPart ?? partialMethodSymbol;
IMethodSymbol? partialImplementation = partialMethodSymbol.PartialImplementationPart ??
    partialDefinition.PartialImplementationPart;
if (partialImplementation is null)
    throw new InvalidOperationException("The partial-method implementation symbol was not available.");
Require(SymbolEqualityComparer.Default.Equals(partialImplementation.PartialDefinitionPart, partialDefinition),
    "The partial-method fixture must preserve the compiler's definition/implementation symbol relationship.");
Require(partialDefinition.DeclaringSyntaxReferences.Length == 1 &&
        partialImplementation.DeclaringSyntaxReferences.Length == 1,
    $"Partial-method definition and implementation must each expose one exact syntax reference: definition={partialDefinition.DeclaringSyntaxReferences.Length}; implementation={partialImplementation.DeclaringSyntaxReferences.Length}.");
var partialDefinitionLegacy = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(partialMethodCompilation, partialDefinition);
var partialDefinitionShared = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(partialMethodCompilation, partialDefinition);
var partialDefinitionDirect = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(partialMethodCompilation, partialDefinition);
Require(!partialDefinitionLegacy.Accepted && partialDefinitionLegacy.RefusalCode == "BIRCFG0001" &&
        partialDefinitionLegacy.RefusalReason == "Roslyn did not provide the exact method-body operation." &&
        !partialDefinitionShared.Accepted && partialDefinitionShared.RefusalCode == "BIRCFG0001" &&
        partialDefinitionShared.RefusalReason == "Roslyn did not provide the exact method-body operation." &&
        !partialDefinitionDirect.Accepted && partialDefinitionDirect.RefusalCode == "BIRCFG0001" &&
        partialDefinitionDirect.RefusalReason == "Roslyn did not provide the exact method-body operation.",
    $"The exact partial definition symbol without a body must preserve all three refusal results: legacy={partialDefinitionLegacy.RefusalCode}/{partialDefinitionLegacy.RefusalReason}; shared={partialDefinitionShared.RefusalCode}/{partialDefinitionShared.RefusalReason}; direct-return={partialDefinitionDirect.RefusalCode}/{partialDefinitionDirect.RefusalReason}.");
var partialImplementationLegacy = new RoslynBehavioralScalarControlFlowBuilder()
    .Build(partialMethodCompilation, partialImplementation);
var partialImplementationShared = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(partialMethodCompilation, partialImplementation);
Require(partialImplementationLegacy.Accepted && partialImplementationLegacy.Function is not null &&
        partialImplementationShared.Accepted && partialImplementationShared.Function is not null &&
        new BehavioralScalarIrValidator().Validate(partialImplementationLegacy.Function, out _) &&
        new BehavioralScalarIrValidator().Validate(partialImplementationShared.Function, out _),
    $"The exact partial implementation symbol must be accepted and validate through both paths: legacy={partialImplementationLegacy.RefusalCode}/{partialImplementationLegacy.RefusalReason}; shared={partialImplementationShared.RefusalCode}/{partialImplementationShared.RefusalReason}.");
MethodInfo partialOracleMethod = LoadOracle(partialMethodCompilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var partialOracle = partialOracleMethod.CreateDelegate<Func<bool, byte, byte, byte>>();
Func<ulong[], ulong> partialLegacyFast = CompileFastPureAssignmentCfg(partialImplementationLegacy.Function!);
Func<ulong[], ulong> partialSharedFast = CompileFastPureAssignmentCfg(partialImplementationShared.Function!);
long partialOracleCases = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = byte.MinValue; left <= byte.MaxValue; left++)
for (int right = byte.MinValue; right <= byte.MaxValue; right++)
{
    ulong[] inputs = [unchecked((ulong)choose), unchecked((ulong)left), unchecked((ulong)right)];
    byte expected = partialOracle(choose != 0, (byte)left, (byte)right);
    ulong legacyActual = partialLegacyFast(inputs);
    ulong sharedActual = partialSharedFast(inputs);
    Require(legacyActual == expected && sharedActual == expected,
        $"Partial implementation mismatch for ({choose != 0}, {left}, {right}): legacy={legacyActual}; shared={sharedActual}; oracle={expected}.");
    partialOracleCases++;
}
Require(partialOracleCases == 131_072,
    "The partial implementation must match both BIR paths and the independent C# oracle over bool × byte × byte.");
Console.WriteLine($"BIR-CFG partial-method boundary: body-less definition exact refusal preserved through legacy/shared/direct-return builders; implementation validated and legacy/shared paths matched {partialOracleCases} independent C# oracle vectors.");

Require(SourceSha256(LocalFunctionOwnershipFixture) == "3b83f199d5b3b32afc338f2fcf44b02f894e78a329361cb0dce80cd0001688c5",
    $"The local-function ownership fixture bytes must remain pinned: {SourceSha256(LocalFunctionOwnershipFixture)}.");
var localFunctionCompilation = Compile(LocalFunctionOwnershipFixture);
SyntaxTree localFunctionTree = localFunctionCompilation.SyntaxTrees.Single();
LocalFunctionStatementSyntax localFunctionSyntax = localFunctionTree.GetRoot().DescendantNodes()
    .OfType<LocalFunctionStatementSyntax>().Single();
IMethodSymbol localFunctionSymbol = localFunctionCompilation.GetSemanticModel(localFunctionTree)
    .GetDeclaredSymbol(localFunctionSyntax)!;
Require(localFunctionSymbol.IsStatic && localFunctionSymbol.Name == "Pick" &&
        localFunctionSymbol.ReturnType.SpecialType == SpecialType.System_Byte &&
        localFunctionSymbol.Parameters.Select(parameter => parameter.Type.SpecialType).SequenceEqual(
            [SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte]) &&
        localFunctionSymbol.DeclaringSyntaxReferences.Length == 1 &&
        localFunctionSymbol.DeclaringSyntaxReferences[0].GetSyntax() is LocalFunctionStatementSyntax,
    "The exact owned static local-function symbol must retain one LocalFunctionStatementSyntax declaration.");
var localFunctionBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var localFunctionLegacy = localFunctionBuilder.Build(localFunctionCompilation, localFunctionSymbol);
var localFunctionShared = localFunctionBuilder.BuildPureAssignmentCfg(localFunctionCompilation, localFunctionSymbol);
var localFunctionDirect = localFunctionBuilder.BuildDirectBranchReturns(localFunctionCompilation, localFunctionSymbol);
var localFunctionNested = localFunctionBuilder.BuildNestedAssignmentJoin(localFunctionCompilation, localFunctionSymbol);
static bool IsExactLocalFunctionRefusal(BehavioralControlFlowIrResult result) =>
    !result.Accepted && result.RefusalCode == "BIRCFG0001" &&
    result.RefusalReason == "Declaration does not resolve to the exact supplied method symbol.";
Require(IsExactLocalFunctionRefusal(localFunctionLegacy) && IsExactLocalFunctionRefusal(localFunctionShared) &&
        IsExactLocalFunctionRefusal(localFunctionDirect) && IsExactLocalFunctionRefusal(localFunctionNested),
    $"All four bounded routes must preserve the exact local-function ownership refusal: Build={localFunctionLegacy.RefusalCode}/{localFunctionLegacy.RefusalReason}; shared={localFunctionShared.RefusalCode}/{localFunctionShared.RefusalReason}; direct={localFunctionDirect.RefusalCode}/{localFunctionDirect.RefusalReason}; nested={localFunctionNested.RefusalCode}/{localFunctionNested.RefusalReason}.");
Console.WriteLine($"BIR-CFG local-function ownership refusal parity PASS: all four routes refused exact owned `Pick(bool,byte,byte)` at the MethodDeclarationSyntax boundary; source SHA-256 {SourceSha256(LocalFunctionOwnershipFixture)}.");

var buildTopologyRefusalCases = new (string Name, Compilation Compilation, IMethodSymbol Symbol, string SourceSha256, string ExpectedLegacyReason)[]
{
    ("direct branch returns", branchCompilation, branchSymbol, "235db3bcb350586a0de076b64a381568bd0a73c3025db984a9765179e706c063", "Roslyn CFG is outside the single-condition, two-arm, one-join profile."),
    ("nested direct-return DAG", nestedDagCompilation, nestedDagSymbol, "a1a906a3ce18c7b758b4ee991d78c1282f911184bb235b4288cd162b4ca15cac", "Roslyn CFG is outside the single-condition, two-arm, one-join profile."),
    ("early-return assignment CFG", assignmentCfgCompilation, assignmentCfgSymbol, "49c49af767589f1ca3dd57fa58f0b9b9e39c0a4556b47fa8df9ce87f496812e3", "Roslyn CFG is outside the single-condition, two-arm, one-join profile."),
    ("two-diamond assignment composition", twoDiamondCompilation, twoDiamondSymbol, "da5638501c30d82d7c1c84885608147b9a681215b7c9de6196f061d3369fbcc8", "Roslyn CFG is outside the single-condition, two-arm, one-join profile.")
};
foreach ((string topologyName, Compilation topologyCompilation, IMethodSymbol topologySymbol, string expectedSha, string expectedLegacyReason) in buildTopologyRefusalCases)
{
    string actualSha = SourceSha256(topologySymbol.DeclaringSyntaxReferences.Single().SyntaxTree.GetText().ToString());
    Require(actualSha == expectedSha,
        $"Legacy Build topology fixture bytes must remain pinned ({topologyName}): {actualSha}.");
    var legacyTopologyResult = new RoslynBehavioralScalarControlFlowBuilder().Build(topologyCompilation, topologySymbol);
    var sharedTopologyResult = new RoslynBehavioralScalarControlFlowBuilder()
        .BuildPureAssignmentCfg(topologyCompilation, topologySymbol);
    Require(!legacyTopologyResult.Accepted && legacyTopologyResult.RefusalCode == "BIRCFG0001" &&
            legacyTopologyResult.RefusalReason == expectedLegacyReason,
        $"The legacy single-diamond Build profile must continue refusing {topologyName}: {legacyTopologyResult.RefusalCode}/{legacyTopologyResult.RefusalReason}.");
    Require(sharedTopologyResult.Accepted,
        $"The general shared CFG may accept this shape outside legacy Build's bounded profile ({topologyName}): {sharedTopologyResult.RefusalCode}/{sharedTopologyResult.RefusalReason}.");
    Console.WriteLine($"BIR-CFG legacy Build profile boundary {topologyName}: Build={legacyTopologyResult.RefusalCode}; shared=accepted; source-sha256={actualSha}");
}
string mergeArity8Source = MergeArityFixture(8);
Require(SourceSha256(mergeArity8Source) == "ff4d83ea4d218e251b31f122b672bbe0b8232da30c45bb3a3e7a73e2c4d4fd6b",
    $"Eight-merge acceptance fixture bytes must be pinned: {SourceSha256(mergeArity8Source)}.");
var mergeArity8Compilation = Compile(mergeArity8Source);
var mergeArity8Symbol = ExactMethod(mergeArity8Compilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var mergeArity8Result = new RoslynBehavioralScalarControlFlowBuilder().Build(mergeArity8Compilation, mergeArity8Symbol);
Require(mergeArity8Result.Accepted && mergeArity8Result.Function!.BlockArguments.Count == 8,
    $"Exactly eight return-live merge values must fit the declared bound: {mergeArity8Result.RefusalCode} {mergeArity8Result.RefusalReason}");
var mergeArity8SharedResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(mergeArity8Compilation, mergeArity8Symbol);
Require(mergeArity8SharedResult.Accepted && HasEquivalentAssignmentDiamondProfile(
        mergeArity8Result.Function!, mergeArity8SharedResult.Function!, expectedMergeArity: 8),
    $"Legacy/shared paths must both admit the exact eight-merge boundary: {mergeArity8SharedResult.RefusalCode} {mergeArity8SharedResult.RefusalReason}");
var mergeArity8OracleAssembly = new AssemblyLoadContext("BIR-eight-merge-oracle", isCollectible: true)
    .LoadFromStream(Emit(mergeArity8Compilation));
MethodInfo mergeArity8Oracle = mergeArity8OracleAssembly.GetType("Fixture.Exact")!.GetMethod("Select")!;
int mergeArity8OracleCases = 0;
for (int choose = 0; choose <= 1; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool predicate = choose != 0;
    byte expected = (byte)mergeArity8Oracle.Invoke(null, [predicate, (byte)left, (byte)right])!;
    byte legacyModeled = EvaluatePureAssignmentCfg(mergeArity8Result.Function!,
        [predicate, (byte)left, (byte)right]);
    byte sharedModeled = EvaluatePureAssignmentCfg(mergeArity8SharedResult.Function!,
        [predicate, (byte)left, (byte)right]);
    Require(legacyModeled == expected && sharedModeled == expected && sharedModeled == legacyModeled,
        $"Eight-merge Build-wrapper/shared outputs diverged for ({predicate}, {left}, {right}): Build={legacyModeled}, shared={sharedModeled}, C#={expected}.");
    mergeArity8OracleCases++;
}
Require(mergeArity8OracleCases == 131_072,
    $"Eight-merge Build-wrapper/shared API must cover every bool × byte × byte input; found {mergeArity8OracleCases}.");
string mergeArity9Source = MergeArityFixture(9);
Require(SourceSha256(mergeArity9Source) == "178848270c7bb823c4f3c041fbb7b1a170e056b51380a76a544375e3b61df9ec",
    $"Nine-merge refusal fixture bytes must remain pinned: {SourceSha256(mergeArity9Source)}.");
var mergeArity9Compilation = Compile(mergeArity9Source);
var mergeArity9Symbol = ExactMethod(mergeArity9Compilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var mergeArity9Result = new RoslynBehavioralScalarControlFlowBuilder().Build(mergeArity9Compilation, mergeArity9Symbol);
Require(!mergeArity9Result.Accepted && mergeArity9Result.RefusalCode == "BIRCFG0001" &&
        mergeArity9Result.RefusalReason == "Join return must reference one to eight exact-type scalar locals.",
    "A ninth return-live merge value must be refused at the declared bound.");
var mergeArity9SharedResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(mergeArity9Compilation, mergeArity9Symbol);
Require(mergeArity9SharedResult.Accepted && mergeArity9SharedResult.Function is not null &&
        new BehavioralScalarIrValidator().Validate(mergeArity9SharedResult.Function, out _),
    $"The generic shared path may accept beyond the legacy profile, but the Build wrapper must keep its exact refusal gate: shared={mergeArity9SharedResult.RefusalCode}/{mergeArity9SharedResult.RefusalReason}");
MethodInfo mergeArity9Oracle = LoadOracle(mergeArity9Compilation, "Select", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
int mergeArity9OracleCases = 0;
for (int choose = 0; choose <= 1; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool predicate = choose != 0;
    byte expected = (byte)mergeArity9Oracle.Invoke(null, [predicate, (byte)left, (byte)right])!;
    byte sharedModeled = EvaluatePureAssignmentCfg(mergeArity9SharedResult.Function!,
        [predicate, (byte)left, (byte)right]);
    Require(sharedModeled == expected,
        $"Nine-merge shared CFG diverged from compiled C# for ({predicate}, {left}, {right}): shared={sharedModeled}, C#={expected}.");
    mergeArity9OracleCases++;
}
Require(mergeArity9OracleCases == 131_072,
    $"Nine-merge shared CFG must cover every bool × byte × byte input; found {mergeArity9OracleCases}.");
Console.WriteLine($"BIR-CFG merge boundary PASS: eight-merge Build-wrapper oracle {mergeArity8OracleCases}; nine-merge Build refusal={mergeArity9Result.RefusalCode}, shared CFG oracle {mergeArity9OracleCases}; source-sha256-8={SourceSha256(mergeArity8Source)}, source-sha256-9={SourceSha256(mergeArity9Source)}. The nine-merge legacy boundary remains refused.");
var twoLocalUnsupportedCompilation = Compile(TwoLocalBranchJoinUnsupported);
Require(SourceSha256(TwoLocalBranchJoinUnsupported) == "cb0163736be876d4466e457c2fb6eae2637323447701e53503ed57f0c7bb66db",
    $"Two-local refusal source bytes must be pinned: {SourceSha256(TwoLocalBranchJoinUnsupported)}.");
foreach (string unsupportedName in new[] { "Missing", "Duplicate", "CallInArm", "FaultInArm", "CheckedInArm", "Loop" })
{
    var unsupportedSymbol = ExactMethod(twoLocalUnsupportedCompilation, unsupportedName, SpecialType.System_Int32,
        SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
    var unsupportedResult = new RoslynBehavioralScalarControlFlowBuilder().Build(twoLocalUnsupportedCompilation, unsupportedSymbol);
    var unsupportedSharedResult = new RoslynBehavioralScalarControlFlowBuilder()
        .BuildPureAssignmentCfg(twoLocalUnsupportedCompilation, unsupportedSymbol);
    Require(!unsupportedResult.Accepted && unsupportedResult.RefusalCode == "BIRCFG0001" &&
            !unsupportedSharedResult.Accepted && unsupportedSharedResult.RefusalCode == unsupportedResult.RefusalCode,
        $"Two-local legacy/shared paths must preserve missing/duplicate definitions and unsupported operation/control-flow refusal codes: {unsupportedName}; legacy={unsupportedResult.RefusalCode}/{unsupportedResult.RefusalReason}; shared={unsupportedSharedResult.RefusalCode}/{unsupportedSharedResult.RefusalReason}.");
    (string Legacy, string Shared)? expectedReason = unsupportedName switch
    {
        "Missing" or "Duplicate" => (
            "Every return local must be definitely assigned on both arm exits.",
            "A join requires every predecessor to carry the same definitely-assigned local set."),
        "CallInArm" => (
            "Unsupported operation kind Invocation.",
            "Unsupported operation kind Invocation."),
        "FaultInArm" => (
            "Unsupported binary operation, overload, or mixed-width operands.",
            "Unsupported binary operation, overload, or mixed-width operands."),
        "CheckedInArm" => (
            "Unsupported operation kind Conversion.",
            "Unsupported operation kind Conversion."),
        "Loop" => (
            "Roslyn CFG is outside the single-condition, two-arm, one-join profile.",
            "CFG must be fully reachable and acyclic; backedges are outside this profile."),
        _ => null
    };
    if (expectedReason is { } exactReason)
    {
        Require(unsupportedResult.RefusalReason == exactReason.Legacy,
            $"Legacy Build refusal reason changed for {unsupportedName}: expected '{exactReason.Legacy}', got '{unsupportedResult.RefusalReason}'.");
        Require(unsupportedSharedResult.RefusalReason == exactReason.Shared,
            $"Shared CFG refusal reason changed for {unsupportedName}: expected '{exactReason.Shared}', got '{unsupportedSharedResult.RefusalReason}'.");
    }
    if (unsupportedSharedResult.RefusalReason != unsupportedResult.RefusalReason)
        Console.WriteLine($"BIR-CFG legacy/shared refusal-reason delta {unsupportedName}: legacy={unsupportedResult.RefusalReason}; shared={unsupportedSharedResult.RefusalReason}");
}
var twoLocalBudgetBuilder = new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2);
var twoLocalLegacyBudgetRefusal = twoLocalBudgetBuilder.Build(twoLocalJoinCompilation, twoLocalJoinSymbol);
var twoLocalSharedBudgetRefusal = twoLocalBudgetBuilder.BuildPureAssignmentCfg(twoLocalJoinCompilation, twoLocalJoinSymbol);
Require(!twoLocalLegacyBudgetRefusal.Accepted && !twoLocalSharedBudgetRefusal.Accepted &&
        twoLocalLegacyBudgetRefusal.RefusalCode == "BIRCFG0001" &&
        twoLocalSharedBudgetRefusal.RefusalCode == twoLocalLegacyBudgetRefusal.RefusalCode &&
        twoLocalLegacyBudgetRefusal.RefusalReason == "CFG instruction budget exceeded." &&
        twoLocalSharedBudgetRefusal.RefusalReason == twoLocalLegacyBudgetRefusal.RefusalReason,
    $"Two-local join budget refusal must preserve exact code and reason across both paths: legacy={twoLocalLegacyBudgetRefusal.RefusalCode}/{twoLocalLegacyBudgetRefusal.RefusalReason}; shared={twoLocalSharedBudgetRefusal.RefusalCode}/{twoLocalSharedBudgetRefusal.RefusalReason}.");
bool twoLocalCfgCancelled = false;
bool twoLocalSharedCfgCancelled = false;
try { _ = new RoslynBehavioralScalarControlFlowBuilder().Build(twoLocalJoinCompilation, twoLocalJoinSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { twoLocalCfgCancelled = true; }
try { _ = new RoslynBehavioralScalarControlFlowBuilder().BuildPureAssignmentCfg(twoLocalJoinCompilation, twoLocalJoinSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { twoLocalSharedCfgCancelled = true; }
Require(twoLocalCfgCancelled && twoLocalSharedCfgCancelled,
    $"Pre-cancelled two-local join lowering must propagate through both paths: legacy={twoLocalCfgCancelled}, shared={twoLocalSharedCfgCancelled}.");
var reorderedCompilation = Compile(BranchJoinReordered);
var reorderedSymbol = ExactMethod(reorderedCompilation, "Choose", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
Require(SourceSha256(BranchJoinReordered) == "3fddae3fe7fafba1ca66ca70cc9d4c0b190fe3ee9e52973f31bee730fd38e961",
    $"The reordered equivalent CFG source bytes must remain pinned: {SourceSha256(BranchJoinReordered)}.");
var reorderedCfgResult = new RoslynBehavioralScalarControlFlowBuilder().Build(reorderedCompilation, reorderedSymbol);
Require(reorderedCfgResult.Accepted, $"Equivalent reordered Roslyn CFG must use the same lowering entry point: {reorderedCfgResult.RefusalCode} {reorderedCfgResult.RefusalReason}.");
var reorderedSharedCfgResult = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(reorderedCompilation, reorderedSymbol);
Require(reorderedSharedCfgResult.Accepted && HasEquivalentAssignmentDiamondProfile(
        reorderedCfgResult.Function!, reorderedSharedCfgResult.Function!, expectedMergeArity: 1),
    $"The reordered one-local legacy/shared pair must preserve validated topology: shared={reorderedSharedCfgResult.RefusalCode} {reorderedSharedCfgResult.RefusalReason}.");
var unsupportedBranchCompilation = Compile(BranchUnsupported);
Require(SourceSha256(BranchUnsupported) == "d915c876ddfd1f4d5dad700ae0da0079b3387fde8a4d923ec3aae46282eda3e9",
    $"CFG negative source-shape bytes must remain pinned: {SourceSha256(BranchUnsupported)}.");
foreach (string unsupportedName in new[] { "CallInArm", "FaultInArm", "ShortCircuit" })
{
    var unsupportedSymbol = ExactMethod(unsupportedBranchCompilation, unsupportedName, SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
    var unsupportedResult = new RoslynBehavioralScalarControlFlowBuilder().Build(unsupportedBranchCompilation, unsupportedSymbol);
    Require(!unsupportedResult.Accepted && unsupportedResult.RefusalCode == "BIRCFG0001",
        $"CFG effects, partial operations, and short-circuit topology must refuse explicitly: {unsupportedName}.");
}
Require(!new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2).Build(branchJoinCompilation, branchJoinSymbol).Accepted,
    "CFG instruction budgets must fail closed.");
bool cfgCancelled = false;
try { _ = new RoslynBehavioralScalarControlFlowBuilder().Build(branchJoinCompilation, branchJoinSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { cfgCancelled = true; }
Require(cfgCancelled, "Pre-cancelled CFG lowering must stop promptly.");
var branchOracleAssembly = new AssemblyLoadContext("BIR-branch-oracle", isCollectible: true).LoadFromStream(Emit(branchCompilation));
MethodInfo branchOracle = branchOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var branchJoinOracleAssembly = new AssemblyLoadContext("BIR-branch-join-oracle", isCollectible: true).LoadFromStream(Emit(branchJoinCompilation));
MethodInfo branchJoinOracle = branchJoinOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var reorderedOracleAssembly = new AssemblyLoadContext("BIR-reordered-branch-join-oracle", isCollectible: true).LoadFromStream(Emit(reorderedCompilation));
MethodInfo reorderedOracle = reorderedOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var directBranchOracleAssembly = new AssemblyLoadContext("BIR-direct-branch-oracle", isCollectible: true).LoadFromStream(Emit(branchCompilation));
MethodInfo directBranchOracle = directBranchOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var directReorderedOracleAssembly = new AssemblyLoadContext("BIR-direct-reordered-oracle", isCollectible: true).LoadFromStream(Emit(directReorderedCompilation));
MethodInfo directReorderedOracle = directReorderedOracleAssembly.GetType("Fixture.Exact")!.GetMethod("Choose")!;
var shortCircuitOracleAssembly = new AssemblyLoadContext("BIR-direct-short-circuit-oracle", isCollectible: true)
    .LoadFromStream(Emit(shortCircuitCompilation));
MethodInfo shortCircuitAndOracle = shortCircuitOracleAssembly.GetType("Fixture.Exact")!.GetMethod("ShortCircuitAnd")!;
MethodInfo shortCircuitOrOracle = shortCircuitOracleAssembly.GetType("Fixture.Exact")!.GetMethod("ShortCircuitOr")!;
var nestedDagOracleAssembly = new AssemblyLoadContext("BIR-nested-direct-return-oracle", isCollectible: true)
    .LoadFromStream(Emit(nestedDagCompilation));
MethodInfo nestedDagOracle = nestedDagOracleAssembly.GetType("Fixture.Exact")!.GetMethod("ChooseNested")!;
var twoLocalJoinOracleAssembly = new AssemblyLoadContext("BIR-two-local-assignment-join-oracle", isCollectible: true)
    .LoadFromStream(Emit(twoLocalJoinCompilation));
MethodInfo twoLocalJoinOracle = twoLocalJoinOracleAssembly.GetType("Fixture.Exact")!.GetMethod("SelectBoth")!;
var twoLocalReorderedOracleAssembly = new AssemblyLoadContext("BIR-two-local-reordered-assignment-join-oracle", isCollectible: true)
    .LoadFromStream(Emit(twoLocalReorderedCompilation));
MethodInfo twoLocalReorderedOracle = twoLocalReorderedOracleAssembly.GetType("Fixture.Exact")!.GetMethod("SelectBoth")!;
var twoLocalReassignedOracleAssembly = new AssemblyLoadContext("BIR-two-local-reassigned-assignment-join-oracle", isCollectible: true)
    .LoadFromStream(Emit(twoLocalReassignedCompilation));
MethodInfo twoLocalReassignedOracle = twoLocalReassignedOracleAssembly.GetType("Fixture.Exact")!.GetMethod("SelectBoth")!;
var twoLocalSsaVersionOracleAssembly = new AssemblyLoadContext("BIR-two-local-ssa-version-oracle", isCollectible: true)
    .LoadFromStream(Emit(twoLocalSsaVersionCompilation));
MethodInfo twoLocalSsaVersionOracle = twoLocalSsaVersionOracleAssembly.GetType("Fixture.Exact")!.GetMethod("SelectBoth")!;
var twoLocalJoinSharedFast = CompileFastPureAssignmentCfg(twoLocalJoinSharedResult.Function!);
var twoLocalReorderedSharedFast = CompileFastPureAssignmentCfg(twoLocalReorderedSharedResult.Function!);
var twoLocalReassignedSharedFast = CompileFastPureAssignmentCfg(twoLocalReassignedSharedResult.Function!);
var twoLocalSsaVersionSharedFast = CompileFastPureAssignmentCfg(twoLocalSsaVersionSharedResult.Function!);
var cfg = sourceCfgResult.Function!;
var cfgValidator = new BehavioralScalarIrValidator();
Require(cfgValidator.Validate(cfg, out string? cfgError), $"Source-lowered single-join CFG model must validate: {cfgError}");
Require(cfgValidator.Validate(twoLocalJoinResult.Function!, out string? twoLocalJoinError),
    $"Two-local source-lowered assignment join must validate: {twoLocalJoinError}");
Require(cfgValidator.Validate(twoLocalReorderedResult.Function!, out string? twoLocalReorderedError),
    $"Reordered two-local source-lowered assignment join must validate: {twoLocalReorderedError}");
Require(cfgValidator.Validate(twoLocalSsaVersionResult.Function!, out string? twoLocalSsaVersionError),
    $"Sequential SSA-version source-lowered assignment join must validate: {twoLocalSsaVersionError}");
Require(cfgValidator.Validate(directBranchResult.Function!, out string? directBranchError),
    $"Source-lowered direct-return CFG must validate: {directBranchError}");
Require(cfgValidator.Validate(directReorderedResult.Function!, out string? directReorderedError),
    $"Reordered source-lowered direct-return CFG must validate: {directReorderedError}");
Require(cfgValidator.Validate(shortCircuitAndResult.Function!, out string? shortCircuitAndError),
    $"Short-circuit AND CFG must validate: {shortCircuitAndError}");
Require(cfgValidator.Validate(shortCircuitOrResult.Function!, out string? shortCircuitOrError),
    $"Short-circuit OR CFG must validate: {shortCircuitOrError}");
Require(cfgValidator.Validate(nestedDagResult.Function!, out string? nestedDagError),
    $"Nested composed branch-return DAG must validate: {nestedDagError}");
var twoLocalCfg = twoLocalJoinResult.Function!;
var twoLocalSsaVersionCfg = twoLocalSsaVersionResult.Function!;
var firstTwoLocalMerge = twoLocalCfg.BlockArguments[0];
var secondTwoLocalMerge = twoLocalCfg.BlockArguments[1];
var swappedIncoming = twoLocalCfg with
{
    BlockArguments = [firstTwoLocalMerge with
        { IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal)
            { ["true"] = firstTwoLocalMerge.IncomingByPredecessor["false"],
              ["false"] = firstTwoLocalMerge.IncomingByPredecessor["true"] } }, secondTwoLocalMerge]
};
Require(cfgValidator.Validate(swappedIncoming, out _) &&
        EvaluateTwoLocalJoinCfg(swappedIncoming, true, -4, 5) != EvaluateTwoLocalJoinCfg(twoLocalCfg, true, -4, 5),
    "A structurally valid but swapped incoming block-argument map must be observable.");
string predicateMutationId = "predicateMutation";
var invertedPredicate = twoLocalCfg with
{
    Blocks = twoLocalCfg.Blocks.Select(block => block.Id == "entry" ? block with
    {
        Instructions = [.. block.Instructions, new BehavioralInstruction(predicateMutationId,
            BehavioralOpcode.LogicalNot, [block.Terminator.Condition!], new("bool", 1, false, true), null,
            new("fixture.cs", 0, 1))],
        Terminator = block.Terminator with { Condition = predicateMutationId }
    } : block).ToArray()
};
Require(cfgValidator.Validate(invertedPredicate, out _) &&
        EvaluateTwoLocalJoinCfg(invertedPredicate, true, -4, 5) != EvaluateTwoLocalJoinCfg(twoLocalCfg, true, -4, 5),
    "A structurally valid inverted-predicate instruction mutation must change the observable result.");
var wrongTwoLocalMergeType = twoLocalCfg with
{
    BlockArguments = [firstTwoLocalMerge with { Type = twoLocalCfg.ReturnType }, secondTwoLocalMerge]
};
Require(!cfgValidator.Validate(wrongTwoLocalMergeType, out _),
    "A block-argument type mismatch against predecessor values must be rejected.");
var incompleteTwoLocalIncoming = twoLocalCfg with
{
    BlockArguments = [firstTwoLocalMerge with
        { IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal)
            { ["true"] = firstTwoLocalMerge.IncomingByPredecessor["true"] } }, secondTwoLocalMerge]
};
Require(!cfgValidator.Validate(incompleteTwoLocalIncoming, out _),
    "A missing incoming value for either predecessor must be rejected.");
var deadMergeUse = twoLocalCfg with
{
    Blocks = twoLocalCfg.Blocks.Select(block => block.Id == "join" ? block with
    {
        Instructions = block.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.Subtract
            ? instruction with { Operands = [firstTwoLocalMerge.Id, firstTwoLocalMerge.Id] } : instruction).ToArray()
    } : block).ToArray()
};
Require(!cfgValidator.Validate(deadMergeUse, out _),
    "A merged value that does not transitively reach ReturnValue must be rejected.");
var staleSsaVersionMutation = twoLocalSsaVersionCfg with
{
    Blocks = twoLocalSsaVersionCfg.Blocks.Select(block => block.Id == "true" ? block with
    {
        Instructions = block.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.Add
            ? instruction with { Operands = [instruction.Operands[0], instruction.Operands[0]] } : instruction).ToArray()
    } : block).ToArray()
};
Require(cfgValidator.Validate(staleSsaVersionMutation, out _) &&
        EvaluateTwoLocalJoinCfg(staleSsaVersionMutation, true, -4, 5) !=
        (int)twoLocalSsaVersionOracle.Invoke(null, [true, (sbyte)-4, (sbyte)5])!,
    "Changing a same-typed reassignment operand to a stale SSA source must remain structurally valid but change the C#-observable value.");
var assignmentMutationCompilation = Compile(TwoLocalBranchJoin.Replace("first = left;", "first = right;", StringComparison.Ordinal));
var assignmentMutationSymbol = ExactMethod(assignmentMutationCompilation, "SelectBoth", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var assignmentMutationResult = new RoslynBehavioralScalarControlFlowBuilder().Build(
    assignmentMutationCompilation, assignmentMutationSymbol);
int assignmentMutationModeled = assignmentMutationResult.Function is null ? 0 :
    EvaluateTwoLocalJoinCfg(assignmentMutationResult.Function, true, -4, 5);
int assignmentMutationExpected = (int)twoLocalJoinOracle.Invoke(null, [true, (sbyte)-4, (sbyte)5])!;
Require(assignmentMutationResult.Accepted &&
        assignmentMutationModeled != assignmentMutationExpected,
    $"Changing one source arm assignment must be detected by the independent compiled-C# oracle; modeled={assignmentMutationModeled}, compiledCSharp={assignmentMutationExpected}, code={assignmentMutationResult.RefusalCode}/{assignmentMutationResult.RefusalReason}, blocks={string.Join('|', assignmentMutationResult.Function?.Blocks.Select(block => $"{block.Id}:{block.Terminator.Kind}:{block.Terminator.TrueTarget}:{block.Terminator.FalseTarget}:{block.Terminator.ReturnValue}") ?? [])}, joins={string.Join('|', assignmentMutationResult.Function?.BlockArguments.Select(argument => $"{argument.Id}:{argument.IncomingByPredecessor.GetValueOrDefault("true")}:{argument.IncomingByPredecessor.GetValueOrDefault("false")}") ?? [])}.");
var assignmentOrderCompilation = Compile(TwoLocalBranchJoinReassigned.Replace(
    "saved = left; first = saved; saved = right;", "saved = left; saved = right; first = saved;", StringComparison.Ordinal));
var assignmentOrderSymbol = ExactMethod(assignmentOrderCompilation, "SelectBoth", SpecialType.System_Int32,
    SpecialType.System_Boolean, SpecialType.System_SByte, SpecialType.System_SByte);
var assignmentOrderResult = new RoslynBehavioralScalarControlFlowBuilder().Build(assignmentOrderCompilation, assignmentOrderSymbol);
var assignmentOrderOracleAssembly = new AssemblyLoadContext("BIR-two-local-assignment-order-mutation", isCollectible: true)
    .LoadFromStream(Emit(assignmentOrderCompilation));
int assignmentOrderOracle = (int)assignmentOrderOracleAssembly.GetType("Fixture.Exact")!.GetMethod("SelectBoth")!
    .Invoke(null, [true, (sbyte)-4, (sbyte)5])!;
Require(assignmentOrderResult.Accepted && assignmentOrderOracle !=
        (int)twoLocalJoinOracle.Invoke(null, [true, (sbyte)-4, (sbyte)5])! &&
        assignmentOrderOracle == EvaluateTwoLocalJoinCfg(assignmentOrderResult.Function!, true, -4, 5),
    "Reordering assignments across a temporary read must change the independent oracle result.");
var specializedBudgetRefusal = new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2)
    .BuildDirectBranchReturns(branchCompilation, branchSymbol);
var genericBudgetRefusal = new RoslynBehavioralScalarControlFlowBuilder(maxInstructions: 2)
    .BuildPureAssignmentCfg(branchCompilation, branchSymbol);
Require(!specializedBudgetRefusal.Accepted && !genericBudgetRefusal.Accepted &&
        specializedBudgetRefusal.RefusalCode == "BIRCFG0001" &&
        genericBudgetRefusal.RefusalCode == specializedBudgetRefusal.RefusalCode &&
        genericBudgetRefusal.RefusalReason == specializedBudgetRefusal.RefusalReason,
    $"The shared path must preserve the specialized direct-return budget refusal: legacy={specializedBudgetRefusal.RefusalCode}/{specializedBudgetRefusal.RefusalReason}, shared={genericBudgetRefusal.RefusalCode}/{genericBudgetRefusal.RefusalReason}.");
bool directCfgCancelled = false;
try { _ = directBranchBuilder.BuildDirectBranchReturns(branchCompilation, branchSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { directCfgCancelled = true; }
Require(directCfgCancelled, "Pre-cancelled direct-return CFG lowering must stop promptly.");
bool genericDirectCfgCancelled = false;
try { _ = directBranchBuilder.BuildPureAssignmentCfg(branchCompilation, branchSymbol, new CancellationToken(true)); }
catch (OperationCanceledException) { genericDirectCfgCancelled = true; }
Require(genericDirectCfgCancelled,
    "The shared path must preserve prompt cancellation for direct-return CFG lowering.");
BehavioralScalarType boolType = new("bool", 1, false, true), byteType = new("byte", 8, false, false);
BehavioralInstruction inputChoose = new("c", BehavioralOpcode.Argument, [], boolType, null, new("fixture.cs", 0, 1), 0);
BehavioralInstruction inputLeft = new("l", BehavioralOpcode.Argument, [], byteType, null, new("fixture.cs", 0, 1), 1);
BehavioralInstruction inputRight = new("r", BehavioralOpcode.Argument, [], byteType, null, new("fixture.cs", 0, 1), 2);
var mutationCfg = new BehavioralScalarControlFlowFunction(
    branchSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), SourceSha256(Branch), "entry",
    [boolType, byteType, byteType],
    [new("entry", [inputChoose, inputLeft, inputRight], new(BehavioralTerminatorKind.ConditionalBranch, "c", "true", "false", null)),
     new("true", [], new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
     new("false", [], new(BehavioralTerminatorKind.Branch, null, "join", null, null)),
     new("join", [], new(BehavioralTerminatorKind.Return, null, null, null, "m"))],
    [new("m", "join", byteType, new Dictionary<string, string> { ["true"] = "l", ["false"] = "r" })], byteType);
Require(cfgValidator.Validate(mutationCfg, out string? mutationCfgError), $"Manual CFG mutation fixture must validate: {mutationCfgError}");
byte EvaluateCfg(BehavioralScalarControlFlowFunction function, bool chooseLeft, byte left, byte right)
{
    BehavioralBasicBlock entry = function.Blocks.Single(block => block.Id == function.EntryBlock);
    BehavioralScalarType[] parameterTypes = branchJoinSymbol.Parameters
        .Select(parameter => RoslynBehavioralScalarBuilder.ScalarType(parameter.Type)!).ToArray();
    BehavioralScalarFunction conditionFunction = new("Fixture.Exact.Choose(bool,byte,byte)", "fixture", parameterTypes,
        new("bool", 1, false, true), entry.Instructions, entry.Terminator.Condition!, 1, entry.Instructions.Count);
    bool condition = !Evaluate(conditionFunction, chooseLeft, left, right).IsZero;
    string selectedBlock = condition ? entry.Terminator.TrueTarget! : entry.Terminator.FalseTarget!;
    BehavioralBasicBlock selected = function.Blocks.Single(block => block.Id == selectedBlock);
    BehavioralTerminator returnTerminator = function.Blocks.Single(block => block.Id == "join").Terminator;
    BehavioralBlockArgument merge = function.BlockArguments.Single(argument => argument.Id == returnTerminator.ReturnValue);
    string returnValue = merge.IncomingByPredecessor[selectedBlock];
    BehavioralScalarFunction path = new("Fixture.Exact.Choose(bool,byte,byte)", "fixture", parameterTypes, function.ReturnType,
        [.. entry.Instructions, .. selected.Instructions], returnValue, 2,
        entry.Instructions.Count + selected.Instructions.Count);
    return (byte)Evaluate(path, chooseLeft, left, right);
}
int EvaluateTwoLocalJoinCfg(BehavioralScalarControlFlowFunction function, bool chooseLeft, sbyte left, sbyte right)
{
    BehavioralBasicBlock entry = function.Blocks.Single(block => block.Id == function.EntryBlock);
    BehavioralBasicBlock join = function.Blocks.Single(block => block.Id == "join");
    BehavioralScalarType boolType = new("bool", 1, false, true);
    BehavioralScalarFunction conditionFunction = new(function.ExactSymbol, function.SemanticTextSha256,
        function.Parameters, boolType, entry.Instructions, entry.Terminator.Condition!, 1, entry.Instructions.Count);
    bool condition = !Evaluate(conditionFunction, chooseLeft, left, right).IsZero;
    string selectedBlockId = condition ? entry.Terminator.TrueTarget! : entry.Terminator.FalseTarget!;
    BehavioralBasicBlock selected = function.Blocks.Single(block => block.Id == selectedBlockId);
    var instructions = new List<BehavioralInstruction>(entry.Instructions.Count + selected.Instructions.Count +
        function.BlockArguments.Count + join.Instructions.Count);
    instructions.AddRange(entry.Instructions);
    instructions.AddRange(selected.Instructions);
    foreach (BehavioralBlockArgument merge in function.BlockArguments)
        instructions.Add(new(merge.Id, BehavioralOpcode.Copy,
            [merge.IncomingByPredecessor[selectedBlockId]], merge.Type, null, new("fixture.cs", 0, 1)));
    instructions.AddRange(join.Instructions);
    string returnValue = join.Terminator.ReturnValue!;
    var evaluation = new BehavioralScalarFunction(function.ExactSymbol, function.SemanticTextSha256,
        function.Parameters, function.ReturnType, instructions, returnValue, 4, instructions.Count);
    return (int)SignedBits(Evaluate(evaluation, chooseLeft, left, right), function.ReturnType);
}
byte EvaluateDirectCfg(BehavioralScalarControlFlowFunction function, bool chooseLeft, byte left, byte right)
{
    BehavioralScalarType[] parameterTypes = function.Parameters.ToArray();
    var executedInstructions = new List<BehavioralInstruction>();
    string blockId = function.EntryBlock;
    for (int step = 0; step < function.Blocks.Count; step++)
    {
        BehavioralBasicBlock block = function.Blocks.Single(candidate => candidate.Id == blockId);
        executedInstructions.AddRange(block.Instructions);
        switch (block.Terminator)
        {
            case { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target }:
                blockId = target;
                break;
            case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition,
                TrueTarget: { } trueTarget, FalseTarget: { } falseTarget }:
            {
                var conditionFunction = new BehavioralScalarFunction(function.ExactSymbol, function.SemanticTextSha256,
                    parameterTypes, new("bool", 1, false, true), executedInstructions.ToArray(), condition,
                    step + 1, executedInstructions.Count);
                bool selectedTrue = !Evaluate(conditionFunction, chooseLeft, left, right).IsZero;
                blockId = selectedTrue ? trueTarget : falseTarget;
                break;
            }
            case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } returnValue }:
            {
                var resultFunction = new BehavioralScalarFunction(function.ExactSymbol, function.SemanticTextSha256,
                    parameterTypes, function.ReturnType, executedInstructions.ToArray(), returnValue,
                    step + 1, executedInstructions.Count);
                return (byte)Evaluate(resultFunction, chooseLeft, left, right);
            }
            default:
                throw new InvalidOperationException("The validated direct-return CFG has an unsupported terminator.");
        }
    }
    throw new InvalidOperationException("The validated direct-return CFG did not terminate within its block budget.");
}
byte EvaluateNestedAssignmentCfg(BehavioralScalarControlFlowFunction function, bool chooseLeft, byte left, byte right)
{
    BehavioralScalarType[] parameterTypes = function.Parameters.ToArray();
    var executedInstructions = new List<BehavioralInstruction>();
    string blockId = function.EntryBlock;
    string? predecessorId = null;
    for (int step = 0; step < function.Blocks.Count; step++)
    {
        BehavioralBasicBlock block = function.Blocks.Single(candidate => candidate.Id == blockId);
        if (predecessorId is not null)
        {
            foreach (BehavioralBlockArgument merge in function.BlockArguments.Where(argument => argument.BlockId == blockId))
            {
                if (!merge.IncomingByPredecessor.TryGetValue(predecessorId, out string? incoming))
                    throw new InvalidOperationException("Validated merge is missing its selected predecessor input.");
                executedInstructions.Add(new(merge.Id, BehavioralOpcode.Copy, [incoming], merge.Type, null,
                    new("fixture.cs", 0, 1)));
            }
        }
        executedInstructions.AddRange(block.Instructions);
        switch (block.Terminator)
        {
            case { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target }:
                predecessorId = block.Id;
                blockId = target;
                break;
            case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition,
                TrueTarget: { } trueTarget, FalseTarget: { } falseTarget }:
            {
                var conditionFunction = new BehavioralScalarFunction(function.ExactSymbol, function.SemanticTextSha256,
                    parameterTypes, new("bool", 1, false, true), executedInstructions.ToArray(), condition,
                    step + 1, executedInstructions.Count);
                bool selectedTrue = !Evaluate(conditionFunction, chooseLeft, left, right).IsZero;
                predecessorId = block.Id;
                blockId = selectedTrue ? trueTarget : falseTarget;
                break;
            }
            case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } returnValue }:
            {
                var resultFunction = new BehavioralScalarFunction(function.ExactSymbol, function.SemanticTextSha256,
                    parameterTypes, function.ReturnType, executedInstructions.ToArray(), returnValue,
                    step + 1, executedInstructions.Count);
                return (byte)Evaluate(resultFunction, chooseLeft, left, right);
            }
            default:
                throw new InvalidOperationException("Validated nested assignment CFG has an unsupported terminator.");
        }
    }
    throw new InvalidOperationException("Validated nested assignment CFG did not terminate within its block budget.");
}
byte EvaluatePureAssignmentCfg(BehavioralScalarControlFlowFunction function, object[] inputs)
{
    var executedInstructions = new List<BehavioralInstruction>();
    string blockId = function.EntryBlock;
    string? predecessorId = null;
    for (int step = 0; step < function.Blocks.Count; step++)
    {
        BehavioralBasicBlock block = function.Blocks.Single(candidate => candidate.Id == blockId);
        if (predecessorId is not null)
        {
            foreach (BehavioralBlockArgument merge in function.BlockArguments.Where(argument => argument.BlockId == blockId))
            {
                if (!merge.IncomingByPredecessor.TryGetValue(predecessorId, out string? incoming))
                    throw new InvalidOperationException("Validated generic merge is missing its selected predecessor input.");
                executedInstructions.Add(new(merge.Id, BehavioralOpcode.Copy, [incoming], merge.Type, null,
                    new("fixture.cs", 0, 1)));
            }
        }
        executedInstructions.AddRange(block.Instructions);
        switch (block.Terminator)
        {
            case { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target }:
                predecessorId = block.Id;
                blockId = target;
                break;
            case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition,
                TrueTarget: { } trueTarget, FalseTarget: { } falseTarget }:
            {
                var conditionFunction = new BehavioralScalarFunction(function.ExactSymbol, function.SemanticTextSha256,
                    function.Parameters, new("bool", 1, false, true), executedInstructions.ToArray(), condition,
                    step + 1, executedInstructions.Count);
                predecessorId = block.Id;
                blockId = !Evaluate(conditionFunction, inputs).IsZero ? trueTarget : falseTarget;
                break;
            }
            case { Kind: BehavioralTerminatorKind.Return, ReturnValue: { } returnValue }:
            {
                var resultFunction = new BehavioralScalarFunction(function.ExactSymbol, function.SemanticTextSha256,
                    function.Parameters, function.ReturnType, executedInstructions.ToArray(), returnValue,
                    step + 1, executedInstructions.Count);
                return (byte)Evaluate(resultFunction, inputs);
            }
            default:
                throw new InvalidOperationException("Validated generic assignment CFG has an unsupported terminator.");
        }
    }
    throw new InvalidOperationException("Validated generic assignment CFG did not terminate within its block budget.");
}
static bool HasEquivalentAssignmentDiamondProfile(
    BehavioralScalarControlFlowFunction legacy,
    BehavioralScalarControlFlowFunction shared,
    int expectedMergeArity,
    bool allowDeadMerges = false)
{
    static bool IsTwoArmDiamond(BehavioralScalarControlFlowFunction function, int mergeArity,
        bool permitDeadMerges)
    {
        if (function.Blocks.Count != 4 || function.BlockArguments.Count < mergeArity ||
            (!permitDeadMerges && function.BlockArguments.Count != mergeArity) ||
            function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) != 1 ||
            function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) != 2 ||
            function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) != 1)
            return false;
        BehavioralBasicBlock entry = function.Blocks.Single(block => block.Id == function.EntryBlock);
        if (entry.Terminator is not { Kind: BehavioralTerminatorKind.ConditionalBranch,
            Condition: { } condition, TrueTarget: { } trueTarget, FalseTarget: { } falseTarget } ||
            trueTarget == falseTarget ||
            !entry.Instructions.Any(instruction => instruction.Result == condition && instruction.Type.IsBoolean))
            return false;
        BehavioralBasicBlock[] arms =
        [
            function.Blocks.SingleOrDefault(block => block.Id == trueTarget)!,
            function.Blocks.SingleOrDefault(block => block.Id == falseTarget)!
        ];
        if (arms.Any(arm => arm is null || arm.Terminator is not
                { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } joinId } ||
                function.Blocks.All(block => block.Id != joinId)))
            return false;
        string[] joinTargets = arms.Select(arm => arm.Terminator.TrueTarget!).Distinct(StringComparer.Ordinal).ToArray();
        if (joinTargets.Length != 1) return false;
        BehavioralBasicBlock join = function.Blocks.Single(block => block.Id == joinTargets[0]);
        if (join.Terminator.Kind != BehavioralTerminatorKind.Return || join.Id == entry.Id || arms.Any(arm => arm.Id == join.Id))
            return false;
        string[] predecessorIds = arms.Select(arm => arm.Id).Order(StringComparer.Ordinal).ToArray();
        foreach (BehavioralBlockArgument merge in function.BlockArguments)
        {
            if (merge.BlockId != join.Id || merge.IncomingByPredecessor.Count != 2 ||
                !merge.IncomingByPredecessor.Keys.Order(StringComparer.Ordinal)
                    .SequenceEqual(predecessorIds, StringComparer.Ordinal))
                return false;
        }
        string? returnValue = join.Terminator.ReturnValue;
        if (returnValue is null) return false;
        bool IsConsumed(string value) => value == returnValue || join.Instructions.Any(instruction =>
            instruction.Operands.Contains(value, StringComparer.Ordinal));
        int consumedMergeCount = function.BlockArguments.Count(merge => IsConsumed(merge.Id));
        return permitDeadMerges ? consumedMergeCount == mergeArity : consumedMergeCount == function.BlockArguments.Count;
    }

    static string[] ConsumedMergeTypes(BehavioralScalarControlFlowFunction function) =>
        function.BlockArguments.Where(argument =>
        {
            BehavioralBasicBlock target = function.Blocks.Single(block => block.Id == argument.BlockId);
            return target.Terminator.ReturnValue == argument.Id || target.Instructions.Any(instruction =>
                instruction.Operands.Contains(argument.Id, StringComparer.Ordinal));
        }).Select(argument => argument.Type.ClrType).Order(StringComparer.Ordinal).ToArray();

    return legacy.ExactSymbol == shared.ExactSymbol &&
        legacy.SemanticTextSha256 == shared.SemanticTextSha256 &&
        legacy.Parameters.SequenceEqual(shared.Parameters) && legacy.ReturnType == shared.ReturnType &&
        ConsumedMergeTypes(legacy).SequenceEqual(ConsumedMergeTypes(shared), StringComparer.Ordinal) &&
        ConsumedMergeTypes(legacy).Length == expectedMergeArity &&
        IsTwoArmDiamond(legacy, expectedMergeArity, permitDeadMerges: false) &&
        IsTwoArmDiamond(shared, expectedMergeArity, permitDeadMerges: allowDeadMerges) &&
        new BehavioralScalarIrValidator().Validate(legacy, out _) &&
        new BehavioralScalarIrValidator().Validate(shared, out _);
}

static bool HasNestedThreeLeafAssignmentGraph(BehavioralScalarControlFlowFunction function)
{
    if (function.Blocks.Count != 6 ||
        function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch) != 2 ||
        function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Branch) != 3 ||
        function.Blocks.Count(block => block.Terminator.Kind == BehavioralTerminatorKind.Return) != 1 ||
        function.BlockArguments.Count != 1)
        return false;

    var blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
    BehavioralBasicBlock[] returns = function.Blocks
        .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.Return).ToArray();
    if (returns.Length != 1) return false;
    BehavioralBasicBlock returnBlock = returns[0];
    BehavioralBlockArgument merge = function.BlockArguments[0];
    if (merge.BlockId != returnBlock.Id || returnBlock.Terminator.ReturnValue != merge.Id ||
        merge.IncomingByPredecessor.Count != 3)
        return false;

    BehavioralBasicBlock[] branchPredecessors = function.Blocks
        .Where(block => block.Terminator is { Kind: BehavioralTerminatorKind.Branch, TrueTarget: { } target } &&
            target == returnBlock.Id).ToArray();
    string[] mergePredecessors = merge.IncomingByPredecessor.Keys.Order(StringComparer.Ordinal).ToArray();
    if (branchPredecessors.Length != 3 ||
        !branchPredecessors.Select(block => block.Id).Order(StringComparer.Ordinal)
            .SequenceEqual(mergePredecessors, StringComparer.Ordinal))
        return false;

    if (!blocks.TryGetValue(function.EntryBlock, out BehavioralBasicBlock? root) ||
        root.Terminator is not { Kind: BehavioralTerminatorKind.ConditionalBranch,
            TrueTarget: { } rootTrue, FalseTarget: { } rootFalse } || rootTrue == rootFalse ||
        !blocks.TryGetValue(rootTrue, out BehavioralBasicBlock? trueChild) ||
        !blocks.TryGetValue(rootFalse, out BehavioralBasicBlock? falseChild))
        return false;
    BehavioralBasicBlock[] nestedCandidates = new[] { trueChild, falseChild }
        .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
    if (nestedCandidates.Length != 1) return false;
    BehavioralBasicBlock nested = nestedCandidates[0];
    BehavioralBasicBlock directLeaf = ReferenceEquals(nested, trueChild) ? falseChild : trueChild;
    if (directLeaf.Terminator is not { Kind: BehavioralTerminatorKind.Branch, TrueTarget: var directTarget } ||
        directTarget != returnBlock.Id ||
        nested.Terminator is not { Kind: BehavioralTerminatorKind.ConditionalBranch,
            TrueTarget: { } nestedTrue, FalseTarget: { } nestedFalse } || nestedTrue == nestedFalse ||
        !blocks.TryGetValue(nestedTrue, out BehavioralBasicBlock? nestedTrueLeaf) ||
        !blocks.TryGetValue(nestedFalse, out BehavioralBasicBlock? nestedFalseLeaf) ||
        nestedTrueLeaf.Terminator is not { Kind: BehavioralTerminatorKind.Branch, TrueTarget: var nestedTrueTarget } ||
        nestedTrueTarget != returnBlock.Id ||
        nestedFalseLeaf.Terminator is not { Kind: BehavioralTerminatorKind.Branch, TrueTarget: var nestedFalseTarget } ||
        nestedFalseTarget != returnBlock.Id)
        return false;
    return new[] { directLeaf.Id, nestedTrueLeaf.Id, nestedFalseLeaf.Id }.Distinct(StringComparer.Ordinal).Count() == 3 &&
        mergePredecessors.SequenceEqual(new[] { directLeaf.Id, nestedTrueLeaf.Id, nestedFalseLeaf.Id }
            .Order(StringComparer.Ordinal), StringComparer.Ordinal);
}
int cfgOracleCases = 0;
int directCfgOracleCases = 0;
int shortCircuitOracleCases = 0;
int nestedDagOracleCases = 0;
int nestedAssignmentOracleCases = 0;
int nestedAssignmentReorderedOracleCases = 0;
int twoLocalJoinOracleCases = 0;
for (int choose = 0; choose <= 1; choose++)
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
{
    bool predicate = choose != 0;
    sbyte first = (sbyte)left, second = (sbyte)right;
    int expected = (int)twoLocalJoinOracle.Invoke(null, [predicate, first, second])!;
    int modeled = EvaluateTwoLocalJoinCfg(twoLocalJoinResult.Function!, predicate, first, second);
    int sharedModeled = unchecked((int)(uint)twoLocalJoinSharedFast(
        [predicate ? 1UL : 0UL, unchecked((byte)first), unchecked((byte)second)]));
    int reorderedExpected = (int)twoLocalReorderedOracle.Invoke(null, [predicate, first, second])!;
    int reorderedModeled = EvaluateTwoLocalJoinCfg(twoLocalReorderedResult.Function!, predicate, first, second);
    int reorderedSharedModeled = unchecked((int)(uint)twoLocalReorderedSharedFast(
        [predicate ? 1UL : 0UL, unchecked((byte)first), unchecked((byte)second)]));
    int reassignedExpected = (int)twoLocalReassignedOracle.Invoke(null, [predicate, first, second])!;
    int reassignedModeled = EvaluateTwoLocalJoinCfg(twoLocalReassignedResult.Function!, predicate, first, second);
    int reassignedSharedModeled = unchecked((int)(uint)twoLocalReassignedSharedFast(
        [predicate ? 1UL : 0UL, unchecked((byte)first), unchecked((byte)second)]));
    int ssaVersionExpected = (int)twoLocalSsaVersionOracle.Invoke(null, [predicate, first, second])!;
    int ssaVersionModeled = EvaluateTwoLocalJoinCfg(twoLocalSsaVersionResult.Function!, predicate, first, second);
    int ssaVersionSharedModeled = unchecked((int)(uint)twoLocalSsaVersionSharedFast(
        [predicate ? 1UL : 0UL, unchecked((byte)first), unchecked((byte)second)]));
    Require(modeled == expected && sharedModeled == expected && sharedModeled == modeled &&
        reorderedExpected == expected && reorderedModeled == reorderedExpected &&
        reorderedSharedModeled == reorderedExpected && reorderedSharedModeled == reorderedModeled &&
        reassignedExpected == expected && reassignedModeled == reassignedExpected &&
        reassignedSharedModeled == reassignedExpected && reassignedSharedModeled == reassignedModeled &&
        ssaVersionExpected == ssaVersionModeled && ssaVersionSharedModeled == ssaVersionExpected &&
        ssaVersionSharedModeled == ssaVersionModeled,
        "Legacy Build, shared CFG, and independent C# oracles must agree for direct, reordered, sequential-reassignment, and previous-SSA-version diamonds over all bool × sbyte × sbyte inputs.");
    twoLocalJoinOracleCases++;
}
for (int choose = 0; choose <= 1; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    byte expected = (byte)branchJoinOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte modeled = EvaluateCfg(cfg, choose != 0, (byte)left, (byte)right);
    byte sharedModeled = EvaluatePureAssignmentCfg(sourceCfgSharedPairResult.Function!,
        [choose != 0, (byte)left, (byte)right]);
    byte reorderedExpected = (byte)reorderedOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte reorderedModeled = EvaluateCfg(reorderedCfgResult.Function!, choose != 0, (byte)left, (byte)right);
    byte reorderedSharedModeled = EvaluatePureAssignmentCfg(reorderedSharedCfgResult.Function!,
        [choose != 0, (byte)left, (byte)right]);
    byte directExpected = (byte)directBranchOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte directModeled = EvaluateDirectCfg(directBranchResult.Function!, choose != 0, (byte)left, (byte)right);
    byte genericDirectModeled = EvaluateDirectCfg(genericDirectBranchResult.Function!, choose != 0, (byte)left, (byte)right);
    byte directReorderedExpected = (byte)directReorderedOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte directReorderedModeled = EvaluateDirectCfg(directReorderedResult.Function!, choose != 0, (byte)left, (byte)right);
    byte genericDirectReorderedModeled = EvaluateDirectCfg(genericDirectReorderedResult.Function!, choose != 0, (byte)left, (byte)right);
    Require(modeled == expected && sharedModeled == expected && sharedModeled == modeled &&
            reorderedExpected == expected && reorderedModeled == reorderedExpected &&
            reorderedSharedModeled == reorderedExpected && reorderedSharedModeled == reorderedModeled,
        "Legacy Build, shared CFG, and independent C# oracles must agree for both equivalent one-local source forms over all bool × byte × byte inputs.");
    Require(directModeled == directExpected && genericDirectModeled == directExpected &&
        directReorderedModeled == directReorderedExpected && genericDirectReorderedModeled == directReorderedExpected &&
        directExpected == directReorderedExpected,
        "Shared and specialized direct-return CFGs, original and inverted, must agree with independent C# oracles for all bool × byte × byte inputs.");
    byte andExpected = (byte)shortCircuitAndOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte andModeled = EvaluateDirectCfg(shortCircuitAndResult.Function!, choose != 0, (byte)left, (byte)right);
    byte genericAndModeled = EvaluateDirectCfg(genericShortCircuitAndResult.Function!, choose != 0, (byte)left, (byte)right);
    byte orExpected = (byte)shortCircuitOrOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte orModeled = EvaluateDirectCfg(shortCircuitOrResult.Function!, choose != 0, (byte)left, (byte)right);
    byte genericOrModeled = EvaluateDirectCfg(genericShortCircuitOrResult.Function!, choose != 0, (byte)left, (byte)right);
    Require(andModeled == andExpected && genericAndModeled == andExpected && orModeled == orExpected &&
        genericOrModeled == orExpected && andExpected == orExpected,
        "Shared and specialized short-circuit AND/OR CFGs must agree with independent C# oracles and each other for every bool × byte × byte input.");
    byte nestedExpected = (byte)nestedDagOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte nestedModeled = EvaluateDirectCfg(nestedDagResult.Function!, choose != 0, (byte)left, (byte)right);
    byte genericNestedModeled = EvaluateDirectCfg(genericNestedDagResult.Function!, choose != 0, (byte)left, (byte)right);
    Require(nestedModeled == nestedExpected && genericNestedModeled == nestedExpected,
        $"Shared/specialized nested three-leaf branch DAG mismatch for ({choose != 0}, {left}, {right}): specialized={nestedModeled}, shared={genericNestedModeled}, C#={nestedExpected}.");
    byte assignedExpected = (byte)nestedAssignmentOracle.Invoke(null, [choose != 0, (byte)left, (byte)right])!;
    byte assignedModeled = EvaluateNestedAssignmentCfg(nestedAssignmentResult.Function!, choose != 0,
        (byte)left, (byte)right);
    byte assignedSharedModeled = EvaluatePureAssignmentCfg(sharedNestedAssignmentPairResult.Function!,
        [choose != 0, (byte)left, (byte)right]);
    byte assignedReorderedExpected = (byte)nestedAssignmentReorderedOracle.Invoke(null,
        [choose != 0, (byte)left, (byte)right])!;
    byte assignedReorderedModeled = EvaluateNestedAssignmentCfg(nestedAssignmentReorderedResult.Function!,
        choose != 0, (byte)left, (byte)right);
    byte assignedReorderedSharedModeled = EvaluatePureAssignmentCfg(
        sharedNestedAssignmentReorderedResult.Function!, [choose != 0, (byte)left, (byte)right]);
    Require(assignedModeled == assignedExpected && assignedSharedModeled == assignedExpected &&
            assignedReorderedExpected == assignedExpected && assignedReorderedModeled == assignedReorderedExpected &&
            assignedReorderedSharedModeled == assignedReorderedExpected,
        $"Nested assignment-join mismatch for ({choose != 0}, {left}, {right}): BIR={assignedModeled}, C#={assignedExpected}.");
    cfgOracleCases++;
    directCfgOracleCases++;
    shortCircuitOracleCases++;
    nestedDagOracleCases++;
    nestedAssignmentOracleCases++;
    nestedAssignmentReorderedOracleCases++;
}
Require(cfgOracleCases == 131_072, $"The CFG oracle matrix must cover every bool × byte × byte input; found {cfgOracleCases}.");
Require(directCfgOracleCases == 131_072,
    $"The direct-return CFG oracle matrix must cover every bool × byte × byte input; found {directCfgOracleCases}.");
Require(shortCircuitOracleCases == 131_072,
    $"The short-circuit CFG oracle matrix must cover every bool × byte × byte input; found {shortCircuitOracleCases}.");
Require(nestedDagOracleCases == 131_072,
    $"The nested DAG oracle matrix must cover every bool × byte × byte input; found {nestedDagOracleCases}.");
Require(nestedAssignmentOracleCases == 131_072,
    $"The nested assignment-join oracle matrix must cover every bool × byte × byte input; found {nestedAssignmentOracleCases}.");
Require(nestedAssignmentReorderedOracleCases == 131_072,
    $"The reordered nested assignment-join oracle matrix must cover every bool × byte × byte input; found {nestedAssignmentReorderedOracleCases}.");
string nestedPredicateMutation = DirectBranchNestedDag.Replace("left > right", "left >= right", StringComparison.Ordinal);
var nestedPredicateMutationCompilation = Compile(nestedPredicateMutation);
var nestedPredicateMutationSymbol = ExactMethod(nestedPredicateMutationCompilation, "ChooseNested", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nestedPredicateMutationResult = directBranchBuilder.BuildDirectBranchReturns(nestedPredicateMutationCompilation,
    nestedPredicateMutationSymbol);
Require(nestedPredicateMutationResult.Accepted &&
        EvaluateDirectCfg(nestedPredicateMutationResult.Function!, false, 9, 9) !=
        (byte)nestedDagOracle.Invoke(null, [false, (byte)9, (byte)9])!,
    "Changing a nested DAG predicate must alter an equality-boundary result.");
string nestedLeafMutation = DirectBranchNestedDag.Replace("right ^ 0x55", "right ^ 0x54", StringComparison.Ordinal);
var nestedLeafMutationCompilation = Compile(nestedLeafMutation);
var nestedLeafMutationSymbol = ExactMethod(nestedLeafMutationCompilation, "ChooseNested", SpecialType.System_Byte,
    SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte);
var nestedLeafMutationResult = directBranchBuilder.BuildDirectBranchReturns(nestedLeafMutationCompilation,
    nestedLeafMutationSymbol);
Require(nestedLeafMutationResult.Accepted &&
        EvaluateDirectCfg(nestedLeafMutationResult.Function!, false, 10, 9) !=
        (byte)nestedDagOracle.Invoke(null, [false, (byte)10, (byte)9])!,
    "Changing a selected nested DAG return leaf must alter its result.");
var nestedAssignmentFunction = nestedAssignmentResult.Function!;
var nestedAssignmentValidator = new BehavioralScalarIrValidator();
var nestedAssignmentBlocks = nestedAssignmentFunction.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
BehavioralBasicBlock nestedAssignmentRoot = nestedAssignmentBlocks[nestedAssignmentFunction.EntryBlock];
string nestedAssignmentRootTrue = nestedAssignmentRoot.Terminator.TrueTarget!;
string nestedAssignmentRootFalse = nestedAssignmentRoot.Terminator.FalseTarget!;
BehavioralBasicBlock[] nestedAssignmentNestedCandidates = [nestedAssignmentBlocks[nestedAssignmentRootTrue], nestedAssignmentBlocks[nestedAssignmentRootFalse]];
BehavioralBasicBlock nestedAssignmentCondition = nestedAssignmentNestedCandidates.Single(block =>
    block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch);
string nestedAssignmentDirectLeaf = nestedAssignmentCondition.Id == nestedAssignmentRootTrue
    ? nestedAssignmentRootFalse : nestedAssignmentRootTrue;
string nestedAssignmentInnerTrueLeaf = nestedAssignmentCondition.Terminator.TrueTarget!;
string nestedAssignmentInnerFalseLeaf = nestedAssignmentCondition.Terminator.FalseTarget!;
var swappedNestedAssignmentEdges = nestedAssignmentFunction with { Blocks = [.. nestedAssignmentFunction.Blocks.Select(block =>
    block.Id == nestedAssignmentCondition.Id
        ? block with { Terminator = block.Terminator with
            { TrueTarget = nestedAssignmentCondition.Terminator.FalseTarget, FalseTarget = nestedAssignmentCondition.Terminator.TrueTarget } }
        : block)] };
Require(nestedAssignmentValidator.Validate(swappedNestedAssignmentEdges, out _) &&
        EvaluateNestedAssignmentCfg(swappedNestedAssignmentEdges, false, 9, 2) !=
        (byte)nestedAssignmentOracle.Invoke(null, [false, (byte)9, (byte)2])!,
    "Swapping a nested condition's true/false CFG edges must remain structurally valid but change the oracle result.");
BehavioralBlockArgument nestedMerge = nestedAssignmentFunction.BlockArguments.Single();
var nestedInputs = new Dictionary<string, string>(nestedMerge.IncomingByPredecessor, StringComparer.Ordinal);
string leftArgument = nestedAssignmentRoot.Instructions
    .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 1).Result;
nestedInputs[nestedAssignmentDirectLeaf] = leftArgument;
var mutatedNestedMergeInput = nestedAssignmentFunction with
    { BlockArguments = [nestedMerge with { IncomingByPredecessor = nestedInputs }] };
Require(nestedAssignmentValidator.Validate(mutatedNestedMergeInput, out _) &&
        EvaluateNestedAssignmentCfg(mutatedNestedMergeInput, true, 3, 7) !=
        (byte)nestedAssignmentOracle.Invoke(null, [true, (byte)3, (byte)7])!,
    "A same-typed dominating SSA incoming-value mutation must remain structurally valid but change the oracle result.");
var staleNestedInputs = new Dictionary<string, string>(nestedMerge.IncomingByPredecessor, StringComparer.Ordinal)
    { [nestedAssignmentDirectLeaf] = nestedMerge.IncomingByPredecessor[nestedAssignmentInnerTrueLeaf] };
Require(!nestedAssignmentValidator.Validate(nestedAssignmentFunction with
        { BlockArguments = [nestedMerge with { IncomingByPredecessor = staleNestedInputs }] }, out _),
    "A join must refuse an SSA incoming value defined only on a sibling branch.");
var missingNestedInput = new Dictionary<string, string>(nestedMerge.IncomingByPredecessor, StringComparer.Ordinal);
missingNestedInput.Remove(nestedAssignmentInnerFalseLeaf);
Require(!nestedAssignmentValidator.Validate(nestedAssignmentFunction with
        { BlockArguments = [nestedMerge with { IncomingByPredecessor = missingNestedInput }] }, out _),
    "A nested join must refuse a missing predecessor input.");
string nestedAssignmentComparisonMutation = NestedAssignmentJoinReordered.Replace("left <= right", "left < right", StringComparison.Ordinal);
var nestedAssignmentComparisonMutationCompilation = Compile(nestedAssignmentComparisonMutation);
var nestedAssignmentComparisonMutationResult = nestedAssignmentBuilder.BuildNestedAssignmentJoin(
    nestedAssignmentComparisonMutationCompilation,
    ExactMethod(nestedAssignmentComparisonMutationCompilation, "ChooseAssignedReordered", SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte));
Require(nestedAssignmentComparisonMutationResult.Accepted &&
        EvaluateNestedAssignmentCfg(nestedAssignmentComparisonMutationResult.Function!, false, 9, 9) !=
        (byte)nestedAssignmentOracle.Invoke(null, [false, (byte)9, (byte)9])!,
    "The reordered inner comparison must be checked at the equality boundary.");
string nestedAssignmentOuterPolarityMutation = NestedAssignmentJoinReordered.Replace(
    "if (!chooseLeft)", "if (chooseLeft)", StringComparison.Ordinal);
var nestedAssignmentOuterPolarityCompilation = Compile(nestedAssignmentOuterPolarityMutation);
var nestedAssignmentOuterPolarityResult = nestedAssignmentBuilder.BuildNestedAssignmentJoin(
    nestedAssignmentOuterPolarityCompilation,
    ExactMethod(nestedAssignmentOuterPolarityCompilation, "ChooseAssignedReordered", SpecialType.System_Byte,
        SpecialType.System_Boolean, SpecialType.System_Byte, SpecialType.System_Byte));
Require(nestedAssignmentOuterPolarityResult.Accepted &&
        EvaluateNestedAssignmentCfg(nestedAssignmentOuterPolarityResult.Function!, true, 9, 9) !=
        (byte)nestedAssignmentOracle.Invoke(null, [true, (byte)9, (byte)9])!,
    "An outer-condition polarity mutation must change the boundary result.");
var swappedMerge = mutationCfg with { BlockArguments = [mutationCfg.BlockArguments[0] with
    { IncomingByPredecessor = new Dictionary<string, string> { ["true"] = "r", ["false"] = "l" } }] };
Require(cfgValidator.Validate(swappedMerge, out _) &&
    EvaluateCfg(swappedMerge, true, 7, 9) != (byte)branchOracle.Invoke(null, [true, (byte)7, (byte)9])!,
    "Branch-value swap must be observable against the compiled C# oracle.");
var directFunction = directBranchResult.Function!;
BehavioralBasicBlock[] directReturnBlocks = directFunction.Blocks
    .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.Return).ToArray();
var swappedDirectReturns = directFunction with { Blocks = [.. directFunction.Blocks.Select(block =>
    block == directReturnBlocks[0]
        ? block with { Terminator = block.Terminator with { ReturnValue = directReturnBlocks[1].Terminator.ReturnValue } }
        : block == directReturnBlocks[1]
            ? block with { Terminator = block.Terminator with { ReturnValue = directReturnBlocks[0].Terminator.ReturnValue } }
            : block)] };
Require(cfgValidator.Validate(swappedDirectReturns, out _) &&
    EvaluateDirectCfg(swappedDirectReturns, true, 7, 9) != (byte)directBranchOracle.Invoke(null, [true, (byte)7, (byte)9])!,
    "A direct-return value swap must be observable against the compiled C# oracle.");
BehavioralBasicBlock directCondition = directFunction.Blocks.Single(block =>
    block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch);
var swappedDirectEdges = directFunction with { Blocks = [.. directFunction.Blocks.Select(block =>
    block.Id == directCondition.Id
        ? block with { Terminator = block.Terminator with { TrueTarget = "missing" } }
        : block)] };
Require(!cfgValidator.Validate(swappedDirectEdges, out _), "A direct-return edge to a missing block must fail validation.");
BehavioralBasicBlock directTrueReturn = directReturnBlocks[0];
var directCycle = directFunction with { Blocks = [.. directFunction.Blocks.Select(block =>
    block.Id == directTrueReturn.Id
        ? block with { Terminator = new(BehavioralTerminatorKind.Branch, null, directFunction.EntryBlock, null, null) }
        : block)] };
Require(!cfgValidator.Validate(directCycle, out _), "A direct-return cycle must fail validation.");
var directUnreachable = directFunction with { Blocks = [.. directFunction.Blocks,
    new BehavioralBasicBlock("orphan", [], new(BehavioralTerminatorKind.Return, null, null, null, "l"))] };
Require(!cfgValidator.Validate(directUnreachable, out _), "An unreachable direct-return block must fail validation.");
Require(!cfgValidator.Validate(directFunction with { Blocks = [.. directFunction.Blocks.Select(block =>
        block.Id == directReturnBlocks[0].Id
            ? block with { Terminator = block.Terminator with { ReturnValue = "missing" } }
            : block)] }, out _),
    "A direct-return SSA use from outside its path must fail validation.");
Require(!cfgValidator.Validate(directFunction with { Blocks = [directFunction.Blocks[0],
        directFunction.Blocks[1] with { Id = directFunction.Blocks[0].Id }, .. directFunction.Blocks.Skip(2)] }, out _),
    "A duplicate direct-return block identity must fail validation without throwing.");
Require(!cfgValidator.Validate(cfg with { Blocks = [cfg.Blocks[0] with
        { Terminator = cfg.Blocks[0].Terminator with { TrueTarget = "false" } }, .. cfg.Blocks.Skip(1)] }, out _),
    "CFG edge mutation must refuse.");
Require(!cfgValidator.Validate(cfg with { BlockArguments = [cfg.BlockArguments[0] with
        { IncomingByPredecessor = new Dictionary<string, string> { ["true"] = "l" } }] }, out _),
    "Missing predecessor merge edge must refuse.");
Require(!cfgValidator.Validate(cfg with { BlockArguments = [cfg.BlockArguments[0] with
        { Type = new("ushort", 16, false, false) }] }, out _), "Merge type mutation must refuse.");
Require(!cfgValidator.Validate(cfg with { ExactSymbol = "" }, out _), "CFG must reject a missing exact symbol identity.");
Require(!cfgValidator.Validate(cfg with { SemanticTextSha256 = new string('g', 64) }, out _), "CFG must reject a malformed semantic-text digest.");
var mergeIdentityCollision = cfg with
{
    Blocks = cfg.Blocks.Select(block => block.Id == "join"
        ? block with { Terminator = block.Terminator with { ReturnValue = cfg.Blocks[0].Instructions[1].Result } } : block).ToArray(),
    BlockArguments = [cfg.BlockArguments[0] with { Id = cfg.Blocks[0].Instructions[1].Result }]
};
Require(!cfgValidator.Validate(mergeIdentityCollision, out _), "A merge identity must not collide with an existing SSA value.");
var extraBranchPayload = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "true"
    ? block with { Terminator = block.Terminator with { Condition = "c" } } : block).ToArray() };
Require(!cfgValidator.Validate(extraBranchPayload, out _), "Branch terminators must reject unrelated condition payloads.");
var negativeArgumentOrdinal = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0] with { ArgumentOrdinal = -1 }, .. block.Instructions.Skip(1)] } : block).ToArray() };
Require(!cfgValidator.Validate(negativeArgumentOrdinal, out _), "CFG arguments must reject negative signature ordinals.");
var outOfRangeArgumentOrdinal = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0] with { ArgumentOrdinal = 3 }, .. block.Instructions.Skip(1)] } : block).ToArray() };
Require(!cfgValidator.Validate(outOfRangeArgumentOrdinal, out _), "CFG arguments must reject ordinals outside the function signature.");
var duplicateArgumentOrdinal = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0], block.Instructions[1] with { ArgumentOrdinal = 0 }, .. block.Instructions.Skip(2)] } : block).ToArray() };
Require(!cfgValidator.Validate(duplicateArgumentOrdinal, out _), "CFG arguments must reject duplicate signature ordinals.");
var argumentTypeMismatch = cfg with { Blocks = cfg.Blocks.Select(block => block.Id == "entry"
    ? block with { Instructions = [block.Instructions[0] with { Type = byteType }, .. block.Instructions.Skip(1)] } : block).ToArray() };
Require(!cfgValidator.Validate(argumentTypeMismatch, out _), "CFG argument types must match their declared signature slots.");
var nonEntryArgument = cfg with { Blocks = cfg.Blocks.Select(block => block.Id switch
{
    "entry" => block with { Instructions = block.Instructions.Take(block.Instructions.Count - 1).ToArray() },
    "true" => block with { Instructions = [cfg.Blocks[0].Instructions[cfg.Blocks[0].Instructions.Count - 1], .. block.Instructions] },
    _ => block
}).ToArray() };
Require(!cfgValidator.Validate(nonEntryArgument, out _), "CFG arguments must be defined in the entry block.");
Console.WriteLine($"BIR-CFG source-lowering PASS: fixed-diamond Build wrapper/shared API pairs for 2 one-local shapes and four two-local forms × {twoLocalJoinOracleCases} bool × sbyte × sbyte vectors; eight-merge wrapper oracle {mergeArity8OracleCases}; nine-merge wrapper refusal with shared-path oracle {mergeArity9OracleCases}; same-incoming prune oracle 131072; stale-SSA operand mutation detected; shared and specialized direct-return CFGs for 2 equivalent shapes × {directCfgOracleCases} bool × byte × byte inputs; shared and specialized short-circuit AND/OR preserve separate predicates across {shortCircuitOracleCases} exhaustive inputs; shared nested branch/assignment joins covered {nestedDagOracleCases}/{nestedAssignmentOracleCases}/{nestedAssignmentReorderedOracleCases} vectors with predicate, leaf, equality, polarity, edge, merge-input, stale-SSA gates; structural mutations, missing/duplicate joins, call/fault/checked/loop refusals, budget and cancellation checked. Old legacy-vs-shared implementation parity is preserved in the pre-migration receipt, not inferred from these wrapper calls.");
Console.WriteLine($"BIR-CFG-SOURCE-SHA256 assignment-join {SourceSha256(BranchJoin)} reordered-join {SourceSha256(BranchJoinReordered)} two-local-join {SourceSha256(TwoLocalBranchJoin)} reordered-two-local-join {SourceSha256(TwoLocalBranchJoinReordered)} two-local-negative {SourceSha256(TwoLocalBranchJoinUnsupported)} direct-return {SourceSha256(Branch)} reordered-direct-return {SourceSha256(BranchReturnReordered)} nested-dag {SourceSha256(DirectBranchNestedDag)} nested-assignment {SourceSha256(NestedAssignmentJoin)} reordered-nested-assignment {SourceSha256(NestedAssignmentJoinReordered)} direct-refusal {SourceSha256(DirectBranchUnsupported)} refusal-corpus {SourceSha256(BranchUnsupported)}");
var conditionalCompilation = Compile(Conditional);
var select = builder.Build(conditionalCompilation, Method(conditionalCompilation, "Select"));
Require(select.Accepted && select.Function!.Instructions.Single(i => i.Opcode == BehavioralOpcode.Select) is
    { Operands.Count: 3, Type.Width: 32 } selectInstruction &&
    select.Function.Instructions.Single(i => i.Result == selectInstruction.Operands[0]).Type is { IsBoolean: true, Width: 1 },
    "Boolean conditional expression must lower to a typed select.");
var nested = builder.Build(conditionalCompilation, Method(conditionalCompilation, "Nested"));
Require(nested.Accepted && nested.Function!.Instructions.Any(i => i.Opcode == BehavioralOpcode.Add) &&
    nested.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.Select),
    "Nested expression branches must be fully represented before select.");
var effectfulConditionalCompilation = Compile(ConditionalWithUnselectedEffects);
Require(!builder.Build(effectfulConditionalCompilation, Method(effectfulConditionalCompilation, "CallInUnselectedArm")).Accepted,
    "A call must refuse the conditional even when its branch is unselected.");
Require(!builder.Build(effectfulConditionalCompilation, Method(effectfulConditionalCompilation, "FaultInUnselectedArm")).Accepted,
    "Potential division-by-zero must refuse the conditional even when its branch is unselected.");
bool cancelled = false;
try { _ = builder.Build(addCompilation, Method(addCompilation, "Less"), new CancellationToken(true)); }
catch (OperationCanceledException) { cancelled = true; }
Require(cancelled, "Pre-cancelled work must stop promptly.");
var checkedCompilation = Compile(Checked);
Require(!builder.Build(checkedCompilation, Method(checkedCompilation, "Add")).Accepted, "Checked arithmetic must refuse.");
var overloadedCompilation = Compile(Overloaded);
Require(!builder.Build(overloadedCompilation, Method(overloadedCompilation, "Add")).Accepted, "Non-scalar overloaded method must refuse.");
Require(!new RoslynBehavioralScalarBuilder(maxInstructions: 2).Build(addCompilation, Method(addCompilation, "Add")).Accepted,
    "Instruction budget must be enforced.");

var conversionCompilation = Compile(IntegralConversions);
Require(!conversionCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
    "Integral conversion oracle fixture must compile.");
var conversionCases = new (string Name, object[] Inputs, Func<object, object> Oracle, BehavioralConversionKind Kind)[]
{
    ("LowByte", new object[] { (ushort)0, (ushort)255, (ushort)256, ushort.MaxValue }, x => unchecked((byte)(ushort)x), BehavioralConversionKind.Truncate),
    ("LowSignedByte", new object[] { int.MinValue, -1, 0, 255, 256, int.MaxValue }, x => unchecked((byte)(int)x), BehavioralConversionKind.Truncate),
    ("ZeroExtend", new object[] { (byte)0, (byte)127, byte.MaxValue }, x => (uint)(byte)x, BehavioralConversionKind.ZeroExtend),
    ("CharZeroExtend", new object[] { char.MinValue, (char)0x7fff, (char)0x8000, char.MaxValue }, x => (uint)(char)x, BehavioralConversionKind.ZeroExtend),
    ("SignExtend", new object[] { sbyte.MinValue, (sbyte)-1, (sbyte)0, sbyte.MaxValue }, x => (int)(sbyte)x, BehavioralConversionKind.SignExtend),
    ("SignedToUnsigned", new object[] { sbyte.MinValue, (sbyte)-1, (sbyte)0, sbyte.MaxValue }, x => unchecked((ushort)(sbyte)x), BehavioralConversionKind.SignExtend),
    ("UnsignedToSignedWider", new object[] { 0u, 0x7fffffffu, 0x80000000u, uint.MaxValue }, x => (long)(uint)x, BehavioralConversionKind.ZeroExtend),
    ("Reinterpret", new object[] { int.MinValue, -1, 0, int.MaxValue }, x => unchecked((uint)(int)x), BehavioralConversionKind.Reinterpret)
};
foreach (var testCase in conversionCases)
{
    var result = builder.Build(conversionCompilation, Method(conversionCompilation, testCase.Name));
    Require(result.Accepted, $"Built-in conversion {testCase.Name} must form BIR: {result.RefusalCode} {result.RefusalReason}.");
    BehavioralScalarFunction function = result.Function!;
    BehavioralInstruction conversion = function.Instructions.Single(i => i.Opcode == BehavioralOpcode.Convert);
    Require(conversion.ConversionKind == testCase.Kind, $"{testCase.Name} must encode {testCase.Kind}.");
    foreach (object input in testCase.Inputs)
        Require(EvaluateConversion(function, input) == RuntimeBits(testCase.Oracle(input), function.ReturnType.Width),
            $"{testCase.Name} must match the independent C# oracle at input {input}.");
    var mutatedInstructions = function.Instructions.Select(i => i.Opcode == BehavioralOpcode.Convert
        ? i with { ConversionKind = i.ConversionKind == BehavioralConversionKind.SignExtend
            ? BehavioralConversionKind.ZeroExtend : BehavioralConversionKind.SignExtend }
        : i).ToArray();
    Require(!new BehavioralScalarIrValidator().Validate(mutatedInstructions, function.ReturnType,
        function.ReturnValue, out _), $"A conversion-kind mutation must refuse for {testCase.Name}.");
}
Require(!builder.Build(conversionCompilation, Method(conversionCompilation, "CheckedNarrow")).Accepted,
    "Checked narrowing conversions must remain outside the experiment profile.");

var sourceShapeSources = new (string Name, string Source, string Sha256)[]
{
    ("ShapeOne", ShapeExpression, "00c0bf137c59b7ff3d22836d83d19fccabcad44e9b8c4b49af92f3f9fd4226d1"),
    ("Pick", ShapeParenthesizedLocals, "1dd96080e6e1b9547c92a3ce2962bd99266552c20adbdcd9eb22f92676efbc60"),
    ("Select", ShapeReassignmentAndOverload, "87e4390b1ede58dc30881c95a6dc0d381826aaec72ade6907919d87e7714ee2f")
};
foreach ((string name, string source, string sha256) in sourceShapeSources)
{
    string actualSha256 = SourceSha256(source);
    Require(StringComparer.Ordinal.Equals(actualSha256, sha256),
        $"Exact source-shape bytes changed for {name}: expected {sha256}, got {actualSha256}.");
    Console.WriteLine($"SOURCE-SHAPE-SHA256 {name} {actualSha256}");
}

var sourceShapes = sourceShapeSources.Select(shape => (shape.Name, Compilation: Compile(shape.Source))).ToArray();
var shapeResults = new List<(string Name, BehavioralScalarFunction Function, MethodInfo Oracle)>();
foreach ((string name, CSharpCompilation compilation) in sourceShapes)
{
    Require(!compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
        $"Equivalent source shape {name} must compile.");
    IMethodSymbol symbol = ExactMethod(compilation, name, SpecialType.System_Int32,
        SpecialType.System_Int32, SpecialType.System_Int32);
    Require(symbol.Parameters.Select(parameter => parameter.Type.SpecialType)
        .SequenceEqual(new[] { SpecialType.System_Int32, SpecialType.System_Int32 }),
        $"Owned overload for {name} must use the exact int32 signature.");
    BehavioralIrResult result = builder.Build(compilation, symbol);
    Require(result.Accepted && result.Function is { BlockCount: 1, ReturnType: { Width: 32, IsSigned: true } },
        $"Equivalent source shape {name} must produce bounded signed scalar BIR: {result.RefusalCode} {result.RefusalReason}.");
    Require(result.Function!.ExactSymbol == symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
        $"The BIR owner identity for renamed/overloaded shape {name} must match the exact Roslyn symbol.");
    shapeResults.Add((name, result.Function!, LoadOracle(compilation, name,
        SpecialType.System_Int32, SpecialType.System_Int32, SpecialType.System_Int32)));
}

var inputPairs = new HashSet<(int Left, int Right)>();
int[] signedBoundaries = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue];
foreach (int left in signedBoundaries)
foreach (int right in signedBoundaries)
    inputPairs.Add((left, right));
var random = new Random(0x4B17);
for (int i = 0; i < 2048; i++)
    inputPairs.Add(((int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1)));

foreach ((string name, BehavioralScalarFunction function, MethodInfo oracle) in shapeResults)
foreach ((int left, int right) in inputPairs)
{
    object expected = oracle.Invoke(null, [left, right])!;
    BigInteger actual = Evaluate(function, left, right);
    object canonicalExpected = shapeResults[0].Oracle.Invoke(null, [left, right])!;
    Require(RuntimeBits(expected, function.ReturnType.Width) == RuntimeBits(canonicalExpected, function.ReturnType.Width),
        $"Equivalent C# source shapes must agree for {name}({left}, {right}).");
    Require(actual == RuntimeBits(expected, function.ReturnType.Width),
        $"The independent bit-vector evaluator must agree with exact C# oracle for {name}({left}, {right}).");
}
Require(inputPairs.Count >= 2100, "The source-shape equivalence corpus must include boundary and seeded inputs.");

var mutationTarget = shapeResults[0].Function;
var addMutation = mutationTarget.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.Add
    ? instruction with { Opcode = BehavioralOpcode.Subtract } : instruction).ToArray();
Require(addMutation.Select((instruction, index) => instruction != mutationTarget.Instructions[index]).Any(changed => changed) &&
    new BehavioralScalarIrValidator().Validate(addMutation, mutationTarget.ReturnType, mutationTarget.ReturnValue, out _) &&
    Evaluate(mutationTarget with { Instructions = addMutation }, 2, 3) != Evaluate(mutationTarget, 2, 3),
    "A type-valid addition-to-subtraction semantic mutation must be exposed by the oracle evaluator.");
var armMutation = mutationTarget.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.Select
    ? instruction with { Operands = [instruction.Operands[0], instruction.Operands[2], instruction.Operands[1]] }
    : instruction).ToArray();
Require(new BehavioralScalarIrValidator().Validate(armMutation, mutationTarget.ReturnType, mutationTarget.ReturnValue, out _) &&
    Evaluate(mutationTarget with { Instructions = armMutation }, 0, 7) != Evaluate(mutationTarget, 0, 7),
    "A type-valid conditional arm swap must be exposed by the oracle evaluator.");
var comparisonMutation = mutationTarget.Instructions.Select(instruction => instruction.Opcode == BehavioralOpcode.LessThanOrEqual
    ? instruction with { Operands = instruction.Operands.Reverse().ToArray() } : instruction).ToArray();
Require(new BehavioralScalarIrValidator().Validate(comparisonMutation, mutationTarget.ReturnType, mutationTarget.ReturnValue, out _) &&
    Evaluate(mutationTarget with { Instructions = comparisonMutation }, 0, 7) != Evaluate(mutationTarget, 0, 7),
    "A type-valid comparison operand swap must be exposed by the oracle evaluator.");

var forged = new BehavioralInstruction("v0", BehavioralOpcode.Argument, [], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 0, 1), 0);
Require(!new BehavioralScalarIrValidator().Validate([forged], new("global::System.UInt64", 64, false, false), "v0", out _),
    "Validator must reject result/return width mismatch.");
var forgedDescriptor = new BehavioralInstruction("v0", BehavioralOpcode.Argument, [], new("global::System.UInt32", 8, false, false), null, new("fixture.cs", 0, 1), 0);
Require(!new BehavioralScalarIrValidator().Validate([forgedDescriptor], new("global::System.UInt32", 8, false, false), "v0", out _),
    "Validator must reject a CLR type descriptor with a forged bit width.");
var selfCycle = new BehavioralInstruction("v1", BehavioralOpcode.UnaryPlus, ["v1"], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 0, 1));
Require(!new BehavioralScalarIrValidator().Validate([forged, selfCycle], new("global::System.UInt32", 32, false, false), "v1", out _),
    "Validator must reject self-referential instructions.");
var forwardReference = new BehavioralInstruction("v0", BehavioralOpcode.Copy, ["v1"], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 0, 1));
var laterArgument = new BehavioralInstruction("v1", BehavioralOpcode.Argument, [], new("global::System.UInt32", 32, false, false), null, new("fixture.cs", 1, 1), 0);
Require(!new BehavioralScalarIrValidator().Validate([forwardReference, laterArgument], new("uint", 32, false, false), "v0", out _),
    "Validator must reject forward references.");

var getValueCompilation = Compile(GetValueSource);
string getValueSourceSha256 = SourceSha256(GetValueSource);
Console.WriteLine($"GETVALUE-SOURCE-SHA256 {getValueSourceSha256}");
Require(getValueSourceSha256 == "dfdfbf57fecc48fa56ac6f3a4fa65b1332301e3910888db9c681c2878c335070",
    $"Pinned GetValue semantic source fixture bytes changed: {getValueSourceSha256}.");
Require(!getValueCompilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
    "GetValue source-shape fixture must compile: " + string.Join(" | ", getValueCompilation.GetDiagnostics()
        .Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString())));
IMethodSymbol getValueSymbol = ExactMethod(getValueCompilation, "GetValue", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
IMethodSymbol wrongGetValueOverload = ExactMethod(getValueCompilation, "GetValue", SpecialType.System_UInt16,
    SpecialType.System_UInt16, SpecialType.System_Byte);
Require(!SymbolEqualityComparer.Default.Equals(getValueSymbol, wrongGetValueOverload) &&
    getValueSymbol.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(
        new[] { SpecialType.System_Byte, SpecialType.System_Byte }),
    "Exact binder must select GetValue(byte, byte), not its ushort overload.");
var getValueResult = builder.Build(getValueCompilation, getValueSymbol);
IMethodSymbol getValueRenamedSymbol = ExactMethod(getValueCompilation, "GetValueRenamed", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
var getValueRenamedResult = builder.Build(getValueCompilation, getValueRenamedSymbol);
Require(getValueResult.Accepted && getValueRenamedResult.Accepted &&
    getValueResult.Function is { ReturnType: { ClrType: "ushort", Width: 16, IsSigned: false } } &&
    getValueRenamedResult.Function is not null &&
    getValueResult.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.ShiftLeft) &&
    getValueResult.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.BitwiseOr) &&
    getValueResult.Function.Instructions.Any(i => i.Opcode == BehavioralOpcode.Convert),
    $"Both byte-pair source shapes must lower through generic typed shift/OR/conversion BIR: {getValueResult.RefusalCode} {getValueResult.RefusalReason}; {getValueRenamedResult.RefusalCode} {getValueRenamedResult.RefusalReason}.");
BehavioralScalarFunction getValueFunction = getValueResult.Function!;
BehavioralScalarFunction getValueRenamedFunction = getValueRenamedResult.Function!;
Require(
    getValueFunction.ExactSymbol != getValueRenamedFunction.ExactSymbol &&
    getValueFunction.ReturnType.IsSigned == false && getValueFunction.ReturnType.Width == 16,
    "The two exact source forms must retain distinct symbols with the same unsigned 16-bit return type.");
MethodInfo getValueOracle = LoadOracle(getValueCompilation, "GetValue", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
MethodInfo getValueRenamedOracle = LoadOracle(getValueCompilation, "GetValueRenamed", SpecialType.System_UInt16,
    SpecialType.System_Byte, SpecialType.System_Byte);
int getValuePairs = 0;
for (int hi = byte.MinValue; hi <= byte.MaxValue; hi++)
for (int lo = byte.MinValue; lo <= byte.MaxValue; lo++)
{
    byte upper = (byte)hi, lower = (byte)lo;
    BigInteger expected = RuntimeBits(getValueOracle.Invoke(null, [upper, lower])!, 16);
    BigInteger renamedExpected = RuntimeBits(getValueRenamedOracle.Invoke(null, [upper, lower])!, 16);
    BigInteger actual = Evaluate(getValueFunction, upper, lower);
    BigInteger renamedActual = Evaluate(getValueRenamedFunction, upper, lower);
    Require(expected == renamedExpected && actual == expected && renamedActual == renamedExpected,
        $"GetValue BIR/source-shape oracle mismatch for ({hi}, {lo}).");
    getValuePairs++;
}
Require(getValuePairs == 65_536, "GetValue must exhaust the full byte-pair input domain.");
foreach ((SpecialType type, object[] values) in new (SpecialType Type, object[] Values)[]
{
    (SpecialType.System_Int32, [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2, int.MaxValue - 1, int.MaxValue]),
    (SpecialType.System_Int64, [long.MinValue, long.MinValue + 1, -2L, -1L, 0L, 1L, 2L, long.MaxValue - 1, long.MaxValue])
})
{
    IMethodSymbol shiftSymbol = ExactMethod(getValueCompilation, "ShiftLeftMask", type,
        type, SpecialType.System_Int32);
    BehavioralIrResult shiftResult = builder.Build(getValueCompilation, shiftSymbol);
    Require(shiftResult.Accepted && shiftResult.Function is not null,
        $"C# shift-mask fixture must lower for {type}: {shiftResult.RefusalCode} {shiftResult.RefusalReason}.");
    MethodInfo shiftOracle = LoadOracle(getValueCompilation, "ShiftLeftMask", type, type, SpecialType.System_Int32);
    int[] counts = [-65, -64, -63, -33, -32, -31, -1, 0, 1, 31, 32, 33, 63, 64, 65];
    foreach (object value in values)
    foreach (int count in counts)
    {
        BigInteger expected = RuntimeBits(shiftOracle.Invoke(null, [value, count])!, shiftResult.Function!.ReturnType.Width);
        BigInteger actual = Evaluate(shiftResult.Function, value, count);
        Require(actual == expected, $"C# masked left shift mismatch for {type} value {value} count {count}.");
    }
}
var getValueValidator = new BehavioralScalarIrValidator();
var invalidShiftSignature = new[]
{
    new BehavioralInstruction("left", BehavioralOpcode.Argument, [], new("int", 32, true, false), null,
        new("fixture.cs", 0, 1), 0),
    new BehavioralInstruction("count", BehavioralOpcode.Argument, [], new("uint", 32, false, false), null,
        new("fixture.cs", 1, 1), 1),
    new BehavioralInstruction("shift", BehavioralOpcode.ShiftLeft, ["left", "count"], new("int", 32, true, false), null,
        new("fixture.cs", 0, 2))
};
Require(!getValueValidator.Validate(invalidShiftSignature,
    new("int", 32, true, false), "shift", out _),
    "A uint shift-count signature outside the int32-count profile must refuse.");
var invalidRightShiftSignature = invalidShiftSignature.Select(instruction => instruction.Opcode == BehavioralOpcode.ShiftLeft
    ? instruction with { Opcode = BehavioralOpcode.ShiftRight } : instruction).ToArray();
Require(!getValueValidator.Validate(invalidRightShiftSignature,
    new("int", 32, true, false), "shift", out _),
    "A right shift with uint count must fail the exact int32-count signature check.");
var badShiftCount = getValueFunction.Instructions.Select(i => i.Opcode == BehavioralOpcode.Constant && i.ConstantBits == 8
    ? i with { ConstantBits = 7 } : i).ToArray();
Require(badShiftCount.Where((i, index) => i != getValueFunction.Instructions[index]).Any() &&
    getValueValidator.Validate(badShiftCount, getValueFunction.ReturnType, getValueFunction.ReturnValue, out _) &&
    Evaluate(getValueFunction with { Instructions = badShiftCount }, (byte)1, (byte)0) !=
        Evaluate(getValueFunction, (byte)1, (byte)0),
    "A type-valid shift-count mutation must change the observable result.");
var swappedOperands = getValueFunction.Instructions.Select(i => i.Opcode == BehavioralOpcode.Argument
    ? i with { ArgumentOrdinal = i.ArgumentOrdinal == 0 ? 1 : 0 } : i).ToArray();
Require(getValueValidator.Validate(swappedOperands, getValueFunction.ReturnType, getValueFunction.ReturnValue, out _) &&
    Evaluate(getValueFunction with { Instructions = swappedOperands }, (byte)1, (byte)2) !=
        Evaluate(getValueFunction, (byte)1, (byte)2),
    "A type-valid hi/lo argument swap must change the observable result.");
Require(!builder.Build(getValueCompilation, Method(getValueCompilation, "GetValueCall")).Accepted,
    "A call with a state-mutating helper must refuse.");
Require(!builder.Build(getValueCompilation, Method(getValueCompilation, "GetValueChecked")).Accepted,
    "A checked narrowing conversion must refuse.");
var wrongSignatureCompilation = Compile(GetValueWrongSignatureSource);
IMethodSymbol[] wrongSignatureCandidates = wrongSignatureCompilation.GetTypeByMetadataName("Fixture.Exact")!
    .GetMembers("GetValue").OfType<IMethodSymbol>().Where(m =>
        m.ReturnType.SpecialType == SpecialType.System_UInt16 &&
        m.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(
            new[] { SpecialType.System_Byte, SpecialType.System_Byte })).ToArray();
Require(wrongSignatureCandidates.Length == 0,
    "Exact binder must refuse a same-name method with the wrong byte-pair signature.");
Console.WriteLine($"BIR-GetValue PASS: {getValuePairs} byte pairs × 2 alpha-renamed source forms; shift-count/hi-lo mutations, wrong overload, checked/call refusals included; source SHA-256 {SourceSha256(GetValueSource)}.");
Console.WriteLine($"CWINT06 BehavioralPrototype PASS: pure scalar BIR + {shapeResults.Count} equivalent source shapes × {inputPairs.Count} signed pairs + {getValuePairs} GetValue byte pairs, mutations/refusals included; no production admission or HWIR wire change.");
