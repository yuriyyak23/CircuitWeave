using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;
using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Diagnostic compatibility checks for typed scalar operation signatures and values.</summary>
internal static class BehavioralScalarOperationCompatibilityChecks
{
    private static readonly BehavioralOrigin Origin = new("operation-matrix.cs", 0, 1);
    private const string SemanticHash = "0000000000000000000000000000000000000000000000000000000000000000";

    public static void Run()
    {
        BehavioralScalarType[] numericTypes =
        [
            new("sbyte", 8, true, false),
            new("byte", 8, false, false),
            new("short", 16, true, false),
            new("ushort", 16, false, false),
            new("char", 16, false, false),
            new("int", 32, true, false),
            new("uint", 32, false, false),
            new("long", 64, true, false),
            new("ulong", 64, false, false)
        ];
        BehavioralScalarIrValidator scalar = new();
        BehavioralMultiResultIrValidator multi = new();
        int addRows = 0;
        int subtractRows = 0;
        int multiplyRows = 0;
        int divideRows = 0;
        int conversionRows = 0;
        int shiftRows = 0;

        RequireProperties(BehavioralOpcode.Add, operandCount: 2);
        RequireProperties(BehavioralOpcode.Subtract, operandCount: 2);
        RequireProperties(BehavioralOpcode.Multiply, operandCount: 2);
        RequireProperties(BehavioralOpcode.Convert, operandCount: 1);
        RequireProperties(BehavioralOpcode.Equal, operandCount: 2);
        RequireProperties(BehavioralOpcode.NotEqual, operandCount: 2);
        foreach (BehavioralOpcode relation in new[]
        {
            BehavioralOpcode.LessThan,
            BehavioralOpcode.LessThanOrEqual,
            BehavioralOpcode.GreaterThan,
            BehavioralOpcode.GreaterThanOrEqual
        })
            RequireProperties(relation, operandCount: 2);
        CheckEqualityShapeRows(scalar, multi);
        CheckRelationalShapeRows(scalar, multi);
        divideRows = CheckDivideShapeRows(scalar, multi);
        foreach (BehavioralScalarType type in numericTypes)
        {
            BehavioralInstruction[] add =
            [
                new("arg.left", BehavioralOpcode.Argument, [], type, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], type, null, Origin, 1),
                new("value.sum", BehavioralOpcode.Add, ["arg.left", "arg.right"], type, null, Origin)
            ];
            Require(scalar.Validate(add, type, "value.sum", out string? scalarReason),
                "Scalar BIR rejected same-type Add row " + type.ClrType + ": " + scalarReason);
            RequireMulti(multi, add, [type, type], type, "value.sum", type, "arg.left");
            RequireCfg(scalar, add, [type, type], type, "value.sum");
            addRows++;

            BehavioralInstruction[] subtract =
            [
                new("arg.left", BehavioralOpcode.Argument, [], type, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], type, null, Origin, 1),
                new("value.difference", BehavioralOpcode.Subtract, ["arg.left", "arg.right"], type, null, Origin)
            ];
            Require(scalar.Validate(subtract, type, "value.difference", out scalarReason),
                "Scalar BIR rejected same-type Subtract row " + type.ClrType + ": " + scalarReason);
            RequireMulti(multi, subtract, [type, type], type, "value.difference", type, "arg.left");
            RequireCfg(scalar, subtract, [type, type], type, "value.difference");
            subtractRows++;

            BehavioralInstruction[] multiply =
            [
                new("arg.left", BehavioralOpcode.Argument, [], type, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], type, null, Origin, 1),
                new("value.product", BehavioralOpcode.Multiply, ["arg.left", "arg.right"], type, null, Origin)
            ];
            Require(scalar.Validate(multiply, type, "value.product", out scalarReason),
                "Scalar BIR rejected same-type Multiply row " + type.ClrType + ": " + scalarReason);
            RequireMulti(multi, multiply, [type, type], type, "value.product", type, "arg.left");
            RequireCfg(scalar, multiply, [type, type], type, "value.product");
            multiplyRows++;
        }

        foreach (BehavioralScalarType source in numericTypes)
        foreach (BehavioralScalarType destination in numericTypes)
        {
            BehavioralConversionKind expectedKind = IndependentExpectedConversionKind(source, destination);
            Require(BehavioralScalarOperationRules.TryGetConversionKind(source, destination,
                    out BehavioralConversionKind kind) && kind == expectedKind,
                "Numeric Convert row differs from the independent width/signedness rule.");
            BehavioralInstruction[] convert =
            [
                new("arg.source", BehavioralOpcode.Argument, [], source, null, Origin, 0),
                new("value.converted", BehavioralOpcode.Convert, ["arg.source"], destination,
                    null, Origin, ConversionKind: expectedKind)
            ];
            Require(scalar.Validate(convert, destination, "value.converted", out string? scalarReason),
                $"Scalar BIR rejected Convert row {source.ClrType}->{destination.ClrType}: {scalarReason}");
            RequireMulti(multi, convert, [source], destination, "value.converted", source, "arg.source");
            RequireCfg(scalar, convert, [source], destination, "value.converted");
            conversionRows++;
        }

        shiftRows = CheckShiftRows(scalar, multi);
        int shiftOracleCases = CheckShiftValueOracle(scalar);
        int conversionOracleCases = CheckConvertValueOracle();

        CheckAddRefusals(scalar, multi);
        CheckSubtractRefusals(scalar, multi);
        CheckMultiplyRefusals(scalar, multi);
        CheckDivideRefusals(scalar, multi);
        CheckConvertRefusals(scalar, multi);
        CheckBooleanConversionPolicy();
        Console.WriteLine($"DiagnosticOnly Add/Subtract/Multiply/Divide/Convert/Shift compatibility matrix PASS; addRows={addRows}; " +
            $"subtractRows={subtractRows}; multiplyRows={multiplyRows}; divideRows={divideRows}; " +
            $"convertRows={conversionRows}; conversionValueOracle={conversionOracleCases}; " +
            $"shiftRows={shiftRows}; compiledShiftOracle={shiftOracleCases}; " +
            "scalarBIR=Passed; multiResult=Passed; cfg=Passed; boolToInt=materializer-only; " +
            "effectOverflowFaultProfile=NotEstablished");
    }

    private static int CheckConvertValueOracle()
    {
        const string source = """
            public static class ConvertValueFixture
            {
                public static int SignExtend(sbyte value, int current) => value + (current & 0);
                public static ushort ZeroExtend(byte value, ushort current) =>
                    unchecked((ushort)(value + (current & 0)));
                public static byte Truncate(ushort value, byte current) =>
                    unchecked((byte)(unchecked((byte)value) + (current & 0)));
                public static short Reinterpret(ushort value, short current) =>
                    unchecked((short)(unchecked((short)value) + (current & 0)));
            }
            """;
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("CwConvertValueOracle",
            [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Compiled Convert value oracle did not compile.");
        using var pe = new MemoryStream();
        if (!compilation.Emit(pe).Success)
            throw new InvalidOperationException("Compiled Convert value oracle failed to emit.");

        var cases = new[]
        {
            (Name: "SignExtend", SourceType: new BehavioralScalarType("sbyte", 8, true, false),
                DestinationType: new BehavioralScalarType("int", 32, true, false),
                Values: Enumerable.Range(0, 256).Select(value => (object)unchecked((sbyte)(byte)value)).ToArray(),
                StateBits: 0UL, Expected: (Func<ulong, ulong>)(bits => unchecked((uint)(sbyte)(byte)bits))),
            (Name: "ZeroExtend", SourceType: new BehavioralScalarType("byte", 8, false, false),
                DestinationType: new BehavioralScalarType("ushort", 16, false, false),
                Values: Enumerable.Range(0, 256).Select(value => (object)(byte)value).ToArray(),
                StateBits: 0UL, Expected: (Func<ulong, ulong>)(bits => bits & 0xffUL)),
            (Name: "Truncate", SourceType: new BehavioralScalarType("ushort", 16, false, false),
                DestinationType: new BehavioralScalarType("byte", 8, false, false),
                Values: Enumerable.Range(0, 65_536).Select(value => (object)(ushort)value).ToArray(),
                StateBits: 0UL, Expected: (Func<ulong, ulong>)(bits => bits & 0xffUL)),
            (Name: "Reinterpret", SourceType: new BehavioralScalarType("ushort", 16, false, false),
                DestinationType: new BehavioralScalarType("short", 16, true, false),
                Values: Enumerable.Range(0, 65_536).Select(value => (object)(ushort)value).ToArray(),
                StateBits: 0UL, Expected: (Func<ulong, ulong>)(bits => bits & 0xffffUL))
        };

        var context = new AssemblyLoadContext("convert-value-oracle", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = context.LoadFromStream(stream);
            INamedTypeSymbol fixtureSymbol = compilation.GetTypeByMetadataName("ConvertValueFixture")!;
            foreach (var item in cases)
            {
                IMethodSymbol method = fixtureSymbol.GetMembers(item.Name).OfType<IMethodSymbol>().Single();
                BehavioralIrResult built = new RoslynBehavioralScalarBuilder().Build(compilation, method);
                Require(built.Accepted && built.Function is not null,
                    $"Source-derived BIR refused {item.Name}: {built.RefusalReason}");
                BehavioralFunctionBoundary adapted = BehavioralFunctionBoundaryAdapter
                    .FromScalarExpression(built.Function!);
                BehavioralFunctionBoundary pure = adapted with
                {
                    Body = adapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
                };
                BehavioralStateTarget target = new("state." + item.Name, item.DestinationType, 7);
                BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 1,
                    [target], CancellationToken.None);
                MethodInfo compiledMethod = assembly.GetType("ConvertValueFixture")!.GetMethod(item.Name)!;
                foreach (object value in item.Values)
                {
                    ulong inputBits = ConvertBits(value);
                    ulong formula = item.Expected(inputBits);
                    ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                        ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                            .Add(target.Id, new(target.Type, target.CurrentVersion, item.StateBits));
                    BehavioralStateSnapshotEvaluationResult evaluation =
                        BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(bound, snapshot, [inputBits]);
                    object compiledValue = compiledMethod.Invoke(null, [value, ConvertStateValue(target.Type, item.StateBits)])
                        ?? throw new InvalidOperationException("Compiled Convert oracle returned null.");
                    Require(evaluation.Accepted && evaluation.Results is { Count: 1 } &&
                            evaluation.Results[0].Ordinal == 0 && evaluation.Results[0].Type == target.Type &&
                            evaluation.Results[0].Bits == formula && ConvertBits(compiledValue) == formula &&
                            snapshot[target.Id] == new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion,
                                item.StateBits),
                        $"BIR Convert {item.Name} mismatched compiled C#/formula for input bits 0x{inputBits:x}.");

                    BehavioralStateSnapshotCommitResult commit =
                        BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(bound, snapshot, [inputBits]);
                    Require(commit.Accepted && commit.Snapshot[target.Id] ==
                            new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion + 1, formula),
                        $"BIR Convert {item.Name} did not commit the expected typed result/version.");

                    if (comparisons == 0 || item.Name == "ZeroExtend" && inputBits == 0 ||
                        item.Name == "Truncate" && inputBits == 0 ||
                        item.Name == "Reinterpret" && inputBits is 0x8000 or 0xffff)
                    {
                        BehavioralFunctionBoundary mutated = bound with
                        {
                            Body = bound.Body with
                            {
                                Blocks = bound.Body.Blocks.Select(block => block with
                                {
                                    Instructions = block.Instructions.Select(instruction =>
                                        instruction.Opcode == BehavioralOpcode.Convert
                                            ? instruction with { ConversionKind = instruction.ConversionKind switch
                                                {
                                                    BehavioralConversionKind.SignExtend => BehavioralConversionKind.ZeroExtend,
                                                    _ => BehavioralConversionKind.SignExtend
                                                } }
                                            : instruction).ToArray()
                                }).ToArray()
                            }
                        };
                        Require(!BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(mutated, snapshot,
                                [inputBits]).Accepted,
                            $"BIR Convert {item.Name} accepted a conversion-kind mutation.");
                    }
                    comparisons++;
                }
            }
        }
        finally { context.Unload(); }
        return comparisons;
    }

    private static object ConvertStateValue(BehavioralScalarType type, ulong bits) => type.ClrType switch
    {
        "sbyte" => unchecked((sbyte)(byte)bits),
        "byte" => (byte)bits,
        "short" => unchecked((short)(ushort)bits),
        "ushort" => (ushort)bits,
        "int" => unchecked((int)(uint)bits),
        "uint" => (uint)bits,
        _ => throw new ArgumentOutOfRangeException(nameof(type), "Unsupported Convert oracle state type.")
    };

    private static ulong ConvertBits(object value) => value switch
    {
        sbyte number => unchecked((byte)number),
        byte number => number,
        short number => unchecked((ushort)number),
        ushort number => number,
        int number => unchecked((uint)number),
        uint number => number,
        _ => throw new ArgumentOutOfRangeException(nameof(value), "Unsupported Convert oracle value type.")
    };

    private static int CheckShiftRows(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType[] shiftTypes =
        [
            new("int", 32, true, false),
            new("uint", 32, false, false),
            new("long", 64, true, false),
            new("ulong", 64, false, false)
        ];
        BehavioralScalarType countType = new("int", 32, true, false);
        int rows = 0;
        foreach (BehavioralOpcode opcode in new[] { BehavioralOpcode.ShiftLeft, BehavioralOpcode.ShiftRight })
        foreach (BehavioralScalarType valueType in shiftTypes)
        {
            Require(BehavioralScalarOperationRules.TryGetProperties(opcode,
                    out BehavioralScalarOperationProperties? properties) && properties is not null &&
                properties.OperandCount == 2 && properties.ResultCount == 1 &&
                properties.Effects == BehavioralScalarEffectKind.None &&
                properties.Overflow == BehavioralScalarOverflowSemantics.NotApplicable &&
                properties.Faults == BehavioralScalarFaultSemantics.None &&
                properties.Profiles == BehavioralScalarProfile.Combinational &&
                properties.HasImplementedHwirMaterialization && properties.MasksShiftCountByOperandWidth,
                $"{opcode} must expose its exact width-masked shift properties.");
            BehavioralInstruction[] instructions =
            [
                new("arg.value", BehavioralOpcode.Argument, [], valueType, null, Origin, 0),
                new("arg.count", BehavioralOpcode.Argument, [], countType, null, Origin, 1),
                new("value.shift", opcode, ["arg.value", "arg.count"], valueType, null, Origin)
            ];
            Require(scalar.Validate(instructions, valueType, "value.shift", out string? scalarReason),
                $"Scalar BIR rejected {opcode} {valueType.ClrType} row: {scalarReason}");
            RequireMulti(multi, instructions, [valueType, countType], valueType, "value.shift",
                valueType, "arg.value");
            RequireCfg(scalar, instructions, [valueType, countType], valueType, "value.shift");

            BehavioralScalarType wrongCount = new("ushort", 16, false, false);
            BehavioralInstruction[] invalid =
            [
                instructions[0],
                instructions[1] with { Type = wrongCount },
                instructions[2]
            ];
            Refuse(scalar, invalid, valueType, "value.shift", $"{opcode} non-Int32 shift count");
            RefuseCfg(scalar, invalid, [valueType, wrongCount], valueType, "value.shift",
                $"CFG {opcode} non-Int32 shift count");
            BehavioralMultiResultFunction invalidMulti = new("Fixture.OperationMatrix", SemanticHash,
                [valueType, wrongCount], invalid,
                [new(0, "first", valueType, "value.shift"), new(1, "second", valueType, "arg.value")]);
            Require(!multi.Validate(invalidMulti, out _),
                $"Multi-result validator accepted {opcode} with a non-Int32 shift count.");
            rows++;
        }
        return rows;
    }

    private static int CheckShiftValueOracle(BehavioralScalarIrValidator validator)
    {
        const string source = """
            public static class ShiftFixture
            {
                public static int LeftI32(int value, int count) => value << count;
                public static int RightI32(int value, int count) => value >> count;
                public static uint LeftU32(uint value, int count) => value << count;
                public static uint RightU32(uint value, int count) => value >> count;
                public static long LeftI64(long value, int count) => value << count;
                public static long RightI64(long value, int count) => value >> count;
                public static ulong LeftU64(ulong value, int count) => value << count;
                public static ulong RightU64(ulong value, int count) => value >> count;
            }
            """;
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("CwShiftOracle",
            [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Compiled shift oracle fixture did not compile.");
        using var image = new MemoryStream();
        var emit = compilation.Emit(image);
        if (!emit.Success)
            throw new InvalidOperationException("Compiled shift oracle fixture emission failed: " +
                string.Join(" | ", emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        image.Position = 0;
        System.Reflection.Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(image);
        Type fixture = assembly.GetType("ShiftFixture", throwOnError: true)!;
        var cases = new[]
        {
            (Suffix: "I32", Type: new BehavioralScalarType("int", 32, true, false), Signed: true, Width: 32,
                Values: new object[] { int.MinValue, int.MinValue + 1, -1, 0, 1, int.MaxValue }),
            (Suffix: "U32", Type: new BehavioralScalarType("uint", 32, false, false), Signed: false, Width: 32,
                Values: new object[] { 0U, 1U, 0x7fff_ffffU, 0x8000_0000U, uint.MaxValue }),
            (Suffix: "I64", Type: new BehavioralScalarType("long", 64, true, false), Signed: true, Width: 64,
                Values: new object[] { long.MinValue, long.MinValue + 1, -1L, 0L, 1L, long.MaxValue }),
            (Suffix: "U64", Type: new BehavioralScalarType("ulong", 64, false, false), Signed: false, Width: 64,
                Values: new object[] { 0UL, 1UL, 0x7fff_ffff_ffff_ffffUL, 0x8000_0000_0000_0000UL, ulong.MaxValue })
        };
        int[] counts = [int.MinValue, -65, -33, -32, -1, 0, 1, 31, 32, 33, 63, 64, 65, int.MaxValue];
        int comparisons = 0;
        foreach (var item in cases)
        foreach (string direction in new[] { "Left", "Right" })
        {
            string methodName = direction + item.Suffix;
            IMethodSymbol method = compilation.GetTypeByMetadataName("ShiftFixture")!
                .GetMembers(methodName).OfType<IMethodSymbol>().Single();
            BehavioralIrResult built = new RoslynBehavioralScalarBuilder().Build(compilation, method);
            if (!built.Accepted || built.Function is not { } function)
                throw new InvalidOperationException($"Source-derived shift BIR refused {methodName}: {built.RefusalReason}");
            if (!validator.Validate(function.Instructions, function.ReturnType, function.ReturnValue,
                    out string? refusal))
                throw new InvalidOperationException($"Source-derived shift BIR validation refused {methodName}: {refusal}");
            var compiledMethod = fixture.GetMethod(methodName) ??
                throw new InvalidOperationException("Compiled shift oracle method is missing: " + methodName);
            foreach (object value in item.Values)
            foreach (int count in counts)
            {
                ulong[] arguments = [Bits(value), unchecked((uint)count)];
                ulong birResult = EvaluateShiftBir(function.Instructions, function.ReturnValue, arguments, item.Width);
                object compiledValue = compiledMethod.Invoke(null, [value, count]) ??
                    throw new InvalidOperationException("Compiled shift oracle returned null.");
                if (birResult != Bits(compiledValue))
                    throw new InvalidOperationException(
                        $"Source-derived {methodName} differs from compiled C# for value={value}, count={count}.");
                comparisons++;
            }
        }
        return comparisons;
    }

    private static ulong EvaluateShiftBir(IReadOnlyList<BehavioralInstruction> instructions,
        string returnValue, IReadOnlyList<ulong> arguments, int width)
    {
        var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
        ulong mask = width == 64 ? ulong.MaxValue : (1UL << width) - 1;
        foreach (BehavioralInstruction instruction in instructions)
        {
            ulong result = instruction.Opcode switch
            {
                BehavioralOpcode.Argument when instruction.ArgumentOrdinal is int ordinal &&
                    (uint)ordinal < (uint)arguments.Count => arguments[ordinal],
                BehavioralOpcode.ShiftLeft when instruction.Operands.Count == 2 =>
                    (values[instruction.Operands[0]] << (int)(values[instruction.Operands[1]] &
                        (width == 64 ? 63UL : 31UL))) & mask,
                BehavioralOpcode.ShiftRight when instruction.Operands.Count == 2 && instruction.Type.IsSigned =>
                    unchecked((ulong)(width == 32
                        ? unchecked((int)(uint)values[instruction.Operands[0]]) >>
                            (int)(values[instruction.Operands[1]] & 31UL)
                        : unchecked((long)values[instruction.Operands[0]]) >>
                            (int)(values[instruction.Operands[1]] & 63UL))) & mask,
                BehavioralOpcode.ShiftRight when instruction.Operands.Count == 2 =>
                    values[instruction.Operands[0]] >>
                    (int)(values[instruction.Operands[1]] & (width == 64 ? 63UL : 31UL)),
                _ => throw new InvalidOperationException("Unexpected source-derived shift BIR instruction " + instruction.Opcode)
            };
            values.Add(instruction.Result, result);
        }
        return values.TryGetValue(returnValue, out ulong value)
            ? value : throw new InvalidOperationException("Shift BIR return value is undefined.");
    }

    private static ulong Bits(object value) => value switch
    {
        sbyte number => unchecked((byte)number),
        byte number => number,
        short number => unchecked((ushort)number),
        ushort number => number,
        int number => unchecked((uint)number),
        uint number => number,
        long number => unchecked((ulong)number),
        ulong number => number,
        _ => throw new ArgumentOutOfRangeException(nameof(value), "Unsupported shift oracle value type.")
    };

    private static void RequireProperties(BehavioralOpcode opcode, int operandCount)
    {
        Require(BehavioralScalarOperationRules.TryGetProperties(opcode,
                out BehavioralScalarOperationProperties? properties) && properties is not null &&
            properties.OperandCount == operandCount && properties.ResultCount == 1 &&
            properties.Effects == BehavioralScalarEffectKind.None &&
            properties.Overflow == (opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply
                ? BehavioralScalarOverflowSemantics.Wrap
                : BehavioralScalarOverflowSemantics.NotApplicable) &&
            properties.Faults == BehavioralScalarFaultSemantics.None &&
            properties.Profiles == BehavioralScalarProfile.Combinational &&
            properties.HasImplementedHwirMaterialization,
            $"{opcode} must expose its exact typed effect/overflow/fault/profile/materialization properties.");
    }

    private static void CheckEqualityShapeRows(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralScalarType[] operandTypes =
        [
            new("int", 32, true, false),
            new("uint", 32, false, false),
            boolean
        ];
        int rows = 0;
        foreach (BehavioralOpcode opcode in new[] { BehavioralOpcode.Equal, BehavioralOpcode.NotEqual })
        foreach (BehavioralScalarType operandType in operandTypes)
        {
            BehavioralInstruction[] instructions =
            [
                new("arg.left", BehavioralOpcode.Argument, [], operandType, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], operandType, null, Origin, 1),
                new("value.predicate", opcode, ["arg.left", "arg.right"], boolean, null, Origin)
            ];
            Require(scalar.Validate(instructions, boolean, "value.predicate", out string? scalarReason),
                $"Scalar BIR rejected {opcode} {operandType.ClrType}→bool row: {scalarReason}");
            RequireMulti(multi, instructions, [operandType, operandType], boolean,
                "value.predicate", operandType, "arg.left");
            RequireCfg(scalar, instructions, [operandType, operandType], boolean, "value.predicate");

            BehavioralScalarType nonBooleanResult = new("int", 32, true, false);
            BehavioralInstruction[] wrongResult = instructions[..2].Concat(
                [new BehavioralInstruction("value.predicate", opcode, ["arg.left", "arg.right"],
                    nonBooleanResult, null, Origin)]).ToArray();
            Refuse(scalar, wrongResult, nonBooleanResult, "value.predicate", $"{opcode} non-Boolean result");
            RefuseCfg(scalar, wrongResult, [operandType, operandType], nonBooleanResult,
                "value.predicate", $"CFG {opcode} non-Boolean result");

            BehavioralInstruction[] mixedOperands =
            [
                new("arg.left", BehavioralOpcode.Argument, [], new("int", 32, true, false), null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], new("uint", 32, false, false), null, Origin, 1),
                new("value.predicate", opcode, ["arg.left", "arg.right"], boolean, null, Origin)
            ];
            Refuse(scalar, mixedOperands, boolean, "value.predicate", $"{opcode} mixed operand types");
            RefuseCfg(scalar, mixedOperands,
                [new("int", 32, true, false), new("uint", 32, false, false)], boolean,
                "value.predicate", $"CFG {opcode} mixed operand types");

            BehavioralMultiResultFunction invalidMulti = new("Fixture.InvalidEquality", SemanticHash,
                [operandType, operandType], mixedOperands,
                [new(0, "predicate", boolean, "value.predicate"), new(1, "left", operandType, "arg.left")]);
            Require(!multi.Validate(invalidMulti, out _), $"Multi-result validator accepted {opcode} mixed operands.");
            rows++;
        }

        Console.WriteLine($"DiagnosticOnly Equal/NotEqual boolean-result shape matrix PASS; operations=2; operandTypes=3; " +
            $"scalarRows={rows}; multiResultRows={rows}; cfgRows={rows}; boolResultWidth=1; mixedOperands/nonBooleanResults=refused.");
    }

    private static void CheckRelationalShapeRows(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralScalarType signed = new("int", 32, true, false);
        BehavioralScalarType unsigned = new("uint", 32, false, false);
        BehavioralOpcode[] relations =
        [
            BehavioralOpcode.LessThan,
            BehavioralOpcode.LessThanOrEqual,
            BehavioralOpcode.GreaterThan,
            BehavioralOpcode.GreaterThanOrEqual
        ];
        int positiveRows = 0;
        foreach (BehavioralOpcode opcode in relations)
        foreach (BehavioralScalarType operandType in new[] { signed, unsigned })
        {
            BehavioralInstruction[] instructions =
            [
                new("arg.left", BehavioralOpcode.Argument, [], operandType, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], operandType, null, Origin, 1),
                new("value.predicate", opcode, ["arg.left", "arg.right"], boolean, null, Origin)
            ];
            Require(scalar.Validate(instructions, boolean, "value.predicate", out string? scalarReason),
                $"Scalar BIR rejected {opcode} {operandType.ClrType}→bool row: {scalarReason}");
            RequireMulti(multi, instructions, [operandType, operandType], boolean,
                "value.predicate", operandType, "arg.left");
            RequireCfg(scalar, instructions, [operandType, operandType], boolean, "value.predicate");
            positiveRows++;
        }

        foreach (BehavioralOpcode opcode in relations)
        {
            BehavioralInstruction[] mixedOperands =
            [
                new("arg.left", BehavioralOpcode.Argument, [], signed, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], unsigned, null, Origin, 1),
                new("value.predicate", opcode, ["arg.left", "arg.right"], boolean, null, Origin)
            ];
            Refuse(scalar, mixedOperands, boolean, "value.predicate", $"{opcode} mixed operand types");
            RefuseCfg(scalar, mixedOperands, [signed, unsigned], boolean,
                "value.predicate", $"CFG {opcode} mixed operand types");
            BehavioralMultiResultFunction invalidMixed = new("Fixture.InvalidRelation", SemanticHash,
                [signed, unsigned], mixedOperands,
                [new(0, "predicate", boolean, "value.predicate"), new(1, "left", signed, "arg.left")]);
            Require(!multi.Validate(invalidMixed, out _), $"Multi-result validator accepted {opcode} mixed operands.");

            BehavioralInstruction[] booleanOperands =
            [
                new("arg.left", BehavioralOpcode.Argument, [], boolean, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], boolean, null, Origin, 1),
                new("value.predicate", opcode, ["arg.left", "arg.right"], boolean, null, Origin)
            ];
            Refuse(scalar, booleanOperands, boolean, "value.predicate", $"{opcode} Boolean operands");
            RefuseCfg(scalar, booleanOperands, [boolean, boolean], boolean,
                "value.predicate", $"CFG {opcode} Boolean operands");
            BehavioralMultiResultFunction invalidBoolean = new("Fixture.InvalidRelationBool", SemanticHash,
                [boolean, boolean], booleanOperands,
                [new(0, "predicate", boolean, "value.predicate"), new(1, "left", boolean, "arg.left")]);
            Require(!multi.Validate(invalidBoolean, out _), $"Multi-result validator accepted {opcode} Boolean operands.");

            BehavioralInstruction[] nonBooleanResult =
            [
                new("arg.left", BehavioralOpcode.Argument, [], signed, null, Origin, 0),
                new("arg.right", BehavioralOpcode.Argument, [], signed, null, Origin, 1),
                new("value.predicate", opcode, ["arg.left", "arg.right"], signed, null, Origin)
            ];
            Refuse(scalar, nonBooleanResult, signed, "value.predicate", $"{opcode} non-Boolean result");
            RefuseCfg(scalar, nonBooleanResult, [signed, signed], signed,
                "value.predicate", $"CFG {opcode} non-Boolean result");
        }

        Console.WriteLine($"DiagnosticOnly relational boolean-result shape matrix PASS; operations={relations.Length}; " +
            $"operandTypes=2; scalarRows={positiveRows}; multiResultRows={positiveRows}; cfgRows={positiveRows}; " +
            "boolResultWidth=1; mixed/BooleanOperands/nonBooleanResults=refused.");
    }

    private static void RequireMulti(BehavioralMultiResultIrValidator validator,
        IReadOnlyList<BehavioralInstruction> instructions, IReadOnlyList<BehavioralScalarType> parameters,
        BehavioralScalarType firstType, string firstValue, BehavioralScalarType secondType, string secondValue)
    {
        BehavioralMultiResultFunction function = new("Fixture.OperationMatrix", SemanticHash, parameters,
            instructions,
            [new(0, "first", firstType, firstValue), new(1, "second", secondType, secondValue)]);
        Require(validator.Validate(function, out string? reason), "Multi-result CFG failed an operation row: " + reason);
    }

    private static void RequireCfg(BehavioralScalarIrValidator validator,
        IReadOnlyList<BehavioralInstruction> instructions, IReadOnlyList<BehavioralScalarType> parameters,
        BehavioralScalarType returnType, string returnValue)
    {
        BehavioralScalarControlFlowFunction function = new("Fixture.OperationMatrix", SemanticHash,
            "entry",
            parameters,
            [new("entry", instructions,
                new(BehavioralTerminatorKind.Return, null, null, null, returnValue))],
            [], returnType);
        Require(validator.Validate(function, out string? reason), "One-block CFG failed an operation row: " + reason);
    }

    private static void CheckAddRefusals(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType signed = new("int", 32, true, false);
        BehavioralScalarType unsigned = new("uint", 32, false, false);
        BehavioralInstruction[] wrongOperands =
        [
            new("left", BehavioralOpcode.Argument, [], signed, null, Origin, 0),
            new("right", BehavioralOpcode.Argument, [], unsigned, null, Origin, 1),
            new("sum", BehavioralOpcode.Add, ["left", "right"], signed, null, Origin)
        ];
        Refuse(scalar, wrongOperands, signed, "sum", "Add mixed operand types");
        Refuse(scalar, [wrongOperands[0], wrongOperands[1],
            new("sum", BehavioralOpcode.Add, ["left"], signed, null, Origin)], signed, "sum", "Add wrong arity");
        Refuse(scalar, [wrongOperands[0], wrongOperands[1],
            new("sum", BehavioralOpcode.Add, ["left", "right"], unsigned, null, Origin)], unsigned, "sum",
            "Add result type differs from operand type");
        RefuseCfg(scalar, [wrongOperands[0], wrongOperands[1],
            new("sum", BehavioralOpcode.Add, ["left", "right"], signed, null, Origin)],
            [signed, unsigned], signed, "sum", "CFG Add mixed operand types");
        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralInstruction[] boolAdd =
        [new("left", BehavioralOpcode.Argument, [], boolean, null, Origin, 0),
         new("right", BehavioralOpcode.Argument, [], boolean, null, Origin, 1),
         new("sum", BehavioralOpcode.Add, ["left", "right"], boolean, null, Origin)];
        Refuse(scalar, boolAdd, boolean, "sum", "Add Boolean operands");
        RefuseCfg(scalar, boolAdd, [boolean, boolean], boolean, "sum", "CFG Add Boolean operands");
        BehavioralMultiResultFunction invalidMulti = new("Fixture.OperationMatrix", SemanticHash,
            [signed, unsigned], wrongOperands,
            [new(0, "first", signed, "sum"), new(1, "second", signed, "left")]);
        Require(!multi.Validate(invalidMulti, out _), "Multi-result validator accepted malformed Add operands.");
    }

    private static void CheckSubtractRefusals(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType signed = new("int", 32, true, false);
        BehavioralScalarType unsigned = new("uint", 32, false, false);
        BehavioralInstruction[] mixed =
        [
            new("left", BehavioralOpcode.Argument, [], signed, null, Origin, 0),
            new("right", BehavioralOpcode.Argument, [], unsigned, null, Origin, 1),
            new("difference", BehavioralOpcode.Subtract, ["left", "right"], signed, null, Origin)
        ];
        Refuse(scalar, mixed, signed, "difference", "Subtract mixed operand types");
        RefuseCfg(scalar, mixed, [signed, unsigned], signed, "difference", "CFG Subtract mixed operand types");
        BehavioralMultiResultFunction mixedMulti = new("Fixture.InvalidSubtract", SemanticHash,
            [signed, unsigned], mixed,
            [new(0, "difference", signed, "difference"), new(1, "left", signed, "left")]);
        Require(!multi.Validate(mixedMulti, out _), "Multi-result validator accepted mixed-type Subtract operands.");

        BehavioralInstruction[] wrongArity =
        [
            new("left", BehavioralOpcode.Argument, [], signed, null, Origin, 0),
            new("difference", BehavioralOpcode.Subtract, ["left"], signed, null, Origin)
        ];
        Refuse(scalar, wrongArity, signed, "difference", "Subtract wrong arity");

        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralInstruction[] booleanOperands =
        [
            new("left", BehavioralOpcode.Argument, [], boolean, null, Origin, 0),
            new("right", BehavioralOpcode.Argument, [], boolean, null, Origin, 1),
            new("difference", BehavioralOpcode.Subtract, ["left", "right"], boolean, null, Origin)
        ];
        Refuse(scalar, booleanOperands, boolean, "difference", "Subtract Boolean operands");
        RefuseCfg(scalar, booleanOperands, [boolean, boolean], boolean,
            "difference", "CFG Subtract Boolean operands");
        BehavioralMultiResultFunction booleanMulti = new("Fixture.InvalidSubtractBool", SemanticHash,
            [boolean, boolean], booleanOperands,
            [new(0, "difference", boolean, "difference"), new(1, "left", boolean, "left")]);
        Require(!multi.Validate(booleanMulti, out _), "Multi-result validator accepted Boolean Subtract operands.");
    }

    private static void CheckMultiplyRefusals(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType signed = new("int", 32, true, false);
        BehavioralScalarType unsigned = new("uint", 32, false, false);
        BehavioralInstruction[] mixed =
        [
            new("left", BehavioralOpcode.Argument, [], signed, null, Origin, 0),
            new("right", BehavioralOpcode.Argument, [], unsigned, null, Origin, 1),
            new("product", BehavioralOpcode.Multiply, ["left", "right"], signed, null, Origin)
        ];
        Refuse(scalar, mixed, signed, "product", "Multiply mixed operand types");
        RefuseCfg(scalar, mixed, [signed, unsigned], signed, "product", "CFG Multiply mixed operand types");
        BehavioralMultiResultFunction mixedMulti = new("Fixture.InvalidMultiply", SemanticHash,
            [signed, unsigned], mixed,
            [new(0, "product", signed, "product"), new(1, "left", signed, "left")]);
        Require(!multi.Validate(mixedMulti, out _), "Multi-result validator accepted mixed-type Multiply operands.");

        BehavioralInstruction[] wrongArity =
        [
            new("left", BehavioralOpcode.Argument, [], signed, null, Origin, 0),
            new("product", BehavioralOpcode.Multiply, ["left"], signed, null, Origin)
        ];
        Refuse(scalar, wrongArity, signed, "product", "Multiply wrong arity");

        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralInstruction[] booleanOperands =
        [
            new("left", BehavioralOpcode.Argument, [], boolean, null, Origin, 0),
            new("right", BehavioralOpcode.Argument, [], boolean, null, Origin, 1),
            new("product", BehavioralOpcode.Multiply, ["left", "right"], boolean, null, Origin)
        ];
        Refuse(scalar, booleanOperands, boolean, "product", "Multiply Boolean operands");
        RefuseCfg(scalar, booleanOperands, [boolean, boolean], boolean,
            "product", "CFG Multiply Boolean operands");
        BehavioralMultiResultFunction booleanMulti = new("Fixture.InvalidMultiplyBool", SemanticHash,
            [boolean, boolean], booleanOperands,
            [new(0, "product", boolean, "product"), new(1, "left", boolean, "left")]);
        Require(!multi.Validate(booleanMulti, out _), "Multi-result validator accepted Boolean Multiply operands.");
    }

    private static int CheckDivideShapeRows(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType[] supportedTypes =
        [
            new("int", 32, true, false),
            new("uint", 32, false, false),
            new("long", 64, true, false),
            new("ulong", 64, false, false)
        ];
        Require(BehavioralScalarOperationRules.TryGetProperties(BehavioralOpcode.Divide,
                out BehavioralScalarOperationProperties? properties) && properties is not null &&
            properties.OperandCount == 2 && properties.ResultCount == 1 &&
            properties.Effects == BehavioralScalarEffectKind.None &&
            properties.Overflow == BehavioralScalarOverflowSemantics.NotApplicable &&
            properties.Faults == (BehavioralScalarFaultSemantics.Overflow |
                                  BehavioralScalarFaultSemantics.DivideByZero) &&
            properties.Profiles == BehavioralScalarProfile.None && !properties.HasImplementedHwirMaterialization,
            "Divide must expose its fault envelope without a timing profile or HWIR claim.");
        Require(!BehavioralScalarOperationRules.TryGetBinaryOpcode(BinaryOperatorKind.Divide, out _),
            "Roslyn source lowering must not map Divide before its fault-aware materializer exists.");

        int rows = 0;
        foreach (BehavioralScalarType type in supportedTypes)
        {
            BehavioralInstruction[] divide =
            [
                new("arg.dividend", BehavioralOpcode.Argument, [], type, null, Origin, 0),
                new("arg.divisor", BehavioralOpcode.Argument, [], type, null, Origin, 1),
                new("value.quotient", BehavioralOpcode.Divide,
                    ["arg.dividend", "arg.divisor"], type, null, Origin)
            ];
            Require(scalar.Validate(divide, type, "value.quotient", out string? scalarReason),
                $"Scalar BIR rejected the {type.ClrType} Divide row: {scalarReason}");
            RequireMulti(multi, divide, [type, type], type, "value.quotient", type, "arg.dividend");
            RequireCfg(scalar, divide, [type, type], type, "value.quotient");
            rows++;
        }
        return rows;
    }

    private static void CheckDivideRefusals(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType signed = new("int", 32, true, false);
        BehavioralScalarType unsigned = new("uint", 32, false, false);
        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralInstruction left = new("left", BehavioralOpcode.Argument, [], signed, null, Origin, 0);
        BehavioralInstruction right = new("right", BehavioralOpcode.Argument, [], signed, null, Origin, 1);
        BehavioralInstruction quotient = new("quotient", BehavioralOpcode.Divide,
            ["left", "right"], signed, null, Origin);
        Refuse(scalar, [left, right with { Type = unsigned }, quotient], signed,
            "quotient", "Divide mixed signedness");
        RefuseCfg(scalar, [left, right with { Type = unsigned }, quotient], [signed, unsigned],
            signed, "quotient", "CFG Divide mixed signedness");
        BehavioralMultiResultFunction mixed = new("Fixture.InvalidDivideMixed", SemanticHash,
            [signed, unsigned], [left, right with { Type = unsigned }, quotient],
            [new(0, "quotient", signed, "quotient"), new(1, "dividend", signed, "left")]);
        Require(!multi.Validate(mixed, out _), "Multi-result validator accepted mixed-type Divide.");

        Refuse(scalar, [left, new("quotient", BehavioralOpcode.Divide, ["left"], signed, null, Origin)],
            signed, "quotient", "Divide wrong arity");
        BehavioralScalarType narrow = new("short", 16, true, false);
        BehavioralInstruction[] promotedNarrow =
        [new("left16", BehavioralOpcode.Argument, [], narrow, null, Origin, 0),
         new("right16", BehavioralOpcode.Argument, [], narrow, null, Origin, 1),
         new("quotient", BehavioralOpcode.Divide, ["left16", "right16"], narrow, null, Origin)];
        Refuse(scalar, promotedNarrow, narrow, "quotient", "Divide short without explicit promotion");
        RefuseCfg(scalar, promotedNarrow, [narrow, narrow], narrow, "quotient",
            "CFG Divide short without explicit promotion");
        BehavioralMultiResultFunction narrowMulti = new("Fixture.InvalidDivideShort", SemanticHash,
            [narrow, narrow], promotedNarrow,
            [new(0, "quotient", narrow, "quotient"), new(1, "dividend", narrow, "left16")]);
        Require(!multi.Validate(narrowMulti, out _),
            "Multi-result validator accepted short Divide without an explicit promotion contract.");
        foreach (BehavioralScalarType unsupportedNarrow in new[]
        {
            new BehavioralScalarType("sbyte", 8, true, false),
            new BehavioralScalarType("byte", 8, false, false),
            new BehavioralScalarType("ushort", 16, false, false),
            new BehavioralScalarType("char", 16, false, false)
        })
        {
            BehavioralInstruction[] unsupported =
            [new("leftNarrow", BehavioralOpcode.Argument, [], unsupportedNarrow, null, Origin, 0),
             new("rightNarrow", BehavioralOpcode.Argument, [], unsupportedNarrow, null, Origin, 1),
             new("quotient", BehavioralOpcode.Divide,
                 ["leftNarrow", "rightNarrow"], unsupportedNarrow, null, Origin)];
            Refuse(scalar, unsupported, unsupportedNarrow, "quotient",
                $"Divide {unsupportedNarrow.ClrType} without an explicit promotion contract");
            RefuseCfg(scalar, unsupported, [unsupportedNarrow, unsupportedNarrow], unsupportedNarrow,
                "quotient", $"CFG Divide {unsupportedNarrow.ClrType} without an explicit promotion contract");
            BehavioralMultiResultFunction unsupportedMulti = new("Fixture.InvalidNarrowDivide", SemanticHash,
                [unsupportedNarrow, unsupportedNarrow], unsupported,
                [new(0, "quotient", unsupportedNarrow, "quotient"),
                 new(1, "dividend", unsupportedNarrow, "leftNarrow")]);
            Require(!multi.Validate(unsupportedMulti, out _),
                $"Multi-result validator accepted {unsupportedNarrow.ClrType} Divide without promotion.");
        }
        BehavioralInstruction wrongResult = quotient with { Type = unsigned };
        Refuse(scalar, [left, right, wrongResult], unsigned, "quotient",
            "Divide result type differs from operand type");
        RefuseCfg(scalar, [left, right, wrongResult], [signed, signed], unsigned, "quotient",
            "CFG Divide result type differs from operand type");
        BehavioralMultiResultFunction wrongResultMulti = new("Fixture.InvalidDivideResult", SemanticHash,
            [signed, signed], [left, right, wrongResult],
            [new(0, "quotient", unsigned, "quotient"), new(1, "dividend", signed, "left")]);
        Require(!multi.Validate(wrongResultMulti, out _),
            "Multi-result validator accepted a Divide result type differing from its operands.");
        BehavioralInstruction[] booleanDivide =
        [new("left", BehavioralOpcode.Argument, [], boolean, null, Origin, 0),
         new("right", BehavioralOpcode.Argument, [], boolean, null, Origin, 1),
         new("quotient", BehavioralOpcode.Divide, ["left", "right"], boolean, null, Origin)];
        Refuse(scalar, booleanDivide, boolean, "quotient", "Divide Boolean operands");
        RefuseCfg(scalar, booleanDivide, [boolean, boolean], boolean, "quotient",
            "CFG Divide Boolean operands");
        BehavioralMultiResultFunction booleanMulti = new("Fixture.InvalidDivideBool", SemanticHash,
            [boolean, boolean], booleanDivide,
            [new(0, "quotient", boolean, "quotient"), new(1, "dividend", boolean, "left")]);
        Require(!multi.Validate(booleanMulti, out _), "Multi-result validator accepted Boolean Divide.");
    }

    private static void CheckConvertRefusals(BehavioralScalarIrValidator scalar,
        BehavioralMultiResultIrValidator multi)
    {
        BehavioralScalarType signed8 = new("sbyte", 8, true, false);
        BehavioralScalarType unsigned16 = new("ushort", 16, false, false);
        BehavioralInstruction source = new("source", BehavioralOpcode.Argument, [], signed8, null, Origin, 0);
        BehavioralInstruction wrongKind = new("converted", BehavioralOpcode.Convert, ["source"], unsigned16,
            null, Origin, ConversionKind: BehavioralConversionKind.ZeroExtend);
        Refuse(scalar, [source, wrongKind], unsigned16, "converted", "Convert wrong extension kind");
        BehavioralInstruction missingKind = wrongKind with { ConversionKind = null };
        Refuse(scalar, [source, missingKind], unsigned16, "converted", "Convert missing metadata");
        BehavioralInstruction extraOperand = wrongKind with { Operands = ["source", "source"] };
        Refuse(scalar, [source, extraOperand], unsigned16, "converted", "Convert wrong arity");
        RefuseCfg(scalar, [source, wrongKind], [signed8], unsigned16, "converted", "CFG Convert wrong kind");
        RefuseCfg(scalar, [source, missingKind], [signed8], unsigned16, "converted", "CFG Convert missing metadata");

        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralInstruction boolSource = new("source", BehavioralOpcode.Argument, [], boolean, null, Origin, 0);
        BehavioralInstruction boolConvert = new("converted", BehavioralOpcode.Convert, ["source"], unsigned16,
            null, Origin, ConversionKind: BehavioralConversionKind.ZeroExtend);
        Refuse(scalar, [boolSource, boolConvert], unsigned16, "converted", "Convert Boolean source");
        RefuseCfg(scalar, [boolSource, boolConvert], [boolean], unsigned16, "converted",
            "CFG Convert Boolean source");
        BehavioralMultiResultFunction invalidMulti = new("Fixture.OperationMatrix", SemanticHash,
            [signed8], [source, wrongKind],
            [new(0, "first", unsigned16, "converted"), new(1, "second", signed8, "source")]);
        Require(!multi.Validate(invalidMulti, out _), "Multi-result validator accepted an invalid Convert kind.");
    }

    private static void CheckBooleanConversionPolicy()
    {
        BehavioralScalarType boolean = new("bool", 1, false, true);
        BehavioralScalarType int32 = new("int", 32, true, false);
        Require(BehavioralScalarOperationRules.TryGetConversionKind(boolean, int32,
                out BehavioralConversionKind kind) && kind == BehavioralConversionKind.ZeroExtend &&
            !BehavioralScalarOperationRules.IsConversionSignature(boolean, int32, kind) &&
            BehavioralScalarOperationRules.IsConversionSignature(boolean, int32, kind,
                allowBooleanBitConversion: true),
            "Boolean-to-integer Convert must remain materializer-profile-only and refused by scalar BIR.");
    }

    private static void Refuse(BehavioralScalarIrValidator validator,
        IReadOnlyList<BehavioralInstruction> instructions, BehavioralScalarType returnType,
        string returnValue, string context) =>
        Require(!validator.Validate(instructions, returnType, returnValue, out _),
            context + " must be refused.");

    private static void RefuseCfg(BehavioralScalarIrValidator validator,
        IReadOnlyList<BehavioralInstruction> instructions, IReadOnlyList<BehavioralScalarType> parameters,
        BehavioralScalarType returnType, string returnValue, string context)
    {
        BehavioralScalarControlFlowFunction function = new("Fixture.OperationMatrix", SemanticHash,
            "entry", parameters,
            [new("entry", instructions,
                new(BehavioralTerminatorKind.Return, null, null, null, returnValue))], [], returnType);
        Require(!validator.Validate(function, out _), context + " must be refused.");
    }

    private static BehavioralConversionKind IndependentExpectedConversionKind(
        BehavioralScalarType source, BehavioralScalarType destination) =>
        destination.Width > source.Width
            ? source.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend
            : destination.Width < source.Width
                ? BehavioralConversionKind.Truncate
                : BehavioralConversionKind.Reinterpret;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
