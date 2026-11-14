module scalar_word_dispatch_partial_tb;
  reg [31:0] opcode;
  reg [63:0] op1, op2;
  wire [63:0] result;
  wire supported;
  reg [31:0] word_result;
  reg [63:0] expected;
  integer i, j;
  scalar_word_dispatch_partial dut(.opcode(opcode), .op1(op1), .op2(op2), .result(result), .supported(supported));
  initial begin
    for (i = 0; i < 8192; i = i + 1) begin
      op1 = 32'h9e3779b9 * i; op1[63:32] = 32'hfedcba98;
      op2 = 32'h85ebca6b * (i + 7); op2[63:32] = 32'h76543210;
      for (j = 0; j < 3; j = j + 1) begin
        case (j)
          0: begin opcode = 302; word_result = op1[31:0] + op2[31:0]; end
          1: begin opcode = 303; word_result = op1[31:0] - op2[31:0]; end
          2: begin opcode = 310; word_result = op1[31:0] * op2[31:0]; end
        endcase
        expected = {{32{word_result[31]}},word_result}; #1;
        if (supported !== 1'b1 || result !== expected) $fatal(1,"word mismatch opcode=%d",opcode);
        opcode = opcode | 32'h12340000; #1;
        if (supported !== 1'b1 || result !== expected) $fatal(1,"high opcode bits mismatch");
      end
      opcode = 304; #1;
      if (supported !== 1'b0) $fatal(1,"unsupported opcode asserted supported");
    end
    $display("PASS: 57344 partial dispatch arithmetic/high-bits/unsupported checks");
    $finish;
  end
endmodule
