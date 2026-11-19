using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>
/// Default Core-only entry: legacy BridgeHwir source-specific fixtures are not a
/// production compiler dependency. Explicitly opt into their regression host.
/// </summary>
internal static class CandidateCliWorkflow
{
    public static Task<int> RunAsync(string[] args) => Task.FromResult(Unsupported(args));

    public static int Unsupported(string[] args)
    {
        string command = args.Length >= 2 ? args[0] + " " + args[1] : "unknown";
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schema = "cwcli.stage-report/v1",
            command,
            status = "Blocked",
            diagnostic = new
            {
                code = "CWINT0201",
                message = "MissingBridge: source-specific BridgeHwir candidate/publish commands require an explicitly pinned legacy compatibility harness. No RTL or verification ran."
            },
            stages = new[]
            {
                new { stage = "rtlEmission", status = "NotRun" },
                new { stage = "formalVerification", status = "NotRun" },
                new { stage = "independentVerification", status = "NotRun" },
                new { stage = "acceptedBinding", status = "NotRun" }
            }
        }));
        return 3;
    }
}
