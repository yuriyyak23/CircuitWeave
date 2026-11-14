"""Compile the actual source sorting loop in isolation and audit its ordering.

This is a source-fragment diagnostic, not a whole scheduler or RTL test. The
model source is read-only; the generated harness and all build outputs live in
a new direct child of TEMP.
"""
import hashlib
import json
import subprocess
import sys
import tempfile
from pathlib import Path

if len(sys.argv) != 3:
    raise ValueError("expected absolute scheduler source and new TEMP output directory")
source, root = map(Path, sys.argv[1:])
if not source.is_absolute() or not root.is_absolute() or root.resolve().parent != Path(tempfile.gettempdir()).resolve() or root.exists():
    raise ValueError("source must be absolute and output a new direct child of TEMP")
data = source.read_bytes()
text = data.decode("utf-8-sig")
start_marker = "            if (BankPressureTieBreakEnabled && legalCount > 1)"
end_marker = "            // Phase 5: Snapshot original bundle"
if text.count(start_marker) != 1 or text.count(end_marker) != 1:
    raise ValueError("source sorting boundary changed")
fragment = text.split(start_marker, 1)[1].split(end_marker, 1)[0]
fragment = start_marker.strip() + fragment
if any(token not in fragment for token in ("legalPressure[j] < legalPressure[i]", "(legalVts[i], legalVts[j])", "BankPressureAvoidanceCount++")):
    raise ValueError("expected sorting operations missing")
root.mkdir()
(root / "Audit.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>', encoding="utf-8")
prefix = r'''using System.Text.Json;
int tested=0, unstable=0, wrong=0, swaps=0; object? first=null;
for(int count=0;count<=4;count++) for(int pattern=0;pattern<256;pattern++) for(int enabled=0;enabled<2;enabled++) {
    int[] legalVts=[0,1,2,3], legalPressure=Enumerable.Range(0,4).Select(i=>(pattern>>(i*2))&3).ToArray();
    int[] before=(int[])legalPressure.Clone(); int legalCount=count; bool BankPressureTieBreakEnabled=enabled!=0; int BankPressureAvoidanceCount=0;
'''
suffix = r'''
    tested++; swaps+=BankPressureAvoidanceCount;
    if(enabled==0 && !legalVts.SequenceEqual(new[]{0,1,2,3})) wrong++;
    if(enabled!=0) {
        for(int i=1;i<count;i++) if(legalPressure[i-1]>legalPressure[i]) wrong++;
        bool stable=true; for(int i=0;i<count;i++) for(int j=i+1;j<count;j++) if(before[legalVts[i]]==before[legalVts[j]] && legalVts[i]>legalVts[j]) stable=false;
        if(!stable){unstable++;first??=new{count,input=before,output=legalVts.Take(count).ToArray(),sortedPressure=legalPressure.Take(count).ToArray()};}
    }
}
Console.WriteLine(JsonSerializer.Serialize(new{tested,unstable,wrong,swaps,first}));
if(wrong!=0 || unstable==0) throw new Exception("Unexpected pressure ordering behavior");
'''
(root / "Program.cs").write_text(prefix + fragment + suffix, encoding="utf-8")
result = subprocess.run(["dotnet", "run", "--project", str(root / "Audit.csproj"), "--configuration", "Release", "--verbosity", "quiet"], capture_output=True, text=True, check=True)
observation = json.loads(result.stdout.strip().splitlines()[-1])
report = {"schema": "circuitweave.smt-pressure-order-audit/v1", "status": "source-fragment-only",
          "source": str(source), "sourceSha256": hashlib.sha256(data).hexdigest(),
          "fragmentSha256": hashlib.sha256(fragment.encode()).hexdigest(), "observation": observation,
          "scope": "Compiled exact sorting fragment with externally supplied valid count, VT order and pressure; does not exercise source nomination, pressure calculation, full scheduler or RTL."}
(root / "pressure-order-audit.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
print(json.dumps(observation))
