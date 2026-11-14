module extended_dispatch_admission_tb;
  reg [31:0] opcode;
  reg [63:0] op1 = 64'h80000000ffffffff, op2 = 64'hffffffff00000001;
  wire [63:0] result;
  wire supported;
  integer i, high;
  reg expected;
  scalar_word_dispatch_partial dut(.opcode(opcode), .op1(op1), .op2(op2), .result(result), .supported(supported));
  initial begin
    for (i = 0; i < 65536; i = i + 1) begin
      expected = i == 39 || i == 40 || i == 41 || i == 49 || i == 50 || i == 51 || i == 302 || i == 303 || i == 310 ||
        ($test$plusargs("shifts") && (i == 304 || i == 305 || i == 306)) ||
        ($test$plusargs("extensions") && (i == 320 || i == 321)) ||
        ($test$plusargs("narrow") && (i == 60 || i == 61 || i == 62)) ||
        ($test$plusargs("address") && (i == 56 || (i >= 345 && i <= 350))) ||
        ($test$plusargs("logic") && (i == 53 || i == 333 || (i >= 65 && i <= 67))) ||
        ($test$plusargs("immediate") && (i == 351 || (i >= 307 && i <= 309) || (i >= 327 && i <= 330) || (i >= 337 && i <= 344)));
      for (high = 0; high < 2; high = high + 1) begin
        opcode = i | (high == 1 ? 32'h12340000 : 0);
        #1;
        if (supported !== expected) $fatal(1, "bad supported opcode=%h", opcode);
      end
    end
    $display("PASS: 131072 supported/unsupported opcode checks");
    $finish;
  end
endmodule
