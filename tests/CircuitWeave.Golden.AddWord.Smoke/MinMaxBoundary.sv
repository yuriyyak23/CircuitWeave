module minmax_boundary_tb;
  reg [31:0] opcode;
  reg [63:0] op1, op2, expected;
  reg signed [63:0] signed_a, signed_b;
  wire [63:0] result;
  wire supported;
  integer a, b, operation, cases;
  reg [63:0] values [0:7];
  scalar_word_dispatch_partial dut(.opcode(opcode), .op1(op1), .op2(op2), .immediate(64'hfedcba9876543210), .result(result), .supported(supported));
  initial begin
    values[0]=0; values[1]=1; values[2]=64'h7fffffffffffffff; values[3]=64'h8000000000000000;
    values[4]=64'h8000000000000001; values[5]=64'hffffffffffffffff; values[6]=64'hffffffff00000000; values[7]=64'h00000000ffffffff;
    cases=0;
    for (operation=0; operation<4; operation=operation+1)
      for (a=0; a<8; a=a+1)
        for (b=0; b<8; b=b+1) begin
          op1=values[a]; op2=values[b]; signed_a=op1; signed_b=op2;
          case (operation)
            0: begin opcode=327; expected = signed_a <= signed_b ? op1 : op2; end
            1: begin opcode=328; expected = signed_a >= signed_b ? op1 : op2; end
            2: begin opcode=329; expected = op1 <= op2 ? op1 : op2; end
            3: begin opcode=330; expected = op1 >= op2 ? op1 : op2; end
          endcase
          #1;
          if (supported !== 1'b1 || result !== expected)
            $fatal(1, "minmax mismatch opcode=%h a=%h b=%h got=%h expected=%h", opcode,op1,op2,result,expected);
          cases=cases+1;
        end
    if (cases != 256) $fatal(1, "unexpected comparison count %0d", cases);
    $display("PASS: %0d signed/unsigned min/max boundary and equality cases", cases);
    $finish;
  end
endmodule
