param(
    [Parameter(Mandatory=$true)][string]$Circt,
    [Parameter(Mandatory=$true)][string]$Iverilog,
    [Parameter(Mandatory=$true)][string]$Vvp,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [ValidateSet('eq','mux','hierarchy','shifts')][string]$Operation = 'eq'
)
$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $out)) { throw 'Output must be a new absolute directory.' }
foreach ($pin in @(
    @{path=$Circt; sha='8997e1567ee76ffe5bc1943df19790ed551e0a52ec4131076f7542870f89bc85'},
    @{path=$Iverilog; sha='d6fcb17a2fd25b045ff2f65437c162f57a7bf675c51e9a859c28baa4338b3f87'},
    @{path=$Vvp; sha='85580ee2f352070b0df32a244186bea81461d35756bac26e698e144c3b2c3797'})) {
    if (-not [IO.Path]::IsPathFullyQualified($pin.path) -or (Get-FileHash -LiteralPath $pin.path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $pin.sha) { throw 'Executable pin mismatch.' }
}
New-Item -ItemType Directory -Path $out | Out-Null
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
Push-Location $repo
try {
    $mlir = Join-Path $out ($Operation + '.mlir'); $rtl = Join-Path $out ($Operation + '.sv'); $sim = Join-Path $out 'sim.vvp'
    & dotnet run --project tests/CircuitWeave.EXT02.Circt -- ("--emit-" + $Operation) $mlir
    if ($LASTEXITCODE -ne 0) { throw 'HWIR to MLIR failed.' }
    $lines = & $Circt --export-verilog $mlir -o NUL
    if ($LASTEXITCODE -ne 0) { throw 'CIRCT failed.' }
    [IO.File]::WriteAllText($rtl, ($lines -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    $bin = [IO.Path]::GetDirectoryName($Iverilog)
    $env:PATH = $bin + ';' + (Join-Path ([IO.Directory]::GetParent($bin).FullName) 'lib') + ';' + $env:PATH
    $bench = switch ($Operation) { eq { 'EqualityVectors.sv' } mux { 'MuxVectors.sv' } hierarchy { 'HierarchyVectors.sv' } shifts { 'MaskedShiftVectors.sv' } }
    $top = switch ($Operation) { eq { 'cw_eq16_tb' } mux { 'cw_mux16_tb' } hierarchy { 'cw_hierarchy_parent_tb' } shifts { 'masked_shifts_tb' } }
    & $Iverilog -g2012 -s $top -o $sim $rtl (Join-Path $PSScriptRoot $bench)
    if ($LASTEXITCODE -ne 0) { throw 'Icarus compilation failed.' }
    & $Vvp $sim
    if ($LASTEXITCODE -ne 0) { throw 'Icarus simulation failed.' }
    $cases = if ($Operation -eq 'shifts') { 524288 } else { 131072 }
    $receipt = [ordered]@{ schema='circuitweave.equality-smoke/v1'; status='synthetic-finite-candidate'; operation=$Operation; cases=$cases;
        mlirSha256=(Get-FileHash -LiteralPath $mlir -Algorithm SHA256).Hash.ToLowerInvariant();
        rtlSha256=(Get-FileHash -LiteralPath $rtl -Algorithm SHA256).Hash.ToLowerInvariant();
        scope='Synthetic operation; no HybridCPU dispatch, formal proof, or qualified toolchain claim.' }
    [IO.File]::WriteAllText((Join-Path $out 'receipt.json'), ($receipt | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    Write-Output "PASS: $out\receipt.json"
} finally { Pop-Location }
