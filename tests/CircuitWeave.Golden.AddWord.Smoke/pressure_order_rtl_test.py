"""Generate a C# source-fragment oracle and SV test for pressure ordering."""
import json
import subprocess
import sys
import tempfile
from pathlib import Path

source, target = map(Path, sys.argv[1:])
if not source.is_absolute() or not target.is_absolute() or target.resolve().parent != Path(tempfile.gettempdir()).resolve() or target.exists():
    raise ValueError("expected absolute source and new TEMP child directory")
text = source.read_text(encoding="utf-8-sig")
start = "            if (BankPressureTieBreakEnabled && legalCount > 1)"
end = "            // Phase 5: Snapshot original bundle"
if text.count(start) != 1 or text.count(end) != 1: raise ValueError("source fragment boundary changed")
fragment = start.strip() + text.split(start, 1)[1].split(end, 1)[0]
target.mkdir()
(target / "Oracle.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>', encoding="utf-8")
program = r'''using System.Globalization;
using var output=new StreamWriter(args[0]); int[] values=[0,1,2,31,32]; int cases=0;
for(int count=0;count<=4;count++)for(int enabled=0;enabled<2;enabled++)for(int pattern=0;pattern<625;pattern++) {
 int[] legalVts=[0,1,2,3], legalPressure=new int[4];int n=pattern;for(int k=0;k<4;k++){legalPressure[k]=values[n%5];n/=5;}
 var initial=(int[])legalPressure.Clone();int legalCount=count,BankPressureAvoidanceCount=0;bool BankPressureTieBreakEnabled=enabled!=0;
'''+fragment+r'''
 output.WriteLine(string.Join(" ",new[]{count,enabled}.Concat(initial).Concat(legalVts).Concat(legalPressure).Append(BankPressureAvoidanceCount).Select(x=>x.ToString("x",CultureInfo.InvariantCulture))));cases++;
} Console.WriteLine(cases);
'''
(target / "Program.cs").write_text(program, encoding="utf-8")
vectors = target / "vectors.txt"
result = subprocess.run(["dotnet", "run", "--project", str(target / "Oracle.csproj"), "-c", "Release", "-v", "quiet", "--", str(vectors)], capture_output=True, text=True, check=True)
if result.stdout.strip().splitlines()[-1] != "6250": raise ValueError("oracle case count differs")
tb = r'''module tb;
reg enabled; reg [2:0] count; reg [2:0] id0=0,id1=1,id2=2,id3=3; reg [5:0] pressure0,pressure1,pressure2,pressure3;
wire valid;wire [2:0] swap_count,ordered_id0,ordered_id1,ordered_id2,ordered_id3;wire [5:0] ordered_pressure0,ordered_pressure1,ordered_pressure2,ordered_pressure3;
smt_pressure_order_projection dut(.*);
integer fd,n,i;reg [2:0] ei0,ei1,ei2,ei3,es;reg [5:0] ep0,ep1,ep2,ep3;
initial begin
fd=$fopen("VECTOR_PATH","r");if(!fd)$fatal(1,"vectors missing");
for(i=0;i<6250;i=i+1)begin
n=$fscanf(fd,"%h %h %h %h %h %h %h %h %h %h %h %h %h %h %h",count,enabled,pressure0,pressure1,pressure2,pressure3,ei0,ei1,ei2,ei3,ep0,ep1,ep2,ep3,es);
if(n!=15)$fatal(1,"truncated vector %0d",i);#1;
if(valid!==1 || {ordered_id0,ordered_id1,ordered_id2,ordered_id3}!={ei0,ei1,ei2,ei3} || {ordered_pressure0,ordered_pressure1,ordered_pressure2,ordered_pressure3}!={ep0,ep1,ep2,ep3} || swap_count!==es)$fatal(1,"mismatch %0d",i);
end
count=5;#1;if(valid!==0)$fatal(1,"count bound missing");count=4;pressure0=33;#1;if(valid!==0)$fatal(1,"pressure bound missing");
$display("PASS: 6250 source-fragment comparisons and invalid bounds");$finish;end endmodule
'''.replace("VECTOR_PATH", vectors.as_posix())
(target / "tb.sv").write_text(tb, encoding="utf-8")
print(json.dumps({"cases":6250,"vectors":str(vectors),"testbench":str(target / "tb.sv")}))
