#!/usr/bin/env python3
"""Generate and run an exhaustive Icarus testbench for the bounded payload projection RTL."""
from __future__ import annotations

import argparse
import json
import pathlib
import re
import subprocess
import sys


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--hwir", required=True, type=pathlib.Path)
    parser.add_argument("--rtl", required=True, type=pathlib.Path)
    parser.add_argument("--probe", required=True, type=pathlib.Path)
    parser.add_argument("--testbench", required=True, type=pathlib.Path)
    parser.add_argument("--executable", required=True, type=pathlib.Path)
    parser.add_argument("--simulator", default="iverilog")
    parser.add_argument("--runtime", default="vvp")
    parser.add_argument("--report", required=True, type=pathlib.Path)
    args = parser.parse_args()

    design = json.loads(args.hwir.read_text(encoding="utf-8"))
    module = design["modules"][0]
    probe = json.loads(args.probe.read_text(encoding="utf-8"))
    selected = sorted({row["value"] for row in probe["selectedOpcodes"]})
    if len(selected) != 71 or probe["checkedOpcodeValues"] != 65536:
        raise SystemExit("pinned active Release probe does not carry the expected exhaustive selector set")
    rtl = args.rtl.read_text(encoding="utf-8")
    module_name = module["name"]
    if not re.search(rf"\bmodule\s+{re.escape(module_name)}\s*\(", rtl):
        raise SystemExit(f"RTL module {module_name!r} not found")
    ports = module["ports"]
    inputs = [p for p in ports if p["direction"] == "Input"]
    outputs = [p for p in ports if p["direction"] == "Output"]
    decls = []
    for port in inputs:
        width = port["type"]["width"]
        decls.append(f"  reg [{width - 1}:0] {port['name']};")
    for port in outputs:
        width = port["type"]["width"]
        decls.append(f"  wire [{width - 1}:0] {port['name']};")
    checks = ["      if (payload_valid !== expected_valid) $fatal(1, \"payload_valid opcode=%h salt=%0d\", opcode, salt);"]
    for port in outputs:
        name = port["name"]
        if name.endswith("_out") and name not in ("numeric_policy_valid_out", "layout_policy_valid_out"):
            input_name = name[:-4] + "_in"
            if name.startswith("numeric_policy_"):
                check = f"      if (expected_valid && numeric_policy_valid_in && {name} !== {input_name}) $fatal(1, \"field {name} opcode=%h\", opcode);"
            elif name.startswith("layout_policy_"):
                check = f"      if (expected_valid && layout_policy_valid_in && {name} !== {input_name}) $fatal(1, \"field {name} opcode=%h\", opcode);"
            else:
                check = f"      if (expected_valid && {name} !== {input_name}) $fatal(1, \"field {name} opcode=%h\", opcode);"
            checks.append(check)
    checks.extend([
        "      if (numeric_policy_valid_out !== (expected_valid && numeric_policy_valid_in)) $fatal(1, \"numeric valid opcode=%h\", opcode);",
        "      if (layout_policy_valid_out !== (expected_valid && layout_policy_valid_in)) $fatal(1, \"layout valid opcode=%h\", opcode);",
    ])
    selector = " ||\n        ".join(f"(opcode == 16'h{value:04X})" for value in selected)
    random_assignments = "\n".join(f"        {p['name']} = $random;" for p in inputs if p["name"] != "opcode")
    sample = probe["selectedProjectionSample"]
    instruction_property_to_port = {
        "PrimaryPointer": "primary_pointer_in", "SecondaryPointer": "secondary_pointer_in",
        "StreamLength": "stream_length_in", "Stride": "stride_in", "RowStride": "row_stride_in",
        "Indexed": "indexed_in", "Is2D": "is_2d_in", "TailAgnostic": "tail_agnostic_in",
        "MaskAgnostic": "mask_agnostic_in", "Saturating": "saturating_in",
        "PredicateMask": "predicate_mask_in", "DataType": "data_type_in",
    }
    policy_maps = {
        "numeric_policy": ("numericPolicy", {"abi_version": "AbiVersion", "profile_id": "ProfileId", "element_type": "ElementType", "accumulator_type": "AccumulatorType", "publish_format": "PublishFormat", "signedness": "Signedness", "widening_rule": "WideningRule", "multiply_rule": "MultiplyRule", "add_rule": "AddRule", "rounding_mode": "RoundingMode", "saturation_mode": "SaturationMode", "overflow_mode": "OverflowMode", "nan_policy": "NaNPolicy", "infinity_policy": "InfinityPolicy", "denormal_policy": "DenormalPolicy", "reproducibility_mode": "ReproducibilityMode", "exception_policy": "ExceptionPolicy", "fingerprint": "Fingerprint"}),
        "layout_policy": ("layoutPolicy", {"abi_version": "AbiVersion", "profile_id": "ProfileId", "operation_kind": "OperationKind", "source_addressing": "SourceAddressing", "secondary_addressing": "SecondaryAddressing", "destination_addressing": "DestinationAddressing", "k_iteration_order": "KIterationOrder", "transpose_permutation": "TransposePermutation", "transpose_alias_policy": "TransposeAliasPolicy", "fingerprint": "Fingerprint"}),
    }
    exact_assignments = [f"    opcode = 16'h{sample['opcode']:04X};"]
    for property_name, port_name in instruction_property_to_port.items():
        value = sample["instruction"][property_name]
        exact_assignments.append(f"    {port_name} = {int(value)};")
    exact_checks = []
    for property_name, port_name in instruction_property_to_port.items():
        out_name = port_name[:-3] + "_out"
        width = next(p["type"]["width"] for p in inputs if p["name"] == port_name)
        exact_checks.append(f"    if ({out_name} !== {width}'d{int(sample['instruction'][property_name])}) $fatal(1, \"C# sample mismatch {property_name}\");")
    for prefix, (sample_key, mapping) in policy_maps.items():
        exact_assignments.append(f"    {prefix}_valid_in = 1'b1;")
        exact_checks.append(f"    if ({prefix}_valid_out !== 1'b1) $fatal(1, \"C# sample presence mismatch {prefix}\");")
        for field_name, property_name in mapping.items():
            port_name = f"{prefix}_{field_name}_in"
            value = sample[sample_key][property_name]
            width = next(p["type"]["width"] for p in inputs if p["name"] == port_name)
            exact_assignments.append(f"    {port_name} = {width}'d{int(value)};")
            exact_checks.append(f"    if ({prefix}_{field_name}_out !== {width}'d{int(value)}) $fatal(1, \"C# sample mismatch {prefix}.{property_name}\");")
    exact_csharp_case = "\n".join([
        "    // Exact source-produced record sample from the captured Release C# assembly.",
        *exact_assignments,
        "    #1;",
        "    if (payload_valid !== 1'b1) $fatal(1, \"C# sample payload was not selected\");",
        *exact_checks,
    ])
    testbench = f'''// Generated from canonical HWIR port schema and independent active Release C# selector probe.
module tb;
{chr(10).join(decls)}
  reg expected_valid;
  integer op;
  integer salt;
  {module_name} dut (.*);
  initial begin
    for (op = 0; op < 65536; op = op + 1) begin
      for (salt = 0; salt < 2; salt = salt + 1) begin
        opcode = op[15:0];
{random_assignments}
        numeric_policy_valid_in = salt[0];
        layout_policy_valid_in = !salt[0];
        expected_valid = {selector};
        #1;
{chr(10).join(checks)}
      end
    end
{exact_csharp_case}
    $display("PASS_Icarus_payload_projection_exhaustive_opcodes=65536_variants=2");
    $finish;
  end
endmodule
'''
    args.testbench.parent.mkdir(parents=True, exist_ok=True)
    args.testbench.write_text(testbench, encoding="utf-8", newline="\n")
    args.executable.parent.mkdir(parents=True, exist_ok=True)
    compile_result = subprocess.run(
        [args.simulator, "-g2012", "-s", "tb", "-o", str(args.executable), str(args.rtl), str(args.testbench)],
        text=True, capture_output=True, check=False,
    )
    run_result = None
    if compile_result.returncode == 0:
        run_result = subprocess.run([args.runtime, str(args.executable)], text=True, capture_output=True, check=False)
    result = {
        "schema": "circuitweave.processor.vector-payload-rtl-icarus-check.v1",
        "status": "PASS" if compile_result.returncode == 0 and run_result and run_result.returncode == 0 and "PASS_Icarus_payload_projection_exhaustive_opcodes=65536_variants=2" in run_result.stdout else "FAIL",
        "hwir": str(args.hwir.resolve()),
        "rtl": str(args.rtl.resolve()),
        "probe": str(args.probe.resolve()),
        "testbench": str(args.testbench.resolve()),
        "compileExitCode": compile_result.returncode,
        "compileStdout": compile_result.stdout,
        "compileStderr": compile_result.stderr,
        "runExitCode": run_result.returncode if run_result else None,
        "runStdout": run_result.stdout if run_result else None,
        "runStderr": run_result.stderr if run_result else None,
        "opcodeCount": 65536,
        "metadataVariantsPerOpcode": 2,
        "exactCapturedCSharpProjectionSampleChecks": 42,
        "exactCapturedCSharpProjectionSample": probe.get("selectedProjectionSample"),
        "policyPresenceCases": "numeric and layout validity alternate independently for each opcode",
        "limitations": ["Simulation verifies the bounded RTL projection against the captured selector oracle and pass-through contract; it is not a full independent CPU architectural proof."],
    }
    args.report.parent.mkdir(parents=True, exist_ok=True)
    args.report.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    if result["status"] != "PASS":
        print(json.dumps(result, indent=2), file=sys.stderr)
        return 1
    print(run_result.stdout.strip())
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
