// SPDX-License-Identifier: MIT
module cw_ext05_harness(input wire [7:0] a, b);
    wire [7:0] y;
    add8 dut(.a(a), .b(b), .y(y));
    always @* begin
        assert(y == a + b);
    end
endmodule
