module scalar_addw_windows_smoke;
  reg [63:0] op1, op2;
  wire [63:0] result;
  reg [31:0] expected32;
  reg [63:0] expected64;
  integer i;
  scalar_addw dut(.op1(op1), .op2(op2), .result(result));

  task check;
    begin
      expected32 = op1[31:0] + op2[31:0];
      expected64 = {{32{expected32[31]}}, expected32};
      #1;
      if (result !== expected64) begin
        $display("FAIL op1=%h op2=%h got=%h expected=%h", op1, op2, result, expected64);
        $fatal(1);
      end
    end
  endtask

  initial begin
    op1 = 64'h7fffffff; op2 = 1; check();
    op1 = 64'h80000000; op2 = 64'hffffffff; check();
    op1 = 64'hffffffffffffffff; op2 = 1; check();
    op1 = 64'h12345678ffffffff; op2 = 64'hfedcba9800000001; check();
    for (i = 0; i < 8192; i = i + 1) begin
      op1 = {$random, $random}; op2 = {$random, $random}; check();
    end
    $display("PASS: 8196 AddWord arithmetic vectors; candidate RTL only");
    $finish;
  end
endmodule
