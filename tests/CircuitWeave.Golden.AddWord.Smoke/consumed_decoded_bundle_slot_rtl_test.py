#!/usr/bin/env python3
"""Compare CIRCT-exported consumed-slot RTL against exact Roslyn-captured Processor vectors."""
import json
import pathlib
import re
import subprocess
import sys

rtl_path, oracle_path, vector_path, output_dir, oss_bin = map(pathlib.Path, sys.argv[1:6])
rtl = rtl_path.read_text(encoding="utf-8")
lines = oracle_path.read_text(encoding="utf-8").splitlines()
header = json.loads(lines[0])
rows = [json.loads(line) for line in lines[1:]]
vectors = vector_path.read_text(encoding="ascii").splitlines()
if header.get("schema") != "captured-ResolveConsumedDecodedBundleSlotMask/v1":
    raise SystemExit("Unexpected oracle schema")
if len(rows) != header["vectors"] or len(vectors) != len(rows):
    raise SystemExit("Oracle/vector count mismatch")
for row, vector in zip(rows, vectors):
    if len(vector) != 34 or row["input"] != vector[-32:] or row["expected"].lower() != vector[:2].lower():
        raise SystemExit(f"Oracle packed-vector mismatch at row {row['index']}")

connections = [".executable_non_scalar_physical_lane_mask(inputs[7:0])"]
for lane in range(8):
    connections.append(f".lane{lane}_occupied(inputs[{8 + 9 * lane}])")
    connections.append(f".lane{lane}_slot_index(inputs[{16 + 9 * lane}:{9 + 9 * lane}])")
connections.extend([
    ".transport_slots_length(inputs[111:80])",
    ".transport_slot_valid_mask(inputs[119:112])",
    ".transport_slot_runtime_empty_or_nop_mask(inputs[127:120])",
    ".consumed_decoded_bundle_slot_mask(result)",
])
tb = (
    f"module tb; reg [135:0] vectors [0:{len(vectors)-1}]; reg [127:0] inputs; "
    "wire [7:0] result; integer i; consumed_decoded_bundle_slot_mask dut("
    + ", ".join(connections)
    + f"); initial begin $readmemh(\"oracle-vectors.mem\",vectors); for(i=0;i<{len(vectors)};i=i+1) begin "
    "inputs=vectors[i][127:0]; #1; if(result !== vectors[i][135:128]) begin "
    "$display(\"MISMATCH row=%0d got=%h expected=%h\",i,result,vectors[i][135:128]); $fatal(1); end end "
    f"$display(\"PASS exact-source consumed decoded-bundle vectors=%0d\",i); $finish; end endmodule\n"
)
output_dir.mkdir(parents=True, exist_ok=True)
(output_dir / "consumed_slots_tb.sv").write_text(tb, encoding="utf-8")
(output_dir / "oracle-vectors.mem").write_text("\n".join(vectors) + "\n", encoding="ascii")
iverilog = oss_bin / "iverilog.exe"
vvp = oss_bin / "vvp.exe"
import os
env = os.environ.copy()
env["PATH"] = str(oss_bin) + ";" + str(oss_bin.parent / "lib") + ";" + env.get("PATH", "")

def simulate(source, name):
    image = output_dir / f"{name}.vvp"
    compile_result = subprocess.run(
        [str(iverilog), "-g2012", "-s", "tb", "-o", str(image), str(source), str(output_dir / "consumed_slots_tb.sv")],
        cwd=output_dir, env=env, capture_output=True, text=True,
    )
    (output_dir / f"{name}-compile.log").write_text(compile_result.stdout + compile_result.stderr, encoding="utf-8")
    if compile_result.returncode:
        raise SystemExit(f"Icarus compile failed for {name}: {compile_result.stdout}{compile_result.stderr}")
    run = subprocess.run([str(vvp), str(image)], cwd=output_dir, env=env, capture_output=True, text=True)
    (output_dir / f"{name}-simulation.log").write_text(run.stdout + run.stderr, encoding="utf-8")
    return run

good = simulate(rtl_path, "rtl")
marker = f"PASS exact-source consumed decoded-bundle vectors={len(vectors)}"
if good.returncode or marker not in good.stdout:
    raise SystemExit(f"RTL/oracle mismatch: {good.stdout}{good.stderr}")

mutant_text, count = re.subn(
    r"(assign\s+consumed_decoded_bundle_slot_mask\s*=).*?;",
    r"\1 8'h00;",
    rtl,
    count=1,
    flags=re.S,
)
if count != 1:
    raise SystemExit("Could not construct zero-output RTL mutant")
mutant = output_dir / "consumed_slots_zero_output_mutant.sv"
mutant.write_text(mutant_text, encoding="utf-8")
bad = simulate(mutant, "mutant")
if bad.returncode == 0 or "MISMATCH row=" not in bad.stdout:
    raise SystemExit("Zero-output mutation was not detected by the independent vector trace")
print(f"PASS exact-source consumed decoded-bundle RTL vectors={len(vectors)}; zero-output mutant detected")
