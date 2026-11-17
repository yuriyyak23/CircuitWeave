param(
    [switch]$IncludeScoreboard,
    [switch]$IncludeCollection,
    [switch]$IncludeRanking,
    [switch]$IncludeFairness,
    [switch]$IncludeNomination,
    [switch]$IncludeRepeat,
    [string]$InventoryManifest,
    [string]$InventoryDirectory,
    [switch]$StructuralOnly,
    [string]$ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
    [string]$CirctBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin',
    [string]$OssSuite = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite'
)
$ErrorActionPreference = 'Stop'
$run = Join-Path ([System.IO.Path]::GetTempPath()) ('cw-ordered-admission-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$scheduling = Join-Path $ModelRoot 'CloseToHSL\Core\Pipeline\Scheduling'
$sources = @(
    'Smt\MicroOpScheduler.SMT.cs', 'Admission\MicroOpScheduler.Admission.cs', 'MicroOpScheduler.cs',
    'SlotLegality\SlotClassDefinitions.cs', 'SlotLegality\SlotClassCapacity.cs', 'LaneId.cs',
    'LaneChoice\DeterministicLaneChooser.cs'
) | ForEach-Object { Join-Path $scheduling $_ }
$mlir = Join-Path $run 'ordered.mlir'
$publication = Join-Path $run 'publication'
$mode = if ($IncludeRepeat) { '--nomination-repeat-mlir' } elseif ($IncludeNomination) { '--nomination-admission-mlir' } elseif ($IncludeFairness) { '--fairness-admission-mlir' } elseif ($IncludeRanking) { '--ranked-admission-mlir' } elseif ($IncludeCollection) { '--collected-admission-mlir' } elseif ($IncludeScoreboard) { '--scored-admission-mlir' } else { '--ordered-admission-mlir' }
$test = if ($IncludeRepeat) { 'repeat_admission_wiring_test.py' } elseif ($IncludeNomination) { 'nomination_admission_wiring_test.py' } elseif ($IncludeFairness) { 'fairness_admission_wiring_test.py' } elseif ($IncludeRanking) { 'ranked_admission_wiring_test.py' } elseif ($IncludeCollection) { 'collected_admission_wiring_test.py' } elseif ($IncludeScoreboard) { 'scored_admission_wiring_test.py' } else { 'ordered_admission_wiring_test.py' }
$inventoryArgs = @()
if ($StructuralOnly -and ($InventoryManifest -or $InventoryDirectory)) { throw 'StructuralOnly cannot be combined with inventory inputs.' }
if ($InventoryManifest -and $InventoryDirectory) { throw 'Specify either InventoryManifest or InventoryDirectory.' }
if (-not $StructuralOnly) {
    if ($InventoryManifest) { $inventoryInput = [System.IO.Path]::GetFullPath($InventoryManifest) }
    elseif ($InventoryDirectory) { $inventoryInput = [System.IO.Path]::GetFullPath($InventoryDirectory) }
    else { $desktop = Split-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) -Parent; $inventoryInput = Join-Path $desktop 'CircuitWeave-Studio-main\eng' }
    if (-not (Test-Path -LiteralPath $inventoryInput)) { throw "Inventory input missing: $inventoryInput" }
    $inventoryArgs = @($run, $inventoryInput)
}
dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') -- $mode @sources $mlir $publication @inventoryArgs
if ($LASTEXITCODE -ne 0) { throw 'Candidate generation failed.' }
if ($IncludeRepeat -or $IncludeNomination) { python (Join-Path $PSScriptRoot $test) $mlir (Join-Path $run 'tb.sv')
} elseif ($IncludeFairness) {
    $vectors = Join-Path $run 'fairness-vectors.txt'
    dotnet run --no-build --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') -- --fairness-update-vectors $sources[1] $sources[2] $vectors
    if ($LASTEXITCODE -ne 0) { throw 'Captured source fairness observations failed.' }
    python (Join-Path $PSScriptRoot $test) $mlir $vectors (Join-Path $run 'tb.sv')
} elseif ($IncludeRanking) {
    $vectors = Join-Path $run 'ranking-vectors.txt'
    dotnet run --no-build --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') -- --credit-ranking-vectors $sources[1] $sources[0] $vectors
    if ($LASTEXITCODE -ne 0) { throw 'Captured source ranking observations failed.' }
    python (Join-Path $PSScriptRoot $test) $mlir $vectors (Join-Path $run 'tb.sv')
} else { python (Join-Path $PSScriptRoot $test) $mlir (Join-Path $run 'tb.sv') }
if ($LASTEXITCODE -ne 0) { throw 'Testbench generation failed.' }
& (Join-Path $CirctBin 'circt-opt.exe') $mlir --lower-comb --export-verilog -o NUL | Set-Content -Encoding ascii (Join-Path $run 'ordered.sv')
if ($LASTEXITCODE -ne 0) { throw 'RTL emission failed.' }
$env:PATH = (Join-Path $OssSuite 'bin') + ';' + (Join-Path $OssSuite 'lib') + ';' + $env:PATH
& (Join-Path $OssSuite 'bin\iverilog.exe') -g2012 -s tb -o (Join-Path $run 'sim.vvp') (Join-Path $run 'ordered.sv') (Join-Path $run 'tb.sv')
if ($LASTEXITCODE -ne 0) { throw 'RTL compilation failed.' }
& (Join-Path $OssSuite 'bin\vvp.exe') (Join-Path $run 'sim.vvp')
if ($LASTEXITCODE -ne 0) { throw 'Routing comparison failed.' }
$manifestPath = Join-Path $publication 'studio.project.json'
$manifestBytes = [IO.File]::ReadAllBytes($manifestPath)
$manifest = [Text.Encoding]::UTF8.GetString($manifestBytes) | ConvertFrom-Json
$candidateArtifact = $manifest.artifacts | Where-Object id -eq 'admission-candidate'
if (@($candidateArtifact).Count -ne 1) { throw 'Admission candidate provenance artifact missing or duplicated.' }
$candidatePath = Join-Path $publication $candidateArtifact.relativePath
$candidate = Get-Content -LiteralPath $candidatePath -Raw | ConvertFrom-Json
function Hash-File([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
$outputs = [ordered]@{ mlirSha256 = (Hash-File $mlir); rtlPath = [IO.Path]::GetFullPath((Join-Path $run 'ordered.sv')); rtlSha256 = (Hash-File (Join-Path $run 'ordered.sv')); testbenchSha256 = (Hash-File (Join-Path $run 'tb.sv')) }
$observationsPath = @('ranking-vectors.txt','fairness-vectors.txt') | ForEach-Object { Join-Path $run $_ } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($observationsPath) { $outputs.observationsPath = [IO.Path]::GetFullPath($observationsPath); $outputs.observationsSha256 = Hash-File $observationsPath }
$caseCount = if ($mode -eq '--ordered-admission-mlir') { 15000 } elseif ($IncludeFairness) { 20000 } elseif ($IncludeScoreboard) { 10000 } else { 12000 }
$semantics = if ($IncludeRepeat) { 'nomination repeat suppression/retry projection' } elseif ($IncludeNomination) { 'nomination flags and fairness projection' } elseif ($IncludeFairness) { 'fairness next-state projection' } elseif ($IncludeRanking) { 'captured ranking method and candidate composition' } elseif ($IncludeCollection) { 'candidate collection and ordered admission' } elseif ($IncludeScoreboard) { 'scoreboard pressure and ordered admission' } else { 'combinational ordered routing projection' }
$receipt = [ordered]@{
    schema = 'circuitweave.ordered-admission-rtl-run/v1'
    status = 'pass'
    mode = $mode
    sourceInputs = @($candidate.sourceInputs)
    publication = [ordered]@{ manifestPath = [IO.Path]::GetFullPath($manifestPath); manifestSha256 = (Hash-File $manifestPath); candidateProvenanceSha256 = (Hash-File $candidatePath); hwirSha256 = ($manifest.artifacts | Where-Object id -eq $manifest.defaultGraphArtifactId).sha256 }
    outputs = $outputs
    simulation = [ordered]@{ tool = 'Icarus Verilog (iverilog/vvp)'; result = 'PASS'; comparedCases = $caseCount; semantics = $semantics; waveform = 'not-generated' }
    scope = 'Candidate-only combinational routing comparison. No stateful cycle, reset, stall, replay, retire, memory timing, waveform, or exact Golden RTL equivalence claim.'
}
$receipt | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $run 'rtl-run-receipt.json') -Encoding utf8
Write-Host "Publication: $publication\studio.project.json"
Write-Host "Run artifacts: $run"
