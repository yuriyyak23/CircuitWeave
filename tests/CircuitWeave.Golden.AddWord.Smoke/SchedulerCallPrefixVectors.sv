module scheduler_call_prefix_tb;
 reg bundle_present;
 reg [31:0] bundle_count;
 reg [63:0] counter, expected;
 wire [63:0] next_counter;
 integer present, n, k, seed;
 scheduler_counter_call_prefix dut(.bundle_present(bundle_present), .bundle_count(bundle_count), .counter(counter), .next_counter(next_counter));
 initial begin
   seed = 32'h5319;
   for (present=0;present<2;present=present+1)
     for (n=0;n<16;n=n+1)
       for (k=0;k<1024;k=k+1) begin
         bundle_present=present; bundle_count=n;
         case(k)
           0: counter=0;
           1: counter=64'hffffffffffffffff;
           2: counter=64'hfffffffffffffffe;
           3: counter=64'h8000000000000000;
           default: counter={$random(seed),$random(seed)};
         endcase
         expected=(present && n==8) ? counter+64'd1 : counter;
         #1; if(next_counter !== expected) $fatal(1,"Mismatch present=%d count=%d counter=%h",present,n,counter);
       end
   $display("PASS: 32768 combinational call-prefix cases"); $finish;
 end
endmodule
