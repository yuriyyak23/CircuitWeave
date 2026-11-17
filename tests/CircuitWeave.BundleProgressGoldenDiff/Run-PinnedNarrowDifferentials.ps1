param(
    [string] $ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
    [string] $GoldenGitDir = (Join-Path $env:TEMP 'cw-golden-6946ccab-20261114'),
    [Parameter(Mandatory = $true)] [string] $ArtifactDirectory
)
$ErrorActionPreference = 'Stop'
$commit = '6946ccab9d888f7dae0a4d8e18480f436138acd9'
$out = [System.IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $out) { throw "ArtifactDirectory must not exist: $out" }
New-Item -ItemType Directory -Path $out | Out-Null
$goldDir = Join-Path $out 'pinned-golden-inputs'
& python (Join-Path $PSScriptRoot 'Downstream\ExportPinnedGoldenInputs.py') $commit $GoldenGitDir $goldDir | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Pinned Golden extraction failed.' }
$goldStage = Join-Path $goldDir 'StageFlow.cs'
$goldDescriptor = Join-Path $goldDir 'DecodedBundleDescriptor.cs'
$model = [System.IO.Path]::GetFullPath($ModelRoot)
$currentStage = Join-Path $model 'CloseToHSL\Core\Pipeline\ExecutionFlow\StageFlow\CPU_Core.PipelineExecution.StageFlow.cs'
$currentDescriptor = Join-Path $model 'CloseToHSL\Core\Decoder\DecodedBundleDescriptor.cs'
$runs = @(
    @{ Project = (Join-Path $PSScriptRoot 'CircuitWeave.BundleProgressGoldenDiff.csproj'); Args = @($currentDescriptor, $goldDescriptor, (Join-Path $out 'bundle-progress-state')) },
    @{ Project = (Join-Path $PSScriptRoot 'StageFlowCount\CircuitWeave.BundleProgressStageFlowCount.csproj'); Args = @($currentStage, $goldStage, (Join-Path $out 'count-and-branch')) },
    @{ Project = (Join-Path $PSScriptRoot 'SlotEligibility\CircuitWeave.BundleProgressSlotEligibility.csproj'); Args = @($currentStage, $goldStage, (Join-Path $out 'slot-eligibility')) }
)
foreach ($run in $runs) {
    dotnet run --project $run.Project -c Release -- @($run.Args)
    if ($LASTEXITCODE -ne 0) { throw "Pinned Golden differential failed: $($run.Project)" }
}
