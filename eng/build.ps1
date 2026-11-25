param(
    [string]$ReceiptOut,
    [string]$GoldenRoot
)

# Windows R0 entrypoint. The observer and receipt contract run in managed C#.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $root
$out = if ($ReceiptOut) { $ReceiptOut } elseif ($env:CW_INT01_RECEIPT_OUT) { $env:CW_INT01_RECEIPT_OUT } else {
    Join-Path ([IO.Path]::GetTempPath()) ("cw-int-01-" + [Guid]::NewGuid().ToString('N'))
}
$runnerArgs = @('run', '--project', 'eng/CircuitWeave.R0Receipt/CircuitWeave.R0Receipt.csproj',
    '--configuration', 'Release', '--', 'run', '--root', $root, '--out', $out)
$golden = if ($GoldenRoot) { $GoldenRoot } else { $env:CW_INT01_GOLDEN_ROOT }
if ($golden) { $runnerArgs += @('--golden-root', $golden) }
Write-Host "CW-INT-01 R0 .NET receipt directory: $out"
& dotnet @runnerArgs
exit $LASTEXITCODE
