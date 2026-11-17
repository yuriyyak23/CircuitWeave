# Packet-owner canonical paired Store probe

This Producer-side probe attempts the active model's paired Store path. It fetches two SWs from source slots 0/1; both use x0 as their canonical base, immediates `0x4000` and `0x4040`, distinct data registers x2/x3, and independent sentinels. The current published physical geometry must be 8 banks × 64 bytes, mapping the target addresses to banks 0 and 1. Current active bytes reject the pair in decode legality (`MemoryConflictMask=0x2`, `HardReject:MemoryBank`), so the probe is expected to fail its paired-admission assertion after saving `.observations.json`.

The probe explicitly binds one `MainMemoryArea` through `MemorySubsystem.CreateForMainMemory`, static `Processor.Memory`, and `CpuCorePlatformContext.WithMemorySubsystem`. This satisfies the active identity guard; `CreateFixed` alone is insufficient for paired Store selection. It records canonical plans, both source-slot masks, physical executable mask, attempt identities, geometry and final bytes. It does not force a second grant failure, so paired all-or-none rejection behavior still requires a separate directed case.

From the Producer root, using the v241 telemetry shadow build:

```powershell
$model='C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE'
$telemetry=(Resolve-Path 'artifacts\processor-20261114\packet-owner-telemetry-v5').Path
$runId=[guid]::NewGuid().ToString('N')
$out=Join-Path (Get-Location).Path ("artifacts\processor-20261114\packet-owner-paired-store-repro-$runId")
dotnet restore tests\CircuitWeave.PacketOwner.PairedStoreOracle\CircuitWeave.PacketOwner.PairedStoreOracle.csproj `
  -p:PacketOwnerIsolatedModelDirectory="$telemetry\ise\ise-bin" -p:PacketOwnerPairedStoreArtifactsRoot=$out
dotnet build tests\CircuitWeave.PacketOwner.PairedStoreOracle\CircuitWeave.PacketOwner.PairedStoreOracle.csproj --no-restore `
  -p:PacketOwnerIsolatedModelDirectory="$telemetry\ise\ise-bin" -p:PacketOwnerPairedStoreArtifactsRoot=$out -p:Configuration=Release
$env:HYBRIDCPU_ISE_SOURCE_ROOT=$model
$receipt=Join-Path $out 'paired-store.json'
dotnet "$out\bin\net11.0\HybridCPU_ISE.Tests.dll" $receipt
```

The current failure is a gate diagnostic, not a paired-Store pass. Independently check it with:

```powershell
python tools\processor-traceability\VerifyPairedStoreHazardDiagnostic.py `
  --observations "$out\paired-store.json.observations.json" `
  --model-root $model `
  --model-assembly "$telemetry\ise\ise-bin\HybridCPU_ISE.dll" `
  --out "$out\independent-check.json"
```

After decode legality supports proven distinct-bank memory intent, rerun this probe and add directed all-or-none failure/retry, memory timing, paired RTL, and whole-CPU checks.
