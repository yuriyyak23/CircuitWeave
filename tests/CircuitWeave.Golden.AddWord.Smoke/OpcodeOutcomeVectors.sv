module opcode_outcome_vectors_tb;
  reg [15:0] opcode;
  wire [2:0] outcome;
  reg [2:0] expected;
  integer fd, items, count;
  reg [4095:0] path, waveform;
  opcode_outcome_projection dut(.opcode(opcode), .outcome(outcome));
  initial begin
    if (!$value$plusargs("vectors=%s", path)) $fatal(1,"missing vectors");
    if ($value$plusargs("waveform=%s", waveform)) begin $dumpfile(waveform); $dumpvars(0,opcode_outcome_vectors_tb); end
    fd=$fopen(path,"r"); if (!fd) $fatal(1,"cannot open vectors"); count=0;
    while (!$feof(fd)) begin
      items=$fscanf(fd,"%h %h\n",opcode,expected); if (items!=2) $fatal(1,"invalid vector"); #1;
      if (outcome !== expected) $fatal(1,"opcode %h expected %0d got %0d",opcode,expected,outcome);
      count=count+1;
    end
    if(count!=65536) $fatal(1,"unexpected count");
    $display("PASS: %0d compiled-model opcode outcomes",count); $finish;
  end
endmodule
