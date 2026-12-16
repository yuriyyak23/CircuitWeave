using CircuitWeave.Cli;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

internal static class CompileServiceChecks
{
    internal static void Run()
    {
        var input = new CSharpHlsCompileInput("", "", "", new Dictionary<string, string>());
        try
        {
            CSharpHlsCompileService.Compile(input, new CancellationToken(true));
            throw new InvalidOperationException("Cancelled input reached request admission.");
        }
        catch (OperationCanceledException) { }

        var plan = Plan(0, 3);
        if (plan.LatencyCycles != 3 || plan.Outputs.Length != 2 || plan.Registers.Length != 6)
            throw new InvalidOperationException("Early and late results must share the third commit edge.");
        foreach (var output in plan.Outputs)
        {
            string signal = output.Value;
            for (int boundary = 2; boundary >= 0; boundary--)
            {
                var stage = plan.Registers.Single(r => r.Register.Id == signal);
                string expectedReset = output.OutputPort == "slow" && boundary == 2 ? "1" : "0";
                if (stage.Boundary != boundary || stage.Register.Reset?.Value != expectedReset ||
                    stage.Register.Enable != "en")
                    throw new InvalidOperationException("Incorrect forwarding boundary, reset or enable.");
                signal = stage.Register.NextValue;
            }
            if (signal != output.OutputPort + "_value")
                throw new InvalidOperationException("Cross-wired scheduled result.");
        }
        if (Plan(0, 0).LatencyCycles != 1 || Plan(1, 63).LatencyCycles != 64)
            throw new InvalidOperationException("Pipeline commit boundary mismatch.");
        try
        {
            Plan(1, 64);
            throw new InvalidOperationException("A 65-stage pipeline was admitted.");
        }
        catch (InvalidDataException) { }
    }

    private static ScheduledDatapathV1 Plan(int start, int latency)
    {
        var type = new HwBitVectorType(1);
        var module = new HwModule("joint", "joint",
            [new("x", HwPortDirection.Input, type), new("fast", HwPortDirection.Output, type),
             new("slow", HwPortDirection.Output, type)],
            [new HwOperationNode("fast_value", "not", ["x"], type),
             new HwOperationNode("slow_value", "not", ["x"], type),
             new HwOutputDriveNode("d0", "fast", "fast_value"),
             new HwOutputDriveNode("d1", "slow", "slow_value")], []);
        var projection = new BehavioralScheduleProjectionV1("joint", "symbol", "body", ["x"],
            [new("a", "not", "fast_value", ["x"]), new("b", "not", "slow_value", ["x"])],
            "fast_value") { BehavioralDigest = "joint", ReturnValueIds = ["fast_value", "slow_value"] };
        var problem = new ScheduleProblemInput("clk", 100, null,
            [new("a", 0, 10, true, "alu", 1), new("b", latency, 10, true, "alu", 1)],
            [], [new("alu", 2, 1)]);
        var certificate = new ScheduleCertificate(problem.ComputeDigest(),
            [new("a", 0, "alu", 0), new("b", start, "alu", 1)]);
        return ScheduledDatapathV1.Build(module, projection, problem, certificate,
            new("joint", "clk", HwClockEdge.Rising,
                new("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0"), "en", null),
            new(StringComparer.Ordinal), default, new Dictionary<string, string> { ["fast"] = "0", ["slow"] = "1" });
    }
}
