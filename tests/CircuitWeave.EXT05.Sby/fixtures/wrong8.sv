// SPDX-License-Identifier: MIT
// Injected RTL mutation; should yield a SAT counterexample under assert_add8.sv.
module add8(input wire [7:0] a, b, output wire [7:0] y);
    assign y = a - b;
endmodule
