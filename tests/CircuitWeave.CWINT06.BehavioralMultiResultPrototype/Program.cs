using CircuitWeave.Backend.Circt;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;

if (args.Contains("--faulting-helper-only", StringComparer.Ordinal))
{
    CSharpCompilation helperFaultCompilation = Compile(
        CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectFaultingHelperStateTransitionChecks.Source,
        out byte[] isolatedHelperFaultPe);
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectFaultingHelperStateTransitionChecks.Run(
        helperFaultCompilation, FaultHelperMethod(helperFaultCompilation, "MaybeFail"),
        FaultHelperMethod(helperFaultCompilation, "Step"), isolatedHelperFaultPe);
    return;
}
if (args.Contains("--partial-helper-fault-only", StringComparer.Ordinal))
{
    CSharpCompilation partialFaultCompilation = Compile(
        CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectPartialHelperFaultTransitionChecks.Source,
        out byte[] isolatedPartialFaultPe);
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectPartialHelperFaultTransitionChecks.Run(
        partialFaultCompilation, PartialFaultHelperMethod(partialFaultCompilation, "MaybeFail"),
        PartialFaultHelperMethod(partialFaultCompilation, "Step"), isolatedPartialFaultPe);
    return;
}

if (args.Contains("--memory-join-only", StringComparer.Ordinal))
{
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectMemoryJoinChecks.Run();
    return;
}
if (args.Contains("--typed-dependence-only", StringComparer.Ordinal))
{
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.TypedDependenceScheduleChecks.Run();
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.RoslynPureDependenceProjectionChecks.Run();
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.RoslynScalarConvertAddDependenceChecks.Run();
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.RoslynScalarSelectDependenceChecks.Run();
    return;
}
if (args.Contains("--typed-state-target-only", StringComparer.Ordinal))
{
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralTypedStateTargetChecks.Run();
    return;
}
if (args.Contains("--state-transition-events-only", StringComparer.Ordinal))
{
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralStateTransitionEventProjectionChecks.Run();
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralShiftStateTransitionChecks.Run();
    return;
}
if (args.Contains("--divide-fault-only", StringComparer.Ordinal))
{
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectNumericDivideFaultTransitionChecks.Run();
    return;
}
if (args.Contains("--scalar-operation-compatibility-only", StringComparer.Ordinal))
{
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralScalarOperationCompatibilityChecks.Run();
    return;
}
if (args.Contains("--typed-packed-state-only", StringComparer.Ordinal))
{
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralTypedPackedStateTargetChecks.Run();
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralShortCircuitStateTransitionChecks.Run();
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralTypedSnapshotInterpreterOperationChecks.Run();
    return;
}

CheckSharedScalarTypeRules();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralScalarOperationCompatibilityChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.ScheduleProblemBuilderChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectOperationCompatibilityChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.TypedDependenceScheduleChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.RoslynPureDependenceProjectionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.RoslynScalarConvertAddDependenceChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.RoslynScalarSelectDependenceChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectNumericStateTransitionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectNumericSubtractStateTransitionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectNumericMultiplyStateTransitionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectNumericDivideFaultTransitionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralTypedStateTargetChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralStateTransitionEventProjectionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralShiftStateTransitionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralTypedPackedStateTargetChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralShortCircuitStateTransitionChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralTypedSnapshotInterpreterOperationChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectNumericStateJoinChecks.Run();
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectMemoryJoinChecks.Run();

// Only the pure helper is extracted. The surrounding transition remains model-only.
var counterCompilation = Compile("public static class Fixture { public static ushort Next(ushort x) => unchecked((ushort)(x + 1)); }", out _);
var sourceHelperCallCompilation = Compile("""
public static class Fixture
{
    public static ushort Next(ushort x) => unchecked((ushort)(x + 1));
    public static ushort NextMayThrow(ushort x)
    {
        if (x == 0) throw new System.InvalidOperationException();
        return Next(x);
    }
    public static ushort Tick(ushort current, bool enable)
    {
        if (enable) return Next(current);
        return current;
    }
    public static ushort TickNested(ushort current, bool enable)
    {
        if (enable) return Next(Next(current));
        return current;
    }
    public static ushort TickMayThrow(ushort current, bool enable)
    {
        if (enable) return NextMayThrow(current);
        return current;
    }
    public static ushort TickNegated(ushort current, bool enable)
    {
        if (!enable) return Next(current);
        return current;
    }
    public static ushort TickConverted(ushort current, bool enable)
    {
        if (enable) return Next(unchecked((ushort)(current + 1)));
        return current;
    }
}
""", out byte[] sourceHelperCallPe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectHelperCallCfgChecks.Run(
    sourceHelperCallCompilation, Method(sourceHelperCallCompilation, "Next"),
    Method(sourceHelperCallCompilation, "Tick"), sourceHelperCallPe);
var repeatedHelperCallCompilation = Compile("""
public static class Fixture
{
    public static ushort Next(ushort x) => unchecked((ushort)(x + 1));
    public static ushort NextMayThrow(ushort x)
    {
        if (x == 0) throw new System.InvalidOperationException();
        return Next(x);
    }
    public static ushort TickTwice(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort first = Next(current);
        ushort second = Next(first);
        return second;
    }
    public static ushort TickSingle(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort first = Next(current);
        return first;
    }
    public static ushort TickDuplicate(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort first = Next(current);
        ushort second = Next(first);
        ushort third = Next(second);
        return third;
    }
    public static ushort TickNested(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort second = Next(Next(current));
        return second;
    }
    public static ushort TickWrongChain(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort first = Next(current);
        ushort second = Next(current);
        return second;
    }
    public static ushort TickWrongReturn(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort first = Next(current);
        ushort second = Next(first);
        return first;
    }
    public static ushort TickConverted(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort first = Next(current);
        ushort second = Next(unchecked((ushort)(first + 1)));
        return second;
    }
    public static ushort TickMayThrow(ushort current, bool enable)
    {
        if (!enable) return current;
        ushort first = Next(current);
        ushort second = NextMayThrow(first);
        return second;
    }
    public static ushort TickInverted(ushort current, bool enable)
    {
        if (enable) return current;
        ushort first = Next(current);
        ushort second = Next(first);
        return second;
    }
}
""", out byte[] repeatedHelperCallPe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectRepeatedHelperCallCfgChecks.Run(
    repeatedHelperCallCompilation, Method(repeatedHelperCallCompilation, "Next"),
    Method(repeatedHelperCallCompilation, "TickTwice"), repeatedHelperCallPe);
var guardedRepeatedHelperCompilation = Compile("""
public static class Fixture
{
    public static ushort Next(ushort x) => unchecked((ushort)(x + 1));
    public static ushort NextMayThrow(ushort x)
    {
        if (x == 0) throw new System.InvalidOperationException();
        return Next(x);
    }
    public static ushort TickTwiceWhenReady(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort first = Next(current);
            ushort second = Next(first);
            return second;
        }
        return current;
    }
    public static ushort TickNested(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort second = Next(Next(current));
            return second;
        }
        return current;
    }
    public static ushort TickSingle(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort first = Next(current);
            return first;
        }
        return current;
    }
    public static ushort TickExtra(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort first = Next(current);
            ushort second = Next(first);
            ushort third = Next(second);
            return third;
        }
        return current;
    }
    public static ushort TickWrongChain(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort first = Next(current);
            ushort second = Next(current);
            return second;
        }
        return current;
    }
    public static ushort TickWrongReturn(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort first = Next(current);
            ushort second = Next(first);
            return first;
        }
        return current;
    }
    public static ushort TickConverted(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort first = Next(current);
            ushort second = Next(unchecked((ushort)(first + 1)));
            return second;
        }
        return current;
    }
    public static ushort TickMayThrow(ushort current, bool step, bool armed)
    {
        if (step && armed)
        {
            ushort first = Next(current);
            ushort second = NextMayThrow(first);
            return second;
        }
        return current;
    }
    public static ushort TickInverted(ushort current, bool step, bool armed)
    {
        if (!step && armed)
        {
            ushort first = Next(current);
            ushort second = Next(first);
            return second;
        }
        return current;
    }
    public static ushort TickSwappedGuards(ushort current, bool step, bool armed)
    {
        if (armed && step)
        {
            ushort first = Next(current);
            ushort second = Next(first);
            return second;
        }
        return current;
    }
    public static ushort TickOneGuard(ushort current, bool step, bool armed)
    {
        if (step)
        {
            ushort first = Next(current);
            ushort second = Next(first);
            return second;
        }
        return current;
    }
}
""", out byte[] guardedRepeatedHelperPe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectGuardedRepeatedHelperCfgChecks.Run(
    guardedRepeatedHelperCompilation, Method(guardedRepeatedHelperCompilation, "Next"),
    Method(guardedRepeatedHelperCompilation, "TickTwiceWhenReady"), guardedRepeatedHelperPe);
var caughtHelperFaultCompilation = Compile("""
public static class Fixture
{
    public static ushort MaybeFail(ushort value)
    {
        if (value == 0) throw new System.InvalidOperationException();
        return unchecked((ushort)(value + 1));
    }
    public static ushort Tick(ushort current, bool step)
    {
        ushort state = current;
        if (step)
        {
            state = unchecked((ushort)(state + 1));
            try { state = MaybeFail(state); }
            catch (System.InvalidOperationException) { return state; }
            state = unchecked((ushort)(state + 1));
        }
        return state;
    }
}
""", out byte[] caughtHelperFaultPe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectCaughtHelperFaultCfgChecks.Run(
    caughtHelperFaultCompilation, Method(caughtHelperFaultCompilation, "MaybeFail"),
    Method(caughtHelperFaultCompilation, "Tick"), caughtHelperFaultPe);
var faultingHelperCompilation = Compile(
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectFaultingHelperStateTransitionChecks.Source,
    out byte[] helperFaultPe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectFaultingHelperStateTransitionChecks.Run(
    faultingHelperCompilation, FaultHelperMethod(faultingHelperCompilation, "MaybeFail"),
    FaultHelperMethod(faultingHelperCompilation, "Step"), helperFaultPe);
var partialFaultingHelperCompilation = Compile(
    CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectPartialHelperFaultTransitionChecks.Source,
    out byte[] partialHelperFaultPe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectPartialHelperFaultTransitionChecks.Run(
    partialFaultingHelperCompilation, PartialFaultHelperMethod(partialFaultingHelperCompilation, "MaybeFail"),
    PartialFaultHelperMethod(partialFaultingHelperCompilation, "Step"), partialHelperFaultPe);
var multiTargetStateJoinCompilation = Compile("""
public static class Fixture
{
    public static (ushort NextCount, ushort NextSample) TickStates(
        ushort count, ushort sample, ushort resetValue, bool clear, bool enable)
    {
        if (clear) return (resetValue, sample);
        if (enable) return (count, count);
        return (count, sample);
    }
}
""", out byte[] multiTargetStateJoinPe);
IMethodSymbol multiTargetStateJoinMethod = Method(multiTargetStateJoinCompilation, "TickStates");
BehavioralFunctionBoundaryBuildResult multiTargetStateJoinBoundary = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureMultiResultAssignmentCfg(multiTargetStateJoinCompilation, multiTargetStateJoinMethod);
Require(multiTargetStateJoinBoundary.Accepted && multiTargetStateJoinBoundary.Boundary is not null,
    "Shared Roslyn tuple CFG builder refused the multi-target state fixture: " + multiTargetStateJoinBoundary.RefusalReason);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectMultiTargetJoinCfgChecks.Run(
    multiTargetStateJoinCompilation, multiTargetStateJoinMethod, multiTargetStateJoinPe,
    multiTargetStateJoinBoundary.Boundary!);
var refStateCompilation = Compile("""
public static class Fixture
{
    public static bool ToggleRef(ref bool state, bool step)
    {
        if (step) state = !state;
        return state;
    }
}
""", out byte[] refStatePe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectRefStateWriteChecks.Run(
    refStateCompilation, Method(refStateCompilation, "ToggleRef"), refStatePe);
var repeatedPredicateCompilation = Compile("public static class Fixture { public static bool Contradictory(bool current, bool step) { if (step) { if (!step) return !current; } return current; } public static bool Repeated(bool current, bool step) { if (step) { if (step) return !current; } return current; } }", out byte[] repeatedPredicatePe);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralRoslynCfgPathEnumeratorChecks.Run(
    repeatedPredicateCompilation, Method(repeatedPredicateCompilation, "Contradictory"),
    Method(repeatedPredicateCompilation, "Repeated"), repeatedPredicatePe);
var toggleCompilation = Compile("public static class Fixture { public static bool Toggle(bool current, bool step) { bool next = current; if (step) next = !current; return next; } public static bool ToggleEarly(bool current, bool step) { if (step) return !current; return current; } }", out _);
var conjunctionToggleCompilation = Compile("public static class Fixture { public static bool ToggleWhenReady(bool current, bool step, bool armed) { if (step && armed) return !current; return current; } }", out _);
var repeatedToggleCompilation = Compile("public static class Fixture { public static bool ToggleTwice(bool current, bool step) { bool next = current; if (step) { next = !next; next = !next; } return next; } }", out _);
CircuitWeave.CWINT06.BehavioralMultiResultPrototype.BehavioralEffectTransitionPrototypeChecks.Run(
    counterCompilation, Method(counterCompilation, "Next"), toggleCompilation, Method(toggleCompilation, "Toggle"),
    Method(toggleCompilation, "ToggleEarly"), conjunctionToggleCompilation,
    Method(conjunctionToggleCompilation, "ToggleWhenReady"), repeatedToggleCompilation,
    Method(repeatedToggleCompilation, "ToggleTwice"));

// Normalize only the in-memory synthetic source so its identity survives Git EOL conversion.
string fixture = """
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

    public static (byte Result, bool Carry, bool AuxCarry, bool Zero, bool Sign, bool Parity)
        AddWithSelectedCarry(byte a, byte b, bool chooseCarry)
    {
        bool carryIn;
        if (chooseCarry) carryIn = true;
        else carryIn = false;
        int total = a + b + (carryIn ? 1 : 0);
        byte result = unchecked((byte)total);
        int auxTotal = (a & 15) + (b & 15) + (carryIn ? 1 : 0);
        int parityFold = result ^ (result >> 1) ^ (result >> 2) ^ (result >> 3) ^
            (result >> 4) ^ (result >> 5) ^ (result >> 6) ^ (result >> 7);
        return (result, total > 255, auxTotal > 15, result == 0,
            (result & 128) != 0, (parityFold & 1) == 0);
    }

    public static (byte Result, bool Carry) WithUnusedMiddle(byte a, ushort unusedMiddle, byte b) =>
        ((byte)(a + b), a + b > 255);

    public static byte ScalarIdentity(byte value) => value;

    public static byte SelectBranch(bool choose, byte left, byte right)
    {
        if (choose) return left;
        return right;
    }

    public static (byte Selected, bool TookTrue) SelectBranchWithFlag(bool choose, byte left, byte right) =>
        (choose ? left : right, choose);

    public static (byte Selected, bool TookTrue) SelectTwoReturns(bool choose, byte left, byte right)
    {
        if (choose) return (left, true);
        return (right, false);
    }

    public static (byte Selected, bool TookTrue) SelectTwoReturnsRenamed(bool choose, byte left, byte right)
    {
        if (choose) return (left, true);
        return (right, false);
    }

    public static (byte Selected, bool TookTrue) SelectTupleAssigned(bool choose, byte left, byte right)
    {
        byte selected;
        bool tookTrue;
        if (choose)
        {
            selected = left;
            tookTrue = true;
        }
        else
        {
            selected = right;
            tookTrue = false;
        }
        return (selected, tookTrue);
    }

    public static (byte Selected, bool TookTrue) SelectThreeReturns(bool chooseLeft, byte left, byte right)
    {
        if (chooseLeft) return (left, true);
        if (right == 0) return (right, false);
        return (right, true);
    }

    public static (bool First, bool Second) SelectDuplicatedFlags(bool choose) => (choose, choose);

    public static byte SelectThree(bool chooseFirst, bool chooseSecond, byte first, byte second, byte fallback)
    {
        byte selected;
        if (chooseFirst) selected = first;
        else if (chooseSecond) selected = second;
        else selected = fallback;
        return selected;
    }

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
""".ReplaceLineEndings("\n");

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static bool SameInstruction(BehavioralInstruction left, BehavioralInstruction right) =>
    (left with { Operands = Array.Empty<string>() }) == (right with { Operands = Array.Empty<string>() }) &&
    left.Operands.SequenceEqual(right.Operands);

static bool SameBlockArgument(BehavioralBlockArgument left, BehavioralBlockArgument right) =>
    left.Id == right.Id && left.BlockId == right.BlockId && left.Type == right.Type &&
    left.IncomingByPredecessor.Count == right.IncomingByPredecessor.Count &&
    left.IncomingByPredecessor.All(pair => right.IncomingByPredecessor.TryGetValue(pair.Key, out string? value) &&
        value == pair.Value);

static bool IsSelectMux(HwNode node) => node is HwMuxNode ||
    node is HwOperationNode { Opcode: "mux", Operands.Count: 3 };

static void CheckSharedScalarTypeRules()
{
    (string ShortName, string Alias, int Width, bool Signed, bool Boolean)[] rows =
    [
        ("bool", "global::System.Boolean", 1, false, true),
        ("sbyte", "global::System.SByte", 8, true, false),
        ("byte", "global::System.Byte", 8, false, false),
        ("short", "global::System.Int16", 16, true, false),
        ("ushort", "global::System.UInt16", 16, false, false),
        ("char", "global::System.Char", 16, false, false),
        ("int", "global::System.Int32", 32, true, false),
        ("uint", "global::System.UInt32", 32, false, false),
        ("long", "global::System.Int64", 64, true, false),
        ("ulong", "global::System.UInt64", 64, false, false)
    ];
    foreach ((string shortName, string alias, int width, bool signed, bool boolean) in rows)
    foreach (string name in new[] { shortName, alias })
    {
        Require(BehavioralScalarTypeRules.IsCanonical(new(name, width, signed, boolean)),
            "Shared scalar type rules refused a supported CLR name: " + name);
        Require(!BehavioralScalarTypeRules.IsCanonical(new(name, width + 1, signed, boolean)) &&
            !BehavioralScalarTypeRules.IsCanonical(new(name, width, !signed, boolean)) &&
            !BehavioralScalarTypeRules.IsCanonical(new(name, width, signed, !boolean)),
            "Shared scalar type rules accepted a mismatched width/sign/Boolean shape: " + name);
    }
    Require(!BehavioralScalarTypeRules.IsCanonical(null) &&
        !BehavioralScalarTypeRules.IsCanonical(new("System.Int32", 32, true, false)),
        "Shared scalar type rules accepted null or an unsupported CLR identity.");
    Require(HwType(new("char", 16, false, false)) ==
        new HwBitVectorType(16, HwSignedness.Unsigned),
        "char must retain its established unsigned 16-bit materialization.");
    Console.WriteLine("Shared Behavioral scalar type rules PASS; canonicalNames=20 malformedShapes=60 char=unsigned16");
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

static IMethodSymbol FaultHelperMethod(CSharpCompilation compilation, string name) =>
    compilation.GetTypeByMetadataName("FaultFixture")!.GetMembers(name).OfType<IMethodSymbol>().Single();

static IMethodSymbol PartialFaultHelperMethod(CSharpCompilation compilation, string name) =>
    compilation.GetTypeByMetadataName("PartialFaultFixture")!.GetMembers(name).OfType<IMethodSymbol>().Single();

static IEnumerable<IOperation> DescendantsAndSelf(IOperation operation)
{
    yield return operation;
    foreach (IOperation child in operation.ChildOperations)
        foreach (IOperation descendant in DescendantsAndSelf(child))
            yield return descendant;
}

static IEnumerable<IOperation> BlockOperationRoots(BasicBlock block)
{
    foreach (IOperation operation in block.Operations) yield return operation;
    if (block.BranchValue is { } branchValue) yield return branchValue;
}

// Follow exactly one BIR path per vector, independently of HWIR guard and mux construction.
// Use the same typed instruction interpreter for expression and multi-block functions.
static Func<ulong, ulong, ulong, ulong[]> CompileBirOracle(BehavioralFunctionBoundary boundary)
{
    var body = boundary.Body;
    var blocks = body.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
    var types = body.Blocks.SelectMany(b => b.Instructions)
        .ToDictionary(i => i.Result, i => i.Type, StringComparer.Ordinal);
    foreach (var phi in body.BlockArguments) types.Add(phi.Id, phi.Type);
    var joins = body.BlockArguments.ToLookup(a => a.BlockId, StringComparer.Ordinal);
    return (x, y, z) =>
    {
        ulong[] arguments = [x, y, z];
        var values = new Dictionary<string, ulong>(types.Count, StringComparer.Ordinal);
        string current = body.EntryBlock;
        string? predecessor = null;
        for (int step = 0; step < blocks.Count; step++)
        {
            var block = blocks[current];
            foreach (var phi in joins[current])
                values.Add(phi.Id, values[phi.IncomingByPredecessor[predecessor!]]);
            EvaluateInstructions(block.Instructions, values, arguments, types);
            if (block.TerminatorKind == BehavioralTerminatorKind.Return)
                return block.ReturnValues.Select(id => values[id]).ToArray();
            predecessor = current;
            current = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => block.TrueTarget!,
                BehavioralTerminatorKind.ConditionalBranch =>
                    values[block.Condition!] != 0 ? block.TrueTarget! : block.FalseTarget!,
                _ => throw new InvalidDataException("Unknown BIR terminator.")
            };
        }
        throw new InvalidDataException("Non-terminating synthetic BIR path.");
    };
}

static void EvaluateInstructions(IReadOnlyList<BehavioralInstruction> instructions,
    Dictionary<string, ulong> values, ulong[] arguments, Dictionary<string, BehavioralScalarType> types)
{
    foreach (BehavioralInstruction instruction in instructions)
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
            BehavioralOpcode.Convert when instruction.ConversionKind == BehavioralConversionKind.SignExtend =>
                (ulong)(Signed(Operand(0), types[instruction.Operands[0]]) & Mask(instruction.Type.Width)),
            BehavioralOpcode.Convert => Operand(0),
            BehavioralOpcode.Add => (ulong)((Signed(Operand(0), types[instruction.Operands[0]]) +
                Signed(Operand(1), types[instruction.Operands[1]])) & Mask(instruction.Type.Width)),
            BehavioralOpcode.Subtract => (ulong)((Signed(Operand(0), types[instruction.Operands[0]]) -
                Signed(Operand(1), types[instruction.Operands[1]])) & Mask(instruction.Type.Width)),
            BehavioralOpcode.Multiply => (ulong)((Signed(Operand(0), types[instruction.Operands[0]]) *
                Signed(Operand(1), types[instruction.Operands[1]])) & Mask(instruction.Type.Width)),
            BehavioralOpcode.ShiftLeft => (Operand(0) << (int)(Operand(1) &
                (instruction.Type.Width == 64 ? 63UL : 31UL))) & Mask(instruction.Type.Width),
            BehavioralOpcode.ShiftRight => types[instruction.Operands[0]].IsSigned
                ? (ulong)(Signed(Operand(0), types[instruction.Operands[0]]) >>
                    (int)(Operand(1) & (instruction.Type.Width == 64 ? 63UL : 31UL))) & Mask(instruction.Type.Width)
                : Operand(0) >> (int)(Operand(1) & (instruction.Type.Width == 64 ? 63UL : 31UL)),
            BehavioralOpcode.BitwiseAnd => Operand(0) & Operand(1),
            BehavioralOpcode.BitwiseOr => Operand(0) | Operand(1),
            BehavioralOpcode.BitwiseXor => Operand(0) ^ Operand(1),
            BehavioralOpcode.Equal => Operand(0) == Operand(1) ? 1UL : 0UL,
            BehavioralOpcode.NotEqual => Operand(0) != Operand(1) ? 1UL : 0UL,
            BehavioralOpcode.LessThan => Signed(Operand(0), types[instruction.Operands[0]]) <
                Signed(Operand(1), types[instruction.Operands[1]]) ? 1UL : 0UL,
            BehavioralOpcode.LessThanOrEqual => Signed(Operand(0), types[instruction.Operands[0]]) <=
                Signed(Operand(1), types[instruction.Operands[1]]) ? 1UL : 0UL,
            BehavioralOpcode.GreaterThan => Signed(Operand(0), types[instruction.Operands[0]]) >
                Signed(Operand(1), types[instruction.Operands[1]]) ? 1UL : 0UL,
            BehavioralOpcode.GreaterThanOrEqual => Signed(Operand(0), types[instruction.Operands[0]]) >=
                Signed(Operand(1), types[instruction.Operands[1]]) ? 1UL : 0UL,
            BehavioralOpcode.UnaryPlus => Operand(0),
            BehavioralOpcode.Negate => (ulong)(-Signed(Operand(0), types[instruction.Operands[0]]) & Mask(instruction.Type.Width)),
            BehavioralOpcode.OnesComplement => ~Operand(0) & Mask(instruction.Type.Width),
            BehavioralOpcode.LogicalNot => Operand(0) == 0 ? 1UL : 0UL,
            BehavioralOpcode.Select => Operand(0) != 0 ? Operand(1) : Operand(2),
            _ => throw new InvalidOperationException("Unsupported evaluator opcode: " + instruction.Opcode)
        };
        values.Add(instruction.Result, result & Mask(instruction.Type.Width));
    }
}

static bool Validate(BehavioralMultiResultFunction function, out string? reason) =>
    new BehavioralMultiResultIrValidator().Validate(function, out reason);

static HwBitVectorType HwType(BehavioralScalarType type)
{
    if (!BehavioralScalarTypeRules.IsCanonical(type))
        throw new InvalidDataException("Synthetic HWIR bridge refused an unknown CLR scalar type.");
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
    HwOutputDriveNode[] drivers = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
    var nodesById = module.Nodes.Where(node => node is HwConstantNode or HwOperationNode or HwMuxNode)
        .ToDictionary(node => node.Id, StringComparer.Ordinal);
    var typeBySignal = module.Ports.ToDictionary(port => port.Name, port => port.Type, StringComparer.Ordinal);
    foreach (HwNode node in nodesById.Values)
        typeBySignal.Add(node.Id, node switch
        {
            HwConstantNode constant => constant.Type,
            HwOperationNode operation => operation.ResultType,
            HwMuxNode mux => mux.ResultType,
            _ => throw new InvalidOperationException("Unsupported evaluator node type.")
        });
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
        var active = new HashSet<string>(StringComparer.Ordinal);
        ulong Resolve(string id)
        {
            if (values.TryGetValue(id, out ulong cached)) return cached;
            if (!nodesById.TryGetValue(id, out HwNode? node) || !active.Add(id))
                throw new InvalidOperationException("HWIR evaluator found an unresolved or cyclic signal: " + id);
            ulong result = node switch
            {
                HwConstantNode constant => Convert.ToUInt64(constant.BitPattern, 2),
                HwMuxNode mux => Resolve(mux.Condition) != 0 ? Resolve(mux.WhenTrue) : Resolve(mux.WhenFalse),
                HwOperationNode operation => EvaluateOperation(operation),
                _ => throw new InvalidOperationException("Unsupported evaluator node type.")
            };
            active.Remove(id);
            result &= Mask(typeBySignal[id].Width);
            values.Add(id, result);
            return result;
        }
        ulong EvaluateOperation(HwOperationNode operation)
        {
            ulong Operand(int index) => Resolve(operation.Operands[index]);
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
            return result & Mask(operation.ResultType.Width);
        }
        return drivers.ToDictionary(drive => drive.OutputPort, drive => Resolve(drive.Value), StringComparer.Ordinal);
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
BehavioralFunctionBoundary multiBoundary = BehavioralFunctionBoundaryAdapter.FromMultiResult(function);
Require(multiBoundary.ExactSymbol == function.ExactSymbol &&
        multiBoundary.SemanticTextSha256 == function.SemanticTextSha256 &&
        multiBoundary.Parameters.Select(parameter => (parameter.Ordinal, parameter.Type))
            .SequenceEqual(function.Parameters.Select((type, ordinal) => (ordinal, type))) &&
        multiBoundary.Results.Select(result => (result.Ordinal, result.Name, result.Type))
            .SequenceEqual(function.Outputs.Select(output => (output.Ordinal, output.Name, output.Type))) &&
        multiBoundary.Selectors.Select(selector => (selector.ResultOrdinal, selector.BlockId, selector.Value))
            .SequenceEqual(function.Outputs.Select(output => (output.Ordinal, (string?)null, output.Value)),
                EqualityComparer<(int ResultOrdinal, string? BlockId, string Value)>.Default),
    "Common multi-result boundary changed exact identity, ordered formals/results, or value selectors.");
BehavioralFunctionBody multiBody = multiBoundary.Body;
BehavioralFunctionBodyBlock multiEntry = multiBody.Blocks.Single();
string[] orderedReturnValues = function.Outputs.OrderBy(output => output.Ordinal)
    .Select(output => output.Value).ToArray();
Require(multiBody.EntryBlock == "entry" && multiBody.EffectStatus == BehavioralFunctionEffectStatus.NotEstablished &&
        multiBody.BlockArguments.Count == 0 && multiEntry.Id == "entry" &&
        multiEntry.TerminatorKind == BehavioralTerminatorKind.Return && multiEntry.Condition is null &&
        multiEntry.TrueTarget is null && multiEntry.FalseTarget is null &&
        multiEntry.Instructions.Count == function.Instructions.Count &&
        multiEntry.Instructions.Zip(function.Instructions).All(pair => SameInstruction(pair.First, pair.Second)) &&
        multiEntry.ReturnValues.SequenceEqual(orderedReturnValues),
    "Common multi-result body must preserve instruction order and emit the complete ordinal-ordered return tuple.");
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

// For this bounded synthetic fixture only, successful construction by the pure scalar-expression
// builder establishes that the body contains only its whitelisted built-in value operations.
// Other boundary adapters remain NotEstablished until they provide equivalent effect evidence.
BehavioralFunctionBoundary syntheticPureBoundary = multiBoundary with
{
    Body = multiBoundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
};
var diagnosticMaterializationOptions = new BehavioralFunctionHwirMaterializationOptions(
    ModuleId: "synthetic_alu_generic",
    ModuleName: "synthetic_alu_generic",
    SemanticId: "synthetic-only.AddWithFlags",
    OrderedInputPorts: orderedInputPorts,
    OrderedOutputs: orderedOutputBindings.Select(binding => new BehavioralHwirOutputBinding(
        binding.Ordinal, binding.ReturnName, binding.PortName, "generic_drive_" + binding.Ordinal,
        binding.Type, AllowAlias: false)).ToArray(),
    Timing: new HwTimingContract(0, 1),
    ContractOverflow: HwOverflowMode.Wrap,
    ContractFaults: HwFaultSemantics.None,
    OperationMeanings: function.Instructions
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal),
    SourceOrigin: new HwSourceOrigin("synthetic-only", new string('0', 40), "synthetic/AddWithFlags.cs",
        "SyntheticMultiResultFixture", "Fixture", "AddWithFlags", fixtureHash, HwSourceRole.Primary),
    Toolchain: new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "synthetic-test", "5.12.0.0"),
    Evidence: []);
BehavioralFunctionHwirMaterializationResult genericMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureBoundary, diagnosticMaterializationOptions);
Require(genericMaterialization.Accepted && genericMaterialization.Design is not null,
    "Generic diagnostic materializer refused the validated synthetic expression: " + genericMaterialization.Refusal);
BehavioralFunctionHwirMaterializationResult malformedExpressionSignature =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureBoundary with
    {
        Results = [syntheticPureBoundary.Results[0] with { Name = "" }, .. syntheticPureBoundary.Results.Skip(1)]
    }, diagnosticMaterializationOptions);
Require(!malformedExpressionSignature.Accepted && malformedExpressionSignature.Refusal ==
        "Result ordinals, names, or scalar types are unsupported.",
    "Expression result signature mutation changed its exact fail-closed refusal.");
BehavioralFunctionHwirMaterializationResult malformedExpressionSelectors =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureBoundary with
    {
        Selectors = syntheticPureBoundary.Selectors.Skip(1).ToArray()
    }, diagnosticMaterializationOptions);
Require(!malformedExpressionSelectors.Accepted && malformedExpressionSelectors.Refusal ==
        "Ordered result selectors do not exactly bind the expression body's ordered values.",
    "Expression selector mutation changed its exact fail-closed refusal.");
BehavioralFunctionResultSelector[] duplicateExpressionSelectors = syntheticPureBoundary.Selectors.ToArray();
duplicateExpressionSelectors[1] = duplicateExpressionSelectors[0];
BehavioralFunctionHwirMaterializationResult duplicateExpressionSelectorCoordinates =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureBoundary with
    {
        Selectors = duplicateExpressionSelectors
    }, diagnosticMaterializationOptions);
Require(!duplicateExpressionSelectorCoordinates.Accepted && duplicateExpressionSelectorCoordinates.Refusal ==
        "Ordered result selectors do not exactly bind the expression body's ordered values.",
    "Expression duplicate selector coordinates changed their exact fail-closed refusal.");
BehavioralFunctionHwirMaterializationResult effectWinsOverExpressionSignature =
    BehavioralFunctionHwirMaterializer.Materialize(multiBoundary with
    {
        Results = [multiBoundary.Results[0] with { Name = "" }, .. multiBoundary.Results.Skip(1)]
    }, diagnosticMaterializationOptions);
Require(!effectWinsOverExpressionSignature.Accepted && effectWinsOverExpressionSignature.Refusal ==
        "Effect status is not proven pure; materialization refuses effects or unknown effect state.",
    "Expression result validation moved ahead of the existing effect refusal gate.");
HwValidationResult genericHwirValidation = hwirValidator.Validate(genericMaterialization.Design!);
Require(genericHwirValidation.Accepted && genericHwirValidation.Validated is not null,
    "Generic diagnostic materializer output failed HWIR validation: " +
    string.Join(", ", genericHwirValidation.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
byte[] genericCanonicalHwirBytes = canonicalSerializer.Serialize(genericHwirValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-multi-result.hwir.json"),
    genericCanonicalHwirBytes);
HwValidationResult genericRoundTripValidation = hwirValidator.Validate(
    canonicalSerializer.Deserialize(genericCanonicalHwirBytes));
Require(genericRoundTripValidation.Accepted && genericRoundTripValidation.Validated is not null &&
        canonicalSerializer.Serialize(genericRoundTripValidation.Validated).AsSpan()
            .SequenceEqual(genericCanonicalHwirBytes),
    "Generic diagnostic HWIR did not round-trip and revalidate byte-identically.");

// Exercise the common materializer's ordered output contract independently of MapToHwir.
BehavioralHwirOutputBinding[] genericSwappedBindings = diagnosticMaterializationOptions.OrderedOutputs.ToArray();
genericSwappedBindings[1] = genericSwappedBindings[1] with { PortName = genericSwappedBindings[2].PortName };
genericSwappedBindings[2] = genericSwappedBindings[2] with { PortName = diagnosticMaterializationOptions.OrderedOutputs[1].PortName };
BehavioralFunctionHwirMaterializationResult genericSwappedMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureBoundary,
        diagnosticMaterializationOptions with { OrderedOutputs = genericSwappedBindings });
Require(genericSwappedMaterialization.Accepted && genericSwappedMaterialization.Design is not null,
    "Common materializer should retain structurally valid same-width output-port mutation for semantic detection.");
HwValidationResult genericSwappedValidation = hwirValidator.Validate(genericSwappedMaterialization.Design!);
Require(genericSwappedValidation.Accepted && genericSwappedValidation.Validated is not null,
    "Common materializer's same-width output mutation should remain structurally valid for oracle detection.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateGenericSwappedHwir =
    CompileHwirEvaluator(genericSwappedValidation.Validated!.Design.Modules.Single());

BehavioralFunctionHwirMaterializationResult unprovenMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(multiBoundary, diagnosticMaterializationOptions);
Require(!unprovenMaterialization.Accepted && unprovenMaterialization.Design is null &&
        unprovenMaterialization.Refusal?.Contains("not proven pure", StringComparison.Ordinal) == true,
    "Generic materializer must refuse the unproven boundary without producing HWIR.");
var missingOperationMeaningOptions = diagnosticMaterializationOptions with
{
    OperationMeanings = diagnosticMaterializationOptions.OperationMeanings
        .Where(pair => pair.Key != function.Instructions.First(instruction =>
            instruction.Opcode == BehavioralOpcode.Add).Result)
        .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
};
BehavioralFunctionHwirMaterializationResult missingOperationMeaning =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureBoundary, missingOperationMeaningOptions);
Require(!missingOperationMeaning.Accepted && missingOperationMeaning.Design is null &&
        missingOperationMeaning.Refusal?.Contains("Missing explicit overflow/fault meaning", StringComparison.Ordinal) == true,
    "Generic materializer must refuse missing per-operation overflow/fault semantics.");
string carryArgumentId = function.Instructions.Single(instruction => instruction.Opcode == BehavioralOpcode.Argument &&
    instruction.ArgumentOrdinal == 2).Result;
BehavioralInstruction malformedBooleanComparison = new("malformed_bool_lt", BehavioralOpcode.LessThan,
    [carryArgumentId, carryArgumentId], new BehavioralScalarType("bool", 1, false, true), null,
    function.Instructions.First().Origin);
BehavioralFunctionBoundary malformedBooleanComparisonBoundary = syntheticPureBoundary with
{
    Body = syntheticPureBoundary.Body with
    {
        Blocks = [syntheticPureBoundary.Body.Blocks[0] with
        {
            Instructions = [.. syntheticPureBoundary.Body.Blocks[0].Instructions, malformedBooleanComparison]
        }]
    }
};
var malformedComparisonMeanings = diagnosticMaterializationOptions.OperationMeanings.ToDictionary(
    pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
malformedComparisonMeanings.Add(malformedBooleanComparison.Result,
    new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None));
BehavioralFunctionHwirMaterializationResult malformedBooleanComparisonResult =
    BehavioralFunctionHwirMaterializer.Materialize(malformedBooleanComparisonBoundary,
        diagnosticMaterializationOptions with { OperationMeanings = malformedComparisonMeanings });
Require(!malformedBooleanComparisonResult.Accepted && malformedBooleanComparisonResult.Design is null &&
        malformedBooleanComparisonResult.Refusal?.Contains("unsupported arity", StringComparison.Ordinal) == true,
    "Generic materializer must refuse relational comparison over boolean operands.");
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
BehavioralFunctionBoundary unusedMiddleBoundary =
    BehavioralFunctionBoundaryAdapter.FromMultiResult(unusedMiddleFunction);
Require(unusedMiddleBoundary.Parameters.Select(parameter => (parameter.Ordinal, parameter.Type)).SequenceEqual(
            [(0, new BehavioralScalarType("byte", 8, false, false)),
             (1, new BehavioralScalarType("ushort", 16, false, false)),
             (2, new BehavioralScalarType("byte", 8, false, false))]) &&
        unusedMiddleBoundary.ExactSymbol == unusedMiddleFunction.ExactSymbol &&
        unusedMiddleBoundary.SemanticTextSha256 == unusedMiddleFunction.SemanticTextSha256 &&
        unusedMiddleBoundary.Selectors.Count == unusedMiddleFunction.Outputs.Count,
    "Common boundary must retain the unused middle formal and the exact multi-result identity.");

// Exercise the generic materializer's ordered interface with an unused middle formal. The
// accepted synthetic builder is the only source of the local purity assertion in this fixture.
BehavioralFunctionBoundary syntheticUnusedMiddleBoundary = unusedMiddleBoundary with
{
    Body = unusedMiddleBoundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
};
string[] unusedMiddlePorts = ["a", "unused_middle", "b"];
BehavioralHwirOutputBinding[] unusedMiddleGenericOutputBindings =
[
    new(0, "Result", "result", "unused_drive_0", new HwBitVectorType(8), AllowAlias: false),
    new(1, "Carry", "carry", "unused_drive_1", new HwBitVectorType(1), AllowAlias: false)
];
var unusedMiddleMaterializationOptions = new BehavioralFunctionHwirMaterializationOptions(
    ModuleId: "synthetic_unused_middle",
    ModuleName: "synthetic_unused_middle",
    SemanticId: "synthetic-only.WithUnusedMiddle",
    OrderedInputPorts: unusedMiddlePorts,
    OrderedOutputs: unusedMiddleGenericOutputBindings,
    Timing: new HwTimingContract(0, 1),
    ContractOverflow: HwOverflowMode.Wrap,
    ContractFaults: HwFaultSemantics.None,
    OperationMeanings: unusedMiddleFunction.Instructions
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal),
    SourceOrigin: new HwSourceOrigin("synthetic-only", new string('0', 40), "synthetic/WithUnusedMiddle.cs",
        "SyntheticMultiResultFixture", "Fixture", "WithUnusedMiddle", fixtureHash, HwSourceRole.Primary),
    Toolchain: new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "synthetic-test", "5.12.0.0"),
    Evidence: []);
BehavioralFunctionHwirMaterializationResult unusedMiddleMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticUnusedMiddleBoundary,
        unusedMiddleMaterializationOptions);
Require(unusedMiddleMaterialization.Accepted && unusedMiddleMaterialization.Design is not null,
    "Generic materializer refused the unused-formal synthetic function: " + unusedMiddleMaterialization.Refusal);
HwValidationResult unusedMiddleMaterializedValidation =
    hwirValidator.Validate(unusedMiddleMaterialization.Design!);
Require(unusedMiddleMaterializedValidation.Accepted && unusedMiddleMaterializedValidation.Validated is not null,
    "Generic unused-formal HWIR failed validation: " +
    string.Join(", ", unusedMiddleMaterializedValidation.Diagnostics.Select(diagnostic =>
        diagnostic.Code + ":" + diagnostic.Message)));
HwModule unusedMiddleMaterializedModule = unusedMiddleMaterializedValidation.Validated!.Design.Modules.Single();
Require(unusedMiddleMaterializedModule.Ports.Where(port => port.Direction == HwPortDirection.Input)
        .Select(port => (port.Name, port.Type)).SequenceEqual(
            [("a", new HwBitVectorType(8)), ("unused_middle", new HwBitVectorType(16)),
             ("b", new HwBitVectorType(8))]) &&
        unusedMiddleFunction.Instructions.Where(instruction => instruction.Opcode == BehavioralOpcode.Argument)
            .Select(instruction => instruction.ArgumentOrdinal).Order().SequenceEqual([0, 2]),
    "Generic materialization dropped/reordered the unused formal or invented an argument value.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateUnusedMiddleHwir =
    CompileHwirEvaluator(unusedMiddleMaterializedModule);
long unusedMiddleComparisons = 0;
for (int unusedA = 0; unusedA <= byte.MaxValue; unusedA++)
for (int unusedB = 0; unusedB <= byte.MaxValue; unusedB++)
{
    int total = unusedA + unusedB;
    IReadOnlyDictionary<string, ulong> unusedValues = evaluateUnusedMiddleHwir(
        new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["a"] = (ulong)unusedA,
            ["unused_middle"] = (ulong)((unusedA * 257 + unusedB) & ushort.MaxValue),
            ["b"] = (ulong)unusedB
        });
    Require(unusedValues["result"] == (byte)total && unusedValues["carry"] == (total > byte.MaxValue ? 1UL : 0UL),
        $"Generic unused-formal HWIR mismatch for a={unusedA}, b={unusedB}.");
    unusedMiddleComparisons++;
}
Require(unusedMiddleComparisons == 65_536,
    "Generic unused-formal materializer did not exhaust the complete ordered byte-input domain.");
byte[] unusedMiddleCanonicalHwirBytes = canonicalSerializer.Serialize(unusedMiddleMaterializedValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-unused-formal.hwir.json"),
    unusedMiddleCanonicalHwirBytes);
HwValidationResult unusedMiddleRoundTripValidation = hwirValidator.Validate(
    canonicalSerializer.Deserialize(unusedMiddleCanonicalHwirBytes));
Require(unusedMiddleRoundTripValidation.Accepted && unusedMiddleRoundTripValidation.Validated is not null &&
        canonicalSerializer.Serialize(unusedMiddleRoundTripValidation.Validated).AsSpan()
            .SequenceEqual(unusedMiddleCanonicalHwirBytes),
    "Generic unused-formal HWIR did not round-trip and revalidate byte-identically.");

BehavioralIrResult scalarBuilt = new RoslynBehavioralScalarBuilder()
    .Build(compilation, Method(compilation, "ScalarIdentity"));
Require(scalarBuilt.Accepted, "Expected scalar boundary fixture to lower: " + scalarBuilt.RefusalReason);
BehavioralScalarFunction scalarFunction = scalarBuilt.Function!;
BehavioralFunctionBoundary scalarBoundary =
    BehavioralFunctionBoundaryAdapter.FromScalarExpression(scalarFunction);
Require(scalarBoundary.ExactSymbol == scalarFunction.ExactSymbol &&
        scalarBoundary.SemanticTextSha256 == scalarFunction.SemanticTextSha256 &&
        scalarBoundary.Parameters.Select(parameter => (parameter.Ordinal, parameter.Type))
            .SequenceEqual(scalarFunction.Parameters.Select((type, ordinal) => (ordinal, type))) &&
        scalarBoundary.Results is [{ Ordinal: 0, Name: "return" }] &&
        scalarBoundary.Results[0].Type == scalarFunction.ReturnType &&
        scalarBoundary.Selectors is [{ ResultOrdinal: 0, BlockId: null } selector] &&
        selector.Value == scalarFunction.ReturnValue,
    "Scalar expression projection did not preserve identity, ordered formals, or its single selector.");
BehavioralFunctionBodyBlock scalarEntry = scalarBoundary.Body.Blocks.Single();
Require(scalarBoundary.Body.EntryBlock == "entry" &&
        scalarBoundary.Body.EffectStatus == BehavioralFunctionEffectStatus.NotEstablished &&
        scalarBoundary.Body.BlockArguments.Count == 0 && scalarEntry.Id == "entry" &&
        scalarEntry.TerminatorKind == BehavioralTerminatorKind.Return && scalarEntry.Condition is null &&
        scalarEntry.TrueTarget is null && scalarEntry.FalseTarget is null &&
        scalarEntry.Instructions.Count == scalarFunction.Instructions.Count &&
        scalarEntry.Instructions.Zip(scalarFunction.Instructions).All(pair => SameInstruction(pair.First, pair.Second)) &&
        scalarEntry.ReturnValues.SequenceEqual([scalarFunction.ReturnValue]),
    "Scalar expression body must synthesize one entry block with the original instructions and one return value.");
BehavioralFunctionBoundary syntheticPureScalarBoundary = scalarBoundary with
{
    Body = scalarBoundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
};
var scalarMaterializationOptions = new BehavioralFunctionHwirMaterializationOptions(
    ModuleId: "synthetic_scalar_identity",
    ModuleName: "synthetic_scalar_identity",
    SemanticId: "synthetic-only.ScalarIdentity",
    OrderedInputPorts: ["value"],
    OrderedOutputs: [new BehavioralHwirOutputBinding(0, "return", "result", "scalar_drive_0",
        new HwBitVectorType(8), AllowAlias: false)],
    Timing: new HwTimingContract(0, 1),
    ContractOverflow: HwOverflowMode.Wrap,
    ContractFaults: HwFaultSemantics.None,
    OperationMeanings: new Dictionary<string, BehavioralHwirOperationMeaning>(StringComparer.Ordinal),
    SourceOrigin: new HwSourceOrigin("synthetic-only", new string('0', 40), "synthetic/ScalarIdentity.cs",
        "SyntheticMultiResultFixture", "Fixture", "ScalarIdentity", fixtureHash, HwSourceRole.Primary),
    Toolchain: new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "synthetic-test", "5.12.0.0"),
    Evidence: []);
BehavioralFunctionHwirMaterializationResult scalarMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureScalarBoundary, scalarMaterializationOptions);
Require(scalarMaterialization.Accepted && scalarMaterialization.Design is not null,
    "Common materializer refused the scalar one-result boundary: " + scalarMaterialization.Refusal);
HwValidationResult scalarMaterializedValidation = hwirValidator.Validate(scalarMaterialization.Design!);
Require(scalarMaterializedValidation.Accepted && scalarMaterializedValidation.Validated is not null,
    "Common materializer scalar one-result output failed HWIR validation: " +
    string.Join(", ", scalarMaterializedValidation.Diagnostics.Select(diagnostic =>
        diagnostic.Code + ":" + diagnostic.Message)));
byte[] scalarCanonicalHwirBytes = canonicalSerializer.Serialize(scalarMaterializedValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-scalar-single-result.hwir.json"),
    scalarCanonicalHwirBytes);
HwValidationResult scalarRoundTripValidation = hwirValidator.Validate(
    canonicalSerializer.Deserialize(scalarCanonicalHwirBytes));
Require(scalarRoundTripValidation.Accepted && scalarRoundTripValidation.Validated is not null &&
        canonicalSerializer.Serialize(scalarRoundTripValidation.Validated).AsSpan()
            .SequenceEqual(scalarCanonicalHwirBytes),
    "Common materializer scalar one-result output did not round-trip canonically.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateScalarHwir =
    CompileHwirEvaluator(scalarMaterializedValidation.Validated!.Design.Modules.Single());
long scalarComparisons = 0;
for (int scalarValue = 0; scalarValue <= byte.MaxValue; scalarValue++)
{
    IReadOnlyDictionary<string, ulong> scalarValues = evaluateScalarHwir(
        new Dictionary<string, ulong>(StringComparer.Ordinal) { ["value"] = (ulong)scalarValue });
    Require(scalarValues["result"] == (byte)scalarValue,
        $"Common materializer scalar result mismatch for {scalarValue}.");
    scalarComparisons++;
}
Require(scalarComparisons == 256, "Common scalar one-result materializer did not exhaust the byte domain.");

BehavioralControlFlowIrResult cfgBuilt = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildDirectBranchReturns(compilation, Method(compilation, "SelectBranch"));
Require(cfgBuilt.Accepted, "Expected multi-return CFG boundary fixture to lower: " + cfgBuilt.RefusalReason);
BehavioralScalarControlFlowFunction cfgFunction = cfgBuilt.Function!;
BehavioralBasicBlock[] cfgReturnBlocks = cfgFunction.Blocks
    .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.Return).ToArray();
BehavioralFunctionBoundary cfgBoundary =
    BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(cfgFunction);
Require(cfgBoundary.ExactSymbol == cfgFunction.ExactSymbol &&
        cfgBoundary.SemanticTextSha256 == cfgFunction.SemanticTextSha256 &&
        cfgBoundary.Parameters.Select(parameter => (parameter.Ordinal, parameter.Type))
            .SequenceEqual(cfgFunction.Parameters.Select((type, ordinal) => (ordinal, type))) &&
        cfgBoundary.Results is [{ Ordinal: 0, Name: "return" }] &&
        cfgBoundary.Results[0].Type == cfgFunction.ReturnType &&
        cfgBoundary.Selectors.Select(selector => (selector.ResultOrdinal, selector.BlockId, selector.Value))
            .SequenceEqual(cfgReturnBlocks.Select(block => (0, (string?)block.Id, block.Terminator.ReturnValue!))) &&
        cfgBoundary.Selectors.Count == cfgReturnBlocks.Length,
    "CFG result projection did not preserve identity or each ordered return-site selector.");
Require(cfgBoundary.Body.EntryBlock == cfgFunction.EntryBlock &&
        cfgBoundary.Body.EffectStatus == BehavioralFunctionEffectStatus.NotEstablished &&
        cfgBoundary.Body.Blocks.Select(block => block.Id).SequenceEqual(cfgFunction.Blocks.Select(block => block.Id)) &&
        cfgBoundary.Body.BlockArguments.Count == cfgFunction.BlockArguments.Count &&
        cfgBoundary.Body.BlockArguments.Zip(cfgFunction.BlockArguments)
            .All(pair => SameBlockArgument(pair.First, pair.Second)) &&
        cfgBoundary.Body.Blocks.Zip(cfgFunction.Blocks).All(pair =>
            pair.First.Instructions.Count == pair.Second.Instructions.Count &&
            pair.First.Instructions.Zip(pair.Second.Instructions).All(instructionPair =>
                SameInstruction(instructionPair.First, instructionPair.Second)) &&
            pair.First.TerminatorKind == pair.Second.Terminator.Kind &&
            pair.First.Condition == pair.Second.Terminator.Condition &&
            pair.First.TrueTarget == pair.Second.Terminator.TrueTarget &&
            pair.First.FalseTarget == pair.Second.Terminator.FalseTarget &&
            pair.First.ReturnValues.SequenceEqual(pair.Second.Terminator.Kind == BehavioralTerminatorKind.Return &&
                pair.Second.Terminator.ReturnValue is not null ? [pair.Second.Terminator.ReturnValue] : [])),
    "Common CFG body must retain block order, instructions, terminator control flow, return values, and block arguments.");
BehavioralFunctionBoundary syntheticPureCfgBoundary = cfgBoundary with
{
    Body = cfgBoundary.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
};
var cfgMaterializationOptions = diagnosticMaterializationOptions with
{
    ModuleId = "synthetic_branch_cfg",
    ModuleName = "synthetic_branch_cfg",
    SemanticId = "synthetic-only.SelectBranch",
    OrderedInputPorts = ["choose", "left", "right"],
    OrderedOutputs = [new BehavioralHwirOutputBinding(0, "return", "result", "cfg_drive_result",
        new HwBitVectorType(8), AllowAlias: false)],
    OperationMeanings = new Dictionary<string, BehavioralHwirOperationMeaning>(StringComparer.Ordinal)
};
BehavioralFunctionHwirMaterializationResult cfgMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureCfgBoundary, cfgMaterializationOptions);
Require(cfgMaterialization.Accepted && cfgMaterialization.Design is not null,
    "Common materializer refused a pure acyclic single-result CFG: " + cfgMaterialization.Refusal);
HwValidationResult cfgHwirValidation = hwirValidator.Validate(cfgMaterialization.Design!);
Require(cfgHwirValidation.Accepted && cfgHwirValidation.Validated is not null,
    "Acyclic CFG materialization failed canonical HWIR validation: " +
    string.Join(", ", cfgHwirValidation.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
Require(cfgMaterialization.Design!.Modules.Single().Nodes.Count(IsSelectMux) >= 1,
    "Acyclic branch CFG did not produce an HWIR mux.");
// Synthetic-only multi-result CFG boundary: two return tuples share the same branch guards.
IMethodSymbol tupleCfgMethod = Method(compilation, "SelectBranchWithFlag");
string tupleCfgSyntax = tupleCfgMethod.DeclaringSyntaxReferences.Single().GetSyntax().ToFullString();
string cfgChooseValue = cfgFunction.Blocks.SelectMany(block => block.Instructions)
    .Single(instruction => instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 0).Result;
BehavioralFunctionBoundary tupleCfgBoundary = syntheticPureCfgBoundary with
{
    ExactSymbol = tupleCfgMethod.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
    SemanticTextSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tupleCfgSyntax))).ToLowerInvariant(),
    Results =
    [
        new BehavioralFunctionResult(0, "Selected", new BehavioralScalarType("byte", 8, false, false)),
        new BehavioralFunctionResult(1, "TookTrue", new BehavioralScalarType("bool", 1, false, true))
    ],
    Selectors = cfgReturnBlocks.SelectMany(block => new[]
    {
        new BehavioralFunctionResultSelector(0, block.Id, block.Terminator.ReturnValue!),
        new BehavioralFunctionResultSelector(1, block.Id, cfgChooseValue)
    }).ToArray(),
    Body = syntheticPureCfgBoundary.Body with
    {
        Blocks = syntheticPureCfgBoundary.Body.Blocks.Select(block => block.TerminatorKind == BehavioralTerminatorKind.Return
            ? block with { ReturnValues = [block.ReturnValues[0], cfgChooseValue] }
            : block).ToArray()
    }
};
var tupleCfgOptions = cfgMaterializationOptions with
{
    ModuleId = "synthetic_tuple_cfg",
    ModuleName = "synthetic_tuple_cfg",
    SemanticId = "synthetic-only.SelectBranchWithFlag",
    OrderedOutputs =
    [
        new BehavioralHwirOutputBinding(0, "Selected", "selected", "tuple_cfg_drive_selected",
            new HwBitVectorType(8), AllowAlias: false),
        new BehavioralHwirOutputBinding(1, "TookTrue", "took_true", "tuple_cfg_drive_took_true",
            new HwBitVectorType(1), AllowAlias: false)
    ]
};
BehavioralFunctionHwirMaterializationResult tupleCfgMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(tupleCfgBoundary, tupleCfgOptions);
Require(tupleCfgMaterialization.Accepted && tupleCfgMaterialization.Design is not null,
    "Common materializer refused a synthetic pure multi-result CFG: " + tupleCfgMaterialization.Refusal);
HwValidationResult tupleCfgValidation = hwirValidator.Validate(tupleCfgMaterialization.Design!);
Require(tupleCfgValidation.Accepted && tupleCfgValidation.Validated is not null,
    "Synthetic multi-result CFG HWIR failed canonical validation: " +
    string.Join(", ", tupleCfgValidation.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
Require(tupleCfgValidation.Validated!.Design.Modules.Single().Ports
            .Where(port => port.Direction == HwPortDirection.Output).Select(port => (port.Name, port.Type.Width))
            .SequenceEqual(new[] { ("selected", 8), ("took_true", 1) }) &&
        tupleCfgValidation.Validated.Design.Modules.Single().Nodes.Count(IsSelectMux) >= 2,
    "Multi-result CFG did not preserve ordered outputs and independently materialize return muxes.");
byte[] tupleCfgCanonicalBytes = canonicalSerializer.Serialize(tupleCfgValidation.Validated);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-multi-result-cfg.hwir.json"),
    tupleCfgCanonicalBytes);
HwValidationResult tupleCfgRoundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(tupleCfgCanonicalBytes));
Require(tupleCfgRoundTrip.Accepted && tupleCfgRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(tupleCfgRoundTrip.Validated).AsSpan().SequenceEqual(tupleCfgCanonicalBytes),
    "Synthetic multi-result CFG HWIR did not round-trip canonically.");
var malformedTupleBoundary = tupleCfgBoundary with
{
    Selectors = tupleCfgBoundary.Selectors.Where(selector => selector.ResultOrdinal != 1 || selector.BlockId != cfgReturnBlocks[0].Id).ToArray()
};
BehavioralFunctionHwirMaterializationResult malformedTupleMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(malformedTupleBoundary, tupleCfgOptions);
Require(!malformedTupleMaterialization.Accepted && malformedTupleMaterialization.Refusal ==
        "CFG result selectors must bind every result exactly once at every return site.",
    "Multi-result CFG selector mutation changed its exact fail-closed refusal.");
BehavioralFunctionResultSelector[] duplicateTupleSelectors = tupleCfgBoundary.Selectors.ToArray();
duplicateTupleSelectors[1] = duplicateTupleSelectors[0];
BehavioralFunctionHwirMaterializationResult duplicateTupleSelectorCoordinates =
    BehavioralFunctionHwirMaterializer.Materialize(tupleCfgBoundary with
    {
        Selectors = duplicateTupleSelectors
    }, tupleCfgOptions);
Require(!duplicateTupleSelectorCoordinates.Accepted && duplicateTupleSelectorCoordinates.Refusal ==
        "CFG result selectors must bind every result exactly once at every return site.",
    "CFG duplicate selector coordinates changed their exact fail-closed refusal.");
var duplicatedFlagType = new BehavioralScalarType("bool", 1, false, true);
const string duplicatedFlagValue = "choose_value";
BehavioralFunctionBoundary duplicatedFlagBoundary = new(
    Method(compilation, "SelectDuplicatedFlags").ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        Method(compilation, "SelectDuplicatedFlags").DeclaringSyntaxReferences.Single().GetSyntax().ToFullString())))
        .ToLowerInvariant(),
    [new BehavioralFunctionParameter(0, duplicatedFlagType)],
    [new BehavioralFunctionResult(0, "First", duplicatedFlagType),
     new BehavioralFunctionResult(1, "Second", duplicatedFlagType)],
    [
        new BehavioralFunctionResultSelector(0, "return_true", duplicatedFlagValue),
        new BehavioralFunctionResultSelector(1, "return_true", duplicatedFlagValue),
        new BehavioralFunctionResultSelector(0, "return_false", duplicatedFlagValue),
        new BehavioralFunctionResultSelector(1, "return_false", duplicatedFlagValue)
    ],
    new BehavioralFunctionBody("entry",
    [
        new BehavioralFunctionBodyBlock("entry",
            [new BehavioralInstruction(duplicatedFlagValue, BehavioralOpcode.Argument, [], duplicatedFlagType,
                null, new BehavioralOrigin("synthetic-SelectDuplicatedFlags", 0, 1), ArgumentOrdinal: 0)],
            BehavioralTerminatorKind.ConditionalBranch, duplicatedFlagValue, "return_true", "return_false", []),
        new BehavioralFunctionBodyBlock("return_true", [], BehavioralTerminatorKind.Return, null, null, null,
            [duplicatedFlagValue, duplicatedFlagValue]),
        new BehavioralFunctionBodyBlock("return_false", [], BehavioralTerminatorKind.Return, null, null, null,
            [duplicatedFlagValue, duplicatedFlagValue])
    ], [], BehavioralFunctionEffectStatus.ProvenPure));
var duplicatedFlagOptions = tupleCfgOptions with
{
    ModuleId = "synthetic_duplicated_flag_cfg",
    ModuleName = "synthetic_duplicated_flag_cfg",
    SemanticId = "synthetic-only.SelectDuplicatedFlags",
    OrderedInputPorts = ["choose"],
    OrderedOutputs =
    [
        new BehavioralHwirOutputBinding(0, "First", "first", "duplicated_cfg_drive_first",
            new HwBitVectorType(1), AllowAlias: false),
        new BehavioralHwirOutputBinding(1, "Second", "second", "duplicated_cfg_drive_second",
            new HwBitVectorType(1), AllowAlias: false)
    ]
};
BehavioralFunctionHwirMaterializationResult duplicateNoOptIn =
    BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary, duplicatedFlagOptions);
Require(!duplicateNoOptIn.Accepted && duplicateNoOptIn.Refusal ==
        "Aliased results require explicit opt-in on every ordered output binding at each return site.",
    "Multi-result CFG did not preserve the exact fail-closed refusal for an unapproved within-site alias.");
var oneDuplicateOptIn = duplicatedFlagOptions with
{
    OrderedOutputs = [duplicatedFlagOptions.OrderedOutputs[0] with { AllowAlias = true },
        duplicatedFlagOptions.OrderedOutputs[1]]
};
Require(!BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary, oneDuplicateOptIn).Accepted,
    "Multi-result CFG accepted an alias when only one participating output opted in.");
var bothDuplicateOptIn = duplicatedFlagOptions with
{
    OrderedOutputs = duplicatedFlagOptions.OrderedOutputs.Select(output => output with { AllowAlias = true }).ToArray()
};
BehavioralFunctionHwirMaterializationResult duplicateAliasMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary, bothDuplicateOptIn);
Require(duplicateAliasMaterialization.Accepted && duplicateAliasMaterialization.Design is not null,
    "Multi-result CFG refused a same-site alias with explicit opt-in on both outputs: " +
    duplicateAliasMaterialization.Refusal);
HwValidationResult duplicateAliasValidation = hwirValidator.Validate(duplicateAliasMaterialization.Design!);
Require(duplicateAliasValidation.Accepted && duplicateAliasValidation.Validated is not null,
    "Opted-in same-site alias HWIR failed canonical validation.");
HwModule duplicateAliasModule = duplicateAliasValidation.Validated!.Design.Modules.Single();
HwOutputDriveNode[] duplicateAliasDrives = duplicateAliasModule.Nodes.OfType<HwOutputDriveNode>().ToArray();
Require(duplicateAliasDrives.Length == 2 &&
        duplicateAliasDrives.Select(drive => drive.Id).Distinct(StringComparer.Ordinal).Count() == 2 &&
        duplicateAliasModule.Ports.Where(port => port.Direction == HwPortDirection.Output)
            .Select(port => (port.Name, port.Type.Width)).SequenceEqual(new[] { ("first", 1), ("second", 1) }),
    "Within-site alias did not preserve ordered distinct output ports and drive IDs.");
byte[] duplicateAliasCanonicalBytes = canonicalSerializer.Serialize(duplicateAliasValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-duplicated-alias-cfg.hwir.json"),
    duplicateAliasCanonicalBytes);
HwValidationResult duplicateAliasRoundTrip = hwirValidator.Validate(
    canonicalSerializer.Deserialize(duplicateAliasCanonicalBytes));
Require(duplicateAliasRoundTrip.Accepted && duplicateAliasRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(duplicateAliasRoundTrip.Validated).AsSpan()
            .SequenceEqual(duplicateAliasCanonicalBytes),
    "Opted-in same-site alias HWIR did not round-trip canonically.");
Require(!BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary,
        bothDuplicateOptIn with
        {
            OrderedOutputs = [bothDuplicateOptIn.OrderedOutputs[1], bothDuplicateOptIn.OrderedOutputs[0]]
        }).Accepted,
    "Multi-result CFG accepted output bindings in the wrong result order.");
BehavioralFunctionBodyBlock[] malformedTupleBlocks = duplicatedFlagBoundary.Body.Blocks.Select(block =>
    block.Id == "return_true" ? block with { ReturnValues = [duplicatedFlagValue] } : block).ToArray();
BehavioralFunctionHwirMaterializationResult malformedReturnTupleMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary with
        { Body = duplicatedFlagBoundary.Body with { Blocks = malformedTupleBlocks } }, bothDuplicateOptIn);
Require(!malformedReturnTupleMaterialization.Accepted && malformedReturnTupleMaterialization.Refusal ==
        "Every CFG return block must select one nonempty value for each ordered result.",
    "Multi-result CFG return tuple arity mutation changed its exact fail-closed refusal.");
BehavioralFunctionHwirMaterializationResult malformedReturnSelectorMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary with
        { Selectors = duplicatedFlagBoundary.Selectors.Select(selector => selector.BlockId == "return_true" &&
            selector.ResultOrdinal == 1 ? selector with { Value = "foreign_value" } : selector).ToArray() },
        bothDuplicateOptIn);
Require(!malformedReturnSelectorMaterialization.Accepted && malformedReturnSelectorMaterialization.Refusal ==
        "CFG result selectors must bind every result exactly once at every return site.",
    "Multi-result CFG return selector mutation changed its exact fail-closed refusal.");
BehavioralFunctionHwirMaterializationResult malformedCfgResultSignature =
    BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary with
        { Results = [duplicatedFlagBoundary.Results[0],
            duplicatedFlagBoundary.Results[1] with { Name = "" }] },
        bothDuplicateOptIn);
Require(!malformedCfgResultSignature.Accepted && malformedCfgResultSignature.Refusal ==
        "CFG result ordinals, names, or scalar types are unsupported.",
    "Multi-result CFG result signature mutation changed its exact fail-closed refusal.");
BehavioralFunctionHwirMaterializationResult mismatchedCfgResultBinding =
    BehavioralFunctionHwirMaterializer.Materialize(duplicatedFlagBoundary with
        { Results = [duplicatedFlagBoundary.Results[0],
            duplicatedFlagBoundary.Results[1] with { Type = new BehavioralScalarType("byte", 8, false, false) }] },
        bothDuplicateOptIn);
Require(!mismatchedCfgResultBinding.Accepted && mismatchedCfgResultBinding.Refusal ==
        "CFG needs ordered formal ports and exactly one explicit result/output binding.",
    "Multi-result CFG output binding mismatch changed its exact fail-closed refusal.");
var duplicateAliasEvaluator = CompileHwirEvaluator(duplicateAliasRoundTrip.Validated!.Design.Modules.Single());
BehavioralBasicBlock[] malformedCfgBlocks = cfgFunction.Blocks.Select(block =>
    block.Id == cfgReturnBlocks[0].Id
        ? block with { Terminator = block.Terminator with { ReturnValue = null } }
        : block).ToArray();
bool missingCfgValueRefused = false;
try
{
    _ = BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(cfgFunction with { Blocks = malformedCfgBlocks });
}
catch (InvalidDataException exception) when (exception.Message.Contains(
           "value at every return block", StringComparison.Ordinal))
{
    missingCfgValueRefused = true;
}
Require(missingCfgValueRefused, "CFG boundary accepted a return site with no result value.");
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
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateGenericHwir =
    CompileHwirEvaluator(genericHwirValidation.Validated!.Design.Modules.Single());
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateSwappedHwir =
    CompileHwirEvaluator(swappedFlagValidation.Validated!.Design.Modules.Single());
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateInvertedCarryHwir =
    CompileHwirEvaluator(invertedCarryValidation.Validated!.Design.Modules.Single());
string[] outputNames = ["result", "cy", "ac", "z", "s", "p"];

Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(fixturePe));
var oracle = assembly.GetType("Fixture")!.GetMethod("AddWithFlags")!
    .CreateDelegate<Func<byte, byte, bool, (byte Result, bool Carry, bool AuxCarry, bool Zero, bool Sign, bool Parity)>>();
var selectBranchOracle = assembly.GetType("Fixture")!.GetMethod("SelectBranch")!
    .CreateDelegate<Func<bool, byte, byte, byte>>();
var selectBranchWithFlagOracle = assembly.GetType("Fixture")!.GetMethod("SelectBranchWithFlag")!
    .CreateDelegate<Func<bool, byte, byte, (byte Selected, bool TookTrue)>>();
var selectTwoReturnsOracle = assembly.GetType("Fixture")!.GetMethod("SelectTwoReturns")!
    .CreateDelegate<Func<bool, byte, byte, (byte Selected, bool TookTrue)>>();
var duplicateAliasOracle = assembly.GetType("Fixture")!.GetMethod("SelectDuplicatedFlags")!
    .CreateDelegate<Func<bool, (bool First, bool Second)>>();
var selectThreeOracle = assembly.GetType("Fixture")!.GetMethod("SelectThree")!
    .CreateDelegate<Func<bool, bool, byte, byte, byte, byte>>();
var selectedCarryOracle = assembly.GetType("Fixture")!.GetMethod("AddWithSelectedCarry")!
    .CreateDelegate<Func<byte, byte, bool, (byte Result, bool Carry, bool AuxCarry, bool Zero, bool Sign, bool Parity)>>();

// Held-out composition: a branch selects a carry-in through a join argument; one common typed
// arithmetic/flags body then produces six ordered results. This is manually assembled synthetic
// BIR, not extraction or equivalence evidence for emu8080.Ops.ADC.
IMethodSymbol selectedCarryMethod = Method(compilation, "AddWithSelectedCarry");
SyntaxNode selectedCarryDeclaration = selectedCarryMethod.DeclaringSyntaxReferences.Single().GetSyntax();
SemanticModel selectedCarrySemanticModel = compilation.GetSemanticModel(selectedCarryDeclaration.SyntaxTree);
if (selectedCarrySemanticModel.GetOperation(selectedCarryDeclaration) is not IMethodBodyOperation selectedCarryBody)
    throw new InvalidOperationException("Roslyn did not produce the selected-carry method body for flow-capture refusal checks.");
ControlFlowGraph selectedCarryCfg = ControlFlowGraph.Create(selectedCarryBody);
IFlowCaptureReferenceOperation selectedCaptureReference = selectedCarryCfg.Blocks
    .SelectMany(BlockOperationRoots).SelectMany(DescendantsAndSelf)
    .OfType<IFlowCaptureReferenceOperation>().FirstOrDefault() ??
    throw new InvalidOperationException("Selected-carry CFG did not contain a flow-capture reference.");
string CaptureOnlyEmitter(BehavioralOpcode opcode, IReadOnlyList<string> operands,
    BehavioralScalarType type, IOperation origin, BigInteger? constant, int? argumentOrdinal,
    BehavioralConversionKind? conversionKind) => "unused_capture_value";
BehavioralScalarType selectedCaptureType = RoslynBehavioralScalarBuilder.ScalarType(selectedCaptureReference.Type) ??
    throw new InvalidOperationException("Selected-carry flow-capture reference has no supported scalar type.");
var noCaptures = new Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>();
bool missingCaptureRefused = false;
try
{
    _ = new BehavioralScalarExpressionLowerer(CaptureOnlyEmitter,
        new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default),
        new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default), CancellationToken.None,
        noCaptures).Lower(selectedCaptureReference);
}
catch (BehavioralExpressionRefusalException exception)
{
    missingCaptureRefused = exception.Message.Contains("unavailable", StringComparison.Ordinal);
}
Require(missingCaptureRefused, "Shared expression lowerer did not refuse a missing flow-capture definition.");
BehavioralScalarType wrongCaptureType = selectedCaptureType.IsBoolean
    ? new BehavioralScalarType("byte", 8, false, false)
    : new BehavioralScalarType("bool", 1, false, true);
var wrongTypedCaptures = new Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>
{
    [selectedCaptureReference.Id] = ("wrong_typed_capture", wrongCaptureType)
};
bool wrongCaptureTypeRefused = false;
try
{
    _ = new BehavioralScalarExpressionLowerer(CaptureOnlyEmitter,
        new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default),
        new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default), CancellationToken.None,
        wrongTypedCaptures).Lower(selectedCaptureReference);
}
catch (BehavioralExpressionRefusalException exception)
{
    wrongCaptureTypeRefused = exception.Message.Contains("does not match", StringComparison.Ordinal);
}
Require(wrongCaptureTypeRefused, "Shared expression lowerer did not refuse a wrong-typed flow-capture definition.");
string selectedCarrySyntax = selectedCarryMethod.DeclaringSyntaxReferences.Single().GetSyntax().ToFullString();
string selectedCarrySemanticHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(selectedCarrySyntax)));
var boolType = new BehavioralScalarType("bool", 1, false, true);
var byteType = new BehavioralScalarType("byte", 8, false, false);
var intType = new BehavioralScalarType("int", 32, true, false);
var selectedCarryInstructions = new List<BehavioralInstruction>();
var selectedCarryOrigin = new BehavioralOrigin("synthetic-AddWithSelectedCarry", 0, selectedCarrySyntax.Length);
void AddSelectedCarryArgument(string id, int ordinal, BehavioralScalarType type) =>
    selectedCarryInstructions.Add(new(id, BehavioralOpcode.Argument, [], type, null, selectedCarryOrigin,
        ArgumentOrdinal: ordinal));
void AddSelectedCarryConstant(string id, BigInteger value, BehavioralScalarType type) =>
    selectedCarryInstructions.Add(new(id, BehavioralOpcode.Constant, [], type, value, selectedCarryOrigin));
void AddSelectedCarryOperation(string id, BehavioralOpcode opcode, BehavioralScalarType type,
    params string[] operands) => selectedCarryInstructions.Add(new(id, opcode, operands, type, null,
        selectedCarryOrigin));

AddSelectedCarryArgument("a", 0, byteType);
AddSelectedCarryArgument("b", 1, byteType);
AddSelectedCarryArgument("choose_carry", 2, boolType);
AddSelectedCarryConstant("carry_true", BigInteger.One, boolType);
AddSelectedCarryConstant("carry_false", BigInteger.Zero, boolType);
AddSelectedCarryOperation("a_i32", BehavioralOpcode.Convert, intType, "a");
selectedCarryInstructions[^1] = selectedCarryInstructions[^1] with { ConversionKind = BehavioralConversionKind.ZeroExtend };
AddSelectedCarryOperation("b_i32", BehavioralOpcode.Convert, intType, "b");
selectedCarryInstructions[^1] = selectedCarryInstructions[^1] with { ConversionKind = BehavioralConversionKind.ZeroExtend };
AddSelectedCarryOperation("carry_i32", BehavioralOpcode.Convert, intType, "carry_phi");
selectedCarryInstructions[^1] = selectedCarryInstructions[^1] with { ConversionKind = BehavioralConversionKind.ZeroExtend };
AddSelectedCarryOperation("partial_sum", BehavioralOpcode.Add, intType, "a_i32", "b_i32");
AddSelectedCarryOperation("total", BehavioralOpcode.Add, intType, "partial_sum", "carry_i32");
AddSelectedCarryOperation("result_byte", BehavioralOpcode.Convert, byteType, "total");
selectedCarryInstructions[^1] = selectedCarryInstructions[^1] with { ConversionKind = BehavioralConversionKind.Truncate };
AddSelectedCarryConstant("int_255", new BigInteger(255), intType);
AddSelectedCarryOperation("carry_out", BehavioralOpcode.GreaterThan, boolType, "total", "int_255");
AddSelectedCarryConstant("int_15", new BigInteger(15), intType);
AddSelectedCarryOperation("a_nibble", BehavioralOpcode.BitwiseAnd, intType, "a_i32", "int_15");
AddSelectedCarryOperation("b_nibble", BehavioralOpcode.BitwiseAnd, intType, "b_i32", "int_15");
AddSelectedCarryOperation("nibble_partial", BehavioralOpcode.Add, intType, "a_nibble", "b_nibble");
AddSelectedCarryOperation("nibble_total", BehavioralOpcode.Add, intType, "nibble_partial", "carry_i32");
AddSelectedCarryOperation("aux_carry", BehavioralOpcode.GreaterThan, boolType, "nibble_total", "int_15");
AddSelectedCarryConstant("byte_zero", BigInteger.Zero, byteType);
AddSelectedCarryOperation("zero", BehavioralOpcode.Equal, boolType, "result_byte", "byte_zero");
AddSelectedCarryOperation("result_i32", BehavioralOpcode.Convert, intType, "result_byte");
selectedCarryInstructions[^1] = selectedCarryInstructions[^1] with { ConversionKind = BehavioralConversionKind.ZeroExtend };
AddSelectedCarryConstant("int_128", new BigInteger(128), intType);
AddSelectedCarryOperation("sign_bits", BehavioralOpcode.BitwiseAnd, intType, "result_i32", "int_128");
AddSelectedCarryConstant("int_zero", BigInteger.Zero, intType);
AddSelectedCarryOperation("sign", BehavioralOpcode.NotEqual, boolType, "sign_bits", "int_zero");
AddSelectedCarryConstant("int_one", BigInteger.One, intType);
string[] parityBits = new string[8];
for (int bit = 0; bit < parityBits.Length; bit++)
{
    string shifted = "result_i32";
    if (bit != 0)
    {
        string shiftAmount = "shift_" + bit;
        AddSelectedCarryConstant(shiftAmount, new BigInteger(bit), intType);
        shifted = "result_shift_" + bit;
        AddSelectedCarryOperation(shifted, BehavioralOpcode.ShiftRight, intType, "result_i32", shiftAmount);
    }
    parityBits[bit] = "parity_bit_" + bit;
    AddSelectedCarryOperation(parityBits[bit], BehavioralOpcode.BitwiseAnd, intType, shifted, "int_one");
}
string parityFoldValue = parityBits[0];
for (int bit = 1; bit < parityBits.Length; bit++)
{
    string next = "parity_fold_" + bit;
    AddSelectedCarryOperation(next, BehavioralOpcode.BitwiseXor, intType, parityFoldValue, parityBits[bit]);
    parityFoldValue = next;
}
AddSelectedCarryOperation("parity", BehavioralOpcode.Equal, boolType, parityFoldValue, "int_zero");

var selectedCarryResults = new[]
{
    new BehavioralFunctionResult(0, "Result", byteType),
    new BehavioralFunctionResult(1, "Carry", boolType),
    new BehavioralFunctionResult(2, "AuxCarry", boolType),
    new BehavioralFunctionResult(3, "Zero", boolType),
    new BehavioralFunctionResult(4, "Sign", boolType),
    new BehavioralFunctionResult(5, "Parity", boolType)
};
string[] selectedCarryReturnValues = ["result_byte", "carry_out", "aux_carry", "zero", "sign", "parity"];
BehavioralFunctionBoundary selectedCarryBoundary = new(
    selectedCarryMethod.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), selectedCarrySemanticHash,
    [new(0, byteType), new(1, byteType), new(2, boolType)], selectedCarryResults,
    selectedCarryReturnValues.Select((value, ordinal) => new BehavioralFunctionResultSelector(ordinal, "join", value)).ToArray(),
    new BehavioralFunctionBody("entry",
    [
        new BehavioralFunctionBodyBlock("entry", selectedCarryInstructions.Take(3).ToArray(),
            BehavioralTerminatorKind.ConditionalBranch, "choose_carry", "carry_one", "carry_zero", []),
        new BehavioralFunctionBodyBlock("carry_one", [selectedCarryInstructions[3]],
            BehavioralTerminatorKind.Branch, null, "join", null, []),
        new BehavioralFunctionBodyBlock("carry_zero", [selectedCarryInstructions[4]],
            BehavioralTerminatorKind.Branch, null, "join", null, []),
        new BehavioralFunctionBodyBlock("join", selectedCarryInstructions.Skip(5).ToArray(),
            BehavioralTerminatorKind.Return, null, null, null, selectedCarryReturnValues)
    ],
    [new BehavioralBlockArgument("carry_phi", "join", boolType,
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["carry_one"] = "carry_true",
            ["carry_zero"] = "carry_false"
        })], BehavioralFunctionEffectStatus.ProvenPure));
var selectedCarryOptions = diagnosticMaterializationOptions with
{
    ModuleId = "synthetic_selected_carry_alu",
    ModuleName = "synthetic_selected_carry_alu",
    SemanticId = "synthetic-only.AddWithSelectedCarry",
    OrderedInputPorts = ["a", "b", "choose_carry"],
    OrderedOutputs = orderedOutputBindings.Select(binding => new BehavioralHwirOutputBinding(binding.Ordinal,
        binding.ReturnName, binding.PortName, "selected_carry_drive_" + binding.Ordinal,
        binding.Type, AllowAlias: false)).ToArray(),
    OperationMeanings = selectedCarryInstructions
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal),
    SourceOrigin = new HwSourceOrigin("synthetic-only", new string('0', 40),
        "synthetic/AddWithSelectedCarry.cs", "SyntheticMultiResultFixture", "Fixture", "AddWithSelectedCarry",
        fixtureHash, HwSourceRole.Primary)
};
BehavioralFunctionHwirMaterializationResult selectedCarryMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(selectedCarryBoundary, selectedCarryOptions);
Require(selectedCarryMaterialization.Accepted && selectedCarryMaterialization.Design is not null,
    "Generic materializer refused held-out branch-join arithmetic/flags composition: " + selectedCarryMaterialization.Refusal);
HwValidationResult selectedCarryValidation = hwirValidator.Validate(selectedCarryMaterialization.Design!);
Require(selectedCarryValidation.Accepted && selectedCarryValidation.Validated is not null,
    "Held-out branch-join ALU HWIR failed canonical validation: " +
    string.Join(", ", selectedCarryValidation.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
byte[] selectedCarryCanonicalBytes = canonicalSerializer.Serialize(selectedCarryValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-selected-carry-cfg.hwir.json"),
    selectedCarryCanonicalBytes);
HwValidationResult selectedCarryRoundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(selectedCarryCanonicalBytes));
Require(selectedCarryRoundTrip.Accepted && selectedCarryRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(selectedCarryRoundTrip.Validated).AsSpan().SequenceEqual(selectedCarryCanonicalBytes),
    "Held-out branch-join ALU HWIR did not round-trip canonically.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateSelectedCarryHwir =
    CompileHwirEvaluator(selectedCarryRoundTrip.Validated!.Design.Modules.Single());
BehavioralFunctionResultSelector[] missingSelectedCarrySelector = selectedCarryBoundary.Selectors
    .Where(selector => selector.ResultOrdinal != 1).ToArray();
Require(!BehavioralFunctionHwirMaterializer.Materialize(selectedCarryBoundary with
    { Selectors = missingSelectedCarrySelector }, selectedCarryOptions).Accepted,
    "Held-out branch-join CFG accepted an incomplete ordered result selector set.");
var permutedSelectedCarryOutputs = selectedCarryOptions.OrderedOutputs.ToArray();
(permutedSelectedCarryOutputs[1], permutedSelectedCarryOutputs[2]) =
    (permutedSelectedCarryOutputs[2], permutedSelectedCarryOutputs[1]);
Require(!BehavioralFunctionHwirMaterializer.Materialize(selectedCarryBoundary,
    selectedCarryOptions with { OrderedOutputs = permutedSelectedCarryOutputs }).Accepted,
    "Held-out branch-join CFG accepted a swapped ordered output binding.");
BehavioralBlockArgument selectedCarryPhi = selectedCarryBoundary.Body.BlockArguments.Single();
BehavioralFunctionHwirMaterializationResult swappedCarryMapping =
    BehavioralFunctionHwirMaterializer.Materialize(selectedCarryBoundary with
    {
        Body = selectedCarryBoundary.Body with
        {
            BlockArguments = [selectedCarryPhi with
            {
                IncomingByPredecessor = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["carry_one"] = "carry_false",
                    ["carry_zero"] = "carry_true"
                }
            }]
        }
    }, selectedCarryOptions);
Require(swappedCarryMapping.Accepted && swappedCarryMapping.Design is not null,
    "Complete same-typed carry mapping permutation should remain structurally valid for oracle detection: " +
    swappedCarryMapping.Refusal);
HwValidationResult swappedCarryMappingValidation = hwirValidator.Validate(swappedCarryMapping.Design!);
Require(swappedCarryMappingValidation.Accepted && swappedCarryMappingValidation.Validated is not null,
    "Swapped carry mapping mutation should remain valid HWIR for semantic detection.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateSwappedSelectedCarryHwir =
    CompileHwirEvaluator(swappedCarryMappingValidation.Validated!.Design.Modules.Single());
bool selectedCarryMappingMutationDetected = false;
long selectedCarryComparisons = 0;
for (int aValue = 0; aValue <= byte.MaxValue; aValue++)
for (int bValue = 0; bValue <= byte.MaxValue; bValue++)
for (int choose = 0; choose < 2; choose++)
{
    byte aValueByte = (byte)aValue;
    byte bValueByte = (byte)bValue;
    bool chooseCarry = choose != 0;
    var expected = selectedCarryOracle(aValueByte, bValueByte, chooseCarry);
    var independent = IndependentOracle(aValueByte, bValueByte, chooseCarry);
    Require(expected == independent,
        $"Compiled selected-carry fixture and independent ALU formula differ for {aValueByte},{bValueByte},{chooseCarry}.");
    var inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose_carry"] = (ulong)choose,
        ["a"] = aValueByte,
        ["b"] = bValueByte
    };
    IReadOnlyDictionary<string, ulong> actual = evaluateSelectedCarryHwir(inputs);
    ulong[] expectedOutputs = [expected.Result, expected.Carry ? 1UL : 0UL,
        expected.AuxCarry ? 1UL : 0UL, expected.Zero ? 1UL : 0UL,
        expected.Sign ? 1UL : 0UL, expected.Parity ? 1UL : 0UL];
    Require(orderedOutputBindings.All(binding => actual[binding.PortName] == expectedOutputs[binding.Ordinal]),
        $"Held-out branch-join ALU HWIR differs from compiled C# oracle for {aValueByte},{bValueByte},{chooseCarry}.");
    if (aValue == 0 && bValue == 0 && choose == 0)
    {
        IReadOnlyDictionary<string, ulong> swappedCarryValues = evaluateSwappedSelectedCarryHwir(inputs);
        selectedCarryMappingMutationDetected = orderedOutputBindings.Any(binding =>
            swappedCarryValues[binding.PortName] != expectedOutputs[binding.Ordinal]);
    }
    selectedCarryComparisons++;
}
Require(selectedCarryComparisons == 131_072 && selectedCarryMappingMutationDetected,
    "Held-out branch-join ALU slice did not exhaust its input domain or detect carry-join mapping mutation.");

// Re-extract the same held-out fixture through Roslyn's shared scalar/multi-result CFG traversal.
BehavioralFunctionBoundaryBuildResult extractedSelectedCarry =
    new RoslynBehavioralScalarControlFlowBuilder().BuildPureMultiResultAssignmentCfg(compilation,
        selectedCarryMethod);
Require(extractedSelectedCarry.Accepted && extractedSelectedCarry.Boundary is not null,
    "Shared Roslyn CFG extractor refused the held-out multi-result method: " + extractedSelectedCarry.RefusalReason);
BehavioralFunctionBoundary extractedSelectedCarryBoundary = extractedSelectedCarry.Boundary!;
var extractedSelectedCarryOptions = selectedCarryOptions with
{
    OperationMeanings = extractedSelectedCarryBoundary.Body.Blocks.SelectMany(block => block.Instructions)
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal)
};
BehavioralFunctionBodyBlock[] extractedReturnBlocks = extractedSelectedCarryBoundary.Body.Blocks
    .Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
bool extractedSymbolMatches = extractedSelectedCarryBoundary.ExactSymbol ==
    selectedCarryMethod.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
bool extractedParametersMatch = extractedSelectedCarryBoundary.Parameters.Select(parameter => parameter.Type)
    .SequenceEqual(selectedCarryBoundary.Parameters.Select(parameter => parameter.Type));
bool extractedResultsMatch = extractedSelectedCarryBoundary.Results.Select(result =>
        (result.Ordinal, result.Name, result.Type))
    .SequenceEqual(selectedCarryBoundary.Results.Select(result => (result.Ordinal, result.Name, result.Type)));
bool extractedReturnValuesMatch = extractedReturnBlocks.Length > 0 && extractedReturnBlocks.All(block =>
    block.ReturnValues.Count == selectedCarryResults.Length);
bool extractedSelectorCountMatches = extractedSelectedCarryBoundary.Selectors.Count ==
    extractedReturnBlocks.Length * selectedCarryResults.Length;
bool extractedSelectorsMatch = extractedSelectedCarryBoundary.Selectors.All(selector =>
    extractedReturnBlocks.Any(block => block.Id == selector.BlockId &&
        selector.ResultOrdinal >= 0 && selector.ResultOrdinal < block.ReturnValues.Count &&
        block.ReturnValues[selector.ResultOrdinal] == selector.Value));
Require(extractedSymbolMatches && extractedParametersMatch && extractedResultsMatch &&
        extractedReturnValuesMatch && extractedSelectorCountMatches && extractedSelectorsMatch,
    $"Roslyn CFG extraction contract mismatch: symbol={extractedSymbolMatches}, parameters={extractedParametersMatch}, " +
    $"results={extractedResultsMatch}, returnBlocks={extractedReturnBlocks.Length}, returnValues={extractedReturnValuesMatch}, " +
    $"selectorCount={extractedSelectedCarryBoundary.Selectors.Count}/{extractedReturnBlocks.Length * selectedCarryResults.Length}, " +
    $"selectors={extractedSelectorsMatch}.");
Require(extractedSelectedCarryBoundary.Body.BlockArguments.Any(argument =>
        argument.Type == boolType && argument.IncomingByPredecessor.Count == 2),
    "Roslyn CFG extraction did not preserve a typed two-predecessor carry-in join.");
BehavioralFunctionHwirMaterializationResult extractedSelectedCarryMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(extractedSelectedCarryBoundary, extractedSelectedCarryOptions);
Require(extractedSelectedCarryMaterialization.Accepted && extractedSelectedCarryMaterialization.Design is not null,
    "Generic materializer refused Roslyn-extracted multi-result CFG: " + extractedSelectedCarryMaterialization.Refusal);
HwValidationResult extractedSelectedCarryValidation =
    hwirValidator.Validate(extractedSelectedCarryMaterialization.Design!);
Require(extractedSelectedCarryValidation.Accepted && extractedSelectedCarryValidation.Validated is not null,
    "Roslyn-extracted multi-result CFG failed canonical HWIR validation: " +
    string.Join(", ", extractedSelectedCarryValidation.Diagnostics.Select(diagnostic =>
        diagnostic.Code + ":" + diagnostic.Message)));
byte[] extractedSelectedCarryBytes = canonicalSerializer.Serialize(extractedSelectedCarryValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,
    "generic-diagnostic-roslyn-extracted-selected-carry-cfg.hwir.json"), extractedSelectedCarryBytes);
HwValidationResult extractedSelectedCarryRoundTrip =
    hwirValidator.Validate(canonicalSerializer.Deserialize(extractedSelectedCarryBytes));
Require(extractedSelectedCarryRoundTrip.Accepted && extractedSelectedCarryRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(extractedSelectedCarryRoundTrip.Validated).AsSpan()
            .SequenceEqual(extractedSelectedCarryBytes),
    "Roslyn-extracted multi-result CFG failed canonical HWIR byte-identical round-trip.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateExtractedSelectedCarry =
    CompileHwirEvaluator(extractedSelectedCarryRoundTrip.Validated!.Design.Modules.Single());
static string CheckSyntheticMlir(HwValidatedDesign strict, string top, HwPortContract[] abi,
    string signature, string resultWidths)
{
    var mlir = ScalarCirctMlirLowerer.LowerSyntheticMultiResult(strict, top, abi);
    byte[] bytes = Encoding.UTF8.GetBytes(mlir.Text);
    string raw = Convert.ToHexStringLower(SHA256.HashData(new CanonicalHwirSerializer().Serialize(strict)));
    Require(mlir.Text.Contains($"// canonical-hwir-sha256: {raw}\n") &&
        mlir.Text.Contains($"// validator-digest: {strict.CanonicalDigest}\n") &&
        mlir.Text.Contains($"hw.module @{top}({signature}) {{", StringComparison.Ordinal) &&
        mlir.Text.Split('\n').Single(line => line.StartsWith("    hw.output ", StringComparison.Ordinal))
            .EndsWith(" : " + resultWidths, StringComparison.Ordinal) &&
        mlir.Text.Contains("comb.mux bin", StringComparison.Ordinal) &&
        mlir.ContentDigest == Convert.ToHexStringLower(SHA256.HashData(bytes)) &&
        mlir == ScalarCirctMlirLowerer.LowerSyntheticMultiResult(strict, top, abi),
        "Wrong multi-result MLIR signature, mux, digest or nondeterministic replay.");

    void Refused(HwValidatedDesign design, string name, HwPortContract[] ports, string expected)
    {
        try { ScalarCirctMlirLowerer.LowerSyntheticMultiResult(design, name, ports); }
        catch (CirctScalarCandidateException ex) when (ex.Code == expected) { return; }
        throw new InvalidOperationException("Accepted mutated synthetic MLIR input.");
    }
    try
    {
        ScalarCirctMlirLowerer.LowerSyntheticMultiResult(strict, top, abi, new CancellationToken(true));
        throw new InvalidOperationException("Ignored cancellation during synthetic lowering.");
    }
    catch (OperationCanceledException) { }
    var swapped = abi.ToArray();
    (swapped[^1], swapped[^2]) = (swapped[^2], swapped[^1]);
    Refused(strict, top, swapped, "HWC0702");
    var original = strict.Design.Modules.Single();
    Refused(strict with { Design = strict.Design with { Modules = [original with { Ports = swapped }] } },
        top, abi, "HWC0702");
    var wrongSign = abi.ToArray();
    HwBitVectorType originalType = wrongSign[1].Type;
    HwSignedness oppositeSignedness = originalType.Signedness == HwSignedness.Signed
        ? HwSignedness.Unsigned : HwSignedness.Signed;
    wrongSign[1] = wrongSign[1] with { Type = originalType with { Signedness = oppositeSignedness } };
    Refused(strict, top, wrongSign, "HWC0702");
    int wrongWidthValue = originalType.Width == 1 ? 2 : originalType.Width - 1;
    var wrongWidth = abi.ToArray();
    wrongWidth[1] = wrongWidth[1] with { Type = originalType with { Width = wrongWidthValue } };
    Refused(strict, top, wrongWidth, "HWC0702");
    Refused(strict, top + "_wrong", abi, "HWC0702");
    Refused(strict with { CanonicalDigest = new string('0', 64) }, top, abi, "HWC0701");
    try
    {
        new ScalarCirctMlirLowerer().LowerCanonicalToMlir(strict, new("circt-cli", "", null,
            new Dictionary<string, string>()));
        throw new InvalidOperationException("Scalar route accepted multi-result HWIR.");
    }
    catch (CirctScalarCandidateException ex) when (ex.Code is "HWC0701" or "HWC0702") { }
    File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, top + ".mlir"), bytes);
    Console.WriteLine($"SyntheticOnly ordered MLIR PASS top={top} bytes={bytes.Length} sha256={mlir.ContentDigest} RTL=NotRun");
    return mlir.Text;
}

string aluText = CheckSyntheticMlir(extractedSelectedCarryValidation.Validated!, "synthetic_selected_carry_alu",
    [new("a", HwPortDirection.Input, new(8)), new("b", HwPortDirection.Input, new(8)),
     new("choose_carry", HwPortDirection.Input, new(1)),
     .. orderedOutputBindings.Select(b => new HwPortContract(b.PortName, HwPortDirection.Output, b.Type))],
    "in %a : i8, in %b : i8, in %choose_carry : i1, out result : i8, out cy : i1, out ac : i1, out z : i1, out s : i1, out p : i1",
    "i8, i1, i1, i1, i1, i1");
var aluBir = CompileBirOracle(extractedSelectedCarryBoundary);
var aluMlir = DiagnosticMlirOracle.Compile(aluText);
string drive = aluText.Split('\n').Single(l => l.Contains("hw.output "));
string[] signals = drive.Split(" : ")[0].Split(", ");
(signals[1], signals[2]) = (signals[2], signals[1]);
var swappedMlir = DiagnosticMlirOracle.Compile(aluText.Replace(drive, string.Join(", ", signals) + " : " + drive.Split(" : ")[1]));
Require(!swappedMlir(15, 1, 0).SequenceEqual(aluMlir(15, 1, 0)), "Missed CY/AC MLIR driver swap.");
// Fixed-width LF-only readmemh rows: {00,a,b,choose_carry,result,cy,ac,z,s,p}.
var vectors = new StringBuilder(131_072 * 9);
long extractedSelectedCarryComparisons = 0;
for (int aValue = 0; aValue <= byte.MaxValue; aValue++)
for (int bValue = 0; bValue <= byte.MaxValue; bValue++)
for (int choose = 0; choose < 2; choose++)
{
    bool chooseCarry = choose != 0;
    var expected = selectedCarryOracle((byte)aValue, (byte)bValue, chooseCarry);
    var independent = IndependentOracle((byte)aValue, (byte)bValue, chooseCarry);
    int row = (aValue << 22) | (bValue << 14) | (choose << 13) | (independent.Result << 5) |
        (independent.Carry ? 16 : 0) | (independent.AuxCarry ? 8 : 0) |
        (independent.Zero ? 4 : 0) | (independent.Sign ? 2 : 0) | (independent.Parity ? 1 : 0);
    vectors.Append(row.ToString("x8", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
    Require(expected == independent,
        $"Roslyn-extracted CFG C# and independent oracles differ for {aValue},{bValue},{chooseCarry}.");
    IReadOnlyDictionary<string, ulong> actual = evaluateExtractedSelectedCarry(
        new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["choose_carry"] = (ulong)choose, ["a"] = (ulong)aValue, ["b"] = (ulong)bValue
        });
    ulong[] expectedOutputs = [expected.Result, expected.Carry ? 1UL : 0UL,
        expected.AuxCarry ? 1UL : 0UL, expected.Zero ? 1UL : 0UL,
        expected.Sign ? 1UL : 0UL, expected.Parity ? 1UL : 0UL];
    Require(orderedOutputBindings.All(binding => actual[binding.PortName] == expectedOutputs[binding.Ordinal]),
        $"Roslyn-extracted CFG HWIR differs from both oracles for {aValue},{bValue},{chooseCarry}.");
    Require(aluBir((ulong)aValue, (ulong)bValue, (ulong)choose).SequenceEqual(expectedOutputs),
        $"ALU BIR mismatch at {aValue},{bValue},{choose}.");
    Require(aluMlir((uint)aValue, (uint)bValue, (uint)choose).SequenceEqual(expectedOutputs),
        $"ALU MLIR mismatch at {aValue},{bValue},{choose}.");
    extractedSelectedCarryComparisons++;
}
// Bind the normalized compiler input and the actual owned declaration to the offline RTL replay.
Require(selectedCarryMethod.GetDocumentationCommentId() ==
        "M:Fixture.AddWithSelectedCarry(System.Byte,System.Byte,System.Boolean)" &&
        selectedCarryDeclaration.SyntaxTree.GetText().ToString() == fixture &&
        SymbolEqualityComparer.Default.Equals(selectedCarrySemanticModel.GetDeclaredSymbol(selectedCarryDeclaration),
            selectedCarryMethod), "Synthetic ALU declaration identity changed.");
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "alu-source.cs.txt"), Encoding.UTF8.GetBytes(fixture));
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "alu-symbol.txt"),
    Encoding.UTF8.GetBytes(selectedCarryMethod.GetDocumentationCommentId()!));
Require(extractedSelectedCarryComparisons == 131_072,
    "Roslyn-extracted CFG did not exhaust all carry-selection and byte-pair inputs.");
byte[] vectorBytes = Encoding.ASCII.GetBytes(vectors.ToString());
// Independently enumerated with AC = bit 4 of a XOR b XOR result.
const string vectorSha = "b3848c05c1c8548428ebfd17e126c10d55382ccffba34a5a7e30e7f0061fbf81";
Require(vectorBytes.Length == 131_072 * 9 && Convert.ToHexStringLower(SHA256.HashData(vectorBytes)) == vectorSha,
    "ALU vector layout or truth table changed.");
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "alu-vectors.hex"), vectorBytes);
Require(!BehavioralFunctionHwirMaterializer.Materialize(extractedSelectedCarryBoundary with
    {
        Selectors = extractedSelectedCarryBoundary.Selectors.Skip(1).ToArray()
    }, extractedSelectedCarryOptions).Accepted,
    "Materializer accepted a Roslyn-extracted CFG with a missing result selector.");
Require(!BehavioralFunctionHwirMaterializer.Materialize(extractedSelectedCarryBoundary with
    {
        Results = [.. extractedSelectedCarryBoundary.Results.Take(5)]
    }, extractedSelectedCarryOptions).Accepted,
    "Materializer accepted a Roslyn-extracted CFG with a truncated result signature.");
Require(!BehavioralFunctionHwirMaterializer.Materialize(extractedSelectedCarryBoundary with
    {
        Results = [.. extractedSelectedCarryBoundary.Results.Take(5),
            extractedSelectedCarryBoundary.Results[5] with { Type = intType }]
    }, extractedSelectedCarryOptions).Accepted,
    "Materializer accepted a Roslyn-extracted CFG with a result type mutation.");

// Ensure the shared Roslyn extractor creates a complete result-selector product across multiple
// tuple return sites, not only one join return site.
IMethodSymbol twoReturnsMethod = Method(compilation, "SelectTwoReturns");
BehavioralFunctionBoundaryBuildResult twoReturnsBuild = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureMultiResultAssignmentCfg(compilation, twoReturnsMethod);
Require(twoReturnsBuild.Accepted && twoReturnsBuild.Boundary is not null,
    "Shared Roslyn CFG extractor refused the two-return tuple fixture: " + twoReturnsBuild.RefusalReason);
BehavioralFunctionBoundary twoReturnsBoundary = twoReturnsBuild.Boundary!;
BehavioralFunctionBodyBlock[] twoReturnsBlocks = twoReturnsBoundary.Body.Blocks
    .Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
Require(twoReturnsBlocks.Length == 2 && twoReturnsBoundary.Results.Count == 2 &&
        twoReturnsBoundary.Selectors.Count == twoReturnsBlocks.Length * twoReturnsBoundary.Results.Count &&
        twoReturnsBoundary.Selectors.All(selector => twoReturnsBlocks.Any(block => block.Id == selector.BlockId &&
            selector.ResultOrdinal >= 0 && selector.ResultOrdinal < block.ReturnValues.Count &&
            block.ReturnValues[selector.ResultOrdinal] == selector.Value)),
    "Roslyn tuple CFG extraction did not bind every ordered result at both return sites.");
var twoReturnsOptions = diagnosticMaterializationOptions with
{
    ModuleId = "synthetic_two_return_tuple_cfg",
    ModuleName = "synthetic_two_return_tuple_cfg",
    SemanticId = "synthetic-only.SelectTwoReturns",
    OrderedInputPorts = ["choose", "left", "right"],
    OrderedOutputs =
    [
        new BehavioralHwirOutputBinding(0, "Selected", "selected", "two_returns_drive_selected",
            new HwBitVectorType(8), AllowAlias: false),
        new BehavioralHwirOutputBinding(1, "TookTrue", "took_true", "two_returns_drive_took_true",
            new HwBitVectorType(1), AllowAlias: false)
    ],
    OperationMeanings = twoReturnsBoundary.Body.Blocks.SelectMany(block => block.Instructions)
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal),
    SourceOrigin = new HwSourceOrigin("synthetic-only", new string('0', 40),
        "synthetic/SelectTwoReturns.cs", "SyntheticMultiResultFixture", "Fixture", "SelectTwoReturns",
        fixtureHash, HwSourceRole.Primary)
};
BehavioralFunctionHwirMaterializationResult twoReturnsMaterialized =
    BehavioralFunctionHwirMaterializer.Materialize(twoReturnsBoundary, twoReturnsOptions);
Require(twoReturnsMaterialized.Accepted && twoReturnsMaterialized.Design is not null,
    "Generic materializer refused Roslyn-extracted two-return tuple CFG: " + twoReturnsMaterialized.Refusal);
HwValidationResult twoReturnsValidation = hwirValidator.Validate(twoReturnsMaterialized.Design!);
Require(twoReturnsValidation.Accepted && twoReturnsValidation.Validated is not null,
    "Roslyn-extracted two-return tuple CFG failed canonical HWIR validation.");
string selectText = CheckSyntheticMlir(twoReturnsValidation.Validated!, "synthetic_two_return_tuple_cfg",
    [new("choose", HwPortDirection.Input, new(1)), new("left", HwPortDirection.Input, new(8)),
     new("right", HwPortDirection.Input, new(8)), new("selected", HwPortDirection.Output, new(8)),
     new("took_true", HwPortDirection.Output, new(1))],
    "in %choose : i1, in %left : i8, in %right : i8, out selected : i8, out took_true : i1", "i8, i1");

byte[] twoReturnsBytes = canonicalSerializer.Serialize(twoReturnsValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,
    "generic-diagnostic-roslyn-extracted-two-return-tuple-cfg.hwir.json"), twoReturnsBytes);
HwValidationResult twoReturnsRoundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(twoReturnsBytes));
Require(twoReturnsRoundTrip.Accepted && twoReturnsRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(twoReturnsRoundTrip.Validated).AsSpan().SequenceEqual(twoReturnsBytes),
    "Roslyn-extracted two-return tuple CFG failed canonical byte-identical round-trip.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateTwoReturns =
    CompileHwirEvaluator(twoReturnsRoundTrip.Validated!.Design.Modules.Single());
var selectBir = CompileBirOracle(twoReturnsBoundary);
var selectMlir = DiagnosticMlirOracle.Compile(selectText);
long twoReturnComparisons = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool condition = choose != 0;
    (byte expectedSelected, bool expectedTookTrue) = selectTwoReturnsOracle(condition, (byte)left, (byte)right);
    IReadOnlyDictionary<string, ulong> actual = evaluateTwoReturns(new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose"] = (ulong)choose, ["left"] = (ulong)left, ["right"] = (ulong)right
    });
    Require(actual["selected"] == expectedSelected && actual["took_true"] == (expectedTookTrue ? 1UL : 0UL),
        $"Roslyn-extracted two-return tuple CFG differs from compiled oracle for {condition},{left},{right}.");
    Require(selectBir((ulong)choose, (ulong)left, (ulong)right)
        .SequenceEqual(new ulong[] { expectedSelected, expectedTookTrue ? 1UL : 0UL }),
        $"Two-return BIR mismatch at {choose},{left},{right}.");
    Require(selectMlir((uint)choose, (uint)left, (uint)right)
        .SequenceEqual(new ulong[] { expectedSelected, expectedTookTrue ? 1UL : 0UL }),
        $"Two-return MLIR mismatch at {choose},{left},{right}.");
    twoReturnComparisons++;
}
Require(twoReturnComparisons == 131_072,
    "Roslyn-extracted two-return tuple CFG did not exhaust its input domain.");

// Compare equivalent tuple-return source forms where a multi-output value is merged by a
// predecessor-sensitive CFG block argument before one shared return site.
IMethodSymbol tupleAssignedMethod = Method(compilation, "SelectTupleAssigned");
BehavioralFunctionBoundaryBuildResult tupleAssignedBuild = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureMultiResultAssignmentCfg(compilation, tupleAssignedMethod);
Require(tupleAssignedBuild.Accepted && tupleAssignedBuild.Boundary is not null,
    "Shared Roslyn CFG extractor refused the assigned-tuple fixture: " + tupleAssignedBuild.RefusalReason);
BehavioralFunctionBoundary tupleAssignedBoundary = tupleAssignedBuild.Boundary!;
BehavioralFunctionBodyBlock[] tupleAssignedReturns = tupleAssignedBoundary.Body.Blocks
    .Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
Require(tupleAssignedReturns.Length == 1 && tupleAssignedBoundary.Results.Select(result =>
        (result.Ordinal, result.Name, result.Type)).SequenceEqual(new[]
        {
            (0, "Selected", new BehavioralScalarType("byte", 8, false, false)),
            (1, "TookTrue", new BehavioralScalarType("bool", 1, false, true))
        }) && tupleAssignedBoundary.Selectors.Count == 2 &&
        tupleAssignedBoundary.Selectors.All(selector => selector.BlockId == tupleAssignedReturns[0].Id &&
            selector.ResultOrdinal is >= 0 and < 2 &&
            tupleAssignedReturns[0].ReturnValues[selector.ResultOrdinal] == selector.Value) &&
        tupleAssignedBoundary.Body.BlockArguments.Count >= 2,
    "Assigned-tuple CFG did not preserve ordered result selectors and predecessor merge arguments.");
var tupleAssignedOptions = twoReturnsOptions with
{
    ModuleId = "synthetic_assigned_tuple_cfg",
    ModuleName = "synthetic_assigned_tuple_cfg",
    SemanticId = "synthetic-only.SelectTupleAssigned",
    OperationMeanings = tupleAssignedBoundary.Body.Blocks.SelectMany(block => block.Instructions)
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal),
    SourceOrigin = twoReturnsOptions.SourceOrigin with
    {
        Path = "synthetic/SelectTupleAssigned.cs",
        Member = "SelectTupleAssigned"
    }
};
BehavioralFunctionHwirMaterializationResult tupleAssignedMaterialized =
    BehavioralFunctionHwirMaterializer.Materialize(tupleAssignedBoundary, tupleAssignedOptions);
Require(tupleAssignedMaterialized.Accepted && tupleAssignedMaterialized.Design is not null,
    "Generic materializer refused the assigned-tuple CFG: " + tupleAssignedMaterialized.Refusal);
HwValidationResult tupleAssignedValidation = hwirValidator.Validate(tupleAssignedMaterialized.Design!);
Require(tupleAssignedValidation.Accepted && tupleAssignedValidation.Validated is not null,
    "Assigned-tuple CFG failed canonical HWIR validation.");
string assignedTupleMlir = CheckSyntheticMlir(tupleAssignedValidation.Validated!, "synthetic_assigned_tuple_cfg",
    [new("choose", HwPortDirection.Input, new(1)), new("left", HwPortDirection.Input, new(8)),
     new("right", HwPortDirection.Input, new(8)), new("selected", HwPortDirection.Output, new(8)),
     new("took_true", HwPortDirection.Output, new(1))],
    "in %choose : i1, in %left : i8, in %right : i8, out selected : i8, out took_true : i1", "i8, i1");
byte[] tupleAssignedBytes = canonicalSerializer.Serialize(tupleAssignedValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,
    "generic-diagnostic-roslyn-extracted-assigned-tuple-cfg.hwir.json"), tupleAssignedBytes);
HwValidationResult tupleAssignedRoundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(tupleAssignedBytes));
Require(tupleAssignedRoundTrip.Accepted && tupleAssignedRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(tupleAssignedRoundTrip.Validated).AsSpan().SequenceEqual(tupleAssignedBytes),
    "Assigned-tuple CFG failed canonical byte-identical round-trip.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateTupleAssigned =
    CompileHwirEvaluator(tupleAssignedRoundTrip.Validated!.Design.Modules.Single());
Func<ulong, ulong, ulong, ulong[]> compileAssignedBir =
    CompileBirOracle(tupleAssignedBoundary);
Func<uint, uint, uint, ulong[]> compileAssignedMlir = DiagnosticMlirOracle.Compile(assignedTupleMlir);
Func<bool, byte, byte, (byte Selected, bool TookTrue)> selectTupleAssignedOracle =
    assembly.GetType("Fixture")!.GetMethod("SelectTupleAssigned")!
        .CreateDelegate<Func<bool, byte, byte, (byte Selected, bool TookTrue)>>();
long assignedTupleComparisons = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool condition = choose != 0;
    byte independentSelected = condition ? (byte)left : (byte)right;
    bool independentFlag = condition;
    (byte compiledSelected, bool compiledFlag) =
        selectTupleAssignedOracle(condition, (byte)left, (byte)right);
    Require(compiledSelected == independentSelected && compiledFlag == independentFlag,
        $"Assigned-tuple compiled C# differs from independent formula at {condition},{left},{right}.");
    IReadOnlyDictionary<string, ulong> inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose"] = (ulong)choose, ["left"] = (ulong)left, ["right"] = (ulong)right
    };
    IReadOnlyDictionary<string, ulong> hwirAssigned = evaluateTupleAssigned(inputs);
    Require(hwirAssigned["selected"] == independentSelected &&
            hwirAssigned["took_true"] == (independentFlag ? 1UL : 0UL) &&
            compileAssignedBir((ulong)choose, (ulong)left, (ulong)right)
                .SequenceEqual(new ulong[] { independentSelected, independentFlag ? 1UL : 0UL }) &&
            compileAssignedMlir((uint)choose, (uint)left, (uint)right)
                .SequenceEqual(new ulong[] { independentSelected, independentFlag ? 1UL : 0UL }),
        $"Assigned-tuple CFG/BIR/HWIR mismatch at {condition},{left},{right}.");
    assignedTupleComparisons++;
}
Require(assignedTupleComparisons == 131_072,
    "Assigned-tuple CFG did not exhaust its input domain.");

string effectfulTupleAssignedSource = fixture.Replace("selected = left;", "selected = Touch(left);",
    StringComparison.Ordinal);
Require(effectfulTupleAssignedSource != fixture,
    "Effectful assigned-tuple mutation marker is missing from its source.");
CSharpCompilation effectfulTupleAssignedCompilation = Compile(effectfulTupleAssignedSource, out _);
BehavioralFunctionBoundaryBuildResult effectfulTupleAssignedBuild = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureMultiResultAssignmentCfg(effectfulTupleAssignedCompilation,
        Method(effectfulTupleAssignedCompilation, "SelectTupleAssigned"));
Require(!effectfulTupleAssignedBuild.Accepted,
    "Shared Roslyn CFG extractor admitted an effectful assigned-tuple branch.");

string invertedTupleFlagSource = fixture.Replace("tookTrue = true;", "tookTrue = false;",
    StringComparison.Ordinal);
Require(invertedTupleFlagSource != fixture,
    "Inverted assigned-tuple flag mutation marker is missing from its source.");
CSharpCompilation invertedTupleFlagCompilation = Compile(invertedTupleFlagSource, out _);
BehavioralFunctionBoundaryBuildResult invertedTupleFlagBuild = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureMultiResultAssignmentCfg(invertedTupleFlagCompilation,
        Method(invertedTupleFlagCompilation, "SelectTupleAssigned"));
Require(invertedTupleFlagBuild.Accepted && invertedTupleFlagBuild.Boundary is not null,
    "The semantic flag mutation did not remain within the supported pure CFG profile.");
ulong[] invertedTupleFlagValues = CompileBirOracle(invertedTupleFlagBuild.Boundary!)(1, 0x55, 0x33);
Require(invertedTupleFlagValues.SequenceEqual(new ulong[] { 0x55, 0 }) &&
        invertedTupleFlagValues[1] != 1,
    "The independent formula failed to detect the inverted assigned-tuple flag mutation.");
Console.WriteLine("SyntheticOnly Roslyn-extracted held-out joined-tuple CFG PASS; oracleComparisons=" +
    assignedTupleComparisons.ToString(System.Globalization.CultureInfo.InvariantCulture) +
    "; returnSites=1; orderedResultSelectors=2; mergedBlockArguments=" +
    tupleAssignedBoundary.Body.BlockArguments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) +
    "; compiledCSharp=Passed; independentFormula=Passed; BIR=Passed; HWIR=Passed; MLIR=Passed; " +
    "canonicalRoundTrip=Passed; effectfulBranchRefused=" + !effectfulTupleAssignedBuild.Accepted +
    "; invertedFlagMutationDetected=" + (invertedTupleFlagValues[1] != 1) +
    "; sourceCapture=NotRun; actualOpsADC=NotEstablished; RTL=NotRun; disposition=SyntheticOnly/DiagnosticOnly.");

// Three distinct tuple return sites exercise the shared ordered selector product and mux path.
IMethodSymbol threeReturnsMethod = Method(compilation, "SelectThreeReturns");
BehavioralFunctionBoundaryBuildResult threeReturnsBuild = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureMultiResultAssignmentCfg(compilation, threeReturnsMethod);
Require(threeReturnsBuild.Accepted && threeReturnsBuild.Boundary is not null,
    "Shared Roslyn CFG extractor refused the three-return tuple fixture: " + threeReturnsBuild.RefusalReason);
BehavioralFunctionBoundary threeReturnsBoundary = threeReturnsBuild.Boundary!;
BehavioralFunctionBodyBlock[] threeReturnsBlocks = threeReturnsBoundary.Body.Blocks
    .Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
Require(threeReturnsBlocks.Length == 3 && threeReturnsBoundary.Results.Select(result =>
        (result.Ordinal, result.Name, result.Type)).SequenceEqual(new[]
        {
            (0, "Selected", new BehavioralScalarType("byte", 8, false, false)),
            (1, "TookTrue", new BehavioralScalarType("bool", 1, false, true))
        }) && threeReturnsBoundary.Selectors.Count == 6 &&
        threeReturnsBoundary.Selectors.All(selector => threeReturnsBlocks.Any(block =>
            block.Id == selector.BlockId && selector.ResultOrdinal is >= 0 and < 2 &&
            block.ReturnValues[selector.ResultOrdinal] == selector.Value)),
    "Three-return CFG did not preserve ordered tuple result selectors at all exit sites.");
var threeReturnsOptions = twoReturnsOptions with
{
    ModuleId = "synthetic_three_return_tuple_cfg",
    ModuleName = "synthetic_three_return_tuple_cfg",
    SemanticId = "synthetic-only.SelectThreeReturns",
    OrderedInputPorts = ["chooseLeft", "left", "right"],
    SourceOrigin = twoReturnsOptions.SourceOrigin with
    {
        Path = "synthetic/SelectThreeReturns.cs",
        Member = "SelectThreeReturns"
    },
    OperationMeanings = threeReturnsBoundary.Body.Blocks.SelectMany(block => block.Instructions)
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal)
};
BehavioralFunctionHwirMaterializationResult threeReturnsMaterialized =
    BehavioralFunctionHwirMaterializer.Materialize(threeReturnsBoundary, threeReturnsOptions);
Require(threeReturnsMaterialized.Accepted && threeReturnsMaterialized.Design is not null,
    "Generic materializer refused Roslyn-extracted three-return tuple CFG: " + threeReturnsMaterialized.Refusal);
HwValidationResult threeReturnsValidation = hwirValidator.Validate(threeReturnsMaterialized.Design!);
Require(threeReturnsValidation.Accepted && threeReturnsValidation.Validated is not null,
    "Three-return tuple CFG failed canonical HWIR validation.");
HwModule threeReturnsModule = threeReturnsValidation.Validated!.Design.Modules.Single();
Require(threeReturnsModule.Ports.Select(port => (port.Direction, port.Name, port.Type))
        .SequenceEqual(new[]
        {
            (HwPortDirection.Input, "chooseLeft", new HwBitVectorType(1)),
            (HwPortDirection.Input, "left", new HwBitVectorType(8)),
            (HwPortDirection.Input, "right", new HwBitVectorType(8)),
            (HwPortDirection.Output, "selected", new HwBitVectorType(8)),
            (HwPortDirection.Output, "took_true", new HwBitVectorType(1))
        }), "Three-return canonical HWIR changed ordered output names or widths.");
byte[] threeReturnsBytes = canonicalSerializer.Serialize(threeReturnsValidation.Validated);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,
    "generic-diagnostic-roslyn-extracted-three-return-tuple-cfg.hwir.json"), threeReturnsBytes);
HwValidationResult threeReturnsRoundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(threeReturnsBytes));
Require(threeReturnsRoundTrip.Accepted && threeReturnsRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(threeReturnsRoundTrip.Validated).AsSpan().SequenceEqual(threeReturnsBytes),
    "Three-return canonical HWIR failed byte-identical serialize/deserialize round-trip.");
var selectThreeReturnsCompiled = assembly.GetType("Fixture")!.GetMethod("SelectThreeReturns")!
    .CreateDelegate<Func<bool, byte, byte, (byte Selected, bool TookTrue)>>();
var selectThreeReturnsBir = CompileBirOracle(threeReturnsBoundary);
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateThreeReturns =
    CompileHwirEvaluator(threeReturnsRoundTrip.Validated!.Design.Modules.Single());
long threeReturnComparisons = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool condition = choose != 0;
    (byte compiledSelected, bool compiledTookTrue) = selectThreeReturnsCompiled(condition, (byte)left, (byte)right);
    byte expectedSelected = condition ? (byte)left : (byte)right;
    bool expectedTookTrue = condition || right != 0;
    ulong[] birActual = selectThreeReturnsBir((ulong)choose, (ulong)left, (ulong)right);
    IReadOnlyDictionary<string, ulong> hwirActual = evaluateThreeReturns(
        new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["chooseLeft"] = (ulong)choose, ["left"] = (ulong)left, ["right"] = (ulong)right
        });
    Require((compiledSelected, compiledTookTrue) == (expectedSelected, expectedTookTrue) &&
        birActual.SequenceEqual([expectedSelected, expectedTookTrue ? 1UL : 0UL]) &&
        hwirActual["selected"] == expectedSelected &&
        hwirActual["took_true"] == (expectedTookTrue ? 1UL : 0UL),
        $"Three-return C#/BIR/HWIR mismatch at {choose},{left},{right}.");
    threeReturnComparisons++;
}
Require(threeReturnComparisons == 131_072,
    "Three-return tuple CFG did not exhaust its input domain.");

// A legal source mutation changes only the middle exit's first result; the independent oracle
// must observe the divergence after the same Roslyn CFG and materializer path.
string threeReturnMutationSource = fixture.Replace("if (right == 0) return (right, false);",
    "if (right == 0) return (unchecked((byte)(right + 1)), false);", StringComparison.Ordinal);
Require(threeReturnMutationSource != fixture, "Three-return branch-result mutation did not apply.");
CSharpCompilation threeReturnMutationCompilation = Compile(threeReturnMutationSource, out _);
IMethodSymbol threeReturnMutationMethod = Method(threeReturnMutationCompilation, "SelectThreeReturns");
BehavioralFunctionBoundaryBuildResult threeReturnMutationBuild = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureMultiResultAssignmentCfg(threeReturnMutationCompilation, threeReturnMutationMethod);
Require(threeReturnMutationBuild.Accepted && threeReturnMutationBuild.Boundary is not null,
    "Shared CFG builder refused valid three-return branch-result mutation: " + threeReturnMutationBuild.RefusalReason);
BehavioralFunctionHwirMaterializationOptions threeReturnMutationOptions = threeReturnsOptions with
{
    OperationMeanings = threeReturnMutationBuild.Boundary!.Body.Blocks.SelectMany(block => block.Instructions)
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None), StringComparer.Ordinal)
};
BehavioralFunctionHwirMaterializationResult threeReturnMutationMaterialized =
    BehavioralFunctionHwirMaterializer.Materialize(threeReturnMutationBuild.Boundary!, threeReturnMutationOptions);
Require(threeReturnMutationMaterialized.Accepted && threeReturnMutationMaterialized.Design is not null,
    "Materializer refused the valid three-return branch-result mutation: " + threeReturnMutationMaterialized.Refusal);
HwValidationResult threeReturnMutationValidation = hwirValidator.Validate(threeReturnMutationMaterialized.Design!);
Require(threeReturnMutationValidation.Accepted && threeReturnMutationValidation.Validated is not null,
    "Canonical HWIR validator refused the valid branch-result mutation.");
var evaluateThreeReturnMutation = CompileHwirEvaluator(
    threeReturnMutationValidation.Validated!.Design.Modules.Single());
IReadOnlyDictionary<string, ulong> mutatedBranch = evaluateThreeReturnMutation(
    new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["chooseLeft"] = 0, ["left"] = 77, ["right"] = 0
    });
Require(mutatedBranch["selected"] == 1 && mutatedBranch["selected"] != 0 &&
        mutatedBranch["took_true"] == 0,
    "Independent oracle failed to detect a valid branch-result mutation.");
bool threeReturnBranchMutationDetected = mutatedBranch["selected"] != 0;
string threeReturnEffectSource = fixture.Replace("if (right == 0) return (right, false);",
    "if (right == 0) return (Touch(right), false);", StringComparison.Ordinal);
Require(threeReturnEffectSource != fixture, "Three-return effectful sibling mutation did not apply.");
CSharpCompilation threeReturnEffectCompilation = Compile(threeReturnEffectSource, out _);
BehavioralFunctionBoundaryBuildResult threeReturnEffectRefusal =
    new RoslynBehavioralScalarControlFlowBuilder().BuildPureMultiResultAssignmentCfg(
        threeReturnEffectCompilation, Method(threeReturnEffectCompilation, "SelectThreeReturns"));
Require(!threeReturnEffectRefusal.Accepted && threeReturnEffectRefusal.RefusalCode == "BIRCFG0001",
    "Effectful three-return sibling did not fail closed with BIRCFG0001.");

// Held-out compatibility: equivalent tuple-return CFG forms and a method rename all enter
// through the same exact-symbol Roslyn API, common boundary adapter, and HWIR materializer.
var renamedCfgBuilder = new RoslynBehavioralScalarControlFlowBuilder();
var renamedCfgRuns = new List<(string Name, IMethodSymbol Method, BehavioralFunctionBoundary Boundary,
    Func<ulong, ulong, ulong, ulong[]> Bir,
    Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> Hwir,
    Func<bool, byte, byte, (byte Selected, bool TookTrue)> Compiled, string CanonicalSha)>();
foreach (string methodName in new[]
         { "SelectBranchWithFlag", "SelectTwoReturns", "SelectTwoReturnsRenamed" })
{
    IMethodSymbol ownedMethod = Method(compilation, methodName);
    BehavioralFunctionBoundaryBuildResult build = renamedCfgBuilder
        .BuildPureMultiResultAssignmentCfg(compilation, ownedMethod);
    Require(build.Accepted && build.Boundary is not null,
        $"Shared CFG API refused compatible source form {methodName}: {build.RefusalCode}:{build.RefusalReason}");
    BehavioralFunctionBoundary boundary = build.Boundary!;
    string syntaxText = ownedMethod.DeclaringSyntaxReferences.Single().GetSyntax().SyntaxTree.GetText().ToString();
    Require(boundary.ExactSymbol == ownedMethod.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) &&
        boundary.SemanticTextSha256 == Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(syntaxText))),
        $"CFG boundary for {methodName} did not retain the exact owned symbol and syntax digest.");
    Require(boundary.Results.Select(result => (result.Ordinal, result.Name, result.Type))
            .SequenceEqual(new[]
            {
                (0, "Selected", new BehavioralScalarType("byte", 8, false, false)),
                (1, "TookTrue", new BehavioralScalarType("bool", 1, false, true))
            }) &&
        boundary.Body.Blocks.Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return)
            .All(block => block.ReturnValues.Count == 2) &&
        boundary.Selectors.Count == boundary.Body.Blocks.Count(block =>
            block.TerminatorKind == BehavioralTerminatorKind.Return) * 2 &&
        boundary.Selectors.All(selector => boundary.Body.Blocks.Any(block =>
            block.Id == selector.BlockId && selector.ResultOrdinal is >= 0 and < 2 &&
            block.ReturnValues[selector.ResultOrdinal] == selector.Value)),
        $"CFG boundary for {methodName} changed ordered result names/types/selectors.");

    BehavioralFunctionHwirMaterializationOptions options = twoReturnsOptions with
    {
        ModuleId = "synthetic_rename_" + methodName,
        ModuleName = "synthetic_rename_" + methodName,
        SemanticId = "synthetic-only." + methodName,
        OperationMeanings = boundary.Body.Blocks.SelectMany(block => block.Instructions)
            .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
                BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
            .ToDictionary(instruction => instruction.Result,
                _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
                StringComparer.Ordinal),
        SourceOrigin = twoReturnsOptions.SourceOrigin with
        {
            Path = "synthetic/" + methodName + ".cs",
            Member = methodName
        }
    };
    BehavioralFunctionHwirMaterializationResult materialized =
        BehavioralFunctionHwirMaterializer.Materialize(boundary, options);
    Require(materialized.Accepted && materialized.Design is not null,
        $"Shared materializer refused compatible source form {methodName}: {materialized.Refusal}");
    HwValidationResult validated = hwirValidator.Validate(materialized.Design!);
    Require(validated.Accepted && validated.Validated is not null,
        $"Canonical HWIR validation refused {methodName}: " +
        string.Join(" | ", validated.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
    byte[] canonicalBytes = canonicalSerializer.Serialize(validated.Validated!);
    HwValidationResult roundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(canonicalBytes));
    Require(roundTrip.Accepted && roundTrip.Validated is not null &&
        canonicalSerializer.Serialize(roundTrip.Validated).AsSpan().SequenceEqual(canonicalBytes),
        $"Canonical HWIR for {methodName} failed exact serialize/deserialize round-trip.");
    HwModule module = roundTrip.Validated!.Design.Modules.Single();
    Require(module.Ports.Select(port => (port.Direction, port.Name, port.Type))
            .SequenceEqual(new[]
            {
                (HwPortDirection.Input, "choose", new HwBitVectorType(1)),
                (HwPortDirection.Input, "left", new HwBitVectorType(8)),
                (HwPortDirection.Input, "right", new HwBitVectorType(8)),
                (HwPortDirection.Output, "selected", new HwBitVectorType(8)),
                (HwPortDirection.Output, "took_true", new HwBitVectorType(1))
            }),
        $"Canonical HWIR for {methodName} changed ordered ports or widths.");
    Func<bool, byte, byte, (byte Selected, bool TookTrue)> compiled =
        assembly.GetType("Fixture")!.GetMethod(methodName)!
            .CreateDelegate<Func<bool, byte, byte, (byte Selected, bool TookTrue)>>();
    renamedCfgRuns.Add((methodName, ownedMethod, boundary, CompileBirOracle(boundary),
        CompileHwirEvaluator(module), compiled,
        Convert.ToHexStringLower(SHA256.HashData(canonicalBytes))));
}
long renamedCfgComparisons = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    byte expectedSelected = choose != 0 ? (byte)left : (byte)right;
    bool expectedTookTrue = choose != 0;
    IReadOnlyDictionary<string, ulong> hwirInputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose"] = (ulong)choose, ["left"] = (ulong)left, ["right"] = (ulong)right
    };
    ulong[]? baselineOutputs = null;
    foreach (var run in renamedCfgRuns)
    {
        (byte compiledSelected, bool compiledTookTrue) = run.Compiled(choose != 0, (byte)left, (byte)right);
        ulong[] birOutputs = run.Bir((ulong)choose, (ulong)left, (ulong)right);
        IReadOnlyDictionary<string, ulong> hwirOutputs = run.Hwir(hwirInputs);
        ulong[] actualOutputs = [hwirOutputs["selected"], hwirOutputs["took_true"]];
        Require((compiledSelected, compiledTookTrue) == (expectedSelected, expectedTookTrue) &&
            birOutputs.SequenceEqual([expectedSelected, expectedTookTrue ? 1UL : 0UL]) &&
            actualOutputs.SequenceEqual([expectedSelected, expectedTookTrue ? 1UL : 0UL]),
            $"Equivalent CFG lowering disagreed with the independent oracle for {run.Name}/{choose}/{left}/{right}.");
        if (baselineOutputs is not null)
            Require(actualOutputs.SequenceEqual(baselineOutputs),
                $"Canonical HWIR semantics changed across equivalent CFG form {run.Name}.");
        baselineOutputs = actualOutputs;
    }
    renamedCfgComparisons++;
}
Require(renamedCfgComparisons == 131_072,
    "Equivalent/renamed Roslyn CFG forms did not exhaust the full input domain.");

const string supportedReturnSnippet = "if (choose) return (left, true);";
string effectMutationSource = fixture.Replace(supportedReturnSnippet,
    "if (choose) return (Touch(left), true);", StringComparison.Ordinal);
Require(effectMutationSource != fixture,
    "Effectful mutation did not locate the held-out tuple-return source form.");
CSharpCompilation effectMutationCompilation = Compile(effectMutationSource, out _);
IMethodSymbol effectMutationMethod = Method(effectMutationCompilation, "SelectTwoReturns");
BehavioralFunctionBoundaryBuildResult effectMutationRefusal1 = renamedCfgBuilder
    .BuildPureMultiResultAssignmentCfg(effectMutationCompilation, effectMutationMethod);
BehavioralFunctionBoundaryBuildResult effectMutationRefusal2 = renamedCfgBuilder
    .BuildPureMultiResultAssignmentCfg(effectMutationCompilation, effectMutationMethod);
Require(!effectMutationRefusal1.Accepted && !effectMutationRefusal2.Accepted &&
        effectMutationRefusal1.RefusalCode == "BIRCFG0001" &&
        effectMutationRefusal1.RefusalCode == effectMutationRefusal2.RefusalCode &&
        effectMutationRefusal1.RefusalReason == effectMutationRefusal2.RefusalReason,
    "Effectful source mutation did not produce the same fail-closed refusal code/reason.");

// Signed non-8080 multi-result CFG: exercise C# sbyte promotion to int, signed comparison,
// signed narrowing, the common BIR/HWIR materializer, and an independent signed MLIR oracle.
string signedClampSource = """
public static class Fixture
{
    public static (sbyte Value, bool Clipped) ClampAtMost(bool enabled, sbyte sample, sbyte ceiling)
    {
        int sum = sample + ceiling;
        if (enabled && sum > 0) return (ceiling, true);
        return (unchecked((sbyte)sum), false);
    }
}
""".ReplaceLineEndings("\n");
CSharpCompilation signedClampCompilation = Compile(signedClampSource, out byte[] signedClampPe);
AssemblyLoadContext signedClampContext = new("signed-multiresult", isCollectible: true);
Assembly signedClampAssembly = signedClampContext.LoadFromStream(new MemoryStream(signedClampPe));
Func<bool, sbyte, sbyte, (sbyte Value, bool Clipped)> signedClampCompiledOracle =
    signedClampAssembly.GetType("Fixture")!.GetMethod("ClampAtMost")!
        .CreateDelegate<Func<bool, sbyte, sbyte, (sbyte Value, bool Clipped)>>();
IMethodSymbol signedClampMethod = Method(signedClampCompilation, "ClampAtMost");
BehavioralFunctionBoundaryBuildResult signedClampBuild =
    new RoslynBehavioralScalarControlFlowBuilder().BuildPureMultiResultAssignmentCfg(
        signedClampCompilation, signedClampMethod);
Require(signedClampBuild.Accepted && signedClampBuild.Boundary is not null,
    "Shared Roslyn CFG extractor refused the signed multi-result fixture: " + signedClampBuild.RefusalReason);
BehavioralFunctionBoundary signedClampBoundary = signedClampBuild.Boundary!;
var sbyteType = new BehavioralScalarType("sbyte", 8, true, false);
Require(signedClampBoundary.Parameters.Select(parameter => parameter.Type).SequenceEqual(
            [boolType, sbyteType, sbyteType]) &&
        signedClampBoundary.Results.Select(result => (result.Ordinal, result.Name, result.Type)).SequenceEqual(
            [(0, "Value", sbyteType), (1, "Clipped", boolType)]),
    "Signed multi-result CFG lost exact ordered inputs/results or signedness.");
BehavioralInstruction[] signedClampInstructions = signedClampBoundary.Body.Blocks
    .SelectMany(block => block.Instructions).ToArray();
Dictionary<string, BehavioralScalarType> signedClampValueTypes = signedClampInstructions
    .ToDictionary(instruction => instruction.Result, instruction => instruction.Type, StringComparer.Ordinal);
foreach (BehavioralBlockArgument argument in signedClampBoundary.Body.BlockArguments)
    signedClampValueTypes.Add(argument.Id, argument.Type);
string sampleArgument = signedClampInstructions.Single(instruction =>
    instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 1).Result;
string ceilingArgument = signedClampInstructions.Single(instruction =>
    instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == 2).Result;
bool HasSignedPromotion(string argument) => signedClampInstructions.Any(instruction =>
    instruction.Opcode == BehavioralOpcode.Convert &&
    instruction.ConversionKind == BehavioralConversionKind.SignExtend &&
    instruction.Type == intType && instruction.Operands.SequenceEqual([argument], StringComparer.Ordinal));
Require(HasSignedPromotion(sampleArgument) && HasSignedPromotion(ceilingArgument),
    "Roslyn CFG did not preserve both sbyte-to-int sign-extension promotions.");
BehavioralInstruction signedGreaterThan = signedClampInstructions.Single(instruction =>
    instruction.Opcode == BehavioralOpcode.GreaterThan && instruction.Operands.Count == 2 &&
    instruction.Operands.All(operand => signedClampValueTypes[operand] == intType));
Require(signedGreaterThan.Type == boolType,
    "Signed promoted comparison did not retain int operands and a bool result.");
string signedClampSourceSha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(signedClampSource)));
var signedClampOptions = twoReturnsOptions with
{
    ModuleId = "synthetic_signed_multiresult_clamp",
    ModuleName = "synthetic_signed_multiresult_clamp",
    SemanticId = "synthetic-only.ClampAtMost",
    OrderedInputPorts = ["enabled", "sample", "ceiling"],
    OrderedOutputs =
    [
        new BehavioralHwirOutputBinding(0, "Value", "value", "signed_clamp_drive_value",
            new HwBitVectorType(8, HwSignedness.Signed), AllowAlias: false),
        new BehavioralHwirOutputBinding(1, "Clipped", "clipped", "signed_clamp_drive_clipped",
            new HwBitVectorType(1), AllowAlias: false)
    ],
    OperationMeanings = signedClampInstructions
        .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
        .ToDictionary(instruction => instruction.Result,
            _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None),
            StringComparer.Ordinal),
    SourceOrigin = new HwSourceOrigin("synthetic-only", new string('0', 40),
        "synthetic/ClampAtMost.cs", "SyntheticSignedMultiResultFixture", "Fixture", "ClampAtMost",
        signedClampSourceSha, HwSourceRole.Primary)
};
BehavioralFunctionHwirMaterializationResult signedClampMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(signedClampBoundary, signedClampOptions);
Require(signedClampMaterialization.Accepted && signedClampMaterialization.Design is not null,
    "Generic materializer refused the signed multi-result CFG: " + signedClampMaterialization.Refusal);
HwValidationResult signedClampValidation = hwirValidator.Validate(signedClampMaterialization.Design!);
Require(signedClampValidation.Accepted && signedClampValidation.Validated is not null,
    "Signed multi-result HWIR failed canonical validation: " +
    string.Join(", ", signedClampValidation.Diagnostics.Select(diagnostic =>
        diagnostic.Code + ":" + diagnostic.Message)));
byte[] signedClampBytes = canonicalSerializer.Serialize(signedClampValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,
    "generic-diagnostic-roslyn-extracted-signed-clamp-cfg.hwir.json"), signedClampBytes);
HwValidationResult signedClampRoundTrip = hwirValidator.Validate(canonicalSerializer.Deserialize(signedClampBytes));
Require(signedClampRoundTrip.Accepted && signedClampRoundTrip.Validated is not null &&
        canonicalSerializer.Serialize(signedClampRoundTrip.Validated).AsSpan().SequenceEqual(signedClampBytes),
    "Signed multi-result HWIR failed canonical byte-identical round-trip.");
HwDesign signedClampDesign = signedClampRoundTrip.Validated!.Design;
HwModule signedClampModule = signedClampDesign.Modules.Single();
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateSignedClamp =
    CompileHwirEvaluator(signedClampModule);
HwValidatedDesign signedClampMlirInput = signedClampRoundTrip.Validated! with {
    Design = signedClampRoundTrip.Validated!.Design with
    {
        Modules = [signedClampRoundTrip.Validated.Design.Modules.Single() with
        {
            Ports = [new("enabled", HwPortDirection.Input, new(1)),
                new("sample", HwPortDirection.Input, new(8, HwSignedness.Signed)),
                new("ceiling", HwPortDirection.Input, new(8, HwSignedness.Signed)),
                new("value", HwPortDirection.Output, new(8, HwSignedness.Signed)),
                new("clipped", HwPortDirection.Output, new(1))]
        }]
    }
};
string signedClampText = CheckSyntheticMlir(signedClampMlirInput,
    "synthetic_signed_multiresult_clamp",
    [new("enabled", HwPortDirection.Input, new(1)),
     new("sample", HwPortDirection.Input, new(8, HwSignedness.Signed)),
     new("ceiling", HwPortDirection.Input, new(8, HwSignedness.Signed)),
     new("value", HwPortDirection.Output, new(8, HwSignedness.Signed)),
     new("clipped", HwPortDirection.Output, new(1))],
    "in %enabled : i1, in %sample : i8, in %ceiling : i8, out value : i8, out clipped : i1",
    "i8, i1");
Func<uint, uint, uint, ulong[]> evaluateSignedClampMlir = DiagnosticMlirOracle.Compile(signedClampText);
var signedClampBir = CompileBirOracle(signedClampBoundary);
string signedModuleSha = Convert.ToHexStringLower(SHA256.HashData(signedClampBytes));
// Mutating the two same-typed signed comparison inputs preserves canonical HWIR structure but
// reverses the signed relation; the independent input oracle must detect it.
HwOperationNode signedCompareNode = signedClampModule.Nodes.OfType<HwOperationNode>().Single(node =>
    node.Id == signedGreaterThan.Result && node.Opcode == "lt_signed");
string[] reversedSignedOperands = signedCompareNode.Operands.ToArray();
(reversedSignedOperands[0], reversedSignedOperands[1]) =
    (reversedSignedOperands[1], reversedSignedOperands[0]);
HwModule reversedSignedModule = signedClampModule with
{
    Nodes = signedClampModule.Nodes.Select(node => node.Id == signedCompareNode.Id
        ? signedCompareNode with { Operands = reversedSignedOperands } : node).ToArray()
};
HwValidationResult reversedSignedValidation = hwirValidator.Validate(signedClampDesign with
    { Modules = [reversedSignedModule] });
Require(reversedSignedValidation.Accepted && reversedSignedValidation.Validated is not null,
    "Same-typed signed comparison operand-order mutation should remain structurally valid HWIR.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateReversedSignedClamp =
    CompileHwirEvaluator(reversedSignedValidation.Validated!.Design.Modules.Single());
static (sbyte Value, bool Clipped) IndependentClampAtMost(bool enabled, sbyte sample, sbyte ceiling)
{
    int promotedSum = (int)sample + (int)ceiling;

    bool clipped = enabled && promotedSum > 0;
    int wrappedSignedByte = ((promotedSum + 128) & 0xFF) - 128;
    return (clipped ? ceiling : (sbyte)wrappedSignedByte, clipped);
}
long signedClampComparisons = 0;
bool signedOrderMutationDetected = false;
(bool Enabled, sbyte Sample, sbyte Ceiling)? firstSignedMutationMismatch = null;
for (int enabled = 0; enabled < 2; enabled++)
for (int sampleValue = sbyte.MinValue; sampleValue <= sbyte.MaxValue; sampleValue++)
for (int ceilingValue = sbyte.MinValue; ceilingValue <= sbyte.MaxValue; ceilingValue++)
{
    bool enabledValue = enabled != 0;
    sbyte sampleValueSbyte = (sbyte)sampleValue;
    sbyte ceilingValueSbyte = (sbyte)ceilingValue;
    (sbyte Value, bool Clipped) expected = signedClampCompiledOracle(enabledValue,
        sampleValueSbyte, ceilingValueSbyte);
    (sbyte Value, bool Clipped) independent = IndependentClampAtMost(enabledValue,
        sampleValueSbyte, ceilingValueSbyte);
    Require(expected == independent,
        $"Compiled signed clamp and independent oracle differ at {enabledValue},{sampleValueSbyte},{ceilingValueSbyte}.");
    ulong[] expectedOutputs = [unchecked((byte)expected.Value), expected.Clipped ? 1UL : 0UL];
    ulong sampleBits = unchecked((byte)sampleValueSbyte);
    ulong ceilingBits = unchecked((byte)ceilingValueSbyte);
    IReadOnlyDictionary<string, ulong> inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["enabled"] = (ulong)enabled,
        ["sample"] = sampleBits,
        ["ceiling"] = ceilingBits
    };
    IReadOnlyDictionary<string, ulong> actualHwir = evaluateSignedClamp(inputs);
    Require(actualHwir["value"] == expectedOutputs[0] && actualHwir["clipped"] == expectedOutputs[1],
        $"Signed HWIR differs from independent oracle at {enabledValue},{sampleValueSbyte},{ceilingValueSbyte}.");
    Require(signedClampBir((ulong)enabled, sampleBits, ceilingBits).SequenceEqual(expectedOutputs),
        $"Signed BIR mismatch at {enabledValue},{sampleValueSbyte},{ceilingValueSbyte}.");
    ulong[] actualMlirOutputs = evaluateSignedClampMlir((uint)enabled, (uint)sampleBits, (uint)ceilingBits);
    Require(actualMlirOutputs.SequenceEqual(expectedOutputs),
        $"Signed MLIR mismatch at {enabledValue},{sampleValueSbyte},{ceilingValueSbyte}: actual=[{string.Join(",", actualMlirOutputs)}], expected=[{string.Join(",", expectedOutputs)}].");
    IReadOnlyDictionary<string, ulong> reversedSignedValues = evaluateReversedSignedClamp(inputs);
    if (!signedOrderMutationDetected &&
        (reversedSignedValues["value"] != expectedOutputs[0] || reversedSignedValues["clipped"] != expectedOutputs[1]))
    {
        signedOrderMutationDetected = true;
        firstSignedMutationMismatch = (enabledValue, sampleValueSbyte, ceilingValueSbyte);
    }
    signedClampComparisons++;
}
Require(signedClampComparisons == 131_072 && signedOrderMutationDetected &&
        firstSignedMutationMismatch == (true, sbyte.MinValue, sbyte.MinValue),
    $"Signed multi-result slice did not exhaust inputs or detect the signed-order mutation at its expected first mismatch: " +
    $"comparisons={signedClampComparisons}, detected={signedOrderMutationDetected}, first={firstSignedMutationMismatch}.");
signedClampContext.Unload();

// A byte limiter with bypass. Different method names, branch polarity and return sites
// must preserve both the limited sample and the clipping indicator.
string limiterSource = """
public static class Fixture
{
    public static (byte Level, bool Clipped) Limit(bool enabled, byte sample, byte ceiling)
    {
        if (enabled)
        {
            if (sample > ceiling) return (ceiling, true);
        }
        return (sample, false);
    }

    public static (byte Level, bool Clipped) ClampPeak(bool enabled, byte sample, byte ceiling)
    {
        if (!enabled) return (sample, false);
        if (sample <= ceiling) return (sample, false);
        return (ceiling, true);
    }
}
""".ReplaceLineEndings("\n");
var limiterCompilation = Compile(limiterSource, out var limiterPe);
var limiterContext = new AssemblyLoadContext("limiter", isCollectible: true);
var limiterType = limiterContext.LoadFromStream(new MemoryStream(limiterPe)).GetType("Fixture")!;
foreach (string name in new[] { "Limit", "ClampPeak" })
{
    var model = limiterType.GetMethod(name)!.CreateDelegate<Func<bool, byte, byte, (byte, bool)>>();
    var methodSymbol = Method(limiterCompilation, name);
    var lowered = new RoslynBehavioralScalarControlFlowBuilder()
        .BuildPureMultiResultAssignmentCfg(limiterCompilation, methodSymbol);
    var boundary = lowered.Boundary ?? throw new InvalidDataException(name + ": " + lowered.RefusalReason);
    Require(boundary.ExactSymbol == methodSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
        "Wrong limiter symbol.");
    string top = "synthetic_" + name;
    var options = twoReturnsOptions with
    {
        ModuleId = top, ModuleName = top, SemanticId = "synthetic-only." + name,
        OrderedInputPorts = ["enabled", "sample_in", "ceiling"],
        OrderedOutputs =
        [
            new(0, "Level", "level_out", "drive_level", new(8), false),
            new(1, "Clipped", "clipped", "drive_clipped", new(1), false)
        ],
        OperationMeanings = boundary.Body.Blocks.SelectMany(block => block.Instructions)
            .Where(i => i.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
                BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
            .ToDictionary(i => i.Result, _ => new BehavioralHwirOperationMeaning(HwOverflowMode.Wrap, HwFaultSemantics.None)),
        SourceOrigin = new("synthetic-only", new string('0', 40), "SyntheticMultiResultFixture.cs",
            "SyntheticMultiResultFixture", "Fixture", name,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(limiterSource))), HwSourceRole.Primary)
    };
    var materialized = BehavioralFunctionHwirMaterializer.Materialize(boundary, options);
    var validated = hwirValidator.Validate(materialized.Design ?? throw new InvalidDataException(materialized.Refusal))
        .Validated ?? throw new InvalidDataException("Invalid limiter HWIR.");
    var limiterBytes = canonicalSerializer.Serialize(validated);
    var restored = hwirValidator.Validate(canonicalSerializer.Deserialize(limiterBytes)).Validated!;
    Require(canonicalSerializer.Serialize(restored).AsSpan().SequenceEqual(limiterBytes), "Limiter round trip.");
    var bir = CompileBirOracle(boundary);
    var hwir = CompileHwirEvaluator(restored.Design.Modules.Single());
    var mlir = DiagnosticMlirOracle.Compile(CheckSyntheticMlir(validated, top,
        [new("enabled", HwPortDirection.Input, new(1)), new("sample_in", HwPortDirection.Input, new(8)),
         new("ceiling", HwPortDirection.Input, new(8)), new("level_out", HwPortDirection.Output, new(8)),
         new("clipped", HwPortDirection.Output, new(1))],
        "in %enabled : i1, in %sample_in : i8, in %ceiling : i8, out level_out : i8, out clipped : i1", "i8, i1"));
    for (uint enable = 0; enable < 2; enable++)
    for (uint sample = 0; sample < 256; sample++)
    for (uint ceiling = 0; ceiling < 256; ceiling++)
    {
        uint level = enable == 0 ? sample : Math.Min(sample, ceiling);
        bool clipped = level != sample;
        ulong[] expected = [level, clipped ? 1UL : 0UL];
        var actual = hwir(new Dictionary<string, ulong>
            { ["enabled"] = enable, ["sample_in"] = sample, ["ceiling"] = ceiling });
        Require(model(enable != 0, (byte)sample, (byte)ceiling) == ((byte)level, clipped) &&
            bir(enable, sample, ceiling).SequenceEqual(expected) &&
            actual["level_out"] == level && actual["clipped"] == expected[1] &&
            mlir(enable, sample, ceiling).SequenceEqual(expected),
            $"Limiter mismatch {name}({enable},{sample},{ceiling}).");
    }
    File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, top + ".hwir.json"), limiterBytes);
    Console.WriteLine($"SyntheticOnly {name} PASS C#/BIR/HWIR/MLIR=131072; validatorDigest={validated.CanonicalDigest}");
}
limiterContext.Unload();

Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateCfgHwir =
    CompileHwirEvaluator(cfgHwirValidation.Validated!.Design.Modules.Single());
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateTupleCfgHwir =
    CompileHwirEvaluator(tupleCfgRoundTrip.Validated!.Design.Modules.Single());
byte[] cfgCanonicalHwirBytes = canonicalSerializer.Serialize(cfgHwirValidation.Validated);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-scalar-cfg.hwir.json"),
    cfgCanonicalHwirBytes);
HwValidationResult cfgRoundTripValidation = hwirValidator.Validate(
    canonicalSerializer.Deserialize(cfgCanonicalHwirBytes));
Require(cfgRoundTripValidation.Accepted && cfgRoundTripValidation.Validated is not null &&
        canonicalSerializer.Serialize(cfgRoundTripValidation.Validated).AsSpan()
            .SequenceEqual(cfgCanonicalHwirBytes),
    "Acyclic CFG HWIR did not round-trip and revalidate byte-identically.");
long cfgComparisons = 0;
bool cfgPolarityMutationDetected = false;
HwModule cfgModule = cfgMaterialization.Design.Modules.Single();
HwOutputDriveNode cfgOutputDrive = cfgModule.Nodes.OfType<HwOutputDriveNode>().Single();
HwNode outputMux = cfgModule.Nodes.Single(node => node.Id == cfgOutputDrive.Value);
Require(IsSelectMux(outputMux), "Scalar CFG output must be driven by a typed mux node.");
HwModule invertedCfgModule = cfgModule with
{
    Nodes = cfgModule.Nodes.Select(node => node switch
    {
        HwMuxNode mux when mux.Id == outputMux.Id => mux with
            { WhenTrue = mux.WhenFalse, WhenFalse = mux.WhenTrue },
        HwOperationNode { Opcode: "mux", Operands.Count: 3 } op when op.Id == outputMux.Id => op with
            { Operands = [op.Operands[0], op.Operands[2], op.Operands[1]] },
        _ => node
    }).ToArray()
};
HwValidationResult invertedCfgValidation = hwirValidator.Validate(cfgMaterialization.Design with
    { Modules = [invertedCfgModule] });
Require(invertedCfgValidation.Accepted && invertedCfgValidation.Validated is not null,
    "Branch-polarity CFG mutation should remain structurally valid for oracle detection.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateInvertedCfgHwir =
    CompileHwirEvaluator(invertedCfgValidation.Validated!.Design.Modules.Single());
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool condition = choose != 0;
    byte expected = selectBranchOracle(condition, (byte)left, (byte)right);
    var inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose"] = (ulong)choose, ["left"] = (ulong)left, ["right"] = (ulong)right
    };
    ulong actual = evaluateCfgHwir(inputs)["result"];
    Require(actual == expected,
        $"Acyclic CFG HWIR differs from compiled-C# oracle for {condition},{left},{right}: {actual} != {expected}.");
    cfgPolarityMutationDetected |= evaluateInvertedCfgHwir(inputs)["result"] != expected;
    cfgComparisons++;
}
Require(cfgComparisons == 131_072 && cfgPolarityMutationDetected,
    "Acyclic CFG HWIR did not exhaust its input domain or detect branch-polarity mutation.");
long tupleCfgComparisons = 0;
for (int choose = 0; choose < 2; choose++)
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    bool condition = choose != 0;
    (byte expectedSelected, bool expectedTookTrue) = selectBranchWithFlagOracle(condition, (byte)left, (byte)right);
    IReadOnlyDictionary<string, ulong> actual = evaluateTupleCfgHwir(new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose"] = (ulong)choose, ["left"] = (ulong)left, ["right"] = (ulong)right
    });
    Require(actual["selected"] == expectedSelected && actual["took_true"] == (expectedTookTrue ? 1UL : 0UL),
        $"Multi-result CFG HWIR differs from compiled-C# oracle for {condition},{left},{right}.");
    tupleCfgComparisons++;
}
Require(tupleCfgComparisons == 131_072,
    "Multi-result CFG HWIR did not exhaust its branch/byte input domain.");
long duplicateAliasComparisons = 0;
for (int choose = 0; choose < 2; choose++)
{
    bool condition = choose != 0;
    (bool expectedFirst, bool expectedSecond) = duplicateAliasOracle(condition);
    IReadOnlyDictionary<string, ulong> actual = duplicateAliasEvaluator(
        new Dictionary<string, ulong>(StringComparer.Ordinal) { ["choose"] = (ulong)choose });
    Require(actual["first"] == (expectedFirst ? 1UL : 0UL) &&
            actual["second"] == (expectedSecond ? 1UL : 0UL),
        $"Opted-in aliased CFG outputs differ from compiled-C# oracle for {condition}.");
    duplicateAliasComparisons++;
}
Require(duplicateAliasComparisons == 2,
    "Opted-in within-site aliased CFG outputs did not cover both Boolean inputs.");
BehavioralControlFlowIrResult nestedCfgBuilt = new RoslynBehavioralScalarControlFlowBuilder()
    .BuildPureAssignmentCfg(compilation, Method(compilation, "SelectThree"));
Require(nestedCfgBuilt.Accepted, "Expected nested three-way assignment CFG to lower: " + nestedCfgBuilt.RefusalReason);
BehavioralScalarControlFlowFunction nestedCfgFunction = nestedCfgBuilt.Function!;
Require(nestedCfgFunction.BlockArguments.Count == 1 &&
        nestedCfgFunction.BlockArguments[0].IncomingByPredecessor.Count == 3,
    "Nested three-way assignment fixture must expose one three-predecessor block argument.");
BehavioralFunctionBoundary nestedCfgProjection =
    BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(nestedCfgFunction);
BehavioralFunctionBoundary nestedCfgBoundary = nestedCfgProjection with
{
    Body = nestedCfgProjection.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
};
var nestedCfgMaterializationOptions = cfgMaterializationOptions with
{
    ModuleId = "synthetic_nested_cfg",
    ModuleName = "synthetic_nested_cfg",
    SemanticId = "synthetic-only.SelectThree",
    OrderedInputPorts = ["choose_first", "choose_second", "first", "second", "fallback"],
    OrderedOutputs = [new BehavioralHwirOutputBinding(0, "return", "result", "nested_cfg_drive_result",
        new HwBitVectorType(8), AllowAlias: false)]
};
BehavioralFunctionHwirMaterializationResult nestedCfgMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(nestedCfgBoundary, nestedCfgMaterializationOptions);
Require(nestedCfgMaterialization.Accepted && nestedCfgMaterialization.Design is not null,
    "Common materializer refused a three-predecessor block argument: " + nestedCfgMaterialization.Refusal);
HwValidationResult nestedCfgHwirValidation = hwirValidator.Validate(nestedCfgMaterialization.Design!);
Require(nestedCfgHwirValidation.Accepted && nestedCfgHwirValidation.Validated is not null,
    "Three-predecessor CFG HWIR failed validation: " +
    string.Join(", ", nestedCfgHwirValidation.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
byte[] nestedCfgCanonicalHwirBytes = canonicalSerializer.Serialize(nestedCfgHwirValidation.Validated!);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "generic-diagnostic-three-way-cfg.hwir.json"),
    nestedCfgCanonicalHwirBytes);
HwValidationResult nestedCfgRoundTripValidation = hwirValidator.Validate(
    canonicalSerializer.Deserialize(nestedCfgCanonicalHwirBytes));
Require(nestedCfgRoundTripValidation.Accepted && nestedCfgRoundTripValidation.Validated is not null &&
        canonicalSerializer.Serialize(nestedCfgRoundTripValidation.Validated).AsSpan()
            .SequenceEqual(nestedCfgCanonicalHwirBytes),
    "Three-predecessor CFG HWIR did not round-trip and revalidate byte-identically.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluateNestedCfgHwir =
    CompileHwirEvaluator(nestedCfgRoundTripValidation.Validated!.Design.Modules.Single());
long nestedCfgComparisons = 0;
for (int input = 0; input <= byte.MaxValue; input++)
for (int branchBits = 0; branchBits < 4; branchBits++)
{
    bool chooseFirst = (branchBits & 1) != 0;
    bool chooseSecond = (branchBits & 2) != 0;
    byte first = (byte)input;
    byte second = (byte)(input + 73);
    byte fallback = (byte)(input + 149);
    byte expected = selectThreeOracle(chooseFirst, chooseSecond, first, second, fallback);
    var inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose_first"] = chooseFirst ? 1UL : 0UL,
        ["choose_second"] = chooseSecond ? 1UL : 0UL,
        ["first"] = first,
        ["second"] = second,
        ["fallback"] = fallback
    };
    ulong actual = evaluateNestedCfgHwir(inputs)["result"];
    Require(actual == expected,
        $"Three-predecessor CFG HWIR differs from compiled-C# oracle for {chooseFirst},{chooseSecond},{first},{second},{fallback}: {actual} != {expected}.");
    nestedCfgComparisons++;
}
Require(nestedCfgComparisons == 1_024,
    "Three-predecessor CFG HWIR did not cover all branch combinations and byte values.");
var permutedIncomingValues = nestedCfgFunction.BlockArguments[0].IncomingByPredecessor
    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
string[] mergePredecessors = permutedIncomingValues.Keys.Order(StringComparer.Ordinal).ToArray();
Require(mergePredecessors.Length == 3, "Expected exactly three ordered predecessors for merge mutation.");
(permutedIncomingValues[mergePredecessors[0]], permutedIncomingValues[mergePredecessors[1]]) =
    (permutedIncomingValues[mergePredecessors[1]], permutedIncomingValues[mergePredecessors[0]]);
BehavioralScalarControlFlowFunction permutedMergeFunction = nestedCfgFunction with
{
    BlockArguments = [nestedCfgFunction.BlockArguments[0] with { IncomingByPredecessor = permutedIncomingValues }]
};
BehavioralFunctionBoundary permutedMergeProjection =
    BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(permutedMergeFunction);
BehavioralFunctionHwirMaterializationResult permutedMergeMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(permutedMergeProjection with
    {
        Body = permutedMergeProjection.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
    }, nestedCfgMaterializationOptions);
Require(permutedMergeMaterialization.Accepted && permutedMergeMaterialization.Design is not null,
    "A complete same-typed predecessor permutation should lower for independent oracle detection: " +
    permutedMergeMaterialization.Refusal);
HwValidationResult permutedMergeValidation = hwirValidator.Validate(permutedMergeMaterialization.Design!);
Require(permutedMergeValidation.Accepted && permutedMergeValidation.Validated is not null,
    "Permuted predecessor HWIR should remain structurally valid for oracle detection.");
Func<IReadOnlyDictionary<string, ulong>, IReadOnlyDictionary<string, ulong>> evaluatePermutedMergeHwir =
    CompileHwirEvaluator(permutedMergeValidation.Validated!.Design.Modules.Single());
bool mergePermutationDetected = false;
for (int input = 0; input <= byte.MaxValue; input++)
for (int branchBits = 0; branchBits < 4; branchBits++)
{
    bool chooseFirst = (branchBits & 1) != 0;
    bool chooseSecond = (branchBits & 2) != 0;
    byte first = (byte)input;
    byte second = (byte)(input + 73);
    byte fallback = (byte)(input + 149);
    byte expected = selectThreeOracle(chooseFirst, chooseSecond, first, second, fallback);
    var inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["choose_first"] = chooseFirst ? 1UL : 0UL,
        ["choose_second"] = chooseSecond ? 1UL : 0UL,
        ["first"] = first,
        ["second"] = second,
        ["fallback"] = fallback
    };
    mergePermutationDetected |= evaluatePermutedMergeHwir(inputs)["result"] != expected;
}
Require(mergePermutationDetected, "Oracle did not detect a predecessor-to-value permutation.");
BehavioralFunctionHwirMaterializationResult cyclicCfgMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureCfgBoundary with
    {
        Body = syntheticPureCfgBoundary.Body with
        {
            Blocks = syntheticPureCfgBoundary.Body.Blocks.Select(block =>
            {
                if (block.Id == cfgReturnBlocks[0].Id)
                    return block with
                    {
                        TerminatorKind = BehavioralTerminatorKind.Branch,
                        Condition = null,
                        TrueTarget = cfgReturnBlocks[1].Id,
                        FalseTarget = null,
                        ReturnValues = []
                    };
                if (block.Id == cfgReturnBlocks[1].Id)
                    return block with
                    {
                        TerminatorKind = BehavioralTerminatorKind.Branch,
                        Condition = null,
                        TrueTarget = cfgReturnBlocks[0].Id,
                        FalseTarget = null,
                        ReturnValues = []
                    };
                return block;
            }).ToArray()
        }
    }, cfgMaterializationOptions);
Require(!cyclicCfgMaterialization.Accepted && cyclicCfgMaterialization.Design is null &&
        cyclicCfgMaterialization.Refusal?.Contains("loop/backedge", StringComparison.Ordinal) == true,
    "A non-entry CFG backedge must be rejected by the acyclic topology gate.");
BehavioralFunctionHwirMaterializationResult unprovenCfgMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(cfgBoundary, cfgMaterializationOptions);
Require(!unprovenCfgMaterialization.Accepted && unprovenCfgMaterialization.Design is null &&
        unprovenCfgMaterialization.Refusal?.Contains("not proven pure", StringComparison.Ordinal) == true,
    "CFG materialization must refuse an unproven effect boundary.");
BehavioralFunctionHwirMaterializationResult unavailableConditionMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureCfgBoundary with
    {
        Body = syntheticPureCfgBoundary.Body with
        {
            Blocks = syntheticPureCfgBoundary.Body.Blocks.Select(block =>
                block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch
                    ? block with { Condition = "unavailable_condition" }
                    : block).ToArray()
        }
    }, cfgMaterializationOptions);
Require(!unavailableConditionMaterialization.Accepted && unavailableConditionMaterialization.Design is null,
    "CFG materialization must refuse a condition unavailable in its source block.");
BehavioralFunctionHwirMaterializationResult orphanCfgArgumentMaterialization =
    BehavioralFunctionHwirMaterializer.Materialize(syntheticPureCfgBoundary with
    {
        Body = syntheticPureCfgBoundary.Body with
        {
            BlockArguments = [new BehavioralBlockArgument("orphan_arg", "missing_block",
                cfgFunction.ReturnType, new Dictionary<string, string>(StringComparer.Ordinal))]
        }
    }, cfgMaterializationOptions);
Require(!orphanCfgArgumentMaterialization.Accepted && orphanCfgArgumentMaterialization.Design is null,
    "A CFG with an orphan block argument must fail closed before HWIR materialization.");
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
var evaluateExpression = CompileBirOracle(multiBoundary);
long comparisons = 0;
bool swappedFlagMutationDetected = false;
bool genericSwappedOutputMutationDetected = false;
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
    ulong[] actual = evaluateExpression((ulong)a, (ulong)b, incoming ? 1UL : 0UL);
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
    IReadOnlyDictionary<string, ulong> genericHwirValues = evaluateGenericHwir(hwirInputs);
    ulong[] actualGenericHwir = outputNames.Select(name => genericHwirValues[name]).ToArray();
    Require(actualGenericHwir.SequenceEqual(expectedBits),
        $"Generic diagnostic HWIR model mismatch for {a},{b},{incoming}: got {string.Join(',', actualGenericHwir)} expected {string.Join(',', expectedBits)}.");
    IReadOnlyDictionary<string, ulong> genericSwappedValues = evaluateGenericSwappedHwir(hwirInputs);
    genericSwappedOutputMutationDetected |= outputNames.Select(name => genericSwappedValues[name])
        .Where((value, index) => value != expectedBits[index]).Any();
    IReadOnlyDictionary<string, ulong> swappedValues = evaluateSwappedHwir(hwirInputs);
    swappedFlagMutationDetected |= swappedValues["cy"] != expectedBits[1] || swappedValues["ac"] != expectedBits[2];
    IReadOnlyDictionary<string, ulong> invertedValues = evaluateInvertedCarryHwir(hwirInputs);
    invertedCarryMutationDetected |= invertedValues["cy"] != expectedBits[1];
    comparisons++;
}
Require(swappedFlagMutationDetected, "Exhaustive oracle did not detect the same-width Carry/AuxCarry output misbinding.");
Require(genericSwappedOutputMutationDetected,
    "Exhaustive oracle did not detect the common materializer's same-width ordered output binding mutation.");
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
ulong[] mutated = CompileBirOracle(BehavioralFunctionBoundaryAdapter.FromMultiResult(arithmeticMutation))(1, 1, 1);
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
var multiResultCfgBuilder = new RoslynBehavioralScalarControlFlowBuilder();
BehavioralFunctionBoundaryBuildResult invalidMultiResultCfgSignature = multiResultCfgBuilder
    .BuildPureMultiResultAssignmentCfg(compilation, Method(compilation, "ScalarIdentity"));
Require(!invalidMultiResultCfgSignature.Accepted && invalidMultiResultCfgSignature.RefusalCode == "BIRCFG0001",
    "Multi-result CFG builder accepted a scalar return signature.");
using var canceledMultiResultCfg = new CancellationTokenSource();
canceledMultiResultCfg.Cancel();
BehavioralFunctionBoundaryBuildResult canceledInvalidMultiResultCfgSignature = multiResultCfgBuilder
    .BuildPureMultiResultAssignmentCfg(compilation, Method(compilation, "ScalarIdentity"),
        canceledMultiResultCfg.Token);
Require(!canceledInvalidMultiResultCfgSignature.Accepted &&
        canceledInvalidMultiResultCfgSignature.RefusalCode == "BIRCFG0001" &&
        canceledInvalidMultiResultCfgSignature.RefusalReason ==
            "Method signature is outside the bounded pure assignment CFG experiment.",
    "A canceled request bypassed the established multi-result signature refusal gate.");
bool validTupleCfgCancellationObserved = false;
try
{
    multiResultCfgBuilder.BuildPureMultiResultAssignmentCfg(compilation, Method(compilation, "Effectful"),
        canceledMultiResultCfg.Token);
}
catch (OperationCanceledException)
{
    validTupleCfgCancellationObserved = true;
}
Require(validTupleCfgCancellationObserved,
    "A canceled request with an in-profile tuple signature did not preserve cancellation after signature validation.");
BehavioralFunctionBoundaryBuildResult effectfulMultiResultCfg = multiResultCfgBuilder
    .BuildPureMultiResultAssignmentCfg(compilation, Method(compilation, "Effectful"));
Require(!effectfulMultiResultCfg.Accepted && effectfulMultiResultCfg.RefusalCode == "BIRCFG0001",
    "Multi-result CFG builder accepted an effectful tuple return.");
BehavioralFunctionBoundaryBuildResult foreignMultiResultCfg = multiResultCfgBuilder
    .BuildPureMultiResultAssignmentCfg(compilation, Method(foreignCompilation, "AddWithSelectedCarry"));
Require(!foreignMultiResultCfg.Accepted && foreignMultiResultCfg.RefusalCode == "BIRCFG0001" &&
        foreignMultiResultCfg.RefusalReason!.Contains("exact supplied method symbol", StringComparison.Ordinal),
    "Multi-result CFG builder accepted a method symbol from a foreign compilation.");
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
string materializerHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(repository.FullName,
    "src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs"))));
string peHash = Convert.ToHexStringLower(SHA256.HashData(fixturePe));
string canonicalHwirHash = Convert.ToHexStringLower(SHA256.HashData(canonicalHwirBytes));
var compatibilityMatrix = new
{
    schema = "circuitweave.cwint06-diagnostic-profile-matrix/v1",
    matrixScope = "single_profile_partial",
    U0CompatibilityMatrix = "Open",
    classification = "DiagnosticOnly/NotAdmitted",
    semanticDisposition = "SyntheticOnly",
    productionMaterializer = "NotImplemented",
    profiles = new[]
    {
        new
        {
            profileId = "synthetic-add-with-flags-six-output",
            operation = "Fixture.AddWithFlags(byte,byte,bool)",
            sourceKind = "synthetic fixture; not emu8080 source",
            sourceSha256 = fixtureHash,
            modelSourceSha256 = sourceHash,
            builderSourceSha256 = builderHash,
            diagnosticMaterializerSourceSha256 = materializerHash,
            compiledPe = new { byteLength = fixturePe.Length, sha256 = peHash },
            parameters = method.Parameters.Select(parameter => new
            {
                ordinal = parameter.Ordinal,
                name = parameter.Name,
                clrType = parameter.Type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)
            }).ToArray(),
            outputs = function.Outputs.OrderBy(output => output.Ordinal).Select(output => new
            {
                ordinal = output.Ordinal,
                name = output.Name,
                valueSelector = output.Value,
                width = output.Type.Width,
                signed = output.Type.IsSigned,
                boolean = output.Type.IsBoolean,
                clrType = output.Type.ClrType
            }).ToArray(),
            evidence = new
            {
                comparisonCount = comparisons,
                independentCompiledCSharpOracle = "Passed",
                independentArithmeticParityOracle = "Passed",
                outputOrderMutationDetected = swappedFlagMutationDetected,
                invertedCarryMutationDetected,
                canonicalHwir = new
                {
                    status = "ValidatedAndRoundTripped",
                    byteLength = canonicalHwirBytes.Length,
                    rawSha256 = canonicalHwirHash,
                    validatorDigest = hwirValidation.Validated!.CanonicalDigest
                },
                genericDiagnosticHwir = new
                {
                    status = "ValidatedRoundTrippedAndExhaustivelyChecked",
                    byteLength = genericCanonicalHwirBytes.Length,
                    rawSha256 = Convert.ToHexStringLower(SHA256.HashData(genericCanonicalHwirBytes)),
                    validatorDigest = genericRoundTripValidation.Validated!.CanonicalDigest,
                    unprovenEffectsRefused = !unprovenMaterialization.Accepted,
                    missingOperationSemanticsRefused = !missingOperationMeaning.Accepted
                }
            },
            layers = new
            {
                roslyn = new
                {
                    status = "SyntheticCompilationPassed",
                    exactSymbol = method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                    ownedSymbolSelected = built.Accepted
                },
                behavioralIr = new
                {
                    status = "ValidatedAndExhaustivelyChecked",
                    oracleVectors = comparisons,
                    effectStatus = multiBody.EffectStatus.ToString()
                },
                birToHwir = new
                {
                    status = "TestOnlyMapperPassed",
                    mapper = "MapToHwir"
                },
                genericDiagnosticMaterializer = new
                {
                    status = "ValidatedAndExhaustivelyChecked",
                    sourceSha256 = materializerHash,
                    classification = "SyntheticOnly/DiagnosticOnly",
                    scalarCfg = "ValidatedAndExhaustivelyChecked",
                    scalarCfgComparisons = cfgComparisons,
                    scalarCfgPolarityMutationDetected = cfgPolarityMutationDetected,
                    unprovenEffects = "Refused",
                    missingOperationSemantics = "Refused"
                },
                canonicalHwir = new
                {
                    status = "ValidatedAndRoundTripped",
                    byteLength = canonicalHwirBytes.Length,
                    rawSha256 = canonicalHwirHash,
                    validatorDigest = hwirValidation.Validated!.CanonicalDigest
                },
                circt = new { status = "NotRun" },
                rtl = new { status = "NotRun" },
                actualOpsAdc = new { status = "NotRun" },
                sourceCapture = new { status = "NotEstablished" },
                sourceToRtl = new { status = "Unmapped" },
                studio = new { status = "NotRun" }
            }
        }
    },
    additionalSyntheticChecks = new
    {
        genericMaterializerUnusedFormal = new
        {
            operation = "Fixture.WithUnusedMiddle(byte,ushort,byte)",
            scope = "SyntheticOnly/DiagnosticOnly",
            orderedInputPorts = unusedMiddlePorts,
            presentArgumentOrdinals = unusedMiddleFunction.Instructions
                .Where(instruction => instruction.Opcode == BehavioralOpcode.Argument)
                .Select(instruction => instruction.ArgumentOrdinal).Order().ToArray(),
            comparisons = unusedMiddleComparisons,
            outputs = new[] { "result", "carry" },
            canonicalHwir = new
            {
                status = "ValidatedAndRoundTripped",
                byteLength = unusedMiddleCanonicalHwirBytes.Length,
                rawSha256 = Convert.ToHexStringLower(SHA256.HashData(unusedMiddleCanonicalHwirBytes)),
                validatorDigest = unusedMiddleRoundTripValidation.Validated!.CanonicalDigest
            }
        },
        genericMaterializerScalarSingleReturn = new
        {
            operation = "Fixture.ScalarIdentity(byte)",
            scope = "SyntheticOnly/DiagnosticOnly",
            resultCount = scalarBoundary.Results.Count,
            comparisons = scalarComparisons,
            canonicalHwir = new
            {
                status = "ValidatedAndRoundTripped",
                byteLength = scalarCanonicalHwirBytes.Length,
                rawSha256 = Convert.ToHexStringLower(SHA256.HashData(scalarCanonicalHwirBytes)),
                validatorDigest = scalarRoundTripValidation.Validated!.CanonicalDigest
            }
        },
        genericMaterializerScalarCfg = new
        {
            operation = "Fixture.SelectBranch(bool,byte,byte)",
            scope = "SyntheticOnly/DiagnosticOnly",
            resultCount = cfgBoundary.Results.Count,
            comparisons = cfgComparisons,
            polarityMutationDetected = cfgPolarityMutationDetected,
            nestedThreeWayOperation = "Fixture.SelectThree(bool,bool,byte,byte,byte)",
            nestedThreeWayBlockArgumentCount = nestedCfgFunction.BlockArguments.Count,
            nestedThreeWayIncomingPredecessorCount = nestedCfgFunction.BlockArguments[0].IncomingByPredecessor.Count,
            nestedThreeWayComparisons = nestedCfgComparisons,
            predecessorPermutationMutationDetected = mergePermutationDetected,
            nestedThreeWayCanonicalHwir = new
            {
                status = "ValidatedAndRoundTripped",
                byteLength = nestedCfgCanonicalHwirBytes.Length,
                rawSha256 = Convert.ToHexStringLower(SHA256.HashData(nestedCfgCanonicalHwirBytes)),
                validatorDigest = nestedCfgRoundTripValidation.Validated!.CanonicalDigest
            },
            muxCount = cfgModule.Nodes.OfType<HwMuxNode>().Count(),
            canonicalHwir = new
            {
                status = "ValidatedAndRoundTripped",
                byteLength = cfgCanonicalHwirBytes.Length,
                rawSha256 = Convert.ToHexStringLower(SHA256.HashData(cfgCanonicalHwirBytes)),
                validatorDigest = cfgRoundTripValidation.Validated!.CanonicalDigest
            }
        },
        genericMaterializerSelectedCarryCfg = new
        {
            operation = "Fixture.AddWithSelectedCarry(byte,byte,bool)",
            scope = "SyntheticOnly/DiagnosticOnly",
            composition = "branch-selected carry-in -> block-argument join -> typed add/flags",
            outputs = new[] { "result", "cy", "ac", "z", "s", "p" },
            blockArgumentCount = selectedCarryBoundary.Body.BlockArguments.Count,
            incomingPredecessorCount = selectedCarryPhi.IncomingByPredecessor.Count,
            comparisons = selectedCarryComparisons,
            independentCompiledCSharpOracle = "Passed",
            independentArithmeticParityOracle = "Passed",
            selectorMutationRefused = true,
            outputOrderMutationRefused = true,
            carryMappingMutationDetected = selectedCarryMappingMutationDetected,
            canonicalHwir = new
            {
                status = "ValidatedAndRoundTripped",
                byteLength = selectedCarryCanonicalBytes.Length,
                rawSha256 = Convert.ToHexStringLower(SHA256.HashData(selectedCarryCanonicalBytes)),
                validatorDigest = selectedCarryRoundTrip.Validated!.CanonicalDigest
            },
            actualOpsAdc = "NotEstablished",
            sourceCapture = "NotRun",
            rtl = "NotRun",
            sourceToRtl = "Unmapped"
        },
        genericMaterializerAssignedTupleCfg = new
        {
            operation = "Fixture.SelectTupleAssigned(bool,byte,byte):(byte,bool)",
            equivalentProfile = "Fixture.SelectTwoReturns(bool,byte,byte):(byte,bool)",
            scope = "SyntheticOnly/DiagnosticOnly",
            returnSites = 1,
            orderedResultSelectors = tupleAssignedBoundary.Selectors.Count,
            blockArgumentCount = tupleAssignedBoundary.Body.BlockArguments.Count,
            comparisons = assignedTupleComparisons,
            independentCompiledCSharpOracle = "Passed",
            independentFormulaOracle = "Passed",
            birPathInterpreter = "Passed",
            hwirEvaluator = "Passed",
            mlirEvaluator = "Passed",
            effectfulBranchRefused = !effectfulTupleAssignedBuild.Accepted,
            invertedFlagMutationDetected = invertedTupleFlagValues[1] != 1,
            canonicalHwir = new
            {
                status = "ValidatedAndRoundTripped",
                byteLength = tupleAssignedBytes.Length,
                rawSha256 = Convert.ToHexStringLower(SHA256.HashData(tupleAssignedBytes)),
                validatorDigest = tupleAssignedRoundTrip.Validated!.CanonicalDigest
            },
            actualOpsAdc = "NotEstablished",
            sourceCapture = "NotRun",
            rtl = "NotRun",
            studio = "NotRun",
            sourceToRtl = "Unmapped"
        }
    }
};
byte[] compatibilityMatrixBytes = JsonSerializer.SerializeToUtf8Bytes(compatibilityMatrix,
    new JsonSerializerOptions { WriteIndented = true });
using (JsonDocument matrixDocument = JsonDocument.Parse(compatibilityMatrixBytes))
{
    JsonElement matrixRoot = matrixDocument.RootElement;
    JsonElement firstProfileLayers = matrixRoot.GetProperty("profiles")[0].GetProperty("layers");
    JsonElement unusedFormalCheck = matrixRoot.GetProperty("additionalSyntheticChecks")
        .GetProperty("genericMaterializerUnusedFormal");
    JsonElement scalarSingleReturnCheck = matrixRoot.GetProperty("additionalSyntheticChecks")
        .GetProperty("genericMaterializerScalarSingleReturn");
    JsonElement scalarCfgCheck = matrixRoot.GetProperty("additionalSyntheticChecks")
        .GetProperty("genericMaterializerScalarCfg");
    JsonElement selectedCarryCfgCheck = matrixRoot.GetProperty("additionalSyntheticChecks")
        .GetProperty("genericMaterializerSelectedCarryCfg");
    JsonElement assignedTupleCfgCheck = matrixRoot.GetProperty("additionalSyntheticChecks")
        .GetProperty("genericMaterializerAssignedTupleCfg");
    Require(matrixRoot.GetProperty("matrixScope").GetString() == "single_profile_partial" &&
            matrixRoot.GetProperty("U0CompatibilityMatrix").GetString() == "Open" &&
            matrixRoot.GetProperty("semanticDisposition").GetString() == "SyntheticOnly" &&
            unusedFormalCheck.GetProperty("comparisons").GetInt64() == 65_536 &&
            unusedFormalCheck.GetProperty("presentArgumentOrdinals").EnumerateArray()
                .Select(ordinal => ordinal.GetInt32()).SequenceEqual([0, 2]) &&
            unusedFormalCheck.GetProperty("canonicalHwir").GetProperty("status").GetString() ==
                "ValidatedAndRoundTripped" &&
            scalarSingleReturnCheck.GetProperty("resultCount").GetInt32() == 1 &&
            scalarSingleReturnCheck.GetProperty("comparisons").GetInt64() == 256 &&
            scalarSingleReturnCheck.GetProperty("canonicalHwir").GetProperty("status").GetString() ==
                "ValidatedAndRoundTripped" &&
            scalarCfgCheck.GetProperty("comparisons").GetInt64() == 131_072 &&
            scalarCfgCheck.GetProperty("polarityMutationDetected").GetBoolean() &&
            scalarCfgCheck.GetProperty("nestedThreeWayBlockArgumentCount").GetInt32() == 1 &&
            scalarCfgCheck.GetProperty("nestedThreeWayIncomingPredecessorCount").GetInt32() == 3 &&
            scalarCfgCheck.GetProperty("nestedThreeWayComparisons").GetInt64() == 1_024 &&
            scalarCfgCheck.GetProperty("predecessorPermutationMutationDetected").GetBoolean() &&
            scalarCfgCheck.GetProperty("nestedThreeWayCanonicalHwir").GetProperty("status").GetString() ==
                "ValidatedAndRoundTripped" &&
            scalarCfgCheck.GetProperty("canonicalHwir").GetProperty("status").GetString() ==
                "ValidatedAndRoundTripped" &&
            selectedCarryCfgCheck.GetProperty("comparisons").GetInt64() == 131_072 &&
            selectedCarryCfgCheck.GetProperty("blockArgumentCount").GetInt32() == 1 &&
            selectedCarryCfgCheck.GetProperty("incomingPredecessorCount").GetInt32() == 2 &&
            selectedCarryCfgCheck.GetProperty("carryMappingMutationDetected").GetBoolean() &&
            selectedCarryCfgCheck.GetProperty("canonicalHwir").GetProperty("status").GetString() ==
                "ValidatedAndRoundTripped" &&
            selectedCarryCfgCheck.GetProperty("actualOpsAdc").GetString() == "NotEstablished" &&
            selectedCarryCfgCheck.GetProperty("rtl").GetString() == "NotRun" &&
            assignedTupleCfgCheck.GetProperty("comparisons").GetInt64() == 131_072 &&
            assignedTupleCfgCheck.GetProperty("returnSites").GetInt32() == 1 &&
            assignedTupleCfgCheck.GetProperty("orderedResultSelectors").GetInt32() == 2 &&
            assignedTupleCfgCheck.GetProperty("blockArgumentCount").GetInt32() == 2 &&
            assignedTupleCfgCheck.GetProperty("effectfulBranchRefused").GetBoolean() &&
            assignedTupleCfgCheck.GetProperty("invertedFlagMutationDetected").GetBoolean() &&
            assignedTupleCfgCheck.GetProperty("canonicalHwir").GetProperty("status").GetString() ==
                "ValidatedAndRoundTripped" &&
            firstProfileLayers.GetProperty("genericDiagnosticMaterializer").GetProperty("scalarCfg").GetString() ==
                "ValidatedAndExhaustivelyChecked" &&
            firstProfileLayers.GetProperty("circt").GetProperty("status").GetString() == "NotRun" &&
            firstProfileLayers.GetProperty("rtl").GetProperty("status").GetString() == "NotRun" &&
            firstProfileLayers.GetProperty("actualOpsAdc").GetProperty("status").GetString() == "NotRun" &&
            firstProfileLayers.GetProperty("sourceCapture").GetProperty("status").GetString() == "NotEstablished" &&
            firstProfileLayers.GetProperty("sourceToRtl").GetProperty("status").GetString() == "Unmapped" &&
            firstProfileLayers.GetProperty("studio").GetProperty("status").GetString() == "NotRun",
        "Compatibility matrix must remain a partial synthetic profile and must not promote downstream layers.");
}
string compatibilityMatrixPath = Path.Combine(AppContext.BaseDirectory, "compatibility-matrix.json");
File.WriteAllBytes(compatibilityMatrixPath, compatibilityMatrixBytes);
string compatibilityMatrixHash = Convert.ToHexStringLower(SHA256.HashData(compatibilityMatrixBytes));
Console.WriteLine($"CompatibilityMatrix path={compatibilityMatrixPath}; bytes={compatibilityMatrixBytes.Length}; sha256={compatibilityMatrixHash}; scope=single_profile_partial; U0=Open.");
Console.WriteLine($"Generic materializer supplemental synthetic checks PASS; unusedFormalComparisons={unusedMiddleComparisons}; scalarSingleReturnComparisons={scalarComparisons}; scalarCanonicalHwirBytes={scalarCanonicalHwirBytes.Length}; scalarCanonicalHwirSha256={Convert.ToHexStringLower(SHA256.HashData(scalarCanonicalHwirBytes))}; scalarValidatorDigest={scalarRoundTripValidation.Validated.CanonicalDigest}.");
Console.WriteLine($"SyntheticOnly multi-result acyclic CFG PASS; oracleComparisons={tupleCfgComparisons}; outputs=selected/u8,took_true/bool; malformedSelectorRefusal=true; canonicalRoundTrip=true; hwirBytes={tupleCfgCanonicalBytes.Length}; hwirSha256={Convert.ToHexStringLower(SHA256.HashData(tupleCfgCanonicalBytes))}; validatorDigest={tupleCfgRoundTrip.Validated!.CanonicalDigest}; effectProof=fixtureOnly; RoslynSourceCapture=NotRun; RTL=NotRun.");
Console.WriteLine($"SyntheticOnly held-out arithmetic/flags CFG composition PASS; oracleComparisons={selectedCarryComparisons}; outputs=result/CY/AC/Z/S/P; carryJoinBlockArguments={selectedCarryPhi.IncomingByPredecessor.Count}; selectorAndOutputOrderMutationsRefused=true; carryMappingMutationDetected={selectedCarryMappingMutationDetected}; independentCompiledCSharpOracle=Passed; independentArithmeticParityOracle=Passed; canonicalRoundTrip=true; hwirBytes={selectedCarryCanonicalBytes.Length}; hwirSha256={Convert.ToHexStringLower(SHA256.HashData(selectedCarryCanonicalBytes))}; validatorDigest={selectedCarryRoundTrip.Validated!.CanonicalDigest}; actualOpsADC=NotEstablished; sourceCapture=NotRun; RTL=NotRun; SourceToRTL=Unmapped; disposition=SyntheticOnly/DiagnosticOnly.");
Console.WriteLine($"SyntheticOnly Roslyn-extracted held-out arithmetic/flags CFG PASS; oracleComparisons={extractedSelectedCarryComparisons}; birPathCompared=true; mlirTextCompared=true; mlirCyAcMutationDetected=true; returnSites={extractedReturnBlocks.Length}; resultSelectors={extractedSelectedCarryBoundary.Selectors.Count}; blockArguments={extractedSelectedCarryBoundary.Body.BlockArguments.Count}; missingCaptureRefusal={missingCaptureRefused}; wrongCaptureTypeRefusal={wrongCaptureTypeRefused}; malformedSelectorSignatureTypeRefusals=true; canonicalRoundTrip=true; hwirBytes={extractedSelectedCarryBytes.Length}; hwirSha256={Convert.ToHexStringLower(SHA256.HashData(extractedSelectedCarryBytes))}; validatorDigest={extractedSelectedCarryRoundTrip.Validated!.CanonicalDigest}; actualOpsADC=NotEstablished; sourceCapture=NotRun; RTL=NotRun; SourceToRTL=Unmapped; disposition=SyntheticOnly/DiagnosticOnly.");
Console.WriteLine($"SyntheticOnly Roslyn-extracted two-return tuple CFG PASS; oracleComparisons={twoReturnComparisons}; birPathCompared=true; mlirTextCompared=true; returnSites={twoReturnsBlocks.Length}; resultSelectors={twoReturnsBoundary.Selectors.Count}; canonicalRoundTrip=true; hwirBytes={twoReturnsBytes.Length}; hwirSha256={Convert.ToHexStringLower(SHA256.HashData(twoReturnsBytes))}; validatorDigest={twoReturnsRoundTrip.Validated!.CanonicalDigest}; sourceCapture=NotRun; RTL=NotRun; disposition=SyntheticOnly/DiagnosticOnly.");
Console.WriteLine($"SyntheticOnly Roslyn-extracted three-return tuple CFG PASS; oracleComparisons={threeReturnComparisons}; compiledCSharp=true; birPathCompared=true; returnSites={threeReturnsBlocks.Length}; orderedResultSelectors={threeReturnsBoundary.Selectors.Count}; outputNames=selected/took_true; outputTypes=u8/bool; canonicalRoundTrip=true; hwirBytes={threeReturnsBytes.Length}; hwirSha256={Convert.ToHexStringLower(SHA256.HashData(threeReturnsBytes))}; validatorDigest={threeReturnsRoundTrip.Validated!.CanonicalDigest}; validBranchResultMutationDetected={threeReturnBranchMutationDetected}; effectfulSiblingRefusal={threeReturnEffectRefusal.RefusalCode}; sourceCapture=NotRun; RTL=NotRun; disposition=SyntheticOnly/DiagnosticOnly.");
Console.WriteLine($"SyntheticOnly held-out equivalent/renamed Roslyn tuple CFGs PASS; methods={string.Join(',', renamedCfgRuns.Select(run => run.Name))}; comparisonsPerMethod={renamedCfgComparisons}; formsShareOneBuilderAdapterMaterializer=true; canonicalRoundTrips={renamedCfgRuns.Count}; sourceFormsSemanticallyEqual=true; effectMutationRefused={effectMutationRefusal1.RefusalCode}; sourceCapture=NotRun; actualOpsADC=NotEstablished; RTL=NotRun; SourceToRTL=Unmapped; disposition=SyntheticOnly/DiagnosticOnly.");
Console.WriteLine($"SyntheticOnly within-return alias CFG PASS; oracleComparisons={duplicateAliasComparisons}; noOptInRefusal=true; partialOptInRefusal=true; bothOptInAccepted=true; separateOutputDrives=true; wrongOutputOrderRefusal=true; wrongTupleArityRefusal=true; canonicalRoundTrip=true; hwirBytes={duplicateAliasCanonicalBytes.Length}; hwirSha256={Convert.ToHexStringLower(SHA256.HashData(duplicateAliasCanonicalBytes))}; validatorDigest={duplicateAliasRoundTrip.Validated!.CanonicalDigest}; disposition=SyntheticOnly.");
Console.WriteLine($"SyntheticOnly BIR-to-canonical-HWIR 8080-style ALU tuple slice PASS; comparisons={comparisons}; outputs=result/CY/AC/Z/S/P; carryIn=true; byteToIntPromotion=ZeroExtend; resultNarrowing=Truncate; unusedMiddleFormalRetained=true; commonFunctionBoundaryProjection=passed; genericDiagnosticMaterializer=Validated; genericOrderedOutputMutationDetected={genericSwappedOutputMutationDetected}; rawSourceByteAttestation=NotEstablished; unifiedBodyIr=false; aliasMaterialization=NotClaimed; fixtureSha256={fixtureHash}; modelSha256={sourceHash}; builderSha256={builderHash}; materializerSha256={materializerHash}; PEBytes={fixturePe.Length}; PEHash={Convert.ToHexStringLower(SHA256.HashData(fixturePe))}; canonicalHwirBytes={canonicalHwirBytes.Length}; canonicalHwirRawSha256={Convert.ToHexStringLower(SHA256.HashData(canonicalHwirBytes))}; validatorDigest={hwirValidation.Validated.CanonicalDigest}; genericHwirBytes={genericCanonicalHwirBytes.Length}; genericHwirRawSha256={Convert.ToHexStringLower(SHA256.HashData(genericCanonicalHwirBytes))}; genericHwirValidatorDigest={genericRoundTripValidation.Validated.CanonicalDigest}; hwirSemanticMutationDetected=true; carryAuxOutputMisbindingDetected={swappedFlagMutationDetected}; invertedCarryDetected={invertedCarryMutationDetected}; outputOrder/type/ordinal/foreignSymbol refusals=true; effect/nonScalarSignature refusals=true; exactEmu8080Capture=NotRun; OpsADC=NotRun; RTL=NotRun; SourceToRTL=Unmapped; Studio=NotRun; disposition=SyntheticOnly.");
