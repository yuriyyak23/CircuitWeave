// SPDX-License-Identifier: GPL-3.0-only
module top(input wire a, input wire b, input wire clk, input wire rst, output reg y);
  always @(posedge clk or posedge rst)
    if (rst) y <= 1'b0; else y <= a ^ b;
endmodule
