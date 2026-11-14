module scalar_immediate_dispatch_golden_tb;
  reg [31:0] opcode;
  reg [63:0] op1, op2, immediate, instructionPc, expected;
  wire [63:0] result;
  wire supported;
  integer fd, status, count, expected_count;
  reg [4095:0] path, waveform;
  scalar_word_dispatch_partial dut(.opcode(opcode), .op1(op1), .op2(op2), .immediate(immediate), .instructionPc(instructionPc), .result(result), .supported(supported));
  initial begin
    if ($value$plusargs("waveform=%s", waveform)) begin
      $dumpfile(waveform);
      $dumpvars(0, dut.opcode, dut.op1, dut.op2, dut.immediate, dut.instructionPc, dut.result, dut.supported);
    end
    if (!$value$plusargs("vectors=%s", path)) $fatal(1, "Missing source vectors");
    fd = $fopen(path, "r"); if (fd == 0) $fatal(1, "Cannot open vectors"); count = 0;
    while (!$feof(fd)) begin
      status = $fscanf(fd, "%h %h %h %h %h %h\n", opcode, op1, op2, immediate, instructionPc, expected);
      if (status == 6) begin
        #1; if (supported !== 1'b1 || result !== expected) $fatal(1, "Mismatch at %0d opcode %h", count, opcode);
        count = count + 1;
      end else if (status != -1) $fatal(1, "Malformed vectors");
    end
    $fclose(fd); if (!$value$plusargs("expected_count=%d", expected_count)) $fatal(1, "Missing count");
    if (count != expected_count) $fatal(1, "Unexpected vector count %0d", count);
    $display("PASS: %0d source-Compute vectors including independent immediate match RTL", count); $finish;
  end
endmodule
