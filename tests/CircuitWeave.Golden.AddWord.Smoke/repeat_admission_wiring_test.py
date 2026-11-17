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
input_names={n for d,n,w in top if d=='in'}
def drive(name,value):
    if name not in input_names:raise ValueError("testbench requires current top input "+name)
    lines.append(f"{name}={value};")
for d,n,w in child:lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] ref_{n};")
for d,n,w in fair:lines.append(f"{'reg' if d=='in' else 'wire'} [{w-1}:0] fair_{n};")
lines += ["smt_nomination_fairness_admission_projection dut("+",".join(f".{n}({n})" for _,n,_ in top)+");",
          "smt_ranked_collected_admission_projection ref_ranked("+",".join(f".{n}(ref_{n})" for _,n,_ in child)+");",
          "smt_fairness_update_projection ref_fair("+",".join(f".{n}(fair_{n})" for _,n,_ in fair)+");",
          "integer i,j,k,accepted_cases,rejected_cases,duplicate_cases,suppressed_cases,retried_cases;reg [3:0] injected,ready;reg [7:0] expected_flags;reg duplicate;integer vt[0:3];reg [3:0] accepted;",
          "initial begin accepted_cases=0;rejected_cases=0;duplicate_cases=0;suppressed_cases=0;retried_cases=0;for(i=0;i<12000;i=i+1)begin"]
for d,n,w in top:
    if d=='in':lines.append(f"{n}=$random;")
drive("owner_vt","0");drive("owner_context","0");drive("owner_context_known","0");drive("owner_domain_certificate","0");drive("kernel_domain_isolation","0");drive("boundary_blocked","0")
drive("fairness_enabled","(i%2)");drive("cycle","1");drive("sort_enabled","0");drive("unwritten_tail","(i%4==1)?1:0");drive("current_injections","0");drive("template_hit","0");drive("replay_active","0");drive("stable_donor","0");drive("donor_mask","8'hff")
drive("bundle_shared_low","0");drive("bundle_shared_high","0");drive("bundle_is_nop_mask","0");drive("bundle_stealable_mask","0")
drive("speculation_budget_enabled","0");drive("speculation_budget","0");drive("suppress_lsu","0");drive("remaining_memory_issue_budget","8");drive("remaining_read_issue_budget","8");drive("remaining_write_issue_budget","8")
drive("consumed_memory_budget_by_bank","0");drive("consumed_read_budget_by_bank","0");drive("consumed_write_budget_by_bank","0")
drive("memory_bank_budget_at_least_one_mask","0");drive("memory_bank_budget_at_least_two_mask","0");drive("read_bank_budget_at_least_one_mask","0");drive("read_bank_budget_at_least_two_mask","0");drive("write_bank_budget_at_least_one_mask","0");drive("write_bank_budget_at_least_two_mask","0")
for k in range(8):
    drive(f"budget{k}","8");drive(f"previous{k}","0");drive(f"bundle_slot{k}_class","0");drive(f"bundle_slot{k}_present","0")
for k in range(4):
    drive(f"credit{k}","5");drive(f"bundle_vt{k}_mask","0");drive(f"projected_capacity_vt{k}","8");drive(f"projected_count_vt{k}","0")
for j in range(4):
    for field,value in [("ready","1"),("present","1"),("slot_class","0"),("is_assist","0"),("is_memory","0"),("is_loadstore","0"),("is_load","0"),("is_store","0"),("pinning_kind","0"),("pinned_lane","0"),("permitted_lanes","8'hff"),("opportunistic","0"),("owner_context_id","0"),("domain_tag","0"),("candidate_shared_low","0"),("candidate_shared_high","0"),("candidate_register_hazard_mask","0"),("phase_key_valid","0"),("phase_template_matches","0"),("phase_shared_low","0"),("phase_shared_high","0"),("outer_gate_condition_facts","0"),("bank_id","0"),("bank_pending","0"),("bundle_store_bank_pending","0")]:drive(f"vt{j}_{field}",value)
    for k in range(4):drive(f"vt{j}_phase_vt{k}_mask","0")
lines.append("if(i%5==0)boundary_blocked=1; if(i%8==1 && i%5!=0)begin owner_context_known=1;vt1_owner_context_id=1;end")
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
