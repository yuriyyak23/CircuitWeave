"""Compare fairness next values with captured source observations and check ranked-child wiring."""
import re
import sys
from pathlib import Path

mlir, vector, target = map(Path, sys.argv[1:])
text=mlir.read_text(encoding="utf-8")
def ports(name):
    m=re.search(r"hw\.module @"+name+r"\(([^\n]*)\) \{",text)
    if not m: raise ValueError("missing "+name)
    return [(d,n,int(w)) for d,n,w in re.findall(r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)",m.group(1))]
top=ports("smt_fairness_ranked_admission_projection");child=ports("smt_ranked_collected_admission_projection")
lines=["module tb;"]
for d,n,w in top:lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] {n};")
for d,n,w in child:lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] ref_{n};")
lines += ["smt_fairness_ranked_admission_projection dut("+",".join(f".{n}({n})" for _,n,_ in top)+");",
          "smt_ranked_collected_admission_projection ref_ranked("+",".join(f".{n}(ref_{n})" for _,n,_ in child)+");",
          "integer i,fd,n; reg [31:0] expected0,expected1,expected2,expected3; reg [2:0] expected_delta;",
          'initial begin fd=$fopen("'+str(vector.resolve()).replace('\\','/')+'","r"); if(fd==0)$fatal(1,"vectors missing");',
          "for(i=0;i<20000;i=i+1)begin"]
for d,n,w in top:
    if d=='in':lines.append(f"{n}=$random;")
lines += ['n=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h\\n",owner_vt,fairness_enabled,post_flags,credit0,credit1,credit2,credit3,expected0,expected1,expected2,expected3,expected_delta);',
          'if(n!=12)$fatal(1,"bad vector %0d",i);']
for d,n,w in child:
    if d=='in':lines.append(f'ref_{n}={n};')
lines.append('#1;')
for j in range(4):lines.append(f'if(next_credit{j}!==expected{j})$fatal(1,"credit{j} mismatch case=%0d",i);')
lines.append('if(starvation_delta!==expected_delta)$fatal(1,"starvation mismatch case=%0d",i);')
for d,n,w in child:
    if d=='out':lines.append(f'if({n}!==ref_{n})$fatal(1,"{n} mismatch case=%0d",i);')
lines += ['end','$fclose(fd);$display("PASS: 20000 captured-method fairness and composition cases");','$finish;end endmodule']
target.write_text('\n'.join(lines)+'\n',encoding='utf-8')
