module stage_b_vectors_tb;
  reg [7:0] slot_class,pinning_kind,pinned_lane,occupancy,permitted_lanes,donor_mask;
  reg opportunistic,stable_donor,replay_active; reg [31:0] previous_lane;
  wire defined,accepted; wire [2:0] selected_lane; wire [3:0] reject_reason;
  reg expected_defined,expected_accepted; reg [2:0] expected_lane; reg [3:0] expected_reason;
  integer fd,items,count; reg [4095:0] path,waveform;
  stage_b_lane_materialization_projection dut(.*);
  initial begin
    if(!$value$plusargs("vectors=%s",path)) $fatal(1,"missing vectors");
    if($value$plusargs("waveform=%s",waveform)) begin $dumpfile(waveform); $dumpvars(1,stage_b_vectors_tb); end
    fd=$fopen(path,"r"); if(!fd) $fatal(1,"cannot open vectors"); count=0;
    while(!$feof(fd)) begin
      items=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h %h %h\n",slot_class,pinning_kind,pinned_lane,occupancy,permitted_lanes,opportunistic,stable_donor,donor_mask,replay_active,previous_lane,expected_defined,expected_accepted,expected_lane,expected_reason);
      if(items!=14) $fatal(1,"invalid vector"); #1;
      if(defined !== expected_defined || (expected_defined && (accepted !== expected_accepted || reject_reason !== expected_reason || (expected_accepted && selected_lane !== expected_lane))))
        $fatal(1,"Stage B mismatch case %0d class=%h pin=%h pinned=%h occupancy=%h permitted=%h",count,slot_class,pinning_kind,pinned_lane,occupancy,permitted_lanes);
      count=count+1;
    end
    if(count!=20000) $fatal(1,"unexpected count"); $display("PASS: %0d compiled-model Stage B cases",count); $finish;
  end
endmodule
