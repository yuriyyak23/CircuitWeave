using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralTypedStateTargetChecks
{
    internal static void Run()
    {
        var u16 = new BehavioralScalarType("global::System.UInt16", 16, false, false);
        var origin = new BehavioralOrigin("fixture.cs", 0, 1);
        var input = new BehavioralInstruction("state_v0", BehavioralOpcode.Argument, [], u16,
            null, origin, ArgumentOrdinal: 0);
        var bodyBlock = new BehavioralFunctionBodyBlock("entry", [input],
            BehavioralTerminatorKind.Return, null, null, null, ["state_v0"]);
        var function = new BehavioralFunctionBoundary("Fixture.Tick", new string('a', 64),
            [new(0, u16)], [new(0, "next", u16)], [new(0, null, "state_v0")],
            new("entry", [bodyBlock], [], BehavioralFunctionEffectStatus.ProvenPure));

        var target = new BehavioralStateTarget("counter", u16, 7);
        BehavioralFunctionBoundary bound = BehavioralStateEquation.Bind(function,
            ["counter"], new[] { target }, "counter") ??
            throw new InvalidOperationException("Typed state target was refused.");
        BehavioralStateEffects effects = bound.StateEffects ??
            throw new InvalidOperationException("Typed state effects were not produced.");
        if (effects.Target != target || effects.Reads is not [{ Version: 7, State: "counter" }] ||
            effects.Write is not { State: "counter", Version: 8, Type.Width: 16 })
            throw new InvalidOperationException("Typed target identity or state SSA versions were not preserved.");

        if (BehavioralStateEquation.Bind(function, ["counter"],
                new[] { target with { Type = new("System.Byte", 8, false, false) } }, "counter") is not null ||
            BehavioralStateEquation.Bind(function, ["counter"],
                new[] { target, target }, "counter") is not null ||
            BehavioralStateEquation.Bind(function, ["counter"],
                new[] { target with { CurrentVersion = int.MaxValue } }, "counter") is not null ||
            BehavioralStateEquation.Bind(function, ["counter"],
                new[] { target with { CurrentVersion = -1 } }, "counter") is not null ||
            BehavioralStateEquation.Bind(function, ["counter"],
                new BehavioralStateTarget[] { null! }, "counter") is not null)
            throw new InvalidOperationException("Malformed typed state target was admitted.");

        var u8 = new BehavioralScalarType("global::System.Byte", 8, false, false);
        var modeInput = new BehavioralInstruction("mode_v0", BehavioralOpcode.Argument, [], u8,
            null, origin, ArgumentOrdinal: 1);
        var twoStateFunction = function with
        {
            Parameters = [new(0, u16), new(1, u8)],
            Body = function.Body with
            {
                Blocks = [bodyBlock with { Instructions = [input, modeInput] }]
            }
        };
        BehavioralFunctionBoundary twoStateBound = BehavioralStateEquation.Bind(twoStateFunction,
            ["counter", "mode"], new[] { target, new BehavioralStateTarget("mode", u8, 12) }, "counter") ??
            throw new InvalidOperationException("Typed read targets were refused.");
        BehavioralStateTransitionProjectionResult readOnlyTargetProjection =
            BehavioralStateTransitionEventProjector.Project(twoStateBound);
        BehavioralReadState[] typedReads = twoStateBound.StateEffects!.Reads.ToArray();
        if (!readOnlyTargetProjection.Accepted ||
            BehavioralStateTransitionEventProjector.Project(twoStateBound with
                { StateTargets = [target] }).Accepted ||
            BehavioralStateTransitionEventProjector.Project(twoStateBound with
                { StateTargets = [target, new BehavioralStateTarget("mode", u8, 11)] }).Accepted ||
            typedReads.Length != 2 || typedReads[0] is not { State: "counter", Version: 7 } ||
            typedReads[1] is not { State: "mode", Version: 12 } ||
            BehavioralStateEquation.Bind(twoStateFunction, ["counter", "mode"],
                new[] { target, new BehavioralStateTarget("mode", new("global::System.Int32", 32, true, false), 12) },
                "counter") is not null)
            throw new InvalidOperationException("Typed multi-target read versions or type refusal were incorrect: " +
                readOnlyTargetProjection.Refusal);

        var duplicateStateBinding = twoStateFunction with
        {
            Parameters = [new(0, u16), new(1, u16)]
        };
        if (BehavioralStateEquation.Bind(duplicateStateBinding, ["counter", "counter"],
                new[] { target }, "counter") is not null ||
            BehavioralStateEquation.Bind(duplicateStateBinding, ["counter", "counter"],
                new HashSet<string>(["counter"], StringComparer.Ordinal), "counter") is not null)
            throw new InvalidOperationException("Ambiguous duplicate formal bindings to one state target were admitted.");

        var duplicateArgumentOrdinal = twoStateFunction with
        {
            Body = twoStateFunction.Body with
            {
                Blocks = [bodyBlock with
                {
                    Instructions = [input, modeInput with { Type = u16, ArgumentOrdinal = 0 }]
                }]
            }
        };
        if (BehavioralStateEquation.Bind(duplicateArgumentOrdinal, ["counter", "mode"],
                new[] { target, new BehavioralStateTarget("mode", u16, 12) }, "counter") is not null ||
            BehavioralStateEquation.Bind(duplicateArgumentOrdinal, ["counter", "mode"],
                new HashSet<string>(["counter", "mode"], StringComparer.Ordinal), "counter") is not null)
            throw new InvalidOperationException("Duplicate SSA argument ordinals were admitted for state reads.");

        Console.WriteLine("DiagnosticOnly typed state target/version checks PASS; write=7→8; reads=counter@7/mode@12; type/target/formal/SSA-ordinal ambiguity/overflow refusals=passed.");
    }
}
