param(
 [string]$ModelSource = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Decoder\DecodedBundleDescriptor.cs',
 [string]$GoldenRoot = 'C:\Users\Yuriy\AppData\Local\Temp\hybridcpu-v2-golden-6946ccab9d888f7dae0a4d8e18480f436138acd9',
 [string]$ArtifactDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\bundle-progress-golden-diff-v3')
)
$ErrorActionPreference='Stop'
$goldenCommit='6946ccab9d888f7dae0a4d8e18480f436138acd9'
$goldenHead=(git -C $GoldenRoot rev-parse HEAD).Trim()
if($goldenHead -ne $goldenCommit){throw "Golden HEAD mismatch: $goldenHead"}
$goldenSource=Join-Path $GoldenRoot 'HybridCPU_ISE\CloseToHSL\Core\Decoder\DecodedBundleDescriptor.cs'
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(Test-Path -LiteralPath $artifact){throw "Immutable artifact already exists: $artifact"}
dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.BundleProgressGoldenDiff.csproj') --configuration Release -- $ModelSource $goldenSource $artifact
if($LASTEXITCODE -ne 0){throw 'Roslyn exact-source differential failed.'}

