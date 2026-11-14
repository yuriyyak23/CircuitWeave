module scalar_addw_golden_vectors;
  reg [63:0] op1, op2, expected;
  wire [63:0] result;
  integer fd, count, status;
  reg [4095:0] vector_path;
  reg [4095:0] waveform_path;
  scalar_addw dut(.op1(op1), .op2(op2), .result(result));
  initial begin
    if ($value$plusargs("waveform=%s", waveform_path)) begin
      $dumpfile(waveform_path);
      $dumpvars(0, scalar_addw_golden_vectors);
    end
    if (!$value$plusargs("vectors=%s", vector_path)) $fatal(1, "Missing vector file");
    fd = $fopen(vector_path, "r");
    if (fd == 0) $fatal(1, "Cannot open vector file");
    count = 0;
    while (!$feof(fd)) begin
      status = $fscanf(fd, "%h %h %h\n", op1, op2, expected);
      if (status == 3) begin
        #1;
        if (result !== expected) $fatal(1, "Mismatch at vector %0d: %h %h => %h != %h", count, op1, op2, result, expected);
        count = count + 1;
      end else if (status != -1) $fatal(1, "Malformed vector file");
    end
    $fclose(fd);
    if (count != 8292) $fatal(1, "Unexpected vector count %0d", count);
    $display("PASS: %0d Golden C# vectors match candidate RTL", count);
    $finish;
  end
endmodule
