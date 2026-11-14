module raw_slot_boundary_tb;
  reg [31:0] slot_index;
  reg [63:0] word0,word1,word2,word3;
  wire [15:0] opcode;
  wire [63:0] out_word0,out_word1,out_word2,out_word3;
  wire valid;
  integer i, j, cases;
  reg [31:0] indices [0:11];
  raw_slot_projection dut(.*);
  initial begin
    indices[0]=0; indices[1]=1; indices[2]=2; indices[3]=3; indices[4]=4; indices[5]=5;
    indices[6]=6; indices[7]=7; indices[8]=8; indices[9]=9; indices[10]=32'hffffffff; indices[11]=32'h80000000;
    cases=0;
    for (i=0;i<12;i=i+1)
      for (j=0;j<256;j=j+1) begin
        slot_index=indices[i]; word0={j[7:0],~j[7:0],48'h123456789abc}; word1=64'h123456789abcdef0 ^ j;
        word2=~word1; word3={word1[31:0],word2[31:0]};
        #1;
        if (valid !== (slot_index < 8) || opcode !== word0[63:48] || out_word0 !== word0 || out_word1 !== word1 || out_word2 !== word2 || out_word3 !== word3)
          $fatal(1,"raw slot mismatch index=%h word0=%h",slot_index,word0);
        cases=cases+1;
      end
    $display("PASS: %0d raw-slot projection boundaries",cases); $finish;
  end
endmodule
