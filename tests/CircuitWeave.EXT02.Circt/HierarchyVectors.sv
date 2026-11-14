module cw_hierarchy_parent_tb;
  reg [15:0] a, b;
  reg sel;
  wire [15:0] result;
  integer i;
  cw_hierarchy_parent dut(.a(a), .b(b), .sel(sel), .result(result));
  initial begin
    for (i = 0; i < 65536; i = i + 1) begin
      a = i; b = ~i; sel = 0; #1;
      if (result !== b) $fatal(1, "hierarchy false branch mismatch");
      sel = 1; #1;
      if (result !== a) $fatal(1, "hierarchy true branch mismatch");
    end
    $display("PASS: 131072 hierarchical mux cases");
    $finish;
  end
endmodule
