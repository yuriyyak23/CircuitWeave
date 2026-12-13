// SyntheticOnly. Requires the matching isolated DUT and pinned alu-vectors.hex.
// The host must also verify the entire DUT declaration and inventory before use.
module synthetic_alu_tb;
  logic [7:0] a, b;
  logic choose_carry;
  wire [7:0] result;
  wire cy, ac, z, s, p;
  logic [31:0] vectors [0:131071];
  synthetic_selected_carry_alu dut (
    .a(a), .b(b), .choose_carry(choose_carry), .result(result),
    .cy(cy), .ac(ac), .z(z), .s(s), .p(p)
  );

  initial begin
    $readmemh("alu-vectors.hex", vectors);
    for (integer i = 0; i < 131072; i++) begin
      if (vectors[i][31:13] !== {2'b00, i[16:0]} || ^vectors[i][12:0] === 1'bx)
        $fatal(1, "Invalid or missing vector at %0d", i);
      {a, b, choose_carry} = i[16:0];
      #1;
      if ({result, cy, ac, z, s, p} !== vectors[i][12:0])
        $fatal(1, "Mismatch at %0d expected=%h got=%h", i, vectors[i][12:0],
               {result, cy, ac, z, s, p});
    end
    $display("PASS-SYNTHETIC-ALU-131072");
    $finish;
  end
endmodule
