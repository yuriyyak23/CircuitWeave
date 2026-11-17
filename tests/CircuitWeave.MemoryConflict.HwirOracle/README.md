# Coarse memory conflict HWIR slice

This small source-bounded slice models only `BundleLegalityAnalyzer.HasCoarseMemoryConflict`. For two slots, the result is false if either slot is non-memory; for two memory slots it is true when either `MemoryBankIntent` is negative/unknown or both nonnegative bank intents are equal. It does not derive addresses/banks or model writes, arbitration, latency, pipeline state, or paired Store admission.

The runner pins the active model file SHA and Roslyn-parses the exact method body before compiling HWIR. Its testbench checks 196 vectors: four memory-flag combinations over signed-int representatives `{int.MinValue, -2, -1, 0, 1, 7, int.MaxValue}` for each bank intent. The optional publication creates a separate classifier-only Studio project with an addressable module, a source map, the captured 1,239-file Processor inventory, and the source file/method excerpt. That broader inventory remains explicitly `incomplete-unqualified`; all 1,239 captured files were SHA-checked against the current model worktree.

From the Producer root:

```powershell
$model='C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE'
$art=(Join-Path (Get-Location).Path 'artifacts\processor-20261114\memory-conflict-hwir-v1')
$out=Join-Path $art 'candidate-v2'
$proj='tests\CircuitWeave.MemoryConflict.HwirOracle\CircuitWeave.MemoryConflict.HwirOracle.csproj'
dotnet restore $proj -p:MemoryConflictArtifactsRoot=$art
dotnet build $proj --no-restore -p:MemoryConflictArtifactsRoot=$art -p:Configuration=Release
dotnet "$art\bin\net11.0\CircuitWeave.MemoryConflict.HwirOracle.dll" $model $out
$mlir='/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/memory-conflict-hwir-v1/candidate-v1/coarse-memory-conflict.mlir'
$rtl='/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/memory-conflict-hwir-v1/candidate-v1/coarse-memory-conflict.sv'
$circt='/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin/circt-opt'
wsl.exe -d Ubuntu --exec /bin/bash -c "$circt --export-verilog $mlir -o /dev/null > $rtl"
$suite='C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite'
$env:PATH="$suite\bin;$suite\lib;$env:PATH"
& "$suite\bin\iverilog.exe" -g2012 -s tb -o "$out\sim.vvp" "$out\coarse-memory-conflict.sv" "$out\coarse-memory-conflict.tb.sv"
& "$suite\bin\vvp.exe" "$out\sim.vvp" | Tee-Object "$out\simulation.log"
python tools\processor-traceability\VerifyCoarseMemoryConflictRtl.py --candidate $out --active-source "$model\CloseToHSL\Core\Legality\BundleLegalityAnalyzer.cs" --out "$out\independent-check.json"
$inventory='artifacts\processor-20261114\packet-owner-partial-grant-studio-v7\snapshots\c8e37675176a9556e3d5888546ec6344da93c374c757b30f8122efa8b313a176\source-inventory.json'
$captured='artifacts\processor-20261114\packet-owner-partial-grant-studio-v7\snapshots\c8e37675176a9556e3d5888546ec6344da93c374c757b30f8122efa8b313a176\captured-sources.json'
$studio=Join-Path (Get-Location).Path 'artifacts\processor-20261114\memory-conflict-classifier-studio-v4'
python tools\processor-traceability\VerifyCapturedSourceSnapshotBytes.py --inventory $inventory --captured-sources $captured --out (Join-Path $studio 'source-byte-check.json')
dotnet "$art\bin\net11.0\CircuitWeave.MemoryConflict.HwirOracle.dll" --publish $model $out $studio
```

Current result: Release build clean and Icarus reports `PASS vectors=196`; the independent checker confirms exact source bytes, classifier facts, vector truth table, and RTL receipt. The captured-source checker reports all 1,239 captured files byte-match the current model worktree; this does not qualify project closure, generated outputs, compiler options, or semantic completeness. The `StudioSnapshotPublisher` emits a stable `studio.project.json` with one module and captured source navigation; the current Studio consumer API check confirms module import, full inventory search, and method-to-source transition. The project remains StructuralOnly/CandidateOnly. This is a classifier model of the conservative gate, not a repair of its active runtime path.
