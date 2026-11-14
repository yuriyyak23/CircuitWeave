module scheduler_source_vector_tb;
 reg bundle_present; reg [31:0] bundle_count; reg [63:0] counter, expected; wire [63:0] next_counter;
 integer fd, status, count; reg [4095:0] path, waveform;
 scheduler_counter_call_prefix dut(.bundle_present(bundle_present), .bundle_count(bundle_count), .counter(counter), .next_counter(next_counter));
 initial begin
   if ($value$plusargs("waveform=%s", waveform)) begin
     $dumpfile(waveform); $dumpvars(0, dut.bundle_present, dut.bundle_count, dut.counter, dut.next_counter);
   end
   if (!$value$plusargs("vectors=%s", path)) $fatal(1,"Missing vectors");
   fd=$fopen(path,"r"); if(fd==0) $fatal(1,"Cannot open vectors"); count=0;
   while (!$feof(fd)) begin
     status=$fscanf(fd,"%h %h %h %h\n",bundle_present,bundle_count,counter,expected);
     if(status==4) begin #1; if(next_counter !== expected) $fatal(1,"Mismatch case=%0d",count); count=count+1; end
     else if(status != -1) $fatal(1,"Malformed vectors");
   end
   if(count != 32768) $fatal(1,"Wrong count %0d",count);
   $display("PASS: %0d captured C# prefix vectors match RTL",count); $finish;
 end
endmodule
