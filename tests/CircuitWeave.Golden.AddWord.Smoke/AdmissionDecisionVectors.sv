module admission_decision_vectors_tb;
 reg [7:0] slot_class,template_remaining,outer_reason,total0,occupied0,total1,occupied1,total2,occupied2,total3,occupied3,total4,occupied4,total5,occupied5;
 reg template_hit,legality_allowed,is_assist,outer_allowed;reg [31:0] current_injections;
 reg [7:0] pinning_kind,pinned_lane,occupancy,permitted_lanes,donor_mask;reg opportunistic,stable_donor,replay_active;reg [31:0] previous_lane;
 wire defined,accepted,fast_consumed,legality_evaluated,outer_evaluated,stage_b_evaluated;wire [2:0] selected_lane;wire [7:0] reject_reason,template_next;
 wire [7:0] next_occupancy,next_occupied0,next_occupied1,next_occupied2,next_occupied3,next_occupied4,next_occupied5;
 reg expected_defined,expected_accepted,expected_fast,expected_legality,expected_outer,expected_stage_b;reg [2:0] expected_lane;reg [7:0] expected_reason,expected_next;
 reg [7:0] expected_occupancy,expected_occupied0,expected_occupied1,expected_occupied2,expected_occupied3,expected_occupied4,expected_occupied5;
 integer fd,items,count;reg [4095:0] path,waveform;
 smt_candidate_admission_projection dut(.*);
 initial begin
  if(!$value$plusargs("vectors=%s",path))$fatal(1,"missing vectors");if($value$plusargs("waveform=%s",waveform))begin $dumpfile(waveform);$dumpvars(1,admission_decision_vectors_tb);end
  fd=$fopen(path,"r");if(!fd)$fatal(1,"cannot open vectors");count=0;
  while(!$feof(fd))begin
   items=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h\n",slot_class,template_hit,template_remaining,total0,occupied0,total1,occupied1,total2,occupied2,total3,occupied3,total4,occupied4,total5,occupied5,current_injections,legality_allowed,is_assist,outer_allowed,outer_reason,pinning_kind,pinned_lane,occupancy,permitted_lanes,opportunistic,stable_donor,donor_mask,replay_active,previous_lane,expected_defined,expected_accepted,expected_lane,expected_reason,expected_next,expected_fast,expected_legality,expected_outer,expected_stage_b,expected_occupancy,expected_occupied0,expected_occupied1,expected_occupied2,expected_occupied3,expected_occupied4,expected_occupied5);
   if(items!=45)$fatal(1,"invalid vector: %0d",items);#1;
   if(defined!==expected_defined||stage_b_evaluated!==expected_stage_b||template_next!==expected_next||fast_consumed!==expected_fast||legality_evaluated!==expected_legality||outer_evaluated!==expected_outer||(expected_defined&&(accepted!==expected_accepted||reject_reason!==expected_reason||(expected_accepted&&selected_lane!==expected_lane)||next_occupancy!==expected_occupancy||next_occupied0!==expected_occupied0||next_occupied1!==expected_occupied1||next_occupied2!==expected_occupied2||next_occupied3!==expected_occupied3||next_occupied4!==expected_occupied4||next_occupied5!==expected_occupied5)))$fatal(1,"admission mismatch case %0d class=%h",count,slot_class);count=count+1;
  end
  if(count!=12000)$fatal(1,"unexpected count");$display("PASS: %0d compiled-model A/B admission cases",count);$finish;
 end
endmodule
