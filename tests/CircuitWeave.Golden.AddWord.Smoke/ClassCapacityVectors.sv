module class_capacity_vectors_tb;
 reg [7:0] slot_class,total0,occupied0,total1,occupied1,total2,occupied2,total3,occupied3,total4,occupied4,total5,occupied5;
 reg expected;wire free;integer fd,items,count;reg [4095:0] path,waveform;
 class_capacity_projection dut(.*);
 initial begin
  if(!$value$plusargs("vectors=%s",path))$fatal(1,"missing vectors");
  if($value$plusargs("waveform=%s",waveform))begin $dumpfile(waveform);$dumpvars(0,class_capacity_vectors_tb);end
  fd=$fopen(path,"r");if(!fd)$fatal(1,"cannot open vectors");count=0;
  while(!$feof(fd))begin
   items=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h %h %h\n",slot_class,total0,occupied0,total1,occupied1,total2,occupied2,total3,occupied3,total4,occupied4,total5,occupied5,expected);
   if(items!=14)$fatal(1,"invalid vector");#1;if(free!==expected)$fatal(1,"capacity mismatch case %0d class %h",count,slot_class);count=count+1;
  end
  if(count!=20000)$fatal(1,"unexpected count");$display("PASS: %0d compiled-model class-capacity cases",count);$finish;
 end
endmodule
