using System.Text.Json;
using CircuitWeave.Cli;

// Core-only mode is a refusal regression, not a replacement for the legacy
// source-derived P14 vector suite (opt in with EnableBridgeHwirCompat=true).
var previous = Console.Out;
using var capture = new StringWriter();
try
{
    Console.SetOut(capture);
    int code = await CircuitWeave.Cli.Program.Main([
        "candidate", "addword", "--golden-source", "/missing", "--manifest", "/missing", "--output", "/missing"]);
    if (code != 3) throw new Exception("MissingBridge must have a nonzero typed exit.");
}
finally { Console.SetOut(previous); }
using JsonDocument receipt = JsonDocument.Parse(capture.ToString());
if (receipt.RootElement.GetProperty("diagnostic").GetProperty("code").GetString() != "CWINT0201" ||
    receipt.RootElement.GetProperty("status").GetString() != "Blocked")
    throw new Exception("Default CLI must refuse the optional legacy adapter.");
Console.WriteLine("PASS Core-only P14 boundary: legacy source-derived fixture NotRun (requires pinned opt-in).");
