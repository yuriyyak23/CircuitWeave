// SPDX-License-Identifier: GPL-3.0-only
namespace CircuitWeave.Verification.External.Simulation;

/// <summary>
/// Inert cocotb 2.x driver source for out-of-band, explicitly authorized execution.
/// ToolBridge cannot currently pass cocotb's loader environment or qualify nested
/// Python/VPI and child processes; this is NOT used as a fallback success path.
/// </summary>
public static class CocotbScenarioDriver
{
    public const string Source = """
# SPDX-License-Identifier: GPL-3.0-only
# Data-only generated fixture. Execute ONLY in an independently qualified cocotb sandbox.
import json
from pathlib import Path
import cocotb
from cocotb.triggers import Timer

@cocotb.test()
async def independently_compare(dut):
    plan = json.loads(Path(__file__).with_name("cw_ext03_plan.json").read_text(encoding="utf-8"))
    assert plan["schema"] == "cw-ext03/plan-v1"
    ports = plan["ports"]
    outputs = [p for p in ports if p["direction"] == "Output"]
    assert len(outputs) == 1
    output = outputs[0]
    width = output["Width"]
    assert 1 <= width <= 64
    expected_inputs = {p["Name"] for p in ports if p["direction"] == "Input"}
    for index, vector in enumerate(plan["vectors"]):
        inputs = {item["Key"]: item["Value"] for item in vector["inputs"]}
        expected = {item["Key"]: item["Value"] for item in vector["outputs"]}
        assert set(inputs) == expected_inputs
        for name, value in inputs.items():
            getattr(dut, name).value = int(value, 16)
        await Timer(1, unit="ns")
        actual = getattr(dut, output["Name"]).value
        assert actual.is_resolvable, f"X/Z observed at sample {index}"
        actual_hex = f"{int(actual):0{(width + 3) // 4}x}"
        assert actual_hex == expected[output["Name"]], (
            f"Mismatch sample {index}: RTL={actual_hex} expected={expected[output['Name']]}"
        )
""";
    // Keep the original STA/NOP driver bytes, including line endings, for retained receipts.
    public const string SourceCpuWindow = CpuPrefix +
        "    assert len(outputs) == 15 and sum(p[\"Width\"] for p in outputs) == 116" + CpuSuffix;

    internal static string ForCpuWindow(ExternalSimulationScenario scenario)
    {
        if (scenario.Ports.Count == ExternalSimulationDigests.CpuWindowPorts.Count)
            return SourceCpuWindow;

        var outputs = ExternalSimulationDigests.CpuWindowMixedPorts
            .Where(p => p.Direction == ExternalSimulationDirection.Output)
            .ToDictionary(p => p.Name, p => p.Width, StringComparer.Ordinal);
        return CpuPrefix + "    assert len(outputs) == " + outputs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            " and {p[\"Name\"]: p[\"Width\"] for p in outputs} == " +
            System.Text.Json.JsonSerializer.Serialize(outputs) + CpuSuffix;
    }

    private const string CpuPrefix = """
# SPDX-License-Identifier: GPL-3.0-only
# Inert fixture for an independently qualified cocotb sandbox.
import json
from pathlib import Path
import cocotb
from cocotb.triggers import Timer

@cocotb.test()
async def independently_compare_cpu_window(dut):
    plan = json.loads(Path(__file__).with_name("cw_ext03_plan.json").read_text(encoding="utf-8"))
    assert plan["schema"] == "cw-ext03/plan-v1" and plan["clocked"]
    inputs = {p["Name"] for p in plan["ports"] if p["direction"] == "Input"}
    outputs = [p for p in plan["ports"] if p["direction"] == "Output"]
    assert inputs == {"clk", "reset", "enable", "start", "response_valid", "read_data"}

""";
    private const string CpuSuffix = """

    assert 2 <= len(plan["vectors"]) <= 32768
    for index, vector in enumerate(plan["vectors"]):
        values = {item["Key"]: item["Value"] for item in vector["inputs"]}
        expected = {item["Key"]: item["Value"] for item in vector["outputs"]}
        assert set(values) == inputs and set(expected) == {p["Name"] for p in outputs}
        if index == 0:
            assert values["clk"] == "1" and values["reset"] == "1"
        for name in sorted(inputs - {"clk"}) + ["clk"]:
            getattr(dut, name).value = int(values[name], 16)
        await Timer(1, unit="ns")
        for port in outputs:
            name, width = port["Name"], port["Width"]
            actual = getattr(dut, name).value
            assert actual.is_resolvable, f"X/Z at sample {index}, port {name}"
            actual_hex = f"{int(actual):0{(width + 3) // 4}x}"
            assert actual_hex == expected[name], f"Mismatch at sample {index}, port {name}"
""";
}
