# R0 Core-owned managed build. Never independent RTL or physical signoff.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $root
$runner = Get-Command python3 -ErrorAction SilentlyContinue
$prefix = @()
if (-not $runner) {
    $runner = Get-Command py -ErrorAction SilentlyContinue
    if ($runner) { $prefix = @('-3') }
}
if (-not $runner) {
    $runner = Get-Command python -ErrorAction SilentlyContinue
}
if (-not $runner) {
    Write-Error 'CW-INT-01 NotRun: Python 3 is required for a typed build receipt'
    exit 20
}
$out = if ($env:CW_INT01_RECEIPT_OUT) { $env:CW_INT01_RECEIPT_OUT } else {
    Join-Path ([IO.Path]::GetTempPath()) ("cw-int-01-" + [Guid]::NewGuid().ToString('N'))
}
$args = @('eng/ci/cw_int_01.py', 'run', '--root', $root, '--out', $out)
if ($env:CW_INT01_GOLDEN_ROOT) { $args += @('--golden-root', $env:CW_INT01_GOLDEN_ROOT) }
Write-Host "CW-INT-01 R0 receipt directory: $out"
& $runner.Source @prefix @args
exit $LASTEXITCODE
