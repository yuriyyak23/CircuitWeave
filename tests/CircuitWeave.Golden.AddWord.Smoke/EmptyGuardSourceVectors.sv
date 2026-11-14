module empty_guard_source_vectors_tb;
  reg [63:0] word0,word1,word2,word3;
  reg dma_present,accelerator_present;
  wire all_zero,descriptor_present;
  wire [1:0] failure_kind;
  reg [1:0] expected;
  integer fd,items,cases;
  reg [4095:0] path;
  raw_slot_zero_carrier_projection dut(.*);
  initial begin
    if (!$value$plusargs("vectors=%s",path)) $fatal(1,"missing vectors");
    fd=$fopen(path,"r"); if (!fd) $fatal(1,"cannot open vectors"); cases=0;
    while (!$feof(fd)) begin
      items=$fscanf(fd,"%h %h %h %h %h %h %h\n",word0,word1,word2,word3,dma_present,accelerator_present,expected);
      if(items!=7) $fatal(1,"invalid vector"); #1;
      if(failure_kind !== expected) $fatal(1,"empty guard mismatch expected=%d actual=%d",expected,failure_kind);
      cases=cases+1;
    end
    if(cases!=20) $fatal(1,"unexpected count");
    $display("PASS: %0d empty-slot source guard vectors",cases); $finish;
  end
endmodule
