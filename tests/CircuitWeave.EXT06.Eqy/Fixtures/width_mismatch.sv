// SPDX-License-Identifier: GPL-3.0-only
module top(input wire a, input wire b, output wire [1:0] y);
  assign y = {a,b};
endmodule
