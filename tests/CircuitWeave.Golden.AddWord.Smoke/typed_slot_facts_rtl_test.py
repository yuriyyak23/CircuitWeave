import sys

rtl, tb, oracle = sys.argv[1:4]
vectors = []
for line in open(oracle, encoding="utf-8"):
    left, right = line.rstrip("\n").split("|")
    triples = [tuple(map(int, item.split(","))) for item in left.split(";")]
    vectors.append((triples, list(map(int, right.split(",")))))

ports = []
decl = []
instance = None
for i in range(8):
    decl += [f"reg slot{i}_occupied;", f"reg [7:0] slot{i}_class;", f"reg slot{i}_hard_pinned;"]
    ports += [f".slot{i}_occupied(slot{i}_occupied)", f".slot{i}_class(slot{i}_class)", f".slot{i}_hard_pinned(slot{i}_hard_pinned)"]
outs = [f"slot{i}_class_out" for i in range(8)] + ["pinning_kind_mask", "flexible_op_count", "pinned_op_count", "alu_count", "lsu_count", "dma_stream_count", "matrix_tile_stream_count", "branch_control_count", "system_singleton_count"]
for name in outs:
    width = 32 if name in ("flexible_op_count", "pinned_op_count") else 8
    decl.append(f"wire [{width-1}:0] {name};")
    ports.append(f".{name}({name})")
instance = f"typed_slot_bundle_facts_projection dut({', '.join(ports)});"
decl += ["integer errors=0;", "initial begin"]
for triples, expected_values in vectors:
    for i in range(8):
        occ, cls, pin = triples[i]
        decl.append(f"slot{i}_occupied=1'b{occ}; slot{i}_class=8'd{cls}; slot{i}_hard_pinned=1'b{pin};")
    widths = [8]*8 + [8,32,32] + [8]*6
    cond = " || ".join(f"({name} !== {width}'d{value})" for name, value, width in zip(outs, expected_values, widths))
    decl.append(f"#1; if ({cond}) errors=errors+1;")
decl += [f"$display(\"typed-slot vectors={len(vectors)} errors=%0d\",errors); if(errors) $fatal(1); $finish; end", "endmodule"]
with open(tb, "w", encoding="ascii", newline="\n") as f:
    f.write("module tb;\n" + "\n".join(decl[:decl.index('integer errors=0;')]) + "\n" + instance + "\n" + "\n".join(decl[decl.index('integer errors=0;'):]) + "\n")
