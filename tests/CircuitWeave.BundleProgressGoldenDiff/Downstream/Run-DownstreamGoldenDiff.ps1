param(
    [string] $ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
    [string] $GoldenGitDir = (Join-Path $env:TEMP 'cw-golden-6946ccab-20261114'),
    [Parameter(Mandatory = $true)] [string] $ArtifactDirectory
)
$ErrorActionPreference = 'Stop'
$commit = '6946ccab9d888f7dae0a4d8e18480f436138acd9'
$out = [System.IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $out) { throw "ArtifactDirectory must not exist: $out" }
$goldDir = Join-Path $out 'pinned-golden-inputs'
New-Item -ItemType Directory -Path $out | Out-Null
$exporter = Join-Path $PSScriptRoot 'ExportPinnedGoldenInputs.py'
$null = & python $exporter $commit $GoldenGitDir $goldDir
if ($LASTEXITCODE -ne 0) { throw "Pinned Golden extraction failed ($LASTEXITCODE)" }
$model = [System.IO.Path]::GetFullPath($ModelRoot)
$currentStage = Join-Path $model 'CloseToHSL\Core\Pipeline\ExecutionFlow\StageFlow\CPU_Core.PipelineExecution.StageFlow.cs'
$currentDescriptor = Join-Path $model 'CloseToHSL\Core\Decoder\DecodedBundleDescriptor.cs'
$currentState = Join-Path $model 'CloseToHSL\Core\Architecture\State\Architectural\CPU_Core.StateData.cs'
dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.BundleProgressDownstream.csproj') -- $currentStage (Join-Path $goldDir 'StageFlow.cs') $currentDescriptor (Join-Path $goldDir 'DecodedBundleDescriptor.cs') $currentState (Join-Path $goldDir 'StateData.cs') $out
if ($LASTEXITCODE -ne 0) { throw "Downstream differential failed ($LASTEXITCODE)" }
