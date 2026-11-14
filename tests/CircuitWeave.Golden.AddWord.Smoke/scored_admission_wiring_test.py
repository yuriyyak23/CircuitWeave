"""Exercise score arithmetic and its wiring into ordered admission, not full scheduler semantics."""
import re
import sys
from pathlib import Path

mlir, target = map(Path, sys.argv[1:])
text = mlir.read_text(encoding="utf-8")
def ports(name):
    match = re.search(r"hw\.module @" + name + r"\(([^\n]*)\) \{", text)
    if not match: raise ValueError("missing " + name)
    return [(d, n, int(w)) for d, n, w in re.findall(r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)", match.group(1))]
top = ports("smt_scored_ordered_admission_projection")
child = ports("smt_ordered_admission_projection")
lines = ["module tb;"]
for d,n,w in top: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] {n};")
for d,n,w in child: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] ref_{n};")
lines += ["smt_scored_ordered_admission_projection dut(" + ",".join(f".{n}({n})" for _,n,_ in top) + ");",
          "smt_ordered_admission_projection reference(" + ",".join(f".{n}(ref_{n})" for _,n,_ in child) + ");",
          "integer i,j; integer expected[0:3];", "initial begin", "for(i=0;i<10000;i=i+1)begin"]
for d,n,w in top:
    if d=='in': lines.append(f"{n}=$random;")
lines += ["count=i%5;", "input0_bank_id=i%4; input1_bank_id=(i+1)%4; input2_bank_id=(i+2)%4; input3_bank_id=(i+3)%4;",
          "if(i%11==0) input0_bank_id=32'hffffffff;", "if(i%13==0) input1_bank_id=32'h80000000;"]
for i in range(32):
    lines += [f"entry{i}_value=($unsigned($random)%5==0) ? 32'hffffffff : $random;",
              f"entry{i}_bank=$unsigned($random)%4; entry{i}_type=$unsigned($random)%6;",
              f"if(i%29==0) begin entry{i}_value=1; entry{i}_bank=0; entry{i}_type=2; input0_bank_id=0; end"]
for i in range(4):
    lines.append(f"expected[{i}]=0;")
    for j in range(32):
        lines.append(f"if(sort_enabled && input{i}_is_memory && !input{i}_bank_id[31] && entry{j}_value!==32'hffffffff && entry{j}_bank==input{i}_bank_id && (entry{j}_type==2 || entry{j}_type==3)) expected[{i}]=expected[{i}]+1;")
for d,n,w in child:
    if d=='in':
        m=re.fullmatch(r'pressure([0-3])',n)
        lines.append(f"ref_{n}=" + (f"expected[{m.group(1)}]" if m else n) + ";")
lines.append("#1;")
for d,n,w in child:
    if d=='out': lines.append(f'if({n}!==ref_{n}) $fatal(1,"{n} mismatch case=%0d",i);')
for i in range(4): lines.append(f'if(dut.score{i}.score !== (input{i}_bank_id[31] ? 0 : (sort_enabled && input{i}_is_memory ? expected[{i}] : dut.score{i}.score))) $fatal(1,"score mismatch case=%0d",i);')
lines += ['end', '$display("PASS: 10000 scoreboard-to-admission wiring cases");', '$finish;end endmodule']
target.write_text("\n".join(lines)+"\n", encoding="utf-8")
