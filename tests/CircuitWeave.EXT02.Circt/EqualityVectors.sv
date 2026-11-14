module cw_eq16_tb;
  reg [15:0] a, b;
  wire result;
  integer i;
  cw_eq16 dut(.a(a), .b(b), .result(result));
  initial begin
    for (i = 0; i < 65536; i = i + 1) begin
      a = i; b = i; #1;
      if (result !== 1'b1) $fatal(1, "equal mismatch %h", a);
      b = i ^ 16'h8000; #1;
      if (result !== 1'b0) $fatal(1, "unequal mismatch %h %h", a, b);
    end
    $display("PASS: 131072 equality/inequality cases");
    $finish;
  end
endmodule
