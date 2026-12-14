using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Compatibility checks for the initial Add/Convert typed operation rows only.</summary>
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
        int conversionRows = 0;

        RequireProperties(BehavioralOpcode.Add, operandCount: 2);
        RequireProperties(BehavioralOpcode.Convert, operandCount: 1);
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

        CheckAddRefusals(scalar, multi);
        CheckConvertRefusals(scalar, multi);
        CheckBooleanConversionPolicy();
        Console.WriteLine($"DiagnosticOnly Add/Convert compatibility matrix PASS; addRows={addRows}; convertRows={conversionRows}; " +
            "scalarBIR=Passed; multiResult=Passed; cfg=Passed; boolToInt=materializer-only; " +
            "effectOverflowFaultProfile=NotEstablished");
    }

    private static void RequireProperties(BehavioralOpcode opcode, int operandCount)
    {
        Require(BehavioralScalarOperationRules.TryGetProperties(opcode,
                out BehavioralScalarOperationProperties? properties) && properties is not null &&
            properties.OperandCount == operandCount && properties.ResultCount == 1 &&
            properties.Effects == BehavioralScalarEffectKind.None &&
            properties.Overflow == (opcode == BehavioralOpcode.Add
                ? BehavioralScalarOverflowSemantics.Wrap
                : BehavioralScalarOverflowSemantics.NotApplicable) &&
            properties.Faults == BehavioralScalarFaultSemantics.None &&
            properties.Profiles == BehavioralScalarProfile.Combinational &&
            properties.HasImplementedHwirMaterialization,
            $"{opcode} must expose its exact typed effect/overflow/fault/profile/materialization properties.");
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
