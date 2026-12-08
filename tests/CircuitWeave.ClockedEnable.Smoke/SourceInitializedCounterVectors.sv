module source_initialized_counter_tb;
  reg step_clk = 0;
  reg advance = 0;
  wire [63:0] count_out;
  integer fd, status, count;
  reg [4095:0] vectors;
  reg [63:0] expected;

  source_event_counter dut(.step_clk(step_clk), .advance(advance), .count_out(count_out));

  task automatic tick_and_check(input bit next_advance, input logic [63:0] next_expected, input integer index);
    begin
      advance = next_advance;
      #1; step_clk = 1; #1;
      if (count_out !== next_expected)
        $fatal(1, "counter cycle %0d: advance=%b expected=%016h actual=%016h", index, next_advance, next_expected, count_out);
      step_clk = 0; #1;
    end
  endtask

  initial begin
    if (!$value$plusargs("vectors=%s", vectors)) $fatal(1, "missing counter vectors");
    #1;
    if (count_out !== 64'h0) $fatal(1, "initial count expected=0000000000000000 actual=%016h", count_out);

    fd = $fopen(vectors, "r"); if (fd == 0) $fatal(1, "cannot open counter vectors"); count = 0;
    while (!$feof(fd)) begin
      status = $fscanf(fd, "%d %h\n", advance, expected);
      if (status == 2) begin
        // tick_and_check drives advance before the sampled edge.
        tick_and_check(advance, expected, count);
        count = count + 1;
      end else if (status != -1) $fatal(1, "malformed counter vectors");
    end
    $fclose(fd);
    if (count != 6) $fatal(1, "unexpected counter reference vector count: %0d", count);

    // Force only the internal state at a boundary so the 64-bit wrap can be checked
    // without an infeasible 2^64-cycle walk; all transitions remain in emitted RTL.
    advance = 0; force dut.count_q = 64'hfffffffffffffffe; #1;
    if (count_out !== 64'hfffffffffffffffe) $fatal(1, "boundary setup failed");
    release dut.count_q;
    tick_and_check(1, 64'hffffffffffffffff, count);
    tick_and_check(1, 64'h0000000000000000, count + 1);
    tick_and_check(0, 64'h0000000000000000, count + 2);

    $display("PASS: initialized counter initial/hold/advance/64-bit-wrap checks; %0d vectors plus 3 boundary edges", count);
    $finish;
  end
endmodule
