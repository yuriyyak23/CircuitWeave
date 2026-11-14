`timescale 1ns/1ps
module csr_access_tb;
  reg [31:0] policy;
  reg [31:0] privilege;
  reg is_write;
  wire fault;
  wire [31:0] required_level;
  reg expected_fault;
  reg [31:0] expected_required;
  integer fd, scanned, count;

  csr_access_policy dut(.*);

  initial begin
    fd = $fopen("csr-access-vectors.txt", "r");
    if (fd == 0) $fatal(1, "vector file open failed");
    count = 0;
    while (!$feof(fd)) begin
      scanned = $fscanf(fd, "%h %h %h %h %h\n", policy, privilege, is_write, expected_fault, expected_required);
      if (scanned == 5) begin
        #1;
        if (fault !== expected_fault || required_level !== expected_required)
          $fatal(1, "vector %0d mismatch policy=%h privilege=%h write=%h", count, policy, privilege, is_write);
        count = count + 1;
      end else if (scanned != -1) begin
        $fatal(1, "malformed vector line: %0d fields", scanned);
      end
    end
    $fclose(fd);
    if (count != 105808) $fatal(1, "wrong vector count %0d", count);
    $display("PASS CsrAccess: %0d raw-enum expectation vectors", count);
    $finish;
  end
endmodule
