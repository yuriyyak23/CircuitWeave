import sys

rtl, oracle, tb = sys.argv[1:4]
vectors = []
for line in open(oracle, encoding="utf-8"):
    left, right = line.rstrip("\n").split("|")
    vectors.append((list(map(int, left.split(","))), list(map(int, right.split(",")))))

ins = ["issued_present", "issued_current", "issued_lane_signed_bits", "hard_pinned", "pinned_lane_id", "slot_class", "occupied_lane_mask"]
outs = ["accepted", "physical_lane_index", "class_map_defined", "class_lane_mask"]
decl = ["reg issued_present;", "reg issued_current;", "reg [31:0] issued_lane_signed_bits;", "reg hard_pinned;", "reg [7:0] pinned_lane_id;", "reg [7:0] slot_class;", "reg [7:0] occupied_lane_mask;", "wire accepted;", "wire [7:0] physical_lane_index;", "wire class_map_defined;", "wire [7:0] class_lane_mask;"]
ports = [f".{name}({name})" for name in ins + outs]
decl.append(f"issue_packet_scalar_lane_resolution_projection dut({', '.join(ports)});")
decl += ["integer errors=0;", "initial begin"]
lane_masks = {0: 15, 1: 48, 2: 64, 3: 128, 4: 128, 5: 64, 7: 255}
for inputs, outputs in vectors:
    for name, value in zip(ins, inputs):
        width = 32 if name == "issued_lane_signed_bits" else (1 if name in ("issued_present", "issued_current", "hard_pinned") else 8)
        decl.append(f"{name}={width}'d{value};")
    expected = outputs + [1, lane_masks[inputs[5]]]
    widths = [1, 8, 1, 8]
    cond = " || ".join(f"({name} !== {width}'d{value})" for name, width, value in zip(outs, widths, expected))
    decl.append(f"#1; if ({cond}) errors=errors+1;")
decl += [f"$display(\"issue-packet-lane vectors={len(vectors)} errors=%0d\",errors); if(errors) $fatal(1); $finish; end", "endmodule"]
with open(tb, "w", encoding="ascii", newline="\n") as f:
    f.write("module tb;\n" + "\n".join(decl) + "\n")
