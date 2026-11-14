"""Check post-admission nomination flags and fairness wiring; duplicate candidates are invalid."""
import re
import sys
from pathlib import Path

mlir,target=map(Path,sys.argv[1:]);text=mlir.read_text(encoding="utf-8")
def ports(name):
    m=re.search(r"hw\.module @"+name+r"\(([^\n]*)\) \{",text)
    if not m:raise ValueError("missing "+name)
    return [(d,n,int(w)) for d,n,w in re.findall(r"(in|out) %?([a-zA-Z0-9_]+) : i(\d+)",m.group(1))]
top=ports("smt_nomination_fairness_admission_projection");child=ports("smt_ranked_collected_admission_projection");fair=ports("smt_fairness_update_projection")
lines=["module tb;"]
for d,n,w in top:lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] {n};")
for d,n,w in child:lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] ref_{n};")
for d,n,w in fair:lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] fair_{n};")
lines += ["smt_nomination_fairness_admission_projection dut("+",".join(f".{n}({n})" for _,n,_ in top)+");",
          "smt_ranked_collected_admission_projection ref_ranked("+",".join(f".{n}(ref_{n})" for _,n,_ in child)+");",
          "smt_fairness_update_projection ref_fair("+",".join(f".{n}(fair_{n})" for _,n,_ in fair)+");",
          "integer i,j,k,accepted_cases,rejected_cases,duplicate_cases,suppressed_cases,retried_cases;reg [3:0] injected,ready;reg [7:0] expected_flags;reg duplicate;integer vt[0:3];reg [3:0] accepted;",
          "initial begin accepted_cases=0;rejected_cases=0;duplicate_cases=0;suppressed_cases=0;retried_cases=0;for(i=0;i<12000;i=i+1)begin"]
for d,n,w in top:
    if d=='in':lines.append(f"{n}=$random;")
lines += ["owner_vt=0;fairness_enabled=(i%2);cycle=1;sort_enabled=0;unwritten_tail=(i%4==1)?1:0;occupancy=0;current_injections=0;template_hit=0;replay_active=0;stable_donor=0;donor_mask=8'hff;",
          "credit0=5;credit1=5;credit2=5;credit3=5;total0=8;total1=8;total2=8;total3=8;total4=8;total5=8;occupied0=0;occupied1=0;occupied2=0;occupied3=0;occupied4=0;occupied5=0;"]
for j in range(4):
    lines.append(f"vt{j}_ready=1;vt{j}_present=1;vt{j}_slot_class=0;vt{j}_legality_allowed=1;vt{j}_outer_allowed=1;vt{j}_is_assist=0;vt{j}_is_memory=0;vt{j}_is_loadstore=0;vt{j}_pinning_kind=0;vt{j}_permitted_lanes=8'hff;vt{j}_opportunistic=0;")
lines.append("if(i%8==1)vt1_legality_allowed=0; if(i%5==0)begin vt0_legality_allowed=0;vt1_legality_allowed=0;vt2_legality_allowed=0;vt3_legality_allowed=0;end")
for d,n,w in child:
    if d=='in':lines.append(f"ref_{n}={n};")
lines += ["#1;vt[0]=ref_ordered_vt0;vt[1]=ref_ordered_vt1;vt[2]=ref_ordered_vt2;vt[3]=ref_ordered_vt3;accepted={ref_c3_accepted,ref_c2_accepted,ref_c1_accepted,ref_c0_accepted};",
          "injected=0;duplicate=0;for(j=0;j<ref_collected_count;j=j+1)begin if(accepted[j])injected[vt[j]]=1;for(k=0;k<j;k=k+1)if(vt[j]==vt[k])duplicate=1;end",
          "ready={vt3_ready,vt2_ready,vt1_ready,vt0_ready} & ~injected;expected_flags={injected,ready};",
          "if(injected!=0)accepted_cases=accepted_cases+1;else rejected_cases=rejected_cases+1;if(duplicate)begin duplicate_cases=duplicate_cases+1;if(i%8==5 && i%5!=0)begin if(!accepted[0] || accepted[3] || ref_c3_stage_b_evaluated || ref_c3_reject_reason!=0)$fatal(1,\"accepted repeat was not suppressed\");suppressed_cases=suppressed_cases+1;end if(i%8==1 && i%5!=0)begin if(accepted[0] || ref_c0_reject_reason==0 || ref_c3_reject_reason!=ref_c0_reject_reason)$fatal(1,\"rejected repeat was not retried\");retried_cases=retried_cases+1;end end"]
for d,n,w in fair:
    if d=='in':lines.append(f"fair_{n}="+("expected_flags" if n=="post_flags" else n)+";")
lines += ["#1;",'if(post_flags!==expected_flags)$fatal(1,"post flags mismatch case=%0d",i);',
          'if(valid!==ref_valid)$fatal(1,"valid mismatch case=%0d",i);']
for d,n,w in child:
    if d=='out' and n!='valid':lines.append(f'if({n}!==ref_{n})$fatal(1,"{n} mismatch case=%0d",i);')
for d,n,w in fair:
    if d=='out':lines.append(f'if({n}!==fair_{n})$fatal(1,"{n} mismatch case=%0d",i);')
lines += ['end','if(accepted_cases==0 || rejected_cases==0 || duplicate_cases==0 || suppressed_cases==0 || retried_cases==0)$fatal(1,"missing required directed coverage");',
          '$display("PASS: 12000 repeat admission cases; accepted=%0d rejected=%0d duplicates=%0d suppressed=%0d retried=%0d",accepted_cases,rejected_cases,duplicate_cases,suppressed_cases,retried_cases);','$finish;end endmodule']
target.write_text('\n'.join(lines)+'\n',encoding='utf-8')
