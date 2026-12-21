using System.Collections.Immutable;
using CircuitWeave.Verification.Scheduling;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static ScheduleOperationProfile Op(string id, int? latency, long? delay,
    string? resource = null, int occupancy = 0, bool resourceModelKnown = true) =>
    new(id, latency, delay, resourceModelKnown, resource, occupancy);

static ScheduleDependence ValueEdge(string producer, string consumer, int separation, int distance = 0) =>
    new(producer, consumer, separation, distance, ScheduleDependenceKind.Value);

static ScheduleAssignment At(string operation, int cycle, string? resource = null,
    int? resourceInstance = null) => new(operation, cycle, resource, resourceInstance);

static ScheduleProblemInput Problem(ScheduleOperationProfile[] operations,
    ScheduleDependence[] dependences, ScheduleResourceCapacity[] resources,
    int? initiationInterval = null, long clockPeriodPicoseconds = 1_000) =>
    new("core.synthetic.clk", clockPeriodPicoseconds, initiationInterval,
        ImmutableArray.CreateRange(operations), ImmutableArray.CreateRange(dependences),
        ImmutableArray.CreateRange(resources));

static ScheduleCertificate Certificate(ScheduleProblemInput problem,
    params ScheduleAssignment[] assignments) =>
    new(problem.ComputeDigest(), ImmutableArray.CreateRange(assignments));

static void Accept(ScheduleProblemInput problem, ScheduleCertificate certificate, string label)
{
    ScheduleCertificateCheck result = ScheduleCertificateVerifier.Verify(problem, certificate);
    Require(result.Feasible && result.Refusal is null &&
        ScheduleCertificateCheck.EvidenceDisposition == "FeasibilityOnly/DiagnosticOnly", $"{label}: {result.Refusal}");
}

static void Refuse(ScheduleProblemInput problem, ScheduleCertificate certificate, string label)
{
    ScheduleCertificateCheck result = ScheduleCertificateVerifier.Verify(problem, certificate);
    Require(!result.Feasible && !string.IsNullOrWhiteSpace(result.Refusal), $"{label} was accepted.");
}

ScheduleProblemInput chain = Problem(
[
    Op("mul.a", 2, 300),
    Op("mul.b", 1, 200),
    Op("add", 0, 100)
],
[
    ValueEdge("mul.a", "add", 2),
    ValueEdge("mul.b", "add", 1)
], []);
ScheduleCertificate chainCertificate = Certificate(chain,
    At("mul.a", 0), At("mul.b", 0), At("add", 2));
Accept(chain, chainCertificate, "parallel chain/diamond certificate");
Refuse(chain, Certificate(chain,
    At("mul.a", 0), At("mul.b", 0), At("add", 1)),
    "broken precedence edge");

ScheduleProblemInput sharedResource = Problem(
[
    Op("first", 1, 200, "alu", 1),
    Op("second", 1, 200, "alu", 1)
], [], [new("alu", 1, 1)]);
Accept(sharedResource, Certificate(sharedResource,
    At("first", 0, "alu", 0), At("second", 1, "alu", 0)), "capacity-one serial schedule");
Refuse(sharedResource, Certificate(sharedResource,
    At("first", 0, "alu", 0), At("second", 0, "alu", 0)), "capacity-one resource conflict");
Refuse(sharedResource, Certificate(sharedResource,
    At("first", 0, "other", 0), At("second", 1, "alu", 0)), "resource binding mutation");
ScheduleProblemInput issueIntervalTwo = Problem(
    [Op("first", 1, 200, "alu", 1), Op("second", 1, 200, "alu", 1)], [], [new("alu", 1, 2)]);
Accept(issueIntervalTwo, Certificate(issueIntervalTwo,
    At("first", 0, "alu", 0), At("second", 2, "alu", 0)), "issue interval boundary");
Refuse(issueIntervalTwo, Certificate(issueIntervalTwo,
    At("first", 0, "alu", 0), At("second", 1, "alu", 0)), "issue interval conflict despite nonoverlapping occupancy");
ScheduleProblemInput unknownResourceModel = Problem(
    [Op("unknown.resource", 1, 200, resourceModelKnown: false)], [], []);
Refuse(unknownResourceModel, Certificate(unknownResourceModel,
    At("unknown.resource", 0)), "unknown resource model");

ScheduleProblemInput twoInstances = Problem(
[
    Op("unit.a", 1, 100, "alu", 1),
    Op("unit.b", 1, 100, "alu", 1)
], [], [new("alu", 2, 1)]);
Accept(twoInstances, Certificate(twoInstances,
    At("unit.a", 0, "alu", 0), At("unit.b", 0, "alu", 1)), "two explicit resource instances");
Refuse(twoInstances, Certificate(twoInstances,
    At("unit.a", 0, "alu", 0), At("unit.b", 0, "alu", 0)), "same-instance collision");
Refuse(twoInstances, Certificate(twoInstances,
    At("unit.a", 0, "alu", 0), At("unit.b", 0, "alu", 2)), "out-of-range resource instance");

ScheduleProblemInput nonPipelined = Problem(
[
    Op("long.a", 2, 300, "mul", 2),
    Op("long.b", 2, 300, "mul", 2)
], [], [new("mul", 1, 1)]);
Accept(nonPipelined, Certificate(nonPipelined,
    At("long.a", 0, "mul", 0), At("long.b", 2, "mul", 0)), "nonpipelined occupancy");
Refuse(nonPipelined, Certificate(nonPipelined,
    At("long.a", 0, "mul", 0), At("long.b", 1, "mul", 0)), "overlapping occupancy");

ScheduleProblemInput recurrence = Problem(
[
    Op("a", 1, 200),
    Op("b", 1, 200)
],
[
    ValueEdge("a", "b", 1),
    ValueEdge("b", "a", 1, distance: 1)
], [], initiationInterval: 2);
ScheduleCertificate recurrenceCertificate = Certificate(recurrence,
    At("a", 0), At("b", 1));
Accept(recurrence, recurrenceCertificate, "distance-one modulo recurrence");
ScheduleProblemInput tooSmallIi = recurrence with { InitiationInterval = 1 };
Refuse(tooSmallIi, Certificate(tooSmallIi,
    At("a", 0), At("b", 1)), "infeasible recurrence II");

ScheduleProblemInput moduloResource = Problem(
[
    Op("a", 1, 100, "alu", 2),
    Op("b", 1, 100, "alu", 2)
], [], [new("alu", 1, 1)], initiationInterval: 2);
Refuse(moduloResource, Certificate(moduloResource,
    At("a", 0, "alu", 0), At("b", 1, "alu", 0)), "modulo resource overlap");

ScheduleProblemInput sameCycle = Problem(
[
    Op("p", 0, 600),
    Op("q", 0, 400)
], [ValueEdge("p", "q", 0)], []);
Accept(sameCycle, Certificate(sameCycle,
    At("p", 0), At("q", 0)), "same-cycle timing at period boundary");
ScheduleProblemInput overPeriod = sameCycle with
{
    Operations = sameCycle.Operations.SetItem(1, sameCycle.Operations[1] with
    {
        CombinationalDelayPicoseconds = 401
    })
};
Refuse(overPeriod, Certificate(overPeriod,
    At("p", 0), At("q", 0)), "same-cycle path over period");
ScheduleProblemInput delayOverflow = sameCycle with
{
    Operations = sameCycle.Operations.SetItem(0, sameCycle.Operations[0] with
    {
        CombinationalDelayPicoseconds = long.MaxValue - 50
    }).SetItem(1, sameCycle.Operations[1] with
    {
        CombinationalDelayPicoseconds = 100
    })
};
Refuse(delayOverflow, Certificate(delayOverflow,
    At("p", 0), At("q", 0)), "same-cycle delay overflow");

ScheduleProblemInput moduloSameCycle = Problem(
[
    Op("next.iteration", 0, 600),
    Op("prior.iteration", 0, 400)
],
[
    ValueEdge("prior.iteration", "next.iteration", 0, distance: 1)
], [], initiationInterval: 2);
ScheduleCertificate moduloSameCycleCertificate = Certificate(moduloSameCycle,
    At("next.iteration", 0), At("prior.iteration", 2));
Accept(moduloSameCycle, moduloSameCycleCertificate, "modulo same-cycle path at period boundary");
ScheduleProblemInput moduloOverPeriod = moduloSameCycle with
{
    Operations = moduloSameCycle.Operations.SetItem(1, moduloSameCycle.Operations[1] with
    {
        CombinationalDelayPicoseconds = 401
    })
};
Refuse(moduloOverPeriod, Certificate(moduloOverPeriod,
    At("next.iteration", 0), At("prior.iteration", 2)),
    "modulo same-cycle path over period");

ScheduleProblemInput orderedEffects = Problem(
[
    Op("write.first", 1, 100),
    Op("write.second", 1, 100)
],
[
    new("write.first", "write.second", 1, 0, ScheduleDependenceKind.EffectOrder)
], []);
Accept(orderedEffects, Certificate(orderedEffects,
    At("write.first", 0), At("write.second", 1)), "explicit effect ordering");
Refuse(orderedEffects, Certificate(orderedEffects,
    At("write.first", 0), At("write.second", 0)), "effect order same-cycle mutation");

ScheduleProblemInput zeroDistanceCycle = Problem(
[
    Op("cycle.a", 0, 100),
    Op("cycle.b", 0, 100)
],
[
    ValueEdge("cycle.a", "cycle.b", 0),
    ValueEdge("cycle.b", "cycle.a", 0)
], []);
Refuse(zeroDistanceCycle, Certificate(zeroDistanceCycle,
    At("cycle.a", 0), At("cycle.b", 0)), "zero-distance dependence cycle");

Refuse(chain, Certificate(chain,
    At("mul.a", 0), At("mul.b", 0)), "missing assignment");
Refuse(chain, Certificate(chain,
    At("mul.a", 0), At("mul.b", 0),
    At("add", 2), At("add", 2)), "duplicate assignment");
Refuse(chain, Certificate(chain with
    {
        ClockPeriodPicoseconds = 999
    }, At("mul.a", 0), At("mul.b", 0), At("add", 2)),
    "stale problem digest");

ScheduleProblemInput unknownLatency = Problem(
    [Op("unknown", null, 100)], [], []);
Refuse(unknownLatency, Certificate(unknownLatency, new ScheduleAssignment("unknown", 0, null, null)),
    "unknown operation latency");
ScheduleProblemInput unknownDelay = Problem(
    [Op("unknown", 0, null)], [], []);
Refuse(unknownDelay, Certificate(unknownDelay, new ScheduleAssignment("unknown", 0, null, null)),
    "unknown operation delay");
ScheduleProblemInput missingLoopIi = recurrence with { InitiationInterval = null };
Refuse(missingLoopIi, Certificate(missingLoopIi,
    At("a", 0), At("b", 1)), "missing II for recurrence");

Console.WriteLine("Schedule certificate verifier PASS; chain=3 resourceCases=12 recurrence=2 timing=5 " +
    "moduloTiming=2 effectOrder=2 refusalCases=21 scope=FeasibilityOnly/DiagnosticOnly SSPAdapter=NotImplemented");
