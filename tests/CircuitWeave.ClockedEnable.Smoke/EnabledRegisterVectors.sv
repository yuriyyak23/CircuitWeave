module enabled_register_tb;
  reg clk = 0, rst, en;
  reg [7:0] din, expected;
  wire [7:0] qout;
  integer fd, status, count;
  reg [4095:0] vectors;
  enabled_register dut(.clk(clk), .rst(rst), .en(en), .din(din), .qout(qout));
  initial begin
    if (!$value$plusargs("vectors=%s", vectors)) $fatal(1, "missing vectors");
    fd = $fopen(vectors, "r"); if (fd == 0) $fatal(1, "cannot open vectors"); count = 0;
    while (!$feof(fd)) begin
      status = $fscanf(fd, "%d %d %h %h\n", rst, en, din, expected);
      if (status == 4) begin
        #1; clk = 1; #1;
        if (qout !== expected) $fatal(1, "cycle %0d: rst=%b en=%b expected=%h actual=%h", count, rst, en, expected, qout);
        clk = 0; count = count + 1;
      end else if (status != -1) $fatal(1, "malformed vectors");
    end
    if (count != 8197) $fatal(1, "unexpected cycle count");
    $display("PASS: 8197 independent enabled-register cycles"); $finish;
  end
endmodule
