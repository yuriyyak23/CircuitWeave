"""Check collection/routing against an explicit procedural reference and the scored child RTL."""
import re
import sys
from pathlib import Path

mlir, target = map(Path, sys.argv[1:])
text = mlir.read_text(encoding="utf-8")
def ports(name):
    match = re.search(r"hw\.module @" + name + r"\(([^\n]*)\) \{", text)
    if not match: raise ValueError("missing " + name)
    return [(d,n,int(w)) for d,n,w in re.findall(r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)",match.group(1))]
top=ports("smt_collected_scored_admission_projection")
child=ports("smt_scored_ordered_admission_projection")
lines=["module tb;"]
for d,n,w in top: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] {n};")
for d,n,w in child: lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] ref_{n};")
lines += ["smt_collected_scored_admission_projection dut("+",".join(f".{n}({n})" for _,n,_ in top)+");",
          "smt_scored_ordered_admission_projection reference("+",".join(f".{n}(ref_{n})" for _,n,_ in child)+");",
          "integer i,j,k,t,n; integer ranks[0:3]; integer chosen[0:3]; reg [3:0] ready,present,is_ls;",
          "initial begin for(i=0;i<12000;i=i+1)begin"]
for d,n,w in top:
    if d=='in': lines.append(f"{n}=$random;")
lines += ["ranks[0]=0;ranks[1]=1;ranks[2]=2;ranks[3]=3;",
          "for(j=3;j>0;j=j-1)begin k=$unsigned($random)%(j+1);t=ranks[j];ranks[j]=ranks[k];ranks[k]=t;end",
          "if(i%4==0) ranks[3]=ranks[0]; if(i%4==1) ranks[3]=-1; if(i%4==2) ranks[3]=4;",
          "if(i%20==0) begin ranks[0]=1;ranks[1]=2;ranks[2]=3;ranks[3]=1;vt0_ready=1;vt1_ready=1;vt2_ready=1;vt3_ready=1;vt0_present=1;vt1_present=1;vt2_present=1;vt3_present=1;end",
          "rank0=ranks[0];rank1=ranks[1];rank2=ranks[2];rank3=ranks[3];",
          "owner_vt=(i%20==0) ? 0 : ((i%6==0) ? 32'hffffffff : (i%4));",
          "ready={vt3_ready,vt2_ready,vt1_ready,vt0_ready};present={vt3_present,vt2_present,vt1_present,vt0_present};is_ls={vt3_is_loadstore,vt2_is_loadstore,vt1_is_loadstore,vt0_is_loadstore};",
          "chosen[0]=0;chosen[1]=0;chosen[2]=0;chosen[3]=0;n=0;",
          "for(j=0;j<4;j=j+1) if(ranks[j]>=0 && ranks[j]<4 && ready[ranks[j]] && present[ranks[j]] && ranks[j]!=owner_vt) begin chosen[n]=ranks[j];n=n+1;end"]
for d,name,w in child:
    if d!='in': continue
    m=re.fullmatch(r'input([0-3])_(.+)',name)
    if not m: expr='n' if name=='count' else name
    else:
        slot=int(m.group(1));field=m.group(2)
        mux=' : '.join(f'chosen[{slot}]=={j} ? vt{j}_{field}' for j in range(3))+f' : vt3_{field}'
        if field=='bank_id': mux=f'(is_ls[chosen[{slot}]] ? ({mux}) : 32\'hffffffff)'
        expr=f'(n>{slot} ? ({mux}) : 0)'
    lines.append(f'ref_{name}={expr};')
lines.append('#1;')
lines.append('if(collected_count!==n[2:0]) $fatal(1,"count mismatch case=%0d",i);')
for d,name,w in child:
    if d=='out': lines.append(f'if({name}!==ref_{name}) $fatal(1,"{name} mismatch case=%0d",i);')
for j in range(4): lines.append(f'if(ordered_vt{j}!==chosen[ref_ordered_id{j}]) $fatal(1,"ordered VT mismatch case=%0d",i);')
lines += ['end', '$display("PASS: 12000 collection and routing cases including duplicate and out-of-range ranks");','$finish;end endmodule']
target.write_text('\n'.join(lines)+'\n',encoding='utf-8')
