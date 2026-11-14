"""Convert compiled-model JSONL observations into a self-checking RTL testbench.

The model calls the real Stage A and Stage B methods in sequence. This checks
the resulting combinational projection, not the complete scheduler or its timing.
"""
import json
import re
import sys
from pathlib import Path

if len(sys.argv) not in (5, 6):
    raise ValueError("expected MLIR, model observations, testbench, vectors, and optional two/four selector")
mlir, observations, testbench, vectors = map(Path, sys.argv[1:5])
variant = sys.argv[5] if len(sys.argv) == 6 else "two"
if variant not in ("two", "four"):
    raise ValueError("unsupported candidate count")
module = f"smt_{variant}_candidate_projection"
match = re.search(r"hw\.module @" + module + r"\(([^\n]*)\) \{", mlir.read_text(encoding="utf-8"))
if not match:
    raise ValueError("two-candidate module missing")
ports = [(d, n, int(w)) for d, n, w in re.findall(r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)", match.group(1))]
if not ports or len({n for _, n, _ in ports}) != len(ports):
    raise ValueError("invalid module ports")
inputs = [(n, w) for d, n, w in ports if d == "in"]
outputs = [(n, w) for d, n, w in ports if d == "out"]
count = 0
with observations.open(encoding="utf-8") as source, vectors.open("x", encoding="ascii") as target:
    for line in source:
        case = json.loads(line)
        if set(case["input"]) != {n for n, _ in inputs} or set(case["expected"]) != {n for n, _ in outputs}:
            raise ValueError("model observation does not match RTL ports")
        values = [(case["input"][n], w) for n, w in inputs] + [(case["expected"][n], w) for n, w in outputs]
        if any(not isinstance(v, int) or v < 0 or v >= 1 << w for v, w in values):
            raise ValueError("model observation out of range")
        target.write(" ".join(format(v, "x") for v, _ in values) + "\n")
        count += 1
if count != 12000:
    raise ValueError(f"unexpected observation count: {count}")

lines = ["module tb;"]
for direction, name, width in ports:
    lines.append(f"{'reg' if direction == 'in' else 'wire'} [{width-1}:0] {name};")
for name, width in outputs:
    lines.append(f"reg [{width-1}:0] expected_{name};")
lines += [module + " dut(" + ",".join(f".{n}({n})" for _, n, _ in ports) + ");",
          "integer fd, r, i;", "initial begin", f'fd=$fopen("{vectors.as_posix()}","r");',
          'if (!fd) $fatal(1,"cannot open vectors");', f"for (i=0; i<{count}; i=i+1) begin"]
for name, _ in inputs:
    lines.append(f'r=$fscanf(fd,"%h",{name}); if(r!=1) $fatal(1,"input {name} missing at %0d",i);')
for name, _ in outputs:
    lines.append(f'r=$fscanf(fd,"%h",expected_{name}); if(r!=1) $fatal(1,"expected {name} missing at %0d",i);')
lines.append("#1;")
for name, _ in outputs:
    lines.append(f'if ({name} !== expected_{name}) begin $display("case=%0d {name} actual=%h expected=%h",i,{name},expected_{name}); $fatal; end')
lines += ["end", "$fclose(fd);", f'$display("PASS: {count} model comparisons");', "$finish;", "end", "endmodule"]
testbench.write_text("\n".join(lines) + "\n", encoding="utf-8")
