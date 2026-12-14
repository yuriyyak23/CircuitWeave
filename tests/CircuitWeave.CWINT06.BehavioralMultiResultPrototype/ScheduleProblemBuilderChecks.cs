using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class ScheduleProblemBuilderChecks
{
    private const string SymbolDigest = "1111111111111111111111111111111111111111111111111111111111111111";
    private const string BodyDigest = "2222222222222222222222222222222222222222222222222222222222222222";
    private const string BehavioralDigest = "3333333333333333333333333333333333333333333333333333333333333333";
    private const string Signature = "Add(i32,i32)->i32";

    public static void Run()
    {
        string firstId = OperationId(0);
        string secondId = OperationId(1);
        BehavioralScheduleProjectionV1 projection = ValidProjection(firstId, secondId);
        ScheduleOperationTimingBinding timing = new(Signature, 0, 60,
            ResourceModelKnown: true, RequiredResourceId: null, ResourceOccupancyCycles: 0);

        ScheduleProblemBuildResult accepted = ScheduleProblemBuilder.BuildStraightLinePure(
            projection, "core", 500, [timing], []);
        Require(accepted.Accepted && accepted.Problem is { Operations.Length: 2, Dependences.Length: 1 } problem &&
            problem.Dependences[0].ProducerId == firstId && problem.Dependences[0].ConsumerId == secondId &&
            problem.Dependences[0].Kind == ScheduleDependenceKind.Value &&
            problem.Operations.All(operation => operation.CombinationalDelayPicoseconds == 60),
            "Valid source-bound SSA dependence projection did not produce the expected timing-bound schedule problem.");

        Refuse("stale ordered operation identity", ValidProjection("op_stale", secondId));
        Refuse("future SSA producer", new BehavioralScheduleProjectionV1(ValidProjection(firstId, secondId).ExactSymbol,
            SymbolDigest, BodyDigest, ["a", "b", "c"],
            [new(firstId, Signature, "v0", ["v1", "a"]), new(secondId, Signature, "v1", ["b", "c"])], "v1")
            { BehavioralDigest = BehavioralDigest });
        Refuse("undefined operand", new BehavioralScheduleProjectionV1(ValidProjection(firstId, secondId).ExactSymbol,
            SymbolDigest, BodyDigest, ["a", "b", "c"],
            [new(firstId, Signature, "v0", ["missing", "a"]), new(secondId, Signature, "v1", ["v0", "c"])], "v1")
            { BehavioralDigest = BehavioralDigest });
        Refuse("missing timing binding", projection, [], clockPeriod: 500);
        Refuse("negative clock period", projection, [timing], clockPeriod: -1);
        Refuse("invalid source digest", projection with { SymbolDigest = "not-a-sha" }, [timing]);
        Refuse("undeclared return", projection with { ReturnValueId = "missing" }, [timing]);
        Refuse("duplicate input identity", projection with { InputValueIds = ["a", "a", "c"] }, [timing]);

        // The builder must own the caller's mutable collections before returning.
        var mutableInputs = new List<string> { "a", "b", "c" };
        var mutableOperations = new List<BehavioralScheduleOperationV1>
        {
            new(firstId, Signature, "v0", new List<string> { "a", "b" }),
            new(secondId, Signature, "v1", new List<string> { "v0", "c" })
        };
        var mutableProjection = new BehavioralScheduleProjectionV1("Fixture.Mix", SymbolDigest, BodyDigest,
            mutableInputs, mutableOperations, "v1") { BehavioralDigest = BehavioralDigest };
        ScheduleProblemBuildResult copied = ScheduleProblemBuilder.BuildStraightLinePure(
            mutableProjection, "core", 500, [timing], []);
        mutableInputs.Clear();
        mutableOperations.Clear();
        Require(copied.Accepted && copied.Problem?.Operations.Length == 2 &&
            copied.Problem.Dependences.Length == 1,
            "The schedule builder retained mutable caller-owned projection collections.");

        Console.WriteLine("DiagnosticOnly typed SSA schedule problem builder PASS; positive=1; refusals=8; " +
            "independenceEdges=1; callerMutation=isolated; scheduler=NotRun");
    }

    private static BehavioralScheduleProjectionV1 ValidProjection(string firstId, string secondId) => new(
        "Fixture.Mix", SymbolDigest, BodyDigest, ["a", "b", "c"],
        [new(firstId, Signature, "v0", ["a", "b"]), new(secondId, Signature, "v1", ["v0", "c"])], "v1")
        { BehavioralDigest = BehavioralDigest };

    private static string OperationId(int ordinal) => BehavioralScheduleProjectionV1.OperationPrefix(
        SymbolDigest, BodyDigest, BehavioralDigest) + ordinal.ToString("D4");

    private static void Refuse(string label, BehavioralScheduleProjectionV1 projection,
        IReadOnlyList<ScheduleOperationTimingBinding>? timing = null, long clockPeriod = 500)
    {
        ScheduleProblemBuildResult result = ScheduleProblemBuilder.BuildStraightLinePure(
            projection, "core", clockPeriod, timing ??
                [new(Signature, 0, 60, true, null, 0)], []);
        Require(!result.Accepted && !string.IsNullOrWhiteSpace(result.Refusal),
            $"Malformed schedule projection was accepted ({label}).");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
