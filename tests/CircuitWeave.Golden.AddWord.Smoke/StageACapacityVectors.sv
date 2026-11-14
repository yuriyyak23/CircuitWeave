module stage_a_capacity_vectors_tb;
 reg [7:0] slot_class,template_remaining,outer_reason,total0,occupied0,total1,occupied1,total2,occupied2,total3,occupied3,total4,occupied4,total5,occupied5;
 reg template_hit,legality_allowed,is_assist,outer_allowed;reg [31:0] current_injections;
 wire accepted,fast_consumed,legality_evaluated,outer_evaluated;wire [7:0] reject_reason,template_next;
 reg expected_accepted,expected_fast,expected_legality,expected_outer;reg [7:0] expected_reason,expected_next;
 integer fd,items,count;reg [4095:0] path,waveform;
 stage_a_capacity_projection dut(.*);
 initial begin
  if(!$value$plusargs("vectors=%s",path))$fatal(1,"missing vectors");if($value$plusargs("waveform=%s",waveform))begin $dumpfile(waveform);$dumpvars(1,stage_a_capacity_vectors_tb);end
  fd=$fopen(path,"r");if(!fd)$fatal(1,"cannot open vectors");count=0;
  while(!$feof(fd))begin
   items=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h %h\n",slot_class,template_hit,template_remaining,total0,occupied0,total1,occupied1,total2,occupied2,total3,occupied3,total4,occupied4,total5,occupied5,current_injections,legality_allowed,is_assist,outer_allowed,outer_reason,expected_accepted,expected_reason,expected_next,expected_fast,expected_legality,expected_outer);
   if(items!=26)$fatal(1,"invalid vector");#1;if(accepted!==expected_accepted||reject_reason!==expected_reason||template_next!==expected_next||fast_consumed!==expected_fast||legality_evaluated!==expected_legality||outer_evaluated!==expected_outer)$fatal(1,"Stage A capacity mismatch case %0d class=%h",count,slot_class);count=count+1;
  end
  if(count!=12000)$fatal(1,"unexpected count");$display("PASS: %0d compiled-model Stage A capacity cases",count);$finish;
 end
endmodule
