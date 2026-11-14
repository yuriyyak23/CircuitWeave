param(
    [string]$ProducerRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path,
    [string]$IseRoot = 'C:/Users/Yuriy/Desktop/HybridCPU ISE',
    [string]$CandidateRun = (Join-Path (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path 'artifacts/scheduler-outer-gate-refresh')
)

$ErrorActionPreference = 'Stop'
$producer = [IO.Path]::GetFullPath($ProducerRoot)
$ise = [IO.Path]::GetFullPath($IseRoot)
$run = [IO.Path]::GetFullPath($CandidateRun)
$inventory = Join-Path $producer 'artifacts/processor-20261114/inventory-refresh-v1'
$prepared = Join-Path $inventory 'prepared-v1'
$cli = Join-Path $producer 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\','/')
$scratch = Join-Path $tempRoot ('cw-scheduler-publication-smoke-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
if (-not $scratch.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing publication smoke output outside TEMP.'
}

function Invoke-Publisher([string]$output, [string]$candidateRun) {
    $arguments = @(
        'run','--no-build','-c','Release','--project',$cli,'--',
        'studio','publish-scheduler-outer-gate-refresh',
        '--git-root',$ise,'--output',$output,
        '--source-inventory',(Join-Path $inventory 'coverage-index-v41-fresh.json'),
        '--inventory-report',(Join-Path $inventory 'semantic-inventory-v2-fresh.json'),
        '--source-capture',(Join-Path $prepared 'hybridcpu-debug-source-bytes-v3.json'),
        '--project-graph',(Join-Path $prepared 'hybridcpu-debug-project-graph-v3.json'),
        '--dependency-index',(Join-Path $inventory 'dependency-index-v4-fresh.json'),
        '--msbuild-imports',(Join-Path $prepared 'hybridcpu-debug-msbuild-import-graph-v1.json'),
        '--candidate-run',$candidateRun)
    $text = & dotnet @arguments 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode=$LASTEXITCODE; Text=$text }
}

function New-Output([string]$name) {
    $path = Join-Path $scratch $name
    New-Item -ItemType Directory -Path $path | Out-Null
    return $path
}

try {
    & dotnet build $cli -c Release -v:q
    if ($LASTEXITCODE -ne 0) { throw 'CLI build failed.' }

    $validOut = New-Output 'valid-publication'
    $valid = Invoke-Publisher $validOut $run
    if ($valid.ExitCode -ne 0 -or $valid.Text -notmatch '"status":\s*"candidateOnly"' -or
        -not (Test-Path -LiteralPath (Join-Path $validOut 'studio.project.json'))) {
        throw ('Valid candidate publication failed: ' + $valid.Text)
    }
    Write-Output 'PASS valid candidate publication (StructuralOnly)'

    foreach ($case in @(
        @{ Name='missing-artifact'; File='scheduler-outer-gate-refresh.mlir'; Mutation='remove' },
        @{ Name='stale-artifact'; File='simulation.log'; Mutation='append' },
        @{ Name='digest-matched-invalid-hwir'; File='scheduler-outer-gate-refresh.hwir.json'; Mutation='invalid-json' }
    )) {
        $caseRun = Join-Path $scratch ($case.Name + '-run')
        Copy-Item -LiteralPath $run -Destination $caseRun -Recurse
        $target = Join-Path $caseRun $case.File
        switch ($case.Mutation) {
            'remove' { Remove-Item -LiteralPath $target }
            'append' { [IO.File]::AppendAllText($target, "`ncorrupt") }
            'invalid-json' {
                [IO.File]::WriteAllText($target, '{}', [Text.UTF8Encoding]::new($false))
                $sourceReceiptPath = Join-Path $caseRun 'source-projection-receipt.json'
                $sourceReceipt = Get-Content -LiteralPath $sourceReceiptPath -Raw | ConvertFrom-Json
                $invalidHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
                $sourceReceipt.candidate.sourceBoundHwirSha256 = $invalidHash
                $sourceReceipt | ConvertTo-Json -Depth 32 | Set-Content -LiteralPath $sourceReceiptPath -Encoding utf8
                $runReceiptPath = Join-Path $caseRun 'run-evidence-receipt.json'
                $runReceipt = Get-Content -LiteralPath $runReceiptPath -Raw | ConvertFrom-Json
                $sourceSha = (Get-FileHash -LiteralPath $sourceReceiptPath -Algorithm SHA256).Hash.ToLowerInvariant()
                $runReceipt.sourceProjectionReceiptSha256 = $sourceSha
                $runReceipt.artifacts.'scheduler-outer-gate-refresh.hwir.json'.sha256 = $invalidHash
                $runReceipt.artifacts.'sourceProjectionReceipt.json'.sha256 = $sourceSha
                $runReceipt | ConvertTo-Json -Depth 32 | Set-Content -LiteralPath $runReceiptPath -Encoding utf8
            }
        }
        $caseOut = New-Output ($case.Name + '-output')
        $result = Invoke-Publisher $caseOut $caseRun
        if ($result.ExitCode -eq 0 -or $result.Text -notmatch '"status":\s*"refused"') {
            throw ('Negative case was not refused (' + $case.Name + '): ' + $result.Text)
        }
        Write-Output ('PASS refusal ' + $case.Name)
    }

    $protected = Invoke-Publisher $ise $run
    if ($protected.ExitCode -eq 0 -or $protected.Text -notmatch 'protected source tree') {
        throw 'Publisher did not refuse output into the protected ISE source tree.'
    }
    Write-Output 'PASS protected source-tree output refusal'
}
finally {
    $fullScratch = [IO.Path]::GetFullPath($scratch)
    if ($fullScratch.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $fullScratch -Recurse -Force
    }
}
