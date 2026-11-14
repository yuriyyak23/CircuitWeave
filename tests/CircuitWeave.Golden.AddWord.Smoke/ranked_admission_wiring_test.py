"""Compare ranking RTL with observations from captured C# methods and test composition wiring."""
import re
import sys
from pathlib import Path

mlir, vector, target = map(Path, sys.argv[1:])
text=mlir.read_text(encoding="utf-8")
def ports(name):
    m=re.search(r"hw\.module @"+name+r"\(([^\n]*)\) \{",text)
    if not m: raise ValueError("missing "+name)
    return [(d,n,int(w)) for d,n,w in re.findall(r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)",m.group(1))]
top=ports("smt_ranked_collected_admission_projection");child=ports("smt_collected_scored_admission_projection")
lines=["module tb;"]
for d,n,w in top: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] {n};")
for d,n,w in child: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] ref_{n};")
lines += ["smt_ranked_collected_admission_projection dut("+",".join(f".{n}({n})" for _,n,_ in top)+");",
          "smt_collected_scored_admission_projection ref_collection("+",".join(f".{n}(ref_{n})" for _,n,_ in child)+");",
          "integer i,fd,n; reg [2:0] ready; reg [31:0] expected0,expected1,expected2,expected3;",
          'initial begin fd=$fopen("'+str(vector.resolve()).replace('\\','/')+'","r"); if(fd==0)$fatal(1,"vectors missing");',
          "for(i=0;i<12000;i=i+1)begin"]
for d,n,w in top:
    if d=='in':lines.append(f"{n}=$random;")
lines += ['n=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h %h\\n",owner_vt,credit0,credit1,credit2,credit3,unwritten_tail,fairness_enabled,cycle,ready,expected0,expected1,expected2,expected3);',
          'if(n!=13)$fatal(1,"bad vector %0d",i);','vt1_ready=ready[0];vt2_ready=ready[1];vt3_ready=ready[2];']
for d,n,w in child:
    if d=='in':
        m=re.fullmatch(r'rank([0-3])',n)
        lines.append(f'ref_{n}='+(f'expected{m.group(1)}' if m else n)+';')
lines.append('#1;')
for j in range(4):lines.append(f'if(dut.ranking.rank{j}!==expected{j})$fatal(1,"rank{j} mismatch case=%0d",i);')
for d,n,w in child:
    if d=='out':lines.append(f'if({n}!==ref_{n})$fatal(1,"{n} mismatch case=%0d",i);')
lines += ['end','$fclose(fd);$display("PASS: 12000 captured-method ranking and composition cases");','$finish;end endmodule']
target.write_text('\n'.join(lines)+'\n',encoding='utf-8')
