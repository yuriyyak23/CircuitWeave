module cw_mux16_tb;
  reg [15:0] a, b;
  reg sel;
  wire [15:0] result;
  integer i;
  cw_mux16 dut(.a(a), .b(b), .sel(sel), .result(result));
  initial begin
    for (i = 0; i < 65536; i = i + 1) begin
      a = i; b = ~i; sel = 0; #1;
      if (result !== b) $fatal(1, "false branch mismatch: %h %h %h", a, b, result);
      sel = 1; #1;
      if (result !== a) $fatal(1, "true branch mismatch: %h %h %h", a, b, result);
    end
    $display("PASS: 131072 mux cases");
    $finish;
  end
endmodule
