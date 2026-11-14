module bit_dispatch_boundary_tb;
  reg [31:0] opcode;
  reg [63:0] op1, op2, immediate, expected, mask, count_value;
  wire [63:0] result;
  wire supported;
  integer operation, amount, high, value_index, unused_value, cases;
  scalar_word_dispatch_partial dut(.opcode(opcode), .op1(op1), .op2(op2), .immediate(immediate), .result(result), .supported(supported));
  initial begin
    cases = 0;
    for (operation = 0; operation < 8; operation = operation + 1)
      for (amount = 0; amount < 64; amount = amount + 1)
        for (high = 0; high < 2; high = high + 1)
          for (value_index = 0; value_index < 4; value_index = value_index + 1)
            for (unused_value = 0; unused_value < 2; unused_value = unused_value + 1) begin
              case (value_index)
                0: op1 = 0; 1: op1 = 64'hffffffffffffffff;
                2: op1 = 64'h8000000000000001; 3: op1 = 64'h5aa5f00f12345678;
              endcase
              count_value = amount | (high == 0 ? 64'b0 : 64'hfedcba9876543200);
              op2 = operation < 4 ? count_value : (unused_value == 0 ? 0 : 64'hffffffffffffffff);
              immediate = operation >= 4 ? count_value : (unused_value == 0 ? 0 : 64'hffffffffffffffff);
              case (operation)
                0: opcode = 337; 1: opcode = 338; 2: opcode = 339; 3: opcode = 340;
                4: opcode = 341; 5: opcode = 342; 6: opcode = 343; 7: opcode = 344;
              endcase
              mask = 64'b1 << amount;
              case (operation % 4)
                0: expected = op1 | mask; 1: expected = op1 & ~mask; 2: expected = op1 ^ mask; 3: expected = (op1 >> amount) & 1;
              endcase
              #1;
              if (supported !== 1'b1 || result !== expected)
                $fatal(1, "bit mismatch opcode=%h op1=%h op2=%h immediate=%h got=%h expected=%h", opcode, op1, op2, immediate, result, expected);
              cases = cases + 1;
            end
    if (cases != 8192) $fatal(1, "unexpected bit boundary count %0d", cases);
    $display("PASS: %0d bit-operation boundaries, both operand paths and ignored operand", cases);
    $finish;
  end
endmodule
