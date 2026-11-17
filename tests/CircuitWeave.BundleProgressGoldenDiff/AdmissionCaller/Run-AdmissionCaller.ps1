param(
    [string] $ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
    [string] $PinnedGoldenInputs = 'artifacts/processor-20261114/downstream-current-golden-v2/pinned-golden-inputs',
    [Parameter(Mandatory = $true)] [string] $ArtifactDirectory
)
$ErrorActionPreference = 'Stop'
$out = [System.IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $out) { throw "ArtifactDirectory must not exist: $out" }
$inputs = $PinnedGoldenInputs
if (-not [System.IO.Path]::IsPathRooted($inputs)) {
    $repo = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
    $inputs = Join-Path $repo $inputs
}
$inputs = [System.IO.Path]::GetFullPath($inputs)
$goldManifest = Get-Content -LiteralPath (Join-Path $inputs 'manifest.json') -Raw | ConvertFrom-Json
if ($goldManifest.commit -ne '6946ccab9d888f7dae0a4d8e18480f436138acd9') { throw 'Pinned Golden commit mismatch.' }
$model = [System.IO.Path]::GetFullPath($ModelRoot)
dotnet run --project (Join-Path $PSScriptRoot 'AdmissionCaller.csproj') -c Release -- `
    (Join-Path $model 'CloseToHSL\Core\Pipeline\ExecutionFlow\StageFlow\CPU_Core.PipelineExecution.StageFlow.cs') `
    (Join-Path $model 'CloseToHSL\Core\Decoder\DecodedBundleDescriptor.cs') `
    (Join-Path $inputs 'StageFlow.cs') `
    (Join-Path $inputs 'manifest.json') `
    $out
if ($LASTEXITCODE -ne 0) { throw "Admission caller differential failed ($LASTEXITCODE)" }
