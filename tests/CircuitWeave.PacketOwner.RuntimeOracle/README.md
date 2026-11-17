# Packet-owner runtime oracle

This Producer-side executable mirrors the active model packet-owner xUnit schedule without referencing the broken `HybridCPU_Compiler.csproj` graph. It references an isolated `HybridCPU_ISE.dll` built from the dirty active ISE working tree and uses the existing friend assembly identity `HybridCPU_ISE.Tests` to observe internal packet-owner and retire hooks.

The current capture has 960 scenarios: all three `ShadowFrontendMode` values, four VTs, widths 2/4, primed/unprimed, source invalidation/no invalidation, coarse conflict/no coarse conflict, and ADD/SUB/AND/OR/XOR. The observations record software `ExecutePipelineCycle` steps, issue packet masks and lanes, packet-owner decision masks, attempt identity/current state, and ordered retire writes.

Reproduce from the Producer root. The commands below make a fresh Producer artifact directory and a fresh TEMP observation file:

```powershell
$runId = [guid]::NewGuid().ToString('N')
$root = Join-Path (Resolve-Path 'artifacts\processor-20261114').Path ("packet-owner-repro-" + $runId)
dotnet build 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\HybridCPU_ISE.csproj' `
  --artifacts-path $root `
  -p:ArtifactsPath=$root `
  -p:HybridCpuTestArtifactsRoot="$root\ise" `
  -p:ShadowFrontendArtifactsRoot="$root\shadow" `
  -p:Configuration=Debug `
  -p:DefineTestSupport=true -m:1

$runnerRoot = Join-Path $root 'runtime-harness'
dotnet build tests\CircuitWeave.PacketOwner.RuntimeOracle\CircuitWeave.PacketOwner.RuntimeOracle.csproj `
  --no-restore `
  -p:PacketOwnerIsolatedModelDirectory="$root\ise\ise-bin" `
  -p:PacketOwnerRuntimeArtifactsRoot=$runnerRoot `
  -p:Configuration=Debug

$env:HYBRIDCPU_ISE_SOURCE_ROOT='C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE'
$observations = Join-Path $env:TEMP ("cw-packet-owner-runtime-" + $runId + '.jsonl')
dotnet "$runnerRoot\bin\net11.0\HybridCPU_ISE.Tests.dll" $observations

python tools\processor-traceability\VerifyPacketOwnerRuntimeTrace.py `
  --observations $observations `
  --source-root $env:HYBRIDCPU_ISE_SOURCE_ROOT `
  --model-assembly "$root\ise\ise-bin\HybridCPU_ISE.dll" `
  --runner-assembly "$runnerRoot\bin\net11.0\HybridCPU_ISE.Tests.dll" `
  --receipt (Join-Path $root 'independent-check.json')
```

This is software runtime evidence. `ExecutePipelineCycle` is not a physical clock, reset, or external stall interface; the oracle does not compare RTL or the pinned Golden behavior. `CPU_Core.PacketOwnerIssue.cs` and `MicroOpScheduler.PacketOwner.cs` are absent from pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`.
