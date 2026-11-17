module tb;
 reg [2:0] current_slot; reg [7:0] draft_auxiliary_mask,draft_scalar_mask,issued_working_mask,selected_working_mask; reg scheduler_admitted;
 wire commit_allowed; wire [7:0] denied_suffix_mask,granted_source_mask,identity_template_clear_mask,next_auxiliary_mask,next_scalar_mask; wire partial_grant,rebuild_handoff;
 integer s,i,c,a; reg exp_commit,exp_partial; reg [7:0] exp_denied,exp_grant,exp_scalar,exp_aux;
 packet_owner_partial_grant dut(.*);
 initial begin
  for (s=0;s<256;s=s+1) for(i=0;i<256;i=i+1) for(c=0;c<8;c=c+1) for(a=0;a<2;a=a+1) begin
   selected_working_mask=s; issued_working_mask=i; current_slot=c; scheduler_admitted=a;
   draft_scalar_mask=s; draft_auxiliary_mask=0; #1;
   exp_commit=a && !((s & (1<<c))!=0 && (i & (1<<c))==0);
   exp_partial=exp_commit && (i!=s);
   exp_grant=(~s)|i; exp_denied=exp_partial ? (s & (~i)) : 0;
   exp_scalar=exp_partial ? (s & exp_grant) : s; exp_aux=0;
   if(commit_allowed!==exp_commit || partial_grant!==exp_partial || rebuild_handoff!==exp_partial || granted_source_mask!==exp_grant || denied_suffix_mask!==exp_denied || identity_template_clear_mask!==exp_denied || next_scalar_mask!==exp_scalar || next_auxiliary_mask!==exp_aux) $fatal(1,"mismatch s=%h i=%h c=%0d a=%0d",s,i,c,a);
  end
  $display("PASS exhaustive 1,048,576 input combinations"); $finish;
 end
endmodule
