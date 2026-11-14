param(
    [Parameter(Mandatory=$true)][string]$Project,
    [Parameter(Mandatory=$true)][string]$WorkingSource,
    [Parameter(Mandatory=$true)][string]$BaseCommit,
    [Parameter(Mandatory=$true)][string]$Circt,
    [Parameter(Mandatory=$true)][string]$Iverilog,
    [Parameter(Mandatory=$true)][string]$Vvp,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [ValidateSet('AddWord','SubWord','MultiplyWord')][string]$Operation = 'AddWord'
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must not exist.' }
$pins = @(
    @{ path=$Circt; hash='8997e1567ee76ffe5bc1943df19790ed551e0a52ec4131076f7542870f89bc85' },
    @{ path=$Iverilog; hash='d6fcb17a2fd25b045ff2f65437c162f57a7bf675c51e9a859c28baa4338b3f87' },
    @{ path=$Vvp; hash='85580ee2f352070b0df32a244186bea81461d35756bac26e698e144c3b2c3797' }
)
foreach ($pin in $pins) {
    if (-not [IO.Path]::IsPathFullyQualified($pin.path) -or
        (Get-FileHash -LiteralPath $pin.path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $pin.hash) { throw "Tool pin mismatch: $($pin.path)" }
}
$projectPath = [IO.Path]::GetFullPath($Project)
$root = [IO.Path]::GetDirectoryName($projectPath)
$manifest = Get-Content -Raw -LiteralPath $projectPath | ConvertFrom-Json
$artifact = @($manifest.artifacts | Where-Object id -eq 'scalar-mlir')
if ($artifact.Count -ne 1 -or $artifact[0].kind -ne 'mlir') { throw 'Expected one scalar MLIR artifact.' }
$relative = $artifact[0].relativePath
if ([IO.Path]::IsPathRooted($relative) -or $relative -match '(^|[\\/])\.\.([\\/]|$)') { throw 'Invalid artifact path.' }
$mlir = [IO.Path]::GetFullPath((Join-Path $root $relative))
if (-not $mlir.StartsWith($root.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Get-FileHash -LiteralPath $mlir -Algorithm SHA256).Hash.ToLowerInvariant() -ne $artifact[0].sha256 -or
    (Get-Item -LiteralPath $mlir).Length -ne $artifact[0].byteLength) { throw 'MLIR artifact identity mismatch.' }
$text = Get-Content -Raw -LiteralPath $mlir
$module = switch ($Operation) { AddWord { 'scalar_addw' } SubWord { 'scalar_subw' } MultiplyWord { 'scalar_mulw' } }
$admission = switch ($Operation) { AddWord { '7034edd02cc5b94fc30adabce51017df20c63ea4c638740f458ed40acac615cd' } SubWord { '49d6732b5feb3b481e786a0fcbe49ad7e194ed38123635df1b52e9fa9fa2ee3a' } MultiplyWord { '6a818cf830eec52466e93bf55ecc420053e5c7bc492f44fe026329f4de70016c' } }
if (-not $text.Contains('hw.module @' + $module) -or -not $text.Contains('scalar-admission-sha256: ' + $admission)) { throw 'Unexpected scalar candidate.' }
if ((Get-FileHash -LiteralPath $WorkingSource -Algorithm SHA256).Hash.ToLowerInvariant() -ne '83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62' -or
    $BaseCommit -ne '1bfe41a49cf11c80fa6c6aee87accb54b78b331f') { throw 'Unexpected source capture identity.' }
New-Item -ItemType Directory -Path $out | Out-Null
$addVectors = Join-Path $out 'golden-add-vectors.txt'
$subVectors = Join-Path $out 'golden-sub-vectors.txt'
$multiplyVectors = Join-Path $out 'golden-multiply-vectors.txt'
$vectors = switch ($Operation) { AddWord { $addVectors } SubWord { $subVectors } MultiplyWord { $multiplyVectors } }
$rtl = Join-Path $out ($module + '.sv')
$sim = Join-Path $out 'simulation.vvp'
$waveform = Join-Path $out 'golden-comparison.vcd'
Push-Location $repo
try {
    & dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke -- tests/CircuitWeave.P14.Cli/fixtures/ScalarAluOps.golden.txt samples/HybridCPU/bindings.v0.2.json $WorkingSource $BaseCommit $addVectors $subVectors $multiplyVectors
    if ($LASTEXITCODE -ne 0) { throw 'Golden vector generation failed.' }
    & $Circt --export-verilog $mlir -o NUL | Set-Content -LiteralPath $rtl -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'CIRCT export failed.' }
    $toolBin = [IO.Path]::GetDirectoryName($Iverilog)
    $toolLib = Join-Path ([IO.Directory]::GetParent($toolBin).FullName) 'lib'
    $env:PATH = $toolBin + ';' + $toolLib + ';' + $env:PATH
    $bench = switch ($Operation) { AddWord { 'ScalarAddWord.GoldenVectors.sv' } SubWord { 'ScalarSubWord.GoldenVectors.sv' } MultiplyWord { 'ScalarMultiplyWord.GoldenVectors.sv' } }
    & $Iverilog -g2012 -s ($module + '_golden_vectors') -o $sim $rtl (Join-Path $PSScriptRoot $bench)
    if ($LASTEXITCODE -ne 0) { throw 'RTL compilation failed.' }
    & $Vvp $sim ("+vectors=" + $vectors) ("+waveform=" + $waveform)
    if ($LASTEXITCODE -ne 0) { throw 'RTL simulation failed.' }
    if (-not (Test-Path -LiteralPath $waveform -PathType Leaf) -or (Get-Item -LiteralPath $waveform).Length -lt 1024) { throw 'Waveform missing or unexpectedly small.' }
    $receipt = [ordered]@{ schema='circuitweave.windows-golden-rtl-smoke/v1'; status='finite-vector-candidate-only'; operation=$Operation;
        projectSha256=(Get-FileHash -LiteralPath $projectPath -Algorithm SHA256).Hash.ToLowerInvariant();
        mlirSha256=$artifact[0].sha256; rtlSha256=(Get-FileHash -LiteralPath $rtl -Algorithm SHA256).Hash.ToLowerInvariant();
        vectorsSha256=(Get-FileHash -LiteralPath $vectors -Algorithm SHA256).Hash.ToLowerInvariant(); vectorCount=8292;
        waveformSha256=(Get-FileHash -LiteralPath $waveform -Algorithm SHA256).Hash.ToLowerInvariant();
        circtSha256=$pins[0].hash; iverilogSha256=$pins[1].hash; vvpSha256=$pins[2].hash;
        limitation='Exploratory Windows toolchain, finite vectors only; no formal equivalence or qualified tool dependency closure.' }
    [IO.File]::WriteAllText((Join-Path $out 'receipt.json'), ($receipt | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    Write-Output "PASS: receipt $out\receipt.json"
} finally { Pop-Location }
