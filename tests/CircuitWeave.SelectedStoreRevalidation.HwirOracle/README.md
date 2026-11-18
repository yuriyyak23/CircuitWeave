# Selected-layout Store revalidation candidate

This oracle projects the active `RequireCurrentSelectedStoreLayout` guard and `CpuPhysicalRangeLayout.MatchesTranslation` comparison. It checks current translation success, captured/current generation, exact ordered segment tuples, layout constructor invariants, and per-captured-segment range/domain authorization. It does not model backing-store publication, attempt-ticket terminalization, physical RAM timing, reset, or clocking. The pinned Golden commit has no selected-layout Store path, so this is active-only.

Run from the Producer root with the current dirty model tree and a new artifact directory:

```powershell
$model = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE'
$candidate = Join-Path (Get-Location) 'artifacts\processor-20261114\selected-store-revalidation-hwir-v1\candidate-new'
dotnet build tests\CircuitWeave.SelectedStoreRevalidation.HwirOracle\CircuitWeave.SelectedStoreRevalidation.HwirOracle.csproj -c Release -p:UseSharedCompilation=false
dotnet run --project tests\CircuitWeave.SelectedStoreRevalidation.HwirOracle\CircuitWeave.SelectedStoreRevalidation.HwirOracle.csproj -c Release -- $model $candidate

$circt = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin\circt-opt.exe'
$oss = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite'
& $circt (Join-Path $candidate 'selected-store-revalidation.mlir') --lower-comb --export-verilog -o NUL | Set-Content -Encoding ascii (Join-Path $candidate 'selected-store-revalidation.sv')
$env:PATH = (Join-Path $oss 'bin') + ';' + (Join-Path $oss 'lib') + ';' + $env:PATH
& (Join-Path $oss 'bin\iverilog.exe') -g2012 -s tb -o (Join-Path $candidate 'simulation.vvp') (Join-Path $candidate 'selected-store-revalidation.sv') (Join-Path $candidate 'selected-store-revalidation.tb.sv')
& (Join-Path $oss 'bin\vvp.exe') (Join-Path $candidate 'simulation.vvp') | Tee-Object -FilePath (Join-Path $candidate 'simulation.log')

python tools\processor-traceability\VerifySelectedStoreRevalidationCandidate.py `
  --candidate $candidate --model-project $model --firtool $circt `
  --iverilog (Join-Path $oss 'bin\iverilog.exe') --vvp (Join-Path $oss 'bin\vvp.exe') `
  --output (Join-Path $candidate 'independent-check.json')
```

The independent checker recomputes the truth table from segment tuples and constructor rules, verifies captured bytes against current dirty source hashes, regenerates the testbench from its own oracle, re-runs firtool and Icarus, requires the source-hash-drift rejection receipt, and proves an inverted-allow RTL mutant is caught. The checked suite contains 140 cases: all segment counts 1–8, each slot's offset/address/length mutation and domain denial, translation failure, generation/address/count/order remaps, supported access sizes, max-address boundaries, malformed captured/current zero/gapped/overrun/incomplete layouts, count bounds, unsupported sizes, and 32 seeded valid/remap pairs.
