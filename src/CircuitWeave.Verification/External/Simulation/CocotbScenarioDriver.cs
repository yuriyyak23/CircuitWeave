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
}
