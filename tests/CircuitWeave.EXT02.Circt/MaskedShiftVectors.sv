module masked_shifts_tb;
  reg [31:0] value, amount;
  wire [31:0] left, logical, arithmetic;
  reg signed [31:0] signed_value;
  reg [31:0] expected_left, expected_logical, expected_arithmetic;
  integer i, j, h;
  masked_shifts dut(.value(value), .amount(amount), .left(left), .logical(logical), .arithmetic(arithmetic));
  initial begin
    for (i=0; i<8192; i=i+1) begin
      value = (32'h9e3779b9 * i) ^ 32'h80000000;
      signed_value = value;
      for (j=0; j<32; j=j+1) begin
        for (h=0; h<2; h=h+1) begin
          amount = j | (h == 1 ? 32'hffffffe0 : 0);
          expected_left = value << j;
          expected_logical = value >> j;
          expected_arithmetic = signed_value >>> j;
          #1;
          if (left !== expected_left || logical !== expected_logical || arithmetic !== expected_arithmetic)
            $fatal(1, "masked shift mismatch value=%h amount=%h", value, amount);
        end
      end
    end
    $display("PASS: 524288 masked 32-bit shift vectors, three results each");
    $finish;
  end
endmodule
