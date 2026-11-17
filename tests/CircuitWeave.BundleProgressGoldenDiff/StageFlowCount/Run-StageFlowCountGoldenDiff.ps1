param(
 [string]$ModelSource='C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Pipeline\ExecutionFlow\StageFlow\CPU_Core.PipelineExecution.StageFlow.cs',
 [string]$GoldenRoot='C:\Users\Yuriy\AppData\Local\Temp\hybridcpu-v2-golden-6946ccab9d888f7dae0a4d8e18480f436138acd9',
 [string]$ArtifactDirectory=(Join-Path (Split-Path $PSScriptRoot -Parent) '..\..\artifacts\processor-20261114\stageflow-count-golden-diff-v2')
)
$ErrorActionPreference='Stop'
if((git -C $GoldenRoot rev-parse HEAD).Trim() -ne '6946ccab9d888f7dae0a4d8e18480f436138acd9'){throw 'Pinned Golden HEAD mismatch'}
$gold=Join-Path $GoldenRoot 'HybridCPU_ISE\CloseToHSL\Core\Pipeline\ExecutionFlow\StageFlow\CPU_Core.PipelineExecution.StageFlow.cs'
$out=[IO.Path]::GetFullPath($ArtifactDirectory); if(Test-Path -LiteralPath $out){throw "Immutable output exists: $out"}
dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.BundleProgressStageFlowCount.csproj') -c Release -- $ModelSource $gold $out
if($LASTEXITCODE -ne 0){throw 'Exact-source StageFlow count differential failed'}
