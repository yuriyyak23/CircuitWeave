// Independent finite boundary check for the published word-shift dispatcher.
module word_shift_boundary_tb;
  reg [31:0] opcode;
  reg [63:0] op1, op2, expected;
  reg [31:0] word_value, shifted;
  reg signed [31:0] signed_word;
  wire [63:0] result;
  wire supported;
  integer amount, high, value_index, operation, count;
  scalar_word_dispatch_partial dut(.opcode(opcode), .op1(op1), .op2(op2), .result(result), .supported(supported));
  initial begin
    count = 0;
    for (value_index = 0; value_index < 8; value_index = value_index + 1) begin
      case (value_index)
        0: word_value = 32'h00000000;
        1: word_value = 32'h00000001;
        2: word_value = 32'h7fffffff;
        3: word_value = 32'h80000000;
        4: word_value = 32'h80000001;
        5: word_value = 32'hffffffff;
        6: word_value = 32'ha5a55a5a;
        7: word_value = 32'h5a5aa5a5;
      endcase
      signed_word = word_value;
      for (amount = 0; amount < 64; amount = amount + 1)
        for (high = 0; high < 2; high = high + 1)
          for (operation = 0; operation < 3; operation = operation + 1) begin
            op1 = {high == 0 ? 32'h00000000 : 32'hffffffff, word_value};
            op2 = {high == 0 ? 32'h00000000 : 32'hffffffff, 26'h3ffffff, amount[5:0]};
            case (operation)
              0: begin opcode = 304; shifted = word_value << (amount & 31); end
              1: begin opcode = 305; shifted = word_value >> (amount & 31); end
              2: begin opcode = 306; shifted = signed_word >>> (amount & 31); end
            endcase
            if (high != 0) opcode = opcode | 32'h12340000;
            expected = {{32{shifted[31]}}, shifted};
            #1;
            if (supported !== 1'b1 || result !== expected)
              $fatal(1, "word shift mismatch opcode=%h op1=%h op2=%h got=%h expected=%h", opcode, op1, op2, result, expected);
            count = count + 1;
          end
    end
    if (count != 3072) $fatal(1, "unexpected count %0d", count);
    $display("PASS: %0d word shift boundary vectors", count);
    $finish;
  end
endmodule
