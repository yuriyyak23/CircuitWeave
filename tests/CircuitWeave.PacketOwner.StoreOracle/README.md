# Packet-owner canonical singleton Store probe

This Producer-side runner uses the existing test friend assembly identity and the telemetry-only shadow model in `artifacts/processor-20261114/packet-owner-telemetry-v5/ise/ise-bin`. It fetches and decodes a real singleton `SW` bundle, then records packet-owner masks/attempt and observes committed bytes in the model's MainMemoryArea. It does not synthesize the canonical bundle contract itself.

The store is encoded as `SW imm=4, rd=NoArchReg, rs1=x1, rs2=x2`; `x1=0x8000`, `x2=0x12345678`, and target `0x8004` starts with sentinel `0xA5A5A5A5`. The instruction uses one occupied VLIW source slot and annotations for all eight VTs/slots.

From the Producer root:

```powershell
$model='C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE'
$root=(Resolve-Path 'artifacts\processor-20261114\packet-owner-telemetry-v5').Path
$runId=[guid]::NewGuid().ToString('N')
$out=Join-Path (Get-Location).Path ("artifacts\processor-20261114\packet-owner-store-repro-$runId")
dotnet restore tests\CircuitWeave.PacketOwner.StoreOracle\CircuitWeave.PacketOwner.StoreOracle.csproj `
  -p:PacketOwnerIsolatedModelDirectory="$root\ise\ise-bin" -p:PacketOwnerStoreArtifactsRoot=$out
dotnet build tests\CircuitWeave.PacketOwner.StoreOracle\CircuitWeave.PacketOwner.StoreOracle.csproj --no-restore `
  -p:PacketOwnerIsolatedModelDirectory="$root\ise\ise-bin" -p:PacketOwnerStoreArtifactsRoot=$out -p:Configuration=Release
$env:HYBRIDCPU_ISE_SOURCE_ROOT=$model
$receipt=Join-Path $out 'singleton-store.json'
dotnet "$out\bin\net11.0\HybridCPU_ISE.Tests.dll" $receipt
python tools\processor-traceability\VerifyPacketOwnerStoreEvidence.py $receipt `
  --source-root $model `
  --capture-receipt artifacts\processor-20261114\packet-owner-hwir-candidate-v1\candidate-v8\local-mask-capture-receipt.json `
  --runtime-run-summary artifacts\processor-20261114\packet-owner-hwir-candidate-v1\candidate-v8\runtime-run-summary.json `
  --output (Join-Path $out 'independent-check.json')
```

A PASS proves only this software singleton Store path. Paired stores, physical timing, memory-port cycle arbitration, replay/trap, scheduler RTL and Golden parity remain separate requirements.
