module raw_slot_source_vectors_tb;
  reg [31:0] slot_index;
  reg [63:0] word0,word1,word2,word3;
  reg expected_valid;
  reg [15:0] expected_opcode;
  reg [63:0] expected0,expected1,expected2,expected3;
  wire [15:0] opcode;
  wire [63:0] out_word0,out_word1,out_word2,out_word3;
  wire valid;
  integer fd, read_count, cases;
  reg [4095:0] path, waveform;
  raw_slot_projection dut(.*);
  initial begin
    if (!$value$plusargs("vectors=%s",path)) $fatal(1,"missing vectors");
    if ($value$plusargs("waveform=%s",waveform)) begin $dumpfile(waveform); $dumpvars(0,raw_slot_source_vectors_tb); end
    fd=$fopen(path,"r"); if (!fd) $fatal(1,"cannot open vectors"); cases=0;
    while (!$feof(fd)) begin
      read_count=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h\n",slot_index,word0,word1,word2,word3,expected_valid,expected_opcode,expected0,expected1,expected2,expected3);
      if (read_count != 11) $fatal(1,"invalid vector");
      #1;
      if (valid !== expected_valid || (expected_valid && (opcode !== expected_opcode || out_word0 !== expected0 || out_word1 !== expected1 || out_word2 !== expected2 || out_word3 !== expected3)))
        $fatal(1,"source mismatch index=%h",slot_index);
      cases=cases+1;
    end
    if (cases != 3072) $fatal(1,"unexpected count %0d",cases);
    $display("PASS: %0d source-AST raw-slot vectors; invalid outputs unspecified",cases); $finish;
  end
endmodule
