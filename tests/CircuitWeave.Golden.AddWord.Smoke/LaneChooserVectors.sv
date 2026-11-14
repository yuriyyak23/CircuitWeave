module lane_chooser_vectors_tb;
  reg [7:0] free_lanes; reg replay_active; reg [31:0] previous_lane;
  wire valid,reused; wire [2:0] selected_lane;
  reg expected_valid,expected_reused; reg [2:0] expected_lane;
  integer fd,items,count; reg [4095:0] path,waveform;
  replay_lane_chooser_projection dut(.*);
  initial begin
    if(!$value$plusargs("vectors=%s",path)) $fatal(1,"missing vectors");
    if($value$plusargs("waveform=%s",waveform)) begin $dumpfile(waveform); $dumpvars(0,lane_chooser_vectors_tb); end
    fd=$fopen(path,"r"); if(!fd) $fatal(1,"cannot open vectors"); count=0;
    while(!$feof(fd)) begin
      items=$fscanf(fd,"%h %h %h %h %h %h\n",free_lanes,replay_active,previous_lane,expected_valid,expected_lane,expected_reused);
      if(items!=6) $fatal(1,"invalid vector"); #1;
      if(valid !== expected_valid || selected_lane !== expected_lane || reused !== expected_reused) $fatal(1,"lane chooser mismatch mask=%h active=%h previous=%h",free_lanes,replay_active,previous_lane);
      count=count+1;
    end
    if(count!=7168) $fatal(1,"unexpected count");
    $display("PASS: %0d compiled-model lane chooser cases",count); $finish;
  end
endmodule
