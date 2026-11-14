param(
    [Parameter(Mandatory=$true)][string]$ValidRun,
    [Parameter(Mandatory=$true)][string]$PublishedWorkspace
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$studio = [IO.Path]::GetFullPath((Join-Path $repo '..\CircuitWeave-Studio-main'))
$ise = [IO.Path]::GetFullPath((Join-Path $repo '..\HybridCPU ISE'))
$pointer = Join-Path $PublishedWorkspace 'studio.project.json'
if (-not (Test-Path -LiteralPath $pointer -PathType Leaf)) { throw 'Published workspace required.' }
$before = (Get-FileHash -LiteralPath $pointer -Algorithm SHA256).Hash
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('cw-run-refusal-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$run = Join-Path $testRoot 'candidate'
New-Item -ItemType Directory -Path $run | Out-Null
foreach ($name in @('receipt.json','scalar_subw.sv','golden-comparison.vcd')) {
    Copy-Item -LiteralPath (Join-Path $ValidRun $name) -Destination (Join-Path $run $name)
}
$argsList = @('run','--no-build','--project',(Join-Path $repo 'src\CircuitWeave.Cli'), '--', 'studio', 'publish-working-subword',
    '--working-source',(Join-Path $ise 'HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'),
    '--git-root',$ise,'--manifest',(Join-Path $repo 'samples\HybridCPU\subword.bindings.v0.2.json'), '--output',$PublishedWorkspace,
    '--source-inventory',(Join-Path $studio 'eng\hybridcpu-debug-source-coverage-index-v3.json'),
    '--inventory-report',(Join-Path $studio 'eng\hybridcpu-debug-member-dependencies-v2.json'),
    '--source-capture',(Join-Path $studio 'eng\hybridcpu-debug-source-bytes-v2.json'),
    '--project-graph',(Join-Path $studio 'eng\hybridcpu-debug-project-graph-v2.json'),
    '--dependency-index',(Join-Path $studio 'eng\hybridcpu-debug-dependency-index-v1.json'), '--candidate-run',$run)
function Assert-Refused([string]$label) {
    $result = & dotnet @argsList | Out-String | ConvertFrom-Json
    if ($LASTEXITCODE -ne 2 -or $result.diagnostic.code -ne 'HWC1418' -or
        (Get-FileHash -LiteralPath $pointer -Algorithm SHA256).Hash -ne $before) { throw "$label was not safely refused." }
}
Push-Location $repo
try {
    $receiptPath = Join-Path $run 'receipt.json'
    $receipt = Get-Content -Raw -LiteralPath $receiptPath | ConvertFrom-Json
    $receipt.operation = 'AddWord'
    [IO.File]::WriteAllText($receiptPath, ($receipt | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    Assert-Refused 'Mismatched operation'
    Copy-Item -LiteralPath (Join-Path $ValidRun 'receipt.json') -Destination $receiptPath -Force
    [IO.File]::AppendAllText((Join-Path $run 'golden-comparison.vcd'), "`n#99999999`n")
    Assert-Refused 'Altered waveform'
    Write-Output 'PASS: mismatched operation and altered waveform refused; manifest unchanged.'
} finally { Pop-Location }
