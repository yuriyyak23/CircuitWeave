"""Compare ordered-admission RTL with explicit exchange sort plus child RTL.

The child is reused: this tests field routing and hierarchy, not independent
admission semantics or the complete scheduler.
"""
import re
import sys
from pathlib import Path

mlir, target = map(Path, sys.argv[1:])
text = mlir.read_text(encoding="utf-8")
def ports(name):
    match = re.search(r"hw\.module @" + name + r"\(([^\n]*)\) \{", text)
    if not match: raise ValueError("missing " + name)
    return [(d, n, int(w)) for d,n,w in re.findall(r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)",match.group(1))]
top=ports("smt_ordered_admission_projection");child=ports("smt_four_candidate_projection")
lines=["module tb;"]
for d,n,w in top: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] {n};")
for d,n,w in child: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] ref_{n};")
lines += ["smt_ordered_admission_projection dut("+",".join(f".{n}({n})" for _,n,_ in top)+");",
          "smt_four_candidate_projection ref_four("+",".join(f".{n}(ref_{n})" for _,n,_ in child)+");",
          "integer i,j,k,t,swaps; integer order[0:3]; integer score[0:3];", "initial begin", "for(i=0;i<15000;i=i+1)begin"]
for d,n,w in top:
    if d=='in': lines.append(f"{n}=$random;")
lines += ["count=i%5;", "pressure0=$unsigned($random)%33; pressure1=$unsigned($random)%33; pressure2=$unsigned($random)%33; pressure3=$unsigned($random)%33;",
          "if(i%10==0) begin count=4; sort_enabled=1; pressure0=1; pressure1=1; pressure2=0; pressure3=2; end",
          "order[0]=0;order[1]=1;order[2]=2;order[3]=3;score[0]=pressure0;score[1]=pressure1;score[2]=pressure2;score[3]=pressure3;swaps=0;",
          "if(sort_enabled) for(j=0;j<count;j=j+1) for(k=j+1;k<count;k=k+1) if(score[k]<score[j]) begin t=score[k];score[k]=score[j];score[j]=t;t=order[k];order[k]=order[j];order[j]=t;swaps=swaps+1;end"]
for d,n,w in child:
    if d!='in':continue
    match=re.fullmatch(r'c([0-3])_(.*)',n)
    if match:
        position=int(match.group(1));field=match.group(2)
        if field=='present': expr=f'count>{position}'
        else:expr=' : '.join(f'order[{position}]=={j} ? input{j}_{field}' for j in range(3))+f' : input3_{field}'
    else:expr=n
    lines.append(f'ref_{n}={expr};')
lines.append('#1;')
for i in range(4):lines.append(f'if(ordered_id{i}!==order[{i}])$fatal(1,"order mismatch %0d",i);')
lines.append('if(swap_count!==swaps[2:0] || valid!==(ref_valid_all && 1\'b1))$fatal(1,"valid/swap mismatch %0d",i);')
for d,n,w in child:
    if d=='out' and n!='valid_all':lines.append(f'if({n}!==ref_{n})$fatal(1,"{n} mismatch case=%0d",i);')
lines += ['end', '$display("PASS: 15000 ordered-admission routing cases");','$finish;end endmodule']
target.write_text('\n'.join(lines)+'\n',encoding='utf-8')
