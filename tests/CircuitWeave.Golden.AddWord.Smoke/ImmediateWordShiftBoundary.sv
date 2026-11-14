module immediate_word_shift_boundary_tb;
  reg [31:0] opcode = 351;
  reg [63:0] op1, op2, immediate, expected;
  wire [63:0] result;
  wire supported;
  reg [31:0] shifted;
  reg signed [31:0] signed_word;
  integer amount, high, k, operand, operation, count;
  scalar_word_dispatch_partial dut(.opcode(opcode), .op1(op1), .op2(op2), .immediate(immediate), .result(result), .supported(supported));
  initial begin
    for (amount = 0; amount < 64; amount = amount + 1)
      for (high = 0; high < 2; high = high + 1)
        for (k = 0; k < 8; k = k + 1)
          for (operand = 0; operand < 2; operand = operand + 1) begin
            case (k)
              0: op1 = 0; 1: op1 = 1; 2: op1 = 64'h7fffffff; 3: op1 = 64'h80000000;
              4: op1 = 64'hffffffff; 5: op1 = 64'hffffffff00000000; 6: op1 = 64'hffffffffffffffff; 7: op1 = 64'h1234567887654321;
            endcase
            op2 = operand == 0 ? 0 : 64'hffffffffffffffff;
            immediate = amount | (high == 1 ? 64'hfedcba9876543200 : 0);
            expected = {32'b0, op1[31:0]} << amount;
            #1; if (supported !== 1'b1 || result !== expected) $fatal(1, "Mismatch amount=%0d input=%h", amount, op1);
          end
    $display("PASS: 2048 SLLI_UW immediate boundaries, upper immediate bits and ignored op2");
    count = 0;
    for (operation = 0; operation < 3; operation = operation + 1)
      for (amount = 0; amount < 64; amount = amount + 1)
        for (high = 0; high < 2; high = high + 1)
          for (k = 0; k < 8; k = k + 1)
            for (operand = 0; operand < 2; operand = operand + 1) begin
              case (k)
                0: op1 = 0; 1: op1 = 1; 2: op1 = 64'h7fffffff; 3: op1 = 64'h80000000;
                4: op1 = 64'hffffffff; 5: op1 = 64'hffffffff00000000; 6: op1 = 64'hffffffffffffffff; 7: op1 = 64'h1234567887654321;
              endcase
              op2 = operand == 0 ? 0 : 64'hffffffffffffffff;
              immediate = amount | (high == 1 ? 64'hfedcba9876543200 : 0);
              signed_word = op1[31:0];
              case (operation)
                0: begin opcode = 307; shifted = op1[31:0] << (amount & 31); end
                1: begin opcode = 308; shifted = op1[31:0] >> (amount & 31); end
                2: begin opcode = 309; shifted = signed_word >>> (amount & 31); end
              endcase
              expected = {{32{shifted[31]}}, shifted};
              #1;
              if (supported !== 1'b1 || result !== expected)
                $fatal(1, "word immediate mismatch opcode=%h imm=%h op1=%h op2=%h got=%h expected=%h", opcode, immediate, op1, op2, result, expected);
              count = count + 1;
            end
    if (count != 6144) $fatal(1, "unexpected word-immediate case count %0d", count);
    $display("PASS: %0d word-immediate boundaries, upper immediate bits and ignored op2", count);
    $finish;
  end
endmodule
