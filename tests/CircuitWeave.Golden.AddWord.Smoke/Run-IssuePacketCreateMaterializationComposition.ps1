param(
    [string]$ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
    [string]$BridgeRoot = 'C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge',
    [string]$OssBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite\bin',
    [string]$CirctBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin',
    [string]$ArtifactDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\issue-packet-create-materialization-composition-v2'),
    [string]$SourceInventory = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\full-inventory-immediate-dispatch-publication-v2\snapshots\81de539a3f09ca22248fbffcc03a59d695bae9652b585b848a9ef14aa62c3e8a\source-inventory.json'),
    [string]$CapturedSources = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\full-inventory-immediate-dispatch-publication-v2\snapshots\81de539a3f09ca22248fbffcc03a59d695bae9652b585b848a9ef14aa62c3e8a\captured-sources.json'),
    [string]$SourceDependencies = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\full-inventory-immediate-dispatch-publication-v2\snapshots\81de539a3f09ca22248fbffcc03a59d695bae9652b585b848a9ef14aa62c3e8a\source-dependencies.json'),
    [string]$CscCrosscheck = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\exact-target-compilation-v1\csc-argv-crosscheck.json'),
    [string]$CscEvidenceIndex = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\exact-target-compilation-v1\evidence-index.json'),
    [string]$CscBuildOutputManifest = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\exact-target-compilation-v1\build-output-manifest.json'),
    [string]$CscReceipt = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\exact-target-compilation-v1\exact-target-csc-receipt.json'),
    [string]$CscCommand = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\exact-target-compilation-v1\root-csc-command.txt'),
    [string]$StudioRoot = 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main',
    [switch]$Publish,
    [switch]$CheckStudio
)
$ErrorActionPreference = 'Stop'
$artifact = [IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $artifact) { throw "Use a new immutable artifact directory: $artifact" }
$core = Join-Path $ModelRoot 'CloseToHSL\Core'
$sources = @(
    (Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs'),
    (Join-Path $core 'Legality\ClusterIssueIntent.cs'),
    (Join-Path $core 'Decoder\ClusterIssuePreparation.cs'),
    (Join-Path $core 'Pipeline\Scheduling\SlotLegality\SlotClassDefinitions.cs'),
    (Join-Path $core 'Pipeline\Scheduling\SlotPlacementMetadata.cs'),
    (Join-Path $core 'Pipeline\Metadata\BundleMetadata.cs'),
    (Join-Path $core 'Decoder\DecodedBundleDescriptor.cs'),
    (Join-Path $core 'Pipeline\ExecutionFlow\Materialization\CPU_Core.PipelineExecution.Materialization.cs'),
    (Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs'),
    (Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.IssuePacketLane.cs'),
    (Join-Path $core 'Pipeline\ExecutionFlow\StageFlow\CPU_Core.PipelineExecution.StageFlow.cs'),
    (Join-Path $core 'Decoder\DecodedBundleDescriptor.cs')
)
foreach ($source in $sources) { if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing source: $source" } }
$oracleProject = Join-Path (Split-Path $PSScriptRoot -Parent) 'CircuitWeave.IssuePacketNonScalarOracle\CircuitWeave.IssuePacketNonScalarOracle.csproj'
$oracle = Join-Path $env:TEMP 'issue-packet-nonscalar-oracle-v2.jsonl'
& dotnet run --project $oracleProject --configuration Release -- $($sources[10]) $($sources[11]) $($sources[9]) $($sources[8]) $oracle
if ($LASTEXITCODE -ne 0) { throw 'Exact-source non-scalar resolver oracle failed.' }
$createOracleProject = Join-Path (Split-Path $PSScriptRoot -Parent) 'CircuitWeave.IssuePacketLaneOracle\CircuitWeave.IssuePacketLaneOracle.csproj'
$createOracle = Join-Path $env:TEMP 'issue-packet-create-allocation-oracle-v1.jsonl'
& dotnet run --project $createOracleProject --configuration Release -- --create $sources[0] $sources[3] $sources[4] $sources[2] $sources[1] $createOracle
if ($LASTEXITCODE -ne 0) { throw 'Exact-source Create allocation oracle failed.' }
$runner = Join-Path $BridgeRoot 'Tests\IssuePacketNonScalarResolver\Run-IssuePacketNonScalarResolver.ps1'
& $runner -OracleJsonl $oracle -CreateOracleJsonl $createOracle -ModelRoot $ModelRoot -CirctOpt (Join-Path $CirctBin 'circt-opt.exe') -OssBin $OssBin -ArtifactDirectory $artifact
if ($LASTEXITCODE -ne 0) { throw 'Source-bounded resolver or integrated composition RTL verification failed.' }
if ($Publish -or $CheckStudio) {
    $publicationRoot = Join-Path $artifact 'publication'
    foreach ($evidence in @($SourceInventory, $CapturedSources, $SourceDependencies, $CscCrosscheck, $CscEvidenceIndex, $CscBuildOutputManifest, $CscReceipt, $CscCommand)) { if (-not (Test-Path -LiteralPath $evidence -PathType Leaf)) { throw "Missing pinned source evidence: $evidence" } }
    $publishArgs = @('--issue-packet-create-materialization-publish') + $sources + @($artifact, $publicationRoot, [IO.Path]::GetFullPath($SourceInventory), [IO.Path]::GetFullPath($CapturedSources), [IO.Path]::GetFullPath($SourceDependencies), [IO.Path]::GetFullPath($CscCrosscheck), [IO.Path]::GetFullPath($CscEvidenceIndex), [IO.Path]::GetFullPath($CscBuildOutputManifest), [IO.Path]::GetFullPath($CscReceipt), [IO.Path]::GetFullPath($CscCommand))
    & dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') --configuration Release -- @publishArgs
    if ($LASTEXITCODE -ne 0) { throw 'Stable Studio snapshot publication failed.' }
}
if ($CheckStudio) {
    $consumerOutput = Join-Path $artifact 'studio-consumer'
    & (Join-Path $PSScriptRoot '..\CircuitWeave.StudioConsumer.Local\Run.ps1') -StudioRoot $StudioRoot -Manifest @((Join-Path $artifact 'publication\studio.project.json')) -OutputDirectory $consumerOutput
    if ($LASTEXITCODE -ne 0) { throw 'Read-only Studio consumer verification failed.' }
}
Write-Host "Integrated resolver composition artifacts: $artifact"
