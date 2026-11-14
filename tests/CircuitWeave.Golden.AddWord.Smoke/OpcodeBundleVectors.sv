module opcode_bundle_vectors_tb;
  reg [15:0] opcode;
  reg [15:0] slot_opcode[0:7];
  reg [2:0] outcome_table[0:65535];
  wire [2:0] outcome[0:7];
  wire [2:0] slot0_outcome=outcome[0], slot1_outcome=outcome[1], slot2_outcome=outcome[2], slot3_outcome=outcome[3];
  wire [2:0] slot4_outcome=outcome[4], slot5_outcome=outcome[5], slot6_outcome=outcome[6], slot7_outcome=outcome[7];
  reg [2:0] expected;
  integer fd, items, count, i;
  reg [4095:0] path, waveform;
  raw_bundle_projection dut(.bundle_length(32'd8),
    .slot0_word0({slot_opcode[0],48'b0}),.slot0_word1(64'b0),.slot0_word2(64'b0),.slot0_word3(64'b0),.slot0_dma_present(1'b0),.slot0_accelerator_present(1'b0),.slot0_opcode_outcome(outcome[0]),
    .slot1_word0({slot_opcode[1],48'b0}),.slot1_word1(64'b0),.slot1_word2(64'b0),.slot1_word3(64'b0),.slot1_dma_present(1'b0),.slot1_accelerator_present(1'b0),.slot1_opcode_outcome(outcome[1]),
    .slot2_word0({slot_opcode[2],48'b0}),.slot2_word1(64'b0),.slot2_word2(64'b0),.slot2_word3(64'b0),.slot2_dma_present(1'b0),.slot2_accelerator_present(1'b0),.slot2_opcode_outcome(outcome[2]),
    .slot3_word0({slot_opcode[3],48'b0}),.slot3_word1(64'b0),.slot3_word2(64'b0),.slot3_word3(64'b0),.slot3_dma_present(1'b0),.slot3_accelerator_present(1'b0),.slot3_opcode_outcome(outcome[3]),
    .slot4_word0({slot_opcode[4],48'b0}),.slot4_word1(64'b0),.slot4_word2(64'b0),.slot4_word3(64'b0),.slot4_dma_present(1'b0),.slot4_accelerator_present(1'b0),.slot4_opcode_outcome(outcome[4]),
    .slot5_word0({slot_opcode[5],48'b0}),.slot5_word1(64'b0),.slot5_word2(64'b0),.slot5_word3(64'b0),.slot5_dma_present(1'b0),.slot5_accelerator_present(1'b0),.slot5_opcode_outcome(outcome[5]),
    .slot6_word0({slot_opcode[6],48'b0}),.slot6_word1(64'b0),.slot6_word2(64'b0),.slot6_word3(64'b0),.slot6_dma_present(1'b0),.slot6_accelerator_present(1'b0),.slot6_opcode_outcome(outcome[6]),
    .slot7_word0({slot_opcode[7],48'b0}),.slot7_word1(64'b0),.slot7_word2(64'b0),.slot7_word3(64'b0),.slot7_dma_present(1'b0),.slot7_accelerator_present(1'b0),.slot7_opcode_outcome(outcome[7]));
  initial begin
    if (!$value$plusargs("vectors=%s",path)) $fatal(1,"missing vectors");
    if ($value$plusargs("waveform=%s",waveform)) begin $dumpfile(waveform); $dumpvars(1,opcode_bundle_vectors_tb); end
    fd=$fopen(path,"r"); if (!fd) $fatal(1,"cannot open vectors"); count=0;
    while (!$feof(fd)) begin
      items=$fscanf(fd,"%h %h\n",opcode,expected); if (items!=2) $fatal(1,"invalid vector");
      outcome_table[opcode]=expected; for(i=0;i<8;i=i+1) slot_opcode[i]=opcode; #1;
      for(i=0;i<8;i=i+1) if(outcome[i] !== expected) $fatal(1,"slot %0d opcode %h expected %0d got %0d",i,opcode,expected,outcome[i]);
      count=count+1;
    end
    if(count!=65536) $fatal(1,"unexpected count");
    for(count=0;count<8192;count=count+1) begin
      for(i=0;i<8;i=i+1) slot_opcode[i]=(count*37+i*8191)&16'hffff; #1;
      for(i=0;i<8;i=i+1) if(outcome[i] !== outcome_table[slot_opcode[i]]) $fatal(1,"mixed slot %0d opcode %h",i,slot_opcode[i]);
    end
    $display("PASS: 65536 opcodes on eight slots and 8192 mixed-slot cases"); $finish;
  end
endmodule
