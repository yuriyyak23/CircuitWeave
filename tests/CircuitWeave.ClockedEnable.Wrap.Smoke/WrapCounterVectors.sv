module wrap_counter_tb;
  reg step_clk = 0;
  reg advance = 0;
  wire [63:0] count_out;
  integer fd, status, count;
  reg [4095:0] vectors;
  reg [63:0] expected_before, expected_after;
  reg expected_advance;

  source_event_counter dut(.step_clk(step_clk), .advance(advance), .count_out(count_out));

  task automatic tick_and_check(input bit next_advance, input logic [63:0] before_value,
      input logic [63:0] after_value, input integer index);
    begin
      advance = next_advance;
      #1;
      if (count_out !== before_value)
        $fatal(1, "counter cycle %0d pre-edge: advance=%b expected=%016h actual=%016h",
            index, next_advance, before_value, count_out);
      step_clk = 1;
      #1;
      if (count_out !== after_value)
        $fatal(1, "counter cycle %0d post-edge: advance=%b expected=%016h actual=%016h",
            index, next_advance, after_value, count_out);
      step_clk = 0;
      #1;
    end
  endtask

  initial begin
    if (!$value$plusargs("vectors=%s", vectors)) $fatal(1, "missing vectors");
    #1;
    if (count_out !== 64'hffffffffffffffff)
      $fatal(1, "initial count expected=ffffffffffffffff actual=%016h", count_out);
    fd = $fopen(vectors, "r");
    if (fd == 0) $fatal(1, "cannot open vectors");
    count = 0;
    while (!$feof(fd)) begin
      status = $fscanf(fd, "%d %h %h\n", expected_advance, expected_before, expected_after);
      if (status == 3) begin
        tick_and_check(expected_advance, expected_before, expected_after, count);
        count = count + 1;
      end else if (status != -1) $fatal(1, "malformed vector record");
    end
    $fclose(fd);
    if (count != 516) $fatal(1, "unexpected vector count: %0d", count);
    $display("PASS: resetless initial max, pre-edge S[t], enabled modulo wrap, disabled hold; %0d transition vectors", count);
    $finish;
  end
endmodule
