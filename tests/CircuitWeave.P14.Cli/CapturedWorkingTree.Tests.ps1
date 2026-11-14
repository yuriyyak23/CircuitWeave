$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$studio = [IO.Path]::GetFullPath((Join-Path $repo '..\CircuitWeave-Studio-main'))
$ise = [IO.Path]::GetFullPath((Join-Path $repo '..\HybridCPU ISE'))
$source = Join-Path $ise 'HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$capture = Join-Path $studio 'eng\hybridcpu-debug-source-bytes-v2.json'
$index = Join-Path $studio 'eng\hybridcpu-debug-source-coverage-index-v2.json'
$report = Join-Path $studio 'eng\hybridcpu-debug-member-dependencies-v2.json'
$graph = Join-Path $studio 'eng\hybridcpu-debug-project-graph-v2.json'
$manifest = Join-Path $repo 'samples\HybridCPU\bindings.v0.2.json'
$cli = Join-Path $repo 'src\CircuitWeave.Cli\CircuitWeave.Cli.csproj'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('cw-captured-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
Push-Location $repo
try {
    & dotnet build $cli -v:q
    if ($LASTEXITCODE -ne 0) { throw 'CLI build failed' }
    $bad = Join-Path $testRoot 'stale-capture.json'
    $data = Get-Content -LiteralPath $capture -Raw | ConvertFrom-Json
    $matches = @($data.files | Where-Object { $_.path -eq $source })
    if ($matches.Count -ne 1) { throw 'Expected one captured source' }
    $matches[0].sha256 = '0' * 64
    $data | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $bad -Encoding utf8
    foreach ($word in @('addword','subword')) {
        $binding = if ($word -eq 'addword') { $manifest } else { Join-Path $repo 'samples\HybridCPU\subword.bindings.v0.2.json' }
        $workspace = Join-Path $testRoot $word
        New-Item -ItemType Directory -Path $workspace | Out-Null
        $base = @('run','--project',$cli,'--no-build','--','studio',('publish-working-' + $word),
            '--working-source',$source,'--git-root',$ise,'--manifest',$binding,'--output',$workspace,
            '--source-inventory',$index,'--inventory-report',$report,'--project-graph',$graph)
        $okText = & dotnet @base '--source-capture' $capture
        if ($LASTEXITCODE -ne 0) { throw "Captured $word publication failed: $okText" }
        $ok = $okText | Out-String | ConvertFrom-Json
        if ($ok.command -ne ('studio publish-working-' + $word) -or $ok.status -ne 'candidateOnly' -or
            $ok.sourceSha256 -ne (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant() -or
            @($ok.stages | Where-Object stage -eq 'capturedSourceIdentity').Count -ne 1 -or
            @($ok.stages | Where-Object stage -eq 'goldenBlobIdentity').Count -ne 0) { throw "Incorrect captured $word identity" }
        $pointer = Join-Path $workspace 'studio.project.json'
        $project = Get-Content -Raw -LiteralPath $pointer | ConvertFrom-Json
        $mlirArtifact = @($project.artifacts | Where-Object id -eq 'scalar-mlir')
        if ($mlirArtifact.Count -ne 1 -or $mlirArtifact[0].kind -ne 'mlir') { throw "Missing $word MLIR artifact" }
        $mlirPath = Join-Path $workspace $mlirArtifact[0].relativePath
        $expectedModule = if ($word -eq 'addword') { 'scalar_addw' } else { 'scalar_subw' }
        $expectedOp = if ($word -eq 'addword') { 'comb.add' } else { 'comb.sub' }
        $mlirText = Get-Content -Raw -LiteralPath $mlirPath
        if ((Get-FileHash -LiteralPath $mlirPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $mlirArtifact[0].sha256 -or
            -not $mlirText.Contains('// scalar-admission-sha256: ' + $ok.hwirSha256) -or
            -not $mlirText.Contains('hw.module @' + $expectedModule) -or -not $mlirText.Contains($expectedOp)) {
            throw "Incorrect $word candidate MLIR or HWIR identity"
        }
        $before = (Get-FileHash -LiteralPath $pointer -Algorithm SHA256).Hash
        $badText = & dotnet @base '--source-capture' $bad
        if ($LASTEXITCODE -ne 2 -or (Get-FileHash -LiteralPath $pointer -Algorithm SHA256).Hash -ne $before) {
            throw "Stale $word capture was not safely refused: $badText"
        }
    }
    Write-Output 'Captured AddWord/SubWord publication and stale-input refusal PASS; no ISE writes.'
}
finally { Pop-Location }
