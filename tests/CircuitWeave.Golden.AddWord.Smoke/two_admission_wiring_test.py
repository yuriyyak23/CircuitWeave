"""Generate a sequential wiring oracle for the two-candidate combinational projection.

This deliberately reuses the single-candidate RTL. It checks composition, not the
single-candidate implementation or the stateful scheduler against HybridCPU.
"""
import re
import sys
from pathlib import Path

mlir, target = map(Path, sys.argv[1:])
source = mlir.read_text(encoding="utf-8")

def ports(module):
    match = re.search(r"hw\.module @" + module + r"\(([^\n]*)\) \{", source)
    if not match:
        raise ValueError("missing module " + module)
    return [(d, n, int(w)) for d, n, w in re.findall(
        r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)", match.group(1))]

top = ports("smt_two_candidate_projection")
child = ports("smt_candidate_admission_projection")
lines = ["module tb;"]
for direction, name, width in top:
    lines.append(f"{'reg' if direction == 'in' else 'wire'} [{width-1}:0] {name};")
for direction, name, width in child:
    lines.append(f"{'reg' if direction == 'in' else 'wire'} [{width-1}:0] ref_{name};")
lines.append("smt_two_candidate_projection dut(" + ",".join(f".{n}({n})" for _, n, _ in top) + ");")
lines.append("smt_candidate_admission_projection ref_candidate(" + ",".join(f".{n}(ref_{n})" for _, n, _ in child) + ");")
lines += ["reg [7:0] budgets[0:7];", "reg [31:0] history[0:7];",
          "reg [7:0] occ, used[0:5];", "reg [31:0] count;",
          "reg pair_defined, first_accepted;", "integer i,j,c, both_accepted=0, budget_on_reject=0, history_updates=0;", "initial begin"]
lines.append("for (i=0; i<20000; i=i+1) begin")
for direction, name, _ in top:
    if direction == "in":
        lines.append(f"{name} = $random;")
# Increase interactions, including same class and meaningful replay history.
lines += ["if (i%2 == 0) c1_slot_class = c0_slot_class;",
          "if (i%3 == 0) begin c0_slot_class=i%6; c1_slot_class=i%6; end",
          "if (i%5 == 0) begin c0_pinning_kind=0; c1_pinning_kind=0; c0_permitted_lanes=255; c1_permitted_lanes=255; end",
          "if (i%7 == 0) begin occupancy=0; template_hit=1; c0_legality_allowed=1; c1_legality_allowed=1; c0_outer_allowed=1; c1_outer_allowed=1; end",
          "if (i%20 == 0) begin c0_slot_class=0; c1_slot_class=0; budget0=2; total0=4; occupied0=0; occupancy=0; template_hit=1; c0_legality_allowed=1; c1_legality_allowed=1; c0_outer_allowed=1; c1_outer_allowed=1; c0_pinning_kind=0; c1_pinning_kind=0; c0_permitted_lanes=255; c1_permitted_lanes=255; end"]
for n in range(8):
    lines += [f"budgets[{n}]=budget{n};", f"history[{n}]=previous{n};"]
for n in range(6):
    lines.append(f"used[{n}]=occupied{n};")
lines += ["occ=occupancy; count=current_injections; pair_defined=1;",
          "for (c=0; c<2; c=c+1) begin"]
candidate = {"slot_class", "legality_allowed", "is_assist", "outer_allowed", "outer_reason", "pinning_kind", "pinned_lane", "permitted_lanes", "opportunistic"}
for direction, name, _ in child:
    if direction != "in":
        continue
    if name in candidate:
        expr = f"c == 0 ? c0_{name} : c1_{name}"
    elif name == "template_remaining":
        expr = "ref_slot_class < 8 ? budgets[ref_slot_class] : 0"
    elif name == "previous_lane":
        expr = "ref_slot_class < 8 ? history[ref_slot_class] : 32'hffffffff"
    elif name == "occupancy": expr = "occ"
    elif name == "current_injections": expr = "count"
    elif re.fullmatch(r"occupied[0-5]", name): expr = f"used[{name[-1]}]"
    else: expr = name
    # slot_class must be assigned before the budget and previous selectors.
    if name not in ("template_remaining", "previous_lane"):
        lines.append(f"ref_{name} = {expr};")
lines += ["ref_template_remaining = ref_slot_class < 8 ? budgets[ref_slot_class] : 0;",
          "ref_previous_lane = ref_slot_class < 8 ? history[ref_slot_class] : 32'hffffffff;", "#1;"]
for name in ("accepted", "defined", "reject_reason", "selected_lane", "stage_b_evaluated"):
    lines.append(f"if ((c == 0 ? c0_{name} : c1_{name}) !== ref_{name}) begin $display(\"candidate {name} mismatch case=%0d candidate=%0d\",i,c); $fatal; end")
lines += ["pair_defined = pair_defined & ref_defined;", "occ=ref_next_occupancy;"]
for n in range(6):
    lines.append(f"used[{n}]=ref_next_occupied{n};")
lines += ["if (c==0) first_accepted=ref_accepted; else if (first_accepted && ref_accepted) both_accepted=both_accepted+1;",
          "if (ref_fast_consumed && !ref_accepted) budget_on_reject=budget_on_reject+1;",
          "if (ref_accepted && ref_pinning_kind==0) history_updates=history_updates+1;",
          "if (ref_fast_consumed && ref_slot_class < 8) budgets[ref_slot_class]=ref_template_next;",
          "if (ref_accepted) begin count=count+1; if (ref_pinning_kind==0 && ref_slot_class<8) history[ref_slot_class]=ref_selected_lane; end",
          "end", "if (valid_pair !== pair_defined || final_next_occupancy !== occ || final_injections !== count) begin $display(\"final state mismatch case=%0d\",i); $fatal; end"]
for n in range(6):
    lines.append(f"if (final_next_occupied{n} !== used[{n}]) begin $display(\"capacity {n} mismatch case=%0d\",i); $fatal; end")
for n in range(8):
    lines.append(f"if (final_budget{n} !== budgets[{n}] || final_previous{n} !== history[{n}]) begin $display(\"budget/history {n} mismatch case=%0d\",i); $fatal; end")
lines += ["end", 'if (both_accepted<100 || budget_on_reject<100 || history_updates<100) $fatal(1,"insufficient interaction coverage");',
          '$display("PASS: 20000 composition cases; both accepted=%0d, consumed budget on rejection=%0d, history updates=%0d", both_accepted,budget_on_reject,history_updates);', "$finish;", "end", "endmodule"]
target.write_text("\n".join(lines) + "\n", encoding="utf-8")
