// SPDX-License-Identifier: GPL-3.0-only
module top(input wire a, input wire b, output wire y);
  assign y = a & b; // intentional semantic mutation
endmodule
