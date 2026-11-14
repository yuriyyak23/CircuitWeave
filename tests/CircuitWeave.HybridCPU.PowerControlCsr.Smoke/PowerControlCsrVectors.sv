`timescale 1ns/1ps
module power_control_csr_tb;
  reg [31:0] state;
  reg [63:0] raw_value;
  wire [31:0] decoded_power_state;
  wire [63:0] encoded_state;
  wire performance;
  wire [31:0] performance_level;
  wire [15:0] target_csr;
  reg [31:0] expected_decoded;
  reg [63:0] expected_encoded;
  reg expected_performance;
  reg [31:0] expected_level;
  reg [15:0] expected_csr;
  integer vectors_fd;
  integer scanned;
  integer count;

  power_control_csr dut(.*);

  initial begin
    vectors_fd = $fopen("power-control-csr-vectors.txt", "r");
    if (vectors_fd == 0) $fatal(1, "vector file open failed");
    count = 0;
    while (!$feof(vectors_fd)) begin
      scanned = $fscanf(vectors_fd, "%h %h %h %h %h %h %h\n",
        state, raw_value, expected_performance, expected_csr,
        expected_encoded, expected_decoded, expected_level);
      if (scanned == 7) begin
        #1;
        if (performance !== expected_performance || target_csr !== expected_csr ||
            encoded_state !== expected_encoded || decoded_power_state !== expected_decoded ||
            performance_level !== expected_level)
          $fatal(1, "vector %0d mismatch state=%h raw=%h", count, state, raw_value);
        count = count + 1;
      end else if (scanned != -1) begin
        $fatal(1, "malformed vector line: %0d fields", scanned);
      end
    end
    $fclose(vectors_fd);
    if (count != 315559) $fatal(1, "wrong vector count %0d", count);
    $display("PASS PowerControlCsr: %0d pinned-source expectation vectors", count);
    $finish;
  end
endmodule
