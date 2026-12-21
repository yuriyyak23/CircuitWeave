using System.Collections.Immutable;
using System.Reflection;
using CircuitWeave.Frontend;
using CircuitWeave.Orchestration;

internal static class SharedUseChecks
{
    internal static void Run()
    {
        var method = typeof(RamWritebackScheduleRefusedException).Assembly.GetType("CircuitWeave.Orchestration.RamWritebackSchedule")!.GetMethod("RequireSharedUses", BindingFlags.NonPublic | BindingFlags.Static)!;
        var validate = method.CreateDelegate<Action<RamAllocationPlan, ImmutableArray<RamPhaseOperation>, CancellationToken>>();
        var op = new RamPhaseOperation(1, 2, "r", "Add", "u8", null, [], null, false)
            { ScalarOperands = ["a", "b"] };
        var use = new RamUnitUse("r", "cw_alloc_1_2", 1, "a", "b", null, null, []);
        var unit = new RamSharedUnit("shared_fu0", 8, false, [use], "add");
        var plan = new RamAllocationPlan(new string('0', 64), null, [], [], [unit]);
        validate(plan, [op], default);
        var second = op with { ResultId = "s", Order = 3 };
        var secondUse = use with { Result = "s", OriginalNode = "cw_alloc_1_3" };
        validate(plan with { Units = [unit, unit with { Id = "shared_fu1", Uses = [secondUse] }] }, [op, second], default);
        static void Reject(Action action)
        {
            try { action(); } catch (InvalidDataException) { return; }
            throw new Exception("Invalid shared use admitted.");
        }
        foreach (var invalid in new[] {
            use with { OriginalNode = "cw_alloc_1_3" }, use with { Left = "b", Right = "a" },
            use with { ReadyAfter = "a" }, use with { Phase = 2 }, use with { Result = "missing" }
        })
            Reject(() => validate(plan with { Units = [unit with { Uses = [invalid] }] }, [op], default));
        Reject(() => validate(plan, [op with { Opcode = "Subtract" }], default));
        Reject(() => validate(plan, [op with { TypeIdentity = "s8" }], default));
        Reject(() => validate(plan, [op, op], default));
        Reject(() => validate(plan with { Units = [unit, unit] }, [op], default));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            validate(plan, [op], cancelled.Token);
            throw new Exception("Cancelled shared-use validation completed.");
        }
        catch (OperationCanceledException) { }
    }
}

