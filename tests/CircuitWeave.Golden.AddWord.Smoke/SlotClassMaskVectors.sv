module slot_class_mask_vectors_tb;
  reg [7:0] slot_class, expected_mask;
  reg expected_valid;
  wire valid; wire [7:0] lane_mask;
  integer fd, items, count; reg [4095:0] path, waveform;
  slot_class_mask_projection dut(.*);
  initial begin
    if (!$value$plusargs("vectors=%s",path)) $fatal(1,"missing vectors");
    if ($value$plusargs("waveform=%s",waveform)) begin $dumpfile(waveform); $dumpvars(0,slot_class_mask_vectors_tb); end
    fd=$fopen(path,"r"); if(!fd) $fatal(1,"cannot open vectors"); count=0;
    while(!$feof(fd)) begin
      items=$fscanf(fd,"%h %h %h\n",slot_class,expected_valid,expected_mask); if(items!=3) $fatal(1,"invalid vector"); #1;
      if(valid !== expected_valid || lane_mask !== expected_mask) $fatal(1,"slot class %h mismatch",slot_class);
      count=count+1;
    end
    if(count!=256) $fatal(1,"unexpected count");
    $display("PASS: %0d compiled-model slot class masks",count); $finish;
  end
endmodule
