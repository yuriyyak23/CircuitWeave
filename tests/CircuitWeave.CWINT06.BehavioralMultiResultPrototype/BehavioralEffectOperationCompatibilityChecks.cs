using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Diagnostic operation-catalog rows for typed state and compute effects.</summary>
internal static class BehavioralEffectOperationCompatibilityChecks
{
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);
    private static readonly StateOperationContract ReadStateRow = new("ReadState", ValueOperands: 0, ValueResults: 1,
        ReadsState: true, WritesState: false, HasClockSemantics: false, ProductionAdmission: false);
    private static readonly StateOperationContract WriteStateRow = new("WriteState", ValueOperands: 1, ValueResults: 0,
        ReadsState: false, WritesState: true, HasClockSemantics: false, ProductionAdmission: false);

    internal sealed record StateOperationContract(string Name, int ValueOperands, int ValueResults,
        bool ReadsState, bool WritesState, bool HasClockSemantics, bool ProductionAdmission);

    internal static bool MatchesStateOperationCatalog(BehavioralEffectOperation operation,
        IReadOnlyDictionary<string, BehavioralEffectValue> values,
        IReadOnlyDictionary<string, BehavioralEffectStateTarget> targets, out string? refusal)
    {
        if (!BehavioralEffectStateOperationBinding.TryCreate(operation, values, targets,
                out BehavioralEffectStateOperationBinding? binding, out refusal)) return false;
        StateOperationContract row = binding!.Kind == BehavioralEffectStateOperationKind.ReadState
            ? ReadStateRow : WriteStateRow;
        bool isRead = binding.Kind == BehavioralEffectStateOperationKind.ReadState;

        if (row.HasClockSemantics || row.ProductionAdmission ||
            (isRead && (row.ValueOperands != 0 || row.ValueResults != 1 || !row.ReadsState || row.WritesState)) ||
            (!isRead && (row.ValueOperands != 1 || row.ValueResults != 0 || row.ReadsState || !row.WritesState)))
        {
            refusal = "State operation catalog row has an incompatible operand/effect/admission shape.";
            return false;
        }
        refusal = null;
        return true;
    }

    internal static bool MatchesValueOperationCatalog(BehavioralEffectOperation operation,
        IReadOnlyDictionary<string, BehavioralEffectValue> values, out string? refusal)
    {
        refusal = null;
        if (operation is not BehavioralEffectCompute compute ||
            !BehavioralEffectComputeBinding.TryCreate(compute, values,
                out BehavioralEffectComputeBinding? binding, out refusal))
        {
            refusal ??= "Operation has no typed Add/Subtract/Multiply/Convert catalog binding.";
            return false;
        }

        bool faultingDivide = binding!.Opcode == BehavioralOpcode.Divide;
        if (!BehavioralScalarOperationRules.TryGetProperties(binding.Opcode,
                out BehavioralScalarOperationProperties? properties) || properties is null ||
            properties.OperandCount != binding.OperandTypes.Count || properties.ResultCount != 1 ||
            properties.Effects != BehavioralScalarEffectKind.None ||
            properties.Overflow != (binding.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply
                ? BehavioralScalarOverflowSemantics.Wrap
                : BehavioralScalarOverflowSemantics.NotApplicable) ||
            properties.Faults != (faultingDivide
                ? BehavioralScalarFaultSemantics.Overflow | BehavioralScalarFaultSemantics.DivideByZero
                : BehavioralScalarFaultSemantics.None) ||
            properties.Profiles != (faultingDivide ? BehavioralScalarProfile.None : BehavioralScalarProfile.Combinational) ||
            properties.HasImplementedHwirMaterialization == faultingDivide ||
            !values.TryGetValue(binding.ResultValueId, out BehavioralEffectValue? result) ||
            result.Kind != BehavioralEffectValueKind.Computed)
        {
            refusal = "Typed value operation row has incompatible static properties or result role.";
            return false;
        }
        refusal = null;
        return true;
    }

    public static void Run()
    {
        StateOperationContract read = ReadStateRow;
        StateOperationContract write = WriteStateRow;
        Require(read.ValueOperands == 0 && read.ValueResults == 1 && read.ReadsState && !read.WritesState &&
                !read.HasClockSemantics && !read.ProductionAdmission,
            "ReadState catalog row must describe one typed result and a read effect only.");
        Require(write.ValueOperands == 1 && write.ValueResults == 0 && !write.ReadsState && write.WritesState &&
                !write.HasClockSemantics && !write.ProductionAdmission,
            "WriteState catalog row must describe one typed input and a write effect only.");

        BehavioralEffectTransitionPrototype model = CreateModel();
        var catalogValues = model.Values.ToDictionary(value => value.Id, StringComparer.Ordinal);
        var catalogTargets = model.StateTargets.ToDictionary(target => target.Id, StringComparer.Ordinal);
        Require(model.Prelude.All(operation => MatchesStateOperationCatalog(operation, catalogValues,
                    catalogTargets, out _)),
            "ReadState/WriteState catalog rows do not match the catalog fixture operations.");
        var validator = new BehavioralEffectTransitionPrototypeValidator();
        BehavioralEffectValidationResult accepted = validator.Validate(model);
        Require(accepted.Valid, "ReadState/WriteState typed compatibility row refused: " + accepted.Refusal);

        Require(validator.TryEvaluate(model,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["state.counter"] = (ushort)41 },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["input.next"] = (ushort)42 },
                out BehavioralEffectEvaluation? result, out string? refusal),
            "ReadState/WriteState compatibility evaluation refused: " + refusal);
        Require(Equals(result!.ReturnValue, (ushort)41) && Equals(result.State["state.counter"], (ushort)42) &&
                result.StateVersions!["state.counter"] == 1 &&
                result.OperationTrace.SequenceEqual(new[]
                {
                    "ReadState:state.counter@0", "WriteState:state.counter@0->1"
                }),
            "ReadState/WriteState row changed read-before-write values or state version ordering.");

        BehavioralEffectOperation[] staleRead =
        [new BehavioralEffectReadState(0, "state.counter", 1, "state.old"),
         new BehavioralEffectWriteState(1, "state.counter", 0, 1, "input.next")];
        Refuse(model with { Prelude = staleRead }, "stale state read version");

        BehavioralEffectValue[] wrongInputType = model.Values.Select(value => value.Id == "input.next"
            ? value with { Type = new("byte", 8, false, false) } : value).ToArray();
        Refuse(model with { Values = wrongInputType }, "WriteState input type mismatch");

        BehavioralEffectOperation[] unordered =
        [new BehavioralEffectWriteState(0, "state.counter", 0, 1, "input.next"),
         new BehavioralEffectReadState(1, "state.counter", 0, "state.old")];
        Refuse(model with { Prelude = unordered }, "read after state version advance");

        Console.WriteLine("DiagnosticOnly typed operation catalog PASS; rows=ReadState,WriteState; " +
            "readWriteOrderAndVersions=passed; staleVersion/type/orderRefusals=passed; " +
            "clockTiming=NotEstablished; productionAdmission=NotAdmitted.");
    }

    private static BehavioralEffectTransitionPrototype CreateModel()
    {
        BehavioralEffectValue[] values =
        [
            new("input.next", U16, BehavioralEffectValueKind.Input),
            new("state.old", U16, BehavioralEffectValueKind.StateRead)
        ];
        return new("diagnostic.state-read-write-catalog", values,
            [new("state.counter", U16)], [],
            [new BehavioralEffectReadState(0, "state.counter", 0, "state.old"),
             new BehavioralEffectWriteState(1, "state.counter", 0, 1, "input.next")],
            [new("single", [], [], new Dictionary<string, int>(StringComparer.Ordinal)
                { ["state.counter"] = 1 }, "state.old")], U16);
    }

    private static void Refuse(BehavioralEffectTransitionPrototype model, string scenario)
    {
        BehavioralEffectValidationResult result = new BehavioralEffectTransitionPrototypeValidator().Validate(model);
        Require(!result.Valid, "Typed state operation catalog accepted " + scenario + ".");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
