# Single-lane scalar-store admission candidate

This candidate projects only `MemoryCycleController.TryAcceptScalarStore` admission for the single-lane scalar-store class. The source-bound inputs are size, available data length, and the current outstanding single-lane store count. Outputs are mutually exclusive Accepted, Backpressured, or Rejected status flags; request-ID-valid is equivalent to Accepted. It does not project request-ID allocation, queue contents, cancellation state, store completion/effects, or physical memory timing.

The bridge rejects any active controller bytes other than SHA-256 `6d7a0d7b72f2594701dd49bedb6a5a6d0eb500ea19091d1024c1d98cb556d551`. Active software admission observations were run against both the dirty model worktree and raw blobs materialized from Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`.

From the Producer root, use a new artifact directory for each run:

```powershell
$bridgeTests = 'C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge\Tests\TrapCarrier'
$runtime = Join-Path (Get-Location) 'artifacts\processor-20261114\memory-controller-active-golden-new'
& (Join-Path $bridgeTests 'Run-MemoryCycleController-ActiveGolden.ps1') -GoldenGitDir "$env:TEMP\cw-golden-6946ccab-20261114" -ArtifactRoot $runtime

$model = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE'
$candidate = Join-Path (Get-Location) 'artifacts\processor-20261114\memory-store-admission-hwir-v1\candidate-new'
dotnet run --project tests/CircuitWeave.MemoryStoreAdmission.HwirOracle/CircuitWeave.MemoryStoreAdmission.HwirOracle.csproj --configuration Release -- $model $candidate

$circt = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin\circt-opt.exe'
$oss = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite'
& $circt (Join-Path $candidate 'single-lane-store-admission.mlir') --lower-comb --export-verilog -o NUL | Set-Content -Encoding ascii (Join-Path $candidate 'single-lane-store-admission.sv')
$env:PATH = (Join-Path $oss 'bin') + ';' + (Join-Path $oss 'lib') + ';' + $env:PATH
& (Join-Path $oss 'bin\iverilog.exe') -g2012 -s tb -o (Join-Path $candidate 'simulation.vvp') (Join-Path $candidate 'single-lane-store-admission.sv') (Join-Path $candidate 'single-lane-store-admission.tb.sv')
& (Join-Path $oss 'bin\vvp.exe') (Join-Path $candidate 'simulation.vvp') | Tee-Object -FilePath (Join-Path $candidate 'simulation.log')

python tools/processor-traceability/VerifySingleLaneStoreAdmissionCandidate.py --candidate $candidate --runtime-receipt artifacts/processor-20261114/memory-controller-active-golden-v5/comparison.json --current-source (Join-Path $model 'CloseToHSL\Memory\Timing\MemoryCycleController.cs') --golden-git-dir "$env:TEMP\cw-golden-6946ccab-20261114" --output (Join-Path $candidate 'independent-check.json')

$publication = Join-Path (Get-Location) 'artifacts\processor-20261114\single-lane-store-admission-studio-new'
dotnet run --project tests/CircuitWeave.MemoryStoreAdmission.HwirOracle/CircuitWeave.MemoryStoreAdmission.HwirOracle.csproj --configuration Release -- --publish $model $candidate $publication

$consumerOut = Join-Path (Get-Location) 'artifacts\processor-20261114\single-lane-store-admission-studio-consumer-new'
& tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main' -Manifest @((Join-Path $publication 'studio.project.json')) -OutputDirectory $consumerOut
```

The current checked run is in `artifacts/processor-20261114/memory-store-admission-hwir-v1/candidate-v2`, active/Golden runtime v5, and Studio publication v2. The current consumer source API verifies hierarchy pagination, source-symbol search, the mapped `TryAcceptScalarStore` captured-source excerpt, and missing/stale/digest-matched-invalid input refusal. This is not an interactive GUI check or an independent hardware verification of a RAM/write path.
